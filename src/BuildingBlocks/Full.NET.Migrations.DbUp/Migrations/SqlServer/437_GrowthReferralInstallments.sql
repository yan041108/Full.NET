-- 437：推广分次核验进度与不可变原件。
IF OBJECT_ID(N'dbo.fn_growth_referral_progress', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_progress (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ThroughUtc datetimeoffset(6) NOT NULL,
    InviterTarget int NOT NULL,
    RecipientTarget int NOT NULL,
    CONSTRAINT PK_fn_growth_referral_progress PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_progress') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品推广核验的水位和累计投递进度', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_progress';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_progress') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_progress'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_progress', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_progress') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_progress'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_progress', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_progress') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_progress'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_progress', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_progress') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_progress'), N'ThroughUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已核对的可信收件水位（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_progress', @level2type=N'COLUMN', @level2name=N'ThroughUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_progress') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_progress'), N'InviterTarget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人已投递累计候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_progress', @level2type=N'COLUMN', @level2name=N'InviterTarget';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_progress') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_progress'), N'RecipientTarget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人已投递累计候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_progress', @level2type=N'COLUMN', @level2name=N'RecipientTarget';
IF OBJECT_ID(N'dbo.fn_growth_referral_installment', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_installment (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    BindingId uniqueidentifier NOT NULL,
    InviterTarget int NOT NULL,
    RecipientTarget int NOT NULL,
    ThroughUtc datetimeoffset(6) NOT NULL,
    VerifiedAtUtc datetimeoffset(6) NOT NULL,
    EvidenceJson nvarchar(4000) NOT NULL,
    CONSTRAINT PK_fn_growth_referral_installment PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定的分次核验不可变原件', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'BindingId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'BindingId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'InviterTarget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人累计候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'InviterTarget';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'RecipientTarget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人累计候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'RecipientTarget';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'ThroughUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品事实收件水位（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'ThroughUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'VerifiedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本次分段核验时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'VerifiedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_installment'), N'EvidenceJson', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本批核验采用的稳定原件与水位', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_installment', @level2type=N'COLUMN', @level2name=N'EvidenceJson';
