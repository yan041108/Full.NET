-- 430：按原归属封存观察结果，并按可信水位扫描可封存的预占申请。
IF OBJECT_ID(N'dbo.fn_growth_referral_observation', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_observation (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    Qualified int NOT NULL,
    MilestoneFlags int NOT NULL,
    ActiveDays int NOT NULL,
    InviterPoints int NOT NULL,
    RecipientPoints int NOT NULL,
    EvidenceJson nvarchar(4000) NOT NULL,
    VerifiedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_growth_referral_observation PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_referral_commitment') AND name = N'IX_fn_growth_referral_commitment_TenantId_ProductCode_A_bce372f9')
    CREATE INDEX IX_fn_growth_referral_commitment_TenantId_ProductCode_A_bce372f9 ON fn_growth_referral_commitment (TenantId, ProductCode, AdmissionVersion, HoldUntilUtc, Id);
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广观察期不可变核验结果', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识，也是核验去重键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'Qualified', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'必需里程碑是否齐备', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'Qualified';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'MilestoneFlags', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'去重后的核验里程碑位图', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'MilestoneFlags';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'ActiveDays', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'观察窗口内不同 UTC 活跃日数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'ActiveDays';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'InviterPoints', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'InviterPoints';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'RecipientPoints', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人活动候选积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'RecipientPoints';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'EvidenceJson', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'入选产品原件标识、种类、发生及收件时间快照', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'EvidenceJson';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_observation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_observation'), N'VerifiedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'观察期核验封存时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_observation', @level2type=N'COLUMN', @level2name=N'VerifiedAtUtc';
