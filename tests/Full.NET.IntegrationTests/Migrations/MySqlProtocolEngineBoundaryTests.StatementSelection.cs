using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.Features.ManageHostMenus;
using Full.NET.Modules.Tenancy.Features.SubscriptionBilling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 菜单分页与订阅根锁")]
    [DataRow(true, DisplayName = "OceanBase 菜单分页与订阅根锁")]
    public Task Distributed_host_menu_and_subscription_use_registered_sql(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyHostMenuAndSubscriptionAsync);

    private static async Task VerifyHostMenuAndSubscriptionAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        await using var command = admin.CreateCommand();
        async Task ExecuteAsync(string sql)
        {
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(token);
        }

        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fn_statement_selection");
        settings.Database = "fn_statement_selection";
        var root = Directory.CreateTempSubdirectory("fullnet-statement-selection-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"001_Foundation.sql"},{"name":"009_UuidBinaryContract.sql"},
                  {"name":"010_NamingExpand.sql"},{"name":"012_IdentityNavigation.sql"},{"name":"018_TenancyTenantPackage.sql"},
                  {"name":"226_TenancyTenantSubscription.sql"}]}}
                """, token);
            var options = new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                OceanBaseTenant = oceanBase ? "test" : null,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            };
            var migrator = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));
            Assert.AreEqual(1, (await migrator.MigrateAsync(token)).ExecutedScriptCount);

            await admin.ChangeDatabaseAsync(settings.Database, token);
            const string tenantHex = "01989abcdef070008000000000000001";
            var tenant = Guid.ParseExact(tenantHex, "N");
            await ExecuteAsync($"""
                INSERT INTO fn_tenancy_tenant (Id,Identifier,Name,Domain,IsActive,CreatedAtUtc,LifecycleStatus)
                VALUES (UNHEX('{tenantHex}'),'statement-test','测试租户','statement-test.invalid',1,UTC_TIMESTAMP(6),'Active');
                INSERT INTO fn_identity_navigation
                    (Id,TenantId,ScopeKey,RouteName,Path,ComponentKey,Title,Caption,Icon,DisplayOrder,RequiredPermission,CreatedAtUtc)
                VALUES
                    (UNHEX('01989abcdef070008000000000000002'),NULL,'host','alpha','/alpha','test','甲','','',1,'',UTC_TIMESTAMP(6)),
                    (UNHEX('01989abcdef070008000000000000003'),NULL,'host','beta','/beta','test','乙','','',1,'',UTC_TIMESTAMP(6)),
                    (UNHEX('01989abcdef070008000000000000004'),UNHEX('{tenantHex}'),'{tenantHex}','tenant','/tenant','test','租户','','',0,'',UTC_TIMESTAMP(6));
                INSERT INTO fn_tenancy_tenant_subscription
                    (Id,TenantId,Status,CurrentPeriodStartUtc,CurrentPeriodEndUtc,CreatedAtUtc,UpdatedAtUtc)
                VALUES (UNHEX('01989abcdef070008000000000000005'),UNHEX('{tenantHex}'),'Active',
                    TIMESTAMPADD(DAY,-2,UTC_TIMESTAMP(6)),TIMESTAMPADD(DAY,-1,UTC_TIMESTAMP(6)),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6));
                """);
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"CREATE USER 'fn_statement_app'@'%' IDENTIFIED BY '{settings.Password}'");
            await ExecuteAsync("GRANT SELECT ON fn_statement_selection.SchemaVersions TO 'fn_statement_app'@'%'");
            await ExecuteAsync("GRANT SELECT ON fn_statement_selection.fn_uuid_contract_state TO 'fn_statement_app'@'%'");
            await ExecuteAsync("GRANT SELECT ON fn_statement_selection.fn_identity_navigation TO 'fn_statement_app'@'%'");
            await ExecuteAsync("GRANT SELECT,UPDATE ON fn_statement_selection.fn_tenancy_tenant TO 'fn_statement_app'@'%'");
            await ExecuteAsync("GRANT SELECT,UPDATE ON fn_statement_selection.fn_tenancy_tenant_subscription TO 'fn_statement_app'@'%'");
            if (oceanBase)
                await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'fn_statement_app'@'%'");
            settings.UserID = oceanBase ? "fn_statement_app@test" : "fn_statement_app";
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = options.Provider.ToString(),
                ["Database:ConnectionString"] = settings.ConnectionString,
                ["Database:MySqlGuidStorageMode"] = "Binary16",
                ["Database:OceanBaseTenant"] = options.OceanBaseTenant,
                ["FullNet:FrameworkManifest:ContentRoot"] = root.FullName,
            }).Build();
            await using var services = new ServiceCollection().AddLogging()
                .AddScoped<ICurrentTenant, CurrentTenantAccessor>()
                .AddSingleton<IClock, SystemClock>()
                .AddFullNetDapper(config, "Testing", migrationHost: true)
                .AddScoped<HostMenuQueryService>()
                .AddScoped<TenantSubscriptionWriteBoundary>()
                .BuildServiceProvider();
            await using var scope = services.CreateAsyncScope();
            var service = scope.ServiceProvider;
            var context = (ICurrentTenantContextWriter)service.GetRequiredService<ICurrentTenant>();
            var menus = service.GetRequiredService<HostMenuQueryService>();
            context.SetTenant(new TenantContext(tenant, "statement-test", "测试租户"));
            await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => menus.ListAsync(1, 1, token));
            context.SetHost();
            var page = await menus.ListAsync(2, 1, token);
            Assert.IsTrue(page.IsSuccess);
            Assert.AreEqual(2L, page.Value!.Total);
            Assert.AreEqual("beta", page.Value.Items.Single().RouteName);

            var subscription = service.GetRequiredService<TenantSubscriptionWriteBoundary>();
            var transaction = service.GetRequiredService<ICommandTransaction>();
            const string readStatus = "SELECT Status FROM fn_tenancy_tenant_subscription";
            command.CommandText = readStatus;
            Assert.AreEqual("Active", await command.ExecuteScalarAsync(token));
            await transaction.ExecuteAsync(async ct =>
            {
                Assert.IsTrue(await subscription.EnterAsync(tenant, ct));
                // 在业务事务提交前用独立会话验证，同一租户的另一位写入者不能取得根锁。
                await using var competing = await admin.BeginTransactionAsync(ct);
                await using var probe = admin.CreateCommand();
                probe.Transaction = competing;
                probe.CommandText = $"SELECT Id FROM fn_tenancy_tenant WHERE Id=UNHEX('{tenantHex}') FOR UPDATE NOWAIT";
                var conflict = await Assert.ThrowsExactlyAsync<MySqlException>(() => probe.ExecuteScalarAsync(ct));
                Assert.AreEqual(oceanBase ? 1205 : 3572, conflict.Number);
                await competing.RollbackAsync(ct);
                Assert.AreEqual("Active", await command.ExecuteScalarAsync(ct));
                return true;
            }, token);
            Assert.AreEqual("Expired", await command.ExecuteScalarAsync(token));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
