using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Oidc.Stores;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Full.NET.Modules.Identity.Retention;

internal sealed record IdentityOidcRetentionResult(
    int TokensDeleted,
    int AuthorizationsDeleted,
    int BrowserSessionsDeleted = 0,
    int LogoutDeliveriesDeleted = 0)
{
    public static IdentityOidcRetentionResult Empty { get; } = new(0, 0);

    public int TotalDeleted => TokensDeleted + AuthorizationsDeleted + BrowserSessionsDeleted + LogoutDeliveriesDeleted;
}

/// <summary>
/// OIDC 授权与令牌保留清理执行器；仅删除超过保留期且已失效的孤儿授权与令牌记录。
/// </summary>
internal sealed class IdentityOidcRetentionRunner(
    ICommandExecutor commandExecutor,
    IClock clock,
    IOptions<IdentityOidcOptions> oidcOptions,
    IOptions<DatabaseOptions> databaseOptions)
{
    public async Task<IdentityOidcRetentionResult> RunOnceAsync(
        IdentityOidcRetentionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled || !oidcOptions.Value.Enable)
        {
            return IdentityOidcRetentionResult.Empty;
        }

        var now = clock.UtcNow;
        var threshold = now.AddDays(-options.RetentionDays);
        var provider = databaseOptions.Value.Provider;
        var stores = new IdentityOidcStoreSqlResolver(databaseOptions);
        var deliveries = SqlStatementSelector.SelectReference(provider,
            IdentityOidcLogoutSql.PruneSqlServer, IdentityOidcLogoutSql.PruneMySql,
            distributedReference: IdentityOidcLogoutSql.PruneMySql);
        var sessions = SqlStatementSelector.SelectReference(provider,
            IdentityBrowserSessionSql.PruneSqlServer, IdentityBrowserSessionSql.PruneMySql,
            distributedReference: IdentityBrowserSessionSql.PruneMySql);
        var deliveriesDeleted = await commandExecutor.ExecuteAsync(deliveries,
            IdentitySqlParameters.Create(("Threshold", threshold)), cancellationToken).ConfigureAwait(false);
        var browserSessionsDeleted = await commandExecutor.ExecuteAsync(sessions,
            IdentitySqlParameters.Create(("Now", now)), cancellationToken).ConfigureAwait(false);
        var tokensDeleted = await commandExecutor.ExecuteAsync(
                stores.PruneTokens(),
                IdentitySqlParameters.Create(
                    ("Threshold", threshold),
                    ("ValidStatus", OpenIddictConstants.Statuses.Valid)),
                cancellationToken)
            .ConfigureAwait(false);
        var authorizationsDeleted = await commandExecutor.ExecuteAsync(
                stores.PruneAuthorizations(),
                IdentitySqlParameters.Create(
                    ("Threshold", threshold),
                    ("ValidStatus", OpenIddictConstants.Statuses.Valid)),
                cancellationToken)
            .ConfigureAwait(false);

        return new IdentityOidcRetentionResult(tokensDeleted, authorizationsDeleted, browserSessionsDeleted, deliveriesDeleted);
    }
}
