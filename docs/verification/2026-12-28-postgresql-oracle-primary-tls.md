# PostgreSQL 与 Oracle 主库 TLS 本地验收

2026-12-28 在 `main` 基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 验证，任务快照为 `pg-oracle-primary-tls-20261228`。Windows .NET 进程复用已有 Release JIT 构建，直接调用主库的 `RelationalProvider.Create`。复用的 `Full.NET.Data.Providers.dll` 的 SHA-256 为 `832724cba464e16fa6d3d72be880c557aa1d514006d14d672d0894259a5382ac`。

数据库使用本机 Docker Desktop 29.10.2 的 Linux 引擎，分别启动独立实例，只向环回映射测试端口。两库各用临时 CA 签发服务端证书。PostgreSQL 通过 `Root Certificate` 读取 CA，Oracle 通过连接串 `Wallet_Location` 读取仅含信任证书的客户端钱包。系统信任库未修改。

| 提供程序 | 正向验证 | 拒绝验证 |
| --- | --- | --- |
| PostgreSQL 17.12 / Npgsql 11.0.0 | `VerifyFull` 连接成功，`pg_stat_ssl.ssl` 为 `true` | 同一端口用证书未覆盖的地址连接时失败。`SSL Mode=Disable` 被测试实例的 `hostnossl` 规则拒绝 |
| Oracle Free 23.26.4 / ODP.NET Core 23.26.401 | `SSL_SERVER_DN_MATCH=YES` 和正确的 `SSL_SERVER_CERT_DN` 连接 `FREEPDB1` 成功，`SYS_CONTEXT('USERENV', 'NETWORK_PROTOCOL')` 返回 `tcps` | 同一 TCPS 端点使用错误的 `SSL_SERVER_CERT_DN` 时连接失败 |

