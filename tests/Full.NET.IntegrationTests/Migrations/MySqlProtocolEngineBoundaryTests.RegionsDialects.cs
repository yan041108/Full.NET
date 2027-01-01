using Dapper;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Regions.Contracts;
using Full.NET.Modules.Regions.Features.ManageAdministrativeRegions;
using Full.NET.Modules.Regions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 行政区域分页、树查询、导入与级联删除")]
    [DataRow(true, DisplayName = "OceanBase 行政区域分页、树查询、导入与级联删除")]
    public Task Distributed_regions_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyRegionsDialectsAsync);

    private static async Task VerifyRegionsDialectsAsync(MySqlConnectionStringBuilder settings, bool oceanBase,
        CancellationToken token)
    {
        const string database = "fullnet_regions_runtime";
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync($"CREATE DATABASE {database}");
        settings.Database = database;

        var root = Directory.CreateTempSubdirectory("fullnet-regions-dialects-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"136_RegionsAdministrativeRegion.sql"},
                  {"name":"385_RegionsTreeRevision.sql"}]}}
                """, token);
            var migrator = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(2, (await migrator.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "regions_runtime@test" : "regions_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'regions_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON {database}.SchemaVersions TO 'regions_runtime'@'%';
                GRANT SELECT ON {database}.fn_uuid_contract_state TO 'regions_runtime'@'%';
                GRANT SELECT, INSERT, UPDATE, DELETE ON {database}.fn_regions_administrative_region TO 'regions_runtime'@'%';
                GRANT SELECT, INSERT ON {database}.fn_regions_dataset_manifest TO 'regions_runtime'@'%';
                GRANT SELECT, UPDATE ON {database}.fn_regions_tree_revision TO 'regions_runtime'@'%';
                """);
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'regions_runtime'@'%'");

            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName)
                .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
                .AddScoped<AdministrativeRegionQueryService>()
                .AddScoped<AdministrativeRegionManagementService>()
                .AddScoped<AdministrativeRegionImportService>()
                .BuildServiceProvider();
            await using var scope = services.CreateAsyncScope();
            var runtime = scope.ServiceProvider;
            runtime.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            await VerifyRegionsScenarioAsync(runtime, admin, database, token);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task VerifyRegionsScenarioAsync(IServiceProvider runtime, MySqlConnection admin,
        string database, CancellationToken token)
    {
        var query = runtime.GetRequiredService<AdministrativeRegionQueryService>();
        var management = runtime.GetRequiredService<AdministrativeRegionManagementService>();
        var importer = runtime.GetRequiredService<AdministrativeRegionImportService>();
        var executor = runtime.GetRequiredService<IQueryExecutor>();
        Task<long> RevisionAsync() => executor.QuerySingleOrDefaultAsync<long>(
            AdministrativeRegionSql.GetTreeRevision, cancellationToken: token);
        static T RequireValue<T>(Result<T> result)
        {
            Assert.IsTrue(result.IsSuccess, result.Error?.Code);
            return result.Value!;
        }

        async Task<AdministrativeRegionResponse> CreateAsync(Guid? parent, string code, string name, int level)
        {
            var result = await management.CreateAsync(new CreateAdministrativeRegionRequest(
                parent, code, name, null, null, null, null, level, null, null, null, null, 0, null), token);
            return RequireValue(result);
        }

        Assert.AreEqual(1L, await RevisionAsync());
        var root = await CreateAsync(null, "100000", "待删根", 1);
        var branch = await CreateAsync(root.Id, "100100", "待删分支", 2);
        var leaf = await CreateAsync(branch.Id, "100101", "待删末级", 3);
        var keep = await CreateAsync(null, "200000", "保留根", 1);

        var firstPage = RequireValue(await query.ListAsync(1, 1, null, "待删", null, null, token));
        Assert.AreEqual(3L, firstPage.Total);
        Assert.HasCount(1, firstPage.Items);
        var emptyPage = RequireValue(await query.ListAsync(int.MaxValue, 100, null, "待删", null, null, token));
        Assert.AreEqual(firstPage.Total, emptyPage.Total);
        Assert.IsEmpty(emptyPage.Items);

        var child = RequireValue(await query.ListChildrenAsync(root.Id, token)).Single();
        Assert.AreEqual(branch.Id, child.Id);
        Assert.IsTrue(child.HasChildren);
        var shallow = RequireValue(await query.GetTreeAsync(root.Id, 1, token)).Single();
        Assert.AreEqual(branch.Id, shallow.Id);
        Assert.IsEmpty(shallow.Children);
        var deep = RequireValue(await query.GetTreeAsync(root.Id, 5, token)).Single();
        Assert.AreEqual(leaf.Id, deep.Children.Single().Id);

        var dataset = new ImportAdministrativeRegionsRequest("regions-runtime", "1", "runtime-digest",
            AdministrativeRegionImportMergeModes.Merge,
            [new("200100", keep.Code, "保留子级", null, null, null, null, 2, null, null, null, null, null)]);
        var preview = RequireValue(await importer.PreviewAsync(dataset, token));
        Assert.AreEqual("200100", preview.Added.Single().Code);

        var revision = await RevisionAsync();
        var cycle = await management.UpdateAsync(root.Id,
            new(leaf.Id, root.Name, null, null, null, null, 4, null, null, null, null, 0, null, root.Version), token);
        Assert.AreEqual(RegionsErrorCodes.ParentCycle, cycle.Error?.Code);
        var staleDelete = await management.DeleteAsync(root.Id, new(root.Version + 1), token);
        Assert.AreEqual(RegionsErrorCodes.ConcurrencyConflict, staleDelete.Error?.Code);
        Assert.AreEqual(revision, await RevisionAsync());
        Assert.IsTrue((await query.GetByIdAsync(leaf.Id, token)).IsSuccess);

        var actor = Guid.CreateVersion7();
        var firstImport = RequireValue(await importer.ApplyAsync(new(dataset, preview.PreviewToken), actor, token));
        Assert.AreEqual(1, firstImport.AddedCount);
        var nextDataset = dataset with { DatasetVersion = "2" };
        var nextPreview = RequireValue(await importer.PreviewAsync(nextDataset, token));

        // 用定向数据覆盖树节点上限及分批删除，避免逐行 API 准备一万条记录。
        await admin.ChangeDatabaseAsync(database, token);
        Assert.AreEqual(AdministrativeRegionQueryService.MaxTreeNodes, await admin.ExecuteAsync(
            new CommandDefinition("""
                INSERT INTO fn_regions_administrative_region
                    (Id, ParentId, Code, Name, Level, DisplayOrder, CreatedAtUtc, Version)
                WITH digits AS (
                    SELECT 0 AS n UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4
                    UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9
                )
                SELECT UNHEX(CONCAT('0100000000007000800000000000', a.n, b.n, c.n, d.n)), @ParentId,
                    CONCAT('1009', a.n, b.n, c.n, d.n), '批量末级', 3, 0, UTC_TIMESTAMP(6), 1
                FROM digits a CROSS JOIN digits b CROSS JOIN digits c CROSS JOIN digits d
                """, new { ParentId = branch.Id }, cancellationToken: token)));
        Assert.AreEqual(RegionsErrorCodes.TreeTooLarge, (await query.GetTreeAsync(root.Id, 2, token)).Error?.Code);
        Assert.AreEqual(branch.Id, RequireValue(await query.GetTreeAsync(root.Id, 1, token)).Single().Id);

        var deleted = await management.DeleteAsync(root.Id, new(root.Version), token);
        Assert.IsTrue(deleted.IsSuccess, deleted.Error?.Code);
        Assert.IsFalse((await query.GetByIdAsync(root.Id, token)).IsSuccess);
        Assert.IsFalse((await query.GetByIdAsync(branch.Id, token)).IsSuccess);
        Assert.IsFalse((await query.GetByIdAsync(leaf.Id, token)).IsSuccess);
        Assert.AreEqual(2L, RequireValue(await query.ListAsync(1, 1, null, null, null, null, token)).Total);
        Assert.IsTrue((await query.GetByIdAsync(keep.Id, token)).IsSuccess);
        Assert.AreEqual("200100", RequireValue(await query.ListChildrenAsync(keep.Id, token)).Single().Code);

        var staleImport = await importer.ApplyAsync(new(nextDataset, nextPreview.PreviewToken), actor, token);
        Assert.AreEqual(RegionsErrorCodes.ConcurrencyConflict, staleImport.Error?.Code);
        var manifest = RequireValue(await query.GetLatestManifestAsync(dataset.DatasetKey, token));
        Assert.AreEqual(firstImport.Manifest.Id, manifest.Id);
        Assert.AreEqual(dataset.DatasetVersion, manifest.DatasetVersion);
    }
}
