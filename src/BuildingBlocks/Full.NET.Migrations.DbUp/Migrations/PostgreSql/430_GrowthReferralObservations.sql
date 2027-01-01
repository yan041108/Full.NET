-- 430：按原归属封存观察结果，并按可信水位扫描可封存的预占申请。
CREATE TABLE IF NOT EXISTS fn_growth_referral_observation (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    Qualified int NOT NULL,
    MilestoneFlags int NOT NULL,
    ActiveDays int NOT NULL,
    InviterPoints int NOT NULL,
    RecipientPoints int NOT NULL,
    EvidenceJson varchar(4000) NOT NULL,
    VerifiedAtUtc timestamptz(6) NOT NULL,
    CONSTRAINT PK_fn_growth_referral_observation PRIMARY KEY (Id)
);
CREATE INDEX IF NOT EXISTS IX_fn_growth_referral_commitment_TenantId_ProductCode_A_bce372f9 ON fn_growth_referral_commitment (TenantId, ProductCode, AdmissionVersion, HoldUntilUtc, Id);
COMMENT ON TABLE fn_growth_referral_observation IS '推广观察期不可变核验结果';
COMMENT ON COLUMN fn_growth_referral_observation.Id IS '原推广绑定标识，也是核验去重键';
COMMENT ON COLUMN fn_growth_referral_observation.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_growth_referral_observation.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_growth_referral_observation.Qualified IS '必需里程碑是否齐备';
COMMENT ON COLUMN fn_growth_referral_observation.MilestoneFlags IS '去重后的核验里程碑位图';
COMMENT ON COLUMN fn_growth_referral_observation.ActiveDays IS '观察窗口内不同 UTC 活跃日数';
COMMENT ON COLUMN fn_growth_referral_observation.InviterPoints IS '推广人候选积分';
COMMENT ON COLUMN fn_growth_referral_observation.RecipientPoints IS '新人活动候选积分';
COMMENT ON COLUMN fn_growth_referral_observation.EvidenceJson IS '入选产品原件标识、种类、发生及收件时间快照';
COMMENT ON COLUMN fn_growth_referral_observation.VerifiedAtUtc IS '观察期核验封存时间（UTC）';
