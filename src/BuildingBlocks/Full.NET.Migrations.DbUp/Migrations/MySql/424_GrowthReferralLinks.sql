-- 424：每个渠道内只有最新版本可预览。轮换保留历史，暂停或恢复不会复活旧码。
CREATE TABLE IF NOT EXISTS fn_growth_referral_link (
    Id binary(16) NOT NULL COMMENT '链接版本标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    ApplicationId binary(16) NOT NULL COMMENT '已审核的推广资格申请',
    UserId binary(16) NOT NULL COMMENT '原推广人账号',
    ChannelNo int NOT NULL COMMENT '产品内的展示渠道槽位',
    Version int NOT NULL COMMENT '渠道内的链接版本号',
    ApprovalVersion int NOT NULL COMMENT '生成时的资格状态版本',
    RequestId binary(16) NOT NULL COMMENT '创建或轮换命令键',
    CodeHash varchar(64) NOT NULL COMMENT '推广码校验摘要',
    ProtectedCode varchar(512) NOT NULL COMMENT '仅本人授权显示的受保护推广码',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '生成时间（UTC）',
    ExpiresAtUtc datetime(6) NOT NULL COMMENT '到期时间（UTC）',
    RevokedAtUtc datetime(6) NULL COMMENT '撤销时间（UTC）',
    CONSTRAINT PK_fn_growth_referral_link PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_RequestId UNIQUE (TenantId, ProductCode, RequestId),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_CodeHash UNIQUE (TenantId, ProductCode, CodeHash),
    CONSTRAINT UX_fn_growth_referral_link_TenantId_ProductCode_Applica_7e2df878 UNIQUE (TenantId, ProductCode, ApplicationId, ChannelNo, Version)
) COMMENT='推广链接及渠道版本' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
