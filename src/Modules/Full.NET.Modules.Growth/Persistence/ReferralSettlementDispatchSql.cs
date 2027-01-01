using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal static class ReferralSettlementDispatchSql
{
    private const string Ready = """
        SELECT o.Id FROM fn_growth_referral_observation o
        WHERE o.TenantId = @TenantId AND o.ProductCode = @ProductCode AND NOT EXISTS (
            SELECT 1 FROM fn_growth_referral_dispatch d
            WHERE d.TenantId = @TenantId AND d.ProductCode = @ProductCode AND d.Id = o.Id)
        AND NOT EXISTS (
            SELECT 1 FROM fn_growth_referral_review r
            WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.Id = o.Id AND r.Status = 'Pending')
        ORDER BY o.VerifiedAtUtc, o.Id
        """;

    internal static readonly SqlStatement ReadyFetch = new("growth.referral_settlement_dispatch_fetch",
        Ready + " OFFSET 0 ROWS FETCH NEXT 25 ROWS ONLY", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ReadyLimit = new("growth.referral_settlement_dispatch_limit",
        Ready + " LIMIT 25", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Claim = new("growth.referral_settlement_dispatch_claim", """
        INSERT INTO fn_growth_referral_dispatch (Id, TenantId, ProductCode, RequestedAtUtc)
        SELECT o.Id, o.TenantId, o.ProductCode, @RequestedAtUtc FROM fn_growth_referral_observation o
        WHERE o.TenantId = @TenantId AND o.ProductCode = @ProductCode AND o.Id = @Id AND NOT EXISTS (
            SELECT 1 FROM fn_growth_referral_dispatch d
            WHERE d.TenantId = @TenantId AND d.ProductCode = @ProductCode AND d.Id = o.Id)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
