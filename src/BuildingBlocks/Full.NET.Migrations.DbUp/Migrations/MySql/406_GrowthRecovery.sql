-- 406：同一奖励同一次处置只允许提交一次，操作记录与回执更新或原件重投一同提交。
CREATE TABLE IF NOT EXISTS fn_growth_recovery (
    Id binary(16) NOT NULL COMMENT '核查操作主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    ProgramId binary(16) NOT NULL COMMENT '受理积分计划',
    RewardId binary(16) NOT NULL COMMENT '增长奖励原件标识',
    TaskCode varchar(24) NOT NULL COMMENT '原件任务类型',
    AttemptNo int NOT NULL COMMENT '同一奖励递增的处置序号',
    ActionCode varchar(24) NOT NULL COMMENT '重投原件或同步回执',
    PreviousStatus varchar(24) NOT NULL COMMENT '处置前的增长状态',
    NextStatus varchar(24) NOT NULL COMMENT '处置后的增长状态',
    GrantId binary(16) NULL COMMENT '同步的积分申请凭证',
    OperatorId binary(16) NOT NULL COMMENT '核查操作人',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '处置时间（UTC）',
    CONSTRAINT PK_fn_growth_recovery PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_recovery_TenantId_RewardId_AttemptNo UNIQUE (TenantId, RewardId, AttemptNo)
) COMMENT='增长奖励核查处置记录' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
