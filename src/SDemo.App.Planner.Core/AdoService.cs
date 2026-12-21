using System.Globalization;
using SDemo.App.Planner.Contracts;
using SDemo.App.Planner.Storage;

namespace SDemo.App.Planner.Core;

/// <summary>
/// ADO 独立目录服务：连接设置、云端项目、工作项、动态状态、自动获取与离线状态回写。
/// 这里不碰本地 <c>project</c> / <c>todo</c>，两边只在 UI 上并列展示。
/// </summary>
public sealed class AdoService
{
    private const string EnabledKey = "ado.enabled";
    private const string CollectionKey = "ado.collectionUrl";
    private const string PatKey = "ado.pat";
    private const string AutoEnabledKey = "ado.autoFetch.enabled";
    private const string AutoIntervalKey = "ado.autoFetch.intervalMinutes";
    private const string AutoTimeoutKey = "ado.autoFetch.timeoutSeconds";

    private readonly PlannerStore _store;
    private readonly AdoClient _client;

    public AdoService(PlannerStore store, AdoClient client)
    {
        _store = store;
        _client = client;
    }

    // ── 连接设置 ───────────────────────────────────────────────────────────

    public AdoConnectionDto GetConnection()
    {
        var settings = _store.GetSettings("ado.");
        return new AdoConnectionDto
        {
            Enabled = Setting(settings, EnabledKey) != "false",
            CollectionUrl = Setting(settings, CollectionKey) ?? string.Empty,
            HasPat = !string.IsNullOrWhiteSpace(Setting(settings, PatKey)),
        };
    }

    public AdoConnectionDto SaveConnection(AdoConnectionInput input)
    {
        var collectionUrl = AdoMapper.NormalizeCollectionUrl(input.CollectionUrl);
        if (collectionUrl.Length > 0 && !collectionUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            throw PlannerException.Validation("集合地址必须是 http(s) 绝对地址");
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [EnabledKey] = input.Enabled ? "true" : "false",
            [CollectionKey] = collectionUrl,
        };

        if (input.ClearPat)
        {
            values[PatKey] = string.Empty;
        }
        else if (!string.IsNullOrWhiteSpace(input.Pat))
        {
            values[PatKey] = input.Pat.Trim();
        }

        _store.SetSettings(values, NowUtc());
        return GetConnection();
    }

    public AdoAutoFetchSettingsDto GetAutoFetchSettings()
    {
        var settings = _store.GetSettings("ado.");
        var interval = ParseInt(Setting(settings, AutoIntervalKey), 15);
        var timeout = ParseInt(Setting(settings, AutoTimeoutKey), 8);
        return new AdoAutoFetchSettingsDto
        {
            Enabled = Setting(settings, AutoEnabledKey) == "true",
            IntervalMinutes = Math.Clamp(interval, 5, 120),
            TimeoutSeconds = Math.Clamp(timeout, 3, 60),
        };
    }

