# 事序 v0.12 · ADO 云端同步与写回

> 2026-12-21。在 v0.11 独立目录的基础上确立规则：**本地是本地，ADO 是云端镜像；云端写入成功后才更新缓存**。
> 本地项目 / 任务仍用本地六状态；ADO 的项目、迭代、任务、Bug 独立成页，支持查看云端并在详情里反向操作云端。

## 规则

- **两种形式**：项目 / 任务分本地与 ADO 两种；本地继续走 `project` / `iteration` / `todo`，ADO 只进 `ado_*` 独立表，两边没有外键。
- **ADO 覆盖范围**：云端项目、迭代、任务、Bug（以及云端返回的其它工作项类型）。
- **状态一致**：ADO 工作项只用云端 `System.State`，不做本地六状态映射；详情可改状态，但只有在云端 PATCH 成功后才更新缓存，不提供离线队列或本地乐观状态；云端已删除 / 移出范围的工作项会从缓存移除。
- **反向操作云端**：详情支持改状态、编辑标题 / 说明（转 ADO HTML Description）/ 优先级 / 指派 / 迭代 / 标签、上传附件；写入直接走 Azure DevOps，失败不改缓存。
- **断开连接**：同步 / 详情刷新 / 云端写入遇到超时、网络或 401/403/5xx 等错误时把项目标记「断开连接」并记录原因；云端明确拒绝（400/409）不标记断开、不改缓存。恢复连通后自动刷新回「已连接」。
- **持续一致**：所有已添加的 ADO 项目始终参与后台自动刷新（启动首轮强制全量刷新，之后按间隔）；打开 ADO 页 / 切换项目 / 打开详情都会立即联网刷新；`AdoService.Changed` 驱动页面自动重绘。
- **云端更新提醒**：后台刷新发现工作项有新增或变更时，写入 `ado_sync_event`（`direction=update`、`ok=true`），Host 30 秒轮询后通过 `ReminderToastWindow` 在右下角弹非激活提醒卡；可在设置 → Azure DevOps 关闭「云端有更新时弹出提醒」（默认开）。页面内触发的刷新已在界面展示新数据，不重复弹后台提醒。

## 数据模型（迁移 `AdoV12`）

新增 `ado_iteration`：

| 列 | 说明 |
| --- | --- |
| `ado_project_id` + `external_id` | 复合主键；云端迭代节点 id，缺失时用路径兜底 |
| `path` / `parent_path` / `name` | 分类节点路径与名称 |
| `start_at` / `end_at` | 迭代起止日期 |
| `sort` | 云端树顺序（深度优先） |
| `updated_at` | 最近写入时间 |

每次成功同步 `ApplyAdoSnapshot` 在同一个事务里替换该项目迭代目录、upsert 工作项、清理云端已不存在的旧工作项，并清空 v0.11 遗留的 `sync_state / pending_state / sync_attempts / next_retry_at / sync_error` 字段。移除项目时一并清理迭代目录。

附件不落本地表：详情 GET 带 `$expand=relations`，从 `AttachedFile` relation 解析附件列表；列表快照不带附件。

## 服务与后台刷新

- `AdoService` 新增 `GetIterations(projectId)` 与 `Changed` 事件；`AddProjectAsync / SyncProjectAsync` 传入 `snapshot.Iterations`。
- `RefreshWorkItemAsync` 只做 GET（带 relations）；成功把项目设为已连接，失败标记断开连接。
- **云端写回**（都先 GET 最新 rev，再带 `test /rev` PATCH；成功后才写缓存并推进 rev）：
  - `ChangeStateAsync(id, state)`：校验 `ado_state` 云端状态目录后 PATCH `System.State`。
  - `UpdateWorkItemAsync(id, AdoWorkItemEditInput)`：按缓存比较只 PATCH 实际变化的字段（标题 / Description / Priority / AssignedTo / IterationPath / Tags；可选字段清空用 remove）。
  - `UploadAttachmentAsync(id, fileName, bytes)`：POST `_apis/wit/attachments?fileName=...`（`application/octet-stream`）→ PATCH `/relations/-` 添加 `AttachedFile`；成功后重新 GET 带回附件列表。单文件上限 100 MB；上传超时至少按 60 秒算。
  - 云端 400/409 返回失败且保持连接状态、不改缓存；超时 / 网络 / `PlannerException` 标记断开连接。
