# .NET 11 特性接入与验证

日期：2026-11-24。分支 `main`，基线 `60964d54b2bad8292f69b5a4bd15c9325b2c4a22` 加未提交改动，任务快照 `dotnet11-feature-adoption`。快照登记了 316 个既有变化文件（含展开后的未跟踪目录）；本文只记录本次特性接入，不将既有升级改动或历史原生报告视为本次验证。

## 接入范围

| 特性 | 实际接入与约束 |
|---|---|
| MemoryCache 内置指标 | FusionCache 专属有界 L1 使用宿主 `IMeterFactory`，启用命中、未命中、条目数和估算大小指标。大小继续表示条目权重；零权重失效元数据、容量和淘汰语义保持原有约束。 |
| ASP.NET Core 原生跟踪 | 服务端跟踪订阅 `Microsoft.AspNetCore` ActivitySource；ASP.NET Core 指标与 HttpClient 跟踪保留。真实 Kestrel 验证父子关系、HTTP 语义属性、单个服务端 Span 和查询令牌不泄漏。 |
| `Process.Signal` | 原生 API、Worker 和独立宿主夹具直接向持有的进程发送 SIGTERM，保留退出期限、失败回退和日志排空。 |
| OpenAPI 3.2 SSE | AI 聊天为 `delta`、`done`、`error` 声明显式 `itemSchema`。生成器产出可判别事件联合与运行时守卫，Vue 消费守卫结果；流式响应不生成为普通 JSON 请求。 |
| SignalR 认证续期 | Hub 启用 `/refresh` 并保持到期关闭。用户、租户、sid、演员作用域和安全戳必须一致，再查权威会话；版本化租约拒绝旧查询覆盖和失效连接复活。SDK 11 的到期前续签复用会话控制器、跨标签协调及注销/切租户代次保护。 |
| Runtime Async | 只为 Dapper 执行程序集增加编译试验开关和实际执行锁微基准；`FullNetDapperRuntimeAsync` 默认 `false`，未全局启用。 |

未引入 EF Core、Blazor、Zstd 或语言特性的大范围改写；未改变 SQL、租户隔离、事务和 Outbox 契约。

## 聚焦验证

Windows 11、Intel Core i9-14900K、约 63.7 GiB RAM，SDK 11.0.100、运行时 11.0.0；Node 24.20.0。所有构建与重型运行使用项目资源协调入口。只执行直接受影响场景，没有执行全量测试。

| 验证 | 结果与证据 |
|---|---|
| Release Unit / Integration 构建 | 均零警告、零错误；独立输出位于系统临时目录。 |
| 默认编译的受影响 Unit | 68 通过，零失败、零跳过，精确覆盖本轮发现 UID；[TRX](evidence/2026-11-24-dotnet11-features/unit-default.trx)、[核对结果](evidence/2026-11-24-dotnet11-features/unit-default-verified.json)。 |
| Runtime Async 开启的执行边界 | 56 通过，覆盖取消、事务结果和 Activity/AsyncLocal 跨挂起传播；测试依赖 DLL 与基准候选摘要一致；[TRX](evidence/2026-11-24-dotnet11-features/unit-runtime-async.trx)、[核对结果](evidence/2026-11-24-dotnet11-features/unit-runtime-async-verified.json)。 |
| SignalR 真实协议 | Kestrel/WebSocket 1 项通过；续期保持连接/分组，其他会话和已撤销身份被拒绝，撤销后原连接关闭；[TRX](evidence/2026-11-24-dotnet11-features/signalr-refresh.trx)。身份权威使用测试替身，该结果不冒充数据库或原生宿主证明。 |
| 双库 OpenAPI | SQL Server / MySQL 各 1 项通过，实际 Host 导出的规范化文档完全相同；[SQL Server](evidence/2026-11-24-dotnet11-features/openapi-SqlServer.trx)、[MySQL](evidence/2026-11-24-dotnet11-features/openapi-MySql.trx)。据此刷新快照和客户端，生成检查零漂移。 |
| 共享客户端 | 48 项测试通过，TypeScript 类型检查通过；包含续签期间注销、切租户和销毁后的代次保护。 |
| Vue 相关客户端 | 60 项测试通过，类型检查及生产构建通过。 |
| OpenAPI 生成器 | 42 项 Node 测试通过；包括显式 SSE 联合与守卫生成。 |

