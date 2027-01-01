-- 428：按租户产品和 UTC 时间段扫描来源与归属，避免渠道报表扫描完整历史。
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_referral_source') AND name = N'IX_fn_growth_referral_source_TenantId_ProductCode_Recei_953692e4')
    CREATE INDEX IX_fn_growth_referral_source_TenantId_ProductCode_Recei_953692e4 ON fn_growth_referral_source (TenantId, ProductCode, ReceivedAtUtc, LinkId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fn_growth_referral') AND name = N'IX_fn_growth_referral_TenantId_ProductCode_BoundAtUtc_C_7b05e33b')
    CREATE INDEX IX_fn_growth_referral_TenantId_ProductCode_BoundAtUtc_C_7b05e33b ON fn_growth_referral (TenantId, ProductCode, BoundAtUtc, ChannelNo, InviterId);
