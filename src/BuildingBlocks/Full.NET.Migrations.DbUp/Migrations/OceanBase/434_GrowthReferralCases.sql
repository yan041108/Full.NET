-- 434：推广灰名单复核及申诉裁决。
CREATE TABLE IF NOT EXISTS fn_growth_referral_review (
    Id binary(16) NOT NULL COMMENT '原推广绑定标识，也是结算与灰名单竞争键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    Status varchar(24) NOT NULL COMMENT '灰名单复核或自动结算状态',
    FlaggedById binary(16) NULL COMMENT '登记灰名单的经办账号',
    Reason varchar(240) NULL COMMENT '内部风控登记原因',
    FlaggedAtUtc datetime(6) NULL COMMENT '灰名单登记时间（UTC）',
    ReviewerId binary(16) NULL COMMENT '独立风控审核人账号',
    Note varchar(240) NULL COMMENT '风控裁决依据',
    ReviewedAtUtc datetime(6) NULL COMMENT '风控裁决时间（UTC）',
    CONSTRAINT PK_fn_growth_referral_review PRIMARY KEY (Id)
) COMMENT='推广结算灰名单复核记录' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS fn_growth_referral_appeal (
    Id binary(16) NOT NULL COMMENT '申诉主键，也是补差原单标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    BindingId binary(16) NOT NULL COMMENT '原推广绑定标识',
    UserId binary(16) NOT NULL COMMENT '发起申诉的原受益账号',
    Reason varchar(240) NOT NULL COMMENT '申请人说明',
    CreatedAtUtc datetime(6) NOT NULL COMMENT '申诉受理时间（UTC）',
    Status varchar(24) NOT NULL COMMENT '申诉审批状态',
    ReviewerId binary(16) NULL COMMENT '独立申诉审核人账号',
    Note varchar(240) NULL COMMENT '向申请人披露的裁决依据',
    ReviewedAtUtc datetime(6) NULL COMMENT '申诉裁决时间（UTC）',
    InviterEntitled int NOT NULL COMMENT '裁决后推广人累计应得积分',
    RecipientEntitled int NOT NULL COMMENT '裁决后新人累计应得活动积分',
    EvidenceJson varchar(4000) NULL COMMENT '裁决采用的可信补差证据及完整性水位',
    CONSTRAINT PK_fn_growth_referral_appeal PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_referral_appeal_TenantId_ProductCode_BindingId UNIQUE (TenantId, ProductCode, BindingId)
) COMMENT='推广绑定的申诉与补差裁决' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
