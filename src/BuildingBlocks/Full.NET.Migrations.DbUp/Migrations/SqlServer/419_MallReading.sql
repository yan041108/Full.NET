-- 419：同一订单只能首次打开或撤销一次。
IF OBJECT_ID(N'dbo.fn_mall_reading', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_reading (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    Decision nvarchar(24) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_mall_reading PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_reading_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'数字读物使用与未读撤销凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_reading'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_reading'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_reading'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_reading'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原兑换订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_reading'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'兑换人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_reading'), N'Decision', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'首次打开或未读撤销的互斥结论', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading', @level2type=N'COLUMN', @level2name=N'Decision';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_reading') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_reading'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'阅读或撤销时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_reading', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
