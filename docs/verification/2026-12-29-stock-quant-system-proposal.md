# Full.NET 多市场量化系统方案（A 股、港股、美股、日股、印度股、越南股、黄金与虚拟币）

**v2.2 · 2026-12-30 · Full.NET 商业化量化平台总体设计方案（待实施与验证）**

**公式平台是普通用户和专业研究人员使用量化系统的核心入口之一。** 普通用户从模板、可视化条件或自然语言出发，专业研究人员从公式脚本和因子实验出发。两条路径共用行情、计算、解释、回测和预警能力。有权用户可以从一只股票的入选原因追溯到获准查看的公式版本与数据时点，交易权限另行审批。

**v2.2 组合核算与模拟执行**　区分[持仓跟踪和完整记账](#manual-ledger)，补齐[模拟成交价格](#paper-price)、[自动调仓防重](#rebalance-identity)、[正式净值](#nav-cutoff)和[组合恢复](#portfolio-recovery)。新增 Q241–Q270，共 270 个拟执行场景。首批仍为 A 与 B1。

**v2.1 多组合管理**　首期加入[组合中心](#portfolio-center)。同一用户可独立跟踪多个持仓方案，按权重调仓，从[公式选股创建组合](#portfolio-formula)，并[对比净值、盈亏和回撤](#portfolio-nav)。补充[估值与存储预算](#portfolio-capacity)及 Q221–Q240。

**商业目标为 OceanBase 交易主库和 ClickHouse 分析库。** 首期研究与模拟用 PostgreSQL 17，交易账本只写当前环境唯一的权威主库。OceanBase 须先通过业务运行、连接安全和故障恢复验收。ClickHouse 承载行情、因子、交易统计和经营报表，StarRocks 保留为复杂报表的备选。

**计算技术路线**　[首期采用 .NET 11 与 C#](#compute-language)，Python 用于隔离研究和模型训练。Rust 仅作为计算热点的候选实现，按[同机对照和收益测算](#rust-benchmark)决定是否采用。第 10.2 节 Q177–Q182 覆盖性能、正确性与回退。

**v2.0 审查修订**　新增[账户接管与期初账](#account-onboarding)、[人工与条件交易](#order-entry)、[跨账户限额](#group-risk)以及[影子交易](#shadow-trading)。补齐[行情仲裁](#feed-arbitration)、[研究可信度](#research-validity)、[资源计量](#usage-cost)及[分级恢复](#recovery-targets)。该版新增 Q183–Q220。实盘按账户、产品与通道独立放行。

**基础流程**　把行情归档、公式计算、实时预警和账户执行连成可核对的流程。重点见[共享采集与归档](#feed-coverage)、[公式兼容与自定义指标](#formula-compatibility)、[从选股到调仓](#signal-lifecycle)和[多账户与券商通道](#execution-gateway)。第 10.2 节的 Q107–Q122，分别标明首期、通道联调和后续扩展的验收范围。

**全球数据源选型**　[六个股票市场](#market-sources)与[黄金、虚拟币](#alternative-sources)分别列出历史回补和盘中接入渠道。[公司主数据与财务](#fundamental-sources)说明如何按公告时点回放，[采购与授权](#feed-procurement)列出历史目标和研究价格。第 10.2 节 Q123–Q130 按实际接入产品验收。

**低成本接入与行情压缩**　[免费接口](#free-data)按市场列出可取周期、额度和用途。[传输与列式存储](#bar-encoding)区分短键 JSON 与持久化编码，[两组压缩实验](#bar-compression-test)给出实测字节数及待验证容量目标。第 10.2 节 Q131–Q136 用于核对免费数据缺口、精度和查询代价。

**全球时间规范**　[交易日历与决策时钟](#time-policy)确定交易日、实际时段和策略可见时刻，[时间字段](#time-storage)规定跨库精度与 UTC 语义，[显示时区](#time-display)仅影响呈现。第 10.2 节 Q137–Q144 覆盖夏令时、跨日、回放与交收边界。

**客户端规划**　[各端定位与技术选型](#client-platforms)区分运营后台、投资者 Web、Flutter 和 uni-app 四套主要前端工程。[实时同步](#client-sync)规定跨端恢复和计算边界，[本地交易网关](#local-trading-gateway)按券商要求独立部署。见[交付顺序](#client-delivery)及第 10.2 节 Q145–Q154。

**用户体系**　[个人、机构、平台与机器身份](#user-system)共用统一认证基础。会员决定[产品权益与配额](#membership)，行情用途和[逐账户交易能力](#account-permissions)独立核准。第 10.2 节 Q155–Q164 验证工作空间隔离、权益变更与交易撤权。

**推广与积分**　[推广中心](#growth)支持申请链接、邀请归属和激活奖励。[任务与签到](#points-tasks)说明如何获得积分，[积分账本](#points-ledger)与[兑换商城](#points-mall)覆盖到期、兑换和售后。见[分期计划](#growth-delivery)及第 10.2 节 Q165–Q176。

**公式平台五阶段路线**　[第一阶段](#formula-stage-1)交付基础公式选股、回测与实时预警，仍是首期必交功能。后续依次建设[财务、行业与跨市场条件](#formula-stage-2)、[多因子评分与参数优化](#formula-stage-3)、[可视化公式编辑](#formula-stage-4)和 [AI 公式助手](#formula-stage-5)。第 4.10、4.11 节说明两类用户的使用流程与阶段成果，第 10 节把功能对应到验收场景。

| 决策 | 首期落地 | 扩展条件 |
| --- | --- | --- |
| 交易与研究元数据 | 先用 PostgreSQL 17 完成合成样本与模拟账户验证，每套环境使用一个逻辑主库 | 商业部署优先验证 OceanBase，按第 10.3 节核验账户分区、并发预占、对账与恢复 |
| 行情存储 | S3 兼容对象存储保存授权期内的基础分钟线、日线和调整事件，DuckDB 扫描 Parquet | ClickHouse 在线查询首轮验证最近 12 个月分钟线及全量日线 |
| 交易与经营报表 | 先从已结账快照生成报表，核对成交、费用及余额 | 验收增量投递后在 ClickHouse 提供盘中分析和多维历史报表 |
| 多周期查询 | 按需共享聚合器，5、15、30、60 分钟线基于分钟线，周、月、季、年线基于日线和当日预览 | 先测 5 分钟预聚合收益。按访问频率、写入成本和修订重算开销决定其余物化周期 |
| 指标与复权 | 保留公司行动、复权因子及版本。普通指标按订阅增量计算，记录决策实际输入和恢复进度 | 对重复扫描且超过延迟预算的结果按第 7.3 节预计算，超预算或失效时回到基础数据重算 |
| 计算引擎 | C# 实现增量、节点共享及批量执行，复用回测、模拟和实盘的计算语义 | 先定位瓶颈，按第 1.6 节评估 Rust 批量内核，保留已验收的 C# 版本及恢复路径 |
| 公式平台 | 在 `Research` 自研受限表达式语言，兼容常用通达信条件语法，复用 `Market` 行情与指标 | 模板、脚本、可视化和 AI 草稿共用版本与执行计划。公式提供指标、候选池、评分或信号，进入交易需另走策略部署和风险审批 |
| 多投资组合 | 组合中心支持手工盈亏、权重模拟、独立模拟交易和公式或策略驱动的组合 | 一个用户可建多个组合，分账估值，横向对比。实盘关联单独核权，同一真实账户不重复计算资产 |
| 实时分发 | 单进程模拟用有界 Channel，Redis 缓存展示快照，SignalR 推送前端 | 采集与策略执行跨进程时先验收 Kafka 路由、接管和回放，再拆开部署 |
| 开源量化引擎 | 以 LEAN 为架构参考，优先用固定样本评估其回测核心。Full.NET 保留账户、风控、订单与账务的写入权 | 按第 1.4 节分别验证多策略组合、券商适配和 Qlib 研究任务，按需选用组件 |
| 交易准入 | 默认研究和模拟，使用隔离账户与模拟撮合 | 针对具体市场、产品、账户和通道完成第 6、9、10 节的授权、资金核对和故障演练，再独立审批实盘 |

**容量基准**　按第 9.2 节的六类行情估算，十年约 117.82 亿条分钟线。单份压缩归档约 471 至 1,178 GB。港股、印度和越南股票另列增量情景。各类数据的压缩率与在线查询时延仍需用授权样本实测。

| 评估项 | 范围 |
| --- | --- |
| 参考业务 | 多市场行情、跨资产研究、组合估值和模拟。首个交易执行样例为沪深 A 股普通现金账户、人民币、只做多，以限价单为主。北交所、港股、美股、日股、印度及越南股票、黄金与虚拟币 分产品接入 |
| 待定范围 | 实际市场、数据商、券商、账户类型、授权用途、资金规模、风控限额、延迟要求和运维预算均待业务方确认 |
| 技术基线 | v2.2 复核基于 Full.NET 的 `main@c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 及修订前工作区，含此前未提交的量化方案增补。数据库接入状态另见第 1.1 节 |
| 评估方法 | 核对仓库能力和架构决策，查阅交易所、监管机构及组件文档，推演数据更正、重复回报、超时和恢复场景 |
| 评审状态 | 公式选股和多组合管理已纳入首期交付。公式平台第二至第五阶段为后续产品规划，按能力分别验收，暂未排定发布日期。函数清单、兼容程度和执行性能待验证。量化模块、接口和运行拓扑为拟建方案。尚待真实行情接入、券商联调、撮合校准、容量压测和故障演练。容量状态为 `Capacity-not-verified` |

**阅读导航**　[公式平台定位](#formula-platform) · [五阶段路线](#formula-roadmap) · [技术选型](#stack) · [交易主库](#database) · [分析库](#olap) · [开源系统选型](#open-source) · [计算库选型](#calculation-libraries) · [语言分工](#compute-language) · [Rust 收益评估](#rust-benchmark) · [架构与分工](#architecture) · [行情与数据质量](#market) · [全球时间与交易日历](#time-policy) · [全球数据源](#market-sources) · [免费接口](#free-data) · [公司基本面](#fundamental-sources) · [采购与授权](#feed-procurement) · [分钟行情订阅](#subscriptions) · [多市场口径](#markets) · [行情保存清单](#retention) · [指标共享](#indicators) · [实时周月季年线](#calendar-bars) · [增量算法](#incremental-calculation) · [研究与回测](#research) · [公式选股](#formula-screening) · [公式语义](#formula-semantics) · [实时预警](#formula-alerts) · [模型管理](#models) · [模拟盘与实盘](#trading) · [组合中心](#portfolio-center) · [组合收益](#portfolio-nav) · [账户资金分配](#portfolio) · [成本与交收](#settlement) · [风控与准入](#risk) · [数据模型](#storage) · [冷热存储](#layout) · [时间字段](#time-storage) · [紧凑编码](#bar-encoding) · [压缩实验](#bar-compression-test) · [派生数据物化](#materialization) · [交易报表](#reports) · [分析表去重](#clickhouse-tables) · [用户体系](#user-system) · [会员与行情包](#membership) · [账户授权](#account-permissions) · [推广与任务](#growth) · [积分账本](#points-ledger) · [兑换商城](#points-mall) · [客户端规划](#client-platforms) · [实时同步](#client-sync) · [本地交易网关](#local-trading-gateway) · [接口与页面](#client-workbench) · [显示时区](#time-display) · [容量预算](#capacity) · [计算压测](#calculation-benchmark) · [运维与恢复](#ops) · [客户端交付](#client-delivery) · [交付与验收](#delivery)

<a id="stack"></a>

## 1. 技术选型与何时扩容

第一阶段交付研究与模拟盘。商业部署按两类负载独立评估容量。OceanBase 测活跃账户数、资金预占和入账延迟，ClickHouse 测行情扫描、报表并发、数据修订和同步积压。

| 组件 | 承担的工作 | 落地约束 |
| --- | --- | --- |
| OceanBase CE 4.3.5.6 | 交易主库验证目标，MySQL 模式业务租户。保存账户、订单、冻结、持仓、凭证、分录、对账和研究元数据 | 资金预占与订单写入同一事务。生产前验证业务运行、连接安全、备份及故障恢复 |
| TiDB 8.5.5 | 主库对照候选，适用于评估计算和存储独立扩容 | 沿用相同交易模型和正确性要求进行对照，不并行写入交易账本 |
| PostgreSQL 17 | 个人、小团队及首期研究环境的业务主库 | 适合先验证账户级短事务、唯一约束和并发预占。[主库接入记录](../superpowers/plans/2026-12-12-postgresql-oracle.md) · [行锁语义](https://www.postgresql.org/docs/17/explicit-locking.html) |
| ClickHouse | 行情、因子、交易明细分析、策略收益与经营报表 | 行情和业务数据分域管理，保存来源位置、快照版本与报表核对状态 |
| Apache Kafka | 按来源分发行情，支持多个消费组独立处理与重放 | 行情流和可靠交易事件采用独立主题、权限与保留策略，分别验收 |
| S3 兼容对象存储 + Parquet | 原始交付物、标准化行情、因子快照、回测明细和券商对账文件 | 原始文件保留交付格式。标准化数据按版本写入 Parquet。授权期限、归档和删除按数据集管理 |
| DuckDB | 研究 Worker 按列、日期和股票池扫描文件，执行窗口计算和聚合 | 每个任务限制线程、内存、临时磁盘和运行时间。通过受控模板读取清单中的文件。[Parquet 读取与过滤下推](https://duckdb.org/docs/current/guides/file_formats/query_parquet) |
| FusionCache + Redis | 缓存股票基础资料、延迟容许范围内的行情展示快照和报表摘要 | 显示来源时间与过期状态。风控直接读取交易账、有效规则和带时间戳的行情输入。生产隔离缓存与实时推送的 Redis |
| Full.NET Jobs + Worker | 采集、补缺、回测排队、盘前检查、盘后对账 | Jobs 发起有明确业务日期的任务。持续行情连接和回报接收由常驻 Worker 处理 |
| SignalR JSON 与客户端 | Vue 管理后台和投资者 Web 分别接收任务进度、合并行情、订单变化和告警 | 按租户、账户及行情权限分组。重连先登记订阅并暂存增量，再按快照版本补缺。Flutter 和小程序按第 8.3 节分别验收 |
| 事务 Outbox + Inbox | 可靠传递成交入账、对账异常等业务事件 | 事务内记录事件，消费端幂等。沿用项目当前投递方式，CDC 切流单独验收。[ADR-0006](../architecture/adr/ADR-0006-transactional-outbox-cdc-kafka-event-delivery.md) |
| OpenTelemetry + Prometheus + Grafana | 关联请求、任务、报单、回报和对账耗时，形成运行看板 | 复用已有埋点基础，新增量化指标、采集和告警配置。审计记录独立保存 |

<a id="database"></a>

### 1.1 OceanBase 交易主库的选择依据

资金预占、订单创建、成交入账和清算的主要事务围绕账户访问多张关联表。优先选择 OceanBase，利用表组与相同分区规则减少关联数据跨节点访问，并按数据库租户管理有独立资源预算的机构负载。行情和长时间跨度的分析由 ClickHouse 承担。该选择基于目标业务模型，实际延迟和隔离效果按第 10.3 节测量。[OceanBase 资源隔离](https://docs.oceanbase.com/oceanbase-database/V4.3.5-tenants-resource-isolation)

**当前接入状态**　仓库中的 OceanBase 和 TiDB 均仅开放 JIT Migrator 验证，API 与 Worker 业务运行待开放。OceanBase 的正式驱动或代理 TLS 校验、生产路由、备份工具和 CDC/Kafka 路径仍需独立验收。表中的版本对应仓库试验范围。[主库接入提案](../architecture/adr/ADR-0017-tidb-oceanbase-main-databases.md) · [分库验证记录](../superpowers/plans/2026-12-27-tidb-oceanbase.md)

| 决策维度 | TiDB | OceanBase |
| --- | --- | --- |
| 交易数据布局 | SQL 计算与 TiKV 存储可分别扩展。观察订单、冻结、凭证及其索引跨 Region 的访问次数和热点。[TiDB 架构](https://docs.pingcap.com/tidb/stable/tidb-architecture/) | 可按账户设计一致的分区规则，利用表组让关联分区靠近。实测跨节点事务占比、全局索引开销和热点账户。[OceanBase 表组](https://docs.oceanbase.com/oceanbase-database/V4.3.5-tablegroup-mysql-compatible-mode) |
| 账户与租户 | 应用按租户和账户授权，实测大租户批量下单对其他租户 P99 的影响 | 可将需要独立资源预算的业务放入数据库租户。Full.NET 仍逐请求校验业务租户和账户 |
| .NET 加密连接 | 已验证 MySqlConnector 2.6.1 的双节点证书轮换，目标代理和自动改道待验 | 同版驱动直连在 TLS 登录阶段中断。已测 ODP 配置仍接受不可信或名称不匹配的后端证书，需验证正式驱动或代理修复 |
| 已测故障边界 | 单 PD、单 TiKV、双 SQL 节点，验证 SQL 节点停机后 Outbox 租约接管。待验证控制面与存储多副本切换 | 单机 Docker 内三个 OBServer，验证 Outbox 表主副本停机后接管。待验证跨主机故障、代理重连及节点重新加入 |
| 运维预算 | 分别核算 SQL、PD、TiKV、网络、备份、监控和轮值人力 | 核算 OBServer 副本、业务租户资源、代理、备份、监控和轮值人力 |

**复评条件。** 在券商联调前约定数据库准入截止日。若届时 OceanBase 仍无法满足 API、Worker、客户端到代理及代理到后端的身份校验或恢复要求，立即以同一账务样本复评 TiDB 和已支持的提供程序。即使接入通过，若跨分区开销、热点账户延迟或成本超出预算，也要复评。先满足正确性、安全和恢复约束，再比较成本。研究与模拟继续在已验证的环境独立推进。

每套部署由 API、Worker 和 Migrator 共同使用一个主库提供程序。数据库集群内部负责副本和分布式事务。切换到另一种数据库需要单独规划数据迁移和对账，禁止两库并行写入同一交易账本。已有 SQL Server 或 MySQL 部署可按第 10 节验证后继续使用。

<a id="olap"></a>

### 1.2 为什么用 ClickHouse 同时承载行情和报表

量化平台的主要分析请求是按标的和时间扫描行情、计算因子，以及将成交与当时可见的报价关联。ClickHouse 可复用同一套行情序列、分区和压缩方案。交易报表从成交、费用和账务分录等明细构建，按账户、策略和交易日汇总。行情与报表使用独立的用户、权限和查询预算，压力集中时再分配独立计算资源。

| 工作负载 | 本版选择 | 复评依据 |
| --- | --- | --- |
| 大量追加的分钟线、逐笔成交、盘口和因子 | ClickHouse 按序列与时间排序，实测压缩率和扫描字节 | 同一数据集比较持续写入期间的查询 P95、吞吐与存储开销 |
| 策略收益、执行质量、滑点和费用汇总 | ClickHouse 保存明细与已核对汇总，按成交时刻匹配此前可见报价 | 检查多币种转换、数据修订后的重算时间和结果一致性 |
| 经常更新的订单状态镜像 | 默认用 ClickHouse 版本化明细生成最新状态视图 | 更新量大且最新状态查询长期超出预算时，对照 StarRocks 主键表的更新、删除和索引成本。[StarRocks 主键表](https://docs.starrocks.io/docs/table_design/table_types/primary_key_table/) |
| 机构、账户、策略、行业、产品等任意组合的自助报表 | 先验证 ClickHouse 明细、维表及日汇总 | 多表关联和临时报表成为主要负载时，评估 StarRocks 异步物化视图、分区刷新和查询改写。[StarRocks 异步物化视图](https://docs.starrocks.io/docs/using_starrocks/async_mv/Materialized_view/) |

**StarRocks 的引入条件。** 对最慢的实际报表固定数据、同步延迟、并发和资源预算。先优化 ClickHouse 查询、汇总和资源隔离。若仍持续超出业务目标，用同一组查询回放 StarRocks。只有结果与账本一致、满足时效要求且收益覆盖同步、备份和运维成本时，才考虑将这组报表迁移过去。当前部署清单只包含一个在线分析引擎。

### 1.3 行情组件的启用条件

| 观察到的问题 | 先测什么 | 引入条件与回退 |
| --- | --- | --- |
| 多人反复查全市场分钟线、逐笔或盘口，查询排队 | 同一快照上比较冷热查询、分区裁剪、扫描字节、并发 P95 和成本 | 按序列与时间排序构建 ClickHouse 在线副本，核对行数、成交量和更正版本。异常时切回已验证的 Parquet 清单。[MergeTree](https://clickhouse.com/docs/reference/engines/table-engines/mergetree-family/mergetree) |
| 多套策略、归档和看板需要独立消费并回放行情 | 测峰值吞吐、最长断线、积压追平速度、源端补发能力 | 需要独立消费进度和保留窗口时评估 Kafka。按源序列域选分区键，记录源序号与消费位置。保留期外从归档补齐。业务 Outbox 切流与行情接入独立评审。[Kafka 设计](https://kafka.apache.org/design/) |
| 券商通道对操作系统、专线或 SDK 有约束 | 测会话恢复、订单关联、回报完整性和端到端延迟 | 先在对应平台的受限 Worker 上验证。需要独立进程或服务时记录原因、失效模式和授权边界，再按架构规则决策 |

<a id="open-source"></a>

### 1.4 开源量化系统对比与复用边界

**优先研究 QuantConnect LEAN。** 它把股票池、信号、组合、风控和执行分开，适合用同一条策略验证历史回测、实时模拟与实盘之间的差异。首个复用实验只评估回测核心。订单、资金和账务始终由 `Trading` 管理，避免多个引擎同时向同一账户发单。

本次按多市场覆盖、行情共享、组合执行、故障恢复和分发许可查阅上游仓库、文档及维护记录。下表的优先级表示研究顺序。尚未安装这些组件、进行同机性能对比或通过真实券商联调。

| 优先级与项目 | 核心语言及仓库许可 | 最适合解决的问题 | Full.NET 采用方式与限制 |
| --- | --- | --- | --- |
| P0 · [QuantConnect LEAN](https://github.com/QuantConnect/Lean) | C#，支持 Python 策略，Apache-2.0 | [策略框架](https://www.quantconnect.com/docs/v2/writing-algorithms/algorithm-framework/overview)、[订阅管理](https://github.com/QuantConnect/Lean/blob/master/Engine/DataFeeds/DataManager.cs)和[多周期聚合](https://www.quantconnect.com/docs/v2/writing-algorithms/consolidating-data/consolidator-types/time-period-consolidators) | 用自有数据验证回测。A 股、日股分别核验交易日历、公司行动和成交规则。官方 [LEAN CLI](https://www.quantconnect.com/docs/v2/lean-cli/installation/installing-lean-cli) 要求付费组织会员，单独核算工具与数据费用 |
| P0 · [NautilusTrader](https://github.com/nautechsystems/nautilus_trader) | Rust / Python，LGPL-3.0 | [委托执行](https://nautilustrader.io/docs/latest/concepts/execution/)及[启动和运行期间的状态核对](https://nautilustrader.io/docs/latest/concepts/execution/reconciliation/) | 参考其处理未知订单、漏报与重启的流程。用 Q07–Q09、Q38 验证自有订单状态机，资金和分录另按第 5.6 节核对 |
| P0 · [WonderTrader](https://github.com/wondertrader/wondertrader) | C++ 核心，MIT，另有 Python 封装 | 一份行情分发给多个组合、目标仓位合并、多账户执行 | 借鉴订阅与组合模型。沿用第 3.6 节的投递和回放路径。分别核对[核心](https://github.com/wondertrader/wondertrader/commits)与 [WtPy](https://github.com/wondertrader/wtpy/commits) 的版本和维护情况 |
| P1 · [VeighNa（vn.py）](https://github.com/vnpy/vnpy) | Python，MIT | 国内证券网关、[组合策略](https://github.com/vnpy/vnpy_portfoliostrategy)与实盘回报 | A 股优先研究[中泰 XTP](https://github.com/vnpy/vnpy_xtp) 和[华鑫 TORA](https://github.com/vnpy/vnpy_tora) 的适配方式，按实际账户逐项验证报单、撤单、查询和补报 |
| P1 · [Microsoft Qlib](https://github.com/microsoft/qlib) | Python，MIT | [因子计算、模型训练、预测及回测](https://qlib.readthedocs.io/en/latest/component/workflow.html) | 由隔离的研究任务读取授权快照，输出带版本的评分或股票池。数据来源、可见时间和复现要求见第 4.4 节 |
| P2 · [Hikyuu](https://github.com/fasiondog/hikyuu) | C++ / Python，Apache-2.0 | [A 股全市场指标、选股与组合回测](https://github.com/fasiondog/hikyuu/blob/master/readme.zh.md) | 在指标计算成为瓶颈后，对照停牌、复权和预热口径，再测全市场耗时与内存。券商执行另行接入 |

**选型边界。** 行情共享只解决数据获取和分发。[LEAN 组合构建基类](https://www.quantconnect.com/docs/v2/writing-algorithms/algorithm-framework/portfolio-construction/key-concepts)默认取同一标的最近的有效信号。多个策略共同管理一个账户时，须显式保存各策略的目标，再按第 5.1 节计算账户净需求。接入海外市场时，可从 [Interactive Brokers](https://github.com/QuantConnect/Lean.Brokerages.InteractiveBrokers)、[Binance](https://github.com/QuantConnect/Lean.Brokerages.Binance) 和 [NautilusTrader 适配器清单](https://nautilustrader.io/docs/latest/integrations/)筛选候选。逐一核实美股、日股、XAU/USD、GC 和 BTC 对应的场所、产品、行情许可与账户权限。

**许可与发布。** 仓库许可只描述所列核心项目。引入前固定提交或包版本，分别核对插件、传递依赖、券商 SDK、行情再分发权及商业服务条款。对拟随 Full.NET 发布的组件审查许可义务并更新 `THIRD-PARTY-NOTICES`。[StockSharp](https://raw.githubusercontent.com/StockSharp/StockSharp/master/LICENSE) 采用自定义许可，[RQAlpha](https://raw.githubusercontent.com/ricequant/rqalpha/master/LICENSE) 对商业及组织使用另有授权要求，两者暂不纳入代码复用候选。

**其他调研对象。** 需要第二个历史回测对照时，可查阅 [Backtrader](https://github.com/mementum/backtrader) 与 [Zipline Reloaded](https://github.com/stefan-jansen/zipline-reloaded) 的事件驱动模型。国内多账户工作流和数字资产策略管理分别参考 [QUANTAXIS](https://github.com/yutiansut/QUANTAXIS) 与 [Freqtrade](https://github.com/freqtrade/freqtrade)。这些项目仅作专项参考，不增加首期运行依赖。

<a id="calculation-libraries"></a>

### 1.5 实时计算语言与开源库选型

首期由 `Market` 在现有 Worker 中管理行情窗口、日历、复权和共享计算状态。选择 C# 便于回测、模拟和实盘复用同一计算代码。以同一组输入验证下列候选库，**每个已发布指标版本只绑定一种实现**。更换算法或库版本时执行回放对照，禁止运行中静默切换。

| 候选与评估版本 | 适用能力 | 采用建议 |
| --- | --- | --- |
| [TA-Lib 0.8.4](https://www.nuget.org/packages/TA-Lib)，BSD-3-Clause | [官方 C# 实现](https://ta-lib.org/api/csharp/)提供批量计算，[流式 API](https://ta-lib.org/api/csharp/stream/)支持历史预热、预览与收盘提交 | 实时指标首选验证对象。按函数目录核对流式支持、预热长度和输出定义。包名为 `TA-Lib`，单独区分第三方 `TALib.NETCore` |
| [QuanTAlib 0.8.12](https://www.nuget.org/packages/QuanTAlib)，Apache-2.0 | [增量更新与批量向量化](https://github.com/mihakralj/QuanTAlib/blob/main/docs/architecture.md)，区分新柱和当前柱更新 | 对照单次更新、历史批量和内存分配。更新当前柱会涉及内部状态，接入前验证其与只读预览的等价性 |
| [FacioQuo.Stock.Indicators 3.1.1](https://www.nuget.org/packages/FacioQuo.Stock.Indicators)，Apache-2.0 | [序列、增量缓冲和订阅式计算](https://dotnet.stockindicators.dev/) | 作为独立结果对照和指标依赖管理参考，重点检查初始化及缺值差异 |
| [LEAN Calendar](https://github.com/QuantConnect/Lean/blob/master/Common/Data/Consolidators/Calendar.cs)，Apache-2.0 | [按日历聚合](https://www.quantconnect.com/docs/v2/writing-algorithms/consolidating-data/consolidator-types/calendar-consolidators)，含周、月、季、年及自定义周期 | 参考周期边界设计，实际收盘条件使用各市场版本化日历和数据源完结规则 |

历史大范围聚合优先评估 ClickHouse 或 DuckDB。以上库均为调研候选，尚未完成本项目性能验证。依赖引入遵循第 1.4 节许可与发布检查。

<a id="compute-language"></a>

### 1.6 .NET、Rust 与 Python 的分工

**首期保留 Full.NET 和 C# 指标实现，不整体迁移到 Rust。** 当前目标是多市场分钟级行情、公式选股、预警与可复算回测。全面迁移需要重建身份权限、租户隔离、订阅、事务、可靠事件和账务验证，也无法消除上游行情等待、数据库扫描与券商往返。先测量从数据到达到策略消费的各段耗时，再决定是否替换其中的计算步骤。

| 工作负载 | 首期实现 | 何时考虑 Rust |
| --- | --- | --- |
| 用户、会员、推广、支付、订单、风控、账务和对账 | Full.NET / C#，沿用模块权限、事务和审计边界 | 保留业务实现。低延迟计算的试验不改变资金、下单与风险审批的归属 |
| 分钟线、日线、周月季年聚合、复权和常规指标 | `Market` 在 Worker 内增量更新，按计算键复用状态 | 已优化的更新循环仍造成收盘积压或尾延迟超标时，选取有代表性的指标对照 |
| 通达信条件选股和实时预警 | `Research` 用 C# 解析、授权、校验预算、生成共享计算计划并解释结果 | 批量表达式求值、位图组合或截面排名占主要耗时时，对比整批执行 |
| 多因子、参数寻优、历史回测和冷启动 | 先裁剪扫描列与日期范围，再用连续数组、共享因子和受控并行 | 优先试验因子矩阵、历史重放和批量指标，按完整任务时间和单位成本判断 |
| 高频逐笔、深度订单簿和低延迟策略 | 按实际授权和需求另立容量目标 | 优先对照解码、订单簿更新及信号计算。单独验证丢包恢复、事件顺序和极端尾延迟 |
| 因子研究与 AI 训练 | 隔离的 Python、Polars、Qlib 研究环境 | 研究成果通过冻结数据、模型版本和回放进入评审。研究环境无实盘发送权 |

#### 1.6.1 先消除重复计算

- **窗口更新。** 15,000 条序列每次重算 MA250 需访问 375 万个历史价格。预热后用滚动和及环形缓冲区，每条只做一次移出、移入和更新。访问量差异不能直接换算成整机加速倍数。日历长周期沿用第 3.12 节的预览与确认规则。
- **共享与并行。** 1,000 个策略订阅同口径 MACD，在授权域、行情修订、可见时点、周期、复权、算法版本和参数均相同时，只更新一个节点，再分别分发结果。不同口径独立计算。同一递推序列按时间顺序更新，跨标的或独立参数组再评估 [.NET SIMD](https://learn.microsoft.com/en-us/dotnet/standard/simd) 与多核并行。
- **内存与延迟。** C# 先复用缓冲区、减少每条行情的分配，记录[垃圾回收停顿](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency)与慢批次是否重合。[Rust 所有权机制](https://doc.rust-lang.org/book/ch04-01-what-is-ownership.html)可避免托管 GC，仍需核对分配、锁竞争、调度、队列与网络等待。若积压源自慢消费者或数据读取，先处理对应环节。

#### 1.6.2 Rust 计算内核的接入与回退

1. **从一个热点试验。** 优先由 .NET Worker 通过 P/Invoke 调用带版本的 C ABI 动态库。按一组标的、连续历史区间或一份已校验的计算计划提交，避免每个标的、每个函数跨语言调用一次。C# 负责鉴权、数据裁剪、资源预算及结果发布，Rust 只处理受限输入，不接收用户原生代码、数据库连接或券商密钥。
2. **固定输入输出。** 明确列顺序、元素类型、长度、精度、时间单位、有效位图、预热状态、预览或提交标记及错误码。调用方持有输入输出缓冲区，原生代码不得在返回后保留借用指针。对照 [TA-Lib C#](https://ta-lib.org/api/csharp/stream/) 与 [TA-Lib Rust](https://ta-lib.org/api/rust/stream/) 的预览和提交语义，逐函数核验支持范围。
3. **隔离与部署。** 进程内原生故障可能使整个 Worker 退出。先在研究任务验证，不把原生依赖带入 Host.Api。按目标操作系统和架构固定构建产物、依赖、校验值与 ABI 版本。若确需进程隔离或独立扩容，再分别评估 Arrow 列式缓冲区配共享内存、独立 Rust 进程配 gRPC 的复制、排队和恢复成本，按架构规则另行评审。
4. **受控换版。** 同一输入先做并行对照，候选实现不发布信号或订单。按指标及策略版本绑定唯一正式实现。切换前冻结输入偏移、实现版本和检查点。发现分歧或加载失败时暂停受影响的决策，恢复上一已验收版本，从兼容检查点或原初始化点重放，核对并追平后再恢复发布。不得沿用不兼容的内存状态、重复下单或静默切换。

#### 1.6.3 计算职责和资源隔离

- `Market` 负责 K 线聚合、复权与通用增量指标。`Research` 负责公式执行、因子矩阵、排名、回测和参数寻优。调用固定计算计划、数据快照或连续输入位置、执行模式、算法版本及预算，返回输出位置、就绪标记、失败原因和用量。首期在各自模块内实现，单独验证每项替换，不预建通用计算服务。
- 交易发送 Worker 与重型研究、原生库试验分进程部署，隔离队列、连接池预算、CPU、内存和临时盘。原生进程超时或异常退出后丢弃未确认批次，按原任务键和输入位置恢复。无法安全中断、需要独立资源或尚未验证故障边界的内核放在独立研究进程。实盘发送进程不加载研究插件。
- GPU 只作为独立因子矩阵、大规模参数搜索、蒙特卡洛或模型训练的候选。任务声明设备类型、显存上限、并行度和超时，比较包含排队、初始化、数据搬运和回传的总耗时与成本。设备不可用时只允许经验证的等价实现重跑。首期不采购专用 GPU 集群。

<a id="architecture"></a>

## 2. 业务架构与数据所有权

沿用强化型模块化单体。API 负责鉴权、命令受理和查询，Worker 执行任务并接入外部系统，Migrator 管理业务库结构，AppHost 负责编排。下图的框表示职责，同一应用可以按运行角色部署多个副本。[模块化单体决策](../architecture/adr/ADR-0002-modular-monolith-evolution.md)

```mermaid
flowchart TB
    Feed["授权行情源"] --> Market["Market 采集、校验与订阅"]
    Market --> Journal["可回放的基础行情"]
    Journal --> Archive["S3 / Parquet 版本清单"]
    Archive --> Research["Research / DuckDB 回测"]
    Journal -.->|同进程| Router["周期聚合与订阅路由"]
    Journal -.->|跨进程| Kafka["Kafka 行情流"]
    Kafka --> Router
    Archive --> CH[("ClickHouse 行情与报表分析库")]
    Kafka -->|行情增量| CH
    Market -->|指定快照查询| CH
    Router -->|独立 Channel| Strategy["策略执行 Worker"]
    Router -->|已确认窗口| Screen["Research 公式筛选与预警"]
    Research -->|冻结公式与历史快照| Screen
    Screen -->|候选池与条件明细| API
    Research -->|含公式引用的已批准策略包| Strategy
    Strategy -->|决策与订单意图| Trading["Trading 风控与交易账"]
    Screen -->|选股结果快照| Portfolio["Portfolio 用户组合与调仓"]
    Market -->|获准行情与汇率| Portfolio
    Portfolio -->|模拟调仓计划| Trading
    Trading -->|账户变动与执行结果| Portfolio
    Portfolio -->|手工流水、调仓确认与发布版本| DB
    Portfolio -->|核对后的净值批次| Project
    Portfolio -->|组合净值与对比| API
    Trading -->|持久化发送记录| Sender["发送与查单 Worker"]
    Sender <-->|委托、查询及回报| Broker["模拟器或券商"]
    Sender -->|回报入账| Trading
    Trading -->|本地事务含 Outbox| DB[("权威主库 · 首期 PostgreSQL / 商业候选 OceanBase")]
    DB -->|已结账快照| Project["交易分析投影 Worker"]
    DB -.->|投递链路验收后| Events["Kafka 业务事件"]
    Events --> Project
    Project -->|幂等批次| CH
    CH -->|已授权分析查询| Reports["交易报表"]
    Reports --> API
    Market --> DB
    Research --> DB
    Router --> View["行情展示快照 / Redis"]
    Trading -->|事务 Outbox| Notify["通知投影"]
    Screen -->|预警事件经事务 Outbox| Notify
    View --> API["Host.Api"]
    Notify --> API
    API <-->|HTTP 与 SignalR JSON| UI["Vue 运营后台 / 投资者 Web"]
    API <-->|按平台验证查询与订阅| Apps["Flutter 手机与桌面 / uni-app 轻量端"]
    API <-->|授权接口| Dev["研究工具与 SDK"]
```

| 拟建模块 | 唯一写入责任 | 对其他模块提供的能力 |
| --- | --- | --- |
| `Market` | 公司与上市关系、来源仲裁、留存策略、标的、合约与行情序列、交易日历、行情授权、公司行动、复权因子、共享行情指标与派生版本、覆盖计划、订阅关系、采集批次、数据版本、质量报告 | 向有权实例分发收盘事件，解析历史清单，提供某时点可见的证券状态、行情与交易规则 |
| `Research` | 公式与模板版本、评分方案、参数实验、可视化草稿、AI 辅助记录、选股任务、命中明细、预警订阅及进度、研究因子定义与截面快照、训练数据集、股票池、策略版本、参数、模型注册与训练记录、回测记录、研究报告和发布申请 | 交付已冻结、可校验的策略包与研究证据。研究任务仅能访问研究数据和模拟账户 |
| `Portfolio` | 用户组合与成员、手工账、目标权重、调仓计划、净值、归因和对比 | 按[第 11 节](#portfolio-center)处理组合视图与计划，模拟和真实账户的可用资金、持仓及成交由 Trading 确认 |
| `Trading` | 账户接管、资金池与风险组、资产变动、账户授权、策略部署与处理进度、组合目标、策略预算、风控策略、订单、冻结、成交、成本、交收与内部账、异常与对账 | 执行目标组合，查询交易状态，暂停、撤单、对账和受控恢复。资金与订单不变量由该模块在一个本地事务内维护 |
| `Growth` | 推广人资格、链接归属、活动规则、任务、签到、成长值与勋章 | 核验有效行为，提交带稳定业务键的奖励申请 |
| `Points` | 积分预算、账户、批次、流水、预占、到期、冲正及对账 | 统一执行发放、冻结、确认、释放、退回与差异核查 |
| `Mall` | 商品、库存、兑换单、履约、物流及售后 | 编排积分兑换，通过权益契约或实物配送交付商品 |

行情路由按同进程或跨进程选择一条路径。行情历史从已发布清单装载，再按切换位置衔接增量。交易分析由 Trading 的报表投影负责，先以已结账快照初始化，后续业务事件经已验收的 Outbox 投递链路进入 Kafka。两类 Kafka 主题分别授权。图中的数据库出站箭头表示由受控适配器读取已提交数据，交易请求不等待分析库。

每个模块先设一个主项目。跨模块通过类型化 Contract 获取版本和授权，传递稳定 ID、摘要与必要快照。交易模块接收发布包后保存执行副本，盘中按已生效版本运行。模块间禁止直接写表、跨库外键和跨模块事务。综合看板优先用查询 DTO，跨模块只读 JOIN 按表、列、租户和数据权限登记。[受控跨模块查询](../architecture/adr/ADR-0014-controlled-cross-module-read-queries.md)

### 运行角色和凭据

| 角色 | 可访问资源 | 隔离措施 |
| --- | --- | --- |
| 采集 | 行情源、原始区和标准化区写入、目录发布 | 按来源给凭据，限制外连地址。失败批次进入隔离区 |
| 研究 | 授权快照及获准的实时选股输入只读、任务结果前缀写入、研究任务状态 | 无券商密钥。限制并发、CPU、内存和临时盘。大批回测与交易实例分配独立资源 |
| 模拟 | 实时行情、模拟账本、模拟撮合 | 独立账户命名空间、队列与网络策略，禁止连接实盘通道 |
| 影子验证 | 经授权的实时行情、真实账户只读快照、隔离的假设订单和差异报告 | 独立身份和网络策略，无报撤凭据、发送队列写权及实盘冻结权限 |
| 实盘 | 已批准账户、券商接口、交易账和相应行情 | 按账户控制单一发送者，收报与查单可独立恢复。研究插件、DuckDB 和券商 SDK 放在相应 Worker 的依赖边界内 |
| 对账与审计 | 券商查询、交割文件、内部账只读快照、差异处理命令 | 查账与调账分权，原始回单限定访问，修正必须保留证据和审批链 |

<a id="market"></a>

## 3. 行情采集、版本与数据质量

### 3.1 采购与接入前验证

先让候选数据商交付一段同时覆盖停牌、复牌、除权、证券更名和历史更正的样本。逐项核对时间戳含义、累计量与区间量、股与手、币种及价格精度、日线与分钟线汇总口径、历史退市证券、成分进出记录、公告发布时间和更正记录。记录历史回补窗口、限流、断线续传和服务时段。

把实时展示、非展示计算、历史留存、多租户共享、导出与再分发分别登记为授权项。按合同记录可用产品、市场、账户或租户、有效期及到期处理。每次签发读取清单、下载文件和启动任务时复核。若供应商只提供现行成分或最新财报，报告中标出可用范围，阻止该样本进入要求历史时点可验证的研究。

<a id="market-sources"></a>

#### 3.1.1 六个股票市场的历史行情、实时行情和公司资料

**选型建议。** 沪深先用获准的完整分钟线和原始日线验证选股与回放。A 股、港股优先测试米筐的历史行情与时点财务，美股优先测试 Massive 批量文件和 SEC 原始报表。日股、印度和越南分别向当地供应商索取样本。每个市场分开验收历史回补、盘中订阅和公司披露，某一项通过只开放对应能力。

下列资料按 2026-12-29 调研记录整理。链接用于核对产品能力、文档和询价入口。候选供应商尚未签约，未实测全市场完整性、端到端延迟和商业权限。研究账号、公开网页和批量下载入口均不能证明平台获得再分发权。

| 股票市场 | 历史回补与研究样本 | 盘中行情与生产询价 | 公司基本面和公告核验 |
| --- | --- | --- | --- |
| A 股，沪深北 | [RQData](https://www.ricequant.com/doc/rqdata/python/stock-mod.html) 日线、分钟、逐笔及财务，另用 [Tushare](https://tushare.pro/document/2?doc_id=290) 做许可内研究 | [XtQuant](https://dict.thinktrader.net/nativeApi/xtdata.html) 用于券商环境验证。分别向[沪市](https://www.sseinfo.com/services/assortment/level1/)、[深市](https://www.szsi.cn/cpfw/fwsq/hq/index.htm)、[北交所](https://www.bse.cn/application/guide.html)或其授权商确认产品及用途 | [公司资料](https://tushare.pro/document/2?doc_id=112)、[利润表](https://tushare.pro/document/2?doc_id=33)供研究，米筐时点财务配合[巨潮资讯](https://www.cninfo.com.cn/new/index)核验原公告 |
| 港股，主板与 GEM | [RQData 港股](https://rqopen.ricequant.com/doc/rqdata/python/stock-hk)日线、分钟、逐笔及港股通历史成分。需要订单级数据再评估 [HKEX 历史订单与成交](https://data.hkex.com.hk/catalog/dataset/bb801552763111efb0542ed09cd1001d?lang=en) | [富途](https://openapi.futunn.com/futu-api-doc/intro/authority.html)、[长桥](https://open.longbridge.com/zh-CN/pricing)用于小范围验证。生产询价 [HKEX OMD-C](https://www.hkex.com.hk/Services/Market-Data-Services/Real-Time-Data-Services/Overview/Real_time-Datafeeds?sc_lang=en) 或授权商 | 米筐时点财务、[披露易](https://www.hkexnews.hk/search/titlesearch.xhtml)原文，实时公告另评估港交所 IIS |
| 美股 | [Massive 全市场分钟文件](https://massive.com/docs/flat-files/stocks/minute-aggregates)按交易日批量回填。[Alpaca](https://docs.alpaca.markets/us/v1.1/docs/about-market-data-api) 股票历史从 2016 年起，按产品核对最近数据限制 | 优先评估 Massive 企业版或获准的 SIP 综合行情。Alpaca Basic 的 IEX 适合单场所验证 | [Massive 公司概况](https://massive.com/docs/rest/stocks/tickers/ticker-overview)补充行业与简介。[SEC EDGAR](https://www.sec.gov/search-filings/edgar-application-programming-interfaces)提供提交记录、XBRL 及夜间批量 ZIP |
| 日股，东京证券交易所 | 个人研究用 [J-Quants API](https://www.jpx.co.jp/english/markets/other-data-services/j-quants-api/)，长期历史询价 [DataCube 逐笔产品](https://db-ec.jpx.co.jp/client_info/JPX_DLSITE/html/datacube_price_en.pdf)，按当时交易时段聚合 | [JPX FLEX Standard 或 MBO](https://www.jpx.co.jp/english/markets/paid-info-equities/realtime/index.html)及其授权商，按是否需要订单簿选择 | 企业用 [J-Quants Pro](https://www.jpx.co.jp/english/markets/other-data-services/j-quants-pro/index.html)获取公司信息及三大报表，[TDnet](https://www.jpx.co.jp/markets/paid-info-listing/tdnet/)核验及时披露及更正 |
| 印度，NSE、BSE | [NSE 历史订单与成交](https://www.nseindia.in/static/market-data/eod-historical-data-subscription)、[BSE 产品](https://marketdata.bseindia.com/)。研究可用 [Kite 历史 K 线](https://www.kite.trade/docs/connect/v3/historical/)和 [Upstox V3](https://upstox.com/developer/api-documentation/v3/get-historical-candle-data/) | [Kite WebSocket](https://kite.trade/docs/connect/v3/websocket/)验证订阅。生产分别核对 [NSE 分档行情](https://www.nseindia.com/market-data/real-time-data-subscription)及 BSE 授权 | [NSE 公司数据](https://www.nseindia.com/market-data/corporate-data-subscription)含基本面、公告、股权结构，与[财报披露](https://www.nseindia.com/companies-listing/corporate-filings-financial-results)及 BSE 公告核对 |
| 越南，HOSE、HNX、UPCoM | [SSI FastConnect Data](https://guide.ssi.com.vn/ssi-products/fastconnect-data/api-specs)取证券清单、日线和分钟线，[FiinQuant](https://docs.fiinquant.vn/fiinquant-en)作第二样本 | [SSI Streaming](https://guide.ssi.com.vn/ssi-products/fastconnect-data/streaming-data)区分状态、买卖盘快照和成交更新，另评估 [FiinQuant WebSocket](https://fiinquant.vn/) | FiinGroup [公司档案与 ICB 行业](https://datafeed.fiingroup.vn/api-doanh-nghiep/ho-so-doanh-nghiep/ho-so-doanh-nghiep/thong-tin-chung-ve-doanh-nghiep)及[原始、合并、单体财报](https://datafeed.fiingroup.vn/api-doanh-nghiep/bao-cao-tai-chinh-bctc) |

**跨市场采购。** 国内企业数据落地优先询价 [Wind Server API](https://www.wind.com.cn/portal/zh/WDS/sapi.html)。全球采购以 LSEG [Tick History](https://www.lseg.com/content/dam/data-analytics/en_us/documents/fact-sheets/lseg-tick-history-factsheet.pdf)、[实时流](https://www.lseg.com/en/data-analytics/market-data/data-management/real-time-optimized)和[公司数据](https://www.lseg.com/en/data-catalogue/company-data)为对照，分别索取交易场所、板块、有效起日和可用字段清单。Tick History 产品总体可追溯至 1996 年，单个市场按实际交付窗口登记。综合商与当地供应商用同一批次、同一授权范围比价，特别核查北交所、GEM、UPCoM 和退市股票。

**会改变方案的接口差异**

- **沪深北。** [Tushare `rt_min`](https://tushare.pro/document/2?doc_id=374)返回闭合分钟线，支持批量代码，单次最多 1,000 行。按权限表每批最多 300 只、每只取一根计算，5,500 只至少需要 19 次成功请求。另测分钟结束至最后一批到齐的时间、限流与漏行回补。[历史分钟使用说明](https://tushare.pro/document/2?doc_id=234)限定相关数据用于研究学习，禁止将该样本直接转作商业数据。
- **港股。** 富途按标的和订阅类型消耗实时额度，历史 K 线按最近七天不同标的计额。分别估算盘中订阅和十年回填。港股通股票池只是港股的一部分，全市场归档须按各板块历史名册核对。
- **美股。** IEX 与综合行情分别建序列。计算成交量、换手率和 VWAP 时保留市场覆盖范围，综合行情中已计入的场所成交不得再次累加。仅有 IEX 时，要求全市场成交量的公式标为未就绪。
- **日股。** J-Quants 股票分钟与逐笔增购项的[历史范围](https://jpx-jquants.com/en/spec/data-spec)为最近两年，分钟线可用 API 或 CSV，逐笔用 CSV。[分钟线约在日本时间 16:30 日更](https://jpx-jquants.com/en/spec/data-update)。长历史和盘中预警要分别补齐 DataCube 等历史来源与实时流。
- **印度。** Upstox 分钟历史从 2022 年 1 月起，1–15 分钟粒度每次最多查一个月。Kite 每条连接最多 3,000 个标的，每个 API Key 最多三条连接，[明确限制在其他平台展示](https://support.zerodha.com/category/trading-and-markets/general-kite/kite-api/articles/can-i-use-historical-and-live-data-taken-from-kite-connect-api-on-other-platforms)。NSE 定时快照只按快照使用，不能由最新价推断分钟内的最高价和最低价。
- **越南。** SSI 的 `DailyOhlc` 和 `IntradayOhlc` 分别取日线和分时，后者默认一分钟。按日期分段分页并核对实际首末记录。要求三个市场分别交付十年覆盖、退市样本、财报修订和并发订阅说明，未核实的范围保持待验收。

<a id="alternative-sources"></a>

#### 3.1.2 黄金与虚拟币的来源和边界

| 产品 | 历史与实时来源 | 接入要求 |
| --- | --- | --- |
| XAU/USD 报价 | [OANDA K 线](https://developer.oanda.com/rest-live-v20/instrument-ep/)单次最多 5,000 根，[报价流](https://developer.oanda.com/rest-live-v20/pricing-ep/)每品种每秒最多四次更新 | 核实账户可用的[具体产品](https://www.oanda.com/bvi-en/cfds/hours-of-operation/)。流可能省略中间更新，收盘核对供应商 K 线。[volume 是报价次数](https://developer.oanda.com/rest-live-v20/instrument-df/)，原始成交量留空 |
| COMEX 黄金期货 GC | [CME 历史与实时服务](https://www.cmegroup.com/market-data/real-time-and-historical-data.html)或 [Databento GLBX.MDP3](https://databento.com/docs/datasets/glbx-mdp3) | 数据集整体从 2010 年 6 月起，按合约月确认实际深度、撮合与结算口径。成交量、订单流研究优先使用交易所成交，连续合约另存换月规则 |
| 上海黄金交易所 Au99.99、Au(T+D) | [上金所行情产品](https://www.sge.com.cn/sjzx/rzxxs)区分历史、延时、展示与非展示实时行情 | 分产品申请。核对报价单位、合约单位、交易日归属和夜盘，分别建档 |
| 伦敦黄金基准价 | [LBMA Gold Price](https://www.lbma.org.uk/prices-and-data/about-lbma-dauly-auction-prices)在定价日伦敦时间 10:30 和 15:00 定价 | 独立基准序列用于估值与比较，不前向填充成分钟成交 |
| Binance 现货、合约 | [历史日包和月包](https://github.com/binance/binance-public-data)、[现货 WebSocket](https://github.com/binance/binance-spot-api-docs/blob/master/web-socket-streams.md) | 现货公开归档自 2025-01-01 改用微秒时间戳，按产品和文件日期解析，不能套用到所有流。现货 K 线以 `x=true` 识别闭合 |
| OKX 现货、永续 | [历史下载](https://www.okx.com/historical-data)列出逐笔自 2021-09、资金费率自 2022-03、L2 自 2023-03、K 线自 2023-07。[API](https://www.okx.com/docs-v5/en/)提供历史查询和订阅 | `confirm=1` 才提交闭合线。下载页起点按产品核实，更早窗口只在成交完整且规则可核对时重建，记录派生来源 |
| 多交易所数字资产 | 跨场所统一询价 [Kaiko 行情与深度](https://www.kaiko.com/products/l1-l2-data) | BTC、ETH 等按场所、交易对、现货或永续分别存储。成交价、指数价、标记价、资金费率独立，按服务地区和合同确定可用范围 |

<a id="fundamental-sources"></a>

#### 3.1.3 公司主数据与历史时点财务

**同一家公司可以有多个上市标的。** 先将来源的公司编号映射到内部公司，再关联证券、上市交易场所和第 3.8 节的行情序列。以印度同一公司在 NSE、BSE 交易为例，核实 ISIN、证券类别和上市区间后关联同一证券，分别保留场所代码、报价、成交量与交易状态。公司报表按发行人、报告期、报表范围和披露版本去重。不同交易所公告各自留存来源和发布时间。

| 数据对象 | 持久化内容 | 供公式与回测使用的规则 |
| --- | --- | --- |
| 公司档案与证券主数据 | 公司名称、曾用名、本地名和英文名、注册地、主营业务、行业体系、来源编号、ISIN、历史代码、上市与退市日期、交易状态、交易及报告币种 | 维护有效区间和来源，按历史日期还原股票池。仅凭简称或代码不能合并公司 |
| 报表与公告 | 资产负债表、利润表、现金流量表、每股指标，原文或获准保留的索引、公告编号、原始字段、会计准则、合并或单体、币种、单位、报告期及各次更正 | 按第 3.2 节记录发布、接收和可见时间。累计值与单季值分开，无法确认原始版本时限制历史财务筛选 |
| 股本、股东、行业与公司行动 | 总股本、流通股本、主要持股、指数成分与权重、行业分类、分红、配股、拆合股、增发和各自生效日 | 历史排名按当时成员计算，复权因子保留事件依据。原币金额、折算汇率、时点与目标币种分别记录 |
| 派生财务指标 | TTM、PE、PB、PS、ROE、ROA、同比增速、行业排名与多因子评分 | 由当时可见的原始数据和价格计算，复用第 7.3 节物化规则。冻结任务保留输入与算法版本，缺失或无效分母返回原因 |

**取数示例。** 米筐 `get_pit_financials_ex` 按决策日期取历史版本，港股接口已折为港币的金额不得再折算，原币需从原报告核验。SEC 首次导入用批量文件，增量按发行人 CIK 关联 `submissions` 和 `companyfacts`，按申报编号定位 10-K、10-Q、8-K 及修订文件。核对同一事实的期间、单位及披露时间。若年报于次年 4 月 20 日首次披露，3 月的选股任务看不到该年报，后续更正也不得覆盖初版回放。

**跨市场公司关系。** 为公司、证券、场所上市记录分别分配稳定标识。A 股、H 股和存托凭证分别保留证券身份，ADR 与基础证券间另存转换比例、单位、有效期和当时可见时点。公司更名、合并、分拆、私有化及退市保留前后关系与公告依据。财务科目映射按会计准则、报表范围和版本管理，保留来源科目和单位。公司排名按发行人去重，证券级排名分别列示。未知转换比例、不可比科目或已包含其他股类的总股本不得直接合并计算市值。

<a id="feed-procurement"></a>

#### 3.1.4 采购范围、成本和授权验收

**历史覆盖目标。** 按已上市或已上线的实际年限和可获授权范围确定起点。采购目标与本地热存储期限分开，按第 3.9 节保存原始日线、基础分钟线及事件，其他周期和指标优先本地派生。

| 数据 | 建议询价范围 | 缺口处理 |
| --- | --- | --- |
| 股票行情及交易状态 | 上市以来日线、公司行动和退市记录，1 分钟目标 10–15 年 | 分市场、板块和年份登记最早可用日期及缺失区间。只有当前名单时不发布历史全市场结果 |
| 财务与分类 | 财报目标 15 年以上，指数成员 10–20 年，行业分类 10 年以上 | 逐项核对初次披露和修订。缺少时点版本时缩短可用研究区间并明确标记 |
| 黄金 | 日线目标 30 年以上，分钟目标 10 年以上 | 分开报价源、基准和到期合约。不同产品不能拼接补足年限 |
| 虚拟币 | 各交易对上线以来日线和分钟线，永续另取资金费率历史 | 核对下架、换币、精度调整及日切规则。逐笔和盘口仅按研究或重建需求采购 |

**研究价格快照。** 下表仅供样本阶段比价，币种按原价目表保留。企业端另计历史回补、实时连接、交易所许可、非展示计算、用户展示与再分发、存储期限和技术支持。签约前按地区、账号、产品和计费周期重新询价。

| 产品 | 公开参考价 | 适用条件 |
| --- | --- | --- |
| [Tushare 股票分钟](https://tushare.pro/document/2?doc_id=290) | 历史 CNY 2,000/年，实时 CNY 1,000/月 | 历史产品标示从 2009 年起，分钟权限单开。按具体接口核实用途 |
| [Alpaca 股票](https://docs.alpaca.markets/us/v1.1/docs/about-market-data-api) | Basic 免费，Algo Trader Plus USD 99/月 | Basic 实时 IEX 限 30 个标的，Plus 扩大到全美交易所。企业平台另询价 |
| [Massive 股票](https://massive.com/pricing) | Developer USD 79/月，Advanced USD 199/月 | 按套餐核实即时性、历史文件及财务权限 |
| [J-Quants 股票分钟及逐笔](https://www.jpx.co.jp/english/corporate/news/news-releases/6020/20260119.html) | 增购 JPY 5,500/月 | 另需 Light 或以上基础套餐 |
| [Kite Connect](https://kite.trade/) | INR 500/月 | 含历史 K 线及 WebSocket，限获准用途 |

**签约和放行。** 每条来源按“市场 × 产品 × 数据集 × 用途 × 租户或账户 × 地区 × 有效期”登记书面依据。除展示、非展示、留存、导出和再分发外，分别确认回测、自动交易、派生指标及选股结果、跨租户共享、向模型提供数据和训练用途。未取得依据的能力保持关闭。合同终止时核对原始文件、缓存、备份和派生副本的处置范围，按 Q122 处理不可复现任务。

**适配与交付。** 在现有 `Market` 的 Worker 内按能力分开适配批量文件、历史 K 线、实时报价、逐笔、盘口、证券名册、交易日历、财报、公司行动、公告和汇率。接口返回来源、覆盖区间、时间单位、成交量口径、延迟类型及可用版本。大批量初始化优先用文件，分页接口按窗口补洞，盘中用流式订阅或批量闭合线轮询。归档走第 3.3 节，在线订阅走第 3.4 节，公式与策略不直接调用供应商。切换来源需重新核对授权、场所、价格与数量口径，经重叠窗口比对后发布新序列及清单，保留原回放依据。

<a id="free-data"></a>

#### 3.1.5 免费接口与低成本验证路径

**第一批样本建议选沪深历史日线及 5 分钟线、美股单场所行情、BTC/USDT 历史分钟线和黄金报价。** 先验证归档、回放和分发，再逐个市场评估覆盖缺口。免费产品分公开免密、注册免费、合资格账户附带和限额体验四类。每次接入都要记录地区、账号条件、有效期、频率、历史深度、可订阅数量和用途。按第 3.1.4 节核验留存、计算和展示权后，才能将样本用于相应任务。

| 市场 | 历史数据入口 | 盘中数据入口与免费边界 |
| --- | --- | --- |
| 沪深 A 股 | [BaoStock 免费软件包](https://pypi.org/project/baostock/)的 [`query_history_k_data_plus`](https://www.baostock.com/mainContent?file=stockKData.md) 提供日、周、月及 5/15/30/60 分钟线，不含 1 分钟线。北交所另核覆盖 | [富途](https://openapi.futunn.com/futu-api-doc/intro/authority.html)列出境内认证客户免费 LV1。[长桥](https://open.longbridge.com/zh-CN/pricing)为 LV1 推广免费，实时限中国大陆 IP，其他地区延迟 15 分钟 |
| 港股 | [富途历史 K 线](https://openapi.futunn.com/futu-api-doc/quote/request-history-kline.html)和[长桥历史 K 线](https://open.longbridge.com/zh-CN/docs/quote/pull/history-candlestick)按账号确认可用周期与起点 | 富途境内认证客户免费 LV2、国际客户免费 LV1。总资产低于 1 万港元的基础档列出实时额度 100、七天历史标的额度 100，两套额度分开计。长桥 LV1 属推广权益 |
| 美股 | [Alpaca Basic](https://docs.alpaca.markets/us/docs/about-market-data-api) 历史从 2016 年起，每分钟 200 次，核对最近 15 分钟的数据限制。财报用 [SEC EDGAR](https://www.sec.gov/search-filings/edgar-application-programming-interfaces) | 免费 WebSocket 实时覆盖 IEX，最多 30 个标的。长桥美股 LV1 可作对照。策略要求综合成交量时不得用单一场所代替 |
| 日股 | [J-Quants Free](https://jpx-jquants.com/en/spec/data-spec) 的日线及部分基本数据覆盖两年、延迟 12 周。[免费方案](https://jpx-jquants.com/en/help/plan)有效期一年，分钟数据另购 | [kabu Station API](https://kabu.com/item/kabustation_api/default.html) 达到 Professional 或以上条件后可免 API 费，限合资格客户本人使用。未确认可供平台共享的免费实时流 |
| 印度 | [Upstox](https://upstox.com/trading-api/) 提供免费行情 API，需账户与应用。[历史分钟](https://upstox.com/developer/api-documentation/v3/get-historical-candle-data/)从 2022 年 1 月起 | 研究先试 [Market Data Feed V3](https://upstox.com/developer/api-documentation/v3/get-market-data-feed/)。普通用户最多 2 条连接，单独订阅 LTPC 或 Full 分别最多 5,000 或 2,000 个标的，混合订阅额度更低。Kite 作为收费备选 |
| 越南 | [FiinQuant 免费体验](https://fiinquant.vn/Pricing)最多 33 只，日线最长一年、分时最长一个月。[Vnstock 社区版](https://vnstocks.com/docs/vnstock/v4/gioi-thieu-vnstock)可补充研究样本 | FiinQuant 免费档列出 1 条连接、最多 33 只、90 次请求/分钟、10 万次/月，支持 1m、5m、15m、1h、4h。用三市场样本核验实际可选证券 |
| 国际与国内黄金 | [Gold API](https://gold-api.com/faqs) 的历史与 OHLC 共用每小时 10 次免费额度，需要密钥。[OANDA 模拟账户](https://developer.oanda.com/rest-live-v20/introduction/)需确认所在地区及 XAU/USD 权限 | [XAU 最新报价](https://api.gold-api.com/price/XAU)免密，[文档](https://gold-api.com/docs)列出每秒 6 次。仅用于报价验证。[上金所公开页面](https://www.sge.com.cn/sjzx/yshqbg?type=history)提供延时行情，国内实时行情及 COMEX 成交另询价 |
| BTC、ETH 等虚拟币 | [Binance 公开归档](https://data.binance.vision/)用于批量历史，[OKX 历史文件](https://www.okx.com/historical-data)作独立来源 | [Binance 现货公开 REST 与 WebSocket](https://developers.binance.com/docs/binance-spot-api-docs/faqs/market_data_only)免密。[OKX Market Data](https://www.okx.com/docs-v5/en/) 可用公开行情接口。分别核验地区可用性、限频、交易对及数据许可 |

[AKShare](https://github.com/akfamily/akshare) 可用 `stock_zh_a_hist`、`stock_zh_a_hist_min_em` 和 `stock_zh_a_spot_em` 等接口做历史抽查与快照对照。记录上游站点、库版本和实际返回窗口，检查缺列、异常零价、限流及更新时间。开源库的许可不授予上游数据再分发权。若只有快照或近期窗口，不能宣称覆盖全市场历史分钟线。

**从免费样本过渡到完整历史。** 按场所、产品、原生周期和来源记录连续覆盖区间。某股票只有旧的 5 分钟线时保留其原生序列，从获得完整 1 分钟线之日起建立新序列。5 分钟策略可在已核对时段边界与复权口径后跨段回放，1 分钟策略只能使用有真实覆盖的区间。禁止把一根 5 分钟线拆成五根伪造的分钟线。新增订阅超过额度时报告缺失标的，暂停依赖完整股票池的排名和预警。

**本次连通性记录。** Gold API 返回过 XAU 价格，[Binance 历史请求](https://data-api.binance.vision/api/v3/klines?symbol=BTCUSDT&interval=1m&limit=1000&startTime=1735689600000)返回 1,000 根分钟线，见[压缩实验](#bar-compression-test)。OKX 在本地 HTTPS 建连失败，仅核对了接口文档。其余候选未做本地全链路取数，尚未验证持续订阅、断线恢复和交易时段内的延迟。

### 3.2 标的身份与时间口径

| 数据 | 关键字段与含义 |
| --- | --- |
| 标的与市场 | `InstrumentId` 稳定标识产品或合约，交易所、代码、板块、上市区间、证券状态和代码映射均带有效期。历史股票池保留退市证券 |
| 日历与时段 | `TradingDate` 按市场业务日或产品日切规则确定。日历含竞价、连续交易、休市及允许撤单区间。沪深示例用 `Asia/Shanghai`，跨系统时刻存 UTC |
| 日线与分钟线 | `SeriesId, BarStartUtc, BarEndUtc, Revision`，原始 OHLC、数量、计价资产及单位由序列定义解释。区间左闭右开，按场所规则明确收盘撮合归属 |
| 来源与更正 | `EventAtUtc` 表示事件发生，`PublishedAtUtc` 表示来源发布，`ReceivedAtUtc` 表示本系统收到，`AvailableAtUtc` 表示策略可见。保留版本、源序号及质量标志 |
| 财务与公司行动 | 财报期末日、公告时间、更正时间、股权登记日、除权日、到账日独立。拆分、送股、分红和配股保存原始事件与生效规则 |
| 指数和行业 | 保存成员、分类、权重的生效区间及当时可知的发布日期。历史截面按决策时点重建 |

实盘可见时间取可核实的来源发布时间、实际接收时间和校验完成时间中的最晚者。来源未提供发布时间时该字段留空，标明依据，不得早于实际接收和校验完成。历史回填时，按可核验的历史发布时点加模型延迟重建可见时间，另存本次导入时间。时间精度只有日期时采用保守的下一可交易时点，并披露假设。缺少历史版本依据时限制该数据的研究用途。

**回放规则。** 固定清单决定可读取哪些版本，决策时钟决定其中哪些版本已经可见。回测逐事件把截止时间推进到本次决策时刻。对每条收盘线，先限定 `BarEndUtc <= asOfUtc` 且 `AvailableAtUtc <= asOfUtc`，再按序列和窗口选择已发布的有效修订。修订号由采集端依来源版本顺序归一，旧报文迟到不得覆盖新值。同版本内容冲突时隔离核查，撤回事件生效后窗口转缺失。若清单只保留了事后修订值，且无法证明当时可见版本，标记该窗口不可用于时点回测。

**例子**　某公司在 D 日收盘后公布财报，D+3 再发布更正。D 日收盘前的策略只能看到上一期已公开数据。D+1 的决策可读初版，D+3 更正发布后才能读修订值。重跑 D+1 时即使使用包含更正的新数据包，也要按当时可见时间筛选版本。

<a id="time-policy"></a>

#### 3.2.1 全球市场时间与交易日历

**时刻用 UTC 对齐，交易日由产品日历确定，用户时区只控制显示。** 例如纽约 7 月 13 日收盘时，北京已经是 7 月 14 日。这根日线、当日成交和当日收盘选股仍归属纽约市场的 7 月 13 日。不得直接截取 UTC 日期或用户当地日期作为交易日。

| 语义 | 字段示例 | 处理规则 |
| --- | --- | --- |
| 时间线上的瞬间 | `EventAtUtc`、`BarEndUtc`、`DecisionAtUtc`、`ExecutionAtUtc` | 接入时归一到 UTC。原始时间、偏移、时间单位和解析规则随来源批次或事件保留，同一时刻可有多笔成交，另用源序号或事件 ID 区分 |
| 日历日期 | `TradingDate`、`ReportPeriodEndDate`、`AccountingDate`、`SettlementDate` | 仅表示所属业务日或报告期，使用日期类型。禁止补成零点再转时区 |
| 当地时刻与时区 | `StartLocalTime`、`EndLocalTime`、`TimeZoneId` | 交易时段模板使用当地时间和 IANA 时区名。跨日段明确起止日期与交易日的关系，按日历生成 UTC 边界 |
| 偏移与持续时间 | `SourceOffsetMinutes`、`AvailableDelayMs` | 偏移用有符号分钟，可表示印度的 +330 分钟。纽约等市场不能用一个固定偏移推算全年开盘时间 |

**日历生成。** 由 `Market` 统一维护第 3.8 节的市场时区及产品日历，策略只消费已发布的交易日与 UTC 时段。时区规则来自 [IANA 时区数据库](https://www.iana.org/time-zones)，开休市与报撤权限依据交易所、产品和通道的有效规则，两者分别版本化。

1. **选择模板。** 按场所、产品和生效区间选择日历，区分盘前、集合竞价、连续交易、午休、收盘撮合、盘后、夜盘和维护。交易日、可看行情、可报单、可撤单分别判定，标的临时停牌另查证券状态。
2. **生成区间。** 覆盖所需历史，向前滚动预生成未来 12 个月。以交易所已公布安排为准，未确认日标记待核验。先解析当地起止日期和时间，再分别转成 UTC，按左闭右开区间查所属交易日。收盘撮合归属沿用第 3.5 节。跨夜品种按日历映射，不能简单给当地日期加一天。
3. **发布与修订。** 保存日历版本、时区数据版本或可复核的规则摘要、已解析 UTC 区间及公告可见时间。节假日变更、提前收市和临时休市触发重算并更新受影响的任务、聚合及缓存。回测锁定快照，按当时已知版本回放，禁止用事后修订覆盖旧决策。
4. **处理歧义。** 时间戳按来源声明的秒、毫秒、微秒或纳秒解码。没有偏移的当地时间先查来源时区。夏令时回拨出现两个候选时刻时，用明确偏移或可核验的源记录消歧。遇到不存在的当地时间、偏移与区域规则冲突或无法消歧时隔离，禁止按宿主机时区猜测。
5. **切分周期。** 分钟线按实际连续时段切窗，日线按交易日归属，周、月、季、年按交易日对应的市场周期归组。可在日历中预计算周期键，跨年周同时保存周所属年。BTC 的 UTC 零点、北京时间零点和交易所原生日切使用独立规则，边界不同则分开建序列。

**纽约时间换算样例。** [NYSE 核心时段与提前收市日历](https://www.nyse.com/trade/hours-calendars)使用纽约当地时间。下表均为股票核心交易时段，北京收盘列明确显示跨日。

| 交易日 | 纽约开盘至收盘 | UTC 开盘至收盘 | 北京开盘 | 北京收盘 |
| --- | --- | --- | --- | --- |
| 2026-01-12，冬季 | 09:30–16:00 | 14:30–21:00 | 01-12 22:30 | 01-13 05:00 |
| 2026-07-13，夏季 | 09:30–16:00 | 13:30–20:00 | 07-13 21:30 | 07-14 04:00 |
| 2027-11-26，提前收市 | 09:30–13:00 | 14:30–18:00 | 11-26 22:30 | 11-27 02:00 |

#### 3.2.2 决策时钟与跨市场回放

`Market` 提供交易日解析、时段查询、前后交易日和周期边界计算。策略、回测与预警从运行上下文获取可注入的 `TimeProvider`。实盘和实时模拟使用 UTC 时钟，历史回放由事件推进模拟时钟，测试固定起点与步长。公式不得直接读取 `DateTime.Now`、宿主机日期或客户端时钟。

- **分钟线闭合与可用分离。** 上海 09:30–09:31 的一分钟线，若在 09:31:00.300 发布、.500 接收、.600 校验完成，最早于 01:31:00.600 UTC 可用于收盘决策。窗口结束到可见之间仍不可用，后到更正按新版本处理。
- **跨市场条件使用同一截止时刻。** 北京时间 2026-07-13 10:00 对应 02:00 UTC、纽约 07-12 22:00。此时美股 07-13 尚未开盘。固定 `asOfUtc = DecisionAtUtc`，分别按第 3.2 节的窗口结束与可见时间条件选择有效修订，再按最大陈旧时长判断能否沿用前一交易日。禁止仅用两地 `TradingDate` 相等来关联美股收盘与 A 股盘中信号。财报、汇率和跨市场排名同样按可见时点对齐。
- **在线调度按日历触发。** 例如“开盘前 15 分钟”从该交易日实际开盘 UTC 时刻倒推，休市日跳过。日历修订后撤销过时触发计划，按策略、场所、交易日和逻辑触发点幂等，防止重排或节点接管导致重复执行。

### 3.3 文件发布与补数

1. **登记批次。** 按来源、授权范围、数据类型、交易日和源批次号去重。原始文件记录大小、摘要、来源时区、下载时间和解析器版本。
2. **标准化。** 以产品、场所及交易日解析代码，统一时间和数值单位。按源序列域检查跳号与重复，缺口用上游补发或历史查询填补。无序号的数据按覆盖区间和业务键复核。
3. **质量判定。** 校验高低价包络、非负量额、合法交易时段、证券集合与预期分钟数。按供应商口径区分停牌、无成交、延迟和缺失。竞价归属一致时再核对日内汇总和日线。
4. **发布清单。** 先写不可变对象并核验可读性与摘要，再在 Market 本地事务内登记文件列表、覆盖范围、质量结论和父版本，原子更新已发布版本指针。历史查询只消费已发布清单。实时读取已持久化且校验通过的增量，记录起止位置，随后与归档逐窗核对。
5. **处理失败。** 写文件后数据库失败时按批次复用已校验对象。独立清理任务仅回收超过宽限期、无任务租约且无清单引用的对象。数据更正生成新版本，列出受影响的因子、回测和部署。
6. **保留证据。** 原始数据按授权期限留存。到期前识别依赖，依法依约删除或限制访问，报告标明可重算状态。数据更正后保留旧运行记录，另发起可比较的重算任务。

推荐对象路径示例，实际读取由服务端根据清单解析。

```text
raw/{scope}/{source}/{deliveryId}/{fileId}
bars/{scope}/{source}/{assetClass}/{venue}/{interval}/year={yyyy}/month={mm}/{revision}/{part}.parquet
runs/{tenantId}/{runId}/{attemptId}/fills.parquet
runs/{tenantId}/{runId}/{attemptId}/equity.parquet
runs/{tenantId}/{runId}/{attemptId}/manifest.json
```

日线可按年合并，分钟线先按月分区并在分区内按序列、时间排序。根据常用查询测量扫描字节与小文件数量后调整。压实产生新清单，已固定旧清单的任务继续读原文件。租户私有数据与获准共享的市场数据使用独立授权域。

<a id="subscriptions"></a>

### 3.4 分钟行情订阅与共享采集

**策略、公式预警和归档任务分别声明数据需求。** `Market` 合并许可与口径相同的上游请求，正式消费者接收已确认窗口。`Research` 保存选股与预警进度，`Trading` 保存部署进度并决定订单是否受理。三个模块分别维护自身状态，不能用采集成功代替消费者执行成功。

以同一授权域、同一供应商、同一未复权口径为例，假定上游提供已收盘的 1 分钟 K 线，5 分钟线可由同一口径合成。

| 在线策略 | 需要的行情 | 触发条件 |
| --- | --- | --- |
| A、B | 贵州茅台 600519.SH，1 分钟 | 各自收到同一根已收盘分钟线后独立计算 |
| C | 贵州茅台 600519.SH，5 分钟 | 五根预期分钟线齐全并确认收盘后计算 |
| D | 中国平安 601318.SH，1 分钟 | 该证券的分钟线确认收盘后计算 |
| E | 贵州茅台、中国平安，1 分钟 | 两只股票的同一窗口都满足数据要求后计算一次 |

五个策略共六条逻辑订阅，合并为两个 1 分钟采集任务。按单股票接口每分钟成功请求一次估算，正常连续交易的五分钟内共发出 10 次请求。若批量接口支持同时获取两只股票，则为 5 次。首轮预热、重试、补缺和更正另计。

```mermaid
flowchart LR
    S["策略部署与订阅清单"] --> M["Market 授权与需求合并"]
    M --> F["采集 Worker"]
    P["行情供应商"] --> F
    F --> L["标准化、校验与持久化"]
    L --> B["1 分钟收盘事件"]
    B --> G["按交易时段聚合"]
    G -->|5 分钟收盘事件| R["按订阅分发"]
    B --> R
    R -->|茅台 1 分钟| AB["A、B 各自的 Channel"]
    R -->|茅台 5 分钟| C["C 的 Channel"]
    R -->|平安 1 分钟| D["D 的 Channel"]
    R -->|两只股票 1 分钟| E["E 的 Channel 与窗口对齐"]
    L --> V["展示快照与 SignalR"]
```

#### 订阅生命周期

1. **注册。** 订阅方提交目标集合、周期、预热长度和生效窗口。Market 从可信上下文取得租户、用途、消费者类型与实例身份，检查授权有效期、证券范围和数据口径。按消费者及订阅版本幂等更新，重复启动保持一份有效关系。
2. **合并。** 用环境、许可共享域、第 3.8 节的基础行情序列和上游采集能力定位采集任务。默认按租户隔离，只有合同明确授权共享时才跨租户合并。5 分钟需求可转换为 1 分钟采集依赖，保留原始输出周期。
3. **启动。** 第一个有效需求创建采集任务。其余订阅只更新反向索引。索引按输出流定位消费者实例、逻辑执行分片和订阅代次，重启时从持久化关系重建。引用计数由有效关系推导，归档及聚合依赖也计入。
4. **变更。** 调整股票池时先建立新增订阅并预热，再从约定窗口切换版本。策略停止后取消对应关系，最后一个需求退出后延迟释放上游资源。撤权立即停止该订阅的投递与执行，并清理待处理数据，独立授权的其他订阅继续运行。
5. **接管。** 多个采集实例按分片租约和递增代次确定唯一有效写入者。续租失败后停止发起请求，落盘时拒绝旧代次。故障交接可能产生重复请求，按行情业务键与修订号去重。

#### 行情接口适配

| 上游能力 | 采集方式 | 数据完整性 |
| --- | --- | --- |
| WebSocket 长连接 | 合并订阅后按增量增删证券，监控心跳与最后连续序号 | 重连后先订阅并缓冲增量，再取快照或补发缺失区间，按序衔接 |
| HTTP 批量分钟线 | 按交易日历、发布时间和供应商单批上限分组请求 | 逐只校验返回的窗口与状态，限次补取缺失证券 |
| HTTP 单股票分钟线 | 每个采集键同一窗口只允许一个在途请求，按配额限制并发并设置截止时间 | 供应商仍返回上一分钟时等待其发布，超过时限标记缺口并暂停依赖该数据的决策 |
| 仅提供最新价快照 | 记录观察时点与报价，供有权页面或明确使用快照的策略消费 | 每分钟取一个价格无法还原分钟内高低价、成交量和成交额。要求完整 K 线的策略需接入分钟线接口或可验证的逐笔流 |

供应商切换前核对证券映射、成交量单位、复权、竞价归属和发布时间。按来源记录切换边界，完整回补受影响窗口后再恢复计算，避免拼接不同口径的数据。

<a id="feed-arbitration"></a>

#### 多来源冲突与切换

按市场、产品、字段、时段、授权用途和生效期登记权威来源、主供、备用与仅供核对的来源。先归一证券身份、单位、复权、区域时间和竞价归属，再按字段比较。价格按报价档位和绝对误差检查，数量和金额另定允许差异，阈值随规则版本发布。

| 状态 | 选择与发布 | 对策略的影响 |
| --- | --- | --- |
| 正常、延迟或缺失 | 主供满足时限则继续使用。超时只切换到同口径、已获准且覆盖完整的备源 | 登记最后旧窗口和第一新窗口，重叠回放核对后恢复。无法证明连续时保持暂停 |
| 冲突、待核验 | 保存候选值、来源修订、差异、裁决依据与责任人。无确定性依据时转人工 | 受影响窗口标为不可交易。禁止投票选值、拼接不同来源的 OHLC 或静默取平均 |
| 已修复或撤回 | 新增修订或撤回记录。主供恢复经观察期和重叠校验后在固定边界切回 | 按第 3.11、5.8 节重算并处置待发意图。已发生的决策和成交保留原依据 |

例如两源收盘均为 10.51，另一源为 10.50，同时量相差 200 股。即使价格多数一致也要核查成交范围和来源修订。以裁决实际可用时刻发布，不能让后来的裁决提前进入历史回放。

<a id="feed-coverage"></a>

#### 共享采集、全历史归档与缺口补齐

**先决定要保留哪些历史，再决定哪些行情需要实时获取。** “全历史”以已登记的授权序列、有效起止日、时段和基础周期为范围。无人订阅的证券也可能需要归档。单凭策略订阅记录不能证明历史完整。

| 用途 | 采集安排 | 停止或恢复条件 |
| --- | --- | --- |
| 全市场历史留存 | 每个来源登记覆盖清单，按历史上市区间、交易日历和授权逐日生成预期窗口。优先用已获权的批量历史文件补齐未实时订阅的证券 | 即使全部策略退出，也要完成当日核对。来源不支持回补时，须事先安排持续采集或缩小可承诺的覆盖范围 |
| 分钟策略、选股与预警 | 同一基础序列共享上游连接和已确认增量。为各消费者分别记录用途、派生周期、预热与连续进度 | 某策略下线只解除其依赖。预警由服务端维持，关闭页面不会退订。最后一个实时依赖释放后可停轮询 |
| 图表与最新价 | 在许可范围内复用展示快照，按需合并盘中更新。独立的展示授权不能用于自动化计算 | 页面断开释放展示引用。缓存失效后按版本重新订阅，禁止回填为正式 K 线 |

**单证券请求示例。** 同一授权域内，策略 A 订阅 1 分钟，公式预警 B 订阅 5 分钟，归档计划 C 保留 1 分钟。若共享口径完全一致，09:30 至 09:35 正常只需 5 次单证券请求。A 收到 5 个窗口，B 收到 1 个完整窗口，C 核对 5 条基础记录。退订 A 后 B 仍需分钟输入。B 也退出后，若 C 只能靠实时采集保全历史则继续采集，若 C 已有可验证的批量回补路径则可停实时请求。

**来源返回当日累计量时**，按来源、标的、业务日和计数器重置范围保留相邻快照。相邻分钟连续确认值从 1,000 增至 1,250，区间量为 250。重复快照不重复加量。若中间漏掉两个窗口，累计差只能说明整个缺口的总量，不得平均分配给各分钟。计数器回退、首笔基准未知或来源切换时先核实重置与修订。区间 OHLC 仍须来自完整分钟线或可重建的原始流。

**发布覆盖报告。** 分别列出预期窗口、有效记录、按规则可解释的空窗、待补缺口与冲突记录。实时和盘后文件按第 3.2 节逐窗核对，同值合并来源证据，差异按权威顺序发布修订或隔离。覆盖不足时允许查阅已验证区间，拒绝依赖缺口的选股和回测。全市场筛选不能把未采集的标的静默当作未命中。

### 3.5 收盘事件、聚合与组合策略

| 事件 | 生成条件 | 下游行为 |
| --- | --- | --- |
| `BarUpdated` | 当前分钟仍在变化 | 看板可以合并相同证券的连续更新，默认分钟策略等待收盘 |
| `BarClosed` | 区间结束，供应商确认完成或满足经验证的完结规则，数据质量通过 | 发布不可变版本，按策略订阅触发计算 |
| `BarCorrected` | 已确认窗口收到有效更正 | 保存新修订，重算受影响的聚合线和指标。保留原决策依据，历史窗口禁止再次发单。尚未完成的意图和订单按第 5.8 节处理 |
| `GapDetected` | 超过等待期限仍缺数据或来源序号不连续 | 暂停受影响的订阅，记录缺失范围并发起补数 |

以下为合成的收盘事件。事件时间、窗口结束时间和策略实际可用时间分别保存。消息使用稳定标的与输出序列 ID，代码仅用于展示。

```json
{
  "eventType": "BarClosed",
  "eventId": "01942f29-9000-7001-8000-000000000005",
  "schemaVersion": 1,
  "sourceId": "sample-feed",
  "seriesId": "01942f29-9000-7001-8000-000000000004",
  "instrumentId": "01942f29-9000-7001-8000-000000000003",
  "symbol": "600519.SH",
  "interval": "1m",
  "priceBasis": "raw",
  "tradingDate": "2026-12-29",
  "barStartUtc": "2026-12-29T01:30:00Z",
  "barEndUtc": "2026-12-29T01:31:00Z",
  "eventAtUtc": "2026-12-29T01:31:00Z",
  "publishedAtUtc": "2026-12-29T01:31:00.300Z",
  "receivedAtUtc": "2026-12-29T01:31:00.500Z",
  "availableAtUtc": "2026-12-29T01:31:01Z",
  "open": "1500.00",
  "high": "1505.00",
  "low": "1498.00",
  "close": "1503.00",
  "volume": "125000",
  "volumeUnit": "share",
  "turnover": "187750000.00",
  "quoteAsset": "CNY",
  "revision": 1
}
```

**聚合规则。** 以上海时间 09:30 至 09:35 为例，取五根连续分钟线中首根的开盘价、最高价的最大值、最低价的最小值、末根的收盘价，成交股数和金额分别求和。聚合线的可用时刻不得早于最后一项输入可用且聚合完成的时刻。沪深股票按交易日历分别划分上午和下午时段，禁止跨午休、跨交易日拼接。缺少 09:32 至 09:33 的数据时暂缓发布，按来源定义分别处理停牌、无成交和数据缺失。

**组合对齐。** 策略 E 收到茅台 09:31 收盘线后，等待平安相同窗口的收盘线。每条流保存最后连续确认的窗口结束时刻，取必需流的最小值作为组合可计算到的时点。超过等待期限时按策略预设跳过或暂停，记录原因。补齐后可以恢复指标，过期窗口只能重放，禁止补发历史订单。

### 3.6 单节点与分布式投递

| 环节 | 首期单进程模拟盘 | 多节点部署 |
| --- | --- | --- |
| 行情输入 | 采集和策略执行同处一个 Worker 进程，已确认行情先写入可回放的分钟记录 | 采集端按已确认记录发布 Kafka 行情流，记录发布进度并重发未确认记录 |
| 分发 | 反向索引直接找到目标策略，向每个实例独立的有界 `Channel<MarketBar>` 写入 | 路由消费组按订阅版本将行情送入目标逻辑分片的持久化队列，执行节点再分发到各策略 Channel |
| 恢复 | 从持久化进度回放已确认的分钟记录，超出保留期则从归档或供应商补齐 | 按分片代次接管，重放未完成的投递。Kafka 保留期外从授权归档补齐 |
| 页面 | FusionCache + Redis 存最新快照，SignalR 推送合并更新 | 多实例 SignalR 使用独立实时背板，按授权分组。重连先注册并暂存增量，再拉带版本的快照，按连续版本去重衔接，缺口重新同步 |

**分发与消费进度。** Kafka 稳定运行时每个分区在同一消费组内由一个成员负责。策略路由、聚合、归档、展示和分析使用各自的消费组。对外投递按至少一次处理，消费进度、公式预警进度与策略运行进度分别保存。[Kafka 消费组语义](https://kafka.apache.org/41/javadoc/org/apache/kafka/clients/consumer/KafkaConsumer.html)

1. **冻结接收范围。** 路由器按窗口生效的订阅版本解析目标，先保存不可变的投递清单或其可重建引用，再按逻辑分片投递。清单绑定源事件、输出序列、窗口、修订、目标实例及订阅代次。多个实例可以共享同一份行情内容。
2. **允许中途重启。** 每个目标以事件身份、实例和订阅代次去重。所有目标分片确认持久接收后，按源分区提交连续完成位置。若部分写入后重启，读取原清单重试。新订阅从约定窗口和预热流程进入。
3. **执行前复核。** 按当前授权和实例代次检查旧清单。撤权、过期部署或已停止实例记录跳过原因，禁止投递给新实例。策略和预警分别在自身处理结果与检查点提交后确认完成。写入 Channel 后宕机时从检查点重放。

| 候选 Topic | 分区与用途 |
| --- | --- |
| `market.quote.v1`、`market.tick.v1` | 按合同选用报价或逐笔事件，按来源序列域检查缺口 |
| `market.bar.1m.v1` | 以授权域和 SeriesId 构成稳定键，同一根 K 线的收盘及更正共用同一分区 |
| `market.bar.5m.v1`、`market.bar.15m.v1`、`market.bar.30m.v1`、`market.bar.60m.v1`、`market.bar.daily.v1` | 按需求启用对应周期，独立日线按来源区分，记录输入版本与聚合规则。跨 Topic 的次序由窗口和修订号判定 |

行情流与交易 Outbox 独立管理。示例主题名表示逻辑用途。按许可隔离实体主题或由有权的路由层过滤，同一主题中的消息键只用于分区。策略实例仅接收获授权的行情，业务模块通过 Full.NET 适配层接入。Redis 快照键包含环境、授权域、输出序列、周期、数据版本和契约版本，历史查询另按第 7.3 节限定可见时刻。Redis Pub/Sub 断连期间可能丢失消息，策略恢复依赖持久化记录和消费进度。[Redis 投递语义](https://redis.io/docs/latest/develop/pubsub/)

**慢策略隔离。** 每个策略使用独立的有界队列和串行处理循环。分发器尝试写入，队列满时单独标记该实例落后，暂停新决策，记录首个未处理窗口并从持久记录追赶。其余策略继续。不得静默丢弃收盘线，也不得等待慢策略耗尽整个分发器的处理时间。

### 3.7 策略接入与重启恢复

下列 C# 接口示意策略与执行器的职责。`seriesId` 指向获准的输入序列，执行器在激活前解析目标周期对应的输出序列，无法确认聚合口径时拒绝激活。单标的和组合策略都接收对齐后的 `DecisionWindow`，包含本次决策时刻、各输入的窗口与修订、组合快照和运行模式。策略输出目标与原因，Trading 决定是否受理。

```csharp
public interface IStrategyContext
{
    ValueTask SubscribeAsync(
        Guid seriesId,
        BarInterval interval,
        int warmupBars,
        CancellationToken cancellationToken);
}

public interface ITradingStrategy
{
    ValueTask OnStartAsync(IStrategyContext context, CancellationToken cancellationToken);
    ValueTask<StrategyDecision> OnWindowAsync(
        DecisionWindow window,
        CancellationToken cancellationToken);
    ValueTask OnStopAsync(CancellationToken cancellationToken);
}
```

1. **预热。** 策略声明基础行情序列、周期及所需历史根数。先登记实时订阅并记录各流的切换位置，缓存后续增量，再加载截至切换位置的历史数据。预热、补缺和重放期间关闭实时发单能力。
2. **衔接。** 按授权域、序列、输出周期、窗口和修订号去重，校验连续性后按序处理积压。对每个策略实例固定订阅版本，完成预热且必需流追至允许的新鲜度后才进入在线状态。
3. **提交。** Trading 在本地事务中保存窗口各输入位置、指标状态或重建引用、决策与后续待处理意图。用租户、账户、逻辑策略、决策窗口和决策序号防重。执行代次与部署版本用于拒绝旧写入，版本切换不得重开已决策窗口。重启后可继续处理尚未执行的意图，先复核行情依赖、目标版本、有效期、暂停状态与风险。被替代的意图只能查阅。 组合自动调仓按[第 11.3 节](#rebalance-identity)关联同一逻辑决策，计划换版不改变该身份。
4. **重启。** 新实例取得执行代次，重建订阅并从最后确认进度恢复。发现未决委托时先按第 5.3 节查单。缺口无法补齐、策略版本不一致或授权失效时保持暂停并告警。进程异常退出时由租约回收和部署状态对账清理订阅。

**策略内部状态。** 每个实例声明状态结构版本、初始化点、可重放事件类型和迁移办法。按窗口将连续亏损次数、入场依据、持有期最高价、止损状态、当日调仓次数、冷却截止 UTC、定时器进度和随机序列位置与输入进度、决策及待处理意图原子关联。大快照先写不可变对象，校验摘要后再提交引用。保留影响状态的成交、撤单、资金变化及人工干预顺序。账户实际余额、冻结和已发委托始终以 Trading 权威记录为准。

恢复时加载匹配版本的快照，按原事件顺序补至连续位置，重放期间禁止对外发送。结构不兼容时只能经验证转换或从可信起点重建，缺少输入时暂停。对照连续运行与中途重启后的状态摘要、触发次数、目标及订单意图，确保冷却期和止损不因接管重置。

<a id="markets"></a>

### 3.8 多市场与多资产的行情口径

**一条行情序列对应一个明确的市场、产品、价格类型和时间规则。** 用户可以搜索“黄金”或“BTC”，选中具体行情后，订阅、图表、因子和回测共用同一个序列标识。以下市场作为接入样例，实际数据范围取决于行情合同及账户所获授权。

| 市场与示例 | 时间与交易日 | 价格、数量及特殊处理 |
| --- | --- | --- |
| 沪深北 A 股，以 600519.SH 为例 | `Asia/Shanghai`，按交易所日历分上午、下午及竞价阶段 | 人民币/股，原始价格和复权因子分开保存，保留停复牌和历史股票池 |
| 港股，主板与 GEM | `Asia/Hong_Kong`，区分竞价、午休、半日市及收市安排 | 保存前导零、交易柜台币种和每手股数。港股通资格按生效日期另记 |
| 印度，NSE 与 BSE | `Asia/Kolkata`，按交易所日历记录特殊交易时段 | 按场所保存 INR 报价与成交量，双重上市证券的公司财务不重复计入 |
| 越南，HOSE、HNX、UPCoM | `Asia/Ho_Chi_Minh`，分别配置交易阶段、午休和停牌 | 以 VND 为计价币种，核验来源价格倍率及股、手转换，分开标记撮合与协议成交 |
| 美股，NYSE 上市股票 | `America/New_York`，NYSE 核心时段通常为当地 09:30 至 16:00。盘前、盘后及合并时段分别标识，按日期处理夏令时和提前收市 | 美元/股，精度允许碎股。单场所成交与综合行情分别登记，禁止重复累计交易量。[NYSE 交易日历](https://www.nyse.com/trade/hours-calendars) |
| 日股，东京证券交易所 | `Asia/Tokyo`。自 2024-11-05 起为 09:00 至 11:30、12:30 至 15:30，紧邻此前的下午收盘时间为 15:00 | 日元/股，交易单位与价格档位按生效期配置。历史回放分别使用当期 300 或 330 分钟的常规日模板。[JPX 历史时段](https://www.jpx.co.jp/english/equities/trading/domestic/tvdivq0000006blj-att/tradinghours_eg.pdf) |
| 现货黄金，XAU/USD | 按具体数据商的报价时段、维护窗口和日切规则。单独登记伦敦黄金基准价时点 | 美元/金衡盎司。买价、卖价、中间价分流。只有报价时成交量留空。LBMA 每日两次的基准价单列保存。[LBMA 基准说明](https://www.lbma.org.uk/prices-and-data/lbma-gold-price/lbma-gold-price) |
| 黄金期货，COMEX GC | 以 `America/Chicago` 解释芝加哥当地时段，逐合约按交易所业务日归属，识别前一自然日开始的交易时段、维护间隔、假日和到期 | 标准 GC 每份 100 金衡盎司，成交量用合约张数。逐合约保留成交收盘价、结算价、持仓量和到期信息。[CME 合约规格](https://www.cmegroup.com/markets/metals/precious/gold/specs) |
| BTC 现货，BTC-USD、BTC-USDT | 按交易场所和交易对建档。按全天候市场设计，内部统一日线默认 `Etc/UTC` 零点切日，保留平台原生日线边界与维护事件 | 成交数量以 BTC 表示，计价资产分别为 USD、USDT。交易精度与状态按场所读取。部分接口会省略无成交窗口，须核实后分类。[交易对元数据](https://docs.cdp.coinbase.com/api-reference/exchange-api/rest-api/products/get-all-known-trading-pairs) · [分钟数据语义](https://docs.cdp.coinbase.com/api-reference/exchange-api/rest-api/products/get-product-candles) |
| 上海黄金交易所，Au99.99 与 Au(T+D) | `Asia/Shanghai`，按产品日历归属业务日，跨自然日的交易时段保留原始时间 | 保存原生报价单位、合约乘数和数量单位，人民币克价与美元金衡盎司报价分开 |
| 虚拟币永续合约，BTC 或 ETH | 分别登记日切、维护及资金费率结算时点 | 区分线性与反向合约、张数和标的数量，按合约版本换算。标记价和指数价不得代作成交流 |

**标的、合约与行情序列分层。** `InstrumentId` 标识可区分的证券、报价产品、交易对或到期合约。每个 GC 到期月份有独立 ID。基础资产、计价资产、结算资产、交易场所、合约乘数、数量单位、价格档位、数量步长和生效区间登记在产品目录。代码变化通过历史别名解析。BTC 永续合约若接入，单独建档并保存标记价、指数价和资金费率事件。

`SeriesId` 绑定授权域、来源、场所或综合范围、标的、价格类型、时段模板、日切方式、输出周期及聚合规则。基础分钟线、派生 5 分钟线与权威日线各有独立序列。派生序列记录父序列和规则版本，订阅中心向上合并到相同基础采集任务。逻辑上按 `SeriesId + BarStartUtc + Revision` 区分同一窗口的历次更正。每根 K 线可追溯到所用规则版本。价格类型至少区分成交、买、卖、中间、结算和基准。收盘价与结算价可在不同时间公布，分别记录可见时间。

**统一数值契约。** 第 3.5 节示例的 `volume` 使用十进制字符串，`volumeUnit` 可取股、张、BTC 等单位代码。另存 `turnover` 与 `quoteAsset`。无成交量来源时成交量为 `null`，报价次数另存。数量为零表示来源确认零成交。对买卖报价先按同一时刻配对算出中间价，再计算其 OHLC。报价仅用于相应估值或报价策略，成交模拟需另外约定点差与流动性。

**时间与跨市场决策。** 时间戳用 UTC，额外保留交易日、时区、时段和日历版本。实时订阅采用第 3.5 节的窗口对齐逻辑处理同场次组合。跨市场策略为每条输入声明“本窗口必到”或“最近已知值”、最大陈旧时长和休市策略。按决策时刻筛选已经可见且已经结束的窗口，再选择当时最新的有效修订。休市、停牌、无成交、源端维护和采集失败分别编码。

例如北京时间周一 10:00 进行组合估值，正常交易日可选择已发布的 A 股与日股分钟线、美股最近一个已结束核心时段的收盘线、BTC 和黄金各自已确认的最新窗口。若美股上周五休市，则继续按日历回溯。页面列出每条行情的实际时间与陈旧状态。允许用于估值的旧收盘价不能据此放行休市市场的实时委托。

<a id="retention"></a>

### 3.9 股票与虚拟币行情保存清单

**优先保存不能从其他数据准确还原的事实。** 授权允许的全历史日线和 1 分钟线分别归档。日线便于全市场选股，也保留了供应商独立发布的收盘口径。分钟线支持日内回放。两者存在差异时记录核对结果，禁止用分钟汇总覆盖权威日线。

长期保留指在数据许可和保留期内保存可追溯版本。按需落盘的结果是加速副本，可在验证恢复路径后回收。临时缓存允许过期，不能作为回测输入或实盘恢复的唯一来源。

| 行情数据 | 默认存储与保留范围 | 生成与查询 |
| --- | --- | --- |
| 原始交付物、修订与撤回 | 原件按许可保留在对象存储，标准化修订链写入 Parquet。主库登记摘要、可见时间、质量结论和版本清单 | 只使用已发布版本。实时增量在归档核对前保留可重放记录 |
| 最新价、未收盘 K 线 | 默认仅保存在 Worker 内存及 Redis，按时效过期 | 只作预览。若策略以盘中报价决策，另存实际输入和可用时间。需要完整报价回放时纳入下项 |
| 逐笔、盘口、报价 | 按授权、策略需求和保留成本单独采购与归档 | 保留源时间精度、序号和盘口快照。以分钟线为起点时，无法还原分钟内的成交顺序 |
| 已确认 1 分钟线 | 全历史 Parquet，ClickHouse 首轮验证最近 12 个月 | 股票保存未复权 OHLC、成交量额及来源提供的成交笔数。虚拟币按场所、交易对、产品区分，分别记录基础资产数量和计价资产金额 |
| 5 分钟线 | 只有供应商原生 5 分钟历史的区间按授权归档。已覆盖同口径 1 分钟的区间优先增量聚合，按需缓存热门结果 | 原生与派生序列区分来源，避免重复统计。不得由 5 分钟线反推 1 分钟线，见第 3.1.5 节 |
| 15、30、60 分钟及自定义周期 | 默认按查询计算，反复扫描且超过延迟预算时物化 | 从 1 分钟合成。使用 5 分钟输入时校验边界完全对齐、基础窗口齐全、口径与修订一致 |
| 日线 | 全历史 Parquet，ClickHouse 保存全量在线副本 | 优先使用权威日线。缺少时以完整分钟线按固定日切合成，独立标记来源。美股区分核心与扩展时段，BTC 分开登记平台日线与 UTC 日线，期货结算价单列 |
| 周、月、季、年 | 由同口径日线生成，活跃图表缓存最近结果 | 按市场业务日、周起点及日历月、季、年划分。周起点和时区进入查询键。当前未完成周期只返回预览状态 |
| 虚拟币衍生品数据 | 启用相应产品时按用途单独保存资金费率、标记价、指数价与持仓量等源序列 | 不从现货 K 线推算。预测费率与实际结算费率分开保存，记录发布时间与适用区间 |
| 股票复权与期货换月 | 长期保留原价、公司行动、复权因子及规则版本。连续合约保留换月前后合约、生效时间和调整依据 | 不默认保存全量前复权、后复权或连续合约 K 线。股票按指定时点和基准日换算，实盘下单使用真实标的的未复权价格 |

**存储取舍。** 原始未复权价格、事件和修订链是复算依据。可重建的 K 线和指标可按第 7.3 节回收。已经参与决策的输入即使来自缓存，也须保留可重建引用和关键数值。若源文件到期后必须删除，提前列出受影响的回测、模型和部署，按许可保留可留存的证据。无法再取数时标记不可完整复现，阻止依赖缺失历史的重跑和新部署。

分钟周期以交易时段起点对齐。每个连续时段独立切窗，尾部不足一整周期时先按模板选择保留短线或丢弃。建议展示端保留并标记实际分钟数，策略显式选择是否使用。例如 NYSE 常规日 390 分钟可形成六根完整 60 分钟线与一根 30 分钟尾线，东京市场午休前最后 30 分钟单独处理。跨自然日的夜盘按时段连续性和所属交易日判断。缺失数据不能伪装成计划内短线。

**哪些派生数据必须保存**

| 数据 | 保存策略 | 最少要能还原的内容 |
| --- | --- | --- |
| MA、BOLL、ATR、RSI、EMA、MACD 等指标 | 默认不存所有参数的历史结果。活跃状态放内存，热点查询可缓存 | 算法、参数、初值、预热长度、缺口处理、舍入及输入版本。保留必要检查点或可验证的重建引用 |
| 估值、动量、波动率、行业排名等研究因子 | 高频复用的截面可写 ClickHouse。用于已发布研究的因子快照或等价复现包写入版本化对象存储 | 成分股集合、行业分类、财务数据可见时间、因子定义及截面处理规则 |
| AI 特征与预测 | 冻结训练集可按版本保存 Parquet。能无损重建时复用输入清单与特征流水线，避免每次实验复制全量数据 | 模型、预处理、特征顺序、训练及评分时点。无法复算的外部特征须在许可范围内保存当时输入 |
| 实盘信号与研究发布结果 | 决策、实际使用的关键指标值与信号、输入版本和原因必须持久化。大文件保存受控引用和摘要 | 从成交追溯到决策、指标、行情窗口与当时有效的修订。若授权不允许留存所需证据，不放行依赖该数据的策略 |

#### 从归档到删除

1. 按数据集登记冷热层、许可截止、保留期限、业务引用、备份范围和删除责任人。记录源文件至标准化批次、派生版本、模型和决策的依赖。研究中间文件随任务租约清理，正式报告与凭证单独管理。
2. 按市场、基础周期、年月和序列分组合并小文件。若每标的每日一份，15,000 × 250 × 10 会产生 3,750 万份文件。用单证券曲线、全市场截面与回测实测文件及行组大小。合并前后核对行数、业务键、修订链和数值，再切换清单。
3. 定期抽样读回并校验摘要。发现损坏先隔离对应分区，从独立备份或授权源恢复，验证后重发清单。迁冷前确认无未完成任务依赖旧位置，统计各层实际字节、请求及恢复成本。
4. 授权到期时先停止相关读取与分发，按合同处理原件、派生副本、缓存、导出与备份，记录执行证据。业务引用不能延长数据许可。备份恢复先应用到期和删除清单，防止已撤回数据再次发布。

<a id="indicators"></a>

### 3.10 多策略共享指标计算

`Market` 在现有行情 Worker 内管理仅依赖获准行情的通用指标，沿用第 3.4 至 3.7 节的订阅、分发和恢复机制。`Research` 负责研究因子和训练数据集。`Trading` 独立保存账户状态、决策输入和处理进度。涉及持仓、资金、租户私有特征的计算留在各自授权范围内。

1. **解析计算需求。** 共享键包含环境、租户或获准共享域、输入序列及周期、价格口径、复权方式与基准、指标名称、库及算法版本、参数、初值与预热规则。固定快照计算另含快照和截止时刻。在线流按输入代次隔离，每次输出记录截至该窗口的依赖修订摘要。
2. **增量更新。** 相同条件的 100 个策略订阅同一只股票的 1 分钟 MA20，在同一计算分片只维护一份最近 20 根有效收盘价和滚动和。窗口满后减去移出的价格、加入新价格，再除以 20。预热不足时标记未就绪。相同窗口的重复回报不能再次推进状态。
3. **分发与退订。** 每个策略独立确认处理进度，慢消费者从持久数据追赶。新增订阅先校验权限与预热区间。最后一个订阅退出后，确认无归档、其他指标或重算任务依赖，才释放共享状态。撤权立即停止对应投递。
4. **故障恢复。** 检查点记录算法版本、参数摘要、最后连续窗口、输入版本和必要状态。MA20 需保留滚动窗口或可重取的输入，EMA 等递推算法需保留初始化规则与递推值。版本不匹配时退回有效检查点或从可信起点重放。追平前禁止依赖该指标发单。

### 3.11 行情修订与派生结果重算

更正按实际依赖传播。分钟线更正触发相关分钟聚合及其因子重算。权威日线独立发布时，分钟修订只触发日线核对。日线本身发生修订或由分钟合成时，再沿依赖更新周、月、季、年线。跨拆股或换月边界的复权图先按当时可见因子调整各基础线，再聚合。

| 更正影响 | 重算边界与发布条件 |
| --- | --- |
| 单根收盘价修订 | 对按连续有效观测计算的 MA20，若只有第 t 根数值变化，重算 t 至 t+19 内已形成的输出。插入、删除或有效性变化时重新确定窗口成员，不能套用固定边界 |
| 递推指标、复权因子或换月规则变化 | 从最早受影响输入之前的有效检查点重放至当前。复权基准变化可能影响早期整段历史，先确定实际受影响区间 |
| 横截面因子 | 单只股票的更正可能改变整个股票池排名。按当时可见的成员、行业和权重重算受影响截面，并追踪下游评分与报告 |
| 撤回或无法补齐 | 将受影响结果标为不可用，暂停相应决策。保留旧结果供有权用户复核原决策，不得将旧结果冒充当前值 |

按输入版本和目标区间合并重算任务。先标记失效并通知 `Trading` 按第 5.8 节核查待发意图，再按依赖顺序生成新结果。发布前比较源版本，重算期间若收到更新修订，旧任务不得覆盖新结果。核对通过后原子切换清单，失效相关缓存。已冻结的历史任务继续绑定原清单，重算不得补发历史订单。

<a id="calendar-bars"></a>

### 3.12 周、月、季、年 K 线的实时预览与收盘

**每个周期只合并两份互不重叠的数据。** 一份是该周期内截至上一个已确认交易日的聚合结果，另一份是今天开盘至当前时点的完整日内快照。盘中只替换今天的快照。周期首个交易日没有历史部分时，直接使用当天快照。

| 输出周期 | 周期键与数据来源 | 正式确认条件 |
| --- | --- | --- |
| 5、15、30、60 分钟 | 按第 3.9 节从时段起点切窗，合并窗口内的已确认分钟与当前分钟预览 | 到达计划窗口末端，需用的分钟线全部确认，尾段按已登记规则处理 |
| 日 K | 场所业务日、时段模板及来源。盘中使用同口径分钟累计或日内快照 | 权威日线须由来源确认。合成日线须等到基础窗口全部确认。两种序列分开发布 |
| 周 K | 按业务日找到配置的周起始日期，用该日期作为键，允许跨公历年 | 本周最后一个有效交易时段已结束，所需日线齐全。周五休市时按日历确定最后交易日 |
| 月 K | 业务日所属自然年、月 | 当月最后交易日的日线确认，覆盖检查通过 |
| 季 K | 业务日所属自然年、自然季度 | 季度最后交易日的日线确认，覆盖检查通过 |
| 年 K | 业务日所属自然年 | 当年最后交易日的日线确认，覆盖检查通过 |

周、月、季、年分别从同口径日线累积，跨月周线不能整根并入任一月份。BTC 的 UTC 日线和平台日线分别计算，按各自日切边界确认。交易所临时休市、提前收市、无成交和缺数按第 3.8 节分类。日历定时检查与数据到达共同触发收盘，不依赖下一周期首笔行情。时间已到但必需日线未到时保持待确认，缺口超时转补数。

**合并公式。** 开盘取首个有效开盘价，最高和最低分别取极值，收盘取最后一个有效收盘价。成交量与成交额只对不重叠区间求和。未知量额保留缺失状态，不能用零补齐。源端返回累计快照时按版本替换，返回增量时先按来源身份去重再累计。

| 周内输入 | 开盘 | 最高 | 最低 | 收盘或最新价 | 累计成交量 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 周一、周二已确认合计 | 10.00 | 10.80 | 9.80 | 10.60 | 220 万股 |
| 周三快照 A | 10.60 | 11.00 | 10.50 | 10.90 | 80 万股 |
| 周三快照 B，替换 A | 10.60 | 11.10 | 10.50 | 11.10 | 81 万股 |
| 周 K 预览，采用 B | 10.00 | 11.10 | 9.80 | 11.10 | 301 万股 |

周三正式日线到达后，先移除周三预览，再将确认日线合入各周期一次。按输出序列、周期起点和修订号防重。正式值若与预览不同，以正式值为准。已确认日线被更正时按第 3.11 节重建，特别核对原最高价或最低价被撤回的情况。

<a id="incremental-calculation"></a>

### 3.13 实时复权和指标增量算法

**复权。** 将供应商因子方向归一后，对乘法型因子采用 `调整价 = 原价 × F(价格所属时点) / F(基准时点)`。两个因子均须在决策时已可见且符合生效规则。缺失、为零或口径无法确认时停止输出。含现金项等其他算法按供应商定义单独实现。原始行情和交易价格保持不变，成交量是否调整另设规则。跨拆股周期先统一各日价格基准再合并。若基准变化，原有聚合值和递推状态需重建。

| 计算对象 | 维护状态和更新方法 | 正常单次更新成本 |
| --- | --- | --- |
| 分钟及日历 K 线、单价复权 | 维护已确认部分和当前快照，预取有效因子 | 每个已订阅周期或价格 O(1) |
| MA、BOLL | 环形缓冲区维护移入和移出值，滚动更新和与方差。明确方差分母，定期从窗口重算校准 | 常规 O(1)，完整校准 O(N) |
| EMA、MACD、Wilder 平滑的 RSI 与 ATR | 固定初始化、平滑系数和前收盘价，保存必要的均值及递推状态 | O(1) |
| HHV、LLV、KDJ | 单调队列维护窗口极值，KDJ 另存平滑状态和零振幅规则 | 已确认输入均摊 O(1) |
| OBV、VWAP | 分别维护方向累计量、合计成交额和成交量。记录日切重置规则，分母为零时标记不可用 | O(1) |
| 全市场截面排名 | 在相同可见截止点对齐标的后排序，固定并列值处理 | 完整排序 O(M log M) |

N 为滚动窗口长度，M 为截面标的数。以上估算适用于指定算法的正常有序更新，不含预热、历史更正、跨序列等待、持久化和消息分发。第三方库的具体开销按第 9.2 节实测。

**实时周线 MA20 算例。** 展示值取最近 19 根已确认周收盘价与本周最新预览收盘价之和除以 20。周 EMA 每次预览均从上周已确认的 EMA 出发。盘中刷新任意次都不增加已确认周数。月、季、年指标遵守相同规则。若年线 MA5 所需的完整历史不足，明确返回未就绪，禁止拿日线或零值填补。

以官方 TA-Lib 的 SMA 为例，下列调用分属初始化、盘中展示与确认收盘三个事件。适配器在初始化前核对所需历史长度，提交前校验输入代次和窗口身份。

```csharp
// 初始化只传入已经确认的周收盘价
var weeklyMa = TALib.Core.Default.SmaOpen(confirmedWeeklyCloses, 20);

// 同一周可多次预览，不改变已确认状态
double preview = weeklyMa.Peek(formingWeekClose);

// 本周确认收盘且已去重后只执行一次
double confirmed = weeklyMa.Update(finalWeekClose);
```

### 3.14 计算分片与恢复

1. **按依赖组织计算。** 订阅激活时解析“基础行情 → 复权或周期聚合 → 指标 → 策略”的依赖顺序，拒绝循环。跨复权边界时先换算基础线。相同计算键复用一个节点，账户私有输入保持隔离。多标的截面在各序列计算完成后按窗口对齐。
2. **同一状态只有一个写入者。** 按授权域与基础序列分配固定逻辑分片，以有界 `Channel<T>` 串行处理同一分片，不同分片受控并行。预览和提交由同一执行循环调用，页面只读发布的快照。队列满时合并可替代的展示快照，已确认事件按第 3.6 节追赶。停机时记录未完成进度，恢复后再开放决策。
3. **区分数值与执行路径。** 价格、数量按最小单位使用经溢出验证的缩放整数或定点数。金额及账务使用 `decimal`。指标可用 `double`，固定精度、舍入和阈值比较规则。历史批量优先采用连续数组、`ReadOnlySpan<T>`、`Span<T>` 和可复用缓冲区，只对可并行的数据评估 SIMD。单一递推序列保持时间顺序。
4. **按可恢复性选择适配器。** 检查点保存周期起点、已确认区间、输入修订、算法及依赖版本。盘中快照可由持久化输入重建。库没有稳定状态导出能力时，从固定初始化点与完整后续输入重放，不能假设只取最近 N 根即可还原递推值。接管后先隔离旧代次，核对输出并追平后再发布。

<a id="research"></a>

## 4. 因子研究、公式选股、组合构建与回测

### 4.1 研究员的操作流程

1. 选定数据快照、交易日历、历史股票池、基准及区间。页面先显示缺口、退市覆盖率、有效起点和数据授权期限。
2. 定义因子输入、回看窗口、可见时点、缺失值处理、极值处理、标准化和行业中性化选项。每个因子版本保存代码摘要、依赖和单位，按依赖顺序计算，拒绝循环引用。
3. 配置调仓时刻、目标权重、现金缓冲、单证券与行业上限、换手约束和成交模型。约束不可同时满足时给出原因，保留未分配现金。
4. 运行基准、候选策略和成本敏感性实验。按时间顺序划分训练、验证和最终留出区间。跨期标签的训练样本须在验证起点前完成观察，滚动拟合只使用当时已有数据。
5. 对比风险、交易成本、不可成交比例、参数稳定性和样本外表现。选择一个版本发起模拟部署，保存选择理由和所有实验记录，避免只报告最优结果。

首期提供用户可编辑的条件公式和经审查的内置 C# 策略模板。模板接收冻结公式生成的候选池，负责排序、权重和调仓。策略只接收截至当前时点的只读数据、组合状态和模拟时钟，输出目标权重与原因。Python + Polars 研究环境可离线读取获准的快照并交回带摘要的因子文件。若未来支持上传任意程序代码，需单独设计隔离执行环境、资源限额、网络策略和依赖审查。

### 4.2 一条可验收的示例策略

采用合成数据验证选股和撮合逻辑。示例参数用于复算，不代表收益预期。

| 步骤 | 可重复执行的规则 |
| --- | --- |
| 计算时点 | 每周最后一个交易日的日线发布且校验完成后触发。记录实际决策时刻，错过下一执行窗口则过期 |
| 选股 | 使用决策时点有效的历史股票池。要求最近 21 个交易日都有有效收盘观测，计算 `P(t) / P(t-20) - 1`，价格仅使用截至 t 已生效且可见的公司行动调整 |
| 排序 | 按得分降序，分数相同按稳定证券 ID 升序。取前 10 名，每只目标权重 9%，名额不足保留现金 |
| 数量转换 | 用决策参考价将目标市值折成股数，按当日证券规则取整。净需求为目标股数减当前持股、减未成买入量、加未成卖出量。差额用于规划。先按第 5.7 节处理反向或超额在途单，执行日前发生公司行动时按第 5.9 节换算 |
| 执行 | 下一交易日进入指定连续交易窗口后重新检查报价、可卖量和可用现金。先处理减仓，按已确认可用资金分配买单，记录取整余量和跳过原因 |
| 验证 | 打乱输入顺序应得到相同排序。改写截止时刻之后才可见的行情与财报，截止时刻前的决策和成交保持一致 |

### 4.3 撮合时钟与会计口径

事件按可处理时间、源序列和稳定次序推进。每个时点先应用已知的日历变化、交收、公司行动和已到达的回报，再传入可见行情，计算信号并提交模拟委托。订单生效后才能消费后续成交证据。相同时间戳无法确定先后时，采用保守的下一可用事件。

- **日线研究**用收盘信号生成下一可交易时段的计划。只有日线时采用下一交易日开盘基准加假设成本，报告标记为粗粒度估算。涉及盘中先后次序、排队或触价的策略要求更细数据。
- **分钟撮合**只用委托生效后开始的完整分钟。示例买单要求该分钟开盘价加滑点仍不高于限价，卖单反向。可成交量受该分钟成交量、参与率和剩余委托量约束，分钟结束才回报。共享同一证券的订单按到达顺序扣减同一份容量。无法验证对手流动性时保留未成交。 简易与规则模拟的价格、延迟数据和最早成交时点统一按[第 11.2 节](#paper-price)判断。
- **交易规则**按市场、板块、证券类别和生效日期解析。时段、最小单位、价格档位、价格限制、可卖日期、停复牌和撤单限制分别建模。用历史规则回放，缺规则时中止对应模拟并列出缺项。
- **价格与权益**用未复权价格成交和估值，分红、送股、拆分及税费按权益事件入账。研究用复权序列计算信号。停牌持仓保留并标记估值来源与陈旧时长，退市处理记录退出依据。
- **费用**按生效日期、方向、账户和市场配置佣金、最低收费、税费、过户及其他费用。分别指定逐笔或整单计费和舍入规则。滑点计入成交价，单独输出归因，避免重复扣除。
- **成交校准**在模拟阶段按流动性和时段比较估计成交率、价格偏差、拒单率和等待时间。回测报告并列展示基础、保守与极端情景，公开缺失盘口、队列位置和延迟的影响。

### 4.4 复现包与报告

**LEAN 回测对照。** 在 B1 阶段用第 4.2 节的固定策略和同一份授权或合成样本，分别生成独立手算结果与候选引擎结果。按交易日逐项比对入选标的、目标数量、最早可成交时间、价格、费用、余额和持仓。记录首个分歧及对应输入，区分数据转换、成交模型和舍入差异。无法解释时保留自主回测路径，暂缓复用该引擎。

**Qlib 研究任务。** 需要机器学习选股时，由 `Research` 冻结训练、验证和测试区间，按标签实际可见时间切分样本。记录特征定义、模型摘要、依赖版本、随机种子和输入清单。结果包含标的、评分、决策时点和可用时间，经研究评审后随策略包发布。研究进程没有实盘凭据，不得直接写入委托或账本。

每次运行固定数据清单摘要、标的池、行情序列与生效规则版本、策略构建摘要、参数、日历、基准、复权方法、撮合与费用模型、初始余额、随机种子、引擎版本和数值舍入规则。运行标识与重试标识分开。Worker 通过租约与执行代次认领任务，只有当前代次可以提交结果清单。取消操作在事件批次间生效，部分输出单独标记。

| 报告页 | 计算口径与下钻 |
| --- | --- |
| 净值与风险 | 无出入金时净值为权益除以初始权益。最大回撤取 `max(1 - NAV(t) / 历史最高NAV(t))`，显示峰值、谷底和恢复日期。有外部资金流时按现金流切段链接收益 |
| 基准与超额 | 使用同一币种、估值时点、分红口径和日历。列出逐日组合、基准及差值。年化因子和无风险利率来源随报告固定，波动率为零时夏普比率标记为不可计算 |
| 成本与执行 | 分列佣金、税费、滑点、未成交金额和现金拖累。单边换手示例取买卖成交额之和除以两倍期间平均权益，并在表头标明定义 |
| 因子表现 | 按截面计算因子排名与未来收益排名的相关性、分组收益和覆盖率。未来收益只作为评估标签。样本不足或截面常数时显示缺值 |
| 逐笔解释 | 从净值日下钻到持仓、成交、委托、风控判定、信号、因子和输入文件。显示原因码、实际可见时间及版本差异 |

复算时逐项比较目标组合、订单、成交、费用和日终权益。仅对任务创建时刻、运行 ID 等技术字段规范化。事件时间、行情可见时间、决策和成交时刻必须逐项比较。金额和数量按约定精度精确比较，统计浮点指标允许事先声明的误差。差异报告定位到首个不同事件。

<a id="research-validity"></a>

#### 4.4.1 回测可信度与策略容量

**每份报告先声明可以回答的问题。** 撮合精度分为日线、分钟、秒、逐笔成交和带盘口的订单簿回放五档。数据更细仍需核实委托时钟、排队依据和真实可成交量。报告列出行情到达、计算、报单及回报延迟假设，分别校准集合竞价、连续交易、跳空、涨跌停、流动性和大单冲击。

- 同一根 K 线同时触及止盈和止损时，若无法证明先后则报告不确定，或并列展示预先声明的保守情景与敏感性区间。跳空越过止损价时不按触发价保证成交。没有可验证对手量的封板行情不自动成交。
- 采用滚动样本外验证。登记全部参数搜索、失败运行、实际试验次数、相邻参数表现及上涨、下跌、震荡分段。留出集一旦参与调参即失去独立验收资格，重新冻结未使用的区间。普通单次回测也展示样本量、缺口、基准和费用口径。
- 数据量足够时采用保留时间依赖的分块 Bootstrap 和蒙特卡洛情景评估不确定性，固定随机种子、块长、次数和抽样方法。多轮选优可增加修正夏普比率（DSR）和回测过拟合概率（PBO），披露试验相关性、分割方法与适用限制。缺少必要的候选收益序列时标记无法评估。
- 对同一策略逐档放大资金、收紧成交参与率并提高滑点和延迟，比较成交率、未完成目标、成本后表现、回撤与换手。按预先约定的执行约束记录可行资金区间和首次失效场景。未校准的容量估算不能直接用作实盘额度。

### 4.5 跨币种组合与收益归因

组合固定报告币种和统一的 UTC 估值时刻。现金、交易费用、持仓成本和应收应付保留原币，折算时取当时已经可见的汇率，记录货币对方向、来源、时刻和转换路径。美元、日元、人民币及 USDT 分别核算，USDT 折算为美元时需要独立汇率。缺汇率或超过容忍窗口时标记估值不完整，暂停依赖该估值的新增风险。

以美元为报告币种的合成样例中，日股 100 股每股 3,000 日元，若 1 美元兑换 150 日元，持仓折合 2,000 美元。另持有 0.1 BTC，估值为每 BTC 60,000 美元，则两笔现货市值共 8,000 美元。拆分本币价格变动、汇兑变动及其交互项。期货单列名义敞口、保证金和结算损益，组合权益只计一次已结算损益，避免将合约名义价值叠加到现金资产。

<a id="models"></a>

### 4.6 模型从训练到停用

首期固定策略无需启动模型服务。采用 Qlib 等训练工具时，`Research` 管理实验与模型文件，`Trading` 只接收通过复核的版本或评分快照。模型更新沿用策略审批和账户风控，每次评分可追溯到模型、特征与决策窗口。

| 阶段 | 执行规则 | 必须保存的证据 |
| --- | --- | --- |
| 训练 | 按时间滚动切分，标签观察期跨过训练截止点的样本剔除。缺失值填充、缩放、特征选择只在当期训练集拟合，验证和测试只应用已拟合参数 | 每轮输入清单、样本边界、标签可见时间、预处理参数、随机种子、代码及依赖版本。[数据泄漏防范](https://scikit-learn.org/stable/common_pitfalls.html) |
| 注册与评估 | 分别登记特征版本、输入顺序和单位、模型摘要、适用市场、训练截止和有效期。用验证集选型，最后留出集独立评估，记录相对基准的样本外表现与成本 | 不可变模型包、基准结果、失败实验与审批记录。重训产生候选新版本 |
| 试运行与放行 | 先与当前模型并行评分，候选仅记录结果。通过模拟后按获批账户和额度分批启用，在窗口边界切换，一个部署只有一个版本可生成有效目标 | 生效窗口、账户范围、输入兼容性校验、旧版引用与发布人、复核人 |
| 监测与回退 | 盘中监测特征缺失率、分布漂移、评分延迟和覆盖率。标签成熟后再评估排名相关性与扣费后表现。发布前固定基线、阈值和连续超限窗口 | 越界时暂停受影响策略新增风险，记录处置。复核旧版授权、有效期和特征兼容性后才能回退，按新部署代次重新预热。无可用版本则保持暂停 |

<a id="formula-screening"></a>

### 4.7 公式选股的用户流程与结果

**交付要求。** 用户能在投资者 Web 公式工作台输入公式，自选股票池、主周期、复权口径、参数和历史截止时点，查看选中名单与逐项计算依据。已发布版本可以重复运行、按历史区间回放、作为回测的候选池来源，或在服务端持续运行并产生预警。内置固定策略、只显示技术指标或手工导入股票池均不能替代这项验收。

以日线为主周期，筛选短均线上穿长均线且放量的股票。以下为可手算的首期验收公式。

```text
FAST:=MA(CLOSE,5);
SLOW:=MA(CLOSE,20);
UP:=CROSS(FAST,SLOW);
HEAVY:=VOL>REF(VOL,1)*1.5;
XG:UP AND HEAVY;
```

`:=` 保存中间结果，`:` 声明输出。条件公式有且仅有一个逻辑输出，`XG` 是示例名称。[通达信公式分类](https://help.tdx.com.cn/gspt/)和[公式基本概念](https://help.tdx.com.cn/gspt/docs/markdown/tdxgs-1d1k7b2r1ihug/)作为语法参考。内部按窗口计算条件序列，单次选股读取指定时点最后一个应确认窗口，区间回放返回各窗口的命中记录。

| 合成样本 | 输入 | 结果及界面解释 |
| --- | --- | --- |
| 股票 A | 前 20 根收盘价均为 10，第 21 根为 11，前一根量 100，当根量 160 | 两条均线由同为 10 变成 10.20 和 10.05，且 160 大于 150，命中 |
| 股票 B | 价格同 A，当根量为 150 | 上穿成立，成交量等于阈值，未命中 |
| 股票 C | 只有 20 根有效收盘价，成交量条件成立 | 缺少上一根的 MA20，标记未就绪，不能判定上穿 |

1. **编写与校验。** 编辑器显示参数、主周期、依赖序列、最少预热长度、预估扫描量及具体错误行列。试算可查看每个子条件的值和依据。保存草稿不替换已发布版本。
2. **冻结与运行。** 保存公式源码、参数、语义版本、函数实现版本和执行计划摘要。任务另存当时有效的股票池、行情清单、日历、复权基准、数据截止与用途。缺口不得静默回退到更早的交易日。区间回放按各决策时点重建成员，避免用今天的成分股倒推历史。
3. **解释与复用。** 显示命中、未命中、未就绪数量，逐只下钻至实际输入、阈值和失败原因。任务失败或取消时明确标记结果不完整。回测按每个调仓窗口重算候选池，沿用第 4.3 节的成交时钟。预热不足、必需数据缺失或任务不完整时，不能把未就绪误解成空仓指令。

<a id="formula-semantics"></a>

### 4.8 公式语言、兼容范围与安全边界

首期以约 50 个常用函数为覆盖目标，按对照样本分批扩充。**B1 必须支持下表核心语法、函数及第 4.7 节完整示例。** 扩展函数逐项登记参数、缺值规则、预热长度、数值精度、允许用途和对照样本。仅对通过样本的语义声明兼容。未知函数或未支持的语法直接报错，禁止按相似名称猜测实现。

| 类别 | 首期核心范围 | 规则 |
| --- | --- | --- |
| 字段与表达式 | `OPEN/HIGH/LOW/CLOSE/VOL/AMOUNT`，别名 `O/H/L/C/V`，数值、括号、四则运算、比较、`AND/OR/NOT`、`IF`、`ABS/MAX/MIN` | 字段单位取自行情序列，参数声明类型及范围。条件公式最终输出逻辑值，数值指标可作为中间节点 |
| 窗口与引用 | `REF`、`HHV`、`LLV`、`SUM`、`COUNT`、`EVERY`、`EXIST`、`BARSLAST` | 涉及窗口长度时取正整数，历史偏移量取非负整数。滚动窗口含当前根，`REF(X,1)` 取上一根。无可靠前值或未找到所需历史事件时返回未就绪 |
| 均线与交叉 | `MA`、`EMA`、`SMA`、`CROSS` | 平台约定上穿为上一根 A ≤ B 且本根 A > B。两个输入均须有相邻有效值。上例需 21 根日线，不能仅按最长均线的 20 根预热 |
| 后续扩展 | MACD、RSI、KDJ、BOLL、ATR 等按函数样本扩充。财务、行业排名和跨市场引用见第二阶段，多因子评分见第三阶段 | 先校验指标初值、复权、停牌和公告可见时间。多输出指标显式选择分量。第四、第五阶段的编辑入口复用同一函数目录 |

**同名函数按定义适配。** 平台将 `MA(X,N)` 定义为完整窗口的算术平均。`SMA(X,N,M)` 使用递推式 `Y = (M × X + (N − M) × Y前值) / N`，首期约定首个有效 X 为初值，要求 `1 ≤ M ≤ N`。不能直接绑定 TA-Lib 的简单均线函数。对照[通达信函数列表](https://help.tdx.com.cn/gspt/docs/markdown/redword/functionlist.html)逐窗验证，初值、引用越界和缺失处理的差异在编辑器明示。

**跨周期是平台扩展语法。** 以日线为主周期时，`XG:CLOSE>MA(CLOSE,20) AND WEEK.MA(CLOSE,5)>WEEK.MA(CLOSE,20);` 中两条周均线各自在周线序列上计算，再按日线决策时点对齐。支持的周期前缀按阶段覆盖 `MIN1/MIN5/MIN15/MIN30/MIN60/DAY/WEEK/MONTH/QUARTER/YEAR`。引用较小周期时只取截至决策时刻最近一根已确认且满足新鲜度要求的结果，区间内曾经命中须另行定义。

- 默认只读已结束且当时可见的窗口。周三通常使用最近已确认周线，禁止把周末结果提前填入本周各日。预期已收盘却缺数时返回未就绪。[通达信跨周期引用说明](https://help.tdx.com.cn/gspt/docs/markdown/tdxgs-1d1k7biu16p6s/tdxgs-1d1p28tpu92i8.html)
- `WEEK.PREVIEW.C` 等未收盘输入只可用于展示试算，正式选股、回测、预警及交易发布均拒绝。识别 `BACKSET`、`ZIG`、负向历史偏移及间接依赖的未来数据或历史改写能力。首期在校验阶段阻止执行，给出依赖路径和原因。
- 数据无效、除零、预热不足或必需输入缺失时保留原因。三值逻辑中 `NOT 未知` 仍为未知，`假 AND 未知` 为假，`真 OR 未知` 为真。其余无法判定的结果保持未知。权限不足直接拒绝访问，不能通过统计或解释泄露未授权标的。
- 只允许白名单表达式与静态注册函数。禁止执行任意 C#、Python、SQL、反射、网络及文件操作。限制源码长度、语法树深度、节点数、历史跨度、股票池规模、运行时长、内存和租户并发。检测循环引用，校验时拒绝超预算计划，执行时支持取消并记录原因。

<a id="formula-alerts"></a>

### 4.9 批量筛选、实时预警与策略接入

**统一执行计划。** `Research` 用 C# 词法分析器和 Pratt 解析器生成抽象语法树（AST），检查类型、历史依赖和使用权限，再合并重复表达式形成有向无环图（DAG）。用静态计算节点执行，避免动态编译用户代码。按公式版本和参数复用计划，运行状态另按第 3.10 节的权限、时点和计算口径隔离。字节码执行器仅在实测解释执行成为瓶颈时评估。

| 运行模式 | 输入与增量规则 | 输出和恢复 |
| --- | --- | --- |
| 当前与历史选股 | 固定输入清单，批量读取所需列和预热区间。按序列分片计算，多个公式复用同一口径的 MA20 等节点 | 绑定任务、窗口、标的与修订。快照锁定后可重跑，不逐股发起数据库查询 |
| 实时选股 | `Market` 分发确认窗口。单标的公式更新变化标的，跨标的依赖更新反向索引命中的集合，排名类等待所需截面对齐 | 保存各输入进度、已确认结果及检查点。中断后重放，补数不产生过期预警 |
| 条件预警 | 服务端持续运行，页面关闭后仍有效。首次有效值建立基线，默认只在已确认的未命中变为命中时提醒。持续命中不重复，恢复未命中后重新允许提醒 | 未知状态不触发且不重置。按租户、订阅版本、标的、窗口和事件类型防重，持久化状态与通知意图后投递。更正保留原记录并标注修订 |
| 策略引用 | 研究侧只输出候选池与信号。授权策略包绑定公式版本、输入规则和计算语义，经 Contract 交付 `Trading` | 由内置策略决定权重与调仓，继续执行第 5、6 节的审批、账户风控及订单防重。编辑公式不能改变运行中的部署 |

**位图优化。** 全市场筛选可按固定股票池版本分配稠密序号，分别用 `ulong[]` 表示有效位和命中位。命中位必须是有效位的子集。取反时只在有效范围内翻转，屏蔽末尾填充位。组合条件遵循第 4.8 节的三值逻辑。15,000 个标的需要 235 个 64 位字，双位图每个条件约 3,760 字节，不含索引与元数据。用逐标的实现校对后再评估 SIMD，不能跨股票池版本或授权范围直接组合。

<a id="formula-platform"></a>

### 4.10 公式平台定位与两类用户路径

公式平台把“我想找什么样的股票”变成可以解释、复查、回放和订阅的条件。用户在同一个工作台完成从想法到验证的过程。普通模式突出条件与结果，专业模式展开源码、数据依赖和实验记录。**切换模式只改变操作方式，不能扩大数据范围或交易权限。**

| 使用环节 | 普通用户 | 专业研究人员 | 共同产物 |
| --- | --- | --- | --- |
| 表达想法 | 选择示例模板、调整参数，后续可拖放条件或用自然语言起草 | 编写脚本，指定序列、周期、因子和参数范围 | 一份可编辑草稿、输入依赖及适用市场 |
| 验证条件 | 查看入选、未入选、数据不足的原因，点开股票查看数值和阈值 | 逐节点检查预热、修订、复权、时点与跨市场对齐 | 同一份逐条件解释和来源快照 |
| 比较方案 | 选择历史日期，比较修改前后多选或少选了哪些股票 | 做区间回放、基准对比、参数敏感性分析和样本外验证 | 可复算的筛选任务、候选池版本及回测报告 |
| 持续使用 | 保存常用公式、订阅首次命中提醒、暂停或恢复 | 发布版本、监测覆盖率及漂移，将冻结版本交给获批的策略模板 | 版本引用、订阅进度、变更记录和审计证据 |

**统一计算与发布。** 模板、文本、图形和 AI 生成的内容均进入同一受限公式语言。服务端解析、校验并生成第 4.9 节的执行计划。相同语义、参数、授权数据、股票池、截止时点和算法版本必须产生相同结果。结果页展示选股依据与评分贡献，模型生成的解释不能替代实际计算值。

- **指标、条件与评分分工。** 指标公式输出数值序列，条件选股公式保持一个逻辑输出。评分方案在条件过滤后计算分数和名次，输出有序候选池。仓位权重、资金分配、报单与撤单由第 5 节的交易流程处理。
- **复用与版本。** 用户从模板创建个人副本，可在获授权的团队范围共享。编辑已发布内容会派生草稿。版本比较列出条件、参数、数据口径和样本命中差异。升级模板、修订公式或回退版本均不能静默改变已有预警、回测和部署。
- **职责归属。** `Market` 提供获权数据、实际可见时间及共享指标。`Research` 管理公式、模板、实验、任务、解释、预警及后续编辑工具。`Trading` 只接收经复核的版本和授权范围。沿用现有三个模块与 Worker，不因增加编辑入口单独拆分服务。

<a id="formula-roadmap"></a>

### 4.11 公式平台五阶段功能路线

这里的阶段描述用户能力的演进。第 10.1 节的 A 至 F 描述整个平台交付顺序。第一阶段随 B1、B2、C 分批验收。后续阶段按下表逐项开放，不依赖高级功能的公式在这些功能关闭时仍可运行。

| 阶段 | 用户可以完成的任务 | 启动依赖 | 验收场景 |
| --- | --- | --- | --- |
| [一 · 基础选股](#formula-stage-1) | 从模板或脚本选股，解释结果，回测并订阅预警 | A 阶段行情样本、日历与授权 | Q77–Q91、Q110–Q111、Q113–Q115、Q120 |
| [二 · 扩展条件](#formula-stage-2) | 按财务指标、行业名次和外部市场状态联合筛选 | 第一阶段执行计划及相应数据的历史版本、授权 | Q92–Q95 |
| [三 · 评分与实验](#formula-stage-3) | 组合条件，计算多因子分数，比较参数并选择候选池 | 可复现的截面、分组与回测基准 | Q96–Q99 |
| [四 · 可视化编辑](#formula-stage-4) | 无代码搭建条件，检查结果，转入脚本继续编辑 | 稳定的函数元数据、类型系统与语法树 | Q100–Q102 |
| [五 · AI 公式助手](#formula-stage-5) | 用自然语言生成草稿、解释、纠错并辅助回测 | 已发布函数目录、确定性校验器、获批的模型调用边界 | Q103–Q106 |

<a id="formula-stage-1"></a>

#### 第一阶段　基础公式、选股、回测与实时预警

**目标是让用户独立完成一次从条件到提醒的操作。** 以第 4.7 节“均线上穿并放量”为内置示例，提供快线、慢线和量比阈值参数。普通用户直接修改参数，专业用户可复制为自定义脚本，二者都能看到计算过程。

| 批次 | 必交操作 | 用户可核对的结果 |
| --- | --- | --- |
| B1 | 新建、校验、试算、保存版本，按股票池和历史时点选股，将候选池用于回测 | 逐股解释、未就绪原因、命中与未命中数量、逐窗回放和回测报告。模板与等价脚本结果一致 |
| B2 | 切换市场及分钟、日、周、月、季、年周期，组合不同周期条件 | 能查到各输入的实际收盘时点。分别筛选不同市场时遵守各自日历与复权口径 |
| C | 订阅确认窗口，查看新增命中、持续命中和退出，暂停、恢复及终止预警 | 关闭浏览器仍可运行。更正及重启可追踪，未完成窗口不能触发正式预警 |

第一阶段只需支持已登记的常用语法。函数支持范围、通达信差异和样本验证状态随版本发布。用户在不同市场分别运行同一公式属于 B2，在一条公式内联合引用多个市场属于第二阶段。

<a id="formula-stage-2"></a>

#### 第二阶段　财务函数、行业排名与跨市场条件

**目标是让单只股票的条件结合公司财务、同业比较和外部市场信息。** 以下为拟支持能力，具体函数名与参数在兼容清单中确认。

| 功能 | 用户配置 | 计算和结果要求 |
| --- | --- | --- |
| 财务函数 | 选择 ROE、EPS、营收增长率、PE、PB 等字段，指定单季、年度或滚动十二个月等适用口径 | 区分报告期、首次公告和更正可见时间，显示财务版本、单位、币种及估值价格时点。缺失数据或分母无效时说明原因 |
| 行业排名 | 选择行业分类版本、同业范围、排序方向、名次或百分位、最低有效样本数 | 按当时成分计算。公开有效数、剔除数、并列规则和排名基数。默认同值同名次，下一名按占用名次数顺延。样本不足时未就绪 |
| 跨市场条件 | 在主股票池外引用指数、其他证券、汇率、黄金或虚拟币序列，选择周期和最大陈旧时长 | 以主市场决策时刻为准，逐条选择已结束且可见的输入。明确休市能否沿用旧值、超时如何处理。需要跨币种比较金额时绑定可见汇率和方向 |

**联合筛选示例。** 在沪深股票池中，先选最近已披露年度 ROE 位于同行业前 10% 的股票，再要求指定美股指数最近已确认日线收盘价高于其 20 日均线。若行业有 40 个有效样本，按名次不超过 4 筛选，边界并列者全部保留。结果同时展示 ROE 报告期、公告时刻、名次与分母、美股指数实际交易日和数据年龄。

行业范围与股票池在运行前固定，不能先筛选高 ROE 股票再计算同业排名。无权访问必需数据时拒绝该范围的任务，不能悄悄缩小同行样本。财报更正、行业调整或外部行情补发时，根据依赖重算受影响截面，保留原任务依据。

<a id="formula-stage-3"></a>

#### 第三阶段　多因子评分、组合选股与参数优化

**目标是从“哪些股票符合条件”扩展到“这些股票如何排序，排序是否稳定”。** 条件过滤、评分和入选数量分别配置，评分权重与账户仓位权重分开管理。

1. **定义候选范围。** 多条已发布条件按全部满足、任一满足或排除组合，可对候选池求交集、并集和差集。冻结共同的市场、截止时点和成员版本，使用第 4.8 节三值逻辑，未知值不能因取反而入选。
2. **配置因子。** 每项选择来源、方向、回看期、异常值处理、标准化方式、行业或市场分组、权重和缺失处理。默认缺任一必需因子时不参与排名，显示覆盖率。可选规则须版本化，不能对个别股票静默重分配权重。
3. **评分和归因。** 将同一比较范围内的因子转为方向一致的 0 至 100 分。示例采用质量 40%、动量 35%、低波动 25%。某股三项得分为 80、60、90，贡献分别为 32、21、22.5，总分 75.5。按总分取前 N 名，分数相同按稳定标的 ID 排序。若设置行业数量上限，按顺序跳过超额标的并记录原因。
4. **参数实验。** 预先固定参数区间、步长、试验次数、算力预算、基准、交易成本和评价指标。按时间切分训练、验证与最终留出区间，支持网格搜索和滚动验证。保留全部试验及失败原因，比较扣费后表现、回撤、换手、覆盖率与邻近参数稳定性。最终留出集只用于独立评估。
5. **冻结成果。** 研究员对照基准选择版本，保存选用理由、因子贡献和样本外报告。输出有序候选池供回测或模拟审批。参数搜索不能自动替换在线版本。

<a id="formula-stage-4"></a>

#### 第四阶段　可视化公式编辑与无代码选股

**目标是让用户不写脚本也能构建、检查和复用公式。** 同一编辑器提供“条件搭建”和“脚本”两种视图，图形操作只使用当前版本已支持且用户有权访问的函数与数据。

| 操作 | 用户体验 | 正确性要求 |
| --- | --- | --- |
| 选择起点 | 从空白、内置模板、个人或团队公式创建草稿，按市场与用途筛选 | 显示模板版本、依赖、适用周期和最低预热要求。复制后独立修改 |
| 搭建条件 | 拖放字段、比较符、函数和条件组，选择全部、任一或取反。可配置主周期、参照周期、阈值及排名规则 | 属性面板显示类型、单位、取值范围和默认值。无效连接、循环依赖或预览数据进入正式条件时标出具体节点 |
| 配置评分 | 选择因子方向、调整权重、设置入选数量和行业上限 | 实时检查权重合计和参数冲突，展示每项分数贡献，复用第三阶段评分规则 |
| 试算与调试 | 选择样本股票和日期，查看每个节点的输入、输出与未就绪原因，比较修改前后的名单 | 浏览器只负责编辑和展示，试算结果由服务端统一计算。过期请求不能覆盖新草稿结果 |
| 双向编辑 | 图形生成可读脚本，支持的脚本可还原为条件树。支持撤销、重做、版本比较和另存 | 以规范化语法树检验语义等价。无法无损转换时保留原脚本并提示只读节点或切回脚本，禁止静默删除条件 |

**示例。** 用户选择“全部满足”，添加“5 日均线上穿 20 日均线”和“当日成交量大于上一交易日的 1.5 倍”。切到脚本后应与第 4.7 节公式语义一致，回到图形后仍保留比较符、倍率和周期。同一快照下三只样本的命中、未命中与未就绪结论完全一致。

<a id="formula-stage-5"></a>

#### 第五阶段　AI 生成公式、解释、纠错与辅助回测

**目标是把自然语言需求转成用户可以检查和修改的草稿。** AI 助手负责整理意图和提出建议。公式校验、数据读取、回测执行和权限判定由平台完成。第 4.6 节负责训练和评估预测模型，本阶段只辅助用户编写与验证公式。

1. **理解需求。** 用户输入“找出放量突破前 20 日高点、且盈利能力排在行业前列的股票”。助手列出待确认项，包括股票池、突破依据、量比基准、财务口径、排名阈值和复权方式。对会改变入选名单的歧义先请用户选择，不自行补成隐藏条件。
2. **生成草稿。** 只使用当前函数目录、类型约束和获准模板。返回条件树、可读脚本、参数表、输入依赖、主周期与假设。每项自然语言要求映射到相应表达式。未支持的函数显式列为阻塞项，禁止捏造结果或忽略条件。
3. **解释与纠错。** 服务端执行语法、单位、依赖、未来数据和资源预算检查。按行列与节点给出修订前后差异及影响范围。用户确认后才合并修订。解释个股命中时引用真实试算值、有效时点和数据来源，无结果时明确说明。
4. **辅助回测。** 助手拟定样本范围、基准、成本、对照组和样本外区间，展示资源估算。用户确认后由获权的回测入口提交任务。报告只引用对应任务与已完成的指标，区分实测、假设和缺失数据。任务失败或取消时不生成收益结论。
5. **审阅与发布。** 生成内容默认存为私人草稿。用户可修改、拒绝或另存，经校验、试算和正式发布流程生成版本。助手没有直接发布、开通预警、修改部署、下单或调账权限。模型不可用时保留手工编辑、试算与既有订阅。

**纠错样例。** 用户确认按收盘价突破此前 20 个已结束交易日的最高价判断。候选条件 `CLOSE > HHV(HIGH,20)` 把当日最高价也算入了比较窗口，在有效 OHLC 下无法成立。建议改成 `CLOSE > REF(HHV(HIGH,20),1)`，并说明至少需要 21 根有效日线。若此前 20 日最高价为 10，今天最高价为 11、收盘价为 10.8，则修订后该子条件成立。放量与行业条件仍须各自通过。

**数据边界。** 仅向已批准的模型传递必要且获准的字段，默认使用字段说明、公式片段与合成样本。券商凭据、账户明细、其他租户公式及未经许可的行情不得发送。用户输入和导入的公式注释只作为待分析内容。记录模型版本、脱敏请求摘要、生成草稿、校验结果、用户修改和确认动作，按租户及保留策略管理。

<a id="formula-compatibility"></a>

### 4.12 通达信公式迁移、自定义指标与兼容验收

用户可以粘贴有权使用的公式文本，在发布前看到哪些表达式可执行、哪些口径有差异、哪些暂不支持。兼容结论限定到客户端版本、函数签名、数据样本和输出类型。首期接收文本，暂不承诺读取专有打包文件、执行外部插件或复现图形绘制指令。

**函数清单按签名和语义验收。** 第 4.8 节的约 50 个函数是扩充目标。下表给出 50 个候选名称便于排期。B1 的必交范围保持第 4.8 节约定，扩充项逐项验证。行情字段、别名、逻辑运算符和周期前缀不重复计数。

| 批次与类别 | 候选名称 | 重点核对 |
| --- | --- | --- |
| B1 核心 16 项 | `IF ABS MAX MIN REF HHV LLV SUM COUNT EVERY EXIST BARSLAST MA EMA SMA CROSS` | 输出类型、初值、窗口端点、相等边界与历史不足 |
| 数学与时间 10 项 | `ROUND SQRT LOG EXP POW INTPART DATE TIME YEAR MONTH` | 对数底数、舍入、非法输入、交易日与本地时间。年月函数与带点的周期前缀分别解析 |
| 序列统计 10 项 | `STD STDP VAR VARP AVEDEV HHVBARS LLVBARS BARSCOUNT UPNDAY DOWNNDAY` | 分母、并列极值位置、有效观测长度、停牌与断档 |
| 指标与平滑 14 项 | `WMA DMA MEMA EXPMA MACD RSI KDJ BOLL ATR CCI ADX OBV VWAP ROC` | 区分平台封装、原函数和指标引用，多输出显式选分量。按第 3.13 节比较预热、平滑及重置口径 |

**从导入到发布。** 保留原文和转换差异。按函数记录“已对照一致、平台语义有差异、未验证、不支持”及适用周期。仅第一类可标为已验证兼容。用同一标的、起始窗口、时区、停牌处理、成交量单位、复权基准和可见版本对照用户提供或获准导出的逐窗结果。先找出第一处差异，再核对最终名单。数值在事先约定的绝对与相对容差内仍须验证比较、上穿和命中结果完全一致。存在差异时禁止无提示替换，用户可以另存为平台语义的草稿重新试算。

**自定义指标复用。** B1 支持用中间变量组合数值表达式。后续开放独立指标版本时，数值输出可供图表和条件公式引用，引用方固定指标版本、输入字段、周期、参数和复权方式。发布时展开全部间接依赖，检查循环、未来数据、授权与累计预热窗口。更新被引用指标不会自动修改旧公式。以下是两个不同用途的文本示例，第二个示例的数值表达式可在 B1 内联。

```text
BIAS20:(CLOSE/MA(CLOSE,20)-1)*100;
```

```text
B:=(CLOSE/MA(CLOSE,20)-1)*100;
XG:B>5 AND VOL>REF(VOL,1);
```

**跨周期与事件语义。** 在 15 分钟主周期上，可组合 `CROSS(MA(C,5),MA(C,20))`、`DAY.C>DAY.MA(C,20)`、`WEEK.MA(C,5)>WEEK.MA(C,20)` 与 `MONTH.C>MONTH.O`。每个子表达式先按自身周期计算，再对齐到决策时点。15 分钟上穿需 21 根 15 分钟线，周线比较需 20 根周线，不能统一申请 21 根分钟线。若小周期反复引用同一次周线上穿，事件身份绑定原周线窗口，不能把每个小周期都当成新上穿。

**公式库与创作者管理。** 支持收藏、分类、标签、版本差异、运行成本预估和使用统计。按个人、团队、公开划分可见范围。发布前核查作者、衍生作品授权、数据许可、依赖版本和间接资源开销。后续社区评价、精选及付费订阅分别审核。撤回时冻结新增引用，列出受影响订阅、任务和部署，按授权区分停止计算、允许历史查阅及限期迁移。禁止自动替换已批准版本或以订阅权代替交易权。

<a id="signal-lifecycle"></a>

### 4.13 选股结果如何进入预警、回测和交易

**先声明信号用途。** 筛选输出只回答当前条件是否成立。策略版本另行绑定调仓日历、进入条件、退出条件、空结果处理、持仓上限和执行模型。同一份公式可以用于不同策略，不能从公式名、预警文本或一条空列表推断买卖动作。 用户可按[第 11.3 节](#portfolio-formula)将名单保存为组合草稿，确认调仓前不影响持仓。

| 使用方式 | 已确认命中 | 下一窗口未命中 | 信息不完整 |
| --- | --- | --- | --- |
| 查看名单与预警 | 更新候选名单。预警按第 4.9 节判断是否首次进入 | 移出当前命中集合，允许后续再次提醒 | 保留未就绪原因，不伪造退出或重新进入 |
| 事件型策略 | 金叉等事件产生一次进入候选，已有仓位时按策略规则处理 | 保留既有目标，等待独立退出条件、到期或风险处置 | 暂停依赖该输入的新决策，独立风控仍生效 |
| 定期组合再平衡 | 仅在调仓窗口对完整候选池排序、分配权重 | 是否减仓由已批准的持有与退出规则决定 | 区分“完整且零命中”和“缺数未完成”。未声明空池处理时暂停本批调仓 |

**逐日复算例。** 对第 4.7 节股票 A，设进入事件为放量金叉，退出事件为反向交叉，合成目标为 100 股。D 日收盘确认金叉，D+1 在允许的执行窗口模拟买入并成交。D+1 收盘短均线仍高于长均线，金叉条件为假，持仓目标仍为 100 股。D+2 收盘确认反向交叉，才生成目标为零的新决策，下一有效执行窗口按可卖和在途状态处理。若 D+1 收盘缺数，不得凭缺失的信号卖出。

**预警投递。** 筛选任务保存全部窗口结果，提醒规则单独配置。第 4.9 节默认的进入提醒采用有效状态变化。对于间歇事件，另可按源信号窗口去重，避免把首次观察到的历史命中作为实时提醒。站内预警记录可查询，SignalR 负责在线提示，重连按连续位置补查。消息投递重试沿用同一事件 ID，撤权或暂停时复核尚未发出的通知。通知到达与否不参与订单触发。

**回测到模拟的对照记录。** 以同一冻结策略包、授权数据和时钟规则分别做历史回放与模拟盘事后重放。按“输入窗口和修订 → 指标 → 条件输出 → 候选池 → 目标 → 订单意图 → 成交 → 分录”逐层定位第一处差异。成交层分别记录延迟、滑点、部分成交、拒单和费率差。相同有效输入下的信号差异、重复意图和账实差异未解释前不能升级部署。

<a id="trading"></a>

## 5. 模拟交易、实盘委托与内部账

### 5.1 同一策略如何进入实盘

以下报单与资金算例按 A 股现金交易展开。其他产品共用事件与审计流程，在部署前按账户、场所和产品验证执行适配器。美股与日股处理各自的交易时段、订单单位、交收、税费及公司行动。现货黄金先识别实际报价及可交易产品，黄金期货另需乘数、保证金、每日结算、到期与换月控制。BTC 现货按交易场所校验交易对、可用余额、最小数量、报价精度和手续费扣收资产。行情接入、模拟撮合和实盘交易分别授权。

**跨资产费用算例。** 在合成 BTC-USDT 现货账户中，以 60,000 USDT/BTC 买入 0.1 BTC，成交额 6,000 USDT。若从收到的资产扣除 0.0001 BTC，净增持 0.0999 BTC，USDT 减少 6,000。若改为扣收 6 USDT，则净增持 0.1 BTC，USDT 减少 6,006。若用第三种资产支付，另记该资产的实际扣款。逐笔保留毛成交、费用资产、数量与估值汇率，报表折算额不能再次从现金扣除。

回测使用历史时钟和模拟撮合，模拟盘使用实时行情和模拟撮合，实盘使用实时行情和券商适配器。三者共享目标组合计算、订单生成、风险规则和回报归一化逻辑。每次部署绑定环境、租户、账户、策略包、参数、风险版本、生效窗口及相应的确认或审批记录，形成不可变部署记录。

同一账户首期只允许一个生效的组合执行器。若后续多个策略共用账户，由账户级组合器合并目标、扣除未成委托、检查冲突，并按确定性规则分摊成交与费用。独立策略不得各自占用全部可用现金。

**多策略共用账户的扩展示例。** 同一租户、环境和账户内，三个策略在同一决策窗口对同一股票分别要求增持 1,000 股、减持 600 股、增持 300 股。假设减持方有足够可卖持仓，三个调整量均相对同一已成交持仓快照计算，且执行条件兼容。

| 核对步骤 | 预期处理 |
| --- | --- |
| 合并目标 | 净需求为 `1,000 − 600 + 300 = 700` 股。保存三份策略目标和组合版本，内部抵消部分只作策略归因，不生成券商成交或资金流水 |
| 扣除在途 | 无在途时拟买 700 股。若已有归属明确且覆盖该目标的有效买单 200 股未成交且无在途卖单，新增需求为 500 股。存在状态未知的委托时先查单，暂停新增报单 |
| 风控与执行 | 按账户重新检查可用现金、冻结、限额、价格和交易单位。不同账户分别计算，禁止跨账户抵消 |
| 分配与核对 | 下单前固定策略分配规则、归因价格及尾差归属。按实际成交增量分配数量与费用，重复回报不重复分配。各策略虚拟持仓变化之和等于账户持仓变化，费用之和等于实际费用 |

### 5.2 交易日运行顺序

下表按有固定收盘时点的股票市场展开。全天候市场按场所业务日设置滚动核对与结账时间，维护窗口单独管理。跨日未结委托保留原客户委托号、有效期和冻结，日切时逐笔结转。任何新交易日都不能仅因日期变化而释放冻结。

| 时段 | 自动动作 | 放行条件与值班处置 |
| --- | --- | --- |
| 盘前 | 加载有效日历和规则，校时，查询券商余额、可卖量、委托与成交，核对上一交易日结转 | 订单归属、资金、持仓或行情状态未确认时锁定受影响账户，允许查账与受控撤单 |
| 决策窗口 | 校验数据水位、策略版本和执行窗口，生成带失效时间的目标与订单意图 | 重复触发返回原批次。过期目标需重新决策，禁止在恢复后补发旧信号 |
| 盘中 | 连续接收订单与成交回报，刷新冻结，监控申撤、风险、连接和异常 | 发生断流、账户异常或未知委托时暂停相关新单，继续收报和查询 |
| 收盘后 | 核实当日单终态，导入成交与交割文件，核对资产、费用、权益和未结算项 | 差异按账户形成工单。等待正式交割数据时标记暂结，正式复核通过后结账 |
| 下一交易日前 | 处理到期交收、公司行动、策略切换和前日遗留工单 | 按最新券商快照复核可用量，保存复核人、时间和证据 |

### 5.3 下单与回报时序

```mermaid
sequenceDiagram
    participant S as 策略执行器
    participant T as Trading
    participant D as 交易主库
    participant W as 发送与查单 Worker
    participant B as 券商通道
    S->>T: 订单意图与稳定业务键
    T->>D: 账户事务内检查限额、预占、写订单与发送意图
    D-->>T: 提交并返回订单号
    T-->>S: 本地已受理
    W->>T: 请求发送许可并复核代次、目标、行情依赖、时效和暂停状态
    T->>D: 条件认领并登记发送尝试
    D-->>T: 确认提交
    T-->>W: 授予本次尝试许可
    W->>B: 提交带客户委托号的订单
    alt 券商确认
        B-->>W: 券商委托号与状态
        W->>T: 记录关联和回报
    else 超时或断线
        W->>T: 标记结果未知并保留预占
        W->>B: 查当日委托、成交及客户委托号
        B-->>W: 查询结果
        W->>T: 归并证据或转人工核查
    end
    B-->>W: 成交、撤单或拒单回报
    W->>T: 归一化并按来源身份去重
    T->>D: 同一事务更新订单、冻结、分录、持仓与 Outbox
```

**并发控制。** 客户端重试使用同一幂等键并比对请求摘要。订单以租户、账户、稳定决策 ID、标的、方向和子单序号构成业务唯一键。部署版本、发送尝试号和恢复批次分别留痕，重试沿用原订单身份。交易模块按第 6.4 节统一顺序锁定共享额度、账户、余额与相关持仓，检查版本和未决风险，写入预占和待发送记录后提交。网络调用在事务结束后执行。事务冲突可重试本地命令，每次都重新读取余额。

**发送者切换。** 每次接管递增账户执行代次，旧代次拒绝领取和提交发送状态。发送前按第 5.7 至 5.9 节复核目标、行情与权益版本，同时检查代次、暂停标志、时效和最新风险。数据库租约无法撤回已发往券商的请求。接管者先隔离旧会话并查清在途委托，无法确认单一发送者时保持暂停。登记发送尝试后进程退出的记录一律先查单。

**结果未知。** 请求超时、回报先于应答或登录中断时，先按客户委托号和券商委托号关联，再查委托、成交与回报序列。跨交易日时覆盖原始下单日、所有未结订单和后续成交。单次查询为空时继续核查。自动重试须同时满足以下条件。

- 原委托仍有效，账户与部署仍获授权，当前代次、未决风险和暂停状态均复核通过。
- 券商已明确证明原请求未受理，或其协议保证在当前账户、会话和有效期内同键请求只产生一次委托。沿用原客户委托号和相同业务载荷。

条件不足时保留预占、暂停该账户新单并转人工核实。报单和撤单均关闭通用 HTTP 或 SDK 自动重试。任何无法关联的外部成交先持久化并告警，查清归属后按原经济事件身份入账。

### 5.4 状态与资金的关系

分别记录委托状态、撤单请求状态和累计成交数量。撤单动作无法消除已发生的成交。券商原始消息按接收时间留存，业务投影按有效回报、序号和累计数量推进。

| 状态或事件 | 允许的后续处理 | 资金与持仓 |
| --- | --- | --- |
| 风控拒绝 | 保存触发规则、输入和原因。修改条件后形成新意图 | 不建立预占 |
| 已预占、待发送 | 确认从未尝试发送后可本地取消或过期 | 买单预占限价金额与费用上界，卖单冻结可卖股数 |
| 发送中、结果未知 | 查询关联、等待回报或人工核实 | 保留剩余预占，禁止按超时自动释放 |
| 已报、部分成交 | 接受成交、撤单申请、交易所终态 | 每笔有效成交只入账一次，按剩余量及费用模型重算冻结 |
| 撤单待确认 | 仍处理成交。撤单拒绝时继续跟踪原委托 | 继续冻结尚未确认取消的数量 |
| 全成、已撤、委托拒绝或失效 | 对照券商确认最终成交量与明细，缺明细时补查 | 明细齐全后释放剩余冻结。部分成交后撤单保留已成数量 |
| 迟到更正或冲销 | 保存原始引用和调整单，重算相关余额再对账 | 追加冲正及正确分录。账实冲突时暂停新单 |

成交去重以券商确认的唯一性范围为准，例如实际账户、交易日、市场和成交编号。单通道编号仅在该通道内唯一时，同时保留通道标识，按第 5.14 节核实跨通道映射。重复回报内容相同则返回原结果，内容冲突则隔离。缺少稳定编号时要求适配器提供可验证的组合键。累计快照用于核对，禁止将累计数和逐笔明细重复入账。

**回报确认。** 收报先保存来源身份和原始载荷摘要及受控引用，持久化成功后才向支持确认的通道应答。无法逐条确认的通道需验证断线补取能力。归一化处理在 Trading 事务中完成成交防重、入账、冻结变化、处理完成标记与事件追加。重启扫描未完成回报。待查的消息不能因切换会话或跨日再次记账。

### 5.5 一笔部分成交后撤单的算例

合成测试账户初始可用现金 10,000.00 元。限价 10.00 元买入 500 股，假定整单费用上界 5.00 元，部分成交后最终费用也是 5.00 元。为便于核算，例中在撤单终态确认费用。实际以生效费率与券商清算记录为准。

| 时点 | 本次变化 | 账面现金 | 剩余冻结 | 可用现金 | 新增持股 |
| --- | --- | ---: | ---: | ---: | ---: |
| 初始 | 无 | 10,000.00 | 0.00 | 10,000.00 | 0 |
| 本地受理 | 冻结 500 × 10.00 + 5.00 | 10,000.00 | 5,005.00 | 4,995.00 | 0 |
| 成交回报 F1 | 200 股 × 9.98，扣 1,996.00 | 8,004.00 | 3,005.00 | 4,999.00 | 200 |
| 再收 F1，发起撤单 | 重复成交忽略，撤单待确认 | 8,004.00 | 3,005.00 | 4,999.00 | 200 |
| 撤单途中成交 F2 | 100 股 × 10.00，扣 1,000.00 | 7,004.00 | 2,005.00 | 4,999.00 | 300 |
| 剩余 200 股撤成 | 扣整单费用 5.00，释放余款 | 6,999.00 | 0.00 | 6,999.00 | 300 |

验收结果为两笔成交，合计 300 股，成交额 2,996.00 元，现金净减少 3,001.00 元。持仓总量、可卖数量、已交收数量分别记录。可卖量按证券规则和券商可用量核实。真实账户还需分别记录可交易、可取、在途与其他冻结，避免重复扣减券商已包含的冻结。

### 5.6 账本与三方核对

采用追加式凭证与分录。每个业务事件在同一币种下借贷平衡，股数变动独立记载。上例按成交即扣款的模拟口径，买入成交借记证券资产、贷记现金，费用借记交易费用、贷记现金。预占只改变可用额度。存在待交收款时按第 5.10 节拆分确认与交收。每次入账与余额投影在同一个 Trading 事务内提交。日终从分录独立重建余额，与余额表和券商资料核对。

**成交、记账和交收分开归日。** `ExecutionAtUtc` 保存真实成交时刻，`TradingDate` 取交易场所业务日，`AccountingDate` 按账户账簿和结账规则确定。按产品、币种和清算日历计算预计交收日 `ExpectedSettlementDate`，实际交收日 `SettlementDate` 以核实的交收记录为准，未交收时留空。分批交收按明细分别记日，另有资金起息日时使用 `ValueDate`。跨周末、节假日和夜盘不得按固定小时数顺延。迟到成交保留原成交日与时刻，按账期规则补记或冲正，不用接收日期覆盖成交日。

1. 以同一截止时点冻结内部快照、券商查询快照和正式交割资料，记录来源、摘要、时区、批次及覆盖区间。
2. 按委托、成交、费用、资金、总持仓、可卖量、在途交收和公司行动逐项匹配。分别列出数据延迟、外部手工委托、缺回报、重复、费率差与未知差异。
3. 对可证实的缺报走原幂等入口补录。真实调账由经办人附证据、复核人审批，生成带原凭证引用的修正记录。资金与股数差异逐项解释，禁止用总净值相抵。
4. 重跑同一批次应得到同一结果。结账后收到更正时新增修订批次，重新生成受影响报表并通知责任人。

<a id="portfolio"></a>

### 5.7 组合目标、策略预算与在途订单

`Trading` 内的组合管理器按账户汇总目标，风险检查、订单管理和通道执行共用一个账户控制状态。行情可以共享，资金、持仓、执行权限和目标版本始终按租户、环境、账户隔离。 [组合中心](#portfolio-center)的调仓计划经校验后才可成为账户目标。用户创建分析视图不会增加账户预算。

**资金分配。** 每次生效的预算方案固定计价币种、权益快照、现金储备、各策略上限及生效窗口。以 1,000 万元净权益为例，保留 100 万元现金，四个策略分别分配 300、300、200、200 万元时合计超出可分配额度 100 万元，应拒绝该方案。改为 300、300、200、100 万元后才满足总额约束。额度表示可承担的敞口上限，实际买入还要检查可用现金、费用和账户级风险。

- 固定金额按批准值执行。比例分配以扣除储备后的权益为基数。动态分配另存计算规则、调整上限和复核记录。入金、出金、亏损或额度变更触发重算。已占额度超限时限制新增风险，按获批计划减仓。
- 在同一账户事务内检查策略和账户两级限额，并计入现有持仓、活动订单的最坏敞口和已预占资源。已反映在可用余额中的冻结只扣一次。暂停策略保留持仓与占额，退出前核清在途、费用与交收，剩余资产按审批移交或处置。
- 每个策略提交带版本的绝对目标和有效期。按账户、标的、窗口固定参与策略集合、截止点及输入版本。重复版本同内容只计一次，旧版本不得覆盖新目标。同版本冲突、必需目标缺失或过期时阻止该组合新增委托，不把缺失解释成清仓。

**目标变化时的执行顺序**

1. 按第 6.4 节先锁定相关共享额度，再锁定账户控制行，用最新目标、已成交持仓和未决委托生成组合版本。数量统一为当前权益事件生效后的单位。已预占待发送的子单也计入未完成数量。
2. 先算目标减已成交持仓。取消可证明未尝试发送的失效子单并释放对应冻结。对于方向相反、超过需求或价格条件不兼容的外部订单，先按授权申请撤单，暂停该标的替代单。撤单待确认时仍接收成交，撤单被拒则跟踪原单，状态未知按第 5.3 节处理。[FIX 订单状态变化](https://www.fixtrading.org/wp-content/uploads/download-manager-files/FIX-Latest-as-of-EP284-Order-State-Changes.pdf)
3. 终态与明细一致后，重新读取最新目标及余额，计算 `净需求 = 目标持仓 − 已成交持仓 − 有效未成买量 + 有效未成卖量`。复核可卖量、风险与交易时段。发送认领时再次比对组合版本，旧版本不能生成新单。
4. 组合批次有独立的稳定决策 ID，关联全部策略输入及原有子单。对仍符合目标的原单沿用其订单身份，记录新批次覆盖关系，不重复预占或发送。

**反转算例。** 起始持仓为零，买入目标 1,000 股，已成交 300 股，另有 700 股在途。新目标为持有 200 股。撤单途中再成交 100 股，剩余 600 股撤成后实持 400 股，需减持 200 股。若当前可卖为零，记录未达目标及原因，待下一有效窗口重新决策，禁止预发卖单。

**策略虚拟账。** 券商记录用于外部核对，平台账户总账记录真实经济事件，策略子账解释归属。第 5.1 节可采用预先固定的优先顺序，将 B 减少的 600 股内部归给 A。按同一归因价对记虚拟现金，保留转移批次和成本依据。外部净买需求剩 A 400 股、C 300 股。若 A 已有 200 股在途，新增 500 股中 A 占 200 股、C 占 300 股。示例按 A 优先分配新增订单的首笔 300 股成交，A 得 200 股、C 得 100 股。分配规则在成交前冻结，费用按实际成交额比例分摊，最小货币单位尾差按最大余数、再按策略 ID 分配。

每笔分配按成交身份、策略与分配版本防重。退费和冲正沿原分配引用追加调整。各策略和账户保留部分的现金、持仓、费用分别与总账核平，内部转移的数量和现金净变化均为零。策略归因成本与总账计价差异单列调节，禁止把内部转移计入对外成交量或已实现交易收入。

### 5.8 行情更正与待发订单

每个意图绑定输入窗口、行情修订、依赖因子版本、组合版本和失效时间。`Market` 发布更正或撤回后，`Trading` 按依赖定位受影响意图。在账户控制行下登记失效版本，与发送认领串行处理。发送前经 Contract 核实输入版本和连续进度，数据缺口、版本落后或无法核实均暂停认领。跨模块通知与外部发送之间存在时间差，按下表处理竞争。

| 更正到达时的状态 | 必须执行的动作 |
| --- | --- |
| 已决策，尚未预占 | 标记原意图失效，保留当时输入和原因。重算指标只更新状态，不在历史窗口产生第二次有效决策 |
| 已预占且可证明未尝试发送 | 同一交易事务取消待发记录，释放资金、证券和策略占额。重复更正不得再次解冻 |
| 已领取发送许可或结果未知 | 撤销尚可阻止的发送，无法证明未送达时按在途处理。先查单，保留冻结，禁止自动补发 |
| 已报或部分成交 | 按批准的更正处置规则决定是否撤销剩余数量。成交据实记账，余量按第 5.4 节释放 |
| 已成交 | 记录受影响决策及差异，行情更正不能冲销真实成交。下一有效窗口生成新决策并关联原记录 |

### 5.9 公司行动与隔夜委托

`Market` 保存公告、修订、登记、生效和到账时间、换算因子及来源。`Trading` 以账户、权益事件、处理阶段和修订号防重，记录登记日权益快照。按场所和券商确认的规则分别处理持仓、可卖、未交收、策略子账及委托。生效日前先标出受影响的隔夜计划，开市前未核清则暂停相关标的。

| 事项 | 处理与核对 |
| --- | --- |
| 拆股、合股、送股 | 按规则调整数量、单位成本和数量型目标。权重型目标用最新估值重新换算。零碎股、现金替代及可卖日期单列，复权因子只用于研究序列 |
| 现金分红、税款和配股 | 按权益资格确认应收与扣税，到账时核销。配股登记资格、认购决定、缴款和实际到账数量，未获准时不自动缴款 |
| 未结委托 | 分别识别券商已调整、已撤销、仍保留或结果未知。先查原委托与回报，再调整本地映射、价格和冻结。已自动调整的委托禁止二次换算 |
| 更正或迟到 | 保存旧版本与调整凭证，重建成本、交收和报表。已发委托按实际状态核实，禁止重放历史下单动作 |

例如一股拆成两股，忽略其他事件。原持仓和数量目标均为 1,000 股，原单位成本 100 元。生效后持仓与目标均为 2,000 股，单位成本 50 元，总成本仍为 100,000 元，净需求为零。对照 [LEAN 拆股与未成委托处理](https://www.quantconnect.com/docs/v2/writing-algorithms/trading-and-orders/key-concepts)时，另核实真实通道的调整约定。

<a id="settlement"></a>

### 5.10 持仓成本、已实现盈亏与交收

首个现金股票算例按账户、标的、原币采用移动加权平均，交易费用单列。计价策略按产品和账户固定版本。采用先进先出或指定批次时，记录原始买入批次、结转数量及剩余成本，禁止在同一报表期静默切换。

- 买入增加持仓成本，卖出前按剩余总成本和剩余数量计算结转成本，保留计算精度，按币种规则入账。最后一笔清仓结转全部尾差。卖出毛损益为成交额减结转成本，未实现损益为持仓市值减剩余成本。期间净损益另扣当期费用，禁止重复扣费。
- 逐笔记录成交日、预计交收日、实际交收日、应收应付、数量和状态。待交收卖出借记应收交收款，贷记证券资产及已实现收益，亏损记借方。收款时借记现金、贷记应收交收款。待交收买入先贷记应付款，付款时核销。交收不再次确认成交、持仓总量或损益。
- 可交易、可取、可卖分别依据生效规则与券商证据更新。未到账、部分交收或交收失败保留未结项，限制依赖该项的操作。跨日按原业务身份继续核对。冲正重算后续成本、损益和结账批次。
- 多币种保留原币分录、实际换汇成交与折算汇率。黄金期货另按合约及结算日核算保证金占用、逐日结算和上次结算后损益。各产品通过独立账务样本前只开放已验证的研究或模拟范围。

**接续第 5.5 节。** 假设 300 股均已交收且可卖，原成本 2,996.00 元，现金 6,999.00 元。卖出 100 股，每股 11.00 元，另付费用 2.00 元。示例金额四舍五入到分，费用成交时扣，卖款随后到账。

| 时点 | 现金 | 应收卖款 | 剩余股数 | 剩余成本 | 损益核对 |
| --- | ---: | ---: | ---: | ---: | --- |
| 卖出成交 | 6,997.00 | 1,100.00 | 200 | 1,997.33 | 结转 998.67，毛收益 101.33，扣本次费用后 99.33 |
| 卖款到账 | 8,097.00 | 0.00 | 200 | 1,997.33 | 不再确认收益。若估值仍为每股 11 元，未实现收益为 202.67 |

相对初始 10,000.00 元，期末权益为 `8,097 + 200 × 11 = 10,297` 元。权益增加 297.00 元，与 `101.33 + 202.67 − 5 − 2` 一致。

<a id="execution-gateway"></a>

### 5.11 同一策略的多账户执行与版本切换

第 5.7 节处理多个策略共用一个账户。本节处理反向场景，即一套策略部署到多个账户。共享范围限于有权复用的市场输入与不依赖账户的信号，持仓相关判断在各自账户内重算。

| 层次 | 可复用内容 | 必须独立核对的内容 |
| --- | --- | --- |
| 策略版本 | 代码、公式及依赖摘要、调仓日历、参数模板 | 每个部署的账户、环境、参数实际值、授权、确认或审批记录、风险版本和有效期 |
| 目标转换 | 同一信号给出的目标权重 | 账户权益、币种和汇率、最小单位、已有持仓、预算、冻结与在途订单 |
| 执行与恢复 | 经验证的执行算法及通道适配代码 | 订单身份、发送代次、通道会话、成交、防重、对账及暂停状态。禁止跨账户抵消或代扣 |

例如两个模拟账户收到同一标的 10% 目标权重，参考价 20 元，假设交易单位为 100 股。甲权益 100,000 元，已持 200 股且有相容的 100 股在途买单，目标 500 股，拟新增 200 股。乙权益 60,000 元，已持 300 股，目标 300 股，净需求为零。甲出现未知回报时暂停甲的新单。若异常来自共用通道或行情源，则按实际影响范围扩大暂停。

**策略换版与退出。** 按部署依次完成冻结、历史回测、模拟核对、审批、预热、激活。切换前停止旧版本新增意图，逐笔处理已预占或已发委托，核清后在确认窗口边界切换代次。回退使用重新核准的旧版本创建新代次，不能恢复旧发送权。退役前撤销订阅，核清剩余持仓、占额和交收并保存明细。最后一个策略退出不影响独立归档及其他账户的授权订阅。

### 5.12 券商适配与订单执行分工

参考第 1.4 节的 vn.py 网关和 NautilusTrader 执行模型，在 `Trading` 内区分订单管理（OMS）、执行管理（EMS）和通道适配。首个现金股票样例只验证单笔限价委托，算法拆单按后续需要单独验收。

| 职责 | 输入和产物 | 异常边界 |
| --- | --- | --- |
| OMS | 保存目标批次、订单与撤单状态、成交明细、资金预占和凭证关联 | 只有交易模块可以推进权威状态。外部状态码保留原值，未知含义先核实 |
| EMS | 把通过检查的账户净需求转换为限价单或受限的子单计划，登记执行窗口、限价、剩余量和失效条件 | 每次实际发送仍按第 5.3 节复核。计划额度与子单冻结不能重复占用 |
| 通道适配器 | 映射标的、报价单位、订单类型与时效。提供报单、撤单、查委托、查成交、查余额持仓和恢复回报的能力清单 | 未支持能力须显式拒绝。原始请求与回报保留受控证据，断线补查不能生成新订单 |

**逐通道登记。** 按环境、券商、市场、产品与账户类型记录 SDK 版本、标的映射、生效规则、客户委托号唯一范围、查询覆盖期、限流、会话接管及停机恢复证据。模拟器、券商测试通道与实盘分别登记。行情可读、账户可查、允许报撤是不同能力，未验收的能力保持关闭。

**分时执行扩展示例。** 若以后采用按时间分批执行的 TWAP 计划，父计划 1,000 股，已成交 300 股，尚有 200 股有效在途，则最多还能安排 500 股。已预占未发送子单也计入占用。子单以父计划、版本和序号防重，超时或状态未知时暂停后续切片并先查单。目标反转、限价失效或交易窗口结束时按第 5.7 节核清余量，禁止把剩余量无条件集中补发。执行报告分别展示目标、已成交、仍在途、未安排、撤拒原因、耗时、费用及相对决策时可见基准价的偏差。

<a id="local-trading-gateway"></a>

### 5.13 依赖本地券商软件的交易网关

**按通道决定是否安装。** 允许服务端接入的券商优先由既有发送 Worker 对接。若 SDK 依赖指定操作系统、已登录终端或本地用户会话，则在许可的设备部署独立网关。手机、Web 和 Mac 用户都通过平台提交请求，设备端不直接发出绕开平台风控的交易指令。

```mermaid
flowchart LR
    Client["Web / 桌面 / 手机"] -->|授权请求| API["Host.Api"]
    API --> OMS["Trading 权限、风控及订单记录"]
    OMS --> Sender["发送与查单 Worker"]
    Sender <-->|已绑定的受控连接| GW["本地交易网关"]
    GW <-->|本地 SDK| Terminal["券商终端"]
    Terminal <--> Broker["券商"]
    Sender -->|回报与核对| OMS
```

- **运行方式。** 候选为 `gateways/trading` 下的 .NET 11 Worker，按通道选择 Windows Service、登录用户会话进程或 Linux 服务。需要 Python SDK 时使用独立适配进程。[XtQuant](https://dict.thinktrader.net/nativeApi/start_now.html) 需先启动 MiniQMT，[富途 OpenD](https://openapi.futunn.com/futu-api-doc/opend/opend-intro.html) 支持多种操作系统。按券商实际登录、部署和授权要求验证，不能假设所有终端都能无人值守。
- **设备与指令。** 网关主动建立加密、双向认证的连接，绑定设备、租户、账户、环境和通道，支持凭据轮换、吊销及心跳。只接收已获准的结构化命令，核对发送代次、指令 ID、失效时刻和账户。服务端事务记录是订单依据，网关按需用本地 SQLite 保存最小去重与回报恢复信息，不保存平台交易账。
- **断线与恢复。** 关闭行情界面不应停止独立网关。设备休眠、券商退出、会话失效或心跳超时，立即阻断依赖该通道的新单，显示状态未知和可用的应急核查路径。未获券商确认的撤单不能标为已撤。重连先查委托、成交、资金与持仓，按第 5.3、5.11 节确认发送权和未决项，禁止重发状态不明或已过期的指令。

<a id="account-onboarding"></a>

### 5.14 外部账户、资金池与首次接管

**先识别真实账户，再授予执行权。** 由 Trading 的受控绑定流程核验券商和环境、券商提供的稳定账户标识、实际资金共享范围与持仓范围。保存 `ExternalAccountId`、受保护的 `AccountFingerprint`、`CapitalPoolId`、`PositionPoolId`、`ExecutionOwnerId` 和 `ExecutionEpoch`。SDK、登录名、设备和工作空间只描述接入路径，不能据此新建资金池。

- 在受限平台登记范围识别同一外部账户及别名，仅返回本次绑定结果或待核验状态，不泄露其他租户信息。真实账户、资金池和持仓池分别防重。无法证明池边界时仅允许获准的只读核查。
- 同一资金池统一串行预占、同一持仓池统一控制可卖量，同一实际账户只允许一个有效执行所有者。一个所有者可管理多个合规通道。跨租户默认拒绝第二个执行绑定。首期不支持跨租户共享交易池。迁移前暂停、隔离旧会话，核清在途、持仓、费用及未交收，再递增代次并复核新授权。
- 同一成交经多个接口到达时保留每份回报，按券商经济事件唯一范围合并。不同通道引用同一成交时用已核验映射去重，无法证明同一性则隔离待查。平台登记与租户账本采用分步确认，绑定未完成前禁止建立发送权。

#### 期初建账

| 步骤 | 操作 | 完成条件 |
| --- | --- | --- |
| 1. 只读连接 | 核验账户归属、币种、资产范围和通道能力，先登记实时回报接收位置并持久暂存增量 | 仅允许核查，不生成可发送意图 |
| 2. 固定切点 | 拉取资金、持仓、可卖量、未成委托、冻结、成交、应收应付、待交收和未到账权益 | 保存快照摘要、业务日和各流对应位置。无一致切点时采用静默窗口或重叠补查，无法确定边界则暂停 |
| 3. 建立期初账 | 按账户和接管批次生成期初凭证、持仓批次与存量订单映射，分别核对总额、可用和已冻结 | 期初已有冻结不再扣一次。可验证历史成本、券商成本、用户参考值及未知成本分别标记 |
| 4. 衔接增量 | 区分已包含在快照内与切点后的事件，按经济事件身份补录后者。再次抓取同一可比时点的券商快照 | 重试不重复入账，成本证据不足时限制接管前收益归因，无法确定可交易资产时保持只读 |
| 5. 独立复核 | 核对现金、持仓、可卖、冻结、未决与交收，确认差异和接管责任人 | 通过只代表期初账成立。激活仍需第 6 节准入及第 10 节验收 |

### 5.15 外部操作与非交易资产变动

| 模式 | 范围 | 发现非平台操作时 |
| --- | --- | --- |
| `ReadOnly` 只读 | 查询与核账，不接受订单 | 同步来源和差异，无发送能力 |
| `Exclusive` 专用，首期实盘建议 | 约定由本平台执行，仍持续核查券商账户 | 发现外部委托、成交或条件单立即阻断相关新单，保存证据并人工复核 |
| `Shared` 共用，后续单独验收 | 允许人工及自动交易共存，要求可靠获取外部订单和成交 | 同步外部占用，重算可用量、预算及目标。无法核清时暂停相关账户，不能自动抵消外部交易 |

例如内部持有 1,000 股，券商 APP 已卖出 500 股。先核对成交与委托余额，原 1,000 股卖出计划失效。重新取得可卖量并核实其他在途单后才可重新决策。不能把外部卖出自动归给某个策略，也不能用一次持仓快照直接覆盖账本。

**资产变动独立记账。** 按账户、来源、外部流水号与业务类型识别经济事件，记录发生、可用、记账、起息及交收时间、资产和数量、方向、费用、原始引用与修订。复用股息、交收和成交凭证，禁止同一事件经资金流水再记一次。

| 变动 | 处理和核对 |
| --- | --- |
| 银证转入转出、证券转托管 | 登记外部投入或提取，证券同时记录数量、计价和成本来源。按第 4.4 节分段计算收益，立即重验预算 |
| 利息、股息、税款及券商费用调整 | 区分应计、到账、扣缴与更正，引用原权益事件或调整凭证 |
| 换汇与保证金 | 保存双币种实收实付、实际汇率和费用。保证金区分占用、释放与结算损益 |
| 外部冻结与解冻 | 关联未决委托或外部限制，区分已包含在券商可用余额中的占用，重复通知不重复扣减 |
| 虚拟币充提 | 仅对获准场景同步交易场所流水、网络、资产、转移明细、手续费与确认状态，未确认不增加可交易余额。此处不提供提币指令 |

<a id="order-entry"></a>

### 5.16 人工委托与条件单

**人工委托。** 按 T3 权限预检标的、方向、价格、数量、费用上界和预计可用量。预检仅供核对，不预占额度。确认记录绑定本人、账户、环境、要素摘要、版本和失效时间。提交时校验幂等键及确认内容，重新检查最新授权、资金与风险。要素改变须重新确认，余额或可卖不足时拒绝。

**条件单。** T4 每个版本固定行情依据、触发比较方式、有效期、允许时段、执行单类型、数量计算及剩余量规则。支持价格突破、定时、止盈、止损、移动止损和互斥组，按能力逐项启用。移动止损保存高水位和调整依据。首期等待条件不锁资金，触发时统一预占，无法成交或额度不足时明确记录结果。触发价不保证成交价。

1. 待触发、暂停、到期、取消与已触发采用版本条件更新。按条件、版本和触发窗口防重，互斥组最多生成一个获准意图。并发撤销先成功则不能触发，意图已生成时按其实际发送状态阻止或申请撤单。
2. 部分成交后按已成、未成、现有可卖量与其他冻结复核剩余量，不自动按原量再触发。互斥关系只控制平台意图，已送达券商的订单仍逐笔核查。
3. 重启核对条件进度、账户代次、在途与时钟，过期信号不得补单。命中后统一执行第 5.3、5.7、5.8 节，条件服务无独立报单权。

<a id="shadow-trading"></a>

### 5.17 五种运行环境与影子交易

| 环境 | 输入及输出 | 必须隔离的能力 |
| --- | --- | --- |
| Research | 授权快照、因子实验和公式试算 | 无交易凭据 |
| Backtest | 历史事件时钟、模拟成交与回测结果 | 禁止读取未来事件或接入实盘发送 |
| PaperTrading | 实时行情、虚拟账户、模拟撮合 | 独立账户与模拟账本 |
| ShadowTrading | 实时行情、获准的真实账户只读快照、拟议委托和差异报告 | 禁止真实预占、报撤、交收或实盘 Outbox 写入 |
| LiveTrading | 经审批的账户、部署与交易通道 | 只允许当前执行代次发送 |

影子验证复用已批准版本的目标和风控计算，在私有副本上模拟预占，记录真实账户快照时点、拟议动作、拒绝原因、延迟和差异。只读网关不暴露写操作，执行身份无实盘表写权限，网络禁止访问发单出口。无法隔离时使用受控只读镜像，不能使用真实报撤凭据。影子记录不可提升为正式订单。切换实盘须重新审批、重新取数并生成当期决策。

<a id="risk"></a>

## 6. 风控、实盘准入和应急开关

### 6.1 实盘准入资料

沪深 A 股示例按境内券商客户考虑。证监会规定将通过计算机程序自动生成或者下达交易指令的相关行为纳入程序化交易管理，要求履行报告义务。按实际投资者类别核对适用流程，首次开展前由经办人登记报告材料、券商核查确认记录、适用账户和软件版本。策略、软件、资金或申报特征变化时重新评估变更报告要求。接入时由业务合规负责人复核最新有效规则、通道协议及账户限制。[证监会发布说明](https://www.csrc.gov.cn/c100028/c7480577/content.shtml) · [上交所实施细则](https://www.sse.com.cn/lawandrules/sselawsrules2025/trade/universal/c/c_20250612_10781696.shtml) · [深交所实施细则](https://docs.static.szse.cn/www/lawrules/rule/trade/W020250403603802169453.pdf)

每个实盘准入记录绑定实际运营主体、客户所在地、市场、场所、产品、账户、通道和许可用途。分别登记行情展示、自动化计算、历史留存、导出、模拟与实盘权限，以及适用依据、经办和复核人、有效期。美股、日股、现货黄金、期货和数字资产分别确认适用要求。某项授权缺失或过期时关闭对应操作，保留获准的查账、收报与风险处置能力。

| 责任方 | 需提交或验证的资料 | 缺失时的系统行为 |
| --- | --- | --- |
| 业务与合规 | 投资者类型、交易权限、适用报告及变更记录、券商确认、行情使用范围 | 限定在获授权的研究或模拟范围 |
| 券商接入负责人 | 接口授权、环境、支持的订单类型、客户委托号规则、查询覆盖期、回报顺序、断线补发和限流 | 适配器仅启用已通过验证的能力。无法可靠核实在途订单时停用自动报单 |
| 风控负责人 | 账户限额、策略限额、异常交易监控、紧急联系人、处置授权和恢复审批 | 缺少有效限额或审批记录时拒绝激活 |
| 研发与运维 | 构建摘要、模拟盘对比、故障演练、回滚版本、时钟监控、告警联络与券商备用操作渠道 | 生产凭据和交易网络按部署角色发放，激活检查失败时保持暂停 |

### 6.2 订单前、订单中与日终控制

| 检查点 | 输入和判定 | 响应 |
| --- | --- | --- |
| 账户与环境 | 当前租户、账户授权、部署环境、审批版本、发送者代次、全局和账户暂停状态 | 任一失效即拒绝新单并记录原因 |
| 数据新鲜度 | 来源时间、接收时间、序列缺口、时钟偏移、行情状态与停牌信息 | 超过策略容忍窗口或数据不完整时暂停对应标的或策略 |
| 合法委托 | 证券白名单、交易窗口、买卖单位、价格档位、价格上下界、订单有效期 | 拒绝并返回具体规则版本。需要调整数量时重新生成意图 |
| 资金与敞口 | 账面及券商可用余额、策略预算与账户储备、未成交最坏情形、费用上界、可卖量、个股和行业上限、总仓位 | 在账户事务内检查并预占，禁止透支和超卖 |
| 交易行为 | 账户及关联策略申报与撤单速率、短时重复、反向订单冲突、异常价格偏离、集中成交 | 按规则拒绝、降速或暂停，连续异常转人工。排队期间订单过期即失效 |
| 盘中损益 | 口径一致的开盘权益、盘中估值、出入金、当日损失与回撤 | 达到限额暂停新增风险，告警并按授权处理存量。行情失真时停止依赖该估值的自动决策 |
| 盘后复核 | 日内风险命中、账户差异、异常申撤、实际行为与批准参数 | 形成日报和异常工单，未解释的重大差异阻止再次启用 |

每次判定保存输入摘要、关键数值、阈值、单位、统计窗口、规则版本、结果和机器码。限额按账户、市场和生效期配置，适用多条时执行全部约束。限额修改与部署审批分权，版本变化使旧批准失效。对迟到的实际成交始终先据实入账，再处理超限。

### 6.3 暂停与恢复

- **暂停新单**支持全局、租户、账户和部署四级。服务端持久化暂停状态和代次，所有发送实例复核并回报观察到的代次。页面区分已请求、已生效、未确认实例和在途订单。 暂停与发送认领在同一权威状态上按固定顺序串行校验。暂停提交后拒绝新的认领，已登记发送尝试但无法证明未发出的订单一律纳入在途清单。全部有效发送者确认停发或被隔离后，才显示停发已生效。
- **撤销存量**是独立操作，展示目标账户、未成数量和可撤状态。逐笔记录结果，休市或禁止撤单时段保留跟踪。收报、查单和对账继续运行。
- **紧急处置**在数据库或网络故障导致暂停无法确认时，值班人员通过独立控制面隔离发送实例，联系券商核实并按授权处置。保存操作时间和外部凭证。
- **恢复交易**要求根因关闭、旧发送者隔离、连接与行情恢复、未决订单核清、资金与仓位一致。独立复核人批准新代次后恢复，重新计算目标。暂停操作不自动触发平仓。

<a id="group-risk"></a>

### 6.4 跨账户风险与程序化交易报告

**多层限额。** 平台负责运行保护，机构按已获准的管理范围建立组合、风险组、资金池、账户、策略和单笔订单限额。对每个层次记录币种、估值截止、持仓和未决最坏敞口、适用版本与恢复条件。按单证券、关联账户、行业、资产类别、币种、杠杆、保证金、压力损失及反向交易风险评估。集团汇总不得扩大跨租户读取权限。

| 控制 | 执行规则 |
| --- | --- |
| 统一预占 | 同一租户内由 Trading 按固定顺序锁定风险组、资金池、持仓池、账户及相关余额，在同一事务校验所有适用硬限额并预占。所有涉及这些资源的写入使用相同顺序。多级额度分别核验，同一敞口在同一层级只计一次 |
| 更新与释放 | 成交将预占转为实际敞口，取消仅释放已确认余量，未知状态保留。出金、汇率变化、外部订单或限额收紧导致超限时拒绝新增风险并告警，已有成交照实入账 |
| 失效处理 | 成员、汇率或估值缺失，或无法原子校验共同额度时，阻断相应新增风险。ClickHouse 只供分析。没有获准的统一执行边界时不提供跨租户硬限额交易 |

示例中风险组对某证券上限 1,000 万元，甲乙丙账户分别持有 300、500、400 万元，总额 1,200 万元。即使各账户单独未超限，也须限制新增风险。独立核准的降险和查撤路径保持可用。

**监管、通道和内部规则分别管理。** 以上交所、深交所程序化交易实施细则第三十三条为例，单账户申报与撤单合计达到每秒 300 笔或单日 20,000 笔属于高频交易认定情形。上线前按场所、账户类别和生效日期复核完整规则、统计范围及例外。该标准不构成通用报单额度。[上交所答记者问](https://www.sse.com.cn/aboutus/mediacenter/hotandd/c/c_20250403_10776805.shtml) · [深交所实施细则](https://docs.static.szse.cn/www/lawrules/rule/trade/W020250403603802169453.pdf)

- 按场所和实际证券账户归并所有策略、人工入口、通道及发送实例。区分拟发送、实际申撤和券商确认的统计口径，保存秒级和交易日计数、峰值、来源及核对差异。重试不能漏掉实际再次申报，重复回报不能再次计数。计数不完整时限制自动发送并复核。
- 登记适用报告、软件名称与版本、资金规模、策略类型、申报特征、券商确认、义务期限及责任人。变更后按规则重新判定报告义务，记录复核与回执。准入条件未满足时禁止启用受影响版本。
- 预警、硬限拒绝和合规报告分别留痕。异常事件记录检测、暂停、撤单、联系人、通知、报告时限、实际回执和恢复审批。紧急处置按场所规则和券商约定执行，避免普通限流阻断获准的风险处置。

<a id="storage"></a>

## 7. 数据模型与持久化

**复用已有身份与租户能力。** [OceanBase 基线](../../src/BuildingBlocks/Full.NET.Migrations.DbUp/Baselines/OceanBase.sql)已有以下基础表。个人工作空间映射、会员配额及量化授权是拟扩展能力。各模块通过既有契约核验归属与权限，不跨模块写表或维护第二套登录凭据。

| 既有能力 | 已有表 | 量化场景 |
| --- | --- | --- |
| 账号与功能权限 | `fn_identity_user`、`fn_identity_user_profile`、`fn_identity_role`、`fn_identity_user_role`、`fn_identity_role_permission` | 统一登录和操作权限，结合具体资源授权 |
| 成员关系 | `fn_identity_tenant_member`、`fn_identity_tenant_invitation`、`fn_identity_tenant_owner_transfer` | 邀请、加入、切换、离开和所有权转移 |
| 租户及订阅 | `fn_tenancy_tenant`、`fn_tenancy_tenant_package`、`fn_tenancy_tenant_subscription`、`fn_tenancy_tenant_entitlement_binding` | 工作空间、产品套餐、订阅周期与权益来源 |

下表为逻辑设计，示例采用 Full.NET 官方模块命名。业务行主键 `Id` 由应用生成 UUID v7，C# 用 `Guid`。租户表的业务唯一键、查询和更新包含可信 `TenantId`。账户关联环境，通道仅作接入和追溯维度。受限外部账户登记与租户账本分离，禁止以切换通道重建资金池。跨模块只保留标识及必要快照。

| 候选表 | 主要字段或业务唯一性 | 主要访问方式 |
| --- | --- | --- |
| `fn_market_company`、`fn_market_company_listing` | 公司、证券、场所、关系类型、转换比例、有效区间和可见时点 | 按历史时点还原上市关系与股类，跟踪合并、拆分和退市 |
| `fn_market_source_priority`、`fn_market_data_conflict` | 来源排序、授权用途、阈值、候选值、版本、裁决与证据 | 按序列、字段和窗口查询待核验事项，裁决引用新修订 |
| `fn_market_retention_policy` | 数据集、许可、存储层、保留期、受影响引用和处置记录 | 扫描临期、损坏与待迁移对象，恢复时检查删除清单 |
| `fn_market_instrument`、`fn_market_symbol_period` | 标的、场所、代码、合约月份、有效区间 | 按市场、代码和交易日解析，禁止同一映射区间重叠 |
| `fn_market_series` | 授权域、来源、标的、价格类型、时段、日切、输出周期、父序列、聚合规则版本、分析库映射键 | 唯一解析行情口径，区分单场所与综合行情 |
| `fn_market_instrument_spec` | 标的、有效期、计价及结算资产、数量单位、价格档位、步长、乘数 | 按交易时点解析精度与合约规则 |
| `fn_market_roll_event` | 连续合约、前后合约、生效时间、可见时间、换月与调整规则版本 | 回放指定时点可知的主力映射 |
| `fn_market_exchange` | 交易所代码、地区、默认币种、`TimeZoneId` 和默认日历 | 按场所查时区，产品可绑定专用日历 |
| `fn_market_trading_day` | 日历 ID、版本、`TradingDate`、开休市、半日市、节假日、前后交易日及周期键 | 同一日历版本按日期唯一，按市场业务日聚合和推进调度 |
| `fn_market_session`、`fn_market_rule_version` | 日历、交易日、板块、时段类型、当地模板、`StartAtUtc`、`EndAtUtc`、报撤权限、规则及版本依据 | 按已发布规则解析所属交易日和区间，保留历史时区与日历版本 |
| `fn_market_corporate_action` | 标的、来源事件 ID、修订、可见时刻、登记与生效日、权益参数 | 以事件和修订防重，按生效窗口查询原始及更正记录 |
| `fn_market_data_package`、`fn_market_entitlement` | 行情包、合同依据、空间、受益主体、来源、地区、产品、用途、有效期和撤销状态 | 沿用行情授权记录核验展示、非展示、下载和再分发。套餐仅提供产品资格 |
| `fn_market_data_usage` | 授权引用、计量窗口、用途、终端或应用、计量事件 ID | 核实订阅数和使用量，重投不重复计费 |
| `fn_market_coverage_plan` | 授权域、来源、市场、序列范围、生效区间、时段、实时或批量采集方式、补齐期限 | 按业务日生成预期清单，与已发布版本核对覆盖率，记录未采集原因 |
| `fn_market_subscription` | `TenantId, ConsumerType, ConsumerInstanceId, SubscriptionVersion, OutputSeriesId, Status` | 区分策略、公式预警、归档与展示。同一消费者版本及输出流唯一，按授权域和输出流反查生效窗口 |
| `fn_market_collection_lease` | 采集分片、持有者、代次、租约截止、最后连续源序号 | 条件更新领取和续租，写入前复核代次 |
| `fn_market_bar_revision` | 授权域、序列、周期、窗口、修订号、可用时间、记录或对象引用 | 已确认分钟线短期回放，按业务键和修订号唯一。归档验证并确认可恢复后按保留策略清理 |
| `fn_market_route_batch`、`fn_market_route_target` | 事件身份、分区位置、订阅版本、目标清单引用、分片与持久接收状态 | 首次路由冻结清单，按未完成分片补发。按租户隔离目标信息并在重放前复核权限 |
| `fn_market_delivery`、`fn_market_snapshot` | 源批次号、父版本、清单摘要、覆盖区间、质量结论 | 按授权域和时间定位可用快照，重跑批次防重 |
| `fn_market_adjustment_factor` | 标的、公司行动引用、复权算法、因子、生效时刻、可见时间及修订 | 按指定时点取有效因子，基准和版本随查询及决策保存 |
| `fn_market_indicator_checkpoint` | 计算键、输入代次、周期起点、最后确认窗口、依赖修订摘要、状态或重建引用、校验摘要 | 与策略处理进度分开，恢复时校验输入修订和算法版本 |
| `fn_market_derived_snapshot`、`fn_market_rebuild_task` | 计算键、依赖清单、覆盖区间、目标版本、状态、结果引用及核对摘要 | 反查受影响窗口，重复重算防重。按预期源版本切换可读清单 |
| `fn_research_formula`、`fn_research_formula_version` | 公式、来源类型、父版本、源码摘要、参数、语义与函数版本、计划摘要、允许用途、发布人 | 公式与版本号唯一，保留不可变源码及依赖清单，编辑生成新版本 |
| `fn_research_formula_compatibility` | 对照版本、函数签名、原文与样本摘要、数据口径、首个差异、验证状态 | 按公式及依赖版本追溯兼容结论，变更实现后重新核对 |
| `fn_research_formula_template`、`fn_research_formula_draft` | 模板或源版本、可见范围、参数约束、草稿修订、源码、条件树与布局版本 | 区分个人与团队授权。条件树保存计算语义，布局只用于展示。并发编辑按修订号检查覆盖冲突 |
| `fn_research_score_version`、`fn_research_parameter_trial` | 候选池与因子版本、标准化规则、权重、排名与并列规则、实验参数、样本边界、基准与报告引用 | 按评分版本追溯逐项贡献，按实验批次保留全部试验和失败记录 |
| `fn_research_formula_assist` | 用户与草稿版本、模型和函数目录版本、脱敏请求摘要、建议差异、校验结论与采纳记录 | 按草稿复核生成过程，生成记录不能作为发布或交易授权 |
| `fn_research_screening_run`、`fn_research_screening_result` | 请求键、公式版本、股票池与行业分类版本、评分版本、各市场输入时点、输入快照、运行窗口、状态、统计与结果清单 | 按任务与时点查询，命中明细可按标的追溯。大批结果保存为受控 Parquet，ClickHouse 按需投影 |
| `fn_research_alert_subscription`、`fn_research_alert_state`、`fn_research_alert_event` | 订阅者、订阅版本、标的、最后有效状态、连续窗口、执行代次、事件键 | 窗口进度与预警状态同事务提交，可靠预警事件经 Outbox 投递，消费端防重。Redis 仅作展示缓存 |
| `fn_research_strategy_version`、`fn_research_factor_version` | 定义 ID、版本号、策略适用的进入与退出规则、空池处理、调仓日历、参数规范、代码摘要、依赖 | 已发布版本只读，修改产生新版本 |
| `fn_research_compute_quota`、`fn_research_compute_usage` | 空间、权益来源、计量周期、资源类型、任务 ID、预占与释放状态 | 原子检查并预占资源，幂等结算和回收并发槽 |
| `fn_research_creator_profile`、`fn_research_strategy_share` | 创作者、归属空间、成果版本、可见对象、授权范围和期限 | 后续按需建设，作品共享不能转授底层数据或账户权限 |
| `fn_research_feature_snapshot` | 股票池、特征及预处理版本、可见截止点、输入清单与结果摘要 | 定位截面及训练集的不可变文件，记录与研究任务、模型的引用关系 |
| `fn_research_model_version`、`fn_research_training_run` | 特征与预处理版本、样本边界、输入清单、模型摘要、评估结果与有效期 | 从部署引用回溯训练批次，保留候选与已发布版本 |
| `fn_research_backtest`、`fn_research_attempt` | 请求键、输入摘要、状态、执行代次、租约、结果清单 | 状态和可执行时间索引，任务与代次联合唯一 |
| `fn_research_strategy_state` | 研究运行、任务代次、模拟时钟、结构版本、快照及输入进度 | 只保存研究与回测状态。在线运行沿用 Trading 策略检查点 |
| `fn_research_robustness_test`、`fn_research_capacity_test` | 运行、试验族、切分方法、参数、资金档位、成本与报告 | 记录全部候选及失败样本，按策略版本追溯 |
| `fn_research_compute_usage` | 逻辑任务、执行尝试、资源类型、用量和结算键 | 按租户和计量周期核算，区分实际消耗与用户扣额 |
| `fn_trading_account`、`fn_trading_deployment` | 账户引用、环境、批准版本、执行代次、暂停状态 | 按账户串行更新，限制生效部署数量 |
| `fn_trading_external_account`、`fn_trading_capital_pool`、`fn_trading_position_pool` | 外部身份、账户映射、共享边界、唯一执行所有者与代次 | 外部身份在受控登记范围防重，池内并发预占串行校验 |
| `fn_trading_opening_snapshot`、`fn_trading_external_order` | 接管批次、各流切点、期初凭证、外部委托映射及归属 | 同一批次不得重复建账。外部订单关联原订单和回报，不建第二套成交账 |
| `fn_trading_asset_movement` | 经济事件键、资产、变动、原流水、修订及凭证引用 | 按账户和业务日核对非交易变动，关联原调整 |
| `fn_trading_conditional_order` | 条件版本、互斥组、状态、高水位、有效期、剩余量及意图 | 按触发窗口防重，触发和撤销按版本竞争 |
| `fn_trading_risk_group`、`fn_trading_risk_limit` | 组成员、风险维度、额度、币种、占用、有效期和版本 | 关联已有预占，按统一锁序核对实际及潜在敞口 |
| `fn_trading_regulatory_report` | 适用规则、账户、统计期间、申撤峰值、变更记录、材料与回执 | 按适用日期查询，跟踪未完成报告和异常处置 |
| `fn_trading_shadow_decision` | 影子运行、只读输入、模拟占用及差异 | 独立权限和存储范围，禁止进入发送队列 |
| `fn_trading_account_grant`、`fn_trading_access_approval` | 受权主体、账户、环境、操作、通道、策略版本、审批引用、有效期与撤销状态 | 在授权变更、部署和发送前核对，限额复用风险策略版本 |
| `fn_trading_gateway_device`、`fn_trading_gateway_binding` | 设备、凭据引用、账户、环境、通道、绑定版本与吊销状态 | 按设备或账户撤销绑定，校验当前发送代次 |
| `fn_trading_strategy_checkpoint` | 部署、策略实例、订阅版本、流标识、连续处理位置、执行代次及状态快照引用 | 与决策结果同事务更新，接管时按流重建进度 |
| `fn_trading_decision` | 账户、逻辑策略、窗口、决策序号、输入版本、决策摘要与处理状态 | 业务键唯一，原子关联策略进度与后续意图，记录跳过原因 |
| `fn_trading_decision_input` | 决策、序列、窗口、修订、实际决策指标值或引用、因子与模型版本、失效原因 | 按更正窗口反查未完成意图，保存发送复核依据 |
| `fn_trading_strategy_budget`、`fn_trading_portfolio_target` | 账户、策略、预算版本、组合批次、标的、绝对目标、有效期、输入决策 | 串行验证预算与生效版本，按批次追溯目标及覆盖的在途单 |
| `fn_trading_strategy_entry`、`fn_trading_fill_allocation` | 策略、来源成交或转移批次、归因价格、数量、费用、分配版本和原调整引用 | 同一经济事实只分配一次，按策略重建虚拟账并核对账户总额 |
| `fn_trading_gateway_capability` | 通道、环境、产品、账户类型、能力、版本、验证范围、有效期及证据引用 | 激活和发送前复核允许操作。凭据独立保管 |
| `fn_trading_execution_plan` | 账户、目标批次、执行版本、类型、计划量、时效、限价、暂停状态 | 仅算法拆单启用时建立，关联子单及有效占用，按成交与未结订单重建剩余量 |
| `fn_trading_dispatch_attempt` | 订单、操作类型、尝试号、客户委托号、请求摘要、执行代次、恢复批次与结果 | 单次认领留痕，按未决状态查单。响应丢失时先核实外部结果 |
| `fn_trading_risk_policy`、`fn_trading_risk_decision` | 生效期、版本、意图 ID、检查阶段、结果 | 按意图及时间查询每次判定 |
| `fn_trading_order`、`fn_trading_dispatch` | 业务唯一键、客户委托号、券商委托号、方向、数量、累计成交、发送代次 | 账户与交易日查询，待发送和待核查分别建索引 |
| `fn_trading_report`、`fn_trading_fill` | 来源会话、消息身份、原始摘要、成交唯一键、价格、数量、时间 | 原报文可重放，经济事实按成交唯一键入账 |
| `fn_trading_reservation`、`fn_trading_position` | 订单、冻结类型、剩余额度、证券、总量、可卖、在途、版本 | 按账户和证券锁定，检查非负与数量守恒 |
| `fn_trading_position_cost`、`fn_trading_settlement` | 账户、标的、币种、计价规则、来源成交、成本批次、应收应付、交收进度 | 按批次重建剩余成本。每笔交收明细以稳定来源身份防重，按到期日追踪未结项 |
| `fn_trading_entitlement_event` | 账户、权益事件、修订、阶段、登记快照、换算结果与凭证引用 | 按账户、事件、阶段和修订防重，关联调整前后持仓、目标和原委托 |
| `fn_trading_voucher`、`fn_trading_entry` | 来源业务键、币种、科目、借贷金额、原凭证 ID | 来源业务键防重复记账，按账户和日期重建余额 |
| `fn_trading_balance` | 账户、币种、现金、冻结、可用、可取、版本 | 与分录同事务更新，按日核对 |
| `fn_trading_reconciliation`、`fn_trading_break` | 交易日、快照摘要、修订号、差异类型、证据、处置状态 | 按账户、交易日和未结状态跟踪 |

多组合的候选表、账户绑定和可重建数据见[第 11.6 节](#portfolio-model)。推广、积分与商城复用[第 8.8.5 节](#growth-model)引用的通用模型。上述候选实体在实施前核对已有表和契约，能由现有记录表达的事实优先复用。

- 金额、价格、费率使用定点数和 C# `decimal`，数量以最小合法单位记录。按供应商精度和最大成交额推导各字段精度，验证乘积、累加、舍入和 JSON 往返。界面避免用二进制浮点重算资金。
- 关系库操作统一经过 Full.NET 的 Dapper 执行器与显式参数化 SQL。交易凭证和订单变更与对应 Outbox 同事务提交。业务事务中不等待文件上传、券商或消息中间件。
- TiDB 和 OceanBase 分别采用独立基线与有序增量。迁移前校验引擎、版本和会话条件，TiDB 核实 CHECK 约束已启用并实际生效，OceanBase 核实业务租户与兼容模式。纳入框架正式模块时遵守 SQL Server 与 MySQL 配对增量、PostgreSQL 与 Oracle 冻结基线加增量的规则。按改动验证直接受影响的提供程序及数据库行为，特别检查精度、锁竞争、空值唯一性和重跑恢复。[数据规则](../../rules/development-quality.md) · [命名规范](../../rules/naming-conventions.md)
- 行情文件以清单管理，交易回报按来源授权和审计要求保留。归档前检查未决订单、冲正、争议和复算引用。对象存储和数据库分别备份，恢复后验证引用完整性。

### 7.1 分布式交易的并发控制

1. **先锁定共享额度，再锁定账户。** 按第 6.4 节统一锁序保护风险组与实际资金、持仓池。预先建立稳定的账户控制行，以租户和账户精确定位。并发预占使用当前读和显式锁，按固定顺序访问余额及相关持仓，以带可用余额条件的更新和受影响行数确认预占。订单、成交和凭证各自以业务唯一键防重。跨行限额通过共同控制行串行校验。[OceanBase 事务隔离](https://docs.oceanbase.com/oceanbase-database/V4.3.5-transaction-isolation-level-overview)
2. **按账户验证分区布局。** 余额、冻结、持仓、订单、成交、凭证与分录先试相同的账户分区规则和表组。全局唯一的账户 ID 可作为分区键，仍须按租户过滤。逐表检查本地唯一索引是否覆盖分区键，将全局索引、共享 Outbox 表及跨账户清算计入跨日志流事务比例。热点账户由单一执行器有序处理，不同账户并行。跨账户操作按稳定顺序锁定，结合限流和意图过期控制排队。[OceanBase 索引设计](https://docs.oceanbase.com/oceanbase-database/V4.3.5-index-design)
3. **区分事务回滚和提交结果未知。** 数据库明确回滚后可在有效期内重新校验并限次重试。提交应答丢失时，先按业务键从主库强一致查询订单、预占和发送记录，核实结果后再决定后续动作。涉及券商在途请求时按第 5.3 节查单。
4. **故障切换后校验持有者。** 任务领取在更新时再次检查资格，续租和完成时同时匹配持有者及代次。资金、持仓、暂停状态和风控规则使用权威读。延迟副本只服务容许陈旧且展示数据时点的报表。

<a id="layout"></a>

### 7.2 节省空间与加速查询的物理布局

**保留一套可复算的全历史数据，按访问频率构建在线副本。** 当前权威主库保存目录、授权、版本清单、短期回放进度和交易账本。分钟与逐笔明细由行情存储层管理。先以最近 12 个月分钟线和全量日线作为 ClickHouse 热集，再按访问日志调整每个市场的在线范围。

| 数据层 | 建议布局 | 适用请求 |
| --- | --- | --- |
| Worker 内存 | 每条活跃序列维护当前窗口、滚动指标与有界历史缓存，订阅者共享不可变行情 | 盘中策略、未收盘预览 |
| Redis + FusionCache | 热门窗口与最新快照使用版本化键。历史结果另按第 7.3 节区分决策截止时刻 | 看板、热门标的最近数百根 K 线 |
| ClickHouse | 分设分钟、日线和可选的热门聚合表。分钟按交易年月分区，日线按年分区，主排序键用 `(SeriesKey, BarStartUtc)` | 单标的区间、翻页、最近 N 根 |
| ClickHouse 截面查询 | 全市场选股先筛日线和必要字段。若仍需反复扫描，可试按 `(MarketKey, TradingDate, SeriesKey)` 排序的日线投影，分钟截面按时刻排序 | 同市场同日排名、跨标的特征计算 |
| S3 + Parquet | 全历史基础线按授权域、来源、资产类别和周期组织，分钟按月、日线按年合并。每个文件内按序列、时间排序 | 批量回测、长期历史、灾后重建 |
| DuckDB | 只读任务清单命中的文件，按列和时间过滤。批量回测结果写回任务专属前缀 | 多年扫描、滚动因子、离线复算 |

**列宽与压缩。** 在行情库给稳定的 UUID 分配紧凑整数 `SeriesKey`，映射随快照保存且永不复用。重复的交易所、合约描述、资产代码和精度放进序列字典。列式文件保留时间、OHLC、可选的数量与金额、可见时间、质量标志和版本引用。固定缩放的价格和数量先验证最大值、最小步长及累计溢出边界，能无损表达时用缩放整数，否则用合适精度的十进制定点数。BTC 数量、日元价格与黄金合约张数分别定标，缩放变化时保留旧版本解码规则。

时间和连续价格列对照测试 Delta + ZSTD 与普通 ZSTD，按压缩字节、解码 CPU 和查询 P95 选择。Parquet 起步按 128 至 512 MB 文件、每行组 10 万至 100 万行测试。黄金和 BTC 等少量产品可合并多月文件，通过清单的起止时间定位，避免每标的每天一个小文件。[ClickHouse 压缩](https://clickhouse.com/docs/guides/clickhouse/data-modelling/compression/compression-in-clickhouse) · [DuckDB 文件布局](https://duckdb.org/docs/stable/guides/performance/file_formats)

<a id="bar-encoding"></a>

#### 7.2.1 字段名、批量传输与数值精度

**短字段名用于高频传输，历史行情按类型分列存储。** 第 3.3 节的 `manifest.json` 记录任务清单，第 3.5 节的 JSON 展示收盘事件语义。原始交付物按许可保留原貌。标准化 K 线不用每行一个 JSON 对象，也不把整日行情塞入单个 JSON 列。ClickHouse、Parquet 的列名主要记录在元数据中，保留 `Open`、`High`、`Low`、`Close` 更便于检查 SQL。

| 使用位置 | 建议编码 | 约束 |
| --- | --- | --- |
| OceanBase、ClickHouse、Parquet、C# 类型及普通业务接口 | 保留完整字段名和明确类型 | 行情数值可独立选列、过滤和聚合。交易与账务精度保持不变 |
| WebSocket 行情展示 | 按需协商短键 JSON。C# 可用 `JsonPropertyName` 在专用传输类型上映射，沿用 System.Text.Json 源生成 | `s` 表示行情序列，`p` 表示周期，`t` 为窗口起点，`o/h/l/c` 为开高低收，`v/a/n` 为量、额、笔数，`r/x` 为修订和闭合标记 |
| 批量图表数据 | 每批只发一次序列、周期、单位和字段顺序，行内按位置传值 | 校验协议版本、列数、时间单位和精度。未知版本拒绝解析，不允许错位显示 |
| 进程内、Redis 与内部事件 | 内存使用强类型结构。热点缓存对照紧凑二进制，小对象先测未压缩。内部传输沿用既定版本化契约 | 保留授权、快照、来源、可见时间、修订和幂等标识。图表简版不能替代收盘事件及重放记录 |

下例仅演示单一序列的图表响应。时间为 UTC 毫秒，价格和数量使用十进制字符串，保留原始精度。无成交量来源用 `null`，只有来源确认零成交时才能发送 `"0"`。

```json
{
  "ver": 1,
  "s": "01942f29-9000-7001-8000-000000000004",
  "p": "1m",
  "timeUnit": "ms",
  "quoteAsset": "CNY",
  "volumeUnit": "share",
  "fields": ["t", "o", "h", "l", "c", "v", "r", "x"],
  "data": [
    [1798507800000, "1500.00", "1505.00", "1498.00", "1503.00", "125000", 1, true],
    [1798507860000, "1503.00", "1504.00", "1500.00", "1501.00", "32000", 1, false]
  ]
}
```

#### 7.2.2 压缩与查询的对照方案

| 对象 | 起始方案与候选 | 验证重点 |
| --- | --- | --- |
| 序列与交易日 | 映射容量足够时用 `UInt32` 保存 `SeriesKey`，交易日按场所日历保存。描述、币种、精度移到版本化字典 | 多来源、历史换码、跨日和精度变更后，旧文件仍可独立解码 |
| 窗口时间 | 整秒足够时使用秒级时间，按范围选择类型。ClickHouse 比较普通 ZSTD、`Delta`、`DoubleDelta` 后接 ZSTD | 规则分钟间隔有利于二阶差分，午休、停牌和缺口按真实时刻编码。披露、接收及可见时间保留所需精度 |
| 开高低收 | 如 1688.35 按两位小数存为 168835。按序列范围选择 Int32、Int64 或定点数，比较 `CODEC(Delta, ZSTD(3))` 与普通 ZSTD | 验证最大价、最小变动、负值、历史精度变更与差分还原。超界时升宽或拒收，不能截断 |
| 成交量、金额、笔数 | 独立定标，先测普通 ZSTD。只有保证无损时才缩窄，成交金额、汇率换算及累计使用足够宽的定点数 | 比较零、缺失、最大单笔和区间累加。报价次数不能顶替成交量 |
| 在线表与归档 | ClickHouse 热表对比 LZ4、ZSTD(1) 和 ZSTD(3)。Parquet 比较 ZSTD 3 和 6，低频归档再评估 9 | 记录写入和合并开销、压缩后字节、解码 CPU、读放大和延迟。浮点指标另测 Gorilla 等编码，不改变原始价格精度 |

**查询时只读需要的列。** 单标的最近 500 根按序列和时间定位。全市场同一时刻的选股先测基表，反复扫描超出预算才增加按市场和时间排序的投影。计算 `MA(CLOSE,20)` 时，在已选定有效版本的视图上只取序列、时间和收盘价。历史修订表仍须读取可见时间、修订和撤回字段。长期回测由清单先筛文件，再用 [DuckDB 的列裁剪和过滤下推](https://duckdb.org/docs/data/parquet)跳过无关列和可排除的行组，核对实际扫描字节。

**避免重复副本。** 按第 3.9 节保存基础周期、原始公司行动与复权依据。原始价、前复权、后复权共用基础价。周、月、季、年线和常用指标先共享增量状态，只有确实降低查询成本且可按修订重建时才按第 7.3 节物化。

<a id="time-storage"></a>

#### 7.2.3 时间字段类型与无损存储

沿用[仓库时间命名规范](../../rules/naming-conventions.md#43-时间日期和时区)。时区存入交易所、来源或产品日历配置，行情行通过序列与规则版本引用。数值精度根据数据源与产品决定，不能为了统一字段而截断时刻。

| 语义 | C# | OceanBase MySQL 模式 | ClickHouse / Parquet |
| --- | --- | --- | --- |
| 交易日、财报期末、记账与交收日 | `DateOnly` | `DATE` | `Date32` / `DATE`，先验证历史范围 |
| 当地开休市模板 | `TimeOnly`、日期规则及 `TimeZoneId` | `TIME`、日期规则与 `VARCHAR(128)` | 引用日历版本及已生成的 UTC 时段 |
| K 线起止时刻 | `DateTimeOffset`，入库前归零偏移 | 需要持久化时用 `DATETIME(6)` | 整秒且范围满足时采用 `DateTime('UTC')`，否则选合适精度的 `DateTime64` / UTC 毫秒或微秒 |
| 发布、接收、可见、报单和成交时刻 | `DateTimeOffset` | 微秒及以下精度需求用 `DATETIME(6)` | `DateTime64(6, 'UTC')` / UTC 微秒，保留实际来源精度 |
| 纳秒逐笔事件 | 带单位的 `long` 或秒与纳秒余数组合 | 只按需存 `BIGINT` 或分列 | 范围与读写链路均支持时用 `DateTime64(9, 'UTC')` / UTC 纳秒，否则保留原始整数和单位 |

- **应用与主库。** [DateTimeOffset](https://learn.microsoft.com/en-us/dotnet/standard/datetime/choosing-between-datetime) 表示确定时刻，未来当地时间转换仍须使用区域时区。[OceanBase 时间类型](https://en.oceanbase.com/docs/common-oceanbase-database-10000000003684645)中 `TIMESTAMP` 受会话时区转换影响。沿用现有 `DATETIME(6)` UTC 列，在连接建立和池复用时确保会话为 UTC。写前转 UTC，读取已约定为 UTC 的无偏移值时明确其语义，避免再次按服务器本地时间换算。超出微秒精度的原值另存，不能仅靠 `DateTimeOffset` 往返纳秒。
- **分析和归档。** [ClickHouse 时间列](https://clickhouse.com/docs/reference/data-types/datetime64)显式声明 UTC。[Parquet 时间戳](https://parquet.apache.org/docs/file-format/types/logicaltypes/)对绝对时刻设置 `isAdjustedToUTC=true` 并声明 `MILLIS`、`MICROS` 或 `NANOS`。跨 1970 年、超长历史和纳秒时间先验证各引擎可表示范围。对照写入、取回、排序和跨引擎过滤结果。
- **压缩不改变语义。** 只有规则能唯一复原结束时刻的完整等长窗口，才可在物理文件省略 `BarEndUtc`。短尾线、跨时段和日历周期保留实际边界或可精确复原的版本化日历，不按固定 24 小时推导日线。可试算 `AvailableAtUtc = BarEndUtc + AvailableDelayMs`。仅在毫秒能无损表达且差值合法时使用，600 毫秒的样例存 600。未知值不能写零，异常负值需核查，精度不足或超界时保留完整时间戳。上线前对照第 7.3 节的截止时点查询与扫描代价。

### 7.3 行情查询与版本一致性

1. **解析请求。** 根据租户和授权解析 `SeriesId`，核实周期、时段、价格类型、交易日历及转换规则。一次请求全程固定快照与截止时刻。对需要复权、连续合约或汇率换算的查询，同时固定对应的依赖版本。 即使命中缓存也要先复核当前权限。
2. **选择读取路径。** 最新展示结果与历史时点结果使用独立缓存空间。历史键至少包含环境、授权域、序列、周期、查询区间、快照、`asOfUtc`、日历与调整规则版本、是否包含未完结线及分页条件。截止时刻任意变化的研究查询默认直读清单，避免缓存膨胀。翻页游标绑定相同条件。日期分区和序列同时裁剪，按时间游标读取最近 N 根。
3. **跨冷热边界。** 使用在线副本已验证的覆盖区间拆分查询。冷段交给 DuckDB 读取 Parquet，热段查询 ClickHouse。两端按左闭右开的 UTC 窗口拼接，检查序列、版本、重复和缺口。若一个聚合窗口跨边界，先合并基础线再聚合。在线副本版本落后时，回到固定清单重算或明确返回数据暂不可用。
4. **处理修订。** 按第 3.2 节先过滤可见时间，再选窗口的有效记录，再计算 OHLC 和量额。增量物化视图会处理新写入的块，旧值被更正时需要重建受影响的汇总，避免旧版和新版重复求和。热表若只保留最新值，历史时点请求直接查询保留修订链的归档。[ClickHouse 物化视图](https://clickhouse.com/docs/concepts/best-practices/use-materialized-views)
5. **按实测保留副本。** 分别测单标的最近 500 根、跨两年 15 分钟图、全市场指定日截面、十年多市场回测。记录冷热 P50/P95、读行数、扫描字节、存储放大、写入开销及更正耗时。只为持续超过查询预算的场景保留附加排序或预聚合副本。

<a id="materialization"></a>

#### 派生数据何时预计算并落盘

首期只统计访问成本并生成候选清单。验证自动发布和回收流程后，Worker 才在已批准的数据范围、周期和资源预算内自动执行。优先试验热门 5 分钟线，再评估 15、30、60 分钟线和常用指标。每个授权域分别计量。

| 阶段 | 执行动作 | 不满足条件时 |
| --- | --- | --- |
| 选择 | 在约定观察期内统计重复查询次数、扫描字节、P95、实时订阅量与修订频率。对持续超时的查询，比较节省的读取和计算成本与新增写入、存储、重算成本 | 样本不足、预算未配置或收益不足时继续按需计算 |
| 构建 | 按冻结清单计算指定热区，写入隔离版本。记录源修订、聚合边界、算法参数、授权范围与覆盖区间 | 超出资源预算暂停后台任务，优先保障实时行情 |
| 核对与使用 | 与基础线直接计算对照，核验窗口、OHLC、量额、缺失标记和指标精度。依赖版本、截止时刻与覆盖区间匹配才允许命中 | 未通过时回到已核验基础数据计算。存在缺口且不能复算时明确返回不可用 |
| 降级与回收 | 持续低频或维护成本过高时先停止新增写入，改走基础数据。确认无在用快照、恢复或审计引用且能重建后，再按保留策略回收 | 不得因缓存过期或磁盘紧张删除唯一修订链、冻结证据或尚未归档的增量 |

例如查询某股票近两年的 15 分钟线时，若最近三个月已有匹配的 5 分钟结果，可用其合成对齐窗口。其余区间扫描在线或归档的 1 分钟线。跨分界点的窗口统一用基础线重算一次，禁止重复累计成交量。

<a id="reports"></a>

### 7.4 交易报表的数据来源与一致性

**按查询用途选择数据源。** 账户可用资金、可卖持仓、风控额度、未决委托及正式结账以当前主库的事务记录和已核对凭证为准。ClickHouse 提供可重建的分析结果。用户从报表下钻至实时操作时，Trading 重新检查当前授权、状态、可用金额和风险。

| 报表或操作 | 数据来源 | 时效与使用方式 |
| --- | --- | --- |
| 可用资金、风控、撤单确认 | 交易主库权威读，必要时核实券商状态 | 依赖异常时暂停相关交易，禁止用历史副本代替当前余额 |
| 行情、技术指标、成交滑点 | ClickHouse 行情与成交明细 | 显示行情和成交的共同截止时间。以成交前已可见的同场所报价计算，缺价时标记缺失 |
| 订单状态分布、成交率、手续费、策略收益和回撤 | ClickHouse 订单状态、成交、费用和净值序列 | 盘中为暂估，显示数据截至时刻、未完成分区和估值口径。回撤按有序净值计算 |
| 日终经营分析和机构报表 | ClickHouse 已核对的结账批次 | 绑定账务批次、汇率与维度版本，修订后发布新批次，旧版可追溯 |
| 正式资金账单、账务争议与调账 | 交易主库凭证、分录和券商交割证据 | 按已结账版本生成，保留调整记录和复核人 |

#### 从交易提交到报表发布

1. **单一发布源。** Trading 在原业务事务内写入订单、成交或分录及 Outbox，提交后由已验收的投递路径分发。首次接入可按已结账批次导出受控快照。实时链路通过验收后再启用 Kafka 业务主题。CDC 捕获 Outbox 和轮询投递按事件流互斥，禁止对同一成交再从业务表复制一份参与汇总。[事件交付决策](../architecture/adr/ADR-0006-transactional-outbox-cdc-kafka-event-delivery.md)
2. **衔接存量与增量。** 固定初始快照及与它一致的源端位置，保留每条流或分区的连续处理位置。连接器无法给出一致切点时，使用受控停写窗口或有边界的重叠回放，核对通过才发布。涉及多条输入的报表以全部依赖均已完整处理的共同业务截止点为准。
3. **持久化后确认。** 可靠订阅在本地事务内以消费者和消息 ID 写入 Inbox 及待分析任务，提交后再确认上游位置。Worker 将可重试批次写入 ClickHouse，核对成功后更新任务进度。若写入成功后进程中断，沿用同一批次和业务键重放。数据库之间各自提交，交易线程只等待交易主库。
4. **按事实类型去重。** 成交和分录使用稳定的经济事件身份，冲正以独立事件引用原凭证。订单状态按账户、订单及单调业务版本取最新，旧状态迟到不能回退。相同身份与版本发生内容冲突时隔离。使用 `ReplacingMergeTree` 时，排序键须稳定，查询以 `FINAL` 或等价的版本选择逻辑保证合并前结果正确。[ClickHouse 更新与去重](https://clickhouse.com/docs/concepts/features/operations/update/overview)
5. **核对后发布。** 交易分析先对有效明细去重，再按租户、账户、交易日和币种核对成交笔数、数量、成交额、费用、借贷发生额和期末余额。按来源业务键定位差异。更正后重建受影响日期及其后续累计净值、回撤和排名。结果与交易主库已结账批次一致后切换发布版本。保留最后一次核对通过的版本用于故障降级。

#### ClickHouse 报表模型

| 数据层 | 建议粒度与查询方式 |
| --- | --- |
| 原始接收 | 记录源事件 ID、来源位置、租户、模式版本、批次和摘要。大报文按授权保存受控对象引用 |
| 明细 | 成交一笔一行、分录一条一行、订单状态一次变更一行。按业务日期分区，常用排序维度为租户、账户、时间和业务键 |
| 汇总 | 生成账户日、策略日、标的日和交易成本日汇总。余额取指定时点的快照，跨日收益按现金流口径链接，跨币种先按估值规则换算 |
| 应用报表 | 收益排名、交易成本、风险敞口与执行质量报表复用汇总。历史机构归属按交易时有效版本关联，按当前归属重分类时另标口径 |

例如第 5.5 节的合成账户在分析库收到两次 F1、一次 F2 和一次整单费用后，汇总应为两笔有效成交、300 股、成交额 2,996.00 元、费用 5.00 元。若后续收到退费 1.00 元的冲正凭证，修订批次的净费用为 4.00 元，期末现金为 7,000.00 元，原批次仍显示 6,999.00 元。

<a id="clickhouse-tables"></a>

### 7.5 ClickHouse 表引擎与去重规则

保留可追溯的明细，再按用途生成可重建的最新状态和批次汇总。订单与成交按租户、环境和真实账户核对，保留来源通道。跨通道重复上报按第 5.14 节映射到同一经济事件，行情序列映射包含授权域。

| 数据用途 | 候选引擎与键 | 重放、更正及读取规则 |
| --- | --- | --- |
| 行情历史修订 | `MergeTree`，排序键以 `(SeriesKey, BarStartUtc, Revision)` 开头 | 追加所有修订。相同修订按内容摘要核对，先过滤可见时间再选有效版本。撤回标记生效后不得退回旧值 |
| 每个窗口的当前行情 | 可选 `ReplacingMergeTree(Revision)`，排序键 `(SeriesKey, BarStartUtc)` | 同一窗口固定分区。用 `FINAL` 或按键取最大修订对应的整行，再处理撤回。历史时点查询回到修订链 |
| 原始回报、成交、分录及订单变更 | `MergeTree`，保留业务键、来源位置、事件版本和批次 | 接收记录按来源追踪，成交按经济事件键去重，分录按凭证及行号去重。冲正另记，禁止直接累加原始接收行 |
| 订单最新状态 | `ReplacingMergeTree(OrderVersion)`，排序键为账户范围和稳定订单 ID | 固定原始订单月份分区，跨日回报仍写原分区。按单调业务版本取整行，状态和更新时间不进入替换键 |
| 已结账报表及派生汇总 | `MergeTree`，按发布批次、业务日、账户及汇总维度组织 | 从去重后的明细重建。每次重建隔离写入并校验批次内维度唯一性，核对通过才切换可见批次。重试不能把未完成批次叠加到已发布结果 |

[ReplacingMergeTree](https://clickhouse.com/docs/reference/engines/table-engines/mergetree-family/replacingmergetree) 按完整的 `ORDER BY` 键识别替换对象，后台合并完成时间不确定。相同键和版本的内容冲突在写入最新状态表前隔离。分布式部署时同一替换键固定路由到同一分片。验收分别在合并前、正常合并后及故障重放后核对结果，不能依靠强制合并保证正确性。

<a id="api"></a>

## 8. 客户端、工作台、接口和权限

<a id="client-platforms"></a>

### 8.1 客户端与使用者

**建议维护四套主要前端工程。** 运营人员使用管理后台，投资者和研究人员使用独立 Web 工作台，移动与桌面共享 Flutter 基础，H5 和小程序共用 uni-app。机构功能按角色进入相应工作区。官网、研究环境、开发者工具及券商网关按实际需求另行建设。

**现状与范围。** 按[仓库客户端规划](../../README.md#客户端规划)及[客户端规则](../../rules/client-frontend.md)，已有 `ui/admin`、`clients/flutter`、`clients/uniapp` 三个工程基础。`ui/investor` 是拟新增的 C 端 Web 工程。Flutter 现有功能主要是审批、表单与附件，只有 Windows 平台工程已入库。下表描述量化产品目标，尚不代表功能已交付、各平台已验收或具有商业行情及实盘权限。

| 使用者与入口 | 拟交付的主要操作 | 技术和工程归属 |
| --- | --- | --- |
| 平台运营后台 | 管理会员与套餐、机构和租户、设备与会话、通知、客户端版本、权限和审计 | 沿用 `ui/admin`，Vue 3、TypeScript、Vite、Element Plus、Pinia、ECharts |
| 数据运营后台 | 管理供应商、行情授权、证券映射、交易日历、采集与补缺、财报修订、数据质量和容量 | 同一管理端的数据工作区，批次发布与修复按角色授权 |
| 交易与风控后台 | 监控策略、通道、订单和冻结，处理风险告警、暂停、清算对账和调账复核 | 同一管理端的风控工作区，区分查看、处置、经办和批准 |
| C 端 Web | 全球行情、自选、个股与财务、公式选股、回测、预警、多组合管理、净值对比、资产和模拟交易 | 拟建 `ui/investor`，Vue 3、TypeScript、Vite、Vue Router、Pinia。用户端独立导航，不加载后台管理菜单 |
| 专业研究工作台 | 公式源码、指标、因子、股票池、参数实验、策略回放、报告对比与部署申请 | 优先在投资者 Web 实现专业模式，桌面按能力接入。后续开放 Python 与隔离的 JupyterLab |
| Windows、macOS、Linux 桌面终端 | 多图联动、自选、盘口、画线、快捷键、工作区保存、组合并排对比、多账户监控 | `clients/flutter` 桌面布局。Windows 优先，macOS 跟进，Linux 按需求启用 |
| Android、iOS 手机 APP | 首页、行情、组合、量化、我的五个入口，组合页承接授权交易入口，支持模板试算、回测摘要、策略状态、预警与授权范围内的暂停操作 | `clients/flutter` 手机布局，Flutter 3.44、Dart、Material 3 与 Cupertino，适配系统通知和安全存储 |
| iPad 与平板 | 横屏行情、列表与图表分栏、触控缩放、组合和策略对照 | 同一 Flutter 工程的平板布局，适配分屏、旋转及外接键盘 |
| 移动 H5、微信与支付宝小程序 | 自选、行情摘要、基础图表、选股结果、预警与会员服务 | `clients/uniapp`，uni-app Vue 3、TypeScript、uni-ui。分别验证三种运行环境，首期不接本地券商 SDK |
| 机构工作区 | 研究团队共享、策略版本审批、多账户组合、资金分配、绩效归因和审计 | 客户侧在投资者 Web 按机构与角色开放，平台运营仍由管理后台承担。每个账户分别核验行情和交易权限 |
| 官方网站 | 产品介绍、文档、客户端下载与服务状态 | 按需评估 `ui/website`，Nuxt 与 Vue 3。公开内容与登录后的投资工作区分开部署，公开行情另核展示权 |

**入口与权限。** 管理后台和投资者 Web 分担数据中心、组合中心、公式平台、策略研究、回测对比、模拟盘、实盘监控、风险处置、清算对账、交易报表十类能力。普通用户仅能查看获准账户与报告，不能通过切换专业模式获得运营或风控权限。交易页固定显示环境、账户脱敏标识、行情时间、最近对账状态及暂停状态。模拟与实盘分别授权，切换账户、租户或环境时取消旧订阅，清除选择和敏感缓存，再重新获取账户状态。

### 8.2 Web、桌面与移动端如何复用

- **Web 工作台。** 用 ECharts 呈现绩效与风险统计，金融 K 线对照 [Lightweight Charts](https://github.com/tradingview/lightweight-charts) 和自研 Canvas。若采用前者，按其许可落实署名与链接。公式编辑优先试用 [CodeMirror 6](https://codemirror.net/)，提供语法高亮、参数提示和错误定位。可视化阶段再评估 Vue Flow。大批量解析可交给 Web Worker，IndexedDB 只缓存许可范围内可重建的数据。
- **Flutter 共享基础。** 在同一工程复用登录、HTTP、实时连接、数据模型、主题、多语言、图表绘制和订阅状态。按 [Flutter 自适应设计](https://docs.flutter.dev/ui/adaptive-responsive)区分手机手势、平板分栏、桌面键鼠和多窗口操作。K 线评估 [CustomPainter](https://api.flutter.dev/flutter/rendering/CustomPainter/CustomPainter.html) 局部重绘，重负载解析评估 [Isolate](https://docs.flutter.dev/perf/isolates)。先复用现有 HTTP 能力，路由、状态管理和离线缓存按缺口评估 go_router、Riverpod、SQLite 与 Drift。
- **平台差异。** 手机接入 APNs、FCM 或目标地区支持的推送服务，敏感凭据使用系统安全存储。桌面独立验证快捷键、输入法、托盘、缩放、多屏、外接显示器断开与布局恢复。按 [Flutter 构建环境要求](https://docs.flutter.dev/platform-integration)，Windows 在 Windows 上构建，iOS、iPadOS、macOS 预留 Mac 和 Xcode，Linux 使用 Linux 构建环境。Android 与各 Apple 目标分别验证签名、安装、升级及真机运行。
- **桌面选型。** 默认 Flutter，优势是复用移动端逻辑和绘制能力。若完整公式编辑器、Web 图表或多窗口布局的重复开发成本显著，使用同一数据回放对照 [Tauri + Vue](https://v2.tauri.app/concept/process-model/) 原型，分别测 Windows WebView2 和 macOS WKWebView。记录首屏、图表帧耗时、内存、输入延迟、重连和维护成本。通过评审后再决定是否调整路线，避免长期并行维护两套桌面客户端。MAUI 仍按仓库规则独立决策。
- **跨端契约。** OpenAPI 定义 HTTP 线协议，TypeScript 复用 `packages/client-contracts` 的生成模型、运行时校验和无框架状态机。Dart 和其他 SDK 按同一协议做样例往返验证。主题来自 `packages/design-tokens`，Vue 组件和 Flutter 控件各自实现。Web 图表和公式编辑器有多个实际消费者后再提取共享包。第三方依赖加入工程前完成许可、资产和体积检查。

<a id="client-sync"></a>

### 8.3 服务端计算与跨端实时同步

**服务端负责权威结果。** `Market` 负责采集、周期聚合与复权依据，`Research` 执行公式、因子、选股、回测和预警，`Trading` 管理策略部署、风控、订单与账务。设备负责编辑、绘图、交互预览、查看及提交已授权的操作。自选分组、已保存公式、策略参数和预警订阅按版本同步。并发编辑冲突时保留双方草稿，不能让旧设备覆盖新版本。相同权限、版本、数据快照和决策时刻应得到相同选股结果。

1. **连接。** 首期按 [Host.Api 协议约束](../architecture/adr/ADR-0008-api-native-aot-runtime-boundary.md)采用 HTTP 与 SignalR JSON。Vue 复用 JavaScript 客户端。[微软支持平台](https://learn.microsoft.com/en-us/aspnet/core/signalr/supported-platforms?view=aspnetcore-11.0)未列出官方 Dart 客户端。Flutter 和小程序分别验证握手、鉴权、凭据刷新、心跳、重连和退订。未通过时仅开放可验证的 HTTP 查询，标明刷新时间与延迟。
2. **恢复。** 按第 3.6 节先登记有权订阅并暂存增量，再拉取带版本的快照，按连续版本去重衔接。遇到缺口重新同步。退到后台时可停止展示订阅，恢复前台后重取快照。系统推送只提醒用户回查，不能作为已成交、风控解除或可再次报单的依据。
3. **刷新。** 初测按行情列表 1–3 秒、自选股 500–1,000 毫秒、详情 200–500 毫秒、图表 100–500 毫秒、盘口 100–250 毫秒合并展示。策略概览可按 1–3 秒刷新，公式按自身触发周期计算。订单、成交及风险变化立即通知并可回查。上述目标只调节绘制频率，不能丢弃服务端计算和审计所需的事件。
4. **生命周期。** 关闭客户端仅释放展示连接。已部署的服务器策略和预警按授权及运行状态继续执行。依赖[本地交易网关](#local-trading-gateway)的账户若失去连接，单独限制该通道的交易能力。任何客户端都不得直接连接数据库、内部 Kafka 或使用平台行情主密钥。

### 8.4 开放平台和研究工具

| 入口 | 建议技术 | 放行边界 |
| --- | --- | --- |
| 开放 API | ASP.NET Core 11、版本化 REST、获准的实时订阅 | 先开放获准的只读查询和回测任务。按应用、租户和用途控制范围、限流、留存、下载及再分发，交易权限独立审批 |
| Python、C# SDK | 优先交付行情查询、公式试算、提交回测、进度与结果查询。Python 用于量化研究，.NET 11 用于集成与自动化 | SDK 复用同一授权、分页、时间单位和错误语义。提交操作重试沿用幂等键，未知订单状态必须先查证 |
| TypeScript SDK 与 CLI | 按外部集成需求提供 TypeScript 适配层和 .NET 命令行工具 | 外部 SDK 独立筛选公开操作，不暴露管理端内部接口或凭据。批量导出核对文件授权与有效期 |
| JupyterLab | 隔离的 Python 环境，按需启用 Polars、NumPy 和 DuckDB | 仅挂载获准快照，限制网络、CPU、内存、运行时间和导出。无生产交易密钥，研究代码不能直接部署或下单 |

<a id="client-workbench"></a>

### 8.5 公式工作台与接口清单

**公式平台作为一级入口**，策略研究、回测和预警页面可按权限跳转到同一工作台。普通模式默认打开模板与条件说明，专业模式默认打开脚本和输入依赖。两种模式共用公式 ID、任务和版本历史。保留当前草稿、股票池、周期及截止时点，切换时重新检查访问权限。

| 上线阶段 | 工作台增量 | 可见结果 |
| --- | --- | --- |
| 第一阶段 | 公式库、参数模板、脚本编辑与试算、选股结果、预警订阅 | 选择获准股票池、周期、复权方式与历史时点。查看逐股条件、进度与未就绪原因，保存候选池、发起回测，查询或管理预警 |
| 第二阶段 | 财务字段目录、行业对比、跨市场引用配置 | 各来源的报告期、可见时刻、有效样本、外部市场交易日与陈旧状态 |
| 第三阶段 | 条件组合、因子评分、参数实验和版本对比 | 分数贡献、入选与跳过原因、样本外报告及全部试验记录 |
| 第四阶段 | 条件画布、属性面板、节点试算和脚本对照 | 图形与文本同步，显示不可转换节点及版本差异 |
| 第五阶段 | AI 助手、意图确认、生成差异、纠错与回测建议 | 可逐项采纳的草稿、实际任务引用及用户确认记录 |

| 用户操作 | 拟议 HTTP 接口，统一前缀 `/api/v1` | 精确权限 |
| --- | --- | --- |
| 查询数据质量 | `GET /market/snapshots/{id}` | `market.snapshots.read` |
| 解析标的与可用行情口径 | `GET /market/series` | `market.series.read` |
| 查询指定序列 K 线 | `GET /market/series/{seriesId}/bars` | `market.bars.read` |
| 查看授权范围内的订阅与最后连续窗口 | `GET /market/subscriptions` | `market.subscriptions.read` |
| 查询行情归档覆盖情况 | `GET /market/coverage` | `market.coverage.read` |
| 查看行情缺口与处理情况 | `GET /market/gaps` | `market.gaps.read` |
| 发起数据回补 | `POST /market/backfills` | `market.backfills.create` |
| 保存公式草稿、读取公式 | `POST /research/formulas`、`GET /research/formulas/{id}` | `research.formulas.create`、`research.formulas.read` |
| 校验和试算、发布公式版本 | `POST /research/formula-checks`、`POST /research/formulas/{id}/versions` | `research.formulas.validate`、`research.formula_versions.publish` |
| 校验导入公式、读取兼容报告 | `POST /research/formula-compatibility-checks`、`GET /research/formula-compatibility-checks/{id}` | `research.formula_compatibility.create`、`research.formula_compatibility.read` |
| 查阅模板、复制为个人草稿 | `GET /research/formula-templates`、`POST /research/formula-templates/{id}/copies` | `research.formula_templates.read`、`research.formula_templates.copy` |
| 查询函数、类型及获准数据字段 | `GET /research/formula-catalog` | `research.formula_catalog.read` |
| 保存评分版本、发起参数实验 | `POST /research/scores/{id}/versions`、`POST /research/parameter-experiments` | `research.score_versions.create`、`research.parameter_experiments.create` |
| 读取参数实验与比较报告 | `GET /research/parameter-experiments/{id}` | `research.parameter_experiments.read` |
| 切换图形与脚本表示 | `POST /research/formula-conversions` | `research.formulas.convert` |
| 请求 AI 草稿或解释、采纳指定建议 | `POST /research/formula-assists`、`POST /research/formula-assists/{id}/acceptances` | `research.formula_assists.create`、`research.formula_assists.accept` |
| 发起选股、查询任务与结果 | `POST /research/screenings`、`GET /research/screenings/{id}` | `research.screenings.create`、`research.screenings.read` |
| 取消选股、导出结果 | `POST /research/screenings/{id}/cancellations`、`POST /research/screenings/{id}/exports` | `research.screenings.cancel`、`research.screenings.export` |
| 创建预警、查询预警历史 | `POST /research/alert-subscriptions`、`GET /research/alert-subscriptions/{id}/events` | `research.alert_subscriptions.create`、`research.alert_events.read` |
| 暂停、恢复、终止预警 | `POST /research/alert-subscriptions/{id}/pauses`、`POST /research/alert-subscriptions/{id}/resumptions`、`DELETE /research/alert-subscriptions/{id}` | `research.alert_subscriptions.pause`、`research.alert_subscriptions.resume`、`research.alert_subscriptions.delete` |
| 固化策略版本 | `POST /research/strategies/{id}/versions` | `research.strategy_versions.create` |
| 注册模型版本、查看训练证据 | `POST /research/models/{id}/versions`、`GET /research/training-runs/{id}` | `research.model_versions.create`、`research.training_runs.read` |
| 提交策略预算、复核预算 | `POST /trading/accounts/{id}/budgets`、`POST /trading/budgets/{id}/approvals` | `trading.budgets.create`、`trading.budgets.approve` |
| 查询组合目标、待交收明细 | `GET /trading/accounts/{id}/targets`、`GET /trading/accounts/{id}/settlements` | `trading.targets.read`、`trading.settlements.read` |
| 提交回测 | `POST /research/backtests` | `research.backtests.create` |
| 查看回测和明细 | `GET /research/backtests/{id}` | `research.backtests.read` |
| 导出回测文件 | `POST /research/backtests/{id}/exports` | `research.backtests.export` |
| 创建模拟部署 | `POST /trading/paper-deployments` | `trading.paper_deployments.create` |
| 查询通道能力、查看部署对照报告 | `GET /trading/gateways/{id}/capabilities`、`GET /trading/deployments/{id}/replay-comparisons` | `trading.gateway_capabilities.read`、`trading.replay_comparisons.read` |
| 提交实盘申请 | `POST /trading/live-deployments` | `trading.live_deployments.create` |
| 复核实盘版本 | `POST /trading/live-deployments/{id}/approvals` | `trading.live_deployments.approve` |
| 启用实盘 | `POST /trading/live-deployments/{id}/activations` | `trading.live_deployments.activate` |
| 人工委托预检、确认提交 | `POST /trading/order-previews`、`POST /trading/orders` | `trading.orders.preview`、`trading.orders.create` |
| 查询委托与成交 | `GET /trading/orders`、`GET /trading/fills` | `trading.orders.read`、`trading.fills.read` |
| 查询资金、持仓 | `GET /trading/accounts/{id}/balances`、`GET /trading/accounts/{id}/positions` | `trading.balances.read`、`trading.positions.read` |
| 创建、查询条件单 | `POST /trading/conditional-orders`、`GET /trading/conditional-orders/{id}` | `trading.conditional_orders.create`、`trading.conditional_orders.read` |
| 暂停、取消条件单 | `POST /trading/conditional-orders/{id}/pauses`、`POST /trading/conditional-orders/{id}/cancellations` | `trading.conditional_orders.pause`、`trading.conditional_orders.cancel` |
| 查看订单 | `GET /trading/orders/{id}` | `trading.orders.read` |
| 发起撤单 | `POST /trading/orders/{id}/cancellations` | `trading.orders.cancel` |
| 紧急暂停账户 | `POST /trading/accounts/{id}/pauses` | `trading.accounts.pause` |
| 申请恢复 | `POST /trading/accounts/{id}/resumption-requests` | `trading.accounts.request_resume` |
| 复核恢复 | `POST /trading/accounts/{id}/resumptions` | `trading.accounts.resume` |
| 查看差异 | `GET /trading/reconciliations/{id}` | `trading.reconciliations.read` |
| 提交调账、复核调账 | `POST /trading/adjustments`、`POST /trading/adjustments/{id}/approvals` | `trading.adjustments.create`、`trading.adjustments.approve` |
| 查阅交易分析报表 | `GET /trading/reports/{reportId}` | `trading.reports.read` |
| 导出指定版本报表 | `POST /trading/reports/{reportId}/exports` | `trading.reports.export` |

行情中心页面按授权范围展示有效订阅数、合并后的采集任务数、最后确认窗口、处理延迟和补数状态。策略部署通过内部 Contract 注册和释放订阅。前端看板只管理自身展示连接，关闭浏览器不会停掉在线策略。补数使用现有设计中的回补接口，操作前复核来源授权和日期范围。

选股请求绑定 `formulaVersionId`、`universeVersionId`、`interval`、`adjustment`、`parameters`、`snapshotId` 和 `asOfUtc`。区间回放另传起止时间，逐窗限制可见时点。长任务沿用本节的幂等键和异步受理约定。公式错误使用 ProblemDetails，附机器码、行列和函数名，例如 `formula.output_count_invalid`、`formula.future_data`、`formula.budget_exceeded`。未就绪属于标的计算结果，单独返回原因。

**选股请求示例。** 在第 4.7 节的合成样本上，将快线、慢线和量比乘数声明为公式参数，截止时点设在样本第 21 根日线发布后。示例使用虚构标识，租户、数据权属与运行身份由服务端解析。

```json
{
  "formulaVersionId": "01942f29-9000-7001-8000-000000000010",
  "universeVersionId": "01942f29-9000-7001-8000-000000000011",
  "interval": "1d",
  "adjustment": "raw",
  "parameters": { "fast": 5, "slow": 20, "volumeMultiple": "1.5" },
  "snapshotId": "01942f29-9000-7001-8000-000000000012",
  "asOfUtc": "2026-12-29T08:00:00Z"
}
```

请求被受理后按任务位置查询。上述三只样本应返回命中 1、未命中 1、未就绪 1。结果包含逐标的解释、实际窗口、输入修订和未就绪原因。保存的名单快照只表示指定时点。区间回测引用冻结的选股规则，不能用结束日名单替换各日候选池。

后续阶段按功能开放对应接口。跨市场请求显式绑定外部序列及对齐规则。评分任务绑定 `scoreVersionId` 和比较范围，结果返回排名基数与贡献明细。图形转换和 AI 采纳传入草稿修订号，版本冲突返回 `409` 并保留用户修改。生成、采纳、试算、执行回测、发布、订阅与导出分别校验，不为 AI 另建自动执行通道。

报表查询和导出由服务端校验租户、账户数据范围及行情许可，使用预定义查询模板。页面展示统计口径、币种、数据截止时间、批次版本和暂估或已核对状态。导出固定相同版本并复核权限。分析库超出时效预算时，展示上次已核对结果并标记延迟，或返回暂不可用，避免将大范围扫描转移到交易主库。

K 线请求用路径中的输入序列和目标周期解析唯一输出序列。若请求独立日线，明确指定日线来源，禁止静默改用分钟合成线。请求指定 `interval`、`fromUtc`、`toUtc`、`asOfUtc`、`snapshotId`、`adjustment`、`includePartial` 和分页上限。分钟用 `1m/5m/15m/30m/60m`，日历周期用 `1d/1w/1mo/1q/1y`。页面同时展示场所、产品、交易时段、计价资产、价格类型、来源、时间及质量状态。查询结果回传输出序列、实际使用的清单和规则版本，历史页按同一快照继续翻页。`includePartial` 仅允许用于展示，预览返回所属周期、实际覆盖截止时刻及未确认标记。正式策略和标准回放读取确认收盘线。服务端以回放时钟限制可见时间，禁止通过客户端参数读取未来数据。

#### 回测请求示例

```json
{
  "strategyVersionId": "01942f29-9000-7001-8000-000000000001",
  "snapshotId": "01942f29-9000-7001-8000-000000000002",
  "startTradingDate": "2024-01-02",
  "endTradingDate": "2024-12-31",
  "initialCash": "1000000.00",
  "currency": "CNY",
  "executionModel": "next_complete_minute_v1",
  "costModel": "synthetic_fee_v1",
  "seed": 42
}
```

策略版本引用固定股票池、参数、基准与日历。示例金额按十进制字符串传输。提交请求携带 `Idempotency-Key`，服务端按租户、调用方和操作限定键作用域。同键同内容返回已有任务位置，同键不同内容返回 `409`。长任务返回 `202 Accepted` 与 `Location`。查询返回排队、执行、取消中、已取消、失败或成功状态及可读的失败原因。

身份失效返回 `401`，缺权限返回 `403`，输入错误返回 `400`，版本冲突返回 `409`，关键依赖不可用返回 `503`。错误采用 ProblemDetails 与稳定机器码，如 `market.snapshot.incomplete`、`trading.account.paused`。HTTP 受理状态与券商最终状态独立显示。JSON 使用 System.Text.Json 源生成，客户端从 OpenAPI 生成类型，界面按 BCP 47 语言显示译文。

<a id="time-display"></a>

### 8.6 接口与用户显示时区

1. **时刻和日期分开传输。** 普通 API 以 ISO 8601 UTC 输出，如 `2026-07-13T20:00:00Z`。瞬间输入需携带 `Z` 或明确偏移并归一为 UTC，行情查询范围为 `[fromUtc, toUtc)`。交易日期传 `2026-07-13`，客户端按纯日期呈现，不经过浏览器的本地时间转换。
2. **紧凑协议显式声明单位。** 第 7.2.1 节的 `t` 使用 Unix 毫秒，仍保留原有序列标识契约。微秒、纳秒或任意超出客户端安全整数范围的时间戳，通过十进制字符串或支持精确整数的版本化二进制协议传输，禁止按数字位数猜单位。
3. **显示模式。** 分时图默认交易所当地时间，日线及更高周期显示交易日或归属周期。全球看板、订单和成交默认用户配置时区，同时可查交易所时间和所属交易日。日志默认 UTC。跨市场视图允许切换 UTC、用户时区或指定市场时区，夏令时重复时段同时显示偏移。授权范围内返回所用的时区与日历版本。
4. **切换时区只重绘标签。** 不改变行情序列、已确认 K 线、公式结果、决策时点和账务日期。若用户要求把 BTC 日线从 UTC 零点改到北京零点，必须显式切换序列并按新规则重算。北京时间 08:00 对应 UTC 零点，不能把这根日线直接重标成北京时间零点起算。

### 8.7 授权与审计

平台授权目录控制功能权限，Trading 复核账户范围、环境和有效授权，Market 复核数据使用权。租户来自可信上下文。列表、单条、导出、文件访问、缓存、Worker、事件与 SignalR 分组全部执行相同隔离。后台任务重建可信租户作用域，执行敏感动作前重新检查授权。撤权后使活动推送订阅失效。公式校验、试算、运行、订阅续期、推送及下载均复核公式与行情权限。订阅暂停或终止后不再产生新提醒，保留历史证据。恢复时重新核权并预热，不补发暂停期间的提醒。

机构策略部署和实盘部署的提交人与批准人分离，交易预算审批和正式调账均实行经办与复核分离。个人私有模拟按[第 8.7.3 节](#paper-authorization)单独判定。模型切换与回退复用部署审批，绑定模型、特征与预算版本。审批绑定精确版本、账户、有效期与参数摘要。实盘凭据由密钥管理设施按运行身份注入，日志和浏览器只显示脱敏标识。审计保存操作者、授权范围、前后版本、理由、时间、关联 ID 与结果。对需要即时撤权的导出，使用受鉴权的下载端点并在读取时重新检查权限。记录下载人和文件摘要。

<a id="user-system"></a>

#### 8.7.1 用户身份、工作空间与角色

**建议按三类自然人使用场景和一类机器身份管理。** 个人投资者、机构成员、平台工作人员分别在个人空间、机构空间和平台管理作用域内操作。游客是未登录状态。一个人可以同时是个人投资者和多家机构的成员，不能用一个互斥的 `UserType` 决定其全部权限。

| 使用场景 | 身份与入口 | 默认边界 |
| --- | --- | --- |
| 个人用户 | 注册后进入 `Personal` 工作空间，使用投资者 Web、桌面、APP 或轻量端 | 管理本人的自选、公式、回测、多个组合、模拟账户和预警。实盘逐账户授权 |
| 机构成员 | 接受邀请后进入对应 `Organization` 工作空间 | 按当前机构的成员状态、岗位、项目和账户范围授权。机构所有者也要单独申请账户操作权 |
| 平台工作人员 | 使用独立的 `Host` 管理作用域进入运营后台 | 平台管理权限不授予任意客户的资金、委托或券商凭据访问权。跨租户操作需明确授权并审计 |
| 机器身份 | 开放 API 应用、本地交易网关、内部 Worker 或合作方集成 | 为每个应用、设备或工作负载分配独立凭据与有效期。登记所属主体、作用域、用途、调用限额、轮换和吊销记录 |

**个人用户的五种产品定位。** 普通投资者从行情、自选和模板入门，专业投资者使用自定义公式、跨周期分析和预警，量化研究员进行因子实验与组合回测，策略开发者通过 SDK 和版本管理开展自动化研究，策略创作者可在后续阶段申请发布指标、公式或策略。用户可以同时具备多种需求。切换专业模式、开通 SDK、成为创作者均不自动获得交易权。

**工作空间示例。** 同一账号在个人空间拥有 Pro 套餐，在甲机构是研究员，在乙机构是基金经理。切换到甲后只能读取甲授权的研究资料，个人行情包和乙的账户权限不参与本次判断。退出甲机构后，甲的共享成果按归属与保留约定留存，个人空间及乙机构成员关系不受影响。

- **空间与租户。** 机构按独立业务租户隔离。个人空间优先评估一人一个轻量业务租户，共用物理数据库和许可允许共享的行情存储。个人空间仅初始化必要成员、默认权益及个人设置。规模化前测量开户、索引、授权缓存、任务调度和停用成本。若评估共享个人租户，需另证所有访问路径可实施用户级隔离。
- **切换与撤权。** 仅允许切入服务端验证过的有效成员关系，从可信会话解析租户。切换时清空旧空间的账户选择与敏感缓存，退出旧推送组并丢弃迟到响应。切换界面不迁移后台任务，任务仍绑定创建它的空间及获准运行身份。成员停用、设备吊销或授权到期时，按依赖关系撤销相关访问并复核运行中的任务与部署。
- **机器委托。** 用户委托应用时，应用可用范围取用户当前授权与应用获批范围的交集。只读 Python 应用即使由交易员创建也不能报单。内部服务按第 2 节分配运行身份，策略执行另绑定已批准部署与账户，设备证书不能代替账户授权。

| 作用域 | 建议角色模板 | 职责和互斥约束 |
| --- | --- | --- |
| 机构治理 | 机构所有者、机构管理员 | 管成员、组织、套餐和席位。转移所有权须保留有效管理者，不自动转移券商账户权限 |
| 投资与研究 | 投资总监、基金经理、量化研究员、策略开发人员 | 研究和开发负责创建与验证，投资管理按范围审核组合与预算。本人不能批准自己提交的部署 |
| 交易与风控 | 交易员、风控人员 | 交易员仅操作已授权账户。限额审批、紧急暂停、恢复、人工报单与撤单分别授权 |
| 财务与监督 | 财务人员、审计人员、观察员 | 财务经办与调账复核分离。审计及获准报告查询默认为只读，导出另核 |
| 平台运营 | 平台超级管理员、运营管理员、用户管理员、客服 | 分管基础配置、会员套餐、用户服务和脱敏工单。超级管理员仍受会话、作用域、审计和最后一名管理员保护 |
| 平台数据与审核 | 行情数据管理员、财务数据管理员、行情授权管理员、策略审核人员 | 分管数据采集与修订、公司资料、合同授权、公开内容审核。审核通过不能替代实盘准入 |
| 平台安全与结算 | 交易风控人员、财务结算人员、系统运维人员、安全审计人员 | 分管风险处置、平台收入与退款、系统可用性和审计。平台收支与客户交易账分开，运维权限不能修改客户资产 |

机构策略建议依次经过研究、历史回测、模拟验证、投资审核、风控复核和部署批准，再由获准运行身份执行。复用 Workflow 记录审批过程，Trading 校验批准对象与实际部署是否一致。允许一人兼任相容岗位，同一业务的经办与复核按实际操作者判定，不能通过切换角色自批。

<a id="membership"></a>

#### 8.7.2 会员、行情包与计算配额

**个人建议 Free、Plus、Pro、Quant 四档，机构建议 Team、Enterprise、Custom 三档。** 套餐绑定当前工作空间。个人套餐围绕选股、预警和研究资源分档。机构按席位、共享项目、计算池、管理能力和服务约定配置。允许基础订阅叠加已获准的行情包及资源扩展包，记录各项来源和有效期。重叠权益按产品定义去重或累计，同一订阅续费通知不得重复增加配额。

下表是用于成本测算与体验验证的初始建议，尚未定价或承诺容量。权益只在对应功能已上线、数据已授权、资源足够的范围内生效。首期让免费用户也能走通模板修改、公式试算、选股解释、有限历史验证和预警订阅。

| 个人权益 | Free 免费版 | Plus 高级版 | Pro 专业版 | Quant 量化版 |
| --- | ---: | ---: | ---: | ---: |
| 自选标的数 | 50 | 300 | 2,000 | 10,000 |
| 自选分组数 | 3 | 20 | 100 | 500 |
| 自定义公式数 | 3 | 30 | 200 | 1,000 |
| 有效预警数 | 3 | 30 | 200 | 1,000 |
| 每日回测次数 | 3 | 20 | 100 | 500 |
| 并发回测任务数 | 1 | 2 | 5 | 10 |
| 同时运行的模拟策略数 | 1 | 3 | 10 | 50 |
| 手工模拟盈亏组合数 | 5 | 20 | 100 | 500 |
| 权重模拟组合数 | 3 | 10 | 50 | 200 |
| 独立模拟交易账户数 | 1 | 3 | 10 | 50 |
| 每组合持仓标的数 | 30 | 100 | 500 | 2,000 |
| 同时对比组合数 | 2 | 5 | 10 | 30 |
| 收益归因 | 基础盈亏 | 基础归因 | 高级归因 | 高级归因 |
| 跨市场组合 | 基础折算 | 支持 | 支持 | 支持 |
| 分钟净值历史 | — | 7 天 | 30 天 | 180 天 |
| 基础行情、公司资料、内置公式 | 开放 | 开放 | 开放 | 开放 |
| 高级指标、财务分析、历史选股 | 有限 | 标准 | 扩展 | 扩展 |
| 多因子评分 | 未含 | 部分 | 包含 | 包含 |
| AI 公式生成 | 体验 | 限额 | 扩展额度 | 高额度 |
| Python 与 C# SDK | 未含 | 未含 | 可申请 | 包含研究入口 |
| 隔离 Notebook | 未含 | 未含 | 可选 | 包含研究入口 |
| 自动交易 | 未含 | 未含 | 可申请 | 可申请 |

**组合额度为试算值。** 按工作空间计量。未申请初始化的草稿不占运行额度，另限草稿数。申请初始化时预占，运行、暂停及关闭处理中继续计数。手工两种模式共用手工组合额度。公式和策略按底层模式计量，真实规则的权重组合同时占用权重组合与独立模拟交易账户名额，简易权重仅占权重组合名额。自动调仓另计运行并发，停止领取并核清在途任务后释放，恢复前重新申请。已归档组合释放组合名额，独立模拟账户仅在 Trading 确认关闭后释放账户名额。详见[组合生命周期](#portfolio-lifecycle)。降级时限制超额新建和扩仓，保留查询、减仓、撤单和归档能力，不强平、不重置历史。分钟历史窗口只适用于已采样且获准保留的序列。

**资源计量。** 明确每个配额的计量单位、所属空间、重置时区与周期。回测按逻辑任务 ID 幂等预占，系统重试沿用同一笔计量，终态释放并发占用。每日次数与并发槽分别结算。另限回测区间、标的数、参数组合、CPU、内存和临时盘，避免单个任务耗尽共享资源。降级后保留许可允许留存的已有成果，限制超额新增，明确提示受影响任务、预警和恢复条件。

<a id="usage-cost"></a>

**用量与成本分账。** 使用空间、产品、计量周期、业务键、单位及价格版本记录预占、实际用量、结算和释放。行情按标的、终端、用途、订阅时长、下载行数及流量核算。公式和预警记录扫描行数、节点更新量和活跃时长。回测及寻优记录试验次数、CPU 秒、内存字节秒和临时盘，AI 记录模型和 Token，存储按字节时长、API 按请求与数据量计量。各模块持有本域原始记录，汇总只读。

同一任务重试保留每次真实资源成本，按公示政策对逻辑任务只扣一次用户额度。共享计算分别记录物理消耗和逻辑受益范围，不能把共享节点按订阅人数重复计入机器成本。取消、故障和超额分别结算，报表展示预算、实际成本和异常偏差。套餐、扩容包与积分兑换共用权益计量入口，资源购买不扩大行情许可或交易权限。

**行情权利按来源和用途单独核验。** 以下为拟议权益代码示例，用于配置产品范围。实际判定需关联数据商合同、场所、数据集、用户类别、使用地区、所属空间、受益主体、生效期及第 3.1.4 节的用途。产品权益码与第 8.5 节的接口操作权限分别管理。

| 行情包 | 权益代码示例 | 要单独核对的内容 |
| --- | --- | --- |
| A 股、港股 | `market.cn.realtime.l1`、`market.cn.realtime.l2`、`market.hk.realtime.l1`、`market.hk.realtime.l2` | 交易所覆盖、档位、终端数、展示与非展示权 |
| 美股、日股、印度、越南 | `market.us.realtime.sip`、`market.jp.realtime`、`market.in.realtime`、`market.vn.realtime` | 综合或单场所行情、延迟、板块和适用地区 |
| 黄金、虚拟币 | `market.gold.realtime`、`market.crypto.realtime` | 报价与成交、场所、合约、指数价和标记价 |
| 历史与基本面 | `market.history.minute`、`market.history.tick`、`market.fundamental.pit` | 历史起点、时点版本、回测、留存、批量下载与导出 |

例如 Pro 用户购买港股 LV2 展示包，可以在获准终端看盘口。若未获非展示计算权，则后台扫描不得使用这份盘口数据。若未获 API 再分发权，SDK 也不能把该数据转给第三方。套餐升级不能补足缺失的合同授权。

<a id="account-permissions"></a>

#### 8.7.3 交易能力与授权判定

**交易能力逐账户分配。** T0–T5 是面向用户的能力说明，授权按独立动作集合存储。禁止使用 `Level >= 3` 等级比较放行，也不能把套餐、角色或客户端类型当作交易授权。

| 能力 | 用户可以申请或使用的功能 | 服务端约束 |
| --- | --- | --- |
| T0 行情与研究 | 查询、选股、回测 | 仅检查对应数据与研究能力，不要求绑定券商账户 |
| T1 模拟交易 | 虚拟资金、模拟撮合及单独获准的自动模拟 | 仅能使用模拟环境，禁止发送到实盘 |
| T2 实盘只读 | 查询指定账户资产、持仓、委托与成交 | 逐项授权，无报撤权限 |
| T3 实盘人工交易 | 人工确认下单 | 核对订单要素、确认人、额度和风控，报单与撤单分开授权 |
| T4 条件交易 | 按指定条件、有效期和数量触发 | 绑定条件版本、账户和执行窗口，触发后重新检查准入 |
| T5 自动策略交易 | 运行已批准的策略部署 | 绑定账户、策略与参数版本、运行身份、通道、代次、预算、风控版本和有效期 |

同一用户可以在 A 股账户获准人工及自动交易，在港股账户只查持仓，在美股账户只做人工交易，另设 BTC 模拟账户。逐账户配置允许的市场、产品、标的、方向、单笔和单日金额、最大持仓、亏损阈值、执行策略及通道。账户切换后重新校验，不沿用上一账户的能力。

<a id="paper-authorization"></a>

**个人模拟与部署审批。** 个人私有试算和历史回测由本人发起。私有自动模拟要求 T1、独立的自动模拟权限 `portfolio.automations.create`和本人确认，记录策略或公式版本、参数、虚拟账户、运行期限及停止条件。平台检查数据用途、资源、安全限制及账户环境，仅允许在受限模拟环境运行。变更执行参数或账户须重新确认。个人确认不具备机构或实盘审批效力。

机构自动模拟按机构流程审批，提交人不能自批。公开公式、策略及组合另走内容审核。实盘独立检查准入、账户授权及风控，自动交易还需 T5 和有效部署批准。复制组合、领取体验权益、订阅内容或从个人空间切换到机构均不得继承执行授权。

**操作判定顺序。** 先校验身份、会话和当前工作空间。再按本次动作取下列六项中适用项的交集。缺失授权或无法核实时拒绝受影响的动作，记录具体原因。客户端可据此解释未开通的能力，最终决定由服务端作出。

| 检查项 | 负责判断的范围 |
| --- | --- |
| 角色与操作权限 | 谁可以在当前空间操作哪些资源，是否满足职责分离 |
| 套餐权益 | 功能是否已开放、是否在有效订阅范围 |
| 数据许可 | 输入、计算、展示、导出与结果用途是否逐项获准 |
| 资源配额 | 当前任务能否预占所需次数、并发与资源 |
| 交易账户授权 | 环境、账户、动作、运行身份与通道是否匹配 |
| 准入及风控 | 审批和版本是否有效，限额、数据新鲜度、发送权及暂停状态是否允许 |

**撤权与降级。** 调度、订阅续期、任务执行、文件下载和实际发单前复核相应授权。失效后关闭受影响的数据访问或新单能力，失效原因关联到具体授权及任务。已经发出的委托仍须核对，按独立有效的查单、撤单、风控和对账权限处理。不得因会员降级自动平仓或把未知委托当作已撤。恢复须重验审批、数据覆盖与执行代次，不能自动补发暂停期间的过期指令。

<a id="growth"></a>

### 8.8 用户推广、积分任务与兑换商城

**产品目标。** 用户申请推广链接，邀请新用户体验公式选股和回测，通过日常使用、学习与贡献获得积分，再兑换研究资源、礼品或实物商品。建议先开放个人空间的任务和虚拟兑换，邀请奖励按地区审批后启用，实物履约单独验收。本节为拟建方案，分值、门槛、时限、价格和预算均为可调整的试算参数。

**复用边界。** 以 [Full.NET 通用模块设计](../superpowers/specs/2026-12-30-saas-growth-points-mall.md)和[开发计划](../superpowers/plans/2026-12-30-saas-growth-points-mall.md)为共享实现依据。本节保留量化业务的有效行为、示例奖励、商品及验收要求。通用模块仍在规划中，不能由此推定能力已上线。

#### 8.8.1 推广申请、归属与奖励结算

1. **申请。** 个人用户从「我的 → 推广中心」查看资格、活动条款和奖励说明。建议注册满 7 天、已验证手机或邮箱、至少 3 个活跃日且账号状态正常。提交后自动核验，异常转人工审核。记录条款版本、审批人和原因。驳回可申诉或重新申请，生效后可以暂停、恢复或撤销。暂停时阻止新增绑定，已有待结算奖励逐笔复核。
2. **分享。** 审核通过后生成随机、不含用户或租户编号的推广码，支持复制链接、二维码、海报和按渠道生成子链接，例如 `/i/K8M3X7P2?c=blog`。服务端校验活动地区、有效期、推广资格及码状态。渠道参数仅用于统计，不得改变受益人或奖励。跨设备注册可输入同一邀请码，失效链接仍可进入普通注册。
3. **绑定。** 注册前 30 天内首个有效推广来源优先，注册时由用户确认。没有绑定的新用户可在注册后 24 小时内补填有效码。平台按统一新用户标识只接受一次归属，不能换绑、自邀、循环邀请、用老账号冒充新人或通过新建空间重复获奖。A 邀 B、B 邀 C，A 只参与 B 的直接邀请奖励。禁止入门费、多级返利及按下级消费计酬。
4. **核验。** 从注册时刻起观察 7 × 24 小时。受邀人须完成联系方式验证、在至少 3 个不同活动日真实使用产品，并完成一次有效公式选股或回测。点击和注册本身不给推广人发分。观察期内显示预计奖励，期满按已完成项目汇总结算一次。未达门槛给出原因，风险未决转待复核，记录申诉、复核及补发结果。
5. **限额。** 建议每名推广人按绑定日最多计入 10 名新人、每月 100 名。按活动时区划分日月，在确认有奖名额前由 Points 原子预占名额和最高奖励预算，结算释放差额，失效释放全部。超额时明确提示仅记录来源，不承诺积分。受邀人的普通新手任务独立结算。

| 观察期内的里程碑 | 推广人候选积分 | 新人任务积分 | 有效依据 |
| --- | ---: | ---: | --- |
| 打开链接 | 0 | 0 | 仅统计有效访问 |
| 首次注册 | 0 | 50 | 身份服务确认新账号 |
| 验证手机或邮箱 | 20 | 20 | 任一方式首次验证通过 |
| 首次添加自选 | 10 | 10 | 真实保存，删除重加不重复 |
| 首次公式选股 | 20 | 20 | 合法任务运行完成，零命中也可成立 |
| 首次有效回测 | 20 | 20 | 完成有效区间计算并生成报告，不考核收益 |
| 3 个活跃日 | 30 | 30 | 不同活动日发生交互登录或有效研究操作 |
| 全部完成 | **100** | **150** | 新人列含下节新手任务中的 120 分和活动专属的 30 分 |

**结算示例。** B 完成注册、验证、选股和 3 个活跃日，没有添加自选或回测。风控通过后 A 得 70 分，B 累计得 120 分，另计日常任务。B 已从新手任务领取的 90 分不重复发放。若只有注册和验证，A 得 0 分，B 保留已核准的新手积分。活动专属的 30 分按受邀新人的活跃条件单独判断，规则页分别列明双方条件。

**身份边界。** 推广资格是个人附加能力。推广码与 `fn_identity_registration_invitation`、`fn_identity_tenant_invitation` 分离，不能用于登录、绕过注册要求或加入机构。同租户方案只接受同产品、同计划的直接邀请。一人一租户时按第 8.8.5 节启用运营方计划，否则关闭跨租户绑定。禁止客户端指定收分账户、跨租户直查对方资料或将个人积分划给机构。机构活动、后台操作和机器调用默认不参与。

<a id="points-tasks"></a>

#### 8.8.2 积分获取、签到与等级

| 来源 | 建议奖励 | 发放条件和限制 |
| --- | --- | --- |
| 新手注册与设置 | 注册 50、验证联系方式 20、完成必要偏好设置 10、启用多因素认证 30 | 每人每项终身一次。无需提交额外个人资料，不因解绑再绑重复发放 |
| 首次使用研究工具 | 添加自选 10、创建分组 10、公式选股 20、保存有效自定义公式 30、有效回测 20 | 按服务端成功事实分别记一次，复制或重跑不重复 |
| 首次进阶体验 | 启动模拟策略 30、创建有效预警 20、完成入门课程 50 | 与前两行合计最多 **300 分**，不要求开通实盘 |
| 每日任务 | 首次交互登录 2、主动签到 3、公式选股 2、学习 3、完成指定研究任务 2 | 每项每天一次，合计最多 **12 分**。指定研究任务须与当日选股任务区分 |
| 连续签到 | 第 3、7、14、21、30 天额外奖励 5、20、30、50、100 | 每个完整周期额外 **205 分**，独立于每日上限 |
| 贡献与共创 | 有效缺陷 20–200、数据纠错 20–100、精选公式 50–200、指标 100–300、可复现实例或课程 100–500、功能试用反馈 30–200 | 审核通过后按贡献编号发放，重复内容合并，公开前核对授权和内容风险 |
| 个人软件订阅，可选 | Plus、Pro、Quant 每个实付服务月分别 100、200、300 | 仅对已支付、已履约且过观察期的合格订单发放。试用、赠送及积分兑换不再奖励，年付分月核算 |

- **统计日。** 活动发布时固定 IANA 时区 `TimeZoneId`，示例为 `Asia/Shanghai`。用服务端可信发生时刻换算 `ActivityDate`，有效期、入账及过期时刻存 UTC。设备改时区、跨市场切换和事件延迟不改变归属日。登录用认证成功事件，签到由用户主动提交，令牌刷新、断线重连、定时策略和脚本请求均不计入。
- **签到周期。** 连签满 30 天后下一天进入新奖励周期，保留历史最长连续天数。断签后从第 1 天起算。后续可引入补签卡，限定可补日期和次数，按原活动日去重并只补未发的里程碑差额。连续 30 天每天做满任务可得 12 × 30 + 205 = **565 分**。
- **叠加规则。** 首次任务可与当日任务叠加。推广与新手共用同一里程碑奖励键，活动换版不重置终身次数。不同奖励类别各有预算和上限，发布前展示可叠加项、适用地区、总名额及到期规则。禁止按真实开户、入金、成交量、佣金、收益或亏损发分。
- **成长值与勋章。** 可另设不可消费的 EXP，Lv1–Lv8 门槛试算为 0、500、2,000、5,000、10,000、30,000、80,000、200,000。按有效学习、研究和贡献积累，兑换不降级。勋章可标记首次回测、连续学习或优质贡献，等级不改变会员、数据许可及交易授权。

<a id="points-ledger"></a>

#### 8.8.3 积分账户、批次与冲正

每名受益人在每个获准的产品积分计划内有一个钱包，切换工作空间不会迁移或复制余额。使用 `BIGINT` 和 C# `long` 记录整数分，校验上下界。积分只供本人兑换，不开放购买、转赠、提现、抵押、兑换证券或代币。积分、成长值、软件付费订单和交易资金分别核算。

| 操作 | 账户变化 | 并发与追溯要求 |
| --- | --- | --- |
| 待审核与发放 | 已受理待审金额计待生效，核准后转可用，驳回撤销待生效 | 预计金额只展示。业务奖励键唯一，保存依据、规则快照、预算占用及生效时间 |
| 冻结 | 可用减少，冻结等额增加 | 校验可用余额及未过期批次，以兑换单号唯一预占，保存每个批次分摊 |
| 确认兑换 | 冻结减少，累计消费增加 | 同一预占只能确认一次，不能再次扣可用余额 |
| 解冻或退回 | 未扣分释放冻结，已扣分按退款明细退回 | 关联原始分摊，已退数量和分值不能超过已兑换数量和分值 |
| 到期 | 到期可用余额减少，累计过期增加 | 仅处理未消费部分，按批次幂等。冻结部分保留至履约结论确定 |
| 冲正与调账 | 追加反向或更正流水，保留原记录 | 原发放单、原因、经办人、复核人和工单可追溯，禁止直接改余额或删除历史 |

**批次扣减。** 普通积分建议自生效起 365 天有效，活动可指定截止时刻、自然年到期或长期有效。到期前 30、7、1 天按通知偏好提醒。兑换时按最早到期优先，同期限按入账时间和批次 ID 排序，长期有效批次最后扣。依次有 500、300、1,000 分时，兑换 600 分占用前两批的 500 和 100 分，剩余可用 1,200 分。过期任务即使延迟，冻结时也必须排除已过期可用分。

**退款与追偿。** 退回沿用原批次期限，到期后解冻或退回的部分同步记过期，如因平台故障需要延期，按公示政策另发有期限的补偿批次。订阅部分退款按原奖励乘以累计退款占实付金额的比例向下取整，减去此前已冲正分值，全部退款时冲尽原奖励。按原批次区分未使用、已过期、在途和已消费部分，已过期部分不得再次追偿，冻结部分先核查履约。违规奖励 1,000 分中 800 已消费、200 仍可用时，扣回 200，另记待追偿 800 并复核，按已公示规则抵扣后续奖励，余额不得为负，禁止从客户资金账户扣款。

**落账与对账。** Points 在本地事务内校验版本、业务去重键和预算，更新账户快照、批次、分摊、仅追加流水及 Outbox。分别记录待生效、可用、冻结的变动和累计获得、消费、过期、退回、冲正数据。每日按账户从流水重放，核对可用与冻结的批次合计、未结预占、预算、兑换单及履约结果。发现差异时暂停受影响账户的兑换，保留证据，复核后以更正流水修复。

<a id="points-mall"></a>

#### 8.8.4 积分商城、发货与售后

| 商品类别 | 示例与所需积分 | 上架前的约束 |
| --- | --- | --- |
| 研究额度 | AI 调用 10 次或额外回测 20 次，各 100 分。自选增加 100 个 30 天 150 分，预警增加 10 个 30 天 200 分 | 先验证相应功能已开放，再校验并发、资源成本、使用期限及叠加上限 |
| 组合扩展 | 候选权益包括额外模拟组合、收益归因试用、自动模拟调仓体验及延长分钟净值留存 | 到期按降级规则处理，不能兑换实盘交易权限或绕过行情许可 |
| 会员体验 | Plus 7 天 300 分、Pro 7 天 600 分、Plus 30 天 1,200 分、Pro 30 天 2,500 分、Quant 30 天 5,000 分 | 同档按规则顺延，已有高档时阻止低档覆盖。展示生效、到期及降级影响，不自动续费 |
| 学习与工具 | 课程 800 分、限时 Notebook 资源包 3,000 分、补签卡 50 分，后续可上架主题、优惠券及兑换码 | 标明课时、算力与有效期，防止赠品循环获分。兑换码加密保存并限制查看 |
| 实物礼品 | 鼠标垫 1,000 分、笔记本 1,200 分、杯子 2,000 分、书籍 2,500 分 | 维护 SKU、可售库存、限购、配送范围、运费承担、发货时限及售后规则 |
| 高价值商品 | 鼠标 4,000 分、键盘 8,000 分、行情显示屏 15,000 分、显示器 30,000 分 | 复核成本、采购、税费、风控与质保。硬件不附带未经许可的行情服务 |

**下单前。** 显示商品规格、积分单价、数量、总分、可用余额、配送或权益期限、限购和退换条件。服务端重算价格及资格，变价要求重新确认。虚拟权益按第 8.7 节复核，不能通过兑换取得额外行情分发权、券商连接权或实盘权限。首批仅做纯积分订单。

1. **建单并预占。** Mall 通过受控契约在商城作用域内按可信个人归属和请求幂等键创建待处理订单，固化 SKU、数量、价格、权益版本和退换政策，在本地事务中条件扣减可售库存、登记库存预占和 Outbox。相同键不同参数拒绝。Points 按订单号预占积分，明确失败时 Mall 释放库存，未成功冻结前禁止履约。
2. **虚拟商品。** 按兑换明细号请求权益所属模块幂等发放，记录权益来源、数量、起止时间和履约回执。确认成功后结算冻结积分并核销库存。权益已发而扣分回执丢失时保留冻结并查证，禁止重复发放。
3. **实物商品。** 仅在下单时采集必要收件信息，加密保存订单地址快照。审核并确认可供货后先结算积分，确认扣分成功再出库。按包裹跟踪发货、物流、签收和异常。未发货取消须确认拦截，发货后按退货、验收、质检和可售条件决定退分及回库。
4. **结果未知。** 权益、扣分、出库等请求超时进入 `Verifying`，用原业务键查单并核对回执。只有确认未履约且后续无法再履约时才释放预占或退分。延迟成功回调、重复通知和任务重跑必须收敛至同一结果。无法查明时转人工处理，禁止仅凭超时自动解冻。
5. **售后。** 按明细记录申请、证据、批准数量、实际退分和库存处置。虚拟权益先核查是否已用、能否撤销，确认撤销后按公示政策退分。实物按实际可退数量分次处理。每次售后使用独立业务键，累计退款不能超过原单。

<a id="growth-model"></a>

#### 8.8.5 数据归属、客户端与运营

通用模块维护活动、预算、钱包、SKU、库存、订单及履约状态，量化模块只提供可核验的产品行为和权益交付回执。账户和唯一键沿用通用规格第 1.1、7.1 节，不另建同名表。

| 部署模式 | 归属与访问 | 开放条件 |
| --- | --- | --- |
| 同租户多用户 | 同一运营租户、产品和积分计划内按受益人独立记账。产品首次行为单独去重 | 对应通用批次和量化场景均通过。不同租户不能凭推广码建立归属 |
| 一人一个轻量租户 | 运营方在单独计划内统一管理活动、预算、钱包和商城。经授权的参与者映射连接个人身份与运营计划，业务空间仅提交必要凭证 | 依赖通用计划 P07 及 Q217–Q218。未验收时不开放跨租户推广、集中发奖或集中兑换，不授予运营方成员资格 |

运营方核实映射及授权后分别生成受益人凭证。退出、撤权和重入不重发首次奖励。未决订单和申诉按受限流程处理。量化用户只能查看本人的计划余额、订单和脱敏邀请结果。

**协作方式。** 身份、研究、学习和订阅模块提供可信完成事实，Growth 判断资格，Points 独占预算及账本写入，Mall 编排订单。软件付款及退款复用 Payments，会员需接入经验证的 Tenancy 权益交付与撤销契约。需要可靠推进的业务事件用本地事务 Outbox 和消费端 Inbox 去重，业务键独立防止同一事实换事件 ID 后重发。计划内预算先预占，再按唯一凭证记入所属计划的受益人钱包，确认后核销，结果未知时保留占用并核查。跨模块不写对方表、不共享事务。当前已验收的主库保存权威状态，FusionCache 与 Redis 只加速目录和展示，ClickHouse 接收脱敏分析投影，商品图和授权海报存对象存储。

| 入口 | 主要功能 | 可见与操作范围 |
| --- | --- | --- |
| 投资者 Web、APP、桌面和轻量端 | 推广申请与分享、邀请进度、任务中心、签到日历、积分明细、到期提醒、商城、订单物流、售后及申诉 | 各端共用服务端结果。推广人只见渠道、脱敏进度、人数与奖励，不得查看对方联系方式、公式、持仓或资产 |
| Vue 运营后台 | 推广审核、活动规则试算与发布、预算预警、风险审核、商品和库存、发货、退款、对账、客服工单 | 分开授权活动发布、调账、地址查看、发货和退款。预算、调账和高价值异常订单通过 Workflow 经办复核，审计规则版本和处理结果 |
| Worker 与报表 | 延迟结算、批次过期、通知、未决订单核查、每日对账及活动复盘 | 重试沿用业务键。按活动、渠道、地区和周期统计，避免在日志、指标标签和分析库中暴露地址、联系方式或完整推广码 |

#### 8.8.6 成本、异常处置与上线条件

- **预算试算。** 假设日活 10 万人，每人每天领满 12 分，30 天最多发 3,600 万日常分。按每个已兑积分平均履约成本 0.01 元估算，该批积分最终兑换 20% 约需 7.2 万元，30% 约需 10.8 万元。这是内部成本假设，不提供现金兑换。若所有人连续签到 30 天，还需另计 2,050 万奖励分。新手、邀请、贡献、订阅、物流和售后分别测算，按真实商品组合校正。
- **额度与监控。** 可先试算日常任务每天 150 万分、推广人奖励每月 500 万分，分别设置活动总额、个人上限和预警线。发布前核算最坏成本，明确预算耗尽时的展示和停止条件，已预占承诺继续处理。监控访问、注册、有效激活、7 日及 30 日留存、每名有效新客成本、发放与核销率、未兑余额、过期率、拒付申诉、未决履约时长及库存差异。获客成本按同期归属的新客实际奖励成本与渠道费用合计除以去重有效新客数，零分母显示暂无数据。
- **异常处置。** 识别自邀、多账号互刷、批量设备、异常短时任务和集中收货。共享网络或同一地址只作为复核信号，不能单独判罚。依次采取限速、二次验证、延迟结算、人工复核和申诉。允许分别暂停新增推广、发奖及兑换，保留已承诺事项核查、退款、对账和申诉路径，不能影响交易风控和账户处置。
- **地区与合规。** 中国内地上线前结合[《禁止传销条例》](https://xzfg.moj.gov.cn/front/law/detail?LawID=148)审查按人计奖及利益关系，直接邀请也须评估。依据[《规范促销行为暂行规定》](https://www.samr.gov.cn/zw/zfxxgk/fdzdgknr/fgs/art/2023/art_cae53a080be2401e8f91c6d6291539f8.html)核对积分兑换范围、有效期、条件及第三方履约告知。按[《个人信息保护法》](https://www.samr.gov.cn/zw/zfxxgk/fdzdgknr/bgt/art/2023/art_f374e8245320413181742e6d1baf4366.html)核对归属跟踪、反作弊、收件信息的处理依据、最小范围、保留期限和删除流程。涉及金融机构或受托推广金融产品时，另按[《金融产品网络营销管理办法》](https://www.cac.gov.cn/2026-04/24/c_1778769008779432.htm)核验适用范围与资格。推广素材限获批的软件功能，禁用收益承诺、荐股拉新及交易返佣。其他地区分别评估，未通过的活动保持关闭。

<a id="ops"></a>

## 9. 部署、容量、监控与恢复

### 9.1 部署拓扑

开发环境复用 AppHost 编排，以外部 PostgreSQL 连接、Redis、测试对象存储和确定性的模拟券商构成最小环境。开发数据使用合成行情与虚拟账户。生产参考 Kubernetes 与 Helm，按 API、采集、研究、交易、对账划分运行配置，迁移使用独立 Job。第三方通道依赖特定操作系统时，将对应 Worker 安排到兼容、隔离的执行环境。 影子验证单独部署只读身份与网络策略，研究计算和交易发送不得共享进程，按第 1.6.3 节隔离故障。

以 OceanBase 通过准入为前提，商业部署将 OceanBase 与 ClickHouse 分配到独立的计算、存储和连接资源。OceanBase 采用 MySQL 模式专用业务租户，按故障域分布 OBServer 副本。经 ODP 接入时分别验证客户端到代理、代理到后端的身份校验、重连和租户路由。实盘前演练账号隔离、证书轮换、节点下线和重新加入。

**时间环境。** 服务器、容器及应用数据库会话统一 UTC，宿主机使用 NTP 或 Chrony 同步。启动时检查 [TimeZoneInfo 对 IANA 的支持](https://learn.microsoft.com/en-us/dotnet/api/system.timezoneinfo.findsystemtimezonebyid?view=net-11.0)、ICU、时区数据及各市场已发布日历。Windows、Linux 和容器对照第 3.2.1 节样例，缺少规则禁止回退到服务器本地时区。优先使用 .NET 内置时间类型与已冻结的 UTC 时段，需独立加载历史时区库时再评估 NodaTime。超时、性能耗时和重试间隔用单调计时，业务时刻用 UTC。

ClickHouse 为行情写入、交互查询、报表刷新和历史重建分别设置并发、内存、超时与扫描预算。开盘时优先保证行情处理和时效敏感查询，限制大范围导出和重建。监测各类负载相互影响，必要时隔离到独立计算资源。

API 可横向扩展，研究 Worker 按队列等待时间和内存预算扩展。交易 Worker 按账户分配所有权，备用实例先运行只读检查。数据库为交易预留连接预算，回测元数据更新限频。数据库、对象存储或券商短时不可用时，限制重连并加随机退避，队列达到上限后暂停新任务或新单，持续记录缺口。

### 9.2 容量估算与采购依据

先计算沪深 A 股子集。按 5,000 只证券、每年 250 个交易日、每天每只 240 条分钟记录、每行压缩后 40 至 100 字节估算。实际用样本文件的总字节除以行数替换假设。

| 项目 | 算式 | 估计结果 |
| --- | --- | ---: |
| 全市场日线一年 | 5,000 × 250 | 125 万行 |
| 全市场分钟线一天 | 5,000 × 240 | 120 万行 |
| 分钟线一年 | 120 万 × 250 | 3 亿行 |
| 分钟线十年 | 3 亿 × 10 | 30 亿行 |
| 十年分钟线标准化文件 | 30 亿 × 40 至 100 字节 | 120 至 300 GB，十进制 |
| 试算研究内存 | 4 个并发任务 × 每任务 4 GiB | 16 GiB 任务预算，另计进程、缓存和系统开销 |

采购总量还要分别计入原始文件、历史修订、因子、临时文件、运行产物、备份和冗余。逐笔与盘口数据另取峰值交易日样本，以实际消息数和字节数估算。若行情源在分钟结束时一批推送 5,000 条，接收端必须按实测突发窗口验证处理能力，日均吞吐不足以确定队列容量。

分钟采集的每轮请求数按各授权域和来源分别计算，按供应商可合并的产品与接口分别分组，取该组去重采集键数量除以单批上限并向上取整，再对各组求和。若 5,000 只股票需在 2 秒内取齐，单股票接口的理论平均需求为每秒 2,500 次请求，单批 100 只时为每秒 25 次。另测上游发布时间、限额、网络时延和失败重试。下游按每窗实际投递的策略实例数估算队列和计算资源。

**试验配置**可从 8 vCPU、32 GiB 内存、带本地临时 SSD 的研究节点开始，分别跑单任务与 4 任务竞争。固定一年和十年快照，比较单证券长区间、全市场单日、全市场滚动因子、回测写结果这四类查询。记录机器、文件布局、冷暖缓存、扫描量、峰值内存、临时盘、P50/P95 和失败率。增加并发时同步测交易链路 P99，发现互相挤占时先分离资源。

<a id="capacity"></a>

#### 多市场分钟线的容量预算

以下按独立行情序列计数，股票数量、交易日和每日窗口均为容量假设。采用固定常规日模板估算，真实历史需逐日应用日历、上市区间、短交易日和数据缺口。美股只计核心时段，日股按现行常规日模板，黄金期货假设每日同时维护 12 个合约，BTC 假设维护两条现货序列。

| 行情范围 | 序列数 | 年计天数 | 每天分钟数 | 年行数 |
| --- | ---: | ---: | ---: | ---: |
| 沪深 A 股 | 5,000 | 250 | 240 | 300,000,000 |
| 美股 | 6,000 | 252 | 390 | 589,680,000 |
| 日股 | 3,500 | 245 | 330 | 282,975,000 |
| XAU/USD 单一报价流 | 1 | 260 | 1,380 | 358,800 |
| GC 黄金期货 | 12 | 250 | 1,380 | 4,140,000 |
| BTC 现货 | 2 | 365 | 1,440 | 1,051,200 |
| **合计** | | | | **1,178,205,000** |

按上述规模持续十年，约 **117.82 亿行**。沿用每行压缩后 40 至 100 字节的试算范围，十年基础分钟线单份约 **471 至 1,178 GB**。每个市场按实际样本独立测量字节数，ClickHouse 与 Parquet 各测一次。以下给出比较选型的数量级，单位为十进制 GB。

| 容量项目 | 估算方法 | 试算空间 |
| --- | --- | ---: |
| 十年 Parquet 分钟归档 | 全部基础分钟线一份 | 471.3 至 1,178.2 GB |
| 近一年 ClickHouse 分钟热集 | 一份，再按副本数乘算 | 47.1 至 117.8 GB |
| 可选近一年 5 分钟线 | 假设全部窗口完整且每行压缩大小相同，约为一分钟行数的五分之一 | 9.4 至 23.6 GB |
| 十年日线 | 每活跃序列每天一行，共约 3,623 万行，按单份试算 | 1.45 至 3.62 GB |

**若将常见分钟周期全部保存。** 为便于比较，先按基础行数除以周期长度估算，暂不计时段尾线和额外修订。单份十年 5、15、30、60 分钟线分别约为 94.3–235.6、31.4–78.5、15.7–39.3、7.9–19.6 GB。四套合计约 149.2–373.1 GB，较基础分钟线另增约 31.7%。未计复权副本、指标列及索引。第 7.3 节先测热门区间的原因在于此。

若只订阅上述三地股票，已占示例分钟行数的 99% 以上。优先优化股票全市场扫描和盘前盘后覆盖。额外接入美股 6,000 只股票每天 60 分钟的行情，按 252 日估算，每年另增 9,072 万行。BTC 若扩展至多交易场所、多交易对，按独立序列累加。Tick 和盘口用实测事件率、深度、快照间隔与压缩字节另算。

**港股、印度与越南的增量情景。** 下表仅为容量敏感性试算，按每年 245 个交易日假设。标的数和分钟数是预算输入，不代表实际上市数量或交易时段。印度双场所分别计序列。采购后按逐日有效名册、实际交易日历和缺失窗口替换假设。

| 新增股票范围 | 假设活跃序列 | 假设分钟/日 | 新增分钟行/年 |
| --- | ---: | ---: | ---: |
| 港股 | 2,500 | 330 | 202,125,000 |
| 印度 NSE、BSE 合计 | 3,000 | 375 | 275,625,000 |
| 越南 HOSE、HNX、UPCoM 合计 | 1,500 | 255 | 93,712,500 |
| **增量合计** | **7,000** | | **571,462,500** |

沿用每行 40–100 字节，新增十年单份归档约 228.6–571.5 GB。与上表原基准相加，十年约 174.97 亿行，约 699.9–1,749.7 GB。未计北交所、上金所、额外币种及合约、原始文件、修订、财报和冗余副本。

**原六类行情存储预算示例。** 十年分钟和日线各保留一份 Parquet，ClickHouse 保存两份近一年分钟线、两份近一年 5 分钟线和两份全量日线。按未舍入行数计算，合计约 **589 至 1,472 GB**。若首期只用 Parquet，两类基础线合计约 **473 至 1,182 GB**。试算对两种引擎使用了相同的每行字节范围，采购前按引擎分别抽样替换。

**派生数据增量预算。** 假设为全部 117.8205 亿根分钟线各保存 50 个 8 字节指标值，仅数值部分未压缩就需 `11,782,050,000 × 50 × 8 = 4,712,820,000,000` 字节，约 4.71 TB。该值未计键、版本和副本，也不能直接与前述压缩容量比较。按实际命中的序列、热区窗口和指标组合抽样测算，分别记录压缩后字节、重建峰值和查询收益。

交易报表另算明细、物化汇总、索引和重建空间。每类表按日增行数 × 保留天数 × 实测压缩后每行字节 × 副本数估算。订单按状态变更次数计行，凭证按实际分录条数计行。评估修订批次新旧版本并存和故障重放的峰值占用。

预算还需计入供应商原件、修订、额外冗余、对象版本、投影、日志、备份、临时合并及重建空间。数据转冷前，先验证归档摘要、重读结果、授权和依赖清单，再回收可重建的在线分区。

<a id="bar-compression-test"></a>

#### 分钟行情压缩实验与容量目标

**实测结论。** 在 1,000 根真实 BTC 分钟线上，完整字段改为短键后，JSON 原始体积减少 21.3%，整批压缩后减少 2.4%。按样本精度选择整数宽度并对时间与价格做一阶差分后，压缩体积比已压缩的完整 JSON 小 40.2%。仅把所有值转换成 Int64 分列反而更大，因此选型要连同列宽、排序、数据分布和查询代价一起验证。

两组实验均在 Node.js 24.20.0 内存中使用 ZSTD 等级 3。JSON 批量压成一个数据块，二进制按列分别压缩后求和。下表数字为字节，原始和压缩均按整批计，每根为压缩后总量除以行数。

**样本 A** 取第 3.1.5 节的 Binance BTCUSDT 现货，2025-01-01 00:00 至 16:39 UTC，共 1,000 根一分钟线。每根包含毫秒时间戳、开高低收和成交量。JSON 批次用数组封装，价格和数量用去除小数末尾冗余零的字符串。整数对照保留 64 位时间戳，全 Int64 组价格及量均按八位小数缩放。适配组在该样本中用 32 位整数表示两位价格、五位数量，逐值核对可无损还原。该宽度不能直接套用于全历史或其他交易对。

| 格式 | 原始 B | 压缩 B | B/根 |
| --- | ---: | ---: | ---: |
| 完整字段 JSON | 117,568 | 22,258 | 22.26 |
| 短键 JSON | 92,568 | 21,733 | 21.73 |
| 按位置排列的 JSON 数组 | 68,568 | 18,852 | 18.85 |
| 全 Int64 分列 | 48,000 | 23,811 | 23.81 |
| 按精度适配整数分列 | 28,000 | 16,861 | 16.86 |
| 适配整数分列，时间与价格差分 | 28,000 | 13,321 | 13.32 |

**样本 B** 为固定种子 123456 生成的 100 条合成序列，每条 1,000 根连续分钟线，共 10 万根。按序列、时间排序，比样本 A 多一个整数序列键。时间戳用 Int64，其余值为 Int32。JSON 数值为整数，每行一条记录，含换行符。连续性和数值分布均与真实市场不同，仅比较同一组内的编码。

| 格式 | 原始 B | 压缩 B | B/根 |
| --- | ---: | ---: | ---: |
| 完整字段 JSON | 11,303,031 | 1,732,407 | 17.32 |
| 短键 JSON | 8,103,031 | 1,660,383 | 16.60 |
| 按位置排列的 JSON 数组 | 5,303,031 | 1,501,451 | 15.01 |
| 整数分列 | 3,200,000 | 869,303 | 8.69 |
| 整数分列，时间与价格差分 | 3,200,000 | 660,813 | 6.61 |

**容量敏感性。** 两组均未计完整修订、授权与质量字段、文件元数据、索引和副本，也没有测量数据库查询时延。以下按扩展情景 17,496,675,000 根乘以目标字节数，以十进制 GB 表示单份体积。各行对应不同字段集合，不叠加。

| 待验证目标 | 压缩后 B/根 | 十年单份 GB |
| --- | ---: | ---: |
| 精简时间与 OHLCV | 10–20 | 175–350 |
| 完整基础分钟行情 | 20–40 | 350–700 |
| 较多审计与修订字段 | 40–80 | 700–1,400 |

**采购仍采用原 40–100 B/根的试算范围。** 第 7.2 节的候选编码需用授权的多市场数据分别写入 ClickHouse 和 Parquet。固定相同快照、字段、修订和排序，在同一硬件上分冷缓存、热缓存测试近期单标的、全市场截面及跨年回测。记录实际文件和索引大小、扫描字节、CPU、吞吐、P50、P95、P99、写入与合并峰值。只有读回数据一致且满足预先约定的延迟、写入和恢复预算，才替换该市场的估算值。当前仍为 `Capacity-not-verified`。

<a id="calculation-benchmark"></a>

#### 实时计算容量与候选库对照

以下为合成压力场景，单独验证计算层，不改变前述六类行情的历史存储预算。假设 15,000 条基础序列，每条维护 10 个周期，每周期有 30 个不同指标实例。全部订阅时有 15 万份周期状态和 450 万份指标状态。若平均每份指标状态占 256 字节，仅指标状态约 1.152 GB，另测窗口数组、队列、依赖关系与运行时开销。

| 场景 | 输入和测量边界 | 验证重点 |
| --- | --- | --- |
| 分钟收盘突发 | 15,000 条序列同时送达，按实际到期周期提交。另测全部 450 万份指标各刷新一次的预览压力场景 | 全量刷新若每分钟一次，均摊 7.5 万次/秒。若要求 2 秒内完成该批，需平均 225 万次/秒。2 秒为待验证预算，不代表所有周期每分钟收盘 |
| 单序列与共享订阅 | 单次预览、单次正式更新各测一组，再比较 100 个相同订阅及 100 个不同参数订阅 | 记录状态更新次数、结果分发次数和队列等待。重复预览不改变下次收盘结果 |
| 批量与恢复 | 固定历史输入，分别测完整批量、逐条重放、历史更正和无可用检查点的冷启动 | 逐窗核对输出、就绪时点、交易阈值判定和恢复耗时，记录首处分歧 |

用 BenchmarkDotNet 在同一硬件、Release 配置和运行时比较自研基准、TA-Lib 与 QuanTAlib，必要时加入 Stock Indicators。统一输入顺序、预热、初值、公式、参数和输出精度。独立记录 CPU 指令集、并行度、预热轮次、持续时间、吞吐、P50/P95/P99、分配、峰值内存及错误率。端到端另测从接收行情至持久确认、指标发布和策略消费的延迟及积压恢复。数值和决策一致性通过后再比较速度。当前状态为 `Capacity-not-verified`。

<a id="rust-benchmark"></a>

#### C# 与 Rust 的对照实验及采用条件

**先确定值得优化的环节。** 在 8 个可充分利用的核心上，450 万次更新若要求 2 秒完成，理论上每次平均可用约 3.56 微秒 CPU 时间，尚未扣除调度、转换和分发。另设历史压力样本，按 15,000 条序列、每年 250 天、每天 240 根、10 年合成 90 亿根分钟线。每根更新 30 个指标对应 2,700 亿次逻辑更新。此为统一负载假设，真实市场用各自交易日历，不能直接推算采购容量。

| 对照组 | 实现 | 需要分清的成本 |
| --- | --- | --- |
| A、B | C# 标量增量基准、C# 连续数组与缓冲复用，适用处开启 SIMD | 分开测算法、数据布局、向量化和减少分配的收益 |
| C、D | C# TA-Lib、QuanTAlib | 对照初始化、预览、确认、批量和逐条更新 |
| E、F、G | Rust 同算法标量、Rust TA-Lib、Rust SIMD 与多核并行候选 | 同线程数对照，分别量化单核和并行收益 |
| H | .NET Worker 批量调用候选 Rust 动态库 | 包含数据准备、跨语言调用、复制、返回值校验、状态恢复与分发 |

1. **冻结条件。** 同一机器、相同核数和内存预算，记录运行时、编译器、依赖、优化参数与指令集。固定相同输入快照、公式计划、参数、缺值处理与输出。冷启动和充分预热分别多轮运行。微基准用于定位，采用决策对比最优且正确的 C# 路径与实际接入后的 H 组。
2. **分层负载。** 复用上面的收盘、预览、共享及恢复场景。按需追加 1 亿根历史线、1,000 个公式扫描 15,000 个标的、1,000 个重复订阅、1 万组参数搜索及十年回测。逐笔业务另测每秒 10 万和 100 万条输入的突发与持续积压。各项单独测试，保留原始规模和执行次数。
3. **先验结果。** 逐窗口核对预热长度、缺值、数值误差、复权修订、盘中预览和重放状态。事前规定每个函数的绝对与相对误差。即使误差在范围内，若交叉信号、排名、命中集合、订单意图或回测成交出现非预期差异，仍须定位首处分歧并停止切换。
4. **再验性能。** 分开报告内核、批量调用和全链路的吞吐、P50/P95/P99/P99.9、CPU 时间、峰值内存、分配、GC 暂停、复制字节、错误率、积压与恢复时间。记录每亿根处理成本或每万次选股成本，计入原生依赖构建、部署、维护和故障处置成本。样本不足以估计尾延迟时注明未验证。

**理论收益示例。** 固定工作量，若计算占原串行总时间的比例为 `p`，内核加速倍数为 `s`，额外调用和复制时间占原总时间的比例为 `h`，则整体加速倍数为 `1 / (1 - p + p / s + h)`。下表假设 `h = 0`，其余耗时不变。并行重叠或排队明显时以实际关键路径为准。

| 计算占原总耗时 | 内核快 1.5 倍 | 内核快 2 倍 | 内核快 3 倍 | 内核快 5 倍 |
| --- | ---: | ---: | ---: | ---: |
| 10% | 1.03 倍 | 1.05 倍 | 1.07 倍 | 1.09 倍 |
| 30% | 1.11 倍 | 1.18 倍 | 1.25 倍 | 1.32 倍 |
| 50% | 1.20 倍 | 1.33 倍 | 1.50 倍 | 1.67 倍 |
| 80% | 1.36 倍 | 1.67 倍 | 2.14 倍 | 2.78 倍 |
| 95% | 1.46 倍 | 1.90 倍 | 2.73 倍 | 4.17 倍 |

例如选股耗时 10 秒，其中计算 3 秒。即使 Rust 将计算降至 1 秒，整次仍需 8 秒，耗时减少 20%。若额外转换耗时 0.5 秒，整次需 8.5 秒，耗时减少 15%。上述均为试算，尚无本项目双语言实测数据。

**建议采用门槛。** 以同一资源和质量约束下的目标任务端到端吞吐为准。提升不足 10% 时保留 C#，10% 至不足 30% 时先继续优化 C#，30% 至不足 100% 时核算节省的机器成本与维护投入，达到原吞吐 2 倍时优先试点，达到 3 倍时优先复评该计算模块的替换范围。若 C# 持续无法满足约定的关键 P99，而候选实现稳定达标，可独立按延迟收益评审。任何切换都须通过正确性、资源上限和回退验证。两者均满足要求时选总成本较低的方案。

#### SaaS 多用户容量场景

下表仅用于分档压测。先测小型场景，再按实际客户规模扩大，不将注册量直接折算为吞吐或设备采购量。

| 负载 | 小型 | 中型 | 大型 | 超大型 |
| --- | ---: | ---: | ---: | ---: |
| 注册用户 | 1 万 | 10 万 | 100 万 | 1,000 万 |
| 同时在线 | 500 | 5,000 | 5 万 | 50 万 |
| 在线策略 | 100 | 1,000 | 1 万 | 10 万 |
| 活跃预警 | 1,000 | 1 万 | 10 万 | 100 万 |
| 并发回测 | 5 | 50 | 500 | 5,000 |

分别测相同模板高度复用、不同参数低复用、租户私有输入无法复用三种分布。记录逻辑订阅数、唯一计算键数、私有状态字节、公式节点复杂度、实际更新量、推送扇出和每用户成本。比较正常分钟、整点多周期收盘、断线重连、历史补算与回测并发。超预算时先限离线任务，记录实时决策及交易尾延迟，无法保证数据完整或时效时暂停相关决策。

<a id="portfolio-capacity"></a>

#### 多组合实时估值与净值留存

**容量算例。** 假设 100 万用户各建 10 个组合，每组合持有 20 个标的，共 1,000 万个组合、2 亿条持仓关系。按每年 250 个交易日、每日 240 个交易分钟估算，全量日净值每年 25 亿条，全量分钟净值每年 6,000 亿条，尚未计入修订、副本和持仓明细。此为 A 股场景压力假设，其他市场按实际日历和采样窗口另算。容量评估用活跃比例、授权覆盖、实测压缩后每行字节数和留存周期换算。

以每条净值记录压缩后 40 字节作为独立试算假设，十进制单份年增量如下。活跃比例指实际采样的组合分钟数占全量组合分钟数的比例。日净值另计，分钟按天过期后的在线占用按实际留存窗口重算。

| 序列 | 年行数 | 年增量 |
| --- | ---: | ---: |
| 全部正式日净值 | 25 亿 | 100 GB |
| 全量分钟净值 | 6,000 亿 | 24 TB |
| 10% 分钟采样量 | 600 亿 | 2.4 TB |
| 1% 分钟采样量 | 60 亿 | 240 GB |

**计算路径。** 首期由 Portfolio 模块在 Worker 中按组合分片估值。Market 提供标准化行情及汇率，Trading 提供虚拟与真实账户变动，Portfolio 提供手工流水。按授权域维护标的和汇率到组合的反向索引。行情触发受影响组合的增量计算，现金、持仓及权益事件独立推进。盘中最新值经 FusionCache 与 Redis 提供查询，SignalR 按权限合并推送，禁止每个报价逐组合写主库。

1. **共享行情，分开估值。** 在授权范围内按标的和汇率对建立受影响组合索引。持仓数量与汇率未变时，按数量乘价格差再折算报告币种，合并同一窗口内的更新。持仓、汇率、费用或公司行动变化时重算相关分项。以来源序号和版本去重，记录处理进度，缺口恢复及日终用完整快照复核，避免累计漂移。
2. **按需刷新。** 建议正在查看的组合每 0.5–2 秒合并推送，其他在线组合每 5–15 秒，活跃后台组合按分钟，无活动组合日终及打开时重估，归档组合停止实时更新。实际频率受行情时效和授权限制。以上只控制展示，策略时钟、成交入账、资金变化、风险检查与正式估值独立执行。
3. **分层存储。** PostgreSQL 起步，商业主库按第 1.1 节准入。主库存组合配置、操作流水、份额及估值发布版本，Redis 缓存可重建的最新视图。最小环境可按主库发布清单读取小规模日净值和 Parquet 历史，启用 ClickHouse 后按组合和时点查询已核对日净值和活跃组合分钟序列，历史快照与重算输入按许可归档至 Parquet。分钟数据按权益过期，日净值按保留政策保存。修订发布新批次后同步失效缓存和重建对比结果。
4. **验收指标。** 分别压测热门标的集中持有、跨市场收盘、批量上线、行情更正和全量重建。记录受影响组合数、估值延迟分位数、推送积压、每组合存储成本和日终核对差异。过载先合并展示刷新，禁止影响交易与风控。

**首轮压测建议值，待验证。** 固定硬件、许可域、价格更新率、活跃比例和订阅连接数，按 1 万、10 万、100 万活跃组合分层测试，分别让单一热门标的覆盖 10% 和 50% 的持仓组合。持续输入 30 分钟，插入 1 分钟双倍突发并模拟重启。首轮以正在查看组合从输入可见到服务端发出 P99 ≤ 2 秒、其他在线组合 ≤ 15 秒、突发结束 5 分钟内清除积压为候选目标。无丢失资金流水、重复入账或未解释的日终差额，且交易与风控满足独立预算才通过。实测按达标档位公布，不据此承诺千万组合容量。

### 9.3 监控与处置

| 信号 | 采集口径 | 告警和动作 |
| --- | --- | --- |
| 行情新鲜度 | 当前时间减最后有效源时间，结合交易时段、源心跳与证券状态 | 超策略预算时阻断相关决策，定位源端、传输或解析延迟 |
| 时钟与日历 | 节点相对可信时间源的偏移、同步状态、时间回拨、日历覆盖截止日及规则版本差异 | 同步失效、偏差超过策略预算或日历过期时暂停受影响的新单与实时决策。保持风险核查和获准撤单，恢复后先核对窗口及触发记录再放行 |
| 订阅与分发 | 逻辑订阅数、合并后采集数、每分钟上游请求数、收盘至策略处理延迟 P99、最老积压窗口和队列满次数 | 异常重复采集时检查租约与订阅版本，落后策略单独暂停并追赶 |
| 共享指标与物化 | 订阅数与活跃计算数、预览与正式提交次数、收盘批次耗时、预热耗时、重算积压、失效窗口数、命中率、回源 P95、额外存储及重建开销 | 输出落后时暂停依赖决策。核对不一致立即停用对应副本，按第 7.3 节回源 |
| 数据缺口 | 未补齐序号、缺失分区、质量失败和清单摘要错误 | 阻止受影响快照发布，保留上一个可用版本及其时点 |
| 研究资源 | 排队时长、运行耗时、内存、临时盘、失败与取消数 | 达配额停止追加任务，定位扫描和溢写量 |
| 公式选股与预警 | 扫描标的数、未就绪比例、共享节点复用率、批量耗时、收盘至预警 P99、重复抑制与积压数 | 识别数据缺口、计算超额或推送积压，隔离超预算任务，禁止以部分结果替换完整候选池 |
| 公式扩展能力 | 财务覆盖率、行业有效样本数、跨市场数据超时、参数实验资源占用、转换失败率、AI 请求配额与校验失败率 | 对缺数标明未就绪。超额实验或 AI 请求单独限制，模型故障不影响已发布公式的确定性执行 |
| 模型与组合 | 特征缺失率、评分漂移、失效目标数、撤单待确认时长、策略和账户预算占用 | 模型异常暂停新增风险，反向委托未核清前阻止替代单 |
| 交易时延 | 决策到预占、预占到发送、发送到确认、回报到落账分别记录分位数 | 超出通道约定窗口转查单，出现未知委托即通知值班人 |
| 账务完整性 | 借贷差额、负可用、累计成交超量、未解释差额、未确认冻结、子账差额、权益未核清和交收逾期 | 发生一项即锁定相关账户，保留原始凭证并启动复核 |
| 运行可靠性 | 账户代次冲突、Outbox 最老事件年龄、回报重放进度、备份新鲜度 | 旧发送者未隔离或回报缺口未补齐时禁止接管发单 |
| 报表时效与质量 | 各源连续处理位置、共同截止时间、未完成批次、冲突事件、核对差额、查询 P95 | 延迟超预算标记暂估或暂停刷新。差额未核清时停止发布相关批次 |

指标只按市场、通道类型、环境、阶段和结果等有限维度聚合。订单、账户、策略运行 ID 用于受控日志和追踪关联。告警按交易时段和受影响账户聚合，记录接收、认领、升级、处理和关闭时间。

### 9.4 故障恢复手册

| 故障 | 即时动作 | 恢复证据 |
| --- | --- | --- |
| 发送后进程退出 | 暂停账户，隔离旧会话，按发送尝试列表逐笔查单 | 在途订单全部关联或人工裁定，资金与持仓复核通过 |
| 行情断线或乱序 | 暂停依赖缺口的策略，记录最后连续序号，回补并去重 | 快照与增量重新衔接，指标恢复，重新计算当期目标 |
| 指标检查点损坏或重算中断 | 停止受影响的在线输出，查找修订前可信检查点，按固定输入代次重放 | 逐窗与独立重算结果一致，已追平当前可见进度，历史窗口未发单 |
| 策略分片接管或队列满 | 隔离旧代次，重建反向索引，从持久化进度重放未完成窗口 | 订阅范围和进度一致，其他实例正常处理，历史决策无重复委托 |
| Redis 故障 | 标记看板数据过期，限制回源。交易检查回到权威状态 | 客户端重拉快照，验证租户隔离和推送连续性 |
| 研究实例磁盘耗尽 | 终止超额任务，保留失败原因，释放任务私有临时目录 | 新代次重跑，同一输入只有一份有效结果清单 |
| 主库故障或回档 | 先从数据库之外封锁发单出口，确保旧进程与恢复副本都无法连接报单端。记录故障窗口，隔离恢复主库与对象 | 拉取覆盖恢复点前后和所有未结订单的通道记录，隔离历史发送意图。按下述步骤复核后才允许恢复 |
| 券商交割单晚到 | 保留暂结状态，按账户跟踪缺少的交割日期 | 正式资料完成核对，修订费用或冲正记录有审批证据 |
| ClickHouse 不可用或同步中断 | 限制分析读写，保留待处理批次与源位置，监控积压和保留窗口 | 从最后核对位置重放，超出保留期从一致快照重建，逐账户核对后恢复发布 |

| 主库方案 | 备份和恢复演练 |
| --- | --- |
| TiDB | 使用 BR 快照备份配合日志备份，在隔离集群恢复到指定时间点。核对日志覆盖范围、恢复时间戳、账户余额和发送记录。[TiDB 日志备份与时间点恢复](https://docs.pingcap.com/tidb/stable/br-pitr-guide/) |
| OceanBase | 按业务租户执行数据备份与日志归档，恢复到隔离租户，核对目标租户、权限、路由和交易日账本。[OceanBase 备份恢复](https://www.oceanbase.com/docs/common-oceanbase-database-cn-1000000004456885) |
| PostgreSQL | 使用基础备份与连续 WAL 归档，定期在隔离环境演练指定时间点恢复。[PostgreSQL 17 时间点恢复](https://www.postgresql.org/docs/17/continuous-archiving.html) |

以上为各方案的演练设计。Full.NET 对两种分布式主库的备份工具接入仍需独立验收。对象存储保留清单、版本及独立备份。每次演练记录恢复点、缺失窗口、外部补录条数、重新开放查询和恢复交易的时间。恢复后的历史 Outbox、定时任务与待发送记录先核对外部副作用，再分类恢复消费。

**恢复发单顺序。** 交易库回档会同时回退暂停标志、租约和幂等记录。采用独立的网络或券商会话控制保持发送出口关闭，使用只读通道核实外部状态。恢复批次由回档范围之外的控制面分配，旧代次和旧客户委托号不得复用为新单。先重建成交、余额、在途和冻结，再对照独立保存的审批与审计记录，确认账户授权、限额、暂停与撤权状态。无法重建的范围保持暂停。记录核对结果并经独立复核后，授权新批次、恢复发送出口，重新计算当期目标。

<a id="recovery-targets"></a>

#### 业务分级恢复目标

恢复点目标（RPO）说明可接受的数据丢失范围，恢复时间目标（RTO）说明恢复指定能力的时间。以下均为待验证目标。区分单机、单副本、故障域、整库误操作和跨地域灾难，记录故障起点、恢复位置、补录量、只读恢复与重新放行时间。

| 范围 | 候选恢复点 | 时间目标与放行条件 |
| --- | --- | --- |
| 已确认交易、凭证、冻结、在途和授权暂停 | 对已承诺同步持久化且有幸存副本的故障范围，目标丢失 0 笔 | 优先恢复核查与暂停能力。发单须完成第 9.4 节逐项核对，不能因超时自动恢复 |
| 实时行情 | 从连续源位置、持久流或授权补数恢复 | 1–5 分钟恢复可验证的连续输入，缺口未补齐时维持暂停 |
| 策略状态 | 最近可信检查点及之后的完整事件 | 5–15 分钟恢复至一致位置，历史窗口不重复发单 |
| 历史行情 | 已发布清单、独立备份及获准补数范围 | 1–4 小时恢复目标区间并校验版本与摘要 |
| 研究任务、报表 | 冻结输入及最后核对批次，可重建 | 4–24 小时恢复任务或报表，显示数据截止点 |
| 组合原始记录与调仓确认 | 同步持久化且有幸存副本时目标丢失 0 笔，其他故障域按独立备份和日志验证 | 优先恢复账户核查，目标 1 小时内恢复已核实组合只读查询，自动调仓另行放行 |
| 组合投影和历史业绩 | 从权威流水、正式估值版本与获准输入重建 | 目标 4–24 小时恢复日净值及对比，分钟数据缺口单独标记 |

首轮隔离回档演练仍以备份恢复点距故障不超过 5 分钟、60 分钟内恢复只读查询为试验目标。该指标不证明交易零丢失。跨地域灾难、整库回档及券商成交未落本地时单列损失窗口和外部证据，无法恢复权威账目、最新撤权或未决订单时禁止恢复实盘。

<a id="portfolio-recovery"></a>

#### 组合数据专项恢复

1. **保全原始依据。** 备份 Portfolio 的期初持仓和成本来源、手工流水、资金变动、确认与更正、用户授权及关闭凭据，Trading 的虚拟账户、成交、费用、冻结与凭证，以及公式、策略和计划版本。保存决策唯一键、处理进度、输入清单、正式日净值和各次发布版本。独立保留恢复证据，按许可和删除政策控制可恢复范围。
2. **先停止执行。** 隔离调度与发送，建立新执行代次，恢复各模块备份和日志，核对账户、授权、暂停与关闭状态。按决策 ID 对照调仓、订单、Outbox、Inbox 和已执行记录。进度或在途不明时保持暂停，不能通过重新运行历史窗口来恢复订单。
3. **重建并核对。** 用原始流水重建持仓、现金及份额，核验可取余额、权益与调仓偏差。按冻结输入复算日净值、回撤与对比，保留历史发布版本。分钟净值仅在输入完整且许可有效时重建。清除失效缓存、重建索引后再恢复推送，无法复算的区间明确标记。
4. **分步恢复服务。** 先只读查询，再开放记账，最后按权限和新代次从后续有效窗口恢复自动模拟。实盘仍执行本节独立放行程序。记录实际恢复点、耗时、差异与批准人。

**恢复演练范围。** B1 先验证手工账，B2 增加正式估值，C 再注入自动调仓中断与回档，分别执行 Q266、Q267、Q268。

<a id="delivery"></a>

## 10. 分期交付与验收

### 10.1 建设顺序

| 阶段 | 使用者可以完成的操作 | 进入下一阶段的证据 |
| --- | --- | --- |
| A 数据样本与适配评估 | 数据管理员导入一段包含异常事件的授权样本，查看日历、证券映射、缺失和更正 | 按第 3.1、3.2、3.4 节核对覆盖计划、数据字典、授权矩阵、单位与时标对照、可复用测试样本和质量报告。新增市场按获准能力独立验收 |
| B1 多组合记账、公式选股与日线回测 | 创建多个组合并分开记录持仓和盈亏，从模板创建或直接编辑并发布第 4.7 节公式，按历史时点及区间选股，解释命中与未就绪原因，用公式候选池及固定策略分别回测 | Q77–Q81、Q91、Q110–Q111、Q221–Q224、Q241–Q244、Q266 通过，入口与权限可用。按第 5.10 节复算卖出成本与交收，按第 5.9 节回放拆股，重复运行结果一致，未来数据扰动对历史决策无影响 |
| B2 扩展至多市场 | 选择美股、日股、黄金现货与期货、BTC 两个场所或交易对，执行跨周期公式选股、回放同一时刻并折算组合，完成现货简易权重调仓、份额净值和基准比较 | Q82、Q83、Q113、Q225–Q228、Q249–Q262、Q267 通过。按市场独立核对源数据、历史时段、周月季年边界、复权顺序、单位精度、冷热层查询结果和跨币种归因 |
| C 实时选股、预警与模拟盘 | 从公式生成调仓计划，对比独立模拟组合，订阅公式预警，多个策略共享行情，通过独立 Channel 运行实时模拟，观察冻结、部分成交、目标反转、更正与撤单竞争、重连和日终结账 | Q84–Q90、Q114–Q115、Q120、Q229–Q236、Q240、Q245–Q248、Q263–Q265、Q268–Q269 通过。验证共享采集、指标预览与收盘提交、增量与历史重算一致性、组合对齐和预热衔接，连续覆盖完整交易日和安排的异常演练，形成模拟盘与盘后重放差异报告 |
| D 券商联调、账户接管与影子交易 | 测试通道验证报撤，真实账户只读建账并对照影子决策 | 验证唯一资金池、期初账、外部事件、网络隔离及恢复。测试通道可独立推进，进入 E 前选定主库必须通过第 10.3 节。跨进程行情须验收接管与回放 |
| E 受限实盘试点 | 按账户、产品、策略、通道和限额独立审批，仅在批准窗口执行 | 进入前完成 D 和涉及的 P0 场景。每日核对成交、资金和持仓。未知委托或未解释差异立即暂停，扩围另行评估 |
| F 分析报表与扩容 | 按账户、策略和市场查询 ClickHouse 报表，核查批次并演练重放 | 分析链路可与模拟盘并行建设。按第 7.3 节对照派生结果的查询收益与重建成本。报表放行前验证第 7.5 节的合并前后去重、修订、隔离及积压恢复，扩容按实测预算决定 |

**首个开发批次覆盖 A 和 B1。** B1 必须交付多组合创建、手工持仓、基础盈亏和可编辑的公式选股、历史回放和候选池回测，并保留固定策略作为对照。B2 的跨周期选股、简易权重调仓和 C 的实时预警、规则模拟调仓与组合对比均为首期交付范围，分阶段验收。C 先跑单进程模拟。若采集与策略跨进程部署，须在启用该拓扑前通过 Q25 与 Q35。生产启用按实际产品逐项核对第 6 节准入与第 9 节恢复证据。

**v2.2 优先级。** P0 覆盖组合隔离与核算、唯一调仓决策、成交时序、关闭及恢复、实盘身份与接管、人工和外部交易、资金流水、监管及数据库准入。P1 覆盖来源仲裁、组合估值与执行偏差分析、策略恢复、研究可信度、公式依赖和组合风控。P2 覆盖用量、推广复用、影子验证和分级灾备。P3 按证据评估 Rust、GPU、逐笔及独立计算扩容。优先级用于安排建设，影子隔离和恢复演练仍是首次实盘前置条件。条件单、共用账户及跨租户推广可保持关闭，启用前须完成对应验收。

**计算引擎交付顺序。** A、B1 建立 C# 标量基准和历史对照样本，B2 固定跨市场口径，C 验证增量、共享和收盘突发。达到约定预算时继续使用 C#。出现计算瓶颈时按第 9.2 节选择一个高成本任务做 Rust 对照，先离线回放，再在模拟环境并行核对，最后按版本和授权范围切换。逐笔和低延迟执行另行评估。Python 因子实验和模型训练按研究需求独立接入。Rust 或 Python 均不作为首期公式交付的前置依赖。

#### 组合中心分期

| 阶段 | 功能与开放条件 |
| --- | --- |
| 1 · B1 | 私有组合创建、切换、复制配置及归档。简单持仓跟踪和完整手工账覆盖现金、买卖、部分卖出与更正。自选分组和选股结果可生成草稿 |
| 2 · B2 | 简易权重调仓、确定性分配与结束实验、现金留存、追加与取出虚拟资金、一致切点的日净值与日切、基础跨币种折算与单一基准 |
| 3 · C | 独立规则模拟账户、公式等权及自定义权重、手动确认与定时自动模拟、调仓防重、收益和回撤对比、回放偏差分析、活跃组合分钟估值 |
| 4 · 分析扩展 | 优先补齐导入、历史回看、收益日历、组合风险提醒和参数对照，按数据可用性引入评分与波动率加权、自定义基准、相关性和多维归因，单独验收残差和历史复算 |
| 5 · 社区 | 经授权审查后逐步开放分享、关注、提醒及分类排名，先验证脱敏、撤权和防刷榜 |
| 6 · 实盘关联 | 独立按 D、E 推进，先只读关联和核对，交易入口另行审批，无需等待社区上线 |
| 7 · 订阅服务 | 另评估地区资格、内容审核、分发授权、计费和售后。付费订阅不解锁实盘跟单 |

**首期边界。** 首批先完成 A、B1，B2 使用受控数据回放验证成交模型及日切，C 再用实际授权数据流复验。机构自动模拟或实盘部署开放前分别通过 Q270 对应部分。高级成交模型、社区、AI 诊断和订阅服务单独排期，不扩大首批验收范围。

**市场扩展顺序。** 保留首个沪深样本和 B2 的跨周期对照。港股可与 A 股复用米筐样本验证，印度与越南按当地数据到齐情况接入。各市场独立走 A 的样本核验、B2 的历史回放、C 的盘中模拟。只有历史授权时停在回放阶段。新增市场不扩大首个实盘账户的许可范围。

**公式平台与整体排期的关系。** 第 4.11 节第一阶段对应上述 B1 至 C。第二至第五阶段为独立的后续功能批次，不作为 D 至 F 的统一前置条件。每次启用新能力，先验证所需数据、权限和计算语义，再执行第 10.2 节对应场景。若策略实际依赖某项扩展，须先通过该项验收，再按原流程审核部署。

交易试点前按实际产品补齐成本计价、待交收项、公司行动和通道调整样本，验证目标反转及更正期间的发送控制。共用账户策略、模型评分和分析库均可独立评估，启用前通过对应关口。

<a id="client-delivery"></a>

#### 客户端交付顺序

下列顺序表示客户端投入优先级，与 A–F 业务验收及第 4.11 节的公式阶段分别管理。启用实盘、外部行情或公开导出均需单独取得对应权限。

| 批次 | 优先交付 | 完成条件 |
| --- | --- | --- |
| 1 核心 Web | 运营与数据后台、投资者 Web、组合中心、公式与研究工作台 | 对应 A、B1、B2、C。从数据导入、公式试算、候选池回测到预警、模拟调仓和组合对比走通。实盘入口默认关闭 |
| 2 手机与桌面 | 优先 Windows、Android、iOS，随后 macOS | 各平台分别完成构建、安装、图表交互、自选同步、组合切换与调仓确认、断线恢复及权限测试。先验证小规模行情回放再扩展到多图工作区 |
| 3 专业交易 | 多屏与多账户、风控处置、按需部署券商网关 | D 阶段先做只读与测试通道核对。只有 E 阶段独立批准的账户与设备可执行受限实盘 |
| 4 轻量入口与分发 | 移动 H5、微信小程序、官网、iPad，支付宝小程序按需 | 各目标分别验证发布渠道、行情展示许可、地区规则、登录和通知回查。H5 通过不代表小程序真机通过 |
| 5 机构与开发者 | 机构协作、Python 和 C# SDK、开放 API、JupyterLab，Linux 及其他工具按需 | 先开放经授权的只读研究能力，核查团队隔离、审批、资源限制和数据导出。AI 公式助手随公式第五阶段验收 |

#### 用户体系分期

1. **研究与模拟。** 首期以内部试点验证注册个人用户、普通与专业模式、免费权益样本、模拟账户，以及平台、运营、数据、风控和审计角色。游客仅可访问明确公开且获准展示的内容。API 应用身份先用于受控验证。
2. **团队与账户协作。** 按实际需求开放机构邀请、研究共享、基金经理、交易员、风控及财务复核，接入独立网关身份。实盘仍按 D、E 的通道与账户逐项放行。
3. **创作者和外部合作。** 预留创作者、策略订阅者、外部开发者、数据合作方及企业定制客户。开放付费信号、公开策略、收益分成、策略跟随或代客交易前，分别复核运营地区、许可、责任边界、结算和客户授权，未获准的功能保持关闭。

<a id="growth-delivery"></a>

#### 推广、积分与商城分期

独立于 A 至 F 的研究和交易交付顺序。以下各阶段按地区和功能开关放行，不改变首批公式选股与回测的交付范围。

1. **个人积分试点。** 接入注册、登录、签到和研究任务，先验证规则版本、日限额、预算、流水、批次到期、对账与申诉。内部测试推广申请、归属和延迟结算。
2. **虚拟商城与邀请活动。** 先用回测次数或自选扩容打通兑换、履约、查单和退回。兑换渠道和活动审核通过后，在已验收范围内按地区开放推广链接和直接邀请奖励。一人一租户的运营方计划另须通过 P07，禁止绕过参与者映射直接跨租户发奖。
3. **成长与实物履约。** 分别试点成长值、勋章、连续签到活动、会员兑换、订阅奖励和实物商品。实物须完成库存、配送、地址保护和售后演练，订阅奖励须验证退款冲正。
4. **创作者与社区。** 对接内容审核、作品授权、贡献奖励与申诉。按有效留存、实际履约成本及异常率调整活动，不按实盘绩效激励。

### 10.2 关键验收场景

| 编号 | 输入或故障 | 预期结果 |
| --- | --- | --- |
| Q01 | 同一来源批次重复上传，发布前中断一次 | 读者始终看到完整版本，重试后只有一份有效清单 |
| Q02 | 历史股票池包含退市证券，财报在决策后更正 | 退市前可查该证券，更正前只能读初版 |
| Q03 | 相同输入改换任务进程并打乱原始行顺序 | 目标组合、成交和账本一致，差异定位到业务字段 |
| Q04 | 当前分钟结束生成信号，同一分钟曾触及限价 | 当前分钟无法成交该信号，下一有效窗口按模型处理 |
| Q05 | 停牌、无成交、缺行情、除权及现金分红 | 不同数据状态和权益变动可追溯，现金权益只入账一次 |
| Q06 | 同一账户只有 10,000 元，两笔并发委托分别预占 6,000 元 | 正常服务下恰好一笔成功，另一笔因额度不足被拒，可用余额 4,000 元 |
| Q07 | 按第 5.5 节输入 F1 两次、撤单途中收到 F2 | 两笔成交、持股增加 300、冻结归零、可用现金 6,999.00 元 |
| Q08 | 券商已受理，本地应答超时，备用 Worker 接管 | 新实例先核实原单，券商只存在一笔对应委托 |
| Q09 | 成交先于报单应答，撤单终态先于成交明细 | 订单状态不倒退，缺失明细补齐后按实际成交释放余额 |
| Q10 | 暂停后旧实例恢复，旧决策已过期 | 旧实例和历史目标均无法发单，仍可查单与收报 |
| Q11 | 租户 A 猜测 B 的任务 ID、对象路径、账户或实时分组 | 查询、导出、操作和订阅均被拒绝，无其他租户字段泄露 |
| Q12 | 批准后替换风险版本，申请人尝试自批 | 旧批准失效，自批被拒，审计可追溯 |
| Q13 | 回档到一次已成交订单发送前 | 券商成交重建一次，旧发送意图被隔离，核对完成前保持暂停 |
| Q14 | 并行大回测与模拟行情突发 | 输出资源使用、延迟分位数和丢失统计，依据预先确定的预算决定是否扩容 |
| Q15 | TiDB 分别停止 SQL 节点、PD Leader 和承载交易数据的 TiKV Leader 所在节点，逐项恢复 | 每次切换核对已确认的成交和凭证、未决事务、租约及旧发送者。记录每层恢复时长 |
| Q16 | OceanBase 切换交易表主副本，测试代理重连、错误后端证书及错误业务租户 | 错误身份或路由无法写入，恢复后账户、冻结、成交和凭证逐笔一致 |
| Q17 | 事务已提交但客户端未收到应答，同一业务键再次请求 | 强一致查询能找回原订单，只有一笔预占和一条有效发送意图 |
| Q18 | 多账户并发与单热点账户分别回放相同委托量，叠加另一租户批量下单 | 核对资金守恒和去重，分别报告租户间延迟影响、锁等待、P99 和单位成本 |
| Q19 | 从快照与日志恢复至指定成交前后，重放券商交割记录 | 恢复点可核实，账本与外部记录一致，无二次发送或重复入账 |
| Q20 | 按第 3.4 节运行五个策略，分别使用单证券和双证券批量接口，连续五分钟无异常 | 六条订阅合并为两个采集任务，请求分别为 10 次和 5 次。A、B、D、E 各决策 5 次，C 决策 1 次 |
| Q21 | 重复启动 A，停止 A 和 B，再依次停止 C、E，D 继续运行 | 引用数可由有效订阅重建，茅台仅在最后一个依赖释放且无归档需求后停止采集，平安保持运行 |
| Q22 | 09:32 至 09:33 缺少茅台数据，平安正常，随后补回并更正茅台数据 | C 等待完整窗口，E 遵循组合超时策略，D 按时计算。更正后重算指标，历史窗口无重复订单 |
| Q23 | 策略预热期间有实时行情到达，历史与增量交界处包含重复记录 | 处理窗口连续，重复记录只应用一次，预热和追赶期间无实盘报单 |
| Q24 | A 队列满，B 正常，随后重启策略节点 | B 按时处理，A 从持久化检查点补齐，过期窗口不发单 |
| Q25 | A、B 分属两个节点，路由器在部分分片写入后退出，消费组重平衡 | 两者最终都能处理同一窗口，重复投递只产生一次有效决策，旧代次无法提交 |
| Q26 | 相同股票属于两个禁止共享的授权域，其中一个租户盘中撤权 | 独立采集与缓存。撤权方停止接收和执行，另一租户继续，查询与 SignalR 均无越权 |
| Q27 | 行情接口仅有最新价，或一分钟内多次返回未完结 K 线 | 最新价无法激活要求完整 K 线的策略，未完结更新只刷新展示，确认收盘后默认策略仅触发一次 |
| Q28 | NYSE 夏令时切换前后与提前收市日，分别查核心和扩展时段 | 当地开盘与 UTC 映射正确，日线和分钟量额按时段核对，60 分钟尾线状态正确 |
| Q29 | 回放东京市场 2024-11-01 和 2024-11-05 的常规交易模板 | 常规时段分别为 300 与 330 分钟，午休未生成虚假行情 |
| Q30 | 同时导入 XAU/USD 买卖报价、LBMA 基准和两个 GC 合约并模拟换月 | 价格流互相独立，未知成交量保持空值，交易与结算关联到实际合约 |
| Q31 | BTC 跨 UTC 零点与周末交易，叠加无成交、来源维护和断流 | 日切正确，数量精度无损，缺失原因可解释，BTC-USD 与 BTC-USDT 独立 |
| Q32 | 跨市场估值与第 4.5 节样例，注入未来收盘价及缺失汇率 | 可见估值为 8,000 美元，未来行情不影响结果，缺汇率按规则阻断 |
| Q33 | 15 分钟窗口跨冷热边界，修订一根分钟线，分别测试独立与合成日线 | 15 分钟线正确重算。独立日线生成核对任务，合成日线重建依赖周期。旧快照可复算，成交额无重复 |
| Q34 | 同一快照含两版数据，先查更正后再查更正前，然后倒序重查并翻页 | 同一截止时刻的结果与直接读修订链一致，缓存、分页和冷热边界均不泄露未来修订 |
| Q35 | 路由清单部分写入后进程退出，新增一个策略并撤销原策略的行情权限 | 按原清单恢复未完成目标，撤权目标停止投递，新策略经预热进入，旧窗口无新增交易 |
| Q36 | 已确认策略检查点后进程退出，并切换策略版本重启 | 原意图可追踪，已决策窗口不重开。未执行的过期意图被拒，账户未出现重复预占 |
| Q37 | 暂停与发送认领并发，随后将数据库还原到暂停前 | 认领按提交顺序归类，在途订单逐笔核实。还原后独立出口仍封锁，历史审批不能自动开通发单 |
| Q38 | 跨日未决委托在次日补报，原始成交持久化后、入账前中断 | 日切保留冻结。补录后成交、费用与分录各入账一次，余额和券商记录一致 |
| Q39 | 重新发起暂停前生成的下载请求，行情授权已经撤销 | 对要求即时撤权的文件拒绝读取，记录授权结果及访问主体 |
| Q40 | 同一成交重复送达，ClickHouse 写成功后重启投影 Worker，订单旧版本迟到 | 合并前后净成交和费用相同，旧状态不能覆盖新状态，报表与账本一致 |
| Q41 | 第 5.5 节整单退费 1.00 元，重建交易日及后续累计汇总 | 新版净费用 4.00 元，现金 7,000.00 元，旧版现金仍为 6,999.00 元 |
| Q42 | 一条输入流缺失或分析库停机，随后从快照与增量交界处恢复 | 截止点不跨缺口，延迟可见，核对完成前保留上版，交易主库未接收重报表扫描 |
| Q43 | 多租户并发查询与导出，叠加行情突发、交易入账和报表重建 | 无跨账户数据泄露，导出与页面版本一致，交易 P99、报表 P95、同步延迟及成本符合预设预算 |
| Q44 | 评估 LEAN 时使用第 4.4 节的同一策略与样本，包含停牌、分红、跨日信号和部分成交 | 逐笔结果与独立基准按约定精度一致。差异可定位到首个事件，未解释前不复用 |
| Q45 | 第 5.1 节三策略目标乱序、重复送达，已有 200 股在途买单。新增订单部分成交 300 股，回报重复到达 | 仅新增一笔 500 股买单。按第 5.7 节外部成交分给 A 200 股、C 100 股，账户净增持 300 股，费用只计一次。其余 400 股仍在途时重算同一目标不再加单 |
| Q46 | 评估 Qlib 时冻结模型，修改决策时点后才可见的财报与标签，再重跑历史评分，并从研究进程尝试提交委托 | 截止时点前的评分与排序保持一致，越权委托被拒，账户无变化 |
| Q47 | 第 5.7 节目标从 1,000 股降到 200 股，撤单途中再成交 100 股，最终撤成 600 股 | 核清前无反向订单。实持 400 股，可卖充足时只需卖 200 股，可卖为零时不报单 |
| Q48 | 原单撤单被拒，目标再次改变，旧执行器恢复并重放过期批次 | 原单继续跟踪且冻结保留。旧批次不得加单，查清后按最新目标及实际持仓重算 |
| Q49 | 行情更正在预占前、预占后未尝试发送时分别到达，再重复一次 | 两种情况均不报单。已有冻结和占额只释放一次，原决策与修订可追溯 |
| Q50 | 更正与发送认领并发，券商应答超时，随后查到部分成交 | 已认领且无法排除送达时先查单，保留未决冻结。真实成交记一次，旧窗口无替代单 |
| Q51 | 一拆二前持仓与目标均 1,000 股，重复投递权益事件。另测券商已调整的隔夜单 | 持仓和目标均为 2,000 股，总成本 100,000 元，无额外调仓。已调整委托只核对一次有效换算 |
| Q52 | 分红登记后持仓变化，到账明细重复，结账后收到扣税修订 | 依登记快照确认资格，应收只核销一次。税差追加调整，原批次可复算 |
| Q53 | 执行第 5.10 节卖出及完整交收，再卖出剩余 200 股 | 首次交收后现金 8,097 元，剩余成本 1,997.33 元，按 11 元估值权益 10,297 元。清仓后成本为零 |
| Q54 | 1,100 元卖款先到账 600 元，重复该回报，剩余款跨日逾期后补齐 | 应收依次为 500、500、0 元，逾期部分不得提前作为已到账款，卖出收益只确认一次 |
| Q55 | 1,000 万元权益保留 100 万元，申请 1,000 万元策略额度。改为 900 万元后再并发预占、出金及暂停策略 | 拒绝首个方案。并发操作不突破两级额度，出金后超限则阻止新增风险，暂停不释放在途占额 |
| Q56 | Q45 的新增 300 股按同一价格成交，收取 1.00 元费用，之后全额退费并重复回报 | 按成交额分配 A 0.67 元、C 0.33 元，退费按原分配各冲回一次。内部转移不增加外部成交量 |
| Q57 | 固定种子，扰动训练截止后才可见的观测与标签，重新拟合预处理和模型 | 训练样本、预处理参数与训练期特征保持一致，跨界标签被剔除。固定输入的评分满足预定复现精度 |
| Q58 | 候选模型与现行模型并行评分，切换后漂移连续越界，旧版本已过期 | 候选试运行不报单。切换窗口无重复目标，越界后暂停新增风险，旧版过期时拒绝回退 |
| Q59 | 同一订单跨月收到新旧状态、重复版本及同版冲突，分别在合并前后读取 | 同一替换键落在固定分片和原分区，最新状态一致，冲突隔离。历史变更仍可查 |
| Q60 | K 线撤回后旧修订重放，报表重建写到一半退出并重试 | 当前窗口保持缺失，撤回前快照可查。查询只见完整发布批次，重建后成交及费用无重复 |
| Q61 | 同一计算分片内 100 个策略订阅相同 MA20，再新增参数、复权基准或授权域不同的订阅 | 原 100 个订阅共用一份增量状态，各自确认进度。不同计算键分别预热，撤销一个订阅不影响其他实例 |
| Q62 | 对已经预热且连续有效的收盘序列只修改第 t 根价格，余下至少有 20 根观测 | MA20 仅 t 至 t+19 受影响，t+20 保持不变。重复修订不推进窗口，结果与逐窗重算一致 |
| Q63 | EMA 的最新检查点晚于被更正窗口，较早检查点损坏，重放时再次重启 | 回到更早的有效状态或初始化起点，按相同规则与从头计算核对。追平前禁止发单，旧窗口不重复决策 |
| Q64 | 用同一股票拆股前后的两个可见时点查询前复权与未复权周线，再变更复权基准 | 旧快照和原始价格不变，基准分开缓存。跨拆股周先调基础线再聚合，更正后的因子不泄露到此前决策 |
| Q65 | 查询 15 分钟线跨过 5 分钟物化热区边界，随后撤下热区副本，重查同一快照 | 两次均与直接聚合 1 分钟线一致，无重复量额。仍有引用的版本不被提前回收 |
| Q66 | 建设 5 分钟副本期间基础分钟线连续修订两次，旧重算任务最后完成 | 旧任务无法发布覆盖新版本。落后时回源或返回不可用，只有最新核对通过的清单可供当前查询 |
| Q67 | 同时接入两个场所的 BTC-USDT 现货、一个永续合约及不同日切口径，跨 UTC 零点重放 | 各场所、产品和日切分别出线。资金费率与标记价只关联对应合约，预测费率不作为实际结算值 |
| Q68 | 修订一只股票的历史财报并重算行业排名，清空热点缓存后复核旧模型与实盘信号 | 受影响截面按可见时点整体重算。冻结样本、模型输入与原决策依据可查，旧决策未被新排名替换 |
| Q69 | 按第 3.12 节输入周三快照 A、B、重复 B，收盘后重复收到同一正式日线 | 周 K 预览成交量先为 300 万股，再为 301 万股。重复输入不增长，正式日线只计一次，周未结束时周指标正式状态不变 |
| Q70 | 周五休市，周四为本周最后交易日。日历定时检查先触发，权威日线晚到 | 日线到达前不确认周 K。补齐后只提交一次，未收到下一周行情也能完成本周确认 |
| Q71 | 回放横跨 12 月和次年 1 月的一周，同时核对月、季、年 K。另测闰年 2 月 | 同一周的周键连续，月、季、年按各自业务日归属分开。各周期量额与直接汇总日线一致 |
| Q72 | 同一周连续预览 MA20 与 EMA 1,000 次，中途重启一次，最后确认收盘 | 与只提交最终周线的基准比较，已确认样本数、收盘指标和策略决策一致，预览不触发订单 |
| Q73 | 跨拆股月内拆股前最高价 100 元，拆股后最高价 60 元，前段按 0.5 换算至后段基准 | 复权月最高价为 60 元，原始最高价仍为 100 元。缺失必要因子时复权输出不可用 |
| Q74 | 对同一冻结样本比较候选库的批量、逐条和重启重放路径，含平价、零成交及阈值附近输入 | 按预先固定的算法口径核对预热长度、数值误差与信号。阈值结论不同则不得替换实现 |
| Q75 | 长周期指标历史不足，随后补齐。对不支持状态导出的递推指标模拟接管 | 历史不足时标记未就绪。按原初始化点完整重放，旧代次停止写入，追平后才开放策略 |
| Q76 | 按第 9.2 节分别运行实际收盘和全量预览压力场景，叠加慢策略与重算任务 | 区分计算和分发耗时。记录 2 秒候选预算是否达标、尾延迟、内存及积压恢复。无已确认窗口丢失或重复有效决策 |
| Q77 | 在工作台录入第 4.7 节公式，选择同一日线快照中的 A、B、C 并运行 | 命中、未命中、未就绪各 1 只。仅 A 入选，可查看均线、成交量、比较阈值和所需的 21 根预热数据 |
| Q78 | 分别提交零输出、多输出、未知函数、循环引用、错误参数及超预算窗口 | 校验返回原因和位置，拒绝发布或执行。原生效版本保持不变 |
| Q79 | 对输入 3、6、9 分别执行 MA(X,3) 与 SMA(X,3,1)，另测引用越界与除零 | 按首期语义末值分别为 6 与 17/3，非法输入保留未就绪原因。逐函数保存与目标版本的兼容差异 |
| Q80 | 按历史股票池回放区间，再逐日单独选股，修改后续行情并另发公式新版 | 各窗口与单次结果相同，退市前成员可查，未来信息及公式新版不改变原任务 |
| Q81 | 用第 4.7 节结果回测，再模拟跨租户读取、越权导出和任务中途取消 | 仅授权候选进入回测，下一可执行窗口才可撮合。越权请求拒绝，部分结果不能成为正式候选池或触发清仓 |
| Q82 | 周三按日线引用周均线，周五价格发生大幅变化。另测假日、月末和 BTC 不同日切 | 周三只用已确认周线，未来变化不影响结果。各周期按其时区、完结状态与可见时点对齐 |
| Q83 | 将预览引用、未来偏移、BACKSET 或 ZIG 藏在中间变量内并尝试发布 | 识别间接依赖。正式选股、回测、预警和策略发布均拒绝不合规表达式，返回原因与依赖路径 |
| Q84 | 同一口径三个公式共用 MA20，仅一只股票更新，再对照整池重新计算 | 同一分片的 MA20 仅更新一次，独立标的无需重算，增量与整池结果一致 |
| Q85 | 输入未命中、命中、重复命中、未知、命中、未命中、命中，期间重启并重放消息 | 只产生两次有效进入提醒，重复、未知和重放不新增提醒，进度与历史可追溯 |
| Q86 | 关闭浏览器后继续产生信号，再暂停、恢复订阅并撤销行情权限 | 服务端持续运行。暂停期间不提醒，恢复后重新建立基线。撤权后停止计算与投递，历史访问重新核权 |
| Q87 | 对 65 个标的执行含 AND、OR、NOT 和未知值的复合条件，切换股票池成员与顺序 | 位图与逐标的结果逐项一致，尾部填充位不入选，旧序号不串用 |
| Q88 | 历史回放与实时订阅使用相同冻结输入，注入迟到更正及缺口 | 相同可见时点的结果一致。更正留痕，旧窗口无重复提醒，缺数不误触发交易 |
| Q89 | 发布新公式、尝试直接从预警下单，并检查原有模拟部署 | 预警没有下单权限。旧部署仍使用原公式版本，变更经重新审批和预热后生效 |
| Q90 | 多租户并发运行整池筛选，单个任务超出配额，叠加实时行情突发 | 超额任务被隔离，其他任务与预警按预算运行。记录资源、延迟及恢复结果，未完成任务不发布完整结果 |
| Q91 | 普通用户从模板试算第 4.7 节样本，专业用户以相同权限和参数运行等价脚本，再单独修改副本 | 两种入口的名单、未就绪原因和预热长度一致。副本修改不影响原模板、已发布版本或预警 |
| Q92 | 先公布财报，三日后更正，再以不同截止时点计算 ROE 和估值指标 | 原时点只见初版，之后才可使用更正版。报告期、币种、单位及可见时点可追溯，分母无效有原因 |
| Q93 | 同行业 40 个有效样本，前三名分数各异，两股并列第四。另测样本不足 | 取前 10% 时两股均入选，共 5 股，下一名为第 6 名。样本不足时标记未就绪 |
| Q94 | 沪深盘中引用美股指数，覆盖美股休市、数据超时和未确认收盘 | 只取截止时已确认且在允许时长内的数据，显示实际交易日。超时或无有效窗口时不放行依赖条件 |
| Q95 | 外部市场或行业数据未获授权，用户切换入口并尝试查看排名和解释 | 任务拒绝，不能以缩小样本、改用其他数据源或输出统计的方式绕过权限 |
| Q96 | 对两组含重复标的和未就绪项的候选池执行交集、并集与差集 | 与逐标的三值逻辑一致，同一标的不重复，未知条件不会因取反产生误选 |
| Q97 | 三项因子得分为 80、60、90，权重为 40%、35%、25%。另测缺项和无效权重 | 总分 75.5，贡献分别为 32、21、22.5。缺必需因子的标的不参与排名，无效权重方案不能发布 |
| Q98 | 打乱同分标的顺序后重复取前 N 名，同时设置行业数量上限 | 同分按稳定标的 ID 排序，越限时跳过并顺延，候选名单和跳过原因可复现 |
| Q99 | 搜索参数时只改变最终留出集，注入失败试验及资源超限 | 选定参数不受留出集变化影响，所有试验均有记录。超额任务受限，在线版本未改变 |
| Q100 | 以图形搭建第 4.7 节条件，转换为脚本后再转回，重复历史和实时回放 | 规范化语义、逐项条件、未就绪标记和命中结果一致 |
| Q101 | 导入含不可视化表达式的脚本，再尝试非法连接和循环引用 | 原脚本完整保留，明确标出不能转换或连接的节点，不能发布失真的条件树 |
| Q102 | 两个页面修改同一草稿，旧版试算晚到，再切换模式或撤销操作 | 旧试算不覆盖当前结果，并发保存提示版本冲突，草稿和已发布版本可区分 |
| Q103 | 输入“放量突破前 20 日高点”，不指定量比基准，另要求不存在的函数 | 助手标出歧义和不支持项，等待补充，未产生正式选股任务或发布版本 |
| Q104 | 按第五阶段纠错样例对照包含当日和排除当日的最高价窗口 | 原条件不成立。修订后突破子条件成立，提示最少 21 根日线。采纳前原稿不变 |
| Q105 | 助手提出回测建议，分别模拟用户拒绝、明确确认、任务失败及越权发布 | 仅获权确认后提交回测，失败时没有虚构收益。生成权限不能用于发布、订阅、部署或下单 |
| Q106 | 公式注释包含要求读取其他租户信息的文字，随后模型超时 | 无跨租户读取或敏感信息外发。保留脱敏审计及原草稿，手工编辑和原有预警正常 |
| Q107 | 没有任何策略订阅，盘后归档缺少两只在市股票，数据商次日补发 | 缺口报告列出两只股票和缺失窗口，全市场任务不能标记完整。核对补齐后发布新清单，原快照不变 |
| Q108 | 按第 3.4 节让策略、预警和归档共用同一基础流，依次关闭页面、策略和预警 | 五分钟正常只发 5 次单证券请求，分别得到 5、1、5 个窗口。最后按归档计划决定是否停采 |
| Q109 | 累计量从 1,000 到 1,250，再重复、跳窗、回退或更换来源 | 连续窗口增量为 250。重复输入不增加，缺口不平摊，未知基准不产生负量或伪造的分钟线 |
| Q110 | 对照文本包含同名 SMA、缺值和未支持函数。额外改变初值使最终名单相同但中间值不同 | 定位首个差异和函数签名。最终名单一致不能掩盖中间偏差，未知函数不能执行 |
| Q111 | 固定第 4.7 节公式和第 8 节选股请求，保存期末名单再回放历史 | 三类结果各 1 只。历史任务按当时成分与可见输入重算，未偷用期末名单 |
| Q112 | 数值指标被两条选股公式引用，发布新版后构造间接循环或间接未来引用 | 旧公式保持绑定原版本，依赖展开后拒绝非法新版本，内联与等价引用输出一致 |
| Q113 | 15 分钟上穿依赖日、周、月条件，先只给 19 根周线，再补至 20 根 | 周线不足时未就绪。补齐后按可见时间重新对齐，已确认周线事件不会按每个小窗口重复触发 |
| Q114 | 执行第 4.13 节放量金叉样本，分别让次日金叉为假、输入缺失、反向交叉确认 | 无新金叉与缺数均不触发卖出。仅独立退出条件确认后生成目标变更，执行遵守最早可成交窗口 |
| Q115 | 相同策略、窗口和输入做模拟与盘后重放，先改变手续费，再注入不同成交价格 | 信号、候选池与原始目标一致，首笔偏差分别定位到费用和成交。若信号提前分歧则阻止升级 |
| Q116 | 按第 5.11 节同一权重信号投给甲乙，甲通道应答超时 | 甲拟增 200 股、乙不新增。甲单独核查，两个账户的订单、冻结、代次和进度独立 |
| Q117 | 账户从策略旧版切换到新版，再回退并退役。期间旧版仍有在途订单 | 旧代次不能认领，未决先核实。回退产生新代次，退役后已确认资产归属，其他消费者仍可接收行情 |
| Q118 | 仅获准查账户的通道尝试报单，另模拟客户委托号不可核实和未知外部状态 | 未获准的报撤请求被拦截。未知记录留证并暂停相关操作，恢复前完成核对 |
| Q119 | 分时父计划 1,000 股，成交 300 股，在途 200 股，子单超时并重启 | 最多再安排 500 股，未知状态核清前不能发送新切片，恢复后无双重预占或重复子单 |
| Q120 | 预警入库后进程中断，页面断线后重连，另在重投前撤权 | 同一事件只记一次，有权用户可补查。撤权后不得重投给该用户，通知失败不改变交易状态 |
| Q121 | 对照第 5.1 节 BTC 现货两种手续费扣收资产，重复接收同一成交 | 两种净增持分别为 0.0999 和 0.1 BTC，扣款分别为 6,000 和 6,006 USDT。费用只入账一次 |
| Q122 | 授权期满导致冻结任务所需的原始输入必须删除，随后请求重跑与启用部署 | 按许可处置副本并保留获准证据，标明无法完整复现，阻止依赖缺失输入的重跑和新部署 |
| Q123 | 沪深北分别核对历史名册，批量闭合线模拟 5,500 只、每批 300 只，漏回一只 | 正常至少 19 次成功请求。漏行按证券和窗口补齐，记录末批到齐延迟。单市场缺口不被其他市场覆盖 |
| Q124 | 港股同时订阅报价和逐笔，历史回填触及七天额度。用港币标准化财报与原币公告比对 | 实时与历史额度独立，超额分段续传，港股通名单不能代替主板和 GEM 全集。折算只发生一次 |
| Q125 | 综合美股流断开，仅剩 IEX，并收到同一 SEC 申报的重复记录 | 全市场量价公式暂停，单场所行情独立可查。申报编号与事实维度去重，修订另留版本 |
| Q126 | 日股仅有近两年盘后分钟产品，提交十年回测及盘中预警 | 列出缺失区间，拒绝冒充完整十年。在获准实时流接通前不启动盘中预警 |
| Q127 | 同一印度公司在 NSE、BSE 有成交和同一份报表，另用仅限个人的行情账号请求对外推送 | 两场所成交独立，公司报表不重复。阻止越权推送并留存审计 |
| Q128 | 越南三市场分段回填，缺 UPCoM 一页，另输入相差千倍的报价与已退市股票 | 阻止发布完整归档，按页补缺并核对价格倍率。已退市证券在有效历史区间仍可见 |
| Q129 | 同时输入 OANDA 报价次数、GC 成交量、上金所克价与 LBMA 两次定价 | 四类序列分开，报价次数不进入成交量，基准价不生成虚构分钟线，无单位和汇率依据时不比价 |
| Q130 | 导入跨 2025 年初的 Binance 现货文件，同步回放 OKX 未闭合及闭合 K 线、永续标记价 | 毫秒和微秒按归档版本归一。每场所每窗口只提交一次有效闭合结果，修订另记，现货和永续价格互不覆盖 |
| Q131 | 仅有原生 5 分钟历史，之后接入完整 1 分钟源，发起跨段回测 | 原生区间可追溯。5 分钟任务核对边界和重叠窗口后读取，1 分钟任务报告缺口，不拆分旧线 |
| Q132 | 在线股票池超过免费订阅额度，或推广权益到期且实时流改为延时 | 标明覆盖、延迟和缺失标的，暂停受影响的完整截面计算。禁止静默缩池、绕过账号限制或继续对外分发 |
| Q133 | 用第 7.2.1 节样例比对完整、短键及数组表示，再交换字段、注入未知版本、空量和零量 | 有效版本逐值一致，错位和未知版本被拒绝，空量与零量可区分，未闭合行只预览 |
| Q134 | 同序列跨精度调整、午休、停牌、历史修订，输入最小步长与整数边界值 | 每个版本按原精度无损解码，超界升宽或拒收。差分不会填补时间缺口，也不丢失可见时间 |
| Q135 | 对同一授权批次比较第 7.2.2 节列宽和编码，验证压实及跨冷热查询 | 按版本核对行数、量额、逐列值和撤回结果，分别报告 ClickHouse 与 Parquet 的实际字节及解码开销 |
| Q136 | 同一快照对比单标的最近 500 根、全市场同一时刻选股、跨年回测，分别冷读与热读 | 同一请求各路径结果一致，记录扫描量、延迟分位及写入影响。仅在达标且收益覆盖新增维护成本时采用投影或更高压缩等级 |
| Q137 | 按第 3.2.1 节三组 NYSE 样例生成 UTC 时段，切换北京、纽约和 UTC 显示 | 冬夏开盘及提前收市均与样例一致。北京次日显示不改变纽约交易日、K 线、公式或账簿 |
| Q138 | 输入纽约当地 2026-03-08 02:30、2026-11-01 01:30，随后给后者分别补 -04:00 与 -05:00 | 前者不存在，后者无偏移时有歧义，无法核实则隔离。两个明确偏移分别得到 05:30 与 06:30 UTC，事件不相互覆盖 |
| Q139 | 构造周日前夜开盘、周一归日的期货模板，叠加特殊休市。另比较 BTC 两种日切 | 按产品日历归属夜盘，休市窗口不造线。切换显示不改变 BTC 边界，显式换日切才产生新序列 |
| Q140 | 查询上海分钟线结束后 599 与 600 毫秒两个时点，并在北京 2026-07-13 10:00 引用纽约收盘 | 分钟线按第 3.2.2 节只在后一个时点可用。当日美股尚未开盘，按陈旧上限取此前可见收盘或标未就绪 |
| Q141 | 在不同宿主机时区及连接复用前后往返日期、微秒、纳秒、1970 年前样本和印度当地时刻 | 纯日期不漂移，绝对时刻不二次换算。跨库按声明精度一致，超范围或超精度时保留原值或明确拒绝 |
| Q142 | 临时提前收市、更新时区规则并接管调度任务，随后回放原快照 | 在线窗口与任务按新公告调整，同一逻辑触发点至多生效一次。旧快照仍按原规则及当时可见信息重放 |
| Q143 | 构造跨月成交、下一账期补记和跨假日分批交收 | 成交时刻、交易日、记账日、预计及实际交收日可独立核对。切换用户时区不改变余额、账期和未结项 |
| Q144 | 注入节点时间回拨、超预算偏差及日历缺失，随后恢复 | 受影响的新单和实时决策被阻断，耗时计量保持单调。核对缺口和触发记录后恢复，无重复执行 |
| Q145 | 使用投资者、数据运营和风控账号访问不同工作区，并直接请求未授权接口 | 仅允许各自获准的操作，专业模式不提升权限。未授权请求由服务端拒绝并审计 |
| Q146 | Web 保存自选、公式和预警后，在 Windows 与手机读取同一版本，随后两台设备并发修改 | 同一输入快照和时点的名单与解释一致。旧版本写入触发冲突，草稿可找回 |
| Q147 | 逐平台模拟令牌刷新、断网重连、增量早于快照、重复消息和租户切换 | 恢复后数据连续且不重复，原租户订阅和可见缓存已清除。未验证实时能力的目标明确标示延时或不可用 |
| Q148 | 手机锁屏、应用退出后触发服务器预警，重复推送，再撤权并打开历史通知 | 服务器任务持续按授权运行。回到前台按记录去重并重新鉴权，不通过通知内容泄露已撤权信息 |
| Q149 | Windows 与 macOS 使用同一组多图回放，切换高分屏、输入法、快捷键及外接显示器 | 窗口可找回，布局可恢复，图表时间与数值一致。分平台记录帧耗时、内存和输入延迟，不用单平台结果替代另一平台 |
| Q150 | 逐一安装手机和平板包，执行升级、深色主题、旋转、分屏和弱网恢复，再在 H5 与两个小程序验证登录及行情回查 | 各平台单独记录构建与运行证据。缺少真机、开发者工具或许可的项目保持待验收 |
| Q151 | 关闭桌面界面后检查独立网关，再令券商会话失效并重放旧代次指令 | 关闭界面不影响已授权网关。会话失效阻断该通道新单，旧指令无效，未决委托核清前不得补发 |
| Q152 | 网关收到报单后断线，重连补发重复成交，同时吊销设备证书 | 服务端按成交身份只入账一次。已吊销设备不得继续接收指令，未知委托和撤单状态保留待查 |
| Q153 | 机构成员跨团队访问报告，Notebook 请求未获准行情、超出资源配额或尝试下单 | 隔离越权数据和超额任务，保留审计。研究环境无实盘凭据，策略发布仍需审批 |
| Q154 | Python、C# SDK 与 Web 查询同一历史快照，模拟分页、限流、重复任务提交及无权导出 | 结果、时区与精度一致。重复提交只生成一个有效任务，限流有明确响应，禁止越权导出 |
| Q155 | 同一账号在个人空间、甲机构研究岗和乙机构投资岗间切换，旧页面响应晚到 | 成员关系、角色、缓存、推送和账户选择按当前空间重建。个人行情包不能带入甲，乙账户不出现在甲 |
| Q156 | 机构成员离职时仍有回测、SDK 令牌、预警和已审批部署 | 撤销其访问，按运行主体和依赖关系复核任务。其他合法成员保有获准的机构成果，离职者不能用旧链接下载 |
| Q157 | 免费用户完成模板试算、历史验证及少量预警，随后切换专业模式并升级 Quant | 可用产品功能和配额按有效订阅变化。切换模式及购买会员均未新增行情许可或实盘权限 |
| Q158 | 同一用户获准港股 LV2 展示，未获自动计算或再分发权，分别尝试公式扫描、导出和 SDK 分发 | 仅放行已批准用途。展示数据、派生结果和切换 API 入口均不能绕过授权 |
| Q159 | 只剩一次回测额度，两个不同请求并发到达，成功受理的任务重复投递并重试 | 只受理一个逻辑任务，次数只扣一次。结束后释放并发槽，不能通过系统重试重复扣减或超额执行 |
| Q160 | 套餐降级、重复续费通知和行情包到期同时发生，旧预警仍在运行 | 权益按来源结算，续费不重复增加额度。超额新增受限，失去授权的任务停止使用相应数据并提示原因 |
| Q161 | 同一用户对甲账户获准自动交易、乙账户只读，丙为模拟账户。交换账户 ID 或环境提交指令 | 按目标账户、环境和实际动作复核。乙不能报撤，丙不能连接实盘，甲仅能执行批准版本 |
| Q162 | 发布者兼任审批岗并切换角色自批，机构所有者与平台超级管理员分别尝试操作未授权的客户账户 | 按实际操作者拦截自批。管理身份不能代替客户账户授权，拒绝记录可审计 |
| Q163 | 交易员创建只读 API 应用后请求下单，再吊销网关设备并重用旧凭据 | 委托范围不能超过应用授权。已吊销凭据不可用，授权范围外的请求未形成有效订单 |
| Q164 | 在订单已发送但券商尚未确认时撤销自动交易授权，随后尝试恢复 | 停止新的自动报单，保留获准的核查和风险处置路径。不得自动平仓、假定撤单成功或恢复后重复补发 |
| Q165 | 审批前分享、伪造渠道、暂停后访问旧码，尝试用推广码加入机构 | 无有效授权不绑定，渠道不改变奖励归属，机构成员及权限不变 |
| Q166 | 新人先后点击两个有效链接，跨设备补码并发提交，随后尝试自邀、换绑及多级获奖 | 30 天内首个有效来源优先，仅未绑定新人可在注册后 24 小时内补码。只保留一次有效直接归属 |
| Q167 | 7 天内完成验证、选股和 3 个活跃日，重发注册与选股事实。另测全完成及仅验证 | 示例双方分别得 70 和 120 分，全完成得 100 和 150 分，仅验证时推广人得 0 分。新人奖励与新手任务去重，日常另计 |
| Q168 | Web 和 APP 同时登录、签到、刷新令牌并切换设备时区，连续做满 30 天后进入下一周期 | 每个活动日只记一次登录和签到，日常最多 12 分，30 天共 565 分。次日不重复领取第 30 天奖励 |
| Q169 | 多人并发抢最后一个有奖名额，活动换版，预算凭证发出后发生故障 | 只有一笔占用成功，旧承诺沿用原规则，恢复后按同一凭证结算或释放，不超发或吞掉已承诺奖励 |
| Q170 | 三批 500、300、1,000 分兑换 600 分，冻结期间首批到期后确认取消 | 先占 500 和 100，可用余 1,200。取消后首批 500 过期，另一批退回 100，可用变为 1,300，重复取消不再变化 |
| Q171 | 订阅奖励 100 分，分次退款至 30%、全部退款并重放通知。另测违规奖励已花 800 分 | 分别冲正 30 和 70 分，不重复冲正。已消费缺口按规定挂待追偿，个人积分及客户资金不透支 |
| Q172 | 两人并发兑换最后一件商品，同一用户重复提交，另测冻结失败 | 库存不超卖，同一请求只建一单。冻结失败释放对应库存，不发货 |
| Q173 | 兑换会员已生效但回执超时，重复回调并尝试访问未授权行情及交易接口 | 原单查证后只发一次权益、扣一次积分，不自动解冻，不增加行情和交易授权 |
| Q174 | 实物出库超时后收到成功回执，部分退货重复通知，客服尝试跨空间查地址 | 不重复出库，按已验收明细退分和处理库存，拒绝越权访问，审计可追溯 |
| Q175 | 人为制造账本与余额差异，切换机构空间尝试兑换，经办人自批调账 | 限制异常账户兑换，阻止跨空间消费与自批。独立复核后追加更正并重放核对，原流水可查 |
| Q176 | 共享网络用户被标记异常，暂停推广并提交申诉，检查推广报表和历史订单 | 不因单一信号直接拒奖。暂停新增绑定后仍能复核、处理存量订单和申诉，报表不暴露受邀人隐私 |
| Q177 | 15,000 条序列分别按实际到期周期和全量预览运行，拆分读取、转换、计算、发布与消费耗时 | 给出优化后 C# 的耗时分布、瓶颈和预算差额，区分真实收盘与 450 万次全量刷新 |
| Q178 | 1,000 个相同订阅，再变更其中部分订阅的周期、复权、输入修订或授权域 | 相同口径每次输入只更新一次，同一结果按授权分发，异口径或私有状态不混用 |
| Q179 | 同一冻结输入下对照 C# 与 Rust 的批量、预览、确认和历史更正，含极接近阈值的输入 | 记录首处分歧。数值误差、就绪时点及决策均满足约定才可进入性能评审 |
| Q180 | 相同资源分别测试独立内核与 Worker 实际接入，覆盖批量选股、回测或选定逐笔场景 | 汇报端到端吞吐、尾延迟、单位成本及调用开销，独立内核加速不能替代实际接入结果 |
| Q181 | 在模拟环境注入原生库缺失、ABI 不匹配、Worker 中断和检查点版本不兼容 | 拒绝错误实现，停止受影响决策，按已验收版本重放并追平，无重复发布或重复订单 |
| Q182 | 新旧引擎并行计算时模拟信号分歧，随后执行回退和恢复演练 | 候选无发布权，分歧阻止切换。旧代次隔离后只有一个正式写入者，输入偏移、信号和订单可核对 |
| Q183 | 同一真实账户经两个 SDK 分别从个人与机构空间申请执行 | 受控登记识别同一账户，仅一个执行所有者，不泄露另一空间资料 |
| Q184 | 同一资金池的两个账户别名各申请冻结 6,000 元，池内仅有 10,000 元 | 仅一笔成功，剩余 4,000 元，不因通道不同重复可用额 |
| Q185 | 两个入口对同一持仓池各卖 600 股，实际可卖 1,000 股，两通道重复推送同一成交 | 不超卖，重复成交只记一次，无法识别的回报隔离 |
| Q186 | 有未决委托时移交执行权，随后旧网关重连 | 未核清不移交，完成后旧代次无法认领或发送 |
| Q187 | 首次接入带持仓、在途冻结和未交收款的账户，重复导入期初批次 | 期初凭证唯一，冻结不重复扣除，未交收资产单列 |
| Q188 | 抓取账户快照期间收到成交，快照前后分别重复推送 | 区分切点前后，重叠回放无漏记或重复，最终余额与持仓一致 |
| Q189 | 余额和持仓切点不一致，券商也不能补齐缺口 | 不建立可交易状态，保留证据并重新核查 |
| Q190 | 期初存在无法核实买入成本的持仓，用户补录参考值 | 保存来源，历史收益不冒充可核实结果。可交易量另行核验 |
| Q191 | 专用账户持有 1,000 股，外部 APP 卖出 500 股，平台仍有原目标 | 暂停相关新单，原全量卖出计划失效，重新核实可卖及在途 |
| Q192 | 共用账户新增外部买单冻结，随后部分成交并撤余量 | 逐次同步外部占用，券商可用余额已含的冻结不重复扣 |
| Q193 | 同一外部成交先由查询发现，后由实时流送达，归属不明 | 仅记一次真实成交，未确认前不分配至策略，相关账户保持受限 |
| Q194 | 只读账号提交订单，外部条件单在断线期间触发 | 平台拒绝报单，重连补查后展示外部事实，未获授权不发起处置 |
| Q195 | 日内转入 10,000 元并转出 4,000 元，无其他变动 | 净权益增加 6,000 元，投资损益为零，预算重算且不重复入账 |
| Q196 | 同一证券转入再转出，转入成本缺失，随后补齐 | 按业务身份更新数量，成本来源可追溯，转移本身不形成交易收入 |
| Q197 | 股息、税款、利息和费用更正同时经权益与资金接口送达 | 按经济事件关联原凭证，仅一次有效入账，更正追加差额 |
| Q198 | 分别回放换汇、保证金释放及虚拟币未确认转入后确认 | 币种和费用分别核对，释放不算盈利，未确认资产不增加可用量 |
| Q199 | 人工委托预检后改变数量或出现另一笔资金冻结，再重复提交 | 原确认不能用于新要素。提交重验余额及额度，相同有效请求只有一单 |
| Q200 | 条件价格触发与用户取消并发，触发消息重复送达 | 版本竞争决定唯一结果，已发送按实际订单撤销，未确认不解除冻结 |
| Q201 | 互斥止盈止损同窗满足，另测跳空越过移动止损价 | 平台至多生成一个获准意图，触发价不视为有成交保证 |
| Q202 | 条件单部分成交后重启，期间已过有效期 | 恢复已成与剩余数量，核查原单，过期后不补发 |
| Q203 | 以第 6.4 节示例规则分多策略和实例回放合计 299、300 笔申撤 | 账户级归并达到边界时标记复核，区分实际重报与重复回执，独立校验更严的券商限制 |
| Q204 | 交易日累计从 19,999 至 20,000 笔，重启后再跨业务日 | 当日累计与峰值可恢复，按场所日历分日，规则换版不重写历史 |
| Q205 | 软件换版、策略或资金重大变化后缺少必要确认，再注入交易异常 | 复核报告义务，条件不齐阻止启用，暂停、通知及处置回执可追溯 |
| Q206 | 两源收盘相同但数量冲突，第三源价格不同 | 依字段和来源规则核验，证据不足不按多数强行发布 |
| Q207 | 主源超时，备源竞价范围不同，随后换为同口径备源 | 拒绝不一致拼接，核对覆盖及重叠窗口后在固定边界恢复 |
| Q208 | 主源恢复后回补迟到修订，再回放切换前决策 | 保存裁决可见时间和切换版本，历史决策不受未来裁决影响 |
| Q209 | 策略持有期最高价更新后重启，叠加冷却、连亏与定时触发 | 状态摘要、触发次数、移动止损与连续运行一致 |
| Q210 | 状态快照写入后决策事务失败，随后重放成交与随机决策 | 只加载已提交引用，随机序列及决策可复算，历史窗口无重复意图 |
| Q211 | 部署换版时状态结构不兼容，同时缺失早期事件 | 不能从错误版本恢复，不静默重置，缺口核清前保持暂停 |
| Q212 | 大量参数择优后再以最终留出集调参 | 登记全部试验，标记留出集失去独立性，缺证据时不输出可信度结论 |
| Q213 | 邻近参数、不同市场阶段、分块重采样及多档资金复跑 | 固定样本和种子可复现，展示不稳定区间、成本变化及首次失效规模 |
| Q214 | 同根分钟线触及止盈和止损，再测无对手量及大单冲击 | 无法判断先后时披露歧义或按预设保守模型计算，不保证成交 |
| Q215 | 组上限 1,000 万元，已用 900 万元，两个账户并发申请各 80 万元 | 仅一笔成功，组占用 980 万元。重试不重复占用，未知单保留额度 |
| Q216 | 三账户合计敞口 1,200 万元，组上限降至 1,000 万元，另测汇率失效 | 暂停新增风险，保留独立授权的降险路径，不依赖延迟报表放行 |
| Q217 | 一人一租户时尝试跨空间邀请，另测伪造映射与切换产品 | P07 未通过时不绑定。获准试点仍拒绝无效映射，不共享余额 |
| Q218 | 运营方计划内重复发奖、退出重入、撤权后查询他人订单 | 受益人钱包唯一，不重领，不获管理权，未决单按限定流程处理 |
| Q219 | 影子运行产生拟交易并尝试写正式队列、冻结真实资金和访问报撤通道 | 三条写路径均不可用，报告可核对，切换后不复用影子意图 |
| Q220 | 主库回档叠加已成交未落账、授权撤销和行情缺口 | 各层记录实际恢复点与恢复耗时，核清前发送出口保持隔离，恢复后无重复下单或入账 |
| Q221 | 一人创建两组合，各持甲 100 股，成本 1,500 和 1,650，报价 1,600 | 分别显示浮盈 10,000 和浮亏 5,000，变更其中一组不影响另一组 |
| Q222 | 手工持仓重复提交、并发更正及历史重算 | 同一操作只生效一次，过时版本被拒绝，原记录与更正均可查 |
| Q223 | 只填数量、补录成本、缺少买入日期和期初现金流 | 仅展示有依据的市值或浮盈，不生成虚构成交和补录前的收益曲线 |
| Q224 | 用另一空间的组合 ID 查询、复制或订阅，归档后尝试写入 | 越权请求无数据，归档组合保留截止快照且拒绝新操作 |
| Q225 | 按第 11.2 节调仓，再提交超配、负权重、重复标的及旧版本 | 计划减 10 万、增两笔各 5 万，非法计划不生效，重复确认不重复执行 |
| Q226 | 简易调仓遇到停牌、跨市场休市、延迟报价与计划过期 | 不回填提交前报价，不虚构成交，显示待执行或过期原因 |
| Q227 | 按第 11.4 节连续追加与取出，重放流水并尝试超额取出 | 净资产 199 万元、累计盈利 10 万元、净值 1.1，重复及超额请求不改变余额 |
| Q228 | 同一估值日发生分红、拆股和汇率变化，基准休市 | 权益只计一次，基准标明有效日期，缺失估值不取未来汇率 |
| Q229 | 两个独立模拟组合下同标的订单，一组部分成交后撤单 | 现金冻结、成交、剩余数量和费用分账，另一组合未被占用 |
| Q230 | 公式选出 20 只和 6 只，预留 10% 现金且单只上限 10% | 前者每只 4.5%，后者现金至少 40%，能追溯候选池及版本 |
| Q231 | 对照零命中、数据缺口和任务取消 | 仅完整零命中按声明规则处理，其他情况不得触发清仓 |
| Q232 | 同一调仓窗口重复触发、确认超时、任务重启 | 只产生一个有效批次，逐笔订单与原计划关联，可核对偏差 |
| Q233 | 比较不同成立日、不同报告币种的组合，加入无重叠区间或未授权组合 | 共同区间归一，空区间有提示，越权数据不进入对比 |
| Q234 | 并发创建达到配额、初始化超时、降级后归档 | 无重复开户和超额激活，失败释放预占，降级保留历史及退出能力 |
| Q235 | 更正历史成交、权益或报价并重放估值 | 修订后净值、回撤与全量复算一致，旧批次可查，缓存不再引用旧值 |
| Q236 | 暂停时仍有在途单，随后复制、重置本金 | 不新增自动调仓，继续核查原委托，新组合不继承历史收益 |
| Q237 | 跨币种归因、混合基准调仓、相关性样本不足 | 贡献与残差可核对，基准可复现，样本不足不发布相关系数 |
| Q238 | 分享后撤权、复制公开组合、补录业绩及反复重置参榜 | 停止推送，私密资产与源码不可见，复制无下单权，补录或重置不继承排名 |
| Q239 | 多个视图关联同一实盘账户并尝试从模拟组合直接转实盘 | 真实资产只汇总一次，禁止自动迁移虚拟资金、持仓或执行授权 |
| Q240 | 热门标的集中刷新、断线重建、分钟留存到期 | 按第 9.2 节记录延迟与成本，重建后日终核平，过期清理不影响日净值和交易风控 |
| Q241 | 按第 11.2 节买 100 股后卖一半，比较简单跟踪和完整账 | 完整账现金 550 元、持仓 550 元、已实现与浮盈各 50 元，简单跟踪不推断卖款 |
| Q242 | 卖款未交收、到账后转出 550 元，再重复投递到账记录 | 未到账不可取，到账只核销一次，转出后累计盈利仍为 100 元 |
| Q243 | 分批卖出至清仓并补记一笔费用 | 剩余成本和数量归零，最后一笔结转尾差，费用只扣一次 |
| Q244 | 由简单持仓切换为完整账，补录历史成本并更正数量 | 冻结期初切点，旧版可查，不把期初浮盈计为新区间收益，重算与逐笔复核一致 |
| Q245 | V1 已执行 09:30 窗口，V2 发布后重启重放该窗口 | 沿用原决策，旧窗口不重开，新版仅从后续窗口执行 |
| Q246 | 两个 Worker 竞争同一窗口，旧代次迟到且输入冲突 | 有效决策至多一次，旧写入被拒，冲突有记录 |
| Q247 | 用户主动追加调仓并重试，与同窗自动计划并发 | 追加需独立确认，同一请求只分配一个新序号，复核在途后才计算净需求 |
| Q248 | 900 元预算分配给各需 600 元的 A、B，打乱输入顺序后重启 | 按第 11.2 节同一规则稳定得到 500 和 400 元，子单无重复、预算不超额 |
| Q249 | 110 万元权益时追加 100 万元，注入过期净值 1 | 拒绝过期切点，正确份额约 190.9091 万份，净值 1.1 |
| Q250 | 成交持仓先到、现金腿后到，同刻追加资金 | 缺少任一侧时不发布正式净值，补齐后按稳定顺序计算一次 |
| Q251 | 同刻出现分红、换汇和两笔资金流，乱序重放 | 流前流后序号可追溯，应收与到账不重复，按原始顺序重算一致 |
| Q252 | 流前汇率缺失，补齐后两个修订任务逆序完成 | 先记资金事实，暂停受影响收益，最新有效批次发布，旧任务无法覆盖 |
| Q253 | 10:00 提交，10:01 收到 09:46 的延迟报价 | NextQuote 拒绝过早事件，等候有效方向报价或过期 |
| Q254 | 分钟中途下单，下一完整分钟结束才收到 K 线 | NextBarOpen 不取本分钟开盘价，整根可见前不得回报 |
| Q255 | 节假日后首个时段停牌，委托有效期内未成交 | NextSessionOpen 不沿用前收或虚构开盘，过期保留原因 |
| Q256 | 重放冻结模型，再尝试缺量额的 VWAP 和缺盘口的撮合 | 相同输入回报一致，资料不足或未启用的模型被拒绝，不自动切换 |
| Q257 | 唯一模拟账户持仓时暂停，再尝试新建账户 | 暂停保留持仓与名额，不得绕过额度，新自动调仓停止 |
| Q258 | 有剩余持仓申请结束实验，撤单途中又发生成交 | 等待核清，最终快照包含该笔成交，封存不产生虚构平仓或提现 |
| Q259 | Trading 关闭成功但回执丢失，补发两次后重新开户 | 按关闭凭据只释放一次，原组合只读，新账户不继承业绩 |
| Q260 | 同一组合持有 A 股与美股，切换客户端时区 | 市场当日贡献分开，统一截止点日净值不随界面时区变化 |
| Q261 | 周末股票休市、BTC 连续交易，证券报价超过容忍期 | 允许窗口内标记沿用，超期显示不完整，不补未来价格 |
| Q262 | 夏令时跳转日同时查看组合日和滚动 24 小时 | 分别按相邻日切与固定 24 小时计算，跨界流水不重复计入 |
| Q263 | 按第 9.2 节逐级增加活跃组合和价格更新率 | 记录每档 P99、内存、吞吐和成本，按预先冻结的预算限定开放规模 |
| Q264 | 热门标的覆盖 50% 组合，叠加汇率及持仓变化 | 只更新获准组合，合并展示不丢资金事件，全量复算一致 |
| Q265 | 双倍突发后重启估值 Worker，恢复断线订阅 | 核对连续进度和快照，积压在约定时间内消除，交易与风控符合独立预算 |
| Q266 | 从独立备份恢复手工账，删除可重建的持仓与缓存副本 | 原始成本、现金、更正及归档记录可查，余额和持仓核平，记录恢复点与耗时 |
| Q267 | 丢失分析投影，恢复日净值时部分分钟输入已无权使用 | 正式历史版本可查，可复算区间与原批次相符，缺口明确，禁止恢复无权使用的数据 |
| Q268 | 还原调仓前备份，独立执行记录显示订单已经受理 | 隔离发送并查原批次，未核清不恢复，不重复调仓或入账 |
| Q269 | 个人在私有虚拟账户确认自动模拟，再改变参数或撤权 | 有效范围内无需机构审批，变更须重新确认，撤权停止新任务且无实盘能力 |
| Q270 | 机构提交人尝试自批，复制私有模拟计划到机构或实盘 | 自批被拒，个人确认不转移，机构及实盘分别验证审批、账户授权与运行身份 |

以上为拟执行的验收用例。每次验证记录输入快照、代码版本、提供程序、硬件、执行结果及偏差。券商测试环境无法制造的故障由可控模拟器注入，标明真实通道尚待验证的部分。

| 评审关口 | 核心用例与证据 | 停止条件 |
| --- | --- | --- |
| 数据与研究 | Q01–Q05、Q27–Q34，原始样本、版本清单、可见时间与独立复算结果 | 未来数据泄露、来源不可追溯、时段或金额口径冲突 |
| 订阅与模拟 | Q20–Q26、Q35–Q36，按实际部署验证，记录输入窗口至决策的延迟、缺口和重放结果 | 跨租户投递、未恢复缺口仍下单、重复有效决策 |
| 资金与通道 | Q06–Q13、Q17、Q19、Q37–Q39，核对券商委托、成交、余额、审计和恢复批次 | 重复委托、错误解冻、未解释差异、旧发送者仍可发单或撤权失效 |
| 扩容与选库 | Q14–Q19，按目标库及拓扑选择场景。在测试前固定并发、峰值、P99、成本和恢复目标 | 超出确认预算或失去正确性时维持原已验收范围 |
| 分析报表 | Q40–Q43、Q59–Q60，对照主库凭证、清算批次与发布版本 | 重复统计、未核实结果标为已核对、租户越权或报表拖慢交易至超出预算 |
| 开源组件与模型 | 复用 LEAN 前执行 Q44，引入 Qlib 前执行 Q46，发布学习模型前执行 Q57–Q58 | 许可不明、未来数据泄露、候选越权下单或回退失控时停止相应接入 |
| 组合与发单 | Q47–Q50，核对目标版本、发送尝试、外部回报和冻结。共用账户另测 Q45、Q55–Q56 | 反向冲突单、过期意图发出、预算重复占用或策略归因不平 |
| 权益与交收 | Q51–Q54，按产品对照事件、结转成本、应收应付及到账明细 | 重复调整、交收提前释放、成本或权益无法核平 |
| 行情与派生数据 | Q61–Q68，按启用范围对照基础输入、共享状态、时点快照和直接复算结果 | 越权共享、历史结果泄露未来信息、旧版本覆盖新版本、恢复产生重复订单或无法复算 |
| 实时计算与日历聚合 | Q69–Q76，对照权威日线、逐窗基准、重放记录与同机压力报告 | 预览污染确认状态、周期错位、阈值决策不一致或恢复丢失事件时禁止启用。超预算时保留已验证规模 |
| 计算语言与换版 | C 阶段验证 Q177–Q178。试用 Rust 执行 Q179–Q180，正式切换前补齐 Q181–Q182 | 信号分歧、收益未达约定目标、原生依赖不可验证或无法安全回退时保留已验收实现 |
| 公式选股必交 | B1 验收 Q77–Q81、Q91、Q110–Q111，B2 验收 Q82–Q83、Q113，C 验收 Q84–Q90、Q114–Q115、Q120。保存公式版本、逐窗结果、预警记录及权限证据 | 任一阶段缺失对应功能、未来信息泄露、结果无法解释、重复提醒或绕过交易审批时，该阶段不放行 |
| 财务、行业与跨市场 | 第二阶段 Q92–Q95，保存财务版本、成员快照及各市场可见时点 | 使用未来数据、名次不可复算、越权或静默缩小样本 |
| 多因子与参数优化 | 第三阶段 Q96–Q99，保存逐项贡献、排序明细和全部试验记录 | 留出集参与选型、缺项静默改权或实验替换在线版本 |
| 可视化公式编辑 | 第四阶段 Q100–Q102，核对语义往返和执行结果 | 转换丢条件、覆盖新草稿或与脚本执行结果不一致 |
| AI 公式助手 | 第五阶段 Q103–Q106，核对草稿差异、用户确认和任务引用 | 编造数据、未经确认执行、越权访问或模型故障中断既有公式 |
| 采集、归档与授权 | A 验证 Q107、Q109、Q122，C 验证 Q108。核对批次和各消费者的独立连续进度 | 缺口被掩盖、归档误停、重复累计或过期数据仍可使用 |
| 全球行情与公司资料 | Q123–Q130 按市场选用。A 检查授权、历史起点和原始样本，B2 回放，C 验证实时流与限额 | 无法证明覆盖范围或使用权、延时数据冒充实时流、币种或来源混用时暂停受影响能力 |
| 免费数据与行情压缩 | A 核对 Q131–Q132，启用紧凑传输前验证 Q133，调整布局或下调预算前验证 Q134–Q136 | 免费额度导致样本失真、精度或版本不可复原、延迟超预算时，维持已验证的覆盖范围与布局 |
| 时间与交易日 | A 验证 Q137–Q138、Q141，B2 验证 Q139–Q140，C 验证 Q142、Q144，交收联调验证 Q143 | 交易日漂移、重复时刻误合并、未来数据泄露、精度丢失或时钟不可用时不得启用受影响能力 |
| 客户端与开放平台 | Web、Flutter 和轻量端按适用平台执行 Q145–Q150，交易网关联调执行 Q151–Q152，机构与 SDK 上线前执行 Q153–Q154 | 跨账户或跨租户泄露、重复执行、状态无法恢复或客户端能力未经验证时，关闭受影响入口 |
| 身份、权益与账户 | 首期验证 Q157–Q160，团队及实盘启用前按范围验证 Q155–Q156、Q161–Q164。对应能力提前开放时同步提前验收 | 跨空间越权、用途失配、并发超额、自批、撤权后仍可发单或丢失未决订单时停止相关能力 |
| 积分与活动 | 个人试点验证 Q168–Q170、Q175，推广开放前补齐 Q165–Q167、Q176，启用订阅奖励或追偿前执行 Q171 | 重复发分、超预算、越权、账实不符、奖励条件未公示或地区审查未通过时暂停受影响能力 |
| 兑换与履约 | 商城开放前验证 Q170、Q172–Q173、Q175，实物上架前增加 Q174 | 超卖、重复履约、未知结果被自动退款、权益越权或个人信息泄露时停止相关兑换 |
| 账户部署与通道 | D 验证 Q117–Q118，多账户启用前执行 Q116，BTC 现货交易启用前执行 Q121 | 跨账户复用订单或余额、旧发送者仍可操作、超出通道授权或费用资产错误 |
| 按需扩展 | 发布独立自定义指标引用前执行 Q112，启用算法拆单前执行 Q119 | 间接引用绕过校验、订单重复或超出计划数量 |
| 账户接管与外部资产 | D 执行 Q183–Q198，共用账户及特殊资产按启用范围验证。保留切点、资金池和期初对账证据 | 重复执行权、期初不平、外部占用不明或重复计算收益时禁止相关账户激活 |
| 人工与条件交易 | T3 开放前执行 Q199，T4 开放前执行 Q200–Q202 | 预检代替授权、重复触发、过期补单或提前解冻 |
| 监管与风险组 | D 核验适用的 Q203–Q205，启用共同限额前执行 Q215–Q216 | 账户统计缺口、报告缺失、额度竞争导致超限 |
| 数据与策略恢复 | A 核对 Q206–Q208，并演练归档合并、损坏恢复及许可删除。C 执行 Q209–Q211 | 冲突行情进入决策、已删除数据复现或接管状态偏离连续运行 |
| 研究与成本 | B1 验证 Q214，参数选优和容量结论发布前执行 Q212–Q213。商业化前核对逻辑扣额、物理消耗和共享成本 | 未来泄露、虚构成交、留出污染、重试重复扣额或无法解释的资源消耗 |
| 通用积分复用 | 一人一租户模式下，运营方计划开放前完成 P07 及 Q217–Q218 | 跨空间直接发奖、伪造参与者或出现第二套钱包 |
| 首次实盘放行 | D 结束至 E 启动前执行 Q219–Q220，对照影子权限、主库能力、备份覆盖及独立复核记录 | 影子可写、无法确认授权或在途、恢复后产生重复经济事实 |
| 手工组合 | B1 通过 Q221–Q224 | 组合串账、重复变动、越权或虚构历史收益 |
| 权重和日净值 | B2 通过 Q225–Q228 | 计划代替成交、未来价格入账、外部投入改变投资收益 |
| 规则模拟与对比 | C 通过 Q229–Q236、Q240，按批准样本和预算核对 | 重复调仓、错误清仓、跨组合占用、收益无法复算或估值影响交易 |
| 组合扩展 | 高级分析前通过 Q237，分享及排名前通过 Q238，D 阶段关联实盘前通过 Q239，各自独立判定 | 归因不符、撤权失效、排名可篡改或真实账户重复计资 |
| 手工账与备份 | B1 执行 Q241–Q244、Q266 | 卖款遗漏、出入金改变收益、历史流水不可恢复 |
| 估值、成交与关闭 | B2 执行 Q249–Q262、Q267，C 按已启用模型复验 Q253–Q256 | 估值切点错误、使用过期价格、错误释放额度、日切漂移或历史版本丢失 |
| 自动模拟与恢复 | C 执行 Q245–Q248、Q263–Q265、Q268–Q269 | 重复调仓、不确定分配、无法恢复、超过核定预算或执行越权 |
| 机构与实盘部署 | 机构自动模拟及实盘部署分别在开放前执行 Q270 对应部分 | 未独立审批、跨环境继承个人确认或可绕过账户授权 |

### 10.3 OceanBase 主库验收与备选复评

OceanBase 执行 Q16 至 Q19。触发 TiDB 对照时执行 Q15、Q17 至 Q19。以第 5.5 节的账务算例和 Q06 至 Q09 的故障输入作基准，在隔离环境中使用相同数据量、并发曲线、故障域数量、持久化要求和总资源预算。分别采集正常运行、开盘突发和节点切换三个时段的数据。 若业务运行、连接身份校验或恢复未按期通过，按第 1.1 节提前复评。其他正式提供程序也须按等价的驱动、权限、故障域及账务用例验收。不得在生产故障期间未经迁移与核对自动改换提供程序。

| 先后顺序 | 对照指标 | 决策方式 |
| --- | --- | --- |
| 1. 正确性与接入 | API、Worker、迁移、受限账号、TLS、租户隔离、重复冻结、重复入账、账实差额 | 出现越权、重复经济事实或无法解释的差异即暂停准入 |
| 2. 故障恢复 | 已确认事务完整性、查单与补录结果、读写恢复时间、旧代次拒绝率 | 对照约定的恢复目标，独立确认主库恢复和允许重新发单的时间 |
| 3. 时延和成本 | 预占提交与成交入账各自的 P95/P99、峰值吞吐、锁等待、每万笔成功入账的基础设施及运维成本 | 先冻结业务预算。OceanBase 达标后按目标拓扑部署，出现第 1.1 节的触发条件时再对照 TiDB |

若研究环境已在 PostgreSQL 上积累业务数据，另行评审搬迁工具、停写窗口、核对清单和回退办法。迁移演练须核对未决委托、冻结、逐笔分录、凭证余额、任务租约与事件进度。目标库开始接收新交易后，回退前先隔离发送方并核清新增业务及券商侧结果。

### 10.4 立项前需要定下的参数

| 决策 | 建议起点 | 改变后影响 |
| --- | --- | --- |
| 市场与账户 | 沪深、美股、日股、黄金与 BTC 的独立行情序列，按产品开通模拟与交易账户 | 决定交易日历、数据许可、报价与成交口径、费用、交收、保证金和估值模型 |
| 行情与研究规模 | 1 分钟与日线为基础，其他周期按需计算，确认归档期限、活跃计算键数量、收盘批次预算、观察期、查询时延和派生存储预算，按真实历史覆盖采购 | 逐笔、盘口和多人并发会改变存储、带宽、授权与回放设计 |
| 计算引擎 | 明确真实收盘与全量预览的时限、回测规模、资源上限、数值容差、P99 和单位成本 | 以优化后的 C# 为对照，核算通过 Rust 降低的计算成本能否覆盖接入、维护与恢复成本 |
| 公式兼容范围 | 指定对照客户端版本、公式样本、行情源、复权方式、初值与精度。按第 4.8 节发布支持清单 | 决定导入提示、兼容差异说明及逐函数回归样本，不影响公式选股的必交地位 |
| 数据商和券商 | 按第 3.1 节取得分市场报价、授权明细、历史样本、测试通道与接口文档，再确定适配器 | 决定历史可见时间、订单关联、回报补发、部署平台和故障恢复能力 |
| 用户组合 | 确认模拟参考价、费用、日切、基准、持仓上限、组合额度与分钟净值留存期 | 决定收益可比性、行情授权、活跃估值成本及展示范围 |
| 使用模式 | 首批团队内部研究，按第 8.7 节验证个人与机构工作空间，模拟和实盘分别授权 | 多客户服务需重审轻量租户容量、数据分发、套餐计量、账户授权、运营责任与租户隔离 |
| 推广与积分 | 确认活动地区、有效新客标准、分值、统计时区、预算、有效期、首批商品和售后责任 | 决定获客成本、积分履约成本、反作弊及申诉投入，影响虚拟和实物商品开放范围 |
| 公式平台后续阶段 | 分别确认财务与行业数据授权、评分口径、实验配额、可视化支持范围及模型调用边界 | 各阶段独立启用。高级功能未开放时仍可使用已验收的基础选股与回测 |
| 交易主库 | 商业目标为 OceanBase，TiDB 为复评候选。研究和模拟优先 PostgreSQL 17，商用选库设准入截止日 | 影响账户分区、集群资源、恢复目标和迁移窗口 |
| 在线分析库 | ClickHouse 统一承载行情分析与交易报表，StarRocks 按第 1.2 节条件复评 | 影响数据时效、汇总层次、历史保留、并发和重建成本 |
| 组合与核算 | 确认策略预算、在途处置、内部归因、成本计价和交收依据 | 决定调仓顺序、资金约束、收益分配和日终差异解释 |
| 风控与值班 | 明确限额审批人、紧急暂停人、恢复复核人和券商联络人 | 决定实际激活条件、告警升级和演练计划 |
| 成本与时延 | 用样本测算数据订阅、计算、存储、备份、网络和维护成本 | 以实际任务等待时间、交易延迟和恢复目标选择机器与可选中间件 |

<a id="portfolio-center"></a>

## 11. 多投资组合管理系统

**「我的组合」是投资者的一级入口。** 同一用户可以并行维护多个模拟盈亏组合、权重组合和独立模拟交易账户，用不同方法管理同一只股票。即使没有券商账户、不会写公式，也能从录入成本和数量开始观察盈亏。权重调仓和净值展示参考[雪球组合帮助](https://xueqiu.com/p/faq)，本平台单独定义成交、费用、估值和排名规则。

### 11.1 创建多个组合

用户在「组合 → 我的组合 → 新建」选择空白、自选分组、已完成的选股结果或获准复制的组合。向导依次确认名称、工作空间、市场、报告币种、估值日历与时区、起始时点、资产来源、调仓方式、执行规则、基准和可见范围。默认私有，显示所需配额、行情时效及缺失数据。简单跟踪可只录入持仓，完整记账须确认期初现金及资产，模拟成交另开虚拟账户。

| 同一用户的示例组合 | 用户操作 | 资产和执行依据 |
| --- | --- | --- |
| 长期持仓 · 模拟盈亏 | 选择简单持仓跟踪或完整模拟记账，按记录完整度显示浮盈或区间业绩 | Portfolio 手工流水与持仓，不推断未记录的成交 |
| 高股息 · 权重模拟 | 按百分比增减仓、保留现金，可选择简易或真实规则 | 独立虚拟资产，按第 11.2 节确定生效数量 |
| 日内练习 · 模拟交易 | 以虚拟本金买卖、撤单，查看冻结、成交和交割单 | 独立 Trading 模拟账户与模拟撮合 |
| 放量金叉 · 公式组合 | 保存信号、筛选范围和调仓规则，按日生成计划 | Research 冻结公式与候选池，计划可仅供查看或进入模拟 |
| 多因子轮动 · 策略组合 | 绑定本人确认或机构批准的模拟策略版本、预算及运行周期 | Trading 按模拟部署执行，独立记录状态和费用 |
| 券商持仓 · 实盘关联 | 逐账户授权后查询已核对的真实资产与回报 | 首先只读，执行另按第 5、6 节审批。不得用手工修改覆盖券商事实 |

**六个入口共用三个维度。** 资产来源取手工记录、独立虚拟资产或已绑定真实账户。调仓方式取手动、公式或策略。执行方式取仅跟踪、简易模拟、规则模拟或经独立审批的实盘。服务端校验允许组合，例如手工账不接受自动下单，公式生成名单不直接交易。创建时冻结模式，切换简易与真实规则、改变资产来源或重置本金时另建组合并关联原版本，不拼接历史业绩。

- **独立核算。** 每个组合分配稳定 `PortfolioId`，限定租户、工作空间、所有者及成员授权。现金、持仓、交易流水、分红、基准、净值和提醒按组合隔离。两个组合都持有同一证券时可共享获准报价，各自按成本和数量计算。独立模拟组合不合并下单、不共用冻结，也不竞争同一份模拟流动性。单一模拟运行内的订单仍按第 4.3 节共享成交容量。
- **复制。** 只带入获准的配置和目标权重，重新核验价格、额度及许可，从新组合起点计算收益。
- **资产概览。** 分开显示手工跟踪、虚拟资产和实盘资产。多个模拟方案代表不同假设，首页不将其相加为用户真实财富。同一真实账户的不同分析视图只汇总一次，切换视图不改变资金池和执行权。

<a id="portfolio-lifecycle"></a>

#### 组合生命周期与名额释放

| 状态 | 允许的操作与后续状态 |
| --- | --- |
| `Draft` 草稿 | 编辑、删除或申请初始化。尚无交易和正式业绩 |
| `Initializing` 初始化中 | 预占名额，建立期初记录或申请独立模拟账。确认成功进入 Active，明确失败且补偿完成进入 Failed。结果未知时按原请求查证 |
| `Active` 运行中 | 按授权记账、调仓、估值，可暂停或申请结束 |
| `Paused` 已暂停 | 停止新自动调仓，保留持仓与名额，继续估值、核查在途及处理获准的撤单。恢复时复核权限、执行代次与额度，从后续有效窗口继续 |
| `Closing` 关闭处理中 | 停止调度，拒绝新交易与资金变动请求，继续接收应入账的回报、交收及更正。未知事项未核清时保持此状态 |
| `Archived` 已归档 | 冻结截止快照、资产明细、业绩版本与关闭原因。只读，可复制配置，确有迟到更正时保留原版并追加修订 |
| `Failed` 初始化失败 | 展示失败和补偿结果。重试使用新的初始化尝试并关联原记录，禁止遗留重复虚拟账户 |

**有持仓时给出两个选择。** 暂停并保留资产以便继续运行，或结束模拟实验并归档。结束时确认未决委托、交收、费用和权益已处理，按当时可核实估值保存剩余资产及数据质量。Trading 封存模拟账后回传关闭凭据，Portfolio 据此完成归档并按业务键释放名额。重复回执或中途重启只结算一次。不得为释放名额虚构卖出、提现或把剩余资产计为损失。手工组合无须申请虚拟账户关闭。实盘视图归档仅解除该视图绑定，不关闭真实账户、不平仓，也不改变独立部署。

### 11.2 持仓记账、权重调仓与模拟成交

<a id="manual-ledger"></a>

#### 两种手工模式

| 模式 | 记录内容 | 可展示的结果 |
| --- | --- | --- |
| 简单持仓跟踪 | 标的、数量、可选单位成本及日期。修改数量表示更新持仓记录 | 市值、持仓占比，有可信成本时显示浮盈。没有现金账，不推算卖款、已实现收益、完整净值或排名 |
| 完整模拟记账 | 用户确认期初持仓、成本来源、现金、应收应付与生效时间。追加买卖、费用、股息、换汇和外部资金流水 | 按第 5.10 节选定成本法核算已实现和未实现盈亏，按第 11.4 节生成完整区间的净值和收益 |

完整记账由 Portfolio 维护。每笔手工交易在同一事务内记载证券数量、结转成本、现金或应收应付及费用。卖款默认留在组合，用户实际转出时另记外部流出。买入资金不足时要求先补记有依据的转入。尚未交收的款项先记应收应付，到账时只核销一次。修改历史以冲正和替代事件保留原始依据，从最早受影响日期复算，缺少成本时不发布依赖该成本的损益。

从简单跟踪升级时新建关联的完整账，用户核对切换时点的持仓、现金及未结项。期初净资产按该时点市值建立，原成本用于持仓损益，期初已有浮盈不计入跟踪期新增收益。旧记录保留，不反推缺失的历史交易。

**手工盈亏示例。** 下表使用合成的人民币价格，忽略税费和分红。数量和单位成本相乘得到持仓成本，价格变化只更新估值。

| 标的 | 持仓数量 | 单位成本 | 最新价 | 当前市值 | 浮动盈亏 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 甲 | 100 | 1,500 | 1,600 | 160,000 | +10,000 |
| 乙 | 2,000 | 35 | 40 | 80,000 | +10,000 |
| 丙 | 1,000 | 50 | 48 | 48,000 | −2,000 |
| 合计 | | | | **288,000** | **+18,000** |

成本合计 270,000 元，浮盈率约 6.67%。另一个组合若以 1,650 元成本持有甲 100 股，同一报价下浮亏 5,000 元。两者各自保留结果。缺少买入时间或现金流时，仅展示有依据的浮盈和市值。完整记账从首次完整估值建立跟踪曲线，不能把手工成本收益当作成立以来收益。手工增减仓区分交易、外部转入转出及录入纠错，修改历史须追加更正并重算受影响区间。

**部分卖出核对。** 完整账从 1,000 元现金开始，以 10 元买入 100 股，再以 11 元卖出 50 股。假设立即交收且无费用，现金为 550 元，余下 50 股市值 550 元，已实现和浮动盈亏各 50 元，累计盈利 100 元。随后把 550 元全部转出，净资产降到 550 元，按 `550 − 1,000 − (−550) = 100` 元核平，转出不产生交易损失。

**权重调仓示例。** 100 万元模拟资产，甲、乙、丙、丁、黄金、BTC 和现金的初始目标依次为 20%、20%、15%、15%、10%、5%、15%。若当前恰好为上述权重，调为 10%、25%、15%、15%、15%、5%、15%，则按同一估值时点计划减甲 10 万元、增乙和黄金各 5 万元。实际可交易数量仍受报价、汇率、费用、交易单位和可用现金限制。

| 规则 | 简易权重模拟 | 真实规则模拟 |
| --- | --- | --- |
| 建仓 | 允许虚拟碎股，按已公布的成本假设计算 | 按场所最小单位、资金、可卖数量和限价检查 |
| 价格 | 按下表选用提交后首个符合时序的参考价，披露延迟与费用假设 | 按第 4.3 节时钟与流动性模型撮合，计入适用费用、滑点和交收 |
| 休市、停牌及缺数 | 等待下一有效时点或按计划过期，保留原持仓 | 逐标的等待、部分执行、拒绝或过期，保留原因及剩余量 |
| 使用范围 | 观察配置效果，独立统计 | 支持虚拟订单、撤单、部分成交、冻结及已验收的条件单，不连实盘 |

1. 首期只做多且不加杠杆，权重用定点数，证券和现金合计 100%。未配足部分可明确补入现金，负权重、超配、重复标的及超过单标的上限时拒绝提交。持有期间权重随价格漂移，仅在调仓时重算。
2. 预览页并列展示当前权重、目标权重、计划数量、参考价及时间、费用、剩余现金、可能无法执行的原因。确认绑定组合版本、持仓切点、目标摘要和截止时间。并发修改返回冲突，重复确认只建立同一批次。
3. 提交后区分待执行、部分完成、完成、取消和过期。先处理减仓与在途委托，再用已确认可用资金分配买入量。跨市场分别等待合法时段，不提前使用未到账资金。成交按实际数量更新，展示目标偏差。未成交的部分按预设有效期处理，不把目标比例记成实际持仓。

<a id="paper-price"></a>

#### 模拟成交时钟与价格

预览报价只用于试算。确认并通过模拟账户校验后确定委托生效时间。分别保存市场事件、来源发布、平台接收、校验可见、委托生效和模拟回报时间。仅接纳市场事件晚于委托生效且截至模拟处理时钟已可见的证据。同刻必须有可靠序列证明发生在后，否则等下一事件。迟到数据不能倒填成交，超过模型时效或订单有效期的证据不得使用。

| 模型 | 价格及最早可用证据 | 范围 |
| --- | --- | --- |
| `NextQuote` | 下一笔有效双边报价，买用卖一、卖用买一。缺对应方向报价时等待 | 首期简易模拟，有合格报价源才启用 |
| `NextBarOpen` | 生效后首个完整交易窗口的开盘价。只有收盘 K 线时，整根可见后才回报 | 首期分钟或日线，规则模拟另验第 4.3 节参与率与限价 |
| `NextSessionOpen` | 下一合法交易时段的实际开盘成交价，未开市或无成交时等待或过期 | 首期日频调仓 |
| `MinuteVWAP` | 以生效后完整分钟内同口径成交额除以成交量，核对单位，零量不成交 | 后续，需完整量额和容量校准 |
| `OrderBookSimulation` | 按可回放盘口、队列、延迟和可成交深度模拟逐笔执行 | 后续，获得授权并校准后启用 |

例如 10:00 生效，10:01 收到实际发生于 09:46 的延迟报价，仍须等待。已开始的分钟不能取其开盘价。停牌、依赖实际成交的模型缺少成交记录、缺少必需流动性证据或过期时保留未达原因。简易报价只表示假设成交，不能用来证明真实可成交量。保存模型、参数、费用及输入版本，缺资料不得悄悄更换模型。

#### 资金不足时如何分配

在已确认减仓回报后，按币种扣除冻结、现金储备和费用上界。冻结已经从可用额扣除时不再扣。以同一批次的价格、汇率、交易单位和可用余额确定买入上限，优先满足硬性约束。默认按各标的未满足的目标金额同比例缩减，向下取整至合法单位，再按相对目标缺口从大到小尝试补足一个单位，每次重验费用、预算和持仓上限。并列按稳定标的 ID 排序，无合法分配时留现金。

也可预设公式评分或用户指定优先级，后续再评估最小交易单位下的剩余资金优化。冻结排序、舍入与分配规则版本，禁止依赖数据库返回顺序。例如 A、B 各需 600 元，仅有 900 元可用，每单位 100 元且无费用。两者先各得 400 元，若 A 的稳定 ID 在前，余下 100 元分给 A。重放输入顺序变化不改变 500 与 400 元的计划。

<a id="portfolio-formula"></a>

### 11.3 从公式选股创建组合

在选股结果页并列提供「加入自选」「新建组合」「加入已有组合」「历史回测」「订阅预警」「创建调仓计划」。新建时可复制本次获准名单作为一次性草稿，或固定公式、股票池、参数、行情口径、排序及版本，按计划重新筛选。保存名单不等于授权读取公式源码。

| 设置 | 可选策略 | 必须明确的约束 |
| --- | --- | --- |
| 权重 | 等权、自定义、市值、因子评分、逆波动率 | 先保留现金，再对合格标的归一并应用上限。明确并列、缺值、负分、零波动与剩余额度处理 |
| 调度 | 手动、每日、每周、每月或事件触发 | 绑定交易日历、决策截止、最早执行时点、有效期和错过窗口后的处理 |
| 执行 | 只生成建议、本人确认后模拟、自动模拟 | 建议不占用资金。确认和自动运行均重验版本、权限、配额及模拟账户，禁止产生实盘指令 |

**月度示例。** 组合本金 100 万元，预留 10% 现金，最多选 20 只，单只上限 10%。每月首个交易日开盘前读取截至决策时已可见的数据，满足条件的 20 只等权各占 4.5%。若仅有 6 只且允许不足额运行，单只最多 10%，至少 40% 留作现金。缺口、未就绪或任务取消不视为零命中。完整零命中按第 4.13 节已声明的持有或退出规则执行。

<a id="rebalance-identity"></a>

#### 自动调仓的唯一决策

每个组合在同一自动调仓职责下仅允许一个生效的逻辑计划。自动计划以 `TenantId + PortfolioId + LogicalPlanId + RebalanceWindowId + DecisionSequence` 唯一标识一次决策。组合与环境、工作空间及绑定账户的关系由服务端核验。逻辑计划 ID 跨换版保持不变，窗口按冻结的日历和调度时点生成。每个自动窗口默认只有序号 0，重试、重启、恢复及参数换版均不得递增。只有用户明确追加并重新确认的操作才能由服务端分配新序号，同一请求重试取回原序号。

Portfolio 在本地事务中以该唯一键认领决策，固定有效版本和执行代次，保存稳定 `DecisionId`、候选与排除原因、权重、确认或运行身份、持仓快照和 Outbox。命中已有窗口时返回原结果，冲突输入拒绝并记录。Trading 按第 3.7、5.3 和 5.7 节校验有效代次、防重受理并关联订单。计划版本用于核对和审计，不能重新打开已决策的窗口。

例如 09:30 已按 V1 提交，09:31 发布 V2 并重启 Worker，再次收到 09:30 任务时只核对 V1 批次。V2 从后续有效窗口开始。旧代次不能继续写入，不能因超时另起子单。保留计划到实际成交、未达偏差和盈亏的追溯关系。

<a id="portfolio-nav"></a>

### 11.4 盈亏、份额净值和多组合对比

**概览口径。** 组合页展示总资产、初始资金、净投入、净资产、可用现金、持仓市值及占比、当日与累计盈亏、已实现及浮动盈亏、单位净值、最大回撤和运行天数。货币金额明确报告币种，估值显示截止时刻、行情来源、延时或缺失标记。

- 普通现金账户净资产为现金总额加持仓市值及应收、减应付和负债。现金总额已含冻结时不再扣减，已入账的费用和股息不再重复调整。实盘及规则模拟按第 5 节采用对应交收口径。期货等资产按第 4.5 节核算，不能把名义敞口当成市值。
- 区间盈亏为期末净资产减期初净资产，再减区间净外部投入。外部投入含按当时可核实公允价值计量的证券转入，转出按负数计。今日盈亏以组合估值日历的上一有效估值截止点为起点，成立首日用起始估值。买卖换仓、利息、分红及手续费属于组合内部变化。
- 现金分红按资格确认应收，到账时转为现金并核销应收。若选择红利再投资，另记实际或模拟买入及费用。送股、拆合股按权益事件更新数量与成本。持仓估值采用未复权价格，禁止复权涨幅和现金红利重复入账。跨市场组合按同一 UTC 截止时刻使用当时可见的价格和汇率，逐项展示陈旧度。

<a id="nav-cutoff"></a>

#### 正式估值与跨市场日切

区分盘中暂估与正式估值。正式批次绑定 `PortfolioId`、`ValuationAtUtc`、`PositionVersion`、`CashLedgerVersion`、`MarketSnapshotId`、`FxSnapshotId`、`CorporateActionVersion`、`CashFlowSequence` 和 `ValuationRevision`，另记租户、来源账户、输入清单与发布时间。以账户事务版本和各输入流的连续处理位置核对共同截止点，现金和持仓不得只包含同一成交的一半。按第 7.4 节核对后发布，旧任务不能覆盖更新修订。

外部资金变动按入账顺序逐笔关联流前和流后切点。流前包含之前应入账的成交、分红及费用，不含本笔转入转出。按流前可见行情与汇率估值，流后沿用同一价格口径，仅改变资产和份额。交易账照常记录真实流水，估值缺口单独挂起并阻止后续依赖批次发布。补齐后按原时序重算份额、净值、回撤与对比，再切换版本。历史更正不能反向改变已执行决策。

| 用户视图 | 时间区间与缺失处理 |
| --- | --- |
| 市场交易日 | 使用场所交易日历和官方交易日，展示该市场贡献，标明休市与最近成交时间 |
| 组合估值日 | 创建时固定日历、IANA 时区、日切及规则版本。取前一截止点之后至本次截止点的变动，生成唯一正式日净值。持有 BTC 的混合组合建议每日估值，休市证券仅在允许的陈旧窗口内沿用最近报价 |
| 滚动 24 小时 | 以当前 UTC 时刻回看 24 小时，独立扣除期间外部投入。缺少起点或汇率时标明不完整，不替代正式日收益 |

夏令时切换按日历解析相邻截止点，不能固定加减 24 小时生成下一估值日。用户改变显示时区不重分历史业绩。统一组合收益按同一截止点复算，不能直接相加各市场不同日切的今日盈亏。

**追加和减少虚拟资金。** 初始单位净值为 1，份额等于起始净资产。先按现金流发生前的完整估值计算单位净值，再按 `份额变动 = 净外部投入 ÷ 流入流出前单位净值` 增减份额。使用高精度定点数保留尾差，只在展示时舍入。按事件时间和稳定序号处理同刻现金流，并按业务键去重。

| 时点 | 净资产（万元） | 总份额（万份，展示值） | 单位净值 | 累计投资盈亏（万元） |
| --- | ---: | ---: | ---: | ---: |
| 成立 | 100 | 100.0000 | 1.0000 | 0 |
| 资产增值 | 110 | 100.0000 | 1.1000 | 10 |
| 追加 100 万元 | 210 | 190.9091 | 1.1000 | 10 |
| 随后取出 11 万元 | 199 | 180.9091 | 1.1000 | 10 |

追加和取出均不改变此例的 10% 累计时间加权收益。取出需核验可取现金、交收与未决占用，不自动卖股。缺少流前可靠估值时先登记事实并暂停发布受影响收益，不能用未来价格补算。净值非正或份额为零时停止按原净值增发，全部退出后关闭原收益区间。实盘关联只同步获准流水，不提供真实转账入口。 如果追加时错误沿用净值 1，则会多增发至 200 万份，导致净值误降至 1.05。正式批次必须拒绝这种过期输入。

| 评价维度 | 展示与计算 |
| --- | --- |
| 时间加权收益 TWR | 按外部现金流切段，使用各段期初流后与期末流前估值，按 `∏(1 + 分段收益率) − 1` 链接，比较投资表现。[分段收益计算参考](https://www.gipsstandards.org/standards/gips-standards-for-firms/gips-standards-handbook-for-firms/) |
| 资金加权收益 XIRR | 使用投资者视角的实际日期现金流，投入为负、取出为正，期末剩余净资产作终值。缺少正负现金流、无解或多解未能确定时显示原因，不强行给出结果。[XIRR 计算参考](https://support.microsoft.com/en-us/excel/functions/xirr-function) |
| 收益及风险 | 近一周、一月、三月、半年、一年、年度、成立以来和年化收益，最大回撤、波动率、下行波动率、Sharpe、Sortino、Calmar。标明样本长度、估值频率、年化因子和不可计算原因 |
| 相对表现 | Alpha、Beta、超额收益、信息比率、跟踪误差。固定基准、币种、无风险利率及分红口径。基准换版保留原序列 |
| 交易及归因 | 胜率、盈亏比、换手率、持有期，个股、行业、市场、币种、费用与汇率贡献。缺成交明细时不计算交易胜率，归因残差单列核对 |

**横向对比。** 用户选多个有权组合，默认取共同有效日期区间并把各自起点净值归一到 1。统一估值时点、报告币种、费用、现金流和基准口径，列明简易模拟与规则模拟差异。无共同区间时提示更换区间，不用零填补。可查看收益和回撤曲线、月度收益热力图、持仓重合度、收益相关性和行业暴露。相关性仅用对齐的有效收益序列，不能拿累计净值直接计算。

可选沪深 300、上证指数、中证 500、恒生指数、标普 500、纳斯达克 100、日经 225、黄金、BTC 或其他获准组合。自定义基准示例为沪深 300 占 40%、标普 500 占 30%、黄金占 20%、现金占 10%。登记再平衡日历、现金利率、换汇和指数版本，拒绝基准循环引用。

#### 回测、模拟与实盘的差异分析

支持组合之间、组合与指数、相同公式不同参数、同一策略不同成交模型的对照。按共同窗口关联回测与模拟，实盘仅纳入获准账户。保留策略及部署版本、信号时刻、候选池、原目标、订单、成交、现金流和估值证据。没有对应成交时列为未执行或额外执行，不强行配对。

固定同一期间和报告币种，依次替换行情及修订、信号到达与执行时延、成交价格与数量、费用、可用资金及交收、汇率、策略版本与参数。保存替换顺序和每步收益差，已含滑点的价格不再重复扣费。分项差额加残差须等于两条收益的总差，超出预设容差时标明未解释部分。C 阶段先核对模拟盘与冻结回放，获准实盘后再比较模拟与实盘。

### 11.5 组合中心、分享与排名

移动端建议提供「首页、行情、组合、量化、我的」五个入口，自选保留在首页和行情页。组合页可进入获准的交易操作，提交前固定显示当前环境和账户。投资者 Web 和桌面端支持并排对比。行情、自选、组合、公式选股、策略研究、回测、模拟交易和实盘交易各有独立操作权限。

| 页面 | 用户操作 |
| --- | --- |
| 组合首页 | 查看资产分组、我的组合、筛选类型和状态、新建、复制、归档、选择多个组合对比 |
| 组合详情 | 概览、收益曲线、当前与历史持仓、调仓记录、委托成交、资金流水、风险、收益归因、策略及组合设置 |
| 调仓确认 | 展示旧仓与新仓、费用、可执行数量、未达原因和失效时刻，逐行追踪实际执行进度 |
| 发现与关注，后续 | 搜索组合、关注、收藏、分享、调仓提醒、评论、创作者主页、优选组合、热门持仓与分组排行 |

**优先改善的使用流程。** 从自选分组或选股名单创建组合草稿，复制组合做参数对照，按日期回看持仓、资金与成本，查看收益日历及多条净值曲线。历史回看区分当时发布版和最新修订版。支持按组合设置止盈、止损和持仓集中度提醒，提醒不自动生成委托。

**批量导入。** Excel、CSV 先选择持仓快照或交易流水，再映射市场、代码、币种、时间、数量、成本和费用。预览逐行错误及导入前后差异，不执行文件内的公式或宏。确认绑定组合版本、文件摘要和导入批次，重复提交不重复入账。快照和流水不得重复计入同一段资产，缺少成本或日期时按第 11.2 节限制可发布的结果。

**后续功能。** 依次评估行业与资产配置分析、定投和网格模拟、股息统计与再投资、月报年报、复盘笔记。组合广场、关注和排行按社区阶段开放。AI 组合诊断仅解释获准数据和计算结果，不持有交易权限。

默认 `Private` 仅本人可见。`Shared` 逐成员授权，限当前工作空间。`Unlisted` 使用可过期、可吊销的受控链接。`Public` 只发布经审核且允许展示的字段，`SubscriberOnly` 另验订阅及地区资格。公开视图默认隐藏绝对资产、资金流水、真实账户、私有源码和未获分发许可的报价。撤权后停止推送并使链接失效。关注、复制和调仓提醒都不能授予下单权。付费信号、组合订阅和实盘跟单须分别评估，首期关闭。

**排名准入。** 手工补录、回测、简易模拟、规则模拟和实盘分开标识。手工账和回填业绩不得进入可验证业绩榜。按市场、模式、风险、运行时长和数据完整度分组，固定观察期、最低流动性与可成交标准。保存历史调整、资金变动、归档和重置记录。新组合从零运行天数开始，禁止用修改历史成交、删除亏损期或选择性重置刷榜。公开创作者可展示符合披露规则的创建、归档与参评数量，不能泄露私有组合。

<a id="portfolio-model"></a>

### 11.6 权威记录、接口与跨模块一致性

`Portfolio` 拥有用户组合、手工记账、目标配置、调仓计划和分析投影。`Trading` 拥有所有虚拟成交账户及真实账户的现金、冻结、持仓、订单与成交，包括简易权重模拟的虚拟成交。其第 5.7 节组合管理器继续负责账户级目标合并与执行。Portfolio 的用户目标不直接写入 Trading，不能把同一真实仓位拆成多个独立可用余额。

- **创建。** 草稿申请初始化时按请求键预占组合配额，保存待初始化记录。需虚拟账户时通过契约以稳定组合标识申请独立模拟账，初始化回执核对通过才激活。超时先查原请求，确认失败并完成补偿后释放配额。每个启用真实规则撮合的独立组合消耗一个模拟交易账户名额，简易权重模式仅占权重组合配额。自动运行另占模拟策略额度。
- **调仓。** 按[第 11.3 节](#rebalance-identity)保存唯一决策。Trading 以租户、账户和稳定决策 ID 受理批次，按第 5.3 节的订单业务键防重，独立复核绑定、执行代次及额度。实盘关联页面只读，实际报撤只能使用第 8.5 节独立授权的交易入口。各模块通过契约、Outbox 和 Inbox 协作，禁止跨模块写表或事务。
- **估值。** 消费经授权的持仓、现金、费用及权益变化，记录来源位置、事件版本和估值批次。重复事件无副作用，缺口按原账户核查，修订重建受影响区间及后续累计指标。展示投影不能用于资金预占和可卖量判断。

| 候选表 | 主要约束与用途 |
| --- | --- |
| `fn_portfolio_portfolio`、`fn_portfolio_member`、`fn_portfolio_account_binding` | 工作空间、所有者、模式、生命周期、关闭凭据、报告币种、日历、可见范围、成员动作与生效区间。绑定保留环境和账户引用，按代次验证 |
| `fn_portfolio_holding`、`fn_portfolio_cash_flow`、`fn_portfolio_operation` | 手工期初、交易、现金、应收应付、分红、费用、外部变动与冲正。持仓和余额是可重建投影。Trading 来源只存引用或可重建投影，按来源身份去重 |
| `fn_portfolio_target`、`fn_portfolio_rebalance`、`fn_portfolio_rebalance_item` | 按第 11.3 节对逻辑决策设唯一约束，保存稳定决策 ID、目标版本、选股摘要、触发窗口、明细权重、执行引用与剩余偏差。重复确认不得产生第二批委托 |
| `fn_portfolio_nav`、`fn_portfolio_daily_snapshot` | 份额、第 11.4 节完整输入版本与资金流前后切点、已发布版本及清单引用，按组合、时点、切点类型、流水序号和修订防重。大规模序列按第 9.2 节分层 |
| `fn_portfolio_performance`、`fn_portfolio_benchmark`、`fn_portfolio_attribution` | 指标和基准版本、比较区间、输入摘要、归因结果和残差。按正式估值批次重建 |
| `fn_portfolio_follow`、`fn_portfolio_share`、`fn_portfolio_ranking` | 后续启用。记录关注、分享范围与期限、排名分组、截止点和发布批次 |

用户接口统一加 `/api/v1`。写请求校验幂等键、预期版本及内容摘要，沿用第 8.5 节状态码和错误契约。每次请求和订阅分别检查租户、所有权或成员授权、行情用途及绑定环境。组合比较逐一核权，不能用一个合法 ID 带出其他组合数据。

| 操作 | 拟议资源 | 精确权限 |
| --- | --- | --- |
| 新建、列表与详情 | `POST /portfolios`、`GET /portfolios`、`GET /portfolios/{id}` | `portfolio.portfolios.create`、`portfolio.portfolios.read` |
| 手工持仓变动、虚拟资金变动 | `POST /portfolios/{id}/holding-events`、`POST /portfolios/{id}/cash-flows` | `portfolio.holdings.record`、`portfolio.cash_flows.create` |
| 调仓试算与确认 | `POST /portfolios/{id}/rebalance-previews`、`POST /portfolios/{id}/rebalances` | `portfolio.rebalances.preview`、`portfolio.rebalances.create` |
| 读取净值、收益与对比 | `GET /portfolios/{id}/nav`、`GET /portfolios/{id}/performance`、`POST /portfolio-comparisons` | `portfolio.navs.read`、`portfolio.performances.read`、`portfolio.comparisons.create` |
| 复制与归档 | `POST /portfolios/{id}/copies`、`POST /portfolios/{id}/archives` | `portfolio.portfolios.copy`、`portfolio.portfolios.archive` |
| 暂停、恢复、结束实验 | `POST /portfolios/{id}/pauses`、`POST /portfolios/{id}/resumptions`、`POST /portfolios/{id}/closures` | `portfolio.portfolios.pause`、`portfolio.portfolios.resume`、`portfolio.portfolios.close` |
| 自动模拟启用及停用 | `POST /portfolios/{id}/automations`、`DELETE /portfolios/{id}/automations/{planId}` | `portfolio.automations.create`、`portfolio.automations.stop` |
| 导入预览及确认 | `POST /portfolios/{id}/import-previews`、`POST /portfolios/{id}/imports` | `portfolio.imports.preview`、`portfolio.imports.create` |

复制同时要求目标空间有创建权限。用户提交虚拟资金变动时，Portfolio 只接受模拟组合请求，实际入账由 Trading 核准后回传。手工记录使用独立操作流水，不向模拟或实盘账户写入资金。 归档接口对仍有模拟账户的组合须先取得关闭凭据，不能绕过结束实验的权限与核查。导入确认还需对应手工记账权限。

## 12. 总体结论

**最终结论**　交易与账务的商业主库首选 OceanBase，准入未通过时按第 1.1 节复评。ClickHouse 提供行情查询和交易分析。首期沿用 Full.NET 和 C# 增量计算，Python 服务于离线研究，Rust 仅在实测收益与回退能力通过评审后按模块引入。首批用 A 与 B1 的样本交付简单持仓跟踪、完整手工记账、公式选股与可复算的回测，首期继续完成跨周期筛选、实时预警、模拟调仓与多组合对比，再按实际产品验收分发、分析、交易和恢复链路。模拟阶段须验证成交时钟、调仓防重、净值一致性和恢复后的分账核对。首次实盘放行须确认唯一执行权、期初账与资产变动、市场规则、授权、风险限额、影子隔离及主库和交易恢复演练均通过。
