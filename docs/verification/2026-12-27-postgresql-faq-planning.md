# PostgreSQL FAQ 查询规划与真实场景复验

基线为 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 及任务快照 `postgresql-faq-oracle-continuation-20261227`。使用 Windows x64、32 逻辑 CPU、63.7 GiB 内存、.NET SDK 11.0.100、PostgreSQL 17.12 和 Redis 5.0.14.1。实例均只监听环回地址，每例自空库迁移，场景依次执行。模型为测试替身，同机有其他负载，数值用于定位 SQL 规划开销。

## 定位与实现

基线 FAQ 生命周期在首次知识搜索返回 `409 ai.knowledge.search_unavailable`。PostgreSQL 服务端记录同一候选查询的两次绑定分别为 9,430 和 9,894 毫秒，第三次被取消。在已迁移的隔离空库中重放相同 SQL，`EXPLAIN (ANALYZE, BUFFERS, TIMING OFF)` 显示三次独立实验的默认规划耗时约 2.2 至 9.9 秒，执行耗时约 1 至 3 毫秒。

PostgreSQL 按已捕获的知识库、文档、版本、发布和任务主键关联父来源与原文叶来源。各来源查询在 `LATERAL` 子查询内规划，`OFFSET 0` 保留此边界。根、发布、代次、权限、租户、身份和模型证明继续在同一条语句中完成。查询保留统一的候选顺序及上限，API 和 Worker 的超时保持原配置。

| 诊断 | 实际观测 |
| --- | --- |
| 知识搜索重放，加入父来源规划边界 | 三次规划约 166 至 184 毫秒，执行约 1.2 至 1.6 毫秒。另一轮在不同同机负载下规划约 545 至 653 毫秒。 |
| 第一轮 PostgreSQL API 复测 | 候选查询首批 30 次服务端绑定约 123 至 268 毫秒。流程推进到发布和再次索引，随后 Worker 的 50 次草稿复核在约 20 秒内累计绑定约 18.9 秒并触发取消。 |
| 草稿复核重放，增加原文叶规划边界 | 同一语句三次规划约 425 至 492 毫秒，增加原文叶边界后约 34 至 55 毫秒。空库与空来源集合用于比较规划开销，真实场景另验证有来源数据。 |

## 复验入口

在隔离 PostgreSQL 实例和 Redis 实例可用时，从 Release 集成程序集执行两条定向用例。

```powershell
dotnet $integrationAssembly --filter '(FullyQualifiedName~AiKnowledgeFaqLifecycleApiTests|FullyQualifiedName~AiKnowledgeFaqParentApiTests)&Name~PostgreSql' --minimum-expected-tests 2 --report-trx
```

## 实际结果

Release 构建零警告、零错误。PostgreSQL 17.12 两条定向用例耗时 6 分 23 秒，2 项通过、零失败、零跳过。生命周期用例覆盖宿主和租户范围的来源、修订、索引、审核、发布、撤销与根锁取消。多级父来源用例覆盖真实派生、模型配置漂移拒绝、搜索、历史、导入导出和父发布撤销后失效。业务用例的隔离库及 Redis 已停止并清理。原始结果 `postgres-faq-leaves.trx`、查询诊断与对照输出保留在系统临时目录 `fullnet-postgresql-faq-oracle-20261227`。规划实验实例已停止，其数据目录和部分生成文件的删除受到执行策略阻止。

从本轮 Release 程序集对照改动前后的 SQL，SQL Server、MySQL 和 Oracle 各有 20 个变体的语句文本、声明作用域和绑定完全一致。PostgreSQL 的 20 个变体使用各自规划边界，声明作用域和绑定一致。

`postgresql-focused` 发现 8 例，包含新增的 PostgreSQL 多级父来源场景。`oracle-focused` 发现 7 例。Oracle 登录冒烟在创建夹具前失败，Docker Desktop Linux daemon 报告无法启动。Oracle 23 真库验收仍待执行。

本轮为定向验证，生产容量状态仍为 `Capacity-not-verified`。
