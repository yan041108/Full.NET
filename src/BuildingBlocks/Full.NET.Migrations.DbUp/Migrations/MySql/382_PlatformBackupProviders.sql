-- 扩展授权备份任务目录，执行凭据仍由部署端提供。
ALTER TABLE fn_platform_backup_task DROP CHECK CK_fn_platform_backup_task_DatabaseProvider,
    ADD CONSTRAINT CK_fn_platform_backup_task_DatabaseProvider CHECK (DatabaseProvider IN ('sql_server','mysql','postgresql','oracle','all'));
INSERT INTO fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT UUID_TO_BIN('01954f00-0001-7000-8000-000000000003', 0), 'postgresql-full', 'PostgreSQL 全库备份', '由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'postgresql', 1, 30, UTC_TIMESTAMP(6)
WHERE NOT EXISTS (SELECT 1 FROM fn_platform_backup_task WHERE TaskKey = 'postgresql-full');
INSERT INTO fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT UUID_TO_BIN('01954f00-0001-7000-8000-000000000004', 0), 'oracle-full', 'Oracle 全库备份', '由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'oracle', 1, 40, UTC_TIMESTAMP(6)
WHERE NOT EXISTS (SELECT 1 FROM fn_platform_backup_task WHERE TaskKey = 'oracle-full');
