using Dapper;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Modules.Identity.Features.ManageRegistrationWays;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 平台注册方式分页与租户拒绝")]
    [DataRow(true, DisplayName = "OceanBase 平台注册方式分页与租户拒绝")]
    public Task Distributed_registration_ways(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyRegistrationWaysAsync, includeRegistrationWays: true);

    private static async Task VerifyRegistrationWaysAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        var scenario = new RegistrationWayQueryScenario();
        await using (var writer = IdentityDatabaseServices(settings, oceanBase, contentRoot).BuildServiceProvider())
        await using (var seed = writer.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        settings.UserID = oceanBase ? "way_reader@test" : "way_reader";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'way_reader'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'way_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'way_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user_registration_way TO 'way_reader'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'way_reader'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddScoped<RegistrationWayQueryService>()
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}
