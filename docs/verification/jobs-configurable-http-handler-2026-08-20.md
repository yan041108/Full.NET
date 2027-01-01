# Jobs 可配置 HTTP 任务验证记录

**日期：** 2026-08-20  
**状态：** Build-verified（非 Verified）  
**Spec：** [2026-08-20-jobs-configurable-http-handler-design.md](../superpowers/specs/2026-08-20-jobs-configurable-http-handler-design.md)

## 已验证（构建 / 单测 / 集成夹具）

- 迁移 `098_JobsDefinitionHandlerKindAndArgs`（SqlServer + MySQL）幂等恢复测试
- `HandlerKind` + `ArgsJson` 持久化；`ping` / `http` 执行器按 Kind 解析
- `HttpJobArgsValidator`：敏感 Header 分流、URL 约束
- `HttpSsrfGuard`：环回/私网/元数据地址拦截（单测）
- `JobsSettingsBoundaryTests`：Jobs 仅引用 `Settings.Contracts`（精确程序集引用检查）
- `SettingsSecretValueResolver`：Host secret 明文解析 Port
- Settings `secret` ValueKind + `hasValue` 读 API 脱敏
- 集成：HTTP 定义创建、secretHeaders、手动触发成功；私网 URL 执行失败
- Vue：`HostJobsView` Kind 切换、HTTP URL/方法/headers/secretHeaders 编辑；计划页定义选项含 Kind
- client-contracts / OpenAPI 契约更新（Vitest 通过）

## 2026-12-30 浏览器 HTTP 端到端验收

`Real_browser_jobs_http_cron_dispatch_and_production_gate` 使用桌面 Edge、HTTPS Vue/BFF、
独立 Worker 和真实 SQL Server、MySQL。浏览器登录后创建 HTTP POST 任务，用生成器生成并预览
每 5 秒触发的 Cron，保存最多执行一次的计划。Worker 自动派发，Vue 执行详情与 API 记录一致。
每个计划只产生一条执行记录，尝试次数为 1，派发后计划结束。

- 两库正常场景均写入成功终态，本机 Kestrel 接收端各收到一次真实 POST。
- 两库生产门禁场景均验证 Worker 在 `Jobs:Http:AllowPrivateNetwork=true` 时拒绝启动。使用
  `false` 正常启动后，执行记录显示回环地址被拦截，接收端收到零次请求。

定向用例 **4/4 通过**，失败 0、跳过 0，耗时 **2 分 25.828 秒**。Release 定向构建
警告 0、错误 0。构建复用已编译依赖，临时排除工作区中的 Growth 和 Points 两个无关测试文件。
本轮使用同机 JIT 宿主和受控接收端。实际业务接收端、生产部署配置审计、跨物理主机故障及
全量容量压测尚未纳入本轮验收。

## 2026-12-31 发布集群 HTTP 配置审计

在两台 Ubuntu 来宾上只读核对发布中的两个 API 和两个 Worker 副本。四个进程均运行于
`Production`，进程环境与应用配置文件均没有放宽 `Jobs:Http:AllowPrivateNetwork`，使用 `false`
默认值。已部署 Jobs 程序集均包含 Production 启动校验。审计期间保留应用和配置现状，尚无
实际业务接收端的投递证据。

## 2026-12-31 JOB 失败告警路由验证

`fullnet-observability` 渲染包支持通过 `receiver.alertNames` 仅选择 `FullNetJobsExecutionFailed`。
四项聚焦 Helm 渲染用例通过，覆盖显式匹配、拒绝缺失规则、原有探针配置和类型约束。真实
Prometheus 3.15.0 的 `promtool` 通过 JOB 规则用例，Alertmanager 0.34.0 通过渲染配置校验。

Jobs 的 Meter 注册已覆盖 API 和 Worker。宿主在首个任务执行前初始化失败计数。
聚焦单测使用实际 OpenTelemetry SDK，验证 API 初始导出 `0`、首次失败后导出 `1`，**1/1 通过**。
Jobs 模块的 Release AOT 分析构建通过，警告 0、错误 0。

在独立 Docker 内网使用合成指标和私有 CA HTTPS 接收器。两路测试 Worker 指标的失败计数增加，
重试、取消和成功计数也持续增加。原 JOB 规则按命名空间和任务聚合，接收端在注入后
**83.304 秒**收到一条 `firing`，**383.300 秒**收到同一指纹的 `resolved`。测试容器、网络和临时
证书均已清理。

