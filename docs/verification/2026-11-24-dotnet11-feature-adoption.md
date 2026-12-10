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

## 2026-12-02 续期与指标链路复验

本轮在 `main` 的 `f215aa5da03bf7e0ccab7ab9696dfbbef153d1bf` 上继续，任务快照 `dotnet11-runtime-followthrough`。启动 Docker Desktop 后，本机 SDK 11.0.100 和真实 Edge 可用。

### L1 缓存指标

用 Helm 4.3.1 渲染当前观测 Chart，启动其固定镜像 Collector 0.163.1 与 Prometheus 3.15.0。测试进程调用正式 `AddFullNetCaching` 和 `AddFullNetServiceDefaults`，通过 OTLP HTTP 导出命中、未命中和真实到期淘汰。Collector 保留正式指标处理器、命名策略和 Remote Write WAL，目的地改为本轮专属 Prometheus。测试停用外部抓取及通知。

Prometheus 返回全部五条 L1 面板查询。总请求速率约 0.036 次/秒，实际命中率 44.44%，淘汰速率大于零，当前条目数 3、权重 3。命中率按请求速率计算，零请求时无样本。实际容量指标名为 `dotnet_cache_estimated_size_ratio`，面板按权重数量展示。部署契约 11 项通过，本轮两个指标容器均已清理。[Prometheus 查询结果](evidence/2026-11-24-dotnet11-features/cache-otlp-live-2026-12-02.json)

### SignalR 续期身份

密码登录真实栈的两个标签出现 Cookie 刷新非 200 和后续 Hub 401。源码确认该模式轮换时颁发新的 `sid`，应重新协商连接。OIDC 资源令牌使用应用会话和中心会话声明，标准 `sid` 归 ID Token。Hub 现在对 OIDC 续期绑定签发方、客户端、应用会话、中心会话，同时保留用户、租户、演员作用域、安全戳和权威会话校验。10 项续期单测通过，覆盖声明缺失、重复、变化和两种身份契约互换。[TRX](evidence/2026-11-24-dotnet11-features/oidc-refresh-unit-2026-12-02.trx)

BFF 的 SDK 在服务端 30 秒轮换窗口内发起续期，提前约 20 秒发请求。打开新标签时会恢复 BFF 会话，原有完成广播会将其他标签置为初始化并关闭连接。现已停发 BFF 完成广播，继续跨标签传播注销。共享客户端聚焦用例 44 项通过，TypeScript 构建通过。真实浏览器检查要求两个标签在原有 WebSocket 上跨过旧令牌到期点并接收探针，随后切租户新建连接，并由一个标签注销全部连接。

Windows Edge 在 1440 × 1000 和 390 × 844 两个视口通过该用例。两项均运行真实 Vue、HTTPS Vite 代理、Kestrel、SQL Server 和 Redis。租户探针由切换后的新连接接收，两个原主机连接未接收该探针。注销由 Vue 菜单发起，两个标签全部连接关闭，另一标签回到登录界面。[浏览器结果摘要](evidence/2026-11-24-dotnet11-features/browser-bff-refresh-2026-12-02.json)

Vue 生产构建和 6 项包体预算均通过。SignalR 懒加载包为 64,510 B，gzip 16,236 B，Brotli 14,330 B。首次访问静态依赖合计 1,193,520 B，gzip 335,693 B。

Helm 4.3.1 渲染启用实时服务的 SQL Server API Chart，确认 Ingress 以 `/` 前缀接收 Hub 请求及其 `/refresh` 子路径，亲和 Cookie 路径为 `/`。集群中的实际转发与亲和行为仍需部署环境验证。

### Linux 原生 API

API 的 Release AOT 分析通过，0 警告、0 错误。使用 .NET SDK 11.0.100 重新发布 Linux x64 API，构建输入与发布闭包校验通过，并核对了 7 条已登记的第三方链接器告警。[发布校验摘要](evidence/2026-11-24-dotnet11-features/api-native-publish-2026-12-02.json)

原生产物的 BFF 专项在 SQL Server 和 MySQL 各通过 1 项，0 失败、0 跳过。两项都使用真实 HTTPS、Cookie、SignalR Long Polling 和 Redis，验证同一个连接 ID 完成续期，浏览器会话票据版本增加，原连接收到探针，并在注销后拒绝访问。运行前后核对 API 和测试程序集的 SHA-256，测试容器、网络和卷均已清理。[双库运行证据](evidence/2026-11-24-dotnet11-features/native-bff-refresh-2026-12-02.json)

跨进程补验复用同一 Linux x64 ELF，重新编译测试驱动。每个数据库分别启动两个不同 PID 的 API 进程，共享数据库、Redis、OIDC 签名配置和数据保护密钥环。订阅进程持有 BFF HTTPS 连接，发布进程在续期前后分别发出一个不同 UUID 的探针。两条都经 Redis 到达订阅端，续期前后连接 ID 相同，票据版本增加。SQL Server 与 MySQL 共 2 通过、0 失败、0 跳过，测试容器、网络和卷已清理。[双进程运行证据](evidence/2026-11-24-dotnet11-features/native-bff-cross-process-2026-12-02.json)

### 密码登录重连

`pnpm --dir tests/e2e/admin-real-stack test:auth-reconnect` 选择密码登录单标签用例。Edge 使用真实 SQL Server、Redis、API、Worker 和 Vue。浏览器访问令牌有效期设为 2 分钟，自动刷新返回 200，旧 WebSocket 关闭，新 WebSocket 收到 Worker 投递后显示未读数 1，注销后新连接关闭。夹具使用轮换得到的令牌发送站内信，同账号再次登录会触发每客户端单会话策略并撤销被测凭据。

`test:auth-refresh` 保留原密码登录双标签诊断。实测共享 Cookie 刷新返回 HTTP 403，错误码为 `identity.csrf_validation_failed`。该模式的双标签续期仍待解决。上文的 BFF 双标签结果使用独立的服务端会话协议。[浏览器结果摘要](evidence/2026-11-24-dotnet11-features/password-signalr-reconnect-2026-12-02.json)

进一步在 Edge 核对失败请求，发现第一个标签的 403 同时缺少 CSRF 头和 Cookie。共享会话控制器现于缺少或无法解码 CSRF Cookie 时在本地结束密码会话恢复。两项新增测试先复现多余请求，再通过回归。共享客户端 54 项与 Vue 30 项聚焦用例通过。真实 Edge 同轮复验 1 通过、1 失败。单标签重连通过，双标签通过刷新响应检查和业务写入，但第一个标签的未读数未更新，运行日志仍见 Hub 协商 401。密码会话轮换会替换 `sid`，两个标签各自持有的 Bearer 凭据仍受当前活跃会话约束。[补验证据](evidence/2026-11-24-dotnet11-features/legacy-csrf-refresh-guard-2026-12-02.json)

密码登录单标签用例增加权威 API 核对后再次通过。真实刷新前后 `sid` 不同，原 JWT 在自身 `exp` 到达前访问 `/api/v1/me` 已返回 401，替代 JWT 返回 200。新连接继续收到实际 Worker 投递的通知并在注销时关闭。该结果证明会话轮换会立即改变旧 Bearer 凭据的权威状态，适用于解释共享 Cookie 的旧模式双标签为何不能仅靠重连恢复。[会话轮换证据](evidence/2026-11-24-dotnet11-features/legacy-sid-authority-2026-12-02.json)

### Kubernetes 发布预检

