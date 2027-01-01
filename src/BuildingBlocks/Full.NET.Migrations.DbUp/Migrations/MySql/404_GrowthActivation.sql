-- 404：首次激活资格按产品和参与者核销，换计划、换账号或重放事实不重置。
CREATE TABLE IF NOT EXISTS fn_growth_activation (
    Id binary(16) NOT NULL COMMENT '应用生成的首次奖励主键',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    ProgramId binary(16) NOT NULL COMMENT '受理时积分计划标识',
    UserId binary(16) NOT NULL COMMENT '任务受益人标识',
    ParticipantId binary(16) NOT NULL COMMENT '产品稳定参与者标识',
    SourceId binary(16) NOT NULL COMMENT '产品首次激活事实标识',
    AdmissionVersion int NOT NULL COMMENT '受理时产品授权版本',
    RuleVersion int NOT NULL COMMENT '发生时的任务规则版本',
    TimeZoneId varchar(96) NOT NULL COMMENT '固定活动时区',
    ActivityDate int NOT NULL COMMENT '活动日年月日八位整数',
    Amount int NOT NULL COMMENT '任务核定积分',
    Status varchar(24) NOT NULL COMMENT '奖励申请处理状态',
    GrantId binary(16) NULL COMMENT '积分申请凭证标识',
    OccurredAtUtc datetime(6) NOT NULL COMMENT '原始事实发生时间（UTC）',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '受理时间（UTC）',
    CONSTRAINT PK_fn_growth_activation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId)
) COMMENT='产品首次激活奖励凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
