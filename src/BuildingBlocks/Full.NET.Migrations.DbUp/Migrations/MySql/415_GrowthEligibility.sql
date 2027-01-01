-- 415：每日任务可限定产品地域并共享互斥名额，旧活动保留原独立计奖方式。
CREATE TABLE IF NOT EXISTS fn_growth_daily_slot (
    Id binary(16) NOT NULL COMMENT '互斥名额标识',
    TenantId binary(16) NOT NULL COMMENT '活动所属租户标识',
    ProductCode varchar(48) NOT NULL COMMENT '受信产品编码',
    UserId binary(16) NOT NULL COMMENT '参与账号标识',
    ActivityDate int NOT NULL COMMENT '固定时区的活动日',
    Kind varchar(24) NOT NULL COMMENT '取得名额的任务类型',
    SourceId binary(16) NOT NULL COMMENT '取得名额的业务凭证',
    RuleVersion int NOT NULL COMMENT '取得名额的活动版本',
    CONSTRAINT PK_fn_growth_daily_slot PRIMARY KEY (Id),
    CONSTRAINT UX_fn_growth_daily_slot_TenantId_ProductCode_UserId_ActivityDate UNIQUE (TenantId, ProductCode, UserId, ActivityDate)
) COMMENT='每日任务互斥组名额与原始凭证' ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
DROP PROCEDURE IF EXISTS fn_growth_campaign_eligibility;
DELIMITER $$
CREATE PROCEDURE fn_growth_campaign_eligibility()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_campaign' AND COLUMN_NAME = 'RegionCode') THEN
        ALTER TABLE fn_growth_campaign ADD COLUMN RegionCode varchar(16) NULL COMMENT '活动授权的产品地域编码';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_campaign' AND COLUMN_NAME = 'StackingMode') THEN
        ALTER TABLE fn_growth_campaign ADD COLUMN StackingMode varchar(24) DEFAULT 'Independent' NOT NULL COMMENT '每日任务互斥组规则';
    END IF;
END$$
DELIMITER ;
CALL fn_growth_campaign_eligibility();
DROP PROCEDURE IF EXISTS fn_growth_campaign_eligibility;
