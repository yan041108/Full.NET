# 双库 2K 开环读取门禁（2026-12-27）

工作区为 `E:\wwwroot\github\Full.NET` 的 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。容量保持 `Capacity-not-verified`，CDC 切流关闭。[此前的双库闭环联合证据](2026-12-27-dual-provider-inflight-2k.md)

目前两库均已取得官方 10 分钟 2K 开环采样通过，结果为 `SampledTargetAndLoadBudgetsMet`。

| 提供程序 | 全程调度丢弃 | 达到 2,000 的稳态应用样本 | 应用在途峰值 |
| --- | ---: | ---: | ---: |
| SQL Server | 0 | 1 / 600 | 3,675 |
| MySQL | 0 | 5 / 600 | 3,049 |

两份证据均为本地稳态窗口中的应用采样。持续 2,000 同时在途、Soak 与完整容量清单仍未验证。

## 环境与入口

Host.Api 与 Host.Migrator 使用当前工作区源码的 .NET 11 Release 构建，均为零警告、零错误。Windows 主机为 i9-14900K、32 个逻辑处理器和约 64 GiB 内存。单副本 API 在 `127.0.0.1:18080`，发生器为同机运行的官方 k6 `1.8.3`，指标接收端为独立的 VictoriaMetrics `1.159.0`。SQL Server 使用私有 LocalDB `17.0.4025.3` 命名管道，MySQL 使用私有 Windows MySQL Community Server `8.0.46` 回环实例。每次启动使用独立数据库，从空库执行迁移与 Development 播种。

正式入口采用 `open_loop`、恒定到达率和原有 `2k` profile，稳态 10 分钟。每轮由同一个官方入口核对 k6 的零丢弃、错误率与延迟预算，通过后查询同一时间窗的应用在途原始样本。首轮短时校准使用 12 秒线性爬升、32 秒平台，单列结果。测量实例的应用并发限额为 2,800，每主体限额为 2,000,000 请求/分钟，数据库连接池上限 256、下限 96，Redis 连接串为空。

```powershell
$run = Join-Path $env:TEMP 'fullnet-dual-provider-open-loop-2k-20261227'
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Migrator/Full.NET.Host.Migrator.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
& (Join-Path $run 'measure-provider-open.ps1') -Provider SqlServer -Iteration 5 -Candidates 14400,14350,14500,14450 -GeneratorVus 4090
& (Join-Path $run 'measure-provider-open-fixed.ps1') -Provider MySql -Iteration 3 -OfficialRate 9750 -GeneratorVus 4090
& (Join-Path $run 'measure-provider-open-fixed.ps1') -Provider SqlServer -Iteration 6 -OfficialRate 12800 -GeneratorVus 3400
```

驱动执行 `dotnet Full.NET.Host.Migrator.dll --seed development` 和 `node eng/load/run-read-capacity.mjs <当轮 manifest.json> <本机指标地址>`。运行前核对 API 就绪、登录、资料读取与指标实例标识。系统临时目录 `fullnet-dual-provider-open-loop-2k-20261227` 保留正式报告、短诊断、主机采样和清理日志。

正式窗口的门槛为调度丢弃 0，HTTP 与业务错误率各低于 1%，P50/P95/P99 分别低于 200/500/1,000 ms。应用在途目标为 2,000 个并发 GET 请求。API 和 k6 日志重定向至系统临时目录，启动前记录可用物理内存、`TIME_WAIT`、18080 监听和 `/health/ready`。

## SQL Server 首轮正式窗口

SQL Server 短测从每秒 11,800 次到达校准。每秒 12,900 次及以下的档位零丢弃，应用在途采样峰值最高为 599。每秒 14,500 次的候选在 3,200 和 3,800 个预分配 VU 下均观测到 2,000 在途，但出现调度丢弃。最终选择每秒 14,350 次、预分配及最大 4,090 VU 的候选，短测取得 27 个样本、峰值 2,944、零错误和零丢弃。

官方窗口持续到 `2026-12-27T06:08:52.494Z`，结果为 `LoadBudgetFailed`，Node 退出 1，k6 退出 99。配置到达率为每秒 14,350 次，实际完成 7,698,156 次请求，约 12,825.75 次/秒。发生器丢弃 911,914 次迭代，P50/P95/P99 为 333.98/443.82/483.43 ms，HTTP 与业务错误率均为 0.04502%。丢弃次数和 P50 超出门槛，官方入口未查询该窗口的应用在途数据。最低采样可用物理内存为 25.16 GiB，测后 API 就绪为 200。临时测量库和 LocalDB 实例已删除，API 和指标进程已停止。原始记录位于 `sqlserver-run5`。

## MySQL 校准

每秒 10,950 至 11,950 次到达的线性爬升短测均观测到 2,000 应用在途，且均有调度丢弃。每秒 11,650 次到达的压测峰值为 2,666，丢弃 41 次，仍超过零丢弃门槛。随后改用 75 秒恒定到达校准。每秒 10,300、10,500、10,700 次到达分别丢弃 10,721、1,999、1,435 次迭代，应用在途峰值分别为 1,967、1,853、2,056。首档出现的连接拒绝告警集中在起跑阶段。两组短测结果分别保存在 `mysql-run1` 和 `mysql-run2`，测量资源均已回收。

每秒 9,750 次到达、4,090 个预分配 VU 的 75 秒恒定到达短测实现零丢弃、零错误，应用在途采样峰值为 331。选择该配置进入官方 10 分钟窗口，验证预算内的应用在途观测结果。

## MySQL 正式窗口

每秒 9,750 次到达的官方窗口为 `2026-12-27T06:21:33.194Z` 至 `2026-12-27T06:31:33.194Z`。共完成 5,825,669 次请求，约 9,707.97 次/秒。P50/P95/P99 为 73.97/272.53/408.81 ms，HTTP 与业务错误率均为 0.12462%。k6 丢弃 24,371 次迭代，返回 `LoadBudgetFailed`，Node 退出 1，k6 退出 99。官方入口未查询该窗口的应用在途数据。

7,260 条连接拒绝告警均落在起跑最初约 10 秒。稳态最低采样可用物理内存为 25.21 GiB，测后 API 就绪为 200。`mysql-run3` 保留正式报告和告警。独立测量库已删除，API、MySQL 和指标进程已退出。

## SQL Server 降速复测

根据首轮实际吞吐，另选每秒 12,800 次到达，预分配与最大 VU 均设为 3,400。75 秒恒定到达短测实现零丢弃、零错误，取得 50 个在途样本，峰值 1,237。该配置用于官方 10 分钟窗口，检验调度预算和应用在途是否能同时满足。

