# PostgreSQL 与 Oracle 的发布前数据库备份

Ubuntu 发布入口在 PostgreSQL、Oracle 的 `migrator` 和 `all --ordinary-upgrade` 中校验 `--relational-backup DIR`。`--plan` 可先离线生成。单独滚动 API 或 Worker 不运行迁移。通用 `fullnet-backup.service` 仍用于既有参考部署和独立的基础设施备份。

发布前为本次迁移生成原生数据库备份。备份只能通过受控通道传输，目标目录、归档和回执保持 root 所有且组和其他账号无权访问。逻辑归档含业务数据，按部署侧密文存储与保留策略管理。数据库角色、全局对象、对象存储和密钥材料分别保存，在联合恢复时对齐恢复点。

## 创建备份回执

将 `Relational-Backup.py`、两个 `relational-backup-*.sql`、`Verify-RelationalRelease.py` 和 `Verify-CandidateEvidence.py` 安装到发布脚本同目录。原生备份在能访问目标库与其备份介质的授权主机上执行。两个数据库均以只读探针拒绝备库。SQL 查询和回执只记录稳定库身份，凭据不进入回执。

**PostgreSQL** 使用同版本的 `psql`、`pg_dump` 和 `pg_restore`。通过受保护的 libpq 配置选择单个可写库及应用 search path。远程连接使用受信任 CA 和 `verify-full`，凭据从受保护的 passfile 读取。备份账号需要导出目标库所需的读取权限，备份账号和 Migrator 均需要 `pg_catalog.pg_control_system()` 的精确执行授权，以核对数据库系统标识。脚本在身份探测会话导出快照，`pg_dump` 导入同一快照，并使用 `pg_restore --list` 核对归档目录。

```bash
export PGSERVICE=fullnet-release-backup
export PGSERVICEFILE=/etc/fullnet/backup/pg_service.conf
export PGPASSFILE=/etc/fullnet/backup/pgpass
python3 -IB /usr/local/lib/fullnet/Relational-Backup.py create PostgreSql \
  /var/backups/fullnet-relational/release-20270101-pg
```

**Oracle** 使用 SQL*Plus 调用原生 Data Pump。为应用 schema 所有者配置授权的导出目录及读写权限和足够表空间，并授予备份账号 Flashback SCN 所需权限。备份账号和 Migrator 均需读取本 PDB 的 `SYS.V_$PDBS`。登录文件包含一行 SQL*Plus 登录描述符，推荐使用指向唯一可写 PDB 的 TCPS Wallet 别名 `/@FULLNET_BACKUP`。脚本在同一会话读取 PDB GUID 和 schema 身份、设置 Flashback SCN 并等待 Data Pump 无错误完成。执行机需能按 Oracle `DIRECTORY` 的绝对路径读取中转文件，可在数据库主机上生成归档后再转移。完成归档复制后仅移除本轮随机命名的中转转储。

```bash
python3 -IB /usr/local/lib/fullnet/Relational-Backup.py create Oracle \
  /var/backups/fullnet-relational/release-20270101-oracle \
  --oracle-directory FULLNET_RELEASE_EXPORT --oracle-login-file /etc/fullnet/backup/oracle-login
```

上级目录需预先建立并由 root 独享，目标子目录由命令独占创建。成功时生成 `backup.json` 及对应的 `database.dump` 或 `database.dmp`。失败的部分目录不会签发成功回执，复跑使用新的目录。发布备份由操作者按照发布窗口和演练恢复点选择。

## 发布校验

发布机使用 .NET 11 构建 `eng/deploy/relational-backup/Full.NET.RelationalBackup.Probe.csproj` 的 Linux 自包含程序，将其安装为 `fullnet-relational-backup-probe` 并加入发布 PATH。程序使用实际连接字符串及库驱动，发布机需能访问迁移连接指向的地址并具备该连接配置所需的 CA 或钱包。Kubernetes 发布身份需能读取本命名空间内 Helm 已渲染的 Migrator 数据库 Secret。连接串只通过进程标准输入交给探针。

```bash
sudo /usr/local/lib/fullnet/Release-Application.sh "$CANDIDATE_CHART" all --ordinary-upgrade \
  --relational-evidence /var/lib/fullnet/release-plans/relational-evidence \
  --relational-backup /var/backups/fullnet-relational/release-20270101-pg
```

门禁先核对数据库类型、归档文件与原始回执摘要，再用渲染出的 Secret 查询实际迁移目标。PostgreSQL 比对系统标识、数据库及 schema 的名称和 OID，Oracle 比对数据库唯一名称、PDB 名称和 GUID 及 schema 身份。缺失的文件、损坏的归档、不可探测的数据库或不一致的库身份会阻断 Helm 更新。成功发布回执的 `relationalBackup` 记录目标指纹、归档摘要、备份回执摘要和备份完成时间。

## 隔离联合恢复

在独立环境按[联合恢复顺序](application-recovery.md#联合恢复顺序)处理原生归档、对象和 Data Protection 材料。退款对账聚焦演练使用两库原生逻辑归档、独立源与恢复 MinIO、加密密钥环及受控渠道。已确认的备份点由旧对象和待对账退款共同锚定。从备份点到故障前最后一笔可信业务确认测量 RPO，从停止源应用到恢复端完成业务回执对账测量 RTO。演练需核对原对象字节与权限、备份点后的对象缺失、凭据解密、原退款编号及唯一资金事实。演练的秒数和数据范围应与目标环境的验收结论分别记录。
