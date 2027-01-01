using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Points.Persistence;

internal sealed record ItemRefundRow(Guid Id, Guid EvidenceId);

internal sealed class RefundedItemPart
{
    public Guid BatchId { get; init; }
    public long Amount { get; init; }
}

/// <summary>逐件凭证独立去重。原冻结分摊不可改写，已退部分以追加明细保留。</summary>
internal static class ItemRefundSql
{
    internal static readonly SqlStatement AddTerms = new("points.item_refund_terms_add", """
        INSERT INTO fn_points_hold_units (Id, TenantId, ProductCode, Quantity)
        VALUES (@Id, @TenantId, @ProductCode, @Quantity)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Terms = new("points.item_refund_terms", """
        SELECT Quantity FROM fn_points_hold_units WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Unit = new("points.item_refund_unit", """
        SELECT Id, EvidenceId FROM fn_points_item_refund
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND HoldId = @HoldId AND UnitNo = @UnitNo
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Count = new("points.item_refund_count", """
        SELECT COUNT(*) FROM fn_points_item_refund
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND HoldId = @HoldId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Add = new("points.item_refund_add", """
        INSERT INTO fn_points_item_refund (Id, TenantId, ProductCode, HoldId, UnitNo, EvidenceId, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @HoldId, @UnitNo, @EvidenceId, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement AddPart = new("points.item_refund_part_add", """
        INSERT INTO fn_points_refund_part (Id, TenantId, ProductCode, RefundId, HoldId, BatchId, Amount)
        VALUES (@Id, @TenantId, @ProductCode, @RefundId, @HoldId, @BatchId, @Amount)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static readonly SqlStatement Totals = new("points.item_refund_totals", """
        SELECT BatchId, SUM(Amount) AS Amount FROM fn_points_refund_part
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND HoldId = @HoldId GROUP BY BatchId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