- 不再有 `PushDueStatesAsync / QueueAdoState` 离线队列。
- `AdoAutoFetchSettingsDto.Enabled` 恒为 `true`；`IntervalMinutes` 默认 5、范围 1–120，`TimeoutSeconds` 默认 8、范围 3–60；`NotifyUpdates` 默认 `true`（设置里的 `ado.notifyUpdates`）。
- `SyncProjectAsync(id, ct, notifyFailure, notifyUpdates)`：后台自动刷新默认 `notifyUpdates=true`，工作项新增 / 变更时 `AddUpdateEvent` 写 `ado_sync_event`；页面触发的刷新传 `notifyUpdates:false` 避免重复提醒。`ListUnnotifiedAdoSyncEvents` 同时返回失败事件与 `direction=update` 的更新事件。
- `AdoAutoSyncLoop.TickAsync(ct, force)`：普通 tick 按刷新间隔检查全部 ADO 项目（不再看项目 `AutoFetch` 开关）；启动首轮 `force: true` 强制刷新全部项目；同步串行执行。
- `TestConnectionAsync` 失败时把所有 ADO 项目标记为断开连接；保存连接时若未启用 / 缺集合地址 / 缺 PAT 也会全部标记断开。
- `AdoProjectDto` 新增 `IsConnected` 与 `IterationCount`；`AdoWorkItemDto` 增加 `Attachments`、移除 `SyncState / PendingState / SyncError / SyncAttempts`。

## 界面

- 侧栏与页面标题改为「ADO 云端」，说明为「Azure DevOps 的迭代、任务与 Bug；查看云端，也可写回状态、说明与附件」。
- ADO 项目卡片显示迭代数 / 工作项数与「已连接 / 断开连接」胶囊；工作台顶部有连接状态与断开提示条（含原因与重新连接按钮）。
- 工作项按迭代分组展示（迭代名、起止日期、条数与任务/Bug 数量，末尾为「未归入迭代」），筛选条新增迭代下拉。
- 工作项详情：恢复云端状态按钮（颜色取云端状态目录）；下方编辑区可改标题 / 说明 / 优先级 / 指派 / 迭代 / 标签并「保存到云端」；云端附件区支持 `<InputFile>` 上传到 ADO 并展示已有附件；保留「从云端刷新」与「在 ADO 打开」。
- 添加项目 / 项目设置移除「自动获取」开关；设置页移除全局总开关，保留刷新间隔、超时与「云端有更新时弹出提醒」开关，并说明始终自动刷新。
- 后台发现更新时 `ReminderToastWindow.ShowAdoNotices` 复用非激活提醒卡，标题「ADO 云端有更新」、正文「「项目」新增 X 条、变更 Y 条工作项」，12 秒自动关闭。
- 页面订阅 `AdoService.Changed`，后台刷新完成后自动更新列表与连接状态。
- 桌面任务组件（`/widgets/tasks`）切换「本地任务 / ADO 云端」：ADO 模式按项目 / 迭代 / 类型筛选云端工作项与连接状态，支持刷新、自动重绘；双击打开详情弹窗，同样可以改状态、编辑字段与上传附件（不在组件列表内直接操作）。

## 验证

- `dotnet build SDemo.Planner.slnf -c Release`：0 warning / 0 error。
- `dotnet test tests/SDemo.Planner.Tests/SDemo.Planner.Tests.csproj -c Release`：100 个全部通过（新增反向写入：改状态 / 字段编辑 / 清空可选字段 / 附件上传 / 云端拒绝 / 断网断开连接用例）。
- 未实机验证：当前环境仍连不上 ADO；真实云端的状态 / 字段 PATCH、附件上传与迭代分组展示待恢复连接后确认。

## 未做 / 说明

- 未做 ADO 新建工作项、评论、删除附件/工作项、批量操作与 `ado_*` MCP 工具；附件仅上传与展示。
- `ado_work_item` 的旧队列列仍留在 schema 里（不再读写），`ado_project.auto_fetch` 字段保留但不再影响刷新；本地 `todo.external_*` 旧列仍待后续清理迁移。
