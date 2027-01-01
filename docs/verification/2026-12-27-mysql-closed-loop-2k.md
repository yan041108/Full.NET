# MySQL 2K 闭环读取门禁（2026-12-27）

官方发生器返回 `LoadBudgetsMet`。2,000 VU 连续完成 10 分钟稳态，Node 和 k6 均退出 0。容量状态为 `Capacity-not-verified`。

## 环境与命令

- 工作区为 `E:\wwwroot\github\Full.NET` 的 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，Release 构建取当前工作区源码。Host.Api 和 Host.Migrator 均为零警告、零错误。
- i9-14900K，32 个逻辑处理器和约 64 GiB 内存。Windows Release JIT 单副本 API 监听 `127.0.0.1:18080`，k6 `1.8.3` 为 Windows amd64 官方发行版。独立 MySQL Community Server `8.0.46` 在 `127.0.0.1:58364` 上运行，使用独立空库并执行 Development 播种。
- MySQL 最大连接数 384，InnoDB 缓冲池 1 GiB，API 应用连接池上限 256、下限 96，Server GC 堆数 8。Development 每主体允许 2,000,000 请求/分钟，单用户访问令牌有效期 60 分钟。Redis 连接串为空，CDC 切流关闭。

```powershell
$run = Join-Path $env:TEMP 'fullnet-mysql-closed-loop-2k-20261227'
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Migrator/Full.NET.Host.Migrator.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
& (Join-Path $run 'measure-mysql.ps1') -Repository 'E:\wwwroot\github\Full.NET'
```

`measure-mysql.ps1` 执行 `dotnet Full.NET.Host.Migrator.dll --seed development`，检查 `/health/ready`、按允许的 Origin 登录并确认 `GET /api/v1/me` 返回 200，随后运行独立短诊断和正式入口。正式入口为 `node eng/load/run-read-capacity.mjs "$run/manifest.json" --k6-only`，进程内设置 `FULLNET_READ_CLOSED_VUS=2000`，使用仓库原有 `2k.json`。

## 官方稳态结果

窗口为 `2026-12-27T04:16:05.484Z` 至 `2026-12-27T04:26:05.484Z`，目标路径为 `GET /api/v1/me`。

| 指标 | 实测 | 门槛 |
| --- | ---: | ---: |
| 请求数 | 5,887,577 | |
| 吞吐量（请求/秒） | 9,810.36 | |
| HTTP 错误率 | 0.02784% | < 1% |
| 业务错误率 | 0.02784% | < 1% |
| P50（ms） | 162.96 | < 200 |
| P95（ms） | 263.83 | < 500 |
| P99（ms） | 382.73 | < 1,000 |

正式窗口起始阶段出现 1,639 次连接拒绝，stderr 告警全部出现在起跑后约 6 秒内。短诊断独立记录 62,271 次连接拒绝，HTTP 错误率 12.55%。正式测前可用物理内存 30.21 GiB，`TIME_WAIT` 共 559 条，其中 18080 相关 180 条，监听和就绪检查通过。采样最低可用物理内存为 25.32 GiB。稳态后半段多个样本中 18080 相关 `TIME_WAIT` 为 0–1 条，测后就绪仍为 200。

首次配置启动在读取引导夹具标识时中止。第二次完成迁移、登录和准备，但发生器下载未准备就绪，未进入短诊断。正式一轮使用与发布方 SHA-256 一致的 k6 官方 ZIP，从空库重跑上述路径。三次的独立测量库均已删除，API 和 MySQL 进程已停止。

原始 JSON、主机采样和 k6 告警保存在系统临时目录 `fullnet-mysql-closed-loop-2k-20261227`。SQL Server 官方发生器运行于 Linux 容器，本轮 MySQL 发生器运行于 Windows。 [SQL Server 官方 2K 闭环复测](2026-12-27-sqlserver-closed-loop-2k-optimization.md)

## 应用实际在途

首轮门槛通过后，在同一 Windows 主机以相同 Release 构建、数据库版本、连接池和官方 profile 再跑完整窗口。Prometheus Windows 发行包下载超时，改用 `dotnet-counters 11.0.756701` 附加到当次 API PID，每秒读取 `Microsoft.AspNetCore.Hosting` 的 `http.server.active_requests`，筛选 GET 和 HTTP 标签。该操作保留官方 k6 发生器报告，应用侧结果使用采集的原始 CSV。 [dotnet-counters 用法](https://learn.microsoft.com/zh-cn/dotnet/core/diagnostics/dotnet-counters) · [ASP.NET Core 内置在途指标](https://learn.microsoft.com/zh-cn/aspnet/core/log-mon/metrics/built-in-http)

```powershell
& (Join-Path $run 'measure-mysql-with-counters.ps1') -Repository 'E:\wwwroot\github\Full.NET'
& (Join-Path $run 'summarize-local-inflight.ps1') -EvidenceDirectory (Join-Path $run 'inflight-local-counters')
```

- 稳态窗口为 `2026-12-27T04:30:59.435Z` 至 `2026-12-27T04:40:59.435Z`。Node 与 k6 均退出 0，返回 `LoadBudgetsMet`。共 5,664,058 次请求，9,437.79 请求/秒。HTTP 和业务错误率均为 0.02689%，P50/P95/P99 为 174.13/262.02/379.16 ms。
- 稳态内取得 599 个连续的一秒在途样本。平均 1,227.52，在途采样峰值 1,798，达到 2,000 的样本为 0。工具提示了直方图跟踪上限，所需指标是 UpDownCounter，筛选后样本无重复或缺秒。Prometheus 联合报告未执行。
- `inflight-local-counters` 保留 k6 JSON、原始 `active-requests.csv`、窗口摘要和资源清理记录。测试库删除后查询剩余数为 0，API、MySQL 和计数器进程均已退出。可重建构建、发布包和临时数据库文件已清理。

容量继续为 `Capacity-not-verified`。MySQL 开环和 Soak、Oracle、Linux Native AOT FAQ 和 publication E2E、现场 7 项及真实邮件和支付渠道仍未验证。
