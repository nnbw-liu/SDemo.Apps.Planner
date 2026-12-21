using System.Net;
using System.Text;
using SDemo.App.Planner.Contracts;
using SDemo.App.Planner.Core;
using SDemo.App.Planner.Storage;

namespace SDemo.Planner.Tests;

/// <summary>
/// 状态回写的三条路径：在线成功、连接失败入队、云端 5xx 也入队。
/// 全部用假 HTTP，不访问真实 ADO。
/// </summary>
public sealed class AdoStateTests
{
    [Fact]
    public async Task ChangeState_Online_UsesLatestRev_AndClearsQueue()
    {
        using var host = new TestHost();
        var handler = new StateHandler();
        var ado = CreateService(host, handler);
        var item = Seed(host, ado);

        var result = await ado.ChangeStateAsync(item.Id!, "已关闭");

        Assert.True(result.Ok);
        Assert.Equal("已关闭", result.WorkItem!.State);
        Assert.Equal(3, result.WorkItem.Rev);
        Assert.Equal(item.Id, result.WorkItem.Id);
        Assert.Contains("\"test\"", handler.PatchBody);
        Assert.Contains("System.State", handler.PatchBody);
        Assert.Contains("\"replace\"", handler.PatchBody);

        var cached = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal("已关闭", cached.State);
        Assert.Equal(3, cached.Rev);
        Assert.Null(cached.SyncState);
        Assert.Null(cached.PendingState);
    }

    [Fact]
    public async Task ChangeState_ConnectionFailure_QueuesTargetStateForRetry()
    {
        using var host = new TestHost();
        var handler = new StateHandler { FailGet = true };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado);

        var result = await ado.ChangeStateAsync(item.Id!, "已解决");

        Assert.False(result.Ok);
        Assert.True(result.Queued);
        Assert.Equal("已解决", result.WorkItem!.PendingState);
        Assert.Equal("pending", result.WorkItem.SyncState);
        Assert.Equal(item.Id, result.WorkItem.Id);

        var cached = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal("pending", cached.SyncState);
        Assert.Equal("已解决", cached.PendingState);
        Assert.Single(host.Store.ListDueAdoStatePushes(DateTime.UtcNow.AddYears(1)));
    }

    [Fact]
    public async Task ChangeState_CloudServerError_AlsoQueuesInsteadOfThrowing()
    {
        using var host = new TestHost();
        var handler = new StateHandler { FailPatch = true };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado);

        var result = await ado.ChangeStateAsync(item.Id!, "已验证");

        Assert.False(result.Ok);
        Assert.True(result.Queued);
        Assert.Equal("已验证", result.WorkItem!.PendingState);
        Assert.Equal("pending", host.Store.GetAdoWorkItem(item.Id!)!.SyncState);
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

    private sealed class StateHandler : HttpMessageHandler
    {
        public bool FailGet { get; init; }

        public bool FailPatch { get; init; }

        public string PatchBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                if (FailGet)
                {
                    throw new HttpRequestException("模拟断网");
                }

                return Json("""
                    {"id":1,"rev":2,"fields":{"System.TeamProject":"Demo","System.Title":"状态测试","System.WorkItemType":"Task","System.State":"新建"}}
                    """);
            }

            if (request.Method == HttpMethod.Patch)
            {
                PatchBody = request.Content is null
                    ? string.Empty
                    : await request.Content.ReadAsStringAsync(cancellationToken);
                if (FailPatch)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent("模拟服务端错误", Encoding.UTF8, "text/plain"),
                    };
                }

                return Json("""
                    {"id":1,"rev":3,"fields":{"System.TeamProject":"Demo"}}
                    """);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
