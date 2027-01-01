# Oracle FAQ 索引查询复验

基线为 `main` 的 `b4ed58bcaccf1190be2d7feb694c032cad6996cc` 及任务快照 `oracle-faq-worker-budget-20261227`。验证使用 Windows x64、.NET SDK 11.0.100 和 Docker Desktop 29.10.2。Linux 引擎分配 32 逻辑 CPU、31.2 GiB 内存。Oracle Free 版本为 `23.26.4.0.0`，两轮用同一镜像 `gvenzl/oracle-free:23-slim-faststart`，镜像 ID 前缀 `cebd97783341`。

前一轮在 Hyper-V 来宾的 Oracle 23.26.3 上观察到已通过的 FAQ 场景复跑时触发索引 Worker 取消。旧环境的运行时限与失败记录见 [Oracle Free 独立虚拟机验收](2026-12-27-oracle-hyperv-validation.md)。

## 定位与修复

Oracle 包装命令在每次绑定时转换 SQL，并从转换后的文本提取 ODP.NET 占位参数名。重复执行租户 FAQ 来源校验的原始语句长 29,188 字符，单次转换的三组 P50 为 5.04 至 7.54 毫秒，分配约 1.54 MB。用例捕获的诊断尾部包含 82 次该语句，单次开销会累积到索引阶段。

Oracle 复用按 SQL 字符串实例弱引用关联的方言转换结果和占位参数名集合。绑定参数时按当前命令重新创建参数，由原守卫校验作用域。PostgreSQL 仍按本次绑定的空参数名转换 SQL。性能对照涵盖宿主、租户、修订、索引、审核、发布、撤销和真实根锁取消。两轮各使用一套空库夹具、每例一个数据库用户及测试模型，串行执行同一个用例，诊断队列只保留最近 4,000 项。

转换探针对照了五条实际 Oracle 语句。提供程序的复用结果与直接转换的文本和占位参数集合一致，重复请求同一字符串实例可取到同一绑定计划。

## 同场景结果

Release 构建基线和转换结果复用版本均为零警告、零错误。此处候选仅包含转换结果复用。用例时长包含容器、迁移与业务步骤，基线为 115.0 秒，候选为 84.9 秒。两轮各 1 项通过、零失败、零跳过，宿主和租户均观察到真实根锁等待，取消的事务在三秒内排空。此次 Docker Desktop 基线通过，Oracle 23.26.3 的既有超时来自另一环境。

| 诊断语句 | 样本数，基线 / 候选 | P50 毫秒 | P95 毫秒 | P99 毫秒 |
| --- | ---: | ---: | ---: | ---: |
| `ai.knowledge_faq.current_mysql_tenant` | 82 / 83 | 6.62 / 0.95 | 12.23 / 1.44 | 19.57 / 2.27 |
| `ai.knowledge_answer.sources_mysql_tenant` | 73 / 73 | 2.24 / 0.78 | 5.86 / 1.12 | 6.08 / 1.56 |
| `ai.knowledge_index_session.held_tenant` | 105 / 106 | 1.88 / 0.46 | 5.30 / 0.56 | 6.01 / 2.17 |
| `ai.knowledge_index_task.dispatch_grant_tenant` | 52 / 52 | 2.37 / 0.51 | 7.20 / 0.63 | 10.58 / 0.65 |

这些查询耗时包含客户端转换和数据库调用。两轮以保留的诊断尾部作为样本，耗时用于确认本地单场景的开销变化。端到端只有一次基线和一次候选样本，生产容量维持 `Capacity-not-verified`。

## Oracle UTC 时钟复查

启用转换结果复用后的初次分片通过 6 项，FAQ 生命周期通过，人工发布与 v4 历史在生成租约复查处失败。使用同一测试程序集分别装载未修改的提供程序和复用版本提供程序，两次定向用例都复现。诊断显示消息更新均影响一行，紧接着的 `ai.knowledge_answer.current_mysql_host` 查不到租约，生产事务回滚。

