using Full.NET.Data.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Growth.Persistence;

internal sealed record PromoterRow(Guid Id, Guid UserId, Guid ParticipantId, Guid RequestId, int ApplicationNo,
    int TermsVersion, int AdmissionVersion, string Status, int Version, DateTimeOffset CreatedAtUtc);
internal sealed record PromoterDecisionRow(Guid ActorId, string Status, string Note);
internal sealed record PromoterActionItem(int Version, string Status, string Note, DateTimeOffset CreatedAtUtc);

/// <summary>推广资格独立于身份和组织授权。所有查询及写入都约束当前租户和产品。</summary>
internal sealed class PromoterStore(IQueryExecutor queries, ICommandExecutor commands, IOptions<DatabaseOptions> database)
{
    internal bool Fetch => database.Value.Provider is DatabaseProvider.SqlServer or DatabaseProvider.Oracle;

    internal static Dictionary<string, object?> Args(string product, params (string Name, object? Value)[] values)
    {
        var args = new Dictionary<string, object?>(StringComparer.Ordinal) { ["ProductCode"] = product };
        foreach (var (name, value) in values)
            args.Add(name, value);
        return args;
    }

    internal Task<T?> FindAsync<T>(SqlStatement sql, Dictionary<string, object?> args, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<T>(sql, args, token);

    internal Task<IReadOnlyList<T>> ListAsync<T>(SqlStatement sql, Dictionary<string, object?> args, CancellationToken token) =>
        queries.QueryAsync<T>(sql, args, token);

    internal async Task<bool> WriteAsync(SqlStatement sql, Dictionary<string, object?> args, CancellationToken token) =>
        await commands.ExecuteAsync(sql, args, token).ConfigureAwait(false) == 1;
}

internal static class PromoterSql
{
    internal static readonly SqlStatement Mine = new(
        "growth.promoter_mine", """
        SELECT Id, UserId, ParticipantId, RequestId, ApplicationNo, TermsVersion, AdmissionVersion, Status, Version, CreatedAtUtc FROM fn_growth_promoter_application
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ParticipantId = @ParticipantId AND ApplicationNo = (
            SELECT MAX(a.ApplicationNo) FROM fn_growth_promoter_application a WHERE a.TenantId = @TenantId AND a.ProductCode = @ProductCode AND a.ParticipantId = @ParticipantId)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ByKey = new(
        "growth.promoter_by_key", """
        SELECT Id, UserId, ParticipantId, RequestId, ApplicationNo, TermsVersion, AdmissionVersion, Status, Version, CreatedAtUtc FROM fn_growth_promoter_application
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND RequestId = @RequestId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ById = new(
        "growth.promoter_by_id", """
        SELECT Id, UserId, ParticipantId, RequestId, ApplicationNo, TermsVersion, AdmissionVersion, Status, Version, CreatedAtUtc FROM fn_growth_promoter_application
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Insert = new(
        "growth.promoter_insert", """
        INSERT INTO fn_growth_promoter_application
            (Id, TenantId, ProductCode, UserId, ParticipantId, RequestId, ApplicationNo, TermsVersion, AdmissionVersion, Status, Version, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @UserId, @ParticipantId, @RequestId, @ApplicationNo, @TermsVersion,
            @AdmissionVersion, 'Pending', 1, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Update = new(
        "growth.promoter_update", """
        UPDATE fn_growth_promoter_application SET Status = @NextStatus, Version = Version + 1
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id AND Status = @Status AND Version = @Version AND UserId <> @ActorId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Append = new(
        "growth.promoter_append", """
        INSERT INTO fn_growth_promoter_action
            (Id, TenantId, ProductCode, ApplicationId, Version, ActorId, Status, Note, CreatedAtUtc)
        VALUES (@Id, @TenantId, @ProductCode, @ApplicationId, @Version, @ActorId, @Status, @Note, @CreatedAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement Decision = new(
        "growth.promoter_decision", """
        SELECT ActorId, Status, Note FROM fn_growth_promoter_action
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ApplicationId = @ApplicationId AND Version = @Version
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistoryFetch = new(
        "growth.promoter_history_fetch", """
        SELECT Version, Status, Note, CreatedAtUtc FROM fn_growth_promoter_action
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ApplicationId = @ApplicationId
        ORDER BY Version DESC OFFSET 0 ROWS FETCH NEXT 20 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement HistoryLimit = new(
        "growth.promoter_history_limit", """
        SELECT Version, Status, Note, CreatedAtUtc FROM fn_growth_promoter_action
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ApplicationId = @ApplicationId
        ORDER BY Version DESC LIMIT 20
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ListFetch = new(
        "growth.promoter_list_fetch", """
        SELECT Id, UserId, ParticipantId, RequestId, ApplicationNo, TermsVersion, AdmissionVersion, Status, Version, CreatedAtUtc FROM fn_growth_promoter_application
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Status = @Status
        ORDER BY CreatedAtUtc DESC, Id DESC OFFSET @Skip ROWS FETCH NEXT 20 ROWS ONLY
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal static readonly SqlStatement ListLimit = new(
        "growth.promoter_list_limit", """
        SELECT Id, UserId, ParticipantId, RequestId, ApplicationNo, TermsVersion, AdmissionVersion, Status, Version, CreatedAtUtc FROM fn_growth_promoter_application
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Status = @Status
        ORDER BY CreatedAtUtc DESC, Id DESC LIMIT 20
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
