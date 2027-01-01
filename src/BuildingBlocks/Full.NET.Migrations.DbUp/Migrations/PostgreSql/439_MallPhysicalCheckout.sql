-- 439：新增实物订单、仓库地址治理和包裹。只创建独立结构，不改写数字订单。
-- 使用当前提供程序的 UUID 与时间类型，重跑时只补齐独立对象。
CREATE TABLE IF NOT EXISTS fn_mall_warehouse (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    Code varchar(24) NOT NULL,
    RegionCode varchar(24) NOT NULL,
    OperatorId uuid NOT NULL,
    CONSTRAINT PK_fn_mall_warehouse PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_warehouse_TenantId_ProductCode_Code UNIQUE (TenantId, ProductCode, Code)
);
COMMENT ON TABLE fn_mall_warehouse IS '实物仓库及其配送和经办范围';
COMMENT ON COLUMN fn_mall_warehouse.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_warehouse.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_warehouse.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_warehouse.Code IS '租户产品内的仓库编码';
COMMENT ON COLUMN fn_mall_warehouse.RegionCode IS '允许配送的稳定地区编码';
COMMENT ON COLUMN fn_mall_warehouse.OperatorId IS '可访问该仓收件信息的有效成员';

CREATE TABLE IF NOT EXISTS fn_mall_physical_sku (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    RequestId uuid NOT NULL,
    WarehouseId uuid NOT NULL,
    Title varchar(100) NOT NULL,
    Price bigint NOT NULL,
    Capacity int NOT NULL,
    Reserved int NOT NULL,
    Sold int NOT NULL,
    MaxQuantity int NOT NULL,
    IsListed int NOT NULL,
    Version int NOT NULL,
    Damaged int NOT NULL,
    CONSTRAINT PK_fn_mall_physical_sku PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_physical_sku_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT CK_fn_mall_physical_sku_Stock CHECK (Capacity >= 0 AND Reserved >= 0 AND Sold >= 0 AND Damaged >= 0 AND Reserved + Sold + Damaged <= Capacity),
    CONSTRAINT CK_fn_mall_physical_sku_Pricing CHECK (Price > 0 AND MaxQuantity BETWEEN 1 AND 20)
);
COMMENT ON TABLE fn_mall_physical_sku IS '实物规格及原仓库存';
COMMENT ON COLUMN fn_mall_physical_sku.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_physical_sku.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_physical_sku.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_physical_sku.RequestId IS '规格上架请求的幂等标识';
COMMENT ON COLUMN fn_mall_physical_sku.WarehouseId IS '实物规格所属仓库';
COMMENT ON COLUMN fn_mall_physical_sku.Title IS '商品显示标题';
COMMENT ON COLUMN fn_mall_physical_sku.Price IS '当前单件兑换积分';
COMMENT ON COLUMN fn_mall_physical_sku.Capacity IS '可供应件数上限';
COMMENT ON COLUMN fn_mall_physical_sku.Reserved IS '待发或待结算的预占件数';
COMMENT ON COLUMN fn_mall_physical_sku.Sold IS '已出库件数';
COMMENT ON COLUMN fn_mall_physical_sku.MaxQuantity IS '单个账号同款订单限购件数';
COMMENT ON COLUMN fn_mall_physical_sku.IsListed IS '是否允许新下单';
COMMENT ON COLUMN fn_mall_physical_sku.Version IS '报价版本';
COMMENT ON COLUMN fn_mall_physical_sku.Damaged IS '损坏隔离不可兑换件数';
CREATE INDEX IF NOT EXISTS IX_fn_mall_physical_sku_TenantId_ProductCode_Id ON fn_mall_physical_sku (TenantId, ProductCode, Id);

