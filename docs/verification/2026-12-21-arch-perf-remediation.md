# 架构与性能整改本机记录（2026-12-21）

## 范围与基线

- 代码基线：`main` / `e550de67212e050adc3fda762e80aef8436e7c18` 加当前工作区实现。
- 任务快照：`arch-perf-complete-20261221`；续测快照 `arch-perf-continue-batch4-20261221`、`arch-perf-continue-batch4-20261222`。
- 机器：Windows 10.0.19045，Intel Core i7-12700H（20 逻辑处理器），物理内存 63.75 GiB。JWT 测量时可用物理内存约 7.2–7.5 GiB。协作代表性数据量测量开始前约 6.1 GiB，结束后约 4.2 GiB。SQL Server 协作语句计时复测开始前约 6.7 GiB，结束后约 4.2 GiB。
- 数据库：复用本地容器 `fullnet-it-mssql` 与 `fullnet-it-mysql`（`127.0.0.1:58814`）。JWT 测量时 SQL Server 映射为 `127.0.0.1:58746`，协作续测时映射为 `127.0.0.1:60203`。未使用宿主 1433 上的既有业务库。
- 本记录只保存当前工作区实测事实。没有与 HEAD 同环境对照，因此不宣称延迟、吞吐或容量改善。
- 正式 CDC 切流保持关闭。2026-12-22 已跑 SQL Server 闭环 2K 入口，未通过；5K/10K/Soak 未跑，继续 `Capacity-not-verified`。

## 当前代码 JWT 热路径

使用 Release `Host.Migrator` / `Host.Api`，Development 种子管理员登录后测量 `GET /api/v1/me`。预热 20 次，采样 200 次。随后把该用户未撤销刷新会话写入 `RevokedAtUtc`，同一令牌再次读取 `/api/v1/me`。

| Provider | P50 | P95 | P99 | min | max | 撤销后状态 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| SQL Server | 5.99 ms | 7.44 ms | 9.50 ms | 4.46 ms | 11.23 ms | 401 |
| MySQL | 8.18 ms | 10.18 ms | 13.04 ms | 6.33 ms | 14.50 ms | 401 |

会话容量契约此前已按真实普通 JWT 语句 `identity.find_access_session_validation_by_id` 复验，双库 2/2 通过，覆盖过载 503、恢复和撤销。该契约测试不替代上表延迟样本，也不构成容量认证。

原始测量输出：`%TEMP%/fullnet-arch-perf-sql-YrfJSu/evidence.json`。测量库已删除。

## 代表性数据量与执行计划

种子后插入：站内信 20,000 行、报表定义 5,000 行、刷新会话 5,000 行。SQL Server 与 MySQL 计数一致。

站内信 contains 查询带 31 天时间窗，页大小 20，深页 OFFSET 9900 / 100：

- SQL Server 首页：`IX_fn_notifications_inbox_message_RecipientCreatedAtUtc` Index Seek，再 Clustered Index Seek。
- SQL Server COUNT：Clustered Index Scan。
- SQL Server 深页：Clustered Index Scan + Sort。
- MySQL COUNT/首页/深页：走 `UX_fn_notifications_inbox_Intent_Recipient`，估计 10,000 行，并 filesort。

在线会话 5,000 行 contains：

- SQL Server COUNT/首页：`fn_identity_refresh_session` Clustered Index Scan。
- MySQL COUNT：用户唯一索引 + `IX_fn_identity_refresh_session_User`。
- MySQL 首页：会话表 ALL + filesort。

报表定义 5,000 行 Name contains：

- SQL Server / MySQL 均扫描 `IX_fn_reporting_definition_GroupId_Name`，列表 filesort。深页 OFFSET 4900 仍扫描该索引。

会话校验语句按主键定位会话再连接用户。

协作候选 SQL 续测使用隔离库，Development 种子后插入 1 条 Host 目标 active grant、5,000 条匹配 admission/origin/instance，以及 500 条 cancelled 噪声。SQL Server 与 MySQL 计数一致。真实 `CandidatesSqlServer` / `CandidatesMySql` 在 `QueryKind=instance`、无额外过滤时均返回 `TOP/LIMIT 4097` 行，对应 `MaximumCalls + 1`。该规模超过 `PrepareAsync` 的 4,096 上限，现有语义会失败关闭为 `workflow.collaboration_query.too_broad`。

