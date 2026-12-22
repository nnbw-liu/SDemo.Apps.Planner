using SDemo.App.Planner.Contracts;

namespace SDemo.App.Planner.Core;

/// <summary>
/// ADO 后台循环：每 30 秒检查一次，按间隔自动获取所有已添加的云端项目，
/// 让迭代 / 任务 / Bug 与云端保持一致；启动后第一轮立即刷新全部项目。
/// 所有网络调用都串行，避免 UI 操作与自动刷新同时压 ADO Server。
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

    public async Task TickAsync(CancellationToken ct = default, bool force = false)
    {
        if (!await _gate.WaitAsync(0, ct))
        {
            return;
        }

        try
        {
            var settings = _ado.GetAutoFetchSettings();
            var threshold = DateTimeOffset.UtcNow.AddMinutes(-settings.IntervalMinutes);
            foreach (var project in _ado.ListProjects())
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                if (!force && project.LastSyncAt is not null && project.LastSyncAt > threshold)
                {
                    continue;
                }

                var result = await _ado.SyncProjectAsync(project.Id, ct, notifyFailure: false);
                _log?.Invoke(result.Ok
                    ? $"ADO 自动刷新「{project.DisplayName}」：{result.Message}"
                    : $"ADO 自动刷新「{project.DisplayName}」失败：{result.Message}");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        // 启动后先强刷一轮：上次退出期间云端可能已经有变化。
        try
        {
            await TickAsync(ct, force: true);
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