本机 kubeconfig 没有集群上下文。Helm 4.3.1 按 SQL Server 和 MySQL 分别渲染 Migrator、Worker、API 的升级清单，全部成功，两种 API 清单均包含根路径前缀与亲和 Cookie。发布脚本使用模拟 Helm 验证正常晋级及每个角色失败时终止，4 项发布顺序、1 项 Ingress 契约和 9 项负载配置契约均通过。实际滚动升级、跨副本转发、回退及容量需要在目标环境执行。

使用独立 kubeconfig 创建本地 kind Kubernetes v1.35.0。六份升级清单的 36 个资源通过 Kubernetes API 服务端 dry-run。另在隔离的双副本 Nginx 夹具中，Helm 的第 2 次发布因就绪检查超时失败，回退到版本 1 后以版本 3 恢复两个 Ready 副本。两个临时集群的节点均已清理，默认 kubeconfig 仍没有上下文。Full.NET 目标集群的跨副本转发、应用回退和容量仍待验证。[本地集群证据](evidence/2026-11-24-dotnet11-features/kind-deployment-preflight-2026-12-02.json)

### Ingress 路由与扩容

在隔离的 Kubernetes v1.35.0 中部署 ingress-nginx v1.15.1、两个运行正式 Full.NET SignalR 模块的 .NET 11 测试 Pod 和独立 Redis。Ingress 与 Service 直接来自 Full.NET Chart，TLS 校验使用夹具证书。两边的协商、WebSocket 升级和 `/refresh` 分别为 200、101、200，同一个会话的三步均由同一 Pod 处理。`fullnet_affinity` Cookie 带根路径、`Secure` 和 `HttpOnly`。续期前后均有探针通过 Redis 从另一个 Pod 到达原连接。

