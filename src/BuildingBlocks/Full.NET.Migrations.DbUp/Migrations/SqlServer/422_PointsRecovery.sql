-- 422：追偿变动与积分流水共享主键，原批次和冻结单共同定位分摊。
IF OBJECT_ID(N'dbo.fn_points_recovery', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_recovery (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    BatchId uniqueidentifier NOT NULL,
    HoldId uniqueidentifier NOT NULL,
    ReversalId uniqueidentifier NOT NULL,
    OffsetBatchId uniqueidentifier NULL,
    ProofId uniqueidentifier NULL,
    DebtDelta bigint NOT NULL,
    OffsetDelta bigint NOT NULL,
    CONSTRAINT PK_fn_points_recovery PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_recovery') AND name = N'IX_fn_points_recovery_TenantId_ProductCode_ProgramId_UserId')
    CREATE INDEX IX_fn_points_recovery_TenantId_ProductCode_ProgramId_UserId ON fn_points_recovery (TenantId, ProductCode, ProgramId, UserId);
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分分摊追偿与抵扣返还流水', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'关联流水标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'钱包所属会员标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'BatchId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'被冲正的奖励批次标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'BatchId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'HoldId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原消费冻结单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'HoldId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'ReversalId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'独立复核通过的冲正申请标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'ReversalId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'OffsetBatchId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'抵扣或返还对应的后续奖励批次标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'OffsetBatchId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'ProofId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核销或返还对应的退分凭证标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'ProofId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'DebtDelta', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待追偿变动分值', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'DebtDelta';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_recovery'), N'OffsetDelta', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已抵扣未返还变动分值', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_recovery', @level2type=N'COLUMN', @level2name=N'OffsetDelta';
