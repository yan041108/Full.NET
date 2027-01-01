-- 410：工单与原件清单由增长模块同事务写入，不复制账号、参与者和钱包资料。
IF OBJECT_ID(N'dbo.fn_growth_merge_case', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_merge_case (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    AnchorId uniqueidentifier NOT NULL,
    ClaimCount int NOT NULL,
    Status nvarchar(24) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    ReviewerId uniqueidentifier NULL,
    ReviewedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_growth_merge_case PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_merge_case_TenantId_ProductCode_AnchorId_ClaimCount UNIQUE (TenantId, ProductCode, AnchorId, ClaimCount)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次激活归并冲突核查工单', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'AnchorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原件集合中按应用顺序最小的奖励标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'AnchorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'ClaimCount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'建单时的原件数量', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'ClaimCount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待核查、保留原账、待账务核查或已被新单替代', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'建单时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'ReviewerId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立核查人员标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'ReviewerId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_merge_case'), N'ReviewedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'人工核查时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_merge_case', @level2type=N'COLUMN', @level2name=N'ReviewedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_merge_case') AND name = N'IX_fn_growth_merge_case_TenantId_ProductCode_Status_Id')
    CREATE INDEX IX_fn_growth_merge_case_TenantId_ProductCode_Status_Id ON fn_growth_merge_case (TenantId, ProductCode, Status, Id);

IF OBJECT_ID(N'dbo.fn_growth_case_item', N'U') IS NULL
BEGIN
CREATE TABLE fn_growth_case_item (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    CaseId uniqueidentifier NOT NULL,
    RewardId uniqueidentifier NOT NULL,
    CONSTRAINT PK_fn_growth_case_item PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_growth_case_item_TenantId_ProductCode_CaseId_RewardId UNIQUE (TenantId, ProductCode, CaseId, RewardId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_case_item') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'归并核查工单的原件清单', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_case_item';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_case_item') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_case_item'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_case_item', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_case_item') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_case_item'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_case_item', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_case_item') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_case_item'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_case_item', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_case_item') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_case_item'), N'CaseId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'归并核查工单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_case_item', @level2type=N'COLUMN', @level2name=N'CaseId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_growth_case_item') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_growth_case_item'), N'RewardId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次激活奖励原件标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_growth_case_item', @level2type=N'COLUMN', @level2name=N'RewardId';
