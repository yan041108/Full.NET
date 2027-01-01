-- 409：同一租户产品内，按账号和参与者双向核验首次资格，原单与原钱包保持不变。
CREATE TABLE IF NOT EXISTS fn_growth_identity (
    Id binary(16) NOT NULL COMMENT '应用生成的资格记录标识',
    TenantId binary(16) NOT NULL COMMENT '运营租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品稳定编码',
    UserId binary(16) NOT NULL COMMENT '经核实的账号标识',
    ParticipantId binary(16) NOT NULL COMMENT '该账号原有的参与者标识',
    SurvivorId binary(16) NULL COMMENT '归并后保留的参与者标识，未归并时为空',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '资格记录建立时间（UTC）',
    MergedAtUtc datetime(6) NULL COMMENT '首次确认归并时间（UTC）',
    CONSTRAINT PK_fn_growth_identity PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_identity_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId),
    CONSTRAINT UX_fn_growth_identity_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId),
    INDEX IX_fn_growth_identity_TenantId_ProductCode_SurvivorId (TenantId, ProductCode, SurvivorId)
) COMMENT='首次激活奖励的账号与参与者资格归并记录' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