独立环境验收时，发布测试集群尚未导出 JOB 指标，也未配置 JOB 告警规则和接收器。
现场接入与验收见下节及[运维说明](../operations/jobs-worker-observability.md#失败通知)。

### 发布测试集群接入

在 `fullnet-production` 配置指标专用 OTLP HTTP/protobuf 出口。应用出站策略仅允许两个角色访问
`observability` 的 Collector TCP 4318。先滚动 Worker，再滚动 API。Prometheus 观测到两个 API 和
两个 Worker 的实例指标，以及两个 Worker 的 JOB 队列指标。两角色各保持 2/2 就绪，网关 HTTPS
就绪检查返回 200。原应用配置备份位于服务端 `jobs-otel-20261231T115711Z` 目录。

向现网 Prometheus 配置添加单条 `FullNetJobsExecutionFailed`，保留原有规则和阈值，校验后热加载。
首轮现场验收从 Collector 入口发送隔离的失败计数，在注入后 **73.487 秒**触发，**313.498 秒**恢复，
两个回执指纹一致。API 和 Worker 保持可用，临时探针及其路由均已清理。

正式测试接收器 `jobs-alert-receiver` 运行在 `observability`，使用 ClusterIP、独立 TLS CA 与
Bearer Secret，只接收 Alertmanager 的 JOB 失败通知。回执持久化到独立 PVC，保持有界轮换。通过
现场 Alertmanager 向该 HTTPS 路由验证触发和恢复，一对回执已写入 PVC，指纹一致。携带受信
CA 且未提供 Bearer 令牌的请求返回 HTTP 401，回执文件大小保持一致。
接收器还验证了现网 `jobs-webhook` 和 Helm 渲染的 `verified-webhook` 两种接收器名称。
两种请求均写入一对触发和恢复回执。记录位于服务端
`jobs-alert-receiver-compat-20261231T124457Z/https-test.json`。

随后从现网 OTLP 入口发送隔离的 JOB 计数 `0 → 1`，经 Collector、Prometheus 和 Alertmanager
投递至长期 HTTPS 接收器。相对注入时刻，**87.706 秒**写入 `firing`，**387.714 秒**写入
`resolved`，均使用指纹 `386f814a5a7534fc`。原始证据保存在服务端
`jobs-alert-20261231T121147Z/permanent-receiver-receipt.json`。临时探针已清理。

发布镜像已滚动更新 JOB 失败计数初始化。补丁沿用两个现网宿主的镜像基线，每个镜像仅替换
Jobs 模块程序集。镜像内聚焦验证分别观察到初始化 `0` 和首个失败 `1`。滚动发布后，现网
Prometheus 读到两个 API 与两个 Worker 的失败计数，共四条零值序列。两角色各 2/2 就绪，
网关 HTTPS 存活及就绪检查通过。镜像、部署回退信息与查询结果归档在服务端
`jobs-telemetry-20261231T124539Z` 目录。

### 声明式部署与接管验证

开启 `jobsReceiver.enabled` 后，监控渲染包生成接收器、ClusterIP、专用 NetworkPolicy 和
源码 ConfigMap，并为 Alertmanager 配置仅匹配 JOB 失败的 HTTPS 路由。Helm 4.3.1 的定向
渲染用例 **8/8 通过**，渲染配置通过现网 Alertmanager 的 `amtool check-config`。现网对四个
接收器资源执行 Kubernetes 服务端 dry-run，确认接管时保留单容器及回执文件所有者 UID。
这次验证仅渲染清单并执行 dry-run，发布测试集群继续使用上一轮已验收的配置。

## 2026-12-30 HTTP 任务租约恢复

`JobsHttpLeaseRecoveryTests` 用 SQL Server 和 MySQL 的真实领取、租约及落账路径执行
HTTP 任务。测试传输层在收到首次请求后触发 Worker 停止，保留 `running` 记录，
随后推进测试时钟至租约过期。接手时 POST 保持单次发送并以
`jobs.http_write_replay_blocked` 失败，GET 再次发送并成功。两条记录都写入终态并清空租约。

两库定向测试 **2/2 通过**，失败 0、跳过 0，耗时 **1 分 21.348 秒**。Release 定向构建
警告 0、错误 0，使用临时配置排除工作区内无法编译的 Mall 和 OIDC 两个无关测试文件。
Vue 执行详情定向测试 **1/1 通过**，确认同时显示错误码和人工重跑前的核对提示。
该场景使用测试 HTTP 传输，跨节点故障和真实目标系统的提交结果仍待独立验证。

### 独立 Worker 和真实 HTTP 接收端

`JobsHttpWorkerProcessRecoveryTests` 使用两个独立 Worker、真实数据库以及监听本机环回地址的
Kestrel 接收端。接收端将首次 POST 追加到文件并关闭文件，暂不发送响应。确认第二个 Worker
已经轮询后，测试终止第一个 Worker，并等待 30 秒租约自然到期。

第二个 Worker 接手原执行记录，尝试次数从 1 增至 2，以 `jobs.http_write_replay_blocked`
写入失败终态并清空租约。接收端日志始终只有一条提交记录。SQL Server 和 MySQL 定向用例
**2/2 通过**，失败 0、跳过 0，耗时 **2 分 09.652 秒**。Release 构建警告 0、错误 0。
本轮覆盖同机独立进程和回环 HTTP，跨节点和实际业务接收系统仍待验证。

## 本地命令

```bash
dotnet build src/Modules/Full.NET.Modules.Jobs/Full.NET.Modules.Jobs.csproj
dotnet test tests/Full.NET.UnitTests --filter "FullyQualifiedName~HttpJobArgsValidatorTests|FullyQualifiedName~SettingsSecretValueResolverTests|FullyQualifiedName~HttpSsrfGuardTests"
dotnet test tests/Full.NET.ArchitectureTests --filter "FullyQualifiedName~JobsSettingsBoundaryTests"
pnpm --dir packages/client-contracts test -- --run host-jobs settings-config-entries
```
