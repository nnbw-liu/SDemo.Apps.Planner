using SDemo.App.Planner.Contracts;

namespace SDemo.App.Planner.Core;

/// <summary>
/// ADO 后台循环：每 30 秒处理一次离线状态队列，并按项目间隔做自动获取。
/// 所有网络调用都串行，避免 UI 操作与自动获取同时压 ADO Server。
/// </summary>
public sealed class AdoAutoSyncLoop : IDisposable
{
    private readonly AdoService _ado;
    private readonly Action<string>? _log;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Task? _task;

    public AdoAutoSyncLoop(AdoService ado, Action<string>? log = null)
    {
        _ado = ado;
        _log = log;
    }

    public void Start()
    {
        _task ??= Task.Run(() => RunAsync(_cts.Token));
    }

    public async Task TickAsync(CancellationToken ct = default)
    {
        if (!await _gate.WaitAsync(0, ct))
        {
            return;
        }

        try
        {
            var pushed = await _ado.PushDueStatesAsync(ct);
            if (pushed > 0)
            {
                _log?.Invoke($"ADO 后台状态回写处理 {pushed} 条");
            }

            var settings = _ado.GetAutoFetchSettings();
            if (!settings.Enabled)
            {
                return;
            }

            var threshold = DateTimeOffset.UtcNow.AddMinutes(-settings.IntervalMinutes);
            foreach (var project in _ado.ListProjects().Where(x => x.AutoFetch))
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                if (project.LastSyncAt is not null && project.LastSyncAt > threshold)
                {
                    continue;
                }

                var result = await _ado.SyncProjectAsync(project.Id, ct, notifyFailure: false);
                _log?.Invoke(result.Ok
                    ? $"ADO 自动获取「{project.DisplayName}」：{result.Message}"
                    : $"ADO 自动获取「{project.DisplayName}」失败：{result.Message}");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        // 启动后先跑一次：离线队列可能在上次退出前没推完。
        try
        {
            await TickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _log?.Invoke($"ADO 后台循环首次执行失败：{ex.Message}");
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await TickAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _log?.Invoke($"ADO 后台循环失败：{ex.Message}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 正常退出。
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _task?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // 退出时不阻塞 UI。
        }

        _cts.Dispose();
        _gate.Dispose();
    }
}
