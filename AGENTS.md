# AGENTS · sdemo.planner 子仓

> 路由文件。跨产品文档在 `../../docs/`（相对本仓根）。

## 职责

事序（sdemo.planner）：项目 → 大迭代 → 小迭代 → 工作项（任务/Bug/调研/杂务）；日常习惯与定时提醒；待办与日程同库不同表；AI 草稿审阅后入库；ICS 导出与只读订阅。

## 现状（2026-12-21）

✅ **2026-12-21 v0.12 ADO 云端同步与写回（构建 + 100 单测通过）**：
- 规则：项目/任务分本地与 ADO 两种；ADO 覆盖云端项目、迭代、任务、Bug，独立 `ado_*` 表无本地外键。
- 云端写回：详情可改状态（PATCH `System.State`）、编辑标题/说明/优先级/指派/迭代/标签（只 PATCH 相对缓存变化的字段）、上传附件（POST `_apis/wit/attachments` + PATCH `AttachedFile` 关系）；先 GET 最新 rev 再带 `test /rev`，成功后才更新缓存，失败不改缓存。
- 断开连接：同步/刷新/写回遇到超时、网络或 5xx 等错误把项目 `last_sync_ok=false` 并显示「断开连接」；云端明确拒绝 400/409 不标记断开；恢复后自动刷新变回「已连接」。
- 持续一致：`AdoAutoSyncLoop` 启动首轮强制刷新全部 ADO 项目，之后按间隔刷新全部（默认 5 分钟、1–120）；打开 ADO 页/切换项目/打开详情立即刷新；`AdoService.Changed` 驱动页面重绘。
- 迭代：迁移 `AdoV12` 新增 `ado_iteration`；成功同步时随快照整体替换，工作项缓存同时清理云端已删除/移出范围的条目。
- 界面：`/ado` 按迭代分组展示任务/Bug，含连接状态胶囊、断开提示条与重连；详情状态按钮 + 云端字段编辑区 + 附件上传/展示 + 「在 ADO 打开」；桌面任务组件新增「本地任务 / ADO 云端」来源切换，ADO 模式可按项目 / 迭代 / 类型筛选并打开详情写回。
- 云端更新提醒：后台 `SyncProjectAsync` 发现工作项新增/变更写 `ado_sync_event(direction=update, ok=true)`，Host 轮询后 `ReminderToastWindow.ShowAdoNotices` 弹右下角提醒卡；设置「云端有更新时弹出提醒」默认开（`ado.notifyUpdates`），页面内刷新传 `notifyUpdates:false` 不重复弹。
- 验证记录：[docs/planner-v12.md](docs/planner-v12.md)。

✅ **2026-12-11 v0.11 ADO 独立目录（已被 v0.12 的写回规则取代）**：
- 分离：ADO 项目/工作项改存 `ado_project` / `ado_work_item` / `ado_state` / `ado_sync_event`，与本地 `project` / `todo` 无外键；本地项目、任务、Bug、迭代、日历不再受 ADO 状态影响。
- 清理：启动时 `AdoService.CleanupLegacyMirror()` 软删旧 `azure-devops` 镜像项目及其下全部任务/迭代（含手写子任务），删 `ado.bind.` 设置；7 天内可回收站恢复。
- 状态：直接使用云端 `System.State`；`FetchStatesAsync` 按项目 + 工作项类型缓存状态目录，详情按云端状态按钮改状态，不再映射本地六状态。
- 自动获取：全局 `ado.autoFetch.enabled|intervalMinutes|timeoutSeconds`（默认关、15 分钟、8 秒）+ 项目级 `auto_fetch`；`AdoAutoSyncLoop` 30 秒 tick 串行拉取，失败保留缓存。
- 详情：打开自动 `RefreshWorkItemAsync`，失败显示离线提示；原生字段全部落独立表。
- 离线回写：`ChangeStateAsync` 先 GET 最新 rev 再 PATCH；超时/网络/409 入 `pending`，后台按 1/5/15 分钟重试 3 次，成功清队列，失败写 `ado_sync_event` 并由 Host 弹提醒卡。
- 迁移 `AdoV11`：四张 ADO 表；`ado_work_item` 含 `sync_state / pending_state / sync_attempts / next_retry_at / sync_error / last_fetched_at`。
- 验证记录：[docs/planner-v11.md](docs/planner-v11.md)。

✅ **2026-11-19 修复与增强（构建 + 127 个单元测试通过）**：附件上传、Markdown 渲染、未结束筛选。
- 附件上传（2026-11-19）：`AttachmentPanel` 改用 Blazor `<InputFile>` 浏览器文件选择，不再调用 `IPlatformFiles.PickFile`；任务详情、完成弹窗、项目详情、迭代编辑、进展均可上传；新建任务在 `TaskEditor` 里暂存到 `%TEMP%\sdemo-planner\uploads`，`CreateTodos` 成功后再 `AddAttachment`，失败只 Toast，不回滚任务。此前所有入口传 `OwnerType="AttachmentOwnerTypes.Todo"` 未加 `@`，服务收到的是字面量，导致附件一直报「只能挂在任务…」；统一改为 `@AttachmentOwnerTypes.*`。
- 任务编辑（2026-11-19）：`TaskEditor` 新增「任务附件」段；编辑态直接挂当前任务，新建态暂存。
- Markdown（2026-11-19）：`MarkdownRenderer`（Markdig 0.44.0，`UseAdvancedExtensions` + `SoftlineBreakAsHardlineBreak` + `DisableHtml`）与 `MarkdownView`；任务说明、完成说明、进展备注、项目说明均按 Markdown 渲染；编辑框占位提示支持 Markdown。
- 未结束筛选（2026-11-19）：`TodoQuery.Status=unfinished` = 状态不是 closed / canceled；任务页默认「未结束」，下拉含「全部状态」，搜索时仍切到 all；`PlannerService.NormalizeStatus` 白名单同步。
- 样式（2026-11-19）：`app.css` 增加 `.attach-pick*` 与 `.markdown-body`（全部走主题 token）。

