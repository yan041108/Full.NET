-- 420：已打开读物每个订单仅受理一次申诉，由其他人员裁决。
IF OBJECT_ID(N'dbo.fn_mall_appeal', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_appeal (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    Reason nvarchar(240) NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    ReviewerId uniqueidentifier NULL,
    Outcome nvarchar(16) NULL,
    ReviewNote nvarchar(240) NULL,
    ReviewedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_mall_appeal PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_appeal_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已打开数字读物售后申请与独立裁决', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申诉及批准退分凭证标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原兑换订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申诉人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'Reason', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本人申诉说明', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'Reason';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'申请时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'ReviewerId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实际裁决人员标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'ReviewerId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'Outcome', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'裁决结论', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'Outcome';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'ReviewNote', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'向本人展示的裁决依据', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'ReviewNote';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_appeal') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_appeal'), N'ReviewedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'裁决时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_appeal', @level2type=N'COLUMN', @level2name=N'ReviewedAtUtc';
