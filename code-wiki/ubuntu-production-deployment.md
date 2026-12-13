# Ubuntu 产品部署与数据保留

当前后端应用版本为 `20261211-update`，当前前端版本为 `20261211-form-validation`。API、Worker、Migrator 使用 .NET 11 Linux JIT 制品，常驻容器实际运行 .NET / ASP.NET Core 11.0.1；最近一轮发布与验收见第 16 节，.NET 11 首发见第 10 节。

本文记录项目所有者于 2026-11-07 批准的部署方案，以及实际完成的基础设施和内网应用发布。核心要求：**日常更新只更新程序和执行经审查的增量迁移，必须保留运行数据，不得重建业务库或重新初始化。** 公网域名尚未提供，本轮只开放内网 HTTPS。

本文是部署知识入口，不代替迁移审查或生产上线批准。脚本位于 [`eng/deploy/ubuntu`](../eng/deploy/ubuntu/)。真实 IP、密码、连接串、私钥不进入仓库；操作时从受控机器清单与秘密文件取值。

## 1. 拓扑与当前状态

| 节点 | 实际规格 | 本轮已部署 | 后续应用部署目标 |
| --- | --- | --- | --- |
| Ubuntu-24-01 | Ubuntu 24.04.3、4 vCPU、8 GiB、80 GB 磁盘 | MySQL 8.4.13、Cache Redis 8.6.8、K3s Server v1.37.2+k3s1、NFSv4、NGINX HTTPS/静态前端、备份与证书任务 | API 与 Worker 各一副本，已部署 |
| Ubuntu-24-02 | Ubuntu 24.04.3、4 vCPU、6 GiB、60 GB 磁盘 | Realtime Redis 8.6.8、同版本 K3s Agent、SeaweedFS 4.52 S3、备份与证书同步任务 | API 与 Worker 各一副本，已部署 |
| Win10-01 | Windows 10、4 vCPU、6 GiB | 本轮未启动或改动 | 运维与浏览器验收 |

MySQL、Redis 是 systemd 管理的独立状态服务，不属于应用 Helm Release，不随应用卸载或镜像替换重建。两台 Linux 已关闭 swap，原始 fstab 保留为 `/etc/fstab.before-fullnet`。K3s 使用 SQLite 控制面存储，Secret 静态加密已启用。

K3s 自带 Traefik、CoreDNS、metrics-server 和 local-path-provisioner。local-path 的存在不代表允许把业务数据库、共享密钥或上传文件放进 Pod 本地盘。

三台虚拟机共用物理宿主机、磁盘和网络，仍是单物理故障域。当前没有独立数据库副本、控制面高可用或异地备份，不能据此承诺 99.9% SLO。容量保持 `Capacity-not-verified`。

## 2. 实施前检查

1. 检查 Hyper-V 电源状态、宿主机可用内存、虚拟交换机及静态 IP。此次实际检查发现两台 Ubuntu 均关闭，先启动后才取得系统内证据。
2. 通过已核验的 SSH 主机身份连接；未知主机首次建立信任，已有主机密钥变化必须先核对，不能关闭身份校验。
3. 检查 OS、CPU/内存、磁盘、NTP、监听端口、软件包、容器及 `/var/lib/mysql`、`/var/lib/redis`、`/var/lib/rancher`、`/srv`、`/opt`。
4. 已有数据、目录或运行服务时停止首次安装，先核对归属与备份。不能删除目录来让安装脚本通过。
5. 记录 Git SHA 和任务快照，保护已有工作区改动。本轮代码基线为 `1c5a4da43`；实际交付包括未提交的本轮部署脚本，不能只凭基线 SHA 重建最终内容。

## 3. 首次安装步骤

以下命令在目标 Ubuntu 上以 root 执行；变量由运维环境设置，不要将真实值写进仓库。脚本必须先传到目标机器并阅读，不是直接在 Windows 执行 Bash。

```bash
# 两台分别执行；PRIMARY_IP / SECONDARY_IP / MANAGEMENT_IP 为受控环境变量。
bash Install-Infrastructure.sh primary "$PRIMARY_IP" "$SECONDARY_IP" "$MANAGEMENT_IP"
bash Install-Infrastructure.sh secondary "$SECONDARY_IP" "$PRIMARY_IP" "$MANAGEMENT_IP"

# 仅主节点：首次签发带 DNS/IP SAN 的数据库服务证书。
bash Configure-MySqlTls.sh "$PRIMARY_IP"

# 主节点安装控制面。
bash Install-K3s.sh primary "$PRIMARY_IP" "$SECONDARY_IP" "$MANAGEMENT_IP" v1.37.2+k3s1
```

然后通过已验证的 SSH 通道，将主节点 `/var/lib/rancher/k3s/server/node-token` 注入辅助节点 `/etc/fullnet/secrets/k3s-join-token`，权限 `0600`、属主 root。token 不输出到聊天、日志或仓库，也不通过命令行参数传递。

```bash
# 仅辅助节点，先完成 token 注入。
bash Install-K3s.sh secondary "$SECONDARY_IP" "$PRIMARY_IP" "$MANAGEMENT_IP" v1.37.2+k3s1

# Docker Hub 不可达时，两台分别导入同版本官方离线镜像。
bash Import-K3sImages.sh v1.37.2+k3s1
```

`Import-K3sImages.sh` 下载官方 release 的镜像包与 SHA-256 清单，校验成功后导入 containerd，退出时清理临时包。本次 Docker Hub 发生连接超时，采用该路径后系统 Pod 已正常运行。不要为解决拉取失败而使用不明镜像站或跳过 TLS 校验。

最后安装 `Backup-Infrastructure.sh`、验证脚本到 `/usr/local/lib/fullnet/`，属主 root、权限 `0700`；把 `fullnet-backup.service` 与 `.timer` 安装到 `/etc/systemd/system/`，权限 `0644`：

```bash
systemctl daemon-reload
systemd-analyze verify /etc/systemd/system/fullnet-backup.service /etc/systemd/system/fullnet-backup.timer
systemctl enable --now fullnet-backup.timer
systemctl start fullnet-backup.service
systemctl show fullnet-backup.service -p Result -p ExecMainStatus
```

这些是首次安装脚本，检测到安装标记或数据目录时拒绝重跑。部分安装失败后应检查实际状态并修复失败步骤，不能自动清库重试。本轮安装未创建业务库、未执行 Migrator、未播种管理员。

## 4. 持久化与凭据位置

| 内容 | 位置 | 生命周期与约束 |
| --- | --- | --- |
| MySQL 数据、InnoDB、binlog | `/var/lib/mysql` | 与应用版本独立，不清空、不重新 initialize |
| MySQL 正式配置 | `/etc/mysql/mysql.conf.d/zz-fullnet.cnf` | 不含密码，`0644`；mysqld 以 mysql 用户读取 |
| 数据库服务证书、CA 公钥 | `/etc/mysql/fullnet-tls` | 私钥受 mysql 组访问限制；客户端校验 CA 与主机身份 |
| 数据库 CA 私钥 | `/etc/fullnet/secrets/mysql-ca.key` | root 专用；轮换时保留必要历史材料 |
| Redis 数据、AOF、RDB | `/var/lib/redis` | 独立于镜像与配置，禁止 FLUSHALL/FLUSHDB |
| Redis ACL | `/etc/redis/fullnet.acl` | redis 专用，含秘密，不输出到日志 |
| Redis 运维/应用密码 | `/etc/fullnet/secrets/redis.env` | root `0600`，平台 Secret 接入时安全读取 |
| K3s 状态与凭据 | `/var/lib/rancher/k3s`、`/etc/rancher/k3s` | 不执行卸载/清理脚本作为发布步骤 |
| 共享 Data Protection 目录 | `/srv/fullnet/data-protection` | UID/GID 1654，NFSv4、root squash、仅允许辅助节点挂载 |
| 本地备份 | `/var/backups/fullnet` | root 专用，包含秘密，不作为公开下载目录 |

