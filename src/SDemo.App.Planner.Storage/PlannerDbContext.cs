using System.IO;
using Microsoft.EntityFrameworkCore;

namespace SDemo.App.Planner.Storage;

/// <summary>
/// 一个应用一个库（docs/requirements.md §1）。表名与列名固定为 snake_case，
/// 便于排障与 P5 的零服务器导出；不要用 EF 默认的 PascalCase。
/// </summary>
public sealed class PlannerDbContext(DbContextOptions<PlannerDbContext> options) : DbContext(options)
{
    public DbSet<TodoRow> Todos => Set<TodoRow>();

    public DbSet<EventRow> Events => Set<EventRow>();

    public DbSet<ListRow> Lists => Set<ListRow>();

    public DbSet<TagRow> Tags => Set<TagRow>();

    public DbSet<TodoTagRow> TodoTags => Set<TodoTagRow>();

    public DbSet<LinkRow> Links => Set<LinkRow>();

    public DbSet<DraftRow> Drafts => Set<DraftRow>();

    public DbSet<DraftItemRow> DraftItems => Set<DraftItemRow>();

    public DbSet<OutboxRow> Outbox => Set<OutboxRow>();

    public DbSet<OpLogRow> OpLog => Set<OpLogRow>();

    public DbSet<McpAuditRow> McpAudit => Set<McpAuditRow>();

    public DbSet<IdempotencyRow> Idempotency => Set<IdempotencyRow>();

    public DbSet<ProjectRow> Projects => Set<ProjectRow>();

    public DbSet<ProjectGroupRow> ProjectGroups => Set<ProjectGroupRow>();

    public DbSet<ProjectGroupMemberRow> ProjectGroupMembers => Set<ProjectGroupMemberRow>();

    public DbSet<AppSettingRow> AppSettings => Set<AppSettingRow>();

    public DbSet<IterationRow> Iterations => Set<IterationRow>();

    public DbSet<RoutineRow> Routines => Set<RoutineRow>();

    public DbSet<RoutineCheckRow> RoutineChecks => Set<RoutineCheckRow>();

    public DbSet<HolidayRow> Holidays => Set<HolidayRow>();

    public DbSet<AttachmentRow> Attachments => Set<AttachmentRow>();

    public DbSet<TodoProgressRow> TodoProgress => Set<TodoProgressRow>();

    public DbSet<AdoSyncLogRow> AdoSyncLogs => Set<AdoSyncLogRow>();

    public DbSet<AdoProjectRow> AdoProjects => Set<AdoProjectRow>();

    public DbSet<AdoWorkItemRow> AdoWorkItems => Set<AdoWorkItemRow>();

    public DbSet<AdoIterationRow> AdoIterations => Set<AdoIterationRow>();

    public DbSet<AdoStateRow> AdoStates => Set<AdoStateRow>();

