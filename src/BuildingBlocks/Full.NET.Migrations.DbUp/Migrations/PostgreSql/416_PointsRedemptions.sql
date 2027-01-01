-- 416：数字兑换原单、批次分摊和结算证据。升级前账本没有冻结积分。
CREATE TABLE IF NOT EXISTS fn_points_hold (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    OrderId uuid NOT NULL,
    Amount bigint NOT NULL,
    Status varchar(24) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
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
CREATE TABLE IF NOT EXISTS fn_points_allocation (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    HoldId uuid NOT NULL,
    BatchId uuid NOT NULL,
    Amount bigint NOT NULL,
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
CREATE TABLE IF NOT EXISTS fn_points_proof (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    HoldId uuid NOT NULL,
    EvidenceId uuid NOT NULL,
    Kind varchar(24) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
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
ALTER TABLE fn_points_account ADD COLUMN IF NOT EXISTS Frozen bigint DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_points_account.Frozen IS '未结订单冻结积分';
ALTER TABLE fn_points_ledger ADD COLUMN IF NOT EXISTS FrozenDelta bigint DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_points_ledger.FrozenDelta IS '冻结积分变动量';
ALTER TABLE fn_points_ledger ADD COLUMN IF NOT EXISTS ExpiredAmount bigint DEFAULT 0 NOT NULL;
COMMENT ON COLUMN fn_points_ledger.ExpiredAmount IS '本次处置计入过期的积分';
