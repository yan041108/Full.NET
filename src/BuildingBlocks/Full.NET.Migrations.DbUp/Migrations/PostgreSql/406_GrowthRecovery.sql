-- 406：同一奖励同一次处置只允许提交一次，操作记录与回执更新或原件重投一同提交。
CREATE TABLE IF NOT EXISTS fn_growth_recovery (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    RewardId uuid NOT NULL,
    TaskCode varchar(24) NOT NULL,
    AttemptNo integer NOT NULL,
    ActionCode varchar(24) NOT NULL,
    PreviousStatus varchar(24) NOT NULL,
    NextStatus varchar(24) NOT NULL,
    GrantId uuid NULL,
    OperatorId uuid NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_growth_recovery PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_recovery_TenantId_RewardId_AttemptNo UNIQUE (TenantId, RewardId, AttemptNo)
);
COMMENT ON TABLE fn_growth_recovery IS '增长奖励核查处置记录';
COMMENT ON COLUMN fn_growth_recovery.Id IS '核查操作主键';
COMMENT ON COLUMN fn_growth_recovery.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_recovery.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_recovery.ProgramId IS '受理积分计划';
COMMENT ON COLUMN fn_growth_recovery.RewardId IS '增长奖励原件标识';
COMMENT ON COLUMN fn_growth_recovery.TaskCode IS '原件任务类型';
COMMENT ON COLUMN fn_growth_recovery.AttemptNo IS '同一奖励递增的处置序号';
COMMENT ON COLUMN fn_growth_recovery.ActionCode IS '重投原件或同步回执';
COMMENT ON COLUMN fn_growth_recovery.PreviousStatus IS '处置前的增长状态';
COMMENT ON COLUMN fn_growth_recovery.NextStatus IS '处置后的增长状态';
COMMENT ON COLUMN fn_growth_recovery.GrantId IS '同步的积分申请凭证';
COMMENT ON COLUMN fn_growth_recovery.OperatorId IS '核查操作人';
COMMENT ON COLUMN fn_growth_recovery.CreatedAtUtc IS '处置时间（UTC）';
