# Jobs 多 Worker 原子领取验证（2026-07-27）

## 目标

为既有 Host Jobs Worker 增加可重复的双数据库并发门禁，验证多个 Worker
同时轮询一批待执行任务时，不会重复领取、遗漏任务或遗留运行中租约。

本任务只强化已有租约实现的验证，不修改生产运行时、数据库对象或公共 API。

## 并发场景

SQL Server 与 MySQL 各自在既有
`Host_job_definition_and_trigger_follow_contract` 用例内执行同一场景：

1. 复用通过 API 创建且仍处于启用状态的 `jobs.ping` 定义；
2. 写入 32 条 `pending` 执行记录；
3. 创建 4 个独立依赖注入作用域，每个作用域解析自己的
   `JobExecutionRunner`；
4. 通过同一个异步起跑信号同时释放 4 个 Worker，每个 Worker 以批大小 8
   有界重复轮询，直到一次领取不足一批；这与生产 Worker 在 `READPAST` 暂时跳过
   其他 Worker 锁定行后继续下一轮的语义一致；
5. 断言 4 个 Worker 的处理总数恰好为 32；
6. 回查全部执行记录，断言状态均为 `succeeded`、`AttemptCount = 1`、
   `LeaseId`/`LeaseExpiresAtUtc` 已清空且 `FinishedAtUtc` 已写入。

并发门禁继续复用既有 SQL Server/MySQL 两项 Jobs Integration，用例总数与
canonical 门槛不变，避免为了同一数据库生命周期重复执行完整迁移。

## 自动化证据

| 门禁 | 结果 |
| --- | --- |
| Integration Release 构建 | 0 warning / 0 error |
| Jobs SQL Server/MySQL 聚焦 | **2/2**，失败 0、跳过 0，**45.880s** |
| Architecture | **49/49**，失败 0、跳过 0 |
| Integration 分片发现 | API SQL Server **35** + API MySQL **35** + Migrations **62** + Infrastructure **57** = **189**，无遗漏或重复 |
| Governance | **11/11** |
| Project Skill 契约 | **52** 项 |
| Workspace | 通过 |

首轮聚焦运行在最终状态回查处发现 33 条记录，而并发场景只种入 32 条。根因是
前置 API 流程已在同一任务定义下创建 1 条手动执行记录；4 个 Worker 的处理总数
仍恰好为 32，并非重复领取。测试夹具随后改为保留本场景写入的 32 个执行 ID，
最终状态只对这组 ID 断言；生产代码与领取 SQL 未变。

后续完整 Integration 在高并发调度下出现一次 SQL Server 单轮处理总数
**24/32**：`READPAST` 允许某个 Worker 在其他查询持锁时暂时看不到候选行，而旧夹具
只轮询一次并错误要求每个 Worker 恰好领取 8 条。失败用例在相同代码下聚焦复跑
**1/1** 通过，确认这是调度相关的夹具假设。夹具现改为每个 Worker 按批大小 8
有界重复轮询；总数 32、`AttemptCount = 1` 与最终租约清理断言保持不变，生产代码与
领取 SQL 仍未修改。

## 能力边界

该门禁证明当前双库领取 SQL 在确定性并发竞争下保持单次领取语义，不等同于
生产容量或性能基准。大规模多 Worker 压力、长耗时处理器的租约续期策略、
Cron/延迟调度、失败分类与运维重放仍是后续能力。

## 2026-12-30 独立 Worker 进程恢复

`JobsWorkerProcessLeaseRecoveryTests` 在 SQL Server 和 MySQL 上分别启动两个
独立 Worker 进程。两个进程沿正式 Worker 管线轮询、领取和续租。测试处理器通过
文件闸门挂起，Worker 的 SQL 计数器用于确认第二个进程已完成领取查询。每个进程
单批最多领取一条执行，租约为 30 秒，续租间隔为 5 秒。

第一个进程领取并续租后，测试终止该进程。第二个进程在租约到期前保持竞争，
到期后以新租约接手原执行记录。用例确认尝试次数从 1 增至 2、首次开始时间
保持原值、持旧租约的终态更新影响 0 行，以及持新租约的进程成功写入终态并清空租约。

Integration Release 构建通过，警告 0、错误 0。SQL Server 和 MySQL 定向用例共
**2/2 通过**，失败 0、跳过 0，耗时 **2 分 18.487 秒**。场景范围为同机独立进程。

## 2026-12-30 Kind 节点故障恢复

使用 Kind v0.30.0、Kubernetes v1.34.0 和 MySQL 8.0，在同一台机器上启动隔离集群。
MySQL、Redis 和 Migrator 位于控制面，两个 Worker 固定在不同工作节点。脚本确认第二个
Worker 已完成领取查询后，使用 `SIGKILL` 停止第一台工作节点的容器。

节点停止时旧租约还剩 **25.805 秒**。第二个 Worker 在租约到期后以新租约接手原执行记录，
尝试次数从 1 增至 2，执行成功并清空租约。定向场景退出码为 0，独立 Worker 与 Migrator
的 Release 构建均为 0 警告、0 错误。验收结束后确认本轮节点容器与自有测试镜像均已回收。

### SQL Server 跨节点恢复

同一套 Kind 场景使用 SQL Server 2022 CU14 验收，迁移、种子写入与执行状态均使用真实数据库。
领取节点停止时旧租约还剩 **26.867 秒**。第二个工作节点等租约到期后以新租约接手相同执行
记录，尝试次数从 1 增至 2，成功落账并清空租约。场景退出码为 0，Worker 与 Migrator 的
隔离 Release 构建均为 0 警告、0 错误。

