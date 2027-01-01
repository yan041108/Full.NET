# Full.NET Capacity Certification Harness

联合读测报告的 `evidenceLevel` 说明单次测量覆盖范围。发生器独立通过为 `GeneratorOnly`。Prometheus 单点达标为 `SampledPeak`，`alignedTargetSamples` 与 `alignedSampleCount` 只计算全部副本时间戳一致的样本。Span 证明峰值为 `SpanPeak`，达到预设连续时长为 `ContinuousWindow`。复算不得删除或降低采集时已设置的 `minimumContinuousTargetMs`。未通过或缺证为 `Unverified`。以上均不代表混合业务、完整稳态或恢复能力通过。

k6 harness for local capacity acceptance, including local Kubernetes. A dedicated cluster and CI are optional. Define resource limits and stop conditions before starting a run; do not run against unrelated workloads.

## Rules

- Keep `Capacity-not-verified` until the required capacity scenarios actually pass. Local results are sufficient for acceptance; record hardware and tested scope and do not label them production-equivalent.
- Never treat k6 VU count as actual in-flight requests. Always record `actual active requests`.
- Run both closed-loop (stability) and open-loop (arrival / queueing / coordinated omission) models.
- Execution order gate: **2K → Soak**.
- Certify **SQL Server**, **MySQL**, **PostgreSQL**, and **Oracle** separately with the same profile set.
- Missing any required evidence checklist item ⇒ result = `Incomplete`.

## Profiles

| Profile | Target in-flight | Notes |
|---|---|---|
| `2k` | 2000 | Design target and entry gate |
| `soak` | 2000 | Long soak after the 2k gate |

## Scenarios

- `read-heavy`
- `mixed-write`
- `cache-recovery`
- `audit-logging`
- `outbox-jobs-backlog`

## Local validation only

```bash
pnpm test:load-profiles
```

This validates profile contracts. It does **not** start a load run against local Aspire/AppHost.

For a bounded two-instance cache baseline below certification scale, use the
[Native cache capacity driver](cache-capacity/README.md). Its C0/S2 curves and
failure observations retain `Capacity-not-verified`; they do not satisfy the
2K → Soak gates above.

## Local or dedicated cluster run (manual)

```bash
export FULLNET_BASE_URL=https://api.example
export FULLNET_DB_PROVIDER=SqlServer   # or MySql, PostgreSql, Oracle
export FULLNET_LOAD_PROFILE=2k
export FULLNET_LOAD_MODEL=closed_loop  # or open_loop
# Set FULLNET_READ_BEARER_TOKEN from the test account before running.
k6 run eng/load/k6/scenarios/read-heavy.js
```

`read-heavy.js` 以测试账号的有效 Bearer 令牌读取 `GET /api/v1/me`，同时校验 HTTP 200 和当前用户响应。运行前检查 `/health/ready`。脚本执行 profile 的稳态阶段，正式验收所需的预热由环境编排。开环要求 k6 内置 `dropped_iterations` 为零，有调度丢弃则阈值失败。实际在途数由应用另行采集，未采集时脚本报告 `null` / `Incomplete`。VU 和到达率是发生器配置，达到目标在途数须有应用指标证据。

`2k` 的起步配置为闭环 200 VU、开环最多 800 VU。每个 VU 同时只发出一个请求，按默认值只能验证路径和观测链路。正式读负载启用 `FULLNET_READ_REQUIRE_TARGET=1`，并根据发生器资源和预跑结果设置对应变量。

短档校准可直接运行 `read-heavy.js`，在 `2k` profile 下添加 `FULLNET_READ_CALIBRATION_SECONDS=20`。允许 5 至 120 秒，采用固定 VU 数或固定到达率，保留正式的延迟、错误率与零调度丢弃预算，结果标记 `calibrationSeconds`。校准与 `FULLNET_READ_REQUIRE_TARGET=1` 互斥，正式联合运行器和离线复算拒绝用校准结果证明 2K。2K 运行达到入口门槛后，再进入同一提供程序的四小时 `soak`。

