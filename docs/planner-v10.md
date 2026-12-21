# 事序 0.10.0 · ADO 区分 / 自动获取 / 离线回写 / 冲突 diff

> 版本：0.10.0 · 2026-12-10 · 代码根 `src/SDemo.App.Planner.*`
>
> 状态：代码 + 单元测试完成（145 通过）。当前环境仍连不上 ADO，**尚未实机验证**；
> 恢复连接后按文末「待验证」逐条跑。

## 目标与决策

v0.9 只有手动按钮，ADO 任务和本地任务混在一起，离线时状态变更直接丢失。0.10 把
ADO 任务当成「有云端副本、可离线改」的一等公民：

1. 项目 / 任务区分 ADO 与本地，列表可筛、行上有标记，编辑 ADO 任务时提示「状态自动回写、
   其它字段需手动同步」。
2. ADO 任务展示 ADO 原生字段：云端状态、指派给、迭代路径、优先级、最后变更时间、上次同步。
3. ADO 任务按项目开关自动获取；全局默认关闭，默认 15 分钟、单次 8 秒超时，启动后先跑一轮。
4. 打开任务详情自动联网刷新；失败保留本地并提示「离线数据」。
5. 状态 / 完成变更先落本地，再联网回写；连不上就排队，后台按 1 / 5 / 15 分钟重试 3 次。
6. 同步失败落库并弹提醒卡；列表行显示「待同步 / 同步失败」。
7. 云端与本地都改过的字段不自动覆盖，详情里用 diff 样式逐字段让用户选「用本地 / 用云端」。

## 一、契约

`Contracts/Ado.cs`：

| 类型 | 新增 |
| --- | --- |
| `AdoBindingDto` / `AdoBindingInput` | `AutoFetch`（项目级自动获取） |
| `AdoAutoFetchSettingsDto` | `Enabled` / `IntervalMinutes`（默认 15，夹 5–120）/ `TimeoutSeconds`（默认 8，夹 3–60） |
| `AdoConflictDto` | `TodoId` / `ExternalId` / `ExternalRev` / `Fields` |
| `AdoFieldConflictDto` | `Field` / `Label` / `BaseValue` / `LocalValue` / `CloudValue` / `IsConflict` |
| `AdoConflictResolution` | 逐字段 `TakeCloud` 集合 |

`Docs/Dtos.cs` 的 `TodoDto` 加 `AdoState` / `AdoAssignedTo` / `AdoIterationPath` /
`AdoPriority` / `AdoChangedAt` / `AdoLastSyncedAt` / `AdoPendingStatus` /
`AdoSyncState` / `AdoSyncAttempts` / `AdoNextRetryAt` / `AdoSyncError`。

`Workspace.cs` 的 `ProjectDto` 加 `AdoBound` / `AdoAutoFetch`；项目列表由绑定设置实时填。

## 二、存储（迁移 `AdoV10`）

`todo` 加：

| 列 | 说明 |
| --- | --- |
| `external_state` | 云端状态原文 |
| `external_assigned_to` | 云端指派给 |
| `external_iteration_path` | 云端迭代路径 |
| `external_priority` | 云端 `Microsoft.VSTS.Common.Priority` |
| `external_changed_at` | 云端 `System.ChangedDate` |
| `external_snapshot` | 上次同步的字段快照（冲突三方比较的 base） |
| `ado_pending_status` | 待回写目标状态（本地六状态） |
| `ado_sync_state` | `pending` / `failed` / null |
| `ado_sync_attempts` | 已重试次数 |
| `ado_next_retry_at` | 下次重试（UTC）；null = 立即 |
| `ado_sync_error` | 最近一次失败原因 |
| `ado_last_synced_at` | 最近一次拉取成功时间 |

新表 `ado_sync_log`：`id / project_id / todo_id / direction / ok / message / created_at`，
拉取与回写都记一条，详情显示最近一条失败原因。

## 三、冲突合并

`PlannerService.AdoMerge.cs`：

- `AdoBaseSnapshot`（标题、说明、状态、优先级、指派给、迭代路径 / 迭代 ID、标签）在每次
  拉取成功、上传成功、关联成功时写入 `external_snapshot`。
- 拉一条工作项时做三方比较：`base`（上次同步）、`local`（当前库）、`cloud`（刚拉到）。
  - 只有云端变 → 取云端；
  - 只有本地变 → 保留本地（状态会自动排队，其它字段提示手动同步）；
  - 两边都变且值不同 → 记冲突，**整条不落库**，等用户解决；
  - 迭代按 `IterationId` 比较，避免路径文本相同但本地换了迭代的漏判。
- `PullTodoAsync` 返回 `AdoWorkItemSyncResultDto.Conflict`；详情打开刷新和「从云端同步」
  都走这条路径。
- 项目级自动获取走 `UpsertAdoWorkItemsMerged`：逐条合并，冲突条目不覆盖并计入
  `AdoSyncResultDto.Conflicts`，提示「N 条有冲突，打开详情处理」。
