-- 404：首次激活资格按产品和参与者核销，换计划、换账号或重放事实不重置。
CREATE TABLE fn_growth_activation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    ParticipantId RAW(16) NOT NULL,
    SourceId RAW(16) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    RuleVersion NUMBER(10) NOT NULL,
    TimeZoneId VARCHAR2(96 CHAR) NOT NULL,
    ActivityDate NUMBER(10) NOT NULL,
    Amount NUMBER(10) NOT NULL,
    Status VARCHAR2(24 CHAR) NOT NULL,
    GrantId RAW(16) NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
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
