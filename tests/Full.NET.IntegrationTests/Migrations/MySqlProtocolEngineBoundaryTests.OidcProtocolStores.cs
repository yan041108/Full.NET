using Dapper;
using Full.NET.IntegrationTests.Identity;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB OIDC 协议存储、兑换和保留清理")]
    [DataRow(true, DisplayName = "OceanBase OIDC 协议存储、兑换和保留清理")]
    public Task Distributed_oidc_protocol_stores(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyOidcProtocolStoresAsync);

    private static async Task VerifyOidcProtocolStoresAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "oidc_store@test" : "oidc_store";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'oidc_store'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'oidc_store'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'oidc_store'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_oidc_application TO 'oidc_store'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_oidc_scope TO 'oidc_store'@'%';
            GRANT SELECT, INSERT, DELETE ON fullnet_identity.fn_identity_oidc_authorization TO 'oidc_store'@'%';
            GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_identity.fn_identity_oidc_token TO 'oidc_store'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'oidc_store'@'%'", cancellationToken: token));

        await using var provider = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await new OidcProtocolStoreScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}
