using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record ReferralLinkRow(Guid Id, Guid ApplicationId, Guid UserId, int ChannelNo, int Version,
    int ApprovalVersion, Guid RequestId, string ProtectedCode, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc);
internal sealed record ReferralLookup(Guid Id, Guid ApplicationId, Guid UserId, int ChannelNo, int ApprovalVersion);

/// <summary>保留每次签发记录。公开预览只匹配当前租户产品中仍有效的最新摘要。</summary>
internal static class ReferralLinkSql
{
    internal static readonly SqlStatement Latest = new(
        "growth.referral_latest", """
        SELECT r.Id, r.ApplicationId, r.UserId, r.ChannelNo, r.Version, r.ApprovalVersion, r.RequestId, r.ProtectedCode, r.CreatedAtUtc, r.ExpiresAtUtc, r.RevokedAtUtc
        FROM fn_growth_referral_link r
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.ApplicationId = @ApplicationId AND r.UserId = @UserId AND NOT EXISTS (SELECT 1 FROM fn_growth_referral_link n
            WHERE n.TenantId = r.TenantId AND n.ProductCode = r.ProductCode AND n.ApplicationId = r.ApplicationId
                AND n.ChannelNo = r.ChannelNo AND n.Version > r.Version)
        ORDER BY r.ChannelNo
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ByKey = new(
        "growth.referral_by_key", """
        SELECT r.Id, r.ApplicationId, r.UserId, r.ChannelNo, r.Version, r.ApprovalVersion, r.RequestId, r.ProtectedCode, r.CreatedAtUtc, r.ExpiresAtUtc, r.RevokedAtUtc
        FROM fn_growth_referral_link r
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.RequestId = @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ById = new(
        "growth.referral_by_id", """
        SELECT r.Id, r.ApplicationId, r.UserId, r.ChannelNo, r.Version, r.ApprovalVersion, r.RequestId, r.ProtectedCode, r.CreatedAtUtc, r.ExpiresAtUtc, r.RevokedAtUtc
        FROM fn_growth_referral_link r
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.Id = @Id AND r.UserId = @UserId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Resolve = new(
        "growth.referral_resolve", """
        SELECT r.Id, r.ApplicationId, r.UserId, r.ChannelNo, r.ApprovalVersion
        FROM fn_growth_referral_link r
        JOIN fn_growth_promoter_application a ON a.TenantId = r.TenantId AND a.ProductCode = r.ProductCode
            AND a.Id = r.ApplicationId AND a.UserId = r.UserId AND a.Version = r.ApprovalVersion AND a.Status = 'Approved'
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.CodeHash = @CodeHash AND r.RevokedAtUtc IS NULL
            AND r.ExpiresAtUtc > @NowUtc AND NOT EXISTS (SELECT 1 FROM fn_growth_referral_link n
            WHERE n.TenantId = r.TenantId AND n.ProductCode = r.ProductCode AND n.ApplicationId = r.ApplicationId
                AND n.ChannelNo = r.ChannelNo AND n.Version > r.Version)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ResolveId = new(
        "growth.referral_resolve_id", """
        SELECT r.Id, r.ApplicationId, r.UserId, r.ChannelNo, r.ApprovalVersion
        FROM fn_growth_referral_link r
        JOIN fn_growth_promoter_application a ON a.TenantId = r.TenantId AND a.ProductCode = r.ProductCode
            AND a.Id = r.ApplicationId AND a.UserId = r.UserId AND a.Version = r.ApprovalVersion AND a.Status = 'Approved'
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.Id = @Id AND r.RevokedAtUtc IS NULL
            AND r.ExpiresAtUtc > @NowUtc AND NOT EXISTS (SELECT 1 FROM fn_growth_referral_link n
            WHERE n.TenantId = r.TenantId AND n.ProductCode = r.ProductCode AND n.ApplicationId = r.ApplicationId
                AND n.ChannelNo = r.ChannelNo AND n.Version > r.Version)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new(
        "growth.referral_insert", """
        INSERT INTO fn_growth_referral_link
            (Id, TenantId, ProductCode, ApplicationId, UserId, ChannelNo, Version, ApprovalVersion,
             RequestId, CodeHash, ProtectedCode, CreatedAtUtc, ExpiresAtUtc)
        SELECT @Id, a.TenantId, a.ProductCode, a.Id, a.UserId, @ChannelNo, @Version, a.Version,
            @RequestId, @CodeHash, @ProtectedCode, @CreatedAtUtc, @ExpiresAtUtc
        FROM fn_growth_promoter_application a
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.Id = @ApplicationId
            AND a.UserId = @UserId AND a.Version = @ApprovalVersion AND a.Status = 'Approved'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Revoke = new(
        "growth.referral_revoke", """
        UPDATE fn_growth_referral_link SET RevokedAtUtc = @NowUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
            AND UserId = @UserId AND RevokedAtUtc IS NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
