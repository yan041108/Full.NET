-- 431：推广预占双边结算原始回执。
IF OBJECT_ID(N'dbo.fn_points_referral_settlement', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_referral_settlement (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    Qualified int NOT NULL,
    InviterIssued bigint NOT NULL,
    RecipientIssued bigint NOT NULL,
    InviterGrantId uniqueidentifier NULL,
    RecipientGrantId uniqueidentifier NULL,
    VerifiedAtUtc datetimeoffset(6) NOT NULL,
    SettledAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_referral_settlement PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广预占双边结算原始回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识，也是结算去重键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'Qualified', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核验是否满足活动奖励条件', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'Qualified';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'InviterIssued', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人实际发放积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'InviterIssued';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'RecipientIssued', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人实际发放活动积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'RecipientIssued';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'InviterGrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人发放单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'InviterGrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'RecipientGrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人活动发放单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'RecipientGrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'VerifiedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原观察核验封存时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'VerifiedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_settlement') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_settlement'), N'SettledAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分结算完成时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_settlement', @level2type=N'COLUMN', @level2name=N'SettledAtUtc';