✅ **v0.9 已实现（构建 + 单元测试通过；ADO 环境暂不可连，未实机验证）**：ADO 上传 / 关联 / 只同步状态。

- 上传（v0.9）：新建任务弹窗在「项目已绑定云端」时显示「同时上传到 Azure DevOps」；保存落库后调 `AdoImportService.UploadTodoAsync`，失败只影响 Toast，不回滚本地任务。任务详情对未关联任务也提供「上传为新工作项」。
- 客户端（v0.9）：`AdoClient.CreateWorkItemAsync` POST `.../workitems/${类型}?api-version=5.1`，类型候选 `AdoMapper.ToAdoWorkItemTypes`（Bug→Bug/缺陷，其它→任务/Task）× 状态候选，400/404 逐个降级，最后退化为不带 `System.State`；成功解析 id / rev / `System.TeamProject`。
- 关联（v0.9）：详情「云端工作项」输入 ADO 编号 → `AdoImportService.LinkTodoAsync`；校验编号存在、云端项目与绑定一致、未被别的本地任务占用，只写 `external_*`，不改本地标题 / 内容 / 项目，也不涨 `revision`。
- 只同步状态（v0.9）：`AdoClient.UpdateWorkItemStatusAsync` 只 PATCH `test /rev` + `replace /fields/System.State`；`PushStatusAsync` 先 GET 最新 rev（409 最多重读一次），因此云端改过标题 / 说明也能推状态，不会覆盖它们。
- 数据（v0.9）：`AdoWorkItemDto.ProjectName`；`PlannerService.GetTodoByExternal` 供关联查重；`MarkAdoPushed` 仍是唯一写 `external_*` 的入口。
- 界面（v0.9）：任务详情新增「云端工作项」段（已关联：ADO 链接 + rev + 同步到云端 / 仅同步状态 / 从云端同步；未关联：编号 + 关联已有 / 上传为新工作项）；`TaskEditor` 注入 `AdoImportService` 判断绑定。
- 测试（v0.9）：`tests/SDemo.Planner.Tests/AdoWriteTests.cs` 10 个用例；全量 136 通过。
- 验证记录：[docs/planner-v09.md](docs/planner-v09.md)。

✅ **v0.8 已实现（构建 + 单元测试通过）**：任务阶段进展（progress）。
- 进展（v0.8）：`todo_progress` 表（迁移 `ProgressV8`），一条 = 一个阶段；`title`（≤80）、`notes`（≤2000）、可选 `percent` 0–100、`artifacts_json`；`revision` 独立并发，软删 + 回收站。
- 服务（v0.8）：`PlannerService.Progress.cs` 提供 `ListTodoProgress / AddTodoProgress / UpdateTodoProgress / DeleteTodoProgress`；`TodoProgressPatch` 是合并语义（`ClearNotes/ClearPercent/ClearArtifacts` 显式清空）；超 100 条报 `LIMIT`，revision 不符报 `CONFLICT`。
- 汇总（v0.8）：`MapTodos` 一次 `QueryProgressForTodos` 得到 `TodoDto.ProgressCount / ProgressPercent（最近一条带百分比的）/ LatestProgressTitle`，列表行显示进度胶囊；不写 `todo.revision`。
- 附件（v0.8）：`AttachmentOwnerTypes.Progress`；进展可挂附件，路径 `{root}\progress\{progressId}\...`；进展物理清理后文件由 `PurgeExpired` 的孤儿扫描收掉。
- 界面（v0.8）：`TaskProgressPanel` 插在任务详情「任务说明」与关联 Bug 之间——时间线卡片、内联编辑器、产物链接、折叠附件面板；`TaskRow` meta 末尾进度胶囊。
- 验证记录：[docs/planner-v08.md](docs/planner-v08.md)。

✅ **v0.7 已实现（构建 + 单元测试通过）**：直接拉取 ADO 项目、任务/项目/迭代附件系统。