正式窗口为 `2026-12-27T06:33:31.843Z` 至 `2026-12-27T06:43:31.843Z`，共完成 7,625,436 次请求，约 12,704.43 次/秒。P50/P95/P99 为 93.53/288.36/335.50 ms，HTTP 与业务错误率均为 0.03707%。k6 丢弃 54,645 次迭代，返回 `LoadBudgetFailed`，Node 退出 1，k6 退出 99。官方入口未查询该窗口的应用在途数据。2,827 次连接拒绝出现在起跑第一秒，稳态最低采样可用内存为 26.21 GiB。测后 API 就绪为 200，测量库与 LocalDB 实例已删除，API 和指标进程已停止。原始记录位于 `sqlserver-run6`。

## 结论

三次正式开环窗口均在起跑阶段记录了可用 VU 耗尽。SQL Server 降速后恢复了延迟预算，MySQL 的正式窗口也满足延迟和错误率预算。两库仍缺一轮同时满足零调度丢弃和应用在途目标的正式开环证据，短测峰值仅用于选档。k6 官方 JSON、告警和必要的环境采样保留在系统临时目录。

两库闭环证据已有独立记录。Soak、完整容量清单、现场 7 项和真实邮件及支付渠道仍未验证。容量保持 `Capacity-not-verified`，CDC 切流关闭。

## 渐进升压复测

复测保留同一提交基线和当前工作区，重新构建 Release Host.Api、Host.Migrator，均为零警告、零错误。Docker Desktop Linux 引擎管道不可用，继续使用隔离的 SQL Server Express LocalDB 17.0.4025.3 命名管道和 MySQL Community 8.0.46 回环随机端口。k6 1.8.3、VictoriaMetrics 1.159.0、数据库和单副本 JIT API 共用同一台 Windows 主机。仅修改负载脚本、联合入口、聚焦测试和说明，`2k.json` 维持原有 10 分钟稳态和预算。

同一 SQL Server 到达率每秒 12,800 次、3,400 VU 的两次短测中，直接起跑发生 11,963 次连接拒绝和 9,327 次调度丢弃。由每秒 100 次升压 25 秒后，短测的拒绝和丢弃均为零，应用在途峰值为 945。继续升高速率后，两库的短测进入 2,000 以上在途，仍发生调度丢弃。下表仅记录选档证据。

| Provider | 每秒到达 | VU | 稳态在途峰值 | 调度丢弃 | 连接拒绝 |
| --- | ---: | ---: | ---: | ---: | ---: |
| SQL Server | 12,800，直接起跑 | 3,400 | 3,245 | 9,327 | 11,963 |
| SQL Server | 12,800，升压 | 3,400 | 945 | 0 | 0 |
| SQL Server | 13,600，升压 | 3,980 | 3,799 | 3,921 | 0 |
| SQL Server | 14,000，升压 | 3,980 | 3,880 | 2,089 | 0 |
| SQL Server | 14,300，升压 | 3,980 | 3,656 | 2,571 | 0 |
| MySQL | 10,700，升压 | 4,090 | 2,783 | 2,161 | 0 |
| MySQL | 11,000，升压 | 4,090 | 3,639 | 3,333 | 0 |
| MySQL | 11,300，升压 | 4,090 | 3,681 | 18,965 | 0 |

一次 MySQL 预跑的 PowerShell 参数被错误合并，实际到达率偏离选档。该轮已清理，复跑时使用 PowerShell 整数数组并限制诊断到达率，错误轮次不进入比较。

正式入口启用 `FULLNET_READ_OPEN_RAMP_SECONDS=25`。升压与稳态共用同一 k6 开环执行器，继续要求全程零调度丢弃、全程延迟和错误率通过，并分别核对稳态延迟、错误率和非空请求计数。应用采样的稳态起点为发生器场景起点加 25 秒，时长仍为 10 分钟。检查命令包括 `pnpm test:load-profiles` 和 `k6 inspect --execution-requirements`。

SQL Server 在预分配及上限均为 4,090 VU 的短测中，以每秒 13,050、13,200、13,400 次到达分别观察到 1,659、1,054、1,406 的峰值，三档均为零拒绝和零丢弃。选其中观测到最高应用在途的每秒 13,050 次作为正式复测。

SQL Server 正式稳态为 `2026-12-27T07:20:50.721Z` 至 `2026-12-27T07:30:50.721Z`。稳态完成 7,662,689 次请求，平均每秒 12,771.15 次，P50/P95/P99 为 213.39/389.57/473.12 ms，HTTP 和业务错误率均为零。全程没有连接拒绝，发生器丢弃 167,371 次，且全程与稳态的 P50 均超过 200 ms。官方结果为 `LoadBudgetFailed`，Node 退出 1，k6 退出 99，未进行正式窗口的应用在途判定。采样最低可用内存 22.96 GiB，测后就绪返回 200。正式运行两次相隔约 102 秒的进程采样显示，k6、API、LocalDB 分别使用约 16.4、11.4、1.2 个逻辑核的 CPU 时间。

MySQL 在三档短测均出现调度丢弃后，将正式到达率降到每秒 10,600 次，预分配和上限均为 4,090 VU。正式稳态为 `2026-12-27T07:32:11.146Z` 至 `2026-12-27T07:42:11.146Z`。稳态完成 5,957,693 次请求，平均每秒 9,929.49 次，P50/P95/P99 为 323.88/449.27/543.68 ms，HTTP 和业务错误率均为零。全程没有连接拒绝，发生器丢弃 399,637 次，且全程与稳态的 P50 均超过 200 ms。官方结果为 `LoadBudgetFailed`，Node 退出 1，k6 退出 99，未进行正式窗口的应用在途判定。采样最低可用内存 22.46 GiB，测后就绪返回 200。

两轮正式复测采用以下入口和环境变量。清单中的 Provider、实例 ID 和指标服务地址来自对应隔离测段，登录令牌仅注入子进程。

```powershell
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '25'
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '4090'
$env:FULLNET_READ_OPEN_MAX_VUS = '4090'
$env:FULLNET_READ_OPEN_RATE = '13050'
node eng/load/run-read-capacity.mjs $sqlServerManifest $sqlServerMetrics
$env:FULLNET_READ_OPEN_RATE = '10600'
node eng/load/run-read-capacity.mjs $mySqlManifest $mySqlMetrics
```

