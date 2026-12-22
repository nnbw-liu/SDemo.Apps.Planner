namespace SDemo.App.Planner.Storage;

/// <summary>
/// 待办行。状态/来源用字符串落库（便于外部工具直接读库排障），映射在 Core。
/// 所有 *At 列都是 UTC；列名见 PlannerDbContext.OnModelCreating。
/// </summary>
public sealed class TodoRow
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Notes { get; set; }

    /// <summary>open / doing / done / verified / closed / canceled。</summary>
    public string Status { get; set; } = "open";

    public int Priority { get; set; } = 2;

    public DateTime? DueAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>完成/验收说明。</summary>
    public string? CompletionNote { get; set; }

    /// <summary>产物列表的 JSON 数组文本；空列表存 null。</summary>
    public string? ArtifactsJson { get; set; }

    public string? ListId { get; set; }

    /// <summary>所属项目；为空表示未归属项目（旧数据 / 收件箱）。</summary>
    public string? ProjectId { get; set; }

    /// <summary>所属迭代（大迭代或小迭代）；为空表示只挂在项目下。</summary>
    public string? IterationId { get; set; }

    /// <summary>task / bug / research / chore。</summary>
    public string Kind { get; set; } = "task";

    /// <summary>子任务的父 todo id。</summary>
    public string? ParentTodoId { get; set; }

    public int Sort { get; set; }

    public int Revision { get; set; }

    /// <summary>manual / ai / meeting / import / ics。</summary>
    public string Source { get; set; } = "manual";

    public string? SourceSessionId { get; set; }

    public string? SourceExcerpt { get; set; }

    /// <summary>外部来源（azure-devops）；为空表示本地创建。</summary>
    public string? ExternalSource { get; set; }

    public string? ExternalId { get; set; }

    /// <summary>外部系统里的版本号；用于「没变就跳过」。</summary>
    public int? ExternalRev { get; set; }

    public string? ExternalUrl { get; set; }

    /// <summary>ADO 原生状态名（新建 / 活动 / 已解决 / 已验证 / 已关闭）。</summary>
    public string? ExternalState { get; set; }

    /// <summary>ADO 指派给（显示名）。</summary>
    public string? ExternalAssignedTo { get; set; }

    /// <summary>ADO 迭代路径（System.IterationPath 口径）。</summary>
    public string? ExternalIterationPath { get; set; }

    /// <summary>ADO 优先级（1 最高、4 最低），与本地 Priority 反向。</summary>
    public int? ExternalPriority { get; set; }

    public DateTime? ExternalChangedAt { get; set; }

    /// <summary>上次云端快照（JSON），用于判断本地/云端各自改了什么，做字段级冲突检测。</summary>
    public string? ExternalSnapshot { get; set; }

    /// <summary>状态回写队列：pending / failed；空表示没有待同步状态。</summary>
    public string? AdoSyncState { get; set; }

    public string? AdoSyncError { get; set; }

    /// <summary>待回写的本地状态（TodoStatus 字符串）。</summary>
    public string? AdoPendingStatus { get; set; }

    public int AdoSyncAttempts { get; set; }

    public DateTime? AdoNextRetryAt { get; set; }

    public DateTime? AdoLastSyncedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public DateTime? RestorableUntil { get; set; }

    /// <summary>todo_fts 的 rowid；索引时写入，避免按不可索引列删 FTS 行。</summary>
    public long? FtsRowId { get; set; }
}

/// <summary>
/// ADO 同步日志：自动获取与状态回写的结果，用于详情页展示最近记录与失败提醒。
/// 与 todo 分开存，删除任务后日志仍保留。
/// </summary>
public sealed class AdoSyncLogRow
{
    public string Id { get; set; } = string.Empty;

    public string? TodoId { get; set; }

    public string? ProjectId { get; set; }

    /// <summary>pull / push / auto。</summary>
    public string Direction { get; set; } = "pull";

    public bool Ok { get; set; }

    public string Message { get; set; } = string.Empty;

