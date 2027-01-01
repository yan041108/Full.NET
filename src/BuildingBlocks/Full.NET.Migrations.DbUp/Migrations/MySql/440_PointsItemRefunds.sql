-- 440：追加实物原扣分的固定件数、逐件退款回执及原批次退分明细。
-- 使用当前提供程序的 UUID 与时间类型，重跑时只补齐独立对象。
CREATE TABLE IF NOT EXISTS fn_points_hold_units (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    Quantity int NOT NULL COMMENT '成交总额等分的固定件数',
    CONSTRAINT PK_fn_points_hold_units PRIMARY KEY (Id),
    CONSTRAINT CK_fn_points_hold_units_Quantity CHECK (Quantity BETWEEN 1 AND 20)
) COMMENT='实物整单扣分时固定的等价件数' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_points_item_refund (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    HoldId binary(16) NOT NULL COMMENT '原积分冻结单标识',
    UnitNo int NOT NULL COMMENT '自一开始的成交件序号',
    EvidenceId binary(16) NOT NULL COMMENT '商城已确认的独立售后原件',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '完成退款时间（UTC）',
    CONSTRAINT PK_fn_points_item_refund PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_item_refund_TenantId_HoldId_UnitNo UNIQUE (TenantId, HoldId, UnitNo),
    CONSTRAINT UX_fn_points_item_refund_TenantId_ProductCode_EvidenceId UNIQUE (TenantId, ProductCode, EvidenceId),
    CONSTRAINT CK_fn_points_item_refund_UnitNo CHECK (UnitNo BETWEEN 1 AND 20)
) COMMENT='原消费逐件退款的排他凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_points_refund_part (
    Id binary(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    RefundId binary(16) NOT NULL COMMENT '积分逐件退款回执标识',
    HoldId binary(16) NOT NULL COMMENT '原冻结单标识',
    BatchId binary(16) NOT NULL COMMENT '最初扣分的积分批次标识',
    Amount bigint NOT NULL COMMENT '本件占用原扣分批次的积分份额',
    CONSTRAINT PK_fn_points_refund_part PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_refund_part_TenantId_RefundId_BatchId UNIQUE (TenantId, RefundId, BatchId),
    CONSTRAINT CK_fn_points_refund_part_Amount CHECK (Amount > 0),
    INDEX IX_fn_points_refund_part_TenantId_ProductCode_HoldId_BatchId (TenantId, ProductCode, HoldId, BatchId),
    INDEX IX_fn_points_refund_part_TenantId_ProductCode_BatchId_HoldId (TenantId, ProductCode, BatchId, HoldId)
) COMMENT='逐件退款占用原扣分批次的份额' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