应用发布后该目录已保存共享且加密的 Key Ring，并绑定独立的 `fullnet-data-protection` RWX PV/PVC，回收策略为 `Retain`。保护证书保存在平台 Secret 与主节点受限证书目录。当前文件默认 Provider 为实际部署的 S3；不使用 API 本地盘保存业务文件。

## 5. 数据服务配置与网络

MySQL 已设置：Buffer Pool 2 GiB、连接上限 160、ROW binlog、binlog 保留 7 天、`sync_binlog=1`、`innodb_flush_log_at_trx_commit=1`、`require_secure_transport=ON`。监听本机回环与主节点内网地址，X Protocol 仅监听回环。root 通过本机 Unix socket 管理，尚未创建业务应用账号。

配置必须同时检查文件和运行值；本轮发现 `0600 root:root` 的配置被 mysql 用户忽略，修正权限后才确认生效。证书带主节点 DNS/IP SAN，跨节点已验证 TLS 1.3、CA 信任与 IP 身份。客户端以后使用 VerifyFull/同等严格模式，不采用跳过证书校验。

两个 Redis 均关闭 default 用户，使用独立随机密码的 `fullnet` 与 `infra-admin` 用户；应用用户禁止危险管理命令。启用 AOF `everysec` 和 RDB 快照。Cache 实例上限 384 MiB、`allkeys-lfu`；Realtime 实例上限 256 MiB、`noeviction`。缓存允许按策略过期或驱逐，不能保存唯一业务事实；实时消息不能代替离线业务状态。

UFW 默认拒绝入站，SSH 仅允许管理机与另一节点；MySQL/Redis 仅允许另一节点及受信集群 Pod 网段。K3s 管理端口仅向管理机/节点放行，VXLAN 8472/UDP、kubelet 10250/TCP 仅在节点之间开放。Pod CIDR `10.42.0.0/16`、Service CIDR `10.43.0.0/16` 在首次安装前必须确认不与现有网络冲突。

Kubernetes ServiceLB/转发链可能绕过普通 UFW INPUT 规则。当前没有业务 Ingress 或公网映射；开放应用前仍须配置并实测集群入口与 NetworkPolicy，不能把 UFW 已启用等同于所有 Pod/Service 已隔离。

Redis 当前使用受限内网 TCP，尚未部署 Redis TLS。应用通过不同 Secret 连接 Cache 与 Realtime 实例，未将二者合并。

## 6. 本地备份与隔离恢复

定时器每天 UTC 19:00（北京时间次日 03:00）执行，随机延迟不超过 5 分钟；开机补跑错过的任务。

每份成功备份包含：

- 主节点 MySQL 全实例逻辑转储、binlog 位置、配置、TLS 材料；转储采用一致性快照，不使用 `--force` 隐藏失败。
- 两台各自的 Redis RDB 流式快照与 `redis-check-rdb` 结果。
- 受限配置、秘密、脚本、版本清单、SHA-256 和最后生成的 `COMPLETE` 标记。
- 主节点共享密钥目录，以及 K3s SQLite 在线一致性备份、恢复所需 token、TLS 与 cred 材料；SQLite 完整性检查必须通过。

备份根目录达到 5 GiB 或磁盘可用不足 2 GiB 时停止新备份并返回失败。此为执行前保护，不能替代磁盘监控或大数据量下的容量规划。暂不自动删除历史备份；运维必须检查失败记录并制定归档/保留策略，不能让失败定时器长期无人处理。

```bash
systemctl start fullnet-backup.service
journalctl -u fullnet-backup.service --no-pager -n 50
systemctl list-timers fullnet-backup.timer
```

仅有 `COMPLETE`、文件摘要或定时器成功不代表业务可以恢复。首次基础验收分别执行：

```bash
# prepare 只执行一次：生成独立 Redis 键和主节点专用探针数据库。
/usr/local/lib/fullnet/Verify-Persistence.sh prepare

# 重启服务/虚拟机后检查同一探针；不重新 prepare。
/usr/local/lib/fullnet/Verify-Persistence.sh check
systemctl start fullnet-backup.service
/usr/local/lib/fullnet/Verify-Persistence.sh restore
```

`restore` 仅在独立 `/var/tmp/fullnet-restore-*` 目录初始化临时 MySQL 实例，禁用 TCP、使用独立 Unix socket；Redis 也使用独立目录与 socket。它从备份恢复并比较探针值，停止临时进程后清理目录，**不初始化、覆盖或导入在线数据库**。

Ubuntu AppArmor 会拒绝该临时路径，验证脚本仅追加这一恢复目录的窄范围访问规则，不关闭 AppArmor。线上损坏、业务文件或权限/外部副作用的恢复，仍遵循[应用联合恢复门禁](../docs/operations/application-recovery.md)，不能用这个基础探针替代业务恢复演练。

项目所有者已选择先完成本地备份，异地目标待接入。目前没有持续归档 binlog；保留在线 binlog 不等于已有 PITR 备份。**每日本地转储不满足原方案 RPO ≤5 分钟，宿主磁盘整体故障时本地备份也会丢失。**完整 RPO/RTO 尚未认证。

## 7. 后续更新的数据保护流程

首次安装、正常更新与灾难恢复必须使用不同入口。

1. 冻结目标版本、镜像 digest、配置及迁移清单，确认上一个运行版本与当前迁移账本。
2. 更新前生成新备份，检查 `COMPLETE` 和摘要，并在隔离环境验证该次变更所需的恢复能力。
3. 审查本次迁移 SQL。普通更新禁止 DROP DATABASE、重建表替代迁移、TRUNCATE、全表清空、缩窄字段造成截断，以及覆盖已有账号/业务数据的重复播种。涉及现存数据破坏时另行明确数据处置授权和恢复方案，不能引用开发底座直接演进规则自动放行。
4. 为 API/Worker 使用仅有业务所需权限的账号；Migrator 使用独立 DDL 账号。迁移失败即停止发布，不能清空库后重试或伪造 DbUp 记账。
5. 按 Migrator → Worker → API 发布；需要停写/排空的迁移先完成门禁。API/Worker 不负责播种；首次 Production Baseline 独立执行，日常更新不自动再次初始化。
6. 保留数据库、Redis、文件持久根目录、Data Protection Key Ring/历史证书和 OIDC 签名密钥。应用镜像不得携带可覆盖这些路径的初始化数据。
7. 发布后核对关键业务记录、文件、账号权限及在途任务。应用可回退到匹配已迁移结构的镜像；Helm 回滚不会回滚数据库，不能在持续写入后直接恢复旧备份覆盖新数据。

禁止将 `Install-Infrastructure.sh`、`Install-K3s.sh`、K3s uninstall/killall、删除 PVC/PV、容器卷清理或删除 `/var/lib/*` 放入常规更新流水线。持久卷的 `Retain` 也不能防止有权限的程序执行破坏性 SQL，迁移审查不可省略。

