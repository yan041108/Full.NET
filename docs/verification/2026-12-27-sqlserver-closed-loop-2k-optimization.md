# SQL Server 2K 闭环读取门禁复测（2026-12-27）

官方发生器返回 `LoadBudgetsMet`。2,000 VU 连续运行完整的 10 分钟稳态，HTTP 和业务错误率均为零，三项延迟均达标。容量状态为 `Capacity-not-verified`。

## 环境与执行

- 仓库位于 `E:\wwwroot\github\Full.NET`，分支 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。最终测段使用包含本轮 Identity 优化的工作区 Release 构建。
- Windows 主机为 i9-14900K、32 个逻辑处理器、63.69 GiB 内存。单副本 .NET 11 Release JIT API 与 Linux k6 v1.8.3 在同一 Docker 网络命名空间。Windows 入口继续映射为 `http://127.0.0.1:18080`。SQL Server 2022 CU14 使用复用容器 `fullnet-it-mssql`，Migrator 通过隔离映射 `55165` 访问测量库，正式 API 经 Docker bridge 访问同一库。
- SQL Client 连接池上限 256、下限 96，Server GC 堆数 8。Development 模式下采用单个引导账号、60 分钟访问令牌、每主体 2,000,000 请求/分钟。Redis 连接串为空，CDC 切流关闭。请求校验、日志采样和官方 profile 预算照常运行。
- 正式测前可用物理内存 23.24 GiB，Windows `TIME_WAIT` 63 条，其中 18080 相关 13 条。API 端口监听和 `/health/ready` 均已确认，测后就绪仍为 200。测中采样最低可用内存 21.30 GiB。正式启动约 12 秒时 Linux 18080 相关 `TIME_WAIT` 为 1,710 条，后续抽样为 0–2 条。

以下命令为本轮入口。构建项目与测量日志输出写入独立系统临时目录。

```powershell
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Migrator/Full.NET.Host.Migrator.csproj -c Release --nologo -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/build"
dotnet Full.NET.Host.Migrator.dll --seed development
& (Join-Path $run 'measure.ps1') -Mode official -Pool 256 -MinPool 96 -GcCount 8 -Linux -LinuxGenerator -Label official-linux
```

`measure.ps1` 在 API 容器内以 `FULLNET_READ_CLOSED_VUS=2000` 调用 `node eng/load/run-read-capacity.mjs /load/official-linux-manifest.json --k6-only`。预热单独执行，结果独立保存。Migrator 执行 404 条脚本，Development 播种成功。API 和 Migrator 的 Release 构建均为零警告、零错误。

## 官方 10 分钟稳态

| 指标 | 上次官方窗口 | 本次官方窗口 | 门槛 |
| --- | ---: | ---: | ---: |
| 请求数 | 3,069,392 | 6,789,581 | |
| 吞吐量（请求/秒） | 5,113.09 | 11,314.54 | |
| HTTP 错误率 | 0.0540% | 0% | < 1% |
| 业务错误率 | 0.0540% | 0% | < 1% |
| P50（ms） | 425.96 | 63.86 | < 200 |
| P95（ms） | 541.36 | 418.54 | < 500 |
| P99（ms） | 589.88 | 513.94 | < 1,000 |

稳态 UTC 窗口为 `2026-12-26T22:59:13.322Z` 至 `2026-12-26T23:09:13.322Z`。Node 与 k6 均退出 0，发生器进程耗时 603.456 秒，k6 告警文件为空。历史数据见[上次官方复测](2026-12-26-sqlserver-closed-loop-2k.md)。两次结果包含代码、运行拓扑和连接池配置的差异。

## 优化和短诊断

- 普通 JWT 的 `/api/v1/me` 在权威会话查询中一并读取资料。只有账号、会话、安全戳和作用域校验通过后，资料才能在当前请求中复用。OIDC 继续按已验证身份读取资料。
- 权限目录在启动时准备两种已排序的超级管理员权限快照。普通身份通过已索引的精确权限码筛选其令牌中的权限声明。
- SQL Server 执行统计中，合并前的会话查询和资料查询各为 976,949 次。随后一次短诊断增加了 328,053 次合并查询，对应 328,052 次 k6 请求及一次 API 探测。两条原查询计数均未增加。

