-- 周期派发和 Worker 领取沿用任务定义的并发限制，空值由原并行开关决定。
IF COL_LENGTH(N'dbo.fn_jobs_definition', N'MaxConcurrentExecutions') IS NULL
    ALTER TABLE dbo.fn_jobs_definition ADD MaxConcurrentExecutions int NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_definition')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_definition'), N'MaxConcurrentExecutions', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'并发上限，空值沿用并行开关',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_definition',
        @level2type=N'COLUMN', @level2name=N'MaxConcurrentExecutions';