同机 CPU 对比仅为 k6 发生器设置 `GOMAXPROCS=10`。SQL Server 每秒 13,400 次的短测峰值为 1,398，丢弃 1 次。每秒 13,800 次的短测峰值为 3,969，丢弃 14,046 次。两档均无连接拒绝和业务错误。由于短测没有同时达到调度与在途门槛，未用这一配置再启动 SQL Server 的正式窗口。

MySQL 限制发生器并行度后，每秒 10,600 和 10,900 次两档短测的在途峰值为 3,851 和 3,809，分别丢弃 5,952 和 29,783 次，均无连接拒绝和业务错误。两档的调度门槛均未通过，未用这一配置再启动 MySQL 的正式窗口。

原始记录位于系统临时目录 `fullnet-dual-provider-open-loop-scheduler-2k`。正式报告分别位于 `sqlserver-run4/official.json` 和 `mysql-run3/official.json`，发生器并行度对比分别位于 `sqlserver-run6` 和 `mysql-run4`。本轮 `pnpm test:load-profiles` 最终通过 40 项，未运行全量测试。双库完整开环证据仍缺失，容量保持 `Capacity-not-verified`，CDC 切流关闭。测量数据库已删除，诊断 API、数据库实例和指标进程已停止。

## 降低发生器响应校验开销

上轮正式记录的平均收包大小约为 18,650 字节/请求，两点间 k6 消耗约 16.4 个逻辑核。调整发生器逻辑后，每次仍检查 HTTP 200，只有同一 VU 的响应正文与其最近一次成功校验的正文完全相同、期望账号也一致时才复用校验结果。每个 VU 只记一份不超过 32,768 个字符的正文。变化后的正文仍检查 JSON、用户 ID 和权限数组，检查指标和零丢弃门槛继续生效。

同一台主机用 4,090 个预分配 VU、25 秒升压和 75 秒稳态对比。SQL Server 先运行基线，MySQL 先运行候选。短测目录只复制 k6 场景及其依赖，只有短测副本将稳态改为 75 秒。正式入口继续读取仓库的 `2k.json`。首轮短测清单使用的 UTC 时间文本带偏移和七位小数，采样工具明确拒绝该格式。修正为毫秒精度的 ISO UTC 后重新运行，首轮不计入比较。

| Provider | 脚本 | 每秒到达 | 丢弃 | 稳态 P50（ms） | k6 CPU（逻辑核） | 在途峰值 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| SQL Server | 基线 | 13,400 | 40,594 | 289.75 | 16.40 | 4,064 |
| SQL Server | 候选 | 13,400 | 0 | 0.69 | 5.99 | 1,578 |
| SQL Server | 候选 | 13,800 | 0 | 0.73 | 6.23 | 2,034 |
| MySQL | 候选 | 10,600 | 0 | 1.58 | 5.07 | 595 |
| MySQL | 基线 | 10,600 | 41,033 | 313.78 | 12.81 | 3,861 |
| MySQL | 候选 | 11,000 | 0 | 1.67 | 5.23 | 738 |
| MySQL | 候选 | 11,400 | 0 | 1.79 | 5.28 | 961 |
| MySQL | 候选 | 12,200 | 0 | 1.99 | 5.44 | 1,437 |
| MySQL | 候选 | 13,000 | 1 | 5.14 | 5.78 | 2,867 |

运行 `pnpm test:load-profiles`，41 项通过。Release 构建首次因 NuGet 审计源不可达返回 `NU1900`，仅给本次测量的本地构建传入 `-p:NuGetAudit=false` 后，Host.Api 与 Host.Migrator 均以零警告、零错误完成构建。本次没有 NuGet 审计通过证据。

SQL Server 使用每秒 13,800 次到达、预分配和上限均为 4,090 VU、25 秒升压复跑 `node eng/load/run-read-capacity.mjs`。正式稳态为 `2026-12-27T08:19:51.212Z` 至 `2026-12-27T08:29:51.212Z`，完成 8,280,015 次稳态请求，约每秒 13,800.02 次。稳态 P50/P95/P99 为 0.80/61.74/103.34 ms，HTTP 和业务错误率为零，全程零丢弃，无连接拒绝告警。Node 和 k6 都返回 0，官方判定为 `SampledTargetAndLoadBudgetsMet`。600 个应用样本中 1 个达到 2,000，峰值 3,675 出现在 `08:23:51.262Z`，次高样本为 1,687，所有样本均值为 97.30。最低采样可用内存 19.57 GiB，测后就绪返回 200。

MySQL 首次正式选择短测零丢弃且峰值最高的每秒 12,200 次到达，4,090 VU，25 秒升压。稳态 `2026-12-27T08:41:30.384Z` 至 `2026-12-27T08:51:30.384Z` 完成 7,319,999 次请求，稳态 P50/P95/P99 为 2.18/117.61/187.48 ms，HTTP 和业务错误率为零，无连接拒绝告警。全程丢弃 5 次，Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`，官方入口未查询本轮应用在途。最低采样可用内存 20.66 GiB，测后就绪返回 200。

对比 VU 告警附近和此前两个 36 秒窗口，MySQL 连接打开阶段均值从 11.177 ms 升到 16.263 ms，连接持有均值从 3.185 ms 升到 3.628 ms。线程池排队样本峰值从 505 到 561，两段的 Kestrel 连接排队和应用数据库准入排队样本均为零。线程池实测约 37 个线程。追加诊断只将测量 API 进程的最低工作线程数设为 64，通过 `DOTNET_ThreadPool_ForceMinWorkerThreads=40` 注入十六进制值。这个配置属于本地测量条件。见 [Microsoft Learn 的 .NET 线程池配置](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/threading#minimum-threads)。

最低 64 个工作线程的测段观测到 81 个线程。每秒 12,200 次的 75 秒短测丢弃 281,506 次，稳态 P50/P95/P99 为 474.27/631.31/711.55 ms。中止该配置后续的每秒 12,600 次探测，回到默认线程池配置继续选档。

恢复默认线程池后，每秒 12,600、12,800、12,950 次的三个冷启动短测分别丢弃 449,255、459,522、468,880 次，稳态 P50 分别为 546.71、535.36、530.55 ms。第一档的连接拒绝告警集中在起跑同一秒。三个档位均未进入正式窗口，下一次诊断采用 60 秒升压。

60 秒升压时，每秒 12,200 次的首档仍丢弃 446,902 次，稳态 P50 为 538.42 ms。对应的 36 秒数据库采样显示，连接打开阶段均值约 476.66 ms，连接持有阶段约 18.06 ms。同一实例随后以每秒 12,750 次短测时，丢弃降至 3 次，P50 为 3.60 ms，应用在途峰值 1,883。两个档位均未满足正式复跑的选档条件。随后保持默认线程池和相同的升压阶段，单独比较客户端连接池上限 320。

连接池上限为 320 的隔离实例以每秒 12,200 次短测时，零丢弃，P50 为 2.22 ms，应用在途峰值 1,689，36 秒采样中的连接打开均值约 14.72 ms。随后每秒 12,750 次的短测也为零丢弃，P50/P95/P99 为 4.54/172.36/215.25 ms，75 个应用样本的峰值为 2,462。该档用于正式复测。

MySQL 第二次正式稳态为 `2026-12-27T09:16:00.084Z` 至 `2026-12-27T09:26:00.084Z`，完成 6,769,740 次稳态请求，约每秒 11,282.90 次。稳态 P50/P95/P99 为 138.33/520.27/730.94 ms，HTTP 和业务错误率为零，无连接拒绝告警。全程调度丢弃 880,272 次，P95 超过 500 ms，Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`。官方入口未查询这轮的应用在途。最低采样可用内存 13.68 GiB，测后就绪返回 200。