MySQL/Redis 包已 hold；后续安全补丁需备份、隔离恢复/兼容验证、临时解除对应包 hold、明确版本升级、验证后重新 hold。hold 不是永久忽略安全更新。CA 有效期 10 年、TLS 服务证书 825 天；TLS 证书的日常检查与续签见下节，CA 和 Data Protection 证书的轮换仍须保留历史解密材料。

## 8. 第一批基础设施验收记录

已实际验证：软件版本与配置生效、两个 Redis 服务重启保留探针、MySQL 重启保留探针、两台本地备份成功及摘要检查、MySQL/Redis 隔离恢复、跨节点 Redis 匿名拒绝、MySQL TLS 身份验证、UID 1654 的 NFS 跨节点读写、集群 DNS 与跨节点 Pod HTTP 通信。临时测试命名空间已删除。

2026-11-07 实际完成逐台整机重启：两台 Redis 的同一探针值均保留，主节点 MySQL 的探针值保留；MySQL、Redis、K3s Server/Agent、NFS 与备份定时器均按节点职责自动启用。两个节点恢复 Ready，常驻系统 Pod 全部 Ready，Helm 安装 Job 为 Completed；重启后再次验证集群 DNS/跨节点 HTTP，以及两台备份的隔离恢复。两台 `systemctl --failed` 均为空。

重启后的空载实测：01 内存约使用 1.6 GiB、可用 6.2 GiB，根盘可用约 65 GB；02 内存约使用 576 MiB、可用 5.2 GiB，根盘可用约 47 GB。MySQL Buffer Pool 会随使用增长，当前空载占用不能作为业务容量依据。临时恢复实例、下载包和验收命名空间已清理，持久化探针保留供后续更新核对。

验证范围仅为基础设施及小型探针数据，没有运行全量应用测试，没有验证 K3s 控制面整套恢复或业务级 RPO/RTO。

业务库、Baseline、应用、持久卷、S3 与内网 HTTPS 已在第二批完成，详见下一节。公网入口、集中日志/告警、异地备份、完整业务级联合恢复与容量认证仍未完成。

## 9. 第二批：业务库、应用与内网 HTTPS

### 9.1 实际发布结果

- 初次发布标识 `20261107-1`，基础源码 SHA `1c5a4da4331c92304fe5fd232f82ce30130c4820`；制品包含当时工作区代码及存储配置修复，并非纯 HEAD。初次输入摘要、镜像 manifest 与验收记录保存在主节点 `/srv/fullnet/releases/20261107-1/`；API/Worker 当前补丁版本与新增证据为 `20261107-2`，详见 §9.7。
- 命名空间 `fullnet-production`，三个独立 Helm Release：`fullnet-migrator`、`fullnet-worker`、`fullnet-api`。Helm 版本为 4.3.1，应用使用默认 JIT 发布模式，不能宣称本轮完成 Native AOT 验收。
- `fullnet` 业务库累计记账 **394 条迁移**。因前置环境配置导致过分阶段失败，修正后从账本继续执行；没有清空数据库、伪造迁移记录或重新运行已记账脚本。
- 首次 Production Baseline 通过单独 Job 执行。默认管理员为 `fullnet-admin`；初始强制改密通过正式接口完成，当前凭据仅在主节点受限文件中保管。
- API 与 Worker 各两副本，按 `kubernetes.io/hostname` 分散，两台各一副本。初始连接预算为 API 每副本 20、Worker 每副本 10、迁移预留 10，最大合计 70，声明预算 100，数据库上限 160。
- Vue 前端是生产静态构建，不运行 Vite 开发服务器。主节点 NGINX 在标准 443 提供 HTTPS，并反向代理 API、SignalR；80 提供签名公开 PKI 文件及 HTTPS 跳转。

访问地址为 `https://<PRIMARY_IP>/`。没有公网域名，因此未调整 VPS/frp，也没有开放公网产品入口。正式浏览器先导入本次私有 CA；CA 是公开证书，私钥不能下载或导入客户端。

### 9.2 持久数据与配置

| 内容 | 位置与约束 |
| --- | --- |
| 业务表与迁移账本 | `fullnet`，MySQL 数据根仍为 `/var/lib/mysql`，不随 Helm 更新重建 |
| 应用签名密钥 | `/etc/fullnet/secrets/identity-signing.pem`，共享注入 API，重跑配置保留原密钥 |
| 当前管理员凭据 | `/etc/fullnet/secrets/administrator-login.json`，root `0600`；不写入 Wiki 或日志 |
| 部署秘密原始档案 | `/etc/fullnet/secrets/application.json`；Bootstrap 原始凭据与当前管理员密码分开记录，日常发布不播种 |
| 环境与角色 values | `/etc/fullnet/release/common.json`、`api.json`、`worker.json`、`migrator.json` |
| 共享加密 Key Ring | `/srv/fullnet/data-protection`，独立 NFS RWX PV/PVC；导出同时允许主节点自身与辅助节点 |
| 对象与存储元数据 | 辅助节点 `/srv/fullnet/object-storage`，集群外 systemd 服务 `fullnet-object-storage` |
| 当前前端 | `/srv/fullnet/current-web` 指向明确发布目录的 `frontend`，发布切换符号链接，不覆盖数据目录 |
| 网关上游 | `/etc/nginx/conf.d/fullnet-upstream.conf`，根据就绪 EndpointSlice 自动刷新，不手填长期 Pod IP |

S3 使用带 SAN 的私有 CA 证书、SigV4、私有桶 `fullnet-files` 和桶版本控制；应用凭据仅授权该桶。仅向节点/Pod 放行 8334/TCP TLS 入口。Iceberg、Lance、嵌入 IAM 被关闭，内部 gRPC 18334 被防火墙阻止跨节点访问；管理/filer/volume 接口保持回环监听。S3 根目录和配置不在容器或前端目录中。

当前存储为同一物理宿主机上的单节点服务，无 HA；没有完成磁盘静态加密与外部灾备建设，不能把版本控制等同于独立备份。

### 9.3 可复用部署步骤

1. 冻结本次源码、配置与制品版本，生成任务快照；检查两台节点、现有表/账本、持久卷与 Key Ring，先备份。
2. 在构建机通过项目资源入口发布 Linux `api`、`worker`、`migrator`，并构建 `ui/admin`。本轮 Windows Docker Engine 不可用，采用 Linux publish 产物与微软官方 ASP.NET 运行时生成 OCI，再导入两台 containerd；没有把源码整仓复制到服务器。
3. [`Pack-OciImage.py`](../eng/deploy/ubuntu/Pack-OciImage.py) 校验基础镜像 blob 摘要，生成三个角色 OCI 与 manifest。使用唯一版本标签；普通发布前必须把对应镜像导入每个可调度节点。`pullPolicy=Never` 不会替操作者自动从仓库补齐镜像。
4. 初次环境准备执行 `Prepare-Application.py "$PRIMARY_IP" "$SECONDARY_IP" "$RELEASE_TAG"`，复用已有秘密、签名密钥和证书，创建不存在的业务库/账号，按角色注入 ConfigMap/Secret。它不执行迁移与 Seed。
5. `Install-ObjectStorage.sh` 仅用于首次安装 S3；证书与身份配置通过受控 SSH 注入，官方二进制校验 SHA-256。已有数据目录时拒绝重装。容量升级按 §9.8 保留原数据、证书和身份配置。
6. 主节点配置 NGINX 入口与网络策略。Traefik 保留 ClusterIP 服务，释放宿主 80/443；当前 Chart 版本使用 `service.spec.type`，不能套用旧 `service.type` 配置。
7. 先执行 `Release-Application.sh <ChartPath> migrator`。Migrator 使用普通、按 Helm revision 命名的 Job，避免首次 pre-install hook 找不到 ConfigMap/ServiceAccount；发布必须启用 `--wait-for-jobs`，迁移失败即停止。
8. 只有本次新建空业务库的 009/011 历史 Contract 维护窗口，才使用 `Enable-InitialMigrationWindow.py`。脚本要求没有应用部署、业务表实测零行、最新备份已有隔离恢复证据；证据仅供 Migrator，Baseline 成功后删除临时 ConfigMap。**不能把它用于已有业务数据的升级。**
9. 首次管理员播种单独执行 `Seed-FirstBaseline.py`。已有用户与成功 Baseline 时直接跳过，保留账号和密码；发现部分初始化冲突时停止，不覆盖。此脚本不进入日常发布链。
10. 依次发布 Worker、API，再运行 `Refresh-Edge.py` 并启用入口刷新定时器。前端根通过受控发布目录切换，数据根、证书与 Key Ring 不变。
11. 完成 HTTPS/登录/文件/会话/滚动与备份恢复验收，记录实际结果后再向使用者开放。

