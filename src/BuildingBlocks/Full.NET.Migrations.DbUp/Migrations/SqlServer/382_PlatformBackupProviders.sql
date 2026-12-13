-- 扩展授权备份任务目录，执行凭据仍由部署端提供。
ALTER TABLE dbo.fn_platform_backup_task DROP CONSTRAINT CK_fn_platform_backup_task_DatabaseProvider;
ALTER TABLE dbo.fn_platform_backup_task ADD CONSTRAINT CK_fn_platform_backup_task_DatabaseProvider CHECK (DatabaseProvider IN ('sql_server','mysql','postgresql','oracle','all'));
INSERT INTO dbo.fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT '01954f00-0001-7000-8000-000000000003', 'postgresql-full', N'PostgreSQL 全库备份', N'由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'postgresql', 1, 30, SYSDATETIMEOFFSET()
WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_platform_backup_task WHERE TaskKey = 'postgresql-full');
INSERT INTO dbo.fn_platform_backup_task (Id, TaskKey, DisplayName, Description, DatabaseProvider, IsEnabled, SortOrder, CreatedAtUtc)
SELECT '01954f00-0001-7000-8000-000000000004', 'oracle-full', N'Oracle 全库备份', N'由授权备份执行器在受控凭据与对象存储前置条件下执行。', 'oracle', 1, 40, SYSDATETIMEOFFSET()
WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_platform_backup_task WHERE TaskKey = 'oracle-full');