每轮正式测量都调用同一入口，以下为本次相应参数。API 的隔离连接串和指标清单由本地测量脚本生成，账号令牌仅通过进程环境传入。

```powershell
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '4090'
$env:FULLNET_READ_OPEN_MAX_VUS = '4090'
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '25'
$env:FULLNET_READ_OPEN_RATE = '13800'
node eng/load/run-read-capacity.mjs $sqlManifest $sqlMetrics
$env:FULLNET_READ_OPEN_RATE = '12200'
node eng/load/run-read-capacity.mjs $mysqlManifest $mysqlMetrics
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '60'
$env:FULLNET_READ_OPEN_RATE = '12750'
node eng/load/run-read-capacity.mjs $mysqlPool320Manifest $mysqlPool320Metrics
```

原始报告保留在系统临时目录 `fullnet-dual-provider-open-loop-generator-cost` 的 `sqlserver-run2/official.json`、`mysql-run2/official.json` 和 `mysql-run6/official.json`。SQL Server 已取得官方开环采样通过，MySQL 的两轮正式开环均未通过。容量保持 `Capacity-not-verified`，CDC 切流关闭。Soak、完整容量清单、现场 7 项和真实邮件及支付渠道仍未验证。测量库、API、指标进程和可重建的临时构建已清理。

## MySQL 进程调度与连接回收对照

继续使用同一台 Windows 主机、Release JIT API、独立端口上的 MySQL Community 8.0.46 和已完成正文校验优化的 k6 1.8.3。Docker Desktop Linux 引擎未就绪。Windows CPU Set 实测逻辑处理器 0–15 属于 8 个性能核，16–31 属于 16 个能效核。子进程从临时启动器继承 CPU 范围，并读取应用进程、数据库监听进程与 k6 子进程的实际掩码验证配置。启动器每次派生进程后恢复自身掩码。见 [Windows CPU Set 查询](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemcpusetinformation) 和 [进程亲和性及继承语义](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-setprocessaffinitymask)。

默认调度和两种分组均使用 4,090 VU、25 秒升压、75 秒稳态、MySQL 客户端连接池 96/256。仅能效核方案将 12 个能效核分配给 k6，API 和 MySQL 使用其余逻辑处理器。混合方案将前 4 个性能核及其全部逻辑处理器加 4 个能效核分给 k6，API 和 MySQL 使用其余处理器。每种配置以独立的测量数据库和进程启动，以下为单机诊断证据。

| 调度 | 每秒到达 | 调度丢弃 | 稳态 P50（ms） | k6 CPU（逻辑核） | 在途峰值 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 默认 | 12,200 | 735 | 39.59 | 5.33 | 3,871 |
| k6 仅用能效核 | 12,200 | 7,986 | 51.09 | 7.56 | 3,821 |
| k6 仅用能效核 | 12,600 | 1,249 | 16.08 | 8.02 | 3,375 |
| k6 仅用能效核 | 12,800 | 3,964 | 16.88 | 8.18 | 3,773 |
| k6 仅用能效核 | 12,200，重复 | 43,290 | 8.13 | 7.74 | 3,863 |
| k6 仅用能效核 | 13,000 | 15,849 | 93.95 | 7.84 | 3,583 |
| 混合核 | 12,200 | 58,187 | 336.72 | 4.51 | 3,886 |
| 混合核 | 12,600 | 144,939 | 361.40 | 4.01 | 3,887 |
| 混合核 | 12,800 | 9,526 | 93.85 | 4.97 | 3,809 |

仅能效核方案的短测均未满足零丢弃条件，未启动该配置的正式窗口。短测脚本沿用了前一轮为第二组测量追加的两档参数，因此还执行了表中的重复档和 13,000 档。正式入口仍使用原始 2K profile。

