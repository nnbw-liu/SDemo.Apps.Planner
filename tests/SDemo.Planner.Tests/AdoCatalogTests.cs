using System.Net;
using SDemo.App.Planner.Contracts;
using SDemo.App.Planner.Core;
using SDemo.App.Planner.Storage;

namespace SDemo.Planner.Tests;

/// <summary>
/// v0.11 的 ADO 独立目录：连接设置、旧镜像清理、工作项查询、状态队列与失败提醒。
/// 这些用例不访问网络；HTTP 客户端只作为 AdoService 的构造依赖。
/// </summary>
public sealed class AdoCatalogTests
{
    [Fact]
    public void Connection_RoundTrips_AndNeverReturnsPat()
    {
        using var host = new TestHost();
        var ado = CreateService(host);

        ado.SaveConnection(new AdoConnectionInput
        {
            Enabled = true,
            CollectionUrl = "http://ado.local:8080/Utilities/",
            Pat = "secret-pat",
        });

        var loaded = ado.GetConnection();
        Assert.True(loaded.Enabled);
        Assert.Equal("http://ado.local:8080/Utilities", loaded.CollectionUrl);
        Assert.True(loaded.HasPat);
        Assert.DoesNotContain("secret-pat", System.Text.Json.JsonSerializer.Serialize(loaded));

        // 空 PAT 表示沿用旧值；ClearPat 才清空。
        ado.SaveConnection(new AdoConnectionInput
        {
            Enabled = true,
            CollectionUrl = "http://ado.local:8080/Utilities",
            Pat = string.Empty,
        });
        Assert.True(ado.GetConnection().HasPat);

        ado.SaveConnection(new AdoConnectionInput
        {
            Enabled = false,
            CollectionUrl = "http://ado.local:8080/Utilities",
            ClearPat = true,
        });
        Assert.False(ado.GetConnection().Enabled);
        Assert.False(ado.GetConnection().HasPat);
    }

    [Fact]
    public void AutoFetchSettings_ClampAndPersist()
    {
        using var host = new TestHost();
        var ado = CreateService(host);

        var defaults = ado.GetAutoFetchSettings();
        Assert.False(defaults.Enabled);
        Assert.Equal(15, defaults.IntervalMinutes);
        Assert.Equal(8, defaults.TimeoutSeconds);

        var saved = ado.SaveAutoFetchSettings(new AdoAutoFetchSettingsDto
        {
            Enabled = true,
            IntervalMinutes = 1,
            TimeoutSeconds = 999,
        });
        Assert.True(saved.Enabled);
        Assert.Equal(5, saved.IntervalMinutes);
        Assert.Equal(60, saved.TimeoutSeconds);
    }

    [Fact]
    public void Cleanup_SoftDeletesLegacyMirror_ButKeepsLocalWork()
    {
        using var host = new TestHost();
        var localProject = host.Service.CreateProject(
            new ProjectInput { Name = "本地项目" },
            WriteContext.Manual());
        var localTask = host.Service.CreateTodos(
            [new TodoCreateInput { Title = "本地任务", ProjectId = localProject.Id }],
            WriteContext.Manual()).Items.Single();

        var legacyProject = host.Service.CreateProject(
            new ProjectInput { Name = "旧 ADO 镜像" },
            WriteContext.Manual());
        var legacyTask = host.Service.CreateTodos(
            [new TodoCreateInput { Title = "旧 ADO 任务", ProjectId = legacyProject.Id }],
            WriteContext.Manual()).Items.Single();
        var childTask = host.Service.CreateTodos(
            [new TodoCreateInput { Title = "镜像项目下手写任务", ProjectId = legacyProject.Id }],
            WriteContext.Manual()).Items.Single();

        using (var db = host.Store.Open())
        {
            var project = db.Projects.Single(x => x.Id == legacyProject.Id);
            project.ExternalSource = PlannerConstants.AdoSource;
            project.ExternalId = "ado-project-1";
            var task = db.Todos.Single(x => x.Id == legacyTask.Id);
            task.ExternalSource = PlannerConstants.AdoSource;
            task.ExternalId = "101";
            db.SaveChanges();
        }

        var result = host.Store.SoftDeleteLegacyAdoMirror(DateTime.UtcNow);
        Assert.Equal(1, result.Projects);
        Assert.Equal(2, result.Todos);

        var projects = host.Service.ListProjects();
        Assert.Contains(projects, x => x.Id == localProject.Id);
        Assert.DoesNotContain(projects, x => x.Id == legacyProject.Id);

        // 本地任务不受影响；旧镜像下的手写任务也被软删（用户要求整项目删除）。
        Assert.NotNull(host.Service.GetTodo(localTask.Id));
        Assert.NotNull(host.Service.GetTodo(childTask.Id, includeDeleted: true));
        Assert.True(host.Service.GetTodo(childTask.Id, includeDeleted: true)!.DeletedAt is not null);
    }

