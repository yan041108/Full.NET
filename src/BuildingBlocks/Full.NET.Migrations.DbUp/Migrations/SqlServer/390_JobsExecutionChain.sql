-- 手动串行任务链只在执行记录保留快照，不修改既有任务定义与计划。
IF COL_LENGTH(N'dbo.fn_jobs_execution', N'ChainJson') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_execution ADD ChainJson nvarchar(2000) NULL;
END;
IF NOT EXISTS (
    SELECT 1 FROM sys.extended_properties
    WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_execution')
      AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_execution'), N'ChainJson', 'ColumnId')
      AND name = N'MS_Description'
)
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'单次串行任务链的步骤、执行标识和定义版本快照，独立执行为空',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_execution',
        @level2type=N'COLUMN', @level2name=N'ChainJson';
