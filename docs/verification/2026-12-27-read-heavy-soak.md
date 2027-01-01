# 双库读重 Soak 续验

工作区为 `E:\wwwroot\github\Full.NET` 的 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。沿用此前双库官方 2K 闭环与开环的采样证据。本轮推进官方 `soak` 的读重场景，保留原有四小时稳态和延迟、错误率门槛。容量保持 `Capacity-not-verified`，CDC 切流关闭。[双库闭环](2026-12-27-dual-provider-inflight-2k.md) · [双库开环](2026-12-27-dual-provider-open-loop-2k.md)

## 令牌续接验证

API 的访问令牌配置上限为 60 分钟，固定令牌无法覆盖四小时。负载运行器在两个隔离账号之间交替执行正常登录，令牌有效期重叠时分散虚拟用户的换发请求。每次 `/api/v1/me` 仍核对实际用户 ID。读请求按标签核对原有 HTTP 预算，签发入口的流量单独计量。应用的会话策略和令牌有效期校验维持原样。

```powershell
node --test tests/performance/read-heavy-scenario.test.mjs tests/performance/read-capacity-run.test.mjs
node eng/load/validate-profiles.mjs
$run = Join-Path $env:TEMP 'fullnet-read-soak-20261227'
& (Join-Path $run 'verify-read-soak.ps1') -Provider SqlServer -Mode K6Probe
& (Join-Path $run 'verify-read-soak.ps1') -Provider MySql -Mode K6Probe
```

聚焦测试 21 项通过，profile 校验通过。Host.Api 与 Host.Migrator 的 .NET 11 Release 构建均为零警告、零错误。Migrator 的首次并行构建因 MSBuild 子节点提前退出而失败，单节点重试通过。

Windows 主机为 i9-14900K、32 个逻辑处理器及约 64 GiB 内存。使用 Windows k6 `1.8.3`、隔离 SQL Server Developer `16.0.4135.4` 和 MySQL Community `8.0.46`。容器通过随机高位环回端口连接，每轮新建库、迁移并播种 Development。MySQL 初诊因开启 binlog 时创建迁移触发器需要额外权限而失败，续验在独立测试容器中禁用 binlog。真实 k6 诊断使用单独的 70 秒输入副本、8 VU 和 1 分钟令牌。官方 `soak.json` 保持不变。

| 提供程序 | 读请求数 | 签发次数 | 运行器结果 |
| --- | ---: | ---: | --- |
| SQL Server | 46,605 | 2 | `LoadBudgetsMet`，退出 0 |
| MySQL | 43,662 | 2 | `LoadBudgetsMet`，退出 0 |

这两轮覆盖真实登录、令牌续接及读请求预算，四小时稳态与正式应用在途门禁仍需正式报告。原始报告和退出码保存在系统临时目录 `fullnet-read-soak-20261227` 下的 `sqlserver-k6probe-232319` 和 `mysql-k6probe-232504`，相关数据库容器已清理。

## 资源校准

SQL Server 的 6 核容器在 2,300 VU 的短窗口完成 618,863 次请求，约 8,817 次/秒。P50/P95/P99 为 258.75/356.06/1,303.20 ms，HTTP 和业务错误率各为 0.694%，日志记录 4,295 次连接拒绝。2,150 VU 的 P50/P95/P99 为 240.28/300.16/345.39 ms，P50 仍超标。两次入口均返回 `LoadBudgetFailed`。容器 CPU 点样为 603.46%，工作集为 1.802 GiB，后续使用 12 核配额复核。原始校准报告位于 `sqlserver-soak-232911`。

MySQL 的 6 核容器在 2,400 VU 的短窗口完成 530,298 次请求，约 7,544 次/秒。P50/P95/P99 为 296.89/383.11/423.10 ms，HTTP 和业务错误率各为 0.841%。2,250 VU 的 P50/P95/P99 为 282.68/355.94/390.51 ms。两次均因 P50 超标返回 `LoadBudgetFailed`。容器 CPU 点样为 600.38%，工作集为 925.7 MiB，后续使用 12 核配额复核。原始校准报告位于 `mysql-soak-233216`。

SQL Server 改为 12 核后，2,300 VU 的短窗口仍因 P99 超标退出。2,150 VU 的后续短窗口完成 817,828 次请求，P50/P95/P99 为 176.69/264.37/308.80 ms，HTTP 和业务错误率各为 0.335%，应用在途峰值 2,140。该短窗口返回 `SampledTargetAndLoadBudgetsMet`，用于选择正式 VU 数。原始记录位于 `sqlserver-soak-233558`。

