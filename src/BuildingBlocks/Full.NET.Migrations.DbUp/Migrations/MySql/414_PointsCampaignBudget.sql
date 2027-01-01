-- 414：按不可变活动版本记录奖励来源和额度，非每日任务申请不占用活动预算。
DROP PROCEDURE IF EXISTS fn_points_campaign_limit;
DELIMITER $$
CREATE PROCEDURE fn_points_campaign_limit()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_grant_request' AND COLUMN_NAME = 'CampaignId') THEN
        ALTER TABLE fn_points_grant_request ADD COLUMN CampaignId binary(16) NULL COMMENT '每日任务所属活动版本标识';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_grant_request' AND COLUMN_NAME = 'CampaignLimit') THEN
        ALTER TABLE fn_points_grant_request ADD COLUMN CampaignLimit bigint NULL COMMENT '受理时的活动积分上限';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_points_grant_request' AND INDEX_NAME = 'IX_fn_points_grant_request_TenantId_CampaignId') THEN
        CREATE INDEX IX_fn_points_grant_request_TenantId_CampaignId ON fn_points_grant_request (TenantId, CampaignId);
    END IF;
END$$
DELIMITER ;
CALL fn_points_campaign_limit();
DROP PROCEDURE IF EXISTS fn_points_campaign_limit;
