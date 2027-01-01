using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Organization;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Organization.Features.RegistrationAssignments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 组织目录、成员范围及关系写入")]
    [DataRow(true, DisplayName = "OceanBase 组织目录、成员范围及关系写入")]
    public Task Distributed_organization_dialects(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyOrganizationDialectsAsync);

    private static async Task VerifyOrganizationDialectsAsync(MySqlConnectionStringBuilder settings,
        bool oceanBase, CancellationToken token)
    {
        settings.GuidFormat = MySqlGuidFormat.Binary16;
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
        await ExecuteAsync("CREATE DATABASE fullnet_organization");
        settings.Database = "fullnet_organization";
        await admin.ChangeDatabaseAsync(settings.Database, token);

        var root = Directory.CreateTempSubdirectory("fullnet-organization-preset-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"002_Identity.sql"},{"name":"009_UuidBinaryContract.sql"},
                  {"name":"013_OrganizationUnit.sql"},{"name":"014_OrganizationUserUnit.sql"},
                  {"name":"025_OrganizationPosition.sql"},{"name":"026_OrganizationUserPosition.sql"},
                  {"name":"035_OrganizationPositionLevel.sql"},{"name":"307_OrganizationUnitLeadership.sql"},
                  {"name":"308_OrganizationReportingLines.sql"},{"name":"360_OrganizationRegistrationAssignments.sql"},
                  {"name":"392_OrganizationProfessionalTitle.sql"},{"name":"393_OrganizationPersonnelTag.sql"}]}}
                """, token);
            var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(3, (await runner.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "organization_runtime@test" : "organization_runtime";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'organization_runtime'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_organization.SchemaVersions TO 'organization_runtime'@'%';
                GRANT SELECT ON fullnet_organization.fn_uuid_contract_state TO 'organization_runtime'@'%';
                GRANT SELECT ON fullnet_organization.fn_organization_position_tag TO 'organization_runtime'@'%';
                GRANT SELECT, INSERT ON fullnet_organization.fn_identity_user TO 'organization_runtime'@'%';
                """);
            foreach (var table in new[] { "unit", "user_unit", "position", "user_position", "position_level",
                         "reporting_guard", "reporting_line", "unit_leadership", "registration_assignment" })
                await ExecuteAsync($"GRANT SELECT, INSERT, UPDATE ON fullnet_organization.fn_organization_{table} TO 'organization_runtime'@'%'");
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'organization_runtime'@'%'");

            // 租户与成员目录使用夹具，注册意图恢复、事务及数据库约束仍走实际实现。
            await using var services = IdentityDatabaseServices(settings, oceanBase, root.FullName)
                .AddScoped<ICurrentTenantContextWriter>(sp => (ICurrentTenantContextWriter)sp.GetRequiredService<ICurrentTenant>())
                .AddSingleton<IActiveTenantContextResolver, MissingOrganizationFixtureTenantResolver>()
                .AddSingleton<ITenantMemberSelectionDirectory>(new OrganizationProviderDatabaseScenario.FixtureMembers())
                .AddScoped<RegistrationAssignmentProcessor>()
                .BuildServiceProvider();
            await new OrganizationProviderDatabaseScenario().VerifyAsync(services, token);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class MissingOrganizationFixtureTenantResolver : IActiveTenantContextResolver
    {
        public Task<TenantContext?> ResolveActiveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<TenantContext?>(null);

        public Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(IReadOnlyCollection<Guid> tenantIds,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, TenantContext>>(
                new Dictionary<Guid, TenantContext>());
    }
}
