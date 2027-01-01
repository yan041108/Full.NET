# PostgreSQL 与 Oracle 应用联合恢复复验

本轮在 `main` 上执行，基线为 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，任务快照为 `pg-oracle-application-recovery-20261228`。Windows x64 使用 .NET SDK 11.0.100 和 Docker Desktop 29.10.2。数据库镜像为 `postgres:17-alpine` 和 `gvenzl/oracle-free:23-slim-faststart`。对象存储使用 `ghcr.io/coollabsio/minio:RELEASE.2025-10-15T17-29-55Z`，镜像摘要为 `sha256:69b55a1c1c5dc285ce04db96689f5b2102317fc77a50680a1874ca6efd1c87f9`。

沿用已有的隔离输出目录，从当时工作区重新构建 Release，零警告、零错误。测试通过 JIT API 宿主访问专用数据库容器，从 PostgreSQL 逻辑归档恢复到独立数据库，从 Oracle Data Pump 归档恢复到独立 Schema。6 项全部通过，零失败、零跳过，总计 5 分 52.067 秒。

| 恢复场景 | PostgreSQL 耗时 | Oracle 耗时 | 核对结果 |
| --- | ---: | ---: | --- |
| OIDC 签名与撤权 | 13.6 秒 | 1 分 50.1 秒 | 缺少活动签名密钥时拒绝同步策略。导入密钥后，恢复的 JWKS 可以验证原 ID Token。重放备份点后的撤权后，原访问令牌被拒绝，原刷新令牌返回 `invalid_grant`，同用户的另一客户端仍可访问和刷新。 |
| S3 对象与文件元数据 | 20.8 秒 | 1 分 41.6 秒 | 从独立源桶取出归档对象，核对大小和 SHA-256。对象尚未写入目标桶时，下载返回文件不存在。写入后可按原 Provider 下载相同字节，只有列表权限的账号下载被拒绝，备份点后的文件未进入恢复端。 |
| 退款、本地文件和 Data Protection 密钥 | 13.2 秒 | 1 分 32.0 秒 | 恢复后 API 就绪、登录和授权下载通过，使用原证书和 Key Ring 解密商户凭据。模拟渠道沿用原退款编号完成状态核对，提交退款一次，恢复库产生一条退款资金事实。 |

```powershell
$filter = '(FullyQualifiedName~PaymentRefundBackupRecoveryApiTests&(Name~PostgreSql|Name~Oracle))|FullyQualifiedName~IdentityOidcBackupRecoveryTests|FullyQualifiedName~S3DatabaseRecoveryTests'
dotnet $integrationAssembly --filter $filter --minimum-expected-tests 6 --report-trx
```

原始 TRX、发现清单和程序集摘要保存在系统临时目录 `fullnet-pg-oracle-application-recovery-20261228`。测试前后的测试程序集、API、迁移、种子、数据库提供程序和受测业务模块摘要一致。本轮专用数据库与对象存储容器已回收。

