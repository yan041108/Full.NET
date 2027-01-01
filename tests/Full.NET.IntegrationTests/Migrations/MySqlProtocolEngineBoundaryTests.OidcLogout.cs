using Dapper;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB OIDC 登出发布、租约接管和保留清理")]
    [DataRow(true, DisplayName = "OceanBase OIDC 登出发布、租约接管和保留清理")]
    public Task Distributed_oidc_logout_worker(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyOidcLogoutWorkerAsync, includeLogoutWorker: true);

    private static async Task VerifyOidcLogoutWorkerAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "logout_worker@test" : "logout_worker";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'logout_worker'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'logout_worker'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'logout_worker'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_outbox_message TO 'logout_worker'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_oidc_application TO 'logout_worker'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_oidc_application_session TO 'logout_worker'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_oidc_center_session TO 'logout_worker'@'%';
            GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_identity.fn_identity_oidc_logout_delivery TO 'logout_worker'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_oidc_signing_policy TO 'logout_worker'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_identity_oidc_signing_key TO 'logout_worker'@'%';
            GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_identity.fn_identity_oidc_signing_node TO 'logout_worker'@'%';
            GRANT SELECT, DELETE ON fullnet_identity.fn_identity_browser_session TO 'logout_worker'@'%';
            GRANT SELECT, DELETE ON fullnet_identity.fn_identity_oidc_authorization TO 'logout_worker'@'%';
            GRANT SELECT, DELETE ON fullnet_identity.fn_identity_oidc_token TO 'logout_worker'@'%';
            """, cancellationToken: token));
        var ownership = oceanBase
            ? """
              GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'logout_worker'@'%';
              GRANT EXECUTE ON PROCEDURE fullnet_identity.fn_messaging_lock_producer TO 'logout_worker'@'%';
              """
            : "GRANT SELECT ON fullnet_identity.fn_messaging_stream_ownership TO 'logout_worker'@'%'";
        await admin.ExecuteAsync(new CommandDefinition(ownership, cancellationToken: token));

        await using var provider = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddFullNetMemoryPack()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await new OidcLogoutDeliveryScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}
