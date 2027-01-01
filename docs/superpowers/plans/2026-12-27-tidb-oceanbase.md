# TiDB 与 OceanBase 数据库支持实施计划

**实施中，两库仅开放 JIT Migrator 验证，尚未开放业务运行。** 2026-12-27 用户要求为 Full.NET 增加 TiDB、OceanBase 支持并生成任务计划。本次按审查意见更新计划，修订快照为 `tidb-oceanbase-plan-review-update-1227`。编制基线为 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，工作区存在其他变更，初稿快照为 `tidb-oceanbase-plan-1227`。实施基线与编制基线相同，工作区快照为 `tidb-oceanbase-implementation-1227`。

## 1. 目标与决策范围

目标是让部署方可独立选择 TiDB 或 OceanBase 作为 Full.NET 主库，完成空库安装、增量升级、业务读写、后台处理和故障恢复。沿用 [ADR-0002](../../architecture/adr/ADR-0002-modular-monolith-evolution.md) 的模块化单体边界，每套部署只选一个逻辑主库，API、Worker、Migrator 使用同一提供程序。集群内的数据分布由数据库管理，应用不引入分片路由、跨库事务、双写或读写分离。

依据 [AGENTS.md](../../../AGENTS.md) 和[开发质量规则 §5、§11、§12](../../../rules/development-quality.md)，现有正式提供程序为 SQL Server、MySQL、PostgreSQL、Oracle。下表配置值仅在 JIT Migrator 的无播种路径生效。两库分别验收，一库的结果不能推定另一库可用。

| 项目 | TiDB | OceanBase |
| --- | --- | --- |
| 迁移用 `Database__Provider` | `TiDb` | `OceanBase` |
| 首期接入 | MySQL 协议，明确事务模式与隔离级别 | MySQL 兼容模式的业务租户，明确直连或经 ODP 的验证范围 |
| 优先试验 | 复用 MySqlConnector，验证跨 TiDB 节点的互斥、范围锁和冲突处理 | 复用 MySqlConnector，验证租户路由、代理会话、隔离级别和写冲突 |
| 首期交付目标 | JIT 主库及对应迁移、播种、就绪检查和 Worker | JIT 主库及对应迁移、播种、就绪检查和 Worker |

OceanBase 的数据库租户与 Full.NET 业务租户分属不同层次，所有业务租户过滤仍须执行。下表列出首期主库支持的边界。

| 能力 | 首期要求 |
| --- | --- |
| JIT API、Worker、Migrator 与官方模块 | 必须覆盖主库 SQL、事务、租户隔离、权限、Outbox 轮询、Jobs 和 Workflow |
| 交付工具与部署 | 必须覆盖完整与精简预设、迁移生成与恢复、播种、AppHost、Docker 和 Helm |
| 分布式运行 | 必须验证跨节点竞争、失去所有权、节点切换与恢复。单节点只能登记已验证的功能 |
| 外部数据源、外部报表连接、备份工具、CDC/Kafka、Native AOT | 独立验收，未开放的组合明确拒绝。使用主库的报表查询仍归入官方模块 |
| OceanBase Oracle 兼容模式、存量数据跨库搬迁 | 不纳入首期，不随主库支持自动开放 |

## 2. 实施任务与依赖

每库按 T1 → T2 → T3 → T4 → T5 → T6 推进。T7 的部署配置可从 T3 开始，交付前接入 T3 的启动校验、T4 的就绪检查和 T6 的事件限制。T8 集中验收 T2 至 T7。各阶段描述实现依赖和应交付的结果，不逐项触发独立验收。单库受阻时继续另一库与无冲突的共享工作。

### T1　确定目标版本和差异清单

