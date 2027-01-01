-- 438：推广预算分次核销回执。
IF OBJECT_ID(N'dbo.fn_points_referral_installment', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_referral_installment (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    BindingId uniqueidentifier NOT NULL,
    InviterTarget int NOT NULL,
    RecipientTarget int NOT NULL,
    InviterPaid bigint NOT NULL,
    RecipientPaid bigint NOT NULL,
    InviterGrantId uniqueidentifier NULL,
    RecipientGrantId uniqueidentifier NULL,
    VerifiedAtUtc datetimeoffset(6) NOT NULL,
    PaidAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_referral_installment PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广原预占的分次核销回执', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原分段核验标识，也是核销去重键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'BindingId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'BindingId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'InviterTarget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人原核验累计候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'InviterTarget';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'RecipientTarget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人原核验累计候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'RecipientTarget';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'InviterPaid', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本次推广人实际补发毛额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'InviterPaid';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'RecipientPaid', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本次新人实际补发毛额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'RecipientPaid';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'InviterGrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人发放单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'InviterGrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'RecipientGrantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人发放单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'RecipientGrantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'VerifiedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原分段核验时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'VerifiedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_installment'), N'PaidAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本次核销完成时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_installment', @level2type=N'COLUMN', @level2name=N'PaidAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_referral_installment') AND name = N'IX_fn_points_referral_installment_TenantId_ProductCode__c637e8de')
    CREATE INDEX IX_fn_points_referral_installment_TenantId_ProductCode__c637e8de ON fn_points_referral_installment (TenantId, ProductCode, ProgramId, BindingId);
