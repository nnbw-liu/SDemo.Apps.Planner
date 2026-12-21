using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SDemo.App.Planner.Contracts;

namespace SDemo.App.Planner.Storage;

/// <summary>
/// ADO 独立目录：项目、工作项、状态缓存、同步记录。
/// 这些表与本地 <c>project</c> / <c>todo</c> 没有外键，读写都只走这里。
/// </summary>
public sealed partial class PlannerStore
{
    // ── ADO 项目 ───────────────────────────────────────────────────────────

    public IReadOnlyList<AdoProjectRow> QueryAdoProjects(bool includeDeleted = false)
    {
        using var db = Open();
        var query = db.AdoProjects.AsNoTracking();
        if (!includeDeleted)
        {
            query = query.Where(x => x.DeletedAt == null);
        }

        return query.OrderBy(x => x.DisplayName).ThenBy(x => x.AdoProject).ToList();
    }

    public AdoProjectRow? GetAdoProject(string id, bool includeDeleted = false)
    {
        using var db = Open();
        var query = db.AdoProjects.AsNoTracking().Where(x => x.Id == id);
        if (!includeDeleted)
        {
            query = query.Where(x => x.DeletedAt == null);
        }

        return query.FirstOrDefault();
    }

    public AdoProjectRow? FindAdoProjectByName(string adoProject, bool includeDeleted = false)
    {
        using var db = Open();
        var query = db.AdoProjects.AsNoTracking().Where(x => x.AdoProject == adoProject);
        if (!includeDeleted)
        {
            query = query.Where(x => x.DeletedAt == null);
        }

        return query.FirstOrDefault();
    }

    public void InsertAdoProject(AdoProjectRow row)
    {
        using var db = Open();
        db.AdoProjects.Add(row);
        db.SaveChanges();
    }

    public void UpdateAdoProject(AdoProjectRow row)
    {
        using var db = Open();
        var existing = db.AdoProjects.FirstOrDefault(x => x.Id == row.Id)
            ?? throw new InvalidOperationException("ADO 项目不存在");
        existing.AdoProject = row.AdoProject;
        existing.DisplayName = row.DisplayName;
        existing.AssignedTo = row.AssignedTo;
        existing.IterationPathsJson = row.IterationPathsJson;
        existing.SkipClosed = row.SkipClosed;
        existing.AutoFetch = row.AutoFetch;
        existing.LastSyncAt = row.LastSyncAt;
        existing.LastSyncOk = row.LastSyncOk;
        existing.LastSyncMessage = row.LastSyncMessage;
        existing.UpdatedAt = row.UpdatedAt;
        existing.DeletedAt = row.DeletedAt;
        db.SaveChanges();
    }

    public void SetAdoProjectAutoFetch(string id, bool autoFetch, DateTime nowUtc)
    {
        using var db = Open();
        var row = db.AdoProjects.FirstOrDefault(x => x.Id == id && x.DeletedAt == null);
        if (row is null)
        {
            return;
        }

        row.AutoFetch = autoFetch;
        row.UpdatedAt = nowUtc;
        db.SaveChanges();
    }

    public void TouchAdoProjectSync(string id, bool ok, string? message, DateTime nowUtc)
    {
        using var db = Open();
        var row = db.AdoProjects.FirstOrDefault(x => x.Id == id);
        if (row is null)
        {
            return;
        }

        row.LastSyncAt = nowUtc;
        row.LastSyncOk = ok;
        row.LastSyncMessage = TruncateAdoText(message, 1024);
        row.UpdatedAt = nowUtc;
        db.SaveChanges();
    }

    public void SoftDeleteAdoProject(string id, DateTime nowUtc)
    {
        using var db = Open();
        using var transaction = db.Database.BeginTransaction();
        var project = db.AdoProjects.FirstOrDefault(x => x.Id == id);
        if (project is null)
        {
            return;
        }

        foreach (var item in db.AdoWorkItems.Where(x => x.AdoProjectId == id && x.DeletedAt == null).ToList())
        {
            item.DeletedAt = nowUtc;
            item.SyncState = null;
            item.PendingState = null;
            item.NextRetryAt = null;
            item.SyncError = null;
            item.UpdatedAt = nowUtc;
        }

        project.DeletedAt = nowUtc;
        project.UpdatedAt = nowUtc;
        db.SaveChanges();
        transaction.Commit();
    }

    // ── ADO 工作项 ─────────────────────────────────────────────────────────

