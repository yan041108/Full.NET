-- 433：推广申诉专户及补差回执。
CREATE TABLE IF NOT EXISTS fn_points_referral_appeal_fund (
    Id binary(16) NOT NULL COMMENT '专户主键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    ProgramId binary(16) NOT NULL COMMENT '原积分计划标识',
    CampaignId binary(16) NOT NULL COMMENT '原推广活动版本标识',
    BudgetLimit bigint NOT NULL COMMENT '补差专户总额度',
    Issued bigint NOT NULL COMMENT '从专户累计发放积分',
    UpdatedById binary(16) NOT NULL COMMENT '最近一次提高额度的经办账号',
    UpdatedAtUtc datetime(6) NOT NULL COMMENT '额度更新时间（UTC）',
    CONSTRAINT PK_fn_points_referral_appeal_fund PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_referral_appeal_fund_TenantId_ProductCode__f47cb83c UNIQUE (TenantId, ProductCode, ProgramId, CampaignId)
) COMMENT='推广申诉独立补差预算专户' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS fn_points_referral_appeal (
    Id binary(16) NOT NULL COMMENT 'Growth 原申诉标识，也是发放去重键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    BindingId binary(16) NOT NULL COMMENT '原推广绑定标识',
    ProgramId binary(16) NOT NULL COMMENT '原积分计划标识',
    CampaignId binary(16) NOT NULL COMMENT '原推广活动版本标识',
    InviterEntitled int NOT NULL COMMENT '裁决后推广人累计应得积分',
    RecipientEntitled int NOT NULL COMMENT '裁决后新人累计应得活动积分',
    InviterPoints int NOT NULL COMMENT '推广人补差额',
    RecipientPoints int NOT NULL COMMENT '新人活动补差额',
    Status varchar(24) NOT NULL COMMENT '补差待补足或已完成状态',
    DecidedAtUtc datetime(6) NOT NULL COMMENT '独立申诉裁决时间（UTC）',
    PaidAtUtc datetime(6) NULL COMMENT '补差核销时间（UTC）',
    RetryAfterUtc datetime(6) NULL COMMENT '失败的补差工单下次可扫描时间（UTC）',
    CONSTRAINT PK_fn_points_referral_appeal PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_referral_appeal_TenantId_ProductCode_BindingId UNIQUE (TenantId, ProductCode, BindingId),
    INDEX IX_fn_points_referral_appeal_TenantId_ProductCode_Statu_35dd133a (TenantId, ProductCode, Status, DecidedAtUtc, Id),
    INDEX IX_fn_points_referral_appeal_TenantId_ProductCode_Progr_c351a05f (TenantId, ProductCode, ProgramId, CampaignId, Status)
) COMMENT='推广申诉补差账务回执' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
