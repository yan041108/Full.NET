-- 433：推广申诉专户及补差回执。
CREATE TABLE fn_points_referral_appeal_fund (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    CampaignId RAW(16) NOT NULL,
    BudgetLimit NUMBER(19) NOT NULL,
    Issued NUMBER(19) NOT NULL,
    UpdatedById RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_points_referral_appeal_fund PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_referral_appeal_fund_TenantId_ProductCode__f47cb83c UNIQUE (TenantId, ProductCode, ProgramId, CampaignId)
);
COMMENT ON TABLE fn_points_referral_appeal_fund IS '推广申诉独立补差预算专户';
COMMENT ON COLUMN fn_points_referral_appeal_fund.Id IS '专户主键';
COMMENT ON COLUMN fn_points_referral_appeal_fund.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_referral_appeal_fund.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_points_referral_appeal_fund.ProgramId IS '原积分计划标识';
COMMENT ON COLUMN fn_points_referral_appeal_fund.CampaignId IS '原推广活动版本标识';
COMMENT ON COLUMN fn_points_referral_appeal_fund.BudgetLimit IS '补差专户总额度';
COMMENT ON COLUMN fn_points_referral_appeal_fund.Issued IS '从专户累计发放积分';
COMMENT ON COLUMN fn_points_referral_appeal_fund.UpdatedById IS '最近一次提高额度的经办账号';
COMMENT ON COLUMN fn_points_referral_appeal_fund.UpdatedAtUtc IS '额度更新时间（UTC）';
CREATE TABLE fn_points_referral_appeal (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    BindingId RAW(16) NOT NULL,
    ProgramId RAW(16) NOT NULL,
    CampaignId RAW(16) NOT NULL,
    InviterEntitled NUMBER(10) NOT NULL,
    RecipientEntitled NUMBER(10) NOT NULL,
    InviterPoints NUMBER(10) NOT NULL,
    RecipientPoints NUMBER(10) NOT NULL,
    Status VARCHAR2(24 CHAR) NOT NULL,
    DecidedAtUtc TIMESTAMP(6) NOT NULL,
    PaidAtUtc TIMESTAMP(6) NULL,
    RetryAfterUtc TIMESTAMP(6) NULL,
    CONSTRAINT PK_fn_points_referral_appeal PRIMARY KEY (Id),
    CONSTRAINT UX_fn_points_referral_appeal_TenantId_ProductCode_BindingId UNIQUE (TenantId, ProductCode, BindingId)
);
COMMENT ON TABLE fn_points_referral_appeal IS '推广申诉补差账务回执';
COMMENT ON COLUMN fn_points_referral_appeal.Id IS 'Growth 原申诉标识，也是发放去重键';
COMMENT ON COLUMN fn_points_referral_appeal.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_referral_appeal.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_points_referral_appeal.BindingId IS '原推广绑定标识';
COMMENT ON COLUMN fn_points_referral_appeal.ProgramId IS '原积分计划标识';
COMMENT ON COLUMN fn_points_referral_appeal.CampaignId IS '原推广活动版本标识';
COMMENT ON COLUMN fn_points_referral_appeal.InviterEntitled IS '裁决后推广人累计应得积分';
COMMENT ON COLUMN fn_points_referral_appeal.RecipientEntitled IS '裁决后新人累计应得活动积分';
COMMENT ON COLUMN fn_points_referral_appeal.InviterPoints IS '推广人补差额';
COMMENT ON COLUMN fn_points_referral_appeal.RecipientPoints IS '新人活动补差额';
COMMENT ON COLUMN fn_points_referral_appeal.Status IS '补差待补足或已完成状态';
COMMENT ON COLUMN fn_points_referral_appeal.DecidedAtUtc IS '独立申诉裁决时间（UTC）';
COMMENT ON COLUMN fn_points_referral_appeal.PaidAtUtc IS '补差核销时间（UTC）';
COMMENT ON COLUMN fn_points_referral_appeal.RetryAfterUtc IS '失败的补差工单下次可扫描时间（UTC）';
CREATE INDEX IX_fn_points_referral_appeal_TenantId_ProductCode_Statu_35dd133a ON fn_points_referral_appeal (TenantId, ProductCode, Status, DecidedAtUtc, Id);
CREATE INDEX IX_fn_points_referral_appeal_TenantId_ProductCode_Progr_c351a05f ON fn_points_referral_appeal (TenantId, ProductCode, ProgramId, CampaignId, Status);