- SQL Server：grant、admission、origin、instance 均为 Clustered Index Scan，Hash Match 连接后 Sort + Top。
- MySQL：grant 走 `ix_fn_workflow_collaboration_grant_target`，admission 估计 5,417 行并按次重计划索引范围扫描，origin 走 `ix_fn_workflow_collaboration_origin_call`，instance 走主键；随后 temporary + filesort。`EXPLAIN ANALYZE` 实际约 92.8–93.8 ms，返回 4,097 行。该墙钟只描述本机当次语句，不构成容量或性能改善结论。

原始协作测量输出：`%TEMP%/fullnet-collab-volume-2EHppf/evidence.json`。测量库已删除。

随后在同等 5,000 匹配行隔离库上复测真实 `CandidatesSqlServer`，把 4,097 行写入临时表，避免结果集淹没统计。预热 1 次后采样 3 次：CPU 64 / 79 / 72 ms，elapsed 63 / 76 / 69 ms。`STATISTICS IO`：admission Scan count 1、logical reads 373；origin Scan count 1、logical reads 45；instance Scan count 1、logical reads 159；grant Scan count 1、logical reads 2。这些数字只描述本机当次语句。原始输出：`%TEMP%/fullnet-collab-sqlstats-W55XHf/evidence.json`。测量库已删除。

## 分页与协作授权决定

后台列表继续使用 OFFSET，页大小上限 100。首页在 20,000 行站内信上可走收件人时间索引；深 OFFSET 和 contains COUNT 仍有扫描/排序成本。游标分页会改公共列表契约、OpenAPI 和 Vue 页面，本批不实施。

`WorkflowCollaborationListAuthorization.PrepareAsync` 保持现有有界候选读取。5,000 条匹配协作调用会触发既有 4,096 上限并失败关闭，权限与租户语义不变。SQL Server 在该规模上扫描协作相关聚集索引，MySQL 走 grant 目标索引后仍需排序截断；本批不改授权 SQL、索引或 `MaximumCalls`。

## 架构聚焦复验

首次 Release 重建 `Full.NET.ArchitectureTests`：0 警告 / 0 错误。聚焦过滤当时发现 33 项，31 通过、2 失败、0 跳过：

- `Workflow_collaboration_control_global_sql_is_exactly_cataloged`：断言 21，源码与 HEAD 均为 22 条 Global 语句。
- `Production_global_sql_statements_are_exactly_cataloged`：31 条目录漂移，涉及 AI、Cryptography、Document、ImportExport、Messaging fence、Notifications lifecycle、Identity 既有语句和 `tenancy.find_activity_by_id`。这些语句在 HEAD 已存在或属于本任务未改模块。

随后把协作控制计数改为 22，补齐 Global SQL 精确目录，并把 AI/Document 中运行时构造的 `SqlStatement` 改回静态字段声明。再次 Release 重建：0 警告 / 0 错误。同一聚焦过滤现发现 31 项，31 通过、0 失败、0 跳过，持续 1 分 43 秒。

本任务新增的 `tenancy.list_active_tenants_for_identity_seed` 已登记。Contracts 布局、Identity hub、Worker `ValidateOnBuild` 和表所有权聚焦项通过。

可用物理内存恢复到约 12.21 GiB 后，官方 `pnpm test:dotnet:architecture` 在 `main@e550de67` 加当时工作区上执行。Release 构建 0 警告 / 0 错误。发现 337 项，321 通过、16 失败、0 跳过，持续 5 分 23 秒，退出码 2。其中两项由本任务把 Workflow 实例/待办列表改为 QueryMultiple 引起：`ManagementReadProjection_HasStaticMaterializer` 仍要求源码包含 `QueryAsync<WorkflowInstanceListRecord>` / `QueryAsync<WorkflowTodoListRecord>`，当前真实可达路径是 `reader.ReadAsync<...>`。HEAD 对应查询仍使用 `QueryAsync`。

随后把门禁改为接受 `QueryAsync<T>` 或 QueryMultiple 的 `ReadAsync<T>`，仍要求 Contributor 静态注册。Release 重建 0 警告 / 0 错误。聚焦过滤 `FullyQualifiedName~ManagementReadProjection_HasStaticMaterializer` 发现 14 项，14 通过、0 失败、0 跳过。再以 `--reuse-build` 复跑官方套件：发现 337 项，323 通过、14 失败、0 跳过，持续 2 分 54 秒，测试退出码 2。两项 Workflow 物化门禁已关闭。

