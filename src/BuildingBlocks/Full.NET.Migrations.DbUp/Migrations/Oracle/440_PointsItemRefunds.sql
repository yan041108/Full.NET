-- 440：追加实物原扣分的固定件数、逐件退款回执及原批次退分明细。 Oracle DDL 隐式提交，沿用有序恢复断点。
CREATE TABLE fn_points_hold_units (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    Quantity NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_points_hold_units PRIMARY KEY (Id),
    CONSTRAINT CK_fn_points_hold_units_Quantity CHECK (Quantity BETWEEN 1 AND 20)
);
COMMENT ON TABLE fn_points_hold_units IS '实物整单扣分时固定的等价件数';
COMMENT ON COLUMN fn_points_hold_units.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_hold_units.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_hold_units.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_hold_units.Quantity IS '成交总额等分的固定件数';

CREATE TABLE fn_points_item_refund (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    HoldId RAW(16) NOT NULL,
    UnitNo NUMBER(10) NOT NULL,
    EvidenceId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_points_item_refund PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_item_refund_TenantId_HoldId_UnitNo UNIQUE (TenantId, HoldId, UnitNo),
    CONSTRAINT UX_fn_points_item_refund_TenantId_ProductCode_EvidenceId UNIQUE (TenantId, ProductCode, EvidenceId),
    CONSTRAINT CK_fn_points_item_refund_UnitNo CHECK (UnitNo BETWEEN 1 AND 20)
);
COMMENT ON TABLE fn_points_item_refund IS '原消费逐件退款的排他凭证';
COMMENT ON COLUMN fn_points_item_refund.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_item_refund.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_item_refund.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_item_refund.HoldId IS '原积分冻结单标识';
COMMENT ON COLUMN fn_points_item_refund.UnitNo IS '自一开始的成交件序号';
COMMENT ON COLUMN fn_points_item_refund.EvidenceId IS '商城已确认的独立售后原件';
COMMENT ON COLUMN fn_points_item_refund.CreatedAtUtc IS '完成退款时间（UTC）';

CREATE TABLE fn_points_refund_part (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    RefundId RAW(16) NOT NULL,
    HoldId RAW(16) NOT NULL,
    BatchId RAW(16) NOT NULL,
    Amount NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_points_refund_part PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_refund_part_TenantId_RefundId_BatchId UNIQUE (TenantId, RefundId, BatchId),
    CONSTRAINT CK_fn_points_refund_part_Amount CHECK (Amount > 0)
);
COMMENT ON TABLE fn_points_refund_part IS '逐件退款占用原扣分批次的份额';
COMMENT ON COLUMN fn_points_refund_part.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_refund_part.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_refund_part.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_refund_part.RefundId IS '积分逐件退款回执标识';
COMMENT ON COLUMN fn_points_refund_part.HoldId IS '原冻结单标识';
COMMENT ON COLUMN fn_points_refund_part.BatchId IS '最初扣分的积分批次标识';
COMMENT ON COLUMN fn_points_refund_part.Amount IS '本件占用原扣分批次的积分份额';
CREATE INDEX IX_fn_points_refund_part_TenantId_ProductCode_HoldId_BatchId ON fn_points_refund_part (TenantId, ProductCode, HoldId, BatchId);
CREATE INDEX IX_fn_points_refund_part_TenantId_ProductCode_BatchId_HoldId ON fn_points_refund_part (TenantId, ProductCode, BatchId, HoldId);
