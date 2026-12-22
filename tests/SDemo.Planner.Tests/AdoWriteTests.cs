using System.Net;
using System.Text;
using System.Text.Json;
using SDemo.App.Planner.Contracts;
using SDemo.App.Planner.Core;
using SDemo.App.Planner.Storage;

namespace SDemo.Planner.Tests;

/// <summary>
/// ADO 云端反向写入：改状态、编辑字段、上传附件。
/// 只有云端成功后才更新缓存；网络失败标记断开连接，云端拒绝（400/409）不改缓存也不断开。
/// </summary>
public sealed class AdoWriteTests
{
    [Fact]
    public async Task ChangeState_WritesCloudState_AndUpdatesCacheOnlyAfterSuccess()
    {
        using var host = new TestHost();
        var handler = new CloudWriteHandler { State = "新建", Rev = 2 };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado, "新建");

        var result = await ado.ChangeStateAsync(item.Id!, "已关闭");

        Assert.True(result.Ok, result.Message);
        Assert.Equal("已关闭", result.WorkItem!.State);
        Assert.Equal(3, result.WorkItem.Rev);
        Assert.Equal("已关闭", host.Store.GetAdoWorkItem(item.Id!)!.State);
        Assert.Equal(3, host.Store.GetAdoWorkItem(item.Id!)!.Rev);
        Assert.True(host.Store.GetAdoProject("adop_write")!.LastSyncOk);