从 2 个 Pod 扩到 3 个时，默认 `balanced` 模式的 24 条 WebSocket 均保持在线，其中 11 条续期请求被分配到其他 Pod，返回 404。Chart 改为在 Cookie 亲和已启用时显式渲染 `persistent`。用修改后的 Chart 在新建集群重复扩容，24 条原连接保持在线，24 次续期均由原 Pod 返回 200，新增 Pod 也接到了新请求。双库渲染与允许关闭亲和的 WebSocketsOnly 路径通过聚焦 Helm 检查。应用 Pod 使用测试身份，目标集群的网关、真实业务回退和容量另行验证。[本地实测证据](evidence/2026-11-24-dotnet11-features/kind-signalr-ingress-2026-12-02.json) [Ingress-NGINX 亲和模式](https://kubernetes.github.io/ingress-nginx/examples/affinity/cookie/)

### 原生 API 配置回退

在隔离的 kind Kubernetes v1.35.0 中，通过真实 Migrator Job 初始化 SQL Server，部署两个独立 Redis 分别承担缓存和实时推送。API 使用 Full.NET Chart 的 Development 配置与 .NET 11 Linux x64 ELF。Chart 的滚动策略为 `maxUnavailable: 0`、`maxSurge: 1`。本地夹具通过端口转发访问 Pod，关闭 Ingress、HPA 和 NetworkPolicy，使用节点本地共享卷承载 Data Protection 密钥环。基线和替换 Pod 的 ELF SHA-256 均与发布记录一致。

第 1 版两个 Pod 均就绪，并可读取同一个真实登录会话。最初更换实时 Redis 地址没有持续阻止新版本就绪，故障实验改为给第 2 版指定不存在的代码生成归档目录。第 2 版触发原生 API 启动校验异常，Helm 等待失败。两个原 Pod 的 `/health/ready` 和 `/api/v1/me` 在故障期间均返回 200。

回退到第 1 版后，Helm 第 3 版为 `deployed`。再次滚动替换两个 API Pod 后，回退前创建的 SQL Server 会话仍能被两个新 Pod 读取，原 Refresh Cookie 能正常轮换，新令牌访问 `/api/v1/me` 返回 200。该验收覆盖同一原生二进制的配置回退与会话连续性。目标集群和跨版本回退另行验证。[真实应用回退证据](evidence/2026-11-24-dotnet11-features/kind-native-api-rollback-2026-12-02.json)

### 2026-12-03 .NET 11 读负载冒烟

`read-heavy` 使用有效 Bearer 令牌读取 `GET /api/v1/me`，校验 HTTP 状态与响应内容。开环采用 k6 内置调度丢弃计数，要求丢弃数为零。缺少应用侧在途指标时，摘要报告 `null` 和 `Incomplete`。

在本地 kind Kubernetes v1.35.0 用同一已核对 SHA-256 的 .NET 11 原生 API 部署两个副本，连接真实 SQL Server。开环和闭环各访问一个副本，保留 Chart 的每副本每分钟 100 次限流。每段 6 秒，闭环 2 VU 完成 78 次有效请求，开环按每秒 5 次到达完成 30 次有效请求，均无业务错误，开环调度丢弃为零。无效令牌返回 401，对照组 31 次请求全部计为失败。回环夹具另验证 55 次调度丢弃会使 k6 退出 99。12 项定向契约测试通过，容量状态仍为 `Capacity-not-verified`。[k6 冒烟证据](evidence/2026-11-24-dotnet11-features/k6-read-heavy-smoke-2026-12-03.json)

### 2026-12-03 应用侧在途数验收入口

`eng/load/read-in-flight.mjs` 查询 Prometheus 原始区间样本，按实际 API 实例、HTTP 方法、协议和稳态时间窗校验。跨实例只合计相同记录时间戳的完整采样。单实例达到目标时也能留证。工具的退出码分别表示观测到目标、有效样本低于目标和证据不完整。

通过 ASP.NET Core .NET 11 小型宿主、实际 OpenTelemetry Collector Remote Write 和 Prometheus 验证采集链。8 个并发 GET 请求实测峰值为 8，取得 15 个有效采样，入口返回 1。另用合成指标经同一链路验证三种边界。同一时间戳的两个实例合计 2,000 时返回 0，相差 1ms 的两个实例及名单不符时均返回 2。18 项定向测试通过。该轮仅验证采集与判定，容量状态保持 `Capacity-not-verified`。[原始采样与判定证据](evidence/2026-11-24-dotnet11-features/read-in-flight-evidence-2026-12-03.json)

### 2026-12-03 读负载发生器配置校验

读负载支持为闭环设置 VU 数，为开环设置到达率、预分配 VU 和 VU 上限。Kubernetes 模板默认启用目标模式。2K 默认配置的闭环和开环分别以退出码 107 结束，均未发出 HTTP 请求。真实 k6 0.54.0 用命令行覆盖生效场景时以退出码 108 结束，即使跳过 setup 也未发出请求。

独立回环夹具的缩小场景中，闭环完成 30 次请求，开环归档在一个执行分段完成 6 次请求，开环调度丢弃为零。另用正式 2K profile 核对两种模型的配置解析，并验证闭环归档经 ConfigMap 客户端往返后保持字节一致和 2,300 VU 配置。运行令牌未进入归档。22 项定向测试通过。正式 2K 业务负载仍待执行，状态为 `Capacity-not-verified`。[发生器校验证据](evidence/2026-11-24-dotnet11-features/read-generator-budget-2026-12-03.json)

### 2026-12-03 Native API 读负载校准

在 Windows 11 / Docker Desktop 的隔离网络中，使用既有 .NET 11 Linux x64 Native AOT API、真实 SQL Server Development 数据和两个独立 Redis。k6、容器和观测链共享同一机器。API 限制 1 CPU / 1 GiB，SQL Server 限制 2 CPU / 3 GiB，连接池上限为 40。每个实例使用一个已登录主体，预热 6 次 `GET /api/v1/me` 后开始采样。发生器选用 `read-heavy`、开环和缩短的临时 profile，校验响应内容，并记录按 HTTP 状态计数及 P50、P95、P99。应用指标通过 Collector 写入 Prometheus，保留 500 ms 导出的原始时间戳。

| 实例限额（每主体/分钟） | 目标 RPS | 时长 | 有效请求 | 429 | 调度丢弃 | P95 / P99 | 观测到的在途数最大值 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 100（Chart 默认） | 8 | 15 秒 | 94 | 27 | 0 | 7.39 / 8.75 ms | 0 |
| 3,000（本地夹具） | 8 | 15 秒 | 120 | 0 | 0 | 7.44 / 10.24 ms | 0 |
| 3,000（本地夹具） | 50 | 12 秒 | 601 | 0 | 0 | 5.56 / 6.61 ms | 0 |
| 3,000（本地夹具） | 150 | 12 秒 | 1,801 | 0 | 0 | 3.16 / 4.02 ms | 1 |

默认档的预热与有效请求合计 100 次，随后的 27 次返回 429，k6 退出 99。3,000 的额度只用于隔离测试实例。表中延迟包含所有请求，应用在途读数受采样间隔限制，容器 CPU 和内存只在测段结束后采样。结果覆盖单实例、单主体和 SQL Server 的短时开环。正式 2K 和持续负载状态仍为 `Capacity-not-verified`。[原始采样与负载结果](evidence/2026-11-24-dotnet11-features/read-native-calibration-2026-12-03.json)

### 2026-12-03 单发生器联合验收

`run-read-capacity.mjs` 启动 k6 目标模式，从实际场景时钟推导稳态窗口。k6 通过阈值后，入口使用该窗口查询指定 API 实例的 Prometheus 原始样本，再生成联合报告。

通过 k6 0.54.0、回环 HTTP 和 Prometheus 响应夹具运行了五个分支。采样达到夹具目标、低于目标和实例不符分别返回 `0`、`1`、`2`，查询窗口均为实跑的 2 秒。返回 429 的分支保留 k6 退出码 99，未查询 Prometheus。原始 2K 配置在零 HTTP 请求和零 Prometheus 查询时退出。26 项定向测试通过。正式 2K 业务容量状态为 `Capacity-not-verified`。[联合验收证据](evidence/2026-11-24-dotnet11-features/read-capacity-run-2026-12-03.json)

### 2026-12-03 多账号读负载

`read-heavy` 支持从运行时环境读取测试账号池，按场景迭代编号轮换，并核对响应中用户 ID。用真实 k6 0.54.0 与 .NET 11 回环宿主验证，宿主链接仓库的 `GlobalApiRateLimiterConfigurator`，使用合成凭据映射和每账号每分钟 100 次限额。以 8 RPS 运行 15 秒，单账号获得 100 次 200 和 20 次 429，三个账号共获得 121 次 200，分配为 41、40、40 次，429 和调度丢弃均为零。另用错配用户 ID 验证 17 次 HTTP 200 全部计为业务错误。

归档核对确认未包含测试凭据。联合入口只提供账号池时可以启动 k6，低于 2K 所需 VU 上限的配置仍在请求前退出。28 项定向测试通过。该实验覆盖账号轮换和限流分区，正式 2K 容量保持 `Capacity-not-verified`。[多账号验证证据](evidence/2026-11-24-dotnet11-features/read-multi-account-2026-12-03.json)

### 2026-12-03 Native API 多账号跨限流窗口实测

在同一台 Windows 11 / Docker Desktop 主机上运行单实例 .NET 11 Linux x64 原生 API、真实 SQL Server 和两个 Redis。API 为 1 CPU / 1 GiB，SQL Server 为 2 CPU / 3 GiB，连接池上限 40。本轮通过真实管理接口创建 8 个普通账号，每个账号均完成真实登录和 `/api/v1/me` 校验。另用普通账号访问管理端认证事件接口，返回 403。

以开环 12 RPS 运行 85 秒，保持每主体每分钟 100 次、队列为零。k6 对 1,020 次真实请求均校验到 HTTP 200 和匹配的用户身份，429、业务错误和调度丢弃均为零。成功数超过 8 个账号在单个限流窗口合计 800 次的额度。P50、P95、P99 分别为 5.24、7.56、8.85 ms。

应用指标通过 Collector 写入 Prometheus，在请求完成时间窗内取得 170 个 500 ms 间隔的原始采样，观测到的在途数最大值为 0。本轮验证单实例、SQL Server、普通账号和跨窗口读负载。正式 2K 容量状态仍为 `Capacity-not-verified`。[真实业务负载与原始采样](evidence/2026-11-24-dotnet11-features/read-native-multi-account-2026-12-03.json)

### 2026-12-03 双原生 API 副本读负载

两个本地 Linux x64 Native AOT API 容器运行同一 .NET 11 ELF，各限 1 CPU / 1 GiB，共享 SQL Server、缓存 Redis 和实时 Redis。双副本预检初次返回 200/401。诊断确认夹具的容器启动 Shell 丢弃了带连字符的签名密钥环境变量。改用字母数字键名、禁用临时开发签名密钥后，实际签发的 `kid` 与预配置的共享密钥一致。两个副本对 8 个普通账号均返回一致的用户 ID 和 SQL Server 会话 ID。

通过本地回环转发器按账号交替访问两个副本。24 RPS 开环运行 85 秒，2,041 次请求全部通过响应身份校验，两个副本分别收到 1,024 和 1,017 次成功请求。保持每副本每账号每分钟 100 次限额，8 个账号在每个副本都完成了超过 100 次成功请求。429、业务错误和调度丢弃均为零。包含本地转发的 P50、P95、P99 为 3.19、6.12、7.23 ms。

Prometheus 分别收到两个副本各 170 个原始应用在途样本，各副本的观测最大值为 0。两个副本没有相同记录时间戳的样本，联合在途证据为 `Incomplete`。本轮验证双副本、共享会话及 SQL Server 的短时持续读负载，容量状态仍为 `Capacity-not-verified`。[双副本实测证据](evidence/2026-11-24-dotnet11-features/read-native-two-replicas-2026-12-03.json)

### 2026-12-03 跨副本请求重叠证据

新增 `read-span-in-flight.mjs`，将同一稳态时间窗内两个或更多 API 的 ASP.NET Core 11 服务端读取 span 按时钟误差上界向内收缩，再计算同时活跃的下界。工具校验实例、路由、协议和 HTTP 200，只计入唯一 span。输出范围是已采集请求提供的下界。

本地用两个 ASP.NET Core 11 进程和真实 Collector File Exporter 验证。冷启动尝试的起始 span 缺失，复验等待预热 span 可见后开始测段。两个实例的时钟误差上界取同机回环探测结果，分别为 65 和 43 ms。4 个重叠请求的同时在途下界为 4，跨实例依次发送 2 个请求时下界为 1。用正式 2K 目标运行命令行校验返回 1。33 项定向测试通过，容量状态仍为 `Capacity-not-verified`。[真实 span 与判定证据](evidence/2026-11-24-dotnet11-features/read-span-in-flight-2026-12-03.json)

### 2026-12-03 双原生 API 的真实请求重叠

在同一 Docker Linux 客体内复用两个已核对 SHA-256 的 .NET 11 Linux x64 Native AOT API 容器，各限 1 CPU / 1 GiB，共享 SQL Server 和两个 Redis。通过真实登录建立 4 个测试账号的会话，并在两个副本核对身份与会话 ID。保留每账号每副本每分钟 100 次限额。两个容器的 Linux Boot ID 相同，时间命名空间不同，单调时钟偏移相同。测段边界从共享的客体 UTC 时钟读取。[Linux 时间命名空间](https://man7.org/linux/man-pages/man7/time_namespaces.7.html)

用客户端向两个副本同时发出三档有界的 `GET /api/v1/me` 请求。实际原生服务端 span 经 Collector 导出，按客户端 Trace ID 与目标实例逐条核对。各档的有效响应与业务 span 数均等于发出请求数。

| 同批发出的请求 | 有效响应 | 两端各留 1 ms 后的在途下界 | 两端各留 5 ms 后的在途下界 |
| ---: | ---: | ---: | ---: |
| 8 | 8 | 4 | 0 |
| 24 | 24 | 18 | 10 |
| 48 | 48 | 37 | 25 |

最高一档的客户端 P95 为 23.23 ms。在两端各留 1 ms 时，单副本的在途下界分别为 19 和 18，联合下界为 37。该结果覆盖有界突发中的同时活跃请求，正式 2K 连续读负载仍为 `Capacity-not-verified`。[原生请求 span 和验证记录](evidence/2026-11-24-dotnet11-features/read-native-span-burst-2026-12-03.json)

### 2026-12-03 双原生副本的持续读负载与 span

在同一 Docker Linux 客体中运行两个 .NET 11 Linux x64 Native AOT API 副本，各限 1 CPU / 1 GiB，共享 SQL Server 与两套 Redis。16 个真实登录的普通账号均由两个副本读出一致的用户和会话。使用测段配置的每账号每副本每分钟 100 次限额，通过本地转发器按账号交替访问两个副本。

以 48 RPS 开环持续 85 秒，`GET /api/v1/me` 的 4,080 次请求均返回 200，并通过响应身份校验。两个副本分别完成 2,048 和 2,032 次，每个账号在两个副本分别完成 128 和 127 次。429 与调度丢弃均为零。含本地转发的客户端 P50、P95、P99 分别为 3.64、6.29、7.26 ms。

按请求 Trace ID 与目标实例逐条核对 4,080 条原生服务端 span，缺失和实例不匹配均为零。两个副本共享客体时钟。按区间直接计算的同时在途峰值为 3，区间两端分别留 1 ms 和 5 ms 时的峰值下界均为 2。完整采集与保留的峰值 span 均通过复算。该结果覆盖本地 SQL Server 的短时持续读负载，正式 2K 容量状态仍为 `Capacity-not-verified`。[持续负载与可复算证据](evidence/2026-11-24-dotnet11-features/read-native-sustained-spans-2026-12-03.json)

### 2026-12-03 单发生器的离线 span 联合判定

联合运行器新增 `--k6-only` 和 `--replay-spans`。离线复算沿用已保存的发生器作用域和稳态窗口，重新检查 k6 门槛后计算服务端 span 重叠。15 项定向测试通过，覆盖达到目标、低于目标、范围不一致、采集超出请求数和 k6 门槛失败。

真实 k6 0.54.0 使用缩短的临时 profile，以 20 RPS 请求本地 HTTP 夹具 4 秒，80 次请求及响应校验全部通过，调度丢弃为零。关闭夹具后用保存的报告和夹具生成的 80 条 OTLP 格式记录离线复算。在途下界为 3，达到夹具目标 2。该测试覆盖命令和报告传递，容量状态仍为 `Capacity-not-verified`。[执行入口](../../eng/load/README.md#单发生器联合验收)

span 报告补充累计达标时长和最长连续达标时长，按收缩并裁剪后的区间计算。11 项聚焦用例通过，覆盖等时交接、断档、纳秒精度和缺少副本。用 48 RPS 实测保留的峰值 span 复算，在途目标取 2 时，两端各留 1 ms 和 5 ms 的条件下，可证明的最长连续达标时长分别为 8.2999 ms 和 0.2999 ms。这两项只使用保留的峰值样本。正式 2,000 在途目标仍为 `Capacity-not-verified`。[复算输入](evidence/2026-11-24-dotnet11-features/read-native-sustained-spans-2026-12-03.json)

清单可用 `minimumContinuousTargetMs` 为 span 验收声明最低连续达标时长。18 项定向用例通过，覆盖连续时长等于门槛、断档、越界配置以及 Prometheus 采样模式拒绝时长门槛。按在途目标 2、两端各留 1 ms 复算上述原生峰值样本，8 ms 门槛通过，9 ms 报告 `ContinuousTargetNotProven`。这两个门槛仅用于核对判定行为。[配置与退出码](../../eng/load/README.md#用请求-span-核对同时在途数)

### 2026-12-03 本地读负载的大账号池输入

真实 k6 0.54.0 从含空格的相对路径加载了约 536 KiB 的测试账号文件。在缩短为 6 秒的 50 RPS 回环夹具中，256 个模拟账号全部被使用，301 次请求全部通过身份校验，调度丢弃为零。无效 JSON 被拒绝，错误输出未包含文件路径或凭据。15 项定向测试通过。

设置了三种凭据环境变量后，按文档命令生成的 Kubernetes 执行归档未包含凭据、文件路径或账号文件。该归档运行时从环境变量读取两个模拟账号，301 次请求全部通过。验证范围为发生器和归档链路，容量仍为 `Capacity-not-verified`。[账号输入与归档命令](../../eng/load/README.md#kubernetes-testrun)

### 2026-12-03 MySQL 双原生副本持续读复验

复用 SQL Server 测段的 .NET 11 Linux x64 Native AOT API ELF 和 Release Migrator。新建隔离的 MySQL 8.0.46 数据库并执行 Development 迁移及播种，两个 API 各限 1 CPU / 1 GiB，数据库限 2 CPU / 3 GiB。每个 API 的连接池上限为 40，并显式使用每账号每副本每分钟 100 次的实验限额。登录预检首次收到 `tenancy.host_not_found`。回环复现确认预检 HTTP 客户端实际发送了 IP Host，调整为发送配置中的 `localhost` 后，16 个普通账号在两副本均通过用户和会话核对，32 条预热 span 全部收到。

通过账号文件载入 16 个真实会话。在同机 48 RPS 开环运行 85 秒，`GET /api/v1/me` 的 4,081 次请求全部返回 200 并通过身份校验，两个副本分别完成 2,048 和 2,033 次，没有 429 或调度丢弃。含本地转发的 P50、P95、P99 分别为 4.05、6.90、7.78 ms。测段内 InnoDB 缓冲池物理读取计数未增加，行读取计数增加 12,243。

每条请求均匹配原生服务端 span 及目标副本。完整采集与保留的峰值 span 均复算通过。原始峰值为 2，区间两端各留 1 ms 或 5 ms 时，在途峰值下界均为 1。SQL Server 与 MySQL 均已有本地 48 RPS 短时持续读证据，正式 2,000 同时在途容量仍为 `Capacity-not-verified`。[MySQL 实测和复算证据](evidence/2026-11-24-dotnet11-features/read-native-mysql-sustained-spans-2026-12-03.json)

### 2026-12-03 当前用户读取的双库 SQL 实测

复用同一 .NET 11 Linux x64 Native AOT API，连接隔离的 SQL Server 16.0.4135.4 和 MySQL 8.0.46，各运行一个 API 副本。预热后，分别对同一普通账号发送 40 次有效 `GET /api/v1/me`，再经管理员 API 撤销其会话，用尚未到期的原令牌发送 16 次。每个测段单独取 Dapper 操作计数器与命令耗时直方图计数的差值，管理员撤销动作位于两个测段之外。每个快照来自同一个 OTLP 导出批次，保留各指标的原始时间戳。8 份快照均从 Collector 原始导出中复核。

| 每个数据库的测段 | HTTP 结果 | 会话核验 SQL | 当前用户资料 SQL |
| --- | --- | ---: | ---: |
| 有效会话 | 40 次 200 | 40 | 40 |
| 已撤销且 JWT 未到期 | 16 次 401 | 16 | 0 |

会话核验查询读取刷新会话与账号状态。资料查询发生在认证后，读取当前用户资料与密码策略字段，并检查账号是否仍启用。上述实验记录了两处读取的次数与耗时，供评估合并的时序和授权语义。容量状态保持 `Capacity-not-verified`。[Dapper 指标与可复算快照](evidence/2026-11-24-dotnet11-features/read-native-sql-footprint-2026-12-03.json)

### 2026-12-06 当前用户资料查询投影收窄

`GET /api/v1/me` 的资料 SQL 从 10 列收窄到 7 列，移除 `Id`、`ScopeKey` 和 `RetiredAtUtc` 三个未消费的返回列。用户 ID 和原始作用域继续参与 SQL 过滤，账号启用状态与密码策略字段用于响应前检查。直接创建有固定容量的参数字典，省去 `params` 数组。SQL Server 和 MySQL 的语言偏好与会话撤销共 4 项集成用例通过。

Windows Roslyn 在首次 AOT 分析时异常退出。关闭共享编译和分层编译后，Host.Api 的 Release AOT 分析以 0 警告、0 错误通过。托管探针读取 AOT 条件编译的实际物化器，核对 SQL 列序、查询条件，以及 `DateTimeOffset`、`DateTime` 和空时间值三种输入。

使用 .NET SDK 11.0.100 发布当前源码的 Linux x64 Native AOT API。源码、托管输入和发布文件清单通过校验，链接器告警与 7 条已登记项相符。使用同一 SHA-256 的 ELF 运行 SQL Server 2022 与 MySQL 8.0 各一个聚焦场景。两库均验证新账号首次登录的强制改密标志、真实改密后的资料响应、语言偏好与版本更新，以及撤销尚未到期的令牌后返回 HTTP 401。两项通过，容器和网络已清理。容量状态保持 `Capacity-not-verified`。[原生发布与双库证据](evidence/2026-11-24-dotnet11-features/native-profile-projection-2026-12-06.json)

### 2026-12-06 当前用户读取的原生版本延迟对照

对比已验收的两份 .NET 11 Linux x64 ELF。逐项核对编译输入摘要，共 15 个文件不同，其中 4 个属于本次资料查询修改，另外 11 个来自其他变更。每个提供程序下，两版本共享同一个隔离数据库、普通账号和会话，各限 1 CPU / 1 GiB。以单连接串行复用 HTTP，每版本预热 32 次，然后按 AB、BA、BA、AB 各做一组，每版本每组 256 次。4,096 次测量全部返回 200，且响应内容与会话标识一致。

| 数据库 | 旧版 P50 / P95 / P99（ms） | 新版 P50 / P95 / P99（ms） |
| --- | ---: | ---: |
| SQL Server | 1.158 / 1.420 / 2.081 | 1.214 / 1.727 / 3.166 |
| MySQL | 1.193 / 1.462 / 2.399 | 1.188 / 1.495 / 2.961 |

合并样本中新版的两库 P99 都较高。按组看，两库分别都出现 2 组上升、2 组下降。该结果刻画本地低并发下两份发布版本的差异，尚无法将尾延迟变化归因于资料投影。容量状态保持 `Capacity-not-verified`。[源码差异、逐请求样本与分位数](evidence/2026-11-24-dotnet11-features/native-profile-latency-ab-2026-12-06.json)

### 2026-12-06 仅切换当前用户资料读取的原生对照

用已发布候选的源码快照构造对照版。构建容器只读挂载仓库和 4 个原始文件，文件在容器内逐项核对旧发布输入 SHA-256。基线与候选使用同一 .NET 11 SDK 镜像、运行配置和其余源码输入。Linux x64 基线 ELF 通过校验，链接器告警与 7 条已登记项相符。

沿用上一轮的 AB、BA、BA、AB 顺序。每库两变体共享同一个数据库、普通账号和会话，每变体预热 32 次，再分别测量 1,024 次。4,096 次请求全部返回 200 并通过逐请求内容校验。

| 数据库 | 对照版 P50 / P95 / P99（ms） | 收窄后 P50 / P95 / P99（ms） |
| --- | ---: | ---: |
| SQL Server | 1.214 / 1.573 / 3.137 | 1.191 / 1.569 / 2.488 |
| MySQL | 1.160 / 1.473 / 3.050 | 1.229 / 1.716 / 2.993 |

SQL Server 的 P50 在 4 组均下降，P99 在 3 组下降。MySQL 的 P50 和 P95 在 3 组上升，P99 在 3 组上升，合并 P99 略低。该低并发测段仍未证明跨数据库的延迟收益。容量状态保持 `Capacity-not-verified`。[单变量发布输入与可复算样本](evidence/2026-11-24-dotnet11-features/native-profile-isolated-ab-2026-12-06.json)

### 2026-12-06 资料查询的数据库层对照

在迁移后的隔离库中使用独立只读账号，每库复用一条 ADO.NET 连接，交替执行原 10 列查询和 7 列查询。每版预热 50 次并测量 1,200 次，双库共 4,800 个有效计时。两版的 7 个共同字段值一致，查询使用不匹配的原始作用域时返回零行。每库的用户表含一个种子账号。

| 数据库 | 两版访问路径 | 64 次查询收到的字节 | 平均每次减少 |
| --- | --- | ---: | ---: |
| SQL Server | 实际计划均查找聚集主键并返回一行 | 30,976 → 24,512 | 101 字节 |
| MySQL | 估算计划均为 `const` 主键访问，估算一行 | 74,331 → 54,299 | 313 字节 |

SQL Server 使用 SqlClient 的 `BytesReceived`。MySQL 使用会话 `Bytes_sent` 的差值，两批各包含一次状态查询响应。计时窗口与执行计划、字节计数采集分开。[SQL Server Provider 统计](https://learn.microsoft.com/sql/connect/ado-net/sql/provider-statistics-sql-server) [MySQL 执行计划](https://dev.mysql.com/doc/refman/8.0/en/explain.html) [MySQL 状态计数](https://dev.mysql.com/doc/refman/8.0/en/server-status-variables.html)

MySQL 的命令层 P95 从 0.4568 ms 变为 0.4482 ms，四个配对测段各有两组上升和两组下降。SQL Server 的 P95 从 0.5760 ms 变为 0.5695 ms，P99 从 0.6845 ms 变为 0.7117 ms。对照确认了返回字节减少及此数据规模下的主键访问路径。MySQL API 的尾延迟变化仍待归因，容量状态保持 `Capacity-not-verified`。[执行计划、字节计数和逐次计时](evidence/2026-11-24-dotnet11-features/profile-provider-query-probe-2026-12-06.json)

### 2026-12-06 MySQL 原生 API 的客户端与服务端耗时对齐

在当前 Native AOT ELF 和独立 MySQL 8.0.46 上，普通账号预热 32 次，随后以单连接分四组发送 1,024 次 `GET /api/v1/me`。全部通过 HTTP 状态和身份校验，并按 Trace ID 与 ASP.NET Core 服务端 span 一一匹配。客户端 P50、P95、P99 为 1.266、1.827、2.705 ms，服务端 span 分别为 0.795、1.090、2.014 ms。逐请求用客户端总时长减去服务端 span 时长，差值 P50、P95、P99 为 0.472、0.741、1.121 ms。差值代表两种计时边界之间的差，包含网络与客户端处理等可能的耗时。

客户端 P99 阈值及以上共 11 次。对每次请求，分别计算服务端时长及差值相对各自全样本中位数的增量。9 次以服务端增量为主，2 次以差值增量为主。Dapper 两条查询各执行 1,024 次，命令阶段平均 0.162 和 0.141 ms。导出的 SQL、认证和连接指标没有可与慢请求 Trace ID 关联的 exemplar，因此本轮只把当前测段的主要尾部增量定位到 API 内。历史版本间差异仍待归因，容量状态保持 `Capacity-not-verified`。[逐请求 span 与指标快照](evidence/2026-11-24-dotnet11-features/native-mysql-profile-tail-2026-12-06.json)

### 2026-12-08 MySQL 原生 API 的 Trace ID 与指标样本关联

复用 12 月 6 日的 Linux x64 Native AOT 发布件。在同一个隔离 MySQL 8.0.46 数据库上，以普通账号通过单条 keep-alive 连接访问 `GET /api/v1/me`。前 32 次用于预热。实测使用 `OTEL_METRICS_EXEMPLAR_FILTER=trace_based`、`OTEL_TRACES_SAMPLER=parentbased_always_on` 和 100 ms 指标导出间隔。按 Trace ID 和服务端 Span ID 匹配，累计直方图重复导出的同一个样本只计一次。[OpenTelemetry .NET exemplar 配置](https://github.com/open-telemetry/opentelemetry-dotnet/blob/main/docs/metrics/customizing-the-sdk/README.md#exemplarfilter)

| 请求节奏 | HTTP 200 与账号校验 | 匹配服务端 span | 含任一阶段样本 | 同时含两条 SQL 命令样本 | 同时含两条 SQL、Bearer 认证和一个连接打开样本 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 每次间隔 310 ms | 32/32 | 32 | 32 | 32 | 31 |
| 连续串行发送 | 768/768 | 768 | 14 | 9 | 9 |
| 连续发送中的客户端 P99 尾部 | 8/8 | 8 | 3 | 2 | 2 |
| 父 Trace 标为不采样 | 12/12 | 0 | 0 | 0 | 0 |

连续测段中，最慢请求的客户端耗时为 22.773 ms，服务端 span 为 22.029 ms，Bearer 认证占 21.472 ms，其中会话校验的 Dapper 操作占 21.367 ms。包含该请求的累计直方图给出 1.225 ms 的会话校验命令上界和 0.927 ms 的连接获取上界。同一导出窗口内，56 次普通连接持有耗时合计 9.752 ms，作为本次连接持有的上界。由此可知该 Dapper 操作至少有约 10.687 ms 落在已计时的连接获取和持有区间之外。三个计时边界存在重叠，命令阶段包含在连接持有阶段。本轮只定位这一条异常请求，其他尾部请求仍缺阶段证据，历史版本延迟差异和容量状态保持原判定。

启动对照中，Docker Desktop 从 Windows 挂载路径直接执行 ELF 时返回 139。复制到容器文件系统后，五组配置均通过存活检查和未登录 401 检查。实验配置只用于本地采样。[逐请求记录、导出窗口与启动对照](evidence/2026-11-24-dotnet11-features/native-mysql-profile-exemplars-2026-12-08.json)

### 2026-12-08 MySQL 连接工厂复用规范化连接字符串

`DbConnectionFactory` 在初始化时执行 MySQL 连接字符串策略，每次调用仍创建独立连接。18 项聚焦单测通过，覆盖两种 UUID 模式、用户变量与匹配行计数策略、独立连接实例和初始化时拒绝冲突配置。Windows 仓库单测入口在编译其他模块时遇到 Roslyn 崩溃。通过隔离测试项目编译并运行了仓库中同一份测试源码和当前 Dapper 项目。

本机 .NET 11 JIT 微基准使用生产工厂的前后源码，预热后交替运行 10 组，每组每版创建并释放 40,000 个未打开的 MySQL 连接。每次操作的时间中位数从 2.420 µs 降至 0.050 µs，分配中位数从 5,200 B 降至 200 B。两版工厂生成相同的连接字符串。

新旧 Linux x64 Native AOT ELF 的输入摘要覆盖 3,792 个文件，仅连接工厂一处不同。测试使用一个隔离 MySQL 8.0.46 实例，每个 API 容器限 1 CPU 和 1 GiB，四个测试客户端各持独立会话。每组发送 2,048 次串行请求，按轮交替顺序，共 8,192 次 `GET /api/v1/me` 返回 200 且与服务端 span 一一匹配。四个客户端均通过退出后旧访问令牌返回 401 的校验。候选包编译通过，原生发布仅出现 7 条已登记告警。

| API／采集配置 | 客户端 P99 | 服务端 P99 | 服务端最慢请求 | 关联到 exemplar |
| --- | ---: | ---: | ---: | ---: |
| 旧版，100 ms，关闭 exemplar | 2.247 ms | 1.462 ms | 16.363 ms | 0 |
| 新版，100 ms，关闭 exemplar | 2.092 ms | 1.335 ms | 17.527 ms | 0 |
| 新版，100 ms，启用 exemplar | 2.178 ms | 1.438 ms | 17.606 ms | 47 |
| 新版，5,000 ms，启用 exemplar | 2.365 ms | 1.599 ms | 17.424 ms | 4 |

新旧版同配置的 8 对测段中，服务端 P99 有 5 轮下降、3 轮上升。四种配置均各出现一次超过 10 ms 的服务端请求，采集配置对照未建立长尾归因。候选包最慢请求所在导出窗口内，会话校验 Dapper 操作的累计最大值均低于 0.843 ms，上一轮 21.367 ms 的会话校验 Dapper 异常未复现。两个启用 exemplar 的测段仍分别捕获 17.016 ms 和 16.796 ms 的 Bearer 认证样本，本轮尚未定位这两次认证耗时的具体阶段。生产采集配置保持现行值，容量仍为 `Capacity-not-verified`。[微基准、原生对照和窗口证据](evidence/2026-11-24-dotnet11-features/mysql-connection-factory-2026-12-08.json)

### 2026-12-08 会话校验长尾的逐轮复核

上一节四种配置均在首轮各出现一次 16.363 至 17.606 ms 的服务端请求。按配置汇总后七轮共 7,168 次请求，服务端 P99 为 1.335 至 1.657 ms，四种配置中的单次最高值为 4.987 ms。同配置下新旧包均有首轮尖峰，业务优化与采集参数的对照证据均不足以解释尖峰。[原始逐轮样本](evidence/2026-11-24-dotnet11-features/mysql-connection-factory-2026-12-08.json)

### 2026-12-08 原生 API 的 Bearer 认证路径对照

复用连接工厂优化后的 Linux x64 ELF。在单个 1 CPU API 容器与独立 MySQL 8.0.46 上，交替发送有效令牌、已撤销令牌、签名无效令牌和匿名请求。每类 8 轮，每轮 192 次，所有 6,144 次请求的 HTTP 状态均符合预期，并按 Trace ID 与服务端 span 一一匹配。撤销、签名失败和匿名请求均使用框架统一的 401 响应。根据同实例的累计直方图，测量期间会话校验操作执行 3,072 次，资料查询执行 1,536 次，与四条路径预期的总量一致。

| 请求 | 服务端 P99 | 服务端最大值 |
| --- | ---: | ---: |
| 有效令牌 | 1.199 ms | 3.035 ms |
| 已撤销令牌 | 0.925 ms | 1.558 ms |
| 签名无效令牌 | 0.276 ms | 1.238 ms |
| 匿名 | 0.185 ms | 4.244 ms |

四组均未复现 10 ms 以上的服务端请求。测量期间，API 容器和同一 Linux 虚拟机内另一容器的 1 ms 计时探针均未观察到达到 1.5 ms 记录阈值的唤醒延迟，测段内 API 的 CPU 配额限流计数为零。此次结果限定在单 API 进程、本地串行和重新启动后的环境，未定位上一节首轮尖峰的原因。[阶段对照、SQL 窗口及计时证据](evidence/2026-11-24-dotnet11-features/native-bearer-phase-probe-2026-12-08.json)

### 2026-12-08 原生认证并发与 CPU 配额对照

复用连接工厂优化后的 Linux x64 ELF。两个实验均使用独立 MySQL 8.0.46、同一普通账号和 16 条 HTTP/1.1 长连接，每组 12 个测段，每段 8 批，每批同时发起 16 次请求。合计 6,144 次计时请求均返回 200 并与服务端 span 一一匹配。另有 2,304 次测段预热请求。每个实验的累计直方图分别记录 4,224 次会话校验和 4,224 次资料查询，两次退出后的旧令牌均返回 401。

| 对照条件 | 服务端 P99 | 服务端最大值 | 达到 10 ms 的请求 | CPU 限流周期数 |
| --- | ---: | ---: | ---: | ---: |
| 1 CPU，空闲约 5.3 秒后发请求 | 5.830 ms | 30.488 ms | 8 | 2 |
| 1 CPU，预热后立即发请求 | 59.560 ms | 75.202 ms | 30 | 7 |
| 同进程交替切换，1 CPU | 20.249 ms | 42.016 ms | 19 | 3 |
| 同进程交替切换，2 CPU | 6.059 ms | 9.261 ms | 0 | 0 |

空闲对照中，达到 10 ms 的 38 次请求全部发生在第一批之后，均落在有 CPU 限流的测段，且均与 API 容器内的计时探针延迟重合。虚拟机内另一容器的计时探针没有记录到这些重合。配额对照中，1 CPU 下的 19 次慢请求也都落在有 CPU 限流的测段。2 CPU 下 12 对测段中有 4 对的服务端 P99 下降，汇总 P99 的下降主要来自少数严重长尾测段。Helm 的 API 默认上限为 2 CPU。这组实验验证了本机 16 路并发条件下放宽配额能减少长尾，先前串行测试首次出现的尖峰原因仍待确认，容量仍为 `Capacity-not-verified`。[逐测段结果、配额计数与计时探针](evidence/2026-11-24-dotnet11-features/native-bearer-concurrency-quota-2026-12-08.json) [Helm API 默认资源限制](../../deploy/helm/fullnet/values.yaml)

### 2026-12-08 从进程启动固定 2 CPU 的 API 并发档位

复用同一 Linux x64 Native AOT ELF。两次独立启动均使用 2 CPU、2 GiB、MySQL 8.0.46 和 40 个连接的池上限。第一次使用测试环境的数据库配置，第二次启用 Helm API 接线中的 37 个普通数据库许可、零排队和 1 个独立授权读取预留。每次按交替顺序测试客户端 16、32、64 路并发，每档 1,536 次计时请求，合计 9,216 次均与服务端 span 一一匹配。两个实验退出后旧访问令牌均返回 401。[Helm 连接预算与容器资源配置](../../deploy/helm/fullnet/values.yaml) [准入配置接线](../../deploy/helm/fullnet/templates/configmap.yaml)

| 客户端并发 | 测试配置 P99 | Helm 准入下服务端最大在途 | Helm 准入下 HTTP 200 / 503 | Helm 准入下成功请求 P99 |
| --- | ---: | ---: | ---: | ---: |
| 16 | 6.380 ms | 16 | 1,536 / 0 | 26.373 ms |
| 32 | 38.912 ms | 32 | 1,536 / 0 | 45.240 ms |
| 64 | 12.661 ms | 48 | 973 / 563 | 72.001 ms |

测试配置下全部计时请求成功。32 路的 52 次达到 10 ms 的请求集中在一个发生 CPU 限流的测段，64 路的 172 次慢请求中有 118 次发生在未观察到 CPU 限流的测段。启用 Helm 准入后，64 路达到 36.65% 的计时请求返回 503，每次返回 `common.database.capacity_exhausted` 和 `Retry-After: 1`。包含预热的计数确认，885 次拒绝发生在会话校验阶段，57 次发生在资料查询阶段，且查询结果数量与 HTTP 200、503 完整对账。两次运行各自启动，跨试次的 P99 差异也包含本地调度波动。结果覆盖单 API 进程的本地闭环测段，容量仍为 `Capacity-not-verified`。[逐档结果、限流与 SQL 对账证据](evidence/2026-11-24-dotnet11-features/native-bearer-default-resource-tiers-2026-12-08.json)

### 2026-12-08 低延迟 API 的有界数据库排队对照

同一 Linux x64 Native AOT ELF 启动两个 2 CPU、2 GiB API 进程，共享独立 MySQL 8.0.46 数据库，每个进程的池上限为 40、普通数据库许可为 37、获取超时为 20 ms。普通账号通过各自的客户端会话登录。零排队和队列上限 16 两组交替受压，每个条件分别测量 2,048 次 32 路和 2,048 次 64 路请求。全部 8,192 次计时请求和 3,072 次预热请求均与服务端 span 匹配，两组的退出后旧令牌均返回 401。

| 客户端并发 | 队列上限 | HTTP 200 / 503 | 成功请求服务端 P99 |
| --- | ---: | ---: | ---: |
| 32 | 0 | 2,048 / 0 | 6.951 ms |
| 32 | 16 | 2,048 / 0 | 7.840 ms |
| 64 | 0 | 1,260 / 788 | 16.134 ms |
| 64 | 16 | 1,770 / 278 | 60.460 ms |

64 路启用队列后，成功率从 61.52% 升到 86.43%，8 轮的成功数都增加，6 轮的成功请求 P99 上升。该组记录 5 个 CPU 限流周期，零排队对照组为零。采样观察到队列达到 16，含预热的 SQL 对账确认 16 次获取超时。全部 503 返回 `common.database.capacity_exhausted` 和 `Retry-After: 1`。20 ms 是获取数据库许可的预算，表中 P99 衡量完整 HTTP 请求。这组结果量化了短时排队在本机突发并发下的成功率和尾延迟取舍，容量仍为 `Capacity-not-verified`。[逐轮对照、准入采样与 SQL 对账](evidence/2026-11-24-dotnet11-features/native-bearer-bounded-admission-20261208.json)

### 2026-12-08 64 路请求集中与均分双副本的对照

同一 Linux x64 Native AOT ELF 启动两个 2 CPU、2 GiB API 进程，共用独立 MySQL 8.0.46。每个进程的连接池上限为 40，普通数据库许可为 37，队列为零。客户端用普通账号的两个独立会话直连进程，在 12 轮内交替将每批 64 次请求集中到一个进程，或按 32 加 32 均分，并轮换集中负载的目标。6,144 次计时请求和 3,072 次测段预热请求均与服务端 span 匹配。两次退出后的旧令牌均返回 401。

| 请求分布 | HTTP 200 / 503 | 成功请求服务端 P50 | 成功请求服务端 P99 | 服务端最大在途 |
| --- | ---: | ---: | ---: | ---: |
| 集中到一个副本 | 2,065 / 1,007 | 9.262 ms | 39.528 ms | 50 |
| 32 加 32 均分 | 3,072 / 0 | 4.779 ms | 53.330 ms | 64 |

均分后的 48 批请求均观察到两个副本的服务端处理区间重叠，每个副本最多 32 个在途请求。12 轮的成功数均增加，成功请求 P99 在 6 轮下降、6 轮上升。第 6 轮的均分测段中，两个副本均未观察到 API CPU 限流，逐请求样本仍关联到 47.327 ms 的资料查询命令和 48.240 ms 的会话校验命令。命令计时包含从应用发出请求到读取结果的阶段，具体等待点尚未定位。全部 503 返回数据库容量错误和 `Retry-After: 1`，两进程的 SQL 计数分别与 HTTP 状态对账。结果覆盖本地客户端直接分流，容量仍为 `Capacity-not-verified`。[逐轮分流、在途数与命令样本证据](evidence/2026-11-24-dotnet11-features/native-bearer-replica-split-20261208.json)

### 2026-12-09 双副本 MySQL 命令阶段定位

复用同一 Linux x64 Native AOT ELF，两副本各 2 CPU、32 路并发，共用独立 MySQL 8.0.46。数据库容器在同进程交替使用 2 CPU 和 4 CPU。每档 3,072 次 `GET /api/v1/me` 均返回 200，全部与服务端 span 匹配。API 与 MySQL 容器两端只采集测试连接的 TCP 元数据及固定语句分类。12,288 条目标命令的两端报文全部匹配，三个观察端的内核丢包计数为零。根据 MySQL 客户端 socket 对应的线程与同连接语句顺序，12,282 条命令进一步匹配到 Performance Schema 计时。并发中同类 SQL 可能对应多个请求，API exemplar 与报文仅按时间窗给出候选。首轮探针漏记了出站报文，本节报文结论使用修正后的复测。[MySQL Performance Schema 事件计时](https://dev.mysql.com/doc/refman/8.0/en/performance-schema-timing.html)

2 CPU 下，从 API 发出 SQL 报文到收到最后一段响应，往返达到 20 ms 的 128 条命令均匹配到服务端事件。**126 条命令的主要耗时在报文抵达 MySQL 容器之后、语句开始计时之前**。一条会话校验的往返耗时 49.861 ms，其中 49.640 ms 位于这个区间，语句本身耗时 0.286 ms。单向虚拟网络传输的全测段最大值为入站 0.242 ms、回程 0.449 ms。

另两条的主要耗时在语句内部。资料查询服务端耗时 49.047 ms，其中 `stage/sql/statistics` 占 48.786 ms。会话校验耗时 41.469 ms，其中 `stage/sql/executing` 占 41.328 ms。两条语句都仅检查一行、返回一行，锁计时分别为 0.003 和 0.002 ms。Performance Schema 记录的是墙钟耗时，阶段内包含线程等待调度的时间。[MySQL 语句事件字段](https://dev.mysql.com/doc/refman/8.0/en/performance-schema-events-statements-current-table.html)

| MySQL CPU 上限 | 数据库限流周期 | API 限流周期 | 命令往返 P99 | API 服务端 P99 | 命令往返达到 20 ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2 CPU | 8 | 0 | 44.026 ms | 54.576 ms | 128 |
| 4 CPU | 0 | 0 | 0.773 ms | 12.236 ms | 0 |

12 对测段中，4 CPU 的 API P99 有 9 对下降。复测把本机双副本长尾定位到数据库侧，并通过配额切换验证了 MySQL CPU 限流的影响。12 月 8 日原始样本只有应用计时，具体阶段仍依据本次新增采集判断。容量仍为 `Capacity-not-verified`。[报文、语句阶段与 CPU 配额对照](evidence/2026-11-24-dotnet11-features/native-mysql-command-phase-2026-12-09.json)

### 2026-12-09 Kubernetes 部署的 MySQL 4 CPU 复验

在单节点 kind Kubernetes v1.35.0 中通过 Full.NET Helm Chart 部署两个 Linux x64 Native AOT API 副本。两份 Pod 中的 ELF SHA-256 均与发布记录一致。每副本 2 CPU、2 GiB，连接池上限 40、普通准入许可 37、零排队。MySQL 8.0.46 保持 500m CPU 请求和 3 GiB 内存上限，使用 Kubernetes `resize` 子资源交替调整 2 CPU 和 4 CPU 上限。每次核对 `cpu.max`、Pod UID、容器 ID 和重启次数。两档分别执行 2,048 次 `GET /api/v1/me`。客户端通过两个 Pod 的本地端口转发各发起 32 路请求，所有测段均观察到副本间处理区间重叠，合计峰值在途数为 62。[Kubernetes Pod 资源原地调整](https://v1-35.docs.kubernetes.io/docs/concepts/configuration/manage-resources-containers/#in-place-resize)

| MySQL CPU 上限 | 服务端 P99 | 客户端 P99 | 服务端达到 20 ms | 数据库限流周期 | HTTP 200 / 503 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2 CPU | 41.598 ms | 51.951 ms | 97 | 4 | 2,048 / 0 |
| 4 CPU | 9.419 ms | 18.742 ms | 0 | 0 | 2,048 / 0 |

8 对测段中，4 CPU 的服务端 P99 有 7 对下降。两个 API Pod 均未记录 CPU 限流。同一访问令牌能访问两个副本，退出后原令牌在两个副本上均返回 401。首次 kind 镜像装载因本地多架构镜像缺少部分层而失败，改用明确的 Linux amd64 镜像归档后完成验收。结果覆盖本地单节点、固定副本和闭环突发，容量仍为 `Capacity-not-verified`。[原生 Pod、配额和逐测段复验](evidence/2026-11-24-dotnet11-features/kind-native-mysql-cpu-2026-12-09.json)

## 临时产物与交付限制

仓库内保留约 0.8 MiB 的报告、TRX 和压缩输入摘要。测试会话的容器、网络和卷清理已验证；本地可重新生成的构建输出、原生产物和包体对照目录的删除请求在进程创建前被自动审批拒绝，返回 `blocked by policy`，未提供更细原因，因此没有执行删除，也没有换用其他方式重试。

尚保留的临时输出主要位于 `$env:TEMP/fullnet-dotnet11-feature-adoption`、`fullnet-dotnet11-features-linux-controller`、`fullnet-dotnet11-features-native`，以及已被本轮取代的 `fullnet-dotnet11-native` 和 `fullnet-dotnet11-linux-controller/build`。这些目录没有作为正式发布导出；需要保留验证证据后再清理可重建内容。既有的 `fullnet-dotnet11-analysis` 清理拒绝也未绕过。

2026-12-02 的缓存链路临时目录 `$env:TEMP/fullnet-cache-otlp-6519fdbaf761456c94633d25edd2eb58` 的递归删除请求也被自动审批拦截，返回 `blocked by policy`。链路查询证据已保存在仓库中，相关容器已清理。

2026-12-08 的采集容器和网络已清理。自动审批拦截了本轮临时文件删除，返回 `blocked by policy`。原始 OTLP 文件和临时采集脚本仍位于 `$env:TEMP/fullnet-native-exemplars-20261208`。

最终结论只覆盖本文实际运行的场景，未验证的 Provider、完整宿主矩阵和 1 万同时在途容量保持原状态；容量仍为 `Capacity-not-verified`。
