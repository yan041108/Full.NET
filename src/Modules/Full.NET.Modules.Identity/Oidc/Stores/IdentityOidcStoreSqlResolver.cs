// OIDC 存储 SQL 解析；按数据库提供程序选择语句文本。
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Identity.Oidc.Stores;

/// <summary>按数据库提供程序解析 OIDC 存储 SQL；不支持的组合在首次访问时失败。</summary>
internal sealed class IdentityOidcStoreSqlResolver(IOptions<DatabaseOptions> databaseOptions)
{
    private DatabaseProvider Provider => databaseOptions.Value.Provider;

    internal SqlStatement ListApplications() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.ListApplicationsSqlServer, IdentityOidcSql.ListApplicationsMySql,
            distributedReference: IdentityOidcSql.ListApplicationsMySql);

    internal SqlStatement FindApplicationsByRedirectUri() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.FindApplicationsByRedirectUriSqlServer, IdentityOidcSql.FindApplicationsByRedirectUriMySql,
            distributedReference: IdentityOidcSql.FindApplicationsByRedirectUriMySql);

    internal SqlStatement FindApplicationsByPostLogoutRedirectUri() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.FindApplicationsByPostLogoutRedirectUriSqlServer, IdentityOidcSql.FindApplicationsByPostLogoutRedirectUriMySql,
            distributedReference: IdentityOidcSql.FindApplicationsByPostLogoutRedirectUriMySql);

    internal SqlStatement ListAuthorizations() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.ListAuthorizationsSqlServer, IdentityOidcSql.ListAuthorizationsMySql,
            distributedReference: IdentityOidcSql.ListAuthorizationsMySql);

    internal SqlStatement ListScopes() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.ListScopesSqlServer, IdentityOidcSql.ListScopesMySql,
            distributedReference: IdentityOidcSql.ListScopesMySql);

    internal SqlStatement FindScopesByResource() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.FindScopesByResourceSqlServer, IdentityOidcSql.FindScopesByResourceMySql,
            distributedReference: IdentityOidcSql.FindScopesByResourceMySql);

    internal SqlStatement ListTokens() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.ListTokensSqlServer, IdentityOidcSql.ListTokensMySql,
            distributedReference: IdentityOidcSql.ListTokensMySql);

    internal SqlStatement RedeemAuthorizationCodeToken() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.RedeemAuthorizationCodeToken, IdentityOidcSql.RedeemAuthorizationCodeTokenMySql,
            distributedReference: IdentityOidcSql.RedeemAuthorizationCodeTokenMySql);

    internal SqlStatement PruneTokens() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.PruneTokens, IdentityOidcSql.PruneTokensMySql,
            distributedReference: IdentityOidcSql.PruneTokensMySql);

    internal SqlStatement PruneAuthorizations() =>
        SqlStatementSelector.SelectReference(Provider,
            IdentityOidcSql.PruneAuthorizations, IdentityOidcSql.PruneAuthorizationsMySql,
            distributedReference: IdentityOidcSql.PruneAuthorizationsMySql);
}