    [Fact]
    public void Catalog_QueryFiltersByProjectStateTypeAndSearch()
    {
        using var host = new TestHost();
        var ado = CreateService(host);
        var project = NewProject(host, "ado-p1", "Demo");
        var other = NewProject(host, "ado-p2", "Other");

        host.Store.ApplyAdoSnapshot(project.Id,
        [
            WorkItem("1", "登录失败", "Bug", "活动", "登录页点不动", 2, "张三"),
            WorkItem("2", "补测试", "Task", "新建", "补齐单元测试", 3, "李四"),
            WorkItem("3", "登录优化", "Task", "已关闭", "关闭态", null, null),
        ], DateTime.UtcNow);
        host.Store.ApplyAdoSnapshot(other.Id,
        [
            WorkItem("4", "别的项目", "Bug", "活动", "不应命中", 1, "王五"),
        ], DateTime.UtcNow);

        var hits = ado.QueryWorkItems(new AdoWorkItemQuery
        {
            ProjectId = project.Id,
            State = "活动",
            Type = "Bug",
            Search = "登录",
        });

        var item = Assert.Single(hits);
        Assert.Equal("1", item.ExternalId);
        Assert.Equal("张三", item.AssignedTo);
        Assert.Equal(2, item.AdoPriority);

        Assert.Equal(3, ado.QueryWorkItems(new AdoWorkItemQuery { ProjectId = project.Id }).Count);
        Assert.Equal(2, ado.QueryWorkItems(new AdoWorkItemQuery { State = "活动" }).Count);
        Assert.Empty(ado.QueryWorkItems(new AdoWorkItemQuery { Search = "不存在的关键字" }));
    }

    [Fact]
    public void StateQueue_OnlyReturnsDueItems_AndKeepsTargetState()
    {
        using var host = new TestHost();
        var ado = CreateService(host);
        var project = NewProject(host, "ado-p1", "Demo");
        host.Store.ApplyAdoSnapshot(project.Id,
            [WorkItem("1", "离线改状态", "Task", "新建", null, 3, null)], DateTime.UtcNow);

        var item = ado.QueryWorkItems(new AdoWorkItemQuery { ProjectId = project.Id }).Single();
        Assert.NotNull(item.Id);
        host.Store.QueueAdoState(item.Id!, "已关闭", "连不上", DateTime.UtcNow);

        var due = host.Store.ListDueAdoStatePushes(DateTime.UtcNow);
        var queued = Assert.Single(due);
        Assert.Equal("已关闭", queued.PendingState);
        Assert.Equal("pending", queued.SyncState);
        Assert.Equal(0, queued.SyncAttempts);

        var later = DateTime.UtcNow.AddMinutes(10);
        host.Store.MarkAdoStateAttempt(item.Id, 1, later, "仍然连不上", permanent: false, DateTime.UtcNow);
        Assert.Empty(host.Store.ListDueAdoStatePushes(DateTime.UtcNow));
        Assert.Single(host.Store.ListDueAdoStatePushes(later));

        host.Store.MarkAdoStateAttempt(item.Id, 3, null, "彻底失败", permanent: true, DateTime.UtcNow);
        Assert.Empty(host.Store.ListDueAdoStatePushes(later));
        Assert.Equal("failed", host.Store.GetAdoWorkItem(item.Id)!.SyncState);
    }

