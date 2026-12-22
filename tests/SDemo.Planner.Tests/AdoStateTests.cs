using System.Net;
using System.Text;
using SDemo.App.Planner.Contracts;
using SDemo.App.Planner.Core;
using SDemo.App.Planner.Storage;

namespace SDemo.Planner.Tests;

/// <summary>
/// ADO 云端只读规则：状态只跟随云端刷新；连不上云端时项目标记为断开连接，
/// 且本地缓存状态保持不变，不产生待回写队列，也不会向云端发 PATCH。
/// </summary>
public sealed class AdoStateTests
{
    [Fact]
    public async Task RefreshWorkItem_Online_UpdatesStateToCloud_AndMarksConnected()
    {
        using var host = new TestHost();
        var handler = new CloudStateHandler();
        var ado = CreateService(host, handler);
        var item = Seed(host, ado);

        var result = await ado.RefreshWorkItemAsync(item.Id!);

        Assert.True(result.Ok);
        Assert.Equal("已关闭", result.WorkItem!.State);
        Assert.Equal(3, result.WorkItem.Rev);
        Assert.Equal(item.Id, result.WorkItem.Id);
        Assert.Equal(0, handler.PatchCalls);

        var cached = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal("已关闭", cached.State);
        Assert.Equal(3, cached.Rev);
        Assert.Null(cached.SyncState);
        Assert.Null(cached.PendingState);
        Assert.True(host.Store.GetAdoProject("adop_state_test")!.LastSyncOk);
    }

    [Fact]
    public async Task RefreshWorkItem_ConnectionFailure_MarksDisconnected_AndKeepsCloudStateUnchanged()
    {
        using var host = new TestHost();
        var handler = new CloudStateHandler { FailGet = true };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado);

        var result = await ado.RefreshWorkItemAsync(item.Id!);

        Assert.False(result.Ok);
        Assert.Contains("断开连接", result.Message);

        var cached = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal("新建", cached.State);
        Assert.Equal(2, cached.Rev);
        Assert.Null(cached.SyncState);
        Assert.Null(cached.PendingState);

