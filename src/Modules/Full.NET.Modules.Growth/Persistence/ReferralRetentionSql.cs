using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>只允许回收已到期、满保留期且从未关联的来源，归属引用也会再次查证。</summary>
internal static class ReferralRetentionSql
{
    internal const int BatchSize = 100;

    private const string Eligible = """
        TenantId = @TenantId AND ProductCode = @ProductCode
        AND ExpiresAtUtc <= @CutoffUtc AND ReceivedAtUtc <= @ReceivedThroughUtc
        AND ReceiverId IS NULL AND ParticipantId IS NULL AND ConfirmedAtUtc IS NULL
        AND NOT EXISTS (
            SELECT 1 FROM fn_growth_referral r
            WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode
                AND r.SourceId = fn_growth_referral_source.Id
        )
        """;

    internal static readonly SqlStatement DeleteFetch = new("growth.referral_source_prune_fetch", $"""
        DELETE FROM fn_growth_referral_source
        WHERE {Eligible} AND Id IN (
            SELECT Id FROM fn_growth_referral_source WHERE {Eligible}
            ORDER BY ExpiresAtUtc, Id OFFSET 0 ROWS FETCH NEXT {BatchSize} ROWS ONLY
        )
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DeleteLimit = new("growth.referral_source_prune_limit", $"""
        DELETE FROM fn_growth_referral_source
        WHERE {Eligible}
        ORDER BY ExpiresAtUtc, Id LIMIT {BatchSize}
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