CREATE TABLE IF NOT EXISTS fn_mall_physical_order (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    UserId uuid NOT NULL,
    RequestId uuid NOT NULL,
    SkuId uuid NOT NULL,
    WarehouseId uuid NOT NULL,
    ProgramId uuid NOT NULL,
    AdmissionVersion int NOT NULL,
    Version int NOT NULL,
    Quantity int NOT NULL,
    UnitPrice bigint NOT NULL,
    EvidenceId uuid NOT NULL,
    Status varchar(24) NOT NULL,
    SlotId uuid NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    FulfillmentVersion bigint NOT NULL,
    CONSTRAINT PK_fn_mall_physical_order PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_SkuId_SlotId UNIQUE (TenantId, SkuId, SlotId),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_EvidenceId UNIQUE (TenantId, EvidenceId),
    CONSTRAINT CK_fn_mall_physical_order_Quantity CHECK (Quantity BETWEEN 1 AND 20 AND UnitPrice > 0)
);
COMMENT ON TABLE fn_mall_physical_order IS '多件实物订单的成交快照与扣分依据';
COMMENT ON COLUMN fn_mall_physical_order.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_physical_order.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_physical_order.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_physical_order.UserId IS '订单本人';
COMMENT ON COLUMN fn_mall_physical_order.RequestId IS '客户端原订单请求标识';
COMMENT ON COLUMN fn_mall_physical_order.SkuId IS '已确认的实物规格';
COMMENT ON COLUMN fn_mall_physical_order.WarehouseId IS '原仓库标识';
COMMENT ON COLUMN fn_mall_physical_order.ProgramId IS '原积分计划';
COMMENT ON COLUMN fn_mall_physical_order.AdmissionVersion IS '订单受理时的产品准入版本';
COMMENT ON COLUMN fn_mall_physical_order.Version IS '原报价版本';
COMMENT ON COLUMN fn_mall_physical_order.Quantity IS '原成交件数';
COMMENT ON COLUMN fn_mall_physical_order.UnitPrice IS '原成交单件积分';
COMMENT ON COLUMN fn_mall_physical_order.EvidenceId IS '确认扣分的本地履约承诺凭证';
COMMENT ON COLUMN fn_mall_physical_order.Status IS '订单的预占、扣分或关闭状态';
COMMENT ON COLUMN fn_mall_physical_order.SlotId IS '限购占位，关闭且无需履约后使用原订单标识';
COMMENT ON COLUMN fn_mall_physical_order.CreatedAtUtc IS '下单时间（UTC）';
COMMENT ON COLUMN fn_mall_physical_order.FulfillmentVersion IS '串行登记出库及签收的订单版本';

CREATE TABLE IF NOT EXISTS fn_mall_physical_unit (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    OrderId uuid NOT NULL,
    UnitNo int NOT NULL,
    Status varchar(24) NOT NULL,
    ShipmentId uuid NULL,
    CONSTRAINT PK_fn_mall_physical_unit PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_physical_unit_TenantId_ProductCode_OrderId_UnitNo UNIQUE (TenantId, ProductCode, OrderId, UnitNo),
    CONSTRAINT CK_fn_mall_physical_unit_UnitNo CHECK (UnitNo BETWEEN 1 AND 20)
);
COMMENT ON TABLE fn_mall_physical_unit IS '按原订单件序号定位的履约明细';
COMMENT ON COLUMN fn_mall_physical_unit.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_physical_unit.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_physical_unit.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_physical_unit.OrderId IS '原实物订单标识';
COMMENT ON COLUMN fn_mall_physical_unit.UnitNo IS '从一开始的固定成交件序号';
COMMENT ON COLUMN fn_mall_physical_unit.Status IS '待发或已关闭等单件履约状态';
COMMENT ON COLUMN fn_mall_physical_unit.ShipmentId IS '实际出库包裹标识';
CREATE INDEX IF NOT EXISTS IX_fn_mall_physical_unit_TenantId_ShipmentId ON fn_mall_physical_unit (TenantId, ShipmentId);

