-- 404：首次激活资格按产品和参与者核销，换计划、换账号或重放事实不重置。
CREATE TABLE IF NOT EXISTS fn_growth_activation (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    UserId uuid NOT NULL,
    ParticipantId uuid NOT NULL,
    SourceId uuid NOT NULL,
    AdmissionVersion integer NOT NULL,
    RuleVersion integer NOT NULL,
    TimeZoneId varchar(96) NOT NULL,
    ActivityDate integer NOT NULL,
    Amount integer NOT NULL,
    Status varchar(24) NOT NULL,
    GrantId uuid NULL,
    OccurredAtUtc timestamptz(6) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_growth_activation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId),
    CONSTRAINT UX_fn_growth_activation_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId)
);
COMMENT ON TABLE fn_growth_activation IS '产品首次激活奖励凭证';
COMMENT ON COLUMN fn_growth_activation.Id IS '应用生成的首次奖励主键';
COMMENT ON COLUMN fn_growth_activation.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_activation.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_activation.ProgramId IS '受理时积分计划标识';
COMMENT ON COLUMN fn_growth_activation.UserId IS '任务受益人标识';
COMMENT ON COLUMN fn_growth_activation.ParticipantId IS '产品稳定参与者标识';
COMMENT ON COLUMN fn_growth_activation.SourceId IS '产品首次激活事实标识';
COMMENT ON COLUMN fn_growth_activation.AdmissionVersion IS '受理时产品授权版本';
COMMENT ON COLUMN fn_growth_activation.RuleVersion IS '发生时的任务规则版本';
COMMENT ON COLUMN fn_growth_activation.TimeZoneId IS '固定活动时区';
COMMENT ON COLUMN fn_growth_activation.ActivityDate IS '活动日年月日八位整数';
COMMENT ON COLUMN fn_growth_activation.Amount IS '任务核定积分';
COMMENT ON COLUMN fn_growth_activation.Status IS '奖励申请处理状态';
COMMENT ON COLUMN fn_growth_activation.GrantId IS '积分申请凭证标识';
COMMENT ON COLUMN fn_growth_activation.OccurredAtUtc IS '原始事实发生时间（UTC）';
COMMENT ON COLUMN fn_growth_activation.CreatedAtUtc IS '受理时间（UTC）';
