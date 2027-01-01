-- 411：课程须显式选择，旧活动保持关闭。
IF COL_LENGTH(N'dbo.fn_growth_campaign', N'LearningCourseId') IS NULL
    ALTER TABLE dbo.fn_growth_campaign ADD LearningCourseId uniqueidentifier NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'LearningCourseId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动授权的学习课程标识',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign',
        @level2type=N'COLUMN', @level2name=N'LearningCourseId';
IF COL_LENGTH(N'dbo.fn_growth_campaign', N'SampleLearning') IS NULL
    ALTER TABLE dbo.fn_growth_campaign ADD SampleLearning bigint DEFAULT 0 NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'SampleLearning', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'试算样本的学习次数',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign',
        @level2type=N'COLUMN', @level2name=N'SampleLearning';
