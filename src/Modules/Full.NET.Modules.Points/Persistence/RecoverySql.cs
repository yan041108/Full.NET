using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Points.Persistence;

// 聚合结果可能是 Decimal 或 Int64。与活动预算一致，以列映射读取整数，避免要求构造参数类型精确匹配。
internal sealed class SpentRow
{
    public Guid HoldId { get; init; }
    public long Amount { get; init; }
}

internal sealed class DebtRow
{
    public Guid BatchId { get; init; }
    public Guid HoldId { get; init; }
    public Guid ReversalId { get; init; }
    public long Amount { get; init; }
}

internal sealed class OffsetRow
{
    public Guid BatchId { get; init; }
    public Guid ReversalId { get; init; }
    public Guid OffsetBatchId { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public long Amount { get; init; }
}

/// <summary>追偿按冻结单和原批次定位。追加明细与流水共用主键，未清和待返还分别按净额核算。</summary>
internal static class RecoverySql
{
    internal static readonly SqlStatement Insert = new(
        "points.recovery_insert", """
        INSERT INTO fn_points_recovery
            (Id, TenantId, ProductCode, ProgramId, UserId, BatchId, HoldId, ReversalId, OffsetBatchId, ProofId, DebtDelta, OffsetDelta)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @BatchId, @HoldId, @ReversalId, @OffsetBatchId, @ProofId, @DebtDelta, @OffsetDelta)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Consumed = new(
        "points.recovery_consumed", """
        SELECT a.HoldId, a.Amount - COALESCE(p.Amount, 0) AS Amount FROM fn_points_allocation a
        JOIN fn_points_hold h ON h.TenantId = a.TenantId AND h.ProductCode = a.ProductCode AND h.Id = a.HoldId
        LEFT JOIN (
            SELECT HoldId, SUM(Amount) AS Amount FROM fn_points_refund_part
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND BatchId = @BatchId GROUP BY HoldId
        ) p ON p.HoldId = a.HoldId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.BatchId = @BatchId
            AND h.ProgramId = @ProgramId AND h.UserId = @UserId AND h.Status = 'Consumed'
            AND (a.Amount <= 0 OR a.Amount <> COALESCE(p.Amount, 0))
        ORDER BY h.CreatedAtUtc, a.HoldId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Reversed = new(
        "points.recovery_reversed", """
        SELECT COUNT(*) FROM fn_points_grant_request
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
            AND OperationKind = 'Reverse' AND Status = 'Approved' AND OriginalId = @GrantId AND Id <> @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Total = new(
        "points.recovery_total", """
        SELECT COALESCE(SUM(DebtDelta), 0) FROM fn_points_recovery
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Open = new(
        "points.recovery_open", """
        SELECT BatchId, HoldId, ReversalId, SUM(DebtDelta) AS Amount FROM fn_points_recovery
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
        GROUP BY BatchId, HoldId, ReversalId HAVING SUM(DebtDelta) > 0
        ORDER BY ReversalId, HoldId, BatchId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Refund = new(
        "points.recovery_refund", """
        SELECT BatchId, HoldId, ReversalId, SUM(DebtDelta) AS Amount FROM fn_points_recovery
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND HoldId = @HoldId
        GROUP BY BatchId, HoldId, ReversalId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Offsets = new(
        "points.recovery_offsets", """
        SELECT r.BatchId, r.ReversalId, r.OffsetBatchId, b.ExpiresAtUtc, SUM(r.OffsetDelta) AS Amount
        FROM fn_points_recovery r
        JOIN fn_points_batch b ON b.TenantId = r.TenantId AND b.ProductCode = r.ProductCode AND b.Id = r.OffsetBatchId
            AND b.ProgramId = r.ProgramId AND b.UserId = r.UserId
        WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.ProgramId = @ProgramId AND r.UserId = @UserId AND r.HoldId = @HoldId
        GROUP BY r.BatchId, r.ReversalId, r.OffsetBatchId, b.ExpiresAtUtc
        HAVING SUM(r.OffsetDelta) > 0
        ORDER BY r.BatchId, r.OffsetBatchId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Restore = new(
        "points.recovery_restore", """
        UPDATE fn_points_batch SET Remaining = Remaining + @Amount
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
            AND Id = @BatchId AND ExpiresAtUtc > @NowUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Invalid = new(
        "points.recovery_invalid", """
        SELECT COUNT(*) FROM (
            SELECT SUM(r.DebtDelta) AS DebtAmount, SUM(r.OffsetDelta) AS OffsetAmount, a.Amount AS AllocatedAmount,
                COALESCE(p.Amount, 0) AS ReturnedAmount, h.Status AS HoldStatus
            FROM fn_points_recovery r
            LEFT JOIN fn_points_allocation a ON a.TenantId = r.TenantId AND a.ProductCode = r.ProductCode
                AND a.BatchId = r.BatchId AND a.HoldId = r.HoldId
            LEFT JOIN fn_points_hold h ON h.TenantId = r.TenantId AND h.ProductCode = r.ProductCode
                AND h.Id = r.HoldId AND h.UserId = r.UserId AND h.ProgramId = r.ProgramId
            LEFT JOIN (
                SELECT HoldId, BatchId, SUM(Amount) AS Amount FROM fn_points_refund_part
                WHERE TenantId = @TenantId AND ProductCode = @ProductCode GROUP BY HoldId, BatchId
            ) p ON p.HoldId = r.HoldId AND p.BatchId = r.BatchId
            WHERE r.TenantId = @TenantId AND r.ProductCode = @ProductCode AND r.ProgramId = @ProgramId AND r.UserId = @UserId
            GROUP BY r.BatchId, r.HoldId, r.ReversalId, h.Status, a.Amount, p.Amount
        ) recovery
        WHERE recovery.DebtAmount < 0 OR recovery.OffsetAmount < 0 OR recovery.AllocatedAmount IS NULL
            OR recovery.HoldStatus IS NULL OR recovery.HoldStatus NOT IN ('Consumed', 'Refunded')
            OR recovery.ReturnedAmount < 0 OR recovery.ReturnedAmount > recovery.AllocatedAmount
            OR recovery.DebtAmount + recovery.OffsetAmount <> CASE
                WHEN recovery.HoldStatus = 'Consumed' THEN recovery.AllocatedAmount - recovery.ReturnedAmount ELSE 0 END
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
