-- 422：追偿变动与积分流水共享主键，原批次和冻结单共同定位分摊。
CREATE TABLE IF NOT EXISTS fn_points_recovery (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    BatchId uuid NOT NULL,
    HoldId uuid NOT NULL,
    ReversalId uuid NOT NULL,
    OffsetBatchId uuid NULL,
    ProofId uuid NULL,
    DebtDelta bigint NOT NULL,
    OffsetDelta bigint NOT NULL,
    CONSTRAINT PK_fn_points_recovery PRIMARY KEY (Id)
);
CREATE INDEX IF NOT EXISTS IX_fn_points_recovery_TenantId_ProductCode_ProgramId_UserId ON fn_points_recovery (TenantId, ProductCode, ProgramId, UserId);
COMMENT ON TABLE fn_points_recovery IS '积分分摊追偿与抵扣返还流水';
COMMENT ON COLUMN fn_points_recovery.Id IS '关联流水标识';
COMMENT ON COLUMN fn_points_recovery.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_recovery.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_recovery.ProgramId IS '积分计划标识';
COMMENT ON COLUMN fn_points_recovery.UserId IS '钱包所属会员标识';
COMMENT ON COLUMN fn_points_recovery.BatchId IS '被冲正的奖励批次标识';
COMMENT ON COLUMN fn_points_recovery.HoldId IS '原消费冻结单标识';
COMMENT ON COLUMN fn_points_recovery.ReversalId IS '独立复核通过的冲正申请标识';
COMMENT ON COLUMN fn_points_recovery.OffsetBatchId IS '抵扣或返还对应的后续奖励批次标识';
COMMENT ON COLUMN fn_points_recovery.ProofId IS '核销或返还对应的退分凭证标识';
COMMENT ON COLUMN fn_points_recovery.DebtDelta IS '待追偿变动分值';
COMMENT ON COLUMN fn_points_recovery.OffsetDelta IS '已抵扣未返还变动分值';
