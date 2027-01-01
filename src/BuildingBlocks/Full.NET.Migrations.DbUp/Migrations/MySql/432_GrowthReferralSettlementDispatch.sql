-- 432：推广观察期结算投递记录。
CREATE TABLE IF NOT EXISTS fn_growth_referral_dispatch (
    Id binary(16) NOT NULL COMMENT '原推广绑定标识，也是投递去重键',
    TenantId binary(16) NOT NULL COMMENT '所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '可信产品编码',
    RequestedAtUtc datetime(6) NOT NULL COMMENT '结算事件进入 Outbox 的时间（UTC）',
    CONSTRAINT PK_fn_growth_referral_dispatch PRIMARY KEY (Id)
) COMMENT='推广观察期结算投递记录' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
DROP PROCEDURE IF EXISTS fn_growth_referral_dispatch_index;
DELIMITER $$
CREATE PROCEDURE fn_growth_referral_dispatch_index()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_referral_observation' AND INDEX_NAME = 'IX_fn_growth_referral_observation_TenantId_ProductCode__08960085') THEN
        CREATE INDEX IX_fn_growth_referral_observation_TenantId_ProductCode__08960085 ON fn_growth_referral_observation (TenantId, ProductCode, VerifiedAtUtc, Id);
    END IF;
END$$
DELIMITER ;
CALL fn_growth_referral_dispatch_index();
DROP PROCEDURE IF EXISTS fn_growth_referral_dispatch_index;
