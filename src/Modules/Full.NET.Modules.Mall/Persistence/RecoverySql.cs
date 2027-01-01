using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Mall.Persistence;

internal sealed record RetryRecord(int AttemptNo, Guid ActorId, string OrderStatus, string PointsStatus,
    string Reason, DateTimeOffset CreatedAtUtc);

/// <summary>只在原订单仍处于预期阶段时追加处置记录。同订单、同序号只能有一个操作者入队。</summary>
internal static class RecoverySql
{
    internal static readonly SqlStatement Append = new(
        "mall.recovery_append", """
        INSERT INTO fn_mall_recovery (Id, TenantId, ProductCode, OrderId, AttemptNo, ActorId, OrderStatus, PointsStatus, Reason, CreatedAtUtc)
        SELECT @Id, TenantId, ProductCode, Id, @AttemptNo, @ActorId, Status, @PointsStatus, @Reason, @CreatedAtUtc
        FROM fn_mall_redemption
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @OrderId
            AND Status = @OrderStatus AND AdmissionVersion = @AdmissionVersion
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement OrdersFetch = new(
        "mall.recovery_orders_fetch", """
        SELECT r.Id, r.TenantId, r.ProductCode, r.ProgramId, r.UserId, r.RequestId, r.SkuId, r.SlotId, r.Version, r.AdmissionVersion, r.Price, r.Status, r.EvidenceId, r.CreatedAtUtc, s.Title
        FROM fn_mall_redemption r
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode
            AND r.Status IN ('Pending', 'Granted', 'Cancelling', 'Refunding', 'AppealRefunding')
        ORDER BY r.CreatedAtUtc, r.Id OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement OrdersLimit = new(
        "mall.recovery_orders_limit", """
        SELECT r.Id, r.TenantId, r.ProductCode, r.ProgramId, r.UserId, r.RequestId, r.SkuId, r.SlotId, r.Version, r.AdmissionVersion, r.Price, r.Status, r.EvidenceId, r.CreatedAtUtc, s.Title
        FROM fn_mall_redemption r
        JOIN fn_mall_sku s ON s.TenantId = r.TenantId AND s.ProductCode = r.ProductCode AND s.Id = r.SkuId
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode
            AND r.Status IN ('Pending', 'Granted', 'Cancelling', 'Refunding', 'AppealRefunding')
        ORDER BY r.CreatedAtUtc, r.Id LIMIT 20 OFFSET @Skip
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistoryFetch = new(
        "mall.recovery_history_fetch", """
        SELECT AttemptNo, ActorId, OrderStatus, PointsStatus, Reason, CreatedAtUtc
        FROM fn_mall_recovery WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND OrderId = @OrderId
        ORDER BY AttemptNo DESC OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistoryLimit = new(
        "mall.recovery_history_limit", """
        SELECT AttemptNo, ActorId, OrderStatus, PointsStatus, Reason, CreatedAtUtc
        FROM fn_mall_recovery WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND OrderId = @OrderId
        ORDER BY AttemptNo DESC LIMIT 10
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
