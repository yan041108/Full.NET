-- 416：数字兑换原单、批次分摊和结算证据。升级前账本没有冻结积分。
CREATE TABLE fn_points_hold (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    OrderId RAW(16) NOT NULL,
    Amount NUMBER(19) NOT NULL,
    Status VARCHAR2(24 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_points_hold PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_hold_TenantId_ProductCode_OrderId UNIQUE (TenantId, ProductCode, OrderId)
);
COMMENT ON TABLE fn_points_hold IS '按商城订单唯一的积分冻结与结算状态';
COMMENT ON COLUMN fn_points_hold.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_hold.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_hold.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_hold.ProgramId IS '积分所属计划标识';
COMMENT ON COLUMN fn_points_hold.UserId IS '个人钱包所属账号';
COMMENT ON COLUMN fn_points_hold.OrderId IS '原商城订单标识';
COMMENT ON COLUMN fn_points_hold.Amount IS '订单冻结积分总额';
COMMENT ON COLUMN fn_points_hold.Status IS '冻结受理与最终处置状态';
COMMENT ON COLUMN fn_points_hold.CreatedAtUtc IS '受理时间（UTC）';
CREATE TABLE fn_points_allocation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    HoldId RAW(16) NOT NULL,
    BatchId RAW(16) NOT NULL,
    Amount NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_points_allocation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_allocation_TenantId_HoldId_BatchId UNIQUE (TenantId, HoldId, BatchId)
);
COMMENT ON TABLE fn_points_allocation IS '冻结时按原奖励批次确定的积分分摊';
COMMENT ON COLUMN fn_points_allocation.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_allocation.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_allocation.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_allocation.HoldId IS '原冻结标识';
COMMENT ON COLUMN fn_points_allocation.BatchId IS '原奖励批次标识';
COMMENT ON COLUMN fn_points_allocation.Amount IS '该批次被占用的积分';
CREATE TABLE fn_points_proof (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    HoldId RAW(16) NOT NULL,
    EvidenceId RAW(16) NOT NULL,
    Kind VARCHAR2(24 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_points_proof PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_proof_TenantId_ProductCode_EvidenceId UNIQUE (TenantId, ProductCode, EvidenceId),
    CONSTRAINT UX_fn_points_proof_TenantId_HoldId_Kind UNIQUE (TenantId, HoldId, Kind)
);
COMMENT ON TABLE fn_points_proof IS '积分结算与售后使用的唯一业务凭证';
COMMENT ON COLUMN fn_points_proof.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_points_proof.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_points_proof.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_points_proof.HoldId IS '原冻结标识';
COMMENT ON COLUMN fn_points_proof.EvidenceId IS '履约结论或独立售后单标识';
COMMENT ON COLUMN fn_points_proof.Kind IS '确认、释放或退分';
COMMENT ON COLUMN fn_points_proof.CreatedAtUtc IS '处置时间（UTC）';
ALTER TABLE fn_points_account ADD Frozen NUMBER(19) DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_points_account.Frozen IS '未结订单冻结积分';
ALTER TABLE fn_points_ledger ADD FrozenDelta NUMBER(19) DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_points_ledger.FrozenDelta IS '冻结积分变动量';
ALTER TABLE fn_points_ledger ADD ExpiredAmount NUMBER(19) DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_points_ledger.ExpiredAmount IS '本次处置计入过期的积分';
