-- 431：推广预占双边结算原始回执。
CREATE TABLE IF NOT EXISTS fn_points_referral_settlement (
    Id binary(16) NOT NULL COMMENT '原推广绑定标识，也是结算去重键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    Qualified int NOT NULL COMMENT '核验是否满足活动奖励条件',
    InviterIssued bigint NOT NULL COMMENT '推广人实际发放积分',
    RecipientIssued bigint NOT NULL COMMENT '新人实际发放活动积分',
    InviterGrantId binary(16) NULL COMMENT '推广人发放单标识',
    RecipientGrantId binary(16) NULL COMMENT '新人活动发放单标识',
    VerifiedAtUtc datetime(6) NOT NULL COMMENT '原观察核验封存时间（UTC）',
    SettledAtUtc datetime(6) NOT NULL COMMENT '积分结算完成时间（UTC）',
    CONSTRAINT PK_fn_points_referral_settlement PRIMARY KEY (Id)
) COMMENT='推广预占双边结算原始回执' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
