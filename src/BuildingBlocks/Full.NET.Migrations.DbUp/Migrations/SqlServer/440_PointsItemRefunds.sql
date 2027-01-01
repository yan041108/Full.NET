-- 440：追加实物原扣分的固定件数、逐件退款回执及原批次退分明细。
-- SQL Server 逐对象探测，以便中途失败后补齐表、索引和说明。
IF OBJECT_ID(N'dbo.fn_points_hold_units', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_hold_units (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    Quantity int NOT NULL,
    CONSTRAINT PK_fn_points_hold_units PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT CK_fn_points_hold_units_Quantity CHECK (Quantity BETWEEN 1 AND 20)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold_units') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实物整单扣分时固定的等价件数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold_units';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold_units') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold_units'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold_units', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold_units') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold_units'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold_units', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold_units') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold_units'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold_units', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_hold_units') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_hold_units'), N'Quantity', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'成交总额等分的固定件数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_hold_units', @level2type=N'COLUMN', @level2name=N'Quantity';

IF OBJECT_ID(N'dbo.fn_points_item_refund', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_item_refund (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    HoldId uniqueidentifier NOT NULL,
    UnitNo int NOT NULL,
    EvidenceId uniqueidentifier NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_points_item_refund PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_item_refund_TenantId_HoldId_UnitNo UNIQUE (TenantId, HoldId, UnitNo),
    CONSTRAINT UX_fn_points_item_refund_TenantId_ProductCode_EvidenceId UNIQUE (TenantId, ProductCode, EvidenceId),
    CONSTRAINT CK_fn_points_item_refund_UnitNo CHECK (UnitNo BETWEEN 1 AND 20)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原消费逐件退款的排他凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_item_refund'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_item_refund'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_item_refund'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_item_refund'), N'HoldId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原积分冻结单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund', @level2type=N'COLUMN', @level2name=N'HoldId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_item_refund'), N'UnitNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'自一开始的成交件序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund', @level2type=N'COLUMN', @level2name=N'UnitNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_item_refund'), N'EvidenceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'商城已确认的独立售后原件', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund', @level2type=N'COLUMN', @level2name=N'EvidenceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_item_refund') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_item_refund'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'完成退款时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_item_refund', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';

IF OBJECT_ID(N'dbo.fn_points_refund_part', N'U') IS NULL
BEGIN
CREATE TABLE fn_points_refund_part (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    RefundId uniqueidentifier NOT NULL,
    HoldId uniqueidentifier NOT NULL,
    BatchId uniqueidentifier NOT NULL,
    Amount bigint NOT NULL,
    CONSTRAINT PK_fn_points_refund_part PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_points_refund_part_TenantId_RefundId_BatchId UNIQUE (TenantId, RefundId, BatchId),
    CONSTRAINT CK_fn_points_refund_part_Amount CHECK (Amount > 0)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'逐件退款占用原扣分批次的份额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_refund_part'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_refund_part'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_refund_part'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_refund_part'), N'RefundId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'积分逐件退款回执标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part', @level2type=N'COLUMN', @level2name=N'RefundId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_refund_part'), N'HoldId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原冻结单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part', @level2type=N'COLUMN', @level2name=N'HoldId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_refund_part'), N'BatchId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'最初扣分的积分批次标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part', @level2type=N'COLUMN', @level2name=N'BatchId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_points_refund_part'), N'Amount', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本件占用原扣分批次的积分份额', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_points_refund_part', @level2type=N'COLUMN', @level2name=N'Amount';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND name = N'IX_fn_points_refund_part_TenantId_ProductCode_HoldId_BatchId')
    CREATE INDEX IX_fn_points_refund_part_TenantId_ProductCode_HoldId_BatchId ON fn_points_refund_part (TenantId, ProductCode, HoldId, BatchId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_points_refund_part') AND name = N'IX_fn_points_refund_part_TenantId_ProductCode_BatchId_HoldId')
    CREATE INDEX IX_fn_points_refund_part_TenantId_ProductCode_BatchId_HoldId ON fn_points_refund_part (TenantId, ProductCode, BatchId, HoldId);
