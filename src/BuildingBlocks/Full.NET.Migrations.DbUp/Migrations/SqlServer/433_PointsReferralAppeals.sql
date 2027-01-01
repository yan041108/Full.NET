-- 433：推广申诉专户及补差回执。
IF OBJECT_ID(N'dbo.fn_points_referral_appeal_fund', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_referral_appeal_fund (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    CampaignId uniqueidentifier NOT NULL,
    BudgetLimit bigint NOT NULL,
    Issued bigint NOT NULL,
    UpdatedById uniqueidentifier NOT NULL,
    UpdatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_referral_appeal_fund PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_referral_appeal_fund_TenantId_ProductCode__f47cb83c UNIQUE (TenantId, ProductCode, ProgramId, CampaignId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广申诉独立补差预算专户', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'专户主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'CampaignId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广活动版本标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'CampaignId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'BudgetLimit', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'补差专户总额度', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'BudgetLimit';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'Issued', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'从专户累计发放积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'Issued';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'UpdatedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'最近一次提高额度的经办账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'UpdatedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal_fund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal_fund'), N'UpdatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'额度更新时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal_fund', @level2type=N'COLUMN', @level2name=N'UpdatedAtUtc';
IF OBJECT_ID(N'dbo.fn_points_referral_appeal', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_referral_appeal (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    BindingId uniqueidentifier NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    CampaignId uniqueidentifier NOT NULL,
    InviterEntitled int NOT NULL,
    RecipientEntitled int NOT NULL,
    InviterPoints int NOT NULL,
    RecipientPoints int NOT NULL,
    Status nvarchar(24) NOT NULL,
    DecidedAtUtc datetimeoffset(6) NOT NULL,
    PaidAtUtc datetimeoffset(6) NULL,
    RetryAfterUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_points_referral_appeal PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_referral_appeal_TenantId_ProductCode_BindingId UNIQUE (TenantId, ProductCode, BindingId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广申诉补差账务回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Growth 原申诉标识，也是发放去重键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'BindingId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'BindingId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'CampaignId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广活动版本标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'CampaignId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'InviterEntitled', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'裁决后推广人累计应得积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'InviterEntitled';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'RecipientEntitled', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'裁决后新人累计应得活动积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'RecipientEntitled';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'InviterPoints', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人补差额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'InviterPoints';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'RecipientPoints', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人活动补差额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'RecipientPoints';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'补差待补足或已完成状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'DecidedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立申诉裁决时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'DecidedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'PaidAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'补差核销时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'PaidAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_appeal'), N'RetryAfterUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'失败的补差工单下次可扫描时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_appeal', @level2type=N'COLUMN', @level2name=N'RetryAfterUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND name = N'IX_fn_points_referral_appeal_TenantId_ProductCode_Statu_35dd133a')
    CREATE INDEX IX_fn_points_referral_appeal_TenantId_ProductCode_Statu_35dd133a ON fn_points_referral_appeal (TenantId, ProductCode, Status, DecidedAtUtc, Id);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_referral_appeal') AND name = N'IX_fn_points_referral_appeal_TenantId_ProductCode_Progr_c351a05f')
    CREATE INDEX IX_fn_points_referral_appeal_TenantId_ProductCode_Progr_c351a05f ON fn_points_referral_appeal (TenantId, ProductCode, ProgramId, CampaignId, Status);
