using Dapper;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Modules.Identity.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB OIDC 发行锁、撤权和客户端重复播种")]
    [DataRow(true, DisplayName = "OceanBase OIDC 发行锁、撤权和客户端重复播种")]
    public Task Distributed_oidc_tenant_authorization(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyOidcTenantAuthorizationAsync, includeLogoutWorker: true);

    private static async Task VerifyOidcTenantAuthorizationAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "oidc_authority@test" : "oidc_authority";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'oidc_authority'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'oidc_authority'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_user TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_role TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_user_role TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_identity.fn_identity_role_permission TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_tenant_member TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_oidc_center_session TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_oidc_application TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_oidc_scope TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_oidc_signing_policy TO 'oidc_authority'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_oidc_signing_key TO 'oidc_authority'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'oidc_authority'@'%'", cancellationToken: token));

        var services = IdentityDatabaseServices(settings, oceanBase, contentRoot);
        services.AddIdentityOidcPersistence(new ConfigurationBuilder()
            .AddInMemoryCollection(IdentityOidcProtocolAssertions.Settings).Build());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await new OidcTenantAuthorizationScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}
