using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Identity.Features.ManageHostOnlineSessions;

/// <summary>Host 在线会话分页列表只读查询。</summary>
internal sealed class HostOnlineSessionQueryService(
    IMultiResultQueryExecutor multiResultQueryExecutor,
    IClock clock,
    IOptions<DatabaseOptions> databaseOptions)
{
    public async Task<Result<PagedResult<HostOnlineSessionResponse>>> ListAsync(
        int page,
        int pageSize,
        string? usernameContains,
        Guid? userId,
        DateTimeOffset? createdFromUtc,
        DateTimeOffset? createdToUtc,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var usernameFilter = NormalizeUsernameFilter(usernameContains);
        var timeRangeError = new IdentityContainsTimeRangePolicy(clock).Validate(
            createdFromUtc,
            createdToUtc,
            usernameFilter is not null,
            out var effectiveFromUtc,
            out var effectiveToUtc);
        if (timeRangeError is not null)
        {
            return Result<PagedResult<HostOnlineSessionResponse>>.Failure(timeRangeError);
        }

        var offset = (page - 1) * pageSize;
        var filter = IdentitySqlParameters.Create(
            ("NowUtc", clock.UtcNow),
            ("UsernameContains", usernameFilter),
            ("UserId", userId),
            ("CreatedFromUtc", effectiveFromUtc),
            ("CreatedToUtc", effectiveToUtc),
            ("Offset", offset),
            ("PageSize", pageSize));
        var pageStatement = databaseOptions.Value.Provider switch
        {
            DatabaseProvider.SqlServer => IdentityOidcSessionSql.PageActiveHostSessionsCombinedSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle =>
                IdentityOidcSessionSql.PageActiveHostSessionsCombinedMySql,
            _ => throw new InvalidOperationException(
                "The configured database provider is not supported."),
        };
        var pageResult = await multiResultQueryExecutor.QueryMultipleAsync(
                pageStatement,
                filter,
                async (reader, _) =>
                {
                    var total = await reader.ReadSingleOrDefaultAsync<long>()
                        .ConfigureAwait(false);
                    var rows = await reader.ReadAsync<OnlineSessionListRow>()
                        .ConfigureAwait(false);
                    return (Total: total, Rows: rows);
                },
                cancellationToken)
            .ConfigureAwait(false);
        var items = pageResult.Rows.Select(Map).ToArray();
        return Result<PagedResult<HostOnlineSessionResponse>>.Success(
            new PagedResult<HostOnlineSessionResponse>(items, page, pageSize, pageResult.Total));
    }

    private static HostOnlineSessionResponse Map(OnlineSessionListRow row) =>
        new(
            row.SessionId,
            row.UserId,
            row.Username,
            row.DisplayName,
            row.ClientId,
            row.ActiveTenantId,
            row.CreatedAtUtc,
            row.ExpiresAtUtc);

    private static string? NormalizeUsernameFilter(string? usernameContains)
    {
        var normalized = usernameContains?.Trim();
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }
}