- **KB 引用登记（2026-11-14）**：`KbRefSyncLoop` 监听 `PlannerStore.LinksChanged`，link 变化后立即扫 `sdemo.kb/doc/...@v#...`，通过 `POST /v1/refs` 登记、移除后 `POST /v1/refs/retract`；30 秒轮询仅兜底。token 读 `%LOCALAPPDATA%\SDemo\Hub\apps\sdemo.kb\tokens\sdemo.planner.token`，端点读上一级 `sdemo.kb.json`；KB 未启动时跳过，不阻塞 Planner。无 `@版本` 的 KB 链接会被跳过（登记进去会让影响面漂）。
- 拉取项目（v0.7）：项目页筛选条「拉取 ADO 项目」→ `AdoPullDialog`：选云端项目、指派人、迭代勾选树、只同步未关闭；`AdoImportService.PullProjectAsync(AdoPullProjectInput)` 拉快照后 `PlannerService.EnsureAdoProject` 建/复用本地项目、写项目级绑定、`ApplyAdoSnapshot` 落库，`AdoSyncResultDto.ProjectCreated` 区分新建/复用，成功后可「打开项目」。
- 同名保护（v0.7）：本地已有同名但未绑定的项目时拒绝拉取（提示先绑定或给云端项目改名），避免同一云端项目出现两份本地副本；已绑定的项目重复拉取幂等复用。
- 附件（v0.7）：`attachment` 表（迁移 `AttachmentsV7`），owner 为 `todo|project|iteration`；`AttachmentPanel` 挂在任务详情、完成任务弹窗（完成附件）、项目详情、迭代编辑（仅编辑态）；`IPlatformFiles` 桌面实现 `DesktopPlatformFiles`（WPF 文件/目录对话框、打开文件、资源管理器定位），Hub 侧注册 `NullPlatformFiles`。
- 附件目录（v0.7）：默认 `%APPDATA%\SDemo\Apps\sdemo.planner\attachments`，存 `attachments.rootDir` / `attachments.previousRootDir`；设置 →「附件存储」可改目录、保存并迁移、一键迁移、恢复默认；迁移复制成功后才删源，失败保留旧目录；单文件上限 `PlannerConstants.MaxAttachmentBytes` = 100 MB。
- 附件细节（v0.7）：布局 `{root}\{ownerType}\{ownerId}\at_{id}{ext}`；SHA-256；文件名清洗、路径越界拦截；删除先软删行再删文件；`PurgeExpired` 同时清理 7 天后的附件行与宿主已删的孤儿文件。
- 验证记录：[docs/planner-v07.md](docs/planner-v07.md)。

✅ **Hub 桌面组件（2026-11-09）**：Host 通过 `HubServer` 提供 `/widgets/calendar` 与 `/widgets/tasks`。
- 登记：`/v1/info` 与 `%LOCALAPPDATA%\SDemo\Hub\apps\sdemo.planner.json` 的 `widgets` 数组两处必须同步；组件页只接受 `<appId>.localhost` + host-only cookie。
- 日历组件：月视图、日程、任务截止与假期；双击格子看当天安排。
- 任务组件（`Components/TaskWidget.razor`）：只列 open/doing；默认 `TodoSort.Priority`（优先级升序 → 截止升序），可切截止 / 最近更新 / 创建时间；项目 + 迭代 / 小迭代筛选（选大迭代含子迭代，另有「未归入迭代」）；行内完成（完成弹窗）、延期、查看，双击看详情；详情状态下拉：非终态直接改，终态转完成弹窗；默认显示 10 条，宿主组件设置经入口 `?rows=N` 调整（1–50），列表上限 50。
- 验证记录：[docs/planner-widget-tasks.md](docs/planner-widget-tasks.md)。

✅ **v0.6 已实现并实机验证**：Azure DevOps 任务与冲刺只读接入。
- 连接（v0.6，全局）：设置 →「Azure DevOps」只配连接：集合地址（到集合为止，例 `http://172.30.184.25:8088/Utilities`）+ PAT + 启用，按钮「保存 / 测试连接」（测试读认证用户 + 可见项目数）。存 `app_setting` 的 `ado.enabled|collectionUrl|pat`；PAT 只写不读（`AdoConnectionDto.HasPat` 只暴露布尔）。
- 项目绑定（v0.6，按项目）：本地项目自己在项目页「绑定云端项目」对话框（`AdoBindingDialog`）里配云端项目（`_apis/projects` 下拉）、指派人、迭代、是否跳过已关闭，然后「立即同步 / 测试范围」。绑定存 `ado.bind.{projectId}.*`（project/assignedTo/iterations 换行分隔/skipClosed/lastSync*）。同步**不新建本地项目**，只链接已有项目（`ProjectLinked`）。
- 拉取（v0.6）：`AdoClient` 走 Basic PAT + `api-version=5.1`（`connectionData` 必须 `5.1-preview.1`）；取项目、迭代分类树（含根节点）、WIQL 取 id、每 200 一批取工作项详情；WIQL 带指派人/迭代别名/跳过已关闭。
- 映射（v0.6）：`AdoMapper` 状态（新建→open/活动→doing/已解决→done/已验证→verified/已关闭→closed/已删除→canceled）、类型（Bug→bug/调研→research/杂务→chore）、优先级 P1..P4→4..1、HTML 说明转纯文本、迭代状态按起止推。
- 落库（v0.6）：`PlannerService.ApplyAdoSnapshot(snapshot, projectId)` 按 `external_source + external_id` 幂等 upsert；项目/迭代/任务加 `external_*` 列（迁移 `AdoV6`）；导入条目 `Source=import`、操作者 `import`；ADO 为权威源，本地手工条目不动。
- 同步范围（v0.6）：指派人（空=全部、`@Me`=PAT 账号、或具体的人）、迭代（勾选节点，自动带子节点与祖先；不勾=全部）、只同步未关闭（WIQL 排除 Closed/Done/Resolved）；范围只决定拉什么，不删本地旧条目。
- 界面（v0.6）：设置「Azure DevOps」只留连接；项目页「绑定云端项目 / 云端项目 · xxx」+（已绑定时）「从 ADO 同步」「在 ADO 打开」；绑定对话框里迭代是主题化勾选列表（层级缩进 + 起止日期）、「只同步未关闭」是开关、「保存并关闭」保存即收起；项目卡片 `ADO` 标记；任务行与任务详情 `ADO #id` 徽标（详情可点开 ADO 页）。
- 单任务同步（v0.6）：任务详情「同步到云端 / 从云端同步」推拉标题、说明、状态、优先级；推送走 JSON Patch（`test /rev` 守卫，409 提示先拉取），状态候选循环试（`ToAdoStates`），说明转 HTML（`ToAdoHtml`），成功后新 rev 回写本地。
- 真实环境（2026-11-09，用户 `Liu, Qihui`）：获取项目 6 个；项目 dynabookAssistant-Agent 共 68 个工作项、5 个迭代（1 大 4 小）。早期模型（同步自动建项目）首次全新建、二次 0 新建 0 更新 68 未变；范围同步 Xie, Huangteng + 3.0.1 + 只同步未关闭 = 11 条（进行中 9、待办 2）。现行模型（项目绑定）：新建本地项目 → 绑定同上范围 → 首次 `ProjectLinked` + 迭代 2 新建 + 任务 11 新建，二次 0 新建 0 更新 11 未变。
- 验证记录：[docs/planner-v06.md](docs/planner-v06.md)。