CREATE TABLE IF NOT EXISTS fn_mall_address (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    Ciphertext varchar(3700) NOT NULL,
    RetainUntilUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_mall_address PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_mall_address IS '绑定原订单的加密收件快照';
COMMENT ON COLUMN fn_mall_address.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_address.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_address.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_address.Ciphertext IS '持久密钥环保护的收件密文';
COMMENT ON COLUMN fn_mall_address.RetainUntilUtc IS '收件信息的正常使用和最早清理时间（UTC）';
CREATE INDEX IF NOT EXISTS IX_fn_mall_address_TenantId_ProductCode_RetainUntilUtc_Id ON fn_mall_address (TenantId, ProductCode, RetainUntilUtc, Id);

CREATE TABLE IF NOT EXISTS fn_mall_address_access (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    OrderId uuid NOT NULL,
    WarehouseId uuid NOT NULL,
    OperatorId uuid NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_mall_address_access PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_mall_address_access IS '收件地址读取审计，仅保留标识';
COMMENT ON COLUMN fn_mall_address_access.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_address_access.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_address_access.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_address_access.OrderId IS '被访问的原订单';
COMMENT ON COLUMN fn_mall_address_access.WarehouseId IS '原订单仓库';
COMMENT ON COLUMN fn_mall_address_access.OperatorId IS '获准读取地址的经办人';
COMMENT ON COLUMN fn_mall_address_access.CreatedAtUtc IS '地址访问时间（UTC）';
CREATE INDEX IF NOT EXISTS IX_fn_mall_address_access_TenantId_OrderId_CreatedAtUtc ON fn_mall_address_access (TenantId, OrderId, CreatedAtUtc);

CREATE TABLE IF NOT EXISTS fn_mall_shipment (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    OrderId uuid NOT NULL,
    RequestId uuid NOT NULL,
    Carrier varchar(24) NOT NULL,
    TrackingNumber varchar(64) NOT NULL,
    CreatedById uuid NOT NULL,
    Status varchar(24) NOT NULL,
    ShippedAtUtc timestamptz(6) NOT NULL,
    SignedAtUtc timestamptz(6) NULL,
    SignedById uuid NULL,
    CONSTRAINT PK_fn_mall_shipment PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_shipment_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_shipment_TenantId_Carrier_TrackingNumber UNIQUE (TenantId, Carrier, TrackingNumber)
);
COMMENT ON TABLE fn_mall_shipment IS '对应实际出库凭证与收件确认的实物包裹';
COMMENT ON COLUMN fn_mall_shipment.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_shipment.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_shipment.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_shipment.OrderId IS '原实物订单标识';
COMMENT ON COLUMN fn_mall_shipment.RequestId IS '出库请求幂等标识';
COMMENT ON COLUMN fn_mall_shipment.Carrier IS '仓库核实的物流承运人编码';
COMMENT ON COLUMN fn_mall_shipment.TrackingNumber IS '仓库核实的运单标识';
COMMENT ON COLUMN fn_mall_shipment.CreatedById IS '核实出库的经办标识';
COMMENT ON COLUMN fn_mall_shipment.Status IS '已出库或已签收';
COMMENT ON COLUMN fn_mall_shipment.ShippedAtUtc IS '登记出库时间（UTC）';
COMMENT ON COLUMN fn_mall_shipment.SignedAtUtc IS '本人确认签收时间（UTC）';
COMMENT ON COLUMN fn_mall_shipment.SignedById IS '确认收货的订单本人';
CREATE INDEX IF NOT EXISTS IX_fn_mall_shipment_TenantId_ProductCode_OrderId ON fn_mall_shipment (TenantId, ProductCode, OrderId);

CREATE TABLE IF NOT EXISTS fn_mall_after_sale (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    OrderId uuid NOT NULL,
    RequestId uuid NOT NULL,
    UnitNo int NOT NULL,
    ApplicantId uuid NOT NULL,
    Kind varchar(24) NOT NULL,
    Status varchar(24) NOT NULL,
    SlotId uuid NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    Disposition varchar(24) NULL,
    ReceiptRef varchar(64) NULL,
    OperatorId uuid NULL,
    ReviewedAtUtc timestamptz(6) NULL,
    CONSTRAINT PK_fn_mall_after_sale PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_after_sale_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_after_sale_TenantId_OrderId_UnitNo_SlotId UNIQUE (TenantId, OrderId, UnitNo, SlotId),
    CONSTRAINT CK_fn_mall_after_sale_UnitNo CHECK (UnitNo BETWEEN 1 AND 20)
);
COMMENT ON TABLE fn_mall_after_sale IS '实物逐件拦截或退货验收及退分原件';
COMMENT ON COLUMN fn_mall_after_sale.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_after_sale.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_mall_after_sale.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_after_sale.OrderId IS '实物订单标识';
COMMENT ON COLUMN fn_mall_after_sale.RequestId IS '本人售后请求幂等标识';
COMMENT ON COLUMN fn_mall_after_sale.UnitNo IS '原成交件序号';
COMMENT ON COLUMN fn_mall_after_sale.ApplicantId IS '订单本人';
COMMENT ON COLUMN fn_mall_after_sale.Kind IS '取消未发件或已出库退货';
COMMENT ON COLUMN fn_mall_after_sale.Status IS '待核实、驳回、已核准或已退分';
COMMENT ON COLUMN fn_mall_after_sale.SlotId IS '用于阻止同件并行售后的排他占位';
COMMENT ON COLUMN fn_mall_after_sale.CreatedAtUtc IS '售后申请时间（UTC）';
COMMENT ON COLUMN fn_mall_after_sale.Disposition IS '拦截成功、可售、损坏或拒绝';
COMMENT ON COLUMN fn_mall_after_sale.ReceiptRef IS '经办核对的仓库、承运或质检凭证标识';
COMMENT ON COLUMN fn_mall_after_sale.OperatorId IS '原仓库独立核查经办人';
COMMENT ON COLUMN fn_mall_after_sale.ReviewedAtUtc IS '核查时间（UTC）';
CREATE INDEX IF NOT EXISTS IX_fn_mall_after_sale_TenantId_ProductCode_OrderId ON fn_mall_after_sale (TenantId, ProductCode, OrderId);