同一版本的脚本随后通过 MySQL 回归。领取节点停止时旧租约还剩 **26.932 秒**，接手后的
执行成功、尝试次数为 2，租约已清空。双库验收结束后确认节点容器与自有镜像均已回收。

复跑入口为 [`jobs_worker_kind_recovery_test.py`](../../tests/deployment/jobs_worker_kind_recovery_test.py)。
使用 `--provider SqlServer` 或 `--provider MySql` 选择数据库，使用 `--kind`、
`--worker-output` 和 `--migrator-output` 指向 Kind 与本轮构建产物。
跨物理主机故障与生产容量仍待验证。

## 2026-12-30 Worker 数据库链路失去响应

`JobsWorkerDatabaseLinkRecoveryTests` 在 SQL Server 和 MySQL 上分别启动两个独立 Worker。
先观察到原 Worker 成功续租，再用环回 TCP 代理暂停转发该进程的数据库请求，同时保留已建立的
连接。原 Worker 的数据库命令超时设为 90 秒，租约为 30 秒，续租间隔为 5 秒。

两库均观察到原处理器在数据库记录的租约到期前收到取消信号。第二个 Worker 到期后以新租约
接手同一执行记录。链路恢复后，原 Worker 重新完成领取查询，持旧租约更新终态影响 0 行。
第二个 Worker 写入成功终态，尝试次数为 2，两项租约字段均清空。

双库进程用例 **2/2 通过**，耗时 **2 分 18.157 秒**。领取与
续租相关单元用例 **6/6 通过**，两组均无失败或跳过。隔离 Release 构建为 0 警告、0 错误。

## 2026-12-31 跨物理主机验收预检

基线为 `65e8b5b34201d64eab1ff6dafc2331eaa5828601`。Hyper-V `Get-VM` 显示现有
`Ubuntu-24-01`、`Ubuntu-24-02` 和独立 MySQL 测试来宾均由 `DYG-PC` 承载。预检时
第一台 Ubuntu 正在运行，另外两台来宾关机。当前没有已连接的外部 Kubernetes context
或远程 Docker context。跨物理主机故障仍待取得第二个测试故障域，本轮预检未注入故障。

按[发布记录](../superpowers/plans/2026-09-16-foundation-productization.md#8424-f15-r2-目标部署的固定候选发布与运行封存2026-11-23)
的 SSH 入口补做只读核对。主节点 SSH 可达，来宾网卡 MAC 与本机 Hyper-V `Ubuntu-24-01`
一致。K3s 将主、辅节点分别列为 `Ready`、`NotReady`。辅助来宾在 Hyper-V 中为 `Off`，
SSH 连接超时。发布集群当时的 API 和 Worker Deployment 均为 0/2 就绪。两台发布来宾
共用物理宿主，符合[发布拓扑记录](../../code-wiki/ubuntu-production-deployment.md#1-拓扑与当前状态)。

验收需将两个测试 Worker 固定在不同物理宿主上，由虚拟化管理面或基础设施清单确认归属。
测试数据库和观测端须在故障窗口内保持可用。SQL Server 与 MySQL 各验证一次领取方故障，
记录注入时间、最后一次成功续租、旧租约到期、接手和最终落账。断言接手发生在旧租约到期后，
原执行记录的尝试次数从 1 增至 2，持旧租约的终态写入影响 0 行，成功终态清空租约。

## 2026-12-31 发布集群恢复与跨来宾接管

启动 `Ubuntu-24-02` 后，两台 K3s v1.37.2 来宾恢复 `Ready`。发布主节点的 Cache Redis
此前在绑定地址尚未就绪时启动失败。确认地址已分配后按原配置启动 `redis-server.service`，
两个 API 和两个 Worker 副本均恢复 `Available`，API EndpointSlice 有两个就绪地址。使用部署 CA
验证网关 HTTPS，`/health/live` 与 `/health/ready` 均返回 200。

[`jobs_worker_vm_recovery_test.py`](../../tests/deployment/jobs_worker_vm_recovery_test.py) 在独立命名空间
部署测试数据库、Redis、Migrator 和两个 Worker。复用隔离 Release 构建产物，上传后核对两份应用包
摘要。领取方固定在 `Ubuntu-24-02`，接手方及测试数据库固定在 `Ubuntu-24-01`。观察到原租约续期后，
强制终止测试 Worker 并验证退出码 137。发布应用仍维持原有部署和副本数。

| 测试数据库 | 确认退出后旧租约剩余 | 从故障注入到观察到接手 | 结果 |
| --- | ---: | ---: | --- |
| SQL Server 2022 CU14 | 28.460 秒 | 30.260 秒 | 通过 |
| MySQL 8.0.46 | 28.395 秒 | 30.067 秒 | 通过 |

两库均在旧租约自然到期后以新租约接手原执行，尝试次数为 2，成功终态清空租约。
测试命名空间均已删除。验收结束后，两台来宾仍为 `Ready`，发布 API 和 Worker 各 2/2，
网关 HTTPS 的 live、ready 均为 200。

MySQL 首轮空库迁移超过继承自 Kind 的 180 秒等待预算，故障注入尚未开始。来宾入口将空库迁移等待
上限调整为 480 秒后复跑通过，调度试验继续使用 30 秒租约和 5 秒续期间隔。本轮故障范围为同一物理宿主上
两台虚拟机之间的测试 Worker 进程中断。跨物理主机故障和全量容量压测继续暂缓。

## 关联

- [Jobs Host 任务定义验证](jobs-host-definitions-2026-07-26.md)
- [能力状态](../roadmap/capability-status.md)
