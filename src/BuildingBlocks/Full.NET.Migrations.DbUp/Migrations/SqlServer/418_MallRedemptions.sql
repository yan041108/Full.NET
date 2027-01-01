-- 418：单件数字读物目录、限购占位与可查证的阅读权益。
IF OBJECT_ID(N'dbo.fn_mall_sku', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_sku (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    CreatedById uniqueidentifier NOT NULL,
    Category nvarchar(48) NOT NULL,
    Title nvarchar(100) NOT NULL,
    BodyText nvarchar(900) NOT NULL,
    Price bigint NOT NULL,
    Capacity bigint NOT NULL,
    Reserved bigint NOT NULL,
    Sold bigint NOT NULL,
    IsListed int NOT NULL,
    Version int NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_mall_sku PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_sku_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'数字读物商品与库存计数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'上架幂等键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'CreatedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'上架人员标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'CreatedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Category', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'商品类目', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Category';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Title', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'读物标题', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Title';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'BodyText', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'不可变的付费纯文本正文', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'BodyText';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Price', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'单份所需积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Price';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Capacity', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'累计可供应份数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Capacity';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Reserved', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已预占份数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Reserved';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Sold', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已核销份数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Sold';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'IsListed', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'是否允许新增兑换', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'IsListed';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'报价版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_sku'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'上架时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_sku', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF OBJECT_ID(N'dbo.fn_mall_redemption', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_redemption (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    UserId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    SkuId uniqueidentifier NOT NULL,
    SlotId uniqueidentifier NOT NULL,
    Version int NOT NULL,
    AdmissionVersion int NOT NULL,
    Price bigint NOT NULL,
    Status nvarchar(24) NOT NULL,
    EvidenceId uniqueidentifier NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_mall_redemption PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_redemption_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_redemption_TenantId_SkuId_SlotId UNIQUE (TenantId, SkuId, SlotId),
    CONSTRAINT UX_fn_mall_redemption_TenantId_EvidenceId UNIQUE (TenantId, EvidenceId)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'单件数字订单及阅读权益交付凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'订单原积分计划标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'兑换人账号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'客户端建单幂等键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'SkuId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'数字读物规格标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'SkuId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'SlotId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'限购占位，拒绝后改用原订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'SlotId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'下单时的报价版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'Price', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'下单确认积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'Price';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'订单及阅读权限状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'EvidenceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本地阅读权益唯一交付凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'EvidenceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_redemption') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_redemption'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'预占时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_redemption', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
