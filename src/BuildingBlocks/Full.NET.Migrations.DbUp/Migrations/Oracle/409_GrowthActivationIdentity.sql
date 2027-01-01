-- 409：同一租户产品内，按账号和参与者双向核验首次资格，原单与原钱包保持不变。
CREATE TABLE fn_growth_identity (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    ParticipantId RAW(16) NOT NULL,
    SurvivorId RAW(16) NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    MergedAtUtc TIMESTAMP(6) NULL,
    CONSTRAINT PK_fn_growth_identity PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_identity_TenantId_ProductCode_ParticipantId UNIQUE (TenantId, ProductCode, ParticipantId),
    CONSTRAINT UX_fn_growth_identity_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId)
);
COMMENT ON TABLE fn_growth_identity IS '首次激活奖励的账号与参与者资格归并记录';
COMMENT ON COLUMN fn_growth_identity.Id IS '应用生成的资格记录标识';
COMMENT ON COLUMN fn_growth_identity.TenantId IS '运营租户标识';
COMMENT ON COLUMN fn_growth_identity.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_identity.UserId IS '经核实的账号标识';
COMMENT ON COLUMN fn_growth_identity.ParticipantId IS '该账号原有的参与者标识';
COMMENT ON COLUMN fn_growth_identity.SurvivorId IS '归并后保留的参与者标识，未归并时为空';
COMMENT ON COLUMN fn_growth_identity.CreatedAtUtc IS '资格记录建立时间（UTC）';
COMMENT ON COLUMN fn_growth_identity.MergedAtUtc IS '首次确认归并时间（UTC）';
CREATE INDEX IX_fn_growth_identity_TenantId_ProductCode_SurvivorId ON fn_growth_identity (TenantId, ProductCode, SurvivorId);
