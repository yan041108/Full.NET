# 2026-12-22 在途目标调整为 2000 与接入优化

- 分支：`main`
- HEAD：`e550de67212e050adc3fda762e80aef8436e7c18`
- 工作区：脏工作区，任务快照 `inflight-2000-optimize-20261222`
- 容量状态：继续 `Capacity-not-verified`

## 目标变更

项目所有者将开发设计目标从 1 万同时在途调整为 2000 同时在途。现行 ADR、规格、规则、负载剖面和认证模板改为 2K → Soak，Soak 目标同为 2000。5K/10K 不再作为必过台阶。历史验证记录保留当时的 10K/5K 事实。

## 优化范围

2026-12-22 上午的 SQL Server 闭环 2K 入口失败，1,272,777 次失败为连接拒绝，覆盖整个 10 分钟窗口。当时 Host.Api 未设置 Kestrel 并发上限，套接字积压为默认 512，低于 2000 目标。

本轮只改接入与过载保护，不改 `/api/v1/me` SQL，不缓存认证结果，不打开 CDC 切流，不提高 Outbox/Jobs 默认并发，B2 采样档保持 XL。

- Kestrel `MaxConcurrentConnections=4096`，`MaxConcurrentUpgradedConnections=2048`
- `SocketTransportOptions.Backlog=4096`
- 单实例动态请求在途上限 `RateLimiting:MaxConcurrentInFlightRequests=2000`；`/health*` 不占该额度；超限返回 429
- 生产默认每主体每分钟 1200 次限额保持不变

## 验证

| 命令 | 结果 |
|---|---|
| `pnpm test:load-profiles` | 38 通过，0 失败 |
| `node --test tests/performance/read-capacity-run.test.mjs tests/templates/created-app.test.mjs tests/deployment/helm-runtime-config.test.mjs` | 27 通过，0 失败 |
| `node --test tests/deployment/helm-contract.test.mjs` | 25 通过，0 失败 |
| `pnpm test:skills` | 通过 |
| `pnpm test:aot:analyzers` | Host.Api 分析 0 警告 / 0 错误 |
| 聚焦单元 `Full.NET.UnitTests.Hosting.ApiServerLimitsAndInFlightRateLimitTests` | 发现 4，通过 4，失败 0，跳过 0 |

## SQL Server 闭环 2K 复测

复测使用与上午入口相同的单副本 Release JIT API、隔离测量库、闭环 2000 VU、稳态 10 分钟和单管理员令牌。夹具把每主体每分钟限额调到 1,000,000，访问令牌有效期调到 60 分钟。VU 数不当作真实在途。

复测开始前可用物理内存约 7.42 GiB，k6 运行中约 4.41 GiB。复用库容器之外，`codex-bet-cdc-6761498dc55d` 与 `codex-game-statistics-5c7229b4de-sql` 仍在运行，未停止。未使用宿主 1433、1521、6379。

`node eng/load/run-read-capacity.mjs` 结果为 `LoadBudgetFailed`，k6 退出码 99。请求 1,618,447 次，约 2,687.2 次/秒。`http_req_failed` 与 `fullnet_http_error_rate` 均为 0.4828，未达到 `rate<0.01`。失败 781,309 次，其中连接拒绝 779,918 次，429 计数 0。`http_req_duration` 的 P50/P95/P99 为 31.06 / 180.58 / 323.07 ms，延迟阈值通过。成功响应 `http_req_duration{expected_response:true}` 的 P50/P95/P99 为 98.41 / 220.64 / 428.90 ms。因发生器门槛失败，联合入口没有查询稳态窗口的 Prometheus 在途样本。

本轮是同机单副本入口复测，不是容量认证。入口失败后未跑 MySQL、开环或 Soak。CDC 正式切流保持关闭。紧凑证据见 [`sqlserver-closed-loop-read-heavy.json`](evidence/2026-12-22-inflight-2000/sqlserver-closed-loop-read-heavy.json)。原始输出在 `%TEMP%/fullnet-2k-sql-remeasure-EcsSWw/evidence.json`。测量库、API 进程和本轮观测容器已回收。复用库容器仍在运行。

上午失败入口的原始事实仍见 [`2026-12-21` 整改记录](2026-12-21-arch-perf-remediation.md) 与 [`2026-12-22` 上午证据](evidence/2026-12-22-arch-perf-2k/sqlserver-closed-loop-read-heavy.json)。两轮环境并不相同，不能据此宣称容量认证或生产等价能力。

## 未验证项

- 2K 入口仍未通过；MySQL、开环、真实在途和 Soak 未跑。
- 官方 Architecture 全套件、全量 Unit / Integration / 浏览器 E2E。
- 与 HEAD 同环境的 JWT 对照。
- CDC 正式切流。
