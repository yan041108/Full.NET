# 双库 2K 闭环实际在途复测（2026-12-27）

工作区为 `E:\wwwroot\github\Full.NET` 的 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。本轮 Release 构建取当前工作区源码。Host.Api 与 Host.Migrator 均为零警告、零错误。容量状态保持 `Capacity-not-verified`，CDC 切流关闭。

## 环境与执行

- Windows 主机为 i9-14900K，32 个逻辑处理器、约 64 GiB 内存。每轮使用单副本 Release JIT API、Windows k6 `1.8.3`，在同一主机顺序运行。API 监听 `http://127.0.0.1:18080`。
- Docker Desktop 无法启动，WSL 列表查询超时。SQL Server 使用独立 SQL Server Express LocalDB `17.0.4025.3` 命名管道实例，MySQL 使用独立 MySQL Community Server `8.0.46` 回环实例。两个测量库分别从空库迁移并执行 Development 播种。
- 校准通过官方脚本支持的 `FULLNET_READ_CLOSED_VUS` 设置发生器并发。正式窗口保持 `2k` 的 10 分钟稳态、10 ms 请求间等待和原延迟、错误率预算。仅测量 API 实例的在途限额设为 2,800，每主体限额设为每分钟 2,000,000，令牌有效期 60 分钟。连接池上限 256、下限 96，Server GC 堆数 8。Redis 连接串为空。
- VictoriaMetrics `1.159.0` 只监听回环地址，接收 API 的实际 OTLP 度量。按 `GET`、`http` 和 API 实例 ID 读取原始一秒样本。正式运行前，项目校验器已读取并确认同一实例的区间向量。获得 `LoadBudgetsMet` 后，官方入口才查询同一个稳态窗口。 [VictoriaMetrics OTLP 接入说明](https://docs.victoriametrics.com/victoriametrics/integrations/opentelemetry/)

```powershell
$run = Join-Path $env:TEMP 'fullnet-dual-provider-inflight-2k-20261227'
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Migrator/Full.NET.Host.Migrator.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
& (Join-Path $run 'measure-provider.ps1') -Provider SqlServer -Iteration 3 -Candidates 2300,2400,2500,2600
& (Join-Path $run 'measure-provider.ps1') -Provider MySql -Iteration 1 -Candidates 2300,2400,2500,2600
```

`measure-provider.ps1` 调用 `dotnet Full.NET.Host.Migrator.dll --seed development`，检查 `/health/ready`，在允许的 Origin 上登录并确认 `/api/v1/me` 返回 200。短测结果用于选取正式 VU 数，随后执行 `node eng/load/run-read-capacity.mjs <当轮 manifest.json> <本机指标地址>`。每轮保留官方 JSON、原始在途向量、校准结果、主机采样及清理日志。证据目录为系统临时目录 `fullnet-dual-provider-inflight-2k-20261227`。

## SQL Server

2,300 VU 短测取得 27 个在途样本，峰值 2,242，稳态错误率为 0。正式窗口为 `2026-12-27T05:09:01.759Z` 至 `2026-12-27T05:19:01.759Z`。官方入口返回 `SampledTargetAndLoadBudgetsMet`，Node 和 k6 均退出 0。

| 指标 | 正式实测 |
| --- | ---: |
| VU | 2,300 |
| 请求数 | 7,743,838 |
| 请求/秒 | 12,902.74 |
| HTTP 与业务错误率 | 各 0.02336% |
| P50 / P95 / P99（ms） | 172.11 / 250.34 / 278.17 |
| 应用在途峰值 / 平均 | 2,275 / 2,079.18 |
| 达到 2,000 的样本 / 总样本 | 562 / 599 |

起跑前可用物理内存 29.27 GiB，18080 相关 `TIME_WAIT` 为 1，API 就绪检查返回 200。稳态最低采样可用内存为 26.49 GiB。1,809 条连接拒绝告警集中在起跑后的最初两秒，测后就绪仍为 200。`sqlserver-run3` 保留完整报告和清理记录。测量库已删除，私有实例、诊断 API 和指标进程均已停止，LocalDB 实例已删除。

## MySQL

独立 MySQL 服务监听 `127.0.0.1:50898`，最大连接数为 384，InnoDB 缓冲池为 1 GiB。首个 2,300 VU 短测稳态错误率为 8.28%，应用在途采样峰值为 425。随后的 2,400 VU 短测稳态错误率为 0，取得 27 个样本，在途峰值为 2,067。正式窗口为 `2026-12-27T05:21:34.263Z` 至 `2026-12-27T05:31:34.263Z`。官方入口返回 `SampledTargetAndLoadBudgetsMet`，Node 和 k6 均退出 0。

| 指标 | 正式实测 |
| --- | ---: |
| VU | 2,400 |
| 请求数 | 6,032,208 |
| 请求/秒 | 10,050.86 |
| HTTP 与业务错误率 | 各 0.03652% |
| P50 / P95 / P99（ms） | 196.00 / 302.61 / 422.87 |
| 应用在途峰值 / 平均 | 2,137 / 1,408.65 |
| 达到 2,000 的样本 / 总样本 | 208 / 600 |

起跑前可用物理内存 29.96 GiB，18080 相关 `TIME_WAIT` 为 149，API 就绪检查返回 200。稳态最低采样可用内存为 25.61 GiB。2,203 条连接拒绝告警集中在起跑的第一秒，测后就绪仍为 200。`mysql-run1` 保留完整报告和清理记录。测量库已删除，确认剩余同名数据库为 0，MySQL、诊断 API 和指标进程均已停止。

两库均在原 10 分钟窗口通过发生器预算并观测到至少 2,000 个应用在途请求。上述样本记录观测到的在途分布。开环、Soak 与完整容量清单仍未执行完成，`Capacity-not-verified` 保持，CDC 切流关闭。