常规更新的最小服务端顺序：

```bash
# 镜像、前端与 Chart 已完成构建、审查、分发；环境 values 中设置本次唯一版本。
sudo /usr/local/lib/fullnet/Release-Application.sh "$CHART_PATH" migrator
sudo /usr/local/lib/fullnet/Release-Application.sh "$CHART_PATH" worker
sudo /usr/local/lib/fullnet/Release-Application.sh "$CHART_PATH" api
```

不调用首次安装、初始维护门禁或 Baseline。脚本在迁移前备份；历史 MySQL 触发器需要的 `log_bin_trust_function_creators` 只在受控 DDL 窗口临时开启，退出时恢复原值；API/Worker 没有 DDL 或 SUPER 权限。

### 9.4 HTTPS 与证书维护

- 应用使用 `SslMode=VerifyFull`、专用 MySQL CA 和 IP SAN；没有用跳过服务器身份校验解决连接错误。私有 MySQL CA 补齐 CRL Distribution Point，NGINX 发布签名 CRL。
- `fullnet-mysql-crl.timer` 每天刷新 7 天有效的 CRL。MySqlConnector 2.6.1 的 VerifyFull 会做吊销检查；缺少可用 CRL 会阻止首次密码认证，不能误判为账号密码错误或改用弱认证。
- `fullnet-certificates.timer` 每天检查 MySQL、Web、S3 TLS 证书，临近 30 天才使用原 CA/原私钥续签。MySQL 热加载 TLS，NGINX reload；辅助节点 `fullnet-object-certificate.timer` 接收公开 S3 证书，校验 CA、IP 和原私钥公钥匹配后原子替换，由存储服务热加载。
- 本轮已通过 `Renew-InternalCertificates.sh --force` 实际演练三个 TLS 证书续签及辅助节点同步；私钥与 CA 未改变。该参数用于受控演练，日常定时器不携带 `--force`。
- CA 或 Data Protection 保护证书临近到期时要求人工轮换并保留历史解密材料，定时器不会自动生成新 CA 或替换 Data Protection 私钥来“修复”过期。
- 当前正式客户端需要导入私有 CA。浏览器验收使用只针对本服务已核验 SPKI 的例外，独立 HTTPS 请求已通过正确 CA/IP 的正向及错误 CA 的拒绝验证；不能将浏览器例外作为客户端正式信任配置。
- 本轮已将公开应用 CA 导出为构建机下载目录的 `FullNET-internal-ca-20261107.cer`（DER，不含私钥）。Windows 使用者可将其导入“当前用户 → 受信任的根证书颁发机构”；仅导入应用 CA，不复制服务器私钥。交付前核验 SHA-256 指纹为 `8E5DF01A20F2DDAE47706094F94D599780D25485105B21DA41B75EBAE1267E17`。

主机名/Origin 也属于发布配置：`Tenancy:HostDomains` 必须精确登记内网入口，否则 `/api` 返回 `tenancy.host_not_found`；不要为此创建假租户或关闭租户隔离。身份 Origin 使用精确 HTTPS 白名单，代理只信任主节点 NGINX 的明确来源，网关覆盖客户端 XFF 并使用源 IP 亲和。

VForm3 隔离帧不授予同源权限，其模块脚本、字体与 `runtime-release.json` 在 opaque Origin 下按跨源请求处理：网关必须为 `/vform3/` 目录返回无凭据的 `Access-Control-Allow-Origin: *` 与 `Cross-Origin-Resource-Policy: cross-origin`（`Configure-InternalEdge.py` 已生成 `location ^~ /vform3/`）。缺少这些响应头时编辑器会一直停在 `Loading VForm3…`；该规则不能套用到其他静态路径或业务 API。

### 9.5 已验证的数据保留与恢复

- 存储 Provider 配置修复的 6 项单测通过；Helm 部署契约 22 项通过；Vue 类型检查和生产构建通过。
- 真实 Edge 浏览器完成管理员登录、动态导航、文件上传/下载，桌面 1440×900、移动 390×844 无横向溢出或未处理页面异常。认证 Cookie 为 Secure，SignalR 真实协商与 JSON WebSocket 握手通过。
- 普通 Migrator 再次执行 **0 条脚本**；没有重新 Seed。API/Worker 滚动重启后原 Access Token 与刷新会话仍有效，原 S3 文件内容一致，原基础设施探针值保持。
- 主节点 MySQL/Redis 逻辑备份已在独立目录与 socket 恢复；辅助节点对象存储先短暂停服取得一致性备份，再在**独立数据目录和 PrivateNetwork 网络命名空间**恢复，S3 探针、桶版本控制与鉴权通过。恢复实例没有加入在线网络或使用在线数据目录，验收后停止并清理。
- 辅助节点日常备份已包含对象存储数据与元数据。当前单节点策略会短暂停止 S3；该时间段对象请求可能失败。失败/终止时尽力恢复服务，仍须巡检定时器状态，不能声称无停机备份。

验证入口为 `Verify-Application.mjs`、`Verify-Persistence.sh`、`Verify-ObjectStorage.py`、`Verify-ObjectRestore.sh`。验收只针对本轮发布及上述边界，没有运行全量应用测试，也未证明所有业务模块或外部支付、SMTP、AI、OCR、Kafka 等集成可用。

主节点当前发布目录的 `verification/` 保存浏览器结果、滚动验证结果、持久文件探针、截图与最后一次 Migrator 日志；`runtime-evidence.json`、制品 manifest 和 `SHA256SUMS` 记录发布输入及运行状态。普通 `check` 结果不代表再次执行滚动测试，滚动保留结论以 `result-rolling.json` 为准。数据库备份中的 `RESTORE-VERIFIED` 与对象备份中的 `OBJECT-RESTORE-VERIFIED` 分别标记对应隔离恢复成功；不要只凭存在 tar 文件判断恢复可用。

复核备份时，在主节点运行 `sudo /usr/local/lib/fullnet/Verify-Persistence.sh restore`；在辅助节点运行 `sudo /usr/local/lib/fullnet/Verify-ObjectRestore.sh "$SECONDARY_IP"`。两者都创建隔离实例；不要把这两个验收脚本替换成向在线数据目录直接导入。