MySQL 改为 12 核后的 2,400 VU、2,250 VU 短窗口均返回 `LoadBudgetFailed`，P50 分别为 278.33 ms 和 252.29 ms。2,400 VU 的 HTTP 错误率为 1.070%，2,250 VU 为 0.440%。因发生器预算未通过，两轮均未查询对应窗口的应用在途数据，MySQL 正式四小时窗口未启动。原始校准报告位于 `mysql-soak-001403`。

## 正式窗口与环境阻塞

```powershell
& (Join-Path $run 'verify-read-soak-cpu12.ps1') -Provider SqlServer -Mode Soak -Vus 2300
& (Join-Path $run 'verify-read-soak-cpu12.ps1') -Provider MySql -Mode Soak -Vus 2400
& (Join-Path $run 'verify-read-soak-linux.ps1') -Provider SqlServer -PreflightOnly
```

校准通过后，SQL Server 用 2,150 VU 通过 `node eng/load/run-read-capacity.mjs` 启动官方四小时闭环窗口。测前 `127.0.0.1:18080` 单副本就绪返回 200，可用物理内存 23.98 GiB。发生器于 `2026-12-27T15:38:59Z` 起跑，约 35 分钟后主机可用内存降至 4.08 GiB，触发 5 GiB 资源停止线。k6 工作集采样峰值为 4.26 GiB，报告为 `Incomplete`，无完整发生器摘要及正式应用在途结论。正式进程、临时容器和测量库均已清理。`official.log`、`official.err.log` 和 `host-samples.ndjson` 位于 `sqlserver-soak-233558`。

同一隔离容器网络的候选已备好 Linux Node 和相同版本的 k6。2026-12-28 00:23 的主机预检只有 4.10 GiB 可用物理内存，共享 Docker 引擎同时有 7 个其他验证容器在运行。候选只执行只读预检，未启动测量。原始预检位于系统临时目录中的 `linux-preflight-retry.log`。

双库此前的官方 2K 闭环和开环采样结论继续有效。本轮的两库四小时读重 Soak、持续 2,000 在途、完整容量清单、现场 7 项及真实邮件和支付渠道仍未验证。容量保持 `Capacity-not-verified`，CDC 切流关闭。

## 2026-12-28 Linux 隔离诊断

```powershell
& (Join-Path $run 'verify-read-soak-linux.ps1') -Provider SqlServer -Mode Probe
& (Join-Path $run 'verify-read-soak-linux.ps1') -Provider MySql -Mode Probe
node --test tests/performance/read-heavy-scenario.test.mjs tests/performance/read-capacity-run.test.mjs
node eng/load/validate-profiles.mjs
```

SQL Server 从空库完成迁移和 Development 播种，Linux JIT API 通过就绪检查，k6 随后开始 8 VU 短测。同期共享 Docker 引擎启动了其他验证容器，宿主可用内存从 12.63 GiB 降到 4.09 GiB。短测按停止线退出，未生成 k6 摘要。MySQL 预检在 4.09 GiB 时阻塞，未启动测量。临时容器和内部网络均已清理，宿主端口未发布。原始记录分别位于 `fullnet-linux-read-89780f64a1` 和 `fullnet-linux-read-40f6c178c3`。