- [ ] 逐库选定可部署的版本、发行版、镜像摘要、驱动版本和连接拓扑。为每库准备独立测试库及最小权限账号，记录字符集、排序规则、时区、隔离级别、SQL 模式、TLS 和节点数。示例只用占位值，凭据由 Secret 或本地机密提供。
- [ ] 用隔离库验证协议握手、参数绑定、事务、锁、DDL 和元数据。按 [TiDB 兼容性说明](https://docs.pingcap.com/zh/tidb/stable/mysql-compatibility/) 与[悲观事务说明](https://docs.pingcap.com/zh/tidb/stable/pessimistic-transaction/) 复现范围内并发插入，不能依赖 InnoDB 间隙锁。按 [OceanBase MySQL 模式事务隔离说明](https://www.oceanbase.com/docs/common-oceanbase-database-cn-1000000003382095) 对照读已提交与可重复读下的并发更新。实施时按选定版本复核文档，记录真实返回值、错误码和最终数据。
- [ ] 根据试验结果确定驱动、模式、迁移方式及最低支持版本。将正式提供程序范围变更、迁移演进和取舍写入待批准 ADR，同步[总体规格](../specs/2026-07-17-fullnet-architecture-design.md)相关摘要。未确认的长期决策保留为候选，现行四库基线继续有效。

### T2　统一提供程序、方言与能力选择

- [ ] 从 [DatabaseProvider.cs](../../../src/BuildingBlocks/Full.NET.Data.Abstractions/DatabaseProvider.cs) 追踪枚举、显式白名单、默认分支、SQL 选择、建库与运维入口。将实际调用分为可复用、需专用实现、未开放三类，逐项登记文件、验证用例及失败行为。双向排查非 SQL Server 默认走 MySQL、未列明提供程序默认走 SQL Server 的路径。
- [ ] 在现有数据边界分别表达数据库身份、连接驱动、基础方言和经过实测的能力。为分页、Upsert、锁、批量参数、多结果集和 DDL 分别选择实现。共享驱动不授予其他库的能力，未知值或无等价实现时明确拒绝。
- [x] 用 [订阅写入根锁](../../../src/Modules/Full.NET.Modules.Tenancy/Features/SubscriptionBilling/TenantSubscriptionWriteBoundary.cs) 和 [后台菜单查询](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostMenus/HostMenuQueryService.cs) 覆盖错误回落和遗漏分支。用选择器契约和真实库行为用例核对未登记语句仍失败关闭、已登记语句保留原作用域和锁语义。结果见 §3.18。

### T3　接入驱动、配置与宿主启动校验

- [x] 在 `Full.NET.Data.Abstractions` 的 `DatabaseProvider`、`DatabaseOptions` 增加独立标识与校验。复核 `Full.NET.Data.MySql/MySqlConnectionStringPolicy.cs`、`Full.NET.Data.Providers/RelationalProvider.cs` 和 `Full.NET.Data.Dapper/DbConnectionFactory.cs`。共享经验证的连接策略，保持真实提供程序身份，禁止未知值回落到现有库。迁移入口与配置拒绝证据见 §3.1、§3.3。
- [ ] 统一运行、迁移和 `SeedDbConnectionFactory` 的连接参数，限定迁移专属权限。检查连接池上限、会话重置、超时、取消、证书验证和脱敏。用错误引擎、错误模式、错误租户、权限不足和不可达地址验证失败路径，目标未确认前禁止写入。
- [ ] 对齐 [配置校验](../../../src/BuildingBlocks/Full.NET.Data.Dapper/ServiceCollectionExtensions.cs)、[UUID 启动校验](../../../src/BuildingBlocks/Full.NET.Data.Dapper/MySqlSchemaModeStartupValidator.cs) 与 T4 的就绪检查。验证实际引擎、版本、目标库、OceanBase 租户与兼容模式。分别测试错连原生 MySQL、同名库不同租户、连接池复用和代理重连。无法核实目标时阻止迁移、播种及业务写入。
- [ ] 两库运行连接显式要求 `Binary16`，拒绝冲突的驱动参数和非空但错误的契约值。API 接收请求及 Worker 首次领取前验证契约。Migrator 在确认目标后允许初始化专用空库，已有对象却缺少可信迁移记录时停止并诊断。

### T4　建立独立基线、增量迁移与恢复机制

- [ ] 检查 [DbUpMigrationRunner.cs](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/DbUpMigrationRunner.cs)、`ProviderBaseline.cs`、`ProviderBaselineScope.cs` 和 `DatabaseSchemaRequirements.cs`。建议两库分别冻结目标结构并维护有序增量。以 MySQL 当前终态核对表、列、约束、索引、生成列、默认值和基础数据，逐库处理差异。保留 SQL Server/MySQL 成对增量及 PostgreSQL/Oracle 既有基线。
- [ ] 更新 [编译期迁移清单](../../../src/BuildingBlocks/Full.NET.Data.Abstractions/Full.NET.Data.Abstractions.csproj)、[预设范围](../../../src/BuildingBlocks/Full.NET.Data.Abstractions/FrameworkManifestMigrationScope.cs) 与 DbUp 嵌入资源。每库显式选择基线、增量和专属修复，禁止套用 PostgreSQL 事务锁或默认追加其他库的修复脚本。用缺少资源和误引其他库修复脚本的样例验证 Migrator 与就绪探针均拒绝放行。确保新增增量不改变已安装的基线标识。
- [ ] 同步 [CRUD 迁移模板](../../../src/BuildingBlocks/Full.NET.Data.CodeGeneration/Generation/CrudMigrationTemplateGenerator.cs) 和 [迁移草稿生成器](../../../src/BuildingBlocks/Full.NET.Data.CodeGeneration/Schema/CatalogMigrationDraftGenerator.cs)。按模块归属登记六库同一结构变化的脚本或已核实的无变化理由。用新增模块与新增增量样例验证生成、裁剪及顺序，缺失脚本、重复编号、错误归属或资源未嵌入须使检查失败。
- [ ] 固定脚本顺序、摘要、预设范围与记账规则。验证完整预设和一个精简预设，检查裁剪模块不建表。对每库模拟并发迁移、DDL 已生效但未记账、回填中断、约束未完成和摘要不符。重跑应继续未完成步骤，结构冲突或摘要漂移应停止并报告，禁止直接补记成功或清库。
- [ ] 为迁移记录执行者、版本、步骤、脚本摘要及可关联的数据库任务信息。断线、超时或切主后先确认原 DDL 状态，再决定是否接管。TiDB 参考 [DDL 作业与中间状态](https://docs.pingcap.com/zh/tidb/stable/sql-statement-admin-show-ddl/)，OceanBase 按目标版本核实任务查询方式和最小权限。不能确认状态时停止自动重试并给出人工核对步骤。

| 中断场景 | 恢复验收条件 |
| --- | --- |
| 建索引中断开客户端、超时后任务仍运行 | 第二个 Migrator 只观察或限时等待，不重复提交，索引尚不可用时不得记账 |
| 原任务正在回滚、切主后状态未知 | 等待终态或停止并报告，确认回滚完成并复核实际结构后才允许重试 |
| DDL 已完成、进度未写入 | 核对对象定义、约束及数据后按断点收敛，摘要或结构不符时拒绝推进 |
| 两个 Migrator 同时恢复、旧持有者重新上线 | 仅当前持有者可推进步骤与记账，旧持有者不得提交后续 DDL |

- [ ] 由 Migrator 独占迁移与播种。验证 `SeedExecutionLease`、重复播种、生产仅允许 Baseline、API/Worker 不建表不播种。将 UUID 存储契约、脚本进度与 [就绪检查](../../../src/BuildingBlocks/Full.NET.Data.Dapper/Health/DatabaseSchemaHealthCheck.cs) 对齐。空库、缺增量和错误结构须拒绝就绪，完整安装后重跑执行零个新脚本。

### T5　适配官方模块 SQL、数据映射与事务

- [ ] 在 Dapper 与提供程序边界选择显式 SQL，核查 `DapperSqlExecutor`、`ProviderSql`、`ProviderUpsert`、`DataCommandExceptionMapper` 及模块持久化语句。逐库验证分页稳定排序、Upsert、唯一冲突、同值更新匹配行数、JSON、日期函数、多结果集和批量参数。禁止在 Handler 散落方言分支。
- [ ] 按 [ADR-0003](../../architecture/adr/ADR-0003-uuid-v7-primary-key-storage.md) 以应用生成的 UUID v7、C# `Guid` 和网络字节序 `BINARY(16)` 为目标，核对原始字节、主外键关联及往返。覆盖 UTC 微秒、非 UTC 会话、布尔、空值、金额精度、中文及大小写唯一性。
- [ ] 验证登录前 Host 查询、授权读写、越权拒绝和连接池复用。租户语句同时使用 `TenantRequired` 与 `CurrentTenantId`，执行器注入可信租户，真实过滤查询、更新与删除。用两个业务租户的同名记录断言互不可见、不可改，伪造租户参数失败。
- [ ] 验证命令事务提交、写入后异常、取消、死锁、锁等待和断线。业务记录与 Outbox 同事务提交或回滚。仅对确认可重试且幂等的操作做有界退避，重试时重新验证业务前置条件。提交结果不明时先按幂等键对账，禁止盲目重放。
- [ ] 按 T2 清单核对官方模块主库路径。按实际变更选择登录与菜单、订阅并发写入、主库报表分页、代码生成等代表用例。每类差异留下 SQL 选择、真实参数、结果和错误映射证据，未覆盖的必需路径列为缺口。

### T6　实现跨节点互斥、后台恢复与事件限制

- [ ] 追踪 `DapperDatabaseSessionLock`、`SeedExecutionLease`、`DapperOutboxStore`、`OutboxSql`、`JobSql` 与 Workflow 恢复路径。通过不同节点或代理连接竞争同一资源，检验 `GET_LOCK`、持有者校验、释放和 `FOR UPDATE SKIP LOCKED` 的实际效果。语法成功仍需验证互斥和进度。
- [ ] 按下表为未满足语义的操作实现替代方案。租约以数据库时间判定到期，按资源保存持有者与单调递增版本。续租、完成和受保护写入校验当前持有者、版本与有效期，更新零行即停止。无法原子校验的操作单独核实原任务状态，禁止仅凭租约超时重复执行。

| 场景 | 实现与验收要求 |
| --- | --- |
| 迁移、播种、代码生成 | 迁移沿用 T4 的任务核对与独占恢复。播种按唯一键幂等。代码生成在提交产物时原子校验所有权或版本，过期执行者不得覆盖新结果 |
| Outbox 与 Jobs | 跳锁不可用时按稳定顺序限量选取、条件认领并复核行数。两个 Worker 竞争时每条记录只有一个有效持有者，锁定首条不能永久阻塞后续记录 |
| Workflow 与业务唯一性 | 按状态和版本条件推进，重领后拒绝旧版本提交。并发创建以唯一约束和事务内冲突处理保证唯一，禁止依赖范围空读 |
| 不可回滚的外部副作用 | 在业务事务外按稳定幂等键执行。响应丢失先对账，验证旧执行者恢复和消息重放不会重复生效 |

- [ ] 在隔离集群模拟双 Worker 竞争、连接中断、节点切换、领取后崩溃及过期重领。断言同一时刻仅一个有效持有者、未完成工作可恢复、重复投递无重复业务副作用、毒消息可隔离。按 [ADR-0006](../../architecture/adr/ADR-0006-transactional-outbox-cdc-kafka-event-delivery.md) 保持事务 Outbox 与至少一次语义，禁止直接复用 MySQL Binlog 切流配置。
- [x] 首期仅允许 `LegacyPolling`。在 [Worker 模式校验](../../../src/Hosts/Full.NET.Host.Worker/MessagingWorkerOptions.cs)、切流入口和 [Outbox 写入路由](../../../src/BuildingBlocks/Full.NET.Data.Dapper/Outbox/DapperRoutedOutboxWriter.cs) 按真实提供程序限制能力。拒绝 `ShadowCdc`、`HybridKafka`、CDC 监控及不支持的事件流所有权。分别注入错误启动配置和运行中所有权变化，断言启动失败或当次业务事务回滚，禁止静默改道、漏发和双发。验证范围见 §3.10。

### T7　交付部署配置、权限隔离与运维说明

- [x] 更新 [AppHost](../../../src/Hosts/Full.NET.AppHost/Program.cs)、[Docker 构建](../../../eng/docker/Dockerfile)、[Helm 配置约束](../../../deploy/helm/fullnet/values.schema.json) 与样例。区分 AppHost 的 `ConnectionStrings__fullnet` 和 Helm 的 `Database__ConnectionString`，验证配置优先级、实际目标、JIT 镜像与迁移先后顺序。部署模板和宿主均须拒绝未开放组合。当前无播种 JIT 迁移入口的验证记录见 §3.11。
- [ ] 为 [Migrator](../../../deploy/helm/fullnet/templates/migrator-job.yaml) 提供独立的迁移账号和 Secret 引用，[API](../../../deploy/helm/fullnet/templates/api-deployment.yaml) 与 [Worker](../../../deploy/helm/fullnet/templates/worker-deployment.yaml) 仅获取所需运行权限。检查渲染结果与真实授权，运行账号可正常读写但执行 DDL 被拒绝，迁移凭据不得注入运行宿主。
- [ ] 记录最小权限、证书、连接池总预算、故障诊断、恢复步骤与已验证拓扑。按提供程序区分低基数遥测，日志和指标不得泄露连接串、凭据或业务租户标识。

### T8　集中验收与分库交付

T1 的最小试验用于确定方案。T2 至 T7 按关联功能集中实现和编写测试，再统一执行以下聚焦验证。参考 [AdditionalDatabaseFixture.cs](../../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseFixture.cs) 与 [AdditionalDatabaseProviderTests.cs](../../../tests/Full.NET.IntegrationTests/Data/AdditionalDatabaseProviderTests.cs)，为两库分别提供真实环境、身份断言与用例过滤器，避免复用现有库的测试结果。
- [ ] 按[性能规则](../../../rules/performance-engineering.md)核对直接受影响 SQL 的执行计划与边界。按变更范围检查 UUID v7 顺序写入及二级索引写放大、热点租户、跨分区 JOIN 与排序、大事务及批量上限、Outbox 空轮询与积压、连接池等待和跨节点往返。记录数据量、分布、拓扑、执行计划及实测结果，未实测不作容量承诺。
- [ ] 按[测试矩阵](../../../eng/testing/test-matrix.json)登记直接相关用例，固定变更行为、测试方法及过滤器。复用同一源码的 Release 构建，记录各库版本、拓扑、提交与差异、命令、实际发现数、通过数、失败和跳过原因。仅运行本次变更及直接受影响边界，未经明确要求不跑全量。
- [ ] 按 [Native AOT 规则](../../../rules/native-aot.md) 核查 Host.Api 可达的静态参数、物化器、驱动和 DI 注册。对受影响的现有原生路径做聚焦验证。新增原生支持需先更新相应 ADR，再以目标平台实际发布和外部进程用例为证，分角色记录。
- [ ] 逐库更新安装、配置、升级、故障恢复、限制说明和能力矩阵。获批且验收通过后同步受影响的规则、规格和开发入口。单节点结果只证明对应功能，未验证多节点恢复时不得宣称高可用，容量保持 `Capacity-not-verified`。

## 3. 分库验收记录

| 必验范围 | 通过条件 | TiDB | OceanBase |
| --- | --- | --- | --- |
| T1–T3 身份与方言 | 实际版本及拓扑可追溯，错误目标、错误模式、未知方言及 UUID 不符均被阻止 | 误连拦截通过 | 误连拦截通过 |
| T4 安装与演进 | 完整与精简预设、生成增量、DDL 中断恢复、并发接管、重复播种及就绪检查通过 | 至 418 的完整安装、385、387 和 412 升级、表定义漂移拦截及步骤间恢复通过 | 至 418 的完整安装、385、387 和 412 升级、表定义漂移拦截及步骤间恢复通过 |
| T5 业务与数据 | 官方模块差异逐项闭合，权限与跨租户拒绝、映射、并发和事务回滚有真实证据 | 日程、Outbox、菜单分页、订阅根锁、通知投递与配置分页、汇总、配额台账、公告受众、站内信隔离、收件端点、身份邮件、撤回竞争、审批轮询、小程序订阅、配置批量更新与删除、字典、查询方案、平台用户与角色查询、角色成员、用户授权、角色数据范围、在线会话分页、认证事件查询、导出与清理、用户和成员选择、活动角色与工作流办理人选择、租户成员与本人邀请查询、平台注册方式分页、API 密钥、LDAP 和 OAuth 管理查询、OIDC 客户端、平台与本人授权、登出状态、协议存储查询、兑换、登出投递接管、保留清理、租户授权锁定、客户端重复播种、开放客户端列表、访问日志、每日配额、超级管理员审计、最后一名并发保护、账号挑战对账、组织用户单元投影、临时状态清理、平台租户、套餐与订阅查询、套餐报价、账单回执、订阅到期处理、配额预留指标标识修复与用量基线对账、文档查询与授权、预览领取和保留清理、Workflow 协作分页与授权复核、退回事实、延时和后台恢复、Auditing 分页与导出、保留清理和检查点、Organization 目录与隶属范围、领导权与汇报关系、注册意图恢复、Files 目录与分页、引用对账、Blob 回收和读取能力、Jobs 调度、执行领取、管理分页和 Worker 心跳、Reporting 管理分页、租户授权和导出领取、SerialNumbers 分页、并发取号、幂等和审批补偿、Webhooks 扇出、历史分页、续扫及重试、Regions 分页、树查询、导入及级联删除通过 | 日程、Outbox、菜单分页、订阅根锁、通知投递与配置分页、汇总、配额台账、公告受众、站内信隔离、收件端点、身份邮件、撤回竞争、审批轮询、小程序订阅、配置批量更新与删除、字典、查询方案、平台用户与角色查询、角色成员、用户授权、角色数据范围、在线会话分页、认证事件查询、导出与清理、用户和成员选择、活动角色与工作流办理人选择、租户成员与本人邀请查询、平台注册方式分页、API 密钥、LDAP 和 OAuth 管理查询、OIDC 客户端、平台与本人授权、登出状态、协议存储查询、兑换、登出投递接管、保留清理、租户授权锁定、客户端重复播种、开放客户端列表、访问日志、每日配额、超级管理员审计、最后一名并发保护、账号挑战对账、组织用户单元投影、临时状态清理、平台租户、套餐与订阅查询、套餐报价、账单回执、订阅到期处理、配额预留指标标识修复与用量基线对账、文档查询与授权、预览领取和保留清理、Workflow 协作分页与授权复核、退回事实、延时和后台恢复、Auditing 分页与导出、保留清理和检查点、Organization 目录与隶属范围、领导权与汇报关系、注册意图恢复、Files 目录与分页、引用对账、Blob 回收和读取能力、Jobs 调度、执行领取、管理分页和 Worker 心跳、Reporting 管理分页、租户授权和导出领取、SerialNumbers 分页、并发取号、幂等和审批补偿、Webhooks 扇出、历史分页、续扫及重试、Regions 分页、树查询、导入及级联删除通过 |
| T6 集群与事件 | 跨节点竞争、切换、过期重领、旧持有者拒绝和 CDC 误配置阻断通过 | 双 SQL 节点竞争、Outbox 与 SMTP 停机接管通过 | 三副本 Outbox 与 SMTP 投递表主副本停机接管通过 |
| T7 部署与权限 | AppHost、Docker、Helm 的 JIT 部署可用，运行账号无迁移权限 | 迁移部署、受限账号及双 SQL 节点 TLS 轮换和显式切换通过 | 隔离迁移和临时驱动直连复验通过，现有正式依赖及已测 ODP 拓扑的 TLS 准入受阻 |
| T8 性能与回归 | 变化路径有执行计划、边界观测和受影响既有库的同场景结果 | 日程首屏与 Outbox 候选查询已诊断，其余待验 | 日程首屏与 Outbox 候选查询已诊断，其余待验 |

既有库已执行下列聚焦回归。改变数据行为时验证 SQL Server、MySQL 的对应场景，触及共享 SQL、基线或专有语句时追加受影响的 PostgreSQL、Oracle。共享结果可复用，任何一库均不能以其他库结果替代自身验证。

每库独立记录“已实现、待验收”“部分通过”或“首期通过”。仅当该库全部必验项及直接影响的既有库回归实际通过，才可登记首期通过。单库通过不等待另一库，未开放能力继续单列。正式支持状态还须与获批决策一致。

### 3.1　2026-12-27 至 28 日实施记录

[ADR-0017](../../architecture/adr/ADR-0017-tidb-oceanbase-main-databases.md) 已提议，待批准。以下为 Docker Linux 隔离环境和 MySqlConnector 2.6.1 的结果。连接限本机，未验收 TLS、生产最小权限或代理切换。

| 镜像 | SHA-256 | 拓扑 |
| --- | --- | --- |
| pingcap/tidb:v8.5.5 | `f2178ff6cd26f190c64a92cf867148ec6ee6fa31e214cc402bfbbb6bf5f70f26` | 单节点 unistore 和两个共享 TiKV 的 SQL 节点 |
| pingcap/pd:v8.5.5 | `a043b91dc9a0ad8d1c2a2aa8b84ea3f28c2399f9245683cc83d1603b5ee1df9c` | 单 PD |
| pingcap/tikv:v8.5.5 | `32addab3aadf4a094e566ee91e642931684974e49ea4bb79f293d7e01b933f4e` | 单 TiKV |
| quay.io/oceanbase/oceanbase-ce:4.3.5-lts | `31086a6900c21c479c2bcd942b6a28c53b17a51f4e9b9eb8eafcc596adfcd2e3` | 4.3.5.6，SLIM 单节点直连，MySQL 模式 test 租户 |

- 两库均验证了 Binary16 字节顺序、微秒时间、中文 JSON、匹配行计数、重复键 1062 与回滚。OceanBase 握手仅报 5.7.25，实测可通过 `effective_tenant_id()` 关联租户视图。TiDB 默认悲观事务、可重复读，OceanBase 默认读已提交、时区 +08:00。
- MySQL 8.0.46 空库通过 404 个脚本后导出结构。分库调整并将外键后置，试装均达到 347 张应用表、277 个外键、370 个 CHECK。后续候选基线验证见 §3.2。
- TiDB 默认可能忽略 CHECK，隔离实例开启 `tidb_enable_check_constraint` 后新表拒绝非法写入（3819），使用 `information_schema.TIDB_CHECK_CONSTRAINTS` 复核。试装调整了哈希列排序规则、导入任务到期默认值、字典作用域生成列和审计表达式。仅授 SELECT、INSERT 的账号更新被拒（8121），五张不可变版本表仍需逐表验收。
- OceanBase 的长审计约束报 1406，试装分成两个生成列后检查其逻辑或。工作流自引用复合外键报 1215，增加生成列 ParentInstanceId 后同实例写入成功，跨实例被拒（1452）。单表不可变触发器试验返回 1644，原值保留。
- 两库的范围内并发插入均成功。TiDB 两个 SQL 节点争用同一命名锁时第二个返回 0。队列首行被锁时，原 MySQL 领取查询在 TiDB 返回已锁行，OceanBase 返回空，MySQL 返回第二行。点查 NOWAIT 在两库分别报 3572、1205，同事务可继续锁定第二行。后续需验证限量扫描、旧持有者拒绝及节点切换。
- 已将菜单查询与订阅写入接入显式 SQL 选择，未知枚举拒绝。Outbox 更新重新检查租约、完成、死信与到期条件。MySQL、TiDB 和 OceanBase 的独立 SQL 试验均拒绝覆盖有效租约和重新领取已完成行。
- Release 聚焦验证使用 `dotnet <测试程序集> --filter <范围> --minimum-expected-tests <数量> --no-ansi --progress off`。SqlStatementSelectorTests 通过 5 项，SQL Server/MySQL 菜单、订阅续期、Outbox 通过 8 项，PostgreSQL/Oracle 初始安装与命令执行通过 2 项。
- 迁移与播种各自在原会话检查引擎，DbUp 显式限定目标库名。修复同实例记账表探测干扰后，过滤器 `FullyQualifiedName~MySqlProtocolEngineBoundaryTests|FullyQualifiedName~SeedExecutionInfrastructureTests` 通过 4 项，失败和跳过均为 0。两库误连时目标表数为 0，另验证上述协议读写与回滚。迁移测试发现 650 项，未全量执行。

### 3.2　2026-12-28 候选基线与预设裁剪（拆出 385 前的记录）

- [TiDb.sql](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/Baselines/TiDb.sql) 包含 643 条语句，LF 规范化后 SHA-256 为 `7E704E31949222B3276A9831905AC61782F070588EA1AB1BCD32F279173AF4BA`。测试仅在临时实例打开 CHECK，正式部署须预先核实该配置。
- [OceanBase.sql](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/Baselines/OceanBase.sql) 包含 648 条语句，LF 规范化后 SHA-256 为 `D00790D49273D06F000D9417B5386901DA39FE7D35BF1F6CD3DB8E21B8FA199A`。已验证 5 个不可变版本触发器存在。
- 两库各含 347 张表、277 个外键、370 个 CHECK 和 19 条初始数据语句。初始数据参考 PostgreSQL 既有基线，补充 383、385 迁移的技术行。精简集仅选择 009、383、385，实测恰有 3 张表，UUID 模式、文档写入保护行和区域树版本值均符合预期。
- Release 过滤器 `FullyQualifiedName~MySqlProtocolEngineBoundaryTests` 通过 2 项，耗时 3 分 23 秒。共享裁剪逻辑回归 `FullyQualifiedName~Bootstrap_and_execute_application_commands&Name~False,True` 在 PostgreSQL、Oracle 通过 2 项。两次均无失败或跳过。
- 测试直接执行嵌入资源。尚需核对全部初始数据与 MySQL 终态、TiDB 不可变性权限及约束负例，接入正式 Migrator 的目标校验、记账、增量和断点恢复后再冻结。上述摘要仅标识早期试验输入，当前资源见 §3.3。

### 3.3　2026-12-28 JIT Migrator 接入

仅限隔离验证库。配置 `Database__Provider=TiDb` 或 `Database__Provider=OceanBase`，`Database__MySqlGuidStorageMode=Binary16`，通过机密注入 `Database__ConnectionString` 并指定独立数据库。TiDB 8.5.5 要求管理员预先启用 CHECK。OceanBase CE 4.3.5.6 要求额外配置 `Database__OceanBaseTenant`，实际租户由同一会话查询并比对，禁止系统租户。运行 JIT Migrator 时不传播种参数。API、Worker 和外部数据源仍拒绝这两种提供程序。

| LF 规范化资源 | 步骤数 | SHA-256 |
| --- | --- | --- |
| TiDb 基线 | 641 | `4635C522E6055932D90E6DDC94FE7AFECE67BED2508D0F59888230A2701D3A52` |
| OceanBase 基线（含 §3.6 锁定过程） | 647 | `6A63574A051C406CE6F440B4D5DDD28293E48BD0CD572ED0E70BC8E3DBB30EEA` |
| 两库各自的 385_RegionsTreeRevision.sql | 2 | `E08A039BF41C45FC87F5F937238B33EF2F7797661DB9D7CC85E7955166C984A4` |

[迁移执行器](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/DistributedBaseline.cs) 在首条 DDL 前核对目标、资源和预设。脚本按基线、增量顺序写入 `SchemaVersions`，以脚本序号、摘要、完成步数、执行者条件更新。预设摘要排除独立增量，新增 385 不重新执行基线。

- 从已确认的步骤间断点恢复时，先核对表集合和历史摘要，再执行剩余语句。完成后重跑返回零脚本。
- 若执行者字段非空，停止自动重放。先核对正在运行的 Migrator、数据库 DDL 任务、实际对象定义及数据，保留脚本序号、摘要、完成步数、执行者和时间戳。状态不明时不得清空执行者、补账或重建数据库。本阶段仅核对表集合，后续定义检查见 §3.4。
- 尚未完成数据库任务关联、跨节点接管、在途 DDL 自动恢复、TiDB 版本表不可变性及运行时就绪探针验收。两库均未达到正式主库交付条件。

本轮 Release 聚焦验收在原工作区执行，基线提交未变。以下均为独立筛选的测试，无失败或跳过。

- 单元测试 29 项通过，覆盖 `MigratorWorkflowTests`、`DapperServiceRegistrationTests`、`DatabaseSchemaRequirementsTests`、`DatabaseCapacityOptionsValidatorTests` 和 `SqlStatementSelectorTests`。独立 JIT Migrator 进程使用两种提供程序加 `--seed baseline` 均返回退出码 1 和 `migrator.seed.unsupported_provider`。
- 集成测试 6 项通过，耗时 3 分 45 秒。过滤器为 `FullyQualifiedName~MySqlProtocolEngineBoundaryTests|FullyQualifiedName~SeedExecutionInfrastructureTests|(FullyQualifiedName~Bootstrap_and_execute_application_commands&Name~False,True)`。SQL Server 与 MySQL 验证迁移、播种租约及审计，PostgreSQL 与 Oracle 验证预设。
- TiDB 和 OceanBase 使用正式迁移执行器验证空库安装、错误引擎拒绝、精简预设从 009 与 383 追加 385、重复运行零执行、模拟 385 建表后恢复初始行、未登记对象拒绝、执行权占用拒绝及摘要漂移拒绝。OceanBase 另测错误数据库租户拒绝。每库完整安装为 347 张应用表加 1 张迁移记账表。断点由测试库重建状态模拟，尚未做强制断线或节点切换。

### 3.4　2026-12-28 恢复前的结构检查和就绪探针

- 两库的候选记账表新增 `DefinitionHashes`。建表或修改表后读取同一会话的 `SHOW CREATE TABLE`，将定义摘要与完成步数一并写入。恢复、升级和重跑时比对每张表最后一次成功记账的定义。定义文本变化会阻止继续，即使变化可能只来自数据库输出格式。该检查不覆盖独立触发器定义、数据行或尚未确认的 DDL。
- 上表 §3.3 中的 SHA-256 标识整个 SQL 文件。当前 `ScriptHash` 由预设选中的各步骤摘要按顺序拼接后再计算。两者用途不同。早期验证库的记账格式不能直接复用，不得手工补账。
- 在仓库根运行 `node eng/distributed-schema-steps.mjs` 刷新两库的步骤清单，使用 `node eng/distributed-schema-steps.mjs --check` 检查。探针程序集只携带步骤摘要与归属，Migrator 在建立连接前复算所选 SQL 的摘要和步数。
- `database-connectivity` 仅验证连接。`database-schema-contract` 在同一会话核对目标引擎、版本、数据库、TiDB CHECK 开关或 OceanBase 租户与模式，以及 Binary16 契约和有序记账结果。缺少脚本、脚本顺序错误、摘要不符、未完成或执行者未释放都会阻止就绪。探针不逐表扫描结构，完整表定义比对在迁移阶段执行。验证期仅通过迁移宿主的服务注册测试探针，业务入口仍关闭。

Release 聚焦验证使用 `FullyQualifiedName~MySqlProtocolEngineBoundaryTests`，2 项通过，无失败或跳过。两库的连通性检查在空库保持健康，契约检查在空库、缺少 385、未完成、执行权占用或脚本摘要漂移时均不健康，安装和恢复完成后健康。精简库在 385 建表断点插入额外列，Migrator 在写入初始行前停止，移除额外列后成功恢复。TiDB 整项用时 1 分 07 秒，OceanBase 9 分 24 秒，后者接近单用例 10 分钟上限。用时含容器启动、精简与完整安装、故障模拟和重跑，不能推断部署耗时。

既有库回归使用 `Bootstrap_and_execute_application_commands&Name~False,False` 对应的 PostgreSQL、Oracle 两项用例，以及 SQL Server、MySQL 的 `Missing_migration_blocks_readiness_and_payment_identity_is_unique`。后两项首次运行在就绪断言后的文件引用更新处缺少参数，已按现行 SQL 补齐测试的 ClaimKey 与 FileId，原断言保留，重跑均通过。本轮六库共 6 个不同用例最终通过，无跳过。Release 构建和步骤清单检查通过。

### 3.5　2026-12-28 日程与 Outbox 事务验证

- [业务集成用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Calendar.cs) 使用 001、009、094、132 精简迁移和独立运行账号。测试在迁移验证模式下通过 DI 调用日历管理、查询、Dapper 命令事务和 MemoryPack Outbox。API、Worker、正式播种及 CDC 切流仍关闭。
- 每次租用连接先核对实际目标、Binary16 和预设迁移完成情况，要求连接池重置会话，设定 UTC 与外键校验。TiDB 显式设置悲观事务。已开启事务复用已校验的会话。服务实例在第一次业务访问时固定预设，变更预设应重新部署。
- 使用单连接池和两个独立租户作用域，同一用户创建同名日程，验证中文、UTC 微秒、空值、分页、版本冲突及跨租户读写删除拒绝。查询参数伪造 TenantId 无法覆盖可信租户，租户上下文不能执行 Host 写入。模拟写入日程和事件后抛错，两者均回滚，成功路径各提交一条。记账表恢复到在途状态后再次读取被拒绝。
- 已登记的传统事件流在生产者事务内按消息类型和版本执行 FOR UPDATE，拒绝影子和 CDC 所有权。独立命名锁及绑定事务的命名锁仍禁止。该用例没有验证 Worker 领取、并发切流或分布式锁接管。
- 两库的隔离测试账号仅对验证库授予查询权限、日程表增删改和 Outbox 表插入权限。OceanBase 另需对 `oceanbase.DBA_OB_TENANTS` 授予 SELECT，缺失时实测在写入前拒绝。仅对所有权表的 UpdatedAtUtc 列授权 UPDATE 仍被拒绝，测试库改为对 `fn_messaging_stream_ownership` 整表授予 UPDATE 后才通过锁定查询。该权限可修改所有权，尚未通过生产最小权限审查，不可直接照搬。逐次租用连接的核验开销尚未测量。
- Release 测试 `Distributed_calendar_and_outbox` 在两库通过。DbSession、连接策略、遥测、取消、会话锁和事件所有权相关单元测试通过 111 项。全局 SQL 登记检查 `Production_global_sql_statements_are_exactly_cataloged` 通过 1 项。SQL Server 和 MySQL 的 `Personal_schedule_lifecycle_with_` 日程回归各通过 1 项，PostgreSQL 和 Oracle 的 `Bootstrap_and_execute_application_commands` 非中断完整安装与命令执行回归各通过 1 项。共享工作区重新构建后两库业务测试重跑通过，迁移分组发现 652 项，与矩阵一致。未运行全量。

### 3.6 T5 事件流锁定权限与锁生命周期

- §3.5 的 OceanBase 整表 UPDATE 临时授权已移除。候选基线按 `094_MessagingStreamOwnership.sql` 归属部署单条静态查询过程 `fn_messaging_lock_producer`。业务账号仅需为该过程增加 EXECUTE 权限。消息类型按所有权表列的排序规则比较，版本参数参与主键定位。TiDB 继续直接使用 FOR UPDATE。
- OceanBase 使用 SQL SECURITY DEFINER，部署时须保留可信定义者及其锁定读取权限，业务账号不得管理例程或修改所有权。迁移重跑核对 SHOW CREATE PROCEDURE 摘要。旧候选基线摘要不匹配时停止，使用独立空库重新验证，不手工改账。
- Release 精简预设实测两库各通过 1 项。OceanBase 业务账号直接修改所有权被拒绝（1142），仍能提交和回滚日程与 Outbox。独立会话在两种事务结束前使用 NOWAIT 竞争同一行均失败（TiDB 3572、OceanBase 1205），结束后均能取得行锁。OceanBase 重跑零执行，替换过程后重跑被拒绝。
- 常规 Release 构建后，§3.5 所列单元测试 111 项、全局 SQL 登记检查 1 项复验通过。步骤清单检查通过。未运行全量测试。
- 仅覆盖单节点和已登记的传统事件流。测试使用隔离库迁移账号创建过程，生产定义者生命周期、跨节点切流、Worker 领取及运行期过程漂移检测尚未验收。

### 3.7 T6 传统 Outbox 领取与恢复

- [分布式领取实现](../../../src/BuildingBlocks/Full.NET.Data.Dapper/Outbox/DapperOutboxStore.Distributed.cs) 仅供 Host 作用域。按发生时间和主键排序，每轮读取两倍批量的候选，至少扫描 16 个位置、最多 1024 个。候选快照不代表所有权。逐条按主键 FOR UPDATE NOWAIT，仅跳过 TiDB 3572 或 OceanBase 1205 对应的点锁冲突。其他异常回滚。
- 在同一事务内复核到期条件，更新 LockId、递增 Attempts 并核对受影响行数和读回主键集合。续租和终态操作先锁定当前令牌持有的行，再按数据库 UTC 时间复核有效期。已完成行不参与续租。现有接口按消息主键和每次新生成的 LockId 校验，未引入独立的版本参数。
- [真实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Outbox.cs) 复用 §3.5 的精简库，通过两个独立服务作用域调用 IOutboxStore。锁住首行后可领取第二行，两个连接竞争同一消息只有一个成功。模拟数据库租约过期，旧令牌续租和确认失败，重领后拒绝旧令牌修改重试及死信状态。新令牌可安排重试，到期重领后可标记死信。
- Worker 测试账号仅可读取迁移记账表和 UUID 契约表、查询和更新 Outbox，OceanBase 另授权查询租户视图。相同时间的两条消息按主键排序领取，首条完成后批量续租仅延长尾条。Release 下两库 `Distributed_calendar_and_outbox` 各通过 1 项。SQL Server 与 MySQL 的 `outbox_lease_prevents_duplicate_success_and_recovers_after_expiry` 和 `outbox_active_renewal_protects_batch_tail` 共 4 项通过。共 6 项，无跳过，未运行全量。
- 本批只验证单节点存储层。尚未验证整个扫描窗口持续被锁时的进度、跨节点故障、真实进程崩溃、消费者幂等、外部副作用和吞吐。未开放 Worker 启动、CDC 切流、积压统计和清理。

### 3.8 T6 SQL 节点停机与连接中断

- [TiDB 双节点用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.TiDbCluster.cs) 采用 §3.1 固定摘要镜像，在专用 Docker 网络启动 1 个 PD、1 个 TiKV 和 2 个 SQL 节点，仅向本机映射 SQL 端口。通过 001、009 精简基线建库，两个独立服务提供程序使用受限账号直连不同端口，不复用连接池。
- Release 用例 `TiDb_outbox_recovers_after_sql_node_stop` 通过。并发领取同一条消息仅返回一份信封，停止获胜节点后，存活节点在租约有效期内无法领取。数据库时钟推进至 30 秒租约到期后重领原主键，令牌改变，Attempts 为 2。旧持有者经存活节点重连，续租和确认均被拒绝，新持有者完成后无法再次领取。
- [提交前断连用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Outbox.cs) 在一次性容器中通过外层事务暂停提交，独立会话确认未提交消息不能被抢占，再断开本用例的数据库连接，确认原连接已失效。独立会话检查 Attempts 为 0 且无持有令牌和截止时间。重领时要求仍为首次尝试、使用新令牌且旧令牌无法确认。
- TiDB unistore 试验中，未提交的变更对其他会话不可见，但首轮 20 秒内仍无法重新取得消息。测试允许每秒重试一次，观察上限 90 秒，短于原 120 秒租期。该上限仅用于测试，不是生产恢复时间承诺。未修改运行时重试策略。
- 共享输出受并行 AOT 分析影响，使用独立的常规 Release 日历与 Dapper 构建产物复验。两库 `Distributed_calendar_and_outbox` 和 TiDB 双节点用例共 3 项通过，无跳过。迁移分组仅做发现，计数由 652 增至 653，已同步测试矩阵。未运行全量。
- 单 PD、单 TiKV 不提供存储或控制面容灾证据。断连测试与 SQL 节点停机测试分开执行，未覆盖网络分区、提交响应丢失、代理自动切换、OceanBase 多节点或真实 Worker 进程故障。

### 3.9 T6 OceanBase 三副本停机验证

- [OceanBase 集群用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.OceanBaseCluster.cs) 使用 §3.1 的同一 CE 镜像，独立网络中运行三个 observer，分别属于 z1、z2、z3。每个容器最多 4 核、7 GiB 内存，配置 6 GiB 实例内存、2 GiB 数据文件和 10 GiB 日志盘。预留三份数据、日志及容器开销。仅向本机映射 SQL 端口，不启动 SSH。管理员仅用于一次性集群建库、授权和检查副本，领取使用受限账号。
- 冷启动试验中，系统流已同步时立即创建租户仍出现 4672。建池后预热一分钟，核对三个区的资源单元和系统日志流，再一次性创建三副本 MySQL 租户。建租户前已分配内存不包含该租户，不能据此判断建池失败。预热时间仅用于当前测试环境。
- 使用 001、009 精简预设。以 `oceanbase.DBA_OB_TABLE_LOCATIONS` 核实 Outbox 表有三个不同节点上的完整副本，读取实际主副本位置，领取后再次检查位置再停止该节点。两个存活节点分别连接，不通过连接池或代理切换。测试不修改租约截止时间。
- 切主时观察到连接超时及 RPC 通信失败。测试最多等待 40 秒，仅轮询只读副本位置，要求两个存活节点连续两次报告同一个新主。未给领取、续租或完成写入添加自动重试。租约有效期内两节点均无法提前领取。60 秒租约自然到期后并发领取只返回一个信封，消息主键不变，Attempts 为 2，令牌已更换。旧令牌续租和确认均被拒绝，新令牌可完成消息。
- Release 聚焦测试 `OceanBase_outbox_recovers_after_table_leader_stop` 通过。共用集群建库逻辑后，TiDB 的 `TiDb_outbox_recovers_after_sql_node_stop` 回归通过。迁移分组发现 654 项，已同步测试矩阵，未运行全量。
- 当前证据限于单机 Docker 的存储层测试，不覆盖跨宿主机网络分区、故障节点重新加入、真实 Worker 进程、消费者幂等、提交响应丢失或生产恢复时限。API、Worker 和 CDC 切流仍未开放。

### 3.10 T6 CDC 配置与写入限制

- Worker 按绑定后的主库提供程序校验消息选项。TiDB 和 OceanBase 仅允许 LegacyPolling，拒绝 ShadowCdc、HybridKafka，以及开启 Kafka 消费、影子比对、影子采集、CDC 监控和切流。Dapper 独立校验影子采集。切流命令和交付状态查询共用提供程序判断，配置开关无法单独启用切流。
- 两种写入重载均在写入前核对锁内所有权、有效路由和目标流影子配置。真实库测试在同一服务实例中由独立管理员将已登记流依次改为 ShadowCdc 与 CdcKafka，分别调用有、无元数据的写入入口。每次被拒后业务日程与传统 Outbox 均无新增，恢复 LegacyPolling 后可以提交。
- Release 聚焦测试通过 63 项单元测试和 4 项集成测试，无跳过。集成测试包括两库的 `Distributed_calendar_and_outbox`，以及 SQL Server、MySQL 的 `pilot_stream_cutover_persists_ownership_and_revokes_legacy_worker`。未运行全量。
- Worker 启动配置由 `IAsyncStartupValidator` 验证，业务写入在受控迁移验证模式下执行。未启动两库的正式 Worker 或 API，未开放 CDC，未验证真实消费者重放、外部副作用或生产部署。

### 3.11 T7 迁移部署与账号隔离

- AppHost 通过 `ConnectionStrings:fullnet` 接入指定数据库，仅编排无播种 Migrator。Helm 验证组合仅渲染 Migrator Job，显式注入 Binary16、提供程序和数据库连接，OceanBase 还绑定预期业务租户。Job 使用单独的迁移 Secret，关闭 Kubernetes 自动重试。API 与 Worker 模板仅绑定运行连接，模板拒绝迁移 Secret 与运行连接或通用运行 Secret 同名。
- Release AppHost 构建通过。使用占位连接生成两库拓扑清单，均只有迁移项目和外部连接资源，无播种参数。检查同名直接连接配置不会进入子进程，OceanBase 系统租户被拒绝。构建保留 NuGet 审计，AppHost 将传递依赖 YamlDotNet 固定在修复版 18.1.2。[安全公告](https://github.com/advisories/GHSA-r5w3-c3gf-w53h)
- 使用 Helm 3.16.4 执行 42 项聚焦契约检查，覆盖配置、镜像摘要、Docker 和发布顺序，全部通过。TiDB、OceanBase 的 `Distributed_calendar_and_outbox` 各通过 1 项。生产者和轮询账号尝试改变 Outbox 表结构均被拒绝，原有业务读写、领取和完成操作仍通过。运维步骤见[应用升级说明](../../operations/application-upgrade.md#tidb-与-oceanbase-迁移验证)。
- 以独立迁移账号运行正式 JIT Migrator 进程，使用 001、009 精简预设验证两库。每库先验证播种请求失败且空库没有新增表，再执行迁移和重跑，迁移日志分别记录 1 和 0 个脚本，记账表的执行者字段为空。
- 使用 .NET SDK 11.0.100 构建 Dockerfile 的 Linux `migrator` 目标，确认入口为托管 DLL，运行用户 UID 1654。两库在隔离 Docker 网络通过播种前置拒绝、空库迁移及零执行重跑。使用同一镜像，在单节点 kind Kubernetes 1.34 的两个独立命名空间以生产角色配置安装 Helm Release。每库首个 Job 完成迁移，第二个 Job 记录零执行。两个版本均引用专用迁移 Secret 和只读预设，容器无播种参数，Job 重试上限为零。
- OceanBase 在一次复测的第二个 Job 报 `migrator.migration.failed`，宿主仅记录脱敏的 MySqlException，根因尚未确认。该 Job 退出且未自动重试。另起隔离集群和空库复验，两个修订均通过并输出专用迁移提示。工作区验收基线见快照 `tidb-oceanbase-deployment-1228`。
- 正式业务宿主启动、全模块授权及两库目标拓扑上的 TLS 仍待实测。kind 测试覆盖本地 Job 运行和 Secret 绑定，生产网络策略与集群恢复时限需在目标环境另行验证。

### 3.12 T7 迁移 TLS 与 TiDB 证书轮换

- 基线复用 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，批次快照为 `tidb-oceanbase-tls-1228`。使用固定镜像的单节点、临时 CA 和回环端口。迁移账号启用 `REQUIRE SSL`，连接设置 `VerifyFull`。
- TiDB 8.5.5 的真实 JIT Migrator 进程拒绝错误主机名、未知 CA 和明文，在三次拒绝后均核对库内仍无表。正确证书迁移及重跑分别执行 1 和 0 个脚本。在 Release 集成用例中以 `ALTER INSTANCE RELOAD TLS` 热加载不同 CA 和服务端证书，旧 CA 拒绝，新 CA 重跑零执行，迁移记账时间不变。聚焦用例 1 项通过，无跳过。迁移分组仅做发现，654 增至 655。
- OceanBase CE 4.3.5.6 的 OBClient 可通过受信证书连接，报告加密套件，同一迁移账号的明文登录被拒。OpenSSL 验证 TLS 1.2 和 1.3 握手成功。实际 JIT Migrator 与 DbUp 用例使用 MySqlConnector 2.6.1 仍在获取连接时失败。服务端记录 SSL 请求后的登录能力校验错误，限制为 TLS 1.2 后仍重现。由于正确证书的应用连接也失败，错误证书的失败结果不能作为 OceanBase 应用证书校验通过的证据。
- 本批次未覆盖 OceanBase ODP 或跨节点证书轮换。后续 ODP 结果见 §3.13。运维范围见[应用升级说明](../../operations/application-upgrade.md#tidb-与-oceanbase-迁移验证)。

### 3.13 T7 OceanBase ODP 两段 TLS 验证

- 批次快照为 `oceanbase-odp-tls-1228`。ODP 采用 CE 4.3.5.0-3 Linux amd64 镜像，摘要为 `sha256:d6f1243d7f52b88ef068516ee9b581accb13b994e5f8885ab05094df4e570cb6`。OceanBase 继续使用 §3.1 固定镜像。两容器共享独立的网络命名空间以匹配 SLIM 模式登记的回环地址，宿主仅映射代理端口到本机。
- 使用正式 JIT Migrator、MySqlConnector 2.6.1、独立迁移账号和 001、009 精简预设。应用使用 `VerifyFull` 连接 ODP，代理强制客户端 TLS。后端迁移账号要求代理客户端证书的指定颁发者和主体，且业务租户只允许本次代理的证书身份。错误主机名、错误 CA、明文和错误预期租户均在写入前退出，验证库表数仍为零。正常迁移和重跑分别执行 1 和 0 个脚本。
- 保持 ODP 服务端证书、ODP 信任 CA 和客户端配置相同，另起两个仅后端证书有差异的隔离环境。一组后端证书由独立且未加入代理信任的 CA 签发，一组由信任 CA 签发但名称与后端路由不符。两组通过 ODP 的只读查询均成功，业务库仍为空。这证明所验证配置未拒绝这两种后端证书，结果不足以通过生产准入。跨节点、代理切换与运行宿主仍待验证。[ODP 两段 TLS 文档](https://docs.oceanbase.com/oceanbase-database/full-link-ssl-configuration)

### 3.14 T7 OceanBase 直连登录兼容性

- 在同一隔离 Linux 实例使用官方 OBClient、MySqlConnector 2.6.1 和已验证 NuGet 存储库签名的 `OceanBase.ManagedDataAccess` 1.0.0。使用同一业务租户、要求 TLS 的受限账号以及含正确 DNS 名称的服务端证书。OBClient 校验证书后成功读取目标库和实际租户。两种 .NET 驱动使用 `VerifyFull` 均在登录阶段断开，限制为 TLS 1.2 后仍重现。应用依赖继续使用 MySqlConnector 2.6.1。[OceanBase .NET 示例](https://docs.oceanbase.com/oceanbase-database/connector-net-to-oceanbase-sample-mysql-compatible-mode)
- MySqlConnector 2.6.1 在 TLS 请求中设置 `CLIENT_SSL`，握手成功后的完整登录包没有保留该位。已发布的 3.1.0 在登录包构建处也没有传入该位，本次仅核对其源码。服务端在握手完成后检查该位，与 §3.12 的日志一致。[MySqlConnector 2.6.1 登录包源码](https://github.com/mysql-net/MySqlConnector/blob/2.6.1/src/MySqlConnector/Protocol/Payloads/HandshakeResponse41Payload.cs) · [MySqlConnector 3.1.0 登录包源码](https://github.com/mysql-net/MySqlConnector/blob/3.1.0/src/MySqlConnector/Protocol/Payloads/HandshakeResponse41Payload.cs)
- 从 2.6.1 的源码临时构建对照驱动，仅在底层 TLS 流已建立时将 `CLIENT_SSL` 保留在完整登录包里。沿用驱动原有证书校验和连接选项。Linux 只读探针使用同一连接参数，以正确证书成功读取库、租户和引擎，限定 TLS 1.2 后也成功。错误主机名和错误 CA 均返回认证异常，明文由数据库拒绝。对照结果确认本次直连兼容性问题出在完整登录包。
- 使用 Release JIT Migrator 的现有构建，在 Linux 容器内将对照程序集按文件只读挂载。沿用 001、009 精简预设和独立迁移账号。错误主机名、错误 CA、明文和错误预期租户均失败，每次核对目标库仍无表。正确连接首轮执行 1 个脚本，重跑执行 0 个。仓库源码和依赖未引入临时修补。用于交付的正式驱动仍需通过相同用例、直接受影响的既有库回归和目标拓扑的证书轮换。

### 3.15 T7 TiDB 双 SQL 节点 TLS 轮换和迁移切换

- 批次快照为 `tidb-dual-node-tls-1228`。复用 §3.8 的固定版本镜像，在专用 Docker 网络启动 1 个 PD、1 个 TiKV 与 2 个 TiDB 8.5.5 SQL 节点。每个 SQL 节点有独立证书和私钥，端口仅映射到宿主回环。使用 MySqlConnector 2.6.1、要求 TLS 的迁移账号和 001、009 精简预设。
- [轮换用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Tls.cs) 在错误主机名、错误 CA 和明文连接被拒后核对空库，首个节点执行 1 个脚本，另一个节点重跑执行 0 个。第一个节点换证后，两节点均接受包含新旧 CA 的信任文件，各自拒绝签发方不匹配的单 CA 文件。停掉第一个 SQL 节点后，显式切到第二个端口重跑仍为零执行。第二个节点换证后仅保留新 CA，旧 CA 被拒，重跑为零执行，迁移记账时间保持原值。
- Release 构建成功。运行 `TiDb_migration_authenticates_tls_and_survives_ca_rotation` 和复用该测试设施的 `TiDb_outbox_recovers_after_sql_node_stop`，发现两项，两项通过，无跳过。验证范围为从 Windows 测试进程直连 Linux 容器的 SQL 节点，生产代理、自动连接改道和 PD/TiKV 多副本切换仍待验证。轮换操作见[应用升级说明](../../operations/application-upgrade.md#tidb-与-oceanbase-迁移验证)。

### 3.16 T8 日程与 Outbox 执行计划

- 在 TiDB 8.5.5 单节点和 OceanBase CE 4.3.5.6 单业务租户中，从正式 Release JIT Migrator 创建精简结构，每库分别写入 10,000 条合成日程和 10,000 条 Outbox 记录，采集首次分页、存在积压和仅剩未来重试及未到期租约三组执行计划。
- 两库日程均使用用户和开始时间索引，Outbox 候选查询均使用待处理索引并对候选进行 Top-N 排序。有积压返回 64 个候选，标记可领取的 80 条后返回零条。
- SQL Server 与 MySQL 已完成同规模、同分布、同队列状态对照。MySQL 通过待处理索引领取，SQL Server 的原子领取沿发生时间聚集索引扫描，在无可领取记录时读取 10,000 行。四库数据分布、计划算子、行数口径及剩余验证见[执行计划记录](../../verification/2026-12-28-tidb-oceanbase-calendar-outbox-query-plans.md)。容量保持 `Capacity-not-verified`。

### 3.17 T4 流水号启用审批的增量

- 两库冻结基线的 `ck_fn_serialnumbers_approval_cmd_state` 只允许更新和停用。按目标引擎分别追加 [TiDB 387](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/TiDb/387_SerialRuleEnableApproval.sql) 和 [OceanBase 387](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/OceanBase/387_SerialRuleEnableApproval.sql)，先添加包含启用审批的新约束，再删除旧约束。两步使用现有执行权与进度记账。选入 387 的精简预设须包含 316 审批命令表，316 通过已有外键校验要求 039 流水号规则表。
- [升级用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.SerialRuleApproval.cs) 在两库各通过 1 项，无跳过。使用旧精简基线时，合法更新命令可保存，启用命令被旧约束拒绝。追加 387 执行 1 个脚本后可保存启用命令并保留旧记录。空精简库执行基线和 387 两个脚本，两种路径重跑均为零执行。未知审批场景和无效修订继续被拒绝。
- Release 下分别复验两库的完整预设。完整安装记录基线、385 与 387 三个脚本，零执行重跑及迁移就绪检查均通过。选定的 SQL 选择和迁移范围单元测试 11 项通过。迁移分片仅做发现，共 659 项，包含本批四项新用例。整体分片集合无交叠或遗漏，整体与基础设施分片的参考计数仍有差异。

### 3.18 T2 后台菜单分页与订阅根锁

- [参考 SQL 选择器](../../../src/BuildingBlocks/Full.NET.Data.Abstractions/SqlStatementSelector.cs) 已为 TiDB 和 OceanBase 登记后台菜单分页与订阅根行锁。未登记的分布式语句和未知提供程序均失败关闭。
- [真实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.StatementSelection.cs) 使用只读菜单和限定租户写表权限的账号，两库均验证 Host 菜单分页、租户上下文拒绝、同事务订阅过期更新及独立会话 NOWAIT 无法获取已持有的根行锁。事务提交前其他会话仍读取 Active，提交后为 Expired。两库用例均通过，SQL Server 与 MySQL 的 Host 菜单和订阅恢复回归各两项通过，无跳过。

### 3.19 T6 Workflow 恢复与通知领取

- 批次快照为 `distributed-worker-claims-1229`。在 TiDB 8.5.5 和 OceanBase CE 4.3.5.6 的隔离节点内，分别按基线建表定义构造两张队列表和两条合成任务。另起会话锁住队首，执行原生产领取 SQL。TiDB 的 `SKIP LOCKED` 返回已锁定的首条，OceanBase 返回空。两个引擎的 `NOWAIT` 点查都能识别队首冲突，后续记录仍可取得行锁。
- [Workflow 恢复任务](../../../src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowRecoveryBatchProcessor.cs) 与[通知投递](../../../src/Modules/Full.NET.Modules.Notifications/Execution/NotificationDeliveryBatchProcessor.cs) 均接入两库专用领取语句。短事务按稳定顺序读取有界候选，按主键尝试锁定，复核到期条件后以数据库 UTC 时间签发租约。领取更新与读回的主键集合必须一致，否则回滚本轮。
- 两库实测两条新路径均可在队首被锁时领取后续记录。租约到期后新持有者可以接管，旧持有者的更新影响零行。Workflow 在修改实例前锁定持有的任务行，并按数据库时间续租。两库均验证了有效世代能续租、旧世代完成失败和过期世代不能续租或完成。证据限于隔离数据库内的领取及栅栏 SQL。真实 Worker、完整扫描窗口被占满、通知外发及跨节点恢复还需验收。
- Release 构建通过。Workflow 恢复和通知投递租约的聚焦单元测试 26 项、全局 SQL 登记架构测试 1 项通过。SQL Server、MySQL 各复验 Workflow Worker 恢复与通知租约接管 2 项，共 4 项通过。以上均无跳过。

### 3.20 T7 TiDB 不可变版本表权限

- 批次快照为 `distributed-immutable-grants-1228`。使用固定镜像的 TiDB 8.5.5 单节点和 Release JIT Migrator 安装 009、102、104、323 精简预设。验证工作流表单及定义版本，以及通知模板、渠道配置与场景绑定版本。
- 逐表授予 `SELECT, INSERT` 后，五张表均可新增和读取版本，普通更新、删除、`REPLACE`、冲突更新和改表均被数据库拒绝。激活继承的库级写角色后，五张表的更新均可执行。反例在事务内回滚，撤销角色后重新连接，五张表均恢复拒绝更新，版本号保持原值。[应用升级说明](../../operations/application-upgrade.md#tidb-与-oceanbase-迁移验证)
- 上述证据来自独立容器的数据库与迁移进程实测。[集成用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.TiDbVersionPermissions.cs) 已在下一批恢复测试资源后复验通过，1 项通过，无跳过。迁移分片此前共发现 660 项。生产角色的实际有效权限仍需核对。

### 3.21 T6 Workflow 与通知候选翻页

- 批次快照为 `distributed-claim-window-1229`。两条路径沿现有稳定顺序翻页。同一事务最多读四页、检查 1,024 条候选。达到批量目标或读到末页即结束。同一轮对已见过的主键只尝试一次，防止读已提交下候选移动造成重复领取尝试。
- 使用 TiDB 8.5.5 和 OceanBase CE 4.3.5.6 的隔离实例，按两张基线表的建表定义各填入 17 条合成记录。另一会话锁住前 16 条。两库的 Workflow 恢复任务与通知投递均在第一页读到 16 个候选，并收到 16 次立即锁冲突。第二页均锁定并领取了第 17 条。实测覆盖领取 SQL，真实 Worker 和四页全部被锁时的跨轮推进仍待验收。
- Release 构建、28 项聚焦单测和 1 项全局 SQL 登记架构检查通过，无跳过。新增单测覆盖翻页领取、主键去重及扫描上限。

### 3.22 T6 Workflow 与通知跨轮续扫

- 批次快照为 `distributed-claim-resume-1229`。两个 Worker 按 `NextAttemptAtUtc`、`CreatedAtUtc` 和 `Id` 的顺序续扫。每次领取事务仍最多检查四页。耗尽预算时，宿主在提交后记住最后一个排序位置，下一轮的新作用域从该位置之后读取。满足领取数量或读到短页后，下一轮从队首开始。游标由各 Worker 进程独立持有，进程重启后从队首重新扫描。
- TiDB 8.5.5 和 OceanBase CE 4.3.5.6 的隔离实例分别使用两张基线队列表和 65 条合成候选。保持前 64 条被独立会话锁定，同一个读已提交事务使用实际候选和点锁 SQL，连续读出四页并确认 64 次立即锁冲突。下一事务使用第 64 条的排序键继续读取并领取第 65 条，清空游标后回到队首。两库的两张表均通过，覆盖空重试时间、带微秒的重试与创建时间，以及两个时间相同时按主键排序。正式 Worker 进程、跨节点恢复和外部通知投递仍需验收。
- Dapper 项目使用 `FullNetAotAnalysis=true` 构建通过，覆盖续扫排序键的静态行映射。
- Release 构建、36 项聚焦单测及 1 项全局 SQL 登记架构检查通过。聚焦单测覆盖预算耗尽后续扫、短尾页回绕和领取失败后保留上一轮位置。SQL Server 与 MySQL 分别复验 Workflow 恢复和通知租约接管，各 2 项通过。以上无跳过。

### 3.23 T6 Workflow 后台发现与恢复提交

- 批次快照为 `distributed-workers-hosted-flow-1229`。Workflow 恢复扫描的三个查询，以及轮询先行执行的延时和活动候选查询，均为 TiDB 与 OceanBase 显式登记参考 SQL。领取与处理仍沿用 Dapper 事务和现有租约条件。
- [实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.WorkflowRecovery.cs) 在 TiDB 8.5.5 与 OceanBase CE 4.3.5.6 的隔离实例执行正式迁移，使用独立运行账号；该账号可读取夹具库、仅写入恢复所需表，改动任务表结构被拒绝。实际后台处理器连续创建新作用域，前 64 条被另一会话锁住时，下一轮领取并完成第 65 条。解锁后返回队首并完成首条。两条任务均只处理一次，并写入对应恢复审计。
- 用例随后启动该后台循环，由扫描发现尚无恢复任务且实例租约已过期的记录，提交实例暂停、任务死信和审计。延时和活动查询随每轮运行，夹具中这两个队列为空。此次运行在隔离迁移验证宿主中，正式 Worker 的提供程序启动门禁继续生效。跨节点故障切换、通知后台处理与外发仍待验收。
- Release 构建通过。两库的 Workflow 用例各 1 项、SQL Server 与 MySQL 现有 Workflow 恢复回归各 1 项通过，共 4 项，无跳过。

### 3.24 T6 通知投递外发与租约校验

- 批次快照为 `distributed-notification-hosted-flow-1229`。为 TiDB 和 OceanBase 登记通知配额政策锁、旧世代配额查询、外发意图锁和后台回执候选查询。续租、配额预留、外发边界和完成结果均在锁定对应投递世代之后读取数据库 UTC。锁等待中的过期租约无法凭 Worker 时间继续执行。
- Release 构建、TiDB 与 OceanBase 各 1 项通知实库用例、SQL Server 与 MySQL 各 2 项实库回归及全局 SQL 登记架构检查 1 项均通过，无跳过。既有两库的回归覆盖 Worker 暂停后恢复、过期重领拒绝旧世代。
- [通知后台实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationDelivery.cs) 在 TiDB 8.5.5 和 OceanBase CE 4.3.5.6 的隔离实例使用实际迁移结构和受控适配器。前 64 条被锁时跨轮领取第 65 条，解锁后回到队首，两条有效投递均只调用适配器一次并写入成功结果与四维配额核销。Worker 快 10 分钟仍可投递有效租约，慢 10 分钟的 Worker 无法提交已过期世代的结果。独立测试宿主重领后将旧配额保留为待对账，未再次调用适配器。
- OceanBase 在仅有 SELECT 时为配额锁定读返回权限错误 1142。隔离用例对配额政策表和意图表追加临时 UPDATE 授权后通过。正式运行账号的最小权限、真实渠道和数据库跨节点切换仍需验收。

### 3.25 T7 OceanBase 通知 Worker 锁定读权限

- 批次快照为 `oceanbase-notification-lock-permissions-1229`。[OceanBase 388 增量](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/OceanBase/388_NotificationWorkerLocks.sql) 安装两个固定的定义者权限过程。意图过程检查主键、可信租户和撤回状态；配额过程检查主键、生效状态及本租户或 Host 的政策归属。Worker 在原事务内调用过程，两个表可按 SELECT 加指定过程 EXECUTE 配置运行账号。
- OceanBase 的通知配额预设自动选择此增量，原冻结基线的范围和摘要保持不变。实库验证了预设空库安装、旧基线追加、第一条过程已记账后的断点续跑、零执行重跑及过程定义漂移拒绝。
- 授予 EXECUTE 前，隔离 Worker 账号调用配额锁定过程被拒。按过程授予后，直接修改意图和配额政策、直接锁定读取配额政策仍被拒。意图过程拒绝不匹配的租户，两个过程对有效目标取得行锁，其他会话在事务结束前无法取得同一行锁，回滚后可以取得。TiDB 和 OceanBase 的通知 Worker 均复验通过，覆盖跨轮投递和过期后接管。
- Release 构建、步骤摘要检查、7 项聚焦实库测试、5 项迁移要求单测和 1 项全局 SQL 架构检查均通过，无跳过。实库范围包括 OceanBase 通知锁定增量、两库完整与精简预设、两库通知 Worker 及 SQL Server 和 MySQL 既有 Worker 回归。共享验收资源繁忙时，单测使用隔离的 Release 测试输出并核对迁移要求程序集摘要；架构检查复用未变化的测试运行器，加载本轮实库验证的 Release 模块与对应的 Windows 运行时依赖。正式部署角色、真实渠道和数据库跨节点切换仍需验收。

### 3.26 T6 SMTP 确认丢失、接管与人工对账

- 批次快照为 `distributed-smtp-worker-1229`。[SMTP 实库场景](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationSmtp.cs) 复用 `Distributed_notification_hosted_delivery` 的迁移结构和 Worker 账号。TiDB 8.5.5 与 OceanBase CE 4.3.5.6 各使用一个隔离实例。发送与接管使用同进程内的独立宿主，按轮调用通知处理器。邮件经生产 SMTP 适配器、MailKit 和 STARTTLS 发至[本机收件箱](../../../tests/Full.NET.IntegrationTests/Notifications/ControlledSmtpInbox.cs)，凭据和证书信任仅在测试中生效。
- 正常投递核对受保护收件地址、身份认证、MIME 正文、确定性 Message-ID、成功记录与四维配额。故障场景在收件箱取得完整邮件后使租约过期并断开 DATA 应答，检查旧世代写入、接管结果、待对账预留和后续 SMTP 连接。
- 使用独立数据库账号在 Host 作用域调用对账服务，检查待对账期间的人工重试、按收件证据确认受理、重复提交、配额计数和业务审计。通知投递期间的数据库节点停机见 §3.28。外部邮件服务和独立进程崩溃仍待验收。
- 首批 Release 构建通过，测试程序集 SHA-256 为 `C6B15C2F021FDA7BEF46A421CE4DCA530A4243D1630387259D8EE6BC54CCFE0A`。使用 `run-integration-shard.mjs --assembly` 运行 `Distributed_notification_hosted_delivery` 两项、SQL Server 与 MySQL 的 `Restored_notification_worker_delivers_only_the_original_pending_mail_over_tls` 两项和 `SmtpProtocolOutcomeTests` 十一项，发现 15 项，全部通过，无跳过。
- 两库正常投递的 Message-ID 与成功记录一致。确认丢失时，旧世代未写入尝试记录。接管方写入一条 `unknown`，停止自动重试并拒绝人工重试。根据本机收件记录确认受理后，原尝试记录保留，四项预留各核销一次。重放相同对账请求返回冲突，配额计数不变，只有一条对账审计。接管和对账后均未出现重复 SMTP 连接。

### 3.27 T5 通知投递列表与状态汇总

- [投递管理服务](../../../src/Modules/Full.NET.Modules.Notifications/Features/ManageDeliveries/NotificationDeliveryService.cs) 原先将两库的分页查询分派到 SQL Server。列表和汇总改用 `SqlStatementSelector` 显式登记参考语句，分页偏移按 64 位整数计算。沿用已有静态参数和行物化器。
- 在 §3.26 的对账场景中加入同一创建时间按主键翻页、超大页码、Host 与其他租户的列表和详情可见性、对账前后的 SMTP 汇总检查。
- 第二次 Release 构建通过，测试程序集 SHA-256 为 `250B4A7938FD16144C9B2F32C3197E287B2A43DD075811454EE84171A530B293`。使用 `run-integration-shard.mjs --assembly` 复验两库的 `Distributed_notification_hosted_delivery`，并运行 SQL Server、MySQL 的 `Host_announcement_and_inbox_management_follow_contract_with_*` 与 PostgreSQL、Oracle 的 `Delivery_and_quota_governance_preserve_scope_and_counts`。发现 6 项，全部通过，无跳过。
- 两库均按主键顺序返回同一时间创建的两条投递，最大页码返回空页并保留总数。其他租户无法读取 Host 投递及汇总。Host 对账后邮件汇总仅含两条已受理记录。验收范围为 JIT 测试宿主，业务运行准入和 Native AOT 发布仍待验证。

### 3.28 T6 通知外发期间的数据库节点停机

- 批次快照为 `distributed-smtp-node-failover-1229`。[通知集群用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationCluster.cs) 使用通知精简预设和受限 Worker 账号。发送与接管宿主分别直连不同数据库节点。两者共享临时端点保护密钥，SMTP 仅连接本机 STARTTLS 收件箱。
- TiDB 8.5.5 使用两个 SQL 节点、单 PD 和单 TiKV，停掉发送方连接的 SQL 节点。OceanBase CE 4.3.5.6 使用同机三个模拟可用区的全副本，在收齐邮件后复查投递表主副本并停掉对应 observer，等待两个存活节点连续两次报告相同新主。
- 故障发生在收件箱取得完整 DATA 后、返回成功响应前。用例检查原连接的结果提交失败、60 秒租约自然到期前禁止接管、接管后原邮件待对账，以及同一渠道处理下一封新邮件的能力。验收区分原邮件与新邮件的 Message-ID。
- 2026-12-29 首次 Release 构建成功，迁移分片发现 667 项。关机中断及等待资源超时均不计入测试结果。重启后复核测试程序集 SHA-256 为 `D98085E11B13454168210B304A1FFA54C04FED0CF019C7A3019FAF741846097A`。首轮完整运行发现 5 项，通过 4 项，失败 1 项，无跳过。两库 SMTP 停机、OceanBase Outbox 停机和 TiDB 通知回归通过。OceanBase 通知回归在完整迁移时失败，核实旧迁移程序集的 389 资源仍含该版本拒绝的 `ADD COLUMN IF NOT EXISTS`，工作区脚本已改为 `ADD COLUMN`。
- 使用当前工作区重新执行 `dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --no-restore -p:FullNetAotAnalysis=false`，0 警告、0 错误。测试程序集 SHA-256 为 `A48EA4B87B313944E9C69F4A1CC136309330D3F29985B0EF0E2F0912A5657030`，迁移程序集为 `829D9949342B42925E8491187627545EBBA4666A09DD0438EDB578FF6ACBCE0C`。已核对 OceanBase 389、390 内嵌资源。按本次发现数同步矩阵后，`pnpm test:integration:partitions` 检查 2,433 项无遗漏或重复，其中迁移 671 项。此处只检查分片。
- 在同一 `withTestRun` 上下文使用 `enterHeavyTestPhase` 转入实库验收。复核输入后以 `--filter` 精确匹配 `MySqlProtocolEngineBoundaryTests` 的 `TiDb_smtp_worker_recovers_after_sql_node_stop`、`OceanBase_smtp_worker_recovers_after_delivery_leader_stop`、`OceanBase_outbox_recovers_after_table_leader_stop` 和 `Distributed_notification_hosted_delivery` 两个数据行，使用 `--minimum-expected-tests 5 --timeout 28m`。复跑发现 5 项，全部通过，0 失败、0 跳过，退出码 0，耗时 11 分 46 秒。两库均完成完整迁移后的通知回归。
- 两库均在数据库租约到期后仅接管一次，原邮件未重发。投递世代从 2 升至 3，结果为 `unknown`，原世代四项配额保留为 `pending_reconciliation`。新邮件成功外发，收件箱和成功记录的 Message-ID 一致。操作见[通知节点切换演练](../../operations/application-recovery.md#tidb-与-oceanbase-通知节点切换演练)。同进程的两个宿主分别直连指定节点，未验证自动改道、跨进程恢复或 PD 与 TiKV 多副本切换。

### 3.29 T2 通知模块方言分支初查

2026-12-29 在 [Notifications 模块](../../../src/Modules/Full.NET.Modules.Notifications) 中检索 `DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle` 并逐处核对。初查时 18 个文件包含 31 处选择点，其中 21 处在 TiDB 和 OceanBase 上会走 SQL Server 分支，10 处会抛出不支持异常。下表保留初查结果，各入口的适配与验收见 §3.30 至 §3.34。§3.26 至 §3.28 的邮件场景直接准备已发布配置和已验证端点，未验证这些入口。

| 待适配入口 | 当前行为 | 两库分别验证的场景 |
| --- | --- | --- |
| `NotificationLifecycleService` | 撤回锁定意图时选择 SQL Server 语句，1 处 | 撤回与发送竞争、未用配额释放、越过外发边界后的结果保留 |
| `NotificationQuotaService`、`NotificationProviderProfileService`、`NotificationBindingService`、`NotificationProducerSceneService` | 配额列表及未决计数、渠道配置、绑定和场景列表选择 SQL Server 语句，5 处 | Host 与租户隔离、同时间翻页、未决计数与对账前后台账一致 |
| `IdentityChallengeDeliveryPort`、`DingTalkApprovalSyncService` | SMTP 配置选择、审批同步列表及候选领取选择 SQL Server 语句，3 处 | 首条生效版本、批次上限、稳定排序、轮询重复处理 |
| `WeChatMiniProgramBindingService`、`NotificationSubscriptionGovernor`、`NotificationDeliveryBatchProcessor` | 绑定分页、锁定、订阅写入与发送前复检选择 SQL Server 语句，8 处 | 并发授权与撤销、单次许可预留、过期重领、重新绑定后禁止发往旧账号 |
| `HostAnnouncementManagementService`、`MyHostAnnouncementQueryService` | 批量写入目标及本人公告计数和列表选择 SQL Server 语句，4 处 | 用户和组织目标、去重与可见范围 |
| `RecipientEndpointStore`、`RecipientEndpointVerificationService` | 拒绝端点锁定及验证挑战查询，5 处 | 端点归属、并发首次绑定、换码与冷却时间 |
| `NotificationTemplateService`、`MyInboxQueryService`、`HostAnnouncementQueryService`、`HostAnnouncementReadStatsQueryService` | 拒绝模板、收发件箱、公告和阅读统计分页，5 处 | 发布范围、本人可见性、收发方向和阅读统计分页 |

### 3.30 T2、T5 通知配置分页与配额台账

- 批次快照为 `distributed-notification-management-1229`。渠道配置、场景绑定、生产者场景、模板和配额政策的列表，以及配额预留分组计数，共 6 处使用 `SqlStatementSelector.SelectReference` 显式选择参考语句。5 个列表在乘法前将页码偏移转为 64 位，保留每页最多 100 项的限制。渠道配置不再将大页码截断为 `int.MaxValue / 100`。
- [管理查询用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationManagement.cs) 复用完整迁移后的通知场景及对账账号。用例核对无配置租户、Host 翻页、相同时间的绑定按主键排序、最大页码、可登记渠道过滤和模板发布语言。按提供程序、租户、生产者、场景四个维度分别核对人工确认及重复确认后的已消费与待对账数量。
- 2026-12-29 沿用 §3.28 的 Release 构建和资源互斥方式，测试参数为 `--minimum-expected-tests 6 --timeout 28m`。首轮测试程序集 SHA-256 为 `FA0636657E801A3470B902925B14532B7700C39347C528ADEA60B379003099D2`。SQL Server、MySQL 的 `Host_announcement_and_inbox_management_follow_contract_with_*` 和 PostgreSQL、Oracle 的 `Delivery_and_quota_governance_preserve_scope_and_counts` 共 4 项通过。TiDB、OceanBase 的 `Distributed_notification_hosted_delivery` 两项因对账测试宿主未注册管理服务而失败。无跳过，测试进程退出码 2。
- 只在隔离对账测试宿主补齐 5 个查询服务，保留原数据库授权。再次构建 0 警告、0 错误，测试程序集 SHA-256 为 `4AFDAF2BFB36E609761413F651137435F1DFD553EDD3F56360D7B6E0A4E1DEE8`。通知模块与迁移程序集两轮摘要分别保持为 `B6ABF6980D03FAC3086AA4F3DA4508397A138F4DFA558A52A3C1E598B00B4F0C` 和 `6CE2497FE69BD8539EB95CD9AAC907363A81398CF401221DFCD32BE693A21A52`。按方法名复跑两库通知用例，`--minimum-expected-tests 2 --timeout 28m`，发现 2 项，全部通过，0 跳过，退出码 0。
- TiDB 8.5.5、OceanBase CE 4.3.5.6 的 5 个列表均在超大页码下保留总数并返回空页。无配置租户未读到 Host 数据。对账后每个维度的已消费记录从 3 增至 4，待对账从 2 减至 1，重复确认未重复扣减配额。两库使用单节点 JIT 测试宿主，未开放正式 API 或 Worker，也未验证原生发布。
- 按 §3.29 相同条件复查，剩余 13 个文件共 25 处，其中 16 处会走 SQL Server 分支，9 处拒绝两库。此统计仅涵盖该检索条件，不代表整个模块已完成兼容性审查。

### 3.31 T2、T5 公告受众、阅读回执和站内信

- 批次快照为 `distributed-notification-inbox-1229`。§3.29 中的 8 个选择点涉及公告管理分页、用户和机构目标写入、本人公告计数与列表、已读回执分页、收件箱和发件箱。5 个分页入口均在乘法前将偏移转为 64 位。
- [目标批量写入](../../../src/Modules/Full.NET.Modules.Notifications/Persistence/AnnouncementTargetSql.cs) 沿用受众校验的 100 项上限，分布式语句由固定的两组十进制数生成下标，按 JSON 数组长度提取目标。写入行数与去重后的受众数量不符时抛错并回滚事务。[本人公告查询](../../../src/Modules/Full.NET.Modules.Notifications/Persistence/AnnouncementReadReceiptSql.cs) 共用计数和分页条件。成员关系由 Organization 端口提供，租户和机构两个 UUID 拼成 64 个十六进制字符，按完整键匹配。
- [独立实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationInbox.cs) 使用精简预设和受限账号，替换 Identity 与 Organization 目录端口并关闭实时推送。场景涵盖用户目标上限、重复机构去重、交叉组合的租户与机构拒绝、发布与 Outbox、重复已读、阅读回执、站内信同一时间翻页及收发方向与租户隔离。
- 2026-12-29 在 `main` 的 `b4ed58bc` 工作区以 §3.28 同一构建参数编译 Release。运行 `HostAnnouncementManagementServiceTests`，发现 3 项并全部通过，无跳过。首次实库运行 6 项，原四库通过，两库精简预设缺少 104 的意图表。补齐后复跑两项，发布时发现缺少 094 消息流所有权。已补入两项依赖，运行账号按表授权，OceanBase 仅通过 `fn_messaging_lock_producer` 获取生产者锁。
- 最终 Release 集成构建 0 警告、0 错误，测试程序集 SHA-256 为 `9F4862CD54CBC3BFD28B7433910F9E100E9A60C9649A359462460B192EE3D170`，通知模块为 `0E0B7ABC7C70BC2A81366761C0840206B43EEF2B03E7E58ABF0982B070587252`。以 `--filter` 选择 `Distributed_notification_announcement_and_inbox` 两项和 §3.30 的四库回归，使用 `--minimum-expected-tests 6 --timeout 28m`，发现 6 项，全部通过，0 跳过，退出码 0。按实际发现数同步矩阵，`pnpm test:integration:partitions` 核对 2,453 项无遗漏、无重复，仅检查测试分片。
- TiDB 8.5.5 和 OceanBase CE 4.3.5.6 均完整写入 100 个用户目标，两个机构同时命中只返回一条公告，错配的租户机构组合不可见。两次发布产生两条 Host Outbox 记录，重复已读只留一条回执。结论限于单节点 JIT 测试宿主，未覆盖真实跨模块目录、实时推送、正式业务准入和 Native AOT 发布。
- 按 §3.29 同一条件复查，剩余 8 个文件共 17 处，包括撤回、身份验证渠道、钉钉审批、微信订阅和收件端点。

### 3.32 T2、T5 收件端点登记、验证码与身份邮件

- 批次快照为 `distributed-notification-endpoints-1229`。共 6 处 SQL 选择点，涉及[端点登记与解绑](../../../src/Modules/Full.NET.Modules.Notifications/Features/ManageRecipientEndpoints/RecipientEndpointStore.cs)、[验证码](../../../src/Modules/Full.NET.Modules.Notifications/Features/VerifyRecipientEndpoints/RecipientEndpointVerificationService.cs)及[身份邮件](../../../src/Modules/Full.NET.Modules.Notifications/Features/SendIdentityChallenge/IdentityChallengeDeliveryPort.cs)。两库首次登记依靠作用域、用户、配置版本和端点类型的组合唯一索引。唯一冲突后按同一业务键核对登记，查不到对应行时保留异常。已有端点的发送、消费与解绑在事务内锁定本人端点。
- [两库实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationEndpoints.cs) 以 009、104、108 组成精简预设，数据库账号只读迁移与渠道配置，读写端点和验证码表。两个独立作用域在插入前会合，确保双方都已读到空键。使用正式邮件适配器、测试凭据和本机 STARTTLS 收件箱，测试时钟控制冷却及过期。身份邮件配置中最早的已停用，后两条时间相同，仅第一条有效配置可连接测试收件箱。
- 2026-12-29 在 `main` 的 `b4ed58bc` 工作区沿用 §3.28 的 Release 命令。首次运行 10 项均失败，集成输出中的 Dapper 和 Providers 依赖含原生编译条件，触发匿名参数拒绝、缺少 Oracle 驱动和两库配置拒绝。保留生产校验及既有测试，重新构建并检查 JIT 依赖，0 警告、0 错误。测试程序集 SHA-256 为 `61D63BD0EB0D5A099923E00DCC909079C5FEA1830E756FF8B3F11E74C4E508F2`，通知模块为 `E5FC00A5B79E2741CA61FB402F57475D511598F9D92C04BA6370384303AF8E55`，迁移程序集为 `37BA54392FD57B4EF30AC0B5C6F9A1D0B050907B52CB9B42592D88A9A948A2AB`。
- 用 `--filter` 选择 `Distributed_recipient_endpoint_verification` 两项、§3.30 的四库回归和 SQL Server、MySQL 的 `Real_mail_challenges_are_consumed_once_or_revoked_with_*` 四项。使用 `--minimum-expected-tests 10 --timeout 28m`，通过 10 项，0 失败、0 跳过，退出码 0。更新矩阵后 `pnpm test:integration:partitions` 核对 2,459 项无遗漏、无重复，含 677 项迁移测试。此命令只检查分片。
- TiDB 8.5.5、OceanBase CE 4.3.5.6 均验证并发登记仅一方成功，非本人及跨作用域操作被拒绝。并发发送仅发一封，换码后旧挑战失效，正确验证码只能消费一次。解绑后重新登记、过期拒绝、连续五次错误转为失败、身份邮件配置排序及收件人均已核对。仅覆盖单节点 JIT 和本机 STARTTLS，未连接外部邮件或短信服务。
- 本批完成时按 §3.29 相同条件复查，剩余 5 个文件共 11 处，包括撤回 1 处、钉钉审批 2 处和微信绑定与订阅 8 处。

### 3.33 T2、T5 通知撤回与发送竞争

- 批次快照为 `distributed-notification-revocation-1229`。[撤回服务](../../../src/Modules/Full.NET.Modules.Notifications/Features/CreateNotificationIntents/NotificationLifecycleService.cs) 使用具有意图更新权限的账号，在事务内按意图主键及受信作用域执行 `FOR UPDATE`。OceanBase Worker 仍通过限定权限的锁过程进入外发，未增加意图写权限。
- [撤回用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationRevocation.cs) 复用 §3.26 的投递批次及独立撤回账号。检查跨租户拒绝、错误版本、外发中的撤回、重复撤回、抑制记录、配额台账、待对账记录及审计。发送适配器在请求到达后暂停，撤回提交后再返回结果。
- 2026-12-29 复用 §3.32 同一 Release 构建。核对测试、迁移、通知模块、Dapper 与 Providers 程序集摘要后，用 `--filter` 选择 `Distributed_notification_hosted_delivery`，参数为 `--minimum-expected-tests 2 --timeout 28m`。发现 2 项，通过 2 项，0 失败、0 跳过，退出码 0。§3.32 的 SQL Server、MySQL、PostgreSQL 和 Oracle 回归均在同一构建上执行，包含 `NotificationLifecycleAssertions.VerifySendBoundaryAsync`。
- TiDB 8.5.5 和 OceanBase CE 4.3.5.6 单节点均阻止 63 条尚未外发的投递，释放对应已预留投递的 4 项额度。跨过外发边界的 4 条中，2 条先前已成功、1 条保持未决、1 条在撤回后返回成功。重复撤回未增加审计，后续轮询没有再次外发。该场景使用测试适配器，未验证跨节点撤回或 Native AOT，正式 API 与 Worker 准入状态不变。
- 按 §3.29 的检索条件复查，剩余 4 个文件共 10 处，包括钉钉审批 2 处和微信绑定与订阅 8 处。该统计仅涵盖此项检索。

### 3.34 T2、T5、T7 审批轮询和小程序订阅

- 批次快照为 `distributed-notification-social-1229`。钉钉审批列表和候选轮询、小程序绑定分页和授权更新、许可预留与外发复检共 10 处完成方言选择。两个分页入口在乘法前扩大到 64 位。按 §3.29 原检索条件复查，初查的 31 处已全部处理；此项检索不能证明其他 SQL 或整个模块的兼容性。
- [绑定服务](../../../src/Modules/Full.NET.Modules.Notifications/Features/ManageWeChatMiniProgramBindings/WeChatMiniProgramBindingService.cs) 在事务外交换登录码，在同一事务内更新端点、绑定与授权。绑定唯一冲突时回滚，避免只改写端点密文。两库投递在取得意图、投递行锁后读取数据库时间判定租约，按受信作用域、用户和小程序锁定绑定。锁内按创建时间和主键选择一条可用许可，按主键及状态条件更新。发送前核对绑定主键、配置版本、OpenId 指纹和当前租约世代的预留。
- [OceanBase 395 增量](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/Migrations/OceanBase/395_NotificationBindingLock.sql) 随 284 订阅许可预设安装，要求包含 163 绑定表。冻结基线不变。Worker 仅需对绑定表和订阅状态表读取，在原有投递、配额和授权台账权限上增加 `fn_notifications_lock_wechat_binding` 的 EXECUTE。绑定管理账号以自身更新权限锁定绑定行。
- [两库实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationSocial.cs) 复用真实迁移与通知服务，外部凭据、钉钉和微信网络使用测试替身。[锁过程升级用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.NotificationLockUpgrade.cs) 使用独立 OceanBase 预设数据库，检查旧基线升级、重跑和已登记过程定义漂移。

- 2026-12-29 至 30 日以 `main` 的 `b4ed58bc` 工作区为输入，沿用 §3.28 的 Release 命令。首轮 10 项因 Docker 与 WSL 无响应均未连接实库。环境恢复后加入升级用例，核对 JIT 依赖后复用最终构建，0 警告、0 错误。集成测试程序集 SHA-256 为 `D8731B97EF157FA01CE67222E469578FBE1DCE63D8C1D1F6966F300D5C2101C1`，迁移程序集为 `EF3AD680D9B573DCA6DBC8B7DD534F15E38C211F544AA778BC7DA3C0E966BBF3`，通知模块为 `BBDF7F6663A4EB6B0D1C48589C952A32DA8A140C274091558254B40D051F14B4`。验收范围至 OceanBase 395，其他窗口后续追加的 Jobs 396 不在该构建中。
- 以 `--filter` 选择 `Distributed_approval_poll_and_subscription` 两项、`OceanBase_subscription_lock_preserves_the_binding_preset_and_rejects_drift` 一项、`Unconfirmed_approval_creation_is_not_replayed` 四项及 §3.30 四库回归。使用 `--minimum-expected-tests 11 --timeout 28m`，通过 11 项，0 失败、0 跳过，退出码 0。另运行 `DatabaseSchemaRequirementsTests` 6 项和 `Production_global_sql_statements_are_exactly_cataloged` 1 项，全部通过。步骤摘要检查通过，`pnpm test:integration:partitions` 核对 2,462 项无遗漏或重复，其中迁移 680 项。此命令只检查分片。
- TiDB 8.5.5 和 OceanBase CE 4.3.5.6 均在 21 条创建时间相同的审批中先轮询 20 条、再处理最后 1 条，回卷时不再查询已完成项。两库分别验证跨租户拒绝、并发上报和预留、旧世代转待对账、拒绝后的重放、冲突回滚及发送前换绑。换绑后旧投递被抑制，新账号只收到一次发送调用，许可耗尽后不再外发。OceanBase Worker 无权直接更新绑定，错误作用域调用锁过程无结果。旧预设仅追加 1 个增量，重跑 0 个，替换已登记过程后迁移器拒绝继续。限单节点 JIT，未验证厂商网络、多节点切换或 Native AOT 发布，正式业务准入不变。

### 3.35 T2、T5 配置项批处理、数据字典和个人查询方案

- 2026-12-30 批次快照为 `distributed-settings-1230`，工作区基线为 `main` 的 `c71ce23c`。Settings 处理 11 处选择点。Host 配置和字典、租户字典共 5 处列表，以及租户字典项更新和禁用 2 处使用显式语句选择器。租户分页在计算偏移前转为 64 位。[个人查询方案](../../../src/Modules/Full.NET.Modules.Settings/Persistence/QuerySchemeSql.cs) 分别登记 Host 与租户的静态语句组，保持本人和共享方案的权限区别。
- [配置批量更新和删除](../../../src/Modules/Full.NET.Modules.Settings/Persistence/ConfigEntrySql.cs) 需要明确的数据库配置。两库使用固定的 0 至 99 下标展开 JSON 参数，按二进制主键和版本联接，删除另要求记录已停用。管理服务沿用批次上限、保留键校验、影响行数检查及事务回滚。原四库的批量 SQL 未变。
- [两库实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Settings.cs) 使用 009、020、021、355 精简预设和按表授权的运行账号，替换身份会话与业务目录，使用真实 Dapper、事务和模块服务。TiDB 8.5.5、OceanBase CE 4.3.5.6 均验证 100 条配置的更新及删除。读取版本后由独立连接修改其中一行，更新和删除均返回版本冲突，其余 99 条未部分提交。成功重试后核对含引号、反斜杠和 4,000 个中文字符的值。
- 在 Host 和两个租户建立同编码字典，验证字面量过滤、最大页码、版本过期拒绝、重复禁用及跨租户读写拒绝。查询方案覆盖本人游标翻页、跨用户游标拒绝、默认值版本冲突、租户内共享、跨租户不可见和共享方案删除后的默认状态。两库仅使用单节点 JIT 验证宿主，未开放业务运行。

- 首轮 Release 集成测试发现 12 项，10 项通过，2 项失败，0 跳过。两项失败均为 SQL Server、MySQL 的查询方案测试在建立成员时收到 422。[测试准备流程](../../../tests/Full.NET.IntegrationTests/Api/QuerySchemesApiTests.cs)已改为使用邀请令牌接受未绑定用户的邀请，生产授权逻辑不变。保留配置键和查询方案作用域单测通过 3 项。首轮集成程序集 SHA-256 前 16 位为 `BB9D3DFE83805680`，Settings 为 `6398F0063511D583`，迁移为 `6672FAB04AE03D56`。

- 修正后两项随 §3.38 的实库批次复跑，SQL Server 与 MySQL 均通过。Settings 程序集摘要与首轮一致，至此本节 12 项实库用例均有通过记录。

### 3.36 T2 其余模块的检索范围

2026-12-30 完成 §3.35 时，在 `src/Modules` 的 C# 文件中沿用 §3.29 的检索条件，共匹配 346 行。逐项确认 Calendar 的 1 行和 Settings 的 2 行已在下一行显式包含 TiDB 与 OceanBase。余下 343 行分布在 24 个模块、221 个文件，需按调用链判断是否可达、已有保护或需要适配。下表记录检索命中数，不能用于计算缺陷数或完成率。

| 每模块命中行数 | 模块 |
| --- | --- |
| 118 | Ai |
| 63 | Identity |
| 26 | Document |
| 17 | Workflow |
| 16 | Auditing、Organization |
| 12 | Files |
| 10 | Tenancy、Jobs |
| 8 | Reporting |
| 5 | SerialNumbers、Webhooks、Regions、Payments、Platform |
| 4 | CodeGeneration、Printing |
| 3 | Messaging、ImportExport、DataApproval |
| 2 | GoView |
| 1 | Mqtt、K3Cloud、Ocr |

反向检索 `([=!]=|is( not)?) DatabaseProvider\.SqlServer\b` 匹配 92 行，其中 Workflow 38 行。需对照已登记的分布式分支、锁和租约逐条确认，避免重复计算已验收路径。优先核对 Identity 的用户和角色查询、授权与在线会话，再沿租户上下文检查 Tenancy。

### 3.37 T2、T5 平台用户和角色查询

- 2026-12-30 使用快照 `distributed-identity-host-reads-1230`，基线为 `main` 的 `c71ce23c`。[用户查询](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostUsers/HostUserQueryService.cs)的筛选分页、导出和[角色查询](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostRoles/HostRoleQueryService.cs)的筛选分页显式登记两库参考语句，保持原有 Host 作用域和字段权限。按 §3.36 的同一条件复查，Identity 剩余 60 行，全部模块剩余 340 行待分类。
- [实库场景](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.IdentityHostReads.cs)用 002、003、009、082、084、275 预设，管理员准备同名租户记录和跨租户的同标识部门。业务查询使用按表授权的只读账号，活动租户、字段可见性和明文揭示权限由用例固定。
- TiDB 8.5.5、OceanBase CE 4.3.5.6 均通过用户多结果集分页、导出排序、手机号脱敏与明文筛选权限、机构隶属隔离、角色筛选与权限码映射。三条 Host 路径都拒绝租户上下文。用户字段投影和角色列表单测通过 8 项，0 失败、0 跳过。
- 复查时另发现角色成员查询会拒绝两库，成员替换、用户侧角色授权与角色数据范围写入会落入 SQL Server 分支。相关 MySQL 语句使用 `JSON_TABLE`，部分还依赖 `UUID_TO_BIN` 和 `FOR UPDATE`。前两类授权入口及成员查询见 §3.38。

### 3.38 T2、T5 平台角色成员与用户授权

- 2026-12-30 使用快照 `distributed-identity-members-1230`，基线为 `main` 的 `c71ce23c`。处理 §3.37 的[成员分页与替换](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostRoles/HostRoleMembersService.cs)和[用户侧角色授权](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostUsers/HostUserRolesService.cs)共 4 处选择。角色数据范围写入仍待适配。
- 分布式语句用二进制主键集合绑定参数，先锁角色，再按主键顺序查询并锁定新旧用户并集。角色入口按版本更新，用户入口同步推进受影响角色的版本。安全戳由应用逐用户生成，[每批最多展开 1,000 条](../../../src/Modules/Full.NET.Modules.Identity/Persistence/HostRoleMembersSql.cs)，会话仅撤销尚未撤销的记录。写入的成员数或轮换的安全戳数不符合预期时，整个事务按版本冲突回滚。
- [实库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.IdentityRoleMembers.cs)使用独立受限账号，覆盖租户成员拒绝、1,001 个成员跨批撤销、第二批注入异常、候选页保留、同版本竞争和另一授权入口的旧版本拒绝。

- `HostRoleMembersServiceTests`、`HostUserRolesConcurrencyTests` 共通过 11 项单测。两库均验证 1,001 个用户的安全戳各不相同，原会话全部撤销且重复操作未再次增加已撤销会话的版本。第二批命令执行后抛出异常，角色版本、成员、用户和会话全部回滚。两个独立作用域按同一版本提交候选变更，仅一方成功，另一方收到版本冲突。
- 集成测试与单测项目均使用 `dotnet build -c Release -p:FullNetAotAnalysis=false`，0 警告、0 错误。Docker 不可用时的 8 项失败不计入通过。恢复 WSL 与 Docker 并还原依赖后，以 `--filter` 选择 `Distributed_identity_host_reads` 和 `Distributed_identity_role_members` 各两库，以及 SQL Server、MySQL 的平台用户管理、角色管理、用户角色和 §3.35 查询方案。使用 `--minimum-expected-tests 12 --timeout 28m`，通过 12 项，0 失败、0 跳过，退出码 0。共用批次中的用例只计一次。
- 最终实库批次的程序集 SHA-256 前 16 位为集成测试 `ECF52222E0343A18`、迁移 `CD72C0D993A5E67C`、Identity `33DBC45D524FEDE4`、Settings `6398F0063511D583`。两次 Identity 单测使用相同的 Identity 程序集。两库验证范围限单节点 JIT，未实测 10,000 人上限、跨节点锁争用或 Native AOT，业务准入与容量状态不变。
- `pnpm test:integration:partitions` 在后续共享构建（SHA-256 前 16 位 `36A89F015C13FCB2`）核对 2,488 项，其中迁移 694 项、基础设施 1,206 项，无重复或遗漏。计数包含其他会话新增的用例，本次仅核对分片。§3.35 至 §3.38 去重后共通过 22 项单测和 22 项实库测试。
- 按 §3.36 条件复查，剩余 336 行分布于 217 个文件，其中 Identity 占 56 行。下一步核对角色数据范围的组织单元集合写入和在线会话查询。

### 3.39 T2、T5 平台角色数据范围与在线会话

- 2026-12-30 使用快照 `distributed-identity-scope-sessions-1230`，基线为 `main` 的 `c71ce23c`。[角色数据范围](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostRoles/HostRoleDataScopeService.cs)要求显式数据库选项。TiDB 与 OceanBase 从 Identity 本地组织单元投影按目标租户、活动标记和参数化主键集合写入，保留原请求最多 100 项的限制。插入行数与去重后数量不符时返回组织单元不存在，失败结果触发整个事务回滚。既有四库沿用原写入 SQL。
- [在线会话](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostOnlineSessions/HostOnlineSessionQueryService.cs)显式登记两库的合并查询，以 64 位整数计算分页偏移。刷新会话与 OIDC 应用会话共用 Host 限制、筛选条件和排序，保留用户名包含搜索的 90 天时间窗限制。
- [两库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.IdentityScopeSessions.cs)共用 §3.37 身份预设，增加 015、216、217，运行账号对组织投影和会话表只有读取权限。预校验完成后由独立连接停用待选机构，同时保留另一租户相同标识的活动投影，以核对写入时的租户约束和回滚。
- 使用 `dotnet build -c Release -p:FullNetAotAnalysis=false` 还原 JIT 依赖并构建，集成测试与单测项目均为 0 警告、0 错误。`RoleDataScopeProjectionTests` 与 `IdentityContainsTimeRangePolicyTests` 共 10 项通过，0 失败、0 跳过。`pnpm test:integration:partitions` 发现 2,491 项，含 696 项迁移用例，分片无遗漏或重复。此项只检查分片。

- 使用 `--filter` 精确选择 `Distributed_identity_scope_and_sessions`、`Distributed_identity_host_reads` 和 `Distributed_identity_role_members` 各两库，以及 SQL Server 和 MySQL 的 `Host_role_data_scope_follows_contract_with_*` 和 `Host_online_sessions_follow_contract_with_*` 对应用例。使用 `--minimum-expected-tests 10 --timeout 28m`，通过 10 项，0 失败、0 跳过，退出码 0，耗时 4 分 05 秒。程序集 SHA-256 前 16 位为集成测试 `8AB680D15C4E660D`、迁移 `B422A680B819F1B3`、Identity `A61555752E142412`。单测与实库使用相同的 Identity 程序集。
- TiDB 8.5.5 和 OceanBase CE 4.3.5.6 均验证系统角色拒绝、单位去重、100 项写入、超限拒绝、过期版本冲突与清空。预校验后停用单位时，原 100 项范围与版本均未变。合并分页正确排除已消费、撤销、到期和租户用户的刷新会话，按用户和时间窗筛选及最大页码查询通过。撤销中心会话后，仅保留有效刷新会话。租户上下文不能读取或更新 Host 角色范围，也不能列出 Host 在线会话。
- 本次只验证单节点 JIT，未验证多节点切换、Native AOT 或容量，业务准入不变。按 §3.36 条件复查，215 个文件仍有 334 行待分类，其中 Identity 占 54 行。下一步核对认证事件列表、导出与保留期清理。

### 3.40 T2、T5 认证事件查询、导出与过期清理

- 2026-12-30 使用快照 `distributed-identity-auth-events-1230`，基线为 `main` 的 `c71ce23c`。认证事件[游标查询](../../../src/Modules/Full.NET.Modules.Identity/Features/QueryAuthenticationEvents/AuthenticationEventQueryService.cs)和[导出](../../../src/Modules/Full.NET.Modules.Identity/Features/QueryAuthenticationEvents/AuthenticationEventExportService.cs)显式登记两库语句，沿用 Host 权限边界、时间范围左闭右开、发生时间和主键倒序、导出行数上限以及成功导出的审计写入。
- §3.1 记录的跳锁差异也影响审计清理。[保留期清理](../../../src/Modules/Full.NET.Modules.Identity/Retention/AuthenticationEventRetentionRunner.cs)沿用默认关闭与批次数限制。分布式分支固定本轮截止时间，每批按时间和主键升序读取两倍批量的候选，最少 16 个位置、最多 4,000 个。与队列共用[主键 NOWAIT 加锁](../../../src/BuildingBlocks/Full.NET.Data.Dapper/DistributedQueueLocks.cs)，仅在点查中跳过 TiDB 3572 和 OceanBase 1205。锁定和删除时均复核发生时间严格早于截止时间。实际删除数与锁定数不符时事务回滚。
- [实库场景](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.AuthenticationEvents.cs)复用身份预设。API 账号对认证审计表只有查询和插入权限，Worker 账号只有查询和删除权限。管理员负责造数和独立持锁。

- 首轮 `Distributed_authentication_events` 两库实测以及 SQL Server、MySQL 的认证事件查询和保留期清理 4 项回归均通过。另 2 项通知投递回归在建库时因步骤摘要缺失失败，见 §3.41。集成测试程序集 SHA-256 前 16 位为 `CA2985E6A57FF2B6`。`AuthenticationEventRetentionFaultTests`、`AuthenticationEventRetentionRegistrationTests`、`DistributedQueueLocksTests` 共通过 6 项单测。
- TiDB 8.5.5、OceanBase CE 4.3.5.6 均验证同一微秒内的游标续页、筛选条件绑定、时间范围、租户上下文拒绝和 CSV 安全投影。10,000 行导出成功，10,001 行拒绝，只有成功导出产生审计。截止点前 1 微秒的记录清除，截止点及之后的记录保留。最旧一行已锁时仍能删除后续两条，两 Worker 并发各处理两条，模拟删除计数不符后整批回滚。
- 单节点 JIT 验证未覆盖整个候选窗口长期锁定时的进度、跨节点故障或容量。按 §3.36 的检索条件仍有 332 行候选，Identity 占 52 行。其中清理器的原四库分支已确认有独立分布式分支，故待分类为 331 行，Identity 占 51 行。下一步核对 Host 和租户用户、成员及活动角色选择。

### 3.41 T4 迁移摘要与通知投递回归

- 本批复查 §3.40 的失败时发现两库的步骤清单止于 399，已有 400、401 使用未加反引号的表名。通过 `node eng/distributed-schema-steps.mjs` 生成两库摘要，保留此前步骤。[结构校验](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/DistributedBaseline.cs)允许裸表名或配对的反引号，仍仅接收规定字符集的 `fn_` 标识符。未更改积分或增长业务脚本。
- [安装测试](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.cs)按提供程序清单核对完整记账数量，在 346 张冻结基线表与记账表之外逐张检查增量建表。另检查 400 至 402 的 7 张表在完整库全部存在，精简预设全部排除。
- 复跑冻结到 403。用 `dotnet build -c Release -p:FullNetAotAnalysis=false` 构建，0 警告、0 错误。以 `--filter` 选择 `Reject_mysql_history_then_install_engine_specific_baseline`、`Distributed_notification_hosted_delivery`、`Distributed_authentication_events` 各两库，使用 `--minimum-expected-tests 6 --timeout 28m`，通过 6 项，0 失败、0 跳过，退出码 0。两库的完整与精简安装、重复执行、结构漂移拦截、就绪检查、通知续扫及认证事件均通过。`DatabaseSchemaRequirementsTests` 6 项单测通过。§3.40 与 §3.41 去重后通过 12 项单测、10 项实库用例。
- 复跑程序集 SHA-256 前 16 位为集成测试 `BBE346E60132F925`、迁移 `98F182365FBA7F6A`、Dapper `10958CB889B81EFF`、Identity `FF3BF88A4787C7BA`。`pnpm test:integration:partitions` 核对 2,503 项，其中迁移 698 项，分片无遗漏或重复。计数包含其他会话新增的用例，仅执行本批过滤范围。
- 冻结后共享工作区新增 404，已同步两个 `.steps` 文件，`node eng/distributed-schema-steps.mjs --check`、单步摘要及表名解析检查通过。404 未纳入上述实库执行范围。

### 3.42 T2、T5 用户、成员、活动角色和工作流办理人选择

- 2026-12-30 使用快照 `distributed-identity-selections-1230`，基线为 `main` 的 `c71ce23c`。为[平台与租户用户、成员目录](../../../src/Modules/Full.NET.Modules.Identity/HostUsers/)、[活动角色目录](../../../src/Modules/Full.NET.Modules.Identity/Roles/ActiveRoleDirectory.cs)和[工作流办理人目录](../../../src/Modules/Full.NET.Modules.Identity/Workflow/WorkflowRoleMemberDirectory.cs)显式登记 TiDB 与 OceanBase 语句。用户、成员和工作流角色列表在乘法前将页码提升至 64 位，活动角色目录保留最大偏移 100,000 的限制。
- 平台显式指定租户的用户和管理员查询仍要求 Host 上下文。租户用户目录按账号归属或活动角色关系筛选，成员目录要求当前租户的活动成员关系和活动平台账号。工作流按角色限量取人曾漏查成员状态，现先关联活动成员再限量。角色并集分页、指定用户交集、单人校验和按角色取人统一排除租户系统预设角色。有效但无人可选的角色仍返回空列表，无效或越界的角色不返回键。
- [两库用例](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.IdentitySelections.cs)由管理员在独立临时库造数，业务查询账号只有必需的读取权限。覆盖跨租户同名用户和角色、多角色去重、停用账号和角色、预设角色残留关联、极大页码、成员版本及暂停后的即时失效。[既有四库用例](../../../tests/Full.NET.IntegrationTests/Identity/IdentitySelectionDirectoryTests.cs)验证 SQL Server、MySQL、PostgreSQL 和 Oracle 分页，以及同一用户在成员关系建立前后的办理人资格。
- Release JIT 构建使用 `-p:FullNetAotAnalysis=false`，0 警告、0 错误。`HostUserDirectoryTests` 4 项和 `WorkflowRoleSelectionDirectoryTests` 11 项均通过。实库使用 `--minimum-expected-tests 16 --timeout 42m`，16 项通过，0 失败、0 跳过，退出码 0。包括新增的 6 项、两库完整与精简安装 2 项，以及身份预设加入 223 后的平台查询、角色成员、数据范围与在线会话、认证事件 8 项回归。该轮完整安装覆盖至 405。
- 集成测试程序集 SHA-256 前 16 位为 `D9EA6E40B6D0387F`，迁移为 `48B6177F42DC5AB9`，Identity 为 `CCAC1523A72EDCC3`。该构建的 `pnpm test:integration:partitions` 发现 2,510 项，其中迁移 700 项、基础设施 1,222 项，无遗漏或重复。分片检查只做发现。单节点结果不覆盖 Native AOT、跨节点故障或容量。
- 按 §3.36 复查，剩余 322 行候选，分布于 207 个文件，Identity 占 42 行。扣除 §3.40 已确认的独立清理分支，待分类 321 行，其中 Identity 41 行。下一步核对租户成员管理和本人租户邀请查询。

### 3.43 T4 迁移 406 和 407 安装补验

- 共享工作区在 §3.42 的构建冻结后增加 406、407。同步两库步骤摘要后，首次补验构建在 PostgreSQL 接管测试遇到 CS8602，后续重建在增长模块遇到 CS0246。未修改其他会话的测试或业务代码。复用已有 Release JIT 输出，逐一核对两库迁移程序集中的基线、增量 SQL 和数据层嵌入的步骤摘要，确认与截至 407 的文件内容一致。
- 集成测试程序集 SHA-256 前 16 位为 `910D3014D37BA032`，迁移为 `A77C6D2CD7632429`，MySQL 协议数据层为 `03C9B5DB548DA659`。只执行 `Reject_mysql_history_then_install_engine_specific_baseline`，使用 `--minimum-expected-tests 2 --timeout 23m`。TiDB、OceanBase 两项通过，0 失败、0 跳过，退出码 0。两项属于 §3.42 的安装用例复跑，未重复计入唯一用例数。
- 此后新增的 408 已同步至两个步骤清单，`node eng/distributed-schema-steps.mjs --check` 通过。408 尚未实库安装，补验也未覆盖增长业务流程或当前整个工作区的重新构建。

### 3.44 T2、T5 租户成员管理与本人邀请

- 2026-12-30 快照 `distributed-identity-invitations-1230`，基线为 `main` 的 `c71ce23c`。[成员与邀请管理](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageTenantMembers/TenantMembershipQueryService.cs)的两处分页显式登记两库语句，偏移在乘法前转换为 64 位。列表和详情仍从当前可信租户绑定范围，管理列表按记录状态筛选。
- [本人邀请](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageMyTenantInvitations/MyTenantInvitationQueryService.cs)要求提供数据库选项，消除两库误选 SQL Server 分页的路径。按当前用户标识、邀请状态和统一的 UTC 时刻取页，再使用 Tenancy 契约一次解析当页去重的租户，不跨请求缓存。沿用原有分页语义，`Total` 统计身份模块匹配的候选，响应项另行排除非活动租户，可能出现不足一页的结果。
- [六库共用场景](../../../tests/Full.NET.IntegrationTests/Identity/TenantInvitationQueryTests.cs)覆盖跨租户详情拒绝、分页边界、同邮箱未绑定、其他账号、已撤销、到期临界点和已接受待激活邀请。[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.TenantInvitations.cs)使用独立只读账号查询，预设包含租户目录和套餐外键依赖。

- 六库服务层用例均通过。TiDB 和 OceanBase 使用实库租户目录和只读账号。邀请解析单测确认单页去重、每次重新读取活动状态。SQL Server、MySQL 既有接口测试原先把事后填写相同资料邮箱视作绑定凭据，与现行授权条件冲突。[接口断言](../../../tests/Full.NET.IntegrationTests/Identity/TenantMembershipAssertions.cs)调整为验证未绑定记录不可见、按 ID 接受被拒、持令牌接受成功，以及撤销后持令牌仍被拒。

### 3.45 T4 分布式迁移的索引和历史活动日

- [迁移执行器](../../../src/BuildingBlocks/Full.NET.Migrations.DbUp/DistributedBaseline.cs)从内置建索引语句提取所属表，执行后重新记录表结构摘要。412 的历史活动日回填按原文核对步骤摘要，只改变数据。预设加载阶段检查活动规则表和积分申请表是否入选，避免写入迁移记录后才发现缺少目标表。
- [升级场景](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.ActivityDate.cs)从 400 预设升级到 412，检查登录与工作流原件按活动日回填、人工原件不回填、重复执行和删除索引后的结构漂移拒绝。
- 410 的第二条建表语句带有前导空行。结构识别忽略前导空白，摘要与执行保留原始文本。OceanBase SLIM 镜像内置 256 MB 数据文件，412 在线建索引时返回空间不足。仅在两项建索引测试的独立临时容器内扩到 2 GB。隔离测试进程通过 `FULLNET_TEST_REPOSITORY_ROOT` 指定当前源码根目录。
- 重新构建 Release JIT，0 警告、0 错误。两库完整安装至 417、精简预设、412 升级与索引漂移、身份目录回归共 6 项通过。加上 §3.44 的六库查询，本次 14 项中通过 12 项，另外 2 项接口断言单独复跑。程序集 SHA-256 前 16 位为集成测试 `0C8BCB6154FD1780`、迁移 `47F329E0644F4897`、Identity `A101EF7BE08C5DC6`。应用模块的业务流程不在迁移安装结论内。
- 单独运行 `TenantInvitationQueryTests` 和 `DatabaseSchemaRequirementsTests` 共通过 10 项单测，0 跳过。对隔离程序集执行 `verify-integration-shards.mjs --assembly` 发现 2,536 项，其中迁移 704 项、基础设施 1,242 项，无遗漏或重复。统计包含其他会话新增用例，仅执行过滤范围。

### 3.46 T4、T5 接口回归与 418 安装补验

- §3.44 的接口断言修正后，执行 SQL Server 和 MySQL 的 `Tenant_membership_invitation_returns_standard_contract`，两项均通过，0 失败、0 跳过。与 §3.45 合并去重后，本批通过 10 项单测、14 项实库测试。Release JIT 集成程序集 SHA-256 前 16 位为 `2733F85271626777`，迁移为 `8286479027BD1D73`，Identity 保持 `A101EF7BE08C5DC6`。该构建的分片发现检查核对 2,546 项，其中基础设施 1,252 项，迁移 704 项，无遗漏或重复。
- 复用上述构建额外执行两库 418 安装。TiDB 通过，OceanBase 首次补验返回 `Server out of disk space`。同一构建重跑，两项均通过，耗时 7 分 33 秒。首次失败未保留完整现场，无法断定失败的具体 SQL。
- 重跑时，OceanBase 审计记录显示 412 索引创建成功。此后后台合并阶段 `GV$OB_SERVERS` 报告数据文件已用空间从 182 MiB 跳至 2,044 MiB，稍后降至 212 MiB。日志出现 `STORAGE.BLKMGR` 分配失败和 `-4184`。容器文件系统仍有约 902 GiB 空闲。即使重跑通过，2 GiB 数据文件也没有足够空间应对这一峰值。
- [临时容器准备](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.cs)仅为完整安装和 412 升级两类测试预留 8 GiB，轮询实际数据文件容量后再执行迁移。生产连接和部署参数无变化。

### 3.47 T2、T5 平台注册方式分页

- 快照 `distributed-identity-registration-1230`。[平台查询](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageRegistrationWays/RegistrationWayQueryService.cs)为计数和列表显式登记两库参考 SQL，保留 `HostOnly`，分页偏移量按 64 位计算。
- [六库共用场景](../../../tests/Full.NET.IntegrationTests/Identity/RegistrationWayQueryTests.cs)检查异租户同名记录、启用状态、名称筛选、排序、极大页码、详情与租户上下文拒绝。[分布式实库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.RegistrationWays.cs)单独启用 147 注册方式预设，查询账号只读。
- 2026-12-30 Release JIT 隔离构建通过，0 警告、0 错误。集成测试、Identity 和迁移程序集 SHA-256 前 16 位依次为 `0001FB3A9EF626C3`、`3EE7D67B07242215`、`8286479027BD1D73`。分片发现核对 2,552 项，迁移 706 项、基础设施 1,256 项，无遗漏或重复。
- 定向执行 10 项实库测试，耗时 10 分 17 秒，全部通过，0 跳过。SQL Server、MySQL、PostgreSQL、Oracle、TiDB、OceanBase 各通过 1 项注册方式查询，后两库各复跑 418 完整与精简安装、412 升级及漂移拦截。与 §3.46 去重后，累计通过 10 项单测和 20 项实库测试。
- OceanBase 完整安装容器在 SLIM 启动、扩容生效前已出现空间告警。确认 8 GiB 后，约每 8 秒采样一次，最高观测到 5,164 MiB，随后回落至 248 MiB，采样期间未见新增 `-4184`。结果只适用于这次单节点测试，不能作为生产容量结论。
- 按 §3.36 条件复查，205 个文件仍有 319 行候选，其中 Identity 占 38 行。扣除 §3.40 已确认的清理分支，待分类 318 行，其中 Identity 37 行。下一步核对平台 API 密钥、LDAP 和 OAuth 提供程序的管理查询。正式准入、Native AOT、多节点及容量状态不变。

### 3.48 T2、T5 平台 API 密钥、LDAP 与 OAuth 管理查询

- 2026-12-30 快照 `distributed-identity-access-settings-1230`，基线 `main` 的 `c71ce23c`。[API 密钥](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostApiKeys/HostApiKeyQueryService.cs)、[LDAP](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageLdapConnections/LdapConnectionQueryService.cs) 和 [OAuth](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageOAuthProviders/OAuthProviderQueryService.cs) 对计数、分页显式登记两库参考 SQL，偏移量按 64 位计算。继续使用 `HostOnly`，API 密钥查询同时要求用户位于平台范围且无租户标识。
- LDAP 与 OAuth 的管理列表和详情使用独立投影，SQL 不读取绑定密码密文和客户端密钥密文。完整记录在末尾追加凭据列，保留原操作路径。[静态读取器](../../../src/Modules/Full.NET.Modules.Identity/Persistence/IdentityDapperAotMaterializerContributor.cs)与 SQL 列序逐列核对，LDAP 为 17 / 18 列，OAuth 为 11 / 12 列。管理查询不更改响应契约。
- [六库场景](../../../tests/Full.NET.IntegrationTests/Identity/AccessSettingsQueryTests.cs)验证平台与租户用户的同名密钥、LDAP 租户和状态过滤、同名 OAuth 提供程序的稳定分页、极大页码、租户上下文拒绝及完整记录的凭据字段。[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.AccessSettings.cs)预设增加 031、149、151，写入合成数据后切换为只读账号。未连接外部目录或身份提供程序。

- [投影单测](../../../tests/Full.NET.UnitTests/Identity/AccessSettingsProjectionTests.cs)3 项通过。Release JIT 实库场景 6 项通过，0 失败、0 跳过，耗时 2 分 29 秒。SQL Server、MySQL、PostgreSQL、Oracle、TiDB 和 OceanBase 各执行 1 项。Identity 的 Debug AOT 条件构建及两项 Release JIT 测试项目构建均为 0 警告、0 错误。
- 集成测试、Identity 和迁移程序集 SHA-256 前 16 位为 `1C92D33D08583FE1`、`6489E937F335E7A1`、`BB33E2AA04D00107`。分片发现核对 2,564 项，其中迁移 708 项，基础设施 1,266 项，无遗漏或重复，计数包含其他会话新增测试。该程序集包含 419，分布式实库仅执行身份预设，完整安装证据仍截至 418。
- [静态绑定架构测试](../../../tests/Full.NET.ArchitectureTests/NativeAotStaticBindingRulesTests.cs)中 Identity 的行物化注册和参数绑定检查 2 项通过。本批合计 11 项通过，未执行全量测试、Native AOT 宿主发布或多节点验证。
- 按 §3.36 复查，202 个文件共 316 行候选，其中 Identity 占 35 行。扣除 §3.40 的独立清理分支，待分类 315 行，其中 Identity 34 行。下一步核对 OIDC 客户端、授权和登出投递查询。

### 3.49 T2、T5 OIDC 客户端、授权和登出状态

- 2026-12-30 快照 `distributed-identity-oidc-1230`，基线 `main` 的 `65e8b5b3`。[客户端](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageOidcClients/OidcClientQueryService.cs)和[平台授权](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageOidcAuthorizations/OidcAuthorizationQueryService.cs)的计数与分页显式登记分布式参考 SQL，偏移量按 64 位计算。管理端查询保持 `HostOnly`。客户端摘要排除密钥、签名材料和协议设置，授权摘要排除扩展属性。
- [本人授权](../../../src/Modules/Full.NET.Modules.Identity/Features/MyOidcAuthorizations/Endpoint.cs)继续从已认证主体读取 `sub`，只查询本人的有效永久授权并恢复请求原有租户上下文。[登出状态](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageOidcLogoutDeliveries/Endpoint.cs)按创建时间及主键降序最多返回 100 条，查询排除投递目标、用户、会话和租约。读取与重试的权限分开，重试写入和审计逻辑不变。
- [六库场景](../../../tests/Full.NET.IntegrationTests/Identity/OidcManagementQueryTests.cs)检查分页、筛选、无应用关联的授权、平台查询在租户上下文下拒绝、本人授权的用户隔离和 101 条投递记录的截断。[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.OidcManagement.cs)在身份预设中追加 302，按独立只读账号执行查询。本人授权及登出列表直接调用 GET 处理方法，未启动外部身份提供程序，也未触发网络投递。

- [字段检查](../../../tests/Full.NET.UnitTests/Identity/OidcManagementProjectionTests.cs)3 项、[静态绑定检查](../../../tests/Full.NET.ArchitectureTests/NativeAotStaticBindingRulesTests.cs)2 项通过。Identity 在 Debug AOT 编译条件下构建通过。首次集成构建发现 OIDC 和并行开发的 Jobs 测试缺少事务命名空间引用。修正 OIDC 引用后，首轮隔离构建暂时排除该 Jobs 文件，六库各通过 1 项。Jobs 文件修复后恢复默认编译范围，Release JIT 构建 0 警告、0 错误，复测 6 项全部通过，0 跳过，耗时 2 分 23 秒。本批合计去重后 11 项通过。
- 默认构建的集成测试、Identity、迁移程序集 SHA-256 前 16 位依次为 `79573656850B9E5C`、`14BCBDAFE24252E5`、`FD06C53BD08984EF`。分片发现检查核对 2,578 项，其中迁移 710 项、基础设施 1,278 项，含并行任务新增用例，无遗漏或重复。程序集包含 421，分布式实库只验证身份预设，完整安装证据仍截至 418。未验证完整 HTTP 管线、Native AOT 发布或多节点行为。
- 按 §3.36 条件复查，198 个文件中共 312 行候选，Identity 占 31 行。扣除 §3.40 已确认的独立清理分支，待分类 311 行，其中 Identity 30 行。下一步核对 OIDC 协议存储的应用、授权、作用域与令牌查询。

### 3.50 T2、T5 OIDC 协议存储

- 2026-12-30 快照 `distributed-identity-oidc-stores-1230`，基线 `main` 的 `65e8b5b3`。[存储 SQL 解析器](../../../src/Modules/Full.NET.Modules.Identity/Oidc/Stores/IdentityOidcStoreSqlResolver.cs)为应用、授权、作用域、令牌的分页，回调和资源查找，原子兑换及两类保留清理逐项登记 TiDB、OceanBase 参考语句。未知提供程序在选取 SQL 时拒绝执行，清理不再回落到 SQL Server。
- [协议 SQL](../../../src/Modules/Full.NET.Modules.Identity/Persistence/IdentityOidcSql.cs)的 SQL Server JSON 数组查找仅接受字符串，使用二进制排序规则并核对字节长度，区分大小写和尾空格。协议存储保留原有 `HostOnly` 作用域、兑换时的授权状态与版本检查、清理时的 500 行上限及授权引用条件。
- [六库场景](../../../tests/Full.NET.IntegrationTests/Identity/OidcProtocolStoreTests.cs)使用可控时钟检查四种分页、回调和资源名、同版本授权码及刷新令牌的竞争兑换、事务回滚、已撤销授权拒绝、保留期边界和重复清理。[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.OidcProtocolStores.cs)只给测试账号授予场景涉及的读写权限，使用 216 身份协议预设。

- [解析器单测](../../../tests/Full.NET.UnitTests/Identity/OidcStoreSqlResolverTests.cs)3 项通过。SQL Server、MySQL、PostgreSQL、Oracle、TiDB、OceanBase 各通过 1 项六库场景，另有 SQL Server 和 MySQL 原有的 `Oidc_stores_enforce_redemption_and_revocation` 回归各 1 项通过。实库 8 项耗时 3 分 12 秒。本批共计 11 项通过，0 失败、0 跳过。清理用例验证可删与保留条件，未压测 500 行批次上限。
- Identity 模块 Debug AOT 条件构建、默认范围 Release JIT 集成及单测项目构建均为 0 警告、0 错误。集成测试、Identity、迁移程序集 SHA-256 前 16 位依次为 `A99BDC70B4E4894F`、`6F5D7F7A8B46A6F5`、`889DFDB5DF3AE843`。分片发现核对 2,584 项，迁移 712 项、基础设施 1,282 项，无遗漏或重复。程序集包含 422，本批分布式实库仅验证身份预设，完整安装证据仍截至 418。未验证多节点切换、原生宿主发布或容量。
- 按 §3.36 复查，197 个文件中共 302 行候选，Identity 占 21 行。扣除 §3.40 已确认的独立清理分支，待分类 301 行，其中 Identity 20 行。下一步核对 OIDC 登出投递的发布、租约、失败重试和保留清理。

### 3.51 T2、T5 OIDC 登出发布、租约和保留清理

- 2026-12-30 快照 `distributed-oidc-logout-1230`，基线 `main` 的 `65e8b5b3`。[发布与消费](../../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcLogoutPublisher.cs)继续使用事务 Outbox，消费时按中心会话和客户端去重。目标查询先去重再读取客户端配置，避免在长 JSON 列上执行 DISTINCT。
- [投递 Worker](../../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcLogoutDelivery.cs)对到期候选和重试耗尽操作显式选择方言。[成功与失败写回](../../../src/Modules/Full.NET.Modules.Identity/Persistence/IdentityOidcLogoutSql.cs)同时要求领取标识相同、状态仍为待处理且租约尚未到期。目的地限制、退避时长、八次领取上限和同一通知的稳定 `jti` 保持不变。
- [签名节点](../../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcKeyGovernance.cs)的材料登记、节点上报、过期清理与就绪查询，以及[保留清理](../../../src/Modules/Full.NET.Modules.Identity/Retention/IdentityOidcRetentionRunner.cs)的登出记录、浏览器会话、令牌和授权均显式使用配置的提供程序。已禁用的清理任务仍不访问数据库。
- [六库场景](../../../tests/Full.NET.IntegrationTests/Identity/OidcLogoutDeliveryTests.cs)使用独立作用域和进程内 HTTP 接收器。模拟投递在途、租约到期、另一 Worker 接管后返回 503、退避重试成功及最后一次领取时进程中断。[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.OidcLogout.cs)增加 Outbox、签名策略、浏览器会话和节点治理预设，使用按表授权的临时账号。

- [保留清理单测](../../../tests/Full.NET.UnitTests/Identity/IdentityOidcRetentionTests.cs)6 项通过。实库耗时 3 分 33 秒，SQL Server、MySQL、PostgreSQL、Oracle、TiDB、OceanBase 各通过 1 项新场景。另在 SQL Server 与 MySQL 各通过 1 项登出、1 项保留清理及 2 项签名治理回归。共 14 项实库、6 项单测，0 失败、0 跳过。
- Identity 的 Debug AOT 条件构建与 Release JIT 集成、单测项目构建均为 0 警告、0 错误。集成测试、Identity、迁移程序集 SHA-256 前 16 位依次为 `6CE47E0EC2611B6C`、`2AA71ECFF5717494`、`889DFDB5DF3AE843`。分片发现核对 2,590 项，其中迁移 714 项、基础设施 1,286 项，无遗漏或重复。程序集包含 422，分布式实库执行身份预设，完整安装证据仍截至 418。
- 本批的 Worker 接管使用进程内独立作用域，未验证外部依赖方、真实多节点故障、Native AOT 发布或容量。按 §3.36 复查，193 个文件共 294 行候选，其中 Identity 占 13 行。扣除 §3.40 已确认的独立清理分支，待分类 293 行，其中 Identity 12 行。下一步核对 OIDC 授权时的用户、租户成员及会话锁定与客户端播种。

### 3.52 T2、T5 OIDC 租户授权锁定与客户端播种

- 2026-12-30 快照 `distributed-oidc-authority-1230`，基线 `main` 的 `65e8b5b3`。[授权服务](../../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcAuthorizationService.cs)要求显式注入数据库选项，在创建应用会话的同一事务中调用[租户授权检查](../../../src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcTenantAuthorization.cs)。TiDB、OceanBase 显式选择主机角色与权限、活动成员、中心会话三条锁定语句，持锁后校验用户、安全戳和有效期。PostgreSQL 的外连接锁定排除了权限表，因此依赖切换权限时另行锁定并复查授权行。
- [客户端种子](../../../src/Modules/Full.NET.Modules.Identity/Seeding/IdentityOidcClientSeedContributor.cs)与在线发布共用[签名密钥写入选择](../../../src/Modules/Full.NET.Modules.Identity/Persistence/IdentityOidcKeyGovernanceSql.cs)。重复执行 Baseline 保留管理员修改和既有密钥登记，拒绝把同一个密钥标识绑定到不同公钥。
- [六库场景](../../../tests/Full.NET.IntegrationTests/Identity/OidcTenantAuthorizationTests.cs)在两个独立事务中分别执行撤销和发行检查，验证撤销跨租户切换权限、移除成员、撤销中心会话时的等待与提交后拒绝。另验证普通成员不能访问其他租户、旧安全戳被拒、客户端初次播种和重播。[TiDB 与 OceanBase 入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.OidcTenantAuthorization.cs)使用身份迁移预设和按表授权的临时账号。
- 5 项定向单测通过。12 项实库测试耗时约 3 分 10 秒，SQL Server、MySQL、PostgreSQL、Oracle、TiDB、OceanBase 各通过 1 项新场景，SQL Server 与 MySQL 各通过协议授权、租户间切换、策略重播及签名激活持久化 3 项回归。合计 17 项，0 失败、0 跳过。
- Identity Debug AOT 条件构建、Release JIT 集成与单测项目构建均为 0 警告、0 错误。集成测试、Identity、迁移程序集 SHA-256 前 16 位依次为 `2B4F73FAB2B737A0`、`A697A64A0F49E857`、`889DFDB5DF3AE843`。分片发现 2,604 项，其中迁移 716 项、基础设施 1,298 项，无遗漏或重复。本批新增 6 项，另有 8 项来自工作区其他改动。程序集包含 422，分布式完整安装证据仍截至 418。
- 本批未验证分布式数据库的完整 HTTP 授权流程、多节点故障、Native AOT 发布或容量。按 §3.36 复查，191 个文件共 290 行候选，扣除 §3.40 已确认的独立清理分支后待分类 289 行，其中 Identity 8 行。下一步核对开放客户端的访问控制、可观测性和管理查询。

### 3.53 T2、T5 开放客户端管理查询、访问日志与每日配额

- 2026-12-30 快照 `distributed-open-access-1230`，基线 `main` 的 `65e8b5b3`。[应用列表](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageOpenAccessClients/OpenAccessClientQueryService.cs)和[访问日志](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageOpenAccessClients/OpenAccessClientObservabilityService.cs)的总数与分页查询显式登记 TiDB、OceanBase 参考语句，并使用 64 位偏移量。[日志密钥查询](../../../src/Modules/Full.NET.Modules.Identity/Persistence/OpenAccessClientObservabilitySql.cs)与详情、用量使用相同的平台用户限制，排除异常绑定至租户用户的应用。
- [配额统计](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageOpenAccessClients/OpenAccessClientAccessSupport.cs)在建立 Host 上下文前可用，按公开密钥标识的指纹和 UTC 自然日汇总 API Key 与签名认证。窗口包含起点、排除次日零时。失败记录计入失败次数，只有成功记录消耗配额。
- [六库场景](../../../tests/Full.NET.IntegrationTests/Identity/OpenAccessClientQueryTests.cs)覆盖筛选、极大页码、跨应用日志隔离、异常租户绑定、租户上下文拒绝、跨日和不限额应用。[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.OpenAccessClients.cs)在身份预设中选入 031、138、140，使用仅能读取必要表和追加认证审计的临时账号执行查询与配额检查。
- 首轮 SQL Server、MySQL 的 OpenAPI 契约测试无法从隔离输出目录定位仓库。[契约断言](../../../tests/Full.NET.IntegrationTests/Api/OpenApiIdentityOpenAccessClientsContractAssertions.cs)改用现有 `FullNetApiFactory.FindRepositoryRoot()` 读取同一份契约，保留路径及操作检查。重新构建后复跑 10 项实库，耗时 2 分 56 秒。SQL Server、MySQL、PostgreSQL、Oracle、TiDB、OceanBase 各通过 1 项新场景，SQL Server 与 MySQL 各通过开放客户端及签名认证 2 项 API 回归。另有 4 项单测通过，最终 14 项均无失败或跳过。
- Identity Debug AOT 条件构建、Release JIT 集成与单测项目构建均为 0 警告、0 错误。集成测试、Identity、迁移程序集 SHA-256 前 16 位依次为 `696C2C0D8E0E2057`、`47ED357F460DA2F4`、`889DFDB5DF3AE843`。分片发现 2,612 项，其中迁移 718 项、基础设施 1,304 项，无遗漏或重复。本批新增 6 项，另有 2 项来自工作区其他改动。程序集包含 422，分布式完整安装证据仍截至 418。
- 本批未验证分布式库端到端 HTTP 认证、并发配额上限、Native AOT 发布或容量。按 §3.36 复查，188 个文件共 287 行候选，扣除 §3.40 已确认的独立清理分支后待分类 286 行，其中 Identity 5 行。下一步核对超级管理员查询与变更事务。

### 3.54 T2、T5 超级管理员审计与最后一名保护

- 2026-12-30 快照 `distributed-super-administrator-1230`，基线 `main` 的 `65e8b5b3`。TiDB、OceanBase 显式登记超级管理员审计限量查询及平台保护角色锁的参考语句。[查询服务](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageSuperAdministrators/SuperAdministratorQueryService.cs)、[角色锁](../../../src/Modules/Full.NET.Modules.Identity/Persistence/IdentitySql.cs)
- 撤销角色与停用或退役账号可能同时减少活动超级管理员人数。授予、撤销、停用和退役在各自事务内先获取同一角色锁，再核对操作者资格或剩余人数。停用和退役先锁角色，再锁目标账号。授予和撤销继续在变更事务中轮换安全戳、撤销刷新会话并写入审计。[角色变更](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageSuperAdministrators/SuperAdministratorService.cs)、[账号管理](../../../src/Modules/Full.NET.Modules.Identity/Features/ManageHostUsers/HostUserManagementService.cs)
- 六库场景通过独立连接验证反向撤销、撤销与停用、撤销与退役。竞争事务在保护角色锁释放后重新检查资格或人数。另核对重复授予、活动管理员列表、审计限量、目标与操作者、租户上下文拒绝及刷新会话撤销。分布式两库使用按表授权的临时账号，预设选入 005、006、403，验证身份基线与 403 增量各执行一次。[六库场景](../../../tests/Full.NET.IntegrationTests/Identity/SuperAdministratorDatabaseTests.cs)、[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.SuperAdministrators.cs)
- 首轮实库的两处分布式预设把迁移数预期定成一条，四个既有提供程序的退役测试则使用了已有租户成员关系的引导账号。修正脚本数和测试数据后，10 项实库全部通过，耗时约 3 分 32 秒。包含六库各一项新场景，以及 SQL Server、MySQL 各两项原有并发和用户管理契约测试。隔离输出下的用户管理契约检查复用已有仓库定位方法。另有 10 项定向单测通过，最终验证 20 项，0 失败、0 跳过。[用户管理契约断言](../../../tests/Full.NET.IntegrationTests/Api/OpenApiHostUsersContractAssertions.cs)
- Identity Debug AOT 条件构建、Release JIT 集成与单测项目构建均为 0 警告、0 错误。集成测试、Identity、迁移程序集的 SHA-256 前 16 位依次为 `A60DEC22E5234570`、`F7756D57AE0C168D`、`03B9BF8311201AF5`。分片发现 2,619 项，其中迁移 720 项、基础设施 1,309 项，无遗漏或重复。本批新增 6 项，另有 1 项来自工作区其他改动。程序集包含 423，分布式完整安装证据仍截至 418。
- 本批实库证据覆盖独立连接并发。Native AOT 发布、多节点故障及容量仍待对应验收。按 §3.36 复查，186 个文件共 285 行候选，扣除 §3.40 已确认分支后，待分类 284 行，其中 Identity 3 行，分布于账号挑战对账、组织用户单元投影及临时状态清理。

### 3.55 T2、T5 Identity 后台对账、组织投影和临时状态清理

- 2026-12-30 快照 `distributed-identity-background-1230`，基线 `main` 的 `65e8b5b3`。账号挑战对账显式选择 TiDB、OceanBase 的数据库主键分页语句，仍由条件更新保护已受理、已对账和未到期的数据。[对账执行器](../../../src/Modules/Full.NET.Modules.Identity/Features/AccountChallenges/AccountChallengeReconciliationRunner.cs)
- 组织用户单元投影要求载荷租户与消息信封一致。信封由 Outbox 或 CDC 分发器传入，投影按租户、分配标识和源版本写入，重复和乱序消息不覆盖新状态。[投影消费者](../../../src/Modules/Full.NET.Modules.Identity/Features/OrganizationUnitProjection/OrganizationUserUnitChangedIntegrationEventHandler.cs)
- Nonce 和 OAuth 临时状态清理显式选择两库的有界删除语句。每轮对两张表使用同一 UTC 截止时点，每表最多十批，每批最多 500 行。[清理任务](../../../src/Modules/Full.NET.Modules.Identity/Retention/IdentityEphemeralStateRetentionHostedService.cs)
- 六库共用场景覆盖对账分页、竞争受理、二次遍历、投影错租户、乱序、事务回滚和重放，以及跨批清理和过期边界。分布式入口选入 042、151、221、363，使用按表授权的临时账号。[六库场景](../../../tests/Full.NET.IntegrationTests/Identity/IdentityBackgroundJobsTests.cs)、[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.IdentityBackgroundJobs.cs)
- 30 项定向单测通过。六库各通过 1 项新场景，SQL Server 和 MySQL 各通过挑战对账与迁移恢复 2 项回归。首轮实库耗时约 3 分 27 秒，两项迁移恢复回归因旧 Webhook 测试数据缺少必填的 `SigningKeyId` 中止。补齐测试数据后两项复跑通过，耗时约 13 秒。最终 10 项实库和 30 项单测均通过。[迁移恢复回归](../../../tests/Full.NET.IntegrationTests/Migrations/Migration273PerformanceBatchRecoveryTests.cs)
- Identity Debug AOT 条件构建、Release JIT 集成与单测项目最终均为 0 警告、0 错误。Growth 与 Points 的并行改动曾阻塞构建，源码修正后最终实库使用工作区源码构建，无需临时输入。集成测试程序集 SHA-256 前 16 位为 `D1EA5CB646DB4E3C`，迁移回归复跑程序集为 `93E460A27A8CDFD8`。两轮的 Identity 和迁移程序集摘要一致，前 16 位分别为 `CFD4F415F11950FC`、`8AA5BAEDF2C8D20E`。
- 分片发现 2,626 项，其中迁移 722 项、基础设施 1,314 项，无遗漏或重复。本批新增 6 项，另有 1 项来自工作区其他改动。程序集包含 424，分布式完整安装证据仍截至 418。Native AOT 实际发布、消息链路多节点故障与容量继续由各自环节验收。
- 按 §3.36 复查，183 个文件有 282 行候选。Identity 唯一命中是 §3.40 已确认的独立清理分支，因此本轮检索范围内 Identity 无待分类项，其余模块共有 281 行候选。沿用 §3.36 的顺序，后续检查 Tenancy 的平台租户、套餐和订阅查询。

### 3.56 T2、T5 平台租户、套餐与订阅查询

- 使用快照 `distributed-tenancy-queries-1231`，基线 `main` 的 `65e8b5b3`，2026-12-31 完成验收。平台租户列表、套餐列表与详情、订阅历史分页共四处显式登记 TiDB 与 OceanBase。订阅查询要求注入数据库选项，保留按目标租户、状态和订阅标识过滤的规则。[租户查询](../../../src/Modules/Full.NET.Modules.Tenancy/Features/ManageHostTenants/HostTenantQueryService.cs)、[套餐查询](../../../src/Modules/Full.NET.Modules.Tenancy/Features/ManageHostTenantPackages/HostTenantPackageQueryService.cs)、[订阅查询](../../../src/Modules/Full.NET.Modules.Tenancy/Features/ManageTenantSubscriptions/TenantSubscriptionQueryService.cs)
- 套餐分配数继续包含仍有绑定的停用租户，与套餐禁用保护采用同一口径。本批纠正了字段说明。六库用例覆盖筛选字符的字面匹配、状态筛选、排序分页、极大页码、无套餐关联、历史订阅、其他租户同状态数据排除及租户上下文访问拒绝。两库预设选入租户目录和套餐依赖 010、018 以及订阅 226，查询使用按表授权的只读账号。[套餐契约](../../../src/Modules/Full.NET.Modules.Tenancy/Contracts/TenancyTenantPackageContracts.cs)、[六库用例](../../../tests/Full.NET.IntegrationTests/Tenancy/TenancyManagementQueryTests.cs)、[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.TenancyManagementQueries.cs)
- 15 项订阅查询单测和 14 项实库测试均通过，实库耗时约 4 分 52 秒。包含六库各一项新场景，SQL Server 与 MySQL 各通过平台租户管理及订阅筛选两项 API 回归，四个正式库各通过套餐 API 契约回归。合计 29 项，0 失败、0 跳过。两个 OpenAPI 契约断言使用现有仓库定位入口，以支持隔离构建。[租户契约断言](../../../tests/Full.NET.IntegrationTests/Api/OpenApiHostTenantsContractAssertions.cs)、[套餐契约断言](../../../tests/Full.NET.IntegrationTests/Api/OpenApiHostTenantPackagesContractAssertions.cs)
- Tenancy Debug AOT 条件构建、Release JIT 集成与单测项目构建均为 0 警告、0 错误。集成测试、Tenancy、迁移程序集的 SHA-256 前 16 位依次为 `A57F2D858BAF8F5E`、`381164662DF5CBD6`、`6FBFC1CED17D011D`。分片发现 2,632 项，其中迁移 724 项、基础设施 1,318 项，无遗漏或重复。程序集包含 425，分布式完整安装证据仍截至 418。
- TiDB 与 OceanBase 验收覆盖真实数据库查询服务。两库的 HTTP 全流程、Native AOT 发布及容量仍由对应环节验收。按 §3.36 复查，180 个文件有 278 行候选，扣除 §3.40 已确认分支后有 277 行待分类，其中 Tenancy 6 行，涉及套餐报价、订阅计费和到期处理、配额对账。

### 3.57 T2、T5 套餐报价、订阅计费与到期扫描

- 2026-12-31 使用快照 `distributed-subscription-billing-1231`，基线 `main` 的 `65e8b5b3`。套餐报价读取、创建账单时冻结条款、付款和退款回执的账单锁，以及到期租户分页均显式登记 TiDB 与 OceanBase。沿用 §3.18 已验收的租户根锁和本地事务。[套餐报价](../../../src/Modules/Full.NET.Modules.Tenancy/Features/SubscriptionBilling/TenantPackageOfferService.cs)、[账单创建](../../../src/Modules/Full.NET.Modules.Tenancy/Features/SubscriptionBilling/TenantSubscriptionBillingService.cs)、[回执应用](../../../src/Modules/Full.NET.Modules.Tenancy/Features/SubscriptionBilling/TenantSubscriptionBillingService.Apply.cs)、[到期扫描](../../../src/Modules/Full.NET.Modules.Tenancy/Features/SubscriptionBilling/TenantSubscriptionExpirySweep.cs)
- 六库场景使用合成回执，覆盖改价后保留原报价、错误金额拒绝、配额基线缺失时回滚、并发重复付款、重复退款及暂停租户的试用到期。TiDB 与 OceanBase 使用限定表权限的账号，加载报价、账单、权益、配额与审计所需迁移预设。[六库场景](../../../tests/Full.NET.IntegrationTests/Tenancy/SubscriptionBillingDatabaseTests.cs)、[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.SubscriptionBilling.cs)
- 23 项定向单测和 10 项实库通过，实库耗时约 2 分 51 秒。六个提供程序各通过 1 项新场景，SQL Server 和 MySQL 各通过 2 项有无更换套餐的续期回归。合计 33 项，0 失败、0 跳过。两库实测保留订阅根锁、配额已用量、权益来源和审计原子性。测试使用合成回执进入 Tenancy 权威服务，真实支付渠道及端到端回调由专项验收验证。
- Tenancy Debug AOT 条件构建、Release JIT 集成与单测项目构建均为 0 警告、0 错误。集成测试、Tenancy、迁移程序集 SHA-256 前 16 位依次为 `46F3E9335DD4C5EB`、`6B8485681B6D5B06`、`6FBFC1CED17D011D`。分片发现 2,638 项，其中迁移 726 项、基础设施 1,322 项，无遗漏或重复。本批新增 6 项。程序集包含 425，分布式完整安装证据仍截至 418。
- 按 §3.36 复查，176 个文件有 274 行候选，扣除 §3.40 已确认分支后有 273 行待分类。Tenancy 剩余 2 行，涉及配额预留指标标识修复与用量基线对账。

### 3.58 T2、T5 配额预留指标标识修复与用量基线对账

- 使用快照 `distributed-quota-reconciliation-1231`，基线 `main` 的 `65e8b5b3`，2026-12-31 验收。历史预留按 ID 分页，为未绑定记录查找同租户、同编码的默认周期指标，写入仍要求指标标识为空且版本一致，不重算配额计数。[预留修复](../../../src/Modules/Full.NET.Modules.Tenancy/Features/ReconcileQuotaReservationMetricIds/TenantQuotaMetricIdReconciliationService.cs)
- 基线对账在写入模式下更新已有指标或补建活跃租户的缺失指标。预留量非零、席位操作未结算或版本已变化的记录保留原状态。并发补建遇到唯一键冲突时复查目标指标，确认已存在才计为本轮未写入，保留先提交的数据。六库场景用两条数据库连接交错写入，同时验证试运行、分页、重跑、席位权威用量、仅汇总 ready 文件及租户上下文拒绝。[基线对账](../../../src/Modules/Full.NET.Modules.Tenancy/Features/ReconcileQuotaUsageBaseline/TenantQuotaUsageBaselineService.cs)、[六库用例](../../../tests/Full.NET.IntegrationTests/Tenancy/QuotaReconciliationDatabaseTests.cs)
- TiDB 首轮在基线 `UNION ALL` 查询遇到字符排序规则冲突，移出字符串列后又出现 UUID 列按字节数组返回。两库最终使用租户表左连接指标表，直接投影原始 Binary16 列。候选仍包含有当前指标的租户，以及缺少指标的活跃租户。本轮用受限账号执行 501 条同租户待修复预留、不同租户记录与仅有其他周期的记录。[分页 SQL](../../../src/Modules/Full.NET.Modules.Tenancy/Features/ReserveTenantQuota/Persistence/TenantQuotaSql.cs)、[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.QuotaReconciliation.cs)
- 8 项定向单测通过。首轮 14 项实库中，TiDB 用例失败，其余 13 项通过。修正后两库定向复跑均通过，耗时约 52 秒。最终记录 14 项实库通过，包含六库各一项新场景及 SQL Server、MySQL 各四项 API 回归。
- Tenancy Debug AOT 条件构建、Release JIT 集成与单测项目构建通过。首轮集成测试和 Tenancy 程序集 SHA-256 前 16 位分别为 `01C73818F58D5BDA`、`5B3954789FA60266`，最终复跑为 `E6F23AC32C2DFC68`、`71FBD502A44DFE87`。迁移程序集两轮均为 `4F43904D488A897B`。分片发现 2,644 项，其中迁移 728 项、基础设施 1,326 项，无遗漏或重复。程序集包含 428，分布式完整安装证据仍截至 418。
- 按 §3.36 复查，174 个文件有 272 行候选。其中 1 行已在 §3.40 确认，余下 271 行待分类。本轮检索范围内 Tenancy 候选清零。

### 3.59 T2、T5 文档查询、授权、预览与清理

- 使用快照 `distributed-document-1231`，基线为 `main` 的 `65e8b5b3`。§3.36 在完成 Tenancy 后没有指定唯一顺序，本轮按候选表顺序核对 Document 的 26 行，另检查反向检索发现的预览任务领取入口。
- 已登记文档、版本、权限快照、访问日志、统计、最近文档搜索、分享、预览任务与回收站的方言。分享筛选将 Binary16 文档标识格式化为带连字符的 UUID，保留部分匹配。权限替换在原文档锁与事务内逐条绑定 UUID，继续校验文档版本并记录审计。[分享分页](../../../src/Modules/Full.NET.Modules.Document/Persistence/DocumentShareSql.cs)、[权限替换](../../../src/Modules/Full.NET.Modules.Document/Features/ManageHostDocumentPermissions/HostDocumentPermissionManagementService.cs)
- 分布式预览 Worker 先读取有界候选，再按主键以 `FOR UPDATE NOWAIT` 尝试锁定并复查任务状态和租约。写入和读取结果必须与持锁的任务集合一致。版本保留查询直接投影 UUID 列，回收站永久删除及版本裁剪继续在事务内发布引用释放事件。[预览领取](../../../src/Modules/Full.NET.Modules.Document/PreviewTasks/DocumentPreviewTaskRunner.cs)、[版本保留 SQL](../../../src/Modules/Full.NET.Modules.Document/Persistence/DocumentVersionRetentionSql.cs)
- 按 §3.36 复查，159 个文件有 250 行原始匹配。扣除 Calendar、Settings、Document 已显式覆盖两库的 4 行和 §3.40 已确认的 1 行后，还有 245 行待分类。Document 在本轮检索范围内没有待分类项。
- 2026-12-31 定向实库用例 12 项全部通过，无跳过，耗时约 4 分钟。六库各运行一项文档场景，SQL Server 和 MySQL 各运行三项既有回归，覆盖旧版本写入冲突、按当前权限过滤查询和日志、预览租约恢复。TiDB 与 OceanBase 使用受限业务账号，并通过独立连接占用首个候选，验证 Worker 领取下一项、租约到期后重新领取，以及旧版本任务写入被拒绝。两库同时验证 UUID 筛选、授权快照、版本裁剪、Outbox 引用释放和分享会话过期清理。[六库场景](../../../tests/Full.NET.IntegrationTests/Document/DocumentProviderDatabaseTests.cs)、[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Document.cs)
- Document Debug AOT 条件构建和 Release JIT 集成构建通过，均为零警告、零错误。集成测试、Document、迁移程序集 SHA-256 前 16 位分别为 `D6E5D5A662C0BB85`、`D14C72693F97811A`、`31DB830274CD1708`。构建期间共享 `main` 推进至 `eab6f8f76`，实库批次涉及的 Document 实现与用例源码摘要保持一致。分片发现 2,653 项，其中迁移 730 项、基础设施 1,333 项，无遗漏或重复。程序集包含 430，分布式完整安装的现有证据截至 418。
- 分享分页的 3 个模板均保持 Host 作用域，定向 SQL 构造门禁使用实库批次的 Document 程序集验证通过。全局目录检查首轮构建被并行 Growth 改动中的 `ICommandTransaction` 编译错误拦截。复用已构建引用后，全局检查因 Points、Mall 的 `RecoverySql.cs` 同名歧义中止。[Document 定向门禁](../../../tests/Full.NET.ArchitectureTests/GlobalSqlStatementCatalogTests.cs)

### 3.60 T2、T5 Workflow 分页、协作授权与运行方言

- 使用快照 `distributed-workflow-1231`，基线为 `main` 的 `6d577067b`。核查 §3.36 的 17 行候选及反向检索发现的分支。实例和恢复任务分页、运营查询、抄送、日志、签名与附件、退回快照和相对延时显式登记两库方言；一并核对待办、审批、投票、领取池、工作日历和后台扫描。§3.19 至 §3.23 已验收的分布式恢复领取与租约方案继续使用既有专用语句。
- 两库按 Binary16 调用标识读取有界授权证明。实例、本人待办与已办、领取池、恢复及运营查询在计数与分页阶段复核当前准入、绑定摘要、授权版本和策略摘要。新增 18 个分布式语句登记，保持同一作用域和筛选语义。[协作过滤](../../../src/Modules/Full.NET.Modules.Workflow/Persistence/WorkflowCollaborationListSql.cs)、[证明生成](../../../src/Modules/Full.NET.Modules.Workflow/Features/WorkflowCollaborationListAuthorization.cs)、[全局语句目录](../../../contracts/architecture/global-sql-statements.json)
- 沿 §3.36 复查，147 个文件有 233 行原始匹配。扣除已显式登记的 4 行与 §3.40 确认的 1 行，余下 228 行待分类。Workflow 的正向候选在本轮范围内清零。
- 首轮定向实库 16 项中 10 项通过。PostgreSQL 与 Oracle 的协作查询原先漏掉 `JSON_CONTAINS` 第三个参数，已补上指定路径的字符串成员判断。TiDB 与 OceanBase 的完整安装在业务用例开始前被独立 Growth 增量 423、425 的 SQL 与步骤清单摘要不一致拦截。定向 Workflow 用例改用模块基线对象与 UUID 契约的明确预设，继续复查同一 Worker 入口。[路径翻译](../../../src/BuildingBlocks/Full.NET.Data.Providers/ProviderExpressions.cs)
- 复跑 16 项定向实库用例全部通过，零跳过，耗时约 8 分 24 秒。六库各运行一项新场景，TiDB 和 OceanBase 各复验一项实际后台恢复，SQL Server 和 MySQL 各复验协作目标、人工退回、耐久延时与工作日历 4 项。两库使用写入权限限于夹具所需表的账号，Workflow 预设选中 40 个源脚本，TiDB 和 OceanBase 各实际安装一份裁剪基线。SQL 步骤清单分别匹配 257 步、259 步。[六库场景](../../../tests/Full.NET.IntegrationTests/Workflow/WorkflowProviderDatabaseTests.cs)、[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.WorkflowDialects.cs)、[后台恢复回归](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.WorkflowRecovery.cs)
- 两轮 Workflow Debug AOT 条件构建与 Release JIT 集成构建均通过，零警告、零错误。第二轮集成测试、Workflow、迁移程序集摘要前 16 位为 `784A040146BA68FC`、`F01993D106C9F7B7`、`39BB95900B711887`。分片发现 2,659 项，其中迁移 732 项、基础设施 1,337 项，无遗漏或重复。构建包含 432，Workflow 业务证据来自模块预设，完整安装证据仍截至 418。
- 冻结程序集的定向 SQL 目录检查 7 项通过，覆盖 Workflow 协作授权、实例和待办分页、领取池、恢复任务及运营查询登记，包含 1 项同组的租户目录基准用例。[定向目录检查](../../../tests/Full.NET.ArchitectureTests/GlobalSqlStatementCatalogTests.cs)

### 3.61 T2、T5 Auditing 查询、导出与保留清理

- 快照 `distributed-auditing-1231`，基线 `main` 的 `2e62dfffa`。核查 §3.36 的 16 处候选与反向分支。为日志分页、访问游标、详情、趋势、导出和工作台登记两库语句。分页偏移在乘法前提升到 64 位，保留原时间窗、排序和 Host 作用域。[访问页和游标](../../../src/Modules/Full.NET.Modules.Auditing/Features/QueryHostAccessLogs/HostAccessLogQueryService.cs)、[导出](../../../src/Modules/Full.NET.Modules.Auditing/Features/ExportHostAuditLogs/HostAuditLogExportService.cs)
- 保留清理与详情清理在两库先读取有界候选，再按主键 `FOR UPDATE NOWAIT` 领取。锁定和写入均复核到期条件，写入行数不符时回滚。每个短事务最多探测 4,000 个候选，日志保留继续按四类轮转，详情清理保留日志摘要。两库检查点沿用单行原子更新并拒绝旧观察结果覆盖新状态，清理指标使用独立数据库标签。[保留领取](../../../src/Modules/Full.NET.Modules.Auditing/Retention/AuditingRetentionClaims.cs)、[共享检查点](../../../src/Modules/Full.NET.Modules.Auditing/Retention/AuditDetailsCleanupCheckpointStore.cs)
- Auditing AOT 条件构建通过。使用当前 Auditing、Dapper、DbUp 和仓库场景构建隔离的 Release MSTest 入口。TiDB 8.5.5 与 OceanBase CE 4.3.5.6 各 1 例通过，使用精简迁移基线和专用账号。SQL Server、MySQL、PostgreSQL、Oracle 同场景复跑 4/4 通过，零跳过，退出码 0。SQL Server 与 MySQL 首轮的连接串和迁移参数错误来自临时夹具，修正夹具后通过。Auditing 源码和用例摘要 `6a0f0e34fb11fd50`。[六库场景](../../../tests/Full.NET.IntegrationTests/Auditing/AuditingProviderDatabaseTests.cs)、[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Auditing.cs)
- 实库覆盖同一时间戳的游标续页、大偏移、工作台和趋势、导出、Host 作用域、四类日志截止时间及详情到期。两库并发场景验证清理跳过被锁行并在下批补清，检查点拒绝旧观察结果覆盖较新状态。本轮 Auditing 方言分支已核查完毕。
- 仓库标准 Release 集成入口定向 12 项均有通过记录。六库共用场景与 SQL Server、MySQL 保留清理回归首轮通过 8 项。访问日志和操作日志断言复用测试宿主的仓库根目录定位逻辑后，SQL Server、MySQL HTTP 合约回归 4/4 通过，零跳过，退出码 0。Docker 重启中断的那轮补跑未计入结果。使用修复后的程序集运行 `verify-integration-shards.mjs`，分片完整且互斥。
- 五个 Auditing 单元测试类通过隔离的 Release MSTest 入口执行，31/31 通过，零跳过，退出码 0。标准单元工程构建受 Reporting 和 Jobs 的编译错误阻塞，审计单元用例已用原测试源码和模块程序集完成验证。

### 3.62 T2、T5 Organization 机构目录、隶属权限与事务方言

- 快照 `distributed-organization-0101`，基线 `main` 的 `1bb245493`。核查 §3.36 的 16 处候选及反向分支。机构、职位、职级和任职分页、职位导出、Workflow 目录、Identity 投影游标、Host 引用及后台恢复登记两库语句。保留机构领导权的行锁与汇报关系的租户门闩，机构、职位和职级分页在计算偏移前提升为 64 位。
- 两库的公告成员数和活动机构校验按完整租户与机构键匹配，用户机构隶属的总数与分页共用固定宽度 UUID 谓词。租户绑定、Host 用户过滤、空数据范围拒绝与机构子树仍由原有边界落实。更新两条全局只读语句和两条受控后台查询的登记。[成员 SQL](../../../src/Modules/Full.NET.Modules.Organization/Persistence/OrganizationMembershipSql.cs)、[隶属 SQL](../../../src/Modules/Full.NET.Modules.Organization/Features/ManageTenantUserUnits/Queries/TenantUserUnitListSql.cs)
- 定向实库验收分批 8/8 通过。SQL Server、MySQL、PostgreSQL、Oracle 的同场景及两项既有隶属列表回归通过 6 项。TiDB 8.5.5 与 OceanBase CE 4.3.5.6 使用精简预设、专用业务账号独立通过 2 项。各预设有 22 个基线步骤与职称、人员标签两个有序增量。两库精简夹具曾缺少标签表、读取授权和成员目录注册，均已补齐并完成复跑。六库场景覆盖跨租户组合拒绝、成员去重、空范围、子树可见性、目录分页、投影游标、领导权冲突、汇报成环拒绝和注册意图恢复。[六库场景](../../../tests/Full.NET.IntegrationTests/Organization/OrganizationProviderDatabaseTests.cs)、[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Organization.cs)
- Release AOT 条件构建、标准 Release 集成构建、分片检查及模块表访问和受控查询架构检查通过。全局 SQL 架构扫描因 Points 和 Mall 的 `RecoverySql.cs` 同名而提前终止，Organization 新登记的四条 SQL 已按源码核对。复跑源码摘要 `de4c06b6fcecd34c`，集成程序集摘要 `1e70a38c0a7a3d46`。

### 3.63 T2、T5 Files 文件目录、引用对账与 Blob 回收

- 以 §3.36 的剩余模块顺序接续 Files。快照 `distributed-files-0101`，基线 `main` 的 `b8f8559db`。12 处候选显式登记 TiDB 和 OceanBase 的分页、目录树与祖先深度、文件行锁、租户资源有界释放和后台扫描语句。文件行锁继续由调用事务持有，引用与文件清理仍按原状态、龄期和持久化存储定位复核。
- Workflow 读取能力的三处分派将两库纳入其现有 MySQL 语句路径，复核签发者、接收者、调用标识与到期时点。两库精简预设各核对 8 个基线步骤及外键依赖。
- 定向实库 **8/8 通过**，零跳过，退出码 0。TiDB 8.5.5、OceanBase CE 4.3.5.6、SQL Server、MySQL、PostgreSQL 和 Oracle 各通过一项共用场景，另通过 SQL Server、MySQL 两项本地 Blob 回收回归。实库核对筛选续页、目录深度、事务内文件行锁、过龄引用释放、未知 Provider 墓碑保留且后续文件可回收、租户文件对账和跨作用域读取拒绝。[六库场景](../../../tests/Full.NET.IntegrationTests/Files/FilesProviderDatabaseTests.cs)、[两库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.Files.cs)
- Files AOT 条件构建、标准 Release 集成构建和分片结构检查通过。集成程序集摘要 `b6112005a206e0e4`，作用域源码摘要 `427af208a21ea68a`。从本轮 Files 候选和反向分支中未发现待分类项。

### 3.64 T2、T5、T6 Jobs 调度、任务领取与分页方言

- 沿 §3.36 的待核查顺序接续 Jobs。快照 `distributed-jobs-0101`，基线 `main` 的 `be7061dc9`。核查管理分页、积压、终态清理和实例心跳，显式登记两库语句，使用 64 位分页偏移。
- 分布式库使用有界候选页和主键 `NOWAIT` 逐条尝试锁定。领取与派发沿用控制行锁，执行更新复核租约、重试时点、更新行数与租约回读，派发复核计划版本及关联定义的启用和并发配置。候选窗口耗尽时由 Worker 下一轮续扫，只有事务提交后才推进游标。任务处理仍在领取提交之后执行。[执行领取](../../../src/Modules/Full.NET.Modules.Jobs/Execution/JobExecutionRunner.cs)、[计划派发](../../../src/Modules/Full.NET.Modules.Jobs/Scheduling/JobScheduleDispatcher.cs)
- 两库精简预设各核对 7 个基线语句及 8 个增量。两库均用按表授权的运行账号验证，覆盖锁住首屏后续扫、双 Worker 不重复执行、定义并发上限、过期租约重领、延迟重试隔离、积压、心跳和终态清理。[六库场景](../../../tests/Full.NET.IntegrationTests/Jobs/JobsProviderDatabaseTests.cs)、[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.JobsDialects.cs)
- Jobs 的 Debug AOT 分析构建通过，0 警告、0 错误，模块程序集 SHA-256 为 `DABE6A11B8F7A333EAEA290487E053FCF7D74B7E8A24CB861102DC7F8BD11BB7`。
- 2027-01-01 使用 Release JIT 集成程序集集中验收，0 警告、0 错误。TiDB 与 OceanBase 用例 2 项，SQL Server、MySQL、PostgreSQL、Oracle 共用场景 4 项，四库既有并发限制回归 4 项。实库 10/10 通过，零跳过，退出码 0，耗时 3 分 39 秒。
- Release 程序集 SHA-256 为 Jobs `099E892EAB0044742772669F19F3F5A6567A73350AF7D018F0B4D446D94CE282`，集成测试 `324D3AD7A36F8AE59B247A75D290B6204C0AE4E2B2AD0488FE6773C2E66A547B`，迁移 `3DCA6274FC2D163C51CC728C4B4CBBD3503BDF6651E03B79F44D58BD8D7AC52E`。集成发现验证新增用例归属，合计 2689 项，迁移分片 742 项、基础设施分片 1357 项，无遗漏或重复。
- T5 登记 Jobs 单节点实库证据。T6 的多节点故障切换、容量和生产切流门禁仍待验证。

### 3.65 T2、T5、T6 Reporting 管理分页、授权与导出领取

- 沿 §3.36 接续 Reporting。任务快照 `distributed-reporting-0101`，基线为 `main` 的 `8e3d65be0`。补齐数据源、报表定义、发布版本、租户授权、导出分页和本人游标列表的两库方言，数据源页偏移使用 64 位整数。定义级授权使用根行锁并复核 Host 作用域、目标租户状态和授权版本。
- 分布式导出队列先读取有界候选页，再以租户和主键执行 `NOWAIT`。按 ID 执行使用相同锁定与资格复核。候选页无法领取时在事务提交后保存续扫位置；新租约写入后复核行数和租约回读。[导出 SQL](../../../src/Modules/Full.NET.Modules.Reporting/Persistence/ReportingExportTaskSql.cs)、[Worker 领取](../../../src/Modules/Full.NET.Modules.Reporting/Features/ManageExportTasks/ReportingExportTaskRunner.cs)
- 两库精简预设各核对 9 条冻结基线语句及其 8 张表。两库使用按表授权的运行账号。六库实库用例覆盖分页总数与空页、授权授予与撤回、租户和游标隔离、双 Worker 竞争、过期租约接管及锁住首屏后的续扫。[六库场景](../../../tests/Full.NET.IntegrationTests/Reporting/ReportingProviderDatabaseTests.cs)、[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.ReportingDialects.cs)
- Release JIT 集成构建与 Reporting Debug AOT 分析构建均通过，0 警告、0 错误。集成发现验证合计 2695 项，迁移分片 744 项、基础设施分片 1361 项，各分片无遗漏或重复。
- 2027-01-01 首轮发现夹具未给独立续租作用域注册活动租户解析器，补齐后复跑 12/12 通过，零跳过，退出码 0，耗时 4 分 55 秒。Reporting 范围内 10 项均通过，包括新增六库场景 6 项、分布式发布目录 2 项和 SQL Server/MySQL 取消与领取竞争 2 项。同名过滤额外命中 2 项 ImportExport 用例，均通过。
- 最终程序集 SHA-256 为 Reporting Release `6E4D97A1A999F513B458D8FA596F5F0FA85A2A7502885526C6530DEA1C26986C`、集成测试 `8EB9245D9F7D0EA0D183A21D9E1396CBA084EC642F1DE193FD2778FE195CF016`、迁移 `25D72A5E00B4AEFA79E99E212D3881F043A1713828C0285964CF3F74724329D2`、Reporting Debug AOT `3175135413E6478F1871CFBDFF26FD06572DD7A99463DC95530EABA5417C1F25`。
- T5 登记 Reporting 单节点实库证据。T6 的多节点故障切换、容量和生产切流门禁仍待验证。

### 3.66 T2、T5、T6 SerialNumbers 分页、计数与审批方言

- 接续 §3.36 的 SerialNumbers，任务快照 `distributed-serialnumbers-0101`，基线为 `main` 的 `4c68179b6`。两库显式选用规则分页和变更行锁，核查审批命令已有的非 SQL Server 行锁分支。
- 两库在同一事务先锁规则，再按 Host 或可信租户及 UTC 重置桶读取计数、初始化或推进，写入分配流水。计数桶和幂等流水按已有唯一索引的完整键查找。新桶、重放及上限判断共享规则锁，同一规则跨租户串行，不同规则独立推进。Global SQL 精确登记 Host 计数和规则边界。[取号实现](../../../src/Modules/Full.NET.Modules.SerialNumbers/Features/AllocateSerialNumbers/SerialNumberAllocator.cs)、[SQL 目录](../../../contracts/architecture/global-sql-statements.json)
- 两库精简预设各核对 9 条基线语句、5 张表、3 个外键与 387 的 2 条增量语句。实库场景覆盖多调用竞争、Host 和租户作用域、幂等回放、重置桶、耗尽、外层回滚、审批启用与补偿。[六库场景](../../../tests/Full.NET.IntegrationTests/SerialNumbers/SerialNumbersProviderDatabaseTests.cs)、[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.SerialNumbersDialects.cs)
- SerialNumbers Debug AOT 分析构建通过，0 警告、0 错误，模块程序集 SHA-256 为 `1F276D9797F54876DC42021B0358C9272A780A1AFF216E89C06181E1D576D9A1`。
- 复用冻结的 Release JIT 编译产物，PDB 校验本批 5 个 C# 文件与编译输入一致，检查 Oracle 驱动闭包。对编译产物使用生产作用域守卫与目录校验，12 条 Global SQL 目录与 4 条新增租户 SQL 通过。定向分片精确发现 8 项，无遗漏或重复。全仓分片集合互斥完整，现有消息分片发现 134 项，配置为 132 项，因此全量发现数相差 2 项。
- 2027-01-01 定向实库 8/8 通过，零跳过，退出码 0，耗时 3 分 13 秒。SQL Server、MySQL、PostgreSQL、Oracle、TiDB、OceanBase 共用业务场景各 1 项，387 启用审批迁移回归两库各 1 项。TiDB 与 OceanBase 使用按表授权的账号，验证锁住一条规则时另一条规则仍可推进。
- Release JIT SHA-256 为 SerialNumbers `5C8FF366FFC5E1F396EAB6E551413137DE127262454E3F112CE931F90CFAC5B7`、集成测试 `EAA6E1E1981BA73F1FFC5FC326EFB95C874E90B3ECCDAF2936E905FBE2877E01`、迁移 `4F1CB393BE6D237705E031C186AEC730ED04426DCE81ECE04E6C3326692AA8FB`。
- T5 登记 SerialNumbers 单节点实库证据。T6 的多节点故障切换、容量和生产切流门禁仍待验证。

### 3.67 T2、T5、T6 Webhooks 扇出、领取与投递历史方言

- 接续 §3.36 的 Webhooks，任务快照 `distributed-webhooks-0101`，基线 `main` 的 `d4aa6bb5f`。两库显式登记扇出额度、目标筛选、历史和尝试分页的参考 SQL。候选读与领取更新使用相同的待投递状态参数。
- 两库使用一条有界参数化批写保存扇出，事件正文只绑定一次，保留原订阅和事件幂等键。Worker 先读有界候选，再对投递主键执行 `NOWAIT`，事务内复核当前资格并同时写入尝试记录。候选首屏无法领取时提交后续扫，外发在领取提交后执行。[扇出 SQL](../../../src/Modules/Full.NET.Modules.Webhooks/Features/DeliverWebhooks/Persistence/WebhookDeliveryBatchInsertSql.cs)、[领取与状态推进](../../../src/Modules/Full.NET.Modules.Webhooks/Features/DeliverWebhooks/WebhookDeliveryBatchProcessor.cs)
- 两库精简预设各核对 6 条冻结基线语句及 5 张表。实库场景覆盖多目标扇出和去重、停用和租户隔离、分页、重试时点、过期租约接管和首屏锁冲突续扫。[六库场景](../../../tests/Full.NET.IntegrationTests/Webhooks/WebhookProviderDatabaseTests.cs)、[分布式入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.WebhooksDialects.cs)
- 复用冻结的 Release JIT 产物。PDB 核对 7 个生产文件和 2 个测试文件与编译输入一致，保留 Oracle 驱动闭包。对编译产物执行仓库 SQL 构造扫描，验证 500 条扇出仍共用一个正文参数。定向分片发现 8 项，迁移 2 项、基础设施 4 项、双库 API 各 1 项，无遗漏或重复。
- 首轮 8 项中，原有四库的 6 项通过。TiDB 和 OceanBase 均在扇出语句的连接结尾报语法错误。已为 SELECT 添加明确的 WHERE 边界，2027-01-01 两库定向复跑 2/2 通过，耗时 32 秒，退出码 0。按用例去重，本批实库 8/8 通过，零跳过。
- 修正后的 Webhooks Debug AOT 分析构建通过，0 警告、0 错误，程序集 SHA-256 为 `F98BFEF49FBBED5298CD47ED933639F7D06A8AFF72D9869B6804C3CBA8E56F5F`。
- 全仓分片集合互斥完整，现有基础设施和消息分片的发现数分别高于配置 4 项和 2 项。
- 复测仅替换 Webhooks Release 模块，PDB 比较确认 38 个生产源文件只改变扇出 SQL。再次执行 SQL 构造扫描后，两库按表授权的实库用例通过，验证了首屏锁冲突续扫及过期租约接管。
- 最终 Release JIT SHA-256 为 Webhooks `16BDA188EA9CF19FD935291570E9A71F1033C7633E510AC699F6BD9DD0EB21FA`、集成测试 `E40C1741CED7B9BBCC6EB3FC8CA87B419F2C7621B8215681914E3FF2C008B1B9`、迁移 `AEAD960454C04B2E530ADEFCD2B315527C87D6A2455167A4E5824C6143E2D974`。
- T5 登记 Webhooks 单节点实库证据。T6 的多节点故障切换、容量和生产切流门禁仍待验证。
- 待投递状态参数修复已独立提交至 `main` 的 `9f489e083`。完整 Webhooks 方言适配依赖同一工作区内待提交的分布式提供程序与队列基础。

### 3.68 T2、T4、T5 Regions 分页、区域树与导入

- 任务快照 `distributed-regions-0101`，基线为 `main` 的 `9f489e083`。TiDB 与 OceanBase 显式登记分页、最新导入清单、区域树和删除根行的 SQL。分页偏移量使用 64 位计算。树查询以递归谓词控制深度，在结果层最多读取 10,001 个节点，超限后返回原有业务错误。
- 子树删除在区域树修订号的事务锁内复核根行版本，读取后代，按已有区域编码唯一索引分批解除父键和删除，最后按版本删除根行。未匹配的版本、删除数量冲突及写入错误均使事务回滚。[查询实现](../../../src/Modules/Full.NET.Modules.Regions/Features/ManageAdministrativeRegions/AdministrativeRegionQueryService.cs)、[删除实现](../../../src/Modules/Full.NET.Modules.Regions/Features/ManageAdministrativeRegions/AdministrativeRegionManagementService.cs)
- 沿用两库既有行政区域冻结基线和 385 树修订号迁移。新增按表授权的 TiDB 和 OceanBase 用例，与四个正式提供程序的区域生命周期用例共同构成六项定向实库验收。两库新增用例包含大偏移分页、树深度和节点预算、跨批子树删除、父级循环拒绝、版本冲突回滚、过期预览拒绝和最新导入清单。[实库入口](../../../tests/Full.NET.IntegrationTests/Migrations/MySqlProtocolEngineBoundaryTests.RegionsDialects.cs)
- Regions Debug AOT 分析构建通过，0 警告、0 错误。程序集 SHA-256 为 `329B90CD6A9CCE85DA889BE39115E4B9BE5A81B357095CA5B7C7B8484E5A6C68`。
- Release JIT 首轮构建通过，0 警告、0 错误。PDB 核对三份生产文件与一份测试文件均匹配，定向发现六项，SQL Server、MySQL API 分片各一项，基础设施分片和迁移分片各两项。
- 本批在迁移和完整分片各增加两项。完整分片集合无遗漏或重复，当前工作区的完整分片实际发现 2,728 项、配置为 2,709 项，基础设施实际发现 1,388 项、配置为 1,369 项。矩阵结构检查另报告 389 号迁移未登记。
- 2027-01-01 首轮实库发现六项，TiDB 8.5.5 和 OceanBase CE 4.3.5.6 各通过一项，零跳过。两库按表授权场景均完成冻结基线与 385 增量，验证了分页、树预算、修订号回滚、分批删除和导入清单。T5 已登记两库单节点证据。
- 首轮四个原有提供程序的 API 用例均在定位 OpenAPI 契约文件时失败。隔离输出目录没有源码根祖先，契约测试已复用宿主测试工厂的仓库根定位方法。[契约测试](../../../tests/Full.NET.IntegrationTests/Api/OpenApiRegionsAdministrativeRegionsContractAssertions.cs)
- 首轮实库 Release JIT SHA-256 为 Regions `5CB255C53C985F3993A6C26BB4AB0C5F5EE96A94569584D267F7493D90FE230B`、集成测试 `E8E60E8B3ED9FD6E7075641BF0F7051505A7E6233A8E5FA4BDAD70ED1188ADCD`、迁移 `883B8D1A052A4E047BD44031BD8365E9043BA7E2412020525867178B3CE6E819`。
- 四库 API 回归复跑 4/4 通过，零跳过，耗时 1 分 41 秒，退出码 0。按用例去重，本批定向实库 6/6 通过。复跑的 Release JIT 构建为 0 警告、0 错误，PDB 核对三份生产文件和两份测试文件与编译输入一致。
- API 复跑 Release JIT SHA-256 为 Regions `82E8465A9C5C1ECF368820DE56C5734C7E135407EB7C7580A01C40762FD4A489`、集成测试 `48AF6397167458F756C753A789B61D9F1EB69DF361369AF7211A2EFE946D8A45`、迁移 `545F2248036EA4CD758011923312E41C221548990B2AD98FD11D596BE9E206A2`。

## 4. 停止与回退条件

1. 发现目标库或租户不符、迁移状态冲突、隔离失效、事务不原子、锁所有权失效或提交结果不明时，停止受影响路径，保留脱敏记录并核对数据。另一库可独立推进。
2. 缺少真实环境、零发现、跳过或失败均不得记为通过。缺少多节点证据时单列未验证项，不能用 MySQL 或单节点冒烟结果补齐。
3. 尚未写入业务数据时，可停止新宿主并恢复原部署配置。已有写入时先停写、核对业务数据、Outbox、消费进度和备份恢复点，明确差异处理并验证一致性后再恢复服务。禁止直接切回旧连接、自动清库或执行未授权的数据搬迁。
