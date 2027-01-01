-- 429：按租户产品定位到期匿名凭证，并以来源键检查历史归属引用。
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND name = N'IX_fn_growth_referral_source_TenantId_ProductCode_Confi_0f061ab5')
    CREATE INDEX IX_fn_growth_referral_source_TenantId_ProductCode_Confi_0f061ab5 ON fn_growth_referral_source (TenantId, ProductCode, ConfirmedAtUtc, ExpiresAtUtc, Id);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_referral') AND name = N'IX_fn_growth_referral_TenantId_ProductCode_SourceId')
    CREATE INDEX IX_fn_growth_referral_TenantId_ProductCode_SourceId ON fn_growth_referral (TenantId, ProductCode, SourceId);