混合核方案三个短测均出现调度丢弃，也未进入正式窗口。随后恢复默认 CPU 调度，在隔离 MySQL 测量连接串上单独设置 `Connection Idle Timeout=0`，连接池仍为 96/256。对照起点是上轮最接近通过的长窗口，其中 VU 耗尽发生在稳态开始后约 3 分 20 秒。这个时间接近默认空闲连接回收周期，是否有关联需要结合连接状态和正式结果判断。见 [MySqlConnector 池配置](https://mysqlconnector.net/connection-options/#connection-pooling-options)。

| 保留空闲连接时每秒到达 | 调度丢弃 | 稳态 P50 / P95 / P99（ms） | 在途峰值 |
| ---: | ---: | --- | ---: |
| 12,200 | 135,659 | 68.74 / 534.80 / 593.86 | 3,893 |
| 12,500 | 44,181 | 156.99 / 408.11 / 471.22 | 3,897 |
| 12,800 | 2,933 | 53.44 / 244.95 / 346.35 | 3,698 |
| 11,900 | 43,817 | 3.03 / 451.54 / 525.63 | 3,865 |

保留空闲连接的四档短测均未通过零丢弃条件。对独立监听端口进行 TCP 快照时观察到 256 条已建立连接。附加的 MySQL 状态采样脚本在解析时丢失了正则转义，只留下时间戳，不能据此确认连接回收是否参与了波动。下一组恢复默认空闲回收，采用 48/128 的最小值和上限。应用继续使用同一登录、协议和读负载。

| 默认回收时的连接池 | 每秒到达 | 调度丢弃 | 稳态 P50 / P95 / P99（ms） | 在途峰值 |
| --- | ---: | ---: | --- | ---: |
| 48/128 | 12,200 | 30,999 | 19.05 / 392.88 / 440.44 | 4,000 |
| 48/128 | 12,600 | 117,571 | 164.12 / 454.35 / 556.06 | 3,987 |
| 48/128 | 11,800 | 34,065 | 76.91 / 420.11 / 554.15 | 3,981 |
| 96/256 | 11,600 | 8 | 3.46 / 185.97 / 254.12 | 2,997 |
| 96/256 | 12,000 | 26,513 | 46.79 / 405.33 / 485.05 | 3,872 |

每秒 11,600 次的短测在场景开始约 95 秒、稳态开始约 70 秒时记录了 VU 耗尽，三项稳态延迟和错误率满足预算。随后将正式到达率调整至每秒 11,400 次，把发生器预分配和上限从 4,090 增至 4,094，继续采用默认 CPU 调度、96/256 连接池、25 秒升压和 10 分钟稳态。正式入口仍要求全程零调度丢弃。

每秒 11,400 次的前置短测为零丢弃，75 个应用采样的峰值为 1,435，稳态 P50/P95/P99 为 2.09/107.95/148.55 ms。正式稳态为 `2026-12-27T10:19:14.291Z` 至 `2026-12-27T10:29:14.291Z`，完成 6,693,848 次稳态请求，约每秒 11,156.41 次，P50/P95/P99 为 2.72/372.90/510.83 ms，HTTP 和业务错误率为零。全程没有连接拒绝，调度丢弃 146,171 次，Node 退出 1，k6 退出 99，仍为 `LoadBudgetFailed`。发生器失败后联合入口未查询应用在途。

正式复测记录到一次 VU 耗尽告警。两个完整的 36 秒稳态数据库指标窗口中，连接打开均值从告警前的 8.40 ms 增至告警附近的 31.39 ms，连接持有均值从 2.77 ms 增至 4.41 ms。Kestrel 连接排队采样为零。测前可用物理内存为 21.78 GiB，系统和 API 端口的 TIME_WAIT 分别为 379 和 4，API 监听并返回就绪 200。稳态最低采样可用物理内存为 13.49 GiB，测后就绪为 200。当前数据定位到发生器 VU 耗尽及同期连接获取耗时上升，尚无法区分数据库、连接池和 Windows 同机调度各自的影响。

```powershell
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '4094'
$env:FULLNET_READ_OPEN_MAX_VUS = '4094'
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '25'
$env:FULLNET_READ_OPEN_RATE = '11400'
node eng/load/run-read-capacity.mjs $mySqlManifest $mySqlMetrics
```

本轮原始记录位于系统临时目录 `fullnet-mysql-open-loop-cpu-placement`，正式报告为 `mysql-run7/official.json`。Release Host.Api 和 Host.Migrator 的测量构建传入 `-p:NuGetAudit=false`，均以零警告、零错误完成。构建结果未覆盖包漏洞审计。未修改产品代码或官方 profile。MySQL 正式开环仍未达标，SQL Server 此前的官方开环采样通过继续有效。容量保持 `Capacity-not-verified`，CDC 切流关闭。

## MySQL 与 HTTP/1.1 长连接余量

此前 MySQL 开环在延迟和错误率均通过的情况下，仍出现 4,090～4,094 个 VU 用尽。短测和正式窗口都观测到发生器维持的 TCP 连接接近 Kestrel 原有的 4,096 连接上限。本轮给 Host.Api 增加显式启动配置 `ApiServerLimits:MaxConcurrentConnections`。默认仍为 4,096，非正整数配置在宿主配置阶段失败。连接积压、升级连接和应用请求准入分别使用各自的原有限制。见 [Kestrel 连接限制](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/options#maximum-client-connections)。

同一 Windows 主机使用 Release JIT API 和隔离端口上的 MySQL Community 8.0.46。测量 API 显式设置普通连接上限 6,144，保持本地测量的动态请求上限 2,800。客户端连接池为 96/256，沿用既有 k6 1.8.3/VictoriaMetrics 1.159.0 与 Development 数据。先在同一个已就绪的 API 和数据库实例上以每秒 12,200 次、25 秒升压、75 秒稳态进行对比。

| VU | Kestrel 连接峰值 | 调度丢弃 | 稳态 P50 / P95 / P99（ms） | 应用在途峰值 |
| ---: | ---: | ---: | --- | ---: |
| 4,094 | 4,094 | 0 | 2.30 / 120.08 / 155.57 | 1,490 |
| 5,000 | 5,000 | 0 | 2.09 / 137.37 / 188.70 | 2,099 |

两个短测的 HTTP 和业务错误率均为零，应用峰值取自该短测稳态的原始应用样本。选用 5,000 VU 档走正式入口。Kestrel 连接峰值和应用在途来自不同指标。

Release Host.Api、Host.Migrator 与 AOT 分析构建均为零警告、零错误。本地构建参数包括 `-p:NuGetAudit=false`，未覆盖包漏洞审计。仅运行 `Full.NET.UnitTests.Hosting.ApiServerLimitsAndInFlightRateLimitTests`，10 项全部通过，覆盖默认预算、显式连接配置、非法配置、动态在途超额返回 429 和健康检查可达。AOT 分析构建使用 `-p:FullNetAotAnalysis=true`，此次未执行原生发布或原生运行。

第一次正式窗口采用每秒 12,200 次到达、5,000 个预分配及最大 VU、25 秒升压。稳态 `2026-12-27T10:44:58.422Z` 至 `2026-12-27T10:54:58.422Z`，完成 7,217,513 次请求，约每秒 12,029.19 次。稳态 P50/P95/P99 为 15.78/436.21/534.38 ms，HTTP 和业务错误率为零，无连接拒绝告警。运行中观测到 5,000 条已建立连接，全程仍丢弃 102,492 次。Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`。官方入口未查询应用在途。测前可用物理内存为 14.69 GiB，系统和 API 端口的 TIME_WAIT 为 50 和 1，API 就绪返回 200。稳态最低采样可用内存为 9.92 GiB，测后就绪仍为 200。

在 VU 耗尽告警前和附近的两个 20 秒稳态对照窗，MySQL 连接打开阶段均值从 30.789 ms 增到 157.551 ms，持有阶段均值从 4.555 ms 增到 7.297 ms，应用准入阶段均值均四舍五入为 0 ms。这组数据定位到连接打开阶段的同期等待，不能区分客户端池排队、驱动调度与数据库响应各自的贡献。

第二次复测重新建立隔离 MySQL 实例，保持 API 连接上限 6,144 和请求准入配置，把到达率降为每秒 11,800 次，VU 提高到 5,600，升压延长至 35 秒。前置 75 秒短测在 75 个应用样本中观察到峰值 2,826，Kestrel 连接峰值 5,600，稳态 P50/P95/P99 为 2.30/175.95/224.49 ms，零丢弃、零错误。该设置随后进入正式 10 分钟窗口。测前可用物理内存为 20.40 GiB，系统和 API 端口的 TIME_WAIT 为 329 和 5，就绪返回 200。

第二次正式稳态为 `2026-12-27T11:00:00.597Z` 至 `2026-12-27T11:10:00.597Z`，完成 6,980,104 次请求，约每秒 11,633.51 次。稳态 P50/P95/P99 为 57.48/479.47/636.18 ms，HTTP 和业务错误率为零，无连接拒绝告警。运行中观测到 5,600 条已建立连接，全程丢弃 103,431 次。Node 退出 1，k6 退出 99，结果仍为 `LoadBudgetFailed`，官方入口未查询该轮应用在途。稳态最低采样可用物理内存为 12.68 GiB，测后就绪返回 200。

追加对照仅为测量 API 设置 `DOTNET_ThreadPool_UseWindowsThreadPool=1`，保留默认代码配置、连接上限 6,144、5,600 VU、35 秒升压和既有请求准入。以此对照同一主机的工作调度差异。见 [.NET 线程池运行时配置](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/threading#windows-thread-pool)。

相同到达率每秒 11,800 次的前置短测为零丢弃和零错误，75 个应用样本的峰值为 2,256，Kestrel 连接峰值为 5,600。稳态 P50/P95/P99 为 2.22/125.24/175.09 ms。按这组环境参数进入官方 10 分钟窗口。测前可用物理内存为 20.88 GiB，系统和 API 端口的 TIME_WAIT 为 116 和 7，API 监听在本地测量端口且就绪返回 200。

Windows 线程池组的正式稳态为 `2026-12-27T11:13:27.259Z` 至 `2026-12-27T11:23:27.259Z`，完成 7,059,964 次请求，约每秒 11,766.61 次。稳态 P50/P95/P99 为 2.92/227.94/496.67 ms，HTTP 和业务错误率为零，无连接拒绝告警。建立连接数达到 5,600，全程调度丢弃为 20,049 次。Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`，官方入口未查询应用在途。稳态最低采样可用内存为 13.16 GiB，测后就绪返回 200。告警前及附近两个 25 秒稳态窗中的连接打开阶段均值分别为 12.428 ms 和 156.259 ms。

三次正式窗口均使用以下入口。设置的连接上限只由测量 API 在启动时读取。最后一轮的 Windows 线程池设置也只注入测量 API 进程。

```powershell
$env:FULLNET_READ_OPEN_RATE = '12200'
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '5000'
$env:FULLNET_READ_OPEN_MAX_VUS = '5000'
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '25'
node eng/load/run-read-capacity.mjs $firstManifest $firstMetrics
$env:FULLNET_READ_OPEN_RATE = '11800'
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '5600'
$env:FULLNET_READ_OPEN_MAX_VUS = '5600'
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '35'
node eng/load/run-read-capacity.mjs $secondManifest $secondMetrics
node eng/load/run-read-capacity.mjs $windowsPoolManifest $windowsPoolMetrics
```

原始报告分别保留在系统临时目录 `fullnet-mysql-open-loop-connection-headroom` 的 `mysql-run1/official.json`、`mysql-run2/official.json`、`mysql-run3/official.json`。三轮的延迟和错误率预算均通过，仍有调度丢弃。新增连接预算已在实际 Kestrel 连接数和短测中验证，MySQL 的正式 2K 开环仍缺证据。此前 SQL Server 正式开环采样通过继续有效。容量保持 `Capacity-not-verified`，CDC 切流关闭。

## MySQL API 启动预建连接池

继续使用同一台 Windows 主机（Core i9-14900K，24 核、32 逻辑处理器，约 63.69 GiB 物理内存）和当前工作区的 Release JIT API。Docker Desktop Linux 引擎不可用，使用隔离端口上的 MySQL Community 8.0.46，配合 k6 1.8.3 和 VictoriaMetrics 1.159.0。测量 API 继续使用 Windows 线程池、6,144 的 Kestrel 连接上限和 2,800 的动态请求上限。连接重置和 TLS 保持原有设置。

对照组和候选组的 API 连接池上限均为 320。通过隔离 MySQL 的 `performance_schema.threads` 统计应用账号的前台会话，登录后分别确认已预建 96 条和 320 条连接。两组独立启动、独立播种，在相同的每秒 11,800 次到达、5,600 VU、35 秒升压和 75 秒诊断稳态下测量。连接预建机制见 [MySqlConnector 2.6.1 源码](https://github.com/mysql-net/MySqlConnector/blob/2.6.1/src/MySqlConnector/Core/ConnectionPool.cs#L1772)。

| API 连接池最小值 / 上限 | 调度丢弃 | 稳态请求数 | 稳态 P50 / P95 / P99（ms） | 应用在途峰值 |
| --- | ---: | ---: | --- | ---: |
| 96 / 320 | 0 | 885,008 | 1.91 / 149.23 / 247.33 | 2,585 |
| 320 / 320 | 0 | 884,986 | 2.13 / 133.98 / 205.85 | 2,379 |

两组的 Kestrel 连接峰值均为 5,600，HTTP 和业务错误率为零，在途峰值均来自 75 个稳态应用采样。短测结果用于选档。

候选组早期四个隔离实例均在正式压测前出现 `migrator.migration.failed`，迁移器日志已记录 DbUp 成功。首次补采诊断的实例记录 `Connection_errors_max_connections=1` 和 `Max_used_connections=385`，以应用账号查询已迁移库得到 `Binary16`，同库重试仍失败。随后将隔离 MySQL 服务端连接上限从 384 提高到 768，并仅对 Migrator 关闭连接池。Migrator 和 Development 播种完成后，以原定 320/320 连接池启动 API。该调整仅应用于本地测量进程，测试结果包含服务端连接预算的变化。

第一轮正式稳态为 `2026-12-27T11:46:05.722Z` 至 `2026-12-27T11:56:05.722Z`。完成 7,078,218 次稳态请求，约每秒 11,797.03 次，P50/P95/P99 为 2.23/175.38/343.36 ms，HTTP 和业务错误率为零，无连接拒绝告警。全程调度丢弃 1,791 次。Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`，官方入口未查询应用在途。此前采用 Windows 线程池的同到达率窗口丢弃 20,049 次，连接池和服务端预算的独立贡献仍待区分。

测前可用物理内存 14.63 GiB，系统和 API 端口的 TIME_WAIT 分别为 110 和 4，API 监听 18080 且就绪返回 200。稳态最低采样可用内存 13.06 GiB，测后就绪返回 200。稳态期间的主机快照均观测到 API 的 5,600 条 HTTP 连接和 MySQL 的 320 条应用连接，测量前后的数据库会话计数均为 320。VU 告警前及告警附近的两个 25 秒稳态窗，连接打开均值为 15.311/92.155 ms、持有均值为 3.229/5.149 ms，应用线程池队列采样峰值为 294/1,125，Kestrel 连接排队峰值均为零。

第二轮保持每秒 11,800 次到达、35 秒升压和 320/320 的 API 数据库连接池，将发生器预分配及最大 VU 提高至 6,800，Kestrel 普通连接上限提高至 7,680。75 秒前置诊断零丢弃、零错误，完成 885,000 次稳态请求，P50/P95/P99 为 1.89/120.74/172.19 ms，75 个应用采样中的峰值为 1,635。同一配置进入正式窗口。测前可用物理内存 19.00 GiB，系统和 API 端口的 TIME_WAIT 分别为 56 和 4，API 就绪返回 200，并确认 320 条 MySQL 应用连接均已建立。

第二轮正式稳态为 `2026-12-27T11:59:53.698Z` 至 `2026-12-27T12:09:53.698Z`。完成 7,067,478 次稳态请求，约每秒 11,779.13 次，P50/P95/P99 为 2.35/223.44/576.48 ms。HTTP 和业务错误率为零，无连接拒绝告警。全程调度丢弃 12,524 次，Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`，官方入口未查询应用在途。最低采样可用物理内存为 11.12 GiB，测后就绪返回 200，数据库应用会话数为 320。VU 告警前和告警附近的两个 25 秒稳态窗，连接打开均值为 12.743/299.843 ms，连接持有均值为 2.476/8.077 ms，应用线程池队列采样峰值为 463/1,084，Kestrel 连接排队峰值均为零。

第三轮将到达率调整为每秒 11,600 次，预分配及最大 VU 为 6,000，Kestrel 普通连接上限为 6,656。75 秒诊断完成 870,019 次稳态请求，P50/P95/P99 为 1.90/142.06/216.09 ms，零丢弃、零错误，75 个应用样本的峰值为 2,955。正式入口沿用该配置。测前可用物理内存为 17.99 GiB，系统和 API 端口的 TIME_WAIT 分别为 51 和 5，API 就绪返回 200，MySQL 应用连接数为 320。

第三轮正式稳态为 `2026-12-27T12:14:27.735Z` 至 `2026-12-27T12:24:27.735Z`，完成 6,451,725 次稳态请求，约每秒 10,752.88 次。P50/P95/P99 为 2.41/803.72/960.76 ms，P95 超过 500 ms；HTTP 和业务错误率为零，无连接拒绝告警。全程调度丢弃 508,280 次，Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`，官方入口未查询应用在途。最低采样可用物理内存为 10.37 GiB，测后就绪返回 200，应用数据库会话数为 320。告警前和告警附近的两个 25 秒稳态窗，连接打开均值为 45.498/178.327 ms，应用线程池队列采样峰值为 409/1,013，Kestrel 连接排队峰值均为零。

三轮正式入口命令如下。`$manifest` 和 `$metricsUrl` 分别来自每轮隔离测量的清单和指标进程。API 的连接预算在每轮 Host.Api 启动时设置，账户凭据由本地测试夹具取得。

```powershell
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '35'
$env:FULLNET_READ_OPEN_RATE = '11800'
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '5600'
$env:FULLNET_READ_OPEN_MAX_VUS = '5600'
node eng/load/run-read-capacity.mjs $manifest $metricsUrl

$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '6800'
$env:FULLNET_READ_OPEN_MAX_VUS = '6800'
node eng/load/run-read-capacity.mjs $manifest $metricsUrl

$env:FULLNET_READ_OPEN_RATE = '11600'
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '6000'
$env:FULLNET_READ_OPEN_MAX_VUS = '6000'
node eng/load/run-read-capacity.mjs $manifest $metricsUrl
```

三轮均保持官方 `2k` profile 的 10 分钟稳态和零丢弃门槛。原始报告位于系统临时目录 `fullnet-mysql-open-loop-prewarmed-pool` 的 `mysql-run6/official.json`、`mysql-run7/official.json` 和 `mysql-run8/official.json`。Release Host.Api 和 Host.Migrator 测量构建均以零警告、零错误完成，使用 `-p:NuGetAudit=false`，未覆盖包漏洞审计。`pnpm test:load-profiles` 通过 41 项。

本轮最接近门槛的是 5,600 VU 正式窗口。三轮的失败都出现于保持 320 条真实应用数据库连接的情况下，且告警附近的连接打开阶段耗时和应用线程池排队同步上升。现有样本不足以独立归因到连接重置、提供程序等待或同机调度。Docker Linux 引擎测后复查仍不可用，本轮未取得独立发生器环境。MySQL 仍缺正式 2K 开环应用在途证据。此前 SQL Server 的正式开环采样通过和双库闭环通过继续有效。容量保持 `Capacity-not-verified`，CDC 切流继续关闭。Soak、完整容量清单、现场 7 项以及真实邮件和支付渠道未验证。

八个隔离测量库均已删除，对应的诊断 API、数据库和指标进程均已停止，复查的 17 个测量端口无监听。已清理可重建的临时构建和测试程序，保留三份官方 JSON、告警与必要的诊断记录。

## MySQL API 与发生器的 GC 调度对照

基线仍为 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 的 `main` 工作区。Docker Linux 引擎复查仍不可用。沿用隔离端口的 MySQL 8.0.46、k6 1.8.3、VictoriaMetrics 1.159.0 和 Release JIT API。MySQL 服务端上限 768，Migrator 单独关闭连接池并执行 `--seed development`。每次均在 API 就绪与登录后查到 320 条应用数据库连接，连接重置与 TLS 沿用原配置。API 仅在测量中使用 Windows 线程池、6,144 的 Kestrel 连接预算和 8 个 Server GC 堆。场景固定为每秒 11,800 次到达、5,600 个预分配及最大 VU、35 秒升压。

第一组保留 Server GC 的默认处理器绑定。候选组仅将 `DOTNET_GCNoAffinitize=1` 注入测量 API 进程，继续限制堆数为 8。前置诊断分别使用独立测量实例，每轮 75 秒稳态，以下结果仅用于诊断。见 [.NET Server GC 处理器绑定配置](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector#affinitize)。

| API Server GC | 测前可用内存（GiB） | 稳态请求数 | 调度丢弃 | P50 / P95 / P99（ms） | 应用在途峰值 |
| --- | ---: | ---: | ---: | --- | ---: |
| 默认绑定 | 14.74 | 883,344 | 1,666 | 11.93 / 270.28 / 457.25 | 5,189 |
| 解除绑定 | 13.49 | 885,007 | 0 | 2.13 / 120.86 / 179.57 | 1,605 |

两组诊断均采集到 75 个应用样本，HTTP 和业务错误率均为零。解除绑定候选使用官方入口完成独立的 10 分钟窗口。正式测前可用内存为 26.82 GiB，系统和 API 端口的 TIME_WAIT 分别为 52 和 4，API 就绪返回 200，并再次确认 320 条 MySQL 应用连接。主机空闲内存在相邻测量间明显变化，短测差异不能单独归因于 GC 配置。

解除绑定候选的正式稳态为 `2026-12-27T12:49:22.004Z` 至 `2026-12-27T12:59:22.004Z`。完成 7,078,616 次稳态请求，约每秒 11,797.69 次，P50/P95/P99 为 3.52/204.84/373.07 ms。HTTP 和业务错误率均为零，无连接拒绝告警，调度丢弃 1,450 次。Node 退出 1，k6 退出 99，结果为 `LoadBudgetFailed`，官方入口未查询应用在途。最低采样可用内存为 14.83 GiB，测后就绪返回 200，应用数据库会话数为 320。

告警前和告警附近的两个 20 秒稳态窗中，数据库连接打开均值由 16.203 ms 升至 94.142 ms，持有均值由 2.928 ms 升至 5.799 ms，Kestrel 连接排队峰值均为零。应用线程池队列峰值分别为 428 和 379，.NET GC 累计暂停分别为 642.295 和 777.396 ms。此轮的告警附近仍有超过 21 GiB 可用物理内存；这些样本不足以把连接打开耗时直接归因于 GC、内存不足或应用线程池排队。

发生器候选恢复 API 默认 GC 处理器绑定。在数据库、指标进程和 API 就绪之后，仅向发生器进程环境传入 `GOGC=200` 与 `GODEBUG=gctrace=1`。前者提高 Go 堆的增长目标，后者将每次 GC 的信息写入重定向的 stderr。75 秒诊断完成 885,014 次稳态请求，零丢弃、零错误，P50/P95/P99 为 2.02/83.22/136.33 ms，在途峰值为 990，保留 75 个应用样本。同一配置进入官方窗口。测前可用内存为 21.92 GiB，系统和 API 端口的 TIME_WAIT 分别为 66 和 4，API 就绪返回 200，MySQL 应用连接为 320。见 [Go GC 指南](https://go.dev/doc/gc-guide#GOGC) 和 [Go 运行时 GC 诊断选项](https://pkg.go.dev/runtime#hdr-Environment_Variables)。

发生器候选的正式稳态为 `2026-12-27T13:03:17.365Z` 至 `2026-12-27T13:13:17.365Z`。完成 7,080,013 次稳态请求，约每秒 11,800.02 次，P50/P95/P99 为 2.51/115.77/195.53 ms。全程调度丢弃、HTTP 错误率和业务错误率均为零，无 VU 耗尽或连接拒绝告警。Node 和 k6 均退出 0，结果为 `SampledTargetAndLoadBudgetsMet`。

官方入口按同一稳态窗口查询该 API 实例的 `http_server_active_requests` 原始 GET 样本。600 个样本中 5 个达到 2,000，依次为 3,049、2,069、2,000、2,082、2,125，峰值出现在 `13:05:47.247Z`。最低采样可用物理内存为 14.90 GiB，测后就绪返回 200。稳态 host 样本中的 k6 工作集最高为 7.24 GiB，API、MySQL 和 k6 在采样覆盖的稳态子区间内平均分别消耗约 11.39、9.70、5.04 个逻辑核的 CPU 时间。数据库应用会话数在各快照和测后均为 320。单机的一次正式通过确立该窗口的证据，独立吞吐收益仍需可比的重复样本。

两轮正式测试使用相同的官方入口和实参。解除绑定组由临时启动器仅为 API 进程设置 `DOTNET_GCNoAffinitize=1`。发生器候选由启动器在各服务就绪后额外设置下面的 Go 环境变量。`$manifest` 与 `$metricsUrl` 使用当轮的隔离测量值。

```powershell
$env:FULLNET_READ_OPEN_RAMP_SECONDS = '35'
$env:FULLNET_READ_OPEN_RATE = '11800'
$env:FULLNET_READ_OPEN_PREALLOCATED_VUS = '5600'
$env:FULLNET_READ_OPEN_MAX_VUS = '5600'
node eng/load/run-read-capacity.mjs $manifest $metricsUrl

$env:GOGC = '200'
$env:GODEBUG = 'gctrace=1'
node eng/load/run-read-capacity.mjs $manifest $metricsUrl
```

原始报告位于系统临时目录 `fullnet-mysql-open-loop-gc-affinity` 的 `mysql-run2/official.json` 和 `mysql-run3/official.json`。Release Host.Api 和 Host.Migrator 以 `-p:NuGetAudit=false` 构建，均为零警告、零错误，未覆盖包漏洞审计。`pnpm test:load-profiles` 通过 41 项。官方 `2k` profile、API 产品代码和默认运行时配置均未因这组测量而修改。

MySQL 与此前 SQL Server 的官方开环采样均已通过，双库闭环此前已通过。容量保持 `Capacity-not-verified`，CDC 切流继续关闭。持续在途、Soak、完整容量清单、现场 7 项、真实邮件及支付渠道保持未验证。

三个隔离测量库已删除，API、MySQL 和指标进程均已停止，复查的七个测量端口无监听。已清理可重建的临时构建与工具，保留官方 JSON、告警和必要的诊断记录。
