# 应用升级

Full.NET 生成应用升级遵循 **Migrator → Worker → Api** 顺序，与 `eng/deploy/Invoke-FullNetRelease.ps1` 一致。

该顺序适用于完成升级前置检查的常规发布，不是数据库回退后的联合恢复流程。发布脚本会直接启动 Worker，不能代替[联合恢复门禁](./application-recovery.md#联合恢复顺序)中的外发隔离、权限复核及对账。

## Kubernetes 配置升级

发布前按数据库实际可分配连接核对三份角色配置。开启 HPA 时取最大副本数，关闭时取固定副本数。每个使用滚动发布的角色再计入一个临时副本和 `databaseConnectionBudget.apiDrainingReplicas` 或 `workerDrainingReplicas` 个仍持有连接的退出副本。Recreate 不计两项重叠。ConfigMap 中的 `ApiMaxReplicas` 和 `WorkerMaxReplicas` 已包含重叠，宿主只乘一次池上限，再加迁移和独立运维预留。

默认 API 最多 9 个、Worker 最多 8 个，每类各预留 1 个排空副本，按 `11 × 40 + 10 × 10 + 20 + 20 = 580` 核对总预算 600。Kubernetes 不限制退出中的 Pod 一定只有一个。演练时记录仍持有连接的旧实例峰值、连接数、续租和健康检查。超过预留须停止下一阶段，等排空后重算预算。旧版本池更大或副本更多时按新旧较大值核算。禁止把增加总额当成数据库已扩容的证明。

发布脚本先在本地渲染三个角色，确认数据库提供程序一致，并核对容器显式引用的 ConfigMap 与数据库 Secret。任一角色校验失败时，发布在启动 Migrator 前停止。`-ValuesFile` 可直接设置 `database.provider`，仅在显式传入 `-ProviderValuesFile` 时才叠加数据库配置文件。各角色的 Secret 可以分开配置，执行前由发布负责人核对三者实际连接到同一目标数据库。

Chart 在现有普通许可中限制单个已绑定租户和批处理工作。API 默认为 37 中的 18 和 8，Worker 为 7 中的 3 和 2。两项是重叠上限，租户的报表查询会同时占用两项。额度从入队起算到连接释放，不额外建立等待队列。未解析或 Host 请求不创建虚假租户分区，仍占普通许可和适用的批处理额度。独立授权、关键续租和健康检查不能被普通批次占用。以上为待实测的启动配置，限额拒绝须检查热点租户影响、连接等待和在线 P99 后再调整。外部报表数据源仍有独立的连接边界。

分组设计可用 `node eng/deploy/Verify-DatabasePlacement.mjs all <部署清单>` 离线预检。按预设可将 all 替换为 minimal、platform、saas、enterprise。字段及合库和拆组样例见[部署测试](../../tests/deployment/database-placement.test.mjs)，只传静态模块键、连接名、实例名与预算。实例名须与真实物理容量边界对应。预检不读取密钥或连接数据库，不证明已支持分库启动、恢复或副本切换。

Chart 自管 ConfigMap 的内容摘要进入 API 和 Worker 的 Pod 模板。只改 Chart 配置也会触发对应应用滚动更新，回退会恢复上一配置摘要。通过外部 ConfigMap 或 Secret 原地更新环境变量时，需同时触发引用该对象的角色滚动重建，并核对全部就绪副本的生效配置。

外部运行配置需要随 Helm 一起回退时，先创建新名称的 ConfigMap 和 Secret，再在对应角色的 values 中更新 `runtime.configMapName` 和 `runtime.secretName`。对象名称进入 Pod 模板，引用变化会触发滚动更新。保留旧对象至回退窗口结束，并在旧凭据仍有效时验证回退。Helm 按旧发布记录恢复引用，原地覆盖同名对象的内容需要通过配置或凭据管理系统恢复。

2026-12-03 在本地 kind Kubernetes 1.35 中，以独立 Helm Release 部署 Linux Native AOT API 和 .NET 11 Worker，各两个副本。Migrator 在独立 SQL Server 中完成迁移，缓存和实时背板使用两个独立 Redis 实例。保持各角色镜像不变，仅用 `helm upgrade` 将各自的数据库准入队列上限从 31 改为 33，再用 `helm rollback` 回到 31。两次操作均替换了所有对应 Pod。三个阶段中，各角色均为 2/2 就绪，容器重启数为零，Pod 内实际配置值符合预期，回退后的配置摘要与初始值一致。该验收使用 Development 配置，关闭 Ingress、HPA 和 NetworkPolicy。

### TiDB 与 OceanBase 迁移验证

当前验证范围为 TiDB 8.5.5 与 OceanBase CE 4.3.5.6 MySQL 模式业务租户。使用独立空库和 JIT Migrator。业务宿主准入、正式播种、证书轮换和代理切换各有独立验收门槛。版本和已验证拓扑见[实施记录](../superpowers/plans/2026-12-27-tidb-oceanbase.md#3-分库验收记录)。

| 入口 | 数据库配置 | 迁移行为 |
| --- | --- | --- |
| AppHost | 使用 `ConnectionStrings__fullnet` 或 AppHost 用户机密，设置 `Database__Provider`。OceanBase 另设 `Database__OceanBaseTenant` | 仅编排 Migrator，子进程从 Aspire 的 `fullnet` 连接资源读取连接 |
| Helm | 合并 `values-role-migrator.yaml` 与对应的 `values-provider-tidb.yaml` 或 `values-provider-oceanbase.yaml`。通过 `migrator.connectionSecretName` 和 `migrator.connectionSecretKey` 注入 `Database__ConnectionString` | 只渲染迁移 Job，空播种参数，失败后不由 Job 自动重试 |
| Docker | 使用 `eng/docker/Dockerfile` 的 `migrator` JIT 目标，设置 `Database__Provider`、`Database__MySqlGuidStorageMode=Binary16` 及独立迁移连接。OceanBase 另设预期租户 | 直接运行 Migrator，无播种参数 |

按发布镜像和预设固定迁移脚本。先核对实际库名、引擎及版本。TiDB 建表前由 DBA 确认 CHECK 已启用。OceanBase 必须能从实际会话核对业务租户和 MySQL 兼容模式。

- TiDB 8.5.5 已验证 `SslMode=VerifyFull` 配合 `SslCa`，迁移账号要求 `REQUIRE SSL`。错误主机名、错误 CA 和明文均在首次 DDL 前被拒。轮换 CA 时，先为迁移进程挂载同时包含新旧 CA 的 PEM 文件，再逐个 SQL 节点换证并执行 `ALTER INSTANCE RELOAD TLS`。对每个节点用新连接核对证书和迁移记账，所有目标节点均验证新 CA 后再移除旧 CA。Helm 可通过 `runtime.volumes` 和 `runtime.volumeMounts` 只读挂载 CA。两个直连 SQL 节点已验证轮换和停机后的显式切换，生产代理仍需按实际连接地址验证证书名称及信任链。[TiDB TLS 文档](https://docs.pingcap.com/tidb/v8.5/enable-tls-between-clients-and-servers/)
- OceanBase CE 4.3.5.6 单节点使用官方 OBClient 验证了服务端证书和加密会话，数据库拒绝该迁移账号的明文登录。Full.NET 使用 MySqlConnector 2.6.1 对同一节点执行 `VerifyFull` 在登录阶段失败，限制 TLS 1.2 后仍重现。临时对照驱动在完整登录包保留 `CLIENT_SSL` 后通过了直连迁移和重跑，错误 CA、主机名、明文和错误预期租户均在写入前被拒。正式依赖尚未包含已验证修复，TLS 直连准入仍受阻。明文迁移验证限隔离环境。[OceanBase 传输加密文档](https://www.oceanbase.com/docs/common-oceanbase-database-cn-1000000002013027)
- OceanBase 经 ODP CE 4.3.5.0-3 通过隔离迁移和重跑。客户端到 ODP 校验 CA 和名称，ODP 到 OBServer 使用 TLS，数据库限制迁移账号可用的代理证书颁发者和主体。仅更换后端证书时，ODP 仍接受不受信 CA 和名称不匹配的证书。因此该拓扑的后端身份校验仍未通过，部署范围维持隔离验证。[OceanBase 双段 TLS 说明](https://docs.oceanbase.com/oceanbase-database/full-link-ssl-configuration)

迁移账号仅使用目标数据库的迁移权限。OceanBase 还要核实租户身份，保留可信的过程定义者及其锁定读取权限。迁移 Secret 与运行 Secret 使用不同名称，且不通过共享 `runtime.secretName` 分发。验证用业务账号只读迁移记账和 UUID 契约，按表授予日程读写与 Outbox 插入所需权限。TiDB 需要读取事件流所有权行，OceanBase 需要读取租户视图以及执行单个 `fn_messaging_lock_producer` 过程。轮询账号只读迁移记账和 UUID 契约并查询、更新 Outbox，OceanBase 另读取租户视图。该授权范围对应日程与 Outbox 用例，完整模块的授权仍需逐项核对。

TiDB 的工作流定义版本、表单版本、通知模板版本、渠道配置版本和场景绑定版本采用逐表 `SELECT, INSERT` 授权。使用实际运行账号检查直接授权和可激活的继承角色。全局或数据库级写权限会与表级授权叠加，运行账号在这五张表上的有效权限不得包含 `UPDATE`、`DELETE` 或 DDL 权限。用隔离库复核实际授权后再开放角色。[TiDB 授权说明](https://docs.pingcap.com/tidb/stable/sql-statement-grant-privileges/)

OceanBase 通知 Worker 的候选授权配置依赖增量 `388_NotificationWorkerLocks.sql`。运行账号对通知意图表和配额政策表使用 `SELECT`，对 `fn_notifications_lock_send_intent` 和 `fn_notifications_lock_quota_policy` 分别按过程授予 `EXECUTE`。收回此前为锁定读临时授予的两张表的 `UPDATE`，核对数据库级授权和可激活的继承角色后，以实际运行账号复验直接修改被拒绝。过程定义者保留目标表所需的锁定读取权限。队列、尝试记录和配额台账的写权限仍按各表用途逐项授予。[OceanBase 4.3.5 存储对象权限](https://docs.oceanbase.com/oceanbase-database/V4.3.5-pl-stored-routines-privileges-mysql-compatible-mode)

一次只运行一个 Migrator，将 `migrationReserve` 计入数据库连接总预算。未来开放业务宿主时，按 API 和 Worker 最大副本数乘以各自连接池上限，再加迁移及其他连接，和目标实例或租户的可用连接限额核对。迁移进程成功退出后核对 `SchemaVersions` 的脚本顺序、摘要和完成步数。诊断按 `tidb`、`oceanbase` 区分数据库遥测，故障记录保留脚本序号、步数、错误类别和时间，连接串、密码和租户身份仅留在受控配置系统。

迁移失败先暂停作业，核对原进程、数据库 DDL 任务、对象定义和最后确认步骤。如果 `ExecutorId` 非空或实际结构与记账不符，保留现场并按原版本和预设核对结果。禁止通过清理执行权、手工补账或切换连接串跳过核对。已确认的步骤间断点可由相同脚本恢复。提交结果不明时，依据独立备份与恢复记录制定修复方案。

### PostgreSQL 与 Oracle 主库 TLS

使用 `runtime.volumes` 和 `runtime.volumeMounts` 将 CA 或 Oracle 客户端钱包只读挂载到 Migrator、Worker 和 API。三个角色的数据库 Secret 分别配置连接账号，并验证同一主库的证书身份。证书轮换前先在隔离环境用三角色的实际配置复测。

- PostgreSQL 连接串使用 `SSL Mode=VerifyFull`。私有 CA 可通过 `Root Certificate` 指向容器内的挂载文件。数据库限制应用账号的 TCP 连接必须使用 TLS。验收核对 `pg_stat_ssl` 的实际会话，证书名称不符和明文连接均须被拒绝。[Npgsql TLS 配置](https://www.npgsql.org/doc/security.html) · [PostgreSQL 17 主机认证](https://www.postgresql.org/docs/17/auth-pg-hba-conf.html)
- Oracle 连接串使用 `PROTOCOL=TCPS`、目标 PDB 服务名和 `SSL_SERVER_DN_MATCH=YES`。使用固定证书 DN 时，将 `SSL_SERVER_CERT_DN` 配成部署批准的服务端证书主题。使用客户端信任钱包时，通过连接串的 `Wallet_Location` 指向包含 `cwallet.sso` 的挂载目录。验收核对 `SYS_CONTEXT('USERENV', 'NETWORK_PROTOCOL')` 返回 `tcps`，并验证证书身份不符时连接失败。[ODP.NET TLS 配置](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/featConnecting.html) · [Oracle TLS 服务端配置](https://docs.oracle.com/en/database/oracle/oracle-database/26/dbseg/configuring-user-authentication-with-transport-layer-security.html)

两库已通过本地 Linux JIT 三角色 TLS 启动，以及 kind 集群中版本化信任 Secret 的挂载和轮换。在隔离验收中按角色核对 Pod 引用的 Secret 和挂载文件摘要。服务端换证后，验证旧信任材料的 Migrator 连接失败，再用新信任材料重跑，核对迁移 journal 和业务 Pod 就绪。目标集群按实际证书和配置执行验收。[Kubernetes Secret 轮换实测](../verification/2026-12-28-postgresql-oracle-primary-tls.md#kubernetes-secret-挂载与信任轮换)

Linux x64 Oracle 选装 Native AOT 的 Host.Api 已验证 `Wallet_Location=system`。使用运行环境已经信任的主库 CA，保留 TCPS、`SSL_SERVER_DN_MATCH=YES` 和批准的服务端 DN。显式 `cwallet.sso` 信任钱包在该原生验收中未通过。[Native AOT 主库 TLS 验收](../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-x64-native-aot-主库-tls)

分阶段轮换先让业务 Pod 同时信任新旧 CA，再切换数据库服务端证书。核对新证书已生效且新连接可用后，滚动移除旧 CA。两库的本地 JIT 演练均保留了同一个认证读取会话。[换证期间的请求连续性](../verification/2026-12-28-postgresql-oracle-primary-tls.md#2026-12-29-证书轮换期间的请求连续性)

Linux JIT 部署启用双向 TLS 时，在保留上述服务端身份验证的前提下，将客户端证书和私钥通过只读 Secret 提供给各角色。

- PostgreSQL 使用 `SSL Certificate` 和 `SSL Key` 指向 PEM 证书和私钥。私钥加密时，通过数据库连接 Secret 注入 `SSL Password`。服务端用 `ssl_ca_file` 指定客户端 CA，并为相应的 `hostssl` 规则启用 `clientcert=verify-full`，按该规则要求匹配证书主题与数据库账号。[PostgreSQL 客户端证书](https://www.postgresql.org/docs/17/ssl-tcp.html) · [Npgsql TLS 配置](https://www.npgsql.org/doc/security.html)
- Oracle 在监听器与服务端启用客户端证书验证，并导入可信客户端 CA。客户端 `Wallet_Location` 需指向包含客户端证书、私钥和服务端 CA 的只读钱包目录。[Oracle TLS 客户端认证](https://docs.oracle.com/en/database/oracle/oracle-database/26/dbseg/configuring-user-authentication-with-transport-layer-security.html)

使用相同数据库账号与服务端信任材料，分别验收可信客户端证书、无客户端证书以及外部 CA 签发的客户端证书。已通过的 PostgreSQL 加密 PEM 和 Oracle 自动登录钱包测试覆盖 Linux JIT 三角色。[Linux JIT 主库双向 TLS 验收](../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-jit-主库双向-tls)

客户端证书轮换先在数据库端启用新旧客户端 CA 重叠信任，再滚动替换应用证书和私钥。为两组材料依次启动独立 Migrator 验证新连接，并检查新 API 和 Worker 就绪。退出仍使用旧证书的角色后移除旧客户端 CA，再验证旧证书握手失败、新证书零脚本重跑与新角色健康检查。PostgreSQL 本地演练使用 `pg_reload_conf()`，Oracle 使用预建的服务端钱包和 `lsnrctl reload -with_ha`。[客户端证书轮换实测](../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-jit-主库客户端证书轮换)

PostgreSQL 已在 Linux x64 Native AOT Host.Api 复验 `VerifyFull`、加密 PEM 客户端私钥和四类证书身份拒绝。Oracle 的 Linux x64 Host.Api 选装包已通过只读 `cwallet.sso` 双向 TLS 回归。PKCS#12 路径通过连接 Secret 注入 `Wallet_Password`，并在进程级信任配置中提供服务端 CA。两种钱包均保留 TCPS 和服务端 DN 校验。Oracle 生产部署边界仍以 ADR-0016 为准。[PostgreSQL 原生验收](../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-x64-native-aot-主库双向-tls) · [Oracle 原生文件钱包回归](../verification/2026-12-28-postgresql-oracle-primary-tls.md#oracle-native-aot-文件钱包修复)

验收原生 API 客户端换证时，分别在加入新 CA 和移除旧 CA 前启动认证读取，记录同一会话跨重载的响应。默认 `SingleSessionPerClient` 会在同一账号、同一客户端再次登录时撤销原会话。使用同一测试账号时，先完成连续读取，再登录新实例。移除旧 CA 后，用旧证书新启动 API，核对 `live` 200、`startup` 和 `ready` 503，并比对数据库端的证书拒绝记录。[原生 API 客户端证书轮换实测](../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-x64-native-aot-客户端证书轮换)

**移除旧客户端 CA 后还要核对存量连接。** 本地演练中，两库都拒绝了旧证书新连接，但使用存量连接的旧实例仍返回就绪 200。正常轮换先摘除并退出旧实例，按实例和数据库会话标识核对旧连接已清零。紧急清退时先核对连接归属及事务状态，避免误断新实例或正在提交的事务。断连后轮询原会话标识直至消失，同时核验新实例的就绪和业务写入。Oracle 演练中观察到会话记录延迟消失，应以实际复查结果为准。[两库存量连接实测](../verification/2026-12-28-postgresql-oracle-primary-tls.md#native-aot-客户端换证期间的持续写入与存量连接)

**写入中断后先核对结果。** 原会话消失或 API 返回 500 都不能单独证明写入已回滚。先按业务标识、版本和幂等记录核对权威状态。确认未提交且重试条件仍成立时，才可按业务规则重发。提交结果未知时，先对账并按业务补偿流程处理，禁止盲目重放。[两库提交前断连实测](../verification/2026-12-28-postgresql-oracle-primary-tls.md#提交前断连与事务回滚)

**PostgreSQL 多主机故障切换**　使用多主机直连时，写端连接串指定 `Target Session Attributes=read-write`。保留 `VerifyFull` 并逐一核对候选主机的证书名称。选主和隔离旧主库由部署环境负责。切换时通过只读探针等待原应用重新连到可写主库，核对另一个节点已恢复同步复制。旧主库重新加入后，确认它处于只读恢复状态，能读到离线期间和重新加入后提交的两批回执。若发现多个可写节点，停止放量并先处理写端隔离。使用 Patroni 严格同步模式时，计划停主前需同时检查 PostgreSQL 同步状态和 Patroni 的同步成员登记。[本地自动选主实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#postgresql-自动选主与旧主库重新加入)

**协调网络分区**　旧主库失去 etcd 连接时，存量 SQL 会话仍可能持有行锁。恢复写流量前，从旧节点本地或独立管理通道确认数据库已停机或进入只读恢复状态，并核对原写事务已终止。客户端连接超时不足以证明停写。保留旧主停写、新主提升及恢复复制的时间记录，检查 DNS 重试和协调服务超时对停写顺序的影响。[主库与 etcd 分区实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#postgresql-主库与-etcd-网络分区)

**etcd 失去多数派**　仅剩一个成员能返回版本信息时，仍需检查协调服务能否完成健康检查。暂缓业务写入，逐一确认数据库的可写状态和旧事务是否终止。若原成员数据完好，先恢复协调服务多数派，再确认仅有一个可写主库、同步备库已登记、复制已追平。按恢复前的业务版本和回执核对未决请求后再恢复流量。不要假定原主库必然重新当选。[多数派丢失与恢复实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#etcd-失去多数派与恢复写入)

**主库进程冻结**　如果 PostgreSQL 和 Patroni 一起失去响应，先暂停业务写入。即使其他节点已经接管，也要通过独立于冻结进程的管理通道确认旧写端无法继续执行待决提交。不要直接解冻仍持有写会话的旧主库。确认旧进程已终止、唯一主库可写且同步备库已就绪后，核对未决请求的业务结果和回执。旧节点按备库重新加入后，再比对业务行及回执。无法确认旧写端隔离时，保持停写。[主库冻结与外部隔离实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#postgresql-主库冻结与外部隔离)

验证自动隔离时，从独立管理通道记录旧节点停机、重启或进入只读恢复的证据，以及新主接管和首次同步提交的时间。三个 Hyper-V 来宾的演练覆盖软件 watchdog 重启、协调网络分区和单个来宾断电。目标物理宿主故障和目标写入口仍须在部署环境复测。[跨来宾故障切换与自动隔离实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#postgresql-跨来宾故障切换与旧主自动隔离)

入口验收使用切换前的 HTTPS 地址和访问令牌核对原会话，再经同一入口提交业务写入并从新主核对回执。如果客户端使用刷新 Cookie，随后核对刷新成功且替换记录属于原会话族。[固定 HTTPS 入口实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#postgresql-固定-https-入口的故障切换复测)

**切换后的 API 与 Worker 检查**　无可写主库期间，分别查看 `/health/live` 和 `/health/ready`。存活返回 200、就绪返回 503 时，保持实例退出接流，等待写端恢复。确认主库唯一可写且同步备库就绪后，检查就绪恢复为 200，用原会话核对切换前的业务记录。确认 Outbox 轮询恢复，按业务 ID 检查积压和新增事件的处理时间、领取次数、租约释放和死信状态。提交结果不明的请求先对账，避免盲目重发。[本机切换验证](../verification/2026-12-28-postgresql-oracle-application-recovery.md#postgresql-切换期间的-api-与-worker-恢复)

**切换期间的认证响应**　普通 JWT 和 OIDC 资源请求无法读取权威会话时返回 503 `common.dependency.unavailable`，数据库准入耗尽返回 503 `common.database.capacity_exhausted`。两者均拒绝本次操作并返回 Retry-After。保留原会话，关联查询日志与选主时间，恢复后用原令牌做一次只读检查。401 表示凭据无效，403 表示权限不足，429 表示限流。不要自动重放写请求。[早期独立进程实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#postgresql-独立进程切换验证)中的断库 401 属于旧行为。

**Vue 管理端重新连接**　业务请求返回 401 后，如果刷新会话时网络中断或服务返回 500、502、503、504，管理端会隐藏受保护页面，显示“暂时无法验证会话”。服务恢复后点击“重新连接”，重新核实用户、权限、导航和租户范围。明确拒绝刷新时返回登录页。重新连接不会重放故障前失败的操作，重新提交前先查业务记录或回执。[模拟接口验证](../verification/2026-12-28-postgresql-oracle-application-recovery.md#vue-临时认证故障恢复)和 [PostgreSQL 实库切换](../verification/2026-12-28-postgresql-oracle-application-recovery.md#vue-与-postgresql-真实切换)分别记录了覆盖范围。演练时给浏览器和独立探针分配不同账号，避免同一客户端再次登录导致原会话被撤销。

**OIDC 会话检查**　服务端读取浏览器票据失败时，受保护请求返回 503 和错误码 `identity.browser.session_unavailable`。已打开的管理端会隐藏工作台并显示“暂时无法验证会话”，无需刷新页面。服务恢复后点击“重新连接”，核对用户、会话和当前租户，再继续操作。仍不可用时页面保留重连入口。若票据已失效，按正常流程重新登录。普通业务 503 不触发此流程。失败的写入应先查业务记录或回执，再决定是否重新提交。见 [OIDC 免刷新恢复实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#oidc-免刷新恢复)。

**刷新令牌已兑换但票据保存结果不明**　连接中断不能证明写入回滚。主库恢复后，使用原页面“重新连接”核对会话。不要重放旧刷新令牌、手工解锁或按票据 ID 强制删除。排查时只核对兑换次数、票据版本和租约状态，勿将令牌、Cookie 或密文写入日志。

- 若版本已递增且租约清空，失败清理不能删除新版本。会话仍有效时，重连可以恢复原身份。见 [OIDC 票据提交应答丢失](../verification/2026-12-28-postgresql-oracle-application-recovery.md#oidc-票据提交应答丢失)。
- 若旧版本和租约仍在，等待租约到期。下一次会话检查会按原版本和租约清除旧票据，返回 401 后重新登录。若清理时已有新版本提交，服务端会重新读取票据。见 [OIDC 刷新令牌轮换中断](../verification/2026-12-28-postgresql-oracle-application-recovery.md#oidc-刷新令牌轮换中断)。
- 清除浏览器票据不会自动撤销授权服务器上的凭据。若怀疑凭据泄露，应撤销对应应用会话，并核对后续访问和续期均被拒绝。

**升级前检查 OIDC 清理配置**　Worker 现在按宿主类型注册清理循环，移除了对 `FullNet:ObservabilityAdmin:HostRole` 的依赖。曾经开启保留清理但未配置监控角色的部署，升级后可能首次实际执行删除。上线前核对 Worker 的 OIDC、保留天数和数据保留要求。

- 仅当 Worker 的 `Identity:Oidc:Enable` 与 `Identity:Oidc:Retention:Enabled` 同时为真才会执行清理。保留清理默认关闭，`RetentionDays` 默认 30 天，`PollSeconds` 默认 3600 秒。启用后启动时先执行一轮，后续按间隔轮询，每轮最多删除 500 条令牌记录。
- 清理截止点为当前 UTC 时间减去保留天数。令牌创建时间必须早于截止点，且状态已非有效或过期时间也早于截止点。仅失去浏览器票据不会提前删除仍有效的刷新令牌。过期时间刚好等于截止点的有效状态记录仍会保留。实际删除还取决于轮询时间与积压量。
- 清理同时涉及过期浏览器票据、注销投递记录和失效孤立授权。可通过 Worker 的事件 4511、4512 检查运行结果和异常。关闭清理不能恢复已经删除的数据。详见[四库孤立刷新令牌清理](../verification/2026-12-28-postgresql-oracle-application-recovery.md#四库孤立刷新令牌清理)。

**Host 租户套餐创建和更新**　先执行迁移 `397_TenancyPackageReceipt.sql`，再升级 API。套餐变更与 `fn_tenancy_package_receipt` 回执同事务提交。服务在提交阶段遇到数据库或连接故障后，按本次服务端回执主键核对一次，核实成功时返回原结果。无法核实时保留异常，不自动重新执行写操作。回执保存套餐快照，需随业务库备份恢复。当前未设置自动清理，删除回执会失去对应请求的去重依据。

调用方可在创建和更新的 JSON 正文中传入非空 UUID `requestId`。结果不明确时，同一操作人可携原标识、原参数和原版本再次提交。已成功的请求会返回当时的结果，读取当前状态请另查详情。复用标识修改目标、操作、版本或内容会返回 409 和 `tenancy.tenant_package.request_conflict`。Vue 管理端仅在同一编辑窗口内复用未改动的请求标识，刷新或重开窗口后需先核对结果。

若提交应答和回执查询同时中断，HTTP 500 仍可能对应已提交的写入。保留原请求，等就绪检查和认证读取恢复后再用原标识核对。即使重发成功，也不要用返回的历史版本覆盖列表中的更新版本，先按套餐 ID 刷新详情。[PostgreSQL 与 Oracle 原生 HTTP 断连实测](../verification/2026-12-28-postgresql-oracle-primary-tls.md#native-aot-套餐回执断连复验)

**主备切换或从备份恢复后**，先隔离旧写端，确认应用连接指向唯一可写主库，再核对套餐及同一恢复点的回执。若恢复点早于请求提交时间，目标库中可能同时缺少业务变更和回执。此时即使沿用原 `requestId` 也可能再次执行写入。先对账恢复点至故障期间的请求，再决定补录或补偿。仅凭版本号相同无法证明两端内容一致。[套餐回执切换与恢复实测](../verification/2026-12-28-postgresql-oracle-application-recovery.md#套餐回执的主备切换与备份恢复)

未传标识、使用旧版实例或执行禁用操作时，不可借助重复请求确认归属。创建后若未收到 ID，按业务编码查找唯一记录，更新后按原 ID 核对预期字段及版本。相同字段、409 和响应顺序都不足以证明是哪个请求提交的。无法确认时保留现场并对账，不要换用最新版本强行重发。[旧版两库并发重发实测](../verification/2026-12-28-postgresql-oracle-primary-tls.md#linux-x64-native-aot-提交应答丢失)

### 跨镜像回退实测

2026-12-08 在本地 kind Kubernetes 1.35 中，分别用两份已有的 Linux Native AOT API 和 .NET 11 Worker 构建制作镜像。API 二进制 SHA-256 前缀为 `4676d758`、`c317e38b`，Worker 为 `e7177169`、`5b2d6dc8`。按 Worker → API 完成镜像升级和回退，两个角色均经过 Helm 修订 `1 → 2 → 3（失败）→ 4`。缺失镜像用 `imagePullPolicy=Never` 模拟，失败阶段每个角色保留两个上一修订的就绪 Pod。回退后逐 Pod 核对实际镜像和二进制摘要，确认与修订 1 一致，外部 ConfigMap 和 Secret 引用及进程环境变量也恢复为初始版本。

在初始、升级、失败和回退四个阶段，对两个 API 副本各请求一次 `/api/v1/me`，8 次均返回 200，并确认用户与会话标识一致。验收复用同一隔离 SQL Server 结构、两套 Redis 及共享 Data Protection 密钥环，关闭 Ingress、HPA 和 NetworkPolicy。该场景使用固定 Chart 和已有发布件，覆盖应用镜像与外部配置引用回退。跨数据库结构版本恢复按联合恢复流程另验。

### PostgreSQL 与 Oracle 存量升级回归

在隔离 Linux 执行机准备同一版本的 Migrator、API、Worker 三角色 Release 构建。旧版的迁移清单须早于 `430_GrowthReferralObservations.sql`，新版须包含它。以下入口接受两个构建的 `bin` 根目录，每个角色输出位于 `Full.NET.Host.<角色>/release`。Docker 引擎需要已经具备 PostgreSQL 17、Oracle Free 23、Redis 8.6 和脚本锁定的 ASP.NET 运行时镜像。

```bash
proof_dir="$(mktemp -d)"
CI=true python3 tests/deployment/oci_relational_upgrade.py \
  --old-root /secure/previous/build/bin --new-root /secure/candidate/build/bin \
  --output "$proof_dir"
```

夹具创建本轮独占的数据库、Redis 和内网，先用真实旧版应用写入站内信，再在 430 的建表和建索引之间中断候选 Migrator。续跑后核对旧记录、索引和迁移 journal，再启动旧版 API 和 Worker 读写同一升级后的数据库。回执记录两版构建摘要、每个阶段的消息及 Outbox 结果和分账号授权。

迁移所有者负责结构与播种。API 和 Worker 用不同的数据库账号。回归读取实际对象授权，并验证这两个账号无法建表、改表、改迁移记账或修改事件流所有者。测试限定于站内信、Outbox 及相关模块闭包，目标部署应按启用功能核对各自的权限。[两库实测记录](../verification/2026-12-31-postgresql-oracle-upgrade.md)

### HPA 与 NetworkPolicy 实测

启用 HPA 时，API 和 Worker 的 Deployment 由 HPA 管理副本数。关闭 HPA 的角色仍由 `replicaCount` 指定副本数。旧 Chart 曾在 HPA 扩容后继续声明 `spec.replicas`，导致 Helm 4 的服务端应用与 Kubernetes `scale` 字段发生冲突。回退应用镜像时，涉及仍声明该字段的旧 Chart 修订应保留修复后的 Chart，恢复已验证的镜像摘要与配置引用。副本字段所有权见 [Kubernetes HPA 文档](https://kubernetes.io/docs/concepts/workloads/autoscaling/horizontal-pod-autoscale/#migrating-deployments-and-statefulsets-to-horizontal-autoscaling)。

2026-12-08 在本地 kind Kubernetes 1.35 和 Helm 4.3.1 上复验。启用真实 Metrics Server 后，旧 Chart 的 API 和 Worker 均从 2 扩至 3 个就绪副本。随后用修复后的 Chart 更新准入队列配置，升级全程观察到的期望副本数为 3，滚动完成后各角色均为 3/3 就绪。同一集群中，符合 Chart 入口选择器的探针访问两个 API Pod 的就绪端点均成功，标签不符的探针均被拒绝。SQL Server 与 Redis 的 Pod 出站规则由隔离夹具补充，Metrics Server 使用本地测试的 kubelet 证书配置。

## 升级前

1. 备份数据库与 `framework-manifest.json` 摘要
2. 在预发环境执行 `diagnose --profile production`
3. 核对新版本迁移编号闭包与模块预设
4. 停止应用框架目录的写入与运行进程，保留本地定制；升级预览报告冲突时先人工合并，不强行覆盖

### 报表导出在途任务

包含报表导出输出身份变更的升级先按[报表切版手册](./reporting-output-cutover.md)向所有旧 API 实例应用 `api.reportingExportAdmissionEnabled=false`，验证有权会话的导出提交返回 503，并等待滚动更新和在途创建请求结束。保持旧版 Worker 排空存量，再将旧 API 和 Worker 停稳。正式发布使用 `Invoke-FullNetRelease.ps1 -ReportingOutputCutover`，核对旧宿主持续停稳、主库未完成任务、残留租约、待确认上传和未绑定就绪文件；任一阻断项未清零就不切版。新 API 保持暂停，完成原文件读取及授权复核后才按手册放行。健康检查、租约到期或队列暂时为空不能替代这些门禁。

旧版上传成功但完成写入失败的处理中任务可能已有就绪文件，新版无法从旧文件名可靠推断该次输出行数；在当前授权仍有效且选中的就绪文件缺少可识别身份时，会保留处理中而不自动绑定或再次上传。遇到此类任务，应隔离相关执行、保留任务和文件证据并人工升级处置；在未确认文件归属、行数、授权及外部影响前，不得猜测行数、改写文件身份、删除文件、直接修改任务状态或混跑旧版消费者。当前没有已验证的通用修复工具，未解决的存量必须作为升级阻断项。回退到旧版前同样需要停止准入并排空或隔离新版在途操作，不能假定混版恢复安全。

## 升级步骤

涉及报表输出格式变更时，先完成[报表切版门禁](./reporting-output-cutover.md)，由发布负责人维持旧写入方停稳。

0. **预览受管框架升级**。从受信任的 Full.NET 源码树运行 `node scripts/templates/upgrade-framework.mjs --app <AppRoot> --package <NewTemplatePackage> --dry-run`。升级到固定候选时，预览和应用均传入 `--distribution-sha256 <SHA-256>`，摘要从受信任的发布记录获取。核对预览的 `updates`、`removals` 和 `conflicts` 后，以 `--apply` 替换 `--dry-run` 提交。退役文件仅在字节与旧清单一致时从新框架移除，原件保存在返回的 `recoveryRoot/previous` 中。已定制或缺失的退役文件需先解决冲突。应用自有 `src/` 由应用团队维护。
1. **Migrator**：应用 SQL Server/MySQL 成对迁移
2. **Worker**：滚动重启，等待 Outbox/Jobs 消费追平
3. **Api**：滚动重启，验证健康检查与关键读取路径

## Ubuntu/MySQL 的单角色发布步骤

`eng/deploy/ubuntu/Release-Application.sh CHART ROLE [--plan]` 接续 Ubuntu 参考部署，读取已审核的 `/etc/fullnet/release/common.json` 和对应角色 values。安装脚本到 `/usr/local/lib/fullnet/` 时使用 root 属主与 `0700`；migrator 依赖已经安装的备份服务，api 仍沿已有入口刷新网关。

`--plan` 先冻结两份 values、打包候选 Chart 并实际渲染，输出角色和候选摘要，不启动备份、不改 MySQL、不访问集群或升级资源。正式执行在该次调用内复用同一冻结包和 values，强制 production 及单一选定角色，防止配置漂移把 worker 发布到 api Release。重新执行会重新冻结输入，输入发生变化时需重新审查。每次命令只负责一个角色，发布协调者仍按 Migrator → Worker → API 推进。

```bash
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" migrator --plan
```

migrator 在候选渲染通过、备份服务成功后才开启临时 DDL 设置；读取原值、确认启用、发布后恢复并复核，恢复失败不输出成功结果。SET 响应丢失也会执行恢复。包和渲染有六十秒期限，Helm 操作使用自身十分钟等待及外层硬期限。可处理的退出和 TERM/INT 会执行清理；强杀进程或主机异常后的参数状态仍需人工核对，不能由预览或脚本存在推断恢复已经完成。

成功清理本轮暂存目录；失败仅保留私有且有界的原始诊断，values 与候选副本会被移除，秘密不直接回显到终端。该普通角色步骤不承担报表输出切版、旧消费者排空或联合恢复；涉及这些变更时使用上方对应手册和正式门禁。

## 对象存储公开证书同步

在已安装对象存储的 secondary 节点执行既有入口，参数为公开 PKI 路由所在的 primary IPv4：

```bash
sudo /usr/local/lib/fullnet/Receive-ObjectCertificate.sh PRIMARY_IPV4
```

默认从 primary 的 80 端口 /pki/object-server.pem 下载到 /etc/fullnet/object-storage/ 下本轮私有暂存目录；使用固定地址、二十秒下载预算和 32 KiB 上限，不经过环境代理、不跟随重定向，要求 HTTP 200。证书是公开数据，内容身份依赖本地受信 application-ca.pem、server.env 中的 OBJECT_BIND_ADDRESS、sslserver 用途/有效期和原 object.key 的公钥，不能把网络可达或 HTTP 成功当作证书可信。仅接收签发器当前提供的单个 PEM 叶证书，不轮换本地 CA 或私钥，不判断 CRL/OCSP 或发行版本新旧。

接收器对输入文件做所有权、类型、链接和权限检查；私钥仅在内存中经 stdin 提取公钥，不复制到新的文件、命令参数或输出。独占 .certificate-sync.lock，提交前再次核对本地输入未变；不使用或覆盖固定 object.next。校验完成后在同文件系统原子替换为当前执行者所有、fullnet-storage 组、0640 的 object.pem，同证书且元数据正确时不改 inode。自定义部署可显式给出 --directory、--port、--group；目录必须由调用者拥有且不可被组/其他用户写入，正式默认目录仍要求 root。

成功输出一条 status=updated/unchanged JSON，含公开证书 SHA-256 指纹及本轮 certificateInstalled；成功回执的 serviceActivationVerified=false。提交前失败保留原证书，错误只报告固定码；如提交已完成但暂存清理失败，则失败回执明确 certificateInstalled=true，不能推断旧文件仍有效。可处理的 TERM/INT 会清理本轮暂存，强杀、掉电和在线对象服务是否加载新证书仍须另行核对。

提供 fullnet-object-certificate.service/.timer 源码，保留 UTC 18:10 每日同步及最多五分钟随机延迟；服务期限九十秒、内存 128 MiB，仅允许写证书目录。这些单元不会由本次开发或测试安装、启用或触发。定向入口 helm-runtime-focused / object-certificate 只使用临时 CA/私钥、真实 OpenSSL 与回环 HTTP/TLS，检查签名/IP/用途/有效期/公钥、并发锁、原子读者、旧文件保留及提交状态，不访问部署节点。验证语义依据 [OpenSSL 3.0 证书验证选项](https://docs.openssl.org/3.0/man1/openssl-verification-options/)与 [公钥导出](https://docs.openssl.org/3.0/man1/openssl-pkey/)。

## 双节点集群网络核对

使用已有 Kubernetes 授权，显式指定两个不同的 Ready、可调度节点和目标 context：

```bash
eng/deploy/ubuntu/Verify-Cluster.sh PRIMARY_NODE SECONDARY_NODE \
  --kubectl kubectl --context TARGET_CONTEXT
```

省略 --kubectl 时复用 k3s kubectl；不修改 kubeconfig，也不创建或提升权限。调用方需要读取节点，以及创建/读取/等待/删除本轮 Namespace、Pod 和执行 Pod 命令的权限。入口会实际创建随机 fullnet-infra-check-* 命名空间，仅在其中创建两个探针 Pod，不操作业务命名空间。--image 可显式给出预载镜像或固定摘要；默认 rancher/mirrored-library-busybox:1.37.0，镜像须提供 sh/httpd/nslookup/wget/sleep。

先核对节点 UID、Ready 与可调度性，再把 server/client 固定在不同节点。Pod 非 root、根文件系统只读、禁用自动挂载 SA Token，资源上限 CPU 100m/内存 64 MiB、生命周期 300 秒，服务内容只写本轮 emptyDir。实际执行集群 DNS 解析和客户端到服务端 Pod IP 的 HTTP 请求，响应必须是本轮随机值；复核 Pod UID、容器/镜像及节点 UID 未更换后再清理。每次命令有超时和 4 MiB 输出上限，不把远端原始错误或 kubeconfig 回显到终端。

创建响应丢失或信号中断也按本轮标签核对归属；清理时命名空间 UID/标签不符会停止删除并报告失败。必须等待删除并再次查询确认不存在，才输出 status=passed、namespaceDeleted=true 的单条 JSON；删除失败/假删除只输出失败和本轮命名空间定位码，不能按旧摘要判定成功。节点更换、命名空间终止异常和物理主机掉电仍需人工复核，不以本探针证明业务故障接管、外部渠道或容量。

手动聚焦入口 helm-runtime-focused / cluster-network 运行十七条受控命令用例及一次真实 Kind 两工作节点场景。Kind v0.30.0 使用官方校验和，Kubernetes v1.34.0 节点镜像固定发布摘要，独立 kubeconfig 和唯一集群不连接发布环境；结束复核临时命名空间和集群容器均已删除。它验证同一执行机上两个 Kubernetes 节点的实际协议，生产 CNI、物理故障域和 Capacity-not-verified 状态另保留。固定测试镜像依据 [Kind v0.30.0 发布记录](https://github.com/kubernetes-sigs/kind/releases/tag/v0.30.0)。

## Ubuntu 发布运行证据封存

### 生成角色更新 OCI 包

使用既有 Linux x64 JIT publish tar 和受信基础 OCI 包，不依赖 Docker 守护进程：

```bash
python3 eng/deploy/ubuntu/Pack-OciImage.py --publish api-linux-x64.tar --role api \
  --tag CANDIDATE --base-oci reviewed-base.oci.tar --base-digest sha256:REVIEWED_MANIFEST_DIGEST \
  --cache /var/cache/fullnet/oci --output /srv/fullnet/releases/CANDIDATE/api.oci.tar
```

role 支持 api/worker/migrator；对应宿主 DLL、deps.json、runtimeconfig.json 必须存在且非空。基础 OCI 必须为单一 linux/amd64 镜像，引用的 SHA-256、大小和 rootfs 层数必须一致；--base-digest 固定预期镜像 manifest，不是 OCI 外层 tar 摘要。需要先从受信交付取得该值，摘要校验不代替来源认证。不传 --base-oci 时仍仅从微软 MCR 的 ASP.NET 11.0 下载，解析 amd64 平台并验证描述符；建议显式固定 --base-digest，成功 JSON 会记录实际基础 manifest，下载使用 curl 的证书校验和有界期限。

离线输入可为干净运行时包，或旧 Full.NET 包；后者仅当最后应用历史标记、app/ 路径和未压缩 DiffID 均核对通过时才替换旧应用层，运行时层字节和摘要保持不变；Docker 基础层的 mediaType 会规范为 OCI tar+gzip，避免混合类型 manifest 被导入器拒绝。拒绝归档越界、重复规范路径、链接、设备、FIFO、whiteout 和文件/目录冲突。只接受 JIT 入口，不把 Native AOT 产物包当作 DLL 发布包。应用层排序、权限、时间戳和 gzip 头规范化，同样的受信基础与应用内容可复现；点文件保持原名，可执行位保留，容器使用 UID 1654。

在线 blob 下载为重定向预留至少 64 KiB 的有界传输预算，但最终大小与 SHA-256 仍须精确匹配 descriptor；只跟随 HTTPS，最多五次。下载、IO、元数据、归档失败分别输出固定分类（下载/IO 含数字退出码），不输出原始 URL、路径或远端响应。

生成 OCI tar 与同名 .manifest.json，目标存在即拒绝覆盖；归档最后排他提交，普通失败清理本轮 sidecar 和暂存文件，成功输出 manifest/base/archive 三种摘要。输出父目录须预先存在；cache 是操作者明确指定的复用位置，不作为发布成功标记。每个归档条目与展开范围上限 4 GiB、最多五万成员，基础最多 128 层，仅支持 sha256 和 tar/gzip 层。强杀或掉电可能留下独立 sidecar，保留并核对后另选输出，不自动删除历史文件或把 sidecar 当作完整镜像。

定向验收 helm-runtime-focused / oci-packaging 使用合成基础层和 publish 内容，仅证明 OCI 结构、摘要和打包行为，不证明运行时来源、真实程序集启动、容器导入或 Kubernetes 发布。参考 [OCI 描述符](https://github.com/opencontainers/image-spec/blob/main/descriptor.md)与 [DiffID 规则](https://github.com/opencontainers/image-spec/blob/main/config.md)。

需要验证真实导入与入口时，选择手动入口 helm-runtime-focused / oci-runtime：只发布 tests/deployment/fixtures/oci-runtime/ 的无业务依赖 .NET 11 探针，正式 Pack-OciImage.py 从 MCR 获取运行时并输出基础/候选/归档摘要，通过 Skopeo 导入本机 Docker。三个角色的入口分别以镜像自身 UID 1654 启动，运行时再核对工作目录、环境、点文件和应用代次；API 离线更新验证运行时层保留、旧应用文件消失，错误代次须真实退出失败。

该入口仅接受显式隔离 Linux 和本地 Unix socket Docker context，且要求 DOCKER_HOST 与该 context 一致。导入器使用执行机已有 sudo -n 权限处理归档内的 root 所有权，目标守护进程显式绑定，容器应用权限不提升。探针容器禁用网络、根文件系统只读、CPU 1/内存 128 MiB/进程 64，命令有硬期限；构建输出、下载缓存和 OCI 包均在系统临时目录，结束只删除本轮唯一标签/名称的镜像和容器，不执行 prune 或复制整仓。Skopeo 使用 [OCI archive 到 Docker daemon 传输](https://github.com/containers/image/blob/main/docs/containers-transports.5.md)，不向远端仓库推送。通过结果只认证镜像传输与 .NET 探针入口，不替代 Full.NET 三个完整业务宿主、数据库迁移、Native AOT 或生产 Kubernetes 的验收。

### 采集并封存运行快照

角色升级结束后，使用已有只读 Kubernetes 权限采集一次运行快照。入口不读取管理员密码或 Key Ring，不执行 MySQL，不写 Nginx 或修改工作负载；凭据交付、配置生效和密钥恢复各自按原步骤验证。

```bash
sudo python3 /usr/local/lib/fullnet/Finalize-Application.py /srv/fullnet/releases/RELEASE_TAG \
  --namespace fullnet-production --api-deployment fullnet-api --worker-deployment fullnet-worker \
  --api-image registry.example/fullnet-api:CANDIDATE --worker-image registry.example/fullnet-worker:CANDIDATE
```

两个预期镜像必须显式给出，推荐使用固定摘要引用。默认每角色 2 副本、健康端口 8080；可用 --replicas 1～4、--health-port、--kubectl 指定实际拓扑与工具。每角色副本须位于不同节点，同角色实际 imageID 须一致。默认 k3s，也支持独立 kubectl 可执行路径；凭据由已有 KUBECONFIG 提供，不放入命令参数。采集与 Release-Application.sh 共用 /run/fullnet-release.lock，锁冲突直接拒绝。

仅当 Deployment 已观察本代、目标/更新/就绪/可用数一致，选中 Pod 都为 Ready 且镜像匹配预期时，才逐 Pod 建立仅监听回环的健康隧道；HTTP 200 且正文 Healthy 才通过，Degraded、重定向和过大响应均拒绝。采集前后再次核对部署代次、Pod UID、容器身份和源摘要；中途滚动、重启或修改候选需重新采集，原始集群错误不回显。单个集群命令有二十秒期限和 4 MiB 输出上限，隧道启动十秒、健康请求三秒总期限（涵盖连接、响应头及正文，持续滴流不能续期）；总期限耗尽以 pod_health_timeout 拒绝封存，退出回收本轮子进程并释放发布锁。

前端默认 RELEASE_TAG/frontend；混合角色发布可用 --frontend 显式指定 releases 下另一前端目录，回执记录相对位置。候选至少包含 source-manifest.json、chart.tar、前端 index.html；只对前端文件和根目录明确的 manifest/OCI/chart 产物计算摘要，不复制源码或归档。拒绝链接和硬链接产物；前端最多一万文件，发布根产物最多 128 个。操作员应冻结候选的写入，脚本不代替发布包签名或产物来源认证。

全部通过后，在候选下原子创建私有 runtime-evidence/，包含 runtime.json、inputs.json 和精确 SHA256SUMS；旧目录一律拒绝覆盖。运行失败退出 1，stdout 不留成功回执，清理本轮暂存目录；成功只报告 sealed 及核对数量。这里的原子可见性不代替备份介质持久性，不写全局 COMPLETE/恢复标记，不证明数据库、密钥、外部渠道、RPO/RTO 或容量；保持 Capacity-not-verified。定向入口 helm-runtime-focused / release-evidence 只使用受控 kubectl、回环 HTTP 与临时文件，不访问真实集群。

## Expand/Contract

- 仅追加列/表时使用 Expand；删除或重命名列前必须 Contract 旧读路径
- 跨版本框架源码升级时合并 `framework/fullnet/`，保留 `src/` 业务所有权
- 升级器校验完整包摘要、清单副本、路径与链接，并重新投影应用既定模块预设和双库迁移清单；预览后的输入变化会拒绝提交。模块闭包改变须另行设计迁移。退役受管文件按预览清单处理，数据库结构变更仍由 Migrator 执行。
- 固定预设执行历史 203 UUID 修复时，Migrator 按清单内的建表来源保留所选表的完整校验与恢复；未选表必须同时不存在于数据库，否则拒绝预设漂移。变换仅匹配两库历史全文摘要，不改写资源或 DbUp 记账名称；无清单的完整底座仍执行原脚本。此适配不支持通过修改清单删除已有模块，也不替代模块新增/退役的数据迁移设计。
- 应用根目录的依赖锁文件、Vue 骨架和宿主属于应用资产，升级器只更新 `framework/fullnet/`；应用资产的兼容合并仍需开发者处理和验证。

## 回退

- 数据库：使用备份恢复或执行已验证的 down 脚本（若提供）
- 应用：回滚到上一版本镜像/源码包，保持迁移版本一致
- 框架源码：升级输出 `recoveryRoot`，其中 `previous/` 与 `previous-manifest.json` 保存原框架及根清单，成功后也不自动清理。普通提交失败会恢复原目录与清单；失败的新内容保留在恢复区。
- 进程中断：应用根目录存在 `.fullnet-upgrade.lock` 时，后续升级失败关闭。停止所有相关进程，按锁内 `recoveryRoot` 核对 `previous/`、`next/`、活动目录及两份清单；保留全部内容后恢复匹配的框架/清单。完成检查后再人工移除锁；不能直接重试或删除恢复区。源码恢复不代替数据库、密钥或对象文件恢复。

## Ubuntu 三角色集中发布

普通升级可一次准备三个角色，减少重复打包和配置读取。先用同一候选 Chart 集中预览：

```bash
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" all --plan
```

一次调用持有同一个发布锁，只打包一次 Chart，在第一次渲染前冻结 common.json、migrator.json、worker.json、api.json。三个角色分别强制 production=true 和单一角色；全部渲染通过后才允许任何备份、DDL 或 Helm upgrade。每次渲染/升级前及集中渲染结束均复核冻结输入摘要；原配置后续变化不改变本批，冻结副本篡改则立即拒绝。

批量入口要求这四份文件为 JSON 对象，每份最多 1,048,576 个字符。common 与每个角色的 image 配置合并后，registry/repository/tag 必须一致，tag 须显式设置为有效镜像标签且不能为 latest；例如在 common.json 中统一提供 image.tag，并避免角色覆盖为另一候选。不同角色仍使用仓库名后的 -migrator/-worker/-api 后缀。缺失标签、混合版本、异常类型或无效 JSON 在 Chart 打包、备份、DDL 和升级之前拒绝；单角色入口不受此批量检查影响。同名标签不是镜像内容摘要证明，仍须按候选镜像完整性和实际运行证据核对内容，不据此绕过报表切版门禁。

只有已确认不涉及报表输出格式切版、无需专门旧消费者门禁的普通升级，才使用显式执行模式：

```bash
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" all --ordinary-upgrade
```

执行顺序固定 Migrator → Worker → API。只在 Migrator 前启动备份，沿原流程启用/恢复临时 DDL；恢复并核对原值后才能继续 Worker。API 完成后沿原入口刷新网关。任一阶段失败立即停止，不执行后续角色，也不自动回滚已经完成的数据库或宿主发布。涉及报表格式变化仍须先走本文开头及 reporting-output-cutover.md 的既有专用门禁，不能用 ordinary 标志跳过。

成功回执保留 role/action/chartSha256，增加有序 roles、completedRoles 及四份 valuesSha256；plan 的 completedRoles 为空，不能当成发布完成。candidateImageTag 为本批冻结 values 实际核对的统一版本，单角色为 null，表示未执行跨角色版本认证；该字段不代表镜像内容不可变或运行版本已验证。批量 JSON 在任意对象层级出现重复键，或含 NaN/Infinity 时，在外部发布命令前拒绝，避免解析器对同一配置得出不同结果。失败标准错误报告 completedRoles 和 ddlRestorePending，标准输出无成功回执；只有完成实际 DDL 恢复和暂存清理才输出成功。执行与先前预览是不同调用，应逐项比较候选及四份配置摘要；文件变化时重新审查，不以旧预览批准新输入。单角色入口仍可独立使用。

定向入口 helm-runtime-focused / ubuntu-role-batch 复用一个隔离环境集中覆盖直接受影响的单角色控制流与批量顺序、冻结、失败停止、DDL 恢复、部分进度；真实 Helm 3/4 只做渲染，不连接发布集群。计划核对不证明镜像内容、真实数据库迁移、线上切换、恢复目标或容量。

回执另提供 chartContentSha256：对归档内普通文件按路径排序，记录文件长度和原始字节 SHA-256，再以固定 JSON 编码计算整体摘要；不纳入 tar/gzip 的打包时间、属主和权限。相同 Chart 重新打包时 chartSha256 可能改变，跨调用核对应比较 chartContentSha256、四份 valuesSha256 及 candidateImageTag；chartSha256 继续证明该次归档字节与调用内冻结完整性。内容身份不替代签名、审批、注册表镜像摘要或实际发布验证。链接、重复/不安全路径、空清单、超过 4096 个普通文件或单文件超过 16 MiB 的包会被拒绝；既有批准回执缺少该字段时须重新取得候选内容证据。

该手动入口可选 v3.16.4、v4.0.0 或现场读到的 v4.3.1；两个 Helm 4 版本仅执行相应真实渲染方法，不重复受控控制流集合。v4.3.1 在执行前独立校验官方归档 SHA-256、与安装二进制逐字节比较及版本号。[现场同版定向作业](https://github.com/yan041108/Full.NET/actions/runs/44902114817/job/136840004791) 已用 v4.3.1+gc0d08d0 验证当前三角色同包渲染与候选版本回执；这份隔离结果不表示目标节点已完成预演或升级。

批量入口支持追加 --expected-plan FILE，在所有渲染后、任何备份/DDL/升级前，自动核对 chartContentSha256、四份 valuesSha256 与 candidateImageTag；可同时用于 --plan 和 --ordinary-upgrade。该文件须为 root 所有、不可组/全局写、无链接的普通文件，最多 64 KiB，且是 fullnet-production 的 all/plan、正确顺序 roles、空 completedRoles 的 schemaVersion=1 回执。文件在本次读取候选前冻结并纳入后续摘要保护，不读取变化后的原回执。

保存每次独立的 plan 文件时由 root 创建，禁止覆盖已有回执，再显式用于候选复核或普通升级：

```bash
sudo install -d -m 0700 /var/lib/fullnet/release-plans
sudo bash -c 'set -C; umask 077; /usr/local/lib/fullnet/Release-Application.sh "$1" all --plan > "$2"' \
  fullnet-plan "$CANDIDATE_CHART" /var/lib/fullnet/release-plans/expected.json
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" all --plan \
  --expected-plan /var/lib/fullnet/release-plans/expected.json
```

确认普通升级的既有门禁后，将第二条调用的 --plan 改为 --ordinary-upgrade 才执行升级。成功回执 expectedPlanMatched=true 表示匹配该次预期输入；未提供时为 null。相同 Chart 重新打包的归档摘要不同仍可匹配，内容、配置或版本漂移必须重新审查并产生新 plan。匹配不表示签名、授权、实际镜像认证或允许绕过报表切版门禁；单角色拒绝此参数，已执行回执和缺少内容身份的旧回执也拒绝。

## 验证

需要从固定 main 取得正式框架源码候选时，手动运行 source-candidate 工作流。它复用现有 build-source-bundle.mjs，前后核对干净提交，独立验证清单覆盖、无符号链接及全部受管文件 SHA-256，上传 fullnet-source-<完整提交> 产物，保留三天；内含源码归档和 candidate.json，后者绑定归档/清单摘要、源码提交和文件数。输出仅为 framework-source，不是已编译应用、独立应用安装包或运行镜像，也不表示完成迁移、现场预演或发布。运行时构建/部署/容量三个状态明确为 false。

[首个固定候选作业](https://github.com/yan041108/Full.NET/actions/runs/44903514174) 绑定 a5f1d34356dad20e3c114e2550aa5bda98689328，实际核对 6,581 个受管文件；从作业 Artifacts 下载后，按 candidate.json 核对源码归档 SHA-256，再解压到独立目录检查 framework-manifest.json。超过保留期重新运行得到新的显式源码提交，不能把之后 main 的提交号写成旧归档的来源。工作流仅用 GitHub 干净检出，不采纳本地未提交文件，正式分发白名单以构建器为准。

需要已编译的 Linux x64 JIT 候选时，手动运行 linux-jit-candidate 工作流。它在干净 main 上顺序发布 Migrator、Worker、Api，采用框架依赖模式（需要目标 .NET 11 运行时），上传 fullnet-linux-jit-<完整提交>，保留三天。产物包含三个角色的 tar.gz 和 candidate.json；先核对 sourceCommit、runtimeIdentifier、各 archiveSha256，再按 files 清单核对解包后的文件摘要。归档根目录直接包含 Host DLL、deps.json 与 runtimeconfig.json，可作为前述 Pack-OciImage.py 的应用输入。

[首个三角色 JIT 作业](https://github.com/yan041108/Full.NET/actions/runs/44903920154) 绑定 06caddffeb4f227f54acc38543a7d8f436c105a8，实际使用 SDK 10.0.404，分别验证 Migrator 291、Worker 296、Api 298 个文件及归档读回摘要。Development 配置已排除，链接、私钥及环境文件被拒绝。回执仅 jitPublishVerified=true；进程启动、Native AOT、OCI 镜像、数据库迁移、部署和容量仍未验证，下载包不能替代后续发布门禁。产物过期后重新运行，并使用新回执记录的源码提交。

需要 OCI 镜像候选时，手动运行 linux-oci-candidate，以 jit_run_id 指定同仓成功的 main/linux-jit-candidate 手动作业。入口核对正式来源、JIT 回执及所有输入摘要，复用 Pack-OciImage.py；首次从 MCR 获取运行时，后两角色离线复用该镜像的运行时层，三者必须完全一致。输出 fullnet-linux-oci-<应用完整提交>，保留三天，包含三个 .oci.tar、各自 .manifest.json 及 candidate.json；镜像引用为 docker.io/library/fullnet-<角色>:<应用完整提交>。下载后先按 roles.<角色>.archiveSha256 核对归档，按 manifestDigest 核对 OCI manifest，再使用既有导入和发布门禁；同名 sidecar 仅为 manifest，不代表已经导入或部署。

[首个三角色 OCI 作业](https://github.com/yan041108/Full.NET/actions/runs/44904939460) 输入 jit_run_id=44903920154，应用 sourceCommit=06caddffeb4f227f54acc38543a7d8f436c105a8，打包 packagingCommit=a879e7ed16b45291d922c4cc76d55fdd04dd2aad；两者分别表示程序集与打包入口来源。回执记录 MCR runtimeBaseManifestDigest、共享运行时层及各镜像摘要，实际核对全部 OCI blob、角色入口、UID、应用 DiffID 与文件字节。仅 imageBuildVerified=true，导入、启动、迁移、部署、AOT 和容量仍为 false。重新打包会重新取得上游基础镜像，必须使用新回执摘要，不能仅凭应用标签认定运行时未变化；不向注册表或发布节点上传。

需要对现有候选做真实导入验证时，手动运行 linux-oci-import，以 oci_run_id 指定成功的 main/linux-oci-candidate 作业。它核对归档、manifest 和各 blob，使用 Skopeo 导入隔离执行机的本机 Docker，实际比较入口、参数、用户、目录、环境和全部 RootFS DiffID；不重新构建镜像。随后只在禁网、只读且资源受限的容器中运行 dotnet --list-runtimes，使用与回执聚合相同的规则检查 NETCore/ASP.NET Core 11，并拒绝混入其他版本的读数。本轮专属镜像与容器会在独立清理步骤回收并检查零残留，不连接目标集群或启动业务 Host。

需要用同一个候选验证 PostgreSQL 和 Oracle 的 Production 配置时，设置 `verify_hosts=true`、`host_environment=Production`、`host_provider=PostgreSqlAndOracle`。工作流只导入一次三角色镜像，依次在隔离的空数据库中核对数据库 TLS、迁移首跑与重跑、API/Worker 就绪及正常退出。两库通过且候选回执、OCI 归档、manifest、镜像 ID 和 RootFS DiffID 一致后，`fullnet-oci-import-<run_id>` 上传 `PostgreSql.verification.json`、`Oracle.verification.json` 和 `candidate-evidence.json`。汇总的 `hostScopes` 必须包含 `Production/PostgreSql` 和 `Production/Oracle`。

需要验证两库存量升级时，在同一工作流设置 `verify_relational_upgrade=true`，以 `oci_run_id` 指定正式候选。工作流只编译固定提交 `207b8f68` 的历史三角色发布件。新版直接使用原候选的镜像 ID，旧版在同一运行时上启动。回归在 Testing 配置下创建独占数据库和分角色账号，在 `384_DocumentShareCreation.sql` 的 DDL 窗口终止 Migrator，核对续跑只新增一条迁移记账、再次重跑执行零个脚本。升级前、升级后和回退期间，旧记录持续可读，三个阶段的站内信均由 Worker 处理。回归同时检查对象授权、拒绝越权操作以及应用回退后迁移记账保持一致。

两库均通过后，导入产物包含 `PostgreSql.upgrade.json`、`Oracle.upgrade.json` 和 `relational-upgrade-evidence.json`。汇总绑定原候选的归档与 manifest 摘要、历史发布件摘要和两库回执 SHA-256。最小权限的验收范围为回执列出的运行模块和站内信与 Outbox 路径。

[首个实际候选导入作业](https://github.com/yan041108/Full.NET/actions/runs/44905410676) 输入 oci_run_id=44904939460，三角色均通过；Artifacts 中 fullnet-oci-import-44905410676 的 verification.json 绑定原候选回执摘要、应用/打包/验收提交、镜像 ID、层 DiffID 和实际运行时读数，保留三天。其 imageImportVerified/runtimeDiscoveryVerified=true，runtimeStartupVerified/databaseMigrationVerified/deploymentVerified/nativeAotVerified/capacityVerified=false。此回执补充原 candidate.json，不改写已上传候选的历史状态；运行时发现不能作为业务启动、迁移或现场发布验收。

需要进一步检查真实 Host 启动时，在同一工作流显式选择 verify_hosts=true。它创建不映射宿主端口的 Docker 内网与一次性 MySQL，使用随机本轮凭据，确认空库、实际备份并恢复到独立校验库后，仅向 Migrator 提供现有 UUID/Naming Contract 维护参数；API/Worker 不继承维护参数。随后运行原镜像入口，检查 live/startup/ready 的 Healthy 响应及正常停止。Host 保持 UID 1654、只读根、资源限额，归档目录使用独立临时挂载；凭据与容器数据随本轮清理，不修改镜像或部署配置。

[首个 Host 启动通过作业](https://github.com/yan041108/Full.NET/actions/runs/44906515239) 使用同一 OCI 候选，在 Testing/MySQL 下实际完成迁移（journal 397 条）、API/Worker 共六个健康端点及两个正常停止检查。verification.json 的 hostVerification 记录环境、Provider、数据库实际镜像摘要、空库备份 SHA-256/恢复校验和具体结果；顶层 runtimeStartupVerified/databaseMigrationVerified=true 仅适用于该测试组合，Production 配置、SQL Server、完整业务、Native AOT、部署和容量均未获认证。默认 verify_hosts=false 仍只执行导入与运行时发现，不能引用其他作业的启动结果。

生产模式的隔离启动检查使用 verify_hosts=true、host_environment=Production，默认环境仍为 Testing。夹具创建本轮 CA/MySQL 服务证书并校验 DNS SAN，数据库强制 TLS、Host 使用 VerifyFull；另外启动带密码的真实 Redis，加载本轮真实 RSA 签名密钥和 Data Protection PFX，挂载共享 Key Ring。云 Provider 占位凭据通过私有 env-file 注入，内网不允许外部调用。只读根、UID 1654 和资源限额保持，只有共享挂载增加本轮目录组访问；证书、私钥和随机凭据不上传。

[首个生产模式启动通过作业](https://github.com/yan041108/Full.NET/actions/runs/44907594656) 复用相同应用/镜像候选，实际完成 Production/MySQL 迁移、六个健康端点和两个正常停止检查；MySQL 观察到 36 次 TLS 接入。verification.json 的 hostVerification.productionConfigurationVerified=true 只表示该隔离配置启动通过，productionEvidence 记录 CA/PFX 摘要、Redis 实际镜像、VerifyFull/强制 TLS 和禁用临时签名等证据；不证明 Key Ring 跨实例解密、实际云 Provider、SQL Server、现场部署、完整业务、生产备份恢复或容量。回执保留三天，使用时核对应用、打包和验收三类提交，不能直接替代发布环境准入。

SQL Server 的当前候选启动检查选择 verify_hosts=true、host_provider=SqlServer、host_environment=Testing；默认 Provider 仍为 MySql，SqlServer/Production 组合会明确拒绝。夹具复用仓库既有 SQL Server 2022 CU14 测试镜像，在独占内网使用随机密码和临时数据库存储，不映射端口。数据库容器从同一引擎探测可用 CPU，限制为其中最多两个，避免仅限制 CPU 配额时可见核心过多；探测容器也按本轮资源归属清理，实际 CPU 集合记录在 `databaseCpuSet`。实际 BACKUP CHECKSUM、VERIFYONLY 及恢复至独立空库后核对，再运行正式 Migrator 与两业务 Host；仅 Migrator 获得本轮 Contract 维护参数。Testing 连接启用加密并信任隔离自签名证书，不能据此宣称验证了服务器 TLS 身份。

PostgreSQL 和 Oracle 分别选择 `host_provider=PostgreSql` 或 `Oracle`，使用 `verify_hosts=true`，支持 `host_environment=Testing` 和 `Production`。夹具核对独占数据库或 PDB 用户初始为空，运行 Baseline，再以同一 Migrator 重跑并确认零新脚本及 journal 内容一致。随后按 Worker、API 顺序检查三个健康端点与正常停止。回执记录真实数据库镜像摘要、空库核验与迁移 journal 摘要。

Production 还启用临时 CA、带密码 Redis、RSA 签名密钥及 PFX 保护的共享 Key Ring。PostgreSQL 使用 VerifyFull 和 DNS SAN，Oracle 使用 TCPS、固定服务端证书 DN 和只读信任钱包。夹具先核对数据库会话实际使用加密传输，再确认候选 Migrator 遇到错误证书身份或明文连接时失败且没有写入数据库。使用 `--require-host Production/PostgreSql --require-host Production/Oracle` 校验同一候选的两份生产配置回执。

Oracle 隔离执行机可在专用暂存目录预置 `oraclepki.jar`。夹具对预置和在线获取的工具包都核对固定 SHA-256，并在无网络容器内生成测试钱包。[两库 Production 配置实测记录](../verification/2026-12-28-postgresql-oracle-oci-startup.md#2026-12-31-production-配置验证)

[首个 SQL Server 候选作业](https://github.com/yan041108/Full.NET/actions/runs/44971433580) 对同一应用/OCI 候选完成空库恢复、397 条 journal、六个健康端点及两个正常停止检查，资源清理通过。Artifacts 的 verification.json 明确 environment=Testing、provider=SqlServer、productionConfigurationVerified=false、tlsServerIdentityVerified=false，记录数据库实际镜像摘要、备份摘要和三类源码身份。此结果补充 MySQL 的既有证据，不表示 SQL Server 生产配置、完整业务、现场恢复/部署、Native AOT 或容量已获认证；不触发其他 Provider 或全量矩阵。

共享 Key Ring 的独立进程检查选择 verify_keyring=true，可以同时保持 verify_hosts=false，避免重复启动数据库。入口从已导入 API/Worker 镜像各提取实际 Full.NET.Hosting.dll 并核对摘要一致，只编译最小 JIT 探针；运行时仅把探针自己的三个文件挂载到 /app，Hosting 程序集仍来自原镜像。探针使用原 AddFullNetDataProtection 注册和 Production 配置，独立非 root、只读、禁网容器双向加解密并重新加载落盘密钥；消费进程禁用自动生成密钥。分别检查错误 purpose、篡改内容、仅替换证书、仅替换 Key Ring 目录时的精确密码学拒绝，并检查实际密钥 XML 有 encryptedSecret、无明文 masterKey。不上传证书私钥、令牌或随机明文。

[Key Ring 专项通过作业](https://github.com/yan041108/Full.NET/actions/runs/44991798834) 对同一候选通过上述检查，实际一个落盘密钥受加密保护。verification.json 的 keyRingVerification 记录候选 Hosting SHA-256、双向/重载/四类拒绝和 encryptedKeyCount；scope=independent-processes-in-candidate-images、businessHostConsumerVerified=false、nativeAotVerified=false。它证明该候选注册与介质的独立进程边界，不代表业务 API/Worker 已执行某个消费链路、证书轮换或现场跨节点恢复。未选择 verify_hosts 的本轮 runtimeStartupVerified/databaseMigrationVerified 仍为 false，其他作业的 Host 结论单独保留。

证书轮换的独立进程检查使用 verify_keyring=true、keyring_mode=rotation，默认仍为 basic。专项在本轮介质中用新活动证书和旧历史证书读取旧密文，显式创建新密钥，并核对新密文公开头部的 KeyId 确实切换。仅新证书必须可读取新代、拒绝旧代；仅旧证书必须拒绝新代；以旧证书为活动证书并保留新证书历史解密材料时，两代均应可读。两个 key XML 均检查落盘加密，原密钥不删除或撤销。

[轮换专项通过作业](https://github.com/yan041108/Full.NET/actions/runs/44993805923) 的 verification.json 在 keyRingVerification.rotation 中记录新旧 KeyId/PFX 摘要、新密钥实际使用、历史读取、移除历史配置后的拒绝、保留材料的配置回退及 encryptedKeyCount=2。作用范围仍是候选镜像内的独立进程，businessHostConsumerVerified/productionRotationVerified=false；不表示现场轮换、证书退役或业务消费者恢复已认证。本轮不启动数据库/业务 Host，也不把 basic 未执行的拒绝项写成新鲜通过；现有发布环境应按自己的轮换顺序和历史密文生命周期评估，不能直接删除旧证书。

介质恢复的独立进程检查使用 verify_keyring=true、keyring_mode=recovery。夹具只为本轮无撤销记录的 Key Ring 创建加密 key XML ZIP、PFX 和精确摘要清单，不是生产通用备份器，遇到未知条目拒绝。PFX 密码不在备份中，恢复时从夹具独立 Secret 配置供给；实际恢复到新目录后，探针仅挂载恢复目录/证书及最小 Data Protection 配置，读取原密文并反向加解密。损坏归档和缺 PFX 要求在创建恢复目录前失败。

[恢复专项通过作业](https://github.com/yan041108/Full.NET/actions/runs/44994510715) 实际恢复一个加密密钥，确认原备份摘要不变。随后只在原介质创建新密钥，核对新载荷 KeyId，恢复快照拒绝该载荷且仍可读取旧载荷，证明没有回退读取原目录或沿用旧进程缓存。verification.json 的 keyRingVerification.recovery 记录 ZIP/清单/PFX 摘要和这些检查，businessHostConsumerVerified/productionRecoveryVerified=false；不证明业务消费者、撤销/多代证书介质、数据库/文件/会话联合恢复或真实跨节点恢复。本轮备份、PFX、恢复目录和秘密配置随暂存回收，下载产物仅为非秘密验收回执。

实际模块保护器检查选择 verify_keyring=true、keyring_mode=consumers。该 JIT 专项在角色镜像内按固定类型/方法清单调用原 Identity、Notifications、Payments 程序集，不复制实现或扩展 internal 类型可见性，依赖从原 Host deps 解析。覆盖通知端点、LDAP、OAuth、TOTP、支付 API 密钥和商户私钥六类用途的双向跨进程保护/解保护，以及不同用途、支付两种用途相互使用和通用探针密文的拒绝。仅调用保护器组件，不连接 LDAP、OIDC、通知或支付渠道。

[实际保护器专项通过作业](https://github.com/yan041108/Full.NET/actions/runs/44995063566) 完成六类用途、八个精确密码学拒绝，并用候选 NotificationRecipientEndpointProtector 完成独立介质恢复、损坏/缺证书写前拒绝、原值读取及备份后新密钥快照拒绝。verification.json 的 keyRingVerification.consumers 记录实际模块 DLL 摘要和各项结果，moduleProtectorComponentsVerified=true；businessHostPipelineVerified/externalDeliveryVerified/paymentChannelVerified/nativeAotVerified=false。它证明真实模块组件与介质边界，不能替代 API 授权、数据库记录、Worker 队列、验证码消费、真实收件或商户认证。

下载可信来源的 verification.json 后，可只读核对多份回执是否属于同一候选：

```bash
python3 eng/deploy/ubuntu/Verify-CandidateEvidence.py \
  --source-commit 06caddffeb4f227f54acc38543a7d8f436c105a8 --oci-run-id 44904939460 \
  --receipt /secure/receipts/mysql-production.json \
  --receipt /secure/receipts/sqlserver-testing.json \
  --receipt /secure/receipts/module-protectors.json \
  --require-host Production/MySql --require-host Testing/SqlServer --require-modules
```

当前支持上述 Host 范围和 consumers 模块回执；不要求重跑完整 Provider 矩阵。校验应用/打包提交、OCI 作业、原候选回执摘要、各角色镜像/归档/manifest/层身份，以及声明的健康/停止/用途隔离/通知恢复结果。验收代码提交可以不同，候选绑定必须相同；遗漏所需范围、混用候选、数值冒用布尔值或越界部署声明均拒绝。输入普通 JSON 文件每份最多 256 KiB、最多 16 份，拒绝重复键和非有限数，不修改输入或连接环境；成功 stdout 为 status=consistent，失败 exit=1、stderr 为稳定机器码，不回显输入内容。

三份上述实际 Actions 回执曾按当时的校验规则核对一致；当前 .NET 11 校验不接受这些 .NET 10 候选的运行时读数。只修改一份 API manifest 摘要会得到 receipt_image_binding_mismatch。consistent 仅说明所选回执内部一致，receiptAuthenticityVerified/deploymentAuthorized/deploymentVerified/businessHostPipelineVerified/externalChannelsVerified/capacityVerified 仍为 false；来源真伪由操作者另行核对，不能把此工具当作签名、授权或现场通过。下载回执不代替正式发布门禁，额外未知范围须另行审查。

完整性检查还要求三角色实际 NETCore/ASP.NET Core 11 运行时读数及数据库镜像来源。SQL Server 和 MySQL 核对初始备份摘要，PostgreSQL 和 Oracle 核对空库检查及迁移重跑的 journal 摘要。Production 回执要求 CA、PFX 和 Redis 证据。PostgreSQL 与 Oracle 还须记录首轮脚本数、重跑零脚本、对应的 TLS 身份模式、错误身份拒绝和明文拒绝。模块回执必须包含候选 Hosting 摘要、两角色三模块清单和通知恢复摘要/密钥数量；同一镜像的两份模块回执清单发生冲突会拒绝。不能删除关键元数据后只保留 verified=true；源文件中的 NaN/Infinity 或 1e309 这类转换溢出数值也拒绝。输出 moduleEvidence 仅保留已核对的 Hosting/模块摘要，不提升回执来源可信度或发布权限。

固定镜像内容可在 common.json 的 image.digests 中分别设置 api、worker、migrator 的 sha256 manifest 摘要。设置后该角色渲染为 registry/repository-role@sha256:…，image.tag 保留逻辑版本但不再决定运行镜像；空值沿用显式 tag。各值必须是 sha256: 加 64 位小写十六进制，不能填写归档 SHA 或 Docker imageId/config 摘要。单角色可独立固定，all 批量要求三个角色全部固定或全部使用 tag，部分固定在任何 Helm/数据库/服务动作前拒绝。

只有导入/传输保留原 manifest 字节时，才可直接采用 OCI candidate.json 的 roles.<角色>.manifestDigest；转换 Docker schema/mediaType 后须重新核对最终仓库/运行时的 manifest 摘要。目标摘要及仓库归属确认后合并配置，角色 values 覆盖按嵌套对象合并。plan/执行回执新增 candidateImageDigests，批量固定时为三角色映射，未固定或单角色为 null；--expected-plan 同时核对该映射和原 values 摘要，防止预演与执行使用不同摘要。

定向命令 node --test tests/deployment/helm-image-digests.test.mjs 检查三个角色、tag 改变不影响固定引用、空值、非法格式及命名空间/拉取策略；使用 FULLNET_HELM_BINARY 指定工具。实际 Helm 3.16.4 与 [4.3.1 专项](https://github.com/yan041108/Full.NET/actions/runs/44997140758) 均通过。本证据仅为真实渲染和发布入口受控流程，不证明注册表来源、Kubernetes 离线摘要命中或现场已升级；部署前仍核对实际镜像与既有发布门禁。

把 Verify-CandidateEvidence.py 输出接入批量入口时，在 root shell 中以 umask 077 和禁止覆盖方式保存到独占普通文件，再传 --candidate-evidence；文件须 root 所有、单链接、不可被组/其他用户写入，最多 64 KiB。值应来自所选可信回执的校验输出，仍保留来源认证、部署授权及现场状态为 false。该参数只核对应用和镜像身份；所选环境/Provider、渠道与发布条件仍按原清单核对。

```bash
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" all --plan \
  --candidate-evidence /var/lib/fullnet/release-plans/candidate-evidence.json
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" all --plan \
  --expected-plan /var/lib/fullnet/release-plans/expected.json \
  --candidate-evidence /var/lib/fullnet/release-plans/candidate-evidence.json
```

两个选项可交换顺序，重复选项及单角色拒绝。提供候选证据时三角色必须全部按 digest 固定，image.tag 必须等于回执的应用 sourceCommit，各角色摘要须等于回执的 manifestDigest；tag-only 配置不能借此获得匹配。入口先冻结本轮需要的内容，纳入调用内摘要保护，全部渲染后、备份/DDL/upgrade 前匹配；不匹配不执行升级副作用。成功回执 candidateEvidenceMatched=true、candidateEvidenceSha256 为原输入字节 SHA-256，未提供时两项为 null；原文件后续变化不替代已冻结输入。该匹配不验证回执签名、最终仓库身份、实际集群或授权，也不绕过旧报表切版门禁。

### PostgreSQL 与 Oracle 正式发布门禁

从所选的正式 OCI 候选和成功的导入作业中取出以下原始文件，放入同一个受发布者控制的目录。Production 启动与存量升级可以由同一次导入提供。保留文件的原始字节，回执摘要按文件计算。

| 来源 | 文件 |
| --- | --- |
| 正式 OCI 候选 | `candidate.json` |
| PostgreSQL 和 Oracle Production 启动作业 | `PostgreSql.verification.json`、`Oracle.verification.json` |
| PostgreSQL 和 Oracle 存量升级作业 | `PostgreSql.upgrade.json`、`Oracle.upgrade.json`、`relational-upgrade-evidence.json` |
| 上一版正式 OCI 候选（存量升级回执为 `schemaVersion: 2` 时必需） | `previous-candidate.json`，即上一候选的原始 `candidate.json` |

验证上一版到本次候选时，在 `linux-oci-import` 工作流选择 `verify_relational_upgrade=true` 并填写 `previous_oci_run_id`，使用已批准上一版的正式 OCI 打包作业编号。回归分别使用上版 Migrator、API、Worker 创建存量数据，再用本次正式镜像升级。两版已发布的迁移脚本必须保持原内容。存在新增脚本时，在首条新增脚本写入迁移台账前中断，验证恢复只补齐计划中的新增脚本；没有新增脚本时，升级和重跑均执行零条，回执的 `interrupted` 为 `null`。两种情况均验证原业务数据、新版读写和 Worker 消费、原版应用回退及最小权限。未填写上一版作业编号时，导入沿用固定历史版本的中断回归。

Ubuntu 入口使用 `--relational-evidence DIR`，目录及文件须由 root 控制，文件须为普通单链接文件且不可由组或其他用户写入。将 `Verify-RelationalRelease.py`、`Verify-CandidateEvidence.py` 和 `Release-Application.sh` 安装到同一目录。PowerShell 入口使用 `-RelationalEvidenceDirectory DIR`，运行机需要 Python 3。两种入口均在备份与 Helm 更新之前，根据实际渲染的 ConfigMap 引用识别数据库，核对两库的启动、续跑、回退和权限回执，以及本次角色的固定镜像摘要。缺项、检查失败或镜像漂移都会中止发布。

```bash
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" all --plan \
  --relational-evidence /var/lib/fullnet/release-plans/relational-evidence
```

计划回执的 `releaseEvidence.evidence` 记录通过门禁的应用提交、OCI 作业及各输入文件的摘要。批准应用时沿用该证据目录和相同的镜像值，可再传入 `--expected-plan` 校验计划输入。

#### 正式候选验收与发布交接

用正式 OCI 作业编号启动 `linux-oci-import`，同时选择 `Production`、`PostgreSqlAndOracle`、启动校验和存量升级校验，填写已批准上一版的 OCI 作业编号。导入通过后，`relational-release-gate` 从这次导入自动取两库回执并验收。手动补跑可只填写 `oci_run_id`。若同一候选有多次符合条件的导入，请同时指定两个导入作业编号。

门禁输出 `fullnet-relational-release-<OCI 作业编号>.zip`、`handoff.json` 和发布门禁回执。ZIP 保留本次 OCI、上一版 OCI、两库 Production 启动、两库升级及门禁结果的原始字节。GitHub Actions 归档请求保留 90 天，实际期限受仓库策略约束。发布方可在手动运行门禁时提供 `archive_release_tag`，把通过校验的 ZIP 附到现有 GitHub 发布草稿。草稿已有标签时核对标签实际指向的提交，标签尚未创建时核对草稿配置的完整提交 SHA。重复运行只接受同名且字节一致的资产。

独立核验时，从已批准的门禁作业读取 OCI 作业编号、应用提交和归档 SHA-256。校验成功后可将 ZIP 解压到发布证据目录，再交给 `--relational-evidence`。

```bash
python3 eng/deploy/ubuntu/Relational-ReleaseHandoff.py verify \
  --archive "$HANDOFF_ZIP" --oci-run-id "$OCI_RUN_ID" \
  --source-commit "$APPLICATION_COMMIT" --sha256 "$APPROVED_ARCHIVE_SHA256"
```

Ubuntu 实际执行这两种数据库的迁移发布时，还应指定 `--relational-backup DIR`。入口核对原生归档和实际迁移目标的数据库身份，验证通过后将备份证据写入 `relationalBackup`。[生成备份、安装探针与校验方法](relational-release-backup.md)

- `tests/deployment/foundation-preset-release.test.mjs`
- 发布清单：`docs/verification/f16-release-checklist.md`