### 9.6 运维巡检与已知限制

```bash
# 主节点
sudo k3s kubectl get pods,pvc -n fullnet-production
sudo systemctl list-timers 'fullnet-*'
sudo systemctl --failed
sudo journalctl -u fullnet-edge-refresh -u fullnet-certificates -u fullnet-mysql-crl -n 40

# 两台均检查；辅助节点另检查 fullnet-object-storage 和 fullnet-object-certificate。
sudo systemctl show fullnet-backup.service -p Result -p ExecMainStatus
```

首次应用发布的 `/health/ready` 曾返回 HTTP 200、内容为 **Degraded**：L2 Redis 可读，但各实例尚缺 Backplane 发布/订阅成功证据。该问题已在 2026-11-07 的缓存修复批次解决，API/Worker 四个实际宿主均返回 **Healthy**；根因、验证范围和复核入口见 §9.7。Pod Ready 本身仍不能代替跨实例失效验证。

尚待接入：公网域名/公共证书、VPS/frp 产品入口、集中日志与告警、异地备份、多物理故障域/状态服务 HA、完整业务级联合恢复及容量认证。此次为内网可运行发布，保持 `Capacity-not-verified`，不承诺 99.9% SLO。

发布目录仅保留必要的当前/上一个可回退制品与小型证据；成功后清理 publish tar、基础层临时缓存、临时恢复数据和重复镜像分发包。**清理发布物不包括数据库、对象数据、Key Ring、秘密和备份。** 当前本地备份仍不能防御宿主磁盘整体故障，也没有实现 5 分钟异地 PITR。

### 9.7 缓存背板 Degraded 的定位与修复

**根因。** 原健康检查只读取受管理 L2，按实际 Backplane 观察状态判断健康；空闲 API/Worker 尚未发布失效消息时，发布证据保持 Unknown。真实 Redis 未报连接故障，不能据此改为忽略背板、直接将 GET 成功视为 Healthy。修复前在两个节点的 API Pod 内启动独立 SDK 实例，已证明生产 Redis/通道具备双向通信能力。

**修复。** [`CacheBackplaneHeartbeat`](../src/BuildingBlocks/Full.NET.Caching.Fusion/Health/CacheBackplaneHeartbeat.cs) 在 API/Worker 生命周期中每 15 秒通过已注册 FusionCache 对每进程固定、随机的 `fullnet:health:backplane:` 空键发起失效。该操作跳过 L2 读写，不创建 Redis 数据键、不修改业务缓存，消息仍走正式 SDK 与观察器。单次受 Redis 超时预算约束，不并行堆积；失败保留真实健康状态并重试，关闭时可取消。Migrator 不注册该探测；只读健康检查不发布消息，发布/订阅拒绝与连续故障仍不能返回 Healthy。

**相邻部署缺陷。** 逐实例检查发现，Flannel 会将主网关访问辅助节点 Pod 的源地址改写成主节点的 overlay 主机地址；仅允许 LAN 地址会拒绝该上游。新增 [`Configure-GatewayTrust.py`](../eng/deploy/ubuntu/Configure-GatewayTrust.py)，从实际主节点 `spec.podCIDR` 推导该地址，精确补齐 `/32` NetworkPolicy 和可信代理。仍保留 NGINX 覆盖 XFF/Proto，未信任整个 Pod 网段；修改 ConfigMap 后滚动 API 使其生效。Worker 健康巡检通过管理员 kubelet port-forward 隧道完成，无需开放 Worker 入站。

**实际发布。** API/Worker 镜像更新到 `20261107-2`，使用与初次验收相同的 .NET 10.0.14 基础运行时，发布前做本地备份。[`Pack-OciImage.py`](../eng/deploy/ubuntu/Pack-OciImage.py) 的 `--base-oci` 逐项校验旧 OCI 内容摘要、移除旧应用层后叠加新应用层，避免网络/DNS 不可用时意外切换基础运行时。Migrator 与前端仍为上一批制品；本批未执行迁移、播种、建库或重置密钥。后续全角色发布须分别检查每个角色的实际标签，不把 `common.json` 默认标签当成已部署标签。

**已验证。** 缓存背板与注册相关单测 58/58 通过；受影响缓存项目的 AOT 静态分析构建零告警、零错误。两个独立 SDK 验收进程分别运行在不同节点的 API Pod 内，复用正式生产 Redis、命名空间和 DI 注册，均完成发布与订阅。双向测试先确认对端 L1 有值，再发失效，最终一轮分别约 14 ms、30 ms 观察到 L1 清除，并确认 L2 已删、模拟权威源只回填一次、发布端能读到新值。临时值 TTL 为 120 秒、失效等待上限 5 秒，排除了自然过期的假通过。

仅对独立验收键抑制一次通知时，对端先保留旧 L1，再随该键 1.2 秒 TTL 约 1.19 秒收敛并重新回源。未关闭生产 Redis、变更现有账号 ACL 或调整业务 TTL。该结果是正确性证据，不是吞吐、P99、全业务缓存类别或容量认证；生产 Redis 整体停机/重连演练不在本批执行范围。

[`Verify-CacheBackplane.py`](../eng/deploy/ubuntu/Verify-CacheBackplane.py) 和 [`Full.NET.CacheBackplaneProbe`](../tests/Tools/Full.NET.CacheBackplaneProbe/Program.cs) 是可重跑入口。探针按随机运行 ID 限定键空间，完成后清理协调标记与容器临时文件；失败遗留键最多保留两分钟。验收进程与常驻 Host 是独立缓存实例，跨节点失效结论对应验收进程；常驻 API/Worker 的真实健康状态另逐一采集，不能混为同一项证据。

```bash
# 先将显式发布的 Linux Probe 输出分发到临时目录，不把源码整仓上传。
sudo python3 /usr/local/lib/fullnet/Verify-CacheBackplane.py "$PROBE_PUBLISH_DIRECTORY" "$EVIDENCE_FILE"
sudo python3 /usr/local/lib/fullnet/Verify-GatewayUpstreams.py "$PRIMARY_IP" "$GATEWAY_EVIDENCE_FILE"
sudo python3 /usr/local/lib/fullnet/Finalize-Application.py "$RELEASE_DIRECTORY"
```

当前补丁发布目录的 `verification/cache-backplane.json`、`gateway-upstreams.json` 和 `runtime-evidence.json` 分别保存跨节点结果、逐上游代理登录结果、四个常驻宿主健康状态与实际镜像标签。两个 API 上游均已通过网关来源登录、Secure 刷新 Cookie 和受保护读取；原管理员、迁移账本、基础设施探针与 S3 文件保留检查通过。`redis-backplane.json` 另记录常驻宿主共 4 个正式背板订阅，验收临时键残留为 0；可重跑的 Probe 发布产物保存在当前发布目录 `verification-tools/cache-probe/`，不装入业务镜像或前端根。

### 9.8 对象存储容量与网关日志升级

