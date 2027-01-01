# CDC 单流切换与回退本地验收

## 2026-12-30 本地验收结论

隔离环境已实际对 `fullnet.organization.unit.changed`（版本 1）执行切流，验证投递后回退到 `LegacyPolling`。关闭 `Messaging:DeliveryCutover:Enabled` 仅阻止新切换，已交给 CDC 的流仍会继续投递。恢复发布权须执行[回退流程](../runbooks/cdc-kafka-cutover-rollback.md#4-回退cdckafka--legacypolling)并对账。

| 本地范围 | 可复核结果 |
| --- | --- |
| [四库单流](#四库单流试点) | SQL Server、MySQL、PostgreSQL、Oracle 最终 4/4，覆盖关闭拒绝、授权切换、Inbox 投递、故障补偿和回退。 |
| [故障与源窗口](#本地故障与预警续验) | 首轮 4/6 通过。两项源窗口告警修正后单独复测 2/2，旧窗口仍已丢失。 |
| [Native 自动 TTL](#native-自动-ttl-续验) | 正式和首个重试 Topic 各 2/2，窗口裁剪后拒绝不安全的恢复。 |
| [JIT 双 Worker 半小时长稳](#jit-双-worker-半小时长稳) | SQL Server、MySQL 各 30 分钟，2/2。该场景验证消息投递可靠性。 |
| 双 API、双 Worker 故障接管 | [JIT](#jit-双-api双-worker-故障接管) 和 [Linux x64 Native](#linux-x64-native-双-api双-worker-故障接管) 各 2/2。 |
| [JIT 单实例切流窗口](#2026-12-30-jit-单实例切流窗口) | SQL Server 和 MySQL 共 2/2。仅指定 API 短期开启入口，关闭后验证两台 API 的发布权、故障接管和回退。 |
| [Helm 单次切流 Pod](#2026-12-30-helm-单次切流-pod) | 三版 Helm 的运行配置测试各 34/34。四库共 12 份 Pod 草案通过离线结构校验，未向集群提交。 |
| [kind 单实例切流入口](#2026-12-30-kind-单实例切流入口) | 本地 Kubernetes 实测 7/7 次状态读取、3/3 次业务端点核对通过。仅临时 Pod 开启入口，删除后两台常驻 API 仍关闭，发布权保持 LegacyPolling。 |
| [kind 实际切流与回退](#2026-12-30-kind-实际切流与回退) | SQL Server、Kafka 和 Connect 实测 1/1。临时 Pod 切换发布权后退出，双 Worker 完成消费，常驻 API 回退成功，后续 Legacy 写入未推进正式 Topic。 |
| [MySQL 切流与 Worker 启动复测](#2026-12-30-mysql-切流与-worker-启动复测) | 修正测试环境后，MySQL 和 SQL Server 各 1/1。两个数据库的 Workflow 消费异常、DLQ 投影重试和数据库准入拒绝均为零。 |
| Prometheus 实际触发及恢复 | [源端与 Kafka 时间告警](#2026-12-30-本地-prometheus-告警与恢复)各 1/1，[Connector 与生产者保护告警](#2026-12-30-connector-停运和持久回退保护告警)最终 2/2。 |
| [部署 SQL](#2026-12-30-部署-sql-预检) | SQL Server、MySQL 隔离容器实测通过，收口时复核 10 份输入摘要无变化。 |

收口快照 `cdc-local-closeout-20261230`，HEAD `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`。复核了各阶段原始 TRX，保留首轮失败和输入变化导致的无效批次。各阶段基线见下文，本次未重新执行长稳或四库集成。新增 API 和 Worker 默认及环境配置检查，随部署契约与测试入口回归共 45/45 通过，零跳过。

```powershell
pnpm test:task:start -- cdc-local-closeout-20261230
node --test tests/deployment/messaging-cdc-contract.test.mjs tests/testing/messaging-control-matrix.test.mjs tests/testing/messaging-dual-worker-admission.test.mjs
```

目标环境未切流。现场仍须核对实际配置与构件、访问权限、源位点及保留窗口、告警送达、影子证明和对账回退条件。未完成完整容量清单，保持 `Capacity-not-verified`。

## 四库单流试点

2026-12-29 在 `main` 工作区验收，HEAD 为 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，任务快照为 `cdc-local-pilot-gates-20261229`。采用 Windows x64、.NET SDK 11.0.100、Docker Engine 29.10.2、Kafka 4.1.2、Debezium 3.4.3.Final 和 Release JIT 测试宿主。每个数据库使用隔离测试资源，操作同一个已登记的组织单元事件流。

首轮 PostgreSQL 和 Oracle 完成切流与回退。SQL Server 和 MySQL 使用缺少精确事件过滤器的通用模板，影子证明接口返回 HTTP 422，两库均未发生所有权交接。部署配置生成器随后补齐这两种提供程序，正式与影子配置分别绑定源表、类型、版本、目标 Topic 和历史 Topic。MySQL 还要求两个独立的复制客户端 server ID。

| 数据库 | 捕获路径 | 最终结果 | 用例耗时 |
| --- | --- | --- | --- |
| SQL Server | CDC 和 SQL Server Agent | 通过 | 4 分 45.5 秒 |
| MySQL | ROW Binlog | 通过 | 5 分 34.8 秒 |
| PostgreSQL | pgoutput | 通过 | 4 分 13.5 秒 |
| Oracle | LogMiner | 通过 | 2 分 22.8 秒 |

最终四库用例共 4 项通过、0 项失败、0 项跳过，用时 16 分 57.9 秒。每库先在切流开关关闭时由真实业务 HTTP 写入影子样本并取得证明，持有效证明仍不能在关闭状态切流。开启后完成授权切换，关闭开关后继续由 CDC 投递到 Kafka Inbox。测试实际暂停和恢复 Connector，验证围栏内业务事务回滚、审计写入故障恢复、成功回退后的 Legacy 接续及终态幂等。开关测试修改隔离测试宿主已绑定的选项，目标环境的配置发布与重启过程仍待验证。

部署和分片契约共 24 项通过。Java 过滤器构建与测试通过，JAR SHA-256 为 `5e7a398885d31244392357492dae7edfb81d11e8d8574a2e5354588d25e9144e`。最终 Release 构建零告警、零错误。真实复测前后，测试 DLL、配置生成器、八份源模板及两个切流测试文件的摘要一致。

原始结果位于系统临时目录 `fullnet-cdc-local-pilot-20261229`，包括 `local-pilot.trx`、`local-pilot-final.trx`、`final-stage-trace.log` 及输入摘要。

```powershell
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
$env:DOCKER_CONTEXT = 'desktop-linux'
node scripts/testing/build-kafka-stream-filter.mjs
node --test tests/deployment/messaging-cdc-contract.test.mjs tests/testing/messaging-control-matrix.test.mjs
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --no-restore --nologo

$r = Join-Path $env:TEMP 'fullnet-cdc-local-pilot-20261229'
$assembly = 'tests/Full.NET.IntegrationTests/bin/Release/net11.0/Full.NET.IntegrationTests.dll'
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
$env:FULLNET_TESTCONTAINERS_REUSE = '0'
$env:FULLNET_KAFKA_STREAM_FILTER_JAR = $plugin.jar
$env:FULLNET_KAFKA_STREAM_FILTER_SHA256 = $plugin.sha256
$env:FULLNET_REAL_CONTROL_TRACE = Join-Path $r 'final-stage-trace.log'
node scripts/testing/run-integration-shard.mjs --assembly $assembly --filter 'FullyQualifiedName~MessagingCutoverRollbackDebeziumTests' --minimum-expected-tests 4 --timeout 45m --no-ansi --progress off --report-trx --report-trx-filename (Join-Path $r 'local-pilot-final.trx')
```

`$plugin` 来自过滤器构建命令的 `FULLNET_STREAM_FILTER` 输出。目标环境和访问配置尚未提供，实际环境未执行切流。目标侧仍须核验 Connect 受信构件、Kafka 权限和保留策略，以及影子 lag、切流对账和回退条件。故障与预警续验见下节。长稳、Native AOT 和容量未复测，容量状态维持 `Capacity-not-verified`。[部署配置](../../deploy/messaging/README.md#离线生成专用流配置) · [切流运行手册](../runbooks/cdc-kafka-cutover-rollback.md#1-切流legacy--cdckafka)

## 本地故障与预警续验

续验快照 `cdc-resilience-gates-20261229`，仍在同一 HEAD，用户确认范围为本地。首轮聚焦测试发现 6 项，4 项通过、2 项失败、0 项跳过。复用的程序集在等待资源锁期间由同工作区另一构建于 12:31:29 生成，实际测试 12:31:32 启动。运行后的程序集摘要及运行前后未变的测试源码摘要保留在证据目录。

| 故障场景 | 结果 |
| --- | --- |
| 三 Broker、RF=3，暂停一个非 Leader 节点 | 通过。minISR=2 的 Topic 确认并读回 20 条独立记录。minISR=3 的 Topic 在中断期间拒绝，恢复前后各确认 1 条。从暂停到恢复三个 ISR 并重新确认写入为 27.66 秒。 |
| 正式与重试 Topic 的回退拓扑 | 2 项通过。继承 compact、混合策略、配置读取被拒、历史窗口裁剪和同名 Topic 重建均未通过回退门禁。 |
| Broker 追加时间与保留比例 | 通过。真实组位点推进使风险比例下降，排空后为零，身份或策略不合格时保持未知。 |
| SQL Server、MySQL 源窗口告警首轮 | 2 项失败。旧诊断 Connector 使用通用路由，被监控拒绝，未产生可信的初始位点样本。测试夹具已将原 Connector 与恢复基线都绑定到专用流，并在确定各自的隔离前缀后设置过滤源。 |

原始 TRX、日志、摘要及三 Broker 证据保存在系统临时目录 `fullnet-cdc-resilience-20261229-3ce178c3`。部署和分片契约复验 24 项通过。Broker 窗口裁剪使用 DeleteRecords，本轮没有重跑真实自动 TTL 专项或生产独立故障域演练。

修正后仅复测两项受影响的源窗口告警，**2 项通过、0 项失败、0 项跳过**，用时 11 分 21.4 秒。SQL Server CDC 清理及 MySQL Binlog 清理后，两库的 `fullnet_messaging_connector_offset_unrecoverable` 都实际变为 1，Prometheus 原告警进入 firing。新建隔离基线后指标恢复为 0，告警解除，旧 Connector 保持暂停。原业务窗口没有恢复，演练证明的是告警和隔离后的观测恢复。复测前后所选程序集、夹具和 Prometheus 规则摘要一致。

下列命令使用上节的 Release 程序集和 Docker 环境，测试日志重定向至证据目录。

```powershell
$r = Join-Path $env:TEMP 'fullnet-cdc-resilience-20261229-3ce178c3'
$env:FULLNET_API_SCHEMA_TEMPLATE = '0'
$env:FULLNET_MESSAGING_EVIDENCE_DIR = $r
$filter = 'FullyQualifiedName~MessagingKafkaQuorumRecoveryTests|FullyQualifiedName~KafkaRollbackTopologyTests|FullyQualifiedName~KafkaRetentionTimeObservationTests.Real_append_time_tracks_committed_position|FullyQualifiedName~MessagingCdcSourceAlertLoopTests'
node scripts/testing/run-integration-shard.mjs --assembly $assembly --filter $filter --minimum-expected-tests 6 --timeout 25m --no-ansi --progress off --report-trx --report-trx-filename (Join-Path $r 'cdc-resilience.trx')

$retry = Join-Path $r 'source-alert-rerun'
$env:FULLNET_MESSAGING_EVIDENCE_DIR = $retry
node scripts/testing/run-integration-shard.mjs --assembly $assembly --filter 'FullyQualifiedName~MessagingCdcSourceAlertLoopTests' --minimum-expected-tests 2 --timeout 18m --no-ansi --progress off --report-trx --report-trx-filename (Join-Path $retry 'source-alert-rerun.trx')
```

## Native 自动 TTL 续验

续验快照 `cdc-native-automatic-ttl-20261229`，基线仍为 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。正式和首个重试 Topic 的专属入口可直接使用标准 IntegrationTests 隔离构建，仍要求分别提供 API 和 Worker Native 发布根。程序集布局、缺少原生宿主拒绝、输入指纹及分片检查共 17 项通过。

本地 Linux x64 API 与 Worker 均已生成 Native ELF。每个角色均有 7 项已登记的第三方发布告警，通过发布工具和源码输入守卫。API 初次托管编译期间检测到并行源码变化，增量重编译稳定后才链接。对现行仓库再次检查，API 的 199 项和 Worker 的 210 项 Messaging 源码身份均匹配。

| 角色 | ELF SHA-256 |
| --- | --- |
| API | `2a1b9ffce426ca3869a4f082a004276e1be6462c2d07851526f5ede771139feb` |
| Worker | `7c6a3fcbcb4b2af3d35504dd23d5ff9a9d16555ffb498945f5cce156fe53f6b3` |

发布日志与证据位于系统临时目录 `fullnet-cdc-auto-ttl-20261229-7cc16fb4`。执行走[自动 TTL 专属入口](../operations/kafka-capacity-runner.md#2026-10-30-自动ttl控制窗口)。以上是本轮发布和测试入口证据，真实 TTL 结论以随后两个场景的业务断言和 TRX 为准。

首轮正式和重试 Topic 入口在镜像检查阶段失败，均未开始用例。Windows Docker CLI 无法直接使用给 .NET Testcontainers 的命名管道地址。入口和原生宿主夹具后来显式传递 Docker context，保留 .NET 进程的原管道配置。同一进程环境下验证了 Connect 镜像和插件的真实摘要，修正后的 Release 测试程序集构建零告警、零错误。

首次实际执行的正式 Topic 双库用例完成业务断言，TRX 为 2/2。运行期间 `eng/testing/test-matrix.json` 有并行变化，入口的运行后输入校验失败，整个执行保留为未登记验收。正式 Topic 结论以矩阵稳定后的重跑为准。

首个重试 Topic 通过 2 项，0 失败、0 跳过，用时 7 分 02.3 秒。证据位于 `component-native-auto-ttl-retry-JKbBqF`，实际使用标准隔离构建的 `bin/Full.NET.IntegrationTests/release/Full.NET.IntegrationTests.dll`，运行输入前后一致。两库均观察到原 Topic 低水位从 0 自然推进到 1，原激活和围栏保留、恢复未发送 Connector resume、围栏内业务写入返回 503。正式组位点、投影及 Outbox 数量未变。

正式 Topic 重跑通过 2 项，0 失败、0 跳过，用时 7 分 48.3 秒。证据位于 `component-native-auto-ttl-formal-dcD5DG`。两库均观察到原 Topic 低水位从 0 自然推进到 2，保留原激活与围栏且未发送 resume。部分执行的重放在原窗口过期后返回 409，保留原快照、断点和已确认计数。两次最终执行的测试程序集、Native 宿主、矩阵、过滤器及控制器输入清单逐项一致。

本次范围是本地双库、正式 Topic 和首个重试 Topic 的自动保留清理。未重跑其他重试阶段、长稳或容量，未执行目标环境切流。容量继续为 `Capacity-not-verified`。

## JIT 双 Worker 半小时长稳

任务快照为 `cdc-dual-worker-soak30-20261229`，基线仍是 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。每库使用隔离 SQL Server 或 MySQL、Kafka、Debezium Connect、两个 JIT Release API 和两个实际 Worker。按每秒一次真实组织单元创建请求运行，分别注入 Worker 退出和替换、独享 Broker 暂停 10 秒。验收核对真实业务投影、追加 Outbox 与 processed Inbox、正式及重试组位点、零积压、零死信和无新增数据库死锁。独立合成探针只用于验证第二个 Connector。

双库 60 秒预检 2 项通过、0 失败、0 跳过，各写入并处理 60 条，最终积压为零。预检用时 8 分 30.2 秒（含搭建、故障和清理），真实短测每库 60.0 秒。预检 HTTP P99 为 MySQL 34.1ms、SQL Server 24.5ms；含故障的端到端投递 P99 分别为 44.8s、49.3s，排空分别用时 23.8s、26.3s。正式测试使用相同实际 API、Worker、Connect 过滤器、分片和控制器运行输入。

定向入口和准入测试 19 项通过，Release 构建零告警、零错误，过滤器 Java 测试通过。证据目录为系统临时目录 `fullnet-cdc-soak30-20261229-763aecc7`。半小时场景每库独立计时，原有 60 分钟入口和容量门槛继续各用原有配置。

半小时入口最终 **2 项通过、0 失败、0 跳过**，双库串行执行共用时 1 小时 6 分 20.9 秒，包含启动、切流、两段负载、排空和清理。两库运行前后的输入摘要一致，短测和长稳的运行闭包清单逐项一致。两库均无请求失败、新增数据库死锁、重复 Inbox 或死信，最终消费组各有两个成员，正式及重试组位点与各自 Broker 水位对齐。

| 数据库 | 实测秒数 | 写入 / 处理 / 最终积压 | HTTP P50 / P95 / P99 | 投递 P50 / P95 / P99 | 采样最大积压 | 停载后排空 |
| --- | ---: | --- | --- | --- | ---: | ---: |
| MySQL | 1,800.01 | 1,800 / 1,800 / 0 | 16.4 / 27.2 / 42.9 ms | 0.29 / 5.28 / 35.03 s | 34 | 1.16 s |
| SQL Server | 1,800.01 | 1,800 / 1,800 / 0 | 13.2 / 26.1 / 51.9 ms | 3.98 / 5.60 / 35.54 s | 38 | 5.18 s |

投递延迟包含 Worker 替换与 Broker 暂停期间的事件。MySQL 与 SQL Server 的三个独享容器分别取得 56、57 轮样本，单容器采样最大 CPU 分别为 15.36% 和 12.90%，单容器采样最大内存分别为 693.1 MiB 和 1,936.4 MiB。每库均验证了五次真实认证续期。上述范围为本机每秒一个真实写请求，保持 `Capacity-not-verified`。本轮未执行正式部署切流。

短测与半小时证据分别在 `component-dual-worker-smoke-7JlVKk`、`component-dual-worker-soak-30m-odxgpA`。两目录保留 TRX、准入与输入清单、故障时点、积压和容器样本。以下命令使用上文的 Windows Docker 环境和过滤器构建输出。

```powershell
$evidence = Join-Path $env:TEMP 'fullnet-cdc-soak30-20261229-763aecc7'
$build = Join-Path $evidence 'build'
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
$env:DOCKER_CONTEXT = 'desktop-linux'
$env:FULLNET_KAFKA_STREAM_FILTER_JAR = $plugin.jar
$env:FULLNET_KAFKA_STREAM_FILTER_SHA256 = $plugin.sha256
$env:FULLNET_MESSAGING_SOURCE_MANIFEST = Join-Path $evidence 'controller-source.json'
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 --isolated-output $build -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo
node scripts/testing/run-messaging-reliability.mjs --stage component-dual-worker-smoke --build-root $build --output $evidence
node scripts/testing/run-messaging-reliability.mjs --stage component-dual-worker-soak-30m --build-root $build --output $evidence
```

## JIT 双 API、双 Worker 故障接管

任务快照为 `cdc-dual-process-recovery-20261229`。本轮使用 `messaging-process-recovery` 双库分片，最低发现数和最低通过数均为 2，执行时限为 40 分钟。实际运行前后比对分片、验收脚本、测试程序集、API、Worker、控制器源码、Connect 镜像及流过滤插件。正式与影子 Connector 分别绑定自己的源表、事件类型、版本和目标 Topic。

首轮 `process-bGDwiR` 共 2 项失败、0 通过、0 跳过，用时 14 分 33.9 秒。两库都在 Worker 断网恢复、业务投影恢复后，查询消费组时出现 `DescribeConsumerGroupsException: Local: Timed out`。JIT 观察端和 Worker 同走故障代理，断网期间观察端同样失去了 Broker 连接。

修复后 JIT 故障用例为观察端保留独立监听器，API 与 Worker 仍走故障代理。测试核对两条链路对应同一集群。在 Worker 断网期间，先确认正式 Topic 末端位点增加 1，再检查新投影仍不存在，恢复网络后等待该投影落库。原有进程退出、消费组和位点断言全部保留。

定向脚本检查 20 项通过，Java 过滤器测试通过，修复后 Release 构建零警告、零错误。原始结果位于系统临时目录 `fullnet-cdc-process-recovery-20261229-a33388ea`。命令中的 `$plugin` 取自过滤器构建输出的 `FULLNET_STREAM_FILTER` JSON，控制器文件清单在构建前根据本轮输入生成。

```powershell
$evidence = Join-Path $env:TEMP 'fullnet-cdc-process-recovery-20261229-a33388ea'
$build = Join-Path $evidence 'build'
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
$env:DOCKER_CONTEXT = 'desktop-linux'
node scripts/testing/build-kafka-stream-filter.mjs
node --test tests/testing/messaging-dual-worker-admission.test.mjs tests/testing/messaging-control-matrix.test.mjs
node scripts/testing/run-build-with-resources.mjs --cpu 4 --memory-gib 6 --isolated-output $build -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
$env:FULLNET_KAFKA_STREAM_FILTER_JAR = $plugin.jar
$env:FULLNET_KAFKA_STREAM_FILTER_SHA256 = $plugin.sha256
$env:FULLNET_MESSAGING_SOURCE_MANIFEST = Join-Path $evidence 'controller-source-fix.json'
node scripts/testing/run-messaging-reliability.mjs --stage process --build-root $build --output $evidence
```

复测 `process-AJgVM0` **2 项通过、0 失败、0 跳过**，用时 21 分 58.7 秒。MySQL 用时 10 分 42.0 秒，SQL Server 用时 11 分 16.2 秒。TRX 与结果清单一致，进程退出码为 0，程序集和运行依赖摘要均未变化，16 份控制器输入复核一致。两库均完成以下检查。

- API 在暂停意图落库后、实际暂停后分别退出，由另一实例恢复同一代次。旧执行者失锁后迟到的暂停与恢复指令均由 Worker 按持久化终态纠正。
- Connect 断连、同名 Connector 配置漂移、源库断网导致真实任务失败期间保持写入保护。会话权威库不可用时，受保护请求返回 401。
- Worker 在 Inbox 已提交但 Kafka 位点未提交时退出后完成接管。断点重放等租约自然到期后继续同一操作，正式组位点不变，目标消息只有一条已处理 Inbox。死信重读保留原恢复时间。
- 回退提交后丢失 HTTP 响应，重复恢复未重启旧 Connector。最终发布权归还 Legacy，保护已解除，后续真实写入未推进正式 Topic，业务投影与审计检查通过。

仅在本地隔离实例中执行切流和回退。未修改部署开关，本轮未运行 Native 多进程故障矩阵或目标环境切流，容量仍为 `Capacity-not-verified`。

## Linux x64 Native 双 API、双 Worker 故障接管

2026-12-30 的官方 `native-process` 入口 **2 项通过、0 失败、0 跳过**，退出码为 0，用时 22 分 10.1 秒。MySQL 用时 10 分 47.0 秒，SQL Server 用时 11 分 21.7 秒。测试使用隔离数据库、真实 Kafka 与 Debezium、Linux x64 原生 API 和 Worker。两库都在完成切流后注入故障，最终恢复 Legacy 发布权、解除写入保护，确认旧 Connector 保持暂停，回退后的业务写入未推进正式 Topic。

- 在写入暂停意图后和实际暂停后分别终止 API，另一实例接管同一回退操作。原执行者失锁后，Worker 根据持久终态纠正迟到的暂停和恢复指令。
- Connect 断连、同名路由变更及真实任务失败时保留写入保护。Worker 与 Kafka 断连期间确认消息已入队且未生成业务投影，恢复后排空。会话数据库不可读时拒绝受保护请求。
- 在 Inbox 提交后、Kafka 位点提交前终止 Worker。断点重放由新实例在租约到期后继续，正式消费组位点未变，目标消息仅一条已处理记录。死信重复投影未覆盖恢复时间。最终回退响应丢失后重复恢复，未重启旧 Connector。

任务快照为 `cdc-native-process-recovery-20261229`。API 发布于 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，Worker 和正式验收使用 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，两次提交仅相差一份股票量化方案文档。共享工作区存在其他并行修改。API 链接期间有 4 份非本轮原生输入变化，涉及 OpenAPI 索引与 Jobs 源码。两次最终发布的托管产物、原生输入、发布工具及各自发布时 HEAD 守卫均通过。结论只覆盖下列实测产物及场景。

| 角色 | ELF SHA-256 | Messaging 输入 | 已登记第三方告警 |
| --- | --- | ---: | ---: |
| API | `fb7d36434c2776d2ed537474ee45581e5772ee81243820304636a0f5476bd448` | 199 | 7 |
| Worker | `b2c3596ec30cff8ec11d501f851e6fa0e69f6e30d2aca81d537404d05b99aaa1` | 210 | 7 |

控制器最终 Release 构建零告警、零错误，17 份输入复核一致。测试前后程序集和运行依赖摘要一致，两库观察端与应用端分别指向同一 Kafka 集群。另对运行中的容器抽查 `/proc/1/exe`，MySQL 各 1 个 API 和 Worker、SQL Server 各 2 个 API 和 Worker 均匹配实际发布摘要。两库最终接管的 4 个 Worker 均在 SIGTERM 后以 0 退出。已确认本轮累计启动的 26 个原生宿主容器均已回收。

早期 API 产物因 Inbox 查询源码变化被拒绝复用。Worker 曾因 Jobs、Points、Growth 依赖在编译中变化、Docker 与 WSL 中断、挂载目录 I/O 错误而失败。三次链接后的输入检查分别发现 MySQL 嵌入资源、这些资源与 Jobs 契约、Points 契约发生变化，均未登记通过。控制器曾出现旧锁、排队超时及 Roslyn 异常，数据库故障代理和项目引用更新后重新构建。以上均为正式用例执行前的失败，未替代双库 TRX。

原始记录在系统临时目录 `fullnet-cdc-native-recovery-20261229-3dc4b24e`，包括两份发布清单、构建与失败日志、`pid1-checked.ndjson` 及 `native-process-XeSMFo` 下的 TRX、执行命令、结果、输入摘要和故障阶段记录。已清理本轮临时编译目录、发布二进制及过滤器产物。以下记录实际命令，`--resume` 使用本轮首次发布生成的归属目录，`$plugin` 取自过滤器构建输出，控制器清单在最终构建前生成。

```powershell
$evidence = Join-Path $env:TEMP 'fullnet-cdc-native-recovery-20261229-3dc4b24e'
$build = Join-Path $evidence 'build'
$apiRoot = Join-Path $evidence 'api-2Qvef8'
$workerRoot = Join-Path $evidence 'worker-K4i33S'
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
$env:DOCKER_CONTEXT = 'desktop-linux'
pnpm run doctor --profile backend
node scripts/testing/build-kafka-stream-filter.mjs
node scripts/testing/run-messaging-native-publish.mjs --host api --output $evidence --resume $apiRoot
node scripts/testing/run-messaging-native-publish.mjs --host worker --output $evidence --resume $workerRoot
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 6 --isolated-output $build -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
$env:FULLNET_KAFKA_STREAM_FILTER_JAR = $plugin.jar
$env:FULLNET_KAFKA_STREAM_FILTER_SHA256 = $plugin.sha256
$env:FULLNET_MESSAGING_SOURCE_MANIFEST = Join-Path $evidence 'controller-source-restore2.json'
node scripts/testing/run-messaging-reliability.mjs --stage native-process --build-root $build --output $evidence --native-api-root $apiRoot --native-worker-root $workerRoot
```

本轮仅验收本地双库组织单元事件流的 Native 多进程故障恢复。未变更部署开关，未执行目标环境切流、其他提供程序的 Native 故障矩阵或容量复测。容量维持 `Capacity-not-verified`。

## 2026-12-30 本地 Prometheus 告警与恢复

在 `main` 工作区执行，HEAD 为 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，任务快照为 `cdc-local-live-alerts-20261230`。首次 Release 构建在 Growth 的 `RewardSource.cs` 遇到 CS0246，未执行测试。确认 `ActivationStore.cs` 已写入工作区后，复用同一隔离目录重建，0 警告、0 错误。未修改 Growth。两份入口脚本测试合计 21/21 通过，0 跳过。

告警分片使用标准 Release 集成测试程序集。入口校验实际挂载的 [Prometheus 规则](../../deploy/observability/prometheus-rules.yaml)、所选分片、运行文件与 8 份相关源码。恢复断言同时要求 Prometheus 收到健康样本和对应告警解除，缺失时间序列不能单独证明恢复。

| 独享容器中的操作 | 原规则触发与恢复证据 |
| --- | --- |
| 停止 SQL Server Agent 的 CDC Capture Job | 运行值为 0 持续 5 分钟后触发，重启后运行值回到 1，告警解除 |
| MySQL Binlog 保留期设为 12 小时 | 低于 24 小时持续 10 分钟后触发，改为 48 小时并采到新值后解除 |
| 停止 SQL 采样，保持出口在线 | `capture_job/sqlserver` 样本超过 120 秒预算并持续 2 分钟后触发，快照中样本年龄约 277 秒，恢复真实采样后解除 |
| 测试 Exporter 返回 HTTP 503 | `up=0` 持续 2 分钟后触发，恢复后同时验证 `up=1`、采集任务运行、保留期 48 小时，最终告警列表为空 |

`alerts-9688hh` 通过 1/1，0 跳过，测试进程耗时 12 分 44.849 秒。数据库使用 SQL Server 2022 CU14 与 MySQL 8.0，Prometheus v3.15.0 直接抓取测试出口的真实 Meter，未验证目标环境的 OTLP、Alertmanager 或通知送达。

`component-time-alerts-7FumJk` 通过 1/1，0 跳过，测试进程耗时 10 分 32.283 秒。Kafka 4.1.2 独享 Topic 使用 `LogAppendTime`、30 秒保留期和持续追加的活动段。最早未消费消息年龄与保留时长之比持续大于 0.8，原规则在 600 秒后触发。停止写入并等到发送确认后，消费组提交到实际高水位 1188。观察器测到积压 0 条，Prometheus 采到最大时间比值 0，告警解除。此处用位点提交验证监控恢复，未检验这些消息的业务处理结果。

两次入口均退出 0，程序集与运行依赖的前后摘要一致。程序集 SHA256 为 `de642e28783bb7b11c6ce40fcbd3e9abb10459a1d14b6cb0c44ceaeec8a9c84c`，规则 SHA256 为 `71797dbec634f84e6c01222c593c030080956c1317a6626af8b6c65bf1c909b1`。本轮保留 TRX、输入摘要及告警快照，清理隔离构建输出。未执行目标环境切流或容量复测，保持 `Capacity-not-verified`。

本轮主要命令如下，`controller-source.json` 在构建前记录两个测试、健康采集夹具、Meter 出口及四份 Kafka 采集相关实现的绝对路径与 SHA256。

```powershell
$r = Join-Path $env:TEMP 'fullnet-cdc-live-alerts-20261230-a1'
$build = Join-Path $r 'build'
$env:DOCKER_CONTEXT = 'desktop-linux'
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
$env:FULLNET_TESTCONTAINERS_REUSE = '0'
$env:FULLNET_API_SCHEMA_TEMPLATE = '0'
$env:FULLNET_MESSAGING_SOURCE_MANIFEST = Join-Path $r 'controller-source.json'
pnpm test:task:start -- cdc-local-live-alerts-20261230
node --test tests/testing/messaging-control-matrix.test.mjs tests/testing/messaging-dual-worker-admission.test.mjs
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 6 --isolated-output $build -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers
node scripts/testing/run-messaging-reliability.mjs --stage alerts --build-root $build --output $r
node scripts/testing/run-messaging-reliability.mjs --stage component-time-alerts --build-root $build --output $r
```

## 2026-12-30 Connector 停运和持久回退保护告警

任务快照 `cdc-local-control-alerts-20261230`。新增 `control-alerts` 入口，仅选择 SQL Server 与 MySQL 两个 [控制告警用例](../../tests/Full.NET.IntegrationTests/Messaging/MessagingCdcControlAlertLoopTests.cs)。使用已迁移的独享数据库、单流测试所有权、真实 Debezium、Kafka、Worker 采样器和 Prometheus。测试直接调用所有权存储的回退准备与取消操作，用同一代次解除保护，另一个代次必须被拒绝。该范围不含完整业务回退编排、生产环境授权或通知送达。

1. 首轮 `control-alerts-VBVFzh` 原断言通过 2/2，零跳过，用时 14 分 04.538 秒。SQL Server 的 Connector 先于首个位点就绪，MySQL 的最终快照仍有 `FullNetMessagingObservationUnavailable`，标签为 `connector_lag`。原断言只证明停运和回退保护两条告警恢复，不能证明整体观测健康。
2. 在独享 MySQL 上显式开启 GTID、事务计时及 10000 条历史，原长稳用例的默认配置不变。启动和恢复同时检查 Connector 运行、保护解除、源位点可恢复、实际延迟介于 0 和 30 秒，以及没有仍在触发的 `FullNetMessaging*` 告警。一次构建因其他工作中的 `AdditionalDatabaseCommitReplyTests.Freeze.cs` 出现 3 个 CS8602 中断，文件更新后重建通过。
3. 收紧后的 `control-alerts-F7odrP` 通过 1/2，失败 1 项，零跳过。MySQL 最终告警列表为空。SQL Server 场景创建 Kafka Topic 后立即读取元数据时收到 `UnknownTopicOrPart`，尚未执行告警步骤。此后只对本次新建的同名 Topic 遇到该错误时重查，最多 30 秒，不放宽告警规则或权限检查。
4. 重建期间遇到并行编辑中的 PostgreSQL 测试调用与定义不一致、MSBuild 子节点提前退出和未加引号的并行参数被拆分。上述尝试没有执行测试。其余工作区文件更新后，使用 `'-m:2'` 重建成功，0 警告、0 错误。过滤器自测通过，入口回归 22/22 通过。
5. `control-alerts-PyMcyS` 通过 1/2，失败 1 项，零跳过。MySQL 恢复。SQL Server 的两条控制告警解除后，源端延迟仍为 301.357 秒，未在 150 秒内通过恢复检查。此轮没有证据证明静默时能及时追平。后续仅在该库的保护解除后通过追加式 Outbox 夹具写入一条新诊断消息，核对 Kafka 实际读回的分区键、事件类型、版本，再要求原恢复条件全部满足。该夹具只提供源端活动，不用于证明生产写入授权。

6. `control-alerts-2mIbTV` 通过 2/2，零跳过，耗时 17 分 49.759 秒。SQL Server 在 09:21:58 读回诊断消息，09:22:39 采到健康状态。这轮的诊断消息早于恢复检查，不能证明业务静默时能够恢复。
7. 核对部署条件发现 SQL Server 原夹具仅启用 Outbox 捕获。补用 [独立心跳初始化脚本](../../deploy/messaging/sqlserver/enable-heartbeat-cdc.sql)，并将静默恢复检查安排在写入诊断事件之前。初次编译因 DAP231 停止，已按脚本固定 ID 限定心跳行及其更新记录。重建 0 警告、0 错误。
8. `control-alerts-KzPMFm` 在写出 TRX 前中断，`control-alerts-CputXo` 因遗留资源锁未执行，均不计通过。核对退出进程、独享容器和锁归属后清理本轮遗留锁，复用相同摘要的程序集。

**最终 `control-alerts-vm1IBy` 通过 2/2，零跳过，进程退出 0，用时 15 分 34.070 秒。** 两库均先触发 2 分钟 Connector 停运告警，恢复运行后保持生产者保护，错误代次解除请求被拒绝。持续 5 分钟后生产者保护告警触发，原代次解除成功。两库最终快照中活动告警均为 0。

| 数据库 | TRX 用例耗时 | 停运告警触发 | 保护告警触发 | 恢复证据（本机时间） |
| --- | --- | --- | --- | --- |
| MySQL | 7 分 49.823 秒 | 10:23:00 | 10:26:00 | 10:26:06 验证保护解除、源位点可恢复，延迟在 0～30 秒内 |
| SQL Server | 7 分 42.879 秒 | 10:30:38 | 10:33:38 | 10:33:47 通过静默恢复检查。Outbox 两次计数均为 0，捕获 131 次新的心跳更新。10:33:49 从独享 Topic 的 offset 0 读回诊断消息，分区键、事件类型和版本一致 |

程序集 SHA256 为 `66b988c06944175668dfd66b7a6299e31fc674a2e1be7479f048c9a9bb2323fb`，入口核验程序集和运行依赖前后未变化。此结果只覆盖本地独享环境中的控制告警、静默心跳及诊断消息传输。未执行目标环境切流、真实通知送达或容量复测，部署开关保持关闭，容量维持 `Capacity-not-verified`。

本地工作区 HEAD 为 `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`。执行时在系统临时目录按轮次记录关联源码的绝对路径和 SHA256，增加心跳脚本后共 17 份。下面是最终一轮的主要命令，`$plugin` 取自插件构建的 `FULLNET_STREAM_FILTER` 输出。

```powershell
$r = Join-Path $env:TEMP 'fullnet-cdc-control-alerts-20261230-a1'
$build = Join-Path $r 'build'
pnpm test:task:start -- cdc-local-control-alerts-20261230
$env:DOCKER_CONTEXT = 'desktop-linux'
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
node scripts/testing/build-kafka-stream-filter.mjs
node --test tests/testing/messaging-control-matrix.test.mjs tests/testing/messaging-dual-worker-admission.test.mjs
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
$env:FULLNET_TESTCONTAINERS_REUSE = '0'
$env:FULLNET_API_SCHEMA_TEMPLATE = '0'
$env:FULLNET_KAFKA_STREAM_FILTER_JAR = $plugin.jar
$env:FULLNET_KAFKA_STREAM_FILTER_SHA256 = $plugin.sha256
$env:FULLNET_MESSAGING_SOURCE_MANIFEST = Join-Path $r 'controller-source-idle.json'
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 6 --isolated-output $build -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers '-m:2'
node scripts/testing/run-messaging-reliability.mjs --stage control-alerts --build-root $build --output $r
```

## 2026-12-30 部署 SQL 预检

在 `main` 工作区、HEAD `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0` 执行，任务快照 `cdc-local-deployment-sql-20261230`。本次直接运行部署脚本，弥补集成夹具自行启用正式 Outbox 捕获时未覆盖的路径。

首轮部署契约 21/22 通过，同名实例的源表校验缺失。首轮独享 SQL Server 入口使用容器内 `localhost` 就绪探测超时。对同一容器改用回环 IP 执行迁移 091、296、352 和原始 `enable-outbox-cdc.sql`，复现错误 207，`cdc.change_tables` 不存在 `source_schema` 和 `source_object`。修正后以 `source_object_id` 关联实际表和架构，正式与影子捕获均在启停前检查绑定。

最终部署契约测试 **22/22 通过，零跳过**。[双库脚本入口](../../scripts/testing/run-messaging-deployment-sql.mjs) 退出 0，各容器禁用外部网络，未映射宿主端口。

| 范围 | 实测结果 |
| --- | --- |
| SQL Server 2022 CU14 | 在新库执行上述三份迁移及数据库级 CDC 初始化。正式、影子、心跳连续两次启用，始终恰有三个捕获实例。重复停用正式和影子捕获后仅剩心跳。另用两个同名实例分别绑定其他源表，四次启停均返回 51001，原绑定未变。 |
| MySQL 8.0 | 全局 MINIMAL、会话 FULL 时仍判定行捕获受阻。12 小时保留低于门槛，0 要求人工复核，24 小时达到配置下限。GTID 关闭及事务历史关闭时对应状态为未知，满足配置后重复读取一致。关闭事务计时后该项为未知，恢复计时后重新识别。 |

主要命令如下。首轮 `sqlserver` 单项用于定位就绪探测问题，最终无参数调用实际执行两个提供程序。

```powershell
pnpm test:task:start -- cdc-local-deployment-sql-20261230
$env:DOCKER_CONTEXT = 'desktop-linux'
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
node scripts/testing/run-messaging-deployment-sql.mjs sqlserver
node --test tests/deployment/messaging-cdc-contract.test.mjs
node scripts/testing/run-messaging-deployment-sql.mjs
```

最终执行前后，入口、六份部署 SQL 和三份建表迁移共十份输入的 SHA256 均一致。摘要清单及原始日志位于系统临时目录 `fullnet-cdc-preflight-20261230-b1`，本次容器已清理。未执行目标环境权限核验、服务器 ID 跨实例比对、实际保留窗口核验或切流。配置预检不能证明实时源位点、通知或容量，保持 `Capacity-not-verified`。

## 2026-12-30 JIT 单实例切流窗口

官方 `process` 分片最终 **2/2 通过，零跳过，退出码 0**。TRX 起止时间相差 22 分 03.83 秒。两库都在证明签发后约 4.70 秒收到切流成功响应。该时长含本机启动和检查，不代表目标环境的发布时间。

| 数据库 | 用例时长 | 入口重新关闭后 | 故障恢复与回退后 |
| --- | --- | --- | --- |
| MySQL | 10 分 46.33 秒 | 两台 API 均报告 CdcKafka，业务写入投影成功 | LegacyPolling，旧 Connector 暂停，写入保护解除 |
| SQL Server | 11 分 17.16 秒 | 两台 API 均报告 CdcKafka，业务写入投影成功 | LegacyPolling，旧 Connector 暂停，写入保护解除 |

两库在回退响应丢失、旧恢复指令迟到后，均核对了回退终态和重复恢复行为。后续 Legacy 写入完成业务投影，正式 Topic 末端位点未再推进。运行前后程序集与依赖摘要一致，16 份输入复核未变。过滤器自测及 Node 聚焦回归 45/45 通过。未重跑 Native、四库单流或长稳，未执行 Kubernetes 发布或现场切流，保持 `Capacity-not-verified`。

原始报告、阶段日志及输入摘要位于系统临时目录 `fullnet-cdc-api-window-20261230-a1/process-SxYwGw`。`process.trx` SHA256 为 `0ac8dfb6e6a77150ab4eb8ae7c4f3ddc9d0a6e3c07767f0eef01128f2bd8c7f6`。

快照 `cdc-api-window-20261230`，HEAD `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`。本轮按[切流手册第 1 节](../runbooks/cdc-kafka-cutover-rollback.md#1-切流legacy--cdckafka)验证真实进程启动配置。常驻 API 与两个 Worker 均关闭切流入口。常驻 API 取得影子证明后，先验证有权限的切流请求仍返回 HTTP 422 和切流前置条件错误。随后仅向临时受理实例注入 `Messaging__DeliveryCutover__Enabled=true`，逐实例读取交付状态，在证明有效期内提交请求并校验切换边界事件。退出受理进程后用关闭配置重新启动，核对两个 API 的开关、阻断原因与持久所有者，继续真实业务写入、故障接管和受控回退。

首轮构建遇到同工作区积分模块方法尚未写入，出现 4 个编译错误。一次增量构建等待资源超时。后续构建成功后，集成项目文件在排队时增加项目引用，入口拒绝旧输入，`process-3NlUkR` 未执行测试。重新生成输入清单并构建成功，零警告、零错误。`process-nDqQrH` 在 MySQL 初始化阶段中断，没有 TRX。上述尝试均未计为通过。

以下为主要命令。构建前按上次 JIT 故障接管清单的 16 个文件路径重新读取 SHA256，保存为 `controller-source.json`。过滤器构建输出中的 `FULLNET_STREAM_FILTER` JSON 提供 `$plugin`。重试前核对测试程序集、过滤器和清单，保留独立的运行目录。

```powershell
pnpm test:task:start -- cdc-api-window-20261230
$r = Join-Path $env:TEMP 'fullnet-cdc-api-window-20261230-a1'
$build = Join-Path $r 'build'
$env:DOCKER_CONTEXT = 'desktop-linux'
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
node scripts/testing/build-kafka-stream-filter.mjs
node --test tests/deployment/messaging-cdc-contract.test.mjs tests/testing/messaging-control-matrix.test.mjs tests/testing/messaging-dual-worker-admission.test.mjs
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output $build -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers '-m:2'
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
$env:FULLNET_KAFKA_STREAM_FILTER_JAR = $plugin.jar
$env:FULLNET_KAFKA_STREAM_FILTER_SHA256 = $plugin.sha256
$env:FULLNET_MESSAGING_SOURCE_MANIFEST = Join-Path $r 'controller-source.json'
node scripts/testing/run-messaging-reliability.mjs --stage process --build-root $build --output $r
```

## 2026-12-30 Helm 单次切流 Pod

任务快照 `cdc-helm-window-20261230`，HEAD `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`。上节的 JIT 进程测试验证了单独开启一个 API 的行为。本轮补充[部署草案生成](../../deploy/messaging/README.md#单次切流-pod)，范围限于离线渲染和契约检查。

常驻 API、Worker、Migrator 的显式切流开关均为 false。仅独立生成的临时 Pod 为 true。生成器保留 API 的镜像摘要、配置引用、证书挂载和探针，检查 Service 与 Deployment 选择器，生成固定名称、禁止自动重启且活动期限为 300 秒的 Pod。模板位于应用 Chart 外。

| 检查 | 实际结果 |
| --- | --- |
| Helm v3.16.4、v4.0.0、v4.3.1 运行配置 | 各 34/34 通过，零跳过。首轮 v3.16.4 中两条断言因 YAML 注释误报，改为检查工作负载 env 段后复测。 |
| Helm v3.16.4 相关 Chart、镜像摘要及 CDC 契约 | 54/54 通过，零跳过。 |
| SQL Server、MySQL、PostgreSQL、Oracle | 三版 Helm 各渲染四份草案，12/12 通过 PowerShell `Test-Json` 对 [Kubernetes v1.34.0 核心 API 定义](https://raw.githubusercontent.com/kubernetes/kubernetes/v1.34.0/api/openapi-spec/v3/api__v1_openapi.json) 中 `io.k8s.api.core.v1.Pod` 的结构检查。把期限改成字符串时校验拒绝。 |
| 失败条件 | Worker 或 Migrator 角色、缺少固定镜像摘要、无外部配置、关闭网络策略、连接预算不足、固定副本超过原预算或超出入口速率预算均未生成 Pod。 |

主要命令如下。各版本通过进程变量 `FULLNET_HELM_BINARY` 指定。测试使用示例镜像摘要和虚构配置对象引用，连接预算为 620。按默认连接池和副本上限计，原预算 600 比增加一台临时 API 后的需求少 20。未调整默认值，现场额度未知。

```powershell
pnpm test:task:start -- cdc-helm-window-20261230
node --test tests/deployment/helm-runtime-config.test.mjs
node --test tests/deployment/helm-contract.test.mjs tests/deployment/helm-image-digests.test.mjs tests/deployment/messaging-cdc-contract.test.mjs
node eng/deploy/Render-FullNetCdcWindow.mjs fullnet-api test-cdc deploy/helm/fullnet/ci/values-role-api.yaml deploy/helm/fullnet/ci/values-provider-sqlserver.yaml "$r/overlay.json"
```

本节离线测试未访问集群、拉取业务镜像或创建 Pod。后续本地集群验证见下节。目标环境的准入、配置对象、网络隔离、调度时间、审批和切流仍未验证。

## 2026-12-30 kind 单实例切流入口

快照 `cdc-kind-window-20261230`，HEAD `c71ce23c0c35cc50557b4aa9f2107022a7fb2fe0`，工作区含未提交改动。最终批次 `fn-cdc-448a44c0a` 使用 kind v0.30.0、Kubernetes v1.34.0 单节点、Helm v3.16.4、.NET 11 Release JIT、SQL Server 2022 CU14 和 Redis 8.6。Chart、生成器及临时 Pod 模板共 48 份输入在测试前后摘要一致。

在独立 Docker 网络、kubeconfig 和 `window-test` 命名空间中，先给新空库做带校验和的备份、验证并恢复到另一库，核对两库无用户表、无活动应用工作负载，再给独立 Migrator Job 提供本轮空库维护配置。API 与 Migrator 的迁移清单逐项一致，实际登记 434 份，末项 `418_MallRedemptions.sql`。开发播种完成后移除维护 Secret。

常驻 API 使用 Development、两副本、关闭 HPA 和 Ingress。常驻发布和临时 Pod 共用同一份 values，API 最大副本预算预设为 11。按 `(11 + 1) × 40 + 8 × 10 + 20 = 580` 预留连接，未提高 600 的总预算或修改 Chart 默认值。仅本地测试故意在外部 ConfigMap 和 API Secret 设同名开关为 true，检验显式 env 的覆盖效果。现场不应在共享配置打开开关。

通过本机回环端口逐 Pod 登录并读取 `GET /api/v1/messaging/delivery-status`。对 `fullnet.organization.unit.changed` v1 同时核对开关、阻塞原因和发布权。

| 阶段 | 常驻 API | 临时 Pod | 业务 Service 就绪端点 |
| --- | --- | --- | --- |
| 创建前 | 2/2 关闭 | 不存在 | 两台常驻 API |
| 窗口内 | 2/2 关闭 | 1/1 开启，同名重复创建返回 AlreadyExists | 仍为原两个 UID |
| 主动删除后 | 2/2 关闭 | 已不存在 | 仍为原两个 UID |

七次读取的 API 镜像摘要一致，容器重启计数均为零。只有关闭入口的六次读取包含 `cutover_disabled`。从开始创建到临时 Pod 就绪用时 10.45 秒，到确认删除累计 12.96 秒。未等待 300 秒自动终止。七次发布权均为 `LegacyPolling`，控制适配器均未配置。本轮未连接 Kafka 或 Connect，也未提交切换请求。实际消息投递、切换与回退证据见[四库单流试点](#四库单流试点)。

### 失败和修正记录

- 首轮旧构建缺少初始维护条件，迁移停止。另两轮在备份前因 PowerShell 拆分资源列表参数而停止。改用独立 Release 输出，并将 `'deployments,jobs,pods'` 作为单个参数。
- 两轮在 DbUp 成功后播种失败。由 Docker IP 换成集群服务名并把连接超时从 10 秒改为 30 秒后，仍出现 `SqlException`。当时迁移连接已建立，新连接处于 SYN_SENT 且多次重传。kindnet 已对该 Pod 启用网络策略，Chart 默认出站范围排除私网。
- 保留相同的 API 和 Migrator 镜像、服务名、30 秒超时和 Chart 策略。仅对本轮私网目标补充按 Release 选择的出站策略，Migrator 和 API 可访问 SQL Server 的单个 /32 地址及 TCP 1433，API 另可访问 Redis 的单个 /32 地址及 TCP 6379。迁移和播种通过。未映射宿主数据库或 Redis 端口。
- 最终批次最初两个常驻 Pod 因测试 ConfigMap 指向不存在的 `/tmp/codegen` 而启动失败。移除该可选归档设置并删除两个失败 Pod，Deployment 补齐副本并就绪后才开始上表检查。未修改应用启动校验。

主要命令如下。临时驱动通过仓库测试资源锁运行，构建另由 `prepareIsolatedBuild` 指定独立输出。以下记录用于追溯此次执行，依赖本机临时文件。

```powershell
pnpm test:task:start -- cdc-kind-window-20261230
$r = Join-Path $env:TEMP 'fullnet-cdc-kind-20261230-a1'
$env:FULLNET_CDC_TMP = $r
node "$r/fresh.mjs"
node "$r/rerun.mjs"
# 驱动内部使用当前独立集群的 kubeconfig、命名空间和 Helm 二进制
node eng/deploy/Render-FullNetCdcWindow.mjs cdc-api window-test "$r/fn-cdc-448a44c0a-api-values.json"
```

两项 Release 构建各零警告、零错误。最终记录 `fn-cdc-448a44c0a.json` 的 SHA-256 为 `7A38EFBDFA0CDED18CA60487B30F9AD93671593E8C93449191EC2E43068C1779`。六轮均确认回收测试集群、独立 SQL Server 和 Redis 容器、网络及临时业务镜像。未向目标环境发布，未验证现场网络策略或控制适配器，容量保持 `Capacity-not-verified`。

## 2026-12-30 kind 实际切流与回退

快照 `cdc-kind-kafka-20261230`，HEAD `65e8b5b34201d64eab1ff6dafc2331eaa5828601`，含工作区未提交改动。本次用[独立测试入口](../../scripts/testing/run-messaging-kind.mjs)运行[单流用例](../../tests/Shared/Testing/MessagingKindCutover.cs)，TRX 结果 **1/1 通过，零跳过**，用例耗时 3 分 06.31 秒。仅显式设置 `FullNetMessagingKind=true` 时编译此用例。

本机 Windows、Docker Desktop Linux 引擎、kind v0.30.0、Kubernetes v1.34.0、Helm v3.16.4、.NET 11 Release JIT。[集群夹具](../../scripts/testing/messaging-kind-window.ps1)在一个节点上通过 Chart 安装两台 API 和两个 HybridKafka Worker，使用同一集群内服务地址访问独享的 SQL Server 2022 CU14、Redis 8.6、Kafka 4.1.2 和 Debezium Connect 3.4.3.Final。数据库由集成夹具迁移并播种，SQL Server Agent 开启。业务写入和控制请求均经回环端口逐 Pod 登录真实 API。仅测试环境使用 Development、明文 Kafka、本地证书和私网补充策略，连接预算沿用上节。

| 验证阶段 | 观测及断言 |
| --- | --- |
| 证明与拒绝 | 正式、影子 Connector 及任务均为 RUNNING。两个 Worker 成员稳定并分配正式和三个重试分区。Legacy 组织单元投影成功，在影子 Topic 读到事件 `01a2c699-fe2d-780d-8f2a-51bff3014fef`。常驻 API 签发证明后，授权切流请求仍返回 422，错误码为切流前置条件失败。 |
| 单次切换 | 临时 Pod `cdc-api-fullnet-cdc-cutover` 创建后 10.45 秒就绪，同名重复创建被拒绝。仅该 Pod 开启入口。切流返回 HTTP 200，持久截点等于影子样本 ID，证明签发至成功响应为 12.62 秒。创建到确认删除累计 13.64 秒。三次 EndpointSlice 核对均只有原来的两个常驻 UID。 |
| 删除后投递 | 两台常驻 API 均关闭入口且读到 CdcKafka。持久绑定的集群 ID、Connector 和正式 Topic 与独立观察端一致。新组织单元投影成功，事件 `01a2c69a-4e08-798b-a031-3a7818fc16b0` 在指定消费组的 Inbox 有且只有一条 processed 记录。正式分区末端 0 → 1，消费组提交位点 1。 |
| 受控回退 | 通过常驻 API 请求回退，HTTP 200，另一台 API 查询得到 Completed。回退边界为上述 CDC 事件。正式 Connector 和任务已暂停，两台 API 均读到 LegacyPolling。库中无未解除的回退保护，宿主管理员关联审计 3 条。 |
| 回退后写入 | 再次创建组织单元并验证投影，正式 Topic 末端仍为 1，正式 Connector 仍暂停。随后删除两个 Connector，回收本轮集群、临时镜像、网络及独立服务容器。 |

启动时抽查 Worker 日志，看到 `fullnet.workflow.collaboration` 的可恢复消费异常、DLQ 投影重试和 `ServiceCapacityExceededException`。本轮只预建组织试点所需的 Topic，未验证 Workflow、DLQ 或这些告警的根因及恢复情况。该用例只证明本地 SQL Server 单流闭环，不覆盖 MySQL 的 kind 部署、生产准入、现场网络、自动到期和容量。未发布到外部环境，保持 `Capacity-not-verified`。

### 本机复测

在仓库根目录执行。将校验过的 kind.exe、helm.exe 和 kubectl.exe 放入当前进程 PATH，Docker Desktop 使用 `desktop-linux`。本轮早期尝试通过外部 MSBuild 导入追加夹具，被隔离构建入口拒绝，已改用显式项目编译条件。首次排队 30 分钟超时，未执行测试。以下预算的 Release 构建零警告、零错误，过滤器自测通过。

```powershell
pnpm test:task:start -- cdc-kind-kafka-20261230
$r = Join-Path $env:TEMP 'fullnet-kind-live-1230-k1'
$env:DOCKER_CONTEXT = 'desktop-linux'
$plugin = (node scripts/testing/build-kafka-stream-filter.mjs |
    Where-Object { $_ -like 'FULLNET_STREAM_FILTER *' }) -replace '^FULLNET_STREAM_FILTER ', '' | ConvertFrom-Json
if ($LASTEXITCODE -or !$plugin.jar) { throw '过滤器构建失败' }
$env:FULLNET_KAFKA_STREAM_FILTER_JAR = $plugin.jar
$env:FULLNET_KAFKA_STREAM_FILTER_SHA256 = $plugin.sha256
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers '-m:2' '-p:FullNetMessagingKind=true'
if ($LASTEXITCODE) { throw '独立构建失败' }
$env:DOCKER_HOST = 'npipe://./pipe/dockerDesktopLinuxEngine'
node scripts/testing/run-messaging-kind.mjs "$r/build" $r
```

本轮证据目录为 `%TEMP%\fullnet-kind-live-1230-k1\kind-GtC3V2`。其中 `kind.trx` 的 SHA-256 为 `2E4528E4379FFBE79686C25AFAB5CA81B65A0AB69908A2071403C08B13E93A08`，另有 `process-phases.log`、`kind.log`、`fn-cdc-7e99a9aa0.json` 和输入摘要。收尾时复核测试、API、Worker 程序集和脚本清单，以及 48 份 Chart 和渲染输入，均未变化。

## 2026-12-30 MySQL 切流与 Worker 启动复测

快照 `cdc-kind-mysql-worker-20261230`，HEAD `65e8b5b34201d64eab1ff6dafc2331eaa5828601`，使用含未提交改动的工作区。[kind 入口](../../scripts/testing/run-messaging-kind.mjs)支持显式指定 `MySql` 或 `SqlServer`，省略时仅运行 SQL Server。沿用上节单节点、双 API、双 Worker 和独立 Kafka/Connect。MySQL 使用独享的 `mysql:8.0`、随机密码和 Binary16，启动后直接查询确认 Binlog 开启且为 ROW/FULL。只切换 `fullnet.organization.unit.changed` v1。

### 先验证 MySQL，再定位启动告警

- `kind-soundf` 的业务切流、投递和回退均收到预期结果。收尾时 Windows 默认代码页破坏中文日志的 JSON 引号，诊断采集失败，**TRX 为 Failed**。改为按 UTF-8 读取 kubectl 输出并保留解析错误。
- `kind-vxMv82` 复测 **1/1 通过**。常驻入口拒绝，临时入口切换成功，删除后完成消费并受控回退。两台 Worker 分别出现 16 次 Workflow 消费异常和 4 次死信投影重试。另有 5 条 SQL 准入拒绝记录，涉及工作流恢复扫描、文档预览、通知、Outbox 和 Jobs。
- 旧夹具只预建组织单元的 6 个 Topic。完整 Worker 还订阅 Workflow 的四个正式 Topic、十二个重试 Topic 和四个 DLQ。修正后的[测试用例](../../tests/Shared/Testing/MessagingKindCutover.cs)按协作流注册表和当前重试阶段补齐这 20 个 Topic。仅组织单元流创建正式及影子 Connector。未改生产订阅、告警级别、重试逻辑或 Workflow 发布权。
- [集群夹具](../../scripts/testing/messaging-kind-window.ps1)针对单节点并发启动将本地 Worker 数据库等待队列从 1 调为 8。并发许可仍为 7、连接池上限 10、等待超时 1000 ms，总连接预算仍为 600。Chart 默认值不变。该调整只验证本地短时启动，不提供生产容量结论。
- 以旧日志回放新检查，两台合计识别 32 次 Workflow 消费异常和 8 次 DLQ 重试。新增检查要求组织、Workflow 和死信投影三个消费组分别稳定分配 4、16、5 个分区，每组两个成员。任一 Worker 未就绪、重启、日志截断、消费或投影告警、数据库准入拒绝均会使验收失败。

### 双库复测结果

| 项目 | MySQL | SQL Server |
| --- | --- | --- |
| 批次与 TRX | `kind-6vsMsK`，1/1，2 分 48.09 秒 | `kind-a3jWhz`，1/1，2 分 52.22 秒 |
| 常驻拒绝 / 临时 Pod 切流 / 常驻回退 | 422 / 200 / 200 | 422 / 200 / 200 |
| 证明签发至切流响应 | 12.80 秒 | 12.94 秒 |
| 临时 Pod 就绪 / 创建至确认删除 | 10.47 / 13.20 秒 | 10.47 / 14.61 秒 |
| CDC 消费事件与回退边界 ID | `01a2c771-602a-722c-b90f-6e49ff41873d` | `01a2c775-1d1b-729f-b948-725551f0e0a5` |
| Workflow 消费异常 / DLQ 投影重试 / 数据库准入拒绝 | 0 / 0 / 0 | 0 / 0 / 0 |

两库均在 Worker 启动前创建 26 个 Topic，三组分区分配均满足要求，业务 Service 三次核对均只有原两个常驻 UID。临时 Pod 删除后两台常驻 API 仍报告 CdcKafka。组织单元写入完成投影，正式分区末端 0 → 1，消费组提交 1，Inbox 对该事件有且仅有一条 processed 记录。回退为 Completed，正式 Connector 暂停，写入保护解除。Legacy 再次写入并成功投影后正式分区末端仍为 1。每库 3 条关联宿主管理员的审计记录。

两库的四个 Worker 均就绪且重启次数为零，每个只保留一条 ASP.NET Core 的 URL 覆盖 HTTP_PORTS 提示。验证范围为启动至回退后的短窗口，没有发布 Workflow 业务事件或向 DLQ 注入故障消息。未验证生产部署、持续告警恢复或容量，保持 `Capacity-not-verified`。

### 构建和执行记录

本轮使用上节相同的工具和过滤器构建步骤，独立目录改为 `$r = Join-Path $env:TEMP 'fullnet-kind-mysql-1230-k2'`。首次完整编译集成测试项目成功，未运行全量测试。告警修正后，增量构建遇到 Growth 模块 `Promoters.cs` 的 CS0103，复用依赖时又遇到 Points 测试 CS0136 和 Growth 测试引用不匹配。保留这两次失败记录。只在本次测试项目重编时通过命令行排除上述两个无关目录，核对 MSBuild 编译清单保留全部 Messaging 相关输入。宿主与首次通过的 MySQL 批次摘要相同。该临时排除参数不属于常规构建要求。

```powershell
pnpm test:task:start -- cdc-kind-mysql-worker-20261230
# 首轮沿用上节 Release 构建及过滤器配置，以下为本轮聚焦重编和双库复测。
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers '-m:2' '-p:FullNetMessagingKind=true' --no-dependencies --no-restore '-p:DefaultItemExcludesInProjectFolder="Growth/**/*.cs;Points/**/*.cs"'
if ($LASTEXITCODE) { throw '聚焦重编失败' }
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql
node scripts/testing/run-messaging-kind.mjs "$r/build" $r
```

聚焦重编零警告、零错误。两次最终执行的 7 份程序集与脚本清单、48 份 Chart 与渲染输入复核一致。四轮均已回收独立集群和容器。各批次目录中保留 `kind.trx`、`kind.log`、`process-phases.log` 和集群检查记录，成功批次另有 `worker-diagnostics.json`。最终 MySQL 和 SQL Server 的 TRX SHA-256 分别为 `C43F8C1B98ECF1113AE1DC4A416A4BA2471382A951538B1366FB0B62C81AD675` 和 `2AA353CE02A1E5E590EC2172B7FCF2F588CAC61FC23FE3F949AF0B6EAE411698`。

## 2026-12-31 Workflow 跨租户协作、死信重放与半小时复测

本地 Windows，Intel Core i9-14900K，32 个逻辑处理器，约 64 GiB 内存。基线 `main` 的 `65e8b5b34201d64eab1ff6dafc2331eaa5828601` 加未提交工作区。每轮独享数据库、Kafka、Debezium Connect、Redis、kind 单节点和网络。集群运行两个 Release JIT API、两个 HybridKafka Worker，单独创建一次性切流 Pod。SQL Server 2022 CU14 启用 Agent 和 CDC，MySQL 8.0 核验 Binlog 为 `1/ROW/FULL`。两库串行执行。

只切换 `workflow.collaboration.requested.v1`。Created、Completed、Cancelled 保持 LegacyPolling。审批人用服务端签发的邀请令牌加入目标租户，使用真实 HTTP 发布表单、定义、跨租户协作授权并启动实例。逐笔检查调用、源和目标实例终态、唯一目标、审批输出及源私有字段，核对追加表、Inbox、Kafka 末位和消费组提交位点。两个常驻 API 均关闭切流开关，常驻写入口返回 422。验证影子证据后临时 Pod 执行切流并删除，正常业务在删除后进行。Worker 协作组两名成员共分配 16 个分区，死信投影组两名成员共分配 5 个分区。

独享库临时触发器阻止协作收件落库。两库各触发四次预期写入失败，三级重试（1、2、3 秒）和 DLQ 各一条且各提交至 1。解除故障前无成功 Inbox、收件和目标实例。删除触发器后用同一死信 ID 两次调用重放 API，依次得到 `processed` 和 `already_processed`，只产生一份收件和一个目标实例。随后完成审批、取消及长稳。回退均为 HTTP 200、Completed、LegacyPolling，栅栏已清、正式 Connector 已暂停。再次交付跨租户业务后正式位点未增长。

### 故障与修正

- 首轮 SQL Server 在接受未绑定的邮箱邀请时返回 422（`kind-3cfGwZ`）。改为按签发令牌接受，双库短测通过（`kind-1YBEx7`、`kind-WDO1XR`）。MySQL 短测出现两次 Redis 订阅重试及两次健康检查告警，最终两轮未再出现，未证明该瞬态问题已根治。
- SQL Server 对照 `kind-qRfLxe` 在 1,831.6 秒内完成 53 笔，旧 TRX 显示通过，但 Worker 出现 7 次错误 1205，本轮按死锁门禁判失败。两份系统死锁图显示，预读持有步骤键锁并等待实例，提交在持有实例锁时更新步骤。结果预读改为先筛选已收回执，再用短事务按实例、步骤顺序读取，提交复查沿用相同锁顺序。文件准备仍在事务外。新增隔离库死锁计数前后对比及 Worker 错误码检查。
- MySQL 初次读取死锁计数时没有取得记录（`kind-v06kYM`），在切流前失败。修正为查询启用的 `INNODB_METRICS.lock_deadlocks`，缺失仍失败。测试项目增量重编一度因另一项工作中的 `AdditionalDatabaseCommitReplyTests` 分部缺失报 CS0103，文件就绪后原命令通过，未排除测试目录。两次最终验收 48 项 Chart 与渲染输入一致，11 项清单中仅测试程序集与测试夹具不同，API、Worker 和两份 Workflow 程序集一致。

### 最终验收

每库先执行正常审批、故障恢复审批及取消，随后用单调时钟计量至少 1,800 秒。单链串行，完成一笔后间隔 30 秒再发起，交替审批与取消。分位数包含业务 HTTP、两端终态等待与位点对账，不含间隔时间、建库、切流、故障注入和回退。

| 库与证据目录 | 长稳秒数 | 审批 / 取消 | 业务链 P50 / P95 / P99（ms） | 正式末位与提交 | 数据库死锁 | TRX |
| --- | ---: | ---: | --- | ---: | --- | --- |
| SQL Server `kind-fdTcVu` | 1826.7 | 27 / 26 | 5123 / 5401 / 5609 | 56 | 0 → 0 | 1/1，33 分 49 秒 |
| MySQL `kind-9VVBnS` | 1830.2 | 30 / 30 | 1075 / 1341 / 1358 | 63 | 0 → 0 | 1/1，33 分 37 秒 |

最终两轮均无 Worker 重启、Workflow 消费或死信投影启动失败。除注入故障和预期转死信外，Worker 记录了 URLS 覆盖 HTTP_PORTS 提示。七轮 kind 记录均为 `clean=true`。验证仅覆盖本地单流集成与恢复。未进行四流同时切换、生产环境切流、Native AOT 或容量认证，保持 `Capacity-not-verified`。

### 执行与证据

沿用上节工具与过滤器环境配置，进程使用 `DOCKER_HOST=npipe://./pipe/dockerDesktopLinuxEngine`。按实际使用的入口列出命令，修正后复用相同命令复测。

```powershell
pnpm test:task:start -- workflow-kind-dlq-20261230
$r = Join-Path $env:TEMP 'fullnet-kind-wf-1230-k3'
node scripts/testing/build-kafka-stream-filter.mjs *> "$r/filter.log"
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers -m:2 -p:FullNetMessagingKind=true
# 仅调整夹具时在上述构建命令加入 --no-dependencies --no-restore
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql workflow
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-soak
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql workflow-soak
```

本机 `$r` 的批次目录保留 `inputs.json`、`kind.trx`、`kind.log`、`process-phases.log` 和集群清理记录，完成诊断的轮次另有 `worker-diagnostics.json`。SQL Server 和 MySQL 最终 TRX 的 SHA-256 分别为 `3E52DE51D9B88A6FB37E7D57D953450D520DC7DBAC748A8FE5393696494E8E29`、`4E55EBCC81E71F1F0FB9386F6D4B9D3AC74C88C70A393BDC342B6709438B41A6`。

## 2026-12-31 Workflow 四条协作流同开与回退

本地 Windows 和 Docker Desktop Linux。沿用上轮 i9-14900K、32 线程、约 64 GiB 主机。每轮在独享数据库、Kafka、Connect、Redis 和 kind 单节点内运行两个 Release JIT API、两个 HybridKafka Worker，以及四个依次创建和删除的临时切流 Pod。测试基线是启动时 `main` 的 `65e8b5b34201d64eab1ff6dafc2331eaa5828601` 加当时工作区。两库的测试、API、Worker 和两份 Workflow 程序集哈希一致。MySQL 最终轮仅改变本地 Kubernetes 夹具的连接准入队列设置。两库 48 份 Chart 与 Pod 渲染输入一致。测试期间工作区 HEAD 前进至 `f17342c77382547e9effe52740689b534c76f8bd`，证据对应各轮锁定的构建产物。

Requested、Created、Completed、Cancelled 分别注册正式和影子 Connector。每条流先由真实跨租户业务生成影子样本，再用临时 Pod 完成切流，常驻副本保持开关关闭。四条流同时交付时，审批经过 Requested、Created、Completed，取消经过 Requested、Created、Cancelled。每笔核对两边业务终态、唯一目标、审批输出、源私有字段和原消息 Inbox，对账 Outbox、正式 Topic 末位和消费组提交位点。

两库各做四次独享库故障注入。Requested 阻断收件插入，另外三条阻断各自的收件状态更新。每次三级重试与 DLQ 各一条且已提交。故障解除前原信封无成功 Inbox，Requested 没有生成目标，另外三条控制记录还停在 published。解除故障后同一死信 ID 首次重放为 `processed`，再次重放为 `already_processed`，随后完成对应审批或取消。长稳期间无额外死信。回退每条流后运行一笔审批、一笔取消，证明已回退流位点保持不动，其余流继续 Kafka 投递。最终四条流均为 `LegacyPolling`，对应正式 Connector 均暂停。

| 数据库 | 连续长稳秒数 | 审批 / 取消 | P50 / P95 / P99（ms） | 逐流回退位点（Requested、Created、Completed、Cancelled） | 数据库死锁 | TRX |
| --- | ---: | ---: | --- | --- | --- | --- |
| SQL Server | 1815.6 | 21 / 20 | 15055 / 15606 / 15868 | 48、49、26、24 | 0 → 0 | 1/1 |
| MySQL | 1807.2 | 29 / 29 | 1618 / 2113 / 2122 | 65、66、34、33 | 0 → 0 | 1/1 |

分位数含业务 HTTP、两端终态等待和 Broker 对账。单链串行运行，完成一笔间隔 30 秒发起下一笔。计时排除了准备、四次故障注入和回退。两库最终轮无 Worker 重启、Workflow 消费或死信投影失败、数据库准入拒绝。MySQL 最终轮启动时记录一次缓存背板探测延迟和两条健康检查告警，副本随后保持就绪。

- SQL Server `kind-RBIWXv` 在影子配置更新后把正在终止的旧 Pod 误计为常驻副本。夹具改为等待两个就绪副本与 EndpointSlice 一致。
- SQL Server `kind-D03w9K` 完成业务和回退，但新旧 Worker 重叠启动时出现数据库准入拒绝。新夹具按影子阶段先停旧 Worker，等 API 更新完成后再恢复双副本。
- MySQL `kind-2AKiNi` 完成 1,805.7 秒、58 笔及四次回退，AI 和文档后台轮询各有一次准入拒绝，TRX 失败。最终复测仅将本地四流 MySQL 的 Worker 等待名额从 8 调至 24，保留 10 个池连接、7 个普通许可、1 秒等待超时和静态预留。复测未再出现准入拒绝。

沿用上节 Helm、kind、流过滤器及 Docker 进程设置。实际执行入口如下。

```powershell
pnpm test:task:start -- workflow-kind-four-20261231
$r = Join-Path $env:TEMP 'fullnet-kind-wf-four-1231'
node scripts/testing/build-kafka-stream-filter.mjs *> "$r/filter.log"
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers -m:2 -p:FullNetMessagingKind=true
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-four
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-four-soak
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql workflow-four-soak
```

最终 SQL Server 证据目录为 `kind-VD44Jo`，TRX SHA-256 为 `A77678CABC110F66F15E2FA189C4BE0C45CD611A62D32B5517AA9C79C3B84252`。最终 MySQL 证据目录为 `kind-9cKLsd`，TRX SHA-256 为 `A43FE8357941CE2ED9AD6DC24B8CC8A3468F853B5C01417CEAD84A024AB2DDAA`。目录保留了逐流位点、回退边界、Worker 诊断、输入摘要和清理记录。五轮均已回收所创建的集群和独享基础设施。范围为本地双库四流业务和恢复验收，容量为 `Capacity-not-verified`。

## Workflow 四流 Native AOT Kubernetes 复测

在上一轮双库四流用例上增加 Linux x64 Native AOT 输入。用例从发布记录核对 API 和 Worker 的 ELF 与摘要，比较两个宿主的共有 Workflow 与投递源码输入。kind 使用固定的 runtime-deps 镜像直接执行 ELF，每轮核对常驻 API、每次更新前后的 Worker 和每个切流 Pod 内 PID 1 的文件路径与 SHA-256，落盘到 `native-pods.jsonl`。集成测试控制进程仍使用托管 Release 构建。

```powershell
$r = Join-Path $env:TEMP 'fullnet-kind-wf-aot-1231'
pnpm test:task:start -- workflow-kind-four-native-20261231
node scripts/testing/run-messaging-native-publish.mjs --output "$r/native" --host api
node scripts/testing/run-messaging-native-publish.mjs --output "$r/native" --host worker
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers -m:2 -p:FullNetMessagingKind=true
node scripts/testing/build-kafka-stream-filter.mjs
# 取得两份合格发布记录后沿用上一轮 kind、Helm、过滤器与 Docker 进程配置。
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-four-soak "$r/native"
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql workflow-four-soak "$r/native"
```

集成测试驱动 Release 编译零警告、零错误，过滤器自测通过。首次 Worker 发布生成了 ELF，但 `worker-GfR6Sz/attempt-vLdaKc/rejected-input.json` 记录冻结期间 HEAD 和 Worker 中间程序集发生变化，发布器拒绝登记该轮。API 曾在重型资源锁上排队 150 分钟后超时。随后 API 和 Worker 发布又因持锁进程退出而中断，遗留锁处理后重新排队。OracleServiceORCL 按用户选择继续运行，发布仍使用仓库的内存与构建资源准入。

截至 2027-01-01 00:00 本机时间，双库 Native AOT Kubernetes 运行未开始。上一轮双库 JIT 通过记录与此轮原生发布结果分别保留，容量为 `Capacity-not-verified`。

2027-01-01 02:31，Worker 在恢复 Docker Desktop 连接并获得资源后完成真实 Linux x64 Native AOT 发布。发布基线为 `8f8553eb01c31fd5c8818e0526ebdee1cedd9f7d`，ELF 121,988,328 字节，SHA-256 为 `958db828201a5053db0173664b26f7186de887c5d3ea062c2a1583ec7b9d66fa`。正式记录保留于任务临时目录的 `native/latest-worker.json`。

截至 2027-01-01 05:02，API 的后续两次 150 分钟排队均超时，仍无合格 API 产物。主机可用物理内存 17.17 GiB、可用提交内存 15.27 GiB，低于 API 的 20 GiB 准入线，当时另有任务持有重型锁。两库的 Native AOT 投递、死信、重放、回退和长稳仍未执行。原始发布和排队日志保留于任务临时目录。

任务临时目录内的 `resume-native-kind.ps1` 正在等资源，进度留在 `resume-state.log`。资源获准后由官方入口重新发布 API，校验合格后依次执行 SQL Server 和 MySQL 的 `workflow-four-soak`。发布或测试出现业务错误时停止并保留具体日志。05:22 检查时进程仍在运行，可用提交内存 10.43 GiB，仍未启动 API 发布。

### 2027-01-01 双库 Native AOT 复测通过

复用同一工作区有发布日志、前后输入摘要和 Git 快照的本地 API ELF，配对新发布且校验通过的 Worker ELF。API 快照基线 `b60663ccc9866d8cb0d50afe556ad960789624ea`，Worker 发布基线 `4c68179b6f07109ba17e325b3875a2be9d1543d5`。逐文件校验两者共有的 Workflow 和投递源码。旧 Worker 的两份 Dapper 源码与 API 快照不同，因此本轮使用新 Worker。API SHA-256 为 `b75a549436d0be81f0bdc52e096d1d897674973e81459307a2c41f8a86f49a37`，Worker 为 `6e25238b6f7cdcd2c8080f21310415c29afebabcdc20e9d9e5160d585f53bb10`。

SQL Server 前三轮分别在数据库 Schema Contract、Pod 进程取证和 Worker 准入检查处失败。首次使用的托管驱动没有带 436～438 迁移，刷新 Release 集成测试驱动后保留原就绪门禁通过。随后修正 PowerShell 向 `kubectl exec` 传递 `--` 的方式。第三轮原生 Pod 就绪且 Requested 切换已完成，但 Worker 启动阶段记录到准入拒绝，整轮失败并清理。在本地 Native AOT 夹具将 Worker 有界等待队列调至 48，保持连接池、许可和获取超时。最终双库启动及长稳均未再出现准入拒绝。曾排队试用单线程发布配置，实际验收采用已有证据的 ELF，发布器试验参数未保留。

最终两库均在 kind 用 runtime-deps 镜像直接运行两个原生 API、两个原生 Worker。每库依次起四个临时切流 Pod 并删除，`native-pods.jsonl` 核验 12 个 API Pod 和 8 个 Worker Pod 的 PID 1 路径和 ELF 摘要。每库四条流都经过真实业务、三级重试和独立 DLQ，四次首次重放为 `processed`，四次重复重放为 `already_processed`。未产生额外死信。逐流回退后仍完成审批和取消，已回退流的 Kafka 位点停止增长，其余活动流继续消费。最后四条均为 `LegacyPolling`，正式 Connector 已暂停。

| 数据库 | 长稳秒数 | 审批 / 取消 | P50 / P95 / P99（ms） | 四流回退位点 | 数据库死锁 | TRX |
| --- | ---: | ---: | --- | --- | --- | --- |
| SQL Server | 1815.2 | 21 / 20 | 15024 / 15448 / 15518 | 48、49、26、24 | 0 → 0 | 1/1 |
| MySQL | 1814.7 | 30 / 29 | 1335 / 1715 / 1888 | 66、67、35、33 | 0 → 0 | 1/1 |

位点顺序为 Requested、Created、Completed、Cancelled。单链串行，完成一笔间隔 30 秒，半小时计时不含注入或回退。最终两次均无 Worker 重启或消费及投影启动失败。末段日志只有预期的 16 次注入写入失败、4 次转死信及两条宿主端口提示。52 份验收输入和 48 份 Chart/渲染输入在两库间一致。5 轮临时集群均清除，恰有 2 轮通过。

```powershell
$r = Join-Path $env:TEMP 'fullnet-kind-wf-aot-1231'
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers -m:2 -p:FullNetMessagingKind=true
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-four-soak "$r/native"
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql workflow-four-soak "$r/native"
```

刷新构建零警告、零错误。实际入口在任务进程中带上了此前核验的 kind、Helm、Connect 过滤器和 Docker Desktop 配置。SQL Server 成功批次 `kind-cDbz54`，TRX SHA-256 为 `094576E27DC79599BC055AEEB5B9B2A680EC4967D55BD8849F973475F300C4DC`。MySQL 成功批次 `kind-JpH26r`，TRX SHA-256 为 `04AC26CA8AEAF39A8817FB230DC5B45B33A3A895FB81EEECE26D93038468107A`。失败批次 `kind-BIRNf4`、`kind-Fj8Crd`、`kind-Mcn8ae` 的原始记录保留。验收范围为本地双库的 Workflow 四流运行及回退，容量为 `Capacity-not-verified`。

复测结束后已清理本轮隔离构建和旧 Worker 编译中间产物。保留最终成对的已校验原生发布包、发布记录及五轮运行证据，供后续本地复测直接复用。未创建分支或提交。

### 2027-01-01 Native AOT 四流 Worker 接管与恢复

本轮补验独享 Kubernetes Deployment 由两个 Worker 缩至一个、再恢复两个的场景。沿用前一节同库通过的原生 API 和 Worker，逐项对照前次 TRX、Pod 内进程哈希、发布记录和 Native AOT 文件摘要。工作区 `DbConnectionFactory.cs` 在产物发布后已变化，当前源码检查如实拒绝复用，本轮最终入口以已验收的原生文件清单固定二进制范围。刷新托管 Release 驱动和迁移夹具，构建零警告、零错误。

四条协作流同时由 CDC 发布。先在双副本时完成审批和取消。将本轮 Worker Deployment 缩容到一台，等待旧 Pod 退出。Kafka 的协作组、组织投影组和死信投影组均须稳定为单成员并覆盖各自全部分区。单副本期间完成一笔真实审批及一笔真实取消，核对两端实例终态、唯一目标、Outbox、Inbox 和 Kafka 位点。扩回两台后核对原副本 UID 和新副本 UID，再交付一笔审批和一笔取消。两个常驻 API 的端点身份持续一致。最后逐流回退并核对回退后业务，四条流均为 LegacyPolling。

| 提供程序 | 从缩容指令起到单 Worker 接管分区 | 单副本业务 | 恢复双副本 | 死锁 | TRX |
| --- | ---: | --- | --- | --- | --- |
| SQL Server | 47.73 秒 | 1 笔审批、1 笔取消 | 原副本保留，新副本接入 | 0 → 0 | 1/1 |
| MySQL | 47.62 秒 | 1 笔审批、1 笔取消 | 原副本保留，新副本接入 | 0 → 0 | 1/1 |

两库无新增死信和非预期 Worker 重启，四流最终正式位点依次为 9、10、5、6。档案 `native-pods.jsonl` 留存原生 PID 1 哈希及替换证据。场景采用受控缩容与恢复，使用上一节双库半小时长稳作为基线。

SQL Server 首轮 `kind-EyJ7HS` 虽已完成接管和回退，共享工作区的四个 Chart 文件在运行中变化，整轮按输入漂移失败。复测将 48 份 Chart 和渲染输入采集到任务目录，逐项核对采集前后及运行前后 SHA-256，两个成功轮次复用同一份部署快照。快照采集时 HEAD 为 `2c2bfbb9cc05f892d7b2d285453717095ca47b6a`。三个临时集群及其专属容器、网络和镜像均已清理。

```powershell
$r = Join-Path $env:TEMP 'fullnet-kind-wf-worker-failover-0101'
$prior = Join-Path $env:TEMP 'fullnet-kind-wf-aot-1231'
pnpm test:task:start -- workflow-kind-worker-failover-20270101
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers -m:2 -p:FullNetMessagingKind=true
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-four-worker-replacement "$prior/native" "$prior/kind-cDbz54"
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql workflow-four-worker-replacement "$prior/native" "$prior/kind-JpH26r"
```

实际进程沿用此前核验的 kind、Helm、流过滤器和 Docker Desktop 接线。SQL Server `kind-oFtjVu` 的 TRX SHA-256 为 `F5BFC4E0B20763E45EF88ECDD193F481C4E34EA783A7B0DC5DFD7F3578663B97`。MySQL `kind-0DgW3M` 的 TRX SHA-256 为 `1918F16065CB2D3E90C6B5ACAE5D47EC6EC8EF7F57118A5BF504C229D1DD42E2`。本次结果覆盖本地原生 Worker 接管和逐流回退，容量为 `Capacity-not-verified`。

### 2027-01-01 Native AOT 三 Broker 选主与四流回退

沿用已通过双库半小时验证的原生 API 和 Worker，保留各自此前的同库 TRX 作为二进制来源证据。两个成功批次各核验 12 个 API 和 8 个 Worker Pod 的 PID 1 与 ELF 摘要。48 份部署输入使用同一份快照，采集基线为 `30309c344cc63b8e61a12feeb942023f2271af29`。两库各校验 103 份验收输入，其中 99 份共用，另外 4 份分别指向对应提供程序此前的验收记录。

在本地三个 Kafka 4.1.2 Broker 上建立 29 个正式、影子、重试及死信 Topic，副本因子为 3，最少同步副本为 2，关闭非同步副本选主，Debezium 正式和影子连接器生产确认设为 `acks=all`。四条 Workflow 协作流切换到 CDC 后，暂停 Requested 正式分区的实际领导者。核验其余两个 Broker 的完整同步副本集合、三个消费组的 Worker 分配，以及故障前、故障中、恢复后各一笔审批和取消。通过 Kafka 位点和数据库记录核对唯一投递，回退每条流后继续执行两种业务，核对其他活动流仍可交付。两库最终四流均为 `LegacyPolling`，正式连接器均暂停，隔离集群及连接器已清理。

| 数据库 | Requested 选主至 ISR 2 | 恢复后至 ISR 3 及分组核验 | 暂停期间 Requested 位点 | 四流最终位点 | TRX |
| --- | --- | --- | --- | --- | --- |
| SQL Server | Broker 3 → 1，7.90 秒 | 1.31 秒 | 5 → 7 | 9、10、5、6 | 1/1，9 分 20.95 秒 |
| MySQL | Broker 1 → 2，11.87 秒 | 1.62 秒 | 5 → 7 | 9、10、5、6 | 1/1，7 分 38.46 秒 |

两次成功轮次均无新增死信、数据库死锁或 Worker 重启，Worker 日志仅有宿主端口提示。SQL Server 前四次在观察端的消费组查询、收敛检查、恢复位点或回退位点查询处失败。测试在故障和恢复阶段使用新的观察连接，并在回退阶段保留经过核验的恢复连接。有限重试只覆盖明确的 Kafka 临时错误，仍要求完整分配、位点与数据库记录全部匹配。第五次完成投递和四流回退，但因一台 Worker 重启判失败，批次 `kind-n73V7n` 保留。补充了退出状态、事件和上一次进程诊断采集，随后 SQL Server 和 MySQL 均未复现重启，根因未确认。

```powershell
$r = Join-Path $env:TEMP 'fullnet-kind-wf-broker-failover-0101'
$prior = Join-Path $env:TEMP 'fullnet-kind-wf-aot-1231'
pnpm test:task:start -- workflow-kind-broker-failover-20270101
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers -m:2 -p:FullNetMessagingKind=true
node scripts/testing/run-build-with-resources.mjs --cpu 2 --memory-gib 4 --isolated-output "$r/build" -- dotnet build tests/Full.NET.IntegrationTests/Full.NET.IntegrationTests.csproj --configuration Release --nologo --disable-build-servers --no-dependencies --no-restore -m:2 -p:FullNetMessagingKind=true
node scripts/testing/run-messaging-kind.mjs "$r/build" $r MySql workflow-four-broker-failover "$prior/native" "$prior/kind-JpH26r"
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-four-broker-failover "$prior/native" "$prior/kind-cDbz54"
```

首次构建与后续增量构建均为零警告、零错误。实际进程沿用已核验的 kind、Helm、流过滤器和 Docker Desktop 配置。SQL Server 成功批次 `kind-HlWPFK` 的 TRX SHA-256 为 `B106AE767E03CA06763261860F56DF309695B8254E2C29A7E7AE168282056A40`。MySQL 成功批次 `kind-VN90qy` 为 `B34EFC4247ED6DBC14E840662D854E2AA8B0898922EC8273ABA2EB3F141950D5`。验收覆盖同一 Docker 宿主内的单 Broker 暂停和恢复，半小时长稳及四流死信重放沿用此前双库验收。生产切流维持关闭，容量维持 `Capacity-not-verified`。

### 2027-01-01 SQL Server Worker 重启排查

先提交前一轮本地验收代码和证据，提交为 `021c4eb49`。原失败批次 `kind-n73V7n` 的日志显示，一台 Worker 在 Broker 2 暂停期间完成审批和取消后、ISR 恢复确认前，启动了新进程。该批次只有重启后的日志和最终重启计数，未保留 Kubernetes 上一次退出状态或原容器日志。搜索留存的 Docker Desktop 和 Windows 记录未找到对应退出原因。

沿用相同的原生 API、Worker、SQL Server、Kafka、Connect 和 48 份部署快照。首轮重新走过 Broker 2 暂停、Broker 3 接任，选主 8.48 秒，恢复三个同步副本及分区分配 2.56 秒。故障期间一笔审批、一笔取消均已送达，Requested 位点 5 → 7。四流回退至 `LegacyPolling`，回退位点仍为 9、10、5、6，死锁计数 0 → 0，未新增死信。持续记录的 Worker 状态未见重启，最终 TRX `1/1`。批次为 `kind-KjYCXb`，TRX SHA-256 为 `446DF93906021D915333A3772680A8708F20EF4B893BEA648508EEB29AE78727`，临时集群及八个连接器已清理。

第二轮仍由 Broker 2 暂停、Broker 3 接任，选主 9.75 秒，恢复三个同步副本及分区分配 3.82 秒。停运期间审批和取消仍均送达，Requested 位点 5 → 7。四流回退、最终位点、死锁、死信和 Worker 重启结果与首轮一致。批次 `kind-PCb21I` 最终 TRX `1/1`，SHA-256 为 `B23535ED9CC30D2CEE6A89F389222DA16370265F9807013DD4F0A8A5E30159FD`。两个通过批次的 `worker-restart-observer-complete.jsonl` 持续记录了 Pod UID、就绪状态和重启计数。未复现原重启，根因仍未确认，运行时代码未修改。

追加的三轮连续停运试验首次构建在重型资源锁上超时。重试获准构建，因并行工作区的支付、成长、数据准入、区域及报表测试编译失败而中止。该试验未运行，临时夹具改动已撤销。第二轮独立复测沿用经哈希核对的现有测试程序集。两次成功批次实际使用同一条入口，并沿用核验过的 kind、Helm、流过滤器和 Docker Desktop 接线。

```powershell
$r = Join-Path $env:TEMP 'fullnet-kind-wf-broker-failover-0101'
$prior = Join-Path $env:TEMP 'fullnet-kind-wf-aot-1231'
pnpm test:task:start -- workflow-kind-worker-restart-20270101
node scripts/testing/run-messaging-kind.mjs "$r/build" $r SqlServer workflow-four-broker-failover "$prior/native" "$prior/kind-cDbz54"
```

两个临时 kind 集群及每轮八个连接器均已清理。生产 CDC 切流保持关闭，容量维持 `Capacity-not-verified`。
