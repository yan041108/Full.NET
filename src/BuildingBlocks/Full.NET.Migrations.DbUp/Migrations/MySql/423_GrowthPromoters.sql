-- 423：同一参与者的申请可追溯，每次处置与状态版本同事务提交。
CREATE TABLE IF NOT EXISTS fn_growth_promoter_application (
    Id binary(16) NOT NULL COMMENT '申请标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    UserId binary(16) NOT NULL COMMENT '当前申请人账号',
    ParticipantId binary(16) NOT NULL COMMENT '核实的产品参与者标识',
    RequestId binary(16) NOT NULL COMMENT '本人申请重试键',
    ApplicationNo int NOT NULL COMMENT '参与者申请序号',
    TermsVersion int NOT NULL COMMENT '确认的条款版本',
    AdmissionVersion int NOT NULL COMMENT '提交时产品准入版本',
    Status varchar(16) NOT NULL COMMENT '申请当前状态',
    Version int NOT NULL COMMENT '状态版本',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '本人确认条款及提交时间',
    CONSTRAINT PK_fn_growth_promoter_application PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_promoter_application_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_promoter_application_TenantId_ProductCode__5ee4ec13 UNIQUE (TenantId, ProductCode, ParticipantId, ApplicationNo)
) COMMENT='产品推广资格申请及当前状态' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS fn_growth_promoter_action (
    Id binary(16) NOT NULL COMMENT '处置记录标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    ApplicationId binary(16) NOT NULL COMMENT '原申请标识',
    Version int NOT NULL COMMENT '处置后的状态版本',
    ActorId binary(16) NOT NULL COMMENT '执行处置的运营账号',
    Status varchar(16) NOT NULL COMMENT '处置结果',
    Note varchar(240) NOT NULL COMMENT '向本人展示的处置依据',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '处置时间',
    CONSTRAINT PK_fn_growth_promoter_action PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_promoter_action_TenantId_ProductCode_Appli_a4f2ab69 UNIQUE (TenantId, ProductCode, ApplicationId, Version)
) COMMENT='推广资格独立复核和处置记录' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
