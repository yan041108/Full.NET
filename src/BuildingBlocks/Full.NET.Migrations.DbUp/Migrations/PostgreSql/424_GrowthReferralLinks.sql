-- 424：每个渠道内只有最新版本可预览。轮换保留历史，暂停或恢复不会复活旧码。
CREATE TABLE IF NOT EXISTS fn_growth_referral_link (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ApplicationId uuid NOT NULL,
    UserId uuid NOT NULL,
    ChannelNo int NOT NULL,
    Version int NOT NULL,
    ApprovalVersion int NOT NULL,
    RequestId uuid NOT NULL,
    CodeHash varchar(64) NOT NULL,
    ProtectedCode varchar(512) NOT NULL,
    CreatedAtUtc timestamptz(6) NOT NULL,
    ExpiresAtUtc timestamptz(6) NOT NULL,
    RevokedAtUtc timestamptz(6) NULL,
    CONSTRAINT PK_fn_growth_referral_link PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_CodeHash UNIQUE (TenantId, ProductCode, CodeHash),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_Applica_7e2df878 UNIQUE (TenantId, ProductCode, ApplicationId, ChannelNo, Version)
);
COMMENT ON TABLE fn_growth_referral_link IS '推广链接及渠道版本';
COMMENT ON COLUMN fn_growth_referral_link.Id IS '链接版本标识';
COMMENT ON COLUMN fn_growth_referral_link.TenantId IS '所属租户';
COMMENT ON COLUMN fn_growth_referral_link.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_link.ApplicationId IS '已审核的推广资格申请';
COMMENT ON COLUMN fn_growth_referral_link.UserId IS '原推广人账号';
COMMENT ON COLUMN fn_growth_referral_link.ChannelNo IS '产品内的展示渠道槽位';
COMMENT ON COLUMN fn_growth_referral_link.Version IS '渠道内的链接版本号';
COMMENT ON COLUMN fn_growth_referral_link.ApprovalVersion IS '生成时的资格状态版本';
COMMENT ON COLUMN fn_growth_referral_link.RequestId IS '创建或轮换命令键';
COMMENT ON COLUMN fn_growth_referral_link.CodeHash IS '推广码校验摘要';
COMMENT ON COLUMN fn_growth_referral_link.ProtectedCode IS '仅本人授权显示的受保护推广码';
COMMENT ON COLUMN fn_growth_referral_link.CreatedAtUtc IS '生成时间（UTC）';
COMMENT ON COLUMN fn_growth_referral_link.ExpiresAtUtc IS '到期时间（UTC）';
COMMENT ON COLUMN fn_growth_referral_link.RevokedAtUtc IS '撤销时间（UTC）';
