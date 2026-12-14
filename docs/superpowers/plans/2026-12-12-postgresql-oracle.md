# PostgreSQL 与 Oracle 开发计划

2026-12-12 项目所有者授权在 SQL Server、MySQL 之外增加两种关系数据库。按 ADR-0002 保留模块化单体，单次部署选择一个数据库，API 和 Worker 不建表、不播种。遵循 ADR-0008、0015 的原生边界。起点为 main 466bfedd，任务快照 postgres-oracle-1212。

## 当前验收结论

四库集中复验已通过，结果见[四库定向集成验收](#四库定向集成验收)。PostgreSQL 17 与 Oracle Free 23 系列均可使用 JIT 宿主，已分别通过隔离环境的真实 CDC 切流和回退验证。启用 Oracle 驱动的 Linux 原生宿主已通过两种新库的登录和业务写入测试，Oracle 正式原生发布仍受 ODP.NET 的未登记警告限制。下文各批次结果对应各自的验收范围。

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

### Oracle CDC 源端延迟

Oracle 使用当前 PDB 的 SCN 时间映射估算源端延迟。源库名称与日志可恢复性检查通过后才读取延迟。SCN 时间映射过期时，延迟为未知，切流和回退继续独立判断日志可恢复性。[Oracle SCN_TO_TIMESTAMP](https://docs.oracle.com/en/database/oracle/oracle-database/19/sqlrf/SCN_TO_TIMESTAMP.html)

基线 main 0f11a5083，任务快照 postgres-oracle-remaining-1213。集成测试项目构建无警告和错误。真实 Oracle 与 PostgreSQL 的 AdditionalDatabaseProviderTests 共 5 项通过，耗时 1 分 29.530 秒。覆盖 Oracle 可计算的 SCN、未来 SCN、源库不匹配，以及两库完整部署、精简部署和重复迁移。未模拟超过 Oracle SCN 时间映射保留期限的日志。

### PostgreSQL CDC 源端延迟

任务快照 postgres-cdc-lag-1213。监控在已刷盘 WAL 中按 pgoutput 的普通 COMMIT 结束位置匹配捕获事务，再比较该事务和读取范围内最新已刷盘提交的时间。函数单次最多扫描 1 MiB，从同一 PostgreSQL 实例读取时间。[PostgreSQL 17 pg_walinspect](https://www.postgresql.org/docs/17/pgwalinspect.html) · [Debezium PostgreSQL 提交位点处理](https://github.com/debezium/debezium/blob/v3.4.3.Final/debezium-connector-postgres/src/main/java/io/debezium/connector/postgresql/PostgresStreamingChangeEventSource.java)

启用时由管理员配置提交时间跟踪、安装 SQL 脚本并向监控角色授权仅返回秒数的函数。无有效提交时间、位置不匹配、权限未配置或 WAL 超出读取范围时为未知。已刷盘 WAL 的可恢复性检查独立。详见[部署配置](../../../deploy/messaging/README.md#postgresql-源端延迟监控)。

真实 pgoutput 测试验证有积压、最新位点、非提交位点、未来位点、错误源库及最小函数权限。独立 SQL 探针在同一实例观测到旧位点约 1.10 秒和最新位点 0 秒。首次集成构建 0 警告、0 错误，PostgreSqlCdcTimeLagTests 与 AdditionalDatabaseProviderTests 共 6 项通过，0 失败、0 跳过。增加未安装函数与跨 WAL 段超预算断言后，重新构建并单独复验 PostgreSqlCdcTimeLagTests，1 项通过。正式连接器切流、回退及生产容量仍待验证。

### PostgreSQL 与 Oracle 外部报表全链路

任务快照 postgres-oracle-report-1213，基线 main 0f11a5083。复用报表发布版本的租户验收流程，以独立 SQL Server 主库分别访问 PostgreSQL 和 Oracle TLS 报表目标。连接使用测试 CA 签发并验证主机名的证书，两个目标均使用只读账号。Oracle 首次运行时 TCPS 监听器尚未注册 PDB 服务。将 TCP 与 TCPS 放在同一监听器、重新注册服务后复验通过。

同一批次通过 6 项，0 失败、0 跳过，耗时 1 分 23.393 秒，构建 0 警告、0 错误。两项使用真实 PostgreSQL 和 Oracle TLS 目标，其余四项使用相同隔离 SQL Server 目标复验四种主库。用例核对租户授权、参数化 schema 查询、Excel 任务和下载、撤权后禁止查询与下载。配置和复验入口见[外部报表授权](../../operations/reporting-external-database-access.md#外部-tls-数据源验收)。

### PostgreSQL 与 Oracle 数据库备份恢复

任务快照 postgres-oracle-backup-1213，基线 main 0f11a5083。PostgreSQL 17 使用 pg_dump 自定义格式，在同一个隔离实例的空目标库执行 pg_restore。Oracle Free 使用 Data Pump 导出应用 schema，通过 REMAP_SCHEMA 导入同一隔离 PDB 的空用户。两种路径均使用真实原生工具和临时转储文件。

AdditionalDatabaseBackupRestoreTests 两项通过，0 失败、0 跳过，总耗时 1 分 38.084 秒，构建 0 警告、0 错误。恢复后核对迁移摘要逐项一致、Migrator 执行 0 个脚本，以及带租户键的 Outbox 记录、二进制载荷、中文文本和 UTC 时间。更新恢复库后复查源库记录。

本轮验证数据库逻辑备份和恢复。生产备份调度、对象存储和密钥的联合恢复、外部回执对账、RPO/RTO 待部署环境验收。[应用恢复说明](../../operations/application-recovery.md#postgresql-与-oracle-数据库恢复)

### 应用联合恢复定向验收

任务快照 postgres-oracle-joint-recovery-1213，基线 main 0f11a5083。数据库恢复夹具统一接入四库的原生备份工具。PostgreSQL 和 Oracle 可在备份完成、恢复开始前演进源库状态，用来验证目标恢复点和源库隔离。

以数据库备份、独立恢复的本地文件、证书及 Data Protection Key Ring 启动隔离 API，核对数据库就绪、管理员登录、原文件元数据与字节、无权限账号被拒绝下载，以及原商户凭据可解密。模拟渠道在备份后确认原退款，恢复库随后按原商户退款编号对账，无重复提交，只产生一条退款成功事实，内容与源库一致。

两种新库的基础数据库恢复及四库应用联合恢复用例共通过 6 项，0 失败、0 跳过，耗时 4 分 34.577 秒，构建 0 警告、0 错误。本轮证据限隔离环境、本地文件和模拟支付渠道，生产对象存储、OIDC 签名密钥、备份后撤权、真实外部回执和目标 RPO/RTO 仍待部署验收。[应用恢复说明](../../operations/application-recovery.md#postgresql-与-oracle-数据库恢复)

### OIDC 签名与备份点后撤权

任务快照 postgres-oracle-identity-recovery-1213，基线 main 0f11a5083。使用 PostgreSQL 原生归档或 Oracle Data Pump 恢复真实 OIDC 数据。两个测试签名密钥从独立的加密 PKCS#8 文件重新导入，OIDC 对称加密配置由同一测试夹具提供。恢复宿主使用轮转前的启动配置，按备份中已提交的活动策略选择签名密钥。通过恢复后的 JWKS 验证旧 ID Token，另核对刷新后新访问令牌的签名标识和实际访问。

源应用在备份完成后通过在线会话管理入口撤销一个 OIDC 应用会话。隔离恢复端使用源端确认过的原会话 ID 重放同一操作，验证原访问令牌被拒绝、原刷新令牌返回 `invalid_grant`，且同一用户的另一客户端仍可访问和刷新。演练使用测试证据，生产仍须使用各自受控的签名材料与覆盖至故障时间的可信撤权来源。[应用恢复与回执复核](../../operations/application-recovery.md#联合演练回执复核)

PostgreSQL 和 Oracle 的定向集成测试通过 2 项，0 失败、0 跳过，耗时 1 分 44.009 秒。两库均验证缺少活动签名密钥时策略同步失败，构建 0 警告、0 错误。

### S3 兼容对象与数据库恢复

任务快照 postgres-oracle-s3-recovery-1213，基线 main 0f11a5083。使用独立的源、目标 MinIO 实例。经 Files HTTP 接口上传源对象后执行原生数据库备份，保存对象归档并核对记录的大小和 SHA-256，再在源环境提交另一份文件以标记备份点之后的数据。

隔离恢复端使用目标桶及本地默认上传 Provider。已恢复元数据的原 S3 对象缺失时，下载返回稳定的文件不存在错误，即使本地存储存在同键对象也如此。向目标桶恢复归档后，HTTP 下载字节与原对象一致，只有列表权限的账号仍无权下载，备份点之后的文件对象和元数据不在目标环境。[对象恢复约束](../../operations/files-local-storage.md#备份与恢复)

PostgreSQL 和 Oracle 的定向集成测试通过 2 项，0 失败、0 跳过，耗时 1 分 47.400 秒，构建 0 警告、0 错误。证据覆盖真实 MinIO，生产桶的版本、加密、访问策略和目标集群恢复时间仍须现场核对。

### 代码生成运行时四库验收

任务快照 postgres-oracle-parity-final-1213，基线 main 0f11a5083。采用生成的 CRUD 代码和真实数据库验收，覆盖主从原子写入、关联候选、组织隔离、树结构并发、版本冲突、软删除、可空唯一键、并发创建，以及小数、微秒 UTC 日期和布尔值的筛选与稳定分页。

Oracle 保留列名和投影别名在生成阶段报错。查询复用静态行物化器读取两种新库的自定义布尔字段、时间和其他类型，按提供程序处理 LIKE 转义。PostgreSQL 与 Oracle 在相同事务中显式锁住树守卫行，两个相反方向的并发移动只允许一个成功。生成的数据库结构测试草案现覆盖四库。[Oracle SQL 保留字](https://docs.oracle.com/en/database/oracle/oracle-database/26/sqlrf/Oracle-SQL-Reserved-Words.html)

四库生成运行时定向集成验收通过 38 项，0 失败、0 跳过。其中 PostgreSQL 和 Oracle 各通过 9 项，既有两库各通过 10 项。代码生成定向单元测试通过 96 项，静态行物化和跨库时间标量的定向架构检查通过 2 项。构建和默认 Host.Api Native AOT 分析均为 0 警告、0 错误。Oracle 的正式原生发布仍受下文第三方驱动告警限制。

### 报表导出切版发布预检与取证

任务快照 oracle-native-release-1213，基线 main 0f11a5083。将报表输出格式切版的发布预检、阻断项分页、任务证据和候选文件分页扩展到 PostgreSQL 与 Oracle。部署脚本调用独立的 .NET 查询工具，沿用证书校验和只读账号。探测要求可写 PostgreSQL 主库，或处于主库角色且以读写方式打开的 Oracle PDB。Oracle 探测可使用与应用 schema 分离的只读用户。[发布和取证说明](../../operations/reporting-output-cutover.md)

在执行了实际迁移的两库中验证阻断项去重、复合及文件游标、孤立文件、记录哈希、UTC 时间和就绪文件前缀。真实数据库定向测试 2 项通过，0 失败、0 跳过。用 Release 查询工具和独立只读账号通过两库的真实 TLS 连接，证书名称不符时均拒绝，Oracle 以只读方式重新打开同一测试 PDB 后返回只读阻断状态。发布脚本 84 项定向测试通过，其中四库的发布顺序使用 Helm 3.16.4 本地渲染三角色清单，确认新 API 保持暂停。门禁失败场景确认未调用 Helm 发布操作。实际 Kubernetes 发布仍需目标环境验收。

### PostgreSQL CDC 切流与回退

任务快照 postgres-oracle-cutover-1213，基线 main 0f11a5083。本轮复用业务 HTTP 切流用例并增加 PostgreSQL 17 的正式和影子连接器。首轮测试可以切流并消费业务事件，但应用写入暂停后，连接器位点停在围栏之前，尽管数据库心跳行仍在更新。原因是受控 Connector 的表过滤清单排除了心跳表。

受控 PostgreSQL 路由现在要求同时捕获事件表和固定的心跳表。Java 过滤器在 EventRouter 前丢弃心跳表原始记录，保留 Connect 心跳。控制面核对精确的表、过滤 Topic 和原固定单行更新 SQL。正式和影子连接器各用独立复制槽及 publication。[部署配置](../../../deploy/messaging/README.md#postgresql-和-oracle-的捕获配置)

使用真实 PostgreSQL、Kafka 4.1.2 和 Debezium 3.4.3.Final 完成 1 项全链路用例，0 失败、0 跳过，耗时 4 分 52.263 秒。验证 HTTP 切流、业务事件经 Kafka 与 Inbox 到达投影、暂停期间业务写入回滚、模拟审计失败后的连接器恢复、正常回退和轮询接续、终态重试。Java 过滤器测试通过，KafkaConnectorDeploymentContractTests 通过 28 项，编译无警告和错误。

### Oracle CDC 切流与回退

任务快照 oracle-cdc-cutover-1213，基线 main 0f11a5083。使用隔离的 Oracle Free 23 实例启用归档和补充日志，以两个独立的 Debezium LogMiner 连接器验证正式和影子路由。控制面核对心跳表、固定单行更新语句及原始心跳 Topic，Kafka 事件路由过滤心跳表记录。测试在业务写入前确认连接器已更新数据库心跳行。[部署配置](../../../deploy/messaging/README.md#postgresql-和-oracle-的捕获配置)

首次端到端测试在影子采集写入处发现 ODP.NET 对匿名 PL/SQL 批处理返回 -1。影子采集现在通过 PL/SQL 输出参数读取实际受影响的行数，使写入结果能在原事务中准确校验。

最终版本使用真实 Oracle、Kafka 4.1.2 和 Debezium 3.4.3.Final 完成 1 项全链路用例，0 失败、0 跳过，耗时 2 分 30.026 秒。覆盖权限和回退证据检查、原有轮询、影子采集、HTTP 切流、Kafka 与 Inbox 投递、围栏写入回滚、审计失败后的连接器恢复，以及正常回退后正式连接器暂停、轮询接续和终态幂等。相关 .NET 单元测试通过 34 项，Java 过滤器测试通过，构建 0 警告、0 错误。实际生产拓扑的切流、回退和容量仍待部署验收。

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

2026-12-13 再次核对发行版本。当前依赖 23.26.401 已是 NuGet 发布的最新 ODP.NET Core 23 系列版本，Oracle 的变更说明确认支持 .NET 11 运行时。Oracle 正式原生发布仍有上述裁剪和动态代码问题，当前发布范围使用 JIT。[NuGet 版本记录](https://www.nuget.org/packages/Oracle.ManagedDataAccess.Core) [Oracle 版本说明](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/release_changes.html)

未执行全量回归、生产发布、跨库搬迁、真实容灾恢复或容量压测。当前状态为 Capacity-not-verified。切流和上线仍需目标环境授权、可恢复备份和模块业务验收。

## 2026-12-14 验收记录：Oracle 选装 Native AOT 发布门禁与示例 Oracle 搜索收尾

详细证据见 [2026-12-14-oracle-native-aot-and-search.md](../../verification/2026-12-14-oracle-native-aot-and-search.md)，架构决策见 [ADR-0016](../../architecture/adr/ADR-0016-oracle-native-aot-opt-in-boundary.md)。

### 1. Oracle 正式 Native AOT 发布（选装门禁，失败关闭）

- 选装开关 `FullNetOracleNative` 走独立目录 `artifacts/native-aot/linux-x64-oracle/`，默认发布目录与零 ODP.NET 告警基线不受影响。
- 真实完整发布修正了登记键：包名 `Oracle.ManagedDataAccess.Core` ≠ 程序集文件名 `Oracle.ManagedDataAccess.dll`；5 条 IL3000 为 `ILC` 前缀行，门禁额外要求消息成员属于 ODP.NET。
- 同机两次真实发布对照：默认发布门禁 7 条、ELF 190,742,368 字节；选装发布门禁 **14 条（7 基线 + 7 ODP.NET：IL2104×1、IL3053×1、IL3000×5）**，输出标记 `[oracle-native opt-in]`，manifest 含 `fullNetOracleNative=true`，ELF 201,550,528 字节（+5.67%），SHA256 `038ec570…2f398`。
- 双向门禁经真实日志复核：默认门禁对选装日志精确拒绝 7 条 ODP.NET 告警；治理测试 `node --test tests/governance/native-aot-publish.test.mjs` 16/16 通过（含误用包名、非 Oracle 成员 IL3000、未知 IL3050 三个负向用例）。
- 原生冒烟：容器内以 `FULLNET_NATIVE_AOT_PUBLISH_DIR` 钉住选装产物，`NativeApiAdditionalDatabaseTests` PostgreSql/Oracle 两个 DataRow 2/2 通过（55.6 秒，用例发现数为 2，证明 Oracle 编译常量生效）。
- UDT、ODP.NET 跟踪、AQ/通知、Kerberos、TCPS 证书发现、云密钥库与向量 JSON 仍无 Native 证据；JIT 部署继续作为生产可用路径。

### 2. 企业申请示例 Oracle 搜索方括号转义

- 手写 `Features/Search/Endpoint.cs` 与 4 个已生成文件对齐主生成器 `Pattern(value, DatabaseProvider)`：始终转义 `~ % _`，仅 SqlServer 追加 `[` 转义。
- 新增 `AdditionalDatabaseEnterpriseRequestSearchTests`（PostgreSql/Oracle 真实 Testcontainers），覆盖手写搜索、生成器主单列表、明细 QueryService 三层；2/2 通过，连同访问矩阵测试共 10/10。
- 反向验证：还原旧逻辑后 Oracle 稳定复现 500（`OracleException`），PostgreSQL 仍通过；修复已还原。

### 3. 仍未关闭的事项

生产集群 CDC 切流/回退、备份调度、对象桶与密钥恢复、外部回执对账、RPO/RTO 与容量压测；全量回归与本批次未提交变更的提交；SQL Server/MySQL 存量数据跨库搬迁。状态维持 Capacity-not-verified。

回归中另发现一处与本轮无关的既有基线失败（`DiagnoseCommandTests` 401 例中 100 例，Production 诊断夹具缺 `Cache:RedisConnectionString` 与缓存静态校验冲突，专用 `DiagnoseCachingConfigurationTests` 34/34 通过佐证实现无病），需独立排期修复，详见验证文档第三章。