下一阶段在目标环境验收备份调度与保留、实际对象桶和秘密系统、可信撤权来源、外部渠道回执及 RPO/RTO，并单独完成生产 CDC 切流与回退和容量验证。生产容量状态维持 `Capacity-not-verified`。[应用恢复与验收回执](../operations/application-recovery.md#联合演练回执复核)

## 套餐回执的主备切换与备份恢复

2026-12-30 在 `main` 工作区执行，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-oracle-primary-failover-20261230`。Release 构建零警告、零错误。[两项 JIT 服务层集成测试](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Recovery.cs)全部通过，零失败、零跳过，总计 1 分 54.734 秒。执行前后测试程序集、用例、数据库夹具、回执实现及两库迁移 397 的摘要一致。

| 场景 | 用例耗时 | 实测结果 |
| --- | ---: | --- |
| PostgreSQL 17 同步流复制 | 8.919 秒 | 基础备份后确认备库处于同步流复制状态，主库使用 `remote_apply`。此后创建并更新套餐，两端的两条回执主键一致。停止主库后，原服务和独立连接池均拒绝只读备库。手动执行 `pg_promote` 后，原服务使用相同的双主机连接串和 `Target Session Attributes=read-write` 读到版本 2。 |
| Oracle Free 23 Data Pump | 1 分 44.203 秒 | 导出后把源套餐更新到版本 3，再导入同一 PDB 内的独立 Schema。恢复端只有版本 2 和原有两条回执。恢复端单独写入版本 3 后，源端仍保留自己的版本 3，两端套餐名称不同。 |

两库恢复后重跑迁移均执行零条脚本。同一操作人重发原创建和更新请求分别取回版本 1 和 2。更改原请求内容触发请求冲突，换操作人使用旧版本触发版本冲突，回执主键集合不变。新请求成功更新至版本 3，回执增至三条。

复验时使用当前 Release 集成程序集，仅执行这两项。

```powershell
$filter = 'FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_package_receipts_survive_standby_promotion|FullyQualifiedName~AdditionalDatabaseCommitReplyTests.Oracle_package_receipts_survive_data_pump_restore'
dotnet $integrationAssembly --filter $filter --minimum-expected-tests 2 --timeout 12m
```

用例耗时包含建库、迁移及断言，不能作为 RTO。PostgreSQL 演练使用同机容器、停机和手动提升，未验证自动选主、网络分区或旧主库重新加入。Oracle 仅验证逻辑恢复。目标环境的主备切换、RPO/RTO 和容量仍需单独验收。

## PostgreSQL 自动选主与旧主库重新加入

2026-12-30 在同一 Git 基线上新增[自动切换用例](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.AutoFailover.cs)，任务快照 `pg-oracle-auto-failover-20261230`。三个 PostgreSQL 17 节点由 Patroni 管理，另有三个 etcd 成员。每轮使用独立 Docker 网络，管理端口不映射到宿主机。[测试配置](../../tests/Full.NET.IntegrationTests/Data/PostgreSqlHa/patroni.yml)启用严格同步和 `remote_apply`，只用于本机演练。

**停主前核对候选资格。** 首次完成写入后，仅凭 PostgreSQL 的 `sync_state='sync'` 判断集群就绪，停主后两个备库都未接管，等待 75 秒超时。同步复制状态和 Patroni 的候选成员登记存在时间差。复验同时要求一台备库通过 [Patroni 同步状态检查](https://patroni.github.io/latest/rest_api.html)，并在该节点查到两条原始回执。停主后必须由这台备库接管，另一台成为新的同步备库。参见 [Patroni 同步模式](https://patroni.github.io/latest/replication_modes.html)。

**预构建镜像实测。** 在独立目录还原并构建 Release，零警告、零错误。使用 PostgreSQL 17.12、Patroni 5.0.0 和 etcd 3.7.4，一项通过，零失败、零跳过，用例耗时 1 分 03.014 秒。强制停止 `pg1` 后确认退出码 137，未调用提升命令。`pg2` 取得领导权，`pg3` 成为同步备库。原应用作用域沿用三主机连接配置，重放版本 1、2 的请求后回执主键集合未变，随后单次写入版本 3。重启原容器时日志显示 `pg_rewind` 退出码为 0，`pg1` 以只读备库身份重新加入并追平。再次写入版本 4 后，三节点的四条回执主键逐条一致。

**默认镜像构建复验。** 首次从仓库外的隔离目录运行时未指定源码根目录，测试未能定位 Dockerfile。设置测试根目录后，Testcontainers 从仓库构建镜像并再次完成同一用例，一项通过，零失败、零跳过，耗时 1 分 29.030 秒。两种路径使用同一测试程序集，SHA-256 为 `230dec1592d4bccc0d23559696f67dc8e82290284135050e506a51d0f15e7a46`。执行前后测试源码、镜像配置、数据库访问、迁移和租户程序集摘要一致。

此处仅验证同机容器中的 JIT 服务层，所有 etcd 成员均保持可用。用例耗时含启动、建库和检查，不能作为 RTO。目标环境的网络分区、协调服务失去多数派、跨主机隔离、TLS、API 和 Worker 切换、RPO/RTO 与容量需另外验收。

复验需使用 JIT 方式重新构建集成测试及依赖。若共享输出曾用于 AOT 分析，单独重编测试项目可能使 Dapper 仍走原生映射路径。默认用例从[测试镜像目录](../../tests/Full.NET.IntegrationTests/Data/PostgreSqlHa/Dockerfile)构建临时镜像，需要访问 Alpine 和 PyPI。离线时可通过 `FULLNET_TEST_POSTGRES_HA_IMAGE` 指定由同一目录预构建的本地镜像。若程序集位于仓库外，需将 `FULLNET_TEST_REPOSITORY_ROOT` 指向包含 `Full.NET.slnx` 的目录。

```powershell
$env:FULLNET_TEST_REPOSITORY_ROOT = (Get-Location).Path
dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj -c Release -p:FullNetAotAnalysis=false
if ($LASTEXITCODE -ne 0) { throw '集成测试构建失败' }
$filter = 'FullyQualifiedName=Full.NET.IntegrationTests.Data.AdditionalDatabaseCommitReplyTests.PostgreSql_package_receipts_survive_automatic_failover_and_rejoin'
dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter $filter --minimum-expected-tests 1 --timeout 8m
```

## PostgreSQL 主库与 etcd 网络分区

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，快照 `pg-partition-20261230`。在独立临时目录中还原和构建 JIT Release，零警告、零错误。[两项定向集成测试](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.AutoFailover.cs)全部通过，零失败、零跳过。强制停主回归耗时 1 分 25.440 秒，协调网络分区耗时 52.785 秒，合计运行 2 分 19.614 秒。执行前后源码、镜像配置、测试和业务程序集摘要一致。

分区用例使用独立的数据库网络和 etcd 网络。只断开 `pg1` 的 etcd 网卡，保留 SQL、复制和 Patroni 管理通道。各节点在本机同一 Docker 环境中，以下时间取自容器 UTC 日志。

| 时刻 | 观测结果 |
| --- | --- |
| 22:42:30.773 | Patroni 登记 `pg3` 为同步备库。断网前，原主库事务对版本 2 的套餐执行 `SELECT … FOR UPDATE`。断开协调网络后，同一事务仍能锁定该行。 |
| 22:42:51.270 至 22:42:51.316 | 多次重连和域名解析失败后，`pg1` 因无法访问协调服务主动降级。数据库终止旧连接并完成停机。用例在容器内确认停写，随后直查另外两个节点均仍在恢复中，原持锁会话再次执行命令失败。 |
| 22:42:52.492 至 22:42:54.222 | `pg1` 开始接受只读连接。`pg3` 于 22:42:53.075 收到提升请求，随后 `pg2` 成为同步备库。新主接管后和写入版本 3 后，均再次确认原主库未恢复可写。 |

全程未修改应用连接配置。版本 1、2 的请求重放不增加回执。恢复协调网络后，原主库以只读备库身份追平版本 3，再次更新到版本 4 后，三节点回执主键集合一致。

**限制。** 旧主库完成停机与新主库收到提升请求的日志相隔 1.759 秒。该值只描述本轮事件顺序，不能当作安全裕量或 RTO。断网同时影响了 etcd 名称解析，未单独模拟仅丢包且 DNS 正常的情况。本轮未观察到双主，尚未验证 etcd 失去多数派、跨主机网络分区、进程冻结和目标部署的写端隔离。

复验沿用上节构建方式，在仓库根目录执行以下两项。

```powershell
$filter = 'FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_primary_losing_etcd_is_fenced_before_failover|FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_package_receipts_survive_automatic_failover_and_rejoin'
dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter $filter --minimum-expected-tests 2 --timeout 14m
```

## etcd 失去多数派与恢复写入

2026-12-30 在 `main` 的 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 工作区验证，任务快照 `pg-etcd-quorum-20261230`。本机三个 PostgreSQL 实例使用 Patroni 严格同步模式，三个 etcd 成员保留各自的数据目录。用例逐个停止和重新启动原 etcd 容器，未手动提升数据库节点。

| 可用 etcd 成员 | 观测与断言 |
| --- | --- |
| 3 → 2 | 停止 `dcs3` 后仍能通过健康检查。应用创建并更新套餐，主库和登记的同步备库均有版本 1、2 的两条回执。 |
| 2 → 1 | 在主库事务内改名但不提交，再停止 `dcs2`。`dcs1` 仍能返回版本信息，健康检查失败。原主库降级，原事务无法继续执行。确认三节点均停机或处于只读恢复状态后，再持续采样至少 22 秒，覆盖配置中的 20 秒租期和一次额外的选主循环。期间未观察到可写节点。原应用的更新请求和独立连接池的新写连接均失败。 |
| 1 → 2 | 只重启 `dcs2`，确认两个成员健康。此次由原主库 `pg1` 恢复写入，另外两台均在流复制，`pg2` 登记为同步备库。读回原名称和版本 2，未提交的改名及停写期间的请求均未生效。原请求重放没有新增回执，版本 3 在 `dcs3` 离线时已写入并复制到两台备库。 |
| 2 → 3 | 恢复 `dcs3` 后三个成员均通过健康检查。应用继续使用原连接配置写入版本 4，三节点的四条回执主键逐条相同。 |

独立目录 JIT Release 构建零警告、零错误。仅执行[高可用测试](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.AutoFailover.cs)中直接受影响的三项。强制停主用时 1 分 03.575 秒，单节点协调网络分区用时 53.606 秒，[多数派丢失与恢复](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Quorum.cs)用时 1 分 07.359 秒。合计 3 分 04.911 秒，三项通过，零失败、零跳过。执行前后的源码、镜像配置及受测程序集摘要一致。

以上为同机容器、存储完好和服务层访问的结果。停写后的采样不能证明失去多数派瞬间即停止写入。未覆盖协调数据丢失、跨主机分区、进程冻结、生产入口切换或目标 RPO/RTO。

沿用上节构建方式，定向复验命令如下。

```powershell
$filter = 'FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_losing_etcd_quorum_fences_writes_until_majority_returns|FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_primary_losing_etcd_is_fenced_before_failover|FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_package_receipts_survive_automatic_failover_and_rejoin'
dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter $filter --minimum-expected-tests 3 --timeout 18m
```

## PostgreSQL 主库冻结与外部隔离

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-primary-freeze-20261230`。沿用本机三个 PostgreSQL 节点和三个 etcd 成员，在容器外暂停整个旧主库，覆盖 PostgreSQL 与 Patroni。协调服务和另外两个数据库节点保持运行。

1. 在 `pg1` 的独立事务中修改版本 2 的套餐名称。确认容器处于暂停状态后，旧会话发起提交。
2. 在旧容器仍暂停时，原同步备库 `pg2` 自动接管，通过可写和同步复制检查，保留原来的两条回执。再次检查 `pg1`，其容器主进程 PID 未变，旧会话的提交仍在等待应答。
3. 测试控制器从外部强制停止 `pg1`，确认退出码为 137，容器已停止且不再暂停。旧提交返回 `NpgsqlException`。此后才允许应用恢复写入。原连接配置读到版本 2 和原名称，历史请求重放未新增回执。新请求提交版本 3 并复制到 `pg3`。
4. 以原数据目录重新启动 `pg1`。日志显示 `pg_rewind` 退出码为 0，旧节点在时间线 2 恢复流复制。确认它只读且追平后，应用提交版本 4。直查三台数据库，套餐 ID 对应的名称、版本及四条回执主键均一致。

独立目录 JIT Release 构建零警告、零错误。[冻结用例](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Freeze.cs)耗时 57.796 秒，[强制停主回归](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.AutoFailover.cs)耗时 1 分 29.650 秒。两项通过，零失败、零跳过，合计 2 分 27.811 秒。执行前后的源码、测试镜像配置及受测程序集摘要一致。

**适用范围**　本次由测试控制器显式终止旧进程。未直接解冻带有待决提交的旧进程，未验证生产环境自动隔离、跨主机故障或目标 RPO/RTO。驱动异常本身不能证明提交结果，仍需核对权威业务数据和回执。

沿用上节构建方式，定向复验以下两项。

```powershell
$filter = 'FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_frozen_primary_is_fenced_before_writes_resume|FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_package_receipts_survive_automatic_failover_and_rejoin'
dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter $filter --minimum-expected-tests 2 --timeout 14m
```

## PostgreSQL 切换期间的 API 与 Worker 恢复

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-host-continuity-20261230`。[宿主集成用例](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Hosts.cs)沿用[强制停主和重新加入场景](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.AutoFailover.cs)。本机三个 PostgreSQL 17 节点由 Patroni 和三个 etcd 成员协调，启用严格同步复制。API 测试宿主与 Worker 测试宿主在同一 JIT 测试进程内运行，使用独立连接池、相同的多主机写端配置和测试 Redis。Worker 只启动正式的 `OutboxProcessor` 后台循环，轮询间隔设为 250 毫秒，空闲退避上限为 1 秒。

1. 用仅有站内信收发权限的 Host 会话发出第一条消息，独立事务锁住其 Outbox 行。启动 Worker 后发送第二条，确认第一条领取 0 次，第二条已领取 1 次并处理完成。切换前就绪返回 200。
2. 强制停止 `pg1`，退出码 137。原行锁随会话释放。API 的 `/health/ready` 返回 503，`/health/live` 返回 200。后台循环记录轮询失败。
3. 同步备库 `pg2` 接管后，就绪恢复为 200。先确认原 Worker 已补处理第一条事件，再用同一令牌发送第三条。三次发送均返回 201，各只提交一次 HTTP 请求。收件箱总数为 3，消息 ID 集合与三次响应一致。
4. `pg1` 以只读备库身份在时间线 2 恢复流复制。直连三节点，逐条解码站内信事件的 MemoryPack 载荷，核对消息 ID、收件人、Host 作用域及标题。每个节点均有三条匹配事件，各领取 1 次，有处理时间，未进入死信且租约已释放。

隔离 JIT Release 构建零警告、零错误。宿主用例耗时 1 分 13.964 秒，原强制停主回归耗时 1 分 28.188 秒。合计 2 分 42.579 秒，两项通过，零失败、零跳过，受测源码、镜像配置和程序集摘要在执行前后一致。PostgreSQL 专项发现 16 项，本轮只执行上述两项。

**适用范围**　期间没有重启宿主、更改连接串或手工触发消息处理。本次只验证停主后恢复读写和续处理，未验证无主窗口内的业务写入、实时客户端收件、独立进程、Native AOT、生产入口或跨主机切换。单次领取是本场景的观测结果，Outbox 仍按至少一次投递设计。用例时间包含建库和容器启动，不能作为 RTO。

沿用上文的 JIT 构建方式，定向复验以下两项。

```powershell
$filter = 'FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_api_and_worker_resume_after_automatic_failover|FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_package_receipts_survive_automatic_failover_and_rejoin'
dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter $filter --minimum-expected-tests 2 --timeout 14m
```

## PostgreSQL 独立进程切换验证

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-ha-process-20261230`。在同一台 Windows 主机上运行三个 PostgreSQL 17 节点和三个 etcd 成员。沿用上节的 Patroni 严格同步复制配置和站内信场景。

[独立进程用例](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Processes.cs)先用测试工厂建库、准备仅有站内信收发权限的用户，然后关闭引导宿主。测试通过回环 HTTP 登录 JIT API，启动单独的 JIT Worker。实测 API PID 为 36764，Worker PID 为 27084，均与测试进程不同。两端使用同一份多主机写端配置，连接池上限分别为 4 和 20。仅在 Testing 环境共享测试 Redis。

1. 停主前，API 成功发送三条站内信。用单独事务锁住第一条 Outbox 记录，确认原 Worker 跳过它并处理另外两条。
2. 强制停止主库后，两个进程的存活检查均返回 200，就绪检查均返回 503。Worker 日志记录了 Outbox 轮询失败。测试保留原令牌，在每轮就绪检查后读取收件箱、发送一条标题唯一的新消息。未恢复时每轮间隔 1 秒，不重复发送失败请求。
3. 共 9 轮读写。前 8 次读和 8 次写均返回 401，业务请求返回 503 的次数为 0。第 9 轮 API 就绪恢复为 200，读返回 200，写返回 201，Worker 也恢复就绪。两个进程均未退出。测试只在该轮 API 就绪检查返回 503 时允许业务请求被拒绝。
4. 原 Worker 补处理积压事件，确认完成后再发送一条新消息。收件箱共 5 条，ID 与成功响应一致。旧主库以备库身份追平后，直连三个节点，逐一核对该用户全部 Host 站内信的 ID 和标题，并解码对应的 Outbox 事件。各节点均有 5 条消息和 5 条事件，每条事件领取 1 次、已处理、无残留租约、未进入死信。8 次被拒绝的写请求均未产生额外业务行或事件。

**认证边界**　[会话校验器](../../src/Modules/Full.NET.Modules.Identity/Security/AccessSessionValidator.cs)无法读取权威会话时拒绝访问。本次 HTTP 测试客户端保留原令牌，未验证浏览器或其他客户端收到 401 后的刷新、清除令牌或跳转行为。未修改认证逻辑。验证范围不含 Native AOT、实时推送到达、网关摘流、跨主机切换和生产 RPO/RTO。单次领取是本轮观测结果，Outbox 仍按至少一次投递设计。

**构建与回归**　修复 [API 测试进程日志扫描](../../tests/Full.NET.IntegrationTests/NativeAot/NativeApiProcessHost.cs)在 Windows 下与输出写句柄的共享冲突，保留逐行扫描。[日志生命周期回归](../../tests/Full.NET.IntegrationTests/NativeAot/NativeApiProcessHostLifecycleTests.cs)通过，耗时 106 毫秒。隔离 JIT Release 构建零警告、零错误。构建时另一项 CDC 告警测试触发 DAP231，临时 MSBuild 配置仅排除了 `Messaging/MessagingCdcControlAlertLoopTests.cs`，未改仓库项目文件或禁用分析器。PostgreSQL 专项发现 17 项。定向执行同进程与独立进程两项，分别耗时 1 分 44.420 秒、1 分 31.626 秒，合计 3 分 17.325 秒，零失败、零跳过。复用构建前核对了受测源码、测试镜像配置及测试程序集摘要，执行前后相关输入与二进制摘要一致。

沿用上文 JIT 构建方式，以下命令复验两个切换用例和日志读取回归。

```powershell
$filter = 'FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_api_and_worker_processes_reconcile_requests_across_failover|FullyQualifiedName~AdditionalDatabaseCommitReplyTests.PostgreSql_api_and_worker_resume_after_automatic_failover|FullyQualifiedName~NativeApiProcessHostLifecycleTests.Exited_api_process_stop_waits_for_final_log_output'
dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter $filter --minimum-expected-tests 3 --show-stdout All --timeout 14m
```

## PostgreSQL Native AOT 双宿主切换

2026-12-31 在 `main` 工作区补齐 [Linux x64 原生切换用例](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.NativeProcesses.cs)，基线 `65e8b5b34201d64eab1ff6dafc2331eaa5828601`，任务快照 `pg-native-aot-failover-20261231`。沿用三节点 Patroni 严格同步复制、强停主库及旧主重新加入场景。两个 Linux 容器直接运行只读挂载的原生 API、Worker 可执行文件，并与专用 Redis 使用同一隔离网络。

测试沿用同一认证令牌读写站内信。在每次选主探测和三节点对账时核对容器进程 PID 与重启次数，确认 Outbox 可补处理已持久化的积压并处理恢复后的写入。使用成功响应中的业务 ID 与三节点 Outbox 载荷逐项对账，并检查未获成功响应的写入是否落库。

集成测试构建时启用 `FullNetPostgreSqlHaNativeTest=true`。API 与 Worker 使用 `scripts/testing/run-messaging-native-publish.mjs` 在同一系统临时目录分别发布。运行时通过 `FULLNET_TEST_POSTGRES_HA_NATIVE_OUTPUT` 提供该目录，按发布清单核对两个角色的 Linux x64 ELF 和 SHA-256。精确筛选 `PostgreSql_native_api_and_worker_reconcile_requests_across_failover`。验收入口使用项目重型资源队列。

Release 测试控制器构建零警告、零错误，精确筛选发现双原生用例 1 项。Patroni 演练镜像的 SIGKILL 停机信号、配置及依赖摘要已核对。

同一批最终控制器构建的既有 JIT 独立进程用例通过，耗时 1 分 07.416 秒，零跳过。选主期间 8 次读与 8 次写返回 401，原会话在就绪恢复后继续读写，三个节点的消息及 Outbox 对账均通过。

独立发布 Native Worker，ELF SHA-256 为 `38acb76f78231b135581f521fbd5a895065123f4b6d5357f707748c625ec7eba`，7 条第三方发布告警均在核准清单内。单独运行 `PostgreSql_jit_api_and_native_worker_reconcile_requests_across_failover` 检查原生 Worker。首次启动因测试夹具共用本轮专用 Redis 时缺少 Testing 环境开关被拒绝，补齐 `Realtime__AllowSharedRedisInDevelopment` 后复测通过，耗时 1 分 15.028 秒，零跳过。

JIT API PID `40380` 与 Native Worker PID `20890` 在停主和接管前后持续运行。读写各执行 10 轮，9 次读与 9 次写返回 401。恢复后原会话读写成功，原生 Worker 补处理停机前的持锁事件并处理恢复后的新消息。旧主重新加入后，三个节点各有 5 条成功应答的站内信与 5 条已处理事件，拒绝的写入未落库。运行前后控制器源码、程序集和原生 Worker ELF 摘要一致。

2026-12-31 完成双原生复测，任务快照 `pg-native-aot-archive-retest-20261231`。Native API 发布后首次启动因测试容器缺少已配置的归档目录而失败。复测为 API 容器在 `/tmp/archives` 挂载独立可写的 tmpfs，并在同一运行时镜像验证文件可写。只重建测试控制器，复用已发布的两个 Linux x64 ELF。API 的 SHA-256 为 `924bd7d210091634c00c66524e71717f24fb40f277f80a43dc24fa1616116fb0`，Worker 沿用上文摘要。运行前后发布清单、两个 ELF 及受测控制器输入均通过摘要核对。

双原生用例 1 项通过，零失败、零跳过，耗时 1 分 22.017 秒。原生 API PID `50785` 和原生 Worker PID `50868` 跨过停主和接管窗口，重启次数均为零。读写各 8 次，其中各 6 次返回 401。就绪恢复后，原会话继续读写，原 Worker 补处理积压及新增事件。原主以备库身份追平后，三个节点各有 6 条成功应答的站内信和 6 条已处理的 Outbox 记录。每条事件领取一次且无残留租约或死信，拒绝的写入未落库。本次范围为单机容器中的自动切换，目标集群生产入口和跨主机切换仍待实测。

## Vue 临时认证故障恢复

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-vue-session-20261230`。上节真实 PostgreSQL 选主期间出现过业务 401。本节用模拟 HTTP 响应单独验证 Vue 收到 401 之后的刷新和页面行为。修复前，业务请求返回 401、刷新返回 503 时，[Vue 会话测试](../../ui/admin/src/auth/session.test.ts)复现了错误进入匿名状态的问题。

- [共享会话控制器](../../packages/client-contracts/src/identity-session.ts)在刷新或恢复快照时遇到网络中断或 500、502、503、504，进入 `unavailable`。清除内存令牌、旧用户、导航和租户列表，停用受保护操作。只有重新连接并确认服务端快照后才开放权限。刷新明确被 401 或 403 拒绝时回到匿名状态。
- [HTTP 客户端](../../packages/client-contracts/src/http.ts)在收到 401 和等待刷新结束后都检查会话代次。公开请求不触发刷新，旧请求不能借用重新建立的身份重放。正常刷新成功时仍沿用一次重试规则。故障恢复按钮只重新建立会话，不重放之前失败的写入。
- [管理端](../../ui/admin/src/App.vue)提供中英文重新连接提示。OIDC 回调由同一次会话恢复完成 BFF 票据和授权快照检查，避免重复请求。恢复期间收到撤销通知时，迟到的响应不能重新建立身份。

**验证结果**　共享客户端 44 项、Vue 58 项定向单测通过，两个项目类型检查通过。[Edge 模拟接口用例](../../tests/e2e/admin-parity/tests/auth-flow-lifecycle.spec.mjs)4 项通过，覆盖密码模式桌面视口、OIDC 模式 375 像素视口及 OAuth 回调的成功与失败。两种恢复场景均验证了键盘重新连接、无水平溢出、恢复区域 axe 扫描和工作台重新加载。未在本轮将浏览器与真实数据库故障同时运行，未测 Oracle 切换。

```powershell
pnpm --filter @fullnet/client-contracts exec vitest run tests/http.test.ts tests/identity-session.test.ts tests/session-refresh-coordinator.test.ts
pnpm --filter @fullnet/admin exec vitest run src/App.auth-callback-flow.test.ts src/App.oidc-callback.test.ts src/views/OAuthCallbackView.test.ts src/views/OidcCallbackView.test.ts src/auth/oidc-center-login.test.ts src/auth/session-oidc-center-restore.test.ts src/auth/session.test.ts src/api/http.test.ts
pnpm --filter @fullnet/admin-parity-e2e exec playwright test auth-flow-lifecycle.spec.mjs --project=vue-admin --grep '临时 401|OAuth ' --workers=1 --output "$env:TEMP/fullnet-vue-recovery"
```

## Vue 与 PostgreSQL 真实切换

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-vue-ha-20261230`。[测试进程](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Vue.cs)协调 [Edge 脚本](../../tests/e2e/admin-real-stack/scripts/postgresql-failover.mjs)和前述三节点集群。浏览器通过 Vite 同源代理访问独立 JIT API，未模拟 HTTP 响应。首次演练时，浏览器和收件箱探针使用同一账号，默认的 `SingleSessionPerClient` 策略使探针在停主前就收到 401。修正夹具后，浏览器使用独立的工作台只读账号，保留默认登录策略。

1. 密码登录后，核对当前用户 ID 和工作台响应。停主后点击工作台的用户查询按钮，`GET /api/v1/me` 返回 401，`POST /api/v1/auth/refresh` 返回 500。页面显示“重新连接”，工作台和密码框均已移除。
2. 等待新主库接管、Worker 处理积压和新增事件，再点击“重新连接”。刷新携带 Cookie 和 CSRF 请求头，未带旧访问令牌，返回 200。用户、导航、可用租户和工作台请求均返回 200，用户 ID 与停主前相同，期间没有再次提交登录请求。
3. 独立 API 和 Worker 保持运行。收件箱探针读写各 11 次，其中 10 次读和 10 次写返回 401，恢复后原令牌可用。旧主库重新加入后，三个节点各有 5 条成功消息和 5 条对应事件，事件均已处理、领取一次、无死信或残留租约。被拒绝的写入均未落库。写操作由 HTTP 探针发起，浏览器只验证读取和会话恢复。

隔离 Release 构建零警告、零错误。定向执行 1 项通过，零跳过，耗时 1 分 50.347 秒。执行前后核对受测源码、脚本和二进制摘要一致。范围限本机 Windows、Edge、密码登录、PostgreSQL 17 和独立 JIT 进程，关闭了实时推送。未覆盖 OIDC 实库切换、Oracle、Native AOT、跨主机故障或生产入口。

复验时按上文准备 JIT 测试程序集，安装工作区依赖和 Edge。仅在本次测试进程中启用浏览器，检查输出包含 `Vue` 请求状态序列。

```powershell
$previous = $env:FULLNET_TEST_POSTGRES_HA_VUE
try {
    $env:FULLNET_TEST_POSTGRES_HA_VUE = '1'
    $filter = 'FullyQualifiedName=Full.NET.IntegrationTests.Data.AdditionalDatabaseCommitReplyTests.PostgreSql_api_and_worker_processes_reconcile_requests_across_failover'
    dotnet tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll --filter $filter --minimum-expected-tests 1 --show-stdout All --timeout 12m
} finally {
    $env:FULLNET_TEST_POSTGRES_HA_VUE = $previous
}
```

## OIDC 与 PostgreSQL 真实切换

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-oidc-ha-20261230`。复验时将上节命令中的 `'1'` 改为 `'oidc-center'`。未设置开关时只运行独立进程用例，不启动浏览器。

[OIDC 夹具](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Oidc.cs)使用测试进程内的 Kestrel 宿主。Edge 通过 Vite 的 HTTPS 同源代理完成真实授权码登录，服务端 OpenIddict 客户端只信任本轮回环证书指纹。测试浏览器上下文允许该自签名证书，未更改系统信任库。[独立 JIT API 和 Worker](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Processes.cs)在同一组三节点上继续处理收件箱业务，使用与浏览器不同的账号。

1. 登录后确认回调返回 302，浏览器持有设置了 Secure、HttpOnly 和 SameSite=Lax 的 `__Host-fullnet-browser` Cookie。记录当前用户及会话标识，直连原主库读取唯一有效票据的主键和版本。
2. 修复前，停主后工作台查询 `GET /api/v1/me` 返回 500。测试主动重新加载页面，`GET /api/v1/identity/browser/session` 返回 500。页面显示“重新连接”，工作台和密码框均已移除。免刷新恢复的修复及复验结果见下一节。
3. 新主库接管、Worker 补处理积压并处理新消息后点击“重新连接”。会话、用户、导航、可用租户和工作台均返回 200。用户及会话标识保持不变，没有再次登录、发起授权或调用密码模式刷新接口。会话响应只有防伪令牌和过期时间，浏览器会话和用户查询均未发送 Authorization 请求头。
4. 收件箱探针读写各 10 次，其中各 9 次返回 401。恢复后原令牌读写成功。旧主库追平后，三个节点均只有原票据，版本未变且无刷新租约。每个节点均有 5 条成功消息和 5 条已处理的 Outbox 事件，9 次被拒绝的写入均未落库。

隔离 JIT Release 构建零警告、零错误。复用构建前核对了受测输入与测试程序集摘要，执行前后相关源码、脚本及二进制摘要一致。OIDC 定向测试 1 项通过，零跳过，耗时 2 分 14.785 秒。范围限本机 Windows、Edge、PostgreSQL 17 和有效票据恢复，关闭实时推送。未覆盖刷新令牌轮换中断、独立 OIDC 发布进程、Oracle、Native AOT 或跨主机切换。

用同一程序集和浏览器脚本回归密码模式，1 项通过，零跳过，耗时 1 分 42.790 秒。用户查询返回 401，随后自动刷新返回 500，无需重新加载页面就显示了恢复入口。点击重新连接后，刷新和工作台查询均返回 200。独立探针的 9 次被拒绝写入均未落库，三个节点各有 5 条消息和 5 条已处理事件。

## OIDC 免刷新恢复

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-oidc-reconnect-20261230`。沿用上节配置，复验时设置 `FULLNET_TEST_POSTGRES_HA_VUE=oidc-center`。

[票据加载逻辑](../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityBrowserSession.cs)将读取票据时的数据库异常、超时、死锁和锁等待过期映射到已有的 503 与 `identity.browser.session_unavailable`。票据不存在或已失效仍返回 401。[中间件](../../src/Modules/Full.NET.Modules.Identity/Middleware/IdentityBrowserMiddleware.cs)在有效票据已交给业务端点后，不再将下游网络异常误报为会话不可用。

[共享客户端](../../packages/client-contracts/src/http.ts)同时核对 HTTP 状态、ProblemDetails 状态和机器码，跳过公开请求与旧会话响应。已登录的 OIDC 会话收到匹配的错误后清除本地身份、权限、导航、租户和防伪材料，等待用户手动重连。客户端不自动刷新或重放该请求。修复前，[Vue 写入回归](../../ui/admin/src/auth/session-oidc-center-restore.test.ts)复现了收到票据 503 后仍显示已登录的情况。修复后确认重连前后仅发送了一次原始 POST。

1. [Edge 实库脚本](../../tests/e2e/admin-real-stack/scripts/postgresql-failover.mjs)在 PostgreSQL 主库停止后点击工作台用户查询，`GET /api/v1/me` 返回票据 503。未自动发起会话检查，原页面直接显示重连入口。无主期间手动重连，`GET /api/v1/identity/browser/session` 仍返回同一错误，工作台和登录表单均保持隐藏。
2. 新主库接管且 Worker 处理积压和新事件后再次点击重连。会话、当前用户、导航、可用租户和工作台均返回 200，用户与会话标识未变。自停主前就绪到完成恢复，浏览器没有加载新文档、重新登录或发起授权。三节点均保有同一有效票据，版本未变，无残留刷新租约。
3. 独立 API 收件箱探针读写各 9 次，其中各 8 次返回 401。三个节点各有 5 条成功消息和 5 条已处理事件，被拒绝的写入未产生额外记录。浏览器真实场景验证读请求与手动重连，写入不重放另由客户端测试验证。

隔离 JIT Release 构建零警告、零错误。共享客户端 49 项和 Vue 44 项通过，两端类型检查通过。三节点实库测试 1 项通过，耗时 2 分 16.548 秒。[SQL Server 与 MySQL 会话测试](../../tests/Full.NET.IntegrationTests/Identity/IdentityBrowserSessionIntegrationTests.cs)共 8 项通过，耗时 51.565 秒，覆盖注入票据查询超时、下游网络错误、并发刷新、兑换结果丢失及凭据保存失败。两组集成测试均零跳过，执行前后核对相关输入与二进制摘要一致。仍未覆盖 PostgreSQL 在刷新令牌兑换途中停主、独立发布的 OIDC 进程、Oracle 或 Native AOT。

## OIDC 刷新令牌轮换中断

2026-12-30 在 `main` 工作区验证，基线 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照 `pg-oidc-rotate-20261230`。复用上文 Edge、HTTPS 同源代理、测试进程内的 OIDC Kestrel 宿主、独立 JIT API 和 Worker。复验时将“Vue 与 PostgreSQL 真实切换”命令的 `FULLNET_TEST_POSTGRES_HA_VUE` 设置为 `oidc-rotation`。普通票据读取故障使用 `oidc-center`。

1. [轮换夹具](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Rotation.cs)仅提前服务端票据的续期检查时间。浏览器点击工作台用户查询，真实令牌端点完成兑换。夹具暂停票据更新命令，在原主库核对旧刷新令牌已兑换、新令牌已签发、原票据版本未变且刷新租约有效，再强制停止主库并放行原更新命令。
2. [票据保存](../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityBrowserSession.cs)遇到数据库故障时返回 503 和 `identity.browser.session_unavailable`，仍执行原有作废逻辑。无主期间若无法删除票据，保留原租约，禁止重试兑换。测试在新主库核对租约标识和票据版本，等待 30 秒租约自然到期，不修改到期时间。
3. 用户点击“重新连接”后，服务端发现过期租约，删除旧票据并拒绝此次会话检查。[浏览器脚本](../../tests/e2e/admin-real-stack/scripts/postgresql-failover.mjs)检查页面回到登录入口，没有重新加载文档、自动发起授权或重放业务请求。三个节点均需核对旧令牌已兑换、新令牌行标识一致、旧浏览器票据和租约已清除。令牌端点只允许登录和刷新各调用一次，票据更新仅尝试一次。

首次实测发现，原票据删除后，浏览器仍会携带失效的 Cookie 请求登录页品牌信息，匿名接口因此返回 401。[会话中间件](../../src/Modules/Full.NET.Modules.Identity/Middleware/IdentityBrowserMiddleware.cs)现在仅在会话检查确认票据无效时清除浏览器句柄，临时 503 继续保留 Cookie。

**最终复验**　隔离 JIT Release 构建零警告、零错误。共 12 项定向测试通过，零跳过，执行前后受测输入和二进制摘要一致。

| 场景 | 结果 | 耗时 |
| --- | --- | --- |
| PostgreSQL 轮换中断 | 用户查询 503，租约到期后重连 401。浏览器清除失效 Cookie，登录页品牌查询 200。刷新兑换和票据保存各尝试一次，无重放，三个节点均无遗留浏览器票据 | 1 分 34.396 秒 |
| PostgreSQL 普通切换 | 用户查询 503，无主时重连 503，恢复后重连 200，原用户、会话及票据版本保持不变 | 1 分 31.211 秒 |
| [SQL Server 与 MySQL 会话回归](../../tests/Full.NET.IntegrationTests/Identity/IdentityBrowserSessionIntegrationTests.cs) | 每库 5 项，覆盖票据读取故障、过期租约、兑换响应丢失、保存及删除失败，含数据库超时 | 1 分 11.826 秒 |

两轮 PostgreSQL 实测中，独立收件箱探针每轮读写各 10 次，各有 9 次读和 9 次写返回 401。每轮三节点均有 5 条成功消息和 5 条已处理事件，拒绝的写入未落库。重新构建测试镜像时依赖安装失败，最终两轮通过 `FULLNET_TEST_POSTGRES_HA_IMAGE` 复用本轮先前构建的本地镜像层 `600ba676f1fc`，核对了 SIGKILL 停机信号以及依赖清单、Patroni 配置的文件摘要。

本次验证了令牌端点成功返回后、票据更新尚未提交时停主。新签发的刷新令牌在授权服务器中仍为有效状态，旧浏览器票据已清除。此结果不证明授权服务器已撤销所有会话。未覆盖更新已提交但应答丢失、独立发布的 OIDC 进程、Oracle、Native AOT 或跨主机切换。

## OIDC 票据提交应答丢失

2026-12-30 在 `main` 工作区验证，任务快照 `pg-oidc-ack-20261230`。开始基线为 `c71ce23c0`，复验时为 `65e8b5b34`，期间的 Kafka 提交未改动本批文件。沿用“Vue 与 PostgreSQL 真实切换”的命令，将 `FULLNET_TEST_POSTGRES_HA_VUE` 设为 `oidc-ack-loss`。复用本地镜像层 `600ba676f1fc`，核对停机信号为 SIGKILL，依赖清单与 Patroni 配置摘要和工作区一致。

1. [轮换夹具](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.Rotation.cs)让真实令牌端点完成刷新。仅在测试中让票据更新语句走独立连接和显式事务，代理拦截提交应答。另一条直连已读到原票据版本加一、租约清空，旧刷新令牌已兑换且新令牌已签发，此时再强制停止主库。
2. 新主库可写后，代理断开连接，驱动没有收到已提交的应答。首次实测返回 500，原因是 Dapper 同时保留了提交和回滚异常。[浏览器会话](../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityBrowserSession.cs)现在按原始数据库异常分类，保留两处异常供诊断。清理只匹配原票据 ID、版本与租约。过期租约清理若未命中则重新读取，显式注销仍按原流程撤销应用会话和删除票据。
3. 修复后，原页面用户查询返回 503 和 `identity.browser.session_unavailable`，受保护页面隐藏。点击“重新连接”后，会话、用户、导航、可用租户及工作台查询均返回 200，用户和会话标识保持不变。无新文档加载、重新授权或再次兑换。保存与失败清理各尝试一次，清理影响零行。旧主库重新加入后三节点均保留同一新版本，无刷新租约。

**PostgreSQL 三节点复验**　首次普通切换在登录入口等待超时，还未触发数据库故障。将该入口的等待上限从 30 秒调至 60 秒，保留业务断言。以下三轮均使用同一份 JIT Release 构建。

| 模式 | 用户查询和手动重连 | 接管后的票据 | 耗时 |
| --- | --- | --- | --- |
| `oidc-ack-loss` | 查询 503，重连 200 | 同一票据版本加一，旧刷新令牌只兑换一次 | 1 分 36.479 秒 |
| `oidc-rotation` | 查询 503，租约到期后重连 401，登录页品牌查询 200 | 三节点均已清除旧票据，浏览器失效 Cookie 已清除 | 1 分 31.077 秒 |
| `oidc-center` | 查询 503，无主时重连 503，接管后重连 200 | 票据版本未变 | 1 分 30.325 秒 |

三轮独立 API 收件箱探针分别执行 9、10、9 轮读写，各有 8、9、8 轮读写返回 401。每轮切换后均在三节点核对成功写入的消息及 Outbox 处理结果。

**四库会话回归**　[会话集成测试](../../tests/Full.NET.IntegrationTests/Identity/IdentityBrowserSessionIntegrationTests.cs)共 14 项通过，耗时 1 分 55.369 秒。SQL Server、MySQL、PostgreSQL 和 Oracle 各执行一项 `Committed_ticket_survives_reply_loss_and_respects_application_revocation`。四库均使用真实数据库和令牌端点，在持久化命令成功返回后注入超时。重连未再次兑换，应用会话标识未变。随后仅撤销该应用会话并提前票据的续期检查，真实续期被拒绝，会话检查返回 401，浏览器清除失效 Cookie，品牌查询返回 200，受保护用户查询返回 401。另 10 项 SQL Server、MySQL 用例覆盖读取超时、并发刷新、兑换应答丢失和上下文切换失败清理。

**验收边界**　构建零警告、零错误。三次切换和 14 项会话测试共 17 项通过，零跳过，相关源码和二进制摘要在各组执行前后一致。仅 PostgreSQL 三节点场景实际拦截提交应答并停主。Oracle 未执行物理切换。本批 OIDC 宿主运行在测试进程内，未覆盖独立发布的 OIDC 进程、Native AOT 或跨主机切换。

写入前中断时，授权服务器仍保有状态为有效的新刷新令牌记录。清除浏览器票据不会自动撤销应用会话。四库实测确认显式撤销应用会话能阻止新签发的刷新令牌续期，未验证孤立令牌记录的自动清理时间。

## 四库孤立刷新令牌清理

2026-12-30 在 `main` 工作区验证，起点 `65e8b5b34`，任务快照 `pg-oracle-oidc-prune-20261230`。检查发现，后台清理曾依赖监控模块的角色配置。该配置缺省时，Worker 会按 API 处理，跳过清理循环注册。现在由 [Identity 模块](../../src/Modules/Full.NET.Modules.Identity/IdentityModule.cs)的 Worker 装配入口负责注册，API 保留清理服务但不启动循环。清理开关仍默认关闭。升级前见[应用升级手册](../operations/application-upgrade.md)。

[四库隔离用例](../../tests/Full.NET.IntegrationTests/Identity/IdentityBrowserSessionIntegrationTests.Retention.cs)在 SQL Server、MySQL、PostgreSQL、Oracle 上分别运行两种场景。触发真实登录与刷新，在新凭据写回前注入超时。受保护请求返回 503，会话检查返回 401，旧票据已删除，刷新只兑换一次，授权服务器仍有一条有效状态的刷新令牌记录。

1. **撤销应用会话**　测试在内存中保留本次签发的刷新凭据，撤销其应用会话后向真实令牌端点提交该凭据，收到 HTTP 400 和 `invalid_grant`。测试不输出令牌正文。
2. **后台清理**　只调整隔离库中目标记录的创建和过期日期。通过项目的 Worker 宿主夹具装配正式清理服务，仅替换 Worker 时钟。以 30 天保留期测试，截止点前一秒和恰好到点均未删除。超过一秒时，关闭清理的执行器仍不删除。随后启动已启用清理的 Worker，首次轮询自动删除目标记录，停止后复跑一轮删除数为零。
3. **会话隔离**　两种场景均让同一用户另行登录。撤权或清理后，第二个会话仍可真实刷新一次，应用会话标识不变。

这里验证的是数据库记录的清理条件和 Worker 首次轮询。测试使用进程内宿主和可控时钟，没有等待真实的 30 天或完整轮询间隔，也没有将票据丢失作为自动撤销应用会话的依据。

**复验结果**　两个 JIT Release 构建均零警告、零错误。以下 29 项定向测试通过，零跳过，执行前后相关输入和二进制摘要一致。

| 范围 | 项数 | 耗时 |
| --- | --- | --- |
| `IdentityModuleRegistrationTests` 和 `IdentityOidcRetentionTests`，覆盖监控角色缺省、Api、Worker 以及重复装配 | 17 | 609 毫秒 |
| `IdentityBrowserSessionIntegrationTests.Orphaned_refresh`，四库各两项 | 8 | 1 分 12.230 秒 |
| `IdentityBrowserSessionIntegrationTests.Committed_ticket_survives`，四库各一项 | 4 | 54.135 秒 |

## PostgreSQL 独立发布的 OIDC API 恢复

2026-12-30 在 `main` 工作区验证，基线 `65e8b5b34`，任务快照 `pg-published-oidc-20261230`。使用 `dotnet publish` 生成框架依赖的 JIT Release API，挂载到独立 Linux x64 ASP.NET 11 容器。数据库使用 PostgreSQL 17、三节点 Patroni 和 etcd，容器使用测试网络中的稳定节点名称连接数据库，Data Protection 密钥环保存在本次测试的独立挂载目录中。浏览器使用 Edge 和 Vite HTTPS 同源代理，容器内 OIDC 客户端通过真实 HTTPS 请求发现、授权码兑换和用户信息端点。发布目录与临时密钥目录的装配见[发布版夹具](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.PublishedOidc.cs)。

1. 原主库正常时，浏览器通过真实授权码流程建立 BFF 票据，工作台读取返回 200。记录三节点核对用的票据标识、版本和刷新令牌记录标识。
2. 原主库收到 SIGKILL。原页面的用户查询和首次手动重连均返回 503 与 `identity.browser.session_unavailable`，工作台隐藏。独立 API 和 Worker 在选主期间继续探测业务读写与 Outbox。
3. 新主库接管后，停止并重新启动发布版 OIDC API，确认就绪后让浏览器再次点击重连。会话、用户、导航、可用租户及工作台均返回 200。用户及会话标识保持一致，浏览器未重新加载文档或发起新授权。
4. 原主库重新加入后，三节点均保有原票据标识和版本，刷新租约为空，刷新令牌记录保持一致且没有额外兑换。

复验沿用“Vue 与 PostgreSQL 真实切换”命令。设置 `FULLNET_TEST_POSTGRES_HA_VUE=oidc-published`，将 `FULLNET_TEST_POSTGRES_HA_API_PUBLISH` 指向框架依赖的 JIT Release 发布目录。默认运行时镜像为 `mcr.microsoft.com/dotnet/aspnet:11.0.0`，也可通过 `FULLNET_TEST_POSTGRES_HA_API_IMAGE` 使用同架构本地镜像。首次运行同时核对了复用的 PostgreSQL 镜像层 `600ba676f1fc` 的停机信号、依赖清单和 Patroni 配置。

本场景覆盖 PostgreSQL 切换期间票据读取失败，以及接管后发布版 API 进程重启。票据更新前停主和提交应答丢失的发布版结果见[发布版 OIDC 票据更新故障](#发布版-oidc-票据更新故障)。

**复验结果**　Release 构建和发布成功。发布版故障恢复通过两次，分别耗时 1 分 40.901 秒和 1 分 53.577 秒。进程内 `oidc-center` 对照回归通过，耗时 1 分 27.248 秒。三次均零跳过，受测源文件、测试程序集与 API 发布程序集摘要在各轮执行前后一致。首轮排查修正了 HTTPS 容器夹具继承的代理配置，以及探针单次 HTTP 超时提前结束整个等待窗口的问题。

## Oracle 实例崩溃恢复与备用地址重连

2026-12-30 在 `main` 工作区执行，基线 `65e8b5b34`，任务快照 `oracle-physical-failover-20261230`。本地使用 `gvenzl/oracle-free:23-slim-faststart`，镜像 ID 前缀 `cebd97783341`。两个专用容器先后挂载同一个测试数据卷。ODP.NET 从测试开始就使用两个已配置的监听地址，启用连接建立阶段的故障转移。API 使用进程内 JIT 宿主和真实 OAuth 端点，浏览器请求由测试 HTTP 客户端发出。详见[集成测试](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.OracleCrashRecovery.cs)和 [Oracle Net 参数说明](https://docs.oracle.com/en/database/oracle/oracle-database/26/netrf/local-naming-parameters-in-tns-ora-file.html)。

1. 在原实例创建套餐并提交版本 2，从独立连接记录两条回执主键。保留一笔未提交的套餐改名并强制终止容器。核对退出码 137、进程已停止且没有 OOM。此时 API 存活检查返回 200，就绪检查返回 503，持原 Cookie 的用户查询返回 503 和 `identity.browser.session_unavailable`。
2. 在第二个地址启动挂载原卷的新容器，核对容器和数据库服务主机标识变化、DBID 相同、数据库为 `PRIMARY` 且以 `READ WRITE` 打开。API 和服务层继续使用原连接池及连接描述符。就绪检查、会话检查和用户查询恢复到 200，用户及会话标识保持一致，令牌兑换次数未增加。
3. 原未提交改名回滚。版本 2 与两条已提交回执保持一致，恢复后迁移执行零条脚本。重发相同请求返回原回执，修改请求内容及使用旧版本继续写入分别触发预期冲突。新的合法请求推进到版本 3，回执增至三条。

当前结果覆盖共享数据卷的 Oracle 实例崩溃恢复和备用监听地址重连。Data Guard 物理主备切换仍待验证。本地 Free 版缺少 Data Guard Redo Apply 能力，尚无具备该能力的测试主备。目标环境验收需记录切换前后的 `DB_UNIQUE_NAME`、物理备库及主库角色、保护模式和 redo 传输与应用状态，随后复核原主停止写入、新主可写、应用接管和已确认提交。RPO 与 RTO 以目标拓扑实际测量为准。参见 [Oracle 功能矩阵](https://docs.oracle.com/en/database/oracle/oracle-database/26/dblic/Licensing-Information.html)和 [Data Guard 配置验证](https://docs.oracle.com/en/solutions/configure-standby-db/validate-configuration1.html)。

**复验结果**　JIT Release 构建零警告、零错误。实例崩溃恢复通过两轮，分别耗时 1 分 05.881 秒和 1 分 04.218 秒。既有 Data Pump 恢复用例通过，耗时 1 分 32.655 秒。三轮均零跳过，受测输入和测试程序集摘要在执行前后一致。耗时包含建库、迁移及断言。

### 独立 Worker 的 Outbox 恢复

2026-12-30 在同一 Oracle Free 测试拓扑上加入独立 JIT Release Worker，任务快照 `oracle-outbox-crash-20261230`。API 与 Worker 使用同一连接描述符、各自的连接池，Worker 使用测试 Redis 及事务 Outbox 轮询。测试通过原浏览器会话发送 Host 站内信，并用独立事务持有第一条 Outbox 事件的行锁。见[Outbox 对账探针](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.OracleOutbox.cs)。

- 崩溃前 Worker 跳过持锁事件并成功处理第二条事件，后者领取一次、无残留租约。旧实例的容器退出码为 137。停机窗口内 API 与 Worker 均返回存活 200、就绪 503，Worker 记录到 Outbox 轮询失败。
- 在原数据卷的新实例上，API 恢复就绪，原 Worker 继续向 Oracle 发送领取 SQL。在 30 秒与 120 秒两次观察内，第一条积压均未处理。120 秒复测的最终记录显示第一条领取零次、无应用层租约、未进入死信，第二条已处理。对新实例的只读查询能看到一条待领取记录。采样时 Oracle 记录了 92 次领取 SQL 执行，累计返回零行。
- 120 秒复测构建零警告、零错误，定向集成测试 1 项失败、零跳过。

2026-12-31 使用两个专用 Oracle Free 23 容器和同一个临时数据卷，将问题缩小到 SQL 层。崩溃前，同一事务更新第一条记录并用 `SELECT FOR UPDATE` 锁住第二条。第二个实例启动后，两条记录可读，未提交更新回滚。分页及无分页的 `SKIP LOCKED` 均返回零行，按主键 `NOWAIT` 均返回 ORA-00054。采样时，活动事务、待恢复事务和待决分布式事务均为零。按主键执行 `FOR UPDATE WAIT 2` 后两条记录均可锁定，随后原跳锁 SQL 也能返回两条记录。Oracle 将缓存恢复和事务回滚分为两个步骤。[Oracle 实例恢复文档](https://docs.oracle.com/en/database/oracle/oracle-database/21/cncpt/oracle-database-instance.html)

Oracle 领取事务在跳锁前对最早的候选行使用有限等锁。正常竞争返回锁等待错误时，结束该事务，再走跳锁领取。实际租约以等锁后的时间计算。用生产有限等锁 SQL 在独立 Oracle 库复验。原实例有正常在途锁时，有限等锁返回 ORA-00054，跳锁仍选中不受锁影响的第三条记录。同卷恢复后，有限等锁选中第一条，后续跳锁也能选中第一条。

修复后的独立 Worker 场景通过，耗时 1 分 41.256 秒。新实例启动后，从 API 就绪到确认积压处理完成用时 0.89 秒。原 Worker PID `43028` 恢复就绪并继续处理新事件。三条站内信和 Outbox 记录逐项一致，每条只领取一次、无残留租约或死信，原浏览器会话、套餐提交回执和回滚断言均通过。该时间为单轮本机观测。JIT Release 构建零警告、零错误，受测源码和程序集摘要在执行前后保持一致。

同一 Release 程序集通过 SQL Server 和 MySQL 的 Outbox 租约回归，分别耗时 56.112 秒和 1 分 05.065 秒，覆盖重复领取防护、租约过期接管、终态更新持锁期间继续领取及独立作用域并发。三项定向测试均通过，零跳过。

## 发布版 OIDC 票据更新故障

2026-12-30 在 `main` 工作区执行，基线 `65e8b5b34`，任务快照 `pg-published-oidc-commit-20261230`。沿用 PostgreSQL 17 三节点 Patroni、Edge、HTTPS 同源代理和独立 Linux JIT Release 的 OIDC API。API 通过正常持久化路径更新票据，两种场景共用同一发布目录。注入点及校验见[发布版轮换测试](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.PublishedRotation.cs)。

1. 先提前服务端票据的访问令牌续期检查时间，并通过浏览器用户查询触发真实兑换。临时数据库触发器只在持有原租约、即将写入更高票据版本时等待。通过 PostgreSQL 锁状态确认发布版的更新命令到达，然后从独立连接核对旧刷新令牌已兑换、新令牌已签发，票据仍为旧版本且原租约有效。
2. `oidc-published-rotation` 保留数据库锁并强制停止原主。请求返回 503，等原租约自然到期后手动重连返回 401，失效 Cookie 清除，登录页品牌查询返回 200。原主重新加入后，三个节点均已清除旧票据。
3. `oidc-published-ack-loss` 按数据库连接的源端口锁定专用代理连接，再放开触发器。独立连接读到原票据版本加一且租约已清空，同时代理确认已收到并扣住数据库返回字节。随后强制停止原主，等新主可写再断开被扣住的连接。原请求返回 503，手动重连返回 200，用户与会话标识保持一致。新主库实际执行一次失败清理，删除零行，三个节点均保留新版本。代理只记录字节计数，控制端口只映射到宿主回环地址。[应答代理](../../tests/Full.NET.IntegrationTests/Data/PostgreSqlHa/hold-pg1-reply.mjs)
4. 两种场景的令牌端点都仅调用两次，分别用于初次授权码兑换和首次刷新。测试通过发布进程的 HTTP 传输日志计数，同时逐节点核对刷新令牌记录，避免只用数据库状态判断是否发生请求重放。

复验时沿用“PostgreSQL 独立发布的 OIDC API 恢复”的命令和发布目录设置，分别将 `FULLNET_TEST_POSTGRES_HA_VUE` 设为 `oidc-published-rotation` 和 `oidc-published-ack-loss`。应答丢失场景另用 `node:24.20.0-alpine` 运行隔离网络内的应答代理。两种场景分别耗时 1 分 29.597 秒和 2 分 28.169 秒，均通过且零跳过。构建零警告、零错误，受测源码、测试程序集和发布程序集摘要在测试前后一致。

同一测试程序集复跑进程内对照 `oidc-rotation` 和 `oidc-ack-loss`，分别耗时 1 分 27.793 秒和 1 分 29.323 秒，均通过且零跳过。

## Oracle Data Guard 角色证据准备

2026-12-30 在 `main` 基线 `65e8b5b34` 验证，任务快照 `oracle-data-guard-preflight-20261230`。补齐 CDB 根容器的只读拓扑采集和切换前后对账工具。采集内容包括数据库及 PDB 标识、角色、打开模式、保护模式、物理 redo 目标和延迟原始值。对账核对同一数据库的两个成员是否交换角色、新主的目标 PDB 能否正常写入，以及两个阶段各自是否存在有效且无缺口的托管 redo 对端。操作入口见[应用恢复手册](../operations/application-recovery.md#oracle-data-guard-角色切换取证)。

- Oracle Free 真库在隔离 Docker 网络内执行采集 SQL。普通读写状态、主库上的只读 PDB 和 MOUNTED 实例三种状态均能采集到预期 JSON。将实际的单主快照重复提交给对账工具时，工具拒绝将其识别为物理备库或已切换拓扑。首次以禁网容器启动时 Oracle 因缺少私网地址退出，随后改用独立内网并完成复验。
- 8 项新的节点角色证据测试和 25 项联合恢复证据回归全部通过。数据样本覆盖双主、错误数据库或 PDB、只读或受限 PDB、采样顺序错误、无效日期、不完整快照及 redo 缺口。成功互换路径使用构造样本验证。见[角色证据测试](../../tests/deployment/oracle-data-guard-evidence.test.mjs)。

本地实测覆盖采集脚本和拒绝路径。物理备库提升、redo 延迟现场取证和切换期间的应用回执仍待具备 Data Guard 能力的隔离测试主备验收。

### Oracle Data Guard 连续 redo 取证

2026-12-31 在 `main` 基线 `65e8b5b34` 补齐自动进度核对，任务快照 `oracle-data-guard-redo-progress-20261231`。切换前后各采集主库一次、备库两次。校验器要求备库收到的传输与应用延迟指标来自当期主库，指标接收时间前进，同一介质恢复操作最后应用 redo 的时间也前进。[操作与采样顺序](../operations/application-recovery.md#oracle-data-guard-角色切换取证)

- 使用构造快照验证角色互换与 redo 进度的通过路径。陈旧指标、错误 redo 来源、介质恢复重启、应用停滞及漏采快照均被拒绝。角色与 redo 证据 12 项、联合恢复证据回归 25 项通过，零失败、零跳过。
- 独立 Oracle Free 容器在 `READ WRITE` 和 `MOUNTED` 状态均执行新版采集 SQL 成功。两次快照的 redo 延迟清单为空，应用进度为空值。CLI 对 MOUNTED 单主快照返回退出码 1，未签发物理主备结果。受测采集 SQL 的 SHA-256 为 `df3524390383f1f628b75a7787e853aa1843959225ec7178ef0f17be085b7759`。

真实备库的指标值、物理切换、业务回执和目标 RPO/RTO 仍需在具备 Data Guard 能力的测试主备上验证。

## PostgreSQL 跨来宾故障切换与旧主自动隔离

2026-12-31 在 `main` 工作区执行，基线 `65e8b5b34201d64eab1ff6dafc2331eaa5828601`，任务快照 `pg-cross-host-fencing-ingress-20261231`。在一台 Windows Hyper-V 宿主上建立三个专用 Ubuntu 24.04.5 来宾，使用独立 Linux 6.8 内核、虚拟磁盘和虚拟网卡。每个来宾运行 PostgreSQL 17.12、Patroni 5.0.0 和一个 etcd 3.7.4 成员，复用本地夹具镜像 `600ba676f1fc` 的根文件系统。临时内网使用固定地址。数据库启用严格同步复制和 `synchronous_commit=remote_apply`。来宾启用 `/dev/watchdog`，Patroni 使用 `mode: required`、`ttl: 20`、`loop_wait: 2`、`retry_timeout: 5` 和 `safety_margin: -1`，实测 watchdog 超时为 10 秒。[Patroni watchdog](https://patroni.github.io/latest/watchdog.html)

| 故障 | 旧主自动隔离 | 接管与对账 |
| --- | --- | --- |
| 冻结旧主 db2 的 PostgreSQL 与 Patroni systemd 服务组 | Linux 软件 watchdog 重启 db2。旧来宾 boot ID 改变，原未提交事务的连接退出，操作端没有解冻服务或关闭虚拟机 | 首次采样到 db3 接管距注入 15.30 秒，确认旧主重启后首次同步写入成功距注入 16.73 秒。db2 自动以只读备库重新加入，三节点均保留故障前后两条已确认的回执，未提交标记均为零条 |
| 仅阻断旧主 db3 与其他 etcd 成员间的 TCP 2379/2380 | 注入后 PostgreSQL 查询仍能到达 db3。约 4.88 秒后 Patroni 自行降级并终止旧连接，来宾未重启。防火墙计数命中，且移除规则前直接 SQL 已确认旧主处于恢复模式 | 首次采样到 db1 接管距注入 22.88 秒，首次同步写入成功距注入 25.10 秒。恢复协调网络后三节点均保留两条已确认的回执，未提交标记均为零条 |
| 强制断电旧主 db1 的整台 Hyper-V 来宾 | 通过 Hyper-V 确认 db1 在 db2 接管并完成首次同步写入时仍处于 `Off` 状态，原未提交事务的连接退出 | 首次采样到 db2 接管距注入 23.01 秒，首次同步写入成功距注入 24.56 秒。之后开机，db1 以只读备库重新加入，三节点均保留两条已确认的回执，未提交标记均为零条 |

三轮均采样到无主窗口，未观测到两个 `/primary` 同时就绪。新主接收测试写入前，已确认出现同步备库并且旧主的原连接退出。用例使用独立原始连接保留未提交事务，并在三节点按唯一标记对账。三轮结束后，两台已回归为备库的旧主均实际拒绝 `INSERT`，新主上没有该探针写入。表中耗时是各轮相对故障注入时刻的观测值。

首次冻结排查发现 Ubuntu 启动时会跳过黑名单中的 `softdog`，硬重启后的旧主未能直接重新跟随新时间线。最终夹具在 Patroni 前显式加载 watchdog，使用独立于数据库数据目录的 `pg_hba.conf`，并在确认首次排查中的旧节点为备库后重建该测试副本。最终各轮均从完整同步拓扑开始。除断电演练中的计划开机，旧主隔离与重新加入不需要手动重启或重新初始化。隔离夹具允许在 rewind 失败或时间线分叉时自动重建测试副本。[Patroni PostgreSQL 配置](https://patroni.github.io/latest/yaml_configuration.html#postgresql)

故障覆盖独立来宾之间的协调网络分区、来宾内服务组冻结和单台来宾断电。独立物理宿主、虚拟机整体挂起、宿主机断电、外部硬件隔离和目标环境 RPO/RTO 仍待实测。

### Helm 生产入口预检

使用冻结的 `fullnet` Chart 包以 `production=true` 渲染 PostgreSQL API 单角色发布。配置测试域名的 TLS Secret 和边缘保护声明，确认 `nginx` Ingress 的 `/` 路径指向 API Service 80，再转到容器的 `http` 端口。边缘保护声明仅用于渲染，目标 DNS、证书、WAF 和真实流量探测需要在部署环境验证。

Docker Desktop 的探针通过宿主回环转发实际连接到 Hyper-V 的 PostgreSQL 备库，核对了目的节点地址和恢复状态。第一次 kind 集群已启动并导入 API 和 Migrator 镜像，但 Redis 多架构镜像导入时缺少平台内容。已将复测输入调整为本地 amd64 镜像。该轮等待同机重型资源 30 分钟后超时。后续端到端结果见下节。

### PostgreSQL 固定 HTTPS 入口的故障切换复测

2026-12-31 在 `main` 开展复测，任务快照 `pg-https-ingress-retry-20261231`，任务起点 `65e8b5b34201d64eab1ff6dafc2331eaa5828601`。共享测试资源释放后，重新挂载三个专用 Hyper-V 来宾的数据库磁盘。kind 使用 Kubernetes 1.34.0、ingress-nginx 1.15.1、Redis 及两副本 JIT API，五个工作负载镜像均以 `linux/amd64` 导入。Helm Chart SHA-256 为 `5f2d12dd9f1894b7630e367581eb36f9b7e247369333c274b2ec4dd9bd96ee72`。实际运行使用该 Chart 的 Ingress 和 Service，并在隔离环境使用测试域名和 CA。证书链与域名校验均启用，错误域名探针被拒绝。

共享构建目录被收回后，对 API 与 Migrator 分别执行隔离 Release 构建，均为零警告、零错误。构建期间 `main` 存在并行提交。以本轮运行镜像标识实测输入，API 镜像摘要为 `sha256:4983dda201004e2132dc6f6b8ba89e21f6859af6aac8d4526289555f87033f8a`，Migrator 为 `sha256:7d82436155f846d419305f9142affbd23fdf45755ad2f0ea03f8dcc8369f979e`。两角色的完整构建输出摘要在各自镜像打包前后保持一致。Migrator 执行 50 条 PostgreSQL 迁移及 Baseline 播种成功。

1. 经 `https://pgxf.fullnet.test:39870` 登录并读取当前用户，通过同一入口提交第一条站内信，返回 HTTP 201。
2. 冻结 db3 的 PostgreSQL 与 Patroni。watchdog 自动重启旧主，db1 接管。故障期间入口采样到一次请求超时。距故障注入约 15.87 秒的采样中，就绪检查和原令牌的用户查询均恢复为 200。恢复后原令牌返回的用户及会话标识与故障前一致，两个 API Pod 的 UID 和重启次数均未变化。
3. 继续用原令牌通过原 HTTPS 地址提交第二条站内信，返回 HTTP 201。从 db1 直接核对该回执，然后在三个 PostgreSQL 节点按业务主键对账，两条成功回执均存在，旧主的未提交探针事务未落库。
4. 用故障前保存的 Cookie 通过同一入口刷新，返回 HTTP 200。刷新后的令牌可读取同一用户。三节点均记录旧刷新凭据已消费、替换记录有效，且新旧记录属于同一会话族。

完整端到端演练通过一轮。排查中修正了对自动清理的 Ingress admission Job 的观察方式，改为核对已安装的证书信任配置。刷新断言按应用的令牌轮换语义核对替换关系和会话族。上述时间来自本地采样。三个 PostgreSQL 来宾共享一个物理宿主，实际生产 DNS、负载均衡、证书与跨物理宿主故障仍需在部署环境实测。
