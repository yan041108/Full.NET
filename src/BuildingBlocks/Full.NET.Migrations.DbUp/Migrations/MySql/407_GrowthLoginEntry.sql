-- 407：产品进入凭证按登录原件及产品活动日分别去重，切换积分计划不能重置资格。
CREATE TABLE IF NOT EXISTS fn_growth_entry (
    Id binary(16) NOT NULL COMMENT '产品进入凭证主键',
    TenantId binary(16) NOT NULL COMMENT '登录奖励租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '受信产品编码',
    ProgramId binary(16) NOT NULL COMMENT '进入时的积分计划',
    UserId binary(16) NOT NULL COMMENT '交互认证用户',
    SourceId binary(16) NOT NULL COMMENT '原始密码登录标识',
    AdmissionVersion int NOT NULL COMMENT '产品准入版本',
    RuleVersion int NOT NULL COMMENT '进入时核实的活动版本',
    ActivityDate int NOT NULL COMMENT '登录所属活动日',
    OccurredAtUtc datetime(6) NOT NULL COMMENT '交互认证完成时刻（UTC）',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '进入产品的确认时刻（UTC）',
    CONSTRAINT PK_fn_growth_entry PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_entry_TenantId_ProductCode_UserId_ActivityDate UNIQUE (TenantId, ProductCode, UserId, ActivityDate),
    CONSTRAINT UX_fn_growth_entry_TenantId_SourceId UNIQUE (TenantId, SourceId)
) COMMENT='交互登录进入产品的持久凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
