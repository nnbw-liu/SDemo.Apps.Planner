namespace SDemo.App.Planner.Contracts;

// ─────────────────────────────────────────────────────────────────────────────
// Azure DevOps（ADO Server）接入：ADO 与本地彻底分家。
//
// 本地项目 / 任务 / Bug 只走本地六状态；ADO 项目 / 迭代 / 工作项存在独立的
// ado_* 表里，状态直接使用云端 System.State。ADO 内容查看云端镜像，也支持
// 反向操作云端（改状态、改说明/字段、上传附件）：只有云端写入成功后才更新
// 本地缓存，失败不乐观改缓存；连不上云端时标记为「断开连接」。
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

/// <summary>全局 ADO 刷新节奏；所有已添加的 ADO 项目始终自动保持与云端一致。</summary>
public sealed record AdoAutoFetchSettingsDto
{
    public bool Enabled { get; init; } = true;

    /// <summary>后台刷新间隔分钟数，默认 5；范围 1–120。</summary>
    public int IntervalMinutes { get; init; } = 5;

    /// <summary>单次网络操作超时秒数，默认 8；范围 3–60。</summary>
    public int TimeoutSeconds { get; init; } = 8;

    /// <summary>后台刷新发现云端工作项有新增或变更时，在桌面右下角弹提醒卡；默认开启。</summary>
    public bool NotifyUpdates { get; init; } = true;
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

/// <summary>云端工作项上挂的一个附件关系（来自工作项 relations，可上传后刷新展示）。</summary>
public sealed record AdoAttachmentDto
{
    public required string Name { get; init; }

    public string? Url { get; init; }

    public string? Comment { get; init; }
}

/// <summary>编辑 ADO 工作项内容字段；空文本表示清空可选字段（标题必填）。</summary>
public sealed record AdoWorkItemEditInput
{
    public string Title { get; init; } = string.Empty;

    public string? Notes { get; init; }

    public int? AdoPriority { get; init; }

    public string? AssignedTo { get; init; }

    public string? IterationPath { get; init; }

    public string? Tags { get; init; }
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

    /// <summary>工作项 relations 里的 AttachedFile 附件；列表快照为空，详情 GET 带 relations。</summary>
    public IReadOnlyList<AdoAttachmentDto> Attachments { get; init; } = [];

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

    /// <summary>兼容旧字段：ADO 项目始终参与后台刷新，不再提供手动开关。</summary>
    public bool AutoFetch { get; init; } = true;

    public DateTimeOffset? LastSyncAt { get; init; }

    public bool LastSyncOk { get; init; }

    /// <summary>最近一次云端同步是否可用；false 时界面标记为「断开连接」。</summary>
    public bool IsConnected { get; init; }

    public string? LastSyncMessage { get; init; }

    public int WorkItemCount { get; init; }

    /// <summary>已从云端同步下来的迭代数。</summary>
    public int IterationCount { get; init; }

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

    /// <summary>兼容旧字段：新添加的 ADO 项目始终自动刷新。</summary>
    public bool AutoFetch { get; init; } = true;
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

/// <summary>工作项详情刷新 / 云端写入（改状态、保存字段、上传附件）的结果。</summary>
public sealed record AdoWorkItemStateResultDto
{
    public bool Ok { get; init; }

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

/// <summary>后台同步提醒（云端更新或同步失败）；由 Host 轮询后弹提醒卡。</summary>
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
