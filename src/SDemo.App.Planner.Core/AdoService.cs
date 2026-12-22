using System.Globalization;
using SDemo.App.Planner.Contracts;
using SDemo.App.Planner.Storage;

namespace SDemo.App.Planner.Core;

/// <summary>
/// ADO 独立云端目录服务：连接设置、云端项目 / 迭代 / 工作项 / 动态状态、持续刷新与云端写入
/// （改状态、编辑字段、上传附件）。不写本地 <c>project</c> / <c>todo</c>；写入只在云端成功后
/// 更新本地缓存，失败不乐观改缓存；连不上云端时把项目标记为断开连接。
/// </summary>
public sealed class AdoService
{
    private const string EnabledKey = "ado.enabled";
    private const string CollectionKey = "ado.collectionUrl";
    private const string PatKey = "ado.pat";
    private const string AutoEnabledKey = "ado.autoFetch.enabled";
    private const string AutoIntervalKey = "ado.autoFetch.intervalMinutes";
    private const string AutoTimeoutKey = "ado.autoFetch.timeoutSeconds";
    private const string NotifyUpdatesKey = "ado.notifyUpdates";

    private readonly PlannerStore _store;
    private readonly AdoClient _client;

    public AdoService(PlannerStore store, AdoClient client)
    {
        _store = store;
        _client = client;
    }

    /// <summary>云端目录或连接状态变化；后台刷新完成后由页面订阅并重绘。</summary>
    public event EventHandler? Changed;

    private void NotifyChanged()
    {
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            // 订阅方异常不影响同步。
        }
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
        var connection = GetConnection();
        if (!connection.Enabled || string.IsNullOrWhiteSpace(connection.CollectionUrl) || !connection.HasPat)
        {
            _store.SetAllAdoProjectsConnection(
                false,
                "断开连接：Azure DevOps 未启用或连接未配置完整",
                NowUtc());
        }

