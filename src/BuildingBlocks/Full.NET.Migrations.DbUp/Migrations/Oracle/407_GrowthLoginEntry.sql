-- 407：产品进入凭证按登录原件及产品活动日分别去重，切换积分计划不能重置资格。
CREATE TABLE fn_growth_entry (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    SourceId RAW(16) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    RuleVersion NUMBER(10) NOT NULL,
    ActivityDate NUMBER(10) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_growth_entry PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_entry_TenantId_ProductCode_UserId_ActivityDate UNIQUE (TenantId, ProductCode, UserId, ActivityDate),
    CONSTRAINT UX_fn_growth_entry_TenantId_SourceId UNIQUE (TenantId, SourceId)
);
COMMENT ON TABLE fn_growth_entry IS '交互登录进入产品的持久凭证';
COMMENT ON COLUMN fn_growth_entry.Id IS '产品进入凭证主键';
COMMENT ON COLUMN fn_growth_entry.TenantId IS '登录奖励租户标识';
COMMENT ON COLUMN fn_growth_entry.ProductCode IS '受信产品编码';
COMMENT ON COLUMN fn_growth_entry.ProgramId IS '进入时的积分计划';
COMMENT ON COLUMN fn_growth_entry.UserId IS '交互认证用户';
COMMENT ON COLUMN fn_growth_entry.SourceId IS '原始密码登录标识';
COMMENT ON COLUMN fn_growth_entry.AdmissionVersion IS '产品准入版本';
COMMENT ON COLUMN fn_growth_entry.RuleVersion IS '进入时核实的活动版本';
COMMENT ON COLUMN fn_growth_entry.ActivityDate IS '登录所属活动日';
COMMENT ON COLUMN fn_growth_entry.OccurredAtUtc IS '交互认证完成时刻（UTC）';
COMMENT ON COLUMN fn_growth_entry.CreatedAtUtc IS '进入产品的确认时刻（UTC）';
