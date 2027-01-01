-- 430：按原归属封存观察结果，并按可信水位扫描可封存的预占申请。
CREATE TABLE IF NOT EXISTS fn_growth_referral_observation (
    Id binary(16) NOT NULL COMMENT '原推广绑定标识，也是核验去重键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    Qualified int NOT NULL COMMENT '必需里程碑是否齐备',
    MilestoneFlags int NOT NULL COMMENT '去重后的核验里程碑位图',
    ActiveDays int NOT NULL COMMENT '观察窗口内不同 UTC 活跃日数',
    InviterPoints int NOT NULL COMMENT '推广人候选积分',
    RecipientPoints int NOT NULL COMMENT '新人活动候选积分',
    EvidenceJson varchar(4000) NOT NULL COMMENT '入选产品原件标识、种类、发生及收件时间快照',
    VerifiedAtUtc datetime(6) NOT NULL COMMENT '观察期核验封存时间（UTC）',
    CONSTRAINT PK_fn_growth_referral_observation PRIMARY KEY (Id)
) COMMENT='推广观察期不可变核验结果' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
DROP PROCEDURE IF EXISTS fn_growth_referral_observation_index;
DELIMITER $$
CREATE PROCEDURE fn_growth_referral_observation_index()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_referral_commitment' AND INDEX_NAME = 'IX_fn_growth_referral_commitment_TenantId_ProductCode_A_bce372f9') THEN
        CREATE INDEX IX_fn_growth_referral_commitment_TenantId_ProductCode_A_bce372f9 ON fn_growth_referral_commitment (TenantId, ProductCode, AdmissionVersion, HoldUntilUtc, Id);
    END IF;
END$$
DELIMITER ;
CALL fn_growth_referral_observation_index();
DROP PROCEDURE IF EXISTS fn_growth_referral_observation_index;
