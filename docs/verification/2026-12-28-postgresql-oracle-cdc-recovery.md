# PostgreSQL 与 Oracle 本地 CDC 切流与恢复复验

工作区为 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，任务快照 `pg-oracle-cdc-local-20261228`。验收使用 Windows x64、.NET SDK 11.0.100 和 Docker Desktop 29.10.2，数据库镜像为 `postgres:17-alpine`、`gvenzl/oracle-free:23-slim-faststart`。Kafka 为 4.1.2，Debezium 为 3.4.3.Final。两个数据库在各自的测试容器内运行。

## CDC 切流与回退

| 场景 | 结果 | 耗时 |
| --- | --- | ---: |
| PostgreSQL `pgoutput` | 通过 | 4 分 53.0 秒 |
| Oracle `LogMiner` | 通过 | 2 分 49.5 秒 |

共 2 项通过、零失败、零跳过，总计 7 分 43.7 秒。两库均验证了真实业务 HTTP 产生的影子样本、正式切流和 Kafka Inbox 投递、回退期间业务写入回滚、模拟审计写入故障后连接器恢复，以及正式回退后的轮询接续和终态幂等。

本地 Java 过滤器构建及测试通过，JAR 的 SHA-256 为 `5e7a398885d31244392357492dae7edfb81d11e8d8574a2e5354588d25e9144e`。部署契约原先在 Compose 中查找 Debezium 基础镜像标签，修正后的断言校验 Compose 的过滤器镜像和构建目录，以及 Dockerfile 两个阶段固定的基础镜像摘要。部署和消息测试分片契约共 18 项通过。

首次隔离构建遇到并行修改中的 MySQL 迁移类型缺失。后续复用该类型补齐后生成的 Release 测试程序集，运行前后核对关键程序集摘要。原始结果保存在系统临时目录 `fullnet-pg-oracle-cdc-20261228`，包括 `pg-oracle-cdc.trx`、`integration-inputs.json` 和 `connector-contract-fixed.log`。

```powershell
dotnet $integrationAssembly --filter 'FullyQualifiedName~MessagingCutoverRollbackDebeziumTests&(Name~PostgreSql_business_http_cutover|Name~Oracle_business_http_cutover)' --minimum-expected-tests 2 --report-trx
node --test tests/testing/messaging-control-matrix.test.mjs tests/deployment/messaging-cdc-contract.test.mjs
```

## 数据库归档恢复

以同一份 Release 程序集运行 `AdditionalDatabaseBackupRestoreTests`。PostgreSQL 使用 `pg_dump` 与 `pg_restore` 恢复到独立数据库，Oracle 使用 `expdp` 与 `impdp` 恢复到独立 Schema。两项均通过，零失败、零跳过，总计 1 分 39.4 秒。恢复库中的 Outbox 二进制载荷、UTC 时间、租户标识与迁移日志均通过核对。恢复后重跑 Migrator 执行零条迁移，修改恢复库的事件类型后源库仍可读出原始值。原始结果为 `pg-oracle-database-restore.trx`。

```powershell
dotnet $integrationAssembly --filter 'FullyQualifiedName~AdditionalDatabaseBackupRestoreTests' --minimum-expected-tests 2 --report-trx
```

## 生成配置的联测

任务快照 `pg-oracle-rendered-cdc-20261228`。现有 PostgreSQL 与 Oracle 切流用例在隔离夹具中调用 `Render-FullNetCdcStream.mjs`，分别把生成的正式、影子配置注册到真实 Connect。测试只注入连接占位符，Oracle 按生成的名称预建两个历史 Topic。原有固定路由、Outbox 与心跳表、事件版本、历史 Topic 和目标 Topic 均使用生成值。

Release 构建零警告、零错误。PostgreSQL `pgoutput` 用例耗时 4 分 56.6 秒，Oracle `LogMiner` 用例耗时 3 分 55.9 秒。共 2 项通过，零失败、零跳过，总计 8 分 53.7 秒。两库均完成真实影子采集、正式切流、Kafka Inbox 交付、暂停围栏、审计失败后的恢复和回退后的 Legacy 接续，Oracle 的 PDB 固定行心跳也实际提交。

Java 过滤器测试通过，插件摘要与前次一致。部署及分片契约共 22 项通过。原始 TRX、步骤记录、源文件与程序集摘要保存在系统临时目录 `fullnet-pg-oracle-rendered-cdc-20261228`。测试前后的选定输入摘要一致。[离线生成与部署门禁](../../deploy/messaging/README.md#离线生成专用流配置)

本次 CDC 证据覆盖本地试点流，恢复证据覆盖本地数据库归档。生产拓扑的连接器、权限、位点保留、切流与回退，以及对象存储、密钥、外部回执和 RPO/RTO 仍按目标环境验收。生产容量维持 `Capacity-not-verified`。[CDC 运维门禁](../operations/cdc-kafka-event-delivery.md#生产门禁未验证项) · [应用恢复门禁](../operations/application-recovery.md)
