# SQL Server 2K 闭环入口复测（2026-12-26）

`LoadBudgetFailed`。官方 2,000 VU 稳态 10 分钟连续执行完成。错误率和 P99 在预算内，P50、P95 超出预算。容量状态为 `Capacity-not-verified`。

## 输入与命令

- `main` 基线为 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。Windows 主机为 i9-14900K（24 核、32 逻辑处理器）、63.69 GiB 可见物理内存。发生器、单副本 JIT API 和 Docker Desktop 共享该主机。
- SQL Server 2022 CU14 Developer（16.0.4135.4），复用 `fullnet-it-mssql`，测试数据库独立，宿主映射端口为 `55165`。Development 播种，单个引导管理员请求真实 `GET /api/v1/me`。
- Release API 和 Migrator 构建命令分别为 `dotnet build src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release -m:2` 和 `dotnet build src/Hosts/Full.NET.Host.Migrator/Full.NET.Host.Migrator.csproj -c Release -m:2`。两者最终均为零警告、零错误。快进后首次编译误收录两个模块旧的嵌套 `Contracts/obj`，将残留的生成目录移出源码树后恢复。
- `dotnet Full.NET.Host.Migrator.dll --seed development` 在独立测量库上首次被 009 维护门禁拒绝。按仓库可销毁测量库路径，只在迁移进程设置 UUID/Naming 维护参数，恢复执行剩余 396 条脚本，含 386，Development 播种退出 0。
- `dotnet Full.NET.Host.Api.dll` 以 Development 监听 `http://127.0.0.1:18080`。每主体限额 2,000,000 次/分钟，访问令牌 60 分钟，Redis 连接串为空，CDC 切流关闭。正式测段使用默认 SqlClient 池上限 100。
- `FULLNET_READ_CLOSED_VUS=2000` 下用 Windows k6 v1.8.3 运行 `node eng/load/run-read-capacity.mjs <manifest.json> --k6-only`。清单指定 `2k`、`SqlServer`、`closed_loop` 及实际 API 实例。API 与 k6 输出重定向到系统临时目录。

## 结果

| 指标 | 实测 | 门槛 | 结果 |
| --- | ---: | ---: | --- |
| 请求数与吞吐 | 3,069,392 / 5,113.09 请求每秒 | | |
| HTTP 与业务错误率 | 0.0540% | < 1% | 通过 |
| P50 | 425.96 ms | < 200 ms | 失败 |
| P95 | 541.36 ms | < 500 ms | 失败 |
| P99 | 589.88 ms | < 1,000 ms | 通过 |

Node 退出 1，k6 退出 99，发生器进程窗口为 601.644 秒。测前 `/health/ready` 为 200，确认 `127.0.0.1:18080` 由本轮 API 监听，可用内存 31.03 GiB，系统 `TIME_WAIT` 255 条，其中 185 条关联 18080。测中八次采样最低可用内存 29.28 GiB，18080 最多 188 条 `TIME_WAIT`，稳态采样见 2,000 条已建立 TCP 连接。测后就绪仍为 200。

正式运行的 1,658 次失败都来自第一个告警时间桶的连接拒绝，之后没有新连接告警。API 的 30,583 条抽样读日志均为 200，处理耗时 P50/P95/P99 为 424/538/585 ms。k6 的首字节等待 P50 为 425.77 ms，和服务端抽样耗时一致。该结果把这次持续超预算定位到请求进入 API 后的处理等待。

## 短诊断与处置

- 20 秒立即启动 2,000 VU 时，238,428 次请求中 145,414 次失败，其中 145,231 次连接被拒绝。该测段与正式测段分开记录。
- 34 秒错峰建连诊断中，默认池的 8 组 SqlClient 样本均显示池管理 100 条连接、可用 0–1 条。会话验证和资料读取各约 7–8 ms SQL 命令 P50，命令指标在取得连接后开始计时。
- 使用同一短负载脚本，将隔离 API 的 `Max Pool Size` 调至 192。默认池带诊断采样时的 P50/P95/P99 为 351.52/606.41/689.76 ms，候选未附加跟踪，实测为 255.66/547.44/3,210 ms。两段均无 HTTP 错误。候选中位数仍超预算且尾延迟偏高，未采用该设置或重跑第二轮正式测段。
- 保留 `official.json`、`manifest.json`、`k6.stderr.log`、`host-samples.ndjson`、`diagnostic-summary.ndjson` 与诊断摘要。已停止诊断 API 并确认删除测量数据库，复用 SQL Server 容器可继续使用。

发生器门槛失败，稳态实际在途未采集。MySQL、开环、Soak 与完整容量清单均未执行。
