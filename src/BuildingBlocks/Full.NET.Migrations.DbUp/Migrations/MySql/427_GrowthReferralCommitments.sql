-- 427：增长侧保存与归属同事务写入的不可变预算原件。
CREATE TABLE IF NOT EXISTS fn_growth_referral_commitment (
    Id binary(16) NOT NULL COMMENT '原推广绑定标识，也是预占去重键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    ProgramId binary(16) NOT NULL COMMENT '原积分计划标识',
    CampaignId binary(16) NOT NULL COMMENT '推广活动不可变版本标识',
    InviterId binary(16) NOT NULL COMMENT '推广人账号标识',
    RecipientId binary(16) NOT NULL COMMENT '新人账号标识',
    InviterParticipantId binary(16) NOT NULL COMMENT '推广人产品参与者标识',
    AdmissionVersion int NOT NULL COMMENT '绑定时的准入版本',
    ActivityDay int NOT NULL COMMENT '绑定所在的 UTC 活动日',
    HoldUntilUtc datetime(6) NOT NULL COMMENT '预占终止时间（UTC）',
    InviterPoints bigint NOT NULL COMMENT '单次推广人预占积分',
    RecipientPoints bigint NOT NULL COMMENT '单次新人活动预占积分',
    InviterBudget bigint NOT NULL COMMENT '活动推广人预算上限',
    RecipientBudget bigint NOT NULL COMMENT '活动新人预算上限',
    CONSTRAINT PK_fn_growth_referral_commitment PRIMARY KEY (Id),
    INDEX IX_fn_growth_referral_commitment_TenantId_ProductCode_A_6e4df46c (TenantId, ProductCode, ActivityDay, Id)
) COMMENT='Growth 推广预算预占原件' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
