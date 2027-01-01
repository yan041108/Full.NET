-- 426：积分侧独立记录双边预算预占及释放结果。
IF OBJECT_ID(N'dbo.fn_points_referral_commitment', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_referral_commitment (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    CampaignId uniqueidentifier NOT NULL,
    InviterId uniqueidentifier NOT NULL,
    RecipientId uniqueidentifier NOT NULL,
    InviterParticipantId uniqueidentifier NOT NULL,
    AdmissionVersion int NOT NULL,
    ActivityDay int NOT NULL,
    HoldUntilUtc datetimeoffset(6) NOT NULL,
    InviterPoints bigint NOT NULL,
    RecipientPoints bigint NOT NULL,
    InviterBudget bigint NOT NULL,
    RecipientBudget bigint NOT NULL,
    Status nvarchar(16) NOT NULL,
    ReleasedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_points_referral_commitment PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND name = N'IX_fn_points_referral_commitment_TenantId_ProductCode_CampaignId')
    CREATE INDEX IX_fn_points_referral_commitment_TenantId_ProductCode_CampaignId ON fn_points_referral_commitment (TenantId, ProductCode, CampaignId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND name = N'IX_fn_points_referral_commitment_TenantId_ProductCode_I_abb7c201')
    CREATE INDEX IX_fn_points_referral_commitment_TenantId_ProductCode_I_abb7c201 ON fn_points_referral_commitment (TenantId, ProductCode, InviterParticipantId, ActivityDay);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND name = N'IX_fn_points_referral_commitment_TenantId_ProductCode_S_6f1d1631')
    CREATE INDEX IX_fn_points_referral_commitment_TenantId_ProductCode_S_6f1d1631 ON fn_points_referral_commitment (TenantId, ProductCode, Status, HoldUntilUtc);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND name = N'IX_fn_points_referral_commitment_TenantId_ProductCode_P_f03633e5')
    CREATE INDEX IX_fn_points_referral_commitment_TenantId_ProductCode_P_f03633e5 ON fn_points_referral_commitment (TenantId, ProductCode, ProgramId, Status);
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Points 推广双边预算预占结果', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原推广绑定标识，也是预占去重键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'CampaignId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广活动不可变版本标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'CampaignId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'InviterId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人账号标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'InviterId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'RecipientId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'新人账号标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'RecipientId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'InviterParticipantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'推广人产品参与者标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'InviterParticipantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'绑定时的准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'ActivityDay', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'绑定所在的 UTC 活动日', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'ActivityDay';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'HoldUntilUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'预占终止时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'HoldUntilUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'InviterPoints', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'单次推广人预占积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'InviterPoints';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'RecipientPoints', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'单次新人活动预占积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'RecipientPoints';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'InviterBudget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动推广人预算上限', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'InviterBudget';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'RecipientBudget', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'活动新人预算上限', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'RecipientBudget';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'预算受理或释放状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_referral_commitment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_referral_commitment'), N'ReleasedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实际释放时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_referral_commitment', @level2type=N'COLUMN', @level2name=N'ReleasedAtUtc';