实际镜像为 `postgres@sha256:84962f84a57fd2e6333de040999ad81cb6497e10bbf428579955fec06c5db325` 和 `gvenzl/oracle-free@sha256:cebd977833411a42170777d8e9ccf616a028a2bb137ae96498354ab6c7510268`。Oracle 精简镜像缺少钱包工具所需的 Java 和 Oracle PKI 类。最终在临时数据库容器内使用 UBI 8 OpenJDK 21 和经发布方摘要校验的 Oracle PKI 23.26.4.0.0 包建立测试钱包，应用镜像未参与改动。[Oracle 钱包工具](https://docs.oracle.com/en/database/oracle/oracle-database/26/dbseg/orapki-utility-commands-summary.html) · [Oracle PKI 软件包](https://central.sonatype.com/artifact/com.oracle.database.security/oraclepki/23.26.4.0.0)

最终合并探针退出码为 0，两库通过。系统临时目录 `fullnet-primary-tls-20261228-both` 保存探针、`result.json` 和 `probe.log`。专用容器、数据卷和临时证书私钥已清理。

## Linux 宿主的只读挂载与启动

任务快照 `pg-oracle-linux-host-tls-20261228` 沿用上述 `main` 基线和两库镜像。复用此前构建的三个 Release JIT 宿主程序集，封装到以 `mcr.microsoft.com/dotnet/aspnet:11.0.0` 为基础的 Linux 镜像。两个独立内网各运行一套数据库和 Migrator、Worker、API。三角色均以 UID 1654 运行，使用只读根文件系统，将本轮 CA 或 Oracle 信任钱包只读挂载到 `/var/fullnet/db-trust`。健康检查由同一内网的短时客户端发起。数据库和业务容器均未向宿主机发布端口。

| 提供程序 | Migrator | Worker 与 API | 传输核验 |
| --- | --- | --- | --- |
| PostgreSQL | 错误证书名称时退出 1，正确名称时完成 7 条迁移记录，重跑零新脚本且 journal 内容一致 | 六个健康检查均为 HTTP 200 `Healthy`，两角色退出码均为 0 | `pg_stat_ssl` 核实 API 与 Worker 会话均使用 TLS。同一端点的错误 DNS 别名由 `psql` 确认是证书名称不符 |
| Oracle | 错误证书 DN 时退出 1，正确 DN 时完成 8 条迁移记录，重跑零新脚本且 journal 内容一致 | 六个健康检查均为 HTTP 200 `Healthy`，两角色退出码均为 0 | 两角色连接 PDB 的 TCPS 2484 监听。明文 TCP 1521 仅绑定数据库容器的环回地址 |

错误身份与正确身份使用相同角色镜像和信任材料。Migrator 的日志记录 `migrator.migration.failed` 和驱动异常类型。最初从 Docker 宿主探测健康端口时发现隔离内网未提供端口映射，最终从同一内网读取状态码和响应正文。

最终探针退出码为 0。`fullnet-linux-host-tls-20261228-internal` 保留探针、`result.json`、宿主日志及 `images.json` 中的镜像和程序集摘要，测试容器、网络、应用镜像标签、证书私钥和临时运行文件已清理。

## Kubernetes Secret 挂载与信任轮换

任务快照 `pg-oracle-kind-tls-20261228` 沿用同一 `main` 基线、数据库镜像和三个 Linux Release JIT 宿主程序集。使用独立 kubeconfig 和 kind v0.30.0 单节点 Kubernetes v1.34.0，在冻结的 Full.NET Chart 上用 Helm v3.16.4 按角色发布。每库使用独立命名空间和数据库，Chart 使用 Development 配置，API 和 Worker 各两个副本。节点镜像固定到该 kind 版本记录的 SHA-256。[kind v0.30.0 发布记录](https://github.com/kubernetes-sigs/kind/releases/tag/v0.30.0)

两库先用名为 `db-trust-v1` 的 Secret 验证首轮迁移、API 和 Worker 就绪。换用新 CA 签发的服务端证书后，再用 `db-trust-v1` 启动新的 Migrator Job，均以迁移失败退出。随后三个角色改用 `db-trust-v2` 重跑或滚动发布。Migrator 的实际 Pod 均核对了只读挂载和 Secret 名，所有业务 Pod 另核对了挂载文件的 SHA-256 以及轮换前后的 UID。

| 提供程序 | 首轮迁移 | 旧信任材料 | 新信任材料 |
| --- | ---: | --- | --- |
| PostgreSQL | 7 条脚本 | Migrator 退出码 1 | 重跑零脚本，journal 内容一致，四个新业务 Pod 就绪 |
| Oracle | 8 条脚本 | Migrator 退出码 1 | 重跑零脚本，journal 内容一致，四个新业务 Pod 就绪 |

两库合并探针退出码为 0。PostgreSQL 的新业务 Pod 均未重启。Oracle 的一个新 API Pod 在轮换中重启一次，观测结束时两个 API 和两个 Worker 均就绪，挂载摘要已切换至新钱包。随后在新建的隔离集群仅复跑 Oracle，旧钱包仍被拒绝，新钱包下仍零脚本重跑，四个新业务 Pod 均就绪且重启数为零。首次重启原因未确定。

系统临时目录 `fullnet-kind-tls-20261228` 保存两库回执 `rotation-results.json`、Oracle 复跑回执 `oracle-repeat-result.json`、Chart 文件摘要、镜像摘要、迁移日志和复跑事件。两次验收的隔离集群及凭据均已清理。

本轮使用本地单节点集群和隔离环境的分阶段换证。生产证书、在途请求连续性、容灾和容量仍需分别验收。[主库 TLS 部署配置](../operations/application-upgrade.md#postgresql-与-oracle-主库-tls)

## Linux x64 Native AOT 主库 TLS

任务快照 `pg-oracle-native-tls-20261228` 沿用 `main` 基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。在 Linux SDK 11.0.100 容器中发布 Release、自包含的 `linux-x64` Host.Api，显式设置 `FullNetOracleNative=true` 和 `RuntimeFrameworkVersion=11.0.0`。真实 ELF 为 202,081,904 字节，SHA-256 为 `e9f6098033dfb4452cc4b9619e8eea1f78e30f89a4cf12c437b7ab505c460ff7`。14 条发布告警通过选装门禁，其中 7 条属于 ODP.NET，默认门禁仍拒绝该批 Oracle 告警。链接期间工作区有五个 Notifications 源文件并发改动，证据绑定上述 ELF 与实际运行范围。[选装发布边界](../architecture/adr/ADR-0016-oracle-native-aot-opt-in-boundary.md)

在两个独立 Docker 内网上分别启动隔离真库。各库用重新构建的 JIT Migrator 准备 schema 和 Development 种子，PostgreSQL 执行 8 条脚本，Oracle 执行 9 条。API 使用只有运行依赖的 Linux 镜像，核对容器 PID 1 直接运行该 ELF。旧 Migrator 的首次试跑缺少原生 API 要求的迁移，换用新 Migrator 后重新完成验收。测试中的登录配置和 Host 请求头仅用于隔离 HTTP 验证。

| 提供程序 | 已通过的信任配置 | 错误身份对照 |
| --- | --- | --- |
| PostgreSQL | `SSL Mode=VerifyFull` 和显式 CA。`pg_stat_ssl.ssl` 确认原生 API 会话走 TLS | 同一数据库端口的错误 DNS 别名由 `psql` 确认证书名称不符。原生 API 的 `startup` 和 `ready` 返回 HTTP 503 |
| Oracle | `PROTOCOL=TCPS`、`SSL_SERVER_DN_MATCH=YES`、明确的服务端 DN，并用 `Wallet_Location=system` 读取进程信任的 CA。业务网络只开放 TCPS 2484 | 保持同一 TCPS 端点和 CA，改用错误的服务端 DN 后，原生 API 的 `startup` 和 `ready` 返回 HTTP 503 |

正确配置下，两库的 `live`、`startup`、`ready` 全部返回 HTTP 200。每库完成两次登录和两次认证后的 `/api/v1/me` 读取，验证同一用户建立了两个不同会话。错误身份用例的 `live` 均返回 HTTP 200，正反四个宿主进程均正常退出。

Oracle 的显式 CA 信任钱包 `cwallet.sso` 在该原生产物上未通过就绪验证。改为单向 TCPS 系统信任后通过，测试进程通过 `SSL_CERT_FILE` 和 `SSL_CERT_DIR` 使用隔离 CA。Oracle 客户端证书自动发现、双向 TLS 与生产证书轮换期间的请求连续性仍待验证。[ODP.NET 单向 TLS 文档](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/featConnecting.html)

最终运行探针退出码为 0，Native AOT 发布治理检查 16 项通过。系统临时目录 `fullnet-native-primary-tls-20261228` 保存 `publish-evidence.json`、`runtime-result.json`、告警与宿主日志。测试容器、临时镜像标签、网络、证书私钥和可重新生成的发布产物已清理。

## 2026-12-29 证书轮换期间的请求连续性

任务快照 `pg-oracle-tls-continuity-20261229` 使用 `main` 基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`、冻结的 Helm Chart、kind Kubernetes 1.34.0 的单节点集群和既有 Linux Release JIT 宿主。每库使用独立命名空间和真实数据库，运行两个 API 和两个 Worker 副本。探针经 Kubernetes Service 每约一秒发起一次认证 `GET /api/v1/me`，请求间重新建立 HTTP 连接，始终使用同一个会话，逐次记录状态与时长。

先将 Worker 和 API 的信任材料从旧 CA 扩展至新旧 CA 并存，依次滚动发布并核对实际挂载摘要。随后切换服务端证书。PostgreSQL 保留 `VerifyFull`，客户端用 `SSL_CERT_FILE` 读取挂载的 CA 文件，服务端通过 `pg_reload_conf()` 加载新证书。Oracle 使用包含两张 CA 的客户端钱包，在 TCPS 监听器执行 `reload -with_ha`，另用只信任新 CA 的 TLS 客户端确认新证书已生效。换证后，旧信任材料的 Migrator 退出码为 1，新 CA 的 Migrator 零脚本重跑，journal 保持一致。最后滚动到仅信任新 CA 的 Secret，再核对每个业务 Pod 的 UID、挂载摘要和就绪状态。[PostgreSQL 17 TLS 配置](https://www.postgresql.org/docs/17/ssl-tcp.html) · [Oracle 监听器控制工具](https://docs.oracle.com/en/database/oracle/oracle-database/26/netrf/listener-control-utility.html)

| 提供程序 | 首轮请求 | 复跑请求 | 合计失败 | 两轮中相邻成功响应的最大间隔 |
| --- | ---: | ---: | ---: | ---: |
| PostgreSQL | 100 | 101 | 0 | 1,131 ms |
| Oracle | 103 | 102 | 0 | 1,135 ms |

两轮六个阶段均有请求样本，共 406 次 HTTP 200，每轮使用同一会话贯穿轮换。首轮外层脚本仍按单库结果计数，退出码为 1。修正双库计数与请求失败门禁后重建隔离集群复跑，退出码为 0。两轮的原始 HTTP 样本、挂载摘要、迁移记录和资源清理均经独立核验。系统临时目录 `fullnet-tls-continuity-20261229` 保留回执、逐请求记录、Chart 摘要及运行日志。

以上证据覆盖本地单节点集群、JIT 业务宿主和低频认证读取。

### 换证期间的租户套餐写入与对账

任务快照 `pg-oracle-tls-write-continuity-20261229` 在同一基线下重建隔离集群。每库分别使用两个 API 和两个 Worker 副本，从添加新 CA、服务端换证到移除旧 CA 持续执行宿主租户套餐的创建、版本更新和详情读回。每组用唯一套餐编码，创建应返回 HTTP 201 和版本 1，更新及读回应各返回 HTTP 200 和版本 2，三个响应应指向同一套餐。探针未对写请求自动重试。

| 提供程序 | 创建、更新、读回 | 服务端换证阶段完成组数 | 数据库核对 |
| --- | ---: | ---: | --- |
| PostgreSQL | 各 53 次 | 4 | 53 条，零漏写、零重复、零额外记录 |
| Oracle | 各 54 次 | 4 | 54 条，零漏写、零重复、零额外记录 |

两库六个阶段均有成功样本。换证后用旧信任材料启动的 Migrator 仍失败，新 CA 下零脚本重跑，迁移 journal 保持一致。数据库独立查询逐条核对套餐编码、更新后的名称、说明和版本。真实探针退出码为 0。原始汇总中的读回计数与最大间隔误用了读取探针的字段，已从 HTTP 逐条日志与数据库记录独立复算并保存为 `validated-evidence.json`。回执和原始证据位于系统临时目录 `fullnet-tls-write-continuity-20261229`。

以上证据覆盖本地 Linux JIT 的租户套餐写入路径。

### 已进入数据库的更新跨越服务端换证

任务快照 `pg-oracle-tls-inflight-request-20261229` 复用同一 `main` 基线和 Linux Release JIT 宿主。隔离 kind 集群每库运行两个 API 和两个 Worker 副本，使用新旧 CA 重叠信任。客户端先创建版本 1 的测试套餐，再向真实 API 仅提交一次更新。数据库中的独立测试事务持有这条套餐记录的行锁。

PostgreSQL 通过 `pg_blocking_pids` 和 `pg_stat_ssl` 确认正在等待的 TLS 会话与锁持有者。Oracle 通过 `V$SESSION` 确认同一阻塞会话和行锁等待。服务端证书换版后，再次核对等待者和阻塞者的标识，确认两端均保持不变，并在释放行锁之前再次核对。新连接同时验证新证书已生效。[PostgreSQL 会话信息函数](https://www.postgresql.org/docs/17/functions-info.html) · [Oracle V$SESSION](https://docs.oracle.com/en/database/oracle/oracle-database/26/refrn/V-SESSION.html)

| 提供程序 | 服务端换证方式 | 在途更新用时 | 并行认证读取 |
| --- | --- | ---: | ---: |
| PostgreSQL | `pg_reload_conf()` | 10.493 秒 | 113 次成功，零失败 |
| Oracle | `lsnrctl reload -with_ha` | 10.709 秒 | 117 次成功，零失败 |

两条原 HTTP 更新在释放行锁后返回 200，详情读回和数据库直查均确认套餐变为版本 2，内容一致。两库均拒绝旧 CA 的 Migrator；切至新 CA 后零脚本重跑，迁移 journal 内容一致。两库的完整运行与独立证据校验均通过，集群已清理。系统临时目录 `fullnet-tls-inflight-20261229` 保留回执、请求日志和宿主镜像摘要。

以上证据覆盖本地 Linux JIT、持有行锁的单条更新及并行的低频认证读取。

### Linux x64 Native AOT 在服务端换证期间的连续性

任务快照 `pg-oracle-native-tls-rotation-20261229` 在 `main` 基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 上使用 SDK 11.0.100 重新发布 Oracle 选装 Host.Api，以及配套的 JIT Worker 和 Migrator。三份发布使用同一源码指纹。`linux-x64` 选装 ELF 为 202,110,912 字节，SHA-256 为 `90933081659ffc79d003d03a132d833a356601f43508eea2ed1b230c3bcbf721`。14 条告警通过选装门禁，其中 7 条为 Oracle 告警，默认告警门禁拒绝该日志。PostgreSQL 与 Oracle 均使用此 ELF。

在独立的单节点 kind Kubernetes 1.34.0 集群运行冻结 Chart。每库各有两个原生 API 和两个 JIT Worker 副本。每次滚动均逐 Pod 核对 PID 1 直接运行 ELF 和二进制摘要。PostgreSQL 使用 `VerifyFull` 与 CA 文件。Oracle 原生 API 使用 `Wallet_Location=system` 和进程 CA 文件，JIT Worker、Migrator 使用同版 Secret 中的信任钱包。

先滚动到新旧 CA 重叠信任，再锁住一条测试套餐，确认原生 API 更新已在数据库中等待。服务端换证前、换证后和释放行锁前均核对同一等待会话。放锁后，各库原 HTTP 更新及读回均为 200，数据库直接核对版本从 1 升为 2。并行读取还覆盖移除旧 CA 后的最终滚动阶段。

| 提供程序 | 服务端换证 | 在途更新用时 | 并行认证读取 | 旧 CA 的原生 API |
| --- | --- | ---: | ---: | --- |
| PostgreSQL | `pg_reload_conf()` | 11.303 秒 | 105 次成功，零失败 | `live` 200，`startup` 和 `ready` 503 |
| Oracle | `lsnrctl reload -with_ha` | 11.377 秒 | 105 次成功，零失败 | `live` 200，`startup` 和 `ready` 503 |

两库均拒绝旧 CA 的 JIT Migrator。新 CA 下零脚本重跑且 journal 保持不变。使用新 CA 的 API 与 Worker 副本均完成滚动替换并就绪。发布、运行和独立回执核验均通过。系统临时目录 `fullnet-native-tls-rotation-20261229` 保留发布与运行回执、逐请求日志、源码和 Chart 摘要。集群、私钥和可重新生成的发布产物已清理。

证据覆盖本地单节点集群内的原生 Host.Api、JIT Worker/Migrator、一次受控长更新和低频认证读取。真实生产证书、其他请求形态、双向 TLS 和容量仍待分别验收。

### Linux JIT 主库双向 TLS

2026-12-29 使用任务快照 `pg-oracle-jit-mtls-20261229`，基线为 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。复用已通过单向 TLS 验收的 Linux .NET 11.0.0 Release JIT API、Worker 和 Migrator，逐一核对程序集 SHA-256。PostgreSQL 17.12 使用 Npgsql 11.0.0，Oracle Free 23.26.4.0.0 使用 ODP.NET Core 23.26.401。两库各用独立 Docker 内网，客户端材料只读挂载，证书有效期为一天。

每库分别生成服务端 CA、可信客户端 CA 和外部客户端 CA。逐例保持数据库地址、密码和服务端信任配置相同，只更换客户端证书材料。PostgreSQL 使用 `VerifyFull`、`Root Certificate`、`SSL Certificate` 和 `SSL Key`，通过 `SSL Password` 读取加密的 PEM 私钥。数据库用 `ssl_ca_file` 信任客户端 CA，`pg_hba.conf` 在 SCRAM 密码认证上要求 `clientcert=verify-full`。Oracle 保持 TCPS 和服务端 DN 校验，监听器和数据库均启用 `SSL_CLIENT_AUTHENTICATION=TRUE`，JIT 宿主通过 `Wallet_Location` 挂载包含客户端证书、私钥和服务端 CA 的自动登录钱包。[Npgsql TLS 配置](https://www.npgsql.org/doc/security.html) · [PostgreSQL 客户端证书](https://www.postgresql.org/docs/17/ssl-tcp.html) · [Oracle TLS 客户端认证](https://docs.oracle.com/en/database/oracle/oracle-database/26/dbseg/configuring-user-authentication-with-transport-layer-security.html)

| 提供程序 | Migrator 连接拒绝用例 | 可信客户端证书下的迁移 | 数据库端证据 |
| --- | --- | --- | --- |
| PostgreSQL | 无客户端证书、外部 CA 签发、可信 CA 签发但证书主题与账号不符 | 7 条迁移记录，重跑执行 0 个脚本，journal 摘要不变 | 服务端日志分别记录需要客户端证书、证书校验失败和主体不匹配。`pg_stat_ssl` 记录 API 和 Worker 使用 TLS 1.3 与预期客户端 DN |
| Oracle | 仅信任 CA 的钱包、包含外部 CA 签发证书的钱包 | 8 条迁移记录，重跑执行 0 个脚本，journal 摘要不变 | 监听器记录 `ORA-29024`、`TNS-00542` 以及三个角色成功建立 TCPS 会话。普通 TCP 仅绑定数据库容器的环回地址 |

两库的 API 和 Worker 均通过 `live`、`startup` 和 `ready` 检查并正常退出。每库各完成两次登录和两次认证后的当前用户读取，两次登录建立了不同会话。独立校验通过，原始回执、程序集摘要和脱敏日志保存在系统临时目录 `fullnet-jit-primary-mtls-20261229`。临时容器、数据卷、网络和私钥已清理。

PostgreSQL 初次使用 PFX 的外部 CA 用例在握手阶段抛出 `NotSupportedException`，该次失败未计入服务端拒绝证据。上表 PostgreSQL 结果来自加密 PEM 私钥重跑。客户端证书轮换、Native AOT 双向 TLS 和目标环境验收仍待验证。

### Linux JIT 主库客户端证书轮换

2026-12-29 在 `main` 基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 完成任务快照 `pg-oracle-jit-mtls-client-rotation-20261229` 的本地验证。复用前一节验收的三份 Linux .NET 11.0.0 Release JIT 宿主，逐份核对程序集 SHA-256。PostgreSQL 17.12 使用加密 PEM 私钥，Oracle Free 23.26.4.0.0 使用自动登录钱包。两个 Docker 内网分别保持服务端证书、CA 和数据库账号固定，应用侧客户端证书及私钥均只读挂载。

PostgreSQL 原子替换 `ssl_ca_file` 引用的客户端 CA 文件，再执行 `pg_reload_conf()`，保留 `VerifyFull` 和 `clientcert=verify-full`。Oracle 为重叠与退役阶段分别建立服务端钱包，导入同一服务端证书和私钥，仅替换信任的客户端 CA。更新 `listener.ora` 和 `sqlnet.ora` 的钱包路径后执行 `lsnrctl reload -with_ha`，保留双向认证和服务端 DN 校验。[PostgreSQL TLS 配置重载](https://www.postgresql.org/docs/17/ssl-tcp.html) · [Oracle 监听器重载](https://docs.oracle.com/en/database/oracle/oracle-database/26/netrf/listener-control-utility.html)

| 阶段 | PostgreSQL 与 Oracle 的实测结果 |
| --- | --- |
| 仅信旧 CA | 旧证书完成空库迁移，新证书的独立 Migrator 进程被拒绝 |
| 新旧 CA 重叠 | 两种证书的独立 Migrator 均通过且执行 0 个脚本。新旧 API 和 Worker 同时就绪，两套 API 各完成一组业务写入 |
| 移除旧 CA | 先正常退出旧 API 和 Worker，再移除服务端对旧 CA 的信任。旧证书的独立 Migrator 被拒绝，新证书零脚本重跑，已运行和新启动的 API 均完成业务写入，新启动的 Worker 通过健康检查 |

每库共 5 组租户套餐创建、更新和读回。各组创建返回 201，更新和读回返回 200。直接查询数据库，10 条记录的编码、名称、描述和版本与 HTTP 回执逐条一致。PostgreSQL 的 7 条迁移记录和 Oracle 的 8 条迁移记录在轮换前后摘要一致。

`pg_stat_ssl` 显示重叠阶段 API 和 Worker 使用各自预期的新旧客户端 CA 签发者，退役阶段只观察到新 CA 签发的会话。Oracle 监听器确认各批 API 和 Worker 使用 TCPS，并记录两次独立 Migrator 的证书握手失败。运行与独立证据核验均通过。系统临时目录 `fullnet-jit-mtls-client-rotation-20261229` 保存阶段回执、数据库对账、程序集摘要和脱敏日志。测试容器、卷、网络及临时证书私钥已清理。

该验收覆盖隔离 Linux JIT 环境的分阶段客户端证书轮换和阶段内业务读写。强制断开已建立的旧证书连接、切换瞬间的连续流量、Native AOT 双向 TLS 和目标环境验收仍待验证。

### Linux x64 Native AOT 主库双向 TLS

2026-12-29 完成任务快照 `pg-oracle-native-mtls-20261229` 的定向实测，基线为 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。SDK 11.0.100 从同一组稳定源码输入发布 Oracle 选装 Linux x64 Host.Api 与配套 JIT Migrator，发布前后源码指纹一致。ELF 共 202,240,640 字节，SHA-256 为 `5831fbdc70e7d91705cfe56c7338be8eb50a14f64f8d5428996f17ea5fe6561f`。14 条告警通过选装门禁，其中 7 条来自 Oracle，默认告警门禁拒绝该日志。两库均使用此 ELF，容器内核对 PID 1 的路径和文件摘要。

**PostgreSQL 17.12 / Npgsql 11.0.0 通过。** 配套 Migrator 执行 8 个迁移脚本。原生 API 使用 `VerifyFull` 和加密 PEM 客户端私钥，三个健康端点均为 200，完成两次登录、两次当前用户读取及一组租户套餐创建、更新和读回。数据库会话确认 TLS 1.3、客户端主题 `CN=fullnet_candidate` 和预期签发 CA，套餐记录直接对账为版本 2。

| PostgreSQL 原生 API 对照 | `live` | `startup` | `ready` |
| --- | ---: | ---: | ---: |
| 无客户端证书 | 200 | 503 | 503 |
| 外部 CA 签发客户端证书 | 200 | 503 | 503 |
| 可信 CA 签发但证书主题与数据库账号不符 | 200 | 503 | 503 |
| 服务端证书未覆盖连接主机名 | 200 | 503 | 503 |

**Oracle Free 23.26.4.0.0 / ODP.NET Core 23.26.401 仍待解决。** 配套 JIT Migrator 用同一可信自动登录钱包完成 9 个迁移脚本。原生 API 在三种配置下均无法通过数据库连接检查，包括自动登录钱包、自动登录钱包加进程级服务端 CA、以及配置 `Wallet_Password` 的 PKCS#12 钱包。三个用例均为 `live` 200、`startup` 和 `ready` 503，监听器在各自的时间窗内记录 `ORA-28864` 和 TLS 握手失败。PKCS#12 的 JIT 重跑对照也失败，该用例保留为配置验证失败。仅使用系统信任且没有客户端证书的对照，在强制双向 TLS 的同一监听器上得到 `ORA-29024`。驱动内部的失败原因仍待定位。[ODP.NET TLS 钱包配置](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/featConnecting.html)

早期诊断使用了先前的 Migrator 工件，PostgreSQL 因缺少新迁移而拒绝就绪。正式结果来自完成同源发布和迁移后的复验。独立证据校验通过，回执、源码与发布摘要、脱敏日志保存在系统临时目录 `fullnet-native-mtls-20261229`。测试容器、卷、网络、私钥和可重建发布产物已回收。PostgreSQL 原生客户端证书轮换、Oracle 原生双向 TLS 和目标环境验收仍待验证。

### Oracle Native AOT 文件钱包修复

2026-12-29 使用任务快照 `oracle-native-mtls-wallet-diagnostic-20261229`，基线为 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。在隔离 Oracle Free 23.26.4.0.0 上，仅使用 ODP.NET Core 23.26.401 与 SDK 11.0.100 构建 JIT 和 Linux x64 Native AOT 探针。连接使用相同数据库账号、服务端证书身份和客户端材料。探针直接执行 `SELECT SYS_CONTEXT('USERENV', 'NETWORK_PROTOCOL') FROM DUAL`，以获取 `tcps` 作为认证并查询成功的依据。

修复前，JIT 的 `cwallet.sso` 和 PKCS#12 文件钱包通过。同配置的原生探针在 `Open()` 返回 `ORA-50201`，底层 `ORA-50230` 的堆栈显示 `TcpsTransportAdapter.GetX509Collection` 通过 `Enum.GetValues(Type)` 动态创建 `X509KeyStorageFlags[]` 时缺少原生元数据。内存 SSO 和 PKCS#12 接口在同一原生产物上通过。两种钱包装载路径的对照将故障定位到文件钱包的原生元数据，Full.NET 的连接工厂无需改动。[ODP.NET TLS 钱包和证书配置](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/featConnecting.html)

Host.Api 的 Oracle 选装发布通过 `OracleNativeAotRoots.xml` 精确保留 `System.Security.Cryptography.X509Certificates.X509KeyStorageFlags[]`。MSBuild 项目项求值核对了 JIT、默认 Native AOT 和 Oracle 选装 Native AOT，只有选装原生发布包含该描述文件。增加了一项治理回归检查此条件和数组元数据范围，相关两项治理检查均通过。[Native AOT RD.XML 类型格式](https://github.com/dotnet/runtime/blob/main/src/coreclr/nativeaot/docs/rd-xml-format.md)

使用相同的 RD.XML，修复后的原生探针通过 7 种凭据配置的 TCPS 查询，包括仅使用文件钱包的 `cwallet.sso`、带进程级 CA 的 PKCS#12 文件钱包及内存钱包。每种配置均拒绝无客户端证书、外部 CA 签发的客户端证书和错误的服务端证书 DN，共 21 次拒绝对照。独立 `SslStream` 辅助对照在读取测试材料时失败，未计入查询或拒绝结果。系统临时目录 `fullnet-oracle-wallet-diagnostic-20261229` 与 `fullnet-oracle-wallet-rooted-20261229` 保存源码摘要、日志和比较回执。独立探针的容器、网络、测试证书和可重建产物已清理。

#### Host.Api 文件钱包回归

用修复后的 Oracle 选装 Linux x64 Host.Api 与同源 JIT Migrator 完成整宿主回归。ELF 共 202,400,640 字节，SHA-256 为 `f5a284af8ec2e44e344b2d90ade379be28f50cee7a857e682cbed0b2016bb7d9`。发布日志的 14 条告警通过选装门禁，其中 7 条来自 Oracle，默认告警门禁拒绝该日志。发布前后的应用输入一致。并行修改的 `eng/testing/test-matrix.json` 仅配置测试选择，经核对无编译输入引用，运行回归使用固定探针与校验后的原发布件。

配套 Migrator 使用自动登录钱包完成 9 个迁移脚本。原生 API 的两个钱包配置均通过 `live`、`startup` 和 `ready`，每种配置完成两次登录、两次认证后的当前用户读取和一组租户套餐创建、更新与读回。Oracle 监听器按容器地址确认 API 使用 TCPS，数据库直查的两条套餐记录均与 HTTP 回执一致，版本均为 2。各进程的 PID 1 路径、ELF 摘要与正常退出均通过独立核验。

| 应用钱包配置 | 可信客户端证书 | 无客户端证书 | 外部 CA 签发 | 错误服务端 DN |
| --- | --- | --- | --- | --- |
| `Wallet_Location` 指向只读自动登录钱包 | 认证、写入与读回通过 | 就绪 503 | 就绪 503 | 就绪 503 |
| `Wallet_Location` 和 `Wallet_Password` 指向 PKCS#12 钱包，进程导入服务端 CA | 认证、写入与读回通过 | 就绪 503 | 就绪 503 | 就绪 503 |

6 个拒绝用例的 `live` 均为 200，`startup` 和 `ready` 均为 503。测试容器、网络、私钥、只读输入快照和可重建发布产物已清理。系统临时目录 `fullnet-oracle-native-wallet-fix-20261229` 保存门禁日志、有效编译输入摘要、独立回执和脱敏的监听器日志。Oracle 选装包的文件钱包双向 TLS 已在本地 Linux x64 Host.Api 验证。原生客户端证书轮换和目标环境部署仍待验收。

### Linux x64 Native AOT 客户端证书轮换

2026-12-29 在本地隔离的 Linux 容器中，PostgreSQL 和 Oracle 都通过了客户端证书轮换。沿用服务端证书和数据库账号，PostgreSQL 使用 `VerifyFull` 和加密 PEM 私钥，Oracle 使用只读 `cwallet.sso`、TCPS 和服务端 DN 校验。两库分别通过 `pg_reload_conf()` 和 `lsnrctl reload -with_ha` 先加入新客户端 CA，再移除旧客户端 CA。

| 数据库 | 加入新 CA 时认证读取 | 移除旧 CA 时认证读取 | 套餐写入对账 | 迁移记录 |
| --- | ---: | ---: | ---: | ---: |
| PostgreSQL 17.12 | 13/13 | 16/16 | 5/5 | 8 条不变 |
| Oracle Free 23.26.4.0.0 | 18/18 | 16/16 | 5/5 | 9 条不变 |

每次重载前单独登录，约每 400 毫秒请求一次 `/api/v1/me`。加入新 CA 时读取旧证书实例，移除旧 CA 时读取新证书实例。四段采样各自保持相同的用户和会话，共 63 次返回 200。按请求起止时间与重载操作时间比对，四个操作窗口各有 1 次请求与之重叠。

- 仅信旧 CA 时，旧证书完成空库迁移，新证书无法建立连接。重叠期间，两种证书的独立 JIT Migrator 均执行 0 个脚本，新启动的两组原生 API 均就绪。
- 旧 API 正常退出后移除旧 CA。旧证书的独立 Migrator 失败，新证书零脚本重跑，迁移脚本名和摘要未变。两库在初始阶段与退役阶段共做 4 次原生 API 拒绝对照，均为 `live` 200、`startup` 和 `ready` 503。PostgreSQL 日志按时间和签发者核对了证书拒绝，Oracle 监听器按时间和容器地址核对了 `ORA-29024`、`TNS-00542`。
- 两库各在初始旧实例、重叠期新启动的旧证书与新证书实例、退役后保留和新启动的新证书实例上完成 5 组租户套餐创建、更新与读回。数据库直查的编码、名称、描述和版本均与 HTTP 回执相符，版本均为 2。`pg_stat_ssl` 确认 TLS 1.3 和预期签发者，Oracle 监听器确认各实例通过 TCPS 连接 `FREEPDB1`。

首轮连续读取与同一账号、同一客户端的后续登录重叠，PostgreSQL 出现 8 次 401，Oracle 出现 9 次 401。该轮未通过。复验保留默认 `SingleSessionPerClient`，连续读取覆盖重载及独立 Migrator 检查，在下一次登录前结束采样。另在 8 个就绪实例逐一验证第二次登录后首个令牌返回 401，第二个令牌可读取当前用户。

**发布件与范围**　本次使用 `main` 基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 和任务快照 `pg-oracle-native-client-rotation-20261229`。SDK 11.0.100 发布配套 JIT Migrator 和 Oracle 选装 Host.Api。初次构建因工作流文件并行拆分失败。重试时，进入原生编译后工作流和通知模块共有 9 个源码文件变化，发布前后工作区一致性检查因此中止。复核原生编译时的源码快照、程序集生成时间和编译器引用摘要后，复用已生成的发布件。14 条告警通过选装门禁，含 7 条 Oracle 告警，默认门禁拒绝该日志。所有原生进程的 PID 1 均核对为同一 ELF，SHA-256 为 `13daf05dda393daf3a09bf8c7eb3bf711acd4774596f42d855d1242bdf9fc157`。

独立校验通过。系统临时目录 `fullnet-native-client-rotation-20261229` 留存摘要、脱敏日志和逐请求回执。测试容器、网络、临时私钥及可重建发布文件已清理。此次覆盖原生 API 的分阶段写入与采样读取，未验证强制断开存量旧连接、客户端换证过程中持续写入或目标集群部署。

### Native AOT 客户端换证期间的持续写入与存量连接

2026-12-29 在本地 Linux x64 容器中，任务快照 `pg-oracle-native-client-writes-20261229` 使用 `main` 基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。SDK 11.0.100 发布 JIT Migrator 与 Oracle 选装 Native AOT Host.Api，发布开始、原生编译和发布结束时的有效输入摘要一致。两库实测进程的 ELF SHA-256 均为 `cf643db708cc47643acbe00b9c6ea7845c7c163e35dfb1a8c5e75880c5fecbc7`。选装门禁接受 14 条已登记告警，其中 7 条来自 Oracle，默认门禁拒绝该日志。

每个重载阶段使用一个独立登录会话，连续执行租户套餐创建、更新、读回和当前用户校验。加入新客户端 CA 时向旧实例写入，移除旧 CA 时向新实例写入。每组均要求创建返回 201、版本为 1，更新与读回返回 200、版本为 2，登录会话保持不变。探针不重试失败的 HTTP 请求。表中按请求起止时间与重载操作的起止时间比对，只统计 POST、PUT 两类写请求。

| 数据库 | 操作 | 持续写入成功组数 | 与重载窗口相交的写请求 | 其中在窗口内开始并完成 |
| --- | --- | ---: | ---: | ---: |
| PostgreSQL 17.12 | 加入新 CA | 32/32 | 16 | 16 |
| PostgreSQL 17.12 | 移除旧 CA | 58/58 | 14 | 13 |
| Oracle Free 23.26.4.0.0 | 加入新 CA | 35/35 | 8 | 7 |
| Oracle Free 23.26.4.0.0 | 移除旧 CA | 53/53 | 8 | 7 |

两库共 178 组持续写入，另有每库 5 组分阶段对照。直接查询测试库，按 UUID、编码、名称、描述、版本和启用状态核对，PostgreSQL 95 条、Oracle 93 条均一致，无重复、遗漏或额外测试记录。迁移记录分别保持 9 条和 10 条，脚本名及摘要未变。重载窗口包含执行信任更新和核对结果所用的时间，不能据此推断每条请求都在握手或底层切换瞬间执行。

**存量连接实验**　刻意保留旧实例，以区分新连接拒绝和存量连接清退。PostgreSQL 按应用名、旧证书签发者、进程号和后端启动时间核对到 2 条跨越旧 CA 退役的空闲连接。此时旧实例仍返回就绪 200。定向断开这 2 条连接后，旧实例连续 3 次存活 200、就绪 503，新实例均就绪 200，断开后又完成 22 次写请求。

Oracle 首轮按容器名直接匹配数据库会话，未能确认归属，因此未执行断连。首轮的双库持续写入与 PostgreSQL 断连通过独立核验，Oracle 断连未计入通过。

**Oracle 断连复验通过。** 首轮匹配失败的原因是 `V$SESSION.MACHINE` 记录为 `主机名\主机名`。复验在隔离网络仅有旧 API 和数据库时记录 SID、序列号、登录时间，再按客户端主机名和端口核对 TCPS 监听器日志。移除旧 CA 后，确认 7 条旧空闲会话仍存在，旧 API 就绪仍为 200。第一次复验在发送断连命令后立即查询，仍看到 5 条记录，未通过清退检查。

最终复验使用同一发布件，针对上述方式识别的 7 条会话逐一断连。连续 5 次查询观察到的剩余会话数为 `5 → 5 → 5 → 5 → 0`，最后一条命令结束约 2.35 秒后确认清零。旧 API 连续 3 次存活 200、就绪 503，新 API 均就绪 200。确认清零后新实例另完成 12 次写请求。该次复验独立对账 82 条套餐记录，包含 77 组持续写入和 5 组分阶段对照，未合并到首轮统计。

两库验证均限定于隔离测试库内已识别的空闲连接。未测试强制断开正在提交的事务、目标集群实际证书轮换或容量。系统临时目录 `fullnet-native-client-writes-20261229` 保留逐请求回执、脱敏日志和独立核验摘要，Oracle 最终复验位于 `oracle-pool-observe`。测试容器、网络、临时证书私钥、只读输入副本和可重建发布文件已清理。

## 提交前断连与事务回滚

2026-12-29，在隔离容器中使用 Linux x64 Native AOT API、JIT Migrator、PostgreSQL 17.12 和 Oracle Free 23.26.4.0.0。PostgreSQL 使用 VerifyFull 和加密客户端私钥，Oracle 使用 TCPS、SSO 钱包和服务端 DN 校验。测试保持客户端证书有效，单独观察会话中断和重新连接。

**断连位置**　在临时库中创建版本 1 的套餐。仅针对该套餐设置行级更新后触发器，记录不随事务回滚的序号，同时在业务事务内写入版本变更记录，随后等待另一会话持有的行锁。由已登录的管理员发起带版本 1 的更新。确认执行已进入触发器、序号为 1、其他会话仍只读到版本 1 后，定向断开被阻塞的 API 会话。此时更新语句尚未返回，应用尚未提交。

PostgreSQL 通过阻塞关系、客户端地址和 TLS 会话核对归属。Oracle 通过 SID、序列号、阻塞会话、客户端主机名和端口与 TCPS 监听日志交叉核对。首轮 Oracle 返回 `ORA-00031` 后检查中止，未计为通过。复验只将该返回值视为已标记，继续核对原会话消失、业务行和事务内记录。

**修复前实测**　基于 main `b4ed58bc` 和本地改动，发布输入摘要 `9f6f42040bb7316a16565571112ce91adcfe827ae72010a97f425722da4352ba`，API ELF SHA-256 为 `fea57fd7202837f43da5d147cef1832c5ede312acc2d8d03d2376187c114a29a`。构建期间有并行迁移变更，按原生编译时的输入重新发布 Migrator，核对摘要一致后执行。PostgreSQL 首轮和 Oracle 单独复验分别执行 10、11 条迁移，复跑均为 0。两库均得到下列结果。

| 检查点 | HTTP 与数据库证据 |
| --- | --- |
| 中断更新 | 500，ProblemDetails 机器码 `common.unexpected`，未暴露 SQL 或凭据 |
| 确认回滚 | 原会话消失，原 API 进程和登录会话仍可读取版本 1，字段未变，序号为 1，事务内记录为 0 |
| 核对后主动重发一次 | 200，版本升至 2 |
| 再次携带旧版本写入 | 409，`tenancy.tenant_package.version_conflict`，未再次进入触发器 |
| 最终对账 | 序号为 2，只提交了第二次的 1 → 2 变更，读回版本 2，就绪 200，迁移记录未变 |

**异常诊断**　PostgreSQL 同一请求的 SQL 失败日志记录 `PostgresException`，顶层记录 `ObjectDisposedException`。四个定向单元用例在旧实现上复现了两个命令入口及提交阶段的原异常被覆盖，以及失败结果触发两次回滚调用。事务封装现在按顺序保留原异常与回滚异常，回滚成功时原样抛出原异常。业务返回失败只执行一次回滚。

**修复后复验通过。** 三个事务相关测试类通过 32 个用例，无跳过。首次仓库构建因其他会话修改无关输入而未用于验收。复验在独立临时项目中引用当前 Dapper、Modularity 项目及三个测试类，核对事务实现和测试文件的构建前后摘要。

SQL Server 2022 和 MySQL 8.0 分别通过一个共享事务回归用例。隔离测试项目使用仓库集中依赖版本，直接编译 `GuidPrimaryKeyApplicationTests`，用独立临时容器替代共享容器。验证了提交后 UUID 关联一致、注入业务异常后原异常可捕获且新增用户未落库。未对这两库注入断连。

修复后按同一流程复验两库，均符合上表。PostgreSQL、Oracle 分别执行 14、15 条迁移，复跑均为 0。Oracle 返回 `ORA-00031` 后复查原会话数为 0。两库分别按同一个请求的 TraceId 对照 SQL 失败日志与顶层日志，前者为 `PostgresException`、`OracleException`，后者均为 `AggregateException`。内部异常的实例和顺序由单元测试核对。API 对外错误码保持不变。

- Linux x64 API ELF 共 203347536 字节，SHA-256 为 `a9ea240d6e3c3b2ce898e3c4b93ab86b0c3fcf861c7c725298edf6669ff8853f`。发布警告 14 条，其中 7 条属于 Oracle 选装范围，默认门禁仍拒绝这组警告。
- 发布开始与原生编译开始时输入摘要均为 `764b6312197ccf355f0955320a0dd28a0c7ce554fa14e27f020933a2baf5210d`，迁移至 394。发布结束时检查因新增 `IJobFailureNotificationPublisher.cs` 中止。核对该文件创建于托管编译结束后，且是唯一差异。独立复验使用已编译的 Migrator 和 API，未计入该新增文件。
- 系统临时目录 `fullnet-inflight-rollback-20261229` 下的 `verified-pg.json`、`oracle-recheck/verified.json`、`after-fix/verified.json` 分别记录修复前两库与修复后双库核验结果。测试容器、网络、私钥、临时发布件和冻结源码副本已清理。

本实验只证明特定写操作在提交前中断后的回滚与恢复。未模拟数据库已提交但应答丢失、提交结果未知的自动对账、目标集群故障切换或容量。不得仅依据 HTTP 状态码或断连异常自动重放写入。

## 提交应答丢失与业务对账

2026-12-29，使用 .NET 11 JIT、PostgreSQL 17 与 Oracle Free 23 的隔离测试库，在套餐管理服务和真实 Dapper 事务边界验证创建、更新两种操作。测试使用已设置的 Host 上下文，直接调用服务，不经过 HTTP。此节与上节的 Native AOT、双向 TLS 验证范围分开记录。

**如何确认数据库已提交**　读连接直连数据库，写连接独占环回 TCP 代理。事务内的套餐服务先读回待提交的完整记录，此时另一条连接仍读到旧状态。随后代理继续转发请求，暂扣数据库返回的下一段数据。确认写任务仍未完成、读连接已能看到与事务内一致的新状态后，断开写连接。代理不解析报文，判定依据是独立连接可见的持久化结果和写任务的完成顺序。

两库各执行一次创建和一次更新。每次写事务委托只执行一次，驱动端报告失败，应用没有发布提交成功的临时观测。独立连接在断连前后读到相同的新状态。下表的重发均为隔离库里的对照操作。

| 操作 | 应答丢失后如何核对 | 原请求重发的结果 |
| --- | --- | --- |
| 创建套餐 | 按业务编码查询，核对唯一记录的编码、名称、描述、ID 和版本 1 | `tenancy.tenant_package.code_exists`，仍为同一条记录 |
| 更新套餐 | 按原 ID 查询并核对名称、描述及版本从 1 升至 2 | `tenancy.tenant_package.version_conflict`，原记录保持版本 2 |

**验收结果**　任务快照 `pg-oracle-commit-ack-20261229`，基线 `b4ed58bc`。常规集成构建期间存在并发源码修改，该次产物未用于执行。最终在独立临时项目中直接编译仓库测试、隔离库夹具和故障代理，引用实际 Tenancy、Dapper、DbUp 项目并沿用仓库集中依赖版本。两库各一例，合计四次提交应答丢失，2 例通过、0 失败、0 跳过。随后对工作区更新后的 Release 程序集单独执行测试发现，PostgreSQL 和 Oracle 分片分别发现 9、8 例，各命中本次一例，分片集合校验通过。发现计数不代表其他用例已执行。

**复验入口**　[提交应答丢失测试](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.cs) 使用[数据库故障代理](../../tests/Full.NET.IntegrationTests/Messaging/MessagingDatabaseFaultProxy.cs)的可选应答拦截功能。按 `FullyQualifiedName~Full.NET.IntegrationTests.Data.AdditionalDatabaseCommitReplyTests.` 筛选两条数据行即可。两库的日常分片各收录一条。

冲突码只能说明当前存在编码或版本冲突。若有其他写入者，单凭相同的字段值也无法认定是哪次请求提交成功。此处未实现自动对账或自动重放，未覆盖并发同值写入、集群切换、Native AOT 下的应答丢失或容量。

## 原请求等待提交应答时重复提交

2026-12-29，任务快照 `pg-oracle-native-commit-ack-20261229`，基线 `b4ed58bc`。扩展[提交应答丢失测试](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.cs)。首次写入已经在独立连接可见，原请求仍等待应答时，从另一连接提交相同的创建或更新命令。核对冲突码和完整记录，再确认原写任务尚未结束。随后断开原连接，核对状态并再次重发。两次重发都保留原始输入和版本。

独立项目编译零警告、零错误。首轮 Docker 容器启动超时，两条数据行均未进入业务断言。改用 PostgreSQL 17.12 本机测试程序、独立数据目录和随机环回端口后，JIT 用例通过，零跳过。创建的两次重复请求均返回 `tenancy.tenant_package.code_exists`，更新的两次均返回 `tenancy.tenant_package.version_conflict`。唯一记录的 ID 保持不变，版本只从 1 升到 2。测试实例已关闭并清理。

Docker 恢复后，核对事务实现、测试、故障代理和夹具的源码摘要，复用同一份隔离构建执行 PostgreSQL、Oracle 两条数据行，2 例通过、0 失败、0 跳过。后续的双库统计不叠加前面的单库复验。

### Linux x64 Native AOT 提交应答丢失

2026-12-30，本地隔离容器中的真实 HTTP 客户端以同一管理员会话依次创建和更新套餐。使用 Linux x64 Native AOT API、JIT Migrator、PostgreSQL 17.12 和 Oracle Free 23.26.4.0.0。PostgreSQL 使用 VerifyFull 和加密客户端私钥，Oracle 使用 TCPS、SSO 钱包和服务端 DN 校验。API 到数据库之间的临时 TCP 代理只转发加密字节，未解密或解析数据库协议。

1. 临时库的行级触发器只对目标套餐记录不随回滚撤销的尝试序号，并在写事务内记录版本变化。用另一会话持有的行锁阻塞写入，核对首次创建时记录仍不存在，更新时仍可读到版本 1。
2. 将锁等待者与 API 地址、代理连接和数据库端口配对。PostgreSQL 另核对应用名及客户端证书签发者，Oracle 另核对 SID、序列号、主机名与 TCPS 监听日志。只有目标写连接的应答被暂扣。
3. 释放行锁后，每次收到返回数据都先通过独立连接查账。旧状态仍可见时放行；看到预期的新状态和事务标记后继续暂扣。保持原请求未结束，发送同一请求并核对冲突，再查账确认记录未变，随后断开原写连接。
4. 原请求返回后，按编码查唯一记录并按 ID 读回详情，核对全部业务字段、登录会话和就绪状态。最后仅在隔离库里再重发一次原请求并复查账目。

| 数据库 | 操作 | 等待应答时重发 | 原请求断连 | 恢复后重发 | 最终结果 |
| --- | --- | --- | --- | --- | --- |
| PostgreSQL | 创建 | 409 | 500 | 409 | 1 条，版本 1 |
| PostgreSQL | 更新 | 409 | 500 | 409 | 同一 ID，版本 2 |
| Oracle | 创建 | 409 | 500 | 409 | 1 条，版本 1 |
| Oracle | 更新 | 409 | 500 | 409 | 同一 ID，版本 2 |

四次中断均返回 `common.unexpected`，顶层日志记录 `AggregateException`。八次重复请求均得到对应的编码或版本冲突，ProblemDetails 未检出受检查的凭据或 SQL 文本。每库最终仅两次进入写触发器，已提交的记录只有 `1:0:1` 和 `2:1:2`，依次表示尝试序号、原版本和新版本。每次恢复后列表、详情、就绪检查均为 200，API 进程和登录会话未更换。两库分别执行 14 和 15 条迁移，复跑均为 0，迁移记录未变。

**发布与核验**　发布前、进入原生编译和发布结束时的输入摘要均为 `936f34e39cb5ff8da1f19777efb34f7b95d4a90e75261082075492e44679b9df`。两库运行的 PID 1 均匹配 203493456 字节的 API ELF，SHA-256 为 `f5d7ea79bd22fb3a51e13e6e67ab0ddb8692770574149680a37e15dfd7efc62a`。共 14 条发布警告，其中 7 条属于 Oracle 选装范围，默认门禁仍拒绝该组警告。临时目录 `E:\temp\fullnet-native-commit-ack-20261229` 保留原生实验脚本、脱敏回执和独立核验摘要 `verified.json`。测试容器、网络、临时镜像、私钥、冻结输入和发布件已清理。

**适用范围**　本次验证了先提交、后丢应答时的重复提交保护。测试通过临时事务标记确认先后顺序。正式环境中，仅凭相同字段、重复编码或版本冲突无法判定多个写入者之间的提交归属。没有引入生产自动重试或自动对账，也未测试集群故障切换和容量。

## 套餐写入回执与提交归属

2026-12-30 在本地 Windows x64、.NET 11 Release 下，使用 `main` 的 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 加工作区改动。隔离测试项目直接引用 Tenancy、Dapper、DbUp 和[真实数据库用例](../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseCommitReplyTests.cs)。只运行该类的定向用例。故障代理监听环回地址，未修改驱动或数据库协议。

**复验结果**　迁移 `397_TenancyPackageReceipt.sql` 随 DbUp 执行。四库归属用例均连续调用两次迁移器。测试过滤器为 `FullyQualifiedName~Full.NET.IntegrationTests.Data.AdditionalDatabaseCommitReplyTests.`，共通过 6 条，失败和跳过均为 0，耗时 3 分 18 秒。SQL Server 和 MySQL 使用临时 Testcontainers 夹具，PostgreSQL 与 Oracle 使用仓库的 AdditionalDatabaseFixture。运行前后比对了直接受测源码和四库迁移摘要。

| 真实数据库 | 提交应答断连 | 同值写入归属和历史回放 |
| --- | --- | --- |
| PostgreSQL 17 | 通过 | 通过 |
| Oracle Free 23 | 通过 | 通过 |
| SQL Server 2022 | 未执行 | 通过 |
| MySQL 8.0 | 未执行 | 通过 |

**提交应答丢失**　PostgreSQL 17 和 Oracle Free 23 各完成一次创建和一次更新。业务事务写入套餐和回执后拦截提交应答。另一连接先读到已提交结果，再断开原连接，保留新连接用于服务核对。四次原调用都返回本次提交时的套餐快照，每次只进入一次写事务，驱动未确认的提交未触发临时观测。提交应答被拦截期间及恢复后，不带标识重发均得到编码或版本冲突。更新携原 `requestId` 重发则两次都取得版本 2。

**同值写入**　让第一个更新事务在写入回执后、提交前抛出 I/O 异常并真实回滚。另一连接用相同操作人、请求标识、内容和起始版本提交。第一个调用按自己的回执主键核对，保留原异常。后续逻辑重发可取得第二个事务的结果。套餐更新到版本 3 后，重发创建仍返回版本 1，重发第一次更新仍返回版本 2，详情保持版本 3。更换操作人无法读取前一用户的回执，复用标识修改操作、目标、版本或内容会被拒绝。

**边界**　首次实验发现内部无用户调用写入空 UUID 被拦截，已改为操作人列允许空值，带客户端标识的请求仍要求明确用户。Tenancy 模块以 `FullNetAotAnalysis=true` 构建通过，0 警告、0 错误。该结果不覆盖新版原生 HTTP 进程、浏览器端到端、故障切换或容量。启用前先阅读[升级与回执处理](../operations/application-upgrade.md)。

### Native AOT 套餐回执断连复验

2026-12-30，任务快照 `pg-oracle-native-receipt-20261230`。本地 Windows 上使用隔离的 Linux x64 容器、.NET 11 Native AOT API 和 JIT Migrator。基线为 `main` 的 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 加工作区改动。PostgreSQL 17.12 使用 VerifyFull 与客户端证书，Oracle Free 23.26.4.0.0 使用 TCPS、钱包和服务端 DN 校验。两库各执行三次断连，六次均通过。

沿用[提交应答拦截方法](#linux-x64-native-aot-提交应答丢失)。按等待行锁的会话定位目标写连接，放行未提交阶段的应答。独立数据库连接同时读到套餐新版本、事务标记和迁移 397 的回执后，继续扣住应答，核对原 HTTP 调用尚未完成，再断开连接。每个场景均在第 4 次拦截时看到提交。下表记录两库一致的结果。

| 场景 | 原请求结果 | 携原 requestId 重发 | 独立查询 |
| --- | --- | --- | --- |
| 创建后丢失提交应答 | 201，版本 1 | 等待期间与断连后均为 201，版本 1 | 只有一条套餐 |
| 更新到版本 2，等待期间另一请求提交版本 3，再断开原连接 | 200，版本 2 | 等待期间与断连后均为 200，版本 2 | 列表和详情保持版本 3 |
| 更新到版本 4，丢失应答且临时阻断 API 的全部数据库连接 | 500，`common.unexpected` | 就绪与原登录会话恢复后返回 200，版本 4 | 断连前与重发后回执相同，版本保持 4 |

前两组在等待应答时与断连后分别去掉请求标识重发。两库共 8 次返回 409，创建为编码冲突，更新为版本冲突。复用标识修改内容、操作或起始版本都得到 409 和 `tenancy.tenant_package.request_conflict`，全零 UUID 返回 400 和 `validation.failed`。更新到版本 3 后重发创建请求仍返回版本 1。

每库只有 4 次进入目标写触发器，按顺序提交 `0→1→2→3→4`。独立核验了 4 条回执的服务端 UUID v7、操作人、请求标识、套餐 ID 和业务快照。两库均未重启 API 或更换登录会话。第三组各出现一次 `AggregateException`，代理在错误返回后才恢复转发。PostgreSQL 记录到 4 次新连接被拒，Oracle 未观察到新连接被拒，不能据此推算驱动重连次数。该实验只中断了隔离 API 的数据库通信，未执行集群切换。

**发布证据**　先前的输入变化和主机重启各中断了一次构建，均未计入验收。有效发布开始、进入原生编译及结束时的源码摘要均为 `d3fddb1a08dbc5d11d13a804c80f369da0a3693ddec6ad1dc8e518ec14eac1cf`。运行阶段补齐证书工具路径并恢复 Docker 后，复用同一份发布件。两库 API 的 PID 1 均匹配 203810592 字节的 ELF，SHA-256 为 `cd0bf128dfbc512e76a6fa81136aeda3341fba94a2318a40a351fdf1ba57b91f`。14 条发布警告中 7 条属于 Oracle 选装范围，默认警告检查仍拒绝该组。PostgreSQL、Oracle 首次分别执行 17、18 条迁移，均含 397，复跑均为 0，迁移记录不变。

临时目录 `%TEMP%\fullnet-native-package-receipt-20261230-b` 留存验证脚本和脱敏记录，可运行 `node verify.mjs` 从 HTTP、代理、数据库及发布记录复核 `verified.json`。测试容器、网络、镜像、测试私钥、冻结输入和发布件已清理。浏览器端到端、其他写业务、集群切换和容量不在本次验证范围。
