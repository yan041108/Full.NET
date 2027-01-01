using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Persistence;

namespace Full.NET.UnitTests.Identity;

/// <summary>管理查询只读取响应所需字段，防止改回完整记录时把凭据带入管理读路径。</summary>
[TestClass]
public sealed class AccessSettingsProjectionTests
{
    [TestMethod]
    public void Host_api_key_pages_exclude_key_hash() =>
        AssertExcluded("KeyHash", ApiKeySql.ListHostApiKeysSqlServer, ApiKeySql.ListHostApiKeysMySql);

    [TestMethod]
    public void Ldap_pages_and_details_exclude_bind_password() =>
        AssertExcluded("BindPasswordProtected", LdapConnectionSql.FindSummaryById,
            LdapConnectionSql.ListSqlServer, LdapConnectionSql.ListMySql);

    [TestMethod]
    public void OAuth_pages_and_details_exclude_client_secret() =>
        AssertExcluded("ClientSecretProtected", OAuthProviderSql.FindSummaryById,
            OAuthProviderSql.ListSqlServer, OAuthProviderSql.ListMySql, OAuthProviderSql.ListEnabledPublic);

    private static void AssertExcluded(string column, params SqlStatement[] statements)
    {
        foreach (var statement in statements)
        {
            Assert.AreEqual(SqlDataScope.HostOnly, statement.Scope, statement.Name);
            Assert.IsFalse(statement.Text.Contains(column, StringComparison.OrdinalIgnoreCase), statement.Name);
            Assert.IsFalse(statement.Text.Contains('*'), statement.Name);
        }
    }
}