k6 `1.8.3` 的 Trend 接收器在内存中保留逐条采样。此前 SQL Server 的 35 分钟正式窗口中，k6 工作集峰值为 4.26 GiB，宿主资源下降还受到共享 Docker 负载影响。Linux 短测没有建立四小时发生器内存上界。 [k6 Trend 接收器源码](https://github.com/grafana/k6/blob/v1.8.3/metrics/sink.go#L101-L135)

修正动态加入的 VU 在首轮令牌换发时间后仍可能复用 setup 令牌的问题。更新后的聚焦回归 21 项通过，profile 校验通过。四小时正式 Soak 状态仍待验证。

## k6 本地摘要内存对照

在同一 `grafana/k6:2.1.0` 镜像、2 核和 512 MiB 限额的隔离容器内，分别用默认配置和 `--features native-histograms` 执行相同的 600 万条 Trend 样本。两个容器均以 `--network none` 启动，运行 `k6 run --no-usage-report --address= --quiet --summary-trend-stats 'count,avg,p(50),p(95),p(99)'`。两轮均退出 0，样本数及 P50/P95/P99 均一致，容器 `memory.peak` 的观测峰值分别为 196.18 和 193.59 MiB。这里使用确定性合成输入，仅验证 k6 本地摘要的行为。原始数据位于系统临时目录 `fullnet-read-soak-20261227/k6-trend-retention`。

该开关作用于 Prometheus 远程写入，本地阈值引擎仍调用会逐条保留值的 `TrendSink`。核对的 `2.4.0` 版本也保留该实现。前次真实读场景摘要包含 10 条随请求和迭代增长的 Trend 序列。按 SQL Server 短校准的请求数线性外推四小时，预计约 1.68 亿次请求。若每条序列每请求保留一个 8 字节值，仅样本值约 12.53 GiB。这个估算未计入分配余量、GC、API、数据库或采集器，实际四小时资源消耗待测。 [k6 功能实现](https://github.com/grafana/k6/pull/6056/files) · [k6 2.4.0 Trend 接收器](https://github.com/grafana/k6/blob/v2.4.0/metrics/sink.go#L106-L135)

复测预检时宿主可用物理内存约 7.2 GiB，共享 Docker 实例仍在运行，双库正式窗口在本轮均未启动。已有 2K 采样结论继续有效，两库四小时 Soak 和完整容量清单待验证。容量保持 `Capacity-not-verified`，CDC 切流关闭。

## k6 仅保留门槛 Trend 的候选

从 Go 模块校验服务核验 k6 `v1.8.3`，提交 `58bbfd8e48a379371a3a23fb37f36d19eb61862e`。使用 Go `1.26.11` 构建本地 Linux amd64 候选。在同一候选二进制上切换 `FULLNET_K6_THRESHOLD_TRENDS_ONLY`。开启时，只在本地阈值引擎为配置门槛的 Trend 保留逐条样本。带标签的子指标独立保留，P50、P95、P99 继续由原 k6 算法计算。Counter、Rate 和场景时钟继续采集。对照固定使用 k6 1.8 的 `legacy` 摘要输出。

```powershell
$candidate = Join-Path $run 'k6-threshold-trends'
& (Join-Path $candidate 'run-differential.ps1')
docker --context desktop-linux run --rm --pull never --network none --cpus 2 --memory 512m `
  --mount "type=bind,source=$candidate,target=/probe" node:24.20.0-alpine node /probe/check-official-runner.mjs
& (Join-Path $run 'verify-read-soak-linux-k6-candidate.ps1') -Provider SqlServer -Mode Soak -PreflightOnly
& (Join-Path $run 'verify-read-soak-linux-k6-candidate.ps1') -Provider MySql -Mode Soak -PreflightOnly
```

`go test -p 2 ./internal/metrics/engine ./metrics` 通过。对照的成功案例各采集 1,440,000 个有门槛的延迟样本，P50/P95/P99 均为 134.5/247/257，退出码均为 0。过滤前后的容器内存峰值为 314.27 和 89.02 MiB。边界案例的 P50 恰为 200，原门槛 `p(50)<200` 在两轮均实际拒绝，退出码均为 99。原始记录保存在 `paired-results.json` 和 `final-report-*.log`。

官方 Node 入口使用独立的 65 秒 profile 副本和本地测试服务，以 8 VU 完成 48,472 次读请求、3 次令牌签发，返回 `LoadBudgetsMet`，Node 与 k6 均退出 0。该诊断验证入口的摘要、门槛和令牌续接契约。数据库正式窗口未执行，四小时资源消耗及应用在途门槛仍待测。候选补丁和构建命令保存在 `ingester.patch` 与 `build.sh`，二进制 SHA-256 为 `28c69c0b467c40831e3b7fcd3a8451c029605e9d1123c708beec2dd38ebdef49`。

候选接入双库隔离脚本后，预检分别记录可用物理内存 4.06 和 4.09 GiB。共享 Docker 当时有 13 个运行中的容器，未启动双库正式窗口。候选诊断容器已清理。

## 候选发生器的真实双库短测

```powershell
& (Join-Path $run 'verify-read-soak-reused-database-probe.ps1') -Provider SqlServer
& (Join-Path $run 'verify-read-soak-reused-database-probe.ps1') -Provider MySql
```

复用 `fullnet-it-mssql` 和 `fullnet-it-mysql` 两个测试夹具，各建一个独立空库，经 Linux Release JIT Migrator 迁移并播种 Development。API 和候选 k6 共用临时容器的环回网络，API 无宿主端口发布。两轮均使用此前冻结的 Host.Api 和 Host.Migrator 产物，SHA-256 与 `formal-input-hashes.json` 一致。采用单独的 70 秒输入副本、8 VU 和 1 分钟访问令牌。

| 提供程序 | 读请求 | 令牌签发 | P50 / P95 / P99（ms） | 官方入口与 k6 |
| --- | ---: | ---: | --- | --- |
| SQL Server | 46,031 | 2 | 1.33 / 2.85 / 4.22 | `LoadBudgetsMet`，均退出 0 |
| MySQL | 45,552 | 2 | 1.52 / 2.72 / 3.98 | `LoadBudgetsMet`，均退出 0 |

首次运行的 PowerShell 适配脚本遗漏了连接字符串中的密码。修复序列化后，两库的真实迁移、令牌续接和读请求预算均通过。复测的外层脚本在读取尚未关闭的日志文件时退出，原始 `short.json` 和驱动日志均记录官方入口与 k6 退出 0，两个临时数据库和 API 容器的清理均为退出 0。已修正外层脚本的文件关闭顺序。正式证据范围仍为 70 秒功能短测。原始记录位于 `fullnet-linux-read-b4b610451f` 和 `fullnet-linux-read-338ffe838c`。

## 候选发生器的 2,000 在途校准

```powershell
$launcher = Join-Path $run 'verify-read-soak-linux-k6-candidate.ps1'
$lockRunner = Join-Path $run 'run-capacity-with-heavy-lock.mjs'
node $lockRunner $launcher SqlServer Calibration 2150
node $lockRunner $launcher MySql Calibration 2400
```

校准通过仓库工作区锁和同机重型验证锁准入。隔离网络上按提供程序启动独立数据库、迁移并播种 Development，使用单副本 Linux Release JIT API 和 VictoriaMetrics。使用官方入口的 70 秒校准输入，应用在途目标保持 2,000。只有通过发生器预算的窗口才查询原始应用样本。

| 提供程序 | VU | 请求数 | P50 / P95 / P99（ms） | 结果 | 达到 2,000 的应用样本 |
| --- | ---: | ---: | --- | --- | --- |
| SQL Server | 2,150 | 845,472 | 57.34 / 446.02 / 1,420.39 | `LoadBudgetFailed`，k6 退出 99 | 未查询 |
| SQL Server | 2,050 | 977,150 | 59.46 / 370.67 / 455.47 | `TargetNotObserved`，峰值 1,871 | 0 / 68 |
| SQL Server | 2,300 | 987,150 | 64.73 / 417.42 / 541.75 | `SampledTargetAndLoadBudgetsMet`，峰值 2,055 | 3 / 68 |

SQL Server 三轮的 HTTP 和业务错误率均为零，校准期间最低采样可用物理内存为 7.47 GiB。临时容器和独立网络均已删除，原始报告位于 `fullnet-linux-read-60edde4ae6`。MySQL 首次校准在 7.54 GiB 可用内存时触发预检停止线，未启动测量。

共享构建释放锁后，MySQL 重新准入并完成校准。

| VU | 请求数 | P50 / P95 / P99（ms） | 结果 | 达到 2,000 的应用样本 |
| ---: | ---: | --- | --- | --- |
| 2,250 | 944,051 | 133.84 / 239.92 / 293.14 | `TargetNotObserved`，峰值 1,251 | 0 / 67 |
| 2,400 | 927,216 | 145.15 / 272.46 / 361.55 | `TargetNotObserved`，峰值 1,891 | 0 / 68 |
| 2,550 | 824,307 | 178.57 / 330.94 / 424.87 | `SampledTargetAndLoadBudgetsMet`，峰值 2,251 | 1 / 67 |

三轮 k6 均退出 0，原始报告位于 `fullnet-linux-read-dced2ddb7f`，测量容器和独立网络均已删除。SQL Server 与 MySQL 分别选择 2,300 和 2,550 VU 作为正式四小时窗口的起点档位。

## 当前源码的正式复测

首次重建的 Host.Api 和 Host.Migrator 均成功，构建前后的源码指纹有差异，该次产物未进入正式测量。增量重建两项目均为零警告、零错误，前后源码指纹一致。Git 基线为 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，已跟踪输入差异的 SHA-256 为 `f2dd4e9a6e562f44c13383c0deb5d98a047d327cbde3f5c12e702b706e38c4e2`。完整输入和构建产物指纹保存在 `formal-20261228-source-after-retry.json` 与 `formal-20261228-sqlserver-binary-provenance.json`。

```powershell
node (Join-Path $run 'build-current-soak-hosts.mjs') $run retry
$env:FULLNET_SOAK_BUILD_ROOT = Join-Path $run 'formal-build-20261228'
$formalLauncher = Join-Path $run 'verify-read-soak-linux-k6-formal.ps1'
node $lockRunner $formalLauncher SqlServer Soak 2300
node $lockRunner $formalLauncher MySql Soak 2550
```

SQL Server 使用新 Release 产物启动隔离网络，2,300 VU 起跑校准返回 `SampledTargetAndLoadBudgetsMet`，应用在途峰值 2,131。官方四小时读重窗口于 `2026-12-27T17:56:36Z` 启动，原始记录目录为 `fullnet-linux-read-cee27e88fd`。容量保持 `Capacity-not-verified`，CDC 切流关闭。

### 本轮按半小时收口

按项目所有者要求，沿用 SQL Server 已运行的窗口。k6 场景从 `2026-12-27T17:56:37.448Z` 开始，在 `2026-12-27T18:29:53.814Z` 收到一次 `SIGINT`，实际运行 33 分 16 秒。2,300 VU 共完成 30,705,923 次读请求，P50 / P95 / P99 分别为 43.52 / 419.71 / 501.39 ms。HTTP 失败率和业务错误率均为 0%。本轮达到半小时运行时长，原始 k6 摘要中读请求计数、延迟和错误率的全部门槛均为通过。

原四小时计划因主动停止返回 `Incomplete`，k6 退出 105，官方 Node 入口退出 2。本窗口未采集应用在途证据，峰值 2,131 来自同一部署的起跑校准。MySQL 队列在启动测量前取消，本轮未执行 MySQL 半小时窗口，也未重新压测。SQL Server 隔离 API、数据库、采集器及网络已清理。原始摘要与停止记录保存在本轮临时目录的 `official.json` 和 `user-requested-stop.log`。

## MySQL 首次半小时窗口因宿主内存中止

```powershell
pnpm test:task:start -- read-heavy-soak-mysql-30m
node (Join-Path $run 'build-current-soak-hosts.mjs') $run mysql30m
$env:FULLNET_SOAK_BUILD_ROOT = Join-Path $run 'formal-build-20261228'
$launcher = Join-Path $run 'verify-read-soak-linux-mysql-30m.ps1'
node $lockRunner $launcher MySql Soak 2550
```

Host.Api、Host.Migrator 的 Release 重建均为零警告、零错误，构建前后源码指纹一致。输入及产物指纹分别记录在 `formal-20261228-source-after-mysql30m.json` 与 `mysql30m-binary-provenance.json`。沿用官方 `node eng/load/run-read-capacity.mjs` 和候选 k6，仅将临时 profile 副本的稳态改为 30 分钟。Linux 单副本 API 和隔离 MySQL 8.0 复用 i9-14900K、63.69 GiB 物理内存的开发机。测试 API 未发布宿主端口，登录令牌寿命配置为 30 分钟，以便在测量窗口内覆盖正常换发。

预检记录宿主可用内存 13.68 GiB、TIME_WAIT 369、宿主 18080 无监听。MySQL 独立空库迁移与 Development 播种退出 0，API 就绪后在 `2026-12-27T18:42:22.156Z` 启动 2,550 VU 的闭环验证。约 7 分 1 秒后宿主可用内存降至 4.74 GiB，触发 5 GiB 保护线，外层入口退出 1。停机前最后一次容器采样中，k6 与驱动的工作集为 1.324 GiB。同期 Docker 启动了独立的 PostgreSQL、Oracle 等验证容器，Oracle 启动后的宿主内存样本从 10.59 GiB 降到 5.84 GiB。记录支持共享资源争用，未测定各进程的内存贡献。

半小时窗口未完成，`official.json` 为空，延迟、错误率、令牌换发与同一窗口应用在途均未验证。此前 MySQL 70 秒校准的 2,251 在途峰值仍只证明对应短窗口。测量容器、临时库、采集器及网络已清理。原始记录位于 `fullnet-mysql-30m-fcf6cb0b47`，包括 `host-samples.ndjson`、`container-samples.ndjson`、`docker-container-events.log` 和 `driver.log`。本轮未重跑两库，容量保持 `Capacity-not-verified`，CDC 切流关闭。

## MySQL 错峰复测与共享资源阻塞

首次排查连续约 5 分钟采样 19 次，宿主可用内存为 5.02–11.97 GiB，每次均有 4–6 个其他容器运行。未启动负载。后续其他任务退出，宿主可用内存恢复到 28.97 GiB。以 `desktop-linux` 上下文执行 `pnpm run doctor --profile backend` 通过。新版源码的两项 Release 构建均为零警告、零错误。以 `formal-20261228-source-after-mysql30m-recovery.json`、`mysql30m-recovery-binary-provenance.json` 核对输入和产物，已跟踪输入差异的 SHA-256 为 `fe12651b0dce445946b1b47b5ef537795e581afb3178924e942bf834df918e01`。

```powershell
pnpm test:task:start -- read-heavy-soak-mysql-30m-recovery
node (Join-Path $run 'build-current-soak-hosts.mjs') $run mysql30m-recovery
$env:FULLNET_SOAK_BUILD_ROOT = Join-Path $run 'formal-build-20261228'
$launcher = Join-Path $run 'verify-read-soak-linux-mysql-30m-recovery.ps1'
node $lockRunner $launcher MySql Soak 2550
```

重型锁内复核源码及产物指纹。连续 93 秒未观测到其他测试容器，准入时宿主可用内存 25.57 GiB，TIME_WAIT 233，宿主 18080 无监听。迁移、播种和 API 就绪通过。官方入口继续使用同一 30 分钟 profile 副本及 2,550 VU，于 `2026-12-27T22:55:12.420Z` 启动。

起跑后 26 分 24 秒，宿主可用内存由前一采样的 9.18 GiB 降至 3.04 GiB，再次触发 5 GiB 保护线，外层入口退出 1。前一采样观测到 3 个其他容器，本窗口最多观测到 4 个。Docker 事件记录保护停止前启动了 Oracle、TiDB 与 OceanBase 验证容器。停机前最后一次测量容器采样中，k6 与驱动工作集为 1.561 GiB。启动时的空闲窗口无法排除运行时重叠，共享宿主资源仍是阻塞。

`official.json` 为空，半小时的延迟、错误率与同窗口 2,000 应用在途仍未验证。测量容器、临时库、采集器及网络均已清理。原始记录位于 `fullnet-mysql-30m-ccdb746a56`，另有 `mysql30m-quiet-window.ndjson` 与 `mysql30m-recovery-quiet-window.ndjson` 记录准入采样。SQL Server 本轮未重跑，容量保持 `Capacity-not-verified`，CDC 切流关闭。

## 同机验收入口协调

`node scripts/testing/run-integration-shard.mjs <分片>` 现从冻结宿主到子进程关闭、宿主复核和报告读取都持有同机重型锁。`pnpm test:aot:worker:analyzers` 现通过同一资源池申请构建名额，AOT 分析和恢复 JIT 产物共用名额。保留原有分片选择、分析参数和失败退出码。

`node --test tests/testing/verification-resource-admission.test.mjs tests/testing/test-run-context.test.mjs` 通过，覆盖持锁时两个官方入口排队、分片子进程关闭前持锁、分析失败后恢复 JIT 产物和资源释放。另一次 TRX 及分片检查发现当前工作区矩阵的主分片最小数合计 2,353，全量门槛 2,349，断言失败。分片矩阵不在本次改动中。

直接执行的 `dotnet <Integration 程序集>` 仍可绕开共享资源池。检查时仍存在其他容器和构建活动，未取得可靠的半小时隔离窗口。本轮只验证了调度，未再次启动 MySQL 或 SQL Server 压测。

后续增加 `--assembly ... --filter ...` 入口，现有定向程序集可以携带原筛选条件和测试参数进入同一重型队列。下列真实程序集命令退出 0，发现一个用例，仅执行发现。调度与参数聚焦测试共 16 项通过。

```powershell
node scripts/testing/run-integration-shard.mjs --assembly tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter 'FullyQualifiedName~TiDb_outbox_recovers_after_sql_node_stop' --list-tests --no-ansi --progress off
node --test tests/testing/verification-resource-admission.test.mjs tests/testing/test-run-context.test.mjs
```

诊断期间仍观测到独立的 PostgreSQL、Oracle 和 OceanBase 验证容器启动。既有直接执行的进程不受新入口影响。未启动新的半小时压测。

## 持锁预留窗口的复核

```powershell
pnpm test:task:start -- mysql30m-coordinated-window
node (Join-Path $run 'build-current-soak-hosts.mjs') $run mysql30m-window
$env:FULLNET_SOAK_BUILD_ROOT = Join-Path $run 'formal-build-20261228'
$launcher = Join-Path $run 'verify-read-soak-linux-mysql-30m-window.ps1'
node $lockRunner $launcher MySql Soak 2550
```

当前源码的 Host.Api 与 Host.Migrator Release 构建均为零警告、零错误。取得同机重型锁后核对源码和产物指纹，通过；已跟踪输入差异 SHA-256 为 `2bca0472c0201d69600ed6e4bd6da2bf6152fd71cb92c0868621890d465c7b6f`。

在持锁期间进行 24 次准入采样，宿主可用物理内存为 18.07–23.41 GiB，最长连续空闲 61 秒。Windows 进程记录显示，OceanBase 节点故障恢复和 Workflow 设计器浏览器用例在重型锁持有期间由 PowerShell 直接运行 Integration 程序集。最多同时观测到 2 个直接运行的 Integration 进程和 4 个其他容器。

受控入口等待约 6 分钟后退出 1，并释放资源锁。未创建测量数据库、API 或 k6 容器，未重新压测两库。原始采样位于 `fullnet-mysql-30m-98e3bedcd6/locked-admission.ndjson`。MySQL 半小时的负载预算与同窗口应用在途仍未验证。

首轮超时的临时脚本清理误将容器名称当成驱动进程，覆盖了退出原因。已分离变量并核对进程类型。在隔离资源锁中模拟准入超时，确认返回预期原因且跳过未启动的驱动清理。模拟未启动数据库或负载。

## 独立 Hyper-V 来宾准备

在系统临时目录 `fullnet-mysql-hyperv-20261228` 创建本任务专用 Ubuntu 24.04 来宾，使用固定内存和独立 Docker 引擎。Ubuntu VHD 按发布的 SHA-256 校验通过。Azure 镜像默认仅查找 Azure 元数据，首次启动未接收本地 SSH 配置。只在任务来宾的虚拟磁盘内改用 NoCloud，随后验证了预先固定的 SSH 主机密钥。实测启动配置为 28 vCPU、10 GiB 固定内存。[Ubuntu 云镜像](https://cloud-images.ubuntu.com/releases/noble/release-20261213/) · [NoCloud 配置](https://docs.cloud-init.io/en/latest/reference/datasources/nocloud.html)

来宾启动后 Windows 可用内存一度降到 3.98 GiB，触发保护关机。后续以 4 vCPU、3 GiB 固定内存完成环境准备。来宾 Docker Engine 29.1.3 实际导入 MySQL 8.0、.NET SDK 11.0.100、VictoriaMetrics v1.159.0 和既有读重驱动镜像，逐一比对镜像 ID。新版 Release API 和 Migrator 均以零警告、零错误构建。冻结输入差异 SHA-256 为 `6687eabb3d37b2c2db0c0ba920de981a9f0a4abb0c8c8eda56196bd2a30b2424`。来宾内校验输入包摘要、镜像包摘要和压测脚本语法均通过。原始记录为 `source-image.json`、`guest-docker-install.log`、`guest-import.log` 和 `staged-state.json`。

```powershell
node (Join-Path $run 'build-current-soak-hosts.mjs') $run mysql30m-hyperv
```

准备阶段结束时，来宾中无运行的测量容器。来宾已关机，保留已验证输入，离线恢复为 28 vCPU 和 10 GiB 固定内存。已清理镜像压缩包、中间磁盘和来宾内临时传输包。关机后 Windows 可用物理内存为 14.06 GiB，可用提交内存为 17.98 GiB。两库均未重新压测，MySQL 半小时预算和同一窗口的 2,000 应用在途仍未验证。容量保持 `Capacity-not-verified`，CDC 切流关闭。

## MySQL 独立来宾的完整半小时结果

```powershell
$vmRun = Join-Path $env:TEMP 'fullnet-mysql-hyperv-20261228'
node (Join-Path $run 'run-capacity-with-heavy-lock.mjs') (Join-Path $vmRun 'run-hyperv-mysql30m.ps1') MySql Soak 2550
```

沿用上节冻结的 Release 输入，开始前在来宾内复核 API 和 Migrator 的 SHA-256。独立空库迁移、Development 播种和 API 就绪通过。来宾使用独立 Docker 引擎、28 vCPU 和 10 GiB 固定内存。来宾预检记录 TIME_WAIT 为 0，18080 未监听，测量使用内部容器网络。官方入口使用 30 分钟的临时配置，原延迟与错误率门槛保持有效。

稳态窗口为 `2026-12-28T23:46:51.156Z` 至 `2026-12-29T00:16:51.156Z`，持续 1,800 秒，2,550 VU。k6 退出 0，完成 25,861,343 次读请求，约 14,366 次/秒。P50 / P95 / P99 分别为 147.11 / 249.26 / 310.54 ms，HTTP 失败率与业务错误率均为 0%，成功签发令牌 2 次。

同一窗口的单副本 HTTP GET 在途计量包含 1,798 个对齐样本，峰值 1,713，达到 2,000 的样本为 0。按原始样本排序取值，P50 为 232，P95 为 724。官方入口返回 `TargetNotObserved`，退出 1。负载预算通过，应用在途目标未达成。宿主可用内存最低采样为 14.71 GiB，来宾为 3.93 GiB，运行未触发内存保护。

测量数据库、API、采集器与容器网络已清理。来宾已关机，保留可复用的隔离环境。原始摘要、样本及清理记录位于 `fullnet-mysql-hyperv-20261228/result-20261228-234540`。SQL Server 沿用已有证据，容量保持 `Capacity-not-verified`，CDC 切流关闭。

## MySQL 2,800 VU 对照准入

准备了同一来宾和冻结 Release 输入上的 70 秒闭环校准。短测在副本中覆盖稳态时长，并使用一分钟测试访问令牌以在短窗口内覆盖换发。只有官方入口返回 `SampledTargetAndLoadBudgetsMet`、k6 退出 0，且该窗口实际应用在途采样达到 2,000，才会启动使用原 30 分钟配置的后续窗口。三个临时 Bash 脚本语法检查通过。

```powershell
node (Join-Path $run 'run-capacity-with-heavy-lock.mjs') (Join-Path $vmRun 'run-hyperv-mysql2800.ps1') MySql Soak 2800
```

取得重型锁后，Windows 来宾启动预检在 17.99 GiB 可用物理内存、24.46 GiB 可用提交内存和 1 个其他测量容器的状态下退出 1。随后 6 分钟观察采集 18 个样本，可用物理内存范围为 14.93–20.18 GiB，未达到沿用的来宾启动条件。来宾保持关机，2,800 VU 短测与半小时窗口均未执行。原始记录位于系统临时目录 `fullnet-mysql-hyperv-20261228` 的 `formal-hyperv-2800.log` 和 `mysql-2800-host-admission.ndjson`。

## MySQL 2,800 VU 短测结果

宿主余量恢复后，沿用上节命令和同一 Hyper-V 来宾，取得重型锁时宿主可用物理内存为 28.15 GiB。来宾内核对冻结 Release API 和 Migrator 摘要，独立空库迁移、Development 播种和 API 就绪均通过。

2,800 VU 闭环稳态从 `2026-12-29T02:31:59.580Z` 到 `2026-12-29T02:33:09.580Z`，持续 70 秒。共 1,024,054 次读请求，约 14,601 次/秒。P50 / P95 / P99 为 154.49 / 283.70 / 421.84 ms，HTTP 失败率和业务错误率均为 0%，k6 退出 0。令牌成功签发 2 次。

同一窗口有 67 个应用在途样本，峰值为 1,916，达到 2,000 的样本为 0。官方入口返回 `TargetNotObserved`，退出 1。按约定未启动半小时窗口。宿主可用内存最低为 18.02 GiB，来宾为 5.51 GiB。测量数据库、API、采集器和网络已清理，来宾关机。原始记录位于系统临时目录 `fullnet-mysql-hyperv-20261228/result2800-20261229-023058`。SQL Server 未重跑，容量保持 `Capacity-not-verified`，CDC 切流关闭。

## MySQL 3,000 VU 短测及半小时结果

```powershell
node (Join-Path $run 'run-capacity-with-heavy-lock.mjs') (Join-Path $vmRun 'run-hyperv-mysql3000.ps1') MySql Soak 3000
```

复用同一台 28 vCPU、10 GiB 固定内存的 Hyper-V 来宾及冻结 Release 输入。启动前复核 API 与 Migrator 摘要，两轮均通过空库迁移、Development 播种和就绪检查。闭环生成器调整为 3,000 VU，应用在途保护上限仍为 2,800，原延迟和错误率门槛不变。70 秒短测通过后，自动启动新的 30 分钟测量窗口。

| 窗口 | 读请求数 | 请求/秒 | P50 / P95 / P99（ms） | HTTP / 业务错误率 | 应用在途峰值 | 达到 2,000 的样本 |
| --- | ---: | ---: | --- | --- | ---: | ---: |
| 70 秒校准 | 1,054,464 | 15,031 | 164.15 / 285.45 / 385.07 | 0% / 0% | 2,016 | 1 / 67 |
| 30 分钟正式窗口 | 27,518,713 | 15,287 | 167.19 / 265.85 / 324.44 | 0% / 0% | 2,294 | 2 / 1,800 |

正式窗口起止时间为 `2026-12-29T02:45:28.310Z` 和 `2026-12-29T03:15:28.310Z`。进入稳态后约 0.85 秒和 9 分 30 秒分别采到 2,294 和 2,191 在途。两轮均返回 `SampledTargetAndLoadBudgetsMet`，Node 与 k6 均退出 0，各成功签发令牌 2 次。这个结果关闭半小时窗口的采样门槛，持续 2,000 在途和完整容量清单仍待验证。

宿主可用物理内存最低为 17.82 GiB，正式窗口来宾最低为 3.78 GiB。两组测量数据库、API、采集器和网络均已清理，来宾关机。原始记录位于系统临时目录 `fullnet-mysql-hyperv-20261228/result3000-20261229-024223`。SQL Server 未重跑，容量保持 `Capacity-not-verified`，CDC 切流关闭。