✅ **v0.5 已实现**：项目多分组、MCP 总开关与逐工具开关、迭代说明区自适应、任务说明一键复制、任务列表默认按状态排序、任务派生 Bug。
- 项目分组（v0.5）：`project_group` + `project_group_member` 多对多；`ProjectDto.Groups`；项目页有分组筛选与「管理分组」弹窗；项目编辑可多选；删除项目/分组会清理成员行。
- MCP 开关（v0.5）：`app_setting` 里 `mcp.enabled` 与 `mcp.tool.<name>`；总开关关闭时 `tools/list` 为空且调用返回 `MCP_DISABLED`，单工具关闭返回 `MCP_TOOL_DISABLED`；设置页「MCP 服务」可逐项开关。
- 迭代弹窗（v0.5）：`modal-lg`，开始/结束在说明之前，说明 textarea 置底并用 `field-sizing: content` 自适应高度，正文可滚动。
- 任务弹窗（v0.5）：备注 `.task-notes` 最小 140px、最高 56vh，随输入长高；任务说明复制按钮紧贴标题。
- 任务派生 Bug（v0.5）：任务详情「关联 Bug」可多次新建；Bug 用 `ParentTodoId` 挂来源任务，项目/迭代继承；`TodoQuery.ParentTodoId` 可按父任务查子项。
- 排序（v0.5）：`TodoSort.Status`，doing > open > done > verified > closed > canceled；任务页默认，项目详情直属任务与 Backlog 同序。
- 迁移（v0.5）：`ProjectGroupsAndSettingsV5`。

✅ **v4 已实现并实机验证**：在 v3 六状态/完成记录/托盘之上完成更名「事序」、搜索可清除、中国法定节假日联网同步与手动假期管理。
- 六件套：`Contracts` / `Storage` / `Core` / `Mcp` / `Web` / `Host`，`SDemo.Planner.slnf`。
- 真实 EF migrations（含 FTS5 虚表 + `WorkspaceV2` + `WorkspaceV3` + `HolidaysV4` + `AddRoutineOnceAt`）+ 软删回收站 + outbox/op-log + MCP 审计。
- Host 是 WPF 外壳 + `BlazorWebView`；业务 UI 全在 `SDemo.App.Planner.Web`（RCL）。主窗口关闭收进托盘，提醒继续。
- 页面：首页、项目列表/详情、任务、日历（任务 + 日程 + 节假日）、日常、草稿、回收站。
- 页面标题（v4.2）：各页不再有 `.page-head` 英雄区，标题/说明统一在 topbar（`MainLayout` 的 `PageTitle`/`PageDescription`）；页面动作走右对齐 `.page-toolbar` 或筛选条里的 `.push-right`。
- 窗口（v4.2）：自绘标题栏（`WindowStyle=None` + `WindowChrome`），40px、图标 +「事序 · 项目与日常」+ 最小化/最大化/关闭；双击标题栏最大化；`WM_GETMINMAXINFO` 把最大化钉在工作区。
- 项目详情（v4.2）：大迭代/小迭代都可折叠；任务按「小迭代自己的列表 + 大迭代直属任务」展示，不再聚合。
- 日历（v4.2）：周末格子标灰色「休」badge，法定假期优先显示休/班；周末底色与日号弱化。
- 日历（v4.3）：假期徽标放大并给有假期的格子加底色（补班橙色「班」）；格子右下角 hover「+」直接新建任务并预填当天截止；工具栏不再有「任务」按钮。
- 项目页（v4.3）：「新建项目」在 topbar、「新建任务」左侧；由 `MainLayout.IsProjectsPage` 路由判断渲染，不用 Sections。
- 任务详情（v4.3）：始终显示「任务说明」段，空时给占位提示。
- 任务详情（v4.5）：底部「操作记录」回放 `op_log`，显示创建/修改/调优先级/改状态/延期/删除/恢复的动作、时间、操作者与字段前后值。
- 主题（v4.3）：深色/浅色双主题，默认跟随系统；设置入口在侧栏底部与「退出应用」同排；选择存 localStorage `planner-theme`，WPF 标题栏经 `IThemeHost` 同步。
- 导航与托盘（v4.4）：浅色选中项用深靛蓝字 + 细描边；「新建日常」常驻 topbar；项目详情顶栏「新建任务」自动预填当前项目；托盘菜单用 `TrayIcon.BuildMenu(dark)` + `DynamicResource` 跟随主题，标题区移进 ControlTemplate 不再可选。
- 工作项状态：open/doing/done/verified/closed/canceled；终态可写完成说明 + 产物；任务可延期（1 天/1 周/1 月/指定时间）。
- 任务列表（v4.1）：左侧只读状态徽标，点行看详情；右侧状态下拉/编辑/延期；分组支持「按项目」「项目 + 迭代」，两级都可折叠。
- 迭代下拉显示「大迭代 · 小迭代」，放不下时退化为只显示小迭代（`SelectOption.CompactLabel`）。
- 迭代可完成/重开；完成大迭代级联小迭代。
- 日常提醒：固定时间 / 每隔 N 分钟 / 仅一次（`once_at`，到点后自动停用）；30 分钟宽限；`last_fired_at` 去重；右下角非激活 Toast。
- 提醒卡（v4.6）：独立 WPF 窗口，跟随深浅主题；启动时按系统主题兜底；设置「关于」显示版本 0.5.0。
- 日历节假日：`holiday` 表；`HolidaySyncService` 拉 timor.tech；manual 优先于 remote；月格显示休/班 badge 与名称。
- 搜索：默认全部状态；支持清空按钮/Esc/任务页「清除」；关键字命中标题、备注、完成说明。
- 13 个 `todo_*` MCP 工具；app 面 `/v1/health|handshake|shutdown`；设置页可整体关闭 MCP 或逐工具关闭。
- 宿主联调、ICS 导入 Outlook 沿用 v1；v2 月历暂不支持拖拽改期。
- 组件（v4.3 前）曾于 2026-11-07 移除，2026-11-08 起以 DesktopAssembly Hub 组件（`/widgets/*`）恢复；当前为日历 + 任务。宿主拉起时直接显示主窗口，组件窗口由宿主另行拉起。
- 验证记录：[docs/planner-v05.md](docs/planner-v05.md)、[docs/planner-v4.md](docs/planner-v4.md)、[docs/planner-v3.md](docs/planner-v3.md)、[docs/planner-v2.md](docs/planner-v2.md)、[docs/p2-verification.md](docs/p2-verification.md)；v1 设计：[docs/planner-design.md](docs/planner-design.md)。

