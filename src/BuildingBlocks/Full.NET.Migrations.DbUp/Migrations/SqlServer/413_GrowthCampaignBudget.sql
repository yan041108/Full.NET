-- 413：未审批过独立额度的旧活动按零额度处理，已有预占仍可复核。
IF COL_LENGTH(N'dbo.fn_growth_campaign', N'BudgetLimit') IS NULL
    ALTER TABLE dbo.fn_growth_campaign ADD BudgetLimit bigint DEFAULT 0 NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign')
    AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'BudgetLimit', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立复核的活动积分上限',
        @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign',
        @level2type=N'COLUMN', @level2name=N'BudgetLimit';
