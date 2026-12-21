using Microsoft.EntityFrameworkCore;

namespace SDemo.App.Planner.Storage;

/// <summary>外部系统（Azure DevOps）镜像的查询。写入仍走 WriteTodos / WriteIteration / WriteProject。</summary>
public sealed partial class PlannerStore
{
    public TodoRow? GetTodoByExternal(string source, string externalId)
    {
        using var db = Open();
        return db.Todos.AsNoTracking()
            .FirstOrDefault(t => t.ExternalSource == source
                && t.ExternalId == externalId
                && t.DeletedAt == null);
    }

    public IterationRow? GetIterationByExternal(string source, string externalId)
    {
        using var db = Open();
        return db.Iterations.AsNoTracking()
            .FirstOrDefault(i => i.ExternalSource == source
                && i.ExternalId == externalId
                && i.DeletedAt == null);
    }

    public ProjectRow? GetProjectByExternal(string source, string externalId)
    {
        using var db = Open();
        return db.Projects.AsNoTracking()
            .FirstOrDefault(p => p.ExternalSource == source
                && p.ExternalId == externalId
                && p.DeletedAt == null);
    }

    /// <summary>任务的外部字段单独更新（同步时不动别人的 revision 之外的东西）。</summary>
    public void UpdateTodoExternal(string todoId, string source, string externalId, int? rev, string? url, DateTime nowUtc)
        => UpdateTodoExternal(todoId, source, externalId, rev, url, nowUtc, null, null);

    public void UpdateTodoExternal(
        string todoId,
        string source,
        string externalId,
        int? rev,
        string? url,
        DateTime nowUtc,
        string? snapshot,
        DateTime? lastSyncedAt)
    {
        using var db = Open();
        var row = db.Todos.FirstOrDefault(t => t.Id == todoId);
        if (row is null)
        {
            return;
        }

        row.ExternalSource = source;
        row.ExternalId = externalId;
        row.ExternalRev = rev;
        row.ExternalUrl = url;
        if (snapshot is not null)
        {
            row.ExternalSnapshot = snapshot;
        }

        if (lastSyncedAt is not null)
        {
            row.AdoLastSyncedAt = lastSyncedAt;
        }

        row.UpdatedAt = nowUtc;
        db.SaveChanges();
    }

    /// <summary>记录一次 ADO 元数据（非内容字段）刷新，不涨任务 revision。</summary>
    public void UpdateTodoAdoMeta(
        string todoId,
        string? state,
        string? assignedTo,
        string? iterationPath,
        int? priority,
        DateTime? changedAt,
        int? rev,
        DateTime nowUtc)
    {
        using var db = Open();
        var row = db.Todos.FirstOrDefault(t => t.Id == todoId);
        if (row is null)
        {
            return;
        }

        row.ExternalState = state;
        row.ExternalAssignedTo = assignedTo;
        row.ExternalIterationPath = iterationPath;
        row.ExternalPriority = priority;
        row.ExternalChangedAt = changedAt;
        row.ExternalRev = rev ?? row.ExternalRev;
        row.AdoLastSyncedAt = nowUtc;
        db.SaveChanges();
    }

    /// <summary>本地状态变更后入队：清空旧错误并重置重试，等待立即/后台回写。</summary>
    public bool MarkAdoStatusPending(string todoId, string status, DateTime nowUtc)
    {
        using var db = Open();
        var row = db.Todos.FirstOrDefault(t => t.Id == todoId);
        if (row is null || row.DeletedAt is not null || row.ExternalSource == null)
        {
            return false;
        }

        row.AdoSyncState = "pending";
        row.AdoPendingStatus = status;
        row.AdoSyncAttempts = 0;
        row.AdoNextRetryAt = nowUtc;
        row.AdoSyncError = null;
        db.SaveChanges();
        return true;
    }

    /// <summary>一次回写失败：未到上限继续重试，达到上限标记 failed。</summary>
    public void MarkAdoStatusAttempt(
        string todoId,
        int attempts,
        DateTime? nextRetryAt,
        string? error,
        bool permanent,
        DateTime nowUtc)
    {
        using var db = Open();
        var row = db.Todos.FirstOrDefault(t => t.Id == todoId);
        if (row is null)
        {
            return;
        }

        row.AdoSyncAttempts = attempts;
        row.AdoNextRetryAt = nextRetryAt;
        row.AdoSyncError = Truncate(error, 1024);
        row.AdoSyncState = permanent ? "failed" : "pending";
        if (permanent)
        {
            row.AdoPendingStatus = null;
        }

        db.SaveChanges();
    }

    /// <summary>回写成功：清空队列、记录 rev 与新的云端快照。</summary>
    public void CompleteAdoStatusPush(string todoId, int rev, string? snapshot, DateTime nowUtc)
    {
        using var db = Open();
        var row = db.Todos.FirstOrDefault(t => t.Id == todoId);
        if (row is null)
        {
            return;
        }

        row.AdoPendingStatus = null;
        row.AdoSyncState = null;
        row.AdoSyncError = null;
        row.AdoSyncAttempts = 0;
        row.AdoNextRetryAt = null;
        row.ExternalRev = rev;
        row.AdoLastSyncedAt = nowUtc;
        if (snapshot is not null)
        {
            row.ExternalSnapshot = snapshot;
        }

        db.SaveChanges();
    }

    public IReadOnlyList<TodoRow> ListDueAdoStatusPushes(DateTime nowUtc, int limit = 20)
    {
        using var db = Open();
        return db.Todos.AsNoTracking()
            .Where(t => t.DeletedAt == null
                        && t.AdoSyncState == "pending"
                        && t.AdoPendingStatus != null
                        && (t.AdoNextRetryAt == null || t.AdoNextRetryAt <= nowUtc))
            .OrderBy(t => t.AdoNextRetryAt)
            .ThenBy(t => t.UpdatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToList();
    }

    public void AddAdoSyncLog(AdoSyncLogRow log)
    {
        using var db = Open();
        db.AdoSyncLogs.Add(log);
        db.SaveChanges();
    }

    public IReadOnlyList<AdoSyncLogRow> ListAdoSyncLogs(string? todoId, int limit = 20)
    {
        using var db = Open();
        var query = db.AdoSyncLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(todoId))
        {
            query = query.Where(x => x.TodoId == todoId);
        }

        return query.OrderByDescending(x => x.CreatedAt).Take(Math.Clamp(limit, 1, 100)).ToList();
    }

    public IReadOnlyList<AdoSyncLogRow> ListUnnotifiedAdoFailures(int limit = 20)
    {
        using var db = Open();
        return db.AdoSyncLogs.AsNoTracking()
            .Where(x => !x.Ok && !x.Notified)
            .OrderBy(x => x.CreatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToList();
    }

    public void MarkAdoLogsNotified(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        using var db = Open();
        var rows = db.AdoSyncLogs.Where(x => ids.Contains(x.Id)).ToList();
        foreach (var row in rows)
        {
            row.Notified = true;
        }

        db.SaveChanges();
    }

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= max)
        {
            return value;
        }

        return value[..max];
    }
}