剩余 14 项失败对应的测试文件与被检生产源相对 HEAD 未因本任务改写，或本任务只新增了已符合三段式的 contains 时间窗错误码。续核对照了 `git show HEAD` 与当前工作区：下列失败输入在 HEAD 已存在。工作树禁用且工作区已脏，因此没有在干净 HEAD 树上复跑官方套件。本批不把这些 HEAD 存量失败扩成 AI/Kafka/Migrator/粗粒度权限清单修复，也不把失败改记为通过：

- `Ai_business_module_has_no_credential_decryption_or_provider_http_paths`：HEAD 的 `AiKnowledgeEvaluationCandidateToken.cs` 已含 `.Unprotect(`，且不在 MCP 解密白名单。
- `Official_migrator_does_not_own_sample_schema`：期望 2 个 `001_EnterpriseRequest.sql` 嵌入资源；HEAD 与当前树都已有 SQL Server/MySQL/PostgreSQL/Oracle 四份脚本。
- `Tenancy_ExportsOnlyContractsAndModuleEntryPoint_FromSingleModuleAssembly`：HEAD 的 Tenancy 主项目已导出冻结清单未列的 `CreatePaidTenantSubscriptionResponse` 等公开契约。
- `Kafka_provider_has_only_approved_dependencies_and_consumers`：HEAD 的 `Full.NET.Messaging.Kafka.csproj` 已缺少冻结清单中的 `Microsoft.Extensions.Hosting.Abstractions`、`Microsoft.Extensions.Logging.Abstractions`、`Microsoft.Extensions.Options`。
- `ProductionTypes_DoNotExposeServiceLocatorMembers`：HEAD 的 `AiStaticToolOnlyClient.GetService` 已声明该成员。
- `Production_sources_do_not_block_tasks_or_sleep_or_offload_to_thread_pool`：无法解析 HEAD 已有的 `AiKnowledgeEvaluationService.cs` `Run(...)` 候选。
- `Api_v1_coarse_action_bindings_match_frozen_inventory_allowlist` / `Api_v1_coarse_write_bindings_match_frozen_inventory_allowlist`：未登记绑定来自 HEAD 已有的 AI FAQ/目录、支付订阅履约和报表租户授权 Endpoint。本任务只给支付订单列表增加了 `fromUtc`/`toUtc` 查询参数。
- `CSharp_symbols_follow_project_conventions`：52 个缺 Async 后缀的 AI 方法所在源文件相对 HEAD 未改。
- `Message_types_and_statement_ids_follow_stable_contract_patterns`：HEAD 的 `WorkflowCollaborationControlHandler.EventType` 在未初始化 `kind` 时已抛出 `workflow.collaboration.control_invalid`。
- `NotificationsModule_RegistersAllNativeAotRowMaterializers`：HEAD 的 `CountQuotaOutstandingByScope` 已是 `CAST(COUNT(*) AS SIGNED)`。
- `Tenant_context_write_capability_is_limited_to_reviewed_infrastructure_boundaries`：allowlist 测试文件未改；本任务新增文件未引入 `ICurrentTenantContextWriter`。
- `Workflow_module_references_only_approved_building_blocks_and_identity_contracts`：HEAD 的 Workflow 项目已引用 `Full.NET.Messaging.Abstractions` 并声明 `NodaTime`。
- `Error_codes_follow_stable_contract_pattern`：20 个既有两段式错误码在 HEAD 已存在，不含本任务新增的 `identity.online_session.contains_time_range_*` 与 `notifications.inbox.contains_time_range_*`。

## PostgreSQL / Oracle 计划

本批未改协作候选 SQL、索引或 Provider 分支。Batch 2 完成条件是 SQL Server 与 MySQL 执行计划和代表性数据量。PostgreSQL 本机 5432 未监听；Oracle 1521 是用户实例，未连接、未停止。非 SQL Server 路径复用 `CandidatesMySql` 的既有分支本轮未改，也未在 PostgreSQL/Oracle 上取计划。

## Batch 4 门禁复核

Host.Api 与 Host.Worker 的 `Messaging:DeliveryCutover:Enabled` 仍为 `false`。容量入口仍要求 2K → 5K → 10K → Soak，且 SQL Server 与 MySQL 分别认证闭环/开环和真实在途。Architecture 剩余 14 项经 HEAD 源码对照后仍为存量失败，官方套件未全绿，因此不启动 Batch 4。续核时可用物理内存约 10.29 GiB。复用容器 `fullnet-it-mssql`、`fullnet-it-mysql` 仍在运行；遗留 CDC 容器 `codex-ops-cdc-9df8febea916` 仍在运行且未停止。未启动 2K 负载。CDC 正式切流保持关闭，容量继续 `Capacity-not-verified`。

