-- 439：新增实物订单、仓库地址治理和包裹。只创建独立结构，不改写数字订单。
-- SQL Server 逐对象探测，以便中途失败后补齐表、索引和说明。
IF OBJECT_ID(N'dbo.fn_mall_warehouse', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_warehouse (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    Code nvarchar(24) NOT NULL,
    RegionCode nvarchar(24) NOT NULL,
    OperatorId uniqueidentifier NOT NULL,
    CONSTRAINT PK_fn_mall_warehouse PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_warehouse_TenantId_ProductCode_Code UNIQUE (TenantId, ProductCode, Code)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_warehouse') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实物仓库及其配送和经办范围', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_warehouse';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_warehouse') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_warehouse'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_warehouse', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_warehouse') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_warehouse'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_warehouse', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_warehouse') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_warehouse'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_warehouse', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_warehouse') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_warehouse'), N'Code', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'租户产品内的仓库编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_warehouse', @level2type=N'COLUMN', @level2name=N'Code';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_warehouse') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_warehouse'), N'RegionCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'允许配送的稳定地区编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_warehouse', @level2type=N'COLUMN', @level2name=N'RegionCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_warehouse') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_warehouse'), N'OperatorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可访问该仓收件信息的有效成员', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_warehouse', @level2type=N'COLUMN', @level2name=N'OperatorId';