未做：`project_*` / `iteration_*` / `routine_*` / `holiday_*` / `attachment_*` / `progress_*` MCP 工具；`SetTodoStatus` / `PostponeTodo` / `CompleteIteration` 的 MCP 工具；日程拖拽/重复规则；托盘开机自启；ADO 新建 / 标题描述编辑 / 指派与迭代字段回写 / 评论与附件同步、`ado_*` MCP 工具；附件在线预览。
P5：outbox 合并、ICS 只读订阅。

## 目录

```
src/SDemo.App.Planner.Contracts  DTO、输入、常量、错误码、JSON/时间口径
src/SDemo.App.Planner.Storage    EF 实体 + migrations + FTS5 + 事务写入
src/SDemo.App.Planner.Core       服务门面、校验、ICS、草稿拆分、相似度、项目/迭代/日常/提醒
src/SDemo.App.Planner.Mcp        JSON-RPC、工具目录、风险元数据、审计
src/SDemo.App.Planner.Web        Blazor RCL：Pages / Components / Layout
src/SDemo.App.Planner.Host       WPF 外壳 + BlazorWebView + MainWindow + ReminderToastWindow + TrayIcon + AppServer
tests/SDemo.Planner.Tests        xunit（存储 / 服务 / MCP）
deploy/                          app.json
tools/                           install-planner.ps1 / smoke-mcp.ps1 / smoke-calendar-drag.ps1 / accept-host.ps1
```

## 命令

```powershell
dotnet build SDemo.Planner.slnf -c Release
dotnet test  tests/SDemo.Planner.Tests/SDemo.Planner.Tests.csproj -c Release
dotnet build src\SDemo.App.Planner.Web -c Release   # 只查 Blazor 编译
pwsh tools\smoke-mcp.ps1          # headless + 真实 HTTP 调 13 个工具
pwsh tools\smoke-calendar-drag.ps1 # v1 WPF 月历拖拽（v2 Blazor 未实现，仅存档）
pwsh tools\accept-host.ps1        # 真宿主：发现/ensure/主窗口/MCP（需 Shell 已构建）
pwsh tools\install-planner.ps1    # 发布到 %APPDATA%\...\apps 并重算 sha256
```

本地调试：

```powershell
dotnet run --project src\SDemo.App.Planner.Host -- --db=%TEMP%\planner-dev.db
# headless（供脚本/MCP 调试）：
dotnet run --project src\SDemo.App.Planner.Host -- --headless --instance=dev --db=%TEMP%\planner-dev.db
```

## 必读