| 模型 | 运行变量 | 含义 |
| --- | --- | --- |
| 闭环 | `FULLNET_READ_CLOSED_VUS` | 全部发生器的 VU 数 |
| 开环 | `FULLNET_READ_OPEN_RATE` | 全部发生器每秒预定启动的迭代数 |
| 开环 | `FULLNET_READ_OPEN_PREALLOCATED_VUS` | 开始前预分配的 VU 数 |
| 开环 | `FULLNET_READ_OPEN_MAX_VUS` | VU 上限 |
| 开环 | `FULLNET_READ_OPEN_RAMP_SECONDS` | 可选的 1～300 秒渐进升压，从每秒最多 100 次增至设定到达率 |

各值须为正整数，开环预分配不得超过上限。2K 目标模式会在发请求前拒绝闭环 VU 数或开环 VU 上限低于 2,000 的配置，也会拒绝 k6 生效场景与计划不一致的运行。闭环存在请求间等待，开环受实际请求处理耗时和调度能力约束，达到 VU 下限只是启动条件。k6 摘要记录 `generatorPlan`，实际在途数使用下节的应用侧证据。

HTTP/1.1 发生器可能为 VU 保留空闲的长连接。需要增加连接余量时，可在 API 启动前显式设置 `ApiServerLimits__MaxConcurrentConnections`，默认值为 4,096。该值以连接条数计，须为正整数，变更后重启 API。测量时记录实际连接上限和已建立连接数。应用动态请求仍按 `RateLimiting:MaxConcurrentInFlightRequests` 准入，零丢弃和应用在途门槛独立核对。

启用渐进升压时，同一开环执行器在达到设定到达率后继续运行 profile 定义的完整稳态时长。零调度丢弃、错误率和延迟预算覆盖全程，稳态还会单独核对错误率和延迟。联合运行器从场景起点加上升压时长确定稳态起点，应用采样和 span 复算都使用该稳态窗口。

运行前记录应用和入口的限流额度。收到 429 时按业务错误计数，并记录触发的限流边界。分布式配置中的 VU 数和到达率是各分段共同使用的总计划。

### 多账号读负载

读场景的 `failureCounts` 按 `ramp_` 和 `steady_` 分组，未配置爬坡时仅记录稳态。每次失败计入一个固定类别。状态 0 归入传输失败，200 校验失败归入响应异常，401、403 分别统计，429 按是否有 Retry-After 分开。503 仅识别数据库容量与依赖不可用两种标准问题码，其余统一归入不可用。408、504 归入超时。其他 5xx 和剩余响应各自计数。分类用于诊断，不改变错误率与在途门槛。只有采集完整并与同一测段失败总数核对一致后才可用于归因，旧回执缺字段不补零。单凭 HTTP 分类不能确定故障根因。

单账号冒烟使用 `FULLNET_READ_BEARER_TOKEN`。多账号运行可通过 `FULLNET_READ_ACCOUNTS_JSON` 注入 `[{"userId":"测试用户 UUID","bearerToken":"该用户令牌"}]` 格式的 JSON 数组。本地联合运行器也可以从 `FULLNET_READ_ACCOUNTS_FILE` 指定的 UTF-8 JSON 文件加载同一格式。相对路径以启动运行器的目录为准。三种来源只设置一种。每个用户 ID 和令牌必须唯一，且覆盖完整测段。发生器按场景迭代编号轮换账号，并校验响应的用户 ID 与所选账号相符。账号输入只在报告中留下数量。

单副本持续发出每秒 `R` 次请求、每主体每分钟限额为 `L` 时，至少需要 `ceil(60 × R / L)` 个可用账号来承担这一理论平均流量。预热占用、分段到达偏差和其他入口限额也会影响实际结果。通过环境变量传入的 JSON 仍受环境变量长度限制。大账号池可将实际凭据文件放在仓库外，由本地运行器读取。

### 核对应用侧在途数

将下列字段保存到本轮测试的 JSON 文件。时间取自实际稳态阶段，副本名单取自各 API 启动日志的 `LoggingResource` 实例 ID。`urlScheme` 使用 API 侧实际观测到的协议。用了平台 `cluster` 标签或覆盖了 `OTEL_SERVICE_NAME` 时，分别填写实际的 `cluster` 和 `job`。校验器会检查该作用域下有没有名单之外的实例。

