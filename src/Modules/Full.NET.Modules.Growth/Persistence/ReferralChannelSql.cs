using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed class ReferralChannelTotals
{
    public int ChannelNo { get; init; }
    public long Captured { get; init; }
    public long Attributed { get; init; }
    public long Requested { get; init; }
}

/// <summary>来源按登记时间，归属和相应申请按绑定时间归入渠道。</summary>
internal static class ReferralChannelSql
{
    internal static readonly SqlStatement Product = new("growth.referral_channels_product", CreateText("", ""), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Mine = new("growth.referral_channels_mine", CreateText("AND l.UserId = @OwnerId", "AND r.InviterId = @OwnerId"), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static string CreateText(string sourceOwner, string bindingOwner) => $"""
        SELECT stats.ChannelNo, SUM(stats.Captured) AS Captured,
            SUM(stats.Attributed) AS Attributed, SUM(stats.Requested) AS Requested
        FROM (
            SELECT l.ChannelNo, CAST(1 AS DECIMAL(19,0)) AS Captured,
                CAST(0 AS DECIMAL(19,0)) AS Attributed, CAST(0 AS DECIMAL(19,0)) AS Requested
            FROM fn_growth_referral_source s
            JOIN fn_growth_referral_link l ON l.TenantId = s.TenantId AND l.ProductCode = s.ProductCode AND l.Id = s.LinkId
            WHERE s.TenantId = @TenantId AND s.ProductCode = @ProductCode
                AND s.ReceivedAtUtc >= @FromUtc AND s.ReceivedAtUtc < @UntilUtc {sourceOwner}
            UNION ALL
            SELECT r.ChannelNo, CAST(0 AS DECIMAL(19,0)), CAST(1 AS DECIMAL(19,0)),
                CAST(CASE WHEN a.Id IS NULL THEN 0 ELSE 1 END AS DECIMAL(19,0))
            FROM fn_growth_referral r
            LEFT JOIN fn_growth_referral_commitment a ON a.TenantId = r.TenantId AND a.ProductCode = r.ProductCode AND a.Id = r.Id
            WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode
                AND r.BoundAtUtc >= @FromUtc AND r.BoundAtUtc < @UntilUtc {bindingOwner}
        ) stats
        GROUP BY stats.ChannelNo
        """;
}