| 改什么 | 读 |
| --- | --- |
| **v0.12 ADO 云端同步 / 写回 / 迭代 / 断开连接 / 持续刷新** | [docs/planner-v12.md](docs/planner-v12.md) |
| **v0.11 ADO 独立目录 / 动态状态 / 自动获取 / 离线回写（已被 v0.12 取代）** | [docs/planner-v11.md](docs/planner-v11.md) |
| **v0.10 旧 ADO 混表方案（已被 v0.11 取代）** | [docs/planner-v10.md](docs/planner-v10.md) |
| **任务阶段进展** | [docs/planner-v08.md](docs/planner-v08.md) |
| **任务桌面组件** | [docs/planner-widget-tasks.md](docs/planner-widget-tasks.md) |
| **v0.7 拉取 ADO 项目 / 附件** | [docs/planner-v07.md](docs/planner-v07.md) |
| **v0.6 Azure DevOps 接入** | [docs/planner-v06.md](docs/planner-v06.md) |
| **v0.5 分组/MCP 开关/排序** | [docs/planner-v05.md](docs/planner-v05.md) |
| **v4 更名/搜索/节假日** | [docs/planner-v4.md](docs/planner-v4.md) |
| **v3 状态/完成记录/延期/下拉/排序/托盘** | [docs/planner-v3.md](docs/planner-v3.md) |
| **v2 产品/数据/提醒** | [docs/planner-v2.md](docs/planner-v2.md) |
| 需求与验收 | [docs/requirements.md](docs/requirements.md) |
| v1 数据模型 / 日历 / ICS / 决策 | [docs/planner-design.md](docs/planner-design.md) |
| 已跑过的门禁 | [docs/p2-verification.md](docs/p2-verification.md) |
| MCP 工具面与审批 | [docs/planner-mcp-surface.md](docs/planner-mcp-surface.md) |
| 跨应用引用 / 统一搜索 / 审批矩阵 | [../../docs/integration.md](../../docs/integration.md) |
| 宿主怎么拉起本应用 | [../../docs/contracts/host-protocol.md](../../docs/contracts/host-protocol.md) |

## 铁律

1. **零模型凭证**：不引入 `IChatClient` / `ApiKey`；AI 草稿由 DesktopAgent 生成。
2. **草稿不入库**：`todo_plan_from_text` 只落草稿区；`todo_accept_draft` 才写正式表。
3. **同库不同表**：`todo` / `event` / `project` / `iteration` / `routine` 各自实体与接口，不要做万能实体；工作项复用 `todo`。
4. **删除软删**：`deleted_at` + 7 天回收站；MCP 写操作落审计。
5. **不直连其它应用**：只存 `sdemo.kb/doc/...` 这类 URI 字符串。
6. **契约优先**：常量（上限、阈值、错误码）在 `Contracts`，改它等于改契约，
   同步改 `docs/` 与测试。

## 常见坑

