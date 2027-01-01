using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Reporting.Features.ExecuteDefinitions;
using Full.NET.Modules.Reporting.Features.ManageDefinitions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 报表授权目录与空页总数")]
    [DataRow(true, DisplayName = "OceanBase 报表授权目录与空页总数")]
    public Task Distributed_published_report_catalog(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyPublishedReportCatalogAsync);

    private static async Task VerifyPublishedReportCatalogAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        const string database = "fullnet_report_catalog";
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        if (!oceanBase)
            await admin.ExecuteAsync(new CommandDefinition("SET GLOBAL tidb_enable_check_constraint = ON", cancellationToken: token));
        await admin.ExecuteAsync(new CommandDefinition($"CREATE DATABASE {database}", cancellationToken: token));
        settings.Database = database;
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        var provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
        var tenant = oceanBase ? "test" : null;
        var root = Directory.CreateTempSubdirectory("fullnet-report-catalog-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"001_Foundation.sql"},{"name":"009_UuidBinaryContract.sql"},
                  {"name":"175_ReportingDataSource.sql"},{"name":"177_ReportingDefinition.sql"},
                  {"name":"353_ReportingTenantPublication.sql"},{"name":"364_ReportingVersionTenantGrant.sql"}]}}
                """, token);
            var options = new DatabaseOptions
            {
                Provider = provider, ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, OceanBaseTenant = tenant,
            };
            var migrator = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            await migrator.MigrateAsync(token);

            var firstTenant = Guid.CreateVersion7();
            var otherTenant = Guid.CreateVersion7();
            var broadReport = Guid.CreateVersion7();
            var narrowReport = Guid.CreateVersion7();
            var foreignReport = Guid.CreateVersion7();
            var disabledReport = Guid.CreateVersion7();
            await using (var writer = new MySqlConnection(settings.ConnectionString))
            {
                await writer.OpenAsync(token);
                await SeedPublishedReportsAsync(writer, firstTenant, otherTenant, broadReport, narrowReport, foreignReport, disabledReport, token);
            }
            settings.UserID = oceanBase ? "report_reader@test" : "report_reader";
            settings.Password = Guid.NewGuid().ToString("N");
            await admin.ExecuteAsync(new CommandDefinition($"CREATE USER 'report_reader'@'%' IDENTIFIED BY '{settings.Password}'", cancellationToken: token));
            string[] tables = ["SchemaVersions", "fn_uuid_contract_state", "fn_reporting_definition",
                "fn_reporting_definition_version", "fn_reporting_data_source", "fn_reporting_definition_tenant_grant",
                "fn_reporting_definition_version_tenant_grant"];
            foreach (var table in tables)
                await admin.ExecuteAsync(new CommandDefinition($"GRANT SELECT ON {database}.{table} TO 'report_reader'@'%'", cancellationToken: token));
            if (oceanBase)
                await admin.ExecuteAsync(new CommandDefinition("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'report_reader'@'%'", cancellationToken: token));
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = provider.ToString(),
                ["Database:ConnectionString"] = settings.ConnectionString,
                ["Database:MySqlGuidStorageMode"] = "Binary16",
                ["Database:OceanBaseTenant"] = tenant,
                ["FullNet:FrameworkManifest:ContentRoot"] = root.FullName,
            }).Build();
            await using var services = new ServiceCollection().AddLogging()
                .AddScoped<ICurrentTenant, CurrentTenantAccessor>()
                .AddFullNetDapper(config, "Testing", migrationHost: true)
                .AddScoped<ReportingExecutionCatalog>()
                .AddScoped<ReportingDefinitionQueryService>()
                .BuildServiceProvider();
            await using var scope = services.CreateAsyncScope();
            var context = (ICurrentTenantContextWriter)scope.ServiceProvider.GetRequiredService<ICurrentTenant>();
            var catalog = scope.ServiceProvider.GetRequiredService<ReportingExecutionCatalog>();
            context.SetTenant(new TenantContext(firstTenant, "first", "首个租户"));
            var first = await catalog.ListAsync("100%_", 1, 1, token);
            Assert.IsTrue(first.IsSuccess);
            Assert.AreEqual(2L, first.Value!.Total);
            var broad = first.Value.Items.Single();
            Assert.AreEqual(broadReport, broad.Id);
            Assert.AreEqual(2, broad.VersionNumber);
            var next = await catalog.ListAsync("100%_", 2, 1, token);
            Assert.IsTrue(next.IsSuccess);
            var narrow = next.Value!.Items.Single();
            Assert.AreEqual(narrowReport, narrow.Id);
            Assert.AreEqual(1, narrow.VersionNumber);
            var empty = await catalog.ListAsync("100%_", int.MaxValue, 100, token);
            Assert.IsTrue(empty.IsSuccess);
            Assert.AreEqual(2L, empty.Value!.Total);
            Assert.HasCount(0, empty.Value.Items);

            context.SetTenant(new TenantContext(otherTenant, "other", "另一租户"));
            var other = await catalog.ListAsync("100%_", 1, 25, token);
            Assert.IsTrue(other.IsSuccess);
            Assert.AreEqual(foreignReport, other.Value!.Items.Single().Id);
            context.SetHost();
            Assert.IsFalse((await catalog.ListAsync(null, 1, 25, token)).IsSuccess);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task SeedPublishedReportsAsync(MySqlConnection writer, Guid firstTenant, Guid otherTenant,
        Guid broadReport, Guid narrowReport, Guid foreignReport, Guid disabledReport, CancellationToken token)
    {
        var group = Guid.CreateVersion7();
        var shared = Guid.CreateVersion7();
        var foreign = Guid.CreateVersion7();
        var disabled = Guid.CreateVersion7();
        await writer.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_reporting_group (Id,Name,SortOrder,IsEnabled,CreatedAtUtc,Version)
            VALUES (@GroupId,'测试分组',0,1,UTC_TIMESTAMP(6),1);
            INSERT INTO fn_reporting_data_source
                (Id,TenantId,Name,ProviderKey,ServerHost,Port,DatabaseName,Username,PasswordProtected,TrustServerCertificate,IsEnabled,CreatedAtUtc,Version)
            VALUES (@Shared,NULL,'共享','sql_server','localhost',1433,'fixture','fixture','fixture',0,1,UTC_TIMESTAMP(6),1),
                   (@Foreign,@OtherTenant,'另一租户','sql_server','localhost',1433,'fixture','fixture','fixture',0,1,UTC_TIMESTAMP(6),1),
                   (@Disabled,NULL,'已停用','sql_server','localhost',1433,'fixture','fixture','fixture',0,0,UTC_TIMESTAMP(6),1);
            """, new { GroupId = group, Shared = shared, Foreign = foreign, Disabled = disabled, OtherTenant = otherTenant }, cancellationToken: token));

        foreach (var (id, name, enabled, versions) in new[]
        {
            (broadReport, "A 100%_", true, new[] { shared, shared, foreign, disabled }),
            (narrowReport, "B 100%_", true, new[] { shared, shared }),
            (foreignReport, "C 100%_", true, new[] { foreign }),
            (disabledReport, "D 100%_", false, new[] { shared }),
        })
        {
            await writer.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_reporting_definition
                    (Id,GroupId,DataSourceId,DefinitionKey,Name,QueryPortKey,ParameterSchemaJson,LayoutConfigJson,LatestPublishedVersionNumber,IsEnabled,CreatedAtUtc,Version)
                VALUES (@Id,@GroupId,@Source,@Key,@Name,'report.test','[]','{}',@Latest,@Enabled,UTC_TIMESTAMP(6),1)
                """, new { Id = id, GroupId = group, Source = versions[^1], Key = id.ToString("N"),
                    Name = name, Latest = versions.Length, Enabled = enabled }, cancellationToken: token));
            foreach (var (offset, source) in versions.Index())
                await writer.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO fn_reporting_definition_version
                        (Id,DefinitionId,VersionNumber,DataSourceId,QueryPortKey,ParameterSchemaJson,LayoutConfigJson,PublishedByUserId,PublishedAtUtc)
                    VALUES (@Id,@Definition,@Number,@Source,'report.test','[]','{}',@Actor,UTC_TIMESTAMP(6))
                    """, new { Id = Guid.CreateVersion7(), Definition = id, Number = offset + 1, Source = source, Actor = firstTenant }, cancellationToken: token));
        }
        foreach (var (report, tenantId) in new[] { (broadReport, firstTenant), (disabledReport, firstTenant), (foreignReport, otherTenant) })
            await writer.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_reporting_definition_tenant_grant
                    (Id,DefinitionId,TenantId,IsEnabled,Version,CreatedAtUtc,CreatedByUserId)
                VALUES (@Id,@Report,@TenantId,1,1,UTC_TIMESTAMP(6),@TenantId)
                """, new { Id = Guid.CreateVersion7(), Report = report, TenantId = tenantId }, cancellationToken: token));
        foreach (var (report, number) in new[] { (broadReport, 2), (narrowReport, 1) })
            await writer.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_reporting_definition_version_tenant_grant
                    (Id,DefinitionId,TenantId,VersionNumber,GrantedByUserId,CreatedAtUtc)
                VALUES (@Id,@Report,@TenantId,@Number,@TenantId,UTC_TIMESTAMP(6))
                """, new { Id = Guid.CreateVersion7(), Report = report, TenantId = firstTenant, Number = number }, cancellationToken: token));
    }
}