IF OBJECT_ID(N'dbo.fn_mall_physical_sku', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_physical_sku (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    Title nvarchar(100) NOT NULL,
    Price bigint NOT NULL,
    Capacity int NOT NULL,
    Reserved int NOT NULL,
    Sold int NOT NULL,
    MaxQuantity int NOT NULL,
    IsListed int NOT NULL,
    Version int NOT NULL,
    Damaged int NOT NULL,
    CONSTRAINT PK_fn_mall_physical_sku PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_physical_sku_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT CK_fn_mall_physical_sku_Stock CHECK (Capacity >= 0 AND Reserved >= 0 AND Sold >= 0 AND Damaged >= 0 AND Reserved + Sold + Damaged <= Capacity),
    CONSTRAINT CK_fn_mall_physical_sku_Pricing CHECK (Price > 0 AND MaxQuantity BETWEEN 1 AND 20)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实物规格及原仓库存', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'规格上架请求的幂等标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'WarehouseId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实物规格所属仓库', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'WarehouseId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Title', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'商品显示标题', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Title';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Price', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'当前单件兑换积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Price';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Capacity', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可供应件数上限', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Capacity';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Reserved', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待发或待结算的预占件数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Reserved';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Sold', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已出库件数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Sold';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'MaxQuantity', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'单个账号同款订单限购件数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'MaxQuantity';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'IsListed', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'是否允许新下单', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'IsListed';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'报价版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_sku'), N'Damaged', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'损坏隔离不可兑换件数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_sku', @level2type=N'COLUMN', @level2name=N'Damaged';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_mall_physical_sku') AND name = N'IX_fn_mall_physical_sku_TenantId_ProductCode_Id')
    CREATE INDEX IX_fn_mall_physical_sku_TenantId_ProductCode_Id ON fn_mall_physical_sku (TenantId, ProductCode, Id);

IF OBJECT_ID(N'dbo.fn_mall_physical_order', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_physical_order (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    SkuId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    ProgramId uniqueidentifier NOT NULL,
    AdmissionVersion int NOT NULL,
    Version int NOT NULL,
    Quantity int NOT NULL,
    UnitPrice bigint NOT NULL,
    EvidenceId uniqueidentifier NOT NULL,
    Status nvarchar(24) NOT NULL,
    SlotId uniqueidentifier NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    FulfillmentVersion bigint NOT NULL,
    CONSTRAINT PK_fn_mall_physical_order PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_SkuId_SlotId UNIQUE (TenantId, SkuId, SlotId),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_EvidenceId UNIQUE (TenantId, EvidenceId),
    CONSTRAINT CK_fn_mall_physical_order_Quantity CHECK (Quantity BETWEEN 1 AND 20 AND UnitPrice > 0)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'多件实物订单的成交快照与扣分依据', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'UserId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'订单本人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'UserId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'客户端原订单请求标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'SkuId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已确认的实物规格', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'SkuId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'WarehouseId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原仓库标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'WarehouseId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'ProgramId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原积分计划', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'ProgramId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'AdmissionVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'订单受理时的产品准入版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'AdmissionVersion';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'Version', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原报价版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'Version';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'Quantity', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原成交件数', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'Quantity';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'UnitPrice', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原成交单件积分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'UnitPrice';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'EvidenceId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'确认扣分的本地履约承诺凭证', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'EvidenceId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'订单的预占、扣分或关闭状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'SlotId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'限购占位，关闭且无需履约后使用原订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'SlotId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'下单时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_order') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_order'), N'FulfillmentVersion', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'串行登记出库及签收的订单版本', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_order', @level2type=N'COLUMN', @level2name=N'FulfillmentVersion';

IF OBJECT_ID(N'dbo.fn_mall_physical_unit', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_physical_unit (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    UnitNo int NOT NULL,
    Status nvarchar(24) NOT NULL,
    ShipmentId uniqueidentifier NULL,
    CONSTRAINT PK_fn_mall_physical_unit PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_physical_unit_TenantId_ProductCode_OrderId_UnitNo UNIQUE (TenantId, ProductCode, OrderId, UnitNo),
    CONSTRAINT CK_fn_mall_physical_unit_UnitNo CHECK (UnitNo BETWEEN 1 AND 20)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'按原订单件序号定位的履约明细', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_unit'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_unit'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_unit'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_unit'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原实物订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_unit'), N'UnitNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'从一开始的固定成交件序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit', @level2type=N'COLUMN', @level2name=N'UnitNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_unit'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待发或已关闭等单件履约状态', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_physical_unit'), N'ShipmentId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实际出库包裹标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_physical_unit', @level2type=N'COLUMN', @level2name=N'ShipmentId';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_mall_physical_unit') AND name = N'IX_fn_mall_physical_unit_TenantId_ShipmentId')
    CREATE INDEX IX_fn_mall_physical_unit_TenantId_ShipmentId ON fn_mall_physical_unit (TenantId, ShipmentId);

IF OBJECT_ID(N'dbo.fn_mall_address', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_address (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    Ciphertext nvarchar(3700) NOT NULL,
    RetainUntilUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_mall_address PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'绑定原订单的加密收件快照', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address'), N'Ciphertext', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'持久密钥环保护的收件密文', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address', @level2type=N'COLUMN', @level2name=N'Ciphertext';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address'), N'RetainUntilUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'收件信息的正常使用和最早清理时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address', @level2type=N'COLUMN', @level2name=N'RetainUntilUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_mall_address') AND name = N'IX_fn_mall_address_TenantId_ProductCode_RetainUntilUtc_Id')
    CREATE INDEX IX_fn_mall_address_TenantId_ProductCode_RetainUntilUtc_Id ON fn_mall_address (TenantId, ProductCode, RetainUntilUtc, Id);

IF OBJECT_ID(N'dbo.fn_mall_address_access', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_address_access (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    WarehouseId uniqueidentifier NOT NULL,
    OperatorId uniqueidentifier NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    CONSTRAINT PK_fn_mall_address_access PRIMARY KEY CLUSTERED (Id)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'收件地址读取审计，仅保留标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address_access'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address_access'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address_access'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address_access'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'被访问的原订单', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address_access'), N'WarehouseId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原订单仓库', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access', @level2type=N'COLUMN', @level2name=N'WarehouseId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address_access'), N'OperatorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'获准读取地址的经办人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access', @level2type=N'COLUMN', @level2name=N'OperatorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_address_access'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'地址访问时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_address_access', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_mall_address_access') AND name = N'IX_fn_mall_address_access_TenantId_OrderId_CreatedAtUtc')
    CREATE INDEX IX_fn_mall_address_access_TenantId_OrderId_CreatedAtUtc ON fn_mall_address_access (TenantId, OrderId, CreatedAtUtc);

IF OBJECT_ID(N'dbo.fn_mall_shipment', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_shipment (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    Carrier nvarchar(24) NOT NULL,
    TrackingNumber nvarchar(64) NOT NULL,
    CreatedById uniqueidentifier NOT NULL,
    Status nvarchar(24) NOT NULL,
    ShippedAtUtc datetimeoffset(6) NOT NULL,
    SignedAtUtc datetimeoffset(6) NULL,
    SignedById uniqueidentifier NULL,
    CONSTRAINT PK_fn_mall_shipment PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_shipment_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_shipment_TenantId_Carrier_TrackingNumber UNIQUE (TenantId, Carrier, TrackingNumber)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'对应实际出库凭证与收件确认的实物包裹', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'运营租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原实物订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'出库请求幂等标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'Carrier', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'仓库核实的物流承运人编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'Carrier';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'TrackingNumber', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'仓库核实的运单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'TrackingNumber';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'CreatedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核实出库的经办标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'CreatedById';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'已出库或已签收', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'ShippedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'登记出库时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'ShippedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'SignedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本人确认签收时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'SignedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_shipment'), N'SignedById', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'确认收货的订单本人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_shipment', @level2type=N'COLUMN', @level2name=N'SignedById';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_mall_shipment') AND name = N'IX_fn_mall_shipment_TenantId_ProductCode_OrderId')
    CREATE INDEX IX_fn_mall_shipment_TenantId_ProductCode_OrderId ON fn_mall_shipment (TenantId, ProductCode, OrderId);

IF OBJECT_ID(N'dbo.fn_mall_after_sale', N'U') IS NULL
BEGIN
CREATE TABLE fn_mall_after_sale (
    Id uniqueidentifier NOT NULL,
    TenantId uniqueidentifier NOT NULL,
    ProductCode nvarchar(48) NOT NULL,
    OrderId uniqueidentifier NOT NULL,
    RequestId uniqueidentifier NOT NULL,
    UnitNo int NOT NULL,
    ApplicantId uniqueidentifier NOT NULL,
    Kind nvarchar(24) NOT NULL,
    Status nvarchar(24) NOT NULL,
    SlotId uniqueidentifier NOT NULL,
    CreatedAtUtc datetimeoffset(6) NOT NULL,
    Disposition nvarchar(24) NULL,
    ReceiptRef nvarchar(64) NULL,
    OperatorId uniqueidentifier NULL,
    ReviewedAtUtc datetimeoffset(6) NULL,
    CONSTRAINT PK_fn_mall_after_sale PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UX_fn_mall_after_sale_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_after_sale_TenantId_OrderId_UnitNo_SlotId UNIQUE (TenantId, OrderId, UnitNo, SlotId),
    CONSTRAINT CK_fn_mall_after_sale_UnitNo CHECK (UnitNo BETWEEN 1 AND 20)
);
END;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = 0 AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实物逐件拦截或退货验收及退分原件', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'Id', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'应用生成的逻辑主键', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'Id';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'TenantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'所属租户标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'TenantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'ProductCode', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'可信产品稳定编码', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'ProductCode';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'OrderId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'实物订单标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'OrderId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'RequestId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'本人售后请求幂等标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'RequestId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'UnitNo', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原成交件序号', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'UnitNo';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'ApplicantId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'订单本人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'ApplicantId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'Kind', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'取消未发件或已出库退货', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'Kind';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'Status', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'待核实、驳回、已核准或已退分', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'Status';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'SlotId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'用于阻止同件并行售后的排他占位', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'SlotId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'CreatedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'售后申请时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'CreatedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'Disposition', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'拦截成功、可售、损坏或拒绝', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'Disposition';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'ReceiptRef', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'经办核对的仓库、承运或质检凭证标识', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'ReceiptRef';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'OperatorId', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'原仓库独立核查经办人', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'OperatorId';
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE major_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.fn_mall_after_sale'), N'ReviewedAtUtc', 'ColumnId') AND name = N'MS_Description')
    EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'核查时间（UTC）', @level0type=N'SCHEMA', @level0name=N'dbo', @level1type=N'TABLE', @level1name=N'fn_mall_after_sale', @level2type=N'COLUMN', @level2name=N'ReviewedAtUtc';
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_mall_after_sale') AND name = N'IX_fn_mall_after_sale_TenantId_ProductCode_OrderId')
    CREATE INDEX IX_fn_mall_after_sale_TenantId_ProductCode_OrderId ON fn_mall_after_sale (TenantId, ProductCode, OrderId);
