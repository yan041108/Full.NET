// OIDC 存储 SQL 解析；按数据库提供程序选择语句文本。
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Identity.Oidc.Stores;

/// <summary>按数据库提供程序解析 OIDC 存储 SQL；不支持的组合在首次访问时失败。</summary>
internal sealed class IdentityOidcStoreSqlResolver(IOptions<DatabaseOptions> databaseOptions)
{
    private DatabaseProvider Provider => databaseOptions.Value.Provider;

    internal SqlStatement ListApplications() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.ListApplicationsSqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.ListApplicationsMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };

    internal SqlStatement FindApplicationsByRedirectUri() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.FindApplicationsByRedirectUriSqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.FindApplicationsByRedirectUriMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };

    internal SqlStatement FindApplicationsByPostLogoutRedirectUri() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.FindApplicationsByPostLogoutRedirectUriSqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.FindApplicationsByPostLogoutRedirectUriMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };

    internal SqlStatement ListAuthorizations() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.ListAuthorizationsSqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.ListAuthorizationsMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };

    internal SqlStatement ListScopes() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.ListScopesSqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.ListScopesMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };

    internal SqlStatement ListTokens() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.ListTokensSqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.ListTokensMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };

    internal SqlStatement RedeemAuthorizationCodeToken() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.RedeemAuthorizationCodeToken,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.RedeemAuthorizationCodeTokenMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };

    internal SqlStatement FindScopesByResource() => Provider switch
    {
        DatabaseProvider.SqlServer => IdentityOidcSql.FindScopesByResourceSqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle => IdentityOidcSql.FindScopesByResourceMySql,
        _ => throw new InvalidOperationException("The configured database provider is not supported."),
    };
    internal SqlStatement PruneTokens() => Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
        ? IdentityOidcSql.PruneTokensMySql : IdentityOidcSql.PruneTokens;
    internal SqlStatement PruneAuthorizations() => Provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
        ? IdentityOidcSql.PruneAuthorizationsMySql : IdentityOidcSql.PruneAuthorizations;
}