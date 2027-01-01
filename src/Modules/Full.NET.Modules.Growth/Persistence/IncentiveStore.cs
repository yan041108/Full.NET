using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Contracts;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record ContributionRow(Guid Id, Guid TenantId, string ProductCode, Guid ProgramId, Guid UserId, Guid SourceId,
    string Kind, Guid AuthorId, Guid? ReviewerId, int AdmissionVersion, int ActivityDate, int Amount, string Status,
    Guid? GrantId, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReviewedAtUtc)
{
    internal GrowthReward Reward() => new(TenantId, ProductCode, ProgramId, UserId, Id, AdmissionVersion, ActivityDate, Amount, "Contribution");
}

/// <summary>成长值不读取钱包。贡献以原件为唯一键，积分处理只推进贡献的关联回执。</summary>
internal sealed class IncentiveStore(IQueryExecutor queries, ICommandExecutor commands, IOptions<DatabaseOptions> options)
{
    private const string Actor = " WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId";
    private const string Scope = " WHERE TenantId = @TenantId AND ProductCode = @ProductCode";
    private const string Rows = """
        SELECT Id, TenantId, ProductCode, ProgramId, UserId, SourceId, Kind, AuthorId, ReviewerId, AdmissionVersion,
               ActivityDate, Amount, Status, GrantId, CreatedAtUtc, ReviewedAtUtc FROM fn_growth_contribution
        """;

    private static SqlStatement Statement(string name, string sql) =>
        new("growth." + name, sql, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Experience = Statement("incentive_experience",
        "SELECT Experience FROM fn_growth_experience" + Actor);
    private static readonly SqlStatement AddProfile = Statement("incentive_add_profile", """
        INSERT INTO fn_growth_experience (Id, TenantId, ProductCode, UserId, Experience, Version)
        VALUES (@Id, @TenantId, @ProductCode, @UserId, 0, 1)
        """);
    private static readonly SqlStatement TouchProfile = Statement("incentive_touch_profile",
        "UPDATE fn_growth_experience SET Experience = Experience + @Amount, Version = Version + 1" + Actor);
    private static readonly SqlStatement Source = Statement("contribution_source", Rows + Scope + " AND SourceId = @SourceId");
    private static readonly SqlStatement Find = Statement("contribution_find", Rows + Scope + " AND Id = @Id");
    private const string List = Rows + Scope + " AND ProgramId = @ProgramId ORDER BY CreatedAtUtc DESC, Id DESC";
    private static readonly SqlStatement ListFetch = Statement("contribution_list_fetch", List + " OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY");
    private static readonly SqlStatement ListLimit = Statement("contribution_list_limit", List + " LIMIT 20 OFFSET @Skip");
    private static readonly SqlStatement AddContribution = Statement("contribution_add", """
        INSERT INTO fn_growth_contribution (Id, TenantId, ProductCode, ProgramId, UserId, SourceId, Kind, AuthorId,
            AdmissionVersion, ActivityDate, Amount, Status, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @ProgramId, @UserId, @SourceId, @Kind, @AuthorId,
            @AdmissionVersion, @ActivityDate, @Amount, @Status, @CreatedAtUtc)
        """);
    private static readonly SqlStatement Decide = Statement("contribution_decide", """
        UPDATE fn_growth_contribution SET Status = @Next, ReviewerId = @ReviewerId, ReviewedAtUtc = @ReviewedAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Status = 'Reviewing'
          AND AuthorId <> @ReviewerId AND UserId <> @ReviewerId
        """);
    private static readonly SqlStatement Apply = Statement("contribution_receipt", """
        UPDATE fn_growth_contribution SET Status = @Next, GrantId = @GrantId
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Status = @Status
          AND (GrantId IS NULL OR GrantId = @GrantId)
        """);

    private static Dictionary<string, object?> Args(string product, params (string Key, object? Value)[] values)
    {
        var args = new Dictionary<string, object?> { ["ProductCode"] = product };
        foreach (var (key, value) in values)
            args.Add(key, value);
        return args;
    }

    internal Task<long?> ExperienceAsync(string product, Guid user, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<long?>(Experience, Args(product, ("UserId", user)), token);

    /// <summary>在主命令事务外建立用户行，使首次并发和已存在时使用相同的加锁顺序。</summary>
    internal async Task PrepareAsync(string product, Guid user, Guid id, CancellationToken token)
    {
        if (await ExperienceAsync(product, user, token).ConfigureAwait(false) is not null)
            return;
        try
        {
            if (await commands.ExecuteAsync(AddProfile, Args(product, ("Id", id), ("UserId", user)), token).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("growth.experience.insert_failed");
        }
        catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            if (await ExperienceAsync(product, user, token).ConfigureAwait(false) is null)
                throw;
        }
    }

    internal async Task TouchAsync(string product, Guid user, int amount, CancellationToken token)
    {
        if (await commands.ExecuteAsync(TouchProfile, Args(product, ("UserId", user), ("Amount", amount)), token)
                .ConfigureAwait(false) != 1)
            throw new InvalidOperationException("growth.experience.update_failed");
    }

    internal Task<ContributionRow?> SourceAsync(string product, Guid source, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<ContributionRow>(Source, Args(product, ("SourceId", source)), token);

    internal Task<ContributionRow?> FindAsync(string product, Guid id, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<ContributionRow>(Find, Args(product, ("Id", id)), token);

    internal Task<IReadOnlyList<ContributionRow>> ListAsync(string product, Guid program, int skip, CancellationToken token) =>
        queries.QueryAsync<ContributionRow>(options.Value.Provider is DatabaseProvider.MySql ? ListLimit : ListFetch,
            Args(product, ("ProgramId", program), ("Skip", skip)), token);

    internal Task<int> InsertAsync(ContributionRow row, CancellationToken token) =>
        commands.ExecuteAsync(AddContribution, Args(row.ProductCode, ("Id", row.Id), ("ProgramId", row.ProgramId),
            ("UserId", row.UserId), ("SourceId", row.SourceId), ("Kind", row.Kind), ("AuthorId", row.AuthorId),
            ("AdmissionVersion", row.AdmissionVersion), ("ActivityDate", row.ActivityDate), ("Amount", row.Amount),
            ("Status", row.Status), ("CreatedAtUtc", row.CreatedAtUtc)), token);

    internal Task<int> DecideAsync(ContributionRow row, Guid reviewer, string next, DateTimeOffset now, CancellationToken token) =>
        commands.ExecuteAsync(Decide, Args(row.ProductCode, ("Id", row.Id), ("ReviewerId", reviewer), ("Next", next),
            ("ReviewedAtUtc", now)), token);

    internal Task<int> ApplyAsync(RewardState row, GrowthReceipt receipt, CancellationToken token) =>
        commands.ExecuteAsync(Apply, Args(row.ProductCode, ("Id", row.Id), ("Status", row.Status), ("Next", receipt.Status),
            ("GrantId", receipt.GrantId)), token);
}