聚焦 .NET 执行由本机 `$env:TEMP/fullnet-dotnet11-feature-adoption/verify.mjs` 完成，分别选择本次缓存、Hosting、Realtime 和 Dapper 执行边界的类；执行前发现 UID，执行后校验完整 TRX，不能将最低发现数或跳过当作通过。双库快照由同目录 `snapshot.mjs` 导出并比较。客户端执行选择 `notifications-signalr-refresh`、`notifications-realtime`、`server-sent-events-generated`、`identity-session`，以及 Vue 的 `ai-chat`、`notifications/realtime`、`auth/session`、`AiPromptPanel`。

分片发现检查仅核对集合与计数，不执行整套 Integration。新旧程序集比较证明本次新增 1 项 SignalR 协议用例；配置中的既有计数也存在漂移，统一按实际发现校准，不能把校准数字当作已通过的测试数。

最终分片集合检查通过：API SQL Server 228、API MySQL 228、迁移 632、基础设施 1,015、Messaging-heavy 128，合计 2,231 项，无遗漏、无重复；迁移两组互斥覆盖 250 / 382 项。这些数字是发现检查结果。

## Runtime Async 采用结论

比较同一份 `DapperDatabaseSessionLock.ReadLockResultAsync`，使用最小 DbCommand 替身分别模拟同步完成和真实 `Task.Yield` 挂起，不访问数据库。BenchmarkDotNet 0.15.8、Release、InProcessEmitToolchain、ShortRun，3 次预热、3 次测量、1 次启动，`DOTNET_PROCESSOR_COUNT=2`；桌面机器并非独占环境，也未设置物理 CPU 亲和。

原始报告：[关闭](evidence/2026-11-24-dotnet11-features/runtime-async-false.json)、[开启](evidence/2026-11-24-dotnet11-features/runtime-async-true.json)；对应输入摘要：[关闭](evidence/2026-11-24-dotnet11-features/runtime-async-false-input.json)、[开启](evidence/2026-11-24-dotnet11-features/runtime-async-true-input.json)。两轮实际加载的执行程序集摘要不同，源码和基准摘要相同，避免把同一编译结果误标为 A/B。

| 读路径 | 关闭：均值 / 每次分配 | 开启：均值 / 每次分配 |
|---|---|---|
| 同步完成 | 11.521 ns / 72 B | 6.978 ns / 72 B |
| 真实挂起 | 533.554 ns / 约 247 B | 667.320 ns / 约 381 B |

原始结果：[关闭](evidence/2026-11-24-dotnet11-features/runtime-async-false.json)、[开启](evidence/2026-11-24-dotnet11-features/runtime-async-true.json)；[关闭输入摘要](evidence/2026-11-24-dotnet11-features/runtime-async-false-input.json)、[开启输入摘要](evidence/2026-11-24-dotnet11-features/runtime-async-true-input.json)。

样本置信区间较宽，不能宣称延迟存在统计显著改善或退化。挂起路径分配增加、结果不一致，因此默认保持关闭；需要再次评估时显式传入 `-p:FullNetDapperRuntimeAsync=true`，使用相同场景比较。此微基准不证明 SQL Server/MySQL 请求吞吐、P99 或生产收益。

## 前端包体

同一 Node 24.20.0、Vite 8.1.6，以内存构建插件提供基线接入文件和 SDK 10，其他输入使用同一工作区，无整仓副本。[原始对照](evidence/2026-11-24-dotnet11-features/frontend-signalr-comparison.json)、[完整静态图测量](evidence/2026-11-24-dotnet11-features/frontend-bundle-comparison.json)。

