using Full.NET.Data.Abstractions;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>每个产品的首次奖励永久关联原钱包，不因授权版本或规则换版重新发放。</summary>
internal sealed record ActivationRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid UserId,
    Guid ParticipantId,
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
    internal GrowthReward Reward() => new(TenantId, ProductCode, ProgramId, UserId, Id, AdmissionVersion, ActivityDate, Amount, "Activation");
}

internal sealed class ActivationStore(IQueryExecutor queries, ICommandExecutor commands)
{
    private const string Projection = """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, ParticipantId, SourceId, AdmissionVersion, RuleVersion,
               TimeZoneId, ActivityDate, Amount, Status, GrantId, OccurredAtUtc, CreatedAtUtc
        FROM fn_growth_activation
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
        """;

    private static readonly SqlStatement Insert = new("growth.insert_activation", """
        INSERT INTO fn_growth_activation
            (Id, TenantId, ProductCode, ProgramId, UserId, ParticipantId, SourceId, AdmissionVersion, RuleVersion, TimeZoneId, ActivityDate, Amount, Status, GrantId, OccurredAtUtc, CreatedAtUtc)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @ParticipantId, @SourceId, @AdmissionVersion, @RuleVersion, @TimeZoneId, @ActivityDate, @Amount, @Status, @GrantId, @OccurredAtUtc, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement ById = new("growth.activation_by_id", Projection + " AND Id = @Id",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement ByUser = new("growth.activation_by_user", Projection + " AND UserId = @UserId",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 只读原申请，归并不产生新钱包或跨账号的权益转移。
    private const string Related = """
        ParticipantId = @ParticipantId OR UserId = @UserId
        OR ParticipantId IN (SELECT ParticipantId FROM fn_growth_identity
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND SurvivorId = @ParticipantId)
        OR UserId IN (SELECT UserId FROM fn_growth_identity
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND SurvivorId = @ParticipantId)
        """;

    private static readonly SqlStatement History = new("growth.activation_history", Projection + " AND (" + Related + ")",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Conflicts = new("growth.activation_conflicts",
        Projection + " AND (SourceId = @SourceId OR " + Related + ")", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Items = new("growth.merge_case_items", Projection + """
         AND Id IN (SELECT RewardId FROM fn_growth_case_item
             WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND CaseId = @CaseId)
         ORDER BY Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<IReadOnlyList<ActivationRow>> CaseItemsAsync(string product, Guid id, CancellationToken token) =>
        queries.QueryAsync<ActivationRow>(Items,
            new Dictionary<string, object?> { ["ProductCode"] = product, ["CaseId"] = id }, token);

    private static readonly SqlStatement Advance = new("growth.advance_activation", """
        UPDATE fn_growth_activation SET GrantId = @GrantId, Status = @NextStatus
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
          AND UserId = @UserId AND Id = @Id AND Status = @PreviousStatus
          AND (GrantId IS NULL OR GrantId = @GrantId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<ActivationRow?> FindAsync(string product, Guid id, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<ActivationRow>(ById,
            new Dictionary<string, object?> { ["ProductCode"] = product, ["Id"] = id }, token);

    internal Task<ActivationRow?> MineAsync(string product, Guid user, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<ActivationRow>(ByUser,
            new Dictionary<string, object?> { ["ProductCode"] = product, ["UserId"] = user }, token);

    internal Task<IReadOnlyList<ActivationRow>> HistoryAsync(string product, Guid user, Guid participant, CancellationToken token) =>
        queries.QueryAsync<ActivationRow>(History, new Dictionary<string, object?>
        {
            ["ProductCode"] = product, ["UserId"] = user, ["ParticipantId"] = participant
        }, token);

    internal Task<IReadOnlyList<ActivationRow>> ConflictsAsync(ProductActivation fact, CancellationToken token) =>
        queries.QueryAsync<ActivationRow>(Conflicts, new Dictionary<string, object?>
        {
            ["ProductCode"] = fact.ProductCode, ["UserId"] = fact.UserId,
            ["ParticipantId"] = fact.ParticipantId, ["SourceId"] = fact.Id
        }, token);

    internal Task<int> InsertAsync(ActivationRow row, CancellationToken token) =>
        commands.ExecuteAsync(Insert, new Dictionary<string, object?>
        {
            ["Id"] = row.Id,
            ["ProductCode"] = row.ProductCode,
            ["ProgramId"] = row.ProgramId,
            ["UserId"] = row.UserId,
            ["ParticipantId"] = row.ParticipantId,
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
            ["Id"] = row.Id, ["PreviousStatus"] = row.Status,
            ["NextStatus"] = receipt.Status, ["GrantId"] = receipt.GrantId
        }, token);
}
