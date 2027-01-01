using Full.NET.Abstractions.Ids;
using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record MergeCaseRow(Guid Id, int ClaimCount, string Status, DateTimeOffset CreatedAtUtc,
    Guid? ReviewerId, DateTimeOffset? ReviewedAtUtc);

/// <summary>工单绑定不可变原件集合。按工单主键游标读取，核查不依赖当前积分计划。</summary>
internal sealed class MergeCaseStore(IQueryExecutor queries, ICommandExecutor commands, IIdGenerator ids)
{
    private const string Fields = "Id, ClaimCount, Status, CreatedAtUtc, ReviewerId, ReviewedAtUtc";
    private const string Scope = " FROM fn_growth_merge_case WHERE TenantId = @TenantId AND ProductCode = @ProductCode";
    private const string Page = "SELECT " + Fields + " FROM (SELECT " + Fields
        + ", ROW_NUMBER() OVER (ORDER BY Id) AS PositionNo" + Scope + " AND Status = @Status";
    private const string End = ") case_rows WHERE PositionNo <= 21 ORDER BY Id";
    private static readonly SqlStatement First = new("growth.list_merge_cases", Page + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement More = new("growth.more_merge_cases", Page + " AND Id > @AfterId" + End, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ById = new("growth.merge_case", "SELECT " + Fields + Scope + " AND Id = @Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement BySet = new("growth.merge_case_set", "SELECT " + Fields + Scope
        + " AND AnchorId = @AnchorId AND ClaimCount = @ClaimCount", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Insert = new("growth.insert_merge_case", """
        INSERT INTO fn_growth_merge_case (Id, TenantId, ProductCode, AnchorId, ClaimCount, Status, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @AnchorId, @ClaimCount, 'Open', @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Link = new("growth.link_case_item", """
        INSERT INTO fn_growth_case_item (Id, TenantId, ProductCode, CaseId, RewardId)
        VALUES (@Id, @TenantId, @ProductCode, @CaseId, @RewardId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Supersede = new("growth.supersede_merge_cases", """
        UPDATE fn_growth_merge_case SET Status = 'Superseded'
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Status = 'Open'
          AND ClaimCount < @ClaimCount AND AnchorId IN (SELECT RewardId FROM fn_growth_case_item
              WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND CaseId = @Id)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Decide = new("growth.review_merge_case", """
        UPDATE fn_growth_merge_case SET Status = @Status, ReviewerId = @ReviewerId, ReviewedAtUtc = @ReviewedAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Status = 'Open'
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static Dictionary<string, object?> Args(string product) => new() { ["ProductCode"] = product };

    internal Task<IReadOnlyList<MergeCaseRow>> ListAsync(string product, string status, Guid? after, CancellationToken token)
    {
        var args = Args(product);
        args.Add("Status", status);
        if (after.HasValue)
            args.Add("AfterId", after.Value);
        return queries.QueryAsync<MergeCaseRow>(after.HasValue ? More : First, args, token);
    }

    internal Task<MergeCaseRow?> FindAsync(string product, Guid id, CancellationToken token)
    {
        var args = Args(product);
        args.Add("Id", id);
        return queries.QuerySingleOrDefaultAsync<MergeCaseRow>(ById, args, token);
    }

    // 已确认的组只能整体扩展，含同一原件且数量相同的两个已确认集合一定相等。
    private static Dictionary<string, object?> SetArgs(string product, IReadOnlyList<ActivationRow> rows)
    {
        var args = Args(product);
        args.Add("AnchorId", rows.Min(x => x.Id));
        args.Add("ClaimCount", rows.Count);
        return args;
    }

    internal Task<MergeCaseRow?> ForSetAsync(string product, IReadOnlyList<ActivationRow> rows, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<MergeCaseRow>(BySet, SetArgs(product, rows), token);

    internal async Task CreateAsync(string product, Guid id, IReadOnlyList<ActivationRow> rows,
        DateTimeOffset now, CancellationToken token)
    {
        var args = SetArgs(product, rows);
        args.Add("Id", id);
        args.Add("CreatedAtUtc", now);
        if (await commands.ExecuteAsync(Insert, args, token).ConfigureAwait(false) != 1)
            throw new InvalidOperationException("growth.cases.insert_failed");
        foreach (var row in rows)
        {
            var item = Args(product);
            item.Add("Id", ids.NewId());
            item.Add("CaseId", id);
            item.Add("RewardId", row.Id);
            if (await commands.ExecuteAsync(Link, item, token).ConfigureAwait(false) != 1)
                throw new InvalidOperationException("growth.cases.link_failed");
        }
        var previous = Args(product);
        previous.Add("Id", id);
        previous.Add("ClaimCount", rows.Count);
        await commands.ExecuteAsync(Supersede, previous, token).ConfigureAwait(false);
    }

    internal Task<int> ReviewAsync(string product, Guid id, string status, Guid reviewer, DateTimeOffset now, CancellationToken token)
    {
        var args = Args(product);
        args.Add("Id", id);
        args.Add("Status", status);
        args.Add("ReviewerId", reviewer);
        args.Add("ReviewedAtUtc", now);
        return commands.ExecuteAsync(Decide, args, token);
    }
}