2026-12-22 09:03 后续核：可用物理内存约 30.08 GiB，提交内存约 34.16 GiB。Docker Desktop 当时未提供 Engine API；启动后 Engine 29.6.2 可用。`fullnet-it-mssql`、`fullnet-it-mysql`、`codex-ops-cdc-9df8febea916`、`codex-bet-cdc-e23fd69c2b27` 均为 Exited，重启策略 `no`，未重新拉起。当前无运行中容器。宿主 1433、1521、6379 仍监听，未使用这些用户实例做容量负载。5432、9090、5000、5080 未监听。本机 PATH 未找到 Prometheus。官方 Architecture 仍为上次 337 发现、323 通过、14 失败；本轮未改代码，也未复跑该套件。2K 需要隔离 API、双库、闭环/开环和真实在途证据，当前仍缺 Architecture 全绿、隔离栈和 Prometheus 在途采集，因此未启动 2K。CDC 正式切流保持关闭，容量继续 `Capacity-not-verified`。

## 2026-12-22 SQL Server 闭环 2K 入口

剩余 14 项 Architecture 失败仍按 HEAD 存量保留，不扩修。内存恢复且遗留 CDC 容器已退出后，本轮继续冻结任务的容量入口，不打开 CDC 切流。

Release `Host.Api` / `Host.Migrator` 重建 0 警告 / 0 错误。复用容器映射为 SQL Server `127.0.0.1:64531`、MySQL `127.0.0.1:64536`。单实例 Windows JIT API 监听 `127.0.0.1:18080`，测量库在独立 SQL Server 容器中创建，结束后删除。Collector 与 Prometheus 使用本机已有固定镜像。未使用宿主 1433、1521、6379。

隔离 API 将每主体每分钟限额调到 `1000000`，访问令牌有效期调到 60 分钟，避免默认 1200 次/分钟和 10 分钟令牌先于 10 分钟稳态窗口耗尽。生产默认限额未改。发生器为同机 k6 v2.2.0，闭环 2000 VU，`FULLNET_READ_REQUIRE_TARGET=1`，稳态 10 分钟，单管理员令牌。VU 数不当作真实在途。

`node eng/load/run-read-capacity.mjs` 结果为 `LoadBudgetFailed`，k6 退出码 99。请求 2,304,884 次，约 3,839.8 次/秒。`http_req_failed` 与 `fullnet_http_error_rate` 均为 0.5529，未达到 `rate<0.01`。`http_req_duration` 的 P50/P95/P99 为 0 / 491.8 / 670.2 ms，延迟阈值通过；P50 为 0 是因为大量失败请求没有形成有效耗时。k6 警告 1,274,317 条，其中 1,272,777 条为连接被拒绝，时间覆盖整个稳态窗口 `2026-12-22T09:16:23+08:00` 至 `09:26:23+08:00`。因发生器门槛失败，联合入口没有查询稳态窗口的 Prometheus 在途样本。负载前 Prometheus 即时查询已看到该 API 实例的 `http_server_active_requests` GET/POST 序列，当时值为 0。

本轮是同机单副本入口尝试，不是容量认证。入口失败后未跑 MySQL、开环、5K、10K 或 Soak。CDC 正式切流保持关闭，容量继续 `Capacity-not-verified`。紧凑证据见 [`sqlserver-closed-loop-read-heavy.json`](evidence/2026-12-22-arch-perf-2k/sqlserver-closed-loop-read-heavy.json)。原始输出在 `%TEMP%/fullnet-2k-sql-closed-IHBS1P/evidence.json`。测量库、API 进程和本轮观测容器已回收。复用库容器仍在运行。

## 未验证项

- 与 HEAD 同环境的 JWT P50/P95/P99 对照。
- 官方 Architecture 全套件尚未全绿：修复后 337 发现、323 通过、14 失败。干净 HEAD 树未复跑官方套件。
- PostgreSQL / Oracle 执行计划。
- CDC 正式切流。
- 2K 入口未通过：SQL Server 闭环已跑且失败；MySQL、开环、真实在途、5K、10K、Soak 未跑。
- 全量 Unit / Integration / 浏览器 E2E。
