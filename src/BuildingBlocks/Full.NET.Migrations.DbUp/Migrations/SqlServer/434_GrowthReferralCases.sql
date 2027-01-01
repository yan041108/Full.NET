-- 434：推广灰名单复核及申诉裁决。
IF OBJECT_ID(N'dbo.fn_growth_referral_review', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_review (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    Status nvarchar(24) NOT NULL,
    FlaggedById uniqueidentifier NULL,
    Reason nvarchar(240) NULL,
    FlaggedAtUtc datetimeoffset(6) NULL,
    ReviewerId uniqueidentifier NULL,
    Note nvarchar(240) NULL,
    ReviewedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_referral_review PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广结算灰名单复核记录', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识，也是结算与灰名单竞争键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'灰名单复核或自动结算状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'FlaggedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登记灰名单的经办账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'FlaggedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'Reason', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'内部风控登记原因', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'Reason';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'FlaggedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'灰名单登记时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'FlaggedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'ReviewerId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立风控审核人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'ReviewerId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'Note', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'风控裁决依据', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'Note';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_review') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_review'), N'ReviewedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'风控裁决时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_review', @level2type=N'COLUMN', @level2name=N'ReviewedAtUtc';
IF OBJECT_ID(N'dbo.fn_growth_referral_appeal', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_referral_appeal (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    BindingId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    Reason nvarchar(240) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    Status nvarchar(24) NOT NULL,
    ReviewerId uniqueidentifier NULL,
    Note nvarchar(240) NULL,
    ReviewedAtUtc datetimeoffset(6) NULL,
    InviterEntitled int NOT NULL,
    RecipientEntitled int NOT NULL,
    EvidenceJson nvarchar(4000) NULL,
    CONSTRAINT PK_fn_growth_referral_appeal PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_referral_appeal_TenantId_ProductCode_BindingId UNIQUE (TenantId, ProductCode, BindingId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广绑定的申诉与补差裁决', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申诉主键，也是补差原单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'BindingId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'BindingId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'发起申诉的原受益账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'Reason', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申请人说明', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'Reason';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申诉受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申诉审批状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'ReviewerId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立申诉审核人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'ReviewerId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'Note', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'向申请人披露的裁决依据', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'Note';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'ReviewedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申诉裁决时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'ReviewedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'InviterEntitled', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'裁决后推广人累计应得积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'InviterEntitled';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'RecipientEntitled', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'裁决后新人累计应得活动积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'RecipientEntitled';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_referral_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_referral_appeal'), N'EvidenceJson', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'裁决采用的可信补差证据及完整性水位', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_referral_appeal', @level2type=N'COLUMN', @level2name=N'EvidenceJson';
