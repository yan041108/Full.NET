-- 413：未审批过独立额度的旧活动按零额度处理，已有预占仍可复核。
DROP PROCEDURE IF EXISTS fn_growth_campaign_limit;
DELIMITER $$
CREATE PROCEDURE fn_growth_campaign_limit()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_campaign' AND COLUMN_NAME = 'BudgetLimit') THEN
        ALTER TABLE fn_growth_campaign ADD COLUMN BudgetLimit bigint DEFAULT 0 NOT NULL COMMENT '独立复核的活动积分上限';
    END IF;
END$$
DELIMITER ;
CALL fn_growth_campaign_limit();
DROP PROCEDURE IF EXISTS fn_growth_campaign_limit;
