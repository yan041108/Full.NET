-- 调度策略、尝试明细和重跑回执。既有计划不设置上限。
IF COL_LENGTH(N'dbo.fn_jobs_schedule', N'SchedulePolicyJson') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_schedule ADD SchedulePolicyJson nvarchar(1000) NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_schedule')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_schedule'), N'SchedulePolicyJson', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'计划执行策略，空值继承任务定义',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_schedule',
        @level2type=N'COLUMN', @level2name=N'SchedulePolicyJson';
IF COL_LENGTH(N'dbo.fn_jobs_schedule', N'FailureLimit') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_schedule ADD FailureLimit int NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_schedule')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_schedule'), N'FailureLimit', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'连续失败暂停阈值，空值不限制',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_schedule',
        @level2type=N'COLUMN', @level2name=N'FailureLimit';
IF COL_LENGTH(N'dbo.fn_jobs_schedule', N'FailureStreak') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_schedule ADD FailureStreak int NOT NULL CONSTRAINT DF_fn_jobs_schedule_FailureStreak DEFAULT 0;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_schedule')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_schedule'), N'FailureStreak', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'按整轮终态累计的连续失败次数',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_schedule',
        @level2type=N'COLUMN', @level2name=N'FailureStreak';
IF COL_LENGTH(N'dbo.fn_jobs_schedule', N'StartupGeneration') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_schedule ADD StartupGeneration int NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_schedule')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_schedule'), N'StartupGeneration', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已消费的集群启动代次，空值不参与启动调度',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_schedule',
        @level2type=N'COLUMN', @level2name=N'StartupGeneration';
IF COL_LENGTH(N'dbo.fn_jobs_execution', N'RunOptionsJson') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_execution ADD RunOptionsJson nvarchar(max) NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_execution')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_execution'), N'RunOptionsJson', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'派发时冻结的首步参数和重试覆盖',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_execution',
        @level2type=N'COLUMN', @level2name=N'RunOptionsJson';
IF COL_LENGTH(N'dbo.fn_jobs_execution', N'AttemptLogJson') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_execution ADD AttemptLogJson nvarchar(max) NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_execution')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_execution'), N'AttemptLogJson', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已落账的尝试时间、结果和脱敏错误码',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_execution',
        @level2type=N'COLUMN', @level2name=N'AttemptLogJson';
IF COL_LENGTH(N'dbo.fn_jobs_execution', N'RestartExecutionId') IS NULL
BEGIN
    ALTER TABLE dbo.fn_jobs_execution ADD RestartExecutionId uniqueidentifier NULL;
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_jobs_execution')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_jobs_execution'), N'RestartExecutionId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'从该中止点手动重跑的新执行标识',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_jobs_execution',
        @level2type=N'COLUMN', @level2name=N'RestartExecutionId';
