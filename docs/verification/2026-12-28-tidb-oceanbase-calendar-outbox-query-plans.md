# TiDB、OceanBase、MySQL 和 SQL Server 日程与 Outbox 执行计划

## 环境与复现范围

- 基线为 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，使用快照 `tidb-dual-node-tls-1228` 下的工作区。使用本地 Windows i9-14900K 主机，Docker Linux 引擎可见 32 个逻辑 CPU 和约 31.2 GiB 内存。两库顺序执行，各自使用独立空库。TiDB 8.5.5 使用单节点 Unistore，OceanBase CE 4.3.5.6 使用 SLIM MySQL 业务租户，镜像摘要见[任务计划 §3.1](../superpowers/plans/2026-12-27-tidb-oceanbase.md#31-2026-12-27-至-28-日实施记录)。
- 每库通过 Release JIT Migrator 执行 001、009、094、132 精简预设。向真实迁移表各写入 10,000 条合成记录。日程按每分钟一条递增，分布到 4 个租户，前 8,000 条使用同一合成用户 ID，每 11 条标记一条已完成。Outbox 包含 9,872 条已处理、32 条未来重试、16 条未到期租约和 80 条可领取记录。检查空轮询时将 80 条可领取记录标记为已处理，保留另外 48 条。
- 日程采用[生产列表语句](../../src/Modules/Full.NET.Modules.Calendar/Persistence/PersonalScheduleSql.cs)对应的绑定条件，选择热点用户在一个租户内、首日六小时窗口中的待办日程，按 `StartAtUtc, Id` 列出前 25 条。Outbox 使用[生产候选语句](../../src/BuildingBlocks/Full.NET.Data.Dapper/Outbox/DapperOutboxStore.Distributed.cs)的过滤和顺序，取前 64 个 ID，另执行实际查询核对返回数。TiDB 先执行 `ANALYZE TABLE`，随后对三个场景分别执行 `EXPLAIN ANALYZE`。OceanBase 先调用 `DBMS_STATS.GATHER_TABLE_STATS`，随后对三个场景分别执行 `EXPLAIN EXTENDED`。[TiDB 执行计划文档](https://docs.pingcap.com/tidb/v8.5/explain-overview/) · [OceanBase 执行计划文档](https://docs.oceanbase.com/oceanbase-database/V4.3.5-explain-mysql-compatible-mode)

## 结果

| 场景 | TiDB 实际执行 | OceanBase 计划与实际返回 |
| --- | --- | --- |
| 日程第一页 | `IX_fn_calendar_personal_schedule_OwnerStartAtUtc` 有序范围扫描读取 360 个索引条目，回表筛选租户、状态和结束时间后输出 25 行 | 相同索引范围扫描，计划估算 360 个范围条目和 25 行输出。租户、状态及结束时间作为回表过滤 |
| Outbox 有积压 | `IX_fn_outbox_message_Pending` 范围扫描读取 96 个索引条目，过滤后 80 条进入候选排序，TopN 返回 64 条 | 相同索引范围扫描加 Top-N 排序，扫描计划估算 80 行，实际候选查询返回 64 条 |
| Outbox 无可领取消息 | 同一索引范围扫描读取 16 个索引条目，过滤后输出 0 条 | 仍使用相同索引与 Top-N，计划估算输出 1 行，实际候选查询返回 0 条 |

## SQL Server 和 MySQL 同场景对照

快照为 `distdb-baseline-comparison-1228`，同一宿主机分别启动 MySQL 8.0.46 和 SQL Server 2022 CU14（16.0.4135.4）的隔离实例。使用 Release JIT Migrator 执行各自正式迁移链，再重复相同的数据规模、分布、日程过滤和 Outbox 队列状态。MySQL 对生产候选查询使用 `EXPLAIN ANALYZE` 和 `FOR UPDATE SKIP LOCKED`。SQL Server 对日程查询及生产 `UPDATE … OUTPUT` 领取语句使用 `SET STATISTICS XML ON`。SQL Server 领取后回滚，并核对未遗留已增加的 Attempts。[MySQL 执行计划说明](https://dev.mysql.com/blog-archive/mysql-explain-analyze/) · [SQL Server 实际计划说明](https://learn.microsoft.com/en-us/sql/t-sql/statements/set-statistics-xml-transact-sql)

| 场景 | MySQL 实际执行 | SQL Server 实际执行 |
| --- | --- | --- |
| 日程第一页 | 按用户与开始时间做索引范围扫描，读取 109 行后返回 25 行 | 同一索引 Seek 读取 109 行，按主键回表并过滤后返回 25 行 |
| Outbox 有积压 | 待处理索引范围扫描返回 80 个符合条件的候选，按发生时间和主键排序后返回 64 个 | 沿 `IX_fn_outbox_message_OccurredAtUtc_Id` 聚集索引读取 9,984 行，领取 64 个 |
| Outbox 无可领取消息 | 待处理索引的范围扫描输出 0 行，候选查询返回 0 行 | 沿同一聚集索引读取 10,000 行，领取 0 个 |

SQL Server 的原子领取在这组历史记录较多的数据中选择了时间顺序扫描。该结果是现有查询形状的观测，尚无同环境优化对照。TiDB 的执行计数与 OceanBase 的估算值各按前表口径记录。跨分区、深分页、并发领取的往返成本、连接池等待和 UUID v7 写放大仍待验证。容量状态为 `Capacity-not-verified`。