        var ops = ParseOps(handler.LastPatchBody);
        Assert.Contains(ops, op => op.Op == "test" && op.Path == "/rev" && op.Value?.GetInt32() == 2);
        Assert.Contains(ops, op => op.Op == "replace" && op.Path == "/fields/System.State" && op.Value?.GetString() == "已关闭");
    }

    [Fact]
    public async Task ChangeState_NetworkFailure_MarksDisconnected_AndLeavesCacheUnchanged()
    {
        using var host = new TestHost();
        var handler = new CloudWriteHandler { FailGet = true };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado, "新建");

        var result = await ado.ChangeStateAsync(item.Id!, "已关闭");

        Assert.False(result.Ok);
        Assert.Contains("断开连接", result.Message);
        var cached = host.Store.GetAdoWorkItem(item.Id!)!;
        Assert.Equal("新建", cached.State);
        Assert.Equal(2, cached.Rev);
        Assert.False(host.Store.GetAdoProject("adop_write")!.LastSyncOk);
        Assert.Equal(string.Empty, handler.LastPatchBody);
    }

    [Fact]
    public async Task ChangeState_CloudRejects_KeepsConnectionAndCache()
    {
        using var host = new TestHost();
        var handler = new CloudWriteHandler { PatchStatus = 400, PatchMessage = "invalid transition" };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado, "新建");

        var result = await ado.ChangeStateAsync(item.Id!, "已关闭");

        Assert.False(result.Ok);
        Assert.Contains("ADO 不接受状态", result.Message);
        Assert.Equal("新建", host.Store.GetAdoWorkItem(item.Id!)!.State);
        Assert.Equal(2, host.Store.GetAdoWorkItem(item.Id!)!.Rev);
        Assert.True(host.Store.GetAdoProject("adop_write")!.LastSyncOk);
    }

    [Fact]
    public async Task UpdateWorkItem_WritesOnlyChangedFields_AndUpdatesCache()
    {
        using var host = new TestHost();
        var handler = new CloudWriteHandler { Rev = 2 };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado, "活动");

        var result = await ado.UpdateWorkItemAsync(item.Id!, new AdoWorkItemEditInput
        {
            Title = "新标题",
            Notes = "第一行\n第二行",
            AdoPriority = 1,
            AssignedTo = "李四",
            IterationPath = "Demo\\3.0.2",
            Tags = "x;y",
        });

        Assert.True(result.Ok, result.Message);
        Assert.Equal(3, result.WorkItem!.Rev);
        Assert.Equal("新标题", result.WorkItem.Title);
        Assert.Equal("第一行\n第二行", result.WorkItem.Notes);
        Assert.Equal(1, result.WorkItem.AdoPriority);
        Assert.Equal("李四", result.WorkItem.AssignedTo);
        Assert.Equal("Demo\\3.0.2", result.WorkItem.IterationPath);
        Assert.Equal("x;y", result.WorkItem.Tags);
        Assert.Equal("新标题", host.Store.GetAdoWorkItem(item.Id!)!.Title);
        Assert.Equal("第一行\n第二行", host.Store.GetAdoWorkItem(item.Id!)!.Notes);
        Assert.Equal(3, host.Store.GetAdoWorkItem(item.Id!)!.Rev);

        var ops = ParseOps(handler.LastPatchBody);
        Assert.Contains(ops, op => op.Op == "replace" && op.Path == "/fields/System.Title" && op.Value?.GetString() == "新标题");
        Assert.Contains(ops, op => op.Op == "replace" && op.Path == "/fields/System.Description" && op.Value?.GetString() == "第一行<br />第二行");
        Assert.Contains(ops, op => op.Op == "replace" && op.Path == "/fields/Microsoft.VSTS.Common.Priority" && op.Value?.GetInt32() == 1);
        Assert.Contains(ops, op => op.Op == "add" && op.Path == "/fields/System.AssignedTo" && op.Value?.GetString() == "李四");
        Assert.Contains(ops, op => op.Op == "add" && op.Path == "/fields/System.IterationPath" && op.Value?.GetString() == "Demo\\3.0.2");
        Assert.Contains(ops, op => op.Op == "add" && op.Path == "/fields/System.Tags" && op.Value?.GetString() == "x;y");
        Assert.DoesNotContain(ops, op => op.Path == "/fields/System.State");

        var requestCount = handler.Requests;
        var unchanged = await ado.UpdateWorkItemAsync(item.Id!, new AdoWorkItemEditInput
        {
            Title = "新标题",
            Notes = "第一行\n第二行",
            AdoPriority = 1,
            AssignedTo = "李四",
            IterationPath = "Demo\\3.0.2",
            Tags = "x;y",
        });
        Assert.True(unchanged.Ok);
        Assert.Contains("没有需要保存", unchanged.Message);
        Assert.Equal(requestCount, handler.Requests);
    }

    [Fact]
    public async Task UpdateWorkItem_ClearsOptionalFieldsWithRemoveOps()
    {
        using var host = new TestHost();
        var handler = new CloudWriteHandler
        {
            Rev = 5,
            AssignedTo = "张三",
            Tags = "旧标签",
            Description = "<p>旧说明</p>",
        };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado, "活动", assignedTo: "张三", tags: "旧标签", notes: "旧说明");

        var result = await ado.UpdateWorkItemAsync(item.Id!, new AdoWorkItemEditInput
        {
            Title = item.Title,
            Notes = "",
            AdoPriority = item.AdoPriority ?? 2,
            AssignedTo = "",
            IterationPath = item.IterationPath,
            Tags = "",
        });

        Assert.True(result.Ok, result.Message);
        Assert.Null(result.WorkItem!.AssignedTo);
        Assert.Null(result.WorkItem.Tags);
        Assert.Null(result.WorkItem.Notes);

        var ops = ParseOps(handler.LastPatchBody);
        Assert.Contains(ops, op => op.Op == "remove" && op.Path == "/fields/System.AssignedTo");
        Assert.Contains(ops, op => op.Op == "remove" && op.Path == "/fields/System.Tags");
        Assert.Contains(ops, op => op.Path == "/fields/System.Description");
    }

    [Fact]
    public async Task UploadAttachment_UploadsBinary_AddsRelation_AndReturnsAttachmentList()
    {
        using var host = new TestHost();
        var handler = new CloudWriteHandler { Rev = 2 };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado, "活动");
        var bytes = Encoding.UTF8.GetBytes("hello attachment");

        var result = await ado.UploadAttachmentAsync(item.Id!, "规格.txt", bytes);

        Assert.True(result.Ok, result.Message);
        Assert.Equal(3, result.WorkItem!.Rev);
        Assert.Equal(bytes, handler.LastUploadBytes);
        Assert.Equal("application/octet-stream", handler.LastUploadContentType);
        Assert.Contains("fileName=%E8%A7%84%E6%A0%BC.txt", handler.LastUploadUri, StringComparison.OrdinalIgnoreCase);

        var attachment = Assert.Single(result.WorkItem.Attachments);
        Assert.Equal("规格.txt", attachment.Name);
        Assert.Contains("/attachments/att-1", attachment.Url);

        var ops = ParseOps(handler.LastPatchBody);
        Assert.Contains(ops, op => op.Op == "test" && op.Path == "/rev" && op.Value?.GetInt32() == 2);
        Assert.Contains(ops, op => op.Op == "add" && op.Path == "/relations/-"
                                   && op.Value?.GetProperty("rel").GetString() == "AttachedFile"
                                   && op.Value?.GetProperty("url").GetString()!.Contains("/attachments/att-1") == true);
        Assert.Equal(3, host.Store.GetAdoWorkItem(item.Id!)!.Rev);
        Assert.True(host.Store.GetAdoProject("adop_write")!.LastSyncOk);
    }

    [Fact]
    public async Task UploadAttachment_NetworkFailure_MarksDisconnected_AndLeavesRevUnchanged()
    {
        using var host = new TestHost();
        var handler = new CloudWriteHandler { FailUpload = true };
        var ado = CreateService(host, handler);
        var item = Seed(host, ado, "活动");

        var result = await ado.UploadAttachmentAsync(item.Id!, "规格.txt", [1, 2, 3]);

        Assert.False(result.Ok);
        Assert.Contains("断开连接", result.Message);
        Assert.Equal(2, host.Store.GetAdoWorkItem(item.Id!)!.Rev);
        Assert.False(host.Store.GetAdoProject("adop_write")!.LastSyncOk);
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

    private static AdoWorkItemDto Seed(
        TestHost host,
        AdoService ado,
        string state,
        string? assignedTo = "张三",
        string? tags = null,
        string? notes = null)
    {
        var project = new AdoProjectRow
        {
            Id = "adop_write",
            AdoProject = "Demo",
            DisplayName = "Demo",
            LastSyncOk = true,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        host.Store.InsertAdoProject(project);
        host.Store.ReplaceAdoStates(
            project.Id,
            "Task",
            [
                new AdoStateDto { Name = "新建", Category = "Proposed", Sort = 0 },
                new AdoStateDto { Name = "活动", Category = "InProgress", Sort = 1 },
                new AdoStateDto { Name = "已关闭", Category = "Completed", Sort = 2 },
            ],
            DateTime.UtcNow);
        host.Store.ApplyAdoSnapshot(project.Id,
        [
            new AdoWorkItemDto
            {
                ExternalId = "1",
                Rev = 2,
                Title = "写回测试",
                Notes = notes,
                Type = "Task",
                State = state,
                AdoPriority = 2,
                AssignedTo = assignedTo,
                IterationPath = "Demo\\3.0.1",
                Tags = tags,
                Url = "http://ado.local/Utilities/Demo/_workitems/edit/1",
            },
        ], DateTime.UtcNow);

        return ado.QueryWorkItems(new AdoWorkItemQuery { ProjectId = project.Id }).Single();
    }

    private static List<PatchOpView> ParseOps(string body)
    {
        var result = new List<PatchOpView>();
        if (string.IsNullOrWhiteSpace(body))
        {
            return result;
        }

        using var doc = JsonDocument.Parse(body);
        foreach (var element in doc.RootElement.EnumerateArray())
        {
            var op = element.TryGetProperty("op", out var opEl) ? opEl.GetString() ?? string.Empty : string.Empty;
            var path = element.TryGetProperty("path", out var pathEl) ? pathEl.GetString() ?? string.Empty : string.Empty;
            JsonElement? value = element.TryGetProperty("value", out var valueEl) ? valueEl.Clone() : null;
            result.Add(new PatchOpView(op, path, value));
        }

        return result;
    }

    private sealed record PatchOpView(string Op, string Path, JsonElement? Value);

    private sealed class CloudWriteHandler : HttpMessageHandler
    {
        public string Title { get; set; } = "写回测试";

        public string? Description { get; set; }

        public string State { get; set; } = "新建";

        public int Rev { get; set; } = 2;

        public int Priority { get; set; } = 2;

        public string? AssignedTo { get; set; } = "张三";

        public string? IterationPath { get; set; } = "Demo\\3.0.1";

        public string? Tags { get; set; }

        public bool FailGet { get; init; }

        public bool FailUpload { get; init; }

        public int PatchStatus { get; init; } = 200;

        public string? PatchMessage { get; init; }

        public int Requests { get; private set; }

        public string LastPatchBody { get; private set; } = string.Empty;

        public byte[]? LastUploadBytes { get; private set; }

        public string? LastUploadContentType { get; private set; }

        public string LastUploadUri { get; private set; } = string.Empty;

        private readonly List<(string Name, string Url)> _attachments = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests++;
            var uri = request.RequestUri!;
            var path = Uri.UnescapeDataString(uri.AbsolutePath);

            if (request.Method == HttpMethod.Get && path.EndsWith("/_apis/wit/workitems/1", StringComparison.OrdinalIgnoreCase))
            {
                if (FailGet)
                {
                    throw new HttpRequestException("模拟断网");
                }

                var fields = new Dictionary<string, object?>
                {
                    ["System.TeamProject"] = "Demo",
                    ["System.Title"] = Title,
                    ["System.WorkItemType"] = "Task",
                    ["System.State"] = State,
                    ["System.Description"] = Description,
                    ["Microsoft.VSTS.Common.Priority"] = Priority,
                    ["System.AssignedTo"] = string.IsNullOrWhiteSpace(AssignedTo) ? null : new { displayName = AssignedTo },
                    ["System.IterationPath"] = IterationPath,
                    ["System.Tags"] = Tags,
                    ["System.ChangedDate"] = "2026-12-21T00:00:00Z",
                };
                var root = new Dictionary<string, object?>
                {
                    ["id"] = 1,
                    ["rev"] = Rev,
                    ["fields"] = fields,
                };
                if (_attachments.Count > 0)
                {
                    root["relations"] = _attachments.Select(a => new Dictionary<string, object?>
                    {
                        ["rel"] = "AttachedFile",
                        ["url"] = a.Url,
                        ["attributes"] = new Dictionary<string, object?> { ["comment"] = a.Name },
                    }).ToList();
                }

                return Json(JsonSerializer.Serialize(root));
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/_apis/wit/attachments", StringComparison.OrdinalIgnoreCase))
            {
                LastUploadUri = uri.OriginalString;
                LastUploadBytes = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
                LastUploadContentType = request.Content?.Headers.ContentType?.MediaType;
                if (FailUpload)
                {
                    throw new HttpRequestException("模拟上传断网");
                }

                var url = "http://ado.local/Utilities/_apis/wit/attachments/att-1?fileName="
                          + Uri.EscapeDataString("规格.txt");
                return Json(JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["id"] = "att-1",
                    ["url"] = url,
                }));
            }

            if (request.Method == HttpMethod.Patch && path.EndsWith("/_apis/wit/workitems/1", StringComparison.OrdinalIgnoreCase))
            {
                LastPatchBody = request.Content is null
                    ? string.Empty
                    : await request.Content.ReadAsStringAsync(cancellationToken);
                if (PatchStatus != 200)
                {
                    return new HttpResponseMessage((HttpStatusCode)PatchStatus)
                    {
                        Content = new StringContent(PatchMessage ?? "rejected", Encoding.UTF8, "text/plain"),
                    };
                }

                Rev++;
                if (!string.IsNullOrWhiteSpace(LastPatchBody))
                {
                    using var doc = JsonDocument.Parse(LastPatchBody);
                    foreach (var element in doc.RootElement.EnumerateArray())
                    {
                        var op = element.TryGetProperty("op", out var opEl) ? opEl.GetString() : null;
                        var opPath = element.TryGetProperty("path", out var pEl) ? pEl.GetString() : null;
                        if (op == "replace" && opPath == "/fields/System.State"
                            && element.TryGetProperty("value", out var stateEl))
                        {
                            State = stateEl.GetString() ?? State;
                        }

                        if (op == "add" && opPath == "/relations/-"
                            && element.TryGetProperty("value", out var relation)
                            && relation.TryGetProperty("url", out var urlEl))
                        {
                            var url = urlEl.GetString() ?? string.Empty;
                            _attachments.Add(("规格.txt", url));
                        }
                    }
                }

                return Json(JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["id"] = 1,
                    ["rev"] = Rev,
                    ["fields"] = new Dictionary<string, object?> { ["System.TeamProject"] = "Demo" },
                }));
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
