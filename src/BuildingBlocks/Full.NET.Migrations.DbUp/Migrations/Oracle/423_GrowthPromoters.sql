-- 423：同一参与者的申请可追溯，每次处置与状态版本同事务提交。
CREATE TABLE fn_growth_promoter_application (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    ParticipantId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    ApplicationNo NUMBER(10) NOT NULL,
    TermsVersion NUMBER(10) NOT NULL,
    AdmissionVersion NUMBER(10) NOT NULL,
    Status VARCHAR2(16 CHAR) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_growth_promoter_application PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_promoter_application_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_promoter_application_TenantId_ProductCode__5ee4ec13 UNIQUE (TenantId, ProductCode, ParticipantId, ApplicationNo)
);
COMMENT ON TABLE fn_growth_promoter_application IS '产品推广资格申请及当前状态';
COMMENT ON COLUMN fn_growth_promoter_application.Id IS '申请标识';
COMMENT ON COLUMN fn_growth_promoter_application.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_promoter_application.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_promoter_application.UserId IS '当前申请人账号';
COMMENT ON COLUMN fn_growth_promoter_application.ParticipantId IS '核实的产品参与者标识';
COMMENT ON COLUMN fn_growth_promoter_application.RequestId IS '本人申请重试键';
COMMENT ON COLUMN fn_growth_promoter_application.ApplicationNo IS '参与者申请序号';
COMMENT ON COLUMN fn_growth_promoter_application.TermsVersion IS '确认的条款版本';
COMMENT ON COLUMN fn_growth_promoter_application.AdmissionVersion IS '提交时产品准入版本';
COMMENT ON COLUMN fn_growth_promoter_application.Status IS '申请当前状态';
COMMENT ON COLUMN fn_growth_promoter_application.Version IS '状态版本';
COMMENT ON COLUMN fn_growth_promoter_application.CreatedAtUtc IS '本人确认条款及提交时间';

CREATE TABLE fn_growth_promoter_action (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ApplicationId RAW(16) NOT NULL,
    Version NUMBER(10) NOT NULL,
    ActorId RAW(16) NOT NULL,
    Status VARCHAR2(16 CHAR) NOT NULL,
    Note VARCHAR2(240 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_growth_promoter_action PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_promoter_action_TenantId_ProductCode_Appli_a4f2ab69 UNIQUE (TenantId, ProductCode, ApplicationId, Version)
);
COMMENT ON TABLE fn_growth_promoter_action IS '推广资格独立复核和处置记录';
COMMENT ON COLUMN fn_growth_promoter_action.Id IS '处置记录标识';
COMMENT ON COLUMN fn_growth_promoter_action.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_promoter_action.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_promoter_action.ApplicationId IS '原申请标识';
COMMENT ON COLUMN fn_growth_promoter_action.Version IS '处置后的状态版本';
COMMENT ON COLUMN fn_growth_promoter_action.ActorId IS '执行处置的运营账号';
COMMENT ON COLUMN fn_growth_promoter_action.Status IS '处置结果';
COMMENT ON COLUMN fn_growth_promoter_action.Note IS '向本人展示的处置依据';
COMMENT ON COLUMN fn_growth_promoter_action.CreatedAtUtc IS '处置时间';