    public IReadOnlyList<AdoWorkItemRow> QueryAdoWorkItems(
        string? projectId = null,
        string? state = null,
        string? type = null,
        string? search = null,
        int limit = 200)
    {
        using var db = Open();
        var query = db.AdoWorkItems.AsNoTracking().Where(x => x.DeletedAt == null);

        if (!string.IsNullOrWhiteSpace(projectId))
        {
            query = query.Where(x => x.AdoProjectId == projectId);
        }

        if (!string.IsNullOrWhiteSpace(state))
        {
            query = query.Where(x => x.State == state);
        }

        if (!string.IsNullOrWhiteSpace(type))
        {
            query = query.Where(x => x.Type == type);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(x =>
                EF.Functions.Like(x.Title, pattern)
                || EF.Functions.Like(x.ExternalId, pattern)
                || (x.AssignedTo != null && EF.Functions.Like(x.AssignedTo, pattern)));
        }

        return query
            .OrderByDescending(x => x.ChangedAt ?? x.UpdatedAt)
            .ThenByDescending(x => x.ExternalId)
            .Take(Math.Clamp(limit, 1, 500))
            .ToList();
    }

    public AdoWorkItemRow? GetAdoWorkItem(string id, bool includeDeleted = false)
    {
        using var db = Open();
        var query = db.AdoWorkItems.AsNoTracking().Where(x => x.Id == id);
        if (!includeDeleted)
        {
            query = query.Where(x => x.DeletedAt == null);
        }

        return query.FirstOrDefault();
    }

    public AdoWorkItemRow? FindAdoWorkItem(string projectId, string externalId)
    {
        using var db = Open();
        return db.AdoWorkItems.AsNoTracking()
            .FirstOrDefault(x => x.AdoProjectId == projectId && x.ExternalId == externalId && x.DeletedAt == null);
    }

    public int CountAdoWorkItems(string projectId)
    {
        using var db = Open();
        return db.AdoWorkItems.Count(x => x.AdoProjectId == projectId && x.DeletedAt == null);
    }

    public int CountAdoStates(string projectId)
    {
        using var db = Open();
        return db.AdoStates.Count(x => x.AdoProjectId == projectId);
    }

    /// <summary>
    /// 把一次快照幂等写入。已存在的工作项只更新云端字段，保留待回写状态/重试信息。
    /// </summary>
    public AdoSnapshotApplyResult ApplyAdoSnapshot(
        string projectId,
        IReadOnlyList<AdoWorkItemDto> items,
        DateTime nowUtc)
    {
        using var db = Open();
        using var transaction = db.Database.BeginTransaction();
        var existing = db.AdoWorkItems
            .Where(x => x.AdoProjectId == projectId)
            .ToDictionary(x => x.ExternalId, StringComparer.Ordinal);

        var created = 0;
        var updated = 0;
        var unchanged = 0;

        foreach (var item in items)
        {
            if (!existing.TryGetValue(item.ExternalId, out var row))
            {
                row = new AdoWorkItemRow
                {
                    Id = "adwi_" + Guid.NewGuid().ToString("N"),
                    AdoProjectId = projectId,
                    ExternalId = item.ExternalId,
                    CreatedAt = nowUtc,
                };
                db.AdoWorkItems.Add(row);
                created++;
            }
            else if (row.Rev == item.Rev
                     && row.Title == item.Title
                     && row.Notes == item.Notes
                     && row.State == item.State
                     && row.AssignedTo == item.AssignedTo
                     && row.IterationPath == item.IterationPath
                     && row.Priority == item.AdoPriority)
            {
                unchanged++;
            }
            else
            {
                updated++;
            }

            row.Rev = item.Rev;
            row.Type = item.Type;
            row.Title = TruncateAdoText(item.Title, 400) ?? string.Empty;
            row.Notes = item.Notes;
            row.State = item.State;
            row.Reason = item.Reason;
            row.AssignedTo = item.AssignedTo;
            row.IterationPath = item.IterationPath;
            row.Priority = item.AdoPriority;
            row.Tags = item.Tags;
            row.ParentExternalId = item.ParentExternalId;
            row.ChangedAt = item.ChangedAt?.UtcDateTime;
            row.Url = item.Url;
            row.LastFetchedAt = nowUtc;
            row.UpdatedAt = nowUtc;
            row.DeletedAt = null;
        }

        db.SaveChanges();
        transaction.Commit();
        return new AdoSnapshotApplyResult(created, updated, unchanged);
    }

