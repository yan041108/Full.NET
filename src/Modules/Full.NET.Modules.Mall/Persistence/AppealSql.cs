using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Mall.Persistence;

internal sealed record AppealRow(Guid Id, Guid OrderId, Guid UserId, string Reason, DateTimeOffset CreatedAtUtc,
    Guid? ReviewerId, string? Outcome, string? ReviewNote, string Status, long Price, int AdmissionVersion, string Title);

/// <summary>申诉只关联本产品原单。本人查询按账号约束，运营队列不投影读物正文。</summary>
internal static class AppealSql
{
    internal static readonly SqlStatement Create = new(
        "mall.appeal_create", """
        INSERT INTO fn_mall_appeal (Id, TenantId, ProductCode, OrderId, UserId, Reason, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @OrderId, @UserId, @Reason, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Review = new(
        "mall.appeal_review", """
        UPDATE fn_mall_appeal SET ReviewerId = @ReviewerId, Outcome = @Outcome, ReviewNote = @ReviewNote, ReviewedAtUtc = @ReviewedAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
            AND UserId <> @ReviewerId AND ReviewerId IS NULL AND Outcome IS NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Approved = new(
        "mall.appeal_approved", """
        SELECT Id FROM fn_mall_appeal
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND OrderId = @OrderId AND UserId = @UserId
            AND ReviewerId <> UserId AND Outcome = 'Approve' AND ReviewNote IS NOT NULL AND ReviewedAtUtc IS NOT NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Mine = new(
        "mall.appeal_mine", """
        SELECT a.Id, a.OrderId, a.UserId, a.Reason, a.CreatedAtUtc, a.ReviewerId, a.Outcome, a.ReviewNote,
            r.Status, r.Price, r.AdmissionVersion, s.Title
        FROM fn_mall_appeal a
        JOIN fn_mall_redemption r ON r.TenantId = a.TenantId AND r.ProductCode = a.ProductCode AND r.Id = a.OrderId AND r.UserId = a.UserId
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.UserId = @UserId AND a.OrderId = @OrderId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ById = new(
        "mall.appeal_by_id", """
        SELECT a.Id, a.OrderId, a.UserId, a.Reason, a.CreatedAtUtc, a.ReviewerId, a.Outcome, a.ReviewNote,
            r.Status, r.Price, r.AdmissionVersion, s.Title
        FROM fn_mall_appeal a
        JOIN fn_mall_redemption r ON r.TenantId = a.TenantId AND r.ProductCode = a.ProductCode AND r.Id = a.OrderId AND r.UserId = a.UserId
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Fetch = new(
        "mall.appeal_fetch", """
        SELECT a.Id, a.OrderId, a.UserId, a.Reason, a.CreatedAtUtc, a.ReviewerId, a.Outcome, a.ReviewNote,
            r.Status, r.Price, r.AdmissionVersion, s.Title
        FROM fn_mall_appeal a
        JOIN fn_mall_redemption r ON r.TenantId = a.TenantId AND r.ProductCode = a.ProductCode AND r.Id = a.OrderId AND r.UserId = a.UserId
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode
        ORDER BY CASE WHEN a.Outcome IS NULL THEN 0 ELSE 1 END, a.CreatedAtUtc, a.Id OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Limit = new(
        "mall.appeal_limit", """
        SELECT a.Id, a.OrderId, a.UserId, a.Reason, a.CreatedAtUtc, a.ReviewerId, a.Outcome, a.ReviewNote,
            r.Status, r.Price, r.AdmissionVersion, s.Title
        FROM fn_mall_appeal a
        JOIN fn_mall_redemption r ON r.TenantId = a.TenantId AND r.ProductCode = a.ProductCode AND r.Id = a.OrderId AND r.UserId = a.UserId
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode
        ORDER BY CASE WHEN a.Outcome IS NULL THEN 0 ELSE 1 END, a.CreatedAtUtc, a.Id LIMIT 20 OFFSET @Skip
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
