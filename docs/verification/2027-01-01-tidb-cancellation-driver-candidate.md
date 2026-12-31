# TiDB 取消兼容候选验证

接续 [TiDB 2,000 在途与 4 Worker 重复切主验证](2027-01-01-tidb-2k-4worker-repeated-failover.md)。起始 `main` 为 `9f63f88b0d9b8cbbe0c0404dc98f7d702c11ad4d`，任务快照为 `tidb-cancel-driver-0101`。本轮用工作区已有的 TiDB 候选实现测试连接取消，兼顾写入回滚和连接池复用。

## 驱动变更

MySqlConnector 在软取消后发送一条内部命令来消化可能迟到的 `KILL QUERY`，然后恢复该连接的状态。TiDB 的 `SELECT` 语法不支持驱动用来丢弃此次结果的 `INTO @variable`。官方 MySqlConnector 2.6.1 和 3.1.0 的会话实现仍包含该语句。上一轮在 TiDB 8.5.5 复现了错误码 1064。[驱动 2.6.1 会话代码](https://github.com/mysql-net/MySqlConnector/blob/2.6.1/src/MySqlConnector/Core/ServerSession.cs) · [驱动 3.1.0 会话代码](https://github.com/mysql-net/MySqlConnector/blob/3.1.0/src/MySqlConnector/Core/ServerSession.cs) · [TiDB SELECT 兼容性](https://docs.pingcap.com/tidb/stable/sql-statement-select/#mysql-compatibility)

实验补丁最先在 MySqlConnector 2.6.1 的固定源码上编译。NuGet 审计将临时预发行版本按 SemVer 判定为低于公告中已修复的正式 2.6.1。隔离 A/B 改用 MySqlConnector 2.6.2 标签的 `775689bb3e1ab55d16171e0795264fa746e364c4`，两组继续经过同一审计。[驱动安全公告](https://github.com/advisories/GHSA-473q-m89c-ghf8) · [2.6.2 变更记录](https://mysqlconnector.net/overview/version-history/#262)

第二个缺陷发生在取消请求发出时。TiDB 日志显示，连接 ID `2529165344` 被驱动的有符号属性格式化为 `-1765801952`，服务端直接以 1064 拒绝 `KILL QUERY`。该次对照中，命令超时走到约 3 秒的断连兜底，450 毫秒的主动取消未中止 4 秒查询。TiDB 握手包只携带连接 ID 的低 32 位，按无符号解释这四个字节仍可能丢失高位。[TiDB Global Kill 和连接 ID](https://docs.pingcap.com/tidb/stable/sql-statement-kill/#behavior-change-descriptions) · [TiDB 8.5.5 握手实现](https://github.com/pingcap/tidb/blob/v8.5.5/pkg/server/conn.go#L401-L412)

连接握手版本包含 `-TiDB-` 时，补丁在建立物理连接时从当前会话读取完整 `CONNECTION_ID()`，用无符号 64 位值生成取消请求。无法确认 ID 时拒绝建立该连接。带查询属性与不带查询属性的取消清理包都改用 `SET @__MySqlConnector__Sleep = SLEEP(0)`，清理确认后才恢复原会话。验证范围首先覆盖保留 TiDB 握手版本的直连与测试代理。[TiDB 用户变量语法](https://docs.pingcap.com/tidb/stable/user-defined-variables/)

TiDB 在持锁语句被中止时还会返回 `1105 context canceled`。补丁只在驱动正在取消当前 TiDB 命令且收到该精确响应时，将它收敛为驱动已有的 `QueryInterrupted`。原始服务端异常随内部异常保留。成功响应继续按成功处理。TiDB 的 `SLEEP` 被中断时可以返回状态值，测试单独核对中断时间及下一条查询。若取消与原 SQL 完成接近，TiDB 可能在连接空闲时关闭它，验证同时检查失效连接是否会被下一次借池替换。[TiDB SLEEP 说明](https://docs.pingcap.com/tidb/stable/miscellaneous-functions/#sleep)

驱动补丁带有上游 MIT 许可。候选程序集以本地预发行包 `2.6.2-fullnet.tidb.cancel.3` 供实验夹具编译。官方 2.6.2 与候选使用各自的构建目录和依赖记录。仓库的正式依赖版本和 Host 的准入状态由现行依赖清单及 ADR-0017 管理。[MySqlConnector 许可](https://github.com/mysql-net/MySqlConnector/blob/2.6.2/LICENSE)

复现时在上游 2.6.2 的独立检出目录执行 `git apply --unidiff-zero <补丁路径>`，再构建实验包。补丁使用零上下文格式，并锁定上面的上游提交。[隔离复测补丁](../../deploy/load/tidb/mysqlconnector-2.6.2-tidb-cancellation.patch)

## 验证口径

- TiDB 8.5.5 双节点直连、双 SQL 轮询代理，以及单独配置为 64 位连接 ID 的 TiDB 节点。分别触发命令超时、请求取消令牌、持锁写事务取消，以及取消与查询完成接近的竞态。检查同一会话中的后续查询、归还池后的会话重置，以及回滚后的数据。
- 用真实 MySQL 8.0 检查同样的取消边界。驱动改动只从 MySQL 协议路径可达，测试不涉及 SQL Server 的查询执行。
- HTTP 对照和候选使用同一台宿主、三实例和 2,000 个闭环在途请求，保持 60/20/10/10 的日程列表、报表目录、日程新增和热点事务配比。API 每实例 20 个普通许可和 24 个池连接。四个 OutboxProcessor 使用批大小 16、每 Worker 并发 1、池上限 8、30 秒租约和 10 秒续租，保持待处理积压。两轮均使用相同的短选举配置及单 TiKV Leader 故障脚本。

## 取消与事务验证

| TiDB 路径 | 官方 2.6.2 的 1064 次数 | 候选的 1064 次数 | 候选按预期回滚的持锁事务 | 候选竞态后的物理连接替换 |
| --- | ---: | ---: | ---: | ---: |
| SQL 节点 1 直连 | 16 | 0 | 4/4 | 0/15 |
| SQL 节点 2 直连 | 15 | 0 | 4/4 | 1/15 |
| 轮询代理 | 13 | 0 | 4/4 | 0/15 |
| 64 位连接 ID 节点直连 | — | 0 | 4/4 | 1/15 |

四条 TiDB 路径的 16 次持锁读写均正常返回命令超时或调用取消，原事务仍能读取此前未提交的写入，显式回滚成功。之后从独立会话读取的值与初始值一致。锁定读写以外的 `SLEEP` 探针在取消到达时及时结束，原会话仍能处理下一条查询。两次竞态中服务端关闭了旧连接，下一次借池成功切换到新的物理会话并执行 `SELECT 1`。

64 位节点的一个样本，握手只提供 ID `3`，而同一物理会话的完整 ID 为 `6582138398750801923`。候选使用后者中止了目标命令并完成回滚。最终 32 位矩阵的连接 ID 落在有符号范围内。较早的组合候选在高位 32 位样本 `2457862146` 上已测到，450 毫秒主动取消在约 462–471 毫秒中止 `SLEEP`，原连接随后可执行查询。这项中间证据与最终 64 位矩阵一起验证完整 ID 的读取和发送。

## 当前验收边界

TiDB 8.5.5 的隔离取消探针通过。工作区后续的报表导出类型变更阻塞了当前树的重新编译，正式 MySQL 回归及 2,000 在途 A/B 已排队复用先前审计通过、校验值一致的两份 Release 夹具。生产仍为 `Capacity-not-verified`，正式 Host 的 TiDB 宿主准入由 ADR-0017 管理。
