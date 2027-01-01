using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record RewardSummary(Guid Id, int ActivityDate, int Amount, DateTimeOffset CreatedAtUtc);
internal sealed record RecoveryStep(int AttemptNo, string ActionCode, Guid OperatorId, DateTimeOffset CreatedAtUtc);

internal sealed record RecoveryRecord(int AttemptNo, string ActionCode, Guid OperatorId, DateTimeOffset CreatedAtUtc,
    string PreviousStatus, string NextStatus, Guid? GrantId);

/// <summary>逐类读取本产品的原件，按主键游标翻页，避免处理完一条后跳过其余未决记录。</summary>
internal sealed class RecoveryStore(IQueryExecutor queries, ICommandExecutor commands)
{
    private const string Start = """
        SELECT Id, ActivityDate, Amount, CreatedAtUtc FROM (
            SELECT Id, ActivityDate, Amount, CreatedAtUtc, ROW_NUMBER() OVER (ORDER BY Id) AS PositionNo
        """;
    private const string Scope = """
         WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
           AND Status = @Status
        """;
    private const string End = " ) reward_rows WHERE PositionNo <= 31 ORDER BY Id";


    private static readonly SqlStatement Checkins = new("growth.inspect_checkins",
        Start + " FROM fn_growth_checkin" + Scope + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Activations = new("growth.inspect_activations",
        Start + " FROM fn_growth_activation" + Scope + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Tasks = new("growth.inspect_tasks",
        Start + " FROM fn_growth_task" + Scope + " AND Kind = @Kind" + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MoreCheckins = new("growth.inspect_more_checkins",
        Start + " FROM fn_growth_checkin" + Scope + " AND Id > @CursorId" + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MoreActivations = new("growth.inspect_more_activations",
        Start + " FROM fn_growth_activation" + Scope + " AND Id > @CursorId" + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MoreTasks = new("growth.inspect_more_tasks",
        Start + " FROM fn_growth_task" + Scope + " AND Kind = @Kind AND Id > @CursorId" + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Last = new("growth.last_recovery", """
        SELECT AttemptNo, ActionCode, OperatorId, CreatedAtUtc FROM fn_growth_recovery
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
          AND TaskCode = @TaskCode AND RewardId = @RewardId
          AND AttemptNo = (SELECT MAX(AttemptNo) FROM fn_growth_recovery
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
              AND TaskCode = @TaskCode AND RewardId = @RewardId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement History = new("growth.recovery_history", """
        SELECT AttemptNo, ActionCode, OperatorId, CreatedAtUtc, PreviousStatus, NextStatus, GrantId FROM (
            SELECT AttemptNo, ActionCode, OperatorId, CreatedAtUtc, PreviousStatus, NextStatus, GrantId,
                ROW_NUMBER() OVER (ORDER BY AttemptNo DESC) AS PositionNo
            FROM fn_growth_recovery
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
              AND TaskCode = @TaskCode AND RewardId = @RewardId AND AttemptNo <= @MaxAttempt
        ) recovery_rows WHERE PositionNo <= 21 ORDER BY AttemptNo DESC
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Insert = new("growth.record_recovery", """
        INSERT INTO fn_growth_recovery
            (Id, TenantId, ProductCode, ProgramId, RewardId, TaskCode, AttemptNo, ActionCode,
             PreviousStatus, NextStatus, GrantId, OperatorId, CreatedAtUtc)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @RewardId, @TaskCode, @AttemptNo, @ActionCode,
             @PreviousStatus, @NextStatus, @GrantId, @OperatorId, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<IReadOnlyList<RewardSummary>> ListAsync(string product, Guid program, string kind,
        string status, Guid? after, CancellationToken token)
    {
        var args = new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["ProgramId"] = program, ["Status"] = status
        };
        // 首页不构造占位主键，游标沿用数据库原生 UUID 排序。
        if (after.HasValue)
            args.Add("CursorId", after.Value);
        var sql = kind switch
        {
            "Checkin" => after.HasValue ? MoreCheckins : Checkins,
            "Activation" => after.HasValue ? MoreActivations : Activations,
            _ => after.HasValue ? MoreTasks : Tasks
        };
        if (kind is "Login" or "Workflow" or "Learning")
            args.Add("Kind", kind);
        return queries.QueryAsync<RewardSummary>(sql, args, token);
    }

    // 以处置序号为游标，翻页期间新追加的处置不挤占旧页。
    internal Task<IReadOnlyList<RecoveryRecord>> HistoryAsync(GrowthReward row, int maxAttempt, CancellationToken token) =>
        queries.QueryAsync<RecoveryRecord>(History, new Dictionary<string, object?>
        {
            ["ProductCode"] = row.ProductCode, ["ProgramId"] = row.ProgramId, ["RewardId"] = row.RewardId,
            ["TaskCode"] = row.TaskCode, ["MaxAttempt"] = maxAttempt
        }, token);

    internal Task<RecoveryStep?> LastAsync(GrowthReward row, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<RecoveryStep>(Last, new Dictionary<string, object?>
        {
            ["ProductCode"] = row.ProductCode, ["ProgramId"] = row.ProgramId, ["RewardId"] = row.RewardId,
            ["TaskCode"] = row.TaskCode
        }, token);

    internal Task<int> RecordAsync(Guid id, RewardState row, GrowthReceipt? receipt, RecoveryStep step, CancellationToken token) =>
        commands.ExecuteAsync(Insert, new Dictionary<string, object?>
        {
            ["Id"] = id, ["ProductCode"] = row.ProductCode, ["ProgramId"] = row.ProgramId,
            ["RewardId"] = row.Id, ["TaskCode"] = row.Original.TaskCode, ["AttemptNo"] = step.AttemptNo,
            ["ActionCode"] = step.ActionCode, ["PreviousStatus"] = row.Status, ["NextStatus"] = receipt?.Status ?? row.Status,
            ["GrantId"] = receipt?.GrantId, ["OperatorId"] = step.OperatorId, ["CreatedAtUtc"] = step.CreatedAtUtc
        }, token);
}
