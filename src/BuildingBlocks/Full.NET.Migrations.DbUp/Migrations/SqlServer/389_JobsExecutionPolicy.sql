-- 任务定义的可选执行策略。保留既有任务的 Worker 默认行为，所有列均可为空。
IF COL_LENGTH(N'dbo.fn_jobs_definition', N'RetryCount') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_definition ADD RetryCount int NULL;
END;
IF NOT EXISTS (
    SELECT 1 FROM sys.extended_properties
    WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_definition')
      AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_definition'), N'RetryCount', 'ColumnId')
      AND name = N'MS_Description'
)
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'失败后最多重试次数（0–9），空值沿用 Worker 策略',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_definition',
        @level2type=N'COLUMN', @level2name=N'RetryCount';

IF COL_LENGTH(N'dbo.fn_jobs_definition', N'RetryDelaySeconds') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_definition ADD RetryDelaySeconds int NULL;
END;
IF NOT EXISTS (
    SELECT 1 FROM sys.extended_properties
    WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_definition')
      AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_definition'), N'RetryDelaySeconds', 'ColumnId')
      AND name = N'MS_Description'
)
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次重试基础间隔秒数（1–86400），空值沿用 Worker 策略',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_definition',
        @level2type=N'COLUMN', @level2name=N'RetryDelaySeconds';

IF COL_LENGTH(N'dbo.fn_jobs_definition', N'ExecutionTimeoutSeconds') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_definition ADD ExecutionTimeoutSeconds int NULL;
END;
IF NOT EXISTS (
    SELECT 1 FROM sys.extended_properties
    WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_definition')
      AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_definition'), N'ExecutionTimeoutSeconds', 'ColumnId')
      AND name = N'MS_Description'
)
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每次执行超时秒数（1–86400），空值不加任务级时限',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_definition',
        @level2type=N'COLUMN', @level2name=N'ExecutionTimeoutSeconds';
