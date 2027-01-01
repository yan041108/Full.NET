-- 416：数字兑换原单、批次分摊和结算证据。升级前账本没有冻结积分。
IF OBJECT_ID(N'dbo.fn_points_hold', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_hold (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    Amount bigint NOT NULL,
    Status nvarchar(24) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_hold PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_hold_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'按商城订单唯一的积分冻结与结算状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分所属计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'个人钱包所属账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原商城订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'Amount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'订单冻结积分总额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'Amount';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'冻结受理与最终处置状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF OBJECT_ID(N'dbo.fn_points_allocation', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_allocation (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    HoldId uniqueidentifier NOT NULL,
    BatchId uniqueidentifier NOT NULL,
    Amount bigint NOT NULL,
    CONSTRAINT PK_fn_points_allocation PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_allocation_TenantId_HoldId_BatchId UNIQUE (TenantId, HoldId, BatchId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_allocation') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'冻结时按原奖励批次确定的积分分摊', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_allocation';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_allocation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_allocation'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_allocation', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_allocation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_allocation'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_allocation', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_allocation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_allocation'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_allocation', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_allocation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_allocation'), N'HoldId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原冻结标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_allocation', @level2type=N'COLUMN', @level2name=N'HoldId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_allocation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_allocation'), N'BatchId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原奖励批次标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_allocation', @level2type=N'COLUMN', @level2name=N'BatchId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_allocation') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_allocation'), N'Amount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'该批次被占用的积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_allocation', @level2type=N'COLUMN', @level2name=N'Amount';
IF OBJECT_ID(N'dbo.fn_points_proof', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_proof (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    HoldId uniqueidentifier NOT NULL,
    EvidenceId uniqueidentifier NOT NULL,
    Kind nvarchar(24) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_proof PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_proof_TenantId_ProductCode_EvidenceId UNIQUE (TenantId, ProductCode, EvidenceId),
    CONSTRAINT UX_fn_points_proof_TenantId_HoldId_Kind UNIQUE (TenantId, HoldId, Kind)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分结算与售后使用的唯一业务凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_proof'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_proof'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_proof'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_proof'), N'HoldId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原冻结标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof', @level2type=N'COLUMN', @level2name=N'HoldId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_proof'), N'EvidenceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'履约结论或独立售后单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof', @level2type=N'COLUMN', @level2name=N'EvidenceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_proof'), N'Kind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'确认、释放或退分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof', @level2type=N'COLUMN', @level2name=N'Kind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_proof') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_proof'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_proof', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF COL_LENGTH(N'dbo.fn_points_account', N'Frozen') IS NULL
    ALTER TABLE dbo.fn_points_account ADD Frozen bigint DEFAULT 0 NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_account') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_account'), N'Frozen', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'未结订单冻结积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_account', @level2type=N'COLUMN', @level2name=N'Frozen';
IF COL_LENGTH(N'dbo.fn_points_ledger', N'FrozenDelta') IS NULL
    ALTER TABLE dbo.fn_points_ledger ADD FrozenDelta bigint DEFAULT 0 NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'FrozenDelta', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'冻结积分变动量', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'FrozenDelta';
IF COL_LENGTH(N'dbo.fn_points_ledger', N'ExpiredAmount') IS NULL
    ALTER TABLE dbo.fn_points_ledger ADD ExpiredAmount bigint DEFAULT 0 NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_ledger') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_ledger'), N'ExpiredAmount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本次处置计入过期的积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_ledger', @level2type=N'COLUMN', @level2name=N'ExpiredAmount';
