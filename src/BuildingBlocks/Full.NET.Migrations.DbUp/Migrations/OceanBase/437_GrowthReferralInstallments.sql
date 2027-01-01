-- 437：推广分次核验进度与不可变原件。
CREATE TABLE IF NOT EXISTS fn_growth_referral_progress (
    Id binary(16) NOT NULL COMMENT '原推广绑定标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    ThroughUtc datetime(6) NOT NULL COMMENT '已核对的可信收件水位（UTC）',
    InviterTarget int NOT NULL COMMENT '推广人已投递累计候选积分',
    RecipientTarget int NOT NULL COMMENT '新人已投递累计候选积分',
    CONSTRAINT PK_fn_growth_referral_progress PRIMARY KEY (Id)
) COMMENT='可信产品推广核验的水位和累计投递进度' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
CREATE TABLE IF NOT EXISTS fn_growth_referral_installment (
    Id binary(16) NOT NULL COMMENT '记录标识',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    BindingId binary(16) NOT NULL COMMENT '原推广绑定标识',
    InviterTarget int NOT NULL COMMENT '推广人累计候选积分',
    RecipientTarget int NOT NULL COMMENT '新人累计候选积分',
    ThroughUtc datetime(6) NOT NULL COMMENT '可信产品事实收件水位（UTC）',
    VerifiedAtUtc datetime(6) NOT NULL COMMENT '本次分段核验时间（UTC）',
    EvidenceJson varchar(4000) NOT NULL COMMENT '本批核验采用的稳定原件与水位',
    CONSTRAINT PK_fn_growth_referral_installment PRIMARY KEY (Id)
) COMMENT='原推广绑定的分次核验不可变原件' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
