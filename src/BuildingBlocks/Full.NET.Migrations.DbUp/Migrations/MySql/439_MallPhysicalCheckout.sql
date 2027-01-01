-- 439：新增实物订单、仓库地址治理和包裹。只创建独立结构，不改写数字订单。
-- 使用当前提供程序的 UUID 与时间类型，重跑时只补齐独立对象。
CREATE TABLE IF NOT EXISTS fn_mall_warehouse (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    Code varchar(24) NOT NULL COMMENT '租户产品内的仓库编码',
    RegionCode varchar(24) NOT NULL COMMENT '允许配送的稳定地区编码',
    OperatorId binary(16) NOT NULL COMMENT '可访问该仓收件信息的有效成员',
    CONSTRAINT PK_fn_mall_warehouse PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_warehouse_TenantId_ProductCode_Code UNIQUE (TenantId, ProductCode, Code)
) COMMENT='实物仓库及其配送和经办范围' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_mall_physical_sku (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    RequestId binary(16) NOT NULL COMMENT '规格上架请求的幂等标识',
    WarehouseId binary(16) NOT NULL COMMENT '实物规格所属仓库',
    Title varchar(100) NOT NULL COMMENT '商品显示标题',
    Price bigint NOT NULL COMMENT '当前单件兑换积分',
    Capacity int NOT NULL COMMENT '可供应件数上限',
    Reserved int NOT NULL COMMENT '待发或待结算的预占件数',
    Sold int NOT NULL COMMENT '已出库件数',
    MaxQuantity int NOT NULL COMMENT '单个账号同款订单限购件数',
    IsListed int NOT NULL COMMENT '是否允许新下单',
    Version int NOT NULL COMMENT '报价版本',
    Damaged int NOT NULL COMMENT '损坏隔离不可兑换件数',
    CONSTRAINT PK_fn_mall_physical_sku PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_physical_sku_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT CK_fn_mall_physical_sku_Stock CHECK (Capacity >= 0 AND Reserved >= 0 AND Sold >= 0 AND Damaged >= 0 AND Reserved + Sold + Damaged <= Capacity),
    CONSTRAINT CK_fn_mall_physical_sku_Pricing CHECK (Price > 0 AND MaxQuantity BETWEEN 1 AND 20),
    INDEX IX_fn_mall_physical_sku_TenantId_ProductCode_Id (TenantId, ProductCode, Id)
) COMMENT='实物规格及原仓库存' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_mall_physical_order (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    UserId binary(16) NOT NULL COMMENT '订单本人',
    RequestId binary(16) NOT NULL COMMENT '客户端原订单请求标识',
    SkuId binary(16) NOT NULL COMMENT '已确认的实物规格',
    WarehouseId binary(16) NOT NULL COMMENT '原仓库标识',
    ProgramId binary(16) NOT NULL COMMENT '原积分计划',
    AdmissionVersion int NOT NULL COMMENT '订单受理时的产品准入版本',
    Version int NOT NULL COMMENT '原报价版本',
    Quantity int NOT NULL COMMENT '原成交件数',
    UnitPrice bigint NOT NULL COMMENT '原成交单件积分',
    EvidenceId binary(16) NOT NULL COMMENT '确认扣分的本地履约承诺凭证',
    Status varchar(24) NOT NULL COMMENT '订单的预占、扣分或关闭状态',
    SlotId binary(16) NOT NULL COMMENT '限购占位，关闭且无需履约后使用原订单标识',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '下单时间（UTC）',
    FulfillmentVersion bigint NOT NULL COMMENT '串行登记出库及签收的订单版本',
    CONSTRAINT PK_fn_mall_physical_order PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_SkuId_SlotId UNIQUE (TenantId, SkuId, SlotId),
    CONSTRAINT UX_fn_mall_physical_order_TenantId_EvidenceId UNIQUE (TenantId, EvidenceId),
    CONSTRAINT CK_fn_mall_physical_order_Quantity CHECK (Quantity BETWEEN 1 AND 20 AND UnitPrice > 0)
) COMMENT='多件实物订单的成交快照与扣分依据' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_mall_physical_unit (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    OrderId binary(16) NOT NULL COMMENT '原实物订单标识',
    UnitNo int NOT NULL COMMENT '从一开始的固定成交件序号',
    Status varchar(24) NOT NULL COMMENT '待发或已关闭等单件履约状态',
    ShipmentId binary(16) NULL COMMENT '实际出库包裹标识',
    CONSTRAINT PK_fn_mall_physical_unit PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_physical_unit_TenantId_ProductCode_OrderId_UnitNo UNIQUE (TenantId, ProductCode, OrderId, UnitNo),
    CONSTRAINT CK_fn_mall_physical_unit_UnitNo CHECK (UnitNo BETWEEN 1 AND 20),
    INDEX IX_fn_mall_physical_unit_TenantId_ShipmentId (TenantId, ShipmentId)
) COMMENT='按原订单件序号定位的履约明细' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_mall_address (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    Ciphertext varchar(3700) NOT NULL COMMENT '持久密钥环保护的收件密文',
    RetainUntilUtc datetime(6) NOT NULL COMMENT '收件信息的正常使用和最早清理时间（UTC）',
    CONSTRAINT PK_fn_mall_address PRIMARY KEY (Id),
    INDEX IX_fn_mall_address_TenantId_ProductCode_RetainUntilUtc_Id (TenantId, ProductCode, RetainUntilUtc, Id)
) COMMENT='绑定原订单的加密收件快照' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_mall_address_access (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    OrderId binary(16) NOT NULL COMMENT '被访问的原订单',
    WarehouseId binary(16) NOT NULL COMMENT '原订单仓库',
    OperatorId binary(16) NOT NULL COMMENT '获准读取地址的经办人',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '地址访问时间（UTC）',
    CONSTRAINT PK_fn_mall_address_access PRIMARY KEY (Id),
    INDEX IX_fn_mall_address_access_TenantId_OrderId_CreatedAtUtc (TenantId, OrderId, CreatedAtUtc)
) COMMENT='收件地址读取审计，仅保留标识' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_mall_shipment (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    OrderId binary(16) NOT NULL COMMENT '原实物订单标识',
    RequestId binary(16) NOT NULL COMMENT '出库请求幂等标识',
    Carrier varchar(24) NOT NULL COMMENT '仓库核实的物流承运人编码',
    TrackingNumber varchar(64) NOT NULL COMMENT '仓库核实的运单标识',
    CreatedById binary(16) NOT NULL COMMENT '核实出库的经办标识',
    Status varchar(24) NOT NULL COMMENT '已出库或已签收',
    ShippedAtUtc datetime(6) NOT NULL COMMENT '登记出库时间（UTC）',
    SignedAtUtc datetime(6) NULL COMMENT '本人确认签收时间（UTC）',
    SignedById binary(16) NULL COMMENT '确认收货的订单本人',
    CONSTRAINT PK_fn_mall_shipment PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_shipment_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_shipment_TenantId_Carrier_TrackingNumber UNIQUE (TenantId, Carrier, TrackingNumber),
    INDEX IX_fn_mall_shipment_TenantId_ProductCode_OrderId (TenantId, ProductCode, OrderId)
) COMMENT='对应实际出库凭证与收件确认的实物包裹' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_mall_after_sale (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    OrderId binary(16) NOT NULL COMMENT '实物订单标识',
    RequestId binary(16) NOT NULL COMMENT '本人售后请求幂等标识',
    UnitNo int NOT NULL COMMENT '原成交件序号',
    ApplicantId binary(16) NOT NULL COMMENT '订单本人',
    Kind varchar(24) NOT NULL COMMENT '取消未发件或已出库退货',
    Status varchar(24) NOT NULL COMMENT '待核实、驳回、已核准或已退分',
    SlotId binary(16) NOT NULL COMMENT '用于阻止同件并行售后的排他占位',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '售后申请时间（UTC）',
    Disposition varchar(24) NULL COMMENT '拦截成功、可售、损坏或拒绝',
    ReceiptRef varchar(64) NULL COMMENT '经办核对的仓库、承运或质检凭证标识',
    OperatorId binary(16) NULL COMMENT '原仓库独立核查经办人',
    ReviewedAtUtc datetime(6) NULL COMMENT '核查时间（UTC）',
    CONSTRAINT PK_fn_mall_after_sale PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_after_sale_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_after_sale_TenantId_OrderId_UnitNo_SlotId UNIQUE (TenantId, OrderId, UnitNo, SlotId),
    CONSTRAINT CK_fn_mall_after_sale_UnitNo CHECK (UnitNo BETWEEN 1 AND 20),
    INDEX IX_fn_mall_after_sale_TenantId_ProductCode_OrderId (TenantId, ProductCode, OrderId)
) COMMENT='实物逐件拦截或退货验收及退分原件' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
