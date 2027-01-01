using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Oidc.Stores;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Identity;

[TestClass]
public sealed class OidcStoreSqlResolverTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.TiDb)]
    [DataRow(DatabaseProvider.OceanBase)]
    public void Distributed_stores_select_explicit_host_statements(DatabaseProvider provider)
    {
        var resolver = Create(provider);
        Assert.AreSame(IdentityOidcSql.ListApplicationsMySql, resolver.ListApplications());
        Assert.AreSame(IdentityOidcSql.FindApplicationsByRedirectUriMySql, resolver.FindApplicationsByRedirectUri());
        Assert.AreSame(IdentityOidcSql.FindApplicationsByPostLogoutRedirectUriMySql, resolver.FindApplicationsByPostLogoutRedirectUri());
        Assert.AreSame(IdentityOidcSql.ListAuthorizationsMySql, resolver.ListAuthorizations());
        Assert.AreSame(IdentityOidcSql.ListScopesMySql, resolver.ListScopes());
        Assert.AreSame(IdentityOidcSql.FindScopesByResourceMySql, resolver.FindScopesByResource());
        Assert.AreSame(IdentityOidcSql.ListTokensMySql, resolver.ListTokens());
        Assert.AreSame(IdentityOidcSql.RedeemAuthorizationCodeTokenMySql, resolver.RedeemAuthorizationCodeToken());
        Assert.AreSame(IdentityOidcSql.PruneTokensMySql, resolver.PruneTokens());
        Assert.AreSame(IdentityOidcSql.PruneAuthorizationsMySql, resolver.PruneAuthorizations());
        foreach (var read in Statements(resolver))
            Assert.AreEqual(SqlDataScope.HostOnly, read().Scope);
    }

    [TestMethod]
    public void Unknown_provider_cannot_fall_back_to_sql_server_for_cleanup_or_redemption()
    {
        foreach (var read in Statements(Create((DatabaseProvider)999)))
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => read());
    }

    private static IdentityOidcStoreSqlResolver Create(DatabaseProvider provider) =>
        new(Options.Create(new DatabaseOptions { Provider = provider }));

    private static Func<SqlStatement>[] Statements(IdentityOidcStoreSqlResolver resolver) =>
    [
        resolver.ListApplications, resolver.FindApplicationsByRedirectUri,
        resolver.FindApplicationsByPostLogoutRedirectUri, resolver.ListAuthorizations,
        resolver.ListScopes, resolver.FindScopesByResource, resolver.ListTokens,
        resolver.RedeemAuthorizationCodeToken, resolver.PruneTokens, resolver.PruneAuthorizations,
    ];
}
