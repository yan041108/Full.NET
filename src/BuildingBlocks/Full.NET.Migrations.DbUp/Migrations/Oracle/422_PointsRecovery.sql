-- 422：追偿变动与积分流水共享主键，原批次和冻结单共同定位分摊。
CREATE TABLE fn_points_recovery (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    BatchId RAW(16) NOT NULL,
    HoldId RAW(16) NOT NULL,
    ReversalId RAW(16) NOT NULL,
    OffsetBatchId RAW(16),
    ProofId RAW(16),
    DebtDelta NUMBER(19) NOT NULL,
    OffsetDelta NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_points_recovery PRIMARY KEY (Id)
);
CREATE INDEX IX_fn_points_recovery_TenantId_ProductCode_ProgramId_UserId ON fn_points_recovery (TenantId, ProductCode, ProgramId, UserId);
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
