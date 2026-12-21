namespace SDemo.App.Planner.Contracts;

// ─────────────────────────────────────────────────────────────────────────────
// Azure DevOps（ADO Server）接入：ADO 与本地彻底分家。
//
// 本地项目 / 任务 / Bug 只走本地六状态；ADO 项目与工作项存在独立的
// ado_project / ado_work_item 表里，状态直接使用云端工作项类型允许的状态名。
// 两边不再有上传、关联、双向同步或字段级合并。
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>ADO 连接设置：集合地址 + PAT；具体同步哪个项目在 ADO 页里添加。</summary>
public sealed record AdoConnectionDto
{
    public bool Enabled { get; init; }

    /// <summary>集合地址，例如 <c>http://host:8088/Utilities</c>。</summary>
    public string CollectionUrl { get; init; } = string.Empty;

    public bool HasPat { get; init; }
}

/// <summary>保存连接设置；<see cref="Pat"/> 为空表示保留原值，<see cref="ClearPat"/> 表示清空。</summary>
public sealed record AdoConnectionInput
{
    public bool Enabled { get; init; }

    public string CollectionUrl { get; init; } = string.Empty;

    public string? Pat { get; init; }

    public bool ClearPat { get; init; }
}

/// <summary>全局 ADO 自动获取设置；具体项目还要单独打开。</summary>
public sealed record AdoAutoFetchSettingsDto
{
    public bool Enabled { get; init; }

    /// <summary>间隔分钟数，默认 15；范围 5–120。</summary>
    public int IntervalMinutes { get; init; } = 15;

    /// <summary>单次网络操作超时秒数，默认 8；范围 3–60。</summary>
    public int TimeoutSeconds { get; init; } = 8;
}

/// <summary>一次拉取的范围过滤。</summary>
public sealed record AdoFetchOptions
{
    /// <summary>指派人过滤；空=全部，<c>@Me</c>=当前 PAT 用户。</summary>
    public string? AssignedTo { get; init; }

    /// <summary>只拉这些迭代（分类节点路径）；空=全部。</summary>
    public IReadOnlyList<string> IterationPaths { get; init; } = [];

    public bool SkipClosed { get; init; }
}

/// <summary>可选的一个迭代（供添加 ADO 项目时勾选同步范围）。</summary>
public sealed record AdoIterationRefDto
{
    public required string ExternalId { get; init; }

    /// <summary>分类节点完整路径，例如 <c>dynabookAssistant-Agent\迭代\3.0.1</c>。</summary>
    public required string Path { get; init; }

    public required string Name { get; init; }

    /// <summary>层级深度，顶层 = 1（用于缩进展示）。</summary>
    public int Depth { get; init; }

    public DateTimeOffset? StartAt { get; init; }

    public DateTimeOffset? EndAt { get; init; }
}

/// <summary>“获取迭代列表”的结果。</summary>
public sealed record AdoIterationsResultDto
{
    public bool Ok { get; init; }

    public string Message { get; init; } = string.Empty;

    public IReadOnlyList<AdoIterationRefDto> Iterations { get; init; } = [];
}

/// <summary>可选的一个指派人。</summary>
public sealed record AdoAssigneeDto
{
    public required string DisplayName { get; init; }

    /// <summary>工作项里出现的指派人数（多的排前面）。</summary>
    public int WorkItemCount { get; init; }
}

/// <summary>“获取指派人列表”的结果。</summary>
public sealed record AdoAssigneesResultDto
{
    public bool Ok { get; init; }

    public string Message { get; init; } = string.Empty;

    public IReadOnlyList<AdoAssigneeDto> Assignees { get; init; } = [];
}

/// <summary>测试连接的结果。</summary>
public sealed record AdoConnectionTestDto
{
    public bool Ok { get; init; }

    public string Message { get; init; } = string.Empty;

    /// <summary>服务端认证到的用户；为空表示没取到。</summary>
    public string? AuthenticatedUser { get; init; }

    /// <summary>集合里可见的项目数（只测连接时有值）。</summary>
    public int ProjectCount { get; init; }

    public int WorkItemCount { get; init; }

    public int IterationCount { get; init; }
}

/// <summary>集合里的一个项目（用于让用户从列表里挑）。</summary>
public sealed record AdoProjectRefDto
{
    public required string ExternalId { get; init; }

    public required string Name { get; init; }
}

/// <summary>“获取项目列表”的结果。</summary>
public sealed record AdoProjectsResultDto
{
    public bool Ok { get; init; }

    public string Message { get; init; } = string.Empty;

    public IReadOnlyList<AdoProjectRefDto> Projects { get; init; } = [];
}

/// <summary>ADO 迭代节点（扁平化后的分类节点）。</summary>
public sealed class AdoIterationDto
{
    public required string ExternalId { get; init; }

    /// <summary>完整路径，例如 <c>\dynabookAssistant-Agent\迭代\3.0.1</c>。</summary>
    public required string Path { get; init; }

    public string? ParentPath { get; init; }

    public required string Name { get; init; }

    public DateTimeOffset? StartAt { get; init; }

    public DateTimeOffset? EndAt { get; init; }
}

/// <summary>ADO 工作项。描述已从 HTML 转成纯文本。</summary>
public sealed class AdoWorkItemDto
{
    /// <summary>本地行 id；云端拉取时为 null，落库后由服务填充。</summary>
    public string? Id { get; init; }