- 用户解决后 `ResolveAdoConflict` 按选择重写本地字段，快照统一更新为云端值；本地保留的
  状态会重新入队，本地保留的其它字段留待手动「同步到云端」。

## 四、自动获取与离线队列

`Core/AdoAutoSyncLoop.cs`（Host 启动，30 秒 tick，`SemaphoreSlim` 串行）：

1. 处理到期队列：`ado_sync_state` 为 `pending` / `failed` 且 `next_retry_at <= now`；
2. 按项目自动获取：全局 `ado.autoFetch.enabled` + 项目绑定 `autoFetch`，距
   `lastSyncAt` 超过间隔才拉；
3. 失败写 `ado_sync_log`，回写类失败把 `ado_sync_state` 置 `failed` 并排下一次重试；
4. `DrainFailureNotices()` 交给 Host 弹提醒卡。

状态回写：

- `SetTodoStatus` / `CompleteTodo` 成功后，若任务是 ADO 来源，写
  `ado_pending_status`、`ado_sync_state=pending`、`attempts=0`、`next_retry_at=now`，
  **不发 HTTP**；`AdoPendingStatusChanged` 事件让 `AdoImportService` 立即试一次。
- `PushPendingStatusAsync` 先 GET 最新 rev，再只 PATCH `System.State`；成功后清队列、
  写 `external_snapshot`（状态取本地值）并更新 rev。
- 失败按 1 / 5 / 15 分钟重试，3 次后 `failed`；`AdoFailureNotice` 由 Host 消费一次。
- 重启后 `AdoAutoSyncLoop` 继续处理未完成队列，不依赖内存。

## 五、界面

- 任务页：来源 chips「全部 / 本地 / ADO」；ADO 行有 `ADO` 徽标与
  「待同步 / 同步失败」小胶囊，失败带 title。
- 项目页：来源 chips「全部 / 本地 / ADO」；项目卡片显示 `ADO` 标记。
- 设置 → Azure DevOps：保留连接配置；新增「自动获取」总开关、间隔（5/15/30/60/120 分钟）、
  超时（3–60 秒）。
- 绑定云端项目对话框：新增「自动获取此项目」开关。
- 任务编辑：ADO 任务顶部提示状态自动回写、其它字段手动同步。
- 任务详情：
  - 已关联时展示「ADO 工作项」原生字段；
  - 打开时自动 `PullTodoAsync`，失败显示「离线数据 · 原因」；
  - 冲突时显示逐字段 diff（本地 / 云端两栏，选中的一侧高亮），可逐字段或一键全选，
    「应用选择」后刷新详情；
  - 原有「同步到云端 / 仅同步状态 / 从云端同步」保留。
- 提醒：`ReminderToastWindow.ShowAdoFailures` 复用提醒卡样式，非激活弹出，12 秒自动关。

## 六、验证

```powershell
dotnet build SDemo.Planner.slnf -c Release
dotnet test  tests/SDemo.Planner.Tests/SDemo.Planner.Tests.csproj -c Release
```

结果：构建通过；**145 个单元测试全部通过**。新增 `AdoV10Tests` 8 个用例覆盖：

1. 拉取写入 ADO 原生字段与快照；
2. `SetTodoStatus` 只入队、不发网络；
3. 双改冲突不落库且保留本地 rev；
4. 解决冲突可取云端标题、保留本地状态；
5. 队列回写成功后清空并更新 rev；
6. 自动获取间隔夹取 5–120；
7. 绑定 `AutoFetch` 往返；
8. 全局关闭时 `AutoFetchProjectIds` 为空。

## 七、未做 / 已知限制

- 自动回写仅状态（含完成），标题 / 说明 / 优先级 / 指派 / 迭代仍走手动「同步到云端」。
- 冲突解决结果只存在详情会话内；关闭详情未解决，下次打开会重新拉取并再次提示。
- 项目级自动获取遇到冲突只计数 + warning，不在列表里逐条展开；需打开详情解决。
- 失败提醒卡只在桌面 Host 弹；headless / 组件模式只落库。
- 未做 ADO 评论、附件、批量上传、取消关联、`ado_*` MCP 工具。

## 八、待验证（恢复 ADO 连接后）

1. 绑定项目 → 开启自动获取 → 等一个间隔，确认只拉绑定范围、失败不清本地。
2. 断网改状态 → 列表出现「待同步」→ 恢复网络，确认 1 分钟内回写、云端状态变化。
3. 连续断网 3 次 → 出现「同步失败」徽标 + 提醒卡；恢复后手动「仅同步状态」可清。
4. 云端改标题、本地改状态 → 打开详情出现 diff；选「用云端」标题 + 「用本地」状态，
   确认本地标题更新、状态入队回写。
5. 云端改标题、本地也改标题 → 冲突不自动覆盖，解决后 rev 前进且不再重复提示。
6. 超时（把超时调到 3 秒并断网）→ 详情显示离线数据，不弹未处理异常。