    public AdoAutoFetchSettingsDto SaveAutoFetchSettings(AdoAutoFetchSettingsDto input)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AutoEnabledKey] = input.Enabled ? "true" : "false",
            [AutoIntervalKey] = Math.Clamp(input.IntervalMinutes, 5, 120).ToString(CultureInfo.InvariantCulture),
            [AutoTimeoutKey] = Math.Clamp(input.TimeoutSeconds, 3, 60).ToString(CultureInfo.InvariantCulture),
        };
        _store.SetSettings(values, NowUtc());
        return GetAutoFetchSettings();
    }

    internal string? GetPat() => _store.GetSetting(PatKey);

    public async Task<AdoConnectionTestDto> TestConnectionAsync(CancellationToken ct = default)
    {
        var (url, pat) = RequireConnection();
        using var cts = TimeoutToken(ct);
        return await _client.TestConnectionAsync(url, pat, cts.Token);
    }

    public async Task<AdoProjectsResultDto> ListCloudProjectsAsync(CancellationToken ct = default)
    {
        var (url, pat) = RequireConnection();
        using var cts = TimeoutToken(ct);
        return await _client.ListProjectsAsync(url, pat, cts.Token);
    }

    public async Task<AdoIterationsResultDto> ListCloudIterationsAsync(string project, CancellationToken ct = default)
    {
        var (url, pat) = RequireConnection();
        using var cts = TimeoutToken(ct);
        return await _client.ListIterationsAsync(url, project, pat, cts.Token);
    }

    public async Task<AdoAssigneesResultDto> ListCloudAssigneesAsync(string project, CancellationToken ct = default)
    {
        var (url, pat) = RequireConnection();
        using var cts = TimeoutToken(ct);
        return await _client.ListAssigneesAsync(url, project, pat, cts.Token);
    }

    // ── ADO 项目 ───────────────────────────────────────────────────────────

    public IReadOnlyList<AdoProjectDto> ListProjects()
        => _store.QueryAdoProjects().Select(row => MapProject(row)).ToList();

    public AdoProjectDto? GetProject(string id)
    {
        var row = _store.GetAdoProject(id);
        return row is null ? null : MapProject(row);
    }

    public void SetProjectAutoFetch(string id, bool autoFetch)
        => _store.SetAdoProjectAutoFetch(id, autoFetch, NowUtc());

    public void RemoveProject(string id) => _store.SoftDeleteAdoProject(id, NowUtc());

    public async Task<AdoProjectSyncResultDto> AddProjectAsync(
        AdoProjectInput input,
        CancellationToken ct = default)
    {
        var name = (input.AdoProject ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw PlannerException.Validation("请选择要添加的 ADO 项目");
        }

        var existing = _store.FindAdoProjectByName(name, includeDeleted: true);
        if (existing is { DeletedAt: null })
        {
            return Failure($"ADO 项目「{name}」已经添加过了。");
        }

        var (url, pat) = RequireConnection();
        using var cts = TimeoutToken(ct);
        try
        {
            var options = new AdoFetchOptions
            {
                AssignedTo = string.IsNullOrWhiteSpace(input.AssignedTo) ? null : input.AssignedTo.Trim(),
                IterationPaths = input.IterationPaths,
                SkipClosed = input.SkipClosed,
            };
            var snapshot = await _client.FetchAsync(url, name, pat, options, cts.Token);
            var now = NowUtc();
            var row = existing ?? new AdoProjectRow
            {
                Id = "adop_" + Guid.NewGuid().ToString("N"),
                AdoProject = name,
                CreatedAt = now,
            };
            row.AdoProject = name;
            row.DisplayName = string.IsNullOrWhiteSpace(input.DisplayName) ? name : input.DisplayName.Trim();
            row.AssignedTo = NullIfEmpty(input.AssignedTo);
            row.IterationPathsJson = SerializePaths(input.IterationPaths);
            row.SkipClosed = input.SkipClosed;
            row.AutoFetch = input.AutoFetch;
            row.UpdatedAt = now;
            row.DeletedAt = null;
            if (existing is null)
            {
                _store.InsertAdoProject(row);
            }
            else
            {
                _store.UpdateAdoProject(row);
            }

            var warnings = new List<string>();
            var states = await SyncStatesCoreAsync(row, snapshot.WorkItems, warnings, cts.Token);
            var applied = _store.ApplyAdoSnapshot(row.Id, snapshot.WorkItems, NowUtc());
            var syncedAt = NowUtc();
            _store.TouchAdoProjectSync(row.Id, true, $"首次同步 {snapshot.WorkItems.Count} 条工作项", syncedAt);
            return new AdoProjectSyncResultDto
            {
                Ok = true,
                Message = $"已添加「{row.DisplayName}」，同步 {snapshot.WorkItems.Count} 条工作项。",
                ProjectId = row.Id,
                WorkItemsCreated = applied.Created,
                WorkItemsUpdated = applied.Updated,
                WorkItemsUnchanged = applied.Unchanged,
                StatesUpdated = states,
                SyncedAt = syncedAt,
                Warnings = warnings,
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Failure("连接 Azure DevOps 超时，项目未添加。");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Failure($"连不上 Azure DevOps：{ex.Message}");
        }
    }

    public async Task<AdoProjectSyncResultDto> SyncProjectAsync(
        string id,
        CancellationToken ct = default,
        bool notifyFailure = true)
    {
        var row = _store.GetAdoProject(id);
        if (row is null)
        {
            return Failure("ADO 项目不存在或已删除。");
        }

        using var cts = TimeoutToken(ct);
        try
        {
            var (url, pat) = RequireConnection();
            var options = new AdoFetchOptions
            {
                AssignedTo = row.AssignedTo,
                IterationPaths = DeserializePaths(row.IterationPathsJson),
                SkipClosed = row.SkipClosed,
            };
            var snapshot = await _client.FetchAsync(url, row.AdoProject, pat, options, cts.Token);
            var warnings = new List<string>();
            var states = await SyncStatesCoreAsync(row, snapshot.WorkItems, warnings, cts.Token);
            var applied = _store.ApplyAdoSnapshot(row.Id, snapshot.WorkItems, NowUtc());
            var syncedAt = NowUtc();
            _store.TouchAdoProjectSync(
                row.Id,
                true,
                $"同步 {snapshot.WorkItems.Count} 条工作项",
                syncedAt);
            return new AdoProjectSyncResultDto
            {
                Ok = true,
                Message = $"已同步「{row.DisplayName}」：新增 {applied.Created}、更新 {applied.Updated}、未变 {applied.Unchanged}。",
                ProjectId = row.Id,
                WorkItemsCreated = applied.Created,
                WorkItemsUpdated = applied.Updated,
                WorkItemsUnchanged = applied.Unchanged,
                StatesUpdated = states,
                SyncedAt = syncedAt,
                Warnings = warnings,
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var message = "连接 Azure DevOps 超时，继续使用本地数据。";
            _store.TouchAdoProjectSync(row.Id, false, message, NowUtc());
            if (notifyFailure)
            {
                AddFailureEvent(row.Id, null, "pull", message);
            }

            return Failure(message);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            var message = ex is PlannerException ? ex.Message : $"连不上 Azure DevOps：{ex.Message}，继续使用本地数据。";
            _store.TouchAdoProjectSync(row.Id, false, message, NowUtc());
            if (notifyFailure)
            {
                AddFailureEvent(row.Id, null, "pull", message);
            }

            return Failure(message);
        }
    }

    // ── ADO 工作项 ─────────────────────────────────────────────────────────

    public IReadOnlyList<AdoWorkItemDto> QueryWorkItems(AdoWorkItemQuery query)
        => _store.QueryAdoWorkItems(
                query.ProjectId,
                query.State,
                query.Type,
                query.Search,
                query.Limit)
            .Select(MapWorkItem)
            .ToList();

    public AdoWorkItemDto? GetWorkItem(string id)
    {
        var row = _store.GetAdoWorkItem(id);
        return row is null ? null : MapWorkItem(row);
    }

    public IReadOnlyList<AdoStateDto> GetStates(string projectId, string workItemType)
        => _store.QueryAdoStates(projectId, workItemType)
            .Select(row => new AdoStateDto
            {
                Name = row.Name,
                Category = row.Category,
                Color = row.Color,
                Sort = row.Sort,
            })
            .ToList();

    /// <summary>
    /// 在线刷新某个工作项类型的状态目录；断网/超时直接用本地缓存，不阻塞详情。
    /// </summary>
    public async Task<IReadOnlyList<AdoStateDto>> RefreshStatesAsync(
        string projectId,
        string workItemType,
        CancellationToken ct = default)
    {
        var project = _store.GetAdoProject(projectId);
        if (project is null)
        {
            return GetStates(projectId, workItemType);
        }

        try
        {
            var (url, pat) = RequireConnection();
            using var cts = TimeoutToken(ct);
            var result = await _client.FetchStatesAsync(url, pat, project.AdoProject, workItemType, cts.Token);
            if (result.Ok && result.States.Count > 0)
            {
                _store.ReplaceAdoStates(projectId, workItemType, result.States, NowUtc());
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            // 离线优先：保留缓存，详情仍可切换已有状态。
        }

        return GetStates(projectId, workItemType);
    }

    public async Task<AdoWorkItemStateResultDto> RefreshWorkItemAsync(string id, CancellationToken ct = default)
    {
        var row = _store.GetAdoWorkItem(id);
        if (row is null)
        {
            return WorkItemFailure("工作项不存在或已删除。");
        }

        using var cts = TimeoutToken(ct);
        try
        {
            var (url, pat) = RequireConnection();
            var item = await _client.FetchWorkItemAsync(url, pat, ParseId(row.ExternalId), cts.Token);
            if (item is null)
            {
                return WorkItemFailure("云端找不到这条工作项，可能已被删除。");
            }

            _store.ApplyAdoWorkItem(row.AdoProjectId, item, NowUtc());
            var saved = _store.GetAdoWorkItem(row.Id);
            return new AdoWorkItemStateResultDto
            {
                Ok = true,
                Message = "已从云端刷新。",
                WorkItem = saved is null ? item : MapWorkItem(saved),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return WorkItemFailure("刷新超时，继续使用本地数据。");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            return WorkItemFailure(ex is PlannerException ? ex.Message : $"连不上 Azure DevOps：{ex.Message}，继续使用本地数据。");
        }
    }

    public async Task<AdoWorkItemStateResultDto> ChangeStateAsync(
        string id,
        string state,
        CancellationToken ct = default)
    {
        var row = _store.GetAdoWorkItem(id);
        if (row is null)
        {
            return WorkItemFailure("工作项不存在或已删除。");
        }

        var allowed = _store.QueryAdoStates(row.AdoProjectId, row.Type);
        if (allowed.Count > 0 && !allowed.Any(x => string.Equals(x.Name, state, StringComparison.OrdinalIgnoreCase)))
        {
            return WorkItemFailure($"状态「{state}」不是云端允许的状态，请刷新后重试。");
        }

        using var cts = TimeoutToken(ct);
        try
        {
            var (url, pat) = RequireConnection();
            var latest = await _client.FetchWorkItemAsync(url, pat, ParseId(row.ExternalId), cts.Token);
            if (latest is null)
            {
                return WorkItemFailure("云端找不到这条工作项，可能已被删除。");
            }

            var result = await _client.UpdateWorkItemStateAsync(
                url, pat, ParseId(row.ExternalId), state, latest.Rev, cts.Token);
            if (result.Ok)
            {
                var rev = result.ExternalRev ?? latest.Rev;
                _store.CompleteAdoStatePush(row.Id, state, rev, NowUtc());
                var saved = _store.GetAdoWorkItem(row.Id) ?? row;
                var updated = WithState(MapWorkItem(saved), state, rev);
                return new AdoWorkItemStateResultDto
                {
                    Ok = true,
                    Message = result.Message,
                    WorkItem = updated,
                };
            }

            if (result.Message.Contains("rev", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("刷新", StringComparison.Ordinal))
            {
                _store.QueueAdoState(row.Id, state, result.Message, NowUtc());
                return new AdoWorkItemStateResultDto
                {
                    Ok = false,
                    Queued = true,
                    Message = $"{result.Message} 已加入后台队列，联网后自动重试。",
                    WorkItem = WithPending(MapWorkItem(row), state, result.Message),
                };
            }

            return WorkItemFailure(result.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return QueueState(row, state, "连接 Azure DevOps 超时");
        }
        catch (PlannerException ex) when (ex.Code == ErrorCodes.AdoUnavailable)
        {
            return QueueState(row, state, ex.Message);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return QueueState(row, state, $"连不上 Azure DevOps：{ex.Message}");
        }
        catch (PlannerException ex)
        {
            return WorkItemFailure(ex.Message);
        }
    }

    /// <summary>后台队列：把到期的状态回写逐条推送；单条失败按 1/5/15 分钟重试，三次后标记失败。</summary>
    public async Task<int> PushDueStatesAsync(CancellationToken ct = default)
    {
        var due = _store.ListDueAdoStatePushes(NowUtc());
        var processed = 0;
        foreach (var row in due)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }

            processed++;
            await PushOneAsync(row, ct);
        }

        return processed;
    }

    public IReadOnlyList<AdoSyncNoticeDto> CollectNotices()
        => _store.ListUnnotifiedAdoSyncEvents()
            .Select(row => new AdoSyncNoticeDto
            {
                Id = row.Id,
                Title = row.Direction == "push" ? "ADO 状态回写失败" : "ADO 自动获取失败",
                Message = row.Message ?? "未知错误",
                WorkItemId = row.AdoWorkItemId,
                ProjectId = row.AdoProjectId,
                CreatedAt = ToOffset(row.CreatedAt) ?? DateTimeOffset.UtcNow,
            })
            .ToList();

    public void MarkNoticesNotified(IReadOnlyList<AdoSyncNoticeDto> notices)
        => _store.MarkAdoSyncEventsNotified(notices.Select(x => x.Id).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray()!);

    public IReadOnlyList<AdoSyncNoticeDto> ListWorkItemNotices(string workItemId)
        => _store.ListAdoSyncEvents(workItemId)
            .Select(row => new AdoSyncNoticeDto
            {
                Title = row.Ok ? "同步成功" : "同步失败",
                Message = row.Message ?? string.Empty,
                WorkItemId = row.AdoWorkItemId,
                ProjectId = row.AdoProjectId,
                CreatedAt = ToOffset(row.CreatedAt) ?? DateTimeOffset.UtcNow,
            })
            .ToList();

    /// <summary>清理 v0.10 及以前写入本地表的 ADO 镜像（软删，7 天可恢复）。</summary>
    public LegacyAdoCleanupResult CleanupLegacyMirror()
    {
        var result = _store.SoftDeleteLegacyAdoMirror(NowUtc());
        _store.DeleteSettingsByPrefix("ado.bind.");
        return result;
    }

    // ── 内部 ───────────────────────────────────────────────────────────────

    private async Task<int> SyncStatesCoreAsync(
        AdoProjectRow project,
        IReadOnlyList<AdoWorkItemDto> items,
        List<string> warnings,
        CancellationToken ct)
    {
        var updated = 0;
        var types = items.Select(x => x.Type)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var type in types)
        {
            try
            {
                var result = await _client.FetchStatesAsync(
                    RequireConnection().Url, RequireConnection().Pat, project.AdoProject, type, ct);
                if (result.Ok && result.States.Count > 0)
                {
                    _store.ReplaceAdoStates(project.Id, type, result.States, NowUtc());
                    updated++;
                }
                else if (!result.Ok)
                {
                    warnings.Add($"{type} 状态读取失败：{result.Message}");
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
            {
                warnings.Add($"{type} 状态读取失败：{ex.Message}");
            }
        }

        return updated;
    }

    private async Task PushOneAsync(AdoWorkItemRow row, CancellationToken ct)
    {
        var project = _store.GetAdoProject(row.AdoProjectId);
        var state = row.PendingState;
        if (project is null || string.IsNullOrWhiteSpace(state))
        {
            _store.MarkAdoStateAttempt(row.Id, row.SyncAttempts + 1, null, "ADO 项目已删除", true, NowUtc());
            return;
        }

        var attempts = row.SyncAttempts + 1;
        try
        {
            var (url, pat) = RequireConnection();
            using var cts = TimeoutToken(ct);
            var latest = await _client.FetchWorkItemAsync(url, pat, ParseId(row.ExternalId), cts.Token);
            if (latest is null)
            {
                PermanentFailure(row, project.Id, attempts, "云端找不到这条工作项");
                return;
            }

            var allowed = _store.QueryAdoStates(row.AdoProjectId, row.Type);
            if (allowed.Count > 0 && !allowed.Any(x => string.Equals(x.Name, state, StringComparison.OrdinalIgnoreCase)))
            {
                PermanentFailure(row, project.Id, attempts, $"状态「{state}」已不在云端允许列表里");
                return;
            }

            var result = await _client.UpdateWorkItemStateAsync(
                url, pat, ParseId(row.ExternalId), state, latest.Rev, cts.Token);
            if (result.Ok)
            {
                _store.CompleteAdoStatePush(row.Id, state, result.ExternalRev ?? latest.Rev, NowUtc());
                return;
            }

            if (attempts >= 3)
            {
                PermanentFailure(row, project.Id, attempts, result.Message);
                return;
            }

            RetryLater(row, attempts, result.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            if (attempts >= 3)
            {
                PermanentFailure(row, project.Id, attempts, "连接 Azure DevOps 超时");
            }
            else
            {
                RetryLater(row, attempts, "连接 Azure DevOps 超时");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            if (attempts >= 3)
            {
                PermanentFailure(row, project.Id, attempts, ex.Message);
            }
            else
            {
                RetryLater(row, attempts, ex.Message);
            }
        }
    }

    private void RetryLater(AdoWorkItemRow row, int attempts, string error)
    {
        var minutes = attempts switch { 1 => 1, 2 => 5, _ => 15 };
        _store.MarkAdoStateAttempt(
            row.Id,
            attempts,
            NowUtc().AddMinutes(minutes),
            error,
            permanent: false,
            NowUtc());
    }

    private void PermanentFailure(AdoWorkItemRow row, string projectId, int attempts, string error)
    {
        _store.MarkAdoStateAttempt(row.Id, attempts, null, error, permanent: true, NowUtc());
        AddFailureEvent(projectId, row.Id, "push", error);
    }

    private AdoWorkItemStateResultDto QueueState(AdoWorkItemRow row, string state, string error)
    {
        _store.QueueAdoState(row.Id, state, error, NowUtc());
        return new AdoWorkItemStateResultDto
        {
            Ok = false,
            Queued = true,
            Message = $"{error}；已加入后台队列，联网后自动重试。",
            WorkItem = WithPending(MapWorkItem(row), state, error),
        };
    }

    private void AddFailureEvent(string? projectId, string? workItemId, string direction, string message)
        => _store.AddAdoSyncEvent(new AdoSyncEventRow
        {
            Id = "adse_" + Guid.NewGuid().ToString("N"),
            AdoProjectId = projectId,
            AdoWorkItemId = workItemId,
            Direction = direction,
            Ok = false,
            Message = message,
            Notified = false,
            CreatedAt = NowUtc(),
        });

    private (string Url, string Pat) RequireConnection()
    {
        var connection = GetConnection();
        var pat = GetPat();
        if (!connection.Enabled)
        {
            throw new PlannerException(ErrorCodes.AdoNotConfigured, "Azure DevOps 未启用", "到「设置 → Azure DevOps」打开开关");
        }

        if (string.IsNullOrWhiteSpace(connection.CollectionUrl) || string.IsNullOrWhiteSpace(pat))
        {
            throw new PlannerException(
                ErrorCodes.AdoNotConfigured,
                "Azure DevOps 连接未配置完整（集合地址 / PAT）",
                "到「设置 → Azure DevOps」填好后重试");
        }

        return (connection.CollectionUrl, pat);
    }

    private CancellationTokenSource TimeoutToken(CancellationToken ct)
    {
        var seconds = GetAutoFetchSettings().TimeoutSeconds;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(seconds));
        return cts;
    }

    private AdoProjectDto MapProject(AdoProjectRow row) => new()
    {
        Id = row.Id,
        AdoProject = row.AdoProject,
        DisplayName = row.DisplayName,
        AssignedTo = row.AssignedTo,
        IterationPaths = DeserializePaths(row.IterationPathsJson),
        SkipClosed = row.SkipClosed,
        AutoFetch = row.AutoFetch,
        LastSyncAt = ToOffset(row.LastSyncAt),
        LastSyncOk = row.LastSyncOk,
        LastSyncMessage = row.LastSyncMessage,
        WorkItemCount = _store.CountAdoWorkItems(row.Id),
        StateCount = _store.CountAdoStates(row.Id),
        CreatedAt = ToOffset(row.CreatedAt) ?? DateTimeOffset.UtcNow,
    };

    private static AdoWorkItemDto WithState(AdoWorkItemDto item, string state, int rev) => new()
    {
        Id = item.Id,
        ExternalId = item.ExternalId,
        Rev = rev,
        Title = item.Title,
        Notes = item.Notes,
        Type = item.Type,
        State = state,
        Reason = item.Reason,
        ProjectName = item.ProjectName,
        AdoPriority = item.AdoPriority,
        IterationPath = item.IterationPath,
        AssignedTo = item.AssignedTo,
        Tags = item.Tags,
        ParentExternalId = item.ParentExternalId,
        ChangedAt = item.ChangedAt,
        Url = item.Url,
        LastFetchedAt = DateTimeOffset.UtcNow,
    };

    private static AdoWorkItemDto WithPending(AdoWorkItemDto item, string state, string error) => new()
    {
        Id = item.Id,
        ExternalId = item.ExternalId,
        Rev = item.Rev,
        Title = item.Title,
        Notes = item.Notes,
        Type = item.Type,
        State = state,
        Reason = item.Reason,
        ProjectName = item.ProjectName,
        AdoPriority = item.AdoPriority,
        IterationPath = item.IterationPath,
        AssignedTo = item.AssignedTo,
        Tags = item.Tags,
        ParentExternalId = item.ParentExternalId,
        ChangedAt = item.ChangedAt,
        Url = item.Url,
        SyncState = "pending",
        PendingState = state,
        SyncError = error,
        SyncAttempts = item.SyncAttempts,
        LastFetchedAt = item.LastFetchedAt,
    };

    private static AdoWorkItemDto MapWorkItem(AdoWorkItemRow row) => new()
    {
        Id = row.Id,
        ExternalId = row.ExternalId,
        Rev = row.Rev,
        Title = row.Title,
        Notes = row.Notes,
        Type = row.Type,
        State = row.State,
        Reason = row.Reason,
        AdoPriority = row.Priority,
        IterationPath = row.IterationPath,
        AssignedTo = row.AssignedTo,
        Tags = row.Tags,
        ParentExternalId = row.ParentExternalId,
        ChangedAt = ToOffset(row.ChangedAt),
        Url = row.Url ?? string.Empty,
        SyncState = row.SyncState,
        PendingState = row.PendingState,
        SyncError = row.SyncError,
        SyncAttempts = row.SyncAttempts,
        LastFetchedAt = ToOffset(row.LastFetchedAt),
    };

    private static AdoProjectSyncResultDto Failure(string message) => new()
    {
        Ok = false,
        Message = message,
        SyncedAt = DateTimeOffset.UtcNow,
    };

    private static AdoWorkItemStateResultDto WorkItemFailure(string message) => new()
    {
        Ok = false,
        Message = message,
    };

    private static long ParseId(string externalId)
        => long.TryParse(externalId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw PlannerException.Validation($"ADO 工作项编号不合法：{externalId}");

    private static string? Setting(IReadOnlyDictionary<string, string> settings, string key)
        => settings.TryGetValue(key, out var value) ? value : null;

    private static int ParseInt(string? raw, int fallback)
        => int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;

    private static DateTime NowUtc() => DateTime.UtcNow;

    private static DateTimeOffset? ToOffset(DateTime? value)
        => value is null ? null : new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string SerializePaths(IReadOnlyList<string> paths)
        => string.Join('\n', paths.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));

    private static IReadOnlyList<string> DeserializePaths(string? json)
        => string.IsNullOrWhiteSpace(json)
            ? []
            : json.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