| 独立短诊断 | P50（ms） | P95（ms） | P99（ms） |
| --- | ---: | ---: | ---: |
| 初始代码，Windows API 和 k6，池上限 100 | 390.38 | 479.07 | 501.96 |
| 初始代码，Windows API 和 k6，池上限 256 | 284.33 | 503.55 | 544.96 |
| 合并会话与资料，Windows API 和 k6，池上限 256 | 277.44 | 351.96 | 390.03 |
| 两项代码优化，Windows API 和 k6，池上限 256，GC 堆数 8 | 236.16 | 287.57 | 311.79 |
| 两项代码优化，Linux API 和 k6 同网络命名空间，池上限 256，GC 堆数 8 | 69.59 | 273.55 | 348.43 |

成功请求热路径从两次权威 SQL 等待减到一次。身份、租户与权限的请求边界仍独立校验，权限快照和 JSON 序列化保持原响应契约。

## 应用实际在途

发生器首次达标后，保持 2,000 VU、相同 API 构建和拓扑，启用 API 到隔离 Prometheus 的 OTLP 指标导出。用 `node eng/load/run-read-capacity.mjs /load/application-linux-manifest.json <Prometheus 地址>` 运行第二个完整稳态窗口，由官方入口在 k6 达标后查询同一窗口的原始样本。

- UTC 稳态窗口为 `2026-12-26T23:10:41.388Z` 至 `2026-12-26T23:20:41.388Z`。6,683,511 次请求，11,137.05 请求/秒，HTTP 和业务错误率均为 0%。P50、P95、P99 分别为 65.02、429.35、527.21 ms，k6 退出 0。
- 同一实例的 `http_server_active_requests` 取得 600 个对齐样本，实际在途峰值 1,770。官方联合报告为 `TargetNotObserved`，Node 退出 1。容量状态继续为 `Capacity-not-verified`。

## 聚焦验证与清理

| 执行入口 | 实际结果 |
| --- | --- |
| `pnpm test:dotnet:unit -- --filter <会话与权限用例> --minimum-expected-tests 20` | 43/43 通过，含请求内资料复用、身份匹配与下一请求撤销。 |
| `pnpm test:dotnet:architecture -- --filter <全局 SQL 登记和会话 AOT 参数> --minimum-expected-tests 2` | 24/24 通过。 |
| `pnpm test:aot:analyzers` | 通过。Native AOT 发布尝试停在 Docker 创建容器阶段，原生运行未验证。 |
| `dotnet Full.NET.IntegrationTests.dll --filter <双库登录、语言偏好、OIDC MFA>` | SQL Server、MySQL 的语言偏好和 OIDC MFA/撤销共 4 项通过。两项完整登录用例首先失败于 OIDC 关闭时的菜单期望。修正断言后，标准入口受 Docker/Testcontainers 超时阻塞。随后在现有隔离端口上用原有测试工厂和完整断言完成 SQL Server 与 MySQL 的登录验证，两项均通过。 |
| Windows Release JIT，隔离 SQL Server 的登录、`GET /api/v1/me`、`GET /api/v1/navigation` | 冒烟通过，资料版本 1、权限 573 项。显式关闭 OIDC 时返回 115 个导航节点，OIDC 专属导航为零。 |
| PostgreSQL 和 Oracle 附加数据库聚焦集成 | PostgreSQL 17.12 改用本机隔离夹具后 1/1 通过，覆盖登录和 `/api/v1/me`。Oracle 聚焦重试未能创建夹具容器，运行未验证。 |

原始证据位于系统临时目录 `fullnet-sqlserver-2k-opt-b4ed58b`。保留两份官方 JSON、清单、短诊断摘要、宿主采样、k6 告警、API 日志摘录、验证日志与执行脚本。续验后已删除可重建的临时构建目录和官方测段的大日志。测量库 `fullnet_measure_2k_b4ed58b` 已确认删除，诊断 API 与 Prometheus 已停止并移除。复用 SQL Server 和 MySQL 容器保留。