    public DbSet<AdoSyncEventRow> AdoSyncEvents => Set<AdoSyncEventRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TodoRow>(entity =>
        {
            entity.ToTable("todo");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(4000);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
            entity.Property(x => x.Priority).HasColumnName("priority");
            entity.Property(x => x.DueAt).HasColumnName("due_at").HasConversion(UtcConverter);
            entity.Property(x => x.CompletedAt).HasColumnName("completed_at").HasConversion(UtcConverter);
            entity.Property(x => x.CompletionNote).HasColumnName("completion_note").HasMaxLength(4000);
            entity.Property(x => x.ArtifactsJson).HasColumnName("artifacts_json");
            entity.Property(x => x.ListId).HasColumnName("list_id").HasMaxLength(64);
            entity.Property(x => x.ProjectId).HasColumnName("project_id").HasMaxLength(64);
            entity.Property(x => x.IterationId).HasColumnName("iteration_id").HasMaxLength(64);
            entity.Property(x => x.Kind).HasColumnName("kind").HasMaxLength(16).IsRequired();
            entity.Property(x => x.ParentTodoId).HasColumnName("parent_todo_id").HasMaxLength(64);
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.Source).HasColumnName("source").HasMaxLength(16).IsRequired();
            entity.Property(x => x.SourceSessionId).HasColumnName("source_session_id").HasMaxLength(128);
            entity.Property(x => x.SourceExcerpt).HasColumnName("source_excerpt").HasMaxLength(1024);
            entity.Property(x => x.ExternalSource).HasColumnName("external_source").HasMaxLength(32);
            entity.Property(x => x.ExternalId).HasColumnName("external_id").HasMaxLength(64);
            entity.Property(x => x.ExternalRev).HasColumnName("external_rev");
            entity.Property(x => x.ExternalUrl).HasColumnName("external_url").HasMaxLength(1024);
            entity.Property(x => x.ExternalState).HasColumnName("external_state").HasMaxLength(32);
            entity.Property(x => x.ExternalAssignedTo).HasColumnName("external_assigned_to").HasMaxLength(200);
            entity.Property(x => x.ExternalIterationPath).HasColumnName("external_iteration_path").HasMaxLength(512);
            entity.Property(x => x.ExternalPriority).HasColumnName("external_priority");
            entity.Property(x => x.ExternalChangedAt).HasColumnName("external_changed_at").HasConversion(UtcConverter);
            entity.Property(x => x.ExternalSnapshot).HasColumnName("external_snapshot");
            entity.Property(x => x.AdoSyncState).HasColumnName("ado_sync_state").HasMaxLength(16);
            entity.Property(x => x.AdoSyncError).HasColumnName("ado_sync_error").HasMaxLength(1024);
            entity.Property(x => x.AdoPendingStatus).HasColumnName("ado_pending_status").HasMaxLength(16);
            entity.Property(x => x.AdoSyncAttempts).HasColumnName("ado_sync_attempts");
            entity.Property(x => x.AdoNextRetryAt).HasColumnName("ado_next_retry_at").HasConversion(UtcConverter);
            entity.Property(x => x.AdoLastSyncedAt).HasColumnName("ado_last_synced_at").HasConversion(UtcConverter);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.Property(x => x.RestorableUntil).HasColumnName("restorable_until").HasConversion(UtcConverter);
            entity.Property(x => x.FtsRowId).HasColumnName("fts_row_id");
            entity.HasIndex(x => x.DueAt);
            entity.HasIndex(x => x.Status);
            entity.HasIndex(x => x.ListId);
            entity.HasIndex(x => x.ProjectId);
            entity.HasIndex(x => x.IterationId);
            entity.HasIndex(x => x.DeletedAt);
            entity.HasIndex(x => new { x.ExternalSource, x.ExternalId });
            entity.HasIndex(x => new { x.AdoSyncState, x.AdoNextRetryAt });
        });

        modelBuilder.Entity<AdoProjectRow>(entity =>
        {
            entity.ToTable("ado_project");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.AdoProject).HasColumnName("ado_project").HasMaxLength(200).IsRequired();
            entity.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.AssignedTo).HasColumnName("assigned_to").HasMaxLength(200);
            entity.Property(x => x.IterationPathsJson).HasColumnName("iteration_paths_json");
            entity.Property(x => x.SkipClosed).HasColumnName("skip_closed");
            entity.Property(x => x.AutoFetch).HasColumnName("auto_fetch");
            entity.Property(x => x.LastSyncAt).HasColumnName("last_sync_at").HasConversion(UtcConverter);
            entity.Property(x => x.LastSyncOk).HasColumnName("last_sync_ok");
            entity.Property(x => x.LastSyncMessage).HasColumnName("last_sync_message").HasMaxLength(1024);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.AdoProject).IsUnique();
            entity.HasIndex(x => x.DeletedAt);
        });

        modelBuilder.Entity<AdoWorkItemRow>(entity =>
        {
            entity.ToTable("ado_work_item");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.AdoProjectId).HasColumnName("ado_project_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.ExternalId).HasColumnName("external_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Rev).HasColumnName("rev");
            entity.Property(x => x.Type).HasColumnName("type").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(400).IsRequired();
            entity.Property(x => x.Notes).HasColumnName("notes");
            entity.Property(x => x.State).HasColumnName("state").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(128);
            entity.Property(x => x.AssignedTo).HasColumnName("assigned_to").HasMaxLength(200);
            entity.Property(x => x.IterationPath).HasColumnName("iteration_path").HasMaxLength(512);
            entity.Property(x => x.Priority).HasColumnName("priority");
            entity.Property(x => x.Tags).HasColumnName("tags").HasMaxLength(1024);
            entity.Property(x => x.ParentExternalId).HasColumnName("parent_external_id").HasMaxLength(64);
            entity.Property(x => x.ChangedAt).HasColumnName("changed_at").HasConversion(UtcConverter);
            entity.Property(x => x.Url).HasColumnName("url").HasMaxLength(1024);
            entity.Property(x => x.SyncState).HasColumnName("sync_state").HasMaxLength(16);
            entity.Property(x => x.PendingState).HasColumnName("pending_state").HasMaxLength(64);
            entity.Property(x => x.SyncAttempts).HasColumnName("sync_attempts");
            entity.Property(x => x.NextRetryAt).HasColumnName("next_retry_at").HasConversion(UtcConverter);
            entity.Property(x => x.SyncError).HasColumnName("sync_error").HasMaxLength(1024);
            entity.Property(x => x.LastFetchedAt).HasColumnName("last_fetched_at").HasConversion(UtcConverter);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => new { x.AdoProjectId, x.ExternalId }).IsUnique();
            entity.HasIndex(x => x.DeletedAt);
            entity.HasIndex(x => new { x.SyncState, x.NextRetryAt });
            entity.HasIndex(x => x.State);
        });

        modelBuilder.Entity<AdoIterationRow>(entity =>
        {
            entity.ToTable("ado_iteration");
            entity.HasKey(x => new { x.AdoProjectId, x.ExternalId });
            entity.Property(x => x.AdoProjectId).HasColumnName("ado_project_id").HasMaxLength(64);
            entity.Property(x => x.ExternalId).HasColumnName("external_id").HasMaxLength(128);
            entity.Property(x => x.Path).HasColumnName("path").HasMaxLength(512).IsRequired();
            entity.Property(x => x.ParentPath).HasColumnName("parent_path").HasMaxLength(512);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.StartAt).HasColumnName("start_at").HasConversion(UtcConverter);
            entity.Property(x => x.EndAt).HasColumnName("end_at").HasConversion(UtcConverter);
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcRequiredConverter);
            entity.HasIndex(x => new { x.AdoProjectId, x.Path });
        });

        modelBuilder.Entity<AdoStateRow>(entity =>
        {
            entity.ToTable("ado_state");
            entity.HasKey(x => new { x.AdoProjectId, x.WorkItemType, x.Name });
            entity.Property(x => x.AdoProjectId).HasColumnName("ado_project_id").HasMaxLength(64);
            entity.Property(x => x.WorkItemType).HasColumnName("work_item_type").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(64);
            entity.Property(x => x.Category).HasColumnName("category").HasMaxLength(32);
            entity.Property(x => x.Color).HasColumnName("color").HasMaxLength(32);
            entity.Property(x => x.Sort).HasColumnName("sort");
        });

        modelBuilder.Entity<AdoSyncEventRow>(entity =>
        {
            entity.ToTable("ado_sync_event");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.AdoProjectId).HasColumnName("ado_project_id").HasMaxLength(64);
            entity.Property(x => x.AdoWorkItemId).HasColumnName("ado_work_item_id").HasMaxLength(64);
            entity.Property(x => x.Direction).HasColumnName("direction").HasMaxLength(16).IsRequired();
            entity.Property(x => x.Ok).HasColumnName("ok");
            entity.Property(x => x.Message).HasColumnName("message").HasMaxLength(1024).IsRequired();
            entity.Property(x => x.Notified).HasColumnName("notified");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.HasIndex(x => new { x.Ok, x.Notified });
            entity.HasIndex(x => x.AdoWorkItemId);
            entity.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<AdoSyncLogRow>(entity =>
        {
            entity.ToTable("ado_sync_log");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.TodoId).HasColumnName("todo_id").HasMaxLength(64);
            entity.Property(x => x.ProjectId).HasColumnName("project_id").HasMaxLength(64);
            entity.Property(x => x.Direction).HasColumnName("direction").HasMaxLength(16).IsRequired();
            entity.Property(x => x.Ok).HasColumnName("ok");
            entity.Property(x => x.Message).HasColumnName("message").HasMaxLength(1024).IsRequired();
            entity.Property(x => x.Detail).HasColumnName("detail");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.Notified).HasColumnName("notified");
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => x.Notified);
            entity.HasIndex(x => x.TodoId);
            entity.HasIndex(x => x.ProjectId);
        });

        modelBuilder.Entity<ProjectRow>(entity =>
        {
            entity.ToTable("project");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(4000);
            entity.Property(x => x.Color).HasColumnName("color").HasMaxLength(32).IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
            entity.Property(x => x.StartAt).HasColumnName("start_at").HasConversion(UtcConverter);
            entity.Property(x => x.TargetAt).HasColumnName("target_at").HasConversion(UtcConverter);
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.ExternalSource).HasColumnName("external_source").HasMaxLength(32);
            entity.Property(x => x.ExternalId).HasColumnName("external_id").HasMaxLength(64);
            entity.Property(x => x.ExternalUrl).HasColumnName("external_url").HasMaxLength(1024);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.Status);
            entity.HasIndex(x => x.DeletedAt);
            entity.HasIndex(x => new { x.ExternalSource, x.ExternalId });
        });

        modelBuilder.Entity<ProjectGroupRow>(entity =>
        {
            entity.ToTable("project_group");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Color).HasColumnName("color").HasMaxLength(32).IsRequired();
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.DeletedAt);
        });

        modelBuilder.Entity<ProjectGroupMemberRow>(entity =>
        {
            entity.ToTable("project_group_member");
            entity.HasKey(x => new { x.ProjectGroupId, x.ProjectId });
            entity.Property(x => x.ProjectGroupId).HasColumnName("project_group_id").HasMaxLength(64);
            entity.Property(x => x.ProjectId).HasColumnName("project_id").HasMaxLength(64);
            entity.HasIndex(x => x.ProjectId);
        });

        modelBuilder.Entity<AttachmentRow>(entity =>
        {
            entity.ToTable("attachment");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.OwnerType).HasColumnName("owner_type").HasMaxLength(16).IsRequired();
            entity.Property(x => x.OwnerId).HasColumnName("owner_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            entity.Property(x => x.RelativePath).HasColumnName("relative_path").HasMaxLength(512).IsRequired();
            entity.Property(x => x.Extension).HasColumnName("extension").HasMaxLength(32);
            entity.Property(x => x.SizeBytes).HasColumnName("size_bytes");
            entity.Property(x => x.Sha256).HasColumnName("sha256").HasMaxLength(64);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => new { x.OwnerType, x.OwnerId });
            entity.HasIndex(x => x.DeletedAt);
        });

        modelBuilder.Entity<TodoProgressRow>(entity =>
        {
            entity.ToTable("todo_progress");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.TodoId).HasColumnName("todo_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(80).IsRequired();
            entity.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(2000);
            entity.Property(x => x.Percent).HasColumnName("percent");
            entity.Property(x => x.ArtifactsJson).HasColumnName("artifacts_json").HasMaxLength(4000);
            entity.Property(x => x.OccurredAt).HasColumnName("occurred_at").HasConversion(UtcRequiredConverter);
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcRequiredConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcRequiredConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => new { x.TodoId, x.OccurredAt });
            entity.HasIndex(x => x.DeletedAt);
        });

        modelBuilder.Entity<AppSettingRow>(entity =>
        {
            entity.ToTable("app_setting");
            entity.HasKey(x => x.Key);
            entity.Property(x => x.Key).HasColumnName("key").HasMaxLength(100);
            entity.Property(x => x.Value).HasColumnName("value").HasMaxLength(4000).IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
        });

        modelBuilder.Entity<IterationRow>(entity =>
        {            entity.ToTable("iteration");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.ProjectId).HasColumnName("project_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.ParentId).HasColumnName("parent_id").HasMaxLength(64);
            entity.Property(x => x.Level).HasColumnName("level").HasMaxLength(8).IsRequired();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Goal).HasColumnName("goal").HasMaxLength(4000);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
            entity.Property(x => x.StartAt).HasColumnName("start_at").HasConversion(UtcConverter);
            entity.Property(x => x.EndAt).HasColumnName("end_at").HasConversion(UtcConverter);
            entity.Property(x => x.CompletedAt).HasColumnName("completed_at").HasConversion(UtcConverter);
            entity.Property(x => x.CompletionNote).HasColumnName("completion_note").HasMaxLength(4000);
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.ExternalSource).HasColumnName("external_source").HasMaxLength(32);
            entity.Property(x => x.ExternalId).HasColumnName("external_id").HasMaxLength(64);
            entity.Property(x => x.ExternalUrl).HasColumnName("external_url").HasMaxLength(1024);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.ProjectId);
            entity.HasIndex(x => new { x.ProjectId, x.ParentId });
            entity.HasIndex(x => x.DeletedAt);
            entity.HasIndex(x => new { x.ExternalSource, x.ExternalId });
        });

        modelBuilder.Entity<RoutineRow>(entity =>
        {
            entity.ToTable("routine");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Emoji).HasColumnName("emoji").HasMaxLength(16).IsRequired();
            entity.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(4000);
            entity.Property(x => x.DaysMask).HasColumnName("days_mask");
            entity.Property(x => x.TimeOfDay).HasColumnName("time_of_day").HasMaxLength(5);
            entity.Property(x => x.IntervalMinutes).HasColumnName("interval_minutes");
            entity.Property(x => x.ActiveEnd).HasColumnName("active_end").HasMaxLength(5);
            entity.Property(x => x.OnceAt).HasColumnName("once_at").HasConversion(UtcConverter);
            entity.Property(x => x.TargetCount).HasColumnName("target_count");
            entity.Property(x => x.Remind).HasColumnName("remind");
            entity.Property(x => x.Enabled).HasColumnName("enabled");
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.LastFiredAt).HasColumnName("last_fired_at").HasConversion(UtcConverter);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.Enabled);
            entity.HasIndex(x => x.DeletedAt);
        });

        modelBuilder.Entity<RoutineCheckRow>(entity =>
        {
            entity.ToTable("routine_check");
            entity.HasKey(x => new { x.RoutineId, x.LocalDate });
            entity.Property(x => x.RoutineId).HasColumnName("routine_id").HasMaxLength(64);
            entity.Property(x => x.LocalDate).HasColumnName("local_date").HasMaxLength(10);
            entity.Property(x => x.Count).HasColumnName("count");
            entity.Property(x => x.LastCompletedAt).HasColumnName("last_completed_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.LocalDate);
        });

        modelBuilder.Entity<HolidayRow>(entity =>
        {
            entity.ToTable("holiday");
            entity.HasKey(x => x.Date);
            entity.Property(x => x.Date).HasColumnName("date").HasMaxLength(10);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(x => x.IsWorkday).HasColumnName("is_workday");
            entity.Property(x => x.Source).HasColumnName("source").HasMaxLength(16).IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.Date);
        });

        modelBuilder.Entity<EventRow>(entity =>
        {
            entity.ToTable("event");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(4000);
            entity.Property(x => x.StartAt).HasColumnName("start_at").HasConversion(UtcRequiredConverter).IsRequired();
            entity.Property(x => x.EndAt).HasColumnName("end_at").HasConversion(UtcRequiredConverter).IsRequired();
            entity.Property(x => x.Location).HasColumnName("location").HasMaxLength(256);
            entity.Property(x => x.ParticipantsJson).HasColumnName("participants_json");
            entity.Property(x => x.LinkedTodoId).HasColumnName("linked_todo_id").HasMaxLength(64);
            entity.Property(x => x.ListId).HasColumnName("list_id").HasMaxLength(64);
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.Source).HasColumnName("source").HasMaxLength(16).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
            entity.Property(x => x.DeletedAt).HasColumnName("deleted_at").HasConversion(UtcConverter);
            entity.Property(x => x.RestorableUntil).HasColumnName("restorable_until").HasConversion(UtcConverter);
            entity.HasIndex(x => x.StartAt);
            entity.HasIndex(x => x.DeletedAt);
        });

        modelBuilder.Entity<ListRow>(entity =>
        {
            entity.ToTable("list");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Color).HasColumnName("color").HasMaxLength(32);
            entity.Property(x => x.IsDefault).HasColumnName("is_default");
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasConversion(UtcConverter);
        });

        modelBuilder.Entity<TagRow>(entity =>
        {
            entity.ToTable("tag");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(32).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<TodoTagRow>(entity =>
        {
            entity.ToTable("todo_tag");
            entity.HasKey(x => new { x.TodoId, x.TagId });
            entity.Property(x => x.TodoId).HasColumnName("todo_id").HasMaxLength(64);
            entity.Property(x => x.TagId).HasColumnName("tag_id").HasMaxLength(64);
            entity.HasIndex(x => x.TodoId);
        });

        modelBuilder.Entity<LinkRow>(entity =>
        {
            entity.ToTable("link");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.OwnerType).HasColumnName("owner_type").HasMaxLength(16).IsRequired();
            entity.Property(x => x.OwnerId).HasColumnName("owner_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Uri).HasColumnName("uri").HasMaxLength(2048).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.HasIndex(x => new { x.OwnerType, x.OwnerId });
        });

        modelBuilder.Entity<DraftRow>(entity =>
        {
            entity.ToTable("draft");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
            entity.Property(x => x.Source).HasColumnName("source").HasMaxLength(16).IsRequired();
            entity.Property(x => x.SourceSessionId).HasColumnName("source_session_id").HasMaxLength(128);
            entity.Property(x => x.ListId).HasColumnName("list_id").HasMaxLength(64);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.AcceptedAt).HasColumnName("accepted_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<DraftItemRow>(entity =>
        {
            entity.ToTable("draft_item");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").HasMaxLength(64);
            entity.Property(x => x.DraftId).HasColumnName("draft_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(4000);
            entity.Property(x => x.DueAt).HasColumnName("due_at").HasConversion(UtcConverter);
            entity.Property(x => x.Priority).HasColumnName("priority");
            entity.Property(x => x.Excerpt).HasColumnName("excerpt").HasMaxLength(1024).IsRequired();
            entity.Property(x => x.SuspectDuplicateOf).HasColumnName("suspect_duplicate_of").HasMaxLength(64);
            entity.Property(x => x.Sort).HasColumnName("sort");
            entity.Property(x => x.Decision).HasColumnName("decision").HasMaxLength(16).IsRequired();
            entity.HasIndex(x => x.DraftId);
        });

        modelBuilder.Entity<OutboxRow>(entity =>
        {
            entity.ToTable("outbox");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(x => x.EntityType).HasColumnName("entity_type").HasMaxLength(16).IsRequired();
            entity.Property(x => x.EntityId).HasColumnName("entity_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Op).HasColumnName("op").HasMaxLength(16).IsRequired();
            entity.Property(x => x.Revision).HasColumnName("revision");
            entity.Property(x => x.PayloadJson).HasColumnName("payload_json").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.Property(x => x.SyncedAt).HasColumnName("synced_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<OpLogRow>(entity =>
        {
            entity.ToTable("op_log");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(x => x.EntityType).HasColumnName("entity_type").HasMaxLength(16).IsRequired();
            entity.Property(x => x.EntityId).HasColumnName("entity_id").HasMaxLength(64).IsRequired();
            entity.Property(x => x.Op).HasColumnName("op").HasMaxLength(16).IsRequired();
            entity.Property(x => x.BeforeJson).HasColumnName("before_json");
            entity.Property(x => x.AfterJson).HasColumnName("after_json");
            entity.Property(x => x.Actor).HasColumnName("actor").HasMaxLength(16).IsRequired();
            entity.Property(x => x.RequestId).HasColumnName("request_id").HasMaxLength(64);
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(256);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.HasIndex(x => new { x.EntityType, x.EntityId });
        });

        modelBuilder.Entity<McpAuditRow>(entity =>
        {
            entity.ToTable("mcp_audit");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(x => x.Tool).HasColumnName("tool").HasMaxLength(64).IsRequired();
            entity.Property(x => x.ParamsSummary).HasColumnName("params_summary").HasMaxLength(512).IsRequired();
            entity.Property(x => x.ItemCount).HasColumnName("item_count");
            entity.Property(x => x.ResultCode).HasColumnName("result_code").HasMaxLength(32).IsRequired();
            entity.Property(x => x.DurationMs).HasColumnName("duration_ms");
            entity.Property(x => x.RequestId).HasColumnName("request_id").HasMaxLength(64);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.Tool);
        });

        modelBuilder.Entity<IdempotencyRow>(entity =>
        {
            entity.ToTable("idempotency");
            entity.HasKey(x => x.ClientRequestId);
            entity.Property(x => x.ClientRequestId).HasColumnName("client_request_id").HasMaxLength(128);
            entity.Property(x => x.ResponseJson).HasColumnName("response_json").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").HasConversion(UtcConverter);
            entity.HasIndex(x => x.CreatedAt);
        });
    }

    /// <summary>SQLite 读出的 DateTime 没有 Kind；统一标成 UTC，避免二次转换漂移。</summary>
    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?> UtcConverter =
        new(v => v, v => v == null ? null : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));

    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime> UtcRequiredConverter =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}

/// <summary>
/// 设计时工厂：给 <c>dotnet ef migrations add</c> 用，落到临时库，不碰用户数据目录。
/// </summary>
public sealed class PlannerDesignTimeDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<PlannerDbContext>
{
    public PlannerDbContext CreateDbContext(string[] args)
    {
        var path = Path.Combine(Path.GetTempPath(), "sdemo-planner-design.db");
        var options = new DbContextOptionsBuilder<PlannerDbContext>()
            .UseSqlite($"Data Source={path}")
            .Options;
        return new PlannerDbContext(options);
    }
}
