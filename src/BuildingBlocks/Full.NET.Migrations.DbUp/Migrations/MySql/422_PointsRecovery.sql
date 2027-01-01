-- 422：追偿变动与积分流水共享主键，原批次和冻结单共同定位分摊。
CREATE TABLE IF NOT EXISTS fn_points_recovery (
    Id binary(16) NOT NULL COMMENT '关联流水标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    ProgramId binary(16) NOT NULL COMMENT '积分计划标识',
    UserId binary(16) NOT NULL COMMENT '钱包所属会员标识',
    BatchId binary(16) NOT NULL COMMENT '被冲正的奖励批次标识',
    HoldId binary(16) NOT NULL COMMENT '原消费冻结单标识',
    ReversalId binary(16) NOT NULL COMMENT '独立复核通过的冲正申请标识',
    OffsetBatchId binary(16) NULL COMMENT '抵扣或返还对应的后续奖励批次标识',
    ProofId binary(16) NULL COMMENT '核销或返还对应的退分凭证标识',
    DebtDelta bigint NOT NULL COMMENT '待追偿变动分值',
    OffsetDelta bigint NOT NULL COMMENT '已抵扣未返还变动分值',
    CONSTRAINT PK_fn_points_recovery PRIMARY KEY (Id),
    INDEX IX_fn_points_recovery_TenantId_ProductCode_ProgramId_UserId (TenantId, ProductCode, ProgramId, UserId)
) COMMENT='积分分摊追偿与抵扣返还流水' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