        NotifyChanged();
        return connection;
    }

    public AdoAutoFetchSettingsDto GetAutoFetchSettings()
    {
        var settings = _store.GetSettings("ado.");
        var interval = ParseInt(Setting(settings, AutoIntervalKey), 5);
        var timeout = ParseInt(Setting(settings, AutoTimeoutKey), 8);
        return new AdoAutoFetchSettingsDto
        {
            // ADO 内容必须随时与云端一致：自动刷新始终开启，不再提供总开关。
            Enabled = true,
            IntervalMinutes = Math.Clamp(interval, 1, 120),
            TimeoutSeconds = Math.Clamp(timeout, 3, 60),
            NotifyUpdates = Setting(settings, NotifyUpdatesKey) != "false",
        };
    }

    public AdoAutoFetchSettingsDto SaveAutoFetchSettings(AdoAutoFetchSettingsDto input)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [AutoEnabledKey] = "true",
            [AutoIntervalKey] = Math.Clamp(input.IntervalMinutes, 1, 120).ToString(CultureInfo.InvariantCulture),
            [AutoTimeoutKey] = Math.Clamp(input.TimeoutSeconds, 3, 60).ToString(CultureInfo.InvariantCulture),
            [NotifyUpdatesKey] = input.NotifyUpdates ? "true" : "false",
        };
        _store.SetSettings(values, NowUtc());
        return GetAutoFetchSettings();
    }

    internal string? GetPat() => _store.GetSetting(PatKey);

    public async Task<AdoConnectionTestDto> TestConnectionAsync(CancellationToken ct = default)
    {
        var (url, pat) = RequireConnection();
        using var cts = TimeoutToken(ct);
        var result = await _client.TestConnectionAsync(url, pat, cts.Token);
        if (result.Ok)
        {
            _store.SetAllAdoProjectsConnection(true, null, NowUtc());
        }
        else
        {
            _store.SetAllAdoProjectsConnection(false, DisconnectMessage(result.Message), NowUtc());
        }

        NotifyChanged();
        return result;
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

    public void RemoveProject(string id)
    {
        _store.SoftDeleteAdoProject(id, NowUtc());
        NotifyChanged();
    }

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
            row.AutoFetch = true;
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
            var applied = _store.ApplyAdoSnapshot(row.Id, snapshot.WorkItems, snapshot.Iterations, NowUtc());
            var syncedAt = NowUtc();
            _store.TouchAdoProjectSync(row.Id, true, $"首次同步 {snapshot.WorkItems.Count} 条工作项", syncedAt);
            NotifyChanged();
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
        bool notifyFailure = true,
        bool notifyUpdates = true)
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
            var applied = _store.ApplyAdoSnapshot(row.Id, snapshot.WorkItems, snapshot.Iterations, NowUtc());
            var syncedAt = NowUtc();
            _store.TouchAdoProjectSync(
                row.Id,
                true,
                $"已连接 · 同步 {snapshot.WorkItems.Count} 条工作项",
                syncedAt);
            if (notifyUpdates
                && GetAutoFetchSettings().NotifyUpdates
                && (applied.Created > 0 || applied.Updated > 0))
            {
                AddUpdateEvent(row.Id, row.DisplayName, applied.Created, applied.Updated);
            }

            NotifyChanged();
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
            var message = DisconnectMessage("连接 Azure DevOps 超时");
            _store.TouchAdoProjectSync(row.Id, false, message, NowUtc());
            if (notifyFailure)
            {
                AddFailureEvent(row.Id, null, "pull", message);
            }

            NotifyChanged();
            return Failure(message);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            var reason = ex is PlannerException ? ex.Message : $"连不上 Azure DevOps：{ex.Message}";
            var message = DisconnectMessage(reason);
            _store.TouchAdoProjectSync(row.Id, false, message, NowUtc());
            if (notifyFailure)
            {
                AddFailureEvent(row.Id, null, "pull", message);
            }

            NotifyChanged();
            return Failure(message);
        }
    }

    /// <summary>读取已从云端同步下来的迭代目录（按云端树顺序）。</summary>
    public IReadOnlyList<AdoIterationDto> GetIterations(string projectId)
        => _store.QueryAdoIterations(projectId)
            .Select(row => new AdoIterationDto
            {
                ExternalId = row.ExternalId,
                Path = row.Path,
                ParentPath = row.ParentPath,
                Name = row.Name,
                StartAt = ToOffset(row.StartAt),
                EndAt = ToOffset(row.EndAt),
            })
            .ToList();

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
            // 端点失败时保留状态目录缓存，详情仍可展示。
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
                var missing = "云端找不到这条工作项，可能已被删除。";
                _store.SetAdoProjectConnection(row.AdoProjectId, true, missing, NowUtc());
                NotifyChanged();
                return WorkItemFailure(missing);
            }

            _store.ApplyAdoWorkItem(row.AdoProjectId, item, NowUtc());
            _store.SetAdoProjectConnection(row.AdoProjectId, true, null, NowUtc());
            NotifyChanged();
            var saved = _store.GetAdoWorkItem(row.Id);
            return new AdoWorkItemStateResultDto
            {
                Ok = true,
                Message = "已从云端刷新。",
                WorkItem = saved is null ? item : WithId(item, saved),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return MarkDisconnectedFailure(row, "连接 Azure DevOps 超时");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            return MarkDisconnectedFailure(row, ex is PlannerException ? ex.Message : $"连不上 Azure DevOps：{ex.Message}");
        }
    }

    /// <summary>把云端状态写回 ADO：先 GET 最新 rev，再 PATCH System.State；只有成功后才改缓存。</summary>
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

        var target = (state ?? string.Empty).Trim();
        if (target.Length == 0)
        {
            return WorkItemFailure("请选择要写入云端的云端状态。");
        }

        var allowed = _store.QueryAdoStates(row.AdoProjectId, row.Type);
        if (allowed.Count > 0 && !allowed.Any(x => string.Equals(x.Name, target, StringComparison.OrdinalIgnoreCase)))
        {
            return WorkItemFailure($"状态「{target}」不是云端允许的状态，请刷新后重试。");
        }

        using var cts = TimeoutToken(ct);
        try
        {
            var (url, pat) = RequireConnection();
            var latest = await _client.FetchWorkItemAsync(url, pat, ParseId(row.ExternalId), cts.Token);
            if (latest is null)
            {
                var missing = "云端找不到这条工作项，可能已被删除。";
                _store.SetAdoProjectConnection(row.AdoProjectId, true, missing, NowUtc());
                NotifyChanged();
                return WorkItemFailure(missing);
            }

            var result = await _client.UpdateWorkItemStateAsync(
                url, pat, ParseId(row.ExternalId), target, latest.Rev, cts.Token);
            if (!result.Ok)
            {
                // 云端明确拒绝（400/409）：连接正常，不做本地乐观修改。
                _store.SetAdoProjectConnection(row.AdoProjectId, true, null, NowUtc());
                NotifyChanged();
                return WorkItemFailure(result.Message);
            }

            var rev = ResolveRev(result.ExternalRev, latest.Rev);
            var written = CopyWorkItem(latest, rev, latest.Title, latest.Notes, latest.Reason,
                latest.AssignedTo, latest.IterationPath, latest.AdoPriority, latest.Tags, target);
            _store.ApplyAdoWorkItem(row.AdoProjectId, written, NowUtc());
            _store.SetAdoProjectConnection(row.AdoProjectId, true, null, NowUtc());
            NotifyChanged();
            var saved = _store.GetAdoWorkItem(row.Id) ?? row;
            return new AdoWorkItemStateResultDto
            {
                Ok = true,
                Message = result.Message,
                WorkItem = WithId(written, saved),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return MarkDisconnectedFailure(row, "连接 Azure DevOps 超时");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            return MarkDisconnectedFailure(row, ex is PlannerException ? ex.Message : $"连不上 Azure DevOps：{ex.Message}");
        }
    }

    /// <summary>
    /// 把标题 / 说明 / 优先级 / 指派 / 迭代 / 标签写回 ADO：只 PATCH 相对缓存实际变化的字段，
    /// 带最新 rev；写入成功后才更新本地缓存，失败不改缓存。
    /// </summary>
    public async Task<AdoWorkItemStateResultDto> UpdateWorkItemAsync(
        string id,
        AdoWorkItemEditInput input,
        CancellationToken ct = default)
    {
        var row = _store.GetAdoWorkItem(id);
        if (row is null)
        {
            return WorkItemFailure("工作项不存在或已删除。");
        }

        var title = (input.Title ?? string.Empty).Trim();
        if (title.Length == 0)
        {
            return WorkItemFailure("标题不能为空。");
        }

        if (title.Length > PlannerConstants.AdoMaxTitleChars)
        {
            return WorkItemFailure($"标题不能超过 {PlannerConstants.AdoMaxTitleChars} 个字符。");
        }

        if (input.AdoPriority is < 1 or > 4)
        {
            return WorkItemFailure("优先级必须是 1–4。");
        }

        var notes = NormalizeOptional(input.Notes);
        var assignedTo = NormalizeOptional(input.AssignedTo);
        var iterationPath = NormalizeOptional(input.IterationPath) is { } rawIteration
            ? AdoMapper.NormalizePath(rawIteration)
            : null;
        if (iterationPath is not null && iterationPath.Length == 0)
        {
            iterationPath = null;
        }

        var tags = NormalizeOptional(input.Tags);
        var current = MapWorkItem(row);
        var desiredPriority = input.AdoPriority ?? current.AdoPriority ?? 2;

        var titleChanged = !string.Equals(title, current.Title, StringComparison.Ordinal);
        var notesChanged = !string.Equals(notes ?? string.Empty, current.Notes ?? string.Empty, StringComparison.Ordinal);
        var priorityChanged = desiredPriority != (current.AdoPriority ?? 2);
        var assignedChanged = !string.Equals(assignedTo, current.AssignedTo, StringComparison.Ordinal);
        var iterationChanged = !string.Equals(iterationPath, current.IterationPath, StringComparison.Ordinal);
        var tagsChanged = !string.Equals(tags, current.Tags, StringComparison.Ordinal);

        var changes = new List<AdoFieldUpdate>();
        if (titleChanged)
        {
            changes.Add(new AdoFieldUpdate("System.Title", title));
        }

        if (notesChanged)
        {
            changes.Add(new AdoFieldUpdate("System.Description", AdoMapper.ToAdoHtml(notes)));
        }

        if (priorityChanged)
        {
            changes.Add(new AdoFieldUpdate("Microsoft.VSTS.Common.Priority", desiredPriority));
        }

        if (assignedChanged)
        {
            changes.Add(assignedTo is null
                ? new AdoFieldUpdate("System.AssignedTo", null, Remove: true)
                : new AdoFieldUpdate("System.AssignedTo", assignedTo));
        }

        if (iterationChanged)
        {
            changes.Add(iterationPath is null
                ? new AdoFieldUpdate("System.IterationPath", null, Remove: true)
                : new AdoFieldUpdate("System.IterationPath", iterationPath));
        }

        if (tagsChanged)
        {
            changes.Add(tags is null
                ? new AdoFieldUpdate("System.Tags", null, Remove: true)
                : new AdoFieldUpdate("System.Tags", tags));
        }

        if (changes.Count == 0)
        {
            return new AdoWorkItemStateResultDto
            {
                Ok = true,
                Message = "没有需要保存的修改。",
                WorkItem = current,
            };
        }

        using var cts = TimeoutToken(ct);
        try
        {
            var (url, pat) = RequireConnection();
            var latest = await _client.FetchWorkItemAsync(url, pat, ParseId(row.ExternalId), cts.Token);
            if (latest is null)
            {
                var missing = "云端找不到这条工作项，可能已被删除。";
                _store.SetAdoProjectConnection(row.AdoProjectId, true, missing, NowUtc());
                NotifyChanged();
                return WorkItemFailure(missing);
            }

            var result = await _client.UpdateWorkItemFieldsAsync(
                url, pat, ParseId(row.ExternalId), changes, latest.Rev, cts.Token);
            if (!result.Ok)
            {
                _store.SetAdoProjectConnection(row.AdoProjectId, true, null, NowUtc());
                NotifyChanged();
                return WorkItemFailure(result.Message);
            }

            var rev = ResolveRev(result.ExternalRev, latest.Rev);
            var written = CopyWorkItem(
                latest,
                rev,
                titleChanged ? title : latest.Title,
                notesChanged ? notes : latest.Notes,
                latest.Reason,
                assignedChanged ? assignedTo : latest.AssignedTo,
                iterationChanged ? iterationPath : latest.IterationPath,
                priorityChanged ? desiredPriority : latest.AdoPriority,
                tagsChanged ? tags : latest.Tags,
                latest.State);
            _store.ApplyAdoWorkItem(row.AdoProjectId, written, NowUtc());
            _store.SetAdoProjectConnection(row.AdoProjectId, true, null, NowUtc());
            NotifyChanged();
            var saved = _store.GetAdoWorkItem(row.Id) ?? row;
            return new AdoWorkItemStateResultDto
            {
                Ok = true,
                Message = result.Message,
                WorkItem = WithId(written, saved),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return MarkDisconnectedFailure(row, "连接 Azure DevOps 超时");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            return MarkDisconnectedFailure(row, ex is PlannerException ? ex.Message : $"连不上 Azure DevOps：{ex.Message}");
        }
    }

    /// <summary>上传附件到云端工作项：POST 附件二进制 → PATCH AttachedFile 关系；成功后缓存推进 rev。</summary>
    public async Task<AdoWorkItemStateResultDto> UploadAttachmentAsync(
        string id,
        string fileName,
        byte[] content,
        CancellationToken ct = default)
    {
        var row = _store.GetAdoWorkItem(id);
        if (row is null)
        {
            return WorkItemFailure("工作项不存在或已删除。");
        }

        var cleanName = Path.GetFileName((fileName ?? string.Empty).Trim());
        if (cleanName.Length == 0)
        {
            return WorkItemFailure("附件文件名不能为空。");
        }

        if (content.Length == 0)
        {
            return WorkItemFailure("不能上传空文件。");
        }

        if (content.Length > PlannerConstants.MaxAttachmentBytes)
        {
            var maxMb = (int)(PlannerConstants.MaxAttachmentBytes / (1024 * 1024));
            return WorkItemFailure($"单个附件不能超过 {maxMb} MB。");
        }

        using var cts = TimeoutToken(ct, minSeconds: 60);
        try
        {
            var (url, pat) = RequireConnection();
            var latest = await _client.FetchWorkItemAsync(url, pat, ParseId(row.ExternalId), cts.Token);
            if (latest is null)
            {
                var missing = "云端找不到这条工作项，可能已被删除。";
                _store.SetAdoProjectConnection(row.AdoProjectId, true, missing, NowUtc());
                NotifyChanged();
                return WorkItemFailure(missing);
            }

            var result = await _client.UploadAttachmentAsync(
                url, pat, ParseId(row.ExternalId), cleanName, content, latest.Rev, cts.Token);
            if (!result.Ok)
            {
                _store.SetAdoProjectConnection(row.AdoProjectId, true, null, NowUtc());
                NotifyChanged();
                return WorkItemFailure(result.Message);
            }

            var rev = ResolveRev(result.ExternalRev, latest.Rev);
            var written = CopyWorkItem(latest, rev, latest.Title, latest.Notes, latest.Reason,
                latest.AssignedTo, latest.IterationPath, latest.AdoPriority, latest.Tags, latest.State);
            _store.ApplyAdoWorkItem(row.AdoProjectId, written, NowUtc());
            _store.SetAdoProjectConnection(row.AdoProjectId, true, null, NowUtc());

            // 写成功后重新 GET 一次带 relations 的详情；失败不影响上传成功，只返回已知字段。
            AdoWorkItemDto resultItem = written;
            try
            {
                var refreshed = await _client.FetchWorkItemAsync(url, pat, ParseId(row.ExternalId), cts.Token);
                if (refreshed is not null)
                {
                    _store.ApplyAdoWorkItem(row.AdoProjectId, refreshed, NowUtc());
                    resultItem = refreshed;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or PlannerException)
            {
                // 上传已成功；附件列表可在用户点刷新时再更新。
            }

            NotifyChanged();
            var saved = _store.GetAdoWorkItem(row.Id) ?? row;
            return new AdoWorkItemStateResultDto
            {
                Ok = true,
                Message = result.Message,
                WorkItem = WithId(resultItem, saved),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return MarkDisconnectedFailure(row, "连接 Azure DevOps 超时");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PlannerException)
        {
            return MarkDisconnectedFailure(row, ex is PlannerException ? ex.Message : $"连不上 Azure DevOps：{ex.Message}");
        }
    }

    private AdoWorkItemStateResultDto MarkDisconnectedFailure(AdoWorkItemRow row, string reason)
    {
        var message = DisconnectMessage(reason);
        _store.SetAdoProjectConnection(row.AdoProjectId, false, message, NowUtc());
        NotifyChanged();
        return WorkItemFailure(message);
    }

    public IReadOnlyList<AdoSyncNoticeDto> CollectNotices()
        => _store.ListUnnotifiedAdoSyncEvents()
            .Select(row => new AdoSyncNoticeDto
            {
                Id = row.Id,
                Title = row.Direction == "update"
                    ? "ADO 云端有更新"
                    : row.Direction == "push" ? "ADO 状态回写失败" : "ADO 自动获取失败",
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

    private static string DisconnectMessage(string reason)
        => reason.StartsWith("断开连接", StringComparison.Ordinal) ? reason : $"断开连接：{reason}";

    private static int ResolveRev(int? returned, int current) =>
        returned is > 0 ? returned.Value : current + 1;

    private void AddUpdateEvent(string projectId, string displayName, int created, int updated)
        => _store.AddAdoSyncEvent(new AdoSyncEventRow
        {
            Id = "adse_" + Guid.NewGuid().ToString("N"),
            AdoProjectId = projectId,
            Direction = "update",
            Ok = true,
            Message = $"「{displayName}」新增 {created} 条、变更 {updated} 条工作项",
            Notified = false,
            CreatedAt = NowUtc(),
        });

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

    private CancellationTokenSource TimeoutToken(CancellationToken ct, int minSeconds = 0)
    {
        var seconds = Math.Max(GetAutoFetchSettings().TimeoutSeconds, minSeconds);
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
        IsConnected = row.LastSyncOk,
        LastSyncMessage = row.LastSyncMessage,
        WorkItemCount = _store.CountAdoWorkItems(row.Id),
        IterationCount = _store.CountAdoIterations(row.Id),
        StateCount = _store.CountAdoStates(row.Id),
        CreatedAt = ToOffset(row.CreatedAt) ?? DateTimeOffset.UtcNow,
    };

    private static AdoWorkItemDto CopyWorkItem(
        AdoWorkItemDto item,
        int rev,
        string title,
        string? notes,
        string? reason,
        string? assignedTo,
        string? iterationPath,
        int? priority,
        string? tags,
        string state) => new()
    {
        Id = item.Id,
        ExternalId = item.ExternalId,
        Rev = rev,
        Title = title,
        Notes = notes,
        Type = item.Type,
        State = state,
        Reason = reason,
        ProjectName = item.ProjectName,
        AdoPriority = priority,
        IterationPath = iterationPath,
        AssignedTo = assignedTo,
        Tags = tags,
        ParentExternalId = item.ParentExternalId,
        ChangedAt = item.ChangedAt,
        Url = item.Url,
        Attachments = item.Attachments,
        LastFetchedAt = item.LastFetchedAt,
    };

    private static AdoWorkItemDto WithId(AdoWorkItemDto item, AdoWorkItemRow row) => new()
    {
        Id = row.Id,
        ExternalId = item.ExternalId,
        Rev = item.Rev,
        Title = item.Title,
        Notes = item.Notes,
        Type = item.Type,
        State = item.State,
        Reason = item.Reason,
        ProjectName = item.ProjectName,
        AdoPriority = item.AdoPriority,
        IterationPath = item.IterationPath,
        AssignedTo = item.AssignedTo,
        Tags = item.Tags,
        ParentExternalId = item.ParentExternalId,
        ChangedAt = item.ChangedAt,
        Url = item.Url,
        Attachments = item.Attachments,
        LastFetchedAt = ToOffset(row.LastFetchedAt) ?? item.LastFetchedAt,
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

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string SerializePaths(IReadOnlyList<string> paths)
        => string.Join('\n', paths.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));

    private static IReadOnlyList<string> DeserializePaths(string? json)
        => string.IsNullOrWhiteSpace(json)
            ? []
            : json.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
