# PostgreSQL 与 Oracle 本地 OCI 宿主启动验证

任务快照 `pg-oracle-oci-startup-20261228`，工作区为 `main`，基线 `b4ed58bcaccf1190be2d7feb694c032cad6996cc`。本地使用 Docker Desktop 29.10.2 的 Linux x64 引擎。三个宿主镜像复用此前隔离构建的 Release JIT 程序集，运行时基础镜像为 `mcr.microsoft.com/dotnet/aspnet:11.0.0`。本地镜像按实际内容记录摘要，正式候选导入工作流的远端执行结果仍待取证。

通过新增的 OCI 启动夹具分别创建 PostgreSQL 和 Oracle 的专用内网及数据库。核对初始数据库或 Oracle PDB 用户为空，启动 Migrator 执行 Baseline，以相同镜像重跑，校验结构化日志的脚本数为零且迁移 journal 全部内容一致。随后按 Worker、API 顺序验证 `live`、`startup`、`ready` 均返回 HTTP 200 和 `Healthy`，两个宿主正常停止，退出码均为 0。

| Testing 提供程序 | 数据库镜像 | 首轮 journal 条数 | 重跑新脚本 | 宿主启动与停止 |
| --- | --- | ---: | ---: | --- |
| PostgreSQL | `postgres:17-alpine` | 7 | 0 | 通过 |
| Oracle | `gvenzl/oracle-free:23-slim-faststart` | 8 | 0 | 通过 |

首次 PostgreSQL 实测发现夹具把结构化日志当纯文本匹配。迁移进程已记载零条重跑脚本，修正后以完成事件的整数 `ExecutedScriptCount` 为准，两库重验通过。Python 夹具与回执校验共 22 项通过，GitHub Actions 配置解析和 `git diff --check` 均通过。

两次执行的专用容器和网络均清理，本地测试镜像标签也已移除。成功回执、输入摘要和执行日志保存在系统临时目录 `fullnet-pg-oracle-oci-startup-20261228-retry`。生产 TLS、集群发布、容灾和容量仍按目标环境验收。[OCI 启动配置与回执](../operations/application-upgrade.md#kubernetes-配置升级)

## 2026-12-31 Production 配置验证

任务快照 `pg-oracle-oci-production-20261231`，使用 Docker Desktop 29.10.2 的 Linux/amd64 引擎。三个角色复用同一批隔离 Release JIT 构建，构建时 `main` 的 HEAD 为 `eab6f8f7653c3db47883f59f7593e93109b1d24a`，工作区包含并行改动。OCI 打包器使用本地缓存的 ASP.NET 11.0.0 运行时基础镜像。导入后实际核对三个角色的 OCI 摘要、根文件系统层、入口、用户和 .NET/ASP.NET Core 11.0.0 运行时。回执记录实际镜像、归档和验收脚本的摘要。

| Production 提供程序 | 首跑脚本 | 重跑脚本 | 数据库 TLS | API 和 Worker |
| --- | ---: | ---: | --- | --- |
| PostgreSQL 17.12 | 50 | 0 | VerifyFull 校验 DNS SAN，错误身份和明文均拒绝 | 六个健康检查返回 200，两个进程正常停止 |
| Oracle Free 23 | 51 | 0 | TCPS 校验证书 DN，错误身份和明文均拒绝 | 六个健康检查返回 200，两个进程正常停止 |

两库均从空库或空 PDB 用户开始，重跑后完整迁移 journal 一致。原生客户端各自确认错误证书身份和明文连接的具体拒绝原因，候选 Migrator 在同一对照配置下退出失败且未写入空库。成功迁移和宿主启动使用带密码的 Redis、本轮生成的 RSA 签名密钥及 PFX 保护的共享 Key Ring。两个数据库分别通过 `pg_stat_ssl` 和 `SYS_CONTEXT('USERENV','NETWORK_PROTOCOL')` 确认加密传输。

本地候选编号 `20261231115826`，两份 `*.verification.json` 与聚合 `candidate-evidence.json` 保存在系统临时目录 `fullnet-oci-production-pg-oracle-20261231`。聚合校验返回 `consistent`，覆盖 `Production/PostgreSql` 和 `Production/Oracle`。本轮专用容器、网络、数据卷及测试镜像标签均已回收。回执的范围为本地隔离 Production 配置验证。跨物理宿主切换和 Oracle Data Guard 继续暂缓。
