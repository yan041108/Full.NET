-- 442：补签与独立贡献复核使用成长值和原件表。
CREATE TABLE IF NOT EXISTS fn_growth_experience (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    UserId uuid NOT NULL,
    Experience bigint NOT NULL,
    Version int NOT NULL,
    CONSTRAINT PK_fn_growth_experience PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_experience_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId),
    CONSTRAINT CK_fn_growth_experience_Experience CHECK (Experience >= 0),
    CONSTRAINT CK_fn_growth_experience_Version CHECK (Version >= 1)
);
COMMENT ON TABLE fn_growth_experience IS '按租户产品保存与可消费积分独立的个人成长值';
COMMENT ON COLUMN fn_growth_experience.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_growth_experience.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_experience.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_experience.UserId IS '产品内本人标识';
COMMENT ON COLUMN fn_growth_experience.Experience IS '已累计成长值';
COMMENT ON COLUMN fn_growth_experience.Version IS '签到与复核事务写入版本';
CREATE TABLE IF NOT EXISTS fn_growth_contribution (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    UserId uuid NOT NULL,
    ProgramId uuid NOT NULL,
    SourceId uuid NOT NULL,
    Kind varchar(24) NOT NULL,
    AuthorId uuid NOT NULL,
    ReviewerId uuid NULL,
    AdmissionVersion int NOT NULL,
    ActivityDate int NOT NULL,
    Amount int NOT NULL,
    Status varchar(24) NOT NULL,
    GrantId uuid NULL,
    CreatedAtUtc timestamptz NOT NULL,
    ReviewedAtUtc timestamptz NULL,
    CONSTRAINT PK_fn_growth_contribution PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_contribution_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId),
    CONSTRAINT CK_fn_growth_contribution_Amount CHECK (Amount IN (20, 30, 100))
);
COMMENT ON TABLE fn_growth_contribution IS '产品运营独立复核的贡献原件与积分回执';
COMMENT ON COLUMN fn_growth_contribution.Id IS '应用生成的逻辑主键';
COMMENT ON COLUMN fn_growth_contribution.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_contribution.ProductCode IS '可信产品稳定编码';
COMMENT ON COLUMN fn_growth_contribution.UserId IS '产品内本人标识';
COMMENT ON COLUMN fn_growth_contribution.ProgramId IS '登记时固定的积分计划';
COMMENT ON COLUMN fn_growth_contribution.SourceId IS '在产品内去重的贡献原件标识';
COMMENT ON COLUMN fn_growth_contribution.Kind IS '纠错、建议或授权课程的类型码';
COMMENT ON COLUMN fn_growth_contribution.AuthorId IS '登记原件的操作人';
COMMENT ON COLUMN fn_growth_contribution.ReviewerId IS '独立复核操作人';
COMMENT ON COLUMN fn_growth_contribution.AdmissionVersion IS '登记时的产品准入版本';
COMMENT ON COLUMN fn_growth_contribution.ActivityDate IS '登记时的 UTC 日期键';
COMMENT ON COLUMN fn_growth_contribution.Amount IS '按照贡献类型冻结的积分金额';
COMMENT ON COLUMN fn_growth_contribution.Status IS '独立审核或积分回执状态';
COMMENT ON COLUMN fn_growth_contribution.GrantId IS '来自积分模块的原单回执标识';
COMMENT ON COLUMN fn_growth_contribution.CreatedAtUtc IS '登记原件时的 UTC 时刻';
COMMENT ON COLUMN fn_growth_contribution.ReviewedAtUtc IS '独立复核时的 UTC 时刻';
