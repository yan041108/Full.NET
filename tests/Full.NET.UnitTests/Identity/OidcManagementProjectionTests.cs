using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Persistence;

namespace Full.NET.UnitTests.Identity;

/// <summary>检查两种参考方言的 OIDC 查询都只读取管理视图所需字段。</summary>
[TestClass]
public sealed class OidcManagementProjectionTests
{
    [TestMethod]
    public void Client_summary_excludes_credentials_and_protocol_settings() =>
        Check([IdentityOidcSql.FindClientSummaryById, IdentityOidcSql.ListApplicationsFilteredSqlServer,
            IdentityOidcSql.ListApplicationsFilteredMySql], "ClientSecret", "JsonWebKeySetJson", "SettingsJson");

    [TestMethod]
    public void Authorization_summary_excludes_private_properties() =>
        Check([IdentityOidcSql.FindAuthorizationDetailById, IdentityOidcSql.ListAuthorizationsFilteredSqlServer,
            IdentityOidcSql.ListAuthorizationsFilteredMySql, IdentityOidcSql.ListOwnPermanentSqlServer,
            IdentityOidcSql.ListOwnPermanentMySql], "PropertiesJson", "ClientSecret");

    [TestMethod]
    public void Logout_status_excludes_delivery_target_and_lease() =>
        Check([IdentityOidcLogoutSql.ListStatusSqlServer, IdentityOidcLogoutSql.ListStatusMySql],
            "TargetUri", "CenterSessionId", "UserId", "LeaseId", "LeaseUntilUtc");

    private static void Check(SqlStatement[] statements, params string[] excluded)
    {
        foreach (var statement in statements)
        {
            Assert.AreEqual(SqlDataScope.HostOnly, statement.Scope, statement.Name);
            Assert.IsFalse(statement.Text.Contains('*'), statement.Name);
            foreach (var column in excluded)
                Assert.IsFalse(statement.Text.Contains(column, StringComparison.OrdinalIgnoreCase), statement.Name);
        }
    }
}
