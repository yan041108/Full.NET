using Dapper;
using Full.NET.IntegrationTests.Identity;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 开放客户端、审计隔离和每日配额")]
    [DataRow(true, DisplayName = "OceanBase 开放客户端、审计隔离和每日配额")]
    public Task Distributed_open_access_clients(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyOpenAccessAsync, includeOpenAccess: true);

    private static async Task VerifyOpenAccessAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        var scenario = new OpenAccessClientQueryScenario();
        await using (var writer = IdentityDatabaseServices(settings, oceanBase, contentRoot).BuildServiceProvider())
        await using (var seed = writer.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        settings.UserID = oceanBase ? "open_access@test" : "open_access";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'open_access'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'open_access'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'open_access'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user TO 'open_access'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_api_key TO 'open_access'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_open_access_client TO 'open_access'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_auth_audit TO 'open_access'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'open_access'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}
