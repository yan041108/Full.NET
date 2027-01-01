-- 429：按租户产品定位到期匿名凭证，并以来源键检查历史归属引用。
DROP PROCEDURE IF EXISTS fn_growth_referral_retention_indexes;
DELIMITER $$
CREATE PROCEDURE fn_growth_referral_retention_indexes()
BEGIN
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_referral_source' AND INDEX_NAME = 'IX_fn_growth_referral_source_TenantId_ProductCode_Confi_0f061ab5') THEN
        CREATE INDEX IX_fn_growth_referral_source_TenantId_ProductCode_Confi_0f061ab5 ON fn_growth_referral_source (TenantId, ProductCode, ConfirmedAtUtc, ExpiresAtUtc, Id);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'fn_growth_referral' AND INDEX_NAME = 'IX_fn_growth_referral_TenantId_ProductCode_SourceId') THEN
        CREATE INDEX IX_fn_growth_referral_TenantId_ProductCode_SourceId ON fn_growth_referral (TenantId, ProductCode, SourceId);
    END IF;
END$$
DELIMITER ;
CALL fn_growth_referral_retention_indexes();
DROP PROCEDURE IF EXISTS fn_growth_referral_retention_indexes;
