# Jobs Worker 可观测性

API 与 Worker 都通过 OpenTelemetry 采集 `Full.NET.Jobs` Meter。两种宿主在启动时写入失败计数
的零值，API 手动执行与 Worker 自动派发的失败都能被采集。Worker 另行采样队列积压。状态转换
指标只记录已提交的结果。若因租约失效而未更新记录，就没有终态计数。

## 指标

| 指标 | 单位 | 标签 | 语义 |
| --- | --- | --- | --- |
| `fullnet.jobs.execution.transitions` | `{execution}` | `outcome` | 已持久化的执行状态转换 |
| `fullnet.jobs.retry.scheduled` | `{execution}` | 无 | 可重试失败成功返回 `pending` 的次数 |
| `fullnet.jobs.retry.delay` | `s` | 无 | 成功返回 `pending` 时实际写入的下一次排期延迟 |
| `fullnet.jobs.retry.exhausted` | `{execution}` | 无 | 可重试失败达到总尝试次数并进入 `failed` 的次数 |
| `fullnet.jobs.backlog.executions` | `{execution}` | 无 | 全部 `pending` 执行数量，包含尚未到期的重试 |
| `fullnet.jobs.backlog.oldest_age` | `s` | 无 | 当前可领取执行中最老记录的等待秒数 |
| `fullnet.jobs.retry.due` | `{execution}` | 无 | 已到重试时间的 `pending` 执行数量 |
| `fullnet.jobs.retry.oldest_due_age` | `s` | 无 | 最早已到期重试超过到期时间的秒数 |

`outcome` 仅允许以下固定值：

- `succeeded`：执行已写入成功终态；
- `failed`：执行已写入失败终态；
- `retry_scheduled`：执行已写回待处理并设置下一次可领取时间。

禁止增加 JobKey、ExecutionId、TenantId、异常类型、异常消息、SQL 或 URL 等高基数或敏感标签。
需要定位单条执行时，应使用受权限保护的 Host 执行查询，通过 `status`、`errorMessage`、
`attemptCount` 和 `nextAttemptAtUtc` 关联排查。

## 失败通知

Webhook 走 Prometheus 的 `FullNetJobsExecutionFailed` 聚合告警，不逐条发送执行详情。参考 [Alertmanager 示例](../../deploy/observability/examples/jobs-failure-alertmanager.yaml)，仅合并子路由和接收器，保留现有默认路由。将 HTTPS 地址作为 Secret 文件挂载到示例指定的路径，启用前验证触发与恢复两种通知。

使用本仓库的 `fullnet-observability` 渲染包时，可在启用接收器后显式设置
`receiver.alertNames: [FullNetJobsExecutionFailed]`。渲染器检查规则已加载，只将匹配告警分组投递到
既有 HTTPS 接收器，默认接收仍为 discard。CA 和可选认证令牌使用既有 Secret 投影。
发布后应先确认 API 与 Worker 已接入 OTLP，并在 Prometheus 中读到 `outcome="failed"` 的
Jobs 计数序列，再验证获准接收端的触发与恢复回执。

发布测试集群使用内部 `jobs-alert-receiver` Service 和独立 PVC。Alertmanager 的 `jobs-webhook`
子路由只匹配 `FullNetJobsExecutionFailed`，CA 与 Bearer 令牌通过 `jobs-alert-receiver-client`
Secret 只读挂载。没有外部通知目标。运维可从接收器读取 `/var/lib/jobs-alerts/receipts.ndjson`，
按 `fingerprint` 核对 `firing` 和 `resolved`，上一份轮换记录为 `receipts.ndjson.1`。重新渲染
监控平台时，将现有 Service 地址及 `jobs-alert-receiver-client` 作为 `receiver` 的 URL、CA 和
认证 Secret 输入，并核对新配置的触发与恢复回执。该接收器支持现网的 `jobs-webhook` 和渲染包
生成的 `verified-webhook`，两种名称均要求合法的 JOB 失败告警和 Bearer 令牌。