    public bool ApplyAdoWorkItem(string projectId, AdoWorkItemDto item, DateTime nowUtc)
    {
        using var db = Open();
        var row = db.AdoWorkItems
            .FirstOrDefault(x => x.AdoProjectId == projectId && x.ExternalId == item.ExternalId);
        if (row is null)
        {
            row = new AdoWorkItemRow
            {
                Id = "adwi_" + Guid.NewGuid().ToString("N"),
                AdoProjectId = projectId,
                ExternalId = item.ExternalId,
                CreatedAt = nowUtc,
            };
            db.AdoWorkItems.Add(row);
        }

        row.Rev = item.Rev;
        row.Type = item.Type;
        row.Title = TruncateAdoText(item.Title, 400) ?? string.Empty;
        row.Notes = item.Notes;
        row.State = item.State;
        row.Reason = item.Reason;
        row.AssignedTo = item.AssignedTo;
        row.IterationPath = item.IterationPath;
        row.Priority = item.AdoPriority;
        row.Tags = item.Tags;
        row.ParentExternalId = item.ParentExternalId;
        row.ChangedAt = item.ChangedAt?.UtcDateTime;
        row.Url = item.Url;
        row.LastFetchedAt = nowUtc;
        row.UpdatedAt = nowUtc;
        row.DeletedAt = null;
        db.SaveChanges();
        return true;
    }

    public void QueueAdoState(string id, string state, string? error, DateTime nowUtc)
    {
        using var db = Open();
        var row = db.AdoWorkItems.FirstOrDefault(x => x.Id == id);
        if (row is null)
        {
            return;
        }

        row.SyncState = "pending";
        row.PendingState = state;
        row.SyncAttempts = 0;
        row.NextRetryAt = nowUtc;
        row.SyncError = TruncateAdoText(error, 1024);
        row.UpdatedAt = nowUtc;
        db.SaveChanges();
    }

    public void MarkAdoStateAttempt(
        string id,
        int attempts,
        DateTime? nextRetryAt,
        string? error,
        bool permanent,
        DateTime nowUtc)
    {
        using var db = Open();
        var row = db.AdoWorkItems.FirstOrDefault(x => x.Id == id);
        if (row is null)
        {
            return;
        }

        row.SyncState = permanent ? "failed" : "pending";
        row.PendingState = permanent ? null : row.PendingState;
        row.SyncAttempts = attempts;
        row.NextRetryAt = permanent ? null : nextRetryAt;
        row.SyncError = TruncateAdoText(error, 1024);
        row.UpdatedAt = nowUtc;
        db.SaveChanges();
    }

    public void CompleteAdoStatePush(string id, string state, int rev, DateTime nowUtc)
    {
        using var db = Open();
        var row = db.AdoWorkItems.FirstOrDefault(x => x.Id == id);
        if (row is null)
        {
            return;
        }

        row.State = state;
        row.Rev = rev;
        row.SyncState = null;
        row.PendingState = null;
        row.SyncAttempts = 0;
        row.NextRetryAt = null;
        row.SyncError = null;
        row.LastFetchedAt = nowUtc;
        row.UpdatedAt = nowUtc;
        db.SaveChanges();
    }

