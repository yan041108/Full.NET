# PostgreSQL 与 Oracle 存量升级和应用回退

任务快照 `pg-oracle-existing-upgrade-20261231`，从 `main@98662e8afa134a4df94f510d969398302425065f` 开始。Docker Desktop 29.10.2 的 Linux/amd64 引擎分别为 PostgreSQL 17.12 和 Oracle Free 23 创建独占网络、数据库和 Redis。三角色使用 ASP.NET 11.0.0 运行时，以 Testing 配置运行两批已有 Release JIT 构建。旧版来自 2026-12-28 的两库启动验收批次，新版来自 2026-12-31 的 OCI Production 验收批次，覆盖至迁移 430。两库使用相同的旧版和新版构建摘要。

| 提供程序 | 旧库迁移记录 | 中断时已记账 | 续跑新增 | 再次重跑 | 中断时的 430 结构状态 |
| --- | ---: | ---: | ---: | ---: | --- |
| PostgreSQL | 7 | 49 | 1 | 0 | 事务回滚，目标表和索引均不存在 |
| Oracle | 8 | 50 | 1 | 0 | 建表已提交，索引尚未创建，断点仍为 0 |

两轮均在确定进入数据库侧暂停点后终止真实 Migrator，退出码为 137。PostgreSQL 用专用实例的事件触发器在索引 DDL 事务内暂停。Oracle 用测试表级触发器在第一条 DDL 隐式提交后暂停写入断点。等待会话退出并移除夹具后，以同一候选进程续跑。两个库均恢复目标表和索引，旧版的记账条目和摘要全部保留，最终分别有 50 和 51 条记录。

旧版、升级后新版和回退旧版三个阶段，真实 API 均登录、读取当前用户、写入一条站内信。真实 Worker 逐阶段处理对应 Outbox，累计分别为 1、2、3 条，每条处理一次，无死信或残留租约。按业务主键、标题和正文核对全部站内信。三个阶段的 API 和 Worker 均通过三个健康检查并正常停止。应用回退后，两库的 journal 与升级完成时一致。

### 账号权限

- Migrator 使用独立结构所有者。PostgreSQL 在专用 schema 迁移，预先安装 `pgcrypto`。Oracle 使用独立 PDB 用户与有限表空间配额，本次 Baseline 播种需要 `SYS.DBMS_LOCK` 的执行权限。迁移所有者均被禁止创建数据库角色。
- API 和 Worker 分别连接自己的账号，回归核对实际对象授权。两库均拒绝运行账号建表、改表、更新迁移记录、改事件流所有者和读取 OIDC 签名密钥表。Oracle 隔离库通过各运行用户的私有同义词解析已授权的对象，基线播种的系统包权限只给迁移所有者。
- PostgreSQL 的锁定查询还需要列级 UPDATE 权限。夹具为事件流锁授予 `UpdatedAtUtc` 一列，Worker 的临时状态清理使用 `CreatedAtUtc` 的列级授权。业务运行验证覆盖 Identity、Tenancy、Organization、Files、Notifications 与站内信 Outbox 路径。

两份 `*.upgrade.json` 保存在系统临时目录 `fullnet-pg-oracle-existing-upgrade-20261231`。每份记录角色目录摘要、夹具文件摘要、逐阶段消息和实际授权。Oracle 在 PostgreSQL 通过后按提供程序单独复验。测试网络、容器及其专用数据已回收。复跑方式见[应用升级手册](../operations/application-upgrade.md#postgresql-与-oracle-存量升级回归)。
