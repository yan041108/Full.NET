using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>日限额以产品为界，计划切换、重投和新的传输编号均不能重置已核销的事实。</summary>
internal sealed record DailyTaskRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    string Kind,
    Guid SourceId,
    int AdmissionVersion,
    int RuleVersion,
    string TimeZoneId,
    int ActivityDate,
    int Amount,
    string Status,
    Guid? GrantId,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset CreatedAtUtc)
{
    internal GrowthReward Reward() => new(TenantId, ProductCode, ProgramId, UserId, Id, AdmissionVersion, ActivityDate, Amount, Kind);
}

internal sealed class DailyTaskStore(IQueryExecutor queries, ICommandExecutor commands)
{
    private const string Projection = """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, Kind, SourceId, AdmissionVersion, RuleVersion,
               TimeZoneId, ActivityDate, Amount, Status, GrantId, OccurredAtUtc, CreatedAtUtc
        FROM fn_growth_task
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
        """;

    private static readonly SqlStatement Insert = new("growth.insert_daily_task", """
        INSERT INTO fn_growth_task
            (Id, TenantId, ProductCode, ProgramId, UserId, Kind, SourceId, AdmissionVersion, RuleVersion, TimeZoneId, ActivityDate, Amount, Status, GrantId, OccurredAtUtc, CreatedAtUtc)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @Kind, @SourceId, @AdmissionVersion, @RuleVersion, @TimeZoneId, @ActivityDate, @Amount, @Status, @GrantId, @OccurredAtUtc, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement ById = new("growth.daily_task_by_id", Projection + " AND Id = @Id",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement History = new("growth.list_daily_tasks", Projection + """
         AND UserId = @UserId AND ProgramId = @ProgramId AND ActivityDate BETWEEN @FirstDay AND @LastDay
        ORDER BY ActivityDate DESC, Kind
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Winner = new("growth.daily_task_winner", Projection + """
         AND UserId = @UserId AND Kind = @Kind AND (ActivityDate = @ActivityDate OR SourceId = @SourceId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 完成凭证在同一租户内唯一。即使导入清单把已使用的编号换到其他账号或产品，也不能再次受理。
    private static readonly SqlStatement UsedLearning = new("growth.used_learning_source", """
        SELECT COUNT(*) FROM fn_growth_task
        WHERE TenantId = @TenantId AND Kind = 'Learning' AND SourceId = @SourceId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal async Task<bool> HasLearningAsync(Guid source, CancellationToken token) =>
        await queries.QuerySingleOrDefaultAsync<long>(UsedLearning,
            new Dictionary<string, object?> { ["SourceId"] = source }, token).ConfigureAwait(false) != 0;

    private static readonly SqlStatement Advance = new("growth.advance_daily_task", """
        UPDATE fn_growth_task SET GrantId = @GrantId, Status = @NextStatus
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
          AND UserId = @UserId AND Id = @Id AND Kind = @Kind AND Status = @PreviousStatus
          AND (GrantId IS NULL OR GrantId = @GrantId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<DailyTaskRow?> FindAsync(string product, Guid id, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<DailyTaskRow>(ById,
            new Dictionary<string, object?> { ["ProductCode"] = product, ["Id"] = id }, token);

    internal Task<IReadOnlyList<DailyTaskRow>> ListAsync(string product, Guid program, Guid user, int first, int last, CancellationToken token) =>
        queries.QueryAsync<DailyTaskRow>(History, new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["ProgramId"] = program, ["UserId"] = user,
            ["FirstDay"] = first, ["LastDay"] = last
        }, token);

    internal Task<DailyTaskRow?> WinnerAsync(string product, Guid user, string kind, int day, Guid source, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<DailyTaskRow>(Winner, new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["UserId"] = user, ["Kind"] = kind,
            ["ActivityDate"] = day, ["SourceId"] = source
        }, token);

    internal Task<int> InsertAsync(DailyTaskRow row, CancellationToken token) =>
        commands.ExecuteAsync(Insert, new Dictionary<string, object?>
        {
            ["Id"] = row.Id,
            ["ProductCode"] = row.ProductCode,
            ["ProgramId"] = row.ProgramId,
            ["UserId"] = row.UserId,
            ["Kind"] = row.Kind,
            ["SourceId"] = row.SourceId,
            ["AdmissionVersion"] = row.AdmissionVersion,
            ["RuleVersion"] = row.RuleVersion,
            ["TimeZoneId"] = row.TimeZoneId,
            ["ActivityDate"] = row.ActivityDate,
            ["Amount"] = row.Amount,
            ["Status"] = row.Status,
            ["GrantId"] = row.GrantId,
            ["OccurredAtUtc"] = row.OccurredAtUtc,
            ["CreatedAtUtc"] = row.CreatedAtUtc
        }, token);

    internal Task<int> ApplyAsync(RewardState row, GrowthReceipt receipt, CancellationToken token) =>
        commands.ExecuteAsync(Advance, new Dictionary<string, object?>
        {
            ["ProductCode"] = row.ProductCode, ["ProgramId"] = row.ProgramId, ["UserId"] = row.UserId,
            ["Id"] = row.Id, ["Kind"] = receipt.TaskCode, ["PreviousStatus"] = row.Status,
            ["NextStatus"] = receipt.Status, ["GrantId"] = receipt.GrantId
        }, token);
}
