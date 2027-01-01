-- 442：补签与独立贡献复核使用成长值和原件表。
CREATE TABLE IF NOT EXISTS fn_growth_experience (
    Id BINARY(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId BINARY(16) NOT NULL COMMENT '所属租户标识',
    ProductCode VARCHAR(48) NOT NULL COMMENT '可信产品稳定编码',
    UserId BINARY(16) NOT NULL COMMENT '产品内本人标识',
    Experience BIGINT NOT NULL COMMENT '已累计成长值',
    Version INT NOT NULL COMMENT '签到与复核事务写入版本',
    CONSTRAINT PK_fn_growth_experience PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_experience_TenantId_ProductCode_UserId UNIQUE (TenantId, ProductCode, UserId),
    CONSTRAINT CK_fn_growth_experience_Experience CHECK (Experience >= 0),
    CONSTRAINT CK_fn_growth_experience_Version CHECK (Version >= 1)
) COMMENT = '按租户产品保存与可消费积分独立的个人成长值';
CREATE TABLE IF NOT EXISTS fn_growth_contribution (
    Id BINARY(16) NOT NULL COMMENT '应用生成的逻辑主键',
    TenantId BINARY(16) NOT NULL COMMENT '所属租户标识',
    ProductCode VARCHAR(48) NOT NULL COMMENT '可信产品稳定编码',
    UserId BINARY(16) NOT NULL COMMENT '产品内本人标识',
    ProgramId BINARY(16) NOT NULL COMMENT '登记时固定的积分计划',
    SourceId BINARY(16) NOT NULL COMMENT '在产品内去重的贡献原件标识',
    Kind VARCHAR(24) NOT NULL COMMENT '纠错、建议或授权课程的类型码',
    AuthorId BINARY(16) NOT NULL COMMENT '登记原件的操作人',
    ReviewerId BINARY(16) NULL COMMENT '独立复核操作人',
    AdmissionVersion INT NOT NULL COMMENT '登记时的产品准入版本',
    ActivityDate INT NOT NULL COMMENT '登记时的 UTC 日期键',
    Amount INT NOT NULL COMMENT '按照贡献类型冻结的积分金额',
    Status VARCHAR(24) NOT NULL COMMENT '独立审核或积分回执状态',
    GrantId BINARY(16) NULL COMMENT '来自积分模块的原单回执标识',
    CreatedAtUtc DATETIME(6) NOT NULL COMMENT '登记原件时的 UTC 时刻',
    ReviewedAtUtc DATETIME(6) NULL COMMENT '独立复核时的 UTC 时刻',
    CONSTRAINT PK_fn_growth_contribution PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_contribution_TenantId_ProductCode_SourceId UNIQUE (TenantId, ProductCode, SourceId),
    CONSTRAINT CK_fn_growth_contribution_Amount CHECK (Amount IN (20, 30, 100))
) COMMENT = '产品运营独立复核的贡献原件与积分回执';