    public string? Detail { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Host 是否已经弹过提醒，避免重复打扰。</summary>
    public bool Notified { get; set; }
}

/// <summary>
/// 独立的 ADO 项目：一个云端项目一条。与本地 <see cref="ProjectRow"/> 没有外键，
/// 也不参与本地六状态；同步范围与最近连接状态都挂在它身上。
/// ADO 项目始终自动刷新以保持与云端一致。
/// </summary>
public sealed class AdoProjectRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>云端项目名（_apis/projects 的 name）。</summary>
    public string AdoProject { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>只同步指派给这个人；空=全部，@Me=PAT 账号。</summary>
    public string? AssignedTo { get; set; }

    /// <summary>只同步这些迭代路径（JSON 字符串数组）；空=全部。</summary>
    public string? IterationPathsJson { get; set; }

    public bool SkipClosed { get; set; }

    public bool AutoFetch { get; set; }

    public DateTime? LastSyncAt { get; set; }

    public bool LastSyncOk { get; set; }

    public string? LastSyncMessage { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>
/// 独立的 ADO 工作项。状态 <see cref="State"/> 是云端原生状态名，不做本地映射；
/// 只作云端查看，本地不会改状态，也不会产生待回写队列。
/// </summary>
public sealed class AdoWorkItemRow
{
    public string Id { get; set; } = string.Empty;

    public string AdoProjectId { get; set; } = string.Empty;

    /// <summary>云端工作项 id（数字字符串）。</summary>
    public string ExternalId { get; set; } = string.Empty;

    public int Rev { get; set; }

    /// <summary>Bug / Task / 需求 / 缺陷……原样保存。</summary>
    public string Type { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Notes { get; set; }

    /// <summary>云端原生状态名。</summary>
    public string State { get; set; } = string.Empty;

    public string? Reason { get; set; }

    public string? AssignedTo { get; set; }

    public string? IterationPath { get; set; }

    /// <summary>ADO 优先级（1 最高、4 最低）。</summary>
    public int? Priority { get; set; }

    /// <summary>标签的分号分隔原始文本。</summary>
    public string? Tags { get; set; }

    public string? ParentExternalId { get; set; }

    public DateTime? ChangedAt { get; set; }

    public string? Url { get; set; }

    /// <summary>历史遗留列（v0.11 离线回写队列），v0.12 起不再读写。</summary>
    public string? SyncState { get; set; }

    /// <summary>历史遗留列（v0.11 离线回写队列），v0.12 起不再读写。</summary>
    public string? PendingState { get; set; }

    public int SyncAttempts { get; set; }

    public DateTime? NextRetryAt { get; set; }

    public string? SyncError { get; set; }

    public DateTime? LastFetchedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>
/// ADO 云端迭代目录（项目 + 迭代）。每次成功同步云端快照时整体替换，
/// 仅用于云端查看页按迭代分组与筛选；与本地 iteration 表无关。
/// </summary>
public sealed class AdoIterationRow
{
    public string AdoProjectId { get; set; } = string.Empty;

    /// <summary>云端分类节点 identifier；缺失时用路径兜底。</summary>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>规范化后的分类节点路径，不含首尾反斜杠。</summary>
    public string Path { get; set; } = string.Empty;

    public string? ParentPath { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTime? StartAt { get; set; }

    public DateTime? EndAt { get; set; }

    /// <summary>云端树的顺序（深度优先），前端按此排序。</summary>
    public int Sort { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>某云端项目 + 工作项类型允许的状态目录；只作展示参考，不再用于本地改状态。</summary>
public sealed class AdoStateRow
{
    public string AdoProjectId { get; set; } = string.Empty;

    public string WorkItemType { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Category { get; set; }

    public string? Color { get; set; }

    public int Sort { get; set; }
}

/// <summary>ADO 同步记录：自动获取、详情刷新、状态回写的结果；失败未提醒的行供 Host 弹卡。</summary>
public sealed class AdoSyncEventRow
{
    public string Id { get; set; } = string.Empty;

    public string? AdoProjectId { get; set; }

    public string? AdoWorkItemId { get; set; }

    /// <summary>pull / push / auto。</summary>
    public string Direction { get; set; } = "pull";

    public bool Ok { get; set; }

    public string Message { get; set; } = string.Empty;

    public bool Notified { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// 任务的阶段性进展。软删后 7 天内仍保留行与附件，由回收站清理统一物理删除。
/// 挂在这条进展上的附件使用 <c>owner_type=progress</c>。
/// </summary>
public sealed class TodoProgressRow
{
    public string Id { get; set; } = string.Empty;

    public string TodoId { get; set; } = string.Empty;

    /// <summary>阶段名；未填时存「进展」。</summary>
    public string Title { get; set; } = string.Empty;

    public string? Notes { get; set; }

    /// <summary>0–100 的整体进度；null 表示这条只记录信息。</summary>
    public int? Percent { get; set; }

    /// <summary>产物列表的 JSON 数组文本；空列表存 null。</summary>
    public string? ArtifactsJson { get; set; }

    public DateTime OccurredAt { get; set; }

    public int Revision { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>项目：任务的归属根。删除走软删，任务本身不级联删除。</summary>
public sealed class ProjectRow
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Color { get; set; } = "#4C8DFF";

    /// <summary>active / paused / done / archived。</summary>
    public string Status { get; set; } = "active";

    public DateTime? StartAt { get; set; }

    public DateTime? TargetAt { get; set; }

    public int Sort { get; set; }

    public int Revision { get; set; }

    /// <summary>外部来源（azure-devops）；为空表示本地项目。</summary>
    public string? ExternalSource { get; set; }

    public string? ExternalId { get; set; }

    public string? ExternalUrl { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>项目分组：跨项目的集合（例如「产品」「外包」「个人」）。项目与分组多对多。</summary>
public sealed class ProjectGroupRow
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Color { get; set; } = "#7C8CF8";

    public int Sort { get; set; }

    public int Revision { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>项目与分组的成员关系；删除项目/分组时都清理这里。</summary>
public sealed class ProjectGroupMemberRow
{
    public string ProjectGroupId { get; set; } = string.Empty;

    public string ProjectId { get; set; } = string.Empty;
}

/// <summary>应用级键值设置（MCP 开关等），与业务实体分开，不参与 recycle bin。</summary>
public sealed class AppSettingRow
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public DateTime UpdatedAt { get; set; }
}

/// <summary>迭代：大迭代 parent 为空，小迭代挂大迭代；同一项目内两层。</summary>
public sealed class IterationRow
{
    public string Id { get; set; } = string.Empty;

    public string ProjectId { get; set; } = string.Empty;

    public string? ParentId { get; set; }

    /// <summary>big / small。</summary>
    public string Level { get; set; } = "big";

    public string Name { get; set; } = string.Empty;

    public string? Goal { get; set; }

    /// <summary>planned / active / done / archived。</summary>
    public string Status { get; set; } = "planned";

    public DateTime? StartAt { get; set; }

    public DateTime? EndAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? CompletionNote { get; set; }

    public int Sort { get; set; }

    public int Revision { get; set; }

    /// <summary>外部来源（azure-devops）；为空表示本地创建。</summary>
    public string? ExternalSource { get; set; }

    public string? ExternalId { get; set; }

    public string? ExternalUrl { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>日常：每天要做的事，也是提醒来源。时间列存本地 HH:mm，不做时区换算。</summary>
public sealed class RoutineRow
{
    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Emoji { get; set; } = "✅";

    public string? Notes { get; set; }

    /// <summary>bit0=周一 … bit6=周日。</summary>
    public int DaysMask { get; set; } = 127;

    /// <summary>本地 HH:mm。固定提醒时刻；间隔提醒时作为允许开始时间。</summary>
    public string? TimeOfDay { get; set; }

    public int? IntervalMinutes { get; set; }

    /// <summary>本地 HH:mm；间隔提醒的结束时间。</summary>
    public string? ActiveEnd { get; set; }

    /// <summary>仅一次提醒的 UTC 时刻；非空时忽略重复日与间隔设置，触发后自动停用。</summary>
    public DateTime? OnceAt { get; set; }

    public int TargetCount { get; set; } = 1;

    public bool Remind { get; set; } = true;

    public bool Enabled { get; set; } = true;

    public int Sort { get; set; }

    public int Revision { get; set; }

    /// <summary>上次提醒时间（UTC），用于去重；固定与间隔提醒共用。</summary>
    public DateTime? LastFiredAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>日常打卡：按「本地日期」计次，routine_id + local_date 唯一。</summary>
public sealed class RoutineCheckRow
{
    public string RoutineId { get; set; } = string.Empty;

    /// <summary>yyyy-MM-dd（本地日期，不是 UTC 日期）。</summary>
    public string LocalDate { get; set; } = string.Empty;

    public int Count { get; set; }

    public DateTime? LastCompletedAt { get; set; }
}

/// <summary>中国法定节假日 / 调休补班；date 为本地日历日 yyyy-MM-dd。</summary>
public sealed class HolidayRow
{
    public string Date { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>true = 调休上班（班）；false = 放假（休）。</summary>
    public bool IsWorkday { get; set; }

    /// <summary>manual / remote；manual 优先，联网同步不覆盖。</summary>
    public string Source { get; set; } = "manual";

    public DateTime UpdatedAt { get; set; }
}

public sealed class EventRow
{    public string Id { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Notes { get; set; }

    public DateTime StartAt { get; set; }

    public DateTime EndAt { get; set; }

    public string? Location { get; set; }

    /// <summary>参与人 JSON 数组（人不多，拆表没有收益）。</summary>
    public string? ParticipantsJson { get; set; }

    public string? LinkedTodoId { get; set; }

    public string? ListId { get; set; }

    public int Revision { get; set; }

    public string Source { get; set; } = "manual";

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public DateTime? RestorableUntil { get; set; }
}

public sealed class ListRow
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Color { get; set; }

    public bool IsDefault { get; set; }

    public int Sort { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

public sealed class TagRow
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

public sealed class TodoTagRow
{
    public string TodoId { get; set; } = string.Empty;

    public string TagId { get; set; } = string.Empty;
}

/// <summary>跨应用引用：只存 URI 字符串字符串，解析责任在 DesktopAgent（R6）。</summary>
public sealed class LinkRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>todo / event。</summary>
    public string OwnerType { get; set; } = string.Empty;

    public string OwnerId { get; set; } = string.Empty;

    public string Uri { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

public sealed class DraftRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>pending / accepted / rejected。</summary>
    public string Status { get; set; } = "pending";

    public string Source { get; set; } = "ai";

    public string? SourceSessionId { get; set; }

    public string? ListId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? AcceptedAt { get; set; }
}

public sealed class DraftItemRow
{
    public string Id { get; set; } = string.Empty;

    public string DraftId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Notes { get; set; }

    public DateTime? DueAt { get; set; }

    public int Priority { get; set; } = 2;

    public string Excerpt { get; set; } = string.Empty;

    public string? SuspectDuplicateOf { get; set; }

    public int Sort { get; set; }

    /// <summary>pending / accepted / rejected。</summary>
    public string Decision { get; set; } = "pending";
}

/// <summary>P5 同步预留：每次写操作同时落一条 op-log（不要事后补）。</summary>
public sealed class OutboxRow
{
    public long Id { get; set; }

    public string EntityType { get; set; } = string.Empty;

    public string EntityId { get; set; } = string.Empty;

    public string Op { get; set; } = string.Empty;

    public int Revision { get; set; }

    public string PayloadJson { get; set; } = "{}";

    public DateTime CreatedAt { get; set; }

    public DateTime? SyncedAt { get; set; }
}

/// <summary>写操作审计 / 撤销依据：before/after 各一份快照，可反向执行。</summary>
public sealed class OpLogRow
{
    public long Id { get; set; }

    public string EntityType { get; set; } = string.Empty;

    public string EntityId { get; set; } = string.Empty;

    public string Op { get; set; } = string.Empty;

    public string? BeforeJson { get; set; }

    public string? AfterJson { get; set; }

    public string Actor { get; set; } = "manual";

    public string? RequestId { get; set; }

    public string? Reason { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>MCP 调用审计：参数只存摘要不存全文（备注可能很长）。</summary>
public sealed class McpAuditRow
{
    public long Id { get; set; }

    public string Tool { get; set; } = string.Empty;

    public string ParamsSummary { get; set; } = string.Empty;

    public int ItemCount { get; set; }

    public string ResultCode { get; set; } = string.Empty;

    public long DurationMs { get; set; }

    public string? RequestId { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// 附件元数据。文件本体按 <see cref="RelativePath"/>（<c>ownerType/ownerId/id.ext</c>）
/// 存放在可配置附件目录，迁移目录时只动文件、不动这张表。
/// </summary>
public sealed class AttachmentRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>todo / project / iteration。</summary>
    public string OwnerType { get; set; } = string.Empty;

    public string OwnerId { get; set; } = string.Empty;

    /// <summary>原始文件名（展示 / 另存用）。</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>相对附件根目录的路径，始终用 <c>/</c> 分隔。</summary>
    public string RelativePath { get; set; } = string.Empty;

    public string Extension { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }
}

/// <summary>幂等窗口：同一 clientRequestId 10 分钟内重复调用直接回放首次结果。</summary>
public sealed class IdempotencyRow
{
    public string ClientRequestId { get; set; } = string.Empty;

    public string ResponseJson { get; set; } = "{}";

    public DateTime CreatedAt { get; set; }
}