MySQL 容量、开环、Soak、现场 7 项和真实邮件及支付渠道均未验证。CDC 切流保持关闭。

## 双库登录补验

Docker 创建容器的探针无响应。补验通过已存在的 SQL Server 55165 和 MySQL 49964 映射为各提供程序建立独立随机名称的测试库，再用 `FullNetApiFactory.InitializeAsync(useSchemaTemplate: false)` 执行迁移和引导，调用仓库现有的 `IdentityApiAssertions.VerifyLoginAsync`。

```powershell
& (Join-Path $env:TEMP 'fullnet-2k-login-continuation-b4ed58b/run.ps1') -Provider SqlServer
& (Join-Path $env:TEMP 'fullnet-2k-login-continuation-b4ed58b/run.ps1') -Provider MySql
```

两个调用均完成登录契约断言并清理各自的数据库。日志为该临时目录下的 `login-SqlServer-rerun.log` 和 `login-MySql-rerun.log`。这批验证采用 JIT 测试宿主。

## PostgreSQL 补验

使用 EDB PostgreSQL 17.12 Windows x64 便携二进制，SHA-256 核对一致，`initdb.exe`、`pg_ctl.exe` 和 `postgres.exe` 的发布者签名验证通过。用全新临时数据目录启动 PostgreSQL，实际监听 `127.0.0.1:51770`。 [二进制下载页](https://www.enterprisedb.com/download-postgresql-binaries) · [发布者 SHA-256](https://get.enterprisedb.com/postgresql/postgresql-17.12-4-windows-x64-binaries.zip.sha256)

通过仓库既有本机 PostgreSQL 夹具执行下列聚焦用例。

```powershell
& (Join-Path $env:TEMP 'fullnet-2k-login-continuation-b4ed58b/run-postgres.ps1')
# 测试选择器
# FullyQualifiedName~AdditionalDatabaseProviderTests.Bootstrap_and_execute_application_commands&Name~PostgreSql,False,False
```

测试退出 0，1 个通过，零失败、零跳过，耗时 46.753 秒。用例覆盖实际 PostgreSQL 上的迁移、引导、登录和 `GET /api/v1/me`。测试完成后查询到的残留测试库数为 0，临时服务器已停止，数据目录及已验证的下载包和解压二进制已清理。保留 `postgres-focused.trx`、`postgres-focused.log`、`postgres-preflight.log` 和停机记录。Oracle 和 Linux Native AOT 运行仍未验证。

## AOT 条件编译的 PostgreSQL 运行补验

用 `-p:FullNetAotAnalysis=true` 构建 Release Host.Api，确认编译产物包含 `ReadCurrentUserAccessSessionRecord`，其查询执行路径采用 AOT 静态物化。启动 Windows JIT 进程，连接独立 PostgreSQL 17.12 临时实例。使用 Release Migrator 完成迁移及 Development 播种。

```powershell
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release --nologo -p:FullNetAotAnalysis=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$run/analysis-build"
& (Join-Path $run 'run-aot-postgres.ps1')
```

构建零警告、零错误。健康探针、登录和 `GET /api/v1/me` 均返回 200。资料版本为 1，语言为 `zh-CN`，返回 573 个权限码。撤销隔离库中的唯一测试会话后，使用同一令牌的下一次 `GET /api/v1/me` 返回 401。测试库已删除，PostgreSQL 残留测试库为 0，API 与临时数据库进程均已停止。证据在系统临时目录 `fullnet-2k-native-oracle-b4ed58b` 的 `aot-postgres-summary.json`、`aot-postgres-cleanup.log` 和构建日志中。

Docker Desktop 正常重启和再次启动均超时。后端日志定位到 `wsl.exe -l -v --all` 超时，定向停止 Docker 发行版也超时。续验结束时 Docker 引擎尚未恢复，SQL Server 55165 登录探测和 MySQL 49964 协议问候均超时。本轮没有取得 Oracle 和 Linux Native AOT 的真实运行结果。PostgreSQL 便携二进制、临时数据目录及可重建的构建产物已清理。
