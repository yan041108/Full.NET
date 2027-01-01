using Dapper;
using Full.NET.IntegrationTests.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 配额指标标识修复和用量基线对账")]
    [DataRow(true, DisplayName = "OceanBase 配额指标标识修复和用量基线对账")]
    public Task Distributed_quota_reconciliation(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyQuotaReconciliationAsync, includeQuotaReconciliation: true);

    private static async Task VerifyQuotaReconciliationAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "quota_reconcile@test" : "quota_reconcile";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'quota_reconcile'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'quota_reconcile'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'quota_reconcile'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_tenancy_tenant TO 'quota_reconcile'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_tenancy_quota_metric TO 'quota_reconcile'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_tenancy_quota_reservation TO 'quota_reconcile'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_tenant_member TO 'quota_reconcile'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_identity_member_seat_operation TO 'quota_reconcile'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_files_tenant_resource_file TO 'quota_reconcile'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'quota_reconcile'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await new QuotaReconciliationDatabaseScenario().VerifyAsync(scope.ServiceProvider, token);
    }
}