- 所有时间存 UTC，显示转本地；输入必须带时区偏移（`IsoTime.TryParseUtc`）。
- Host 必须是 `Microsoft.NET.Sdk.Razor`；`wwwroot` 交给 Razor SDK 当静态资产，不要手动 `<Content Include>`。
- 不能在 `app.Run()` 前 `Show()` 主窗口；WebView2 会抛 `EnsureCoreWebView2Async cannot be used before the application's event loop has started running`。先设 `app.MainWindow`，再 `app.Run(main)`。
- Blazor 的 `<input type=date/time>` 不要直接 `e.Value?.ToString()`；用 `PlannerPageBase.DateValue/TimeValue`，否则会带秒/区域格式，后端报 `时间格式必须是 HH:mm`。
- 项目/迭代最多两层：小迭代必须挂同项目的大迭代；`TodoPatch` 换项目时清掉不匹配的迭代。
- 日常提醒固定时间有 30 分钟宽限，`last_fired_at` 当天去重；仅一次提醒存 UTC `once_at`，到点触发后自动 `Enabled=false`，不会每天重复；`CollectDueReminders()` 会写 `last_fired_at`，测试时注意。
- 关闭主窗口是 `Hide()` 到托盘（`allowClose=false`），不是退出，提醒 tick 继续；`ExitApp()` / 托盘「退出」才真退出并清理 `Shell_NotifyIcon`。
- 托盘用 `TrayIcon.cs` 的 Win32 `Shell_NotifyIcon` + `HwndSource`；不要给 Host 加 `<UseWindowsForms>`，会和 WPF 的 `Application`/`MessageBox`/`Brushes`/`Cursors`/`Color`/`KeyEventArgs` 产生 `CS0104`。
- 工作项终态是 `done/verified/closed/canceled`；项目/迭代完成统计只算 `done/verified/closed`，`canceled` 排除；终态写 `completed_at`，非终态清空。
- 完成说明/产物走 `SetTodoStatus`，不要只改 `TodoPatch.Status`；任务列表默认 `Status=unfinished`（未结束），搜索时切回 `all`。
- 自定义下拉统一用 `Components/SelectBox.razor`，别新增原生 `<select>`；多个下拉的互斥由 `PlannerUi.SelectOpened` 协调。收起靠 `planner.js` 的 `watchOutside`（document pointerdown/Escape/scroll），**不要再加透明 backdrop 或把 SelectBox 包进 `<label>`**，否则点击会转回触发器导致收不起来。
- 托盘菜单是 `XamlReader.Parse` 的自绘模板；三段 XAML 都要带 `xmlns:x`，否则启动时抛 `XamlParseException`「前缀 x 未映射」。
- 自绘标题栏：`WindowStyle=None` + `WindowChrome`，`CaptionHeight=0` 时窗口按钮才能收到点击；拖拽靠 `TitleBar_MouseLeftButtonDown` 里 `DragMove()`。无边框最大化会盖住任务栏，必须在 `WndProc` 处理 `WM_GETMINMAXINFO` 把尺寸钉在 `rcWork`。默认 1180×740，别调回 1280×840——150% 缩放下它等于工作区，最大化看不出变化。
- 任务行 `TaskRow` 自带状态下拉/编辑/延期，页面只需 `<TaskRow Todo="todo" />`；分组折叠键用 `"p:" + 项目Id` 与迭代 Id，别混用。
- 任务标题的删除线只给终态 `closed` / `canceled`（`.task-row.is-closed`、`.calendar-item.closed`、`.calendar-day-item.is-closed`）；`done` / `verified` 后面还有验证与关闭两步，不画删除线，只用 `is-done` 弱化颜色。改这里要同步 `TaskRow.IsClosed`、`Calendar.IsClosed` 和 `CalendarItem.Closed`。
- 任务行不要加 `opacity`（`is-done` 曾经用 opacity: .5）——它会让内部下拉继承半透明，并生成 stacking context，fixed 菜单被后续行盖住。弱化用颜色/子元素透明度。
- 顶栏「新建任务」走 `MainLayout.OpenNewTask()`：路由是 `/projects/{id}` 时把 `projectId` 传给 `Ui.OpenTask`，否则新建任务会丢项目。
- 托盘标题不要塞进 `menu.Items`（会被 WPF 包成 MenuItem 出现 hover/选中）；标题画进 `MenuTemplate`，颜色用 `{DynamicResource Tray*}`，由 `BuildMenu(dark)` 写 `menu.Resources`。
- 主题：颜色一律走 `--surface-*` / `--wash-rgb` / 语义 token，别新写 `rgba(255,255,255,α)` 或深色 hex，否则浅色主题下会瞎；半透明遮罩写 `rgba(var(--wash-rgb), α)`。主题存 localStorage `planner-theme`，`ThemeService` + `IThemeHost` 同步 WPF 标题栏。
- 提醒卡是 WPF 窗口，不读 CSS token；主题由 `HostThemeBridge` 调 `ReminderToastWindow.SetTheme`，颜色改 `ReminderToastWindow.Palette`，别再写死深色。
- `SectionOutlet`/`SectionContent` 在 BlazorWebView 里不渲染（内容被静默丢弃），页面级 topbar 动作改用 `MainLayout` 路由判断。
- 日历格子是 `<button>`，hover「+」用 `<span class="cell-add">` 绝对定位，别嵌 button。
- 节假日：`HolidaySyncService` 只替换 `source=remote`，同日 `manual` 必须保留；手动假期离线可用，联网失败不能清空已有数据。
- 搜索：`MainLayout` 的输入框在回车后保留关键字；清除走 `ClearSearch()` 回 `/tasks`；`Tasks` 的搜索必须保持 `Status=all`。
- 迁移必须让 `dotnet ef` 重新 build，别加 `--no-build`，否则会生成空迁移。
- 每次写都要 `revision + 1`（含删除/恢复）；MCP 写工具必须带 `expectedRevision`。
- ADO 接入：`api-version` 只能 5.1（这台服务器 6.0/7.1 直接 400），且 `connectionData` 必须写 `5.1-preview.1`，否则报「处于预览状态」。
- ADO 路径两套口径：分类节点是 `项目\迭代\3.0.1`，工作项 `System.IterationPath` 是 `项目\3.0.1`（不含迭代根节点）。比对前过 `AdoMapper.NormalizePath`，并给每层注册「去掉根节点」的别名，否则全部拍平成大迭代。
- 迭代根节点的 `name` 服务端给的是项目名，展示名用路径末段（通常是「迭代」）。
- 导入更新走整行克隆：`PlannerStore.ApplyTodoWrites` 是 `SetValues` 整行覆盖，漏字段会被写空，tags/links 也要显式带上。
- ADO 同步不新建本地项目（0.6 的绑定路径）：绑定存 `ado.bind.{projectId}.project|assignedTo|iterations|skipClosed|lastSync*`，不是全局 `ado.*`；0.7 的「拉取 ADO 项目」才会新建项目，走 `EnsureAdoProject`，同名未绑定项目会被拒绝。
- `ListTodos` 的 `Limit` 被夹在 `PlannerConstants.MaxListLimit`（50），UI 想看全量要另加查询，别误判成丢数据。
- 页面取数都在 UI 线程：`PlannerPageBase.OnInitialized` 直接 `Reload()`，别在里面加重活。EF Core 首次建模 + 查询首次编译是一次性 1–3 秒成本，`Program.WarmUpQueries` 在窗口出现前跑一遍（日志「预热查询完成」），新增查询形态记得同步加进去，否则第一次切到该页会卡住窗口。
- `PlannerPageBase.OnServiceChanged` 已做 150ms 合并：批量写（ADO 同步/导入/恢复）会连发几十次 `Changed`，不要再在页面里直接订阅 `Service.Changed` 重绘。
- FTS 是迁移 SQL 建的虚表，`todo_fts` 的 rowid 存在 `todo.fts_row_id`；
  Entity 里没有 `todo_fts` 的 DbSet，别用 `EnsureCreated`。
- 相似重复阈值 0.75；完全重复只拒绝 AI/meeting 来源，manual 不拦。
- `outbox` + `op_log` 与实体写在同一事务，别事后补。
- 宿主拉起时直接显示主窗口；组件窗口由 Hub 面 `/widgets/*` 单独提供，不依赖主窗口。主窗口关闭仍是 `Hide()` 到托盘。
- 安装目录是 `%APPDATA%\SDemo\DesktopAssembly\apps\sdemo.planner`（不是 `%LOCALAPPDATA%`），
  宿主只扫 APPDATA；`runtime` 与日志仍在 `%LOCALAPPDATA%`。
