# Oracle Free 独立虚拟机验收

工作区为 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`，任务快照为 `oracle-hyperv-focused-20261227`。验收范围为 `oracle-focused` 的 7 个 Oracle 用例。Windows 上的 .NET SDK 为 11.0.100，Release 集成程序集构建结果为零警告、零错误。

## 环境

Docker Desktop 报告 `DockerDesktop/Wsl/CommandTimedOut`，失败点为 `wsl.exe -l -v --all`。本轮使用接入 Hyper-V 内部交换机的独立 Ubuntu 24.04 虚拟机。来宾为 Linux amd64，Docker Engine 为 29.1.3，Windows 测试进程经固定主机密钥的 SSH 隧道连接来宾引擎。[Ubuntu 云镜像](https://cloud-images.ubuntu.com/releases/noble/release/)

Redis 8.6 和 Testcontainers Ryuk 0.14.0 按既有夹具运行。Docker Hub 直连超时，配置的镜像站对 Oracle 镜像返回 403，发布方在 GitHub Container Registry 的同摘要镜像下载也发生超时。测试镜像使用 Oracle 官方 `23.26.3` 的 EL8 RPM 与发布者构建源码 `49fbe3ebbf1c2a11c5a7e1f6c32e92569dd84283` 在隔离来宾内构建。RPM SHA-256 为 `879eb7ffc9c8c797dafc42974afaff7714c4069b27cc4adc0827291244f05d97`。Oracle Linux 8 Slim 基础镜像的 OCI 配置与层按 `sha256:f1c4f9c736a9b27c83f2b2e3a9d4770cd8174dc3efe237c6f754c165bba7c213` 中的摘要校验后导入。Oracle Yum 元数据按官方索引校验并通过来宾环回缓存提供，RPM 签名检查启用。[Oracle Free 下载](https://www.oracle.com/uk/database/free/get-started/) · [Oracle Free 镜像构建方案](https://github.com/gvenzl/oci-oracle-free/tree/49fbe3ebbf1c2a11c5a7e1f6c32e92569dd84283)

## 验收入口

`.NET` 测试进程使用临时 Docker 地址和来宾的内部地址。`FULLNET_TEST_ORACLE_FREE_IMAGE` 指向隔离引擎中的 `fullnet-oracle-local:23.26.3-slim`，镜像 ID 前缀为 `a4b48ce7c112`。测试容器达到健康状态后，通过 `V$VERSION` 确认 Oracle AI Database Free 版本为 `23.26.3.0.0`。验收使用原有 Testcontainers 夹具的独立 Schema 初始化和清理。

```powershell
$matrix = Get-Content eng/testing/test-matrix.json -Raw | ConvertFrom-Json -AsHashtable
$shard = $matrix.integration.shards['oracle-focused']
dotnet $integrationAssembly --filter $shard.filter --minimum-expected-tests $shard.minimum --timeout $shard.timeout --report-trx
```

## 首轮业务结果

Oracle 真库实际执行 7 项，5 项通过、2 项失败、零跳过。通过项为工作流业务命令、386 权限迁移、知识文件版本与来源权限、认证事件查询与导出审计、引导登录与应用命令。FAQ 生命周期和人工发布历史均在读取候选代次时返回 500。FAQ 诊断定位到 `ORA-00932`。空发布 ID 按字符类型绑定，`COALESCE` 的另一侧是 `RAW(16)` 主键。

修复为 Oracle 的普通代次和 FAQ 代次分别登记宿主、租户语句，将发布 ID 的投影和发布匹配参数显式转换为 `RAW(16)`。发布头、代次、版本、模型和租户谓词继续使用原有证明链。

修复后，复验继续定位到 Oracle 的空正文约定和锁观测夹具。Oracle 将空字符串字面量视为 `NULL`，知识回答的流式占位和失败清理改用 `EMPTY_CLOB()` 写入非空正文列。FAQ 夹具经原生 Oracle 连接读取直接授权的 `SYS.V_$SESSION`，避免框架方言转换拆分视图名。实际申请根锁、任务锁和取消事务的命令仍通过正式执行器。

FAQ 单独复跑观测到了根行锁等待，且竞争事务可以取得任务行锁。调用取消后，原有三秒排空断言超时。独立持锁实验中，默认模式和临时启用 `DisableOOB` 的带内模式分别在 10,007 和 10,008 毫秒后仍等待。数据库端 `FOR UPDATE WAIT 1` 在持锁方未释放时于 966 毫秒返回 `ORA-00054`。[Oracle Net 取消信号说明](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/featOraCommand.html)

Oracle 的 FAQ 预读在宿主与租户语句上使用 `FOR UPDATE WAIT 1`。发生明确的锁等待超时时，执行器归类该错误，预读事务回滚后在调用取消预算内重新从根行读取。事务内先锁根行再读载荷，三秒排空断言覆盖实际争用。

## 修复后复验

- `oracle-bounded-lock.trx` 中，人工发布与 v4 回答历史通过。FAQ 宿主和租户均观测到真实根锁等待，竞争方仍可取得任务行锁，被取消的预读在三秒内排空。租户索引 Worker 此轮用尽派发预算，FAQ 用例失败。
- 同一 Release 程序集单独复跑 FAQ 全链路，1 项通过、零失败、零跳过，耗时 3 分 59 秒。宿主和租户均覆盖索引、审核、发布、撤销和真实根锁取消。此轮使用原有 Worker 和 API 时限，原始结果为 `oracle-faq-tenant-planning.trx`。
- Oracle `EXPLAIN PLAN` 的小样本对照中，`NO_QUERY_TRANSFORMATION` 与基线耗时重叠，按主键加 `LATERAL` 的对照也未改善规划时间。单独复跑使用了 Oracle 动态视图采样，耗时仅供定位。
- 知识问答执行与生命周期定向单元测试共 18 项通过。构建通过命令行参数将既有 Identity 测试文件的 `CS8602` 作为告警处理，原始结果为 `oracle-ask-unit.trx`。

关闭诊断跟踪后，在同一 Oracle 实例的独立 Schema 中合跑 7 项，5 项通过、2 项失败、零跳过。FAQ 和人工发布均触发业务调用取消，FAQ Worker 日志还记录到 Oracle 递归 SQL 返回 `ORA-00604` 和 `ORA-01013`。两个 AI 场景随后改用各自的现有独立容器夹具，每例内执行真实的宿主和租户路径。分片按清单的十分钟时限执行，业务调用使用正式配置。共享实例的记录为 `oracle-focused-final.trx`。

独立夹具试验的 Release 构建零警告、零错误。再次合跑时，386 迁移在 `Docker.DotNet.MultiplexedStream.CopyOutputToAsync` 等候创建隔离 Schema 的命令输出，耗尽夹具的 8 分钟时限。会话总时限到达后测试进程仍在等待 Docker 输出，本轮结束了该进程。随后重启任务专用来宾，重新校验引擎和镜像 ID，再单独运行两个 AI 场景。

独立容器复跑用时 6 分 33 秒。人工发布与 v4 历史通过，FAQ 宿主和租户的真实根锁取消均通过，随后租户索引 Worker 再次触发业务取消。结果为 1 项通过、1 项失败、零跳过，记录在 `oracle-ai-dedicated.trx`。已撤回独立容器试验。FAQ 有一次全链路通过记录，重复执行的稳定性及 7 项分片验收仍待关闭。

验收使用 .NET JIT 宿主。生产容量维持 `Capacity-not-verified`。任务专用虚拟机已关闭和注销，测试虚拟磁盘已删除，隔离构建通过 `dotnet clean` 清理。系统临时目录 `fullnet-oracle-hyperv-20261227` 保存定向测试的 TRX 与诊断记录。执行策略拦截了剩余镜像源码和临时虚拟机配置目录的递归清理。

后续在 Docker Desktop 的 Oracle Free 23.26.4 完成了本地定向分片 7 项验收，见 [Oracle FAQ 索引查询复验](2026-12-27-oracle-faq-worker.md)。
