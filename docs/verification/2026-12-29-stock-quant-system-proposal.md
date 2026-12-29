# Full.NET 多市场量化系统方案（A 股、港股、美股、日股、印度股、越南股、黄金与虚拟币）

**最终评审版 v1.8 · 2026-12-29 · Full.NET 技术方案**

**公式平台是普通用户和专业研究人员使用量化系统的核心入口之一。** 普通用户从模板、可视化条件或自然语言出发，专业研究人员从公式脚本和因子实验出发。两条路径共用行情、计算、解释、回测和预警能力。有权用户可以从一只股票的入选原因追溯到获准查看的公式版本与数据时点，交易权限另行审批。

**目标架构采用 OceanBase 交易主库和 ClickHouse 分析库。** OceanBase 管理订单、资金、持仓、清算和账务。ClickHouse 承载行情、因子、交易统计和经营报表。两套集群独立扩容，交易账本只在 OceanBase 写入。StarRocks 保留为复杂报表的备选。

**v1.8 补充范围**　把行情归档、公式计算、实时预警和账户执行连成可核对的流程。重点见[共享采集与归档](#feed-coverage)、[公式兼容与自定义指标](#formula-compatibility)、[从选股到调仓](#signal-lifecycle)和[多账户与券商通道](#execution-gateway)。第 10.2 节的 Q107–Q122，分别标明首期、通道联调和后续扩展的验收范围。

**全球数据源选型**　[六个股票市场](#market-sources)与[黄金、虚拟币](#alternative-sources)分别列出历史回补和盘中接入渠道。[公司主数据与财务](#fundamental-sources)说明如何按公告时点回放，[采购与授权](#feed-procurement)列出历史目标和研究价格。第 10.2 节 Q123–Q130 按实际接入产品验收。

**低成本接入与行情压缩**　[免费接口](#free-data)按市场列出可取周期、额度和用途。[传输与列式存储](#bar-encoding)区分短键 JSON 与持久化编码，[两组压缩实验](#bar-compression-test)给出实测字节数及待验证容量目标。第 10.2 节 Q131–Q136 用于核对免费数据缺口、精度和查询代价。

**全球时间规范**　[交易日历与决策时钟](#time-policy)确定交易日、实际时段和策略可见时刻，[时间字段](#time-storage)规定跨库精度与 UTC 语义，[显示时区](#time-display)仅影响呈现。第 10.2 节 Q137–Q144 覆盖夏令时、跨日、回放与交收边界。

**公式平台五阶段路线**　[第一阶段](#formula-stage-1)交付基础公式选股、回测与实时预警，仍是首期必交功能。后续依次建设[财务、行业与跨市场条件](#formula-stage-2)、[多因子评分与参数优化](#formula-stage-3)、[可视化公式编辑](#formula-stage-4)和 [AI 公式助手](#formula-stage-5)。第 4.10、4.11 节说明两类用户的使用流程与阶段成果，第 10 节把功能对应到验收场景。

| 决策 | 首期落地 | 扩展条件 |
| --- | --- | --- |
| 交易与研究元数据 | 先用 PostgreSQL 17 完成合成样本与模拟账户验证，每套环境使用一个逻辑主库 | 商业部署选择 OceanBase，按第 10.3 节核验账户分区、并发预占、对账与恢复 |
| 行情存储 | S3 兼容对象存储保存授权期内的基础分钟线、日线和调整事件，DuckDB 扫描 Parquet | ClickHouse 在线查询首轮验证最近 12 个月分钟线及全量日线 |
| 交易与经营报表 | 先从已结账快照生成报表，核对成交、费用及余额 | 验收增量投递后在 ClickHouse 提供盘中分析和多维历史报表 |
| 多周期查询 | 按需共享聚合器，5、15、30、60 分钟线基于分钟线，周、月、季、年线基于日线和当日预览 | 先测 5 分钟预聚合收益。按访问频率、写入成本和修订重算开销决定其余物化周期 |
| 指标与复权 | 保留公司行动、复权因子及版本。普通指标按订阅增量计算，记录决策实际输入和恢复进度 | 对重复扫描且超过延迟预算的结果按第 7.3 节预计算，超预算或失效时回到基础数据重算 |
| 公式平台 | 在 `Research` 自研受限表达式语言，兼容常用通达信条件语法，复用 `Market` 行情与指标 | 模板、脚本、可视化和 AI 草稿共用版本与执行计划。公式提供指标、候选池、评分或信号，进入交易需另走策略部署和风险审批 |
| 实时分发 | 单进程模拟用有界 Channel，Redis 缓存展示快照，SignalR 推送前端 | 采集与策略执行跨进程时先验收 Kafka 路由、接管和回放，再拆开部署 |
| 开源量化引擎 | 以 LEAN 为架构参考，优先用固定样本评估其回测核心。Full.NET 保留账户、风控、订单与账务的写入权 | 按第 1.4 节分别验证多策略组合、券商适配和 Qlib 研究任务，按需选用组件 |
| 交易准入 | 默认研究和模拟，使用隔离账户与模拟撮合 | 针对具体市场、产品、账户和通道完成第 6、9、10 节的授权、资金核对和故障演练，再独立审批实盘 |

**容量基准**　按第 9.2 节的六类行情估算，十年约 117.82 亿条分钟线。单份压缩归档约 471 至 1,178 GB。港股、印度和越南股票另列增量情景。各类数据的压缩率与在线查询时延仍需用授权样本实测。

| 评估项 | 范围 |
| --- | --- |
| 参考业务 | 多市场行情、跨资产研究、组合估值和模拟。首个交易执行样例为沪深 A 股普通现金账户、人民币、只做多，以限价单为主。北交所、港股、美股、日股、印度及越南股票、黄金与虚拟币 分产品接入 |
| 待定范围 | 实际市场、数据商、券商、账户类型、授权用途、资金规模、风控限额、延迟要求和运维预算均待业务方确认 |
| 技术基线 | Full.NET 的 `main` 分支，参考提交 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 及评估时工作区的架构文档、宿主与模块目录 |
| 评估方法 | 核对仓库能力和架构决策，查阅交易所、监管机构及组件文档，推演数据更正、重复回报、超时和恢复场景 |
| 评审状态 | 公式选股已纳入首期交付。第二至第五阶段为后续产品规划，按能力分别验收，暂未排定发布日期。函数清单、兼容程度和执行性能待验证。量化模块、接口和运行拓扑为拟建方案。尚待真实行情接入、券商联调、撮合校准、容量压测和故障演练。容量状态为 `Capacity-not-verified` |

**阅读导航**　[公式平台定位](#formula-platform) · [五阶段路线](#formula-roadmap) · [技术选型](#stack) · [交易主库](#database) · [分析库](#olap) · [开源系统选型](#open-source) · [计算库选型](#calculation-libraries) · [架构与分工](#architecture) · [行情与数据质量](#market) · [全球时间与交易日历](#time-policy) · [全球数据源](#market-sources) · [免费接口](#free-data) · [公司基本面](#fundamental-sources) · [采购与授权](#feed-procurement) · [分钟行情订阅](#subscriptions) · [多市场口径](#markets) · [行情保存清单](#retention) · [指标共享](#indicators) · [实时周月季年线](#calendar-bars) · [增量算法](#incremental-calculation) · [研究与回测](#research) · [公式选股](#formula-screening) · [公式语义](#formula-semantics) · [实时预警](#formula-alerts) · [模型管理](#models) · [模拟盘与实盘](#trading) · [组合与资金分配](#portfolio) · [成本与交收](#settlement) · [风控与准入](#risk) · [数据模型](#storage) · [冷热存储](#layout) · [时间字段](#time-storage) · [紧凑编码](#bar-encoding) · [压缩实验](#bar-compression-test) · [派生数据物化](#materialization) · [交易报表](#reports) · [分析表去重](#clickhouse-tables) · [接口与页面](#api) · [显示时区](#time-display) · [容量预算](#capacity) · [计算压测](#calculation-benchmark) · [运维与恢复](#ops) · [交付与验收](#delivery)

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
| SignalR + Vue 管理端 | 推送任务进度、合并行情、订单变化和告警 | 连接按租户和账户授权，重连先拉取快照，再按版本补缺。前端状态可由查询重建 |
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

**复评条件**　若实际交易的跨分区开销、热点账户延迟或资源成本超过预算，或计算和存储需要频繁独立扩容，使用相同账务用例对照 TiDB。先满足资金正确性、身份校验和恢复要求，再比较时延与总成本。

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

历史大范围聚合优先评估 ClickHouse 或 DuckDB，批量指标对照 C# 连续数组与 SIMD。Python、Polars 和 Qlib 留在离线研究环境。只有同机测试确认计算内核占主要耗时且现有路径无法达到预算时，才比较 Rust 或 C++ 批量调用方案，并计入跨语言数据转换、部署和恢复成本。上表为调研候选，尚未安装或完成本项目性能验证。依赖引入遵循第 1.4 节许可与发布检查。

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
    Trading -->|持久化发送记录| Sender["发送与查单 Worker"]
    Sender <-->|委托、查询及回报| Broker["模拟器或券商"]
    Sender -->|回报入账| Trading
    Trading -->|本地事务含 Outbox| DB[("OceanBase 交易主库")]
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
    API <-->|HTTP 与 SignalR| UI["Vue 工作台"]
```

| 拟建模块 | 唯一写入责任 | 对其他模块提供的能力 |
| --- | --- | --- |
| `Market` | 标的、合约与行情序列、交易日历、行情授权、公司行动、复权因子、共享行情指标与派生版本、覆盖计划、订阅关系、采集批次、数据版本、质量报告 | 向有权实例分发收盘事件，解析历史清单，提供某时点可见的证券状态、行情与交易规则 |
| `Research` | 公式与模板版本、评分方案、参数实验、可视化草稿、AI 辅助记录、选股任务、命中明细、预警订阅及进度、研究因子定义与截面快照、训练数据集、股票池、策略版本、参数、模型注册与训练记录、回测记录、研究报告和发布申请 | 交付已冻结、可校验的策略包与研究证据。研究任务仅能访问研究数据和模拟账户 |
| `Trading` | 账户授权、策略部署与处理进度、组合目标、策略预算、风控策略、订单、冻结、成交、成本、交收与内部账、异常与对账 | 执行目标组合，查询交易状态，暂停、撤单、对账和受控恢复。资金与订单不变量由该模块在一个本地事务内维护 |

行情路由按同进程或跨进程选择一条路径。行情历史从已发布清单装载，再按切换位置衔接增量。交易分析由 Trading 的报表投影负责，先以已结账快照初始化，后续业务事件经已验收的 Outbox 投递链路进入 Kafka。两类 Kafka 主题分别授权。图中的数据库出站箭头表示由受控适配器读取已提交数据，交易请求不等待分析库。

每个模块先设一个主项目。跨模块通过类型化 Contract 获取版本和授权，传递稳定 ID、摘要与必要快照。交易模块接收发布包后保存执行副本，盘中按已生效版本运行。模块间禁止直接写表、跨库外键和跨模块事务。综合看板优先用查询 DTO，跨模块只读 JOIN 按表、列、租户和数据权限登记。[受控跨模块查询](../architecture/adr/ADR-0014-controlled-cross-module-read-queries.md)

### 运行角色和凭据

| 角色 | 可访问资源 | 隔离措施 |
| --- | --- | --- |
| 采集 | 行情源、原始区和标准化区写入、目录发布 | 按来源给凭据，限制外连地址。失败批次进入隔离区 |
| 研究 | 授权快照及获准的实时选股输入只读、任务结果前缀写入、研究任务状态 | 无券商密钥。限制并发、CPU、内存和临时盘。大批回测与交易实例分配独立资源 |
| 模拟 | 实时行情、模拟账本、模拟撮合 | 独立账户命名空间、队列与网络策略，禁止连接实盘通道 |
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
3. **提交。** Trading 在本地事务中保存窗口各输入位置、指标状态或重建引用、决策与后续待处理意图。用租户、账户、逻辑策略、决策窗口和决策序号防重。执行代次与部署版本用于拒绝旧写入，版本切换不得重开已决策窗口。重启后可继续处理尚未执行的意图，先复核行情依赖、目标版本、有效期、暂停状态与风险。被替代的意图只能查阅。
4. **重启。** 新实例取得执行代次，重建订阅并从最后确认进度恢复。发现未决委托时先按第 5.3 节查单。缺口无法补齐、策略版本不一致或授权失效时保持暂停并告警。进程异常退出时由租约回收和部署状态对账清理订阅。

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
- **分钟撮合**只用委托生效后开始的完整分钟。示例买单要求该分钟开盘价加滑点仍不高于限价，卖单反向。可成交量受该分钟成交量、参与率和剩余委托量约束，分钟结束才回报。共享同一证券的订单按到达顺序扣减同一份容量。无法验证对手流动性时保留未成交。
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

**交付要求。** 用户能在 Vue 工作台输入公式，自选股票池、主周期、复权口径、参数和历史截止时点，查看选中名单与逐项计算依据。已发布版本可以重复运行、按历史区间回放、作为回测的候选池来源，或在服务端持续运行并产生预警。内置固定策略、只显示技术指标或手工导入股票池均不能替代这项验收。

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

<a id="signal-lifecycle"></a>

### 4.13 选股结果如何进入预警、回测和交易

**先声明信号用途。** 筛选输出只回答当前条件是否成立。策略版本另行绑定调仓日历、进入条件、退出条件、空结果处理、持仓上限和执行模型。同一份公式可以用于不同策略，不能从公式名、预警文本或一条空列表推断买卖动作。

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

回测使用历史时钟和模拟撮合，模拟盘使用实时行情和模拟撮合，实盘使用实时行情和券商适配器。三者共享目标组合计算、订单生成、风险规则和回报归一化逻辑。每次部署绑定环境、租户、账户、策略包、参数、风险版本、生效窗口和批准人，形成不可变部署记录。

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

**并发控制。** 客户端重试使用同一幂等键并比对请求摘要。订单以租户、账户、稳定决策 ID、标的、方向和子单序号构成业务唯一键。部署版本、发送尝试号和恢复批次分别留痕，重试沿用原订单身份。交易模块按账户固定顺序锁定余额与相关持仓，检查版本和未决风险，写入预占和待发送记录后提交。网络调用在事务结束后执行。事务冲突可重试本地命令，每次都重新读取余额。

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

成交去重以券商确认的唯一性范围为准，例如通道、账户、交易日、市场和成交编号。重复回报内容相同则返回原结果，内容冲突则隔离。缺少稳定编号时要求适配器提供可验证的组合键。累计快照用于核对，禁止将累计数和逐笔明细重复入账。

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

`Trading` 内的组合管理器按账户汇总目标，风险检查、订单管理和通道执行共用一个账户控制状态。行情可以共享，资金、持仓、执行权限和目标版本始终按租户、环境、账户隔离。

**资金分配。** 每次生效的预算方案固定计价币种、权益快照、现金储备、各策略上限及生效窗口。以 1,000 万元净权益为例，保留 100 万元现金，四个策略分别分配 300、300、200、200 万元时合计超出可分配额度 100 万元，应拒绝该方案。改为 300、300、200、100 万元后才满足总额约束。额度表示可承担的敞口上限，实际买入还要检查可用现金、费用和账户级风险。

- 固定金额按批准值执行。比例分配以扣除储备后的权益为基数。动态分配另存计算规则、调整上限和复核记录。入金、出金、亏损或额度变更触发重算。已占额度超限时限制新增风险，按获批计划减仓。
- 在同一账户事务内检查策略和账户两级限额，并计入现有持仓、活动订单的最坏敞口和已预占资源。已反映在可用余额中的冻结只扣一次。暂停策略保留持仓与占额，退出前核清在途、费用与交收，剩余资产按审批移交或处置。
- 每个策略提交带版本的绝对目标和有效期。按账户、标的、窗口固定参与策略集合、截止点及输入版本。重复版本同内容只计一次，旧版本不得覆盖新目标。同版本冲突、必需目标缺失或过期时阻止该组合新增委托，不把缺失解释成清仓。

**目标变化时的执行顺序**

1. 锁定账户控制行，用最新目标、已成交持仓和未决委托生成组合版本。数量统一为当前权益事件生效后的单位。已预占待发送的子单也计入未完成数量。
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
| 策略版本 | 代码、公式及依赖摘要、调仓日历、参数模板 | 每个部署的账户、环境、参数实际值、授权、批准人、风险版本和有效期 |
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

<a id="storage"></a>

## 7. 数据模型与持久化

下表为逻辑设计，示例采用 Full.NET 官方模块命名。业务行主键 `Id` 由应用生成 UUID v7，C# 用 `Guid`。租户表的业务唯一键、查询和更新包含可信 `TenantId`。下表中账户维度同时关联环境与通道。跨模块只保留标识及必要快照。

| 候选表 | 主要字段或业务唯一性 | 主要访问方式 |
| --- | --- | --- |
| `fn_market_instrument`、`fn_market_symbol_period` | 标的、场所、代码、合约月份、有效区间 | 按市场、代码和交易日解析，禁止同一映射区间重叠 |
| `fn_market_series` | 授权域、来源、标的、价格类型、时段、日切、输出周期、父序列、聚合规则版本、分析库映射键 | 唯一解析行情口径，区分单场所与综合行情 |
| `fn_market_instrument_spec` | 标的、有效期、计价及结算资产、数量单位、价格档位、步长、乘数 | 按交易时点解析精度与合约规则 |
| `fn_market_roll_event` | 连续合约、前后合约、生效时间、可见时间、换月与调整规则版本 | 回放指定时点可知的主力映射 |
| `fn_market_exchange` | 交易所代码、地区、默认币种、`TimeZoneId` 和默认日历 | 按场所查时区，产品可绑定专用日历 |
| `fn_market_trading_day` | 日历 ID、版本、`TradingDate`、开休市、半日市、节假日、前后交易日及周期键 | 同一日历版本按日期唯一，按市场业务日聚合和推进调度 |
| `fn_market_session`、`fn_market_rule_version` | 日历、交易日、板块、时段类型、当地模板、`StartAtUtc`、`EndAtUtc`、报撤权限、规则及版本依据 | 按已发布规则解析所属交易日和区间，保留历史时区与日历版本 |
| `fn_market_corporate_action` | 标的、来源事件 ID、修订、可见时刻、登记与生效日、权益参数 | 以事件和修订防重，按生效窗口查询原始及更正记录 |
| `fn_market_entitlement` | 租户、来源、数据产品、用途、有效期 | 解析读取范围与导出权限 |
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
| `fn_research_feature_snapshot` | 股票池、特征及预处理版本、可见截止点、输入清单与结果摘要 | 定位截面及训练集的不可变文件，记录与研究任务、模型的引用关系 |
| `fn_research_model_version`、`fn_research_training_run` | 特征与预处理版本、样本边界、输入清单、模型摘要、评估结果与有效期 | 从部署引用回溯训练批次，保留候选与已发布版本 |
| `fn_research_backtest`、`fn_research_attempt` | 请求键、输入摘要、状态、执行代次、租约、结果清单 | 状态和可执行时间索引，任务与代次联合唯一 |
| `fn_trading_account`、`fn_trading_deployment` | 账户引用、环境、批准版本、执行代次、暂停状态 | 按账户串行更新，限制生效部署数量 |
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

- 金额、价格、费率使用定点数和 C# `decimal`，数量以最小合法单位记录。按供应商精度和最大成交额推导各字段精度，验证乘积、累加、舍入和 JSON 往返。界面避免用二进制浮点重算资金。
- 关系库操作统一经过 Full.NET 的 Dapper 执行器与显式参数化 SQL。交易凭证和订单变更与对应 Outbox 同事务提交。业务事务中不等待文件上传、券商或消息中间件。
- TiDB 和 OceanBase 分别采用独立基线与有序增量。迁移前校验引擎、版本和会话条件，TiDB 核实 CHECK 约束已启用并实际生效，OceanBase 核实业务租户与兼容模式。纳入框架正式模块时遵守 SQL Server 与 MySQL 配对增量、PostgreSQL 与 Oracle 冻结基线加增量的规则。按改动验证直接受影响的提供程序及数据库行为，特别检查精度、锁竞争、空值唯一性和重跑恢复。[数据规则](../../rules/development-quality.md) · [命名规范](../../rules/naming-conventions.md)
- 行情文件以清单管理，交易回报按来源授权和审计要求保留。归档前检查未决订单、冲正、争议和复算引用。对象存储和数据库分别备份，恢复后验证引用完整性。

### 7.1 分布式交易的并发控制

1. **先锁定账户，再校验额度。** 预先建立稳定的账户控制行，以租户和账户精确定位。并发预占使用当前读和显式锁，按固定顺序访问余额及相关持仓，以带可用余额条件的更新和受影响行数确认预占。订单、成交和凭证各自以业务唯一键防重。跨行限额通过共同控制行串行校验。[OceanBase 事务隔离](https://docs.oceanbase.com/oceanbase-database/V4.3.5-transaction-isolation-level-overview)
2. **按账户验证分区布局。** 余额、冻结、持仓、订单、成交、凭证与分录先试相同的账户分区规则和表组。全局唯一的账户 ID 可作为分区键，仍须按租户过滤。逐表检查本地唯一索引是否覆盖分区键，将全局索引、共享 Outbox 表及跨账户清算计入跨日志流事务比例。热点账户由单一执行器有序处理，不同账户并行。跨账户操作按稳定顺序锁定，结合限流和意图过期控制排队。[OceanBase 索引设计](https://docs.oceanbase.com/oceanbase-database/V4.3.5-index-design)
3. **区分事务回滚和提交结果未知。** 数据库明确回滚后可在有效期内重新校验并限次重试。提交应答丢失时，先按业务键从主库强一致查询订单、预占和发送记录，核实结果后再决定后续动作。涉及券商在途请求时按第 5.3 节查单。
4. **故障切换后校验持有者。** 任务领取在更新时再次检查资格，续租和完成时同时匹配持有者及代次。资金、持仓、暂停状态和风控规则使用权威读。延迟副本只服务容许陈旧且展示数据时点的报表。

<a id="layout"></a>

### 7.2 节省空间与加速查询的物理布局

**保留一套可复算的全历史数据，按访问频率构建在线副本。** OceanBase 保存目录、授权、版本清单、短期回放进度和交易账本。分钟与逐笔明细由行情存储层管理。先以最近 12 个月分钟线和全量日线作为 ClickHouse 热集，再按访问日志调整每个市场的在线范围。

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

**按查询用途选择数据源。** 账户可用资金、可卖持仓、风控额度、未决委托及正式结账以 OceanBase 事务记录和已核对凭证为准。ClickHouse 提供可重建的分析结果。用户从报表下钻至实时操作时，Trading 重新检查当前授权、状态、可用金额和风险。

| 报表或操作 | 数据来源 | 时效与使用方式 |
| --- | --- | --- |
| 可用资金、风控、撤单确认 | OceanBase 权威读，必要时核实券商状态 | 依赖异常时暂停相关交易，禁止用历史副本代替当前余额 |
| 行情、技术指标、成交滑点 | ClickHouse 行情与成交明细 | 显示行情和成交的共同截止时间。以成交前已可见的同场所报价计算，缺价时标记缺失 |
| 订单状态分布、成交率、手续费、策略收益和回撤 | ClickHouse 订单状态、成交、费用和净值序列 | 盘中为暂估，显示数据截至时刻、未完成分区和估值口径。回撤按有序净值计算 |
| 日终经营分析和机构报表 | ClickHouse 已核对的结账批次 | 绑定账务批次、汇率与维度版本，修订后发布新批次，旧版可追溯 |
| 正式资金账单、账务争议与调账 | OceanBase 凭证、分录和券商交割证据 | 按已结账版本生成，保留调整记录和复核人 |

#### 从交易提交到报表发布

1. **单一发布源。** Trading 在原业务事务内写入订单、成交或分录及 Outbox，提交后由已验收的投递路径分发。首次接入可按已结账批次导出受控快照。实时链路通过验收后再启用 Kafka 业务主题。CDC 捕获 Outbox 和轮询投递按事件流互斥，禁止对同一成交再从业务表复制一份参与汇总。[事件交付决策](../architecture/adr/ADR-0006-transactional-outbox-cdc-kafka-event-delivery.md)
2. **衔接存量与增量。** 固定初始快照及与它一致的源端位置，保留每条流或分区的连续处理位置。连接器无法给出一致切点时，使用受控停写窗口或有边界的重叠回放，核对通过才发布。涉及多条输入的报表以全部依赖均已完整处理的共同业务截止点为准。
3. **持久化后确认。** 可靠订阅在本地事务内以消费者和消息 ID 写入 Inbox 及待分析任务，提交后再确认上游位置。Worker 将可重试批次写入 ClickHouse，核对成功后更新任务进度。若写入成功后进程中断，沿用同一批次和业务键重放。数据库之间各自提交，交易线程只等待交易主库。
4. **按事实类型去重。** 成交和分录使用稳定的经济事件身份，冲正以独立事件引用原凭证。订单状态按账户、订单及单调业务版本取最新，旧状态迟到不能回退。相同身份与版本发生内容冲突时隔离。使用 `ReplacingMergeTree` 时，排序键须稳定，查询以 `FINAL` 或等价的版本选择逻辑保证合并前结果正确。[ClickHouse 更新与去重](https://clickhouse.com/docs/concepts/features/operations/update/overview)
5. **核对后发布。** 交易分析先对有效明细去重，再按租户、账户、交易日和币种核对成交笔数、数量、成交额、费用、借贷发生额和期末余额。按来源业务键定位差异。更正后重建受影响日期及其后续累计净值、回撤和排名。结果与 OceanBase 已结账批次一致后切换发布版本。保留最后一次核对通过的版本用于故障降级。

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

保留可追溯的明细，再按用途生成可重建的最新状态和批次汇总。下表中的订单及成交键均包含租户、环境、账户和通道范围，行情序列映射包含授权域。

| 数据用途 | 候选引擎与键 | 重放、更正及读取规则 |
| --- | --- | --- |
| 行情历史修订 | `MergeTree`，排序键以 `(SeriesKey, BarStartUtc, Revision)` 开头 | 追加所有修订。相同修订按内容摘要核对，先过滤可见时间再选有效版本。撤回标记生效后不得退回旧值 |
| 每个窗口的当前行情 | 可选 `ReplacingMergeTree(Revision)`，排序键 `(SeriesKey, BarStartUtc)` | 同一窗口固定分区。用 `FINAL` 或按键取最大修订对应的整行，再处理撤回。历史时点查询回到修订链 |
| 原始回报、成交、分录及订单变更 | `MergeTree`，保留业务键、来源位置、事件版本和批次 | 接收记录按来源追踪，成交按经济事件键去重，分录按凭证及行号去重。冲正另记，禁止直接累加原始接收行 |
| 订单最新状态 | `ReplacingMergeTree(OrderVersion)`，排序键为账户范围和稳定订单 ID | 固定原始订单月份分区，跨日回报仍写原分区。按单调业务版本取整行，状态和更新时间不进入替换键 |
| 已结账报表及派生汇总 | `MergeTree`，按发布批次、业务日、账户及汇总维度组织 | 从去重后的明细重建。每次重建隔离写入并校验批次内维度唯一性，核对通过才切换可见批次。重试不能把未完成批次叠加到已发布结果 |

[ReplacingMergeTree](https://clickhouse.com/docs/reference/engines/table-engines/mergetree-family/replacingmergetree) 按完整的 `ORDER BY` 键识别替换对象，后台合并完成时间不确定。相同键和版本的内容冲突在写入最新状态表前隔离。分布式部署时同一替换键固定路由到同一分片。验收分别在合并前、正常合并后及故障重放后核对结果，不能依靠强制合并保证正确性。

<a id="api"></a>

## 8. 工作台、接口和权限

Vue 工作台设置数据中心、公式平台、策略研究、回测对比、模拟盘、实盘监控、风险处置、清算对账、交易报表九个入口。交易页固定显示环境、账户脱敏标识、行情时间、最近对账状态及暂停状态。模拟和实盘使用独立部署记录与授权，切换页面时清空当前选择并重新拉取账户状态。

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

### 回测请求示例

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

### 接口与用户显示时区

1. **时刻和日期分开传输。** 普通 API 以 ISO 8601 UTC 输出，如 `2026-07-13T20:00:00Z`。瞬间输入需携带 `Z` 或明确偏移并归一为 UTC，行情查询范围为 `[fromUtc, toUtc)`。交易日期传 `2026-07-13`，客户端按纯日期呈现，不经过浏览器的本地时间转换。
2. **紧凑协议显式声明单位。** 第 7.2.1 节的 `t` 使用 Unix 毫秒，仍保留原有序列标识契约。微秒、纳秒或任意超出客户端安全整数范围的时间戳，通过十进制字符串或支持精确整数的版本化二进制协议传输，禁止按数字位数猜单位。
3. **显示模式。** 分时图默认交易所当地时间，日线及更高周期显示交易日或归属周期。全球看板、订单和成交默认用户配置时区，同时可查交易所时间和所属交易日。日志默认 UTC。跨市场视图允许切换 UTC、用户时区或指定市场时区，夏令时重复时段同时显示偏移。授权范围内返回所用的时区与日历版本。
4. **切换时区只重绘标签。** 不改变行情序列、已确认 K 线、公式结果、决策时点和账务日期。若用户要求把 BTC 日线从 UTC 零点改到北京零点，必须显式切换序列并按新规则重算。北京时间 08:00 对应 UTC 零点，不能把这根日线直接重标成北京时间零点起算。

### 授权与审计

平台授权目录控制功能权限，Trading 复核账户范围、环境和有效授权，Market 复核数据使用权。租户来自可信上下文。列表、单条、导出、文件访问、缓存、Worker、事件与 SignalR 分组全部执行相同隔离。后台任务重建可信租户作用域，执行敏感动作前重新检查授权。撤权后使活动推送订阅失效。 公式校验、试算、运行、订阅续期、推送及下载均复核公式与行情权限。订阅暂停或终止后不再产生新提醒，保留历史证据。恢复时重新核权并预热，不补发暂停期间的提醒。

策略发布人和批准人分离，预算和调账均实行经办与复核分离。模型切换与回退复用部署审批，绑定模型、特征与预算版本。审批绑定精确版本、账户、有效期与参数摘要。实盘凭据由密钥管理设施按运行身份注入，日志和浏览器只显示脱敏标识。审计保存操作者、授权范围、前后版本、理由、时间、关联 ID 与结果。对需要即时撤权的导出，使用受鉴权的下载端点并在读取时重新检查权限。记录下载人和文件摘要。

<a id="ops"></a>

## 9. 部署、容量、监控与恢复

### 9.1 部署拓扑

开发环境复用 AppHost 编排，以外部 PostgreSQL 连接、Redis、测试对象存储和确定性的模拟券商构成最小环境。开发数据使用合成行情与虚拟账户。生产参考 Kubernetes 与 Helm，按 API、采集、研究、交易、对账划分运行配置，迁移使用独立 Job。第三方通道依赖特定操作系统时，将对应 Worker 安排到兼容、隔离的执行环境。

商业部署将 OceanBase 与 ClickHouse 分配到独立的计算、存储和连接资源。OceanBase 采用 MySQL 模式专用业务租户，按故障域分布 OBServer 副本。经 ODP 接入时分别验证客户端到代理、代理到后端的身份校验、重连和租户路由。实盘前演练账号隔离、证书轮换、节点下线和重新加入。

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

**恢复指标。** 首轮隔离演练的候选目标为恢复点距离故障不超过 5 分钟，60 分钟内恢复只读查询。逐次记录实际丢失窗口、补录数量、查询恢复时刻和发单恢复时刻。所有外部成交均需核清，任何无法解释的缺口都阻止相关账户恢复发单。研究任务可从已发布输入重新计算。

<a id="delivery"></a>

## 10. 分期交付与验收

### 10.1 建设顺序

| 阶段 | 使用者可以完成的操作 | 进入下一阶段的证据 |
| --- | --- | --- |
| A 数据样本与适配评估 | 数据管理员导入一段包含异常事件的授权样本，查看日历、证券映射、缺失和更正 | 按第 3.1、3.2、3.4 节核对覆盖计划、数据字典、授权矩阵、单位与时标对照、可复用测试样本和质量报告。新增市场按获准能力独立验收 |
| B1 公式选股与日线回测 | 从模板创建或直接编辑并发布第 4.7 节公式，按历史时点及区间选股，解释命中与未就绪原因，用公式候选池及固定策略分别回测 | Q77–Q81、Q91、Q110–Q111 通过，入口与权限可用。按第 5.10 节复算卖出成本与交收，按第 5.9 节回放拆股，重复运行结果一致，未来数据扰动对历史决策无影响 |
| B2 扩展至多市场 | 选择美股、日股、黄金现货与期货、BTC 两个场所或交易对，执行跨周期公式选股、回放同一时刻并折算组合 | Q82、Q83、Q113 通过。按市场独立核对源数据、历史时段、周月季年边界、复权顺序、单位精度、冷热层查询结果和跨币种归因 |
| C 实时选股、预警与模拟盘 | 订阅公式预警，多个策略共享行情，通过独立 Channel 运行实时模拟，观察冻结、部分成交、目标反转、更正与撤单竞争、重连和日终结账 | Q84–Q90、Q114–Q115、Q120 通过。验证共享采集、指标预览与收盘提交、增量与历史重算一致性、组合对齐和预热衔接，连续覆盖完整交易日和安排的异常演练，形成模拟盘与盘后重放差异报告 |
| D 券商联调与只读核对 | 经授权在测试通道验证报撤、查单和补报，在允许的只读范围导入账户资料核账 | OceanBase 交易主库通过运行与恢复验收。采用跨进程行情投递时按实际拓扑验证接管和回放。通道能力矩阵、恢复演练、权限验证、准入资料与待解决差异清单全部复核 |
| E 受限实盘试点 | 独立批准后限定账户、策略、标的、额度和执行窗口，值班人员可随时暂停 | 每日完成成交、资金和持仓核对。出现未知委托或无法解释的差异立即暂停，扩围另行评估 |
| F 分析报表与扩容 | 按账户、策略和市场查询 ClickHouse 报表，核查批次并演练重放 | 分析链路可与模拟盘并行建设。按第 7.3 节对照派生结果的查询收益与重建成本。报表放行前验证第 7.5 节的合并前后去重、修订、隔离及积压恢复，扩容按实测预算决定 |

**首个开发批次覆盖 A 和 B1。** B1 必须交付可编辑的公式选股、历史回放和候选池回测，并保留固定策略作为对照。B2 的跨周期选股和 C 的实时预警均为首期交付范围，分阶段验收。C 先跑单进程模拟。若采集与策略跨进程部署，须在启用该拓扑前通过 Q25 与 Q35。生产启用按实际产品逐项核对第 6 节准入与第 9 节恢复证据。

**市场扩展顺序。** 保留首个沪深样本和 B2 的跨周期对照。港股可与 A 股复用米筐样本验证，印度与越南按当地数据到齐情况接入。各市场独立走 A 的样本核验、B2 的历史回放、C 的盘中模拟。只有历史授权时停在回放阶段。新增市场不扩大首个实盘账户的许可范围。

**公式平台与整体排期的关系。** 第 4.11 节第一阶段对应上述 B1 至 C。第二至第五阶段为独立的后续功能批次，不作为 D 至 F 的统一前置条件。每次启用新能力，先验证所需数据、权限和计算语义，再执行第 10.2 节对应场景。若策略实际依赖某项扩展，须先通过该项验收，再按原流程审核部署。

交易试点前按实际产品补齐成本计价、待交收项、公司行动和通道调整样本，验证目标反转及更正期间的发送控制。共用账户策略、模型评分和分析库均可独立评估，启用前通过对应关口。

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
| 公式选股必交 | B1 验收 Q77–Q81、Q91、Q110–Q111，B2 验收 Q82–Q83、Q113，C 验收 Q84–Q90、Q114–Q115、Q120。保存公式版本、逐窗结果、预警记录及权限证据 | 任一阶段缺失对应功能、未来信息泄露、结果无法解释、重复提醒或绕过交易审批时，该阶段不放行 |
| 财务、行业与跨市场 | 第二阶段 Q92–Q95，保存财务版本、成员快照及各市场可见时点 | 使用未来数据、名次不可复算、越权或静默缩小样本 |
| 多因子与参数优化 | 第三阶段 Q96–Q99，保存逐项贡献、排序明细和全部试验记录 | 留出集参与选型、缺项静默改权或实验替换在线版本 |
| 可视化公式编辑 | 第四阶段 Q100–Q102，核对语义往返和执行结果 | 转换丢条件、覆盖新草稿或与脚本执行结果不一致 |
| AI 公式助手 | 第五阶段 Q103–Q106，核对草稿差异、用户确认和任务引用 | 编造数据、未经确认执行、越权访问或模型故障中断既有公式 |
| 采集、归档与授权 | A 验证 Q107、Q109、Q122，C 验证 Q108。核对批次和各消费者的独立连续进度 | 缺口被掩盖、归档误停、重复累计或过期数据仍可使用 |
| 全球行情与公司资料 | Q123–Q130 按市场选用。A 检查授权、历史起点和原始样本，B2 回放，C 验证实时流与限额 | 无法证明覆盖范围或使用权、延时数据冒充实时流、币种或来源混用时暂停受影响能力 |
| 免费数据与行情压缩 | A 核对 Q131–Q132，启用紧凑传输前验证 Q133，调整布局或下调预算前验证 Q134–Q136 | 免费额度导致样本失真、精度或版本不可复原、延迟超预算时，维持已验证的覆盖范围与布局 |
| 时间与交易日 | A 验证 Q137–Q138、Q141，B2 验证 Q139–Q140，C 验证 Q142、Q144，交收联调验证 Q143 | 交易日漂移、重复时刻误合并、未来数据泄露、精度丢失或时钟不可用时不得启用受影响能力 |
| 账户部署与通道 | D 验证 Q117–Q118，多账户启用前执行 Q116，BTC 现货交易启用前执行 Q121 | 跨账户复用订单或余额、旧发送者仍可操作、超出通道授权或费用资产错误 |
| 按需扩展 | 发布独立自定义指标引用前执行 Q112，启用算法拆单前执行 Q119 | 间接引用绕过校验、订单重复或超出计划数量 |

### 10.3 OceanBase 主库验收与备选复评

OceanBase 执行 Q16 至 Q19。触发 TiDB 对照时执行 Q15、Q17 至 Q19。以第 5.5 节的账务算例和 Q06 至 Q09 的故障输入作基准，在隔离环境中使用相同数据量、并发曲线、故障域数量、持久化要求和总资源预算。分别采集正常运行、开盘突发和节点切换三个时段的数据。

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
| 公式兼容范围 | 指定对照客户端版本、公式样本、行情源、复权方式、初值与精度。按第 4.8 节发布支持清单 | 决定导入提示、兼容差异说明及逐函数回归样本，不影响公式选股的必交地位 |
| 数据商和券商 | 按第 3.1 节取得分市场报价、授权明细、历史样本、测试通道与接口文档，再确定适配器 | 决定历史可见时间、订单关联、回报补发、部署平台和故障恢复能力 |
| 使用模式 | 团队内部研究，模拟和实盘分别授权 | 多客户服务需重审数据分发、账户授权、运营责任与租户隔离 |
| 公式平台后续阶段 | 分别确认财务与行业数据授权、评分口径、实验配额、可视化支持范围及模型调用边界 | 各阶段独立启用。高级功能未开放时仍可使用已验收的基础选股与回测 |
| 交易主库 | 商业目标为 OceanBase，TiDB 为复评候选。研究原型可用 PostgreSQL 17 | 影响账户分区、集群资源、恢复目标和迁移窗口 |
| 在线分析库 | ClickHouse 统一承载行情分析与交易报表，StarRocks 按第 1.2 节条件复评 | 影响数据时效、汇总层次、历史保留、并发和重建成本 |
| 组合与核算 | 确认策略预算、在途处置、内部归因、成本计价和交收依据 | 决定调仓顺序、资金约束、收益分配和日终差异解释 |
| 风控与值班 | 明确限额审批人、紧急暂停人、恢复复核人和券商联络人 | 决定实际激活条件、告警升级和演练计划 |
| 成本与时延 | 用样本测算数据订阅、计算、存储、备份、网络和维护成本 | 以实际任务等待时间、交易延迟和恢复目标选择机器与可选中间件 |

**最终结论**　量化平台采用 OceanBase 管理交易与账务，ClickHouse 提供行情查询和交易分析。首批用 A 与 B1 的样本交付公式选股与可复算的回测，首期继续完成跨周期筛选和实时预警，再按实际产品验收分发、分析、交易和恢复链路。首次实盘放行以目标账户的通道、市场规则、授权、风险限额与恢复演练记录为依据。