    public IReadOnlyList<AdoWorkItemRow> ListDueAdoStatePushes(DateTime nowUtc, int limit = 20)
    {
        using var db = Open();
        return db.AdoWorkItems.AsNoTracking()
            .Where(x => x.DeletedAt == null
                        && x.SyncState == "pending"
                        && x.PendingState != null
                        && (x.NextRetryAt == null || x.NextRetryAt <= nowUtc))
            .OrderBy(x => x.NextRetryAt)
            .ThenBy(x => x.UpdatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToList();
    }

    // ── 状态目录 ───────────────────────────────────────────────────────────

    public IReadOnlyList<AdoStateRow> QueryAdoStates(string projectId, string? workItemType = null)
    {
        using var db = Open();
        var query = db.AdoStates.AsNoTracking().Where(x => x.AdoProjectId == projectId);
        if (!string.IsNullOrWhiteSpace(workItemType))
        {
            query = query.Where(x => x.WorkItemType == workItemType);
        }

        return query.OrderBy(x => x.WorkItemType).ThenBy(x => x.Sort).ThenBy(x => x.Name).ToList();
    }

    public void ReplaceAdoStates(
        string projectId,
        string workItemType,
        IReadOnlyList<AdoStateDto> states,
        DateTime nowUtc)
    {
        using var db = Open();
        using var transaction = db.Database.BeginTransaction();
        var existing = db.AdoStates
            .Where(x => x.AdoProjectId == projectId && x.WorkItemType == workItemType)
            .ToList();
        db.AdoStates.RemoveRange(existing);

        var sort = 0;
        foreach (var state in states)
        {
            db.AdoStates.Add(new AdoStateRow
            {
                AdoProjectId = projectId,
                WorkItemType = workItemType,
                Name = state.Name,
                Category = state.Category,
                Color = state.Color,
                Sort = state.Sort > 0 ? state.Sort : sort,
            });
            sort++;
        }

        db.SaveChanges();
        transaction.Commit();
    }

    // ── 同步记录 / 提醒 ────────────────────────────────────────────────────

    public void AddAdoSyncEvent(AdoSyncEventRow row)
    {
        using var db = Open();
        db.AdoSyncEvents.Add(row);
        db.SaveChanges();
    }

    public IReadOnlyList<AdoSyncEventRow> ListUnnotifiedAdoSyncEvents(int limit = 20)
    {
        using var db = Open();
        return db.AdoSyncEvents.AsNoTracking()
            .Where(x => !x.Ok && !x.Notified)
            .OrderBy(x => x.CreatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToList();
    }

    public void MarkAdoSyncEventsNotified(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        using var db = Open();
        foreach (var row in db.AdoSyncEvents.Where(x => ids.Contains(x.Id)).ToList())
        {
            row.Notified = true;
        }

        db.SaveChanges();
    }

    public IReadOnlyList<AdoSyncEventRow> ListAdoSyncEvents(string? workItemId, int limit = 20)
    {
        using var db = Open();
        var query = db.AdoSyncEvents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(workItemId))
        {
            query = query.Where(x => x.AdoWorkItemId == workItemId);
        }

        return query.OrderByDescending(x => x.CreatedAt).Take(Math.Clamp(limit, 1, 100)).ToList();
    }

    // ── 旧镜像清理 ─────────────────────────────────────────────────────────

    /// <summary>
    /// 一次性清理 v0.10 及以前落在本地表里的 ADO 镜像：
    /// 软删 source=azure-devops 的项目，以及这些项目下的全部任务（含手工子任务）；
    /// 再兜底软删所有仍带 azure-devops 来源的孤立任务。云端数据不动。
    /// </summary>
    public LegacyAdoCleanupResult SoftDeleteLegacyAdoMirror(DateTime nowUtc)
    {
        using var db = Open();
        using var transaction = db.Database.BeginTransaction();
        var restorableUntil = nowUtc.AddDays(7);
        var projects = db.Projects
            .Where(x => x.DeletedAt == null && x.ExternalSource == PlannerConstants.AdoSource)
            .ToList();
        var projectIds = projects.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);

        var todos = db.Todos
            .Where(x => x.DeletedAt == null
                        && (x.ExternalSource == PlannerConstants.AdoSource
                            || (x.ProjectId != null && projectIds.Contains(x.ProjectId))))
            .ToList();

        foreach (var todo in todos)
        {
            todo.DeletedAt = nowUtc;
            todo.RestorableUntil = restorableUntil;
            todo.UpdatedAt = nowUtc;
            todo.Revision++;
        }

        foreach (var iteration in db.Iterations
                     .Where(x => x.DeletedAt == null && x.ProjectId != null && projectIds.Contains(x.ProjectId))
                     .ToList())
        {
            iteration.DeletedAt = nowUtc;
            iteration.UpdatedAt = nowUtc;
            iteration.Revision++;
        }

        foreach (var project in projects)
        {
            foreach (var member in db.ProjectGroupMembers.Where(x => x.ProjectId == project.Id).ToList())
            {
                db.ProjectGroupMembers.Remove(member);
            }

            project.DeletedAt = nowUtc;
            project.UpdatedAt = nowUtc;
            project.Revision++;
        }

        db.SaveChanges();
        transaction.Commit();
        return new LegacyAdoCleanupResult(projects.Count, todos.Count);
    }

    public void DeleteSettingsByPrefix(string prefix)
    {
        using var db = Open();
        var rows = db.AppSettings.Where(x => x.Key.StartsWith(prefix)).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        db.AppSettings.RemoveRange(rows);
        db.SaveChanges();
    }

    private static string? TruncateAdoText(string? value, int max)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= max)
        {
            return value;
        }

        return value[..max];
    }
}

