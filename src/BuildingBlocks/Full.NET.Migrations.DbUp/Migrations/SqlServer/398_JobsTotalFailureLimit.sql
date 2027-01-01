-- 累计失败阈值供终态更新原子判断，既有计划默认不限制。
IF COL_LENGTH(N'dbo.fn_jobs_schedule', N'TotalFailureLimit') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_schedule ADD TotalFailureLimit int NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_schedule')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_schedule'), N'TotalFailureLimit', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'累计失败暂停阈值，空值不限制',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_schedule',
        @level2type=N'COLUMN', @level2name=N'TotalFailureLimit';