测试集群接收器使用节点本地 PVC，目前由一台虚拟机承载。接收器源码见
[`jobs-failure-receiver.mjs`](../../deploy/observability/jobs-failure-receiver.mjs)，集群资源备份在
服务端 `jobs-alert-receiver-20261231T120356Z/resources.json`。当前 HTTPS 服务端证书到期时间为
2027-06-29 12:03:57 UTC。轮换时先更新客户端 Secret，使 Alertmanager 同时信任新旧 CA，再更新
服务端 Secret 并重启接收器。轮换后核对两种告警回执，再移除旧 CA。
Prometheus 与 Alertmanager 规则和路由更新按各自管理接口热加载。 [Prometheus 配置](https://prometheus.io/docs/prometheus/latest/configuration/configuration/) · [Alertmanager 管理接口](https://prometheus.io/docs/alerting/latest/management_api/)

## 告警建议

[Prometheus 规则](../../deploy/observability/prometheus-rules.yaml)中的 `FullNetJobsExecutionFailed` 按 `namespace` 和采集任务 `job` 汇总 API 和 Worker。最近 5 分钟内失败计数有增量，且条件持续 1 分钟，触发 warning。只有重试排期或取消时不会触发。

部署时确认采集到 `fullnet_jobs_execution_transitions_total{outcome="failed"}`，加载规则并在 Alertmanager 中配置接收人。API 和 Worker 启动时都会写入零增量以建立基线。首次采样前的失败或采集中断期间的失败可能漏报，逐条核查请以执行历史为准。

- `fullnet.jobs.retry.exhausted` 在观察窗口内增长时告警，并通过执行查询确认具体终态记录。
- 按部署基线观察 `failed / (succeeded + failed)` 的变化率；没有稳定业务基线前不要固化跨环境
  通用阈值。
- `retry_scheduled` 只能表示排期速率，不能代表当前积压深度。持续增长但缺少对应成功转换时，
  应结合 `backlog.executions`、`retry.due`、年龄指标和 Worker 日志排查。
- `retry.delay` 记录固定/指数退避、封顶与抖动计算后的实际秒数，只用于观察部署的排期分布；
  它不是队列等待时间，也不携带 JobKey、租户或执行标识。

`Jobs:Worker:BacklogSampleSeconds` 控制数据库快照采样周期，默认 30 秒且启动期限制为 5～3600 秒。
每次采样在 Host Context 内对 `fn_jobs_execution` 执行一次只读聚合查询；采样失败会先推进下一采样点，
不会在每个轮询周期重复施压，也不会阻断任务领取。`backlog.executions` 包含未来重试，而
`backlog.oldest_age` 只计算当前已经可领取的记录；没有可领取记录时年龄为 0。

代表性规模查询成本通过 `jobs-backlog-query` benchmark 复现，详见
[双库成本证据](../verification/jobs-backlog-query-evidence-2026-07-30.md)。10 万行计划显示 SQL Server
选择全表聚集扫描，MySQL 使用 037 索引的 `Status` 前缀后再过滤 Host 数据；在完成双库索引 A/B、
写放大和领取/终态路径回归前，不应缩短默认采样周期或声明生产性能收益。

首个固定候选 `IX_fn_jobs_execution_BacklogStatusTenant` 已完成
[双库镜像 A/B](../verification/jobs-backlog-index-ab-2026-07-30.md)，但 SQL Server 查询尾延迟和
三条写路径均未通过门禁，MySQL 优化器也未选择候选索引。该候选不得进入生产迁移；这一否定结果
同样不构成缩短默认采样周期、提高 Worker 并发或承诺生产 SLA 的依据。

## 故障语义

指标属于观测旁路。Meter 监听器或导出器异常不得反转已经提交的任务状态，也不得终止 Worker
轮询。数据库状态写入失败时，原异常仍按现有执行路径传播，且不会提前记录指标。
