-- 扩展授权备份任务目录，执行凭据仍由部署端提供。
ALTER TABLE fn_platform_backup_task DROP CONSTRAINT CK_fn_platform_backup_task_DatabaseProvider;
ALTER TABLE fn_platform_backup_task ADD CONSTRAINT CK_fn_platform_backup_task_DatabaseProvider CHECK (DatabaseProvider IN ('sql_server','mysql','postgresql','oracle','all'));
INSERT INTO fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT '01954f00-0001-7000-8000-000000000001'::uuid, 'sql-server-full', 'SQL Server 全库备份', '由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'sql_server', 1, 10, CURRENT_TIMESTAMP
WHERE NOT EXISTS (SELECT 1 FROM fn_platform_backup_task WHERE TaskKey = 'sql-server-full');
INSERT INTO fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT '01954f00-0001-7000-8000-000000000002'::uuid, 'mysql-full', 'MySQL 全库备份', '由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'mysql', 1, 20, CURRENT_TIMESTAMP
WHERE NOT EXISTS (SELECT 1 FROM fn_platform_backup_task WHERE TaskKey = 'mysql-full');
INSERT INTO fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT '01954f00-0001-7000-8000-000000000003'::uuid, 'postgresql-full', 'PostgreSQL 全库备份', '由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'postgresql', 1, 30, CURRENT_TIMESTAMP
WHERE NOT EXISTS (SELECT 1 FROM fn_platform_backup_task WHERE TaskKey = 'postgresql-full');
INSERT INTO fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT '01954f00-0001-7000-8000-000000000004'::uuid, 'oracle-full', 'Oracle 全库备份', '由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'oracle', 1, 40, CURRENT_TIMESTAMP
WHERE NOT EXISTS (SELECT 1 FROM fn_platform_backup_task WHERE TaskKey = 'oracle-full');
