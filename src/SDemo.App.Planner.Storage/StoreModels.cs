namespace SDemo.App.Planner.Storage;

/// <summary>乐观并发冲突：写库时 revision 与期望不一致。</summary>
public sealed class PlannerStoreConflictException(string entityId, int currentRevision, int expectedRevision)
    : Exception($"条目 {entityId} 已被修改（当前 revision={currentRevision}，期望 {expectedRevision}）")
{
    public string EntityId { get; } = entityId;

    public int CurrentRevision { get; } = currentRevision;

    public int ExpectedRevision { get; } = expectedRevision;
}

/// <summary>数据库被占用（同步写 / 外部进程锁）。</summary>
public sealed class PlannerStoreLockedException(Exception inner)
    : Exception("数据库被占用", inner);

/// <summary>写操作的结构化输入：行快照 + 操作名 + 审计上下文。</summary>
public sealed class TodoWrite
{
    public required TodoRow Row { get; init; }

    /// <summary>create / update / complete / reopen / delete / restore / purge。</summary>
    public required string Op { get; init; }

    /// <summary>null 表示新建；否则必须与库里的 revision 完全一致，否则判冲突。</summary>
    public int? ExpectedRevision { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<string> Links { get; init; } = [];

    public string Actor { get; init; } = "manual";

    public string? RequestId { get; init; }

    public string? Reason { get; init; }
}

public sealed class EventWrite
{
    public required EventRow Row { get; init; }

    public required string Op { get; init; }

    public int? ExpectedRevision { get; init; }

    public IReadOnlyList<string> Links { get; init; } = [];

    public string Actor { get; init; } = "manual";

    public string? RequestId { get; init; }

    public string? Reason { get; init; }
}

public sealed class ProjectWrite
{
    public required ProjectRow Row { get; init; }

    public required string Op { get; init; }

    public int? ExpectedRevision { get; init; }

    /// <summary>null 表示不动分组；空数组表示清空。</summary>
    public IReadOnlyList<string>? GroupIds { get; init; }

    public string Actor { get; init; } = "manual";

    public string? RequestId { get; init; }

    public string? Reason { get; init; }
}

public sealed class ProjectGroupWrite
{
    public required ProjectGroupRow Row { get; init; }

    public required string Op { get; init; }

    public int? ExpectedRevision { get; init; }

    public string Actor { get; init; } = "manual";

    public string? RequestId { get; init; }

    public string? Reason { get; init; }
}

public sealed class IterationWrite
{
    public required IterationRow Row { get; init; }

    public required string Op { get; init; }

    public int? ExpectedRevision { get; init; }

    public string Actor { get; init; } = "manual";

    public string? RequestId { get; init; }

    public string? Reason { get; init; }
}

public sealed class RoutineWrite
{
    public required RoutineRow Row { get; init; }

    public required string Op { get; init; }

    public int? ExpectedRevision { get; init; }

    public string Actor { get; init; } = "manual";

    public string? RequestId { get; init; }

    public string? Reason { get; init; }
}

public sealed class HolidayWrite
{
    public required HolidayRow Row { get; init; }

    public required string Op { get; init; }

    public string Actor { get; init; } = "manual";

    public string? RequestId { get; init; }

    public string? Reason { get; init; }
}

public sealed record TodoFilter
{
    public string Status { get; init; } = "open";

    public string? ListId { get; init; }

    public string? ProjectId { get; init; }

    public string? IterationId { get; init; }

    /// <summary>只取直接挂在该父任务下的子项。</summary>
    public string? ParentTodoId { get; init; }

    /// <summary>task / bug / research / chore。</summary>
    public string? Kind { get; init; }

    /// <summary>只取未归属项目的条目。</summary>
    public bool NoProject { get; init; }

    public DateTime? DueBeforeUtc { get; init; }

    public DateTime? DueAfterUtc { get; init; }

    public string? TagId { get; init; }

    /// <summary>来源：null/空=全部，local=本地，ado=有外部来源。</summary>
    public string? Source { get; init; }

    public string? Keyword { get; init; }

    /// <summary>due / priority / updated / created。</summary>
    public string Sort { get; init; } = "due";

    public int Limit { get; init; } = 20;

    public bool IncludeDeleted { get; init; }
}

public readonly record struct SearchIdRow(string Id, double Score);

public sealed record StatsRaw(
    int OpenTotal,
    int DueToday,
    int Overdue,
    int DoneToday,
    int DoneLast7Days,
    int CreatedLast7Days,
    IReadOnlyList<(string? ListId, string? ListName, int OpenCount)> ByList);

public sealed record TodoTitleRow(string Id, string Title, string? Notes);

public readonly record struct AdoSnapshotApplyResult(int Created, int Updated, int Unchanged);

public readonly record struct LegacyAdoCleanupResult(int Projects, int Todos);
