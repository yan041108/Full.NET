using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Webhooks;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB Webhook 扇出、领取及重试")]
    [DataRow(true, DisplayName = "OceanBase Webhook 扇出、领取及重试")]
    public Task Distributed_webhooks_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyWebhooksDialectsAsync);

    private static async Task VerifyWebhooksDialectsAsync(MySqlConnectionStringBuilder settings, bool oceanBase,
        CancellationToken token)
    {
        const string database = "fullnet_webhooks_runtime";
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync($"CREATE DATABASE {database}");
        settings.Database = database;

        var root = Directory.CreateTempSubdirectory("fullnet-webhooks-dialects-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"227_Webhooks.sql"},
                  {"name":"274_WebhookFanoutBudget.sql"},{"name":"370_WebhookDeliveryAttempts.sql"}]}}
                """, token);
            var migrator = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(1, (await migrator.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "webhooks_runtime@test" : "webhooks_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'webhooks_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON {database}.SchemaVersions TO 'webhooks_runtime'@'%';
                GRANT SELECT ON {database}.fn_uuid_contract_state TO 'webhooks_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_webhooks_subscription TO 'webhooks_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_webhooks_fanout_budget TO 'webhooks_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_webhooks_delivery TO 'webhooks_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE ON {database}.fn_webhooks_delivery_attempt TO 'webhooks_runtime'@'%';
                """);
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'webhooks_runtime'@'%'");

            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName)
                .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
                .BuildServiceProvider();
            await new WebhookProviderDatabaseScenario().VerifyAsync(services, token);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
