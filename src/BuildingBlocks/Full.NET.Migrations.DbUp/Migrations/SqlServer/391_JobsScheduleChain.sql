-- 定时串行任务链仅保存任务顺序，不改动既有计划。
IF COL_LENGTH(N'dbo.fn_jobs_schedule', N'SuccessorIdsJson') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_schedule ADD SuccessorIdsJson nvarchar(2000) NULL;
END;
IF NOT EXISTS (
    SELECT 1 FROM sys.extended_properties
    WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_schedule')
      AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_schedule'), N'SuccessorIdsJson', 'ColumnId')
      AND name = N'MS_Description'
)
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'定时串行任务链的后继定义标识数组，按执行顺序保存，独立计划为空',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_schedule',
        @level2type=N'COLUMN', @level2name=N'SuccessorIdsJson';