```json
{
  "profile": "2k",
  "provider": "SqlServer",
  "model": "closed_loop",
  "startUtc": "2026-12-03T01:00:00Z",
  "endUtc": "2026-12-03T01:10:00Z",
  "urlScheme": "http",
  "apiInstances": ["<API 实例 ID 1>", "<API 实例 ID 2>"]
}
```

```bash
node eng/load/read-in-flight.mjs /tmp/fullnet-read-run.json http://127.0.0.1:9090 > /tmp/fullnet-read-in-flight.json
```

工具通过 Prometheus 即时查询 API 获取区间向量，保留应用导出的原始采样时间和原始响应。只汇总所有预期实例都出现的相同记录时间戳。单实例达到目标也可直接记录。退出码 `0` 表示采样观察到目标，`1` 表示有对齐样本但低于目标，`2` 表示证据缺失或无效。各实例时钟须同步。应用指标按 GET 和协议聚合，需隔离无关 GET 流量并记录健康探针范围。该结果只覆盖稳态窗口内的采样观测，持续时间、业务错误率、调度丢弃和完整容量门禁仍需使用对应证据判断。

PostgreSQL 和 Oracle 测量需在 API 的 OTLP 资源上绑定 `database.provider=PostgreSql` 或 `database.provider=Oracle`。标签应来自该 API 的实际数据库配置，并由同实例数据库连接指标上的 `provider`、数据库原生会话和迁移记录交叉核对。指标链路把该属性提升为 Prometheus 的 `database_provider`，span 保留原属性。提供程序缺失或不符的原始样本无法通过核验。同步保留 `fullnet_db_connection_wait_seconds` 直方图、准入队列峰值、数据库活跃会话及锁等待和容器 CPU／I/O；不要从请求延迟推算连接池等待。

### 用请求 span 核对同时在途数

当各副本的 Gauge 采样错开时，可将同一隔离测段的 ASP.NET Core 11 服务端 span 通过 Collector File Exporter 写为无压缩 OTLP NDJSON。在已有应用侧清单中增加 `clockEvidence`（时钟核对记录位置）和 `clockUncertaintyMs`（以 API 实例 ID 为键的测段内时钟误差上界，单位毫秒）。这些上界应与稳态时间窗使用同一时间基准。

```bash
node eng/load/read-span-in-flight.mjs /tmp/fullnet-read-run.json /tmp/read-traces.ndjson > /tmp/fullnet-read-span-report.json
```

脚本仅计算目标实例、协议及路由上成功返回 HTTP 200 的 GET 服务端 span。每个区间从两端按该实例的误差上界向内收缩，再限制在稳态窗口内。除峰值下界外，`totalAtTargetNs` 记录下界达到或超过目标的累计时长，`longestAtTargetNs` 记录最长一段连续达标时长。两者均为纳秒十进制字符串，证据范围缺少预期副本时为 `null`。丢失或未采集的 span 可能缩短可证明时长。

清单可选填 `minimumContinuousTargetMs`，使用不超过稳态窗口长度的正整数毫秒。开启后，以最长连续达标时长核对该门槛。多段之间有间断时各段分别计算。峰值达到目标但连续时长不足时，报告 `ContinuousTargetNotProven`。

退出码 `0` 表示在途下界及已配置的连续时长均达到目标，`1` 表示现有 span 尚未证明目标，`2` 表示证据缺失或无效。验收持续负载时，同时核对达标时长、稳态窗口和 k6 报告。开始稳态测段前可检查各实例的预热 span 已到达。保留 k6 的语义与错误率报告，并记录 Trace 采集开销和采样配置。

### 单发生器联合验收

用同一份清单指定 API 实例和指标归属，增加 API 的 `baseUrl`，运行器从本次 k6 场景时钟取得稳态起止时间。按前面的发生器配置设置令牌和对应模型的 VU 或到达率。此入口使用脚本 profile 和显式变量，不读取用户级 k6 配置或 `K6_*` 覆盖项。

```bash
node eng/load/run-read-capacity.mjs /tmp/fullnet-read-run.json http://127.0.0.1:9090 > /tmp/fullnet-read-report.json
```

