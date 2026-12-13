# PostgreSQL 与 Oracle 开发计划

2026-12-12 项目所有者授权在 SQL Server、MySQL 之外增加两种关系数据库。按 ADR-0002 保留模块化单体，单次部署选择一个数据库，API 和 Worker 不建表、不播种。遵循 ADR-0008、0015 的原生边界。起点为 main 466bfedd，任务快照 postgres-oracle-1212。

## 当前验收结论

四库集中复验已通过，结果见[四库定向集成验收](#四库定向集成验收)。PostgreSQL 17 与 Oracle Free 23 系列均可使用 JIT 宿主。启用 Oracle 驱动的 Linux 原生宿主已通过两种新库的登录和业务写入测试，Oracle 正式原生发布仍受 ODP.NET 的未登记警告限制。下文各阶段的失败与中断记录用于复盘，未将分批成功相加作为本次验收依据。

## 交付顺序与验收

1. 盘点连接工厂、SQL 选择、错误分类、健康检查及迁移资源。隔离空库执行原有 398 个 MySQL 脚本，核对最终结构与静态数据。
2. 统一接入 Npgsql 和 ODP.NET Core。Data.Dapper、Seeding.Dapper、Migrations.DbUp 共同引用 Data.Providers，避免在业务模块直接引用驱动。保留原有连接池预算和租户守卫。优先验证 JIT，原生发布需独立证据。
3. 为完整部署提供 PostgreSQL 17 与 Oracle Database Free 23 系列的独立基线，按对象创建顺序处理主外键、检查、计算列、索引和基础数据。使用专有空库或独立用户，验证首跑、重跑、未记账恢复和就绪探针。禁止指向已有业务库。预设裁剪需单独处理。
4. 在执行边界处理参数、UUID、UTC、分页、锁、并发及多结果集。验证事务回滚、重复键、跨租户拒绝、Outbox 领取和重试、认证和管理端读写，复核特殊 SQL、元数据与代码生成。
5. 按影响范围验证原有提供程序，补齐配置、部署、模板和测试说明。验收按真实执行结果分库记录，未通过的路径不得标为正式支持。

## 第二批全功能目标

2026-12-12 用户明确要求两种新库覆盖全部功能。任务快照 postgres-oracle-all-1212。以下各项分开验证，第一批记录只代表当时的范围。

1. 在隔离库编译模块静态语句，分类修正 JSON、写入、聚合和锁语法。补充真实参数和并发行为测试。
2. 覆盖外部数据源、报表端口、管理界面和授权备份任务，保留出站白名单与凭据边界。
3. 覆盖清单裁剪、增量迁移、模板和就绪检查，避免在精简预设中安装无关表。
4. 检查事件位置、监控与连接器，按 ADR-0006 保留捕获与发布所有权门禁。
5. 核对原生构建、驱动、部署和数据迁移工具。按实际验证区分可交付范围和阻塞条件。

## 运行约定

通过 Database__Provider 选择 PostgreSql 或 Oracle，ConnectionStrings__fullnet 由部署环境提供。新库首次部署先运行 Full.NET.Host.Migrator，再启动 API、Worker。失败保留隔离库诊断并核对记账状态，禁止自动清库。切回原部署需要恢复原连接配置并核对写入差异，本计划不执行跨库搬迁。

## 初始化与配置

| 项目 | PostgreSQL | Oracle |
| --- | --- | --- |
| 测试镜像 | postgres:17-alpine | gvenzl/oracle-free:23-slim-faststart |
| Database__Provider | PostgreSql | Oracle |
| ConnectionStrings__fullnet 格式 | Host=数据库地址;Port=5432;Database=库名;Username=应用用户;Password=密钥 | Data Source=数据库地址:1521/服务名;User Id=应用用户;Password=密钥 |
| 标识与时间 | uuid、timestamptz(6)，会话 UTC | RAW(16) 大端、TIMESTAMP(6)，应用读写 UTC |
| 迁移要求 | 独立 UTF8 数据库，允许创建 pgcrypto 或由管理员预先安装 | 独立 PDB 用户、AL32UTF8、建表权限和表空间配额，应用会话锁需要 SYS.DBMS_LOCK 的 EXECUTE 授权 |
| 迁移恢复 | 同一事务内取得 advisory lock、执行基线和记账，失败后回滚 | 记账表互斥，fn_platform_migration_step 记录脚本摘要及断点，处理 Oracle DDL 隐式提交后未记账的窗口 |

敏感值放在 Secret 或本地用户机密中。数据库服务应限制网络访问，生产连接按部署要求验证 TLS 证书。AppHost 读取 Database__Provider 并通过外部 fullnet 连接资源接入新库。Helm 的 database.provider 使用相同枚举值，两库可使用 JIT。PostgreSQL 已验证 Linux x64 原生宿主，Oracle 生产环境使用 JIT。迁移和运行时使用相同的对象可见范围。

1. 先准备空库，配置连接和 Identity__Bootstrap__Username、Identity__Bootstrap__Password。Oracle 管理员在目标 PDB 为应用用户授予 SYS.DBMS_LOCK 执行权限，AI 文档摘要使用 SYS.DBMS_CRYPTO。CDC 权限和连接器单独配置，见[消息部署说明](../../../deploy/messaging/README.md)。新基线无需旧库 UUID 和命名收缩的破坏性 DDL 开关。
2. 在仓库根运行 `dotnet run --project src/Hosts/Full.NET.Host.Migrator -- --seed baseline`。确认迁移成功和播种成功。再次启动 Migrator 应报告执行 0 个脚本。校验摘要失败时核对已发布脚本和目标用户，不手工篡改进度。
3. 启动 Host.Api 和 Host.Worker，确认 database-connectivity、database-schema-contract 两项均为 Healthy。默认使用事务 Outbox 轮询，禁用 CDC 切流。备份、恢复和容灾使用对应数据库的运维工具。
4. 代码生成器的 list-database-tables、import-database 和批量导入命令通过 --provider postgresql 或 --provider oracle 选择来源。目录读取限当前 schema 或用户。选择显式数据作用域后，生成器输出四种库的模板。模板只用于评审，不能直接当作迁移记账脚本。导入仅映射可确定的类型，不能据目录推测外部列命名、模块归属或授权策略。

## 维护约束

- PostgreSQL 与 Oracle 基线冻结于 398 个 MySQL 脚本执行后的结构，含 345 张框架表。未复制测试账号、业务库数据或旧提供程序的两条备份任务。基线后的结构变更需添加有序增量迁移并扩展就绪清单，不得修改已部署脚本或摘要。
- 业务代码仍需显式 SqlStatement 及受信任的 TenantId。固定 SQL 由执行边界适配参数、分页与锁。新增专有语句需独立核验两种新数据库的实际行为，尤其是 JSON_TABLE、复杂 JOIN 写入、批量更新、聚合投影及空值。Oracle 空文本和 NULL 要分开，写入空串或以 U+0001 开头的字符串时前置 U+0001，读取时解码。
- 裁剪基线按清单及表依赖生成，禁止把有业务数据的库直接切换到另一套预设。新脚本必须保持选定模块与就绪要求一致，SQL Server、MySQL 继续使用各自的历史序列。

## 2026-12-12 第一批本地验收记录

本批交付范围是 JIT 完整部署的主数据库和 CRUD 模板。配置示例以 PostgreSQL 17 和 Oracle Free 23 系列为准。Windows x64，.NET SDK 11.0.100，Docker Linux 容器。测试入口和结果如下。

| 验证入口 | 实际结果 |
| --- | --- |
| Full.NET.AppHost、Full.NET.CodeGeneration.Cli 构建 | 成功，0 警告、0 错误 |
| AdditionalDatabaseProviderTests | PostgreSQL 空库、Oracle 空库、Oracle 首条 DDL 已提交但进度未写入共三个场景通过。每个场景覆盖重跑、就绪检查、会话锁、回滚、唯一冲突、租户过滤、分页、空值、多结果集、Worker 心跳、Outbox、Inbox 预检及重复领取、租户供给、Baseline 与管理员登录 |
| DatabaseSessionLockTests 的会话与事务绑定锁 | SQL Server、MySQL 两个场景通过 |
| 真实 Migrator 使用 --seed development | 两个新提供程序均从隔离空库建库并完成开发播种 |
| 代码生成器 list-database-tables 与 import-database | 两库均能列举表。以测试商品表导入并预览生成，返回四种数据库的迁移草案。两库分别执行对应商品模板两次，均得到预期的七列及租户索引 |
| CrudArtifactGeneratorTests、DatabaseCapacityOptionsValidatorTests、DatabaseColumnMetadataMapperTests 过滤范围 | 合计 66 个单元测试通过，无跳过 |
| BusinessModules_DoNotDependOnDapperOrAdoNetProviders | 架构检查通过。业务模块对底层异常的识别归入数据抽象层 |
| pnpm test:sql-safety | 17 项通过 |
| pnpm test:naming | 36 项通过，1 项失败。两个新增基线单独运行 validateSqlNaming 为 0 项违规。剩余 FNSQL002 位于 MySQL 的 127、144、180、182、195、197、380。SQL Server 的 380 另有 FNSQL003，未修改这些既有脚本或添加豁免 |

## 复验入口

按变更范围选择下列命令。集成用例需要 Docker。PostgreSQL 使用独立库，Oracle 按程序集启动临时 PDB，每例使用独立用户。Oracle 实例启动与 AOT 大型编译应错峰执行。离线环境可以通过 FULLNET_TEST_ORACLE_FREE_IMAGE 指定本地同版本测试镜像，测试不读业务连接串。

~~~powershell
dotnet test --project tests/Full.NET.IntegrationTests --filter "FullyQualifiedName~AdditionalDatabaseProviderTests|FullyQualifiedName~DatabaseSessionLockTests.Session_and_transaction_bound_locks_preserve_connection_ownership|FullyQualifiedName~ReportingTenantPublishedApiTests.Granted_version_executes_exports_and_revokes"
pnpm --dir ui/admin exec vitest run src/api/code-generation-catalog.test.ts src/views/ReportingManagement.intent.test.ts
pnpm --dir ui/admin typecheck
pnpm run test:database-diagnostics
node --test tests/templates/migration-script-modules.test.mjs
pnpm test:sql-safety
pnpm openapi:client:snapshot --check --offline
pnpm test:aot:analyzers
pnpm test:aot:publish:linux
~~~

## 2026-12-13 第二批实施和验收记录

本次使用 Npgsql 11.0.0、Oracle.ManagedDataAccess.Core 23.26.401。测试目标为 PostgreSQL 17 和 Oracle Free 23 系列，使用用户名和密码认证。Oracle 基线依赖 23 系列的 IF NOT EXISTS 语法，不覆盖 11g、19c。生产部署前需复核实际版本、授权和证书。以下均为隔离本机验证。

| 范围 | 交付及证据 |
| --- | --- |
| 建库、播种、预设 | PostgreSQL 与 Oracle 的 minimal、platform、saas、enterprise 分别首跑和重跑，16 次 Migrator 均成功。增量 381 扩展报表源，382 登记两种备份任务，383 补齐文档写入保护表。备份任务沿用授权执行器，未执行真实备份恢复。 |
| 数据与业务 | 首轮定向集成测试 9 项通过，其中新库 5 个涵盖完整库、精简清单和 Oracle 断点恢复。验证就绪、登录、事务、锁、租户、Outbox、Inbox、序列号、审计聚合、JSON、报表查询和 CDC 位点等。另 4 个验证 SQL Server 和 MySQL 的会话锁及报表授权、导出与撤权。随后扩展至 11 项，报表授权、查询、Excel 导出、下载和撤权在四种主库分别通过，报表目标统一为隔离 SQL Server。 |
| SQL 检查 | 对 3,097 条去重静态语句按方言筛选，以有类型的空值模拟参数，排除其他数据库专有 SQL、匿名过程块和动态拼接。PostgreSQL 完成 3,058 次检查，Oracle 完成 3,034 次检查，均无错误。Oracle 系统视图的 5 条查询用应用账号直接执行，其余使用执行计划。此检查不验证写入结果、运行时绑定和所有业务分支。企业申请示例两库分别执行了 6 个建库脚本。 |
| 外部数据源 | 增加数据源登记、授权目标、连接工厂、版本和结构查询、Vue 表单及端口选项。见[外部报表授权](../../operations/reporting-external-database-access.md)。真实库验证元数据查询，并用隔离测试 CA 验证连接工厂。未受信时两个驱动均拒绝，受信后 PostgreSQL 的 pg_stat_ssl 返回 true，Oracle 的 NETWORK_PROTOCOL 返回 tcps。 |
| 诊断 | pnpm run test:database-diagnostics 通过 7 项。两库分别执行 --check all 并按 schema 和备份表过滤，均返回 1 行连接信息、9 行列和 4 行索引信息，无阻塞行。见[诊断说明](../../operations/database-diagnostics.md)。 |
| CDC | 接入 WAL LSN、SCN、生产者围栏、监控、路由约束、影子和容量模板。Java 过滤器构建成功。在 Kafka 4.1.2 和 Debezium 3.4.3.Final 中测试 pgoutput 和 LogMiner。两库分别写入版本 1 和 2，影子 Topic 均只收到版本 1，分区键、UUID、时间头与 4 字节载荷匹配。实测 PostgreSQL 空闲时需要固定心跳写入才能持续推进 WAL 位点。未执行正式切流、回退或完整事件反序列化。默认仍由事务 Outbox 轮询。 |
| 定向测试 | 281 个单元测试和 5 项依赖及原生标量边界检查通过，包括连接预算、诊断、Dapper、报表、目录、CDC 和容量模板。两个前端文件 36 项通过，Vue 类型检查通过，迁移模板 11 项通过，SQL 安全 17 项通过，OpenAPI 离线客户端检查通过。命名检查仍有第一批记录的 1 个既有失败。 |
| 原生宿主 | AOT 分析器和默认 Linux x64 发布通过，发布保留仓库已登记的 7 条警告。用 PostgreSQL 启动实际原生 Host.Api，就绪与管理员登录均为 HTTP 200。默认原生包不含 Oracle。附加 -p:FullNetOracleNative=true 的 Linux x64 验证包在修正 GetSchemaTable 所依赖的反射序列化后通过 Oracle 就绪和登录，仍有未登记的 ODP.NET 警告，正式发布门禁保留。 |

### 前期集成复测记录

扩展到 11 项的首轮有 10 项通过，Oracle 精简预设在容器启动时超时。该用例在此前 9 项批次中通过。后续隔离环境复测时，Docker 在重复启动与移除容器时发生 I/O 等待及连接中断。为减少重复拉起实例的开销，Oracle 测试调整为按程序集共享临时实例、按用例隔离用户。调整后集成测试项目构建通过，0 个警告和 0 个错误。该阶段最后一次运行中，SQL Server 和 MySQL 会话锁用例通过，PostgreSQL 报表用例在 Docker.DotNet 的 RemoveContainerAsync 中超时，Oracle 报表用例在 Testcontainers 启动阶段超时。连续超时后中止本轮，整批不计为通过。加入两种新库的事务锁用例后，以下命令应发现 13 项。

```powershell
dotnet build tests/Full.NET.IntegrationTests -m:1
if ($LASTEXITCODE -ne 0) { throw "集成测试项目构建失败" }
./tests/Full.NET.IntegrationTests/bin/Debug/net11.0/Full.NET.IntegrationTests.exe --filter "FullyQualifiedName~ReportingTenantPublishedApiTests.Granted_version_executes_exports_and_revokes|FullyQualifiedName~AdditionalDatabaseProviderTests|FullyQualifiedName~DatabaseSessionLockTests.Session_and_transaction_bound_locks_preserve_connection_ownership" --results-directory "$env:TEMP/fullnet-provider-tests" --progress off --output Detailed
```

### 分库复验与本机隔离库

任务快照 postgres-oracle-verify-1213。控制锁用例扩展到四库，校验独占、事务提交及回滚后连接仍持锁、释放后另一会话重新取得锁。PostgreSQL 容器等待正式服务的 TCP 探测通过后才开始。测试发现已核对共 13 项，其中 PostgreSQL 4 项、Oracle 5 项，SQL Server 和 MySQL 各 2 项。按库选择时请在上述 --filter 中将原有表达式用括号包围，再接 &Name~Oracle 或 &Name~PostgreSql。

本轮 Docker 短暂恢复后，PostgreSQL 主库的报表授权、执行、Excel 导出、下载和撤权通过。随后 Oracle 容器内的数据库进程持续等待文件页读取，未进入就绪状态。拆分复验时，SQL Server 和 MySQL 在创建隔离库阶段超时，未执行扩展后的持锁断言。已中止这两轮，不能计为整批成功。

不依赖 Docker 复验 PostgreSQL 的做法如下。

1. 准备可丢弃的本机 PostgreSQL 17 实例，监听 127.0.0.1。使用专用 fullnet_test 角色，允许建库、创建 pgcrypto 扩展及读取 pg_ls_waldir()。为当前测试进程设置 FULLNET_TEST_POSTGRES_PORT 和 FULLNET_TEST_POSTGRES_PASSWORD。未设置端口时使用默认容器。
2. 运行上面构建出的测试程序，使用以下筛选条件。报表用例另需隔离 SQL Server 作为查询目标。每个用例都由登记簿生成全新库名，测试程序集结束仅清理本次成功创建的数据库。

```text
(FullyQualifiedName~AdditionalDatabaseProviderTests|FullyQualifiedName~DatabaseSessionLockTests.Session_and_transaction_bound_locks_preserve_connection_ownership)&Name~PostgreSql
```

Windows x64 本机 PostgreSQL 17.12 首轮发现 CDC 验收用例依赖容器默认库名 postgres。已改用测试连接的真实库名，同时保留异库位点拒绝断言。重新构建 0 警告、0 错误，上述筛选的 3 项通过，0 失败、0 跳过，耗时 29.515 秒。已覆盖完整迁移、精简清单、事务控制锁、真实 API 连续两次登录及 23 个管理端查询。测试库清理完成，临时实例已关闭。加上此前容器内报表用例，PostgreSQL 四个场景已分别通过，未将跨批次结果计作一次四库通过。

### 四库定向集成验收

任务快照 postgres-oracle-recheck-1213。Docker 引擎和 WSL 服务恢复后，在 Windows x64 上用同一份 .NET 11 Debug 测试程序集运行上面的 13 项筛选。未启用本机 PostgreSQL 替代实例，Oracle 使用默认镜像、临时共享实例和独立用户。单次运行耗时 2 分 20.012 秒，进程退出码 0，13 项通过、0 失败、0 跳过。验证后本批临时容器均已退出并移除。

| 主库 | 事务及会话锁 | 报表授权、执行、导出与撤权 | 完整部署与业务 | 精简预设 | 模拟 DDL 中断后恢复 | 通过数 |
| --- | --- | --- | --- | --- | --- | --- |
| PostgreSQL | 通过 | 通过 | 通过 | 通过 | 未纳入 | 4 |
| Oracle | 通过 | 通过 | 通过 | 通过 | 通过 | 5 |
| SQL Server | 通过 | 通过 | 未纳入 | 未纳入 | 未纳入 | 2 |
| MySQL | 通过 | 通过 | 未纳入 | 未纳入 | 未纳入 | 2 |

两种新库的完整部署用例覆盖迁移重跑、就绪检查、事务回滚、重复键、跨租户过滤、CDC 位点、Outbox、Inbox、连续两次登录和 23 个管理端 GET。四库报表用例均使用独立 SQL Server 作为外部查询目标。此次定向测试不覆盖所有业务分支、生产 CDC 切流或原生发布门禁。

### 登录后的接口复核

- Linux x64 原生验证包上，PostgreSQL 与 Oracle 各执行 114 个管理端 GET，请求状态逐项相同。每库 102 个 200、1 个 204、2 个 400、7 个 403、2 个 404。继续验证 Oracle 重复登录时发现非空 RAW(16) 会话 ID 不能由 Convert.ChangeType 转换，已改用提供程序的 GetGuid。
- 修复后以 FullNetAotAnalysis=true、FullNetOracleNative=true 和关闭反射 JSON 序列化的托管 Host.Api 复验，两库均通过就绪和连续两次登录。114 个管理端 GET 状态与上面一致，进入租户后各测 19 个 GET，其中 18 个 200，租户无权调用宿主报表端口目录，返回 403。另补充有效参数调用审计时间线、文档搜索等 7 个请求，两库均返回 200。未提供数据的 404 与无权限的 403 不计入正常业务功能通过数。
- 独立 Linux 原生标量探针从 Oracle 用户表实际读取 RAW(16)，Guid 与可空 Guid 均与大端值相符。此后已重新发布完整原生验证包并执行下方专项复查。ODP.NET 驱动引入 IL2104、IL3053 和 5 条 IL3000，合计 7 条未登记警告，未添加豁免。Oracle 部署仍选择 JIT，原生验证包不用于正式交付。

### 租户套餐与托管业务写入复验

任务快照 postgres-oracle-native-1213。首次执行新增写入场景时发现两个问题。

- Oracle 创建套餐后，按 ID 回读的关联数没有指定精度。ODP.NET 返回的列类型不能匹配 TenantPackageRecord 中的 long 构造参数。已为按 ID 回读和列表的 AssignedTenantCount 显式指定 64 位整数，新库分别映射为 PostgreSQL bigint 和 Oracle NUMBER(19)。未更改计数谓词或套餐停用保护。
- 托管测试宿主未配置归档根目录，导致代码生成预览返回 409。测试改用每例独立临时目录，结束后清理，未更改正式环境的归档要求。

集成测试项目构建通过，0 个警告、0 个错误。以下两个筛选条件分别在当前工作区执行，均无失败和跳过。

| 测试筛选条件 | 结果 |
| --- | --- |
| FullyQualifiedName~AdditionalDatabaseHttpWriteTests | PostgreSQL、Oracle 各 2 项，共 4 项通过。覆盖已分配套餐计数、并发冲突、权限、停用保护，以及 Development 播种、连续登录、用户和角色、套餐、代码生成预览、序列号、审计、切换租户和组织操作。 |
| FullyQualifiedName~TenancyApiMySqlTests.Host_tenant_package_management_returns_standard_contract 或同名 TenancyApiSqlServerTests 用例 | MySQL 和 SQL Server 各 1 项，共 2 项通过。 |

### 通知投递和配额复验

任务快照 postgres-oracle-aggregate-1213。沿用租户套餐中发现的构造参数映射约束，通知投递汇总的 Count 和配额台账的 ReservationCount 均显式返回 64 位整数。PostgreSQL 使用 bigint，Oracle 使用 NUMBER(19)，MySQL 使用 SIGNED，SQL Server 保留 COUNT_BIG。

- 以真实隔离数据库验证公告归档、恢复、版本冲突、发布、撤回、已读回执，以及站内信权限与租户隔离。初次合用一个库时，归档和发布各产生一条发布事件，导致两种新库的唯一事件断言均失败。已按场景拆分隔离库，仍要求发布只写一条 Outbox 事件。
- 投递测试覆盖模板、绑定、收件端点、Worker、路由故障转移、配额预留、回执重放、订阅、消息过期和人工对账。使用测试适配器，未对外发送邮件或短信。
- PostgreSQL、Oracle 的基线已包含权限和归档结构。重跑迁移后检查没有新增脚本、角色权限数不变、公告版本和归档时间保持不变。MySQL 和 SQL Server 单独覆盖其历史脚本恢复路径。

### Oracle 部分空键的唯一性修复

在同一收件人已经收到普通站内信后再发一封，Oracle 在 notifications.insert_inbox_message.host 返回数据库错误，HTTP 返回 500。原约束只要部分列非空就会对组合键去重，即使 IntentId 为空也会拦截第二封普通消息。

- 使用 BaselineRepairs/Oracle/001_ConditionalUniqueness.sql 修正九个索引。每个索引先按有效条件建立，再移除旧约束。无效键的所有索引列都返回 NULL。站内信只对有意图的消息按租户作用域、意图和收件人去重。
- 同类业务条件包括 AI 文档重建请求、用户证件类型和号码、MQTT 与支付幂等键、订阅当前及待付款槽、工作流审批顺序、子执行轮次及活动待办。工作流根执行和已完成待办不占用活动唯一键。
- 修复脚本沿用表归属清单，裁剪后再计算摘要，使用独立的迁移记录和 Oracle 断点。已有部署更新时先运行 Migrator，再启动 API 和 Worker。未修改原始数据库基线，也不需要删除历史数据或迁移记录。

#### 定向验证

Windows x64，.NET 11，Docker 隔离实例。集成测试项目构建 0 警告、0 错误。以下结果按实际筛选批次记录。

- AdditionalDatabaseNotificationTests 与 AdditionalDatabaseProviderTests 同批通过 9 项，0 失败、0 跳过，耗时 3 分 24.592 秒。PostgreSQL 和 Oracle 分别验证公告归档、站内信及投递治理、完整部署和精简部署。Oracle 另测了基线首条 DDL 已提交但未记账时的恢复。修复后 Oracle 对同一收件人再次发送普通消息成功。
- 精简部署包含订阅表，两库均可插入同一租户的两条历史订阅，可同时持有待付款和生效记录，再插入试用记录时均识别为唯一键冲突。两库都验证了重复迁移执行 0 个脚本。
- 使用同一 Debug 构建，按 NotificationsApiMySqlTests.Host_announcement_ 和 NotificationsApiSqlServerTests.Host_announcement_ 筛选，4 项通知与归档回归全部通过，0 失败、0 跳过，耗时 1 分 29.029 秒。
- node --test tests/templates/migration-script-modules.test.mjs 通过 11 项。九个条件索引均已在 Oracle 完整部署创建成功。站内信和订阅有对应数据写入验证，其余七项见下一批定向复验。

### 条件唯一键及审批、支付接口复验

任务快照 postgres-oracle-keys-1213。AdditionalDatabaseKeyTests 使用真实 PostgreSQL 和 Oracle 隔离库，在应用完成迁移后分别测试以下操作。每个预期冲突都要求驱动异常被识别为唯一键冲突，其他数据库错误不能代替。

| 范围 | 核对内容 |
| --- | --- |
| 工作流 | 三人顺序审批，未轮到的审批人不可访问，并发重复提交返回同一结果，拒绝和取消关闭未激活的席位。多个流程均可拥有根执行，同一父执行下不同轮次可共存。重复轮次、有序席位和活动待办受到唯一性保护。 |
| 支付 | 用真实接口按租户和原请求键查询创建结果，校验只读权限、未授权与错误租户、版本不变及 64 位最大金额的 JSON 字符串。空幂等键可重复，不同租户可复用同一键。未调用外部支付渠道。 |
| 用户资料、MQTT、AI | 证件号码未填写时允许相同类型，完整证件组合不得重复。消息按作用域去重。知识库常规索引可记录多个文档版本，同一文档的重建请求不因代次不同而重复入队。此组为数据库写入测试，未使用外部消息代理或模型服务。 |

首次复验时，顺序审批测试仅按实例取第一条步骤记录，可能选到没有审批人快照的节点。测试改为按实例和 review 节点精确读取一行，仍对比审批前后的完整快照，并保留 SQL Server、MySQL 的历史脚本恢复验证。

本次使用同一份 Debug 集成测试构建，0 警告、0 错误，两个筛选批次均无失败或跳过。

- FullyQualifiedName~AdditionalDatabaseKeyTests 通过 6 项，耗时 1 分 46.902 秒。上述三组场景在 PostgreSQL 和 Oracle 各执行一次。
- FullyQualifiedName~WorkflowSequentialApprovalApiTests 或 FullyQualifiedName~PaymentOrderCreationLookupApiTests 通过 4 项，耗时 1 分 02.577 秒。SQL Server 和 MySQL 分别复验顺序审批与支付查询。
- 结合上一批站内信与订阅写入结果，九处条件唯一索引均有实际数据写入验证。其余业务分支、外部渠道以及生产发布不在本次验证范围内。

### 文档分类、标签与文件夹名称

任务快照 postgres-oracle-docs-1213，基线 main 466bfedd。PostgreSQL 和 Oracle 使用各自的 BaselineRepairs/002_ActiveNames.sql，在已安装的文档与文件模块上替换三处唯一索引。初始基线和已有迁移摘要不变。本批验收时完整部署首次执行 PostgreSQL 5 个脚本、Oracle 6 个脚本。后续补齐行政区域树版本迁移 385，两库各增加 1 个脚本。首次迁移测试按当前就绪清单核对执行数，并要求包含 385。

- PostgreSQL 使用 NULLS NOT DISTINCT 让 Host 的空 TenantId 和根节点的空 ParentId 参与唯一性校验，并以部分索引排除已删除行。Oracle 的条件索引让已删除行的全部键列为 NULL。两种库都按租户、父级和名称约束活动文件夹与分类，标签只按租户和名称。
- 迁移先建立新索引，再移除旧索引。精简预设按原始建表脚本选择范围。PostgreSQL 的旧索引仅在同一脚本中存在对应替代索引时才纳入裁剪结果。API 和 Worker 使用同一就绪清单。
- 升级前应在目标库只读检查活动重名记录。旧 PostgreSQL 普通唯一索引允许根级重名，若下列任一查询返回行，先由数据负责人明确保留及改名方案。迁移不会自行覆盖、删除或合并数据。处理后再运行 Migrator。

```sql
SELECT TenantId, ParentId, Name, COUNT(*) AS DuplicateCount
FROM fn_document_category WHERE IsDeleted = 0
GROUP BY TenantId, ParentId, Name HAVING COUNT(*) > 1;

SELECT TenantId, Name, COUNT(*) AS DuplicateCount
FROM fn_document_tag WHERE IsDeleted = 0
GROUP BY TenantId, Name HAVING COUNT(*) > 1;

SELECT TenantId, ParentId, Name, COUNT(*) AS DuplicateCount
FROM fn_files_folder WHERE DeletedAtUtc IS NULL
GROUP BY TenantId, ParentId, Name HAVING COUNT(*) > 1;
```

首轮构建 0 警告、0 错误。AdditionalDatabaseActiveNameTests 与 AdditionalDatabaseProviderTests 同批 7 项通过，0 失败、0 跳过，耗时 2 分 00.559 秒。验证根级并发创建、子目录重名、改名冲突、软删除后重建、跨租户独立写入、完整部署及重跑、只含文件夹不含文档模块的精简预设，以及 Oracle 基线断点恢复。跨租户约束使用隔离库直接写入验证，Host 接口不接受客户端指定租户。

### 并发写入和任务幂等

文件夹重名、更新日志版本冲突、已读回执和 AI 任务创建统一使用数据访问层的唯一键错误分类。原处理依赖驱动异常的文本，而执行层已经将其转成 DataCommandException。并发标记已读时，唯一键冲突先触发事务回滚，再按用户和已发布日志回读，只有确认存在对应已读记录才返回幂等成功。

- 文件夹验证两个并发请求只有一个创建成功，重名创建和改名均返回 409 与稳定机器码，子目录软删除后再建只在树中返回新记录。
- 更新日志验证同一版本的两个并发创建只有一个成功，四个并发已读请求返回同一个时间。检查已发布列表排序、未读查询、撤回、草稿删除和非法版本校验。
- AI 任务由四个独立服务作用域使用同一请求键并发创建，要求返回同一任务 ID 且仅落一行。继续检查租约领取、续租、失效后接管、拒绝过期写入、终态保护及跨 Worker 的追踪关联。不调用外部模型。
- 首次运行发现四种数据库的追踪断言都依赖 Activity.Id 全部标志位。本机生成的末字节为 02，现有存储契约只保留采样位，实际写入 00。测试现在用创建活动的 TraceId、SpanId 和 Recorded 独立构造预期值，仍逐字比对数据库记录，未改动追踪数据的保存规则。

最终构建 0 警告、0 错误。同一 Debug 构建四库定向复验 12 项通过，0 失败、0 跳过，耗时 2 分 20.393 秒。筛选范围如下，和前述 7 项迁移批次有重合。

| 数据库 | 用例范围 | 结果 |
| --- | --- | --- |
| PostgreSQL、Oracle | AdditionalDatabaseActiveNameTests 与 AdditionalDatabaseConflictTests，覆盖文档及目录名称、目录树、更新日志与 AI 任务 | 每库 3 项通过 |
| SQL Server、MySQL | FilesApi 的 Host_file_management、PlatformApi 的 Release_note_lifecycle、AiAgentRunLeasePersistence 的 Agent_run_lease_preserves_single_owner_and_fencing_async | 每库 3 项通过 |

### Linux 原生宿主专项复查

任务快照 postgres-oracle-native-1213。当前验证针对 linux-x64 的 Host.Api。测试使用 JIT Migrator 创建并播种空库，随后从 FULLNET_NATIVE_AOT_PUBLISH_DIR 加载原生可执行文件。测试按独立数据库或独立用户运行。默认原生包的新增用例为 PostgreSQL，Oracle 验证要求宿主和测试项目同时传入 -p:FullNetOracleNative=true。显式启用时应发现两个用例，不能以只发现 PostgreSQL 代替。Linux 需要 Docker、仓库根目录和测试项目的可移植构建输出。

```bash
set -e
work=$(mktemp -d) || exit 1
dotnet publish src/Hosts/Full.NET.Host.Api/Full.NET.Host.Api.csproj -c Release -r linux-x64 --self-contained true -p:FullNetPublishMode=NativeAot -p:RuntimeFrameworkVersion=11.0.0 -p:FullNetOracleNative=true -p:DebugType=None -p:UseArtifactsOutput=true -p:ArtifactsPath="$work/build" -o "$work/publish"
dotnet build tests/Full.NET.IntegrationTests -p:FullNetOracleNative=true -m:1
FULLNET_NATIVE_AOT_PUBLISH_DIR="$work/publish" dotnet tests/Full.NET.IntegrationTests/bin/Debug/net11.0/Full.NET.IntegrationTests.dll --filter 'FullyQualifiedName~NativeApiAdditionalDatabaseTests' --results-directory "$work/results" --progress off --output Detailed
```

work 为本次独占的系统临时目录，完成验收后应清理该目录。以上命令用于复现测试，正式发布仍按 ADR-0008 检查。启动、停止与日志检查由 NativeApiProcessHost 负责，禁止使用 JIT API 代替。

#### 实际结果

- 基线 main 466bfedd360ad02f8a7fc982537fec2cb85207a4，包含本次工作区改动。前两次尝试分别遇到 ILC 进程退出 139 和共享 NuGet 目录 I/O 错误。改用容器本地依赖缓存和临时构建目录。SDK 11.0.100、Release、linux-x64、自包含、RuntimeFrameworkVersion=11.0.0、FullNetOracleNative=true、DebugType=None，2 CPU、16 GiB。本机离线还原仅使用缓存依赖，未执行 NuGet 在线审计。
- Linux 原生可执行文件为 201458608 字节。构建容器和运行容器中的 SHA-256 都是 267834cbf024750e3405625900367dfb455ae1f3f32c49168b5931379334c024。运行容器使用 .NET 11.0.0 执行可移植测试程序集及 JIT Migrator，API 由原生子进程提供。
- NativeApiAdditionalDatabaseTests 的 PostgreSQL 与 Oracle 两例同批通过，0 失败、0 跳过，耗时 47.801 秒。验证连续登录、非空会话 UUID、用户和角色、租户及套餐、代码生成目录和预览、序列号、审计、租户切换、组织操作、就绪和正常停止。审计测试包括故意触发异常并验证对应审计记录。
- 对完整构建日志执行 scripts/testing/api-native-aot-publish-warnings.mjs 的 validatePublishWarnings，共有 14 条 IL 告警。其中 7 条已登记，7 条 Oracle 驱动告警被拒绝。正式发布检查仍未通过，默认原生包仍不含 Oracle 驱动。

用相同版本 ODP.NET 独立编译连接、执行查询及读取值的最小程序，设置 TrimmerSingleWarn=false 后，IL3050 涉及向量及游标 JSON 转换、通知和 TCPS 客户端证书处理。证书处理调用需要动态代码的 Enum.GetValues(Type)。裁剪警告还涉及 UDT、配置和读取器类型元数据。IL3000 指向 ProviderConfig.TraceConfigAndEnvParams 与 OracleUdt.GetAllReferencedAssemblies 的 Assembly.Location 调用。普通用户名和密码的主库测试不能证明上述动态路径可用。未扩大第三方告警白名单，外部报表的 TCPS 验证证据限于托管驱动。

未执行全量回归、生产发布、跨库搬迁、真实容灾恢复或容量压测。当前状态为 Capacity-not-verified。切流和上线仍需目标环境授权、可恢复备份和模块业务验收。