| SignalR 延迟包 | minified | gzip | Brotli |
|---|---:|---:|---:|
| 基线接入代码 + SDK 10 | 56,272 B | 14,436 B | 12,764 B |
| 基线接入代码 + SDK 11 | 63,888 B | 16,016 B | 14,132 B |
| 本次续期接入 + SDK 11 | 64,447 B | 16,206 B | 14,292 B |

SDK 升级增量为 minified 7,616 B / gzip 1,580 B；接入代码再增加 559 B / 190 B。首屏静态图从 1,193,220 / 335,624 B 增至 1,193,496 / 335,659 B（minified / gzip）；Overview 静态图从 1,417,050 / 414,582 B 增至 1,417,326 / 414,620 B。图表和隔离表单包在三组构建中相同。

历史 SignalR 预算为 55,116 / 14,040 B，Overview 为 1,480,687 / 394,836 B；后者在本次同环境基线中已处于原 5% 上限附近。本次仅将这两个受影响目标校准为候选实测基线，仍保留 5% 相对退化门禁；首屏、图表和表单预算继续沿用。增长原因与原始数字显式保留，后续超出新基线 5% 时停止交付并定位。

首屏静态图与 Overview、图表和表单独立包继续单独验证，不能通过移出首屏隐藏总体积增长。构建结果不等于浏览器资源瀑布或首屏延迟改善，本文不作该结论。

`pnpm test:bundle-budgets` 的全部 6 个目标通过；客户端生成检查零漂移。

## 当前代码的 Linux Native AOT

本次使用全新的发布输出 `$env:TEMP/fullnet-dotnet11-features-native`，没有将特性接入前冻结的 IL 或旧 ELF 改标为当前代码证明。Linux SDK 镜像摘要 `sha256:ef3c9b76375b44dbeb000bca04c04d212994d44796c49bf2388dc4c09cd97c12`，SDK 11.0.100、运行时 11.0.0、Ubuntu 26.04.1、clang 21.1.8、glibc 2.43，目标 `linux-x64`。

```powershell
node scripts/testing/run-messaging-native-publish.mjs --host worker --output "$env:TEMP/fullnet-dotnet11-features-native"
node scripts/testing/run-messaging-native-publish.mjs --host api --output "$env:TEMP/fullnet-dotnet11-features-native"
```

| 原生程序 | 大小 | SHA-256 |
|---|---:|---|
| API | 185,196,192 B | `0b64918d11de877bfc0c4951b4088b2d29c2ea867b38dcf37e6be38ad400c7ac` |
| Worker | 112,041,192 B | `933b502b4167b356914152a1e180fecf26f79bb0b1d36165489f04522859fcb4` |

两者完整源码、托管产物、原生输入和工具摘要均保持不变，各 7 条第三方汇总告警通过现有精确门禁，没有新增告警放行或 suppression。[API 发布身份](evidence/2026-11-24-dotnet11-features/native-api-publish.json)、[Worker 发布身份](evidence/2026-11-24-dotnet11-features/native-worker-publish.json)；[API 输入](evidence/2026-11-24-dotnet11-features/native-api-inputs.json.gz)、[Worker 输入](evidence/2026-11-24-dotnet11-features/native-worker-inputs.json.gz)保存源文件、托管文件及实际发布输入摘要。

真实 Linux 原生运行 **6 项通过，零失败、零跳过**，耗时约 5 分 58 秒：

- SQL Server / MySQL 关键 HTTP 流程：实际原生 API 的 OpenAPI、登录、权限、租户和 CRUD 等既有关键断言。
- SQL Server / MySQL SignalR JSON + Redis Backplane：使用有效 JWT 显式调用 `/refresh`，确认 ConnectionId 不变，续期后继续接收原分组消息。没有以等待令牌过期或真实浏览器长时运行替代该范围。
- SQL Server / MySQL Worker 持续运行：Jobs/Agent 心跳、文档版本保留清理和通过 `Process.Signal` 发送 SIGTERM 后正常退出。

