-- 计划说明只用于后台识别和检索，已有计划保持为空。
IF COL_LENGTH(N'dbo.fn_jobs_schedule', N'Description') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_schedule ADD Description nvarchar(500) NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_schedule')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_schedule'), N'Description', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'调度计划说明，最多 500 个字符',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_schedule',
        @level2type=N'COLUMN', @level2name=N'Description';