报告保留 k6 退出结果和生成的指标摘要。通过 k6 门槛后，运行器才查询同一稳态窗口的 Prometheus 原始样本。退出码 `0` 表示 k6 错误率、延迟及调度门槛通过，并在应用采样中观察到了目标。退出码 `1` 区分 k6 预算失败和应用样本未观察到目标，`2` 表示证据不完整。结果仅适用于该读负载窗口，容量状态保持 `Capacity-not-verified`。分布式 TestRun 使用独立报告和应用侧校验工具。

4 小时 `soak` 可由本地运行器读取 `FULLNET_READ_SOAK_ACCOUNTS_JSON`。该环境变量包含两个独立测试账号，每项提供 `userId`、`username` 和 `password`。同一次运行只选择一种凭据来源，API 必须是 `127.0.0.1` 上的隔离测试实例。运行器在当前令牌失效前切换账号，经正常登录签发下一份令牌，让虚拟用户在重叠窗口内分批切换。密码留在运行器进程内。k6 通过受本轮密钥保护的环回入口取得短期令牌，并继续校验 `/api/v1/me` 的实际用户 ID。HTTP 延迟、错误率和请求数预算只统计读请求，开环仍要求全程零丢弃。令牌接续失败会中止，正式联合报告须含实际换发证据。账号密码仅从本地夹具注入，脚本不会写入报告或 k6 归档。

各副本的指标采样错开时，可以单独运行 k6，待 Collector 排空并写完文件后离线复算。使用同一份清单，填写 `clockEvidence` 和各 API 实例相对发生器时钟的 `clockUncertaintyMs`。在独立遥测作用域中采集，测段内仅由该发生器访问 `/api/v1/me`。

```bash
node eng/load/run-read-capacity.mjs /tmp/fullnet-read-run.json --k6-only > /tmp/fullnet-read-k6.json
node eng/load/run-read-capacity.mjs /tmp/fullnet-read-run.json --replay-spans /tmp/fullnet-read-k6.json /tmp/read-traces.ndjson > /tmp/fullnet-read-report.json
```

`--k6-only` 返回 `0` 时只表示发生器门槛通过。复算使用报告中的 k6 稳态窗口，并核对 API 入口、实例名单、数据库和遥测归属。复算返回 `0` 表示发生器、同时在途下界及已配置的连续时长门槛通过，`1` 表示至少一项门槛尚未证明，`2` 表示证据缺失、无效或范围不一致。联合报告的 `application` 保留累计与最长连续达标时长。设置 `minimumContinuousTargetMs` 时，通过 span 路径核对连续时长。Prometheus 采样命令会拒绝该配置。两步均保留 `Capacity-not-verified`。

### Kubernetes TestRun