控制器是 Windows 构建的可移植 `net11.0` 测试程序集，在固定 Linux SDK 镜像内运行；PDB 的原生 SignalR 测试源文件 SHA-256 与本次源码一致。Linux 内先发现精确 6 个 UID，再执行并严格校验 TRX；运行前后完整控制器和发布闭包摘要一致。主容器硬限额 3 GiB / 2 CPU，SQL Server 3 GiB、MySQL 1.5 GiB、Redis/Ryuk 各 256 MiB，外层申请 8 GiB 并保留系统余量；SQL Server 同时设置内部 2 GiB 预算。资源按独立会话创建，结束后容器、网络和卷均已清理。

证据：[TRX](evidence/2026-11-24-dotnet11-features/native-focused.trx)、[严格核对与闭包摘要](evidence/2026-11-24-dotnet11-features/native-runtime-verified.json)、[命令](evidence/2026-11-24-dotnet11-features/native-runtime-command.json)、[清理记录](evidence/2026-11-24-dotnet11-features/native-runtime-resources.jsonl)。平台协议依据为微软 [SignalR authentication refresh](https://learn.microsoft.com/aspnet/core/signalr/authn-and-authz?view=aspnetcore-11.0#authentication-refresh)。

## 2026-11-26 上线验证补充

| 范围 | 结果与证据 |
|---|---|
| 真实浏览器自动续期专项 | 新增 `@fullnet/admin-real-stack-e2e` 的 `test:auth-refresh` 聚焦入口，固定 `Identity__AccessTokenMinutes=2`，只启用 `notifications-auth-refresh.spec.mjs`。用例覆盖真实 Vue 客户端、多标签 SignalR 连接、令牌到期前续签、续签后站内信推送、切租户重连和注销跨标签清理。`pnpm --dir tests/e2e/admin-real-stack test:auth-refresh -- --list` 发现 1 项目标用例。实际执行 `pnpm --dir tests/e2e/admin-real-stack test:auth-refresh` 在启动 Testcontainers 前失败：本机 Docker Linux Engine 管道不存在，`docker version` 同样报告无法连接 `dockerDesktopLinuxEngine`，因此本轮不能把浏览器专项标记为通过。 |
| L1 缓存指标监控面板 | `deploy/observability/grafana-dashboard.json` 修正缓存失效直方图为实际 Collector 出口 `fullnet_cache_invalidation_duration_milliseconds_bucket`，并新增 L1 命中率、请求/淘汰、条目数与容量权重面板；面板使用 `.NET MemoryCache` 的 `dotnet_cache_requests_total`、`dotnet_cache_entries`、`dotnet_cache_estimated_size` 以及 Full.NET 的 `fullnet_cache_runtime_events_total{layer="l1",operation="eviction"}`。`node --test tests/deployment/observability-contract.test.mjs` 11 项通过，验证 OTel Collector remote write 链路配置、Prometheus 告警指标族以及 Grafana 面板表达式。 |

## 临时产物与交付限制

仓库内保留约 0.8 MiB 的报告、TRX 和压缩输入摘要。测试会话的容器、网络和卷清理已验证；本地可重新生成的构建输出、原生产物和包体对照目录的删除请求在进程创建前被自动审批拒绝，返回 `blocked by policy`，未提供更细原因，因此没有执行删除，也没有换用其他方式重试。

尚保留的临时输出主要位于 `$env:TEMP/fullnet-dotnet11-feature-adoption`、`fullnet-dotnet11-features-linux-controller`、`fullnet-dotnet11-features-native`，以及已被本轮取代的 `fullnet-dotnet11-native` 和 `fullnet-dotnet11-linux-controller/build`。这些目录没有作为正式发布导出；需要保留验证证据后再清理可重建内容。既有的 `fullnet-dotnet11-analysis` 清理拒绝也未绕过。

最终结论只覆盖本文实际运行的场景，未验证的 Provider、完整宿主矩阵和 1 万同时在途容量保持原状态；容量仍为 `Capacity-not-verified`。
