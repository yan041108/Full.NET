-- 432：推广观察期结算投递记录。
IF OBJECT_ID(N'dbo.fn_growth_referral_dispatch', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_dispatch (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    RequestedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_growth_referral_dispatch PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND name = N'IX_fn_growth_referral_observation_TenantId_ProductCode__08960085')
    CREATE INDEX IX_fn_growth_referral_observation_TenantId_ProductCode__08960085 ON fn_growth_referral_observation (TenantId, ProductCode, VerifiedAtUtc, Id);
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_dispatch') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广观察期结算投递记录', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_dispatch';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_dispatch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_dispatch'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识，也是投递去重键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_dispatch', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_dispatch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_dispatch'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_dispatch', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_dispatch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_dispatch'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_dispatch', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_dispatch') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_dispatch'), N'RequestedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'结算事件进入 Outbox 的时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_dispatch', @level2type=N'COLUMN', @level2name=N'RequestedAtUtc';
