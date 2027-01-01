-- 415：每日任务可限定产品地域并共享互斥名额，旧活动保留原独立计奖方式。
IF OBJECT_ID(N'dbo.fn_growth_daily_slot', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_daily_slot (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    ActivityDate int NOT NULL,
    Kind nvarchar(24) NOT NULL,
    SourceId uniqueidentifier NOT NULL,
    RuleVersion int NOT NULL,
    CONSTRAINT PK_fn_growth_daily_slot PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_daily_slot_TenantId_ProductCode_UserId_ActivityDate UNIQUE (TenantId, ProductCode, UserId, ActivityDate)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日任务互斥组名额与原始凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'互斥名额标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'参与账号标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'ActivityDate', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'固定时区的活动日', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'ActivityDate';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'Kind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'取得名额的任务类型', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'Kind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'SourceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'取得名额的业务凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'SourceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_daily_slot') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_daily_slot'), N'RuleVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'取得名额的活动版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_daily_slot', @level2type=N'COLUMN', @level2name=N'RuleVersion';
IF COL_LENGTH(N'dbo.fn_growth_campaign', N'RegionCode') IS NULL
    ALTER TABLE dbo.fn_growth_campaign ADD RegionCode nvarchar(16) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'RegionCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动授权的产品地域编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'RegionCode';
IF COL_LENGTH(N'dbo.fn_growth_campaign', N'StackingMode') IS NULL
    ALTER TABLE dbo.fn_growth_campaign ADD StackingMode nvarchar(24) DEFAULT 'Independent' NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_campaign') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_campaign'), N'StackingMode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'每日任务互斥组规则', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_campaign', @level2type=N'COLUMN', @level2name=N'StackingMode';
