# 事序 v0.11 · ADO 独立目录

> 2026-12-11。v0.10 把 ADO 工作项继续当成本地 `todo` 的一种来源，导致本地六状态与 ADO 原生状态互相打架。
> v0.11 的结论是：**ADO 是 ADO，本地是本地**。两套数据、两套状态、两个页面，只在“同步”这一层发生关系。

## 目标

- ADO 项目 / 工作项不再写进本地 `project` / `todo`，本地的项目、任务、Bug、迭代、日历完全不受影响。
- 已有旧镜像（`external_source=azure-devops` 的项目及其下任务）在启动时一次性软删；旧绑定设置一并清掉。
- ADO 工作项直接使用云端的 `System.State`，不再映射六状态；状态目录按工作项类型从云端读取并缓存。
- 任务详情打开即联网刷新；超时或失败保留本地缓存，并提示离线。
- 状态变更先试联网；失败进入后台队列，按 1 / 5 / 15 分钟重试 3 次；仍失败写同步记录并弹提醒卡。
- ADO 项目可单独打开后台自动获取；失败只更新错误信息，不覆盖已有缓存。

## 数据模型（迁移 `AdoV11`）

四张新表，和本地表**没有外键**：

| 表 | 用途 |
| --- | --- |
| `ado_project` | 云端项目、指派人、迭代范围、跳过已关闭、自动获取、上次同步 |
| `ado_work_item` | 工作项快照：rev / 类型 / 标题 / 描述 / 原生状态 / 原因 / 指派 / 迭代 / 优先级 / 标签 / 父项 / 变更时间 / URL |
| `ado_state` | 每个项目 + 工作项类型的云端状态目录（名称、category、color、排序） |
| `ado_sync_event` | 拉取/回写结果；失败事件未提醒前可被 Host 取走，提醒后标记 |

`ado_work_item` 的离线队列字段：`sync_state`（`pending` / `failed`）、`pending_state`、`sync_attempts`、`next_retry_at`、`sync_error`、`last_fetched_at`。
唯一键 `(ado_project_id, external_id)`；删除项目时软删其工作项并清空队列，重新添加同一云端项目会复活原项目与工作项。

## 服务

`AdoService`（`src/SDemo.App.Planner.Core/AdoService.cs`）是唯一入口：

- 连接：`ado.enabled|collectionUrl|pat`；PAT 只写不读，`AdoConnectionDto.HasPat` 只暴露布尔。
- 自动获取：`ado.autoFetch.enabled|intervalMinutes|timeoutSeconds`，默认关闭 / 15 分钟 / 8 秒；项目级 `auto_fetch` 开关。
- 项目：`TestConnectionAsync / ListProjects / AddProjectAsync / SyncProjectAsync / RemoveProject`。
- 工作项：`QueryWorkItems / GetWorkItem / RefreshWorkItemAsync / ChangeStateAsync / GetStates`。
- 队列：`PushDueStatesAsync`；`AdoAutoSyncLoop` 每 30 秒驱动一次，先回写队列，再按间隔自动获取。
- 提醒：`CollectNotices / MarkNoticesNotified`；Host 的 30 秒 UI 定时器调用，失败卡只弹一次。

### 状态回写

1. 点击状态 → 校验目标状态在当前类型的云端目录里。
2. 先 GET 最新工作项拿 rev，再 PATCH `test /rev` + `replace /fields/System.State`，不碰标题/描述。
3. 成功：更新本地缓存的 `state / rev`，清队列。
4. 超时 / 网络异常：写 `pending`，`next_retry_at=now`，返回“已排队”。
5. 409：说明云端刚被改过，同样入队；后台会重新 GET 最新 rev 再推。
6. 后台失败：1 分钟后第 1 次重试，5 分钟后第 2 次，15 分钟后第 3 次；第 3 次失败标记 `failed` 并写 `ado_sync_event`。

### 自动获取

`AdoAutoSyncLoop` 的 tick 是串行的：同一时刻只有一个拉取或回写在跑。项目满足
`auto_fetch && last_sync_at <= now - interval` 才拉；失败只写 `last_sync_ok=false` 与消息，
已有工作项缓存保留。详情页的“从云端刷新”不受自动获取开关影响。

## 界面

- 侧栏新增 `ADO 工作项`（连接启用后才显示）。
- `/ado`：项目卡片网格 + 下方工作台；卡片显示工作项数、上次同步、自动获取开关与设置入口。
- 添加项目：读取云端项目 → 选指派人 / 迭代 / 是否跳过已关闭 / 是否自动获取 → 首次同步；指派人下拉取自该项目工作项里出现过的显示名，没有数据时回退手填。
- 工作项详情：原生状态按钮（颜色取云端目录）、指派 / 迭代 / 优先级 / 原因 / 标签 / 父项 / 最后变更 / rev / 描述；
  打开时自动刷新，失败显示“继续使用本地缓存”；状态失败显示排队或错误。
- 本地页面不再出现 ADO 来源筛选、ADO 绑定/上传/关联/同步按钮；旧的 `AdoBadge` 组件保留但不再挂载。

## 旧镜像清理

`AdoService.CleanupLegacyMirror()` 在 `Program` 启动时执行一次：

- 软删 `project.external_source=azure-devops` 的项目、其下全部任务与迭代（含手写子任务，按用户确认）；
- 再兜底软删所有仍带 `azure-devops` 来源的孤立任务；
- 删除 `ado.bind.` 前缀的旧设置；
- 不删除云端数据，也不碰本地非 ADO 项目。

7 天内仍能在回收站恢复旧项目/任务；ADO 新目录是独立缓存，不参与回收站。

## 验证

- `dotnet build SDemo.Planner.slnf -c Release`：0 warning / 0 error。
- `dotnet test tests/SDemo.Planner.Tests/... -c Release`：91 通过（v0.11 新增 6 个独立目录用例 + 5 个离线状态队列用例）。
- headless 冒烟：临时库启动、`AdoV11` 迁移成功、`/v1/info` 200。
- 未实机验证：当前环境连不上 ADO，动态状态目录、真实状态回写和提醒卡只做了代码与离线用例验证。

## 未做

- ADO 工作项的新建 / 编辑标题描述 / 指派 / 迭代 / 标签回写（本期只做状态）。
- ADO 附件、评论、父子关系编辑、批量操作。
- `ado_*` MCP 工具；ADO 工作项进全局搜索/日历。
- 旧 `todo.external_*` 列与 `AdoV10` 的队列列仍在 schema 里（不再读写），留待后续清理迁移。
