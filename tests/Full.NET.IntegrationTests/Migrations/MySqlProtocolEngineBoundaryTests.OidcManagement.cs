using Dapper;
using Full.NET.IntegrationTests.Identity;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB OIDC 客户端、授权与登出状态查询")]
    [DataRow(true, DisplayName = "OceanBase OIDC 客户端、授权与登出状态查询")]
    public Task Distributed_oidc_management(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyOidcManagementAsync, includeOidcManagement: true);

    private static async Task VerifyOidcManagementAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        var scenario = new OidcManagementQueryScenario();
        await using (var writer = IdentityDatabaseServices(settings, oceanBase, contentRoot).BuildServiceProvider())
        await using (var seed = writer.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        settings.UserID = oceanBase ? "oidc_reader@test" : "oidc_reader";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'oidc_reader'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'oidc_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'oidc_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_oidc_application TO 'oidc_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_oidc_authorization TO 'oidc_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_oidc_logout_delivery TO 'oidc_reader'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'oidc_reader'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}
