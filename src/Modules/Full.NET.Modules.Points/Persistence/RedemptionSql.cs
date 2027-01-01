using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Points.Persistence;

/// <summary>冻结原单跨计划去重，分摊和处置凭证只在同一产品的原钱包下核对。</summary>
internal static class RedemptionSql
{
    // 冻结不改变计划预算。只推进当前版本，绝不能用竞争前的快照覆盖其他账户的发放与预占。
    internal static readonly SqlStatement ClaimFreeze = new(
        "points.redemption_claim_freeze", """
        UPDATE fn_points_program SET Version = Version + 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @ProgramId
          AND Status = @ExpectedStatus AND AdmissionVersion = @AdmissionVersion
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Find = new(
        "points.redemption_find", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, OrderId, Amount, Status, CreatedAtUtc
        FROM fn_points_hold
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND OrderId = @OrderId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new(
        "points.redemption_insert", """
        INSERT INTO fn_points_hold (Id, TenantId, ProductCode, ProgramId, UserId, OrderId, Amount, Status, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @OrderId, @Amount, @Status, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Transition = new(
        "points.redemption_transition", """
        UPDATE fn_points_hold SET Status = @NextStatus
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @HoldId AND Status = @Status
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Allocate = new(
        "points.redemption_allocate", """
        INSERT INTO fn_points_allocation (Id, TenantId, ProductCode, HoldId, BatchId, Amount)
        VALUES (@Id, @TenantId, @ProductCode, @HoldId, @BatchId, @Amount)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Proof = new(
        "points.redemption_proof", """
        INSERT INTO fn_points_proof (Id, TenantId, ProductCode, HoldId, EvidenceId, Kind, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @HoldId, @EvidenceId, @Kind, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Evidence = new(
        "points.redemption_evidence", """
        SELECT EvidenceId, Kind FROM fn_points_proof
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND HoldId = @HoldId AND Kind = @Kind
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement UpdateBatch = new(
        "points.redemption_update_batch", """
        UPDATE fn_points_batch SET Remaining = @NextAmount
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
            AND Id = @BatchId AND Remaining = @Remaining
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Allocations = new(
        "points.redemption_allocations", """
        SELECT a.BatchId, a.Amount, b.Remaining, b.ExpiresAtUtc
        FROM fn_points_allocation a
        JOIN fn_points_batch b ON b.TenantId = a.TenantId AND b.ProductCode = a.ProductCode AND b.Id = a.BatchId
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.HoldId = @HoldId
            AND b.ProgramId = @ProgramId AND b.UserId = @UserId
        ORDER BY b.ExpiresAtUtc, b.Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement FrozenTotal = new(
        "points.redemption_frozen_total", """
        SELECT COALESCE(SUM(Amount), 0) FROM fn_points_hold
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
            AND UserId = @UserId AND Status = 'Frozen'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement InvalidHolds = new(
        "points.redemption_invalid_holds", """
        SELECT COUNT(*) FROM fn_points_hold h
        WHERE h.TenantId = @TenantId AND h.ProductCode = @ProductCode AND h.ProgramId = @ProgramId AND h.UserId = @UserId
            AND h.Status <> 'Declined' AND h.Amount <> (
                SELECT COALESCE(SUM(a.Amount), 0) FROM fn_points_allocation a
                JOIN fn_points_batch b ON b.TenantId = a.TenantId AND b.ProductCode = a.ProductCode AND b.Id = a.BatchId
                WHERE a.TenantId = h.TenantId AND a.ProductCode = h.ProductCode AND a.HoldId = h.Id
                    AND b.ProgramId = h.ProgramId AND b.UserId = h.UserId AND a.Amount > 0)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement EligibleFetch = new(
        "points.redemption_eligible_fetch", """
        SELECT b.Id, b.TenantId, b.ProductCode, b.ProgramId, b.UserId, b.GrantId, b.Remaining, b.ExpiresAtUtc
        FROM fn_points_batch b
        JOIN fn_points_grant_request g ON g.TenantId = b.TenantId AND g.ProductCode = b.ProductCode
            AND g.ProgramId = b.ProgramId AND g.UserId = b.UserId AND g.Id = b.GrantId
        WHERE b.TenantId = @TenantId AND b.ProductCode = @ProductCode AND b.ProgramId = @ProgramId
            AND b.UserId = @UserId AND b.Remaining > 0 AND b.ExpiresAtUtc > @NowUtc AND g.Status = 'Approved'
        ORDER BY b.ExpiresAtUtc, g.DecisionAtUtc, b.Id OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement EligibleLimit = new(
        "points.redemption_eligible_limit", """
        SELECT b.Id, b.TenantId, b.ProductCode, b.ProgramId, b.UserId, b.GrantId, b.Remaining, b.ExpiresAtUtc
        FROM fn_points_batch b
        JOIN fn_points_grant_request g ON g.TenantId = b.TenantId AND g.ProductCode = b.ProductCode
            AND g.ProgramId = b.ProgramId AND g.UserId = b.UserId AND g.Id = b.GrantId
        WHERE b.TenantId = @TenantId AND b.ProductCode = @ProductCode AND b.ProgramId = @ProgramId
            AND b.UserId = @UserId AND b.Remaining > 0 AND b.ExpiresAtUtc > @NowUtc AND g.Status = 'Approved'
        ORDER BY b.ExpiresAtUtc, g.DecisionAtUtc, b.Id LIMIT 100
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
