-- 418：单件数字读物目录、限购占位与可查证的阅读权益。
CREATE TABLE IF NOT EXISTS fn_mall_sku (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    RequestId uuid NOT NULL,
    CreatedById uuid NOT NULL,
    Category varchar(48) NOT NULL,
    Title varchar(100) NOT NULL,
    BodyText varchar(900) NOT NULL,
    Price bigint NOT NULL,
    Capacity bigint NOT NULL,
    Reserved bigint NOT NULL,
    Sold bigint NOT NULL,
    IsListed int NOT NULL,
    Version int NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_mall_sku PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_sku_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId)
);
COMMENT ON TABLE fn_mall_sku IS '数字读物商品与库存计数';
COMMENT ON COLUMN fn_mall_sku.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_sku.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_sku.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_sku.RequestId IS '上架幂等键';
COMMENT ON COLUMN fn_mall_sku.CreatedById IS '上架人员标识';
COMMENT ON COLUMN fn_mall_sku.Category IS '商品类目';
COMMENT ON COLUMN fn_mall_sku.Title IS '读物标题';
COMMENT ON COLUMN fn_mall_sku.BodyText IS '不可变的付费纯文本正文';
COMMENT ON COLUMN fn_mall_sku.Price IS '单份所需积分';
COMMENT ON COLUMN fn_mall_sku.Capacity IS '累计可供应份数';
COMMENT ON COLUMN fn_mall_sku.Reserved IS '已预占份数';
COMMENT ON COLUMN fn_mall_sku.Sold IS '已核销份数';
COMMENT ON COLUMN fn_mall_sku.IsListed IS '是否允许新增兑换';
COMMENT ON COLUMN fn_mall_sku.Version IS '报价版本';
COMMENT ON COLUMN fn_mall_sku.CreatedAtUtc IS '上架时间（UTC）';
CREATE TABLE IF NOT EXISTS fn_mall_redemption (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    RequestId uuid NOT NULL,
    SkuId uuid NOT NULL,
    SlotId uuid NOT NULL,
    Version int NOT NULL,
    AdmissionVersion int NOT NULL,
    Price bigint NOT NULL,
    Status varchar(24) NOT NULL,
    EvidenceId uuid NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_mall_redemption PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_redemption_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_mall_redemption_TenantId_SkuId_SlotId UNIQUE (TenantId, SkuId, SlotId),
    CONSTRAINT UX_fn_mall_redemption_TenantId_EvidenceId UNIQUE (TenantId, EvidenceId)
);
COMMENT ON TABLE fn_mall_redemption IS '单件数字订单及阅读权益交付凭证';
COMMENT ON COLUMN fn_mall_redemption.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_mall_redemption.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_redemption.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_redemption.ProgramId IS '订单原积分计划标识';
COMMENT ON COLUMN fn_mall_redemption.UserId IS '兑换人账号';
COMMENT ON COLUMN fn_mall_redemption.RequestId IS '客户端建单幂等键';
COMMENT ON COLUMN fn_mall_redemption.SkuId IS '数字读物规格标识';
COMMENT ON COLUMN fn_mall_redemption.SlotId IS '限购占位，拒绝后改用原订单标识';
COMMENT ON COLUMN fn_mall_redemption.Version IS '下单时的报价版本';
COMMENT ON COLUMN fn_mall_redemption.AdmissionVersion IS '产品准入版本';
COMMENT ON COLUMN fn_mall_redemption.Price IS '下单确认积分';
COMMENT ON COLUMN fn_mall_redemption.Status IS '订单及阅读权限状态';
COMMENT ON COLUMN fn_mall_redemption.EvidenceId IS '本地阅读权益唯一交付凭证';
COMMENT ON COLUMN fn_mall_redemption.CreatedAtUtc IS '预占时间（UTC）';
