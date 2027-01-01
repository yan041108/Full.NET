-- 421：原单重投按序号去重，保留处置前核对的双侧状态。
CREATE TABLE IF NOT EXISTS fn_mall_recovery (
    Id binary(16) NOT NULL COMMENT '重投记录标识',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    OrderId binary(16) NOT NULL COMMENT '原兑换订单标识',
    AttemptNo int NOT NULL COMMENT '原单重投序号',
    ActorId binary(16) NOT NULL COMMENT '实际操作人员标识',
    OrderStatus varchar(24) NOT NULL COMMENT '处置时的商城状态',
    PointsStatus varchar(24) NOT NULL COMMENT '处置前核对的积分状态',
    Reason varchar(240) NOT NULL COMMENT '重投核查依据',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '重投受理时间（UTC）',
    CONSTRAINT PK_fn_mall_recovery PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mall_recovery_TenantId_ProductCode_OrderId_AttemptNo UNIQUE (TenantId, ProductCode, OrderId, AttemptNo)
) COMMENT='数字商城原单重投处置记录' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