SeaweedFS 4.52 预设预留 32 个卷槽，每卷增长阈值 1 GiB，文件大小上限仍为 512 MiB，卷服务在磁盘空闲低于 4 GiB 时将卷置为只读。单副本增长批次为七卷；Filer 元数据日志和业务桶都会消耗槽位。安装、升级候选与隔离恢复使用同一组参数。增长余量与容量目标分开验收。 [SeaweedFS 4.52 卷增长实现](https://github.com/seaweedfs/seaweedfs/blob/4.52/weed/topology/volume_growth.go)

1. 辅助节点先确认现有备份与磁盘余量。用 `Render-ObjectStorageCapacityUpgrade.sh` 将现有 unit 渲染到候选文件，核对差异只涉及容量参数，并用 `systemd-analyze verify` 校验。按维护窗口保留原 unit，再安装候选、重新加载 systemd 和重启对象服务。沿用原数据目录、桶、身份和证书；同时安装并启用 `fullnet-object-capacity.timer` 与对应巡检脚本。
2. 用 `Verify-ObjectStorageCapacity.py` 检查本机卷槽和磁盘，退出 0 表示还有至少一个默认增长批次的槽位，退出 1 表示增长受阻或余量告急，退出 2 表示巡检不可用。巡检只读取 Master 状态与文件系统，已有对象的实际读写由隔离恢复验收。复核原版本、实际可写和服务日志后恢复流量。
3. 网关升级使用 `python3 Configure-InternalEdge.py --render "$PRIMARY_IP"` 生成候选配置，保留原配置，安装后运行 `nginx -t`，成功才重新加载；校验失败立即恢复原配置。结构化访问日志保留路径、状态、关联 ID、耗时和上游状态。请求级原始错误日志关闭，NGINX 进程级日志仍保留。已有轮转日志按运维授权处理。
4. 生产 API 默认不映射 OpenAPI 或 Scalar，Vue 生产构建默认隐藏文档链接。受控文档环境显式设置 `OpenApi__Enabled=true`，需要同时显示 Vue 链接时以 `VITE_ENABLE_API_DOCUMENTATION=1` 构建。内网 HTTPS 配置提供 24 小时 HSTS，静态 Vue 入口限定脚本同源；身份中心和文档的页面策略仍由对应宿主管理。
5. 访问审计保持显式启用。选定部署可在 API 运行配置设置 `Auditing__AccessLogCapture__Enabled=true` 并按保留策略核对落库与工作台统计。关闭采集时仍可读有权限的操作活动，工作台将流量标记为不可用。

参考：[宿主与部署](./hosts-and-deployment.md)、[生产 Baseline](../docs/operations/seed-production-baseline.md)、[应用升级](../docs/operations/application-upgrade.md)、[应用恢复](../docs/operations/application-recovery.md)、[ADR-0005](../docs/architecture/adr/ADR-0005-high-concurrency-modular-monolith-multi-instance-production-baseline.md)、[K3s 官方离线安装](https://docs.k3s.io/installation/airgap)、[MySQL APT 安装](https://dev.mysql.com/doc/refman/8.4/en/linux-installation-apt-repo.html)、[Redis Linux 安装](https://redis.io/docs/latest/operate/oss_and_stack/install/install-redis/install-redis-on-linux/)。

## 10. 2026-12-09 .NET 11 发布

发布标识为 `20261209-net11`，源码基线为 `f215aa5da03bf7e0ccab7ab9696dfbbef153d1bf`。制品包含发布时当前工作区的未提交改动，任务快照为 `dotnet11-release-20261209`，源码记录和工作区差异保存在该发布目录。构建使用 SDK 11.0.100、`net11.0`、Release、Linux x64、框架依赖 JIT。三个角色均已发布，前端为同轮 Vue 生产构建。

发布前发现辅助虚拟机关机，启动后两台 K3s 节点恢复 Ready，原 API/Worker 恢复各 2/2。完成本地备份后，停稳旧 API 和 Worker，确认没有 HPA 恢复副本，实际执行报表切版查询，阻断项与报表导出任务数量均为 0。

按 Migrator → Worker → API 推进，批量发布核对 `expected-plan.json` 中的 Chart 内容、四份 values 和三个镜像摘要。Migrator 执行 0 条新脚本，账本保持 397 条；MySQL 临时 DDL 设置由发布脚本恢复。API 初次发布保持导出准入暂停，确认新宿主就绪及无存量报表结果待处理后，恢复准入并再次滚动 API。前端通过 `current-web` 链接切换，前一版本路径另行留存。

镜像以摘要固定，并已导入两个节点。使用 `imagePullPolicy=Never` 时，containerd 还需将导入的标签注册为对应 `docker.io/library/fullnet-<role>@sha256:<digest>` 名称；本轮补齐该映射后 Migrator 正常运行。前端所在发布目录需允许 NGINX 穿越，前端文件可读；配置、工作区差异及回执使用受限文件权限。首次切换出现的目录权限 403 已修正并重跑访问验收。

已完成的验证包括三个角色构建、Vue 类型检查与生产构建、4 项发布顺序契约测试，以及下列现场检查。

- 四个常驻 API/Worker Pod 均通过健康采集，两个角色各 2/2 就绪，容器实际提供 Microsoft.NETCore.App 11.0.1 和 Microsoft.AspNetCore.App 11.0.1。
- HTTPS CA/IP 校验、匿名访问拒绝、API 与真实 Edge 登录导航、桌面/移动布局、Secure Cookie、SignalR JSON 握手通过。两个跨节点 API 上游分别通过网关来源登录和受保护读取。
- 两个 API Pod 内独立 .NET 11 SDK 验收进程完成双向缓存失效及通知丢失后的 TTL 收敛检查。结果存入 `verification/cache-backplane.json`。
- 原有 S3 持久化探针文件内容读取一致；管理员及密码指纹、397 条迁移账本与历史 Key Ring 内容保持，基础设施持久化检查通过。发布完成后再次备份。

当前发布目录为 `/srv/fullnet/releases/20261209-net11/`，保留 OCI、Chart、前端、源码摘要、预览/执行回执、数据保留检查与现场验收记录。日常更新继续使用现有持久数据根及独立 Migrator；首次 Baseline 与空库初始化入口不进入更新流程。

本轮验收覆盖 .NET 11 JIT 发布及上述现场边界。完整业务回归、跨 .NET 10/11 的旧会话连续性、Native AOT 与容量认证未在本轮执行，容量标记保持 `Capacity-not-verified`。辅助节点应持续运行，以承载实时 Redis、对象存储和第二组应用副本。

## 11. 2026-12-09 认证页面优化

前端版本 `20261209-auth-ui` 已通过 `current-web` 原子切换上线，上一版本为 `20261209-net11/frontend`。本批复用当前 .NET 11 后端。

恢复密码页补齐共享认证布局的主内容容器、语言栏和居中层，修复表单紧贴分栏顶部的问题。邮箱、验证码、新密码增加可见标签，验证码发送操作与输入并排，主提交按钮独占一行，补充密码规则提示与键盘可用的返回登录链接。中文、英文均有恢复流程说明。共享左侧空白长装饰替换为轻量 SVG 安全图形，并调整图形比例、背景和产品文案。

相关登录及匿名认证回归测试 29/29、Vue 类型检查和生产构建通过。Edge 在预览及真实 HTTPS 页面分别验证 1920×1080、1440×900、390×844、320×740，未发现横向溢出或未处理页面异常。验收包含字段标签、空邮箱提示、密码规则提示、键盘返回登录，以及登录/注册页的移动布局。验证码请求使用模拟响应，真实邮件投递与密码重置不属于本批验收。

发布后真实 API/UI 登录、导航、原 S3 文件读取、Secure Cookie 和 SignalR 检查通过。两个跨节点 API 上游均使用受限凭据文件中的现有管理员信息登录成功。浏览器页面验收使用本服务已核验的证书指纹例外；HTTPS 请求另通过实际 CA/IP 校验。

发布目录 `/srv/fullnet/releases/20261209-auth-ui/` 保存前端及验收记录，`previous-frontend.txt` 保存前一个前端路径。回退时核对该路径后，通过同样的原子链接切换恢复页面。页面产物与前端入口版本独立记录，API/Worker 运行版本继续由 .NET 11 发布回执追踪。

## 12. 2026-12-09 登录落到 404 的修复

前端补丁 `20261209-login-fix` 已发布。现场复现表明，从 `#/login` 登录后，壳层把扁平菜单第一项作为默认目标。真实导航第一项是分组目录，其路径没有页面路由，最终进入 404；从根入口登录的旧验收路径未覆盖该情况。

`App.vue` 将默认跳转交给现有根路由守卫，由其选择当前授权且匹配本地注册的页面。回归用例覆盖目录在前、存在工作台和无工作台时进入其他授权页面两种情况。壳层及路由回归测试 31/31、类型检查、生产构建通过。

部署验收脚本现从明确的 `#/login` 入口开始，在导航完成后检查实际 URL 与状态页 DOM，避免只看到后台外壳就判定通过。线上 Edge 验证首次登录进入真实工作台、刷新后会话恢复及页面继续可用、404 页点击返回工作台均通过；过程中正常关闭系统更新说明提示后再检查返回操作。原文件读取和 SignalR 验证继续通过。

前端目录为 `/srv/fullnet/releases/20261209-login-fix/frontend/`，前一个前端路径保存在同级 `previous-frontend.txt`。仍停在已有 `#/404` 地址的浏览器可点击“返回工作台”，或从 `/#/` 重新进入。验收记录、源码摘要与 31 项测试结果封存于本批发布目录。

## 13. 2026-12-09 Vue 后台更新

当前前端版本为 `20261209-vue-admin`，入口已原子切换至同名发布目录下的 `frontend/`。本批发布当前工作区的 Vue 后台，包括接入方应用权限搜索、多选界面，源码基线仍为 `f215aa5da03bf7e0ccab7ab9696dfbbef153d1bf`，任务快照为 `vue-admin-release-20261209`。

Vue 类型检查、生产构建及登录/路由相关 41 项回归测试通过。真实 HTTPS Edge 验收确认登录落到工作台、刷新后正常恢复、接入方列表返回 200、创建弹窗权限搜索及多选正常，收起下拉层后取消弹窗正常。权限选择在创建弹窗中验收，写入流程另行验证。原 S3 文件读取、Secure Cookie 和 SignalR 检查通过。

部署及回退证据位于 `/srv/fullnet/releases/20261209-vue-admin/`。`previous-frontend.txt` 保存前一版本，`verification/` 保存测试与线上检查结果。后台 API、Worker 继续使用已发布的 .NET 11 角色镜像，其运行版本以对应后端回执为准。

## 14. 2026-12-10 前后端联动更新

当前发布版本为 `20261210-update-r2`。本次 Vue 包含租户身份初始化页面及配套响应字段，因此同步发布 .NET 11 API、Worker 与 Migrator。源码来自当前工作区，基线为 `f215aa5da03bf7e0ccab7ab9696dfbbef153d1bf`，快照为 `vue-admin-release-20261210`。仍采用 Linux JIT 和已验收的 .NET 11.0.1 基础运行时。

首轮 Migrator 在解析依赖时失败，发布门禁阻止 Worker/API 更新，旧应用继续提供服务。定位为新租户开通服务的默认角色初始化器、Host 租户查询服务缺少 Migrator 注册。Identity 与 Tenancy 迁移入口已补齐数据服务的最小闭包；新增单测直接解析完整的租户开通和 Seed 编排依赖，并异步释放数据库会话作用域。测试矩阵对应选择器最低数量更新为 3。本次仅运行迁移，未执行 Seed。

修复后的三个角色以新标签和各自摘要导入两节点，按冻结预览执行 Migrator → Worker → API。Migrator 执行 0 条新脚本，账本保持 397 条。发布后发现 Worker 新副本落在同一节点，原因是分散约束同时统计滚动中的旧、新 ReplicaSet。API/Worker 模板加入 `matchLabelKeys: [pod-template-hash]`，让同批新副本独立分散。当前 K3s API 已确认支持该字段，补充模板约束检查后再次滚动两个角色，最终两节点各有一个 API、一个 Worker。

验证结果如下。

- Vue 类型检查、生产构建及 35 项相关前端测试通过。
- Migrator 依赖解析与生命周期相关 17 项后端测试通过，另有 1 项选定 Helm 模板约束检查通过；没有执行全量测试。
- 四个常驻宿主均通过健康封存，API/Worker 各 2/2 就绪并分布于不同节点。两个 API 上游的网关来源登录、Secure Cookie 与受保护读取均通过。
- 真实浏览器验证登录落点、工作台刷新、新租户初始化权限进入当前权限目录、租户列表返回 200、页面正常渲染、原 S3 文件读取及 SignalR。租户身份初始化的实际写入和邀请邮件发送另做业务验收。
- 原账号及密码指纹、397 条账本和所有历史 Key Ring 文件摘要保持一致。基础设施持久化检查、发布前后本地备份均通过。

最终发布目录为 `/srv/fullnet/releases/20261210-update-r2/`，保留镜像、更新后的 Chart、前端、来源摘要、预览/执行回执、测试及数据保留记录。首次发布回执对应应用安装时的 Chart，后续副本分散修复属于两个角色的独立 Helm 更新，最终运行状态以 `runtime-evidence/` 为准。前端回退路径保存在 `previous-frontend.txt`；本批变更前的已用环境配置位于 `/etc/fullnet/release/history/20261210-update/`，不要把失败候选的配置当成已验证版本。容量继续保持 `Capacity-not-verified`。

## 15. 2026-12-11 正常更新发布

当前发布版本为 `20261211-update`，源码基线为 `0d51e9a647b5bab10e03035011841358da310a17`，构建开始时工作区干净，任务快照为 `release-20261211`。本轮重新构建 Vue 与 .NET 11 API、Worker、Migrator，使用 SDK 11.0.100、Linux x64 框架依赖 JIT，以及已校验的 .NET 11.0.1 基础运行时。沿用现有数据目录、生产配置、证书和 Key Ring。

发布步骤为：完成本地备份，构建并检查制品，将三个 OCI 镜像导入两节点并登记摘要别名，保存原 values，冻结 Chart/values/镜像摘要预览，按 Migrator → Worker → API 滚动更新，最后原子切换 Vue 的 `current-web`。发布执行与冻结预览一致；Migrator 执行 0 条新脚本，迁移账本仍为 397 条，未执行 Seed、建库或重新初始化。

本轮验证结果如下。

- Vue 类型检查、生产构建、35 项相关前端测试和 1 项选定 Helm 模板约束检查通过；三个 .NET 角色发布成功，未运行全量测试。
- API/Worker 各 2/2 就绪，四个常驻宿主健康核验通过并封存；两个节点各有一个 API 和一个 Worker。两个节点均 Ready，系统无失败 unit。
- 真实 Edge 验证 HTTPS CA/IP、匿名访问拒绝、登录落点、工作台刷新、租户列表读取、桌面与移动布局、Secure Cookie、SignalR JSON 握手及原 S3 探针文件读取通过，未进入 404 状态页。两个跨节点 API 上游分别通过网关登录和受保护读取。
- 原账号及密码指纹、397 条迁移账本和所有历史 Key Ring 文件摘要与发布前一致，基础设施持久化检查通过。租户身份初始化写入、邮件发送及跨节点缓存失效实验未在本轮重跑，既有实验记录见前文。

发布目录为 `/srv/fullnet/releases/20261211-update/`，保留三个 OCI、Chart、前端、`source-manifest.json`、冻结预览、执行回执、`verification/` 和封存的 `runtime-evidence/`。前端回退目标见 `previous-frontend.txt`，更新前配置见 `/etc/fullnet/release/history/20261211-update/`。回退应用时先核对迁移与契约影响，不恢复旧数据库覆盖新业务数据；本轮无新增迁移。冗余 publish tar 与镜像打包缓存已清理，恢复所需镜像保留。

本轮发布前备份为 `/var/backups/fullnet/20261210T163354Z-7r2Iv8/`，发布后备份为 `/var/backups/fullnet/20261210T164205Z-DbccX8/`。目录时间使用 UTC，均对应北京时间 12 月 11 日。仍为同一物理宿主机上的本地备份，异地备份待接入；入口继续使用内网 HTTPS 和私有 CA，容量保持 `Capacity-not-verified`。

## 16. 2026-12-11 前端表单校验与弹窗排版发布

当前前端版本为 `20261211-form-validation`。本批仅发布 Vue 生产构建，后端源码相对已部署版本无变化，API、Worker、Migrator 继续使用 `20261211-update` 的 .NET 11 镜像，未重新构建、未执行迁移与 Seed。源码基线为 `0d51e9a647b5bab10e03035011841358da310a17`，构建开始时工作区含 19 个 `ui/admin` 改动（表单客户端校验补全、弹窗内容区最大高度与 1 行 2 列排版、租户身份初始化对话框），任务快照为 `frontend-form-validation-20261211`，改动清单写入发布目录 `source-manifest.json`。

发布前的类型检查与生产构建通过；针对本次改动视图的 30 个测试文件共 370 项，336 项通过、34 项失败。用 HEAD 版本视图文件复跑同一批失败仍为 34 项，确认属预存失败（`RegistrationWaysView`、`RolesView.members`、`HostDocumentItemsShare.lifecycle`、`HostDocumentItemsView` 的既有用例），与本次改动无关；该结论不代表全量业务回归通过。

发布步骤为：先完成本地备份并核对 `COMPLETE`，将 `ui/admin/dist` 打包（592 个文件、`frontend.tar.gz` SHA-256 已记录）传到主节点新目录，按目录 755、文件 644 解包，保存前一前端路径后原子切换 `current-web`。未调用首次安装、Migrator、Baseline 或服务重启。

- 发布前备份 `/var/backups/fullnet/20261211T013541Z-buiima/` 含 `COMPLETE` 和 `SHA256SUMS`。
- 前端目录为 `/srv/fullnet/releases/20261211-form-validation/frontend/`，`previous-frontend.txt` 指向 `/srv/fullnet/releases/20261211-update/frontend`。
- 线上核对：HTTPS 经私有 CA 与 IP 校验返回 200，服务端实际 `index.html` 摘要与本地构建一致，匿名 `/api/v1/me` 返回 401，NGINX 配置检查通过。
- Edge 真实验收完成登录落点、主导航、桌面 1440×900 与移动 390×844 布局、Secure Cookie、SignalR JSON 握手、新建 S3 探针文件上传与读取；未进入 404 状态页，无未处理页面异常。
- 原 2026-11-07 上传的探针文件仍可读取（62 字节，内容前缀一致）；两个跨节点 API 上游分别通过网关来源登录、Secure 刷新 Cookie 与受保护读取。
- 迁移账本保持 397 条，管理员账号及密码指纹、全部历史 Data Protection Key Ring 摘要与发布前一致；4 个常驻 Pod 1/1 就绪、两节点 Ready、`systemctl --failed` 为空。

验收证据 `result-prepare.json`、`historical-file-check.json`、`gateway-upstreams.json`、`data-after.txt`、桌面/移动截图与 `SHA256SUMS` 封存于发布目录 `verification/`。回退时核对该目录 `previous-frontend.txt` 并再次原子切换；本轮无新增迁移，回退不涉及数据库。容量继续保持 `Capacity-not-verified`，公网入口、集中日志告警与异地备份仍未接入。

## 17. 2026-12-11 网关 vform3 跨源静态入口发布

发布标识 `20261211-edge-vform3-cors`。本轮只更新单入口 NGINX 配置与边缘脚本，应用镜像沿用 `20261211-update`，前端沿用 `20261211-form-validation`，未执行迁移、Seed 或应用滚动。

VForm3 在隔离帧（opaque Origin）中加载 `/vform3/` 的模块脚本、字体与清单时被判为跨源请求。新增 `location ^~ /vform3/` 仅对该专用静态目录返回无凭据 CORS 头（`Access-Control-Allow-Origin "*"`、`Cross-Origin-Resource-Policy: cross-origin`、`nosniff`、`Referrer-Policy`、`Strict-Transport-Security`、`Cache-Control: no-store`），不返回 `Access-Control-Allow-Credentials`，业务 API 不放宽；`^~` 前缀匹配同时阻止通用扩展名 location 覆盖这些响应头。

发布步骤：`Configure-InternalEdge.py` 与对应准入测试改动先在本机以 root 执行 21 项测试并全部通过；把原脚本与原 NGINX 配置保留到 `/etc/fullnet/release/history/20261211-edge-vform3-cors/`，更新 `/usr/local/lib/fullnet/Configure-InternalEdge.py` 后以 `--render "$PRIMARY_IP"` 生成候选，核对差异后安装到 `/etc/nginx/conf.d/fullnet.conf`，`nginx -t` 成功才 `systemctl reload nginx`；脚本在 `nginx -t` 失败时自动恢复原配置。

候选配置同时补齐了此前未上线、但仓库脚本已包含的 24 小时 HSTS 与 `/index.html` 的 `script-src 'self'` CSP。当前 Vue 生产构建全部为同源模块、无内联脚本，已在验收中确认可用；这两项属于本次一并生效的安全头，回退时随原配置一并撤回。

现场验收结果：

- 配置摘要 `b00b44535f88ff52fff99928e64c6bbfbd20414120286d85909dd2974c2b3298`（原配置 `b840c7db…`），nginx 处于 active。
- `/vform3/ace/mode-html.js` 返回 200，含上述无凭据 CORS 与安全头，不含 `Access-Control-Allow-Credentials`；`/index.html` 返回 200 且带 HSTS 与 CSP；匿名 `/api/v1/me` 仍为 401。
- Edge 真实登录、主导航、桌面 1440×900 与移动 390×844、Secure Cookie、SignalR JSON 握手、S3 探针文件读取通过；两个跨节点 API 上游的网关来源登录与受保护读取通过。
- 迁移账本仍 397 条，管理员指纹与 Data Protection Key Ring 摘要不变，4 个常驻 Pod 1/1 就绪，两节点 Ready，`systemctl --failed` 为空。

证据（`edge-headers.txt`、`result-check.json`、`gateway-upstreams.json`、`data-after.txt` 与 `SHA256SUMS`）封存在 `/srv/fullnet/releases/20261211-edge-vform3-cors/verification/`。回退时把 history 目录中的 `fullnet.conf.before` 安装回 `/etc/nginx/conf.d/fullnet.conf`，执行 `nginx -t` 后 reload；边缘脚本可用同目录的 `Configure-InternalEdge.py.before` 还原。容量继续保持 `Capacity-not-verified`。