        var project = host.Store.GetAdoProject("adop_state_test")!;
        Assert.False(project.LastSyncOk);
        Assert.Contains("断开连接", project.LastSyncMessage);
    }

    [Fact]
    public async Task RefreshWorkItem_CloudServerError_AlsoMarksDisconnected_WithoutMutatingState()
    {
        using var host = new TestHost();
        var handler = new CloudStateHandler { FailWithServerError = true };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado);

        var result = await ado.RefreshWorkItemAsync(item.Id!);

        Assert.False(result.Ok);
        Assert.Contains("断开连接", result.Message);
        var cached = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal("新建", cached.State);
        Assert.False(host.Store.GetAdoProject("adop_state_test")!.LastSyncOk);
        Assert.Equal(0, handler.PatchCalls);
    }

    [Fact]
    public async Task SyncProject_StoresCloudIterations_AndMarksProjectConnected()
    {
        using var host = new TestHost();
        var handler = new FullCatalogHandler();
        var ado = CreateService(host, handler);

        var result = await ado.AddProjectAsync(new AdoProjectInput { AdoProject = "Demo" });

        Assert.True(result.Ok, result.Message);
        var project = Assert.Single(ado.ListProjects());
        Assert.True(project.IsConnected);
        Assert.True(project.LastSyncOk);
        Assert.Equal(1, project.IterationCount);

        var iterations = ado.GetIterations(project.Id);
        Assert.Equal(2, iterations.Count);
        Assert.Equal("Demo\\迭代", iterations[0].Path);
        Assert.Equal("Demo\\迭代\\3.0.1", iterations[1].Path);
        Assert.NotNull(iterations[1].StartAt);

        var item = Assert.Single(ado.QueryWorkItems(new AdoWorkItemQuery { ProjectId = project.Id }));
        Assert.Equal("活动", item.State);
        Assert.Equal("Demo\\3.0.1", item.IterationPath);
        Assert.Equal("Task", item.Type);
    }

    [Fact]
    public async Task SyncProject_WhenCloudChanges_RaisesUpdateNotice_AndRespectsToggle()
    {
        using var host = new TestHost();
        var handler = new FullCatalogHandler();
        var ado = CreateService(host, handler);

        var added = await ado.AddProjectAsync(new AdoProjectInput { AdoProject = "Demo" });
        Assert.True(added.Ok, added.Message);
        var project = Assert.Single(ado.ListProjects());
        Assert.Empty(ado.CollectNotices());

        var unchanged = await ado.SyncProjectAsync(project.Id, notifyFailure: false);
        Assert.True(unchanged.Ok);
        Assert.Equal(0, unchanged.WorkItemsUpdated);
        Assert.Empty(ado.CollectNotices());

        handler.ItemState = "已解决";
        var changed = await ado.SyncProjectAsync(project.Id, notifyFailure: false);
        Assert.True(changed.Ok);
        Assert.Equal(1, changed.WorkItemsUpdated);
        var notice = Assert.Single(ado.CollectNotices());
        Assert.Equal("ADO 云端有更新", notice.Title);
        Assert.Contains("新增 0", notice.Message);
        Assert.Contains("变更 1", notice.Message);
        ado.MarkNoticesNotified([notice]);
        Assert.Empty(ado.CollectNotices());

        // 页面内手动 / 进入页面触发的刷新已经直接展示新数据，不重复弹后台提醒。
        handler.ItemState = "已关闭";
        var foreground = await ado.SyncProjectAsync(project.Id, notifyFailure: false, notifyUpdates: false);
        Assert.True(foreground.Ok);
        Assert.Equal(1, foreground.WorkItemsUpdated);
        Assert.Empty(ado.CollectNotices());

        ado.SaveAutoFetchSettings(new AdoAutoFetchSettingsDto
        {
            Enabled = true,
            IntervalMinutes = 5,
            TimeoutSeconds = 8,
            NotifyUpdates = false,
        });
        handler.ItemState = "已验证";
        var muted = await ado.SyncProjectAsync(project.Id, notifyFailure: false);
        Assert.True(muted.Ok);
        Assert.Equal(1, muted.WorkItemsUpdated);
        Assert.Empty(ado.CollectNotices());

        ado.SaveAutoFetchSettings(new AdoAutoFetchSettingsDto
        {
            Enabled = true,
            IntervalMinutes = 5,
            TimeoutSeconds = 8,
            NotifyUpdates = true,
        });
        handler.ItemState = "活动";
        var resumed = await ado.SyncProjectAsync(project.Id, notifyFailure: false);
        Assert.True(resumed.Ok);
        var resumedNotice = Assert.Single(ado.CollectNotices());
        Assert.Equal("ADO 云端有更新", resumedNotice.Title);
    }

    private static AdoService CreateService(TestHost host, HttpMessageHandler handler)
    {
        var ado = new AdoService(host.Store, new AdoClient(new HttpClient(handler)));
        ado.SaveConnection(new AdoConnectionInput
        {
            Enabled = true,
            CollectionUrl = "http://ado.local/Utilities",
            Pat = "test-pat",
        });
        return ado;
    }

    private static AdoWorkItemDto Seed(TestHost host, AdoService ado)
    {
        var project = new AdoProjectRow
        {
            Id = "adop_state_test",
            AdoProject = "Demo",
            DisplayName = "Demo",
            LastSyncOk = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        host.Store.InsertAdoProject(project);
        host.Store.ApplyAdoSnapshot(project.Id,
        [
            new AdoWorkItemDto
            {
                ExternalId = "1",
                Rev = 2,
                Title = "状态测试",
                Type = "Task",
                State = "新建",
                AdoPriority = 2,
                AssignedTo = "张三",
                Url = "http://ado.local/Utilities/Demo/_workitems/edit/1",
            },
        ], DateTime.UtcNow);

        return ado.QueryWorkItems(new AdoWorkItemQuery { ProjectId = project.Id }).Single();
    }

    private sealed class CloudStateHandler : HttpMessageHandler
    {
        public bool FailGet { get; init; }

        public bool FailWithServerError { get; init; }

        public int PatchCalls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Patch || request.Method == HttpMethod.Post)
            {
                PatchCalls++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.MethodNotAllowed));
            }

            if (FailGet)
            {
                throw new HttpRequestException("模拟断网");
            }

            if (FailWithServerError)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent("模拟服务端错误", Encoding.UTF8, "text/plain"),
                });
            }

            return Task.FromResult(Json("""
                {"id":1,"rev":3,"fields":{"System.TeamProject":"Demo","System.Title":"状态测试","System.WorkItemType":"Task","System.State":"已关闭"}}
                """));
        }

        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private sealed class FullCatalogHandler : HttpMessageHandler
    {
        public string ItemState { get; set; } = "活动";

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            var path = Uri.UnescapeDataString(uri.AbsolutePath);
            var query = uri.Query;

            if (request.Method == HttpMethod.Get && path.EndsWith("/_apis/projects/Demo", StringComparison.OrdinalIgnoreCase))
            {
                return Ok("""
                    {"id":"proj-1","name":"Demo","description":"demo"}
                    """);
            }

            if (request.Method == HttpMethod.Get && path.Contains("/classificationnodes/iterations", StringComparison.OrdinalIgnoreCase))
            {
                return Ok("""
                    {"identifier":"root","name":"Demo","path":"\\Demo\\迭代","children":[
                      {"identifier":"it-301","name":"3.0.1","path":"\\Demo\\迭代\\3.0.1",
                       "attributes":{"startDate":"2026-12-01T00:00:00Z","finishDate":"2026-12-31T00:00:00Z"}}
                    ]}
                    """);
            }

            if (request.Method == HttpMethod.Post && path.Contains("/_apis/wit/wiql", StringComparison.OrdinalIgnoreCase))
            {
                return Ok("""
                    {"workItems":[{"id":101}]}
                    """);
            }

            if (request.Method == HttpMethod.Get && path.EndsWith("/_apis/wit/workitems", StringComparison.OrdinalIgnoreCase)
                && query.Contains("ids=", StringComparison.OrdinalIgnoreCase))
            {
                return Ok("""
                    {"value":[{"id":101,"rev":4,"fields":{
                      "System.TeamProject":"Demo",
                      "System.Title":"补测试",
                      "System.WorkItemType":"Task",
                      "System.State":"__STATE__",
                      "System.IterationPath":"Demo\\3.0.1",
                      "System.AssignedTo":{"displayName":"张三"}
                    }}]}
                    """.Replace("__STATE__", ItemState, StringComparison.Ordinal));
            }

            if (request.Method == HttpMethod.Get && path.Contains("/_apis/wit/workitemtypes/", StringComparison.OrdinalIgnoreCase))
            {
                return Ok("""
                    {"value":[
                      {"name":"新建","category":"Proposed","color":"b2b2b2"},
                      {"name":"活动","category":"InProgress","color":"007acc"},
                      {"name":"已关闭","category":"Completed","color":"b2b2b2"}
                    ]}
                    """);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static Task<HttpResponseMessage> Ok(string json) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });
    }
}
