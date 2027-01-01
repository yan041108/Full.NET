using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>签到及奖励凭证共用一行，留存原分值和活动日，回执只能推进状态。</summary>
internal sealed record CheckinRow(Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    Guid RequestId,
    int AdmissionVersion,
    string TimeZoneId,
    int ActivityDate,
    int StreakDay,
    int Amount,
    string Status,
    Guid? GrantId,
    DateTimeOffset CreatedAtUtc)
{
    internal GrowthReward Reward() => new(TenantId, ProductCode, ProgramId, UserId, Id, AdmissionVersion, ActivityDate, Amount, "Checkin");
}

internal sealed class CheckinStore(IQueryExecutor queries, ICommandExecutor commands)
{
    private static readonly SqlStatement Insert = new("growth.insert_checkin", """
        INSERT INTO fn_growth_checkin (Id, TenantId, ProductCode, ProgramId, UserId, RequestId, AdmissionVersion, TimeZoneId, ActivityDate, StreakDay, Amount, Status, GrantId, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @RequestId, @AdmissionVersion, @TimeZoneId, @ActivityDate, @StreakDay, @Amount, @Status, @GrantId, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 旧计划已在切换前封闭。只查询当日名额，不把历史计划的签到明细并入当前日历。
    private static readonly SqlStatement PriorDay = new("growth.prior_program_checkin", """
        SELECT COUNT(*) FROM fn_growth_checkin
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId
          AND ActivityDate = @ActivityDate AND ProgramId <> @ProgramId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal async Task<bool> UsedInOtherProgramAsync(string product, Guid program, Guid user, int day, CancellationToken token) =>
        await queries.QuerySingleOrDefaultAsync<long>(PriorDay, new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["ProgramId"] = program, ["UserId"] = user, ["ActivityDate"] = day
        }, token).ConfigureAwait(false) != 0;

    private static readonly SqlStatement ById = new("growth.checkin_by_id", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, RequestId, AdmissionVersion, TimeZoneId, ActivityDate, StreakDay, Amount, Status, GrantId, CreatedAtUtc
        FROM fn_growth_checkin
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement ByRequest = new("growth.checkin_by_request", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, RequestId, AdmissionVersion, TimeZoneId, ActivityDate, StreakDay, Amount, Status, GrantId, CreatedAtUtc
        FROM fn_growth_checkin
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId AND RequestId = @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Calendar = new("growth.checkin_calendar", """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, RequestId, AdmissionVersion, TimeZoneId, ActivityDate, StreakDay, Amount, Status, GrantId, CreatedAtUtc
        FROM fn_growth_checkin
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId AND UserId = @UserId
            AND ActivityDate >= @StartDay AND ActivityDate <= @EndDay
        ORDER BY ActivityDate DESC
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement ApplyReceipt = new("growth.apply_checkin_receipt", """
        UPDATE fn_growth_checkin SET GrantId = @GrantId, Status = @NextStatus
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
            AND UserId = @UserId AND Id = @Id AND Status = @PreviousStatus
            AND (GrantId IS NULL OR GrantId = @GrantId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<CheckinRow?> FindAsync(string product, Guid id, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<CheckinRow>(ById,
            new Dictionary<string, object?> { ["ProductCode"] = product, ["Id"] = id }, token);

    internal Task<CheckinRow?> FindRequestAsync(string product, Guid user, Guid request, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<CheckinRow>(ByRequest, new Dictionary<string, object?>
            { ["ProductCode"] = product, ["UserId"] = user, ["RequestId"] = request }, token);

    internal Task<IReadOnlyList<CheckinRow>> ListAsync(string product, Guid program, Guid user, int first, int last, CancellationToken token) =>
        queries.QueryAsync<CheckinRow>(Calendar, new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["ProgramId"] = program, ["UserId"] = user,
            ["StartDay"] = first, ["EndDay"] = last
        }, token);

    internal Task<int> InsertAsync(CheckinRow row, CancellationToken token) =>
        commands.ExecuteAsync(Insert, new Dictionary<string, object?>
        {
            ["Id"] = row.Id,
            ["ProductCode"] = row.ProductCode,
            ["ProgramId"] = row.ProgramId,
            ["UserId"] = row.UserId,
            ["RequestId"] = row.RequestId,
            ["AdmissionVersion"] = row.AdmissionVersion,
            ["TimeZoneId"] = row.TimeZoneId,
            ["ActivityDate"] = row.ActivityDate,
            ["StreakDay"] = row.StreakDay,
            ["Amount"] = row.Amount,
            ["Status"] = row.Status,
            ["GrantId"] = row.GrantId,
            ["CreatedAtUtc"] = row.CreatedAtUtc
        }, token);

    internal Task<int> ApplyAsync(RewardState row, GrowthReceipt receipt, CancellationToken token) =>
        commands.ExecuteAsync(ApplyReceipt, new Dictionary<string, object?>
        {
            ["ProductCode"] = row.ProductCode, ["ProgramId"] = row.ProgramId, ["UserId"] = row.UserId,
            ["Id"] = row.Id, ["PreviousStatus"] = row.Status, ["NextStatus"] = receipt.Status, ["GrantId"] = receipt.GrantId
        }, token);
}
