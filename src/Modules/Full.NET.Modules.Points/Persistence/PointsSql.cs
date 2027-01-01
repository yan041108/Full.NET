using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Points.Persistence;

/// <summary>租户参数由执行器注入。计划、账号和原单过滤独立于租户守卫。</summary>
internal static class PointsSql
{
    internal static readonly SqlStatement InsertProgram = new(
        "points.insert_program", """
        INSERT INTO fn_points_program
            (Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc)
        VALUES
            (@Id, @TenantId, @ProductCode, @SlotId, @RequestId, @CreatedById, @ApprovedById, @BudgetLimit, @Reserved, @Issued, @ValidDays, @Status, @AdmissionVersion, @Version, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement InsertAccount = new(
        "points.insert_account", """
        INSERT INTO fn_points_account
            (Id, TenantId, ProductCode, ProgramId, UserId, Available, Pending, SequenceNo, IsBlocked, Version, Frozen)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @Available, @Pending, @SequenceNo, @IsBlocked, @Version, @Frozen)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement InsertRequest = new(
        "points.insert_request", """
        INSERT INTO fn_points_grant_request
            (Id, TenantId, ProductCode, ProgramId, UserId, RequestId, OperationKind, OriginalId, Amount, Reason, CreatedById, ApprovedById, Status, AdmissionVersion, CreatedAtUtc, DecisionAtUtc, ActivityDate, CampaignId, CampaignLimit)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @RequestId, @OperationKind, @OriginalId, @Amount, @Reason, @CreatedById, @ApprovedById, @Status, @AdmissionVersion, @CreatedAtUtc, @DecisionAtUtc, @ActivityDate, @CampaignId, @CampaignLimit)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement InsertBatch = new(
        "points.insert_batch", """
        INSERT INTO fn_points_batch
            (Id, TenantId, ProductCode, ProgramId, UserId, GrantId, Remaining, ExpiresAtUtc)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @GrantId, @Remaining, @ExpiresAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement InsertLedger = new(
        "points.insert_ledger", """
        INSERT INTO fn_points_ledger
            (Id, TenantId, ProductCode, ProgramId, UserId, AccountId, SequenceNo, ActionId, ActorId, EntryKind, AvailableDelta, PendingDelta, CreatedAtUtc, FrozenDelta, ExpiredAmount)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @AccountId, @SequenceNo, @ActionId, @ActorId, @EntryKind, @AvailableDelta, @PendingDelta, @CreatedAtUtc, @FrozenDelta, @ExpiredAmount)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ProgramById = new(
        "points.program_by_id", """
        SELECT Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc
        FROM fn_points_program
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @ProgramId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ProgramByKey = new(
        "points.program_by_key", """
        SELECT Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc
        FROM fn_points_program
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND RequestId = @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement CurrentProgram = new(
        "points.current_program", """
        SELECT Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc
        FROM fn_points_program
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND SlotId = @SlotId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement RequestById = new(
        "points.request_by_id", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, RequestId, OperationKind, OriginalId, Amount, Reason, CreatedById, ApprovedById, Status, AdmissionVersion, CreatedAtUtc, DecisionAtUtc
        FROM fn_points_grant_request
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement RequestByKey = new(
        "points.request_by_key", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, RequestId, OperationKind, OriginalId, Amount, Reason, CreatedById, ApprovedById, Status, AdmissionVersion, CreatedAtUtc, DecisionAtUtc
        FROM fn_points_grant_request
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND RequestId = @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Account = new(
        "points.account", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, Available, Pending, SequenceNo, IsBlocked, Version, Frozen
        FROM fn_points_account
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Batch = new(
        "points.batch", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, GrantId, Remaining, ExpiresAtUtc
        FROM fn_points_batch
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND GrantId = @GrantId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement SaveProgram = new(
        "points.save_program", """
        UPDATE fn_points_program
        SET Status = @Status, SlotId = @SlotId, ApprovedById = @ApprovedById,
            Reserved = @Reserved, Issued = @Issued, AdmissionVersion = @AdmissionVersion, Version = Version + 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @ProgramId AND Version = @Version
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement SaveAccount = new(
        "points.save_account", """
        UPDATE fn_points_account
        SET Available = @Available, Frozen = @Frozen, Pending = @Pending, SequenceNo = @SequenceNo, IsBlocked = @IsBlocked, Version = Version + 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND Id = @AccountId AND Version = @Version
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Review = new(
        "points.review", """
        UPDATE fn_points_grant_request
        SET Status = @Status, ApprovedById = @ApprovedById, DecisionAtUtc = @DecisionAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND Id = @Id AND Status = 'Pending'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement CloseBatch = new(
        "points.close_batch", """
        UPDATE fn_points_batch SET Remaining = 0
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND Id = @Id AND Remaining = @Remaining
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Balances = new(
        "points.balances", """
        SELECT COALESCE(SUM(Remaining), 0) FROM fn_points_batch
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND Remaining > 0 AND ExpiresAtUtc > @NowUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Outstanding = new(
        "points.outstanding", """
        SELECT COUNT(1) FROM fn_points_account a
        WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.ProgramId = @ProgramId
            AND (a.Available <> 0 OR a.Frozen <> 0 OR a.Pending <> 0 OR a.IsBlocked <> 0
                OR EXISTS (SELECT 1 FROM fn_points_recovery r
                    WHERE r.TenantId = a.TenantId AND r.ProductCode = a.ProductCode AND r.ProgramId = a.ProgramId AND r.UserId = a.UserId
                    GROUP BY r.BatchId, r.HoldId, r.ReversalId HAVING SUM(r.DebtDelta) <> 0))
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement PendingRequests = new(
        "points.pending_requests", """
        SELECT COUNT(1) FROM fn_points_grant_request WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND Status = 'Pending'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement BatchTotal = new(
        "points.batch_total", """
        SELECT COALESCE(SUM(Remaining), 0) FROM fn_points_batch WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 一笔奖励只有一张不可变申请。直接按待审、批准状态计量，驳回释放，过期与冲正不返还已发额度。
    internal static readonly SqlStatement CampaignSpend = new(
        "points.campaign_spend", """
        SELECT COALESCE(SUM(CASE WHEN Status = 'Pending' THEN Amount ELSE 0 END), 0) AS Reserved,
               COALESCE(SUM(CASE WHEN Status = 'Approved' THEN Amount ELSE 0 END), 0) AS Issued,
               COALESCE(SUM(CASE WHEN CampaignLimit = @CampaignLimit THEN 0 ELSE 1 END), 0) AS Conflicts
        FROM fn_points_grant_request
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND CampaignId = @CampaignId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DailyTasks = new(
        "points.daily_tasks", """
        SELECT COALESCE(SUM(Amount), 0) FROM fn_points_grant_request
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId
          AND ActivityDate = @ActivityDate AND OperationKind IN ('Login', 'Workflow', 'Learning')
          AND Status IN ('Pending', 'Approved')
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement BudgetTotal = new(
        "points.budget_total", """
        SELECT COALESCE(SUM(Amount), 0) FROM fn_points_grant_request WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND OperationKind IN ('Grant', 'Checkin', 'Login', 'Workflow', 'Learning', 'Activation', 'Contribution', 'Referral') AND Status = @Status
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement PendingTotal = new(
        "points.pending_total", """
        SELECT COALESCE(SUM(Amount), 0) FROM fn_points_grant_request WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND OperationKind IN ('Grant', 'Checkin', 'Login', 'Workflow', 'Learning', 'Activation', 'Contribution') AND Status = 'Pending'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DueSqlServer = new(
        "points.due_sql_server", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, GrantId, Remaining, ExpiresAtUtc
        FROM fn_points_batch
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Remaining > 0 AND ExpiresAtUtc <= @NowUtc
          AND EXISTS (SELECT 1 FROM fn_points_account a
                      WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode
                        AND a.ProgramId = fn_points_batch.ProgramId AND a.UserId = fn_points_batch.UserId AND a.IsBlocked = 0)
        ORDER BY ExpiresAtUtc, Id OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement DueMySql = new(
        "points.due_my_sql", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, GrantId, Remaining, ExpiresAtUtc
        FROM fn_points_batch
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Remaining > 0 AND ExpiresAtUtc <= @NowUtc
          AND EXISTS (SELECT 1 FROM fn_points_account a
                      WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode
                        AND a.ProgramId = fn_points_batch.ProgramId AND a.UserId = fn_points_batch.UserId AND a.IsBlocked = 0)
        ORDER BY ExpiresAtUtc, Id LIMIT 100
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement EntriesSqlServer = new(
        "points.entries_sql_server", """
        SELECT l.Id, l.TenantId, l.ProductCode, l.ProgramId, l.UserId, l.AccountId, l.SequenceNo, l.ActionId, l.ActorId, l.EntryKind, l.AvailableDelta, l.PendingDelta, l.CreatedAtUtc, l.FrozenDelta, l.ExpiredAmount, r.DebtDelta
        FROM fn_points_ledger l
        LEFT JOIN fn_points_recovery r ON r.TenantId = l.TenantId AND r.ProductCode = l.ProductCode
            AND r.ProgramId = l.ProgramId AND r.UserId = l.UserId AND r.Id = l.Id
        WHERE l.TenantId = @TenantId AND l.ProductCode = @ProductCode AND l.ProgramId = @ProgramId AND l.UserId = @UserId AND l.SequenceNo > @After
        ORDER BY l.SequenceNo OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement EntriesMySql = new(
        "points.entries_my_sql", """
        SELECT l.Id, l.TenantId, l.ProductCode, l.ProgramId, l.UserId, l.AccountId, l.SequenceNo, l.ActionId, l.ActorId, l.EntryKind, l.AvailableDelta, l.PendingDelta, l.CreatedAtUtc, l.FrozenDelta, l.ExpiredAmount, r.DebtDelta
        FROM fn_points_ledger l
        LEFT JOIN fn_points_recovery r ON r.TenantId = l.TenantId AND r.ProductCode = l.ProductCode
            AND r.ProgramId = l.ProgramId AND r.UserId = l.UserId AND r.Id = l.Id
        WHERE l.TenantId = @TenantId AND l.ProductCode = @ProductCode AND l.ProgramId = @ProgramId AND l.UserId = @UserId AND l.SequenceNo > @After
        ORDER BY l.SequenceNo LIMIT 100
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement BatchesSqlServer = new(
        "points.batches_sql_server", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, GrantId, Remaining, ExpiresAtUtc
        FROM fn_points_batch
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND Remaining > 0 AND ExpiresAtUtc > @NowUtc
        ORDER BY ExpiresAtUtc, Id OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement BatchesMySql = new(
        "points.batches_my_sql", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, GrantId, Remaining, ExpiresAtUtc
        FROM fn_points_batch
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId AND Remaining > 0 AND ExpiresAtUtc > @NowUtc
        ORDER BY ExpiresAtUtc, Id LIMIT 100
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistorySqlServer = new(
        "points.history_sql_server", """
        SELECT Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc
        FROM fn_points_program p
        WHERE p.TenantId = @TenantId AND p.ProductCode = @ProductCode AND p.Status IN ('Clearing', 'Archived')
            AND EXISTS (SELECT 1 FROM fn_points_account a
                WHERE a.TenantId = p.TenantId AND a.ProductCode = p.ProductCode AND a.ProgramId = p.Id AND a.UserId = @UserId)
        ORDER BY p.CreatedAtUtc DESC, p.Id OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistoryMySql = new(
        "points.history_my_sql", """
        SELECT Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc
        FROM fn_points_program p
        WHERE p.TenantId = @TenantId AND p.ProductCode = @ProductCode AND p.Status IN ('Clearing', 'Archived')
            AND EXISTS (SELECT 1 FROM fn_points_account a
                WHERE a.TenantId = p.TenantId AND a.ProductCode = p.ProductCode AND a.ProgramId = p.Id AND a.UserId = @UserId)
        ORDER BY p.CreatedAtUtc DESC, p.Id LIMIT 20 OFFSET @Skip
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ProgramsSqlServer = new(
        "points.programs_sql_server", """
        SELECT Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc
        FROM fn_points_program
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
        ORDER BY CreatedAtUtc DESC, Id OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ProgramsMySql = new(
        "points.programs_my_sql", """
        SELECT Id, TenantId, ProductCode, SlotId, RequestId, CreatedById, ApprovedById, BudgetLimit, Reserved, Issued, ValidDays, Status, AdmissionVersion, Version, CreatedAtUtc
        FROM fn_points_program
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
        ORDER BY CreatedAtUtc DESC, Id LIMIT 100
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement RequestsSqlServer = new(
        "points.requests_sql_server", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, RequestId, OperationKind, OriginalId, Amount, Reason, CreatedById, ApprovedById, Status, AdmissionVersion, CreatedAtUtc, DecisionAtUtc
        FROM fn_points_grant_request
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND Status = 'Pending'
        ORDER BY CreatedAtUtc, Id OFFSET 0 ROWS FETCH NEXT 100 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement RequestsMySql = new(
        "points.requests_my_sql", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, RequestId, OperationKind, OriginalId, Amount, Reason, CreatedById, ApprovedById, Status, AdmissionVersion, CreatedAtUtc, DecisionAtUtc
        FROM fn_points_grant_request
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND Status = 'Pending'
        ORDER BY CreatedAtUtc, Id LIMIT 100
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
