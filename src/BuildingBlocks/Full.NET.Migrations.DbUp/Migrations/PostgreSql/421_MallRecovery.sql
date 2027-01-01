-- 421：原单重投按序号去重，保留处置前核对的双侧状态。
CREATE TABLE IF NOT EXISTS fn_mall_recovery (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    OrderId uuid NOT NULL,
    AttemptNo int NOT NULL,
    ActorId uuid NOT NULL,
    OrderStatus varchar(24) NOT NULL,
    PointsStatus varchar(24) NOT NULL,
    Reason varchar(240) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_mall_recovery PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_recovery_TenantId_ProductCode_OrderId_AttemptNo UNIQUE (TenantId, ProductCode, OrderId, AttemptNo)
);
COMMENT ON TABLE fn_mall_recovery IS '数字商城原单重投处置记录';
COMMENT ON COLUMN fn_mall_recovery.Id IS '重投记录标识';
COMMENT ON COLUMN fn_mall_recovery.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_mall_recovery.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_mall_recovery.OrderId IS '原兑换订单标识';
COMMENT ON COLUMN fn_mall_recovery.AttemptNo IS '原单重投序号';
COMMENT ON COLUMN fn_mall_recovery.ActorId IS '实际操作人员标识';
COMMENT ON COLUMN fn_mall_recovery.OrderStatus IS '处置时的商城状态';
COMMENT ON COLUMN fn_mall_recovery.PointsStatus IS '处置前核对的积分状态';
COMMENT ON COLUMN fn_mall_recovery.Reason IS '重投核查依据';
COMMENT ON COLUMN fn_mall_recovery.CreatedAtUtc IS '重投受理时间（UTC）';