Oracle 基线的 `GenerationExpiresAtUtc` 是保存 UTC 值的无时区 `TIMESTAMP(6)`。旧转换把 `UTC_TIMESTAMP(6)` 改写为有时区的 `CURRENT_TIMESTAMP`，混合类型比较会按会话时区解释无时区列。真库探针在 `+08:00` 让仍有效的 UTC 租约被判为无效，在 `-05:00` 让已过期的 UTC 租约被判为有效。改用 `SYS_EXTRACT_UTC(SYSTIMESTAMP)` 后，两组结果都符合 UTC 窗口。[Oracle 日期时间比较](https://docs.oracle.com/en/database/oracle/oracle-database/26/nlspg/datetime-data-types-and-time-zone-support.html) · [Oracle SYS_EXTRACT_UTC](https://docs.oracle.com/en/database/oracle/oracle-database/26/sqlrf/SYS_EXTRACT_UTC.html)

新回归用例分别将 Oracle 物理会话设为 `+08:00` 和 `-05:00`，核对实际会话偏移后，在同一条命令上重新绑定有效与过期的 UTC 窗口。原始证据为 `history-unmodified-provider.trx`、`history-optimized-provider.trx`、对应查询跟踪及 `oracle-utc-comparison.log`。

## 最终定向结果

- Release 集成构建零警告、零错误。`utc-oracle-clock.trx` 的两个时区用例均通过，零失败、零跳过。
- `utc-oracle-focused.trx` 共 7 项通过、零失败、零跳过，耗时 5 分 34 秒。覆盖引导登录、386 迁移、认证事件、工作流业务命令、知识文件版本、FAQ 生命周期和人工发布 v4 历史。FAQ 两个作用域均通过真实根锁取消断言，人工发布在宿主和租户均保存并读取了 v4 历史。
- Oracle 会话锁定向用例 1 项通过，零失败、零跳过。Oracle 提供程序以 `FullNetAotAnalysis=true` 和 `FullNetOracleNative=true` 构建，零警告、零错误。记录为 `utc-oracle-session-lock.trx` 和 `oracle-provider-aot-analysis.log`。

## 复验入口

```powershell
$env:DOCKER_HOST = 'npipe://./pipe/docker_engine'
$env:TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE = '/var/run/docker.sock'
$env:FULLNET_TEST_REPOSITORY_ROOT = (Get-Location).Path
$env:FULLNET_TESTCONTAINERS_REUSE = '0'
$env:FULLNET_K04_FAQ_TRACE = '1'
dotnet $integrationAssembly --filter 'FullyQualifiedName~AiKnowledgeFaqLifecycleApiTests&Name~Oracle' --minimum-expected-tests 1 --report-trx
$env:FULLNET_K04_FAQ_TRACE = '0'
$matrix = Get-Content eng/testing/test-matrix.json -Raw | ConvertFrom-Json -AsHashtable
$shard = $matrix.integration.shards['oracle-focused']
dotnet $integrationAssembly --filter $shard.filter --minimum-expected-tests $shard.minimum --timeout $shard.timeout --report-trx
dotnet $integrationAssembly --filter 'FullyQualifiedName~Oracle_utc_clock_keeps_live_and_expired_leases_distinct_in_non_utc_sessions' --minimum-expected-tests 2 --report-trx
```

诊断输出与 TRX 保存在系统临时目录 `fullnet-oracle-faq-worker-20261227`，包括 `baseline-live.trace`、`candidate-live.trace`、对应的 TRX 及 SQL 转换探针日志。

## 多级父 FAQ 真库复验

2026-12-30，在 `main` 基线 `65e8b5b34` 的工作区补齐 Oracle 多级父 FAQ 用例，任务快照 `oracle-faq-parent-20261230`。从同一份 JIT Release 集成程序集按提供程序分别执行。数据库使用隔离夹具，派发使用真实索引 Worker，模型响应使用受控测试实现。见[集成测试](../../tests/Full.NET.IntegrationTests/Ai/AiKnowledgeFaqParentApiTests.cs)。

Oracle 在宿主和租户范围均完成二级、三级派生与发布，覆盖来源与修订历史、搜索、问答历史、导出、预览与导入。模型配置漂移与损坏快照被拒绝。撤销根父发布后，子孙 FAQ 的草稿、搜索可见性和传输资格均按原有约束失效，原文来源仍可进行独立搜索。Oracle 用例通过，耗时 4 分 34.208 秒，零跳过。

PostgreSQL 的同一用例通过，耗时 4 分 04.422 秒，零跳过。最终构建零警告、零错误。两轮执行前后的用例及相关程序集摘要一致。

从 Release 集成程序集只运行本场景的两个提供程序。

```powershell
$filter = 'FullyQualifiedName~AiKnowledgeFaqParentApiTests&(Name~Oracle|Name~PostgreSql)'
dotnet $integrationAssembly --filter $filter --minimum-expected-tests 2 --timeout 15m
```

`ai-knowledge-faq-parents-http` 发现数量提高到 8，确保四种数据库的多级父 FAQ 用例及原有迁移、传输用例均可发现。
