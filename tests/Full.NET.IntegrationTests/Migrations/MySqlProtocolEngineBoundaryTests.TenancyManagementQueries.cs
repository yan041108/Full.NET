using Dapper;
using Full.NET.IntegrationTests.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 平台租户、套餐与订阅查询")]
    [DataRow(true, DisplayName = "OceanBase 平台租户、套餐与订阅查询")]
    public Task Distributed_tenancy_management_queries(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyTenancyManagementQueriesAsync, includeTenantSubscriptions: true);

    private static async Task VerifyTenancyManagementQueriesAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        var scenario = new TenancyManagementQueryScenario();
        await using (var writer = IdentityDatabaseServices(settings, oceanBase, contentRoot).BuildServiceProvider())
        await using (var seed = writer.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        settings.UserID = oceanBase ? "tenancy_reader@test" : "tenancy_reader";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'tenancy_reader'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'tenancy_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'tenancy_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_tenancy_tenant TO 'tenancy_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_tenancy_tenant_package TO 'tenancy_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_tenancy_tenant_subscription TO 'tenancy_reader'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'tenancy_reader'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}
