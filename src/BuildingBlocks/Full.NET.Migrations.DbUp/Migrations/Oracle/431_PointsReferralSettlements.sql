-- 431：推广预占双边结算原始回执。
CREATE TABLE fn_points_referral_settlement (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ProductCode VARCHAR2(48 CHAR) NOT NULL,
    Qualified NUMBER(10) NOT NULL,
    InviterIssued NUMBER(19) NOT NULL,
    RecipientIssued NUMBER(19) NOT NULL,
    InviterGrantId RAW(16) NULL,
    RecipientGrantId RAW(16) NULL,
    VerifiedAtUtc TIMESTAMP(6) NOT NULL,
    SettledAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_points_referral_settlement PRIMARY KEY (Id)
);
COMMENT ON TABLE fn_points_referral_settlement IS '推广预占双边结算原始回执';
COMMENT ON COLUMN fn_points_referral_settlement.Id IS '原推广绑定标识，也是结算去重键';
COMMENT ON COLUMN fn_points_referral_settlement.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_referral_settlement.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_points_referral_settlement.Qualified IS '核验是否满足活动奖励条件';
COMMENT ON COLUMN fn_points_referral_settlement.InviterIssued IS '推广人实际发放积分';
COMMENT ON COLUMN fn_points_referral_settlement.RecipientIssued IS '新人实际发放活动积分';
COMMENT ON COLUMN fn_points_referral_settlement.InviterGrantId IS '推广人发放单标识';
COMMENT ON COLUMN fn_points_referral_settlement.RecipientGrantId IS '新人活动发放单标识';
COMMENT ON COLUMN fn_points_referral_settlement.VerifiedAtUtc IS '原观察核验封存时间（UTC）';
COMMENT ON COLUMN fn_points_referral_settlement.SettledAtUtc IS '积分结算完成时间（UTC）';
