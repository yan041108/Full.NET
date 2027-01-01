-- 428：按租户产品和 UTC 时间段扫描来源与归属，避免渠道报表扫描完整历史。
DROP PROCEDURE IF EXISTS fn_growth_referral_channel_indexes;
DELIMITER $$
CREATE PROCEDURE fn_growth_referral_channel_indexes()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_referral_source' AND INDEX_NAME = 'IX_fn_growth_referral_source_TenantId_ProductCode_Recei_953692e4') THEN
        CREATE INDEX IX_fn_growth_referral_source_TenantId_ProductCode_Recei_953692e4 ON fn_growth_referral_source (TenantId, ProductCode, ReceivedAtUtc, LinkId);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_referral' AND INDEX_NAME = 'IX_fn_growth_referral_TenantId_ProductCode_BoundAtUtc_C_7b05e33b') THEN
        CREATE INDEX IX_fn_growth_referral_TenantId_ProductCode_BoundAtUtc_C_7b05e33b ON fn_growth_referral (TenantId, ProductCode, BoundAtUtc, ChannelNo, InviterId);
    END IF;
END$$
DELIMITER ;
CALL fn_growth_referral_channel_indexes();
DROP PROCEDURE IF EXISTS fn_growth_referral_channel_indexes;
