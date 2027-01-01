using Dapper;
using Full.NET.IntegrationTests.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 订阅报价、回执与到期处理")]
    [DataRow(true, DisplayName = "OceanBase 订阅报价、回执与到期处理")]
    public Task Distributed_subscription_billing(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifySubscriptionBillingAsync, includeSubscriptionBilling: true);

    private static async Task VerifySubscriptionBillingAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        settings.UserID = oceanBase ? "billing_fixture@test" : "billing_fixture";
        settings.Password = Guid.NewGuid().ToString("N");
        await admin.ExecuteAsync(new CommandDefinition($"""
            CREATE USER 'billing_fixture'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'billing_fixture'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_tenancy_tenant TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_tenancy_tenant_package TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_tenancy_tenant_subscription TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT, UPDATE, DELETE ON fullnet_identity.fn_tenancy_quota_metric TO 'billing_fixture'@'%';
            GRANT SELECT, UPDATE ON fullnet_identity.fn_tenancy_settings TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_tenancy_entitlement_catalog TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_tenancy_tenant_entitlement_binding TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_tenancy_package_offer TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT, DELETE ON fullnet_identity.fn_tenancy_offer_entitlement TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT, UPDATE ON fullnet_identity.fn_tenancy_subscription_invoice TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_tenancy_invoice_entitlement TO 'billing_fixture'@'%';
            GRANT SELECT, INSERT ON fullnet_identity.fn_tenancy_domain_audit TO 'billing_fixture'@'%';
            """, cancellationToken: token));
        if (oceanBase) await admin.ExecuteAsync(new CommandDefinition(
            "GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'billing_fixture'@'%'", cancellationToken: token));

        await using var reader = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .BuildServiceProvider();
        await using var scope = reader.CreateAsyncScope();
        await new SubscriptionBillingDatabaseScenario().VerifyAsync(scope.ServiceProvider, token);
    }
}