- 组件登记在 `HubServer.BuildInfo()` 与 `WriteConnectionFile()` 两处 `widgets` 数组，新增组件必须同步，否则宿主发现不到；不要再加 `widget.json`。
- `HubServer` 的 DI 要跟桌面壳对齐：`AdoClient` / `AdoService` / `IPlatformFiles` 漏注册时，`MainLayout` 或 ADO 页会直接报「无法注入服务」；Hub 侧必须注册 `NullPlatformFiles`，组件不弹桌面对话框。
- 附件目录默认值在 `PlannerPaths.AttachmentsDirectory`，但实际根目录以 `app_setting` 的 `attachments.rootDir` 为准；测试里先 `SaveAttachmentSettings` 指到临时目录，否则会写到真实 `%APPDATA%`。
- 附件上传走 Blazor `<InputFile>`（`AttachmentPanel`），`IPlatformFiles` 只负责打开 / 资源管理器定位；新建任务没有 id，先暂存到 `%TEMP%\sdemo-planner\uploads`，`CreateTodos` 拿到 id 后再 `AddAttachment`，别在新建前写 attachment 行。
- 任务说明 / 完成说明 / 进展备注 / 项目说明一律用 `MarkdownView` / `MarkdownRenderer` 渲染；新增正文展示别直接 `@text`，否则 Markdown 会变纯文本。
- Razor 组件参数传表达式时必须写 `@`：`Text="@todo.Notes"`、`OwnerType="@AttachmentOwnerTypes.Todo"`。写成 `Text="todo.Notes"` 会变成字面量字符串（`MarkdownView` 会显示 `todo.Notes`），`OwnerType="AttachmentOwnerTypes.Todo"` 会让附件服务收到 `"AttachmentOwnerTypes.Todo"` 并报「附件只能挂在任务、项目、迭代或任务进展上」。`Icon Name="upload"` 这类纯文本参数是故意的字面量，不要加 `@`。
- 附件迁移只在 `attachments.previousRootDir` 与当前目录不同时生效；全部成功才清空 previous（`NeedsMigration=false`），有失败要保留以便重试。
- `dotnet ef migrations add` 用 Storage 作 startup project（EF Design 包在 Storage），并加 `--configuration Release`；用 Host 作 startup 且 Debug 输出被运行中的事序锁住时会报 MSB3027/MSB3021。
- 附件单文件上限 100 MB 在 `AddAttachment` 入口和 UI 提示两处体现，改上限只改 `PlannerConstants.MaxAttachmentBytes`。
- 进展（v0.8）不走 `todo.revision`：列表/详情里的 `ProgressCount/ProgressPercent/LatestProgressTitle` 是 `MapTodos` 现算的，改进展不会让任务行编辑弹窗报 `CONFLICT`；要改任务本身仍按任务 `revision`。
- 进展删软删后 7 天由 `PurgeExpiredProgress` 物理清理，进展附件随后被 `PurgeExpired` 的孤儿扫描删文件；删除任务时 `ApplyTodoWrites` 的 purge 分支级联清进展行，不要另写一套。
- 新增附件 owner（如进展）必须同步三处：`AttachmentOwnerTypes.IsSupported`、`EnsureAttachmentOwner`、`AttachmentOwnerExists`，否则附件要么挂不上、要么删任务后文件永远不回收。
- v0.11 起 ADO 不再写本地 `project` / `todo`：新数据只进 `ado_project` / `ado_iteration` / `ado_work_item` / `ado_state` / `ado_sync_event`；本地页面不要重新出现 ADO 绑定、上传、关联、同步按钮。
- 旧镜像清理只在启动时做一次：`SoftDeleteLegacyAdoMirror` 会软删旧 ADO 项目及其下所有任务/迭代（含手写子任务），并清 `ado.bind.`；不要在日常路径反复调用。
- ADO 状态直接使用云端 `System.State`，不要过 `AdoMapper` 的六状态映射；写入以云端为准，PATCH 前先 GET 最新 rev 并带 `test /rev`。
- ADO 一致性：不要重新加离线状态队列或本地乐观状态；写入成功后才更新缓存，失败不改缓存并保留错误；刷新/写回网络失败把项目标记为「断开连接」，云端 400/409 不标记断开。`ApplyAdoSnapshot` 会清理云端已不存在的旧工作项并替换 `ado_iteration`。
- ADO 反向写入：`ChangeStateAsync` 只 PATCH `System.State`；`UpdateWorkItemAsync` 只 PATCH 相对缓存变化的字段（标题/Description/Priority 用 replace，指派/迭代/标签用 add，清空用 remove）；`UploadAttachmentAsync` 先 POST `_apis/wit/attachments?fileName=...` 再 PATCH `/relations/-` 添加 `AttachedFile`，详情 GET 用 `$expand=relations` 解析附件。附件不落本地表，单文件上限 `PlannerConstants.MaxAttachmentBytes`。
- `AdoClient.UpdateWorkItemAsync` / `UpdateWorkItemStatusAsync` 是 v0.6–v0.10 本地 `todo` 旧写接口，UI 不再使用；ADO 独立目录走 `UpdateWorkItemFieldsAsync` / `UpdateWorkItemStateAsync` / `UploadAttachmentAsync`。
- `AdoAutoSyncLoop` 会刷新全部 ADO 项目且启动首轮 `force:true`，`autoFetch.enabled` / `auto_fetch` 仅是历史字段不再生效；刷新间隔默认 5 分钟（1–120），超时默认 8 秒（3–60）。
- `ado_project.ado_project` 有唯一索引；移除后重加同一云端项目会复活原行（`FindAdoProjectByName(includeDeleted:true)`），不要直接 `InsertAdoProject`，否则唯一键冲突。

## 不要读

`obj/`、`bin/`、`TestResults/`；`docs/requirements.md` 只通读一次。
