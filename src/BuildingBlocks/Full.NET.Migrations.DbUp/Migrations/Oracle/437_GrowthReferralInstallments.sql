-- 437：推广分次核验进度与不可变原件。
CREATE TABLE fn_growth_referral_progress (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    ThroughUtc TIMESTAMP(6) NOT NULL,
    InviterTarget NUMBER(10) NOT NULL,
    RecipientTarget NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_growth_referral_progress PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_growth_referral_progress IS '可信产品推广核验的水位和累计投递进度';
COMMENT ON COLUMN fn_growth_referral_progress.Id IS '原推广绑定标识';
COMMENT ON COLUMN fn_growth_referral_progress.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_referral_progress.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_progress.ThroughUtc IS '已核对的可信收件水位（UTC）';
COMMENT ON COLUMN fn_growth_referral_progress.InviterTarget IS '推广人已投递累计候选积分';
COMMENT ON COLUMN fn_growth_referral_progress.RecipientTarget IS '新人已投递累计候选积分';
CREATE TABLE fn_growth_referral_installment (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    BindingId RAW(16) NOT NULL,
    InviterTarget NUMBER(10) NOT NULL,
    RecipientTarget NUMBER(10) NOT NULL,
    ThroughUtc TIMESTAMP(6) NOT NULL,
    VerifiedAtUtc TIMESTAMP(6) NOT NULL,
    EvidenceJson VARCHAR2(4000 CHAR) NOT NULL,
    CONSTRAINT PK_fn_growth_referral_installment PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_growth_referral_installment IS '原推广绑定的分次核验不可变原件';
COMMENT ON COLUMN fn_growth_referral_installment.Id IS '记录标识';
COMMENT ON COLUMN fn_growth_referral_installment.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_referral_installment.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_installment.BindingId IS '原推广绑定标识';
COMMENT ON COLUMN fn_growth_referral_installment.InviterTarget IS '推广人累计候选积分';
COMMENT ON COLUMN fn_growth_referral_installment.RecipientTarget IS '新人累计候选积分';
COMMENT ON COLUMN fn_growth_referral_installment.ThroughUtc IS '可信产品事实收件水位（UTC）';
COMMENT ON COLUMN fn_growth_referral_installment.VerifiedAtUtc IS '本次分段核验时间（UTC）';
COMMENT ON COLUMN fn_growth_referral_installment.EvidenceJson IS '本批核验采用的稳定原件与水位';