    [Fact]
    public void FailedSyncEvents_AreCollectedOnceForNotices()
    {
        using var host = new TestHost();
        var ado = CreateService(host);
        host.Store.AddAdoSyncEvent(new AdoSyncEventRow
        {
            Id = "evt1",
            AdoProjectId = "p1",
            AdoWorkItemId = "w1",
            Direction = "push",
            Ok = false,
            Message = "连不上 Azure DevOps",
            CreatedAt = DateTime.UtcNow,
        });
        host.Store.AddAdoSyncEvent(new AdoSyncEventRow
        {
            Id = "evt2",
            Direction = "pull",
            Ok = true,
            Message = "ok",
            CreatedAt = DateTime.UtcNow,
        });

        var notices = ado.CollectNotices();
        var notice = Assert.Single(notices);
        Assert.Equal("w1", notice.WorkItemId);
        Assert.Contains("连不上", notice.Message);

        ado.MarkNoticesNotified(notices);
        Assert.Empty(ado.CollectNotices());
    }

    [Fact]
    public async Task SyncProject_WhenConnectionMissing_ReturnsFailureWithoutThrowing()
    {
        using var host = new TestHost();
        var ado = CreateService(host);
        var project = NewProject(host, "ado-p1", "Demo");

        var result = await ado.SyncProjectAsync(project.Id);

        Assert.False(result.Ok);
        Assert.Contains("连接未配置", result.Message);
        Assert.False(host.Store.GetAdoProject(project.Id)!.LastSyncOk);
    }

    [Fact]
    public async Task ChangeState_OnNetworkFailure_QueuesAndRetriesLater()
    {
        using var host = new TestHost();
        var ado = CreateService(host);
        ado.SaveConnection(new AdoConnectionInput
        {
            Enabled = true,
            CollectionUrl = "http://ado.local:8080/Utilities",
            Pat = "pat",
        });
        var project = NewProject(host, "ado-p1", "Demo");
        host.Store.ApplyAdoSnapshot(project.Id,
            [WorkItem("1", "离线改状态", "Task", "新建", null, 3, null)], DateTime.UtcNow);
        var item = ado.QueryWorkItems(new AdoWorkItemQuery { ProjectId = project.Id }).Single();

        var result = await ado.ChangeStateAsync(item.Id!, "已关闭");

        Assert.True(result.Queued);
        var queued = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal("pending", queued.SyncState);
        Assert.Equal("已关闭", queued.PendingState);

        var pushed = await ado.PushDueStatesAsync();
        Assert.Equal(1, pushed);
        var retried = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal(1, retried.SyncAttempts);
        Assert.NotNull(retried.NextRetryAt);
        Assert.Equal("pending", retried.SyncState);
    }

    private static AdoService CreateService(TestHost host)
        => new(host.Store, new AdoClient(new HttpClient(new NoNetworkHandler())));

    private static AdoProjectRow NewProject(TestHost host, string externalId, string name)
    {
        var row = new AdoProjectRow
        {
            Id = "adop_" + externalId,
            AdoProject = externalId,
            DisplayName = name,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        host.Store.InsertAdoProject(row);
        return row;
    }

    private static AdoWorkItemDto WorkItem(
        string externalId,
        string title,
        string type,
        string state,
        string? notes,
        int? priority,
        string? assignedTo)
        => new()
        {
            ExternalId = externalId,
            Rev = 1,
            Title = title,
            Notes = notes,
            Type = type,
            State = state,
            AdoPriority = priority,
            AssignedTo = assignedTo,
            Url = "http://ado.local/workitems/" + externalId,
        };

    private sealed class NoNetworkHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }
}
