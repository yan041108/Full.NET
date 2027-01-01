using Dapper;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Settings.Contracts;
using Full.NET.Modules.Settings.Features.ManageHostConfigEntries;
using Full.NET.Modules.Settings.Features.ManageHostDictItems;
using Full.NET.Modules.Settings.Features.ManageHostDictTypes;
using Full.NET.Modules.Settings.Features.ManageQuerySchemes;
using Full.NET.Modules.Settings.Features.ManageTenantDictItems;
using Full.NET.Modules.Settings.Features.ManageTenantDictTypes;
using Full.NET.Modules.Settings.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 配置批量并发、字典隔离与查询方案")]
    [DataRow(true, DisplayName = "OceanBase 配置批量并发、字典隔离与查询方案")]
    public Task Distributed_settings_preserve_batch_versions_and_scope(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyDistributedSettingsAsync);

    private static async Task VerifyDistributedSettingsAsync(MySqlConnectionStringBuilder settings, bool oceanBase,
        CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fullnet_settings");
        settings.Database = "fullnet_settings";
        await admin.ChangeDatabaseAsync(settings.Database, token);

        var root = Directory.CreateTempSubdirectory("fullnet-settings-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"020_SettingsDictionary.sql"},
                  {"name":"021_SettingsConfigEntry.sql"},{"name":"355_SettingsQuerySchemes.sql"}]}}
                """, token);
            var options = new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                OceanBaseTenant = oceanBase ? "test" : null, MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            };
            var migrator = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));
            Assert.AreEqual(1, (await migrator.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "settings_app@test" : "settings_app";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'settings_app'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_settings.SchemaVersions TO 'settings_app'@'%';
                GRANT SELECT ON fullnet_settings.fn_uuid_contract_state TO 'settings_app'@'%';
                GRANT SELECT,UPDATE,DELETE ON fullnet_settings.fn_settings_config_entry TO 'settings_app'@'%';
                GRANT SELECT ON fullnet_settings.fn_settings_dict_type TO 'settings_app'@'%';
                GRANT SELECT,UPDATE ON fullnet_settings.fn_settings_dict_item TO 'settings_app'@'%';
                GRANT SELECT,INSERT,UPDATE,DELETE ON fullnet_settings.fn_settings_query_scheme TO 'settings_app'@'%';
                GRANT SELECT,INSERT,UPDATE ON fullnet_settings.fn_settings_query_scheme_default TO 'settings_app'@'%';
                """);
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'settings_app'@'%'");

            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = options.Provider.ToString(),
                ["Database:ConnectionString"] = settings.ConnectionString,
                ["Database:MySqlGuidStorageMode"] = "Binary16",
                ["Database:OceanBaseTenant"] = options.OceanBaseTenant,
                ["FullNet:FrameworkManifest:ContentRoot"] = root.FullName,
            }).Build();
            await using var provider = new ServiceCollection().AddLogging()
                .AddScoped<ICurrentTenant, CurrentTenantAccessor>()
                .AddSingleton<IClock, SystemClock>()
                .AddSingleton<IIdGenerator, GuidV7IdGenerator>()
                .AddFullNetDapper(config, "Testing", migrationHost: true)
                .AddScoped<HostConfigEntryQueryService>()
                .AddScoped<HostConfigEntryManagementService>()
                .AddScoped<HostDictTypeQueryService>()
                .AddScoped<HostDictItemQueryService>()
                .AddScoped<TenantDictTypeQueryService>()
                .AddScoped<TenantDictItemQueryService>()
                .AddScoped<TenantDictItemManagementService>()
                .AddSingleton<IQuerySchemeContributor, SettingsGrid>()
                .AddSingleton<QuerySchemeCatalog>()
                .AddScoped<SettingsAuthorization>()
                .AddScoped<ICurrentSessionAuthorization>(sp => sp.GetRequiredService<SettingsAuthorization>())
                .AddScoped<QuerySchemeService>()
                .BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
            context.SetHost();
            await VerifyConfigurationBatchAsync(admin, services, token);
            await VerifySettingsDictionariesAsync(admin, services, context, token);
            await VerifySavedSchemesAsync(services, context, token);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task VerifyConfigurationBatchAsync(MySqlConnection admin, IServiceProvider services,
        CancellationToken token)
    {
        var rows = Enumerable.Range(0, 100).Select(i => new
        {
            Id = Guid.CreateVersion7(), Key = $"batch.item_{i:D2}", OrderNumber = i,
            Display = i == 99 ? "配置_100%" : "配置项",
        }).ToArray();
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_settings_config_entry (Id,ConfigKey,DisplayName,GroupName,ValueKind,Value,DisplayOrder,CreatedAtUtc)
            VALUES (@Id,@Key,@Display,'分组','string','before',@OrderNumber,UTC_TIMESTAMP(6))
            """, rows, cancellationToken: token));
        var service = services.GetRequiredService<HostConfigEntryManagementService>();
        var read = services.GetRequiredService<HostConfigEntryQueryService>();
        var page = (await read.ListAsync(2, 50, token, new(GroupName: "分组", Status: "active"))).Value!;
        Assert.AreEqual(100L, page.Total);
        Assert.AreEqual(rows[50].Id, page.Items.First().Id);
        Assert.AreEqual(rows[^1].Id, (await read.ListAsync(1, 10, token, new(DisplayName: "_100%"))).Value!.Items.Single().Id);
        Assert.HasCount(0, (await read.ListAsync(int.MaxValue, 100, token)).Value!.Items);

        var values = rows.Select(row => new ConfigValueUpdate(row.Key, $"更新\"{row.OrderNumber}\\值")).ToArray();
        values[^1] = new(rows[^1].Key, new string('测', 4000));
        var ids = rows.Select(row => row.Id).ToArray();
        Assert.IsFalse((await service.BatchUpdateValuesAsync([.. values, new("overflow", "limit")], token)).IsSuccess);
        Assert.IsFalse((await service.BatchDeleteAsync(ids, token)).IsSuccess);

        // 读版本后由独立连接更新一项。其余 99 条即使命中也必须随版本冲突整体回滚。
        var concurrent = ActivatorUtilities.CreateInstance<HostConfigEntryManagementService>(services,
            new SettingsBatchInterference(services.GetRequiredService<ICommandExecutor>(), admin, ids[^1]));
        Assert.AreEqual(SettingsErrorCodes.ConfigEntryVersionConflict,
            (await concurrent.BatchUpdateValuesAsync(values, token)).Error?.Code);
        Assert.AreEqual(99L, await CountAsync("SELECT COUNT(*) FROM fn_settings_config_entry WHERE Value='before' AND Version=1"));
        Assert.IsTrue((await service.BatchUpdateValuesAsync(values, token)).IsSuccess);
        var stored = (await admin.QueryAsync<string>(new CommandDefinition(
            "SELECT Value FROM fn_settings_config_entry ORDER BY DisplayOrder", cancellationToken: token))).ToArray();
        CollectionAssert.AreEqual(values.Select(v => v.Value).ToArray(), stored);

        Assert.AreEqual(100, await admin.ExecuteAsync(new CommandDefinition(
            "UPDATE fn_settings_config_entry SET IsActive=0,Version=Version+1", cancellationToken: token)));
        Assert.AreEqual(SettingsErrorCodes.ConfigEntryVersionConflict, (await concurrent.BatchDeleteAsync(ids, token)).Error?.Code);
        Assert.AreEqual(100L, await CountAsync("SELECT COUNT(*) FROM fn_settings_config_entry"));
        Assert.IsTrue((await service.BatchDeleteAsync(ids, token)).IsSuccess);
        Assert.AreEqual(0L, await CountAsync("SELECT COUNT(*) FROM fn_settings_config_entry"));

        Task<long> CountAsync(string sql) => admin.QuerySingleAsync<long>(new CommandDefinition(sql, cancellationToken: token));
    }

    private sealed class SettingsBatchInterference(ICommandExecutor inner, MySqlConnection admin, Guid id) : ICommandExecutor
    {
        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
        {
            Assert.IsTrue(statement == ConfigEntrySql.UpdateBatchCasDistributed || statement == ConfigEntrySql.DeleteBatchCasDistributed);
            Assert.AreEqual(1, await admin.ExecuteAsync(new CommandDefinition(
                "UPDATE fn_settings_config_entry SET Version=Version+1 WHERE Id=@Id", new { Id = id },
                cancellationToken: cancellationToken)));
            return await inner.ExecuteAsync(statement, parameters, cancellationToken);
        }
    }

    private static async Task VerifySettingsDictionariesAsync(MySqlConnection admin, IServiceProvider services,
        ICurrentTenantContextWriter context, CancellationToken token)
    {
        var a = new TenantContext(Guid.CreateVersion7(), "one", "甲");
        var b = new TenantContext(Guid.CreateVersion7(), "two", "乙");
        var host = await SeedAsync(null);
        var tenant = await SeedAsync(a.Id);
        var other = await SeedAsync(b.Id);
        var hostTypes = services.GetRequiredService<HostDictTypeQueryService>();
        var hostItems = services.GetRequiredService<HostDictItemQueryService>();
        var types = services.GetRequiredService<TenantDictTypeQueryService>();
        var items = services.GetRequiredService<TenantDictItemQueryService>();
        var manage = services.GetRequiredService<TenantDictItemManagementService>();
        var hostPage = (await hostTypes.ListAsync(1, 10, token, new(Name: "_%", Status: "active"))).Value!;
        Assert.AreEqual(host.Type, hostPage.Items.Single().Id);
        Assert.AreEqual(host.Second, (await hostItems.ListByTypeIdAsync(host.Type, 2, 1, token)).Value!.Items.Single().Id);
        Assert.AreEqual(host.First,
            (await hostItems.ListByTypeIdAsync(host.Type, 1, 10, token, new(Label: "_%"))).Value!.Items.Single().Id);
        Assert.IsFalse((await hostItems.ListByTypeIdAsync(tenant.Type, 1, 10, token)).IsSuccess);

        context.SetTenant(a);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => hostTypes.ListAsync(1, 10, token));
        Assert.AreEqual(tenant.Type, (await types.ListAsync(1, 1, token)).Value!.Items.Single().Id);
        Assert.HasCount(0, (await types.ListAsync(int.MaxValue, 100, token)).Value!.Items);
        Assert.AreEqual(tenant.Second, (await items.ListByTypeIdAsync(tenant.Type, 2, 1, token)).Value!.Items.Single().Id);
        Assert.HasCount(0, (await items.ListByTypeIdAsync(tenant.Type, int.MaxValue, 100, token)).Value!.Items);
        Assert.IsFalse((await items.ListByTypeIdAsync(other.Type, 1, 1, token)).IsSuccess);
        var change = new UpdateDictItemRequest("新标签", null, 1, 1);
        Assert.IsFalse((await manage.UpdateAsync(other.First, change, token)).IsSuccess);
        Assert.IsFalse((await manage.DisableAsync(other.First, token)).IsSuccess);
        Assert.AreEqual(2, (await manage.UpdateAsync(tenant.First, change, token)).Value!.Version);
        Assert.AreEqual(SettingsErrorCodes.DictItemVersionConflict,
            (await manage.UpdateAsync(tenant.First, change with { Label = "旧写入" }, token)).Error?.Code);
        var disabled = (await manage.DisableAsync(tenant.First, token)).Value!;
        Assert.IsFalse(disabled.IsActive);
        Assert.AreEqual("新标签", disabled.Label);
        Assert.AreEqual(3, disabled.Version);
        Assert.AreEqual(3, (await manage.DisableAsync(tenant.First, token)).Value!.Version);

        context.SetTenant(b);
        Assert.AreEqual(other.Type, (await types.ListAsync(1, 1, token)).Value!.Items.Single().Id);
        var untouched = (await items.GetByIdAsync(other.First, token)).Value!;
        Assert.AreEqual(1, untouched.Version);
        Assert.IsTrue(untouched.IsActive);
        Assert.IsFalse((await items.GetByIdAsync(tenant.First, token)).IsSuccess);
        context.SetHost();

        async Task<(Guid Type, Guid First, Guid Second)> SeedAsync(Guid? tenantId)
        {
            var ids = (Type: Guid.CreateVersion7(), First: Guid.CreateVersion7(), Second: Guid.CreateVersion7());
            await admin.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_settings_dict_type (Id,TenantId,Code,Name,DisplayOrder,CreatedAtUtc)
                VALUES (@Type,@Tenant,'order.state','状态_%',1,UTC_TIMESTAMP(6));
                INSERT INTO fn_settings_dict_item (Id,DictTypeId,Label,Value,DisplayOrder,CreatedAtUtc)
                VALUES (@First,@Type,'标签_%','first',1,UTC_TIMESTAMP(6)),
                       (@Second,@Type,'标签AB','second',2,UTC_TIMESTAMP(6));
                """, new { ids.Type, ids.First, ids.Second, Tenant = tenantId }, cancellationToken: token));
            return ids;
        }
    }

    private static async Task VerifySavedSchemesAsync(IServiceProvider services, ICurrentTenantContextWriter context,
        CancellationToken token)
    {
        const string grid = "settings.test_grid";
        var service = services.GetRequiredService<QuerySchemeService>();
        var auth = services.GetRequiredService<SettingsAuthorization>();
        var save = new SaveQuerySchemeRequest("我的查询", 1, new([], "id", false, [new("name", 0, 120, true, null)]), 0);
        var owner = auth.Actor.UserId;
        var host = (await service.SaveAsync(grid, null, save, token)).Value!;
        var hostId = host.Summary.Id;
        Assert.IsFalse((await service.ShareAsync(grid, hostId, new(true, 1), token)).IsSuccess);
        Assert.AreEqual(hostId, (await service.SetDefaultAsync(grid, new(hostId, 0), token)).Value!.Scheme!.Summary.Id);
        Assert.IsFalse((await service.SetDefaultAsync(grid, new(null, 0), token)).IsSuccess);
        Assert.IsTrue((await service.SaveAsync(grid, hostId, save with { Name = "修改", Version = 1 }, token)).IsSuccess);

        var a = new TenantContext(Guid.CreateVersion7(), "schemes-a", "租户甲");
        var b = new TenantContext(Guid.CreateVersion7(), "schemes-b", "租户乙");
        context.SetTenant(a);
        Assert.IsFalse((await service.GetAsync(grid, hostId, token)).IsSuccess);
        auth.Actor = new(owner, a.Id, Guid.CreateVersion7());
        Assert.IsFalse((await service.GetAsync(grid, hostId, token)).IsSuccess);
        var first = (await service.SaveAsync(grid, null, save, token)).Value!.Summary.Id;
        var second = (await service.SaveAsync(grid, null, save with { Name = "第二条" }, token)).Value!.Summary.Id;
        var page = (await service.ListAsync(grid, false, 1, null, token)).Value!;
        Assert.IsTrue(page.HasMore);
        var next = (await service.ListAsync(grid, false, 1, page.NextCursor, token)).Value!;
        CollectionAssert.AreEquivalent(new[] { first, second }, new[] { page.Items.Single().Id, next.Items.Single().Id });
        Assert.IsFalse(next.HasMore);
        Assert.IsTrue((await service.ShareAsync(grid, first, new(true, 1), token)).IsSuccess);

        auth.Actor = new(Guid.CreateVersion7(), a.Id, Guid.CreateVersion7());
        Assert.IsFalse((await service.ListAsync(grid, false, 1, page.NextCursor, token)).IsSuccess);
        Assert.AreEqual(first, (await service.ListAsync(grid, true, 10, null, token)).Value!.Items.Single().Id);
        Assert.IsFalse((await service.GetAsync(grid, second, token)).IsSuccess);
        Assert.IsFalse((await service.DeleteAsync(grid, first, 2, token)).IsSuccess);
        Assert.AreEqual(1L, (await service.SetDefaultAsync(grid, new(first, 0), token)).Value!.Version);
        var reader = auth.Actor;
        context.SetTenant(b);
        auth.Actor = new(reader.UserId, b.Id, Guid.CreateVersion7());
        Assert.HasCount(0, (await service.ListAsync(grid, true, 10, null, token)).Value!.Items);
        Assert.IsNull((await service.GetDefaultAsync(grid, token)).Value!.Scheme);
        context.SetTenant(a);
        auth.Actor = new(owner, a.Id, Guid.CreateVersion7());
        Assert.IsTrue((await service.DeleteAsync(grid, first, 2, token)).IsSuccess);
        auth.Actor = reader;
        Assert.IsTrue((await service.GetDefaultAsync(grid, token)).Value!.IsUnavailable);
        context.SetHost();
        auth.Actor = new(owner, null, Guid.CreateVersion7());
        Assert.AreEqual("修改", (await service.GetDefaultAsync(grid, token)).Value!.Scheme!.Summary.Name);
        Assert.IsTrue((await service.DeleteAsync(grid, hostId, 2, token)).IsSuccess);
        Assert.IsNull((await service.GetDefaultAsync(grid, token)).Value!.Scheme);
    }

    // 只提供业务目录和权威会话快照。租户上下文、作用域绑定及方案可见性仍在正式服务和执行器中校验。
    private sealed class SettingsGrid : IQuerySchemeContributor
    {
        public IReadOnlyCollection<QuerySchemeDefinition> Definitions { get; } =
            [new("settings.test_grid", 1, "identity.users.read", true, true, [], ["id"], ["name"])];
    }

    private sealed class SettingsAuthorization : ICurrentSessionAuthorization
    {
        internal AuthorizedSessionActor Actor { get; set; } = new(Guid.CreateVersion7(), null, Guid.CreateVersion7());

        public Task<AuthorizedSessionActor?> AuthorizeAsync(string permissionCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AuthorizedSessionActor?> AuthorizeAllAsync(IReadOnlyCollection<string> permissionCodes,
            CancellationToken cancellationToken = default)
        {
            Assert.IsTrue(permissionCodes.Contains("identity.users.read") &&
                permissionCodes.Any(code => code.StartsWith("settings.query_schemes.", StringComparison.Ordinal)));
            return Task.FromResult<AuthorizedSessionActor?>(Actor);
        }
    }
}
