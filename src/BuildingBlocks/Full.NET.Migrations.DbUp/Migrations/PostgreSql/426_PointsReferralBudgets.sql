-- 426：积分侧独立记录双边预算预占及释放结果。
CREATE TABLE IF NOT EXISTS fn_points_referral_commitment (
    Id uuid NOT NULL,
    TenantId uuid NOT NULL,
    ProductCode varchar(48) NOT NULL,
    ProgramId uuid NOT NULL,
    CampaignId uuid NOT NULL,
    InviterId uuid NOT NULL,
    RecipientId uuid NOT NULL,
    InviterParticipantId uuid NOT NULL,
    AdmissionVersion int NOT NULL,
    ActivityDay int NOT NULL,
    HoldUntilUtc timestamptz(6) NOT NULL,
    InviterPoints bigint NOT NULL,
    RecipientPoints bigint NOT NULL,
    InviterBudget bigint NOT NULL,
    RecipientBudget bigint NOT NULL,
    Status varchar(16) NOT NULL,
    ReleasedAtUtc timestamptz(6) NULL,
    CONSTRAINT PK_fn_points_referral_commitment PRIMARY KEY (Id)
);
CREATE INDEX IF NOT EXISTS IX_fn_points_referral_commitment_TenantId_ProductCode_CampaignId ON fn_points_referral_commitment (TenantId, ProductCode, CampaignId);
CREATE INDEX IF NOT EXISTS IX_fn_points_referral_commitment_TenantId_ProductCode_I_abb7c201 ON fn_points_referral_commitment (TenantId, ProductCode, InviterParticipantId, ActivityDay);
CREATE INDEX IF NOT EXISTS IX_fn_points_referral_commitment_TenantId_ProductCode_S_6f1d1631 ON fn_points_referral_commitment (TenantId, ProductCode, Status, HoldUntilUtc);
CREATE INDEX IF NOT EXISTS IX_fn_points_referral_commitment_TenantId_ProductCode_P_f03633e5 ON fn_points_referral_commitment (TenantId, ProductCode, ProgramId, Status);
COMMENT ON TABLE fn_points_referral_commitment IS 'Points 推广双边预算预占结果';
COMMENT ON COLUMN fn_points_referral_commitment.Id IS '原推广绑定标识，也是预占去重键';
COMMENT ON COLUMN fn_points_referral_commitment.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_points_referral_commitment.ProductCode IS '可信产品编码';
COMMENT ON COLUMN fn_points_referral_commitment.ProgramId IS '原积分计划标识';
COMMENT ON COLUMN fn_points_referral_commitment.CampaignId IS '推广活动不可变版本标识';
COMMENT ON COLUMN fn_points_referral_commitment.InviterId IS '推广人账号标识';
COMMENT ON COLUMN fn_points_referral_commitment.RecipientId IS '新人账号标识';
COMMENT ON COLUMN fn_points_referral_commitment.InviterParticipantId IS '推广人产品参与者标识';
COMMENT ON COLUMN fn_points_referral_commitment.AdmissionVersion IS '绑定时的准入版本';
COMMENT ON COLUMN fn_points_referral_commitment.ActivityDay IS '绑定所在的 UTC 活动日';
COMMENT ON COLUMN fn_points_referral_commitment.HoldUntilUtc IS '预占终止时间（UTC）';
COMMENT ON COLUMN fn_points_referral_commitment.InviterPoints IS '单次推广人预占积分';
COMMENT ON COLUMN fn_points_referral_commitment.RecipientPoints IS '单次新人活动预占积分';
COMMENT ON COLUMN fn_points_referral_commitment.InviterBudget IS '活动推广人预算上限';
COMMENT ON COLUMN fn_points_referral_commitment.RecipientBudget IS '活动新人预算上限';
COMMENT ON COLUMN fn_points_referral_commitment.Status IS '预算受理或释放状态';
COMMENT ON COLUMN fn_points_referral_commitment.ReleasedAtUtc IS '实际释放时间（UTC）';