Kubernetes TestRun 模板 `deploy/load/k6-test-run.yaml` 从 `fullnet-load` 命名空间的 `fullnet-k6-read` Secret 读取凭据。单账号使用 `bearer-token` 键，多账号使用 `accounts-json` 键。Secret 只设置一个键。打包时关闭系统环境变量导入，且只通过 `-e` 传 profile 和发生器参数。`FULLNET_READ_ACCOUNTS_FILE` 用于本地 `k6 run`。归档会打包脚本打开的文件，打包命令中应省略该文件路径和其他凭据变量。[k6 归档说明](https://grafana.com/docs/k6/latest/reference/archive/)

Kubernetes 通过 k6 archive 加载脚本、公共模块和 profile。模板启用了 2K 目标模式。归档时传入已校准的发生器配置，使用同一 profile 和负载模型。模板闭环示例如下，令牌由 Runner 在执行时读取。开环时改用对应的三个变量，并将模板中的负载模型同步改为 `open_loop`。

```bash
: "${FULLNET_READ_CLOSED_VUS:?Set the calibrated closed-loop VU budget}"
k6 archive --include-system-env-vars=false -O /tmp/fullnet-read-heavy.tar \
  -e FULLNET_LOAD_PROFILE=2k -e FULLNET_LOAD_MODEL=closed_loop \
  -e FULLNET_READ_REQUIRE_TARGET=1 -e FULLNET_READ_CLOSED_VUS="$FULLNET_READ_CLOSED_VUS" \
  eng/load/k6/scenarios/read-heavy.js
kubectl -n fullnet-load create configmap fullnet-k6-scripts --from-file=archive.tar=/tmp/fullnet-read-heavy.tar
```

缓存场景 `cache-recovery.js` 必须提供 `FULLNET_CACHE_BEARER_TOKEN`（测试账号的有效令牌），实际读取受保护的 Grid 偏好缓存。非 200、传输失败、错误载荷均计为失败。只从 k6 内置 `dropped_iterations` 读取调度丢弃数，不用 HTTP 超时替代；实际在途数必须来自应用采集，缺失时保持 null/Incomplete。脚本自身不注入 Redis 故障，也不执行批量失效；这些操作、恢复时间、数据库放大与双节点陈旧窗口必须由隔离实验另行留证。

Certification evidence template: `docs/verification/high-concurrency-capacity-certification-template.md`.

## 本地容量验收 checklist（未执行）

下列项可在本地进程、隔离容器或 kind 集群完成并归档，不要求专用生产等价环境；Scope B/C Kafka 集成测试、本地 k6 profile 校验仍不等于完成容量实测。全部验收遵守 [开发质量 §11](../../rules/development-quality.md#11-测试与验证)。

- [ ] Data Protection Key Ring 多实例共享与轮换演练
- [ ] 全局限流 / 租户限流与 Files 多实例一致性
- [ ] 1 / 2 / 4 / 8 实例模块化单体矩阵（读重、混合写、缓存恢复、审计、Outbox/Jobs 积压）
- [ ] SQL Server、MySQL、PostgreSQL 和 Oracle 分别完成 2K→Soak 门禁
- [ ] 滚动升级、连接耗尽、Broker/DB 故障注入与恢复对账
- [ ] 运维 Runbook 与告警阈值在本地验收环境实测

当前状态：**未执行**；所有对外表述保持 `Capacity-not-verified`。

### 隔离混合读写

`mixed-write.js` 仅可对隔离测试环境和可丢弃的 Host 账号执行。它会覆盖账号的 `identity.users` 列配置。将 `FULLNET_BASE_URL` 与 `FULLNET_MIXED_ISOLATED_ORIGIN` 都显式设置为同一隔离源地址（无路径）。使用测试环境注入的 `FULLNET_MIXED_ACCOUNTS_JSON`，每个 VU 独占一个不同的 `userId` 和 `bearerToken`。大量账号可改用从 `FULLNET_MIXED_ACCOUNTS_PART_1` 开始连续编号的环境变量，每批为非空同格式 JSON 数组，不能混用两种来源。注入前检查运行环境单个变量和全部变量的容量，禁止在命令行、构建日志或归档中写入账号材料。账号须能读取仪表盘、待办及未读数，读写自己的表格偏好。令牌有效期覆盖测段，不输出凭据或响应正文。可用 `FULLNET_MIXED_VUS` 指定闭环 VU 数或开环 VU 上限。开环到达率仍取自 profile，低负载校准请使用闭环。

稳态每 20 次操作包含当前用户 4、偏好读取 6、仪表盘 3、版本化偏好写入 3、工作流待办 2、通知未读数 2。每个 VU 额外的首次身份和版本读取标记为 verify 和 prime。拒绝重定向、身份不符、响应结构错误、旧版本和写入冲突。脚本只覆盖此组合，文件上传、资金、故障与恢复需独立场景。外部编排负责预热、资源停止线和应用侧在途采集。未取得这些证据时保持 `Capacity-not-verified`。

审计和后台场景沿用上述隔离源、账号和 VU 配置。使用 `audit-logging.js` 交替执行当前用户读取和表格偏好写入，在应用侧独立核对 B1 落库、B2 计数、队列等待和丢弃。使用 `outbox-jobs-backlog.js` 时额外设置正整数 `FULLNET_OUTBOX_MAX_ITERATIONS`，每十次迭代读取一次 Host 作业健康，其他迭代向已核验的本人发送隔离站内信，触发真实的事务 Outbox。账号还须具备相应读取和发送权限。不接外部渠道。设置上限前应按测试库空间、事务日志与回收预算计算，达到上限即中止。作业积压须由环境预置，实际领取、消费、重复副作用和恢复时长以独立记录为准。仅收到 201 或健康响应不能证明后台处理成功。