    public required string ExternalId { get; init; }

    public int Rev { get; init; }

    public required string Title { get; init; }

    public string? Notes { get; init; }

    public required string Type { get; init; }

    /// <summary>云端原生状态名，例如「活动」「已解决」「Closed」。</summary>
    public required string State { get; init; }

    public string? Reason { get; init; }

    /// <summary>所属云端项目名。</summary>
    public string? ProjectName { get; init; }

    public int? AdoPriority { get; init; }

    public string? IterationPath { get; init; }

    public string? AssignedTo { get; init; }

    public string? Tags { get; init; }

    public string? ParentExternalId { get; init; }

    public DateTimeOffset? ChangedAt { get; init; }

    public required string Url { get; init; }

    /// <summary>pending / failed；空表示状态已与云端一致。</summary>
    public string? SyncState { get; init; }

    /// <summary>等待回写的云端状态名。</summary>
    public string? PendingState { get; init; }

    public string? SyncError { get; init; }

    public int SyncAttempts { get; init; }

    public DateTimeOffset? LastFetchedAt { get; init; }
}

/// <summary>ADO 项目快照，由客户端拉取、由服务落库。</summary>
public sealed class AdoProjectSnapshot
{
    public required string ExternalId { get; init; }

    public required string Name { get; init; }

    public required string Url { get; init; }

    public string? Description { get; init; }

    public IReadOnlyList<AdoIterationDto> Iterations { get; init; } = [];

    public IReadOnlyList<AdoWorkItemDto> WorkItems { get; init; } = [];
}

/// <summary>ADO 项目（独立表：一个云端项目一条）。</summary>
public sealed record AdoProjectDto
{
    public required string Id { get; init; }

    /// <summary>云端项目名（<c>_apis/projects</c> 里的 name）。</summary>
    public required string AdoProject { get; init; }

    public required string DisplayName { get; init; }

    public string? AssignedTo { get; init; }

    public IReadOnlyList<string> IterationPaths { get; init; } = [];

    public bool SkipClosed { get; init; }

    /// <summary>是否参与后台自动获取（全局开关打开时生效）。</summary>
    public bool AutoFetch { get; init; }

    public DateTimeOffset? LastSyncAt { get; init; }

    public bool LastSyncOk { get; init; }

    public string? LastSyncMessage { get; init; }

    public int WorkItemCount { get; init; }

    public int StateCount { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}

/// <summary>添加 ADO 项目：选云端项目并给一个初始同步范围。</summary>
public sealed record AdoProjectInput
{
    public string AdoProject { get; init; } = string.Empty;

    public string? DisplayName { get; init; }

    public string? AssignedTo { get; init; }

    public IReadOnlyList<string> IterationPaths { get; init; } = [];

    public bool SkipClosed { get; init; }

    public bool AutoFetch { get; init; }
}

/// <summary>一次 ADO 项目同步的统计。</summary>
public sealed record AdoProjectSyncResultDto
{
    public bool Ok { get; init; }

    public string Message { get; init; } = string.Empty;

    public string? ProjectId { get; init; }

    public int WorkItemsCreated { get; init; }

    public int WorkItemsUpdated { get; init; }

    public int WorkItemsUnchanged { get; init; }

    public int StatesUpdated { get; init; }

    public DateTimeOffset SyncedAt { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>云端允许的一个工作项状态。</summary>
public sealed record AdoStateDto
{
    public required string Name { get; init; }

    /// <summary>Proposed / InProgress / Resolved / Completed / Removed。</summary>
    public string? Category { get; init; }

    public string? Color { get; init; }

    public int Sort { get; init; }
}

/// <summary>读取某工作项类型允许状态的结果。</summary>
public sealed record AdoStateResultDto
{
    public bool Ok { get; init; }

    public string Message { get; init; } = string.Empty;

    public IReadOnlyList<AdoStateDto> States { get; init; } = [];
}

/// <summary>工作项详情刷新 / 状态变更的结果。</summary>
public sealed record AdoWorkItemStateResultDto
{
    public bool Ok { get; init; }

    /// <summary>断网时已写入后台队列，联网后自动重试。</summary>
    public bool Queued { get; init; }

    public string Message { get; init; } = string.Empty;

    public AdoWorkItemDto? WorkItem { get; init; }
}

/// <summary>ADO 工作项查询。</summary>
public sealed record AdoWorkItemQuery
{
    public string? ProjectId { get; init; }

    public string? State { get; init; }

    public string? Type { get; init; }

    public string? Search { get; init; }

    public int Limit { get; init; } = 200;
}

/// <summary>后台同步失败提醒；由 Host 轮询后弹提醒卡。</summary>
public sealed record AdoSyncNoticeDto
{
    public string? Id { get; init; }

    public required string Title { get; init; }

    public required string Message { get; init; }

    public string? WorkItemId { get; init; }

    public string? ProjectId { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}

// ── 兼容旧 AdoClient 的返回类型（上传/推送方法保留但不再有 UI 入口） ──────────

/// <summary>单条工作项的推送结果。</summary>
public sealed record AdoWorkItemSyncResultDto
{
    public bool Ok { get; init; }

    public string Message { get; init; } = string.Empty;

    public string? ExternalId { get; init; }

    public int? ExternalRev { get; init; }

    public string? ExternalUrl { get; init; }

    public IReadOnlyList<string> ChangedFields { get; init; } = [];
}
