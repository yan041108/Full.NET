-- 421：原单重投按序号去重，保留处置前核对的双侧状态。
IF OBJECT_ID(N'dbo.fn_mall_recovery', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_recovery (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    AttemptNo int NOT NULL,
    ActorId uniqueidentifier NOT NULL,
    OrderStatus nvarchar(24) NOT NULL,
    PointsStatus nvarchar(24) NOT NULL,
    Reason nvarchar(240) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_mall_recovery PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_recovery_TenantId_ProductCode_OrderId_AttemptNo UNIQUE (TenantId, ProductCode, OrderId, AttemptNo)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'数字商城原单重投处置记录', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'重投记录标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原兑换订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'AttemptNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原单重投序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'AttemptNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'ActorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实际操作人员标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'ActorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'OrderStatus', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置时的商城状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'OrderStatus';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'PointsStatus', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'处置前核对的积分状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'PointsStatus';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'Reason', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'重投核查依据', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'Reason';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_recovery') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_recovery'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'重投受理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_recovery', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
