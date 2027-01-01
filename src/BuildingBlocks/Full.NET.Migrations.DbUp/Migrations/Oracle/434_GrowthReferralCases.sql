-- 434：推广灰名单复核及申诉裁决。
CREATE TABLE fn_growth_referral_review (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    Status VARCHAR2(24 CHAR) NOT NULL,
    FlaggedById RAW(16) NULL,
    Reason VARCHAR2(240 CHAR) NULL,
    FlaggedAtUtc TIMESTAMP(6) NULL,
    ReviewerId RAW(16) NULL,
    Note VARCHAR2(240 CHAR) NULL,
    ReviewedAtUtc TIMESTAMP(6) NULL,
    CONSTRAINT PK_fn_growth_referral_review PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_growth_referral_review IS '推广结算灰名单复核记录';
COMMENT ON COLUMN fn_growth_referral_review.Id IS '原推广绑定标识，也是结算与灰名单竞争键';
COMMENT ON COLUMN fn_growth_referral_review.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_referral_review.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_review.Status IS '灰名单复核或自动结算状态';
COMMENT ON COLUMN fn_growth_referral_review.FlaggedById IS '登记灰名单的经办账号';
COMMENT ON COLUMN fn_growth_referral_review.Reason IS '内部风控登记原因';
COMMENT ON COLUMN fn_growth_referral_review.FlaggedAtUtc IS '灰名单登记时间（UTC）';
COMMENT ON COLUMN fn_growth_referral_review.ReviewerId IS '独立风控审核人账号';
COMMENT ON COLUMN fn_growth_referral_review.Note IS '风控裁决依据';
COMMENT ON COLUMN fn_growth_referral_review.ReviewedAtUtc IS '风控裁决时间（UTC）';
CREATE TABLE fn_growth_referral_appeal (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    BindingId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    Reason VARCHAR2(240 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    Status VARCHAR2(24 CHAR) NOT NULL,
    ReviewerId RAW(16) NULL,
    Note VARCHAR2(240 CHAR) NULL,
    ReviewedAtUtc TIMESTAMP(6) NULL,
    InviterEntitled NUMBER(10) NOT NULL,
    RecipientEntitled NUMBER(10) NOT NULL,
    EvidenceJson VARCHAR2(4000 CHAR) NULL,
    CONSTRAINT PK_fn_growth_referral_appeal PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_appeal_TenantId_ProductCode_BindingId UNIQUE (TenantId, ProductCode, BindingId)
);
COMMENT ON TABLE fn_growth_referral_appeal IS '推广绑定的申诉与补差裁决';
COMMENT ON COLUMN fn_growth_referral_appeal.Id IS '申诉主键，也是补差原单标识';
COMMENT ON COLUMN fn_growth_referral_appeal.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_referral_appeal.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_appeal.BindingId IS '原推广绑定标识';
COMMENT ON COLUMN fn_growth_referral_appeal.UserId IS '发起申诉的原受益账号';
COMMENT ON COLUMN fn_growth_referral_appeal.Reason IS '申请人说明';
COMMENT ON COLUMN fn_growth_referral_appeal.CreatedAtUtc IS '申诉受理时间（UTC）';
COMMENT ON COLUMN fn_growth_referral_appeal.Status IS '申诉审批状态';
COMMENT ON COLUMN fn_growth_referral_appeal.ReviewerId IS '独立申诉审核人账号';
COMMENT ON COLUMN fn_growth_referral_appeal.Note IS '向申请人披露的裁决依据';
COMMENT ON COLUMN fn_growth_referral_appeal.ReviewedAtUtc IS '申诉裁决时间（UTC）';
COMMENT ON COLUMN fn_growth_referral_appeal.InviterEntitled IS '裁决后推广人累计应得积分';
COMMENT ON COLUMN fn_growth_referral_appeal.RecipientEntitled IS '裁决后新人累计应得活动积分';
COMMENT ON COLUMN fn_growth_referral_appeal.EvidenceJson IS '裁决采用的可信补差证据及完整性水位';
