using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>只保存已通过交互认证和产品准入核验的事实，不保存令牌、会话标识或可变分值。</summary>
internal sealed record LoginEntryRow(Guid Id, Guid TenantId, string ProductCode, Guid ProgramId, Guid UserId,
    Guid SourceId, int AdmissionVersion, int RuleVersion, int ActivityDate, DateTimeOffset OccurredAtUtc, DateTimeOffset CreatedAtUtc);

internal sealed class LoginEntryStore(IQueryExecutor queries, ICommandExecutor commands)
{
    private const string Projection = """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, SourceId, AdmissionVersion,
               RuleVersion, ActivityDate, OccurredAtUtc, CreatedAtUtc
        FROM fn_growth_entry
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
        """;
    private static readonly SqlStatement ByDay = new("growth.login_entry_by_day",
        Projection + " AND UserId = @UserId AND ActivityDate = @ActivityDate",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ById = new("growth.login_entry_by_id", Projection + " AND Id = @Id",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Insert = new("growth.insert_login_entry", """
        INSERT INTO fn_growth_entry
            (Id, TenantId, ProductCode, ProgramId, UserId, SourceId, AdmissionVersion,
             RuleVersion, ActivityDate, OccurredAtUtc, CreatedAtUtc)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @SourceId, @AdmissionVersion,
             @RuleVersion, @ActivityDate, @OccurredAtUtc, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<LoginEntryRow?> DayAsync(string product, Guid user, int day, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<LoginEntryRow>(ByDay, new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["UserId"] = user, ["ActivityDate"] = day
        }, token);

    internal Task<LoginEntryRow?> FindAsync(string product, Guid id, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<LoginEntryRow>(ById,
            new Dictionary<string, object?> { ["ProductCode"] = product, ["Id"] = id }, token);

    internal Task<int> InsertAsync(LoginEntryRow row, CancellationToken token) =>
        commands.ExecuteAsync(Insert, new Dictionary<string, object?>
        {
            ["Id"] = row.Id, ["ProductCode"] = row.ProductCode, ["ProgramId"] = row.ProgramId,
            ["UserId"] = row.UserId, ["SourceId"] = row.SourceId, ["AdmissionVersion"] = row.AdmissionVersion,
            ["RuleVersion"] = row.RuleVersion, ["ActivityDate"] = row.ActivityDate,
            ["OccurredAtUtc"] = row.OccurredAtUtc, ["CreatedAtUtc"] = row.CreatedAtUtc
        }, token);
}
