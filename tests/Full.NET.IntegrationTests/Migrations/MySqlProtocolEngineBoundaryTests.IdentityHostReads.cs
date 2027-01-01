using Dapper;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageHostRoles;
using Full.NET.Modules.Identity.Features.ManageHostUsers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 平台用户筛选、导出和角色分页")]
    [DataRow(true, DisplayName = "OceanBase 平台用户筛选、导出和角色分页")]
    public Task Distributed_identity_host_reads(bool oceanBase) =>
        WithIdentityDatabaseAsync(oceanBase, VerifyIdentityHostReadsAsync);

    private static Task WithIdentityDatabaseAsync(bool oceanBase,
        Func<MySqlConnection, MySqlConnectionStringBuilder, bool, string, CancellationToken, Task> verify,
        bool includeTenantDirectory = false, bool includeRegistrationWays = false, bool includeAccessSettings = false,
        bool includeOidcManagement = false, bool includeLogoutWorker = false, bool includeOpenAccess = false,
        bool includeSuperAdministrators = false, bool includeBackgroundJobs = false,
        bool includeTenantSubscriptions = false, bool includeSubscriptionBilling = false, bool includeQuotaReconciliation = false, bool includeDocument = false) =>
        WithDatabaseAsync(oceanBase, async (settings, _, token) =>
        {
            settings.GuidFormat = MySqlGuidFormat.Binary16;
            await using var admin = new MySqlConnection(settings.ConnectionString);
            await admin.OpenAsync(token);
            Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
            if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint=ON");
            await ExecuteAsync("CREATE DATABASE fullnet_identity");
            settings.Database = "fullnet_identity";
            await admin.ChangeDatabaseAsync(settings.Database, token);

            var root = Directory.CreateTempSubdirectory("fullnet-identity-");
            try
            {
                var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
                // 邀请和租户管理查询使用共享租户目录与套餐外键。
                var directory = includeTenantDirectory || includeTenantSubscriptions || includeSubscriptionBilling || includeQuotaReconciliation
                    ? """{"name":"010_NamingExpand.sql"},{"name":"018_TenancyTenantPackage.sql"},"""
                    : "";
                var subscriptions = (includeTenantSubscriptions || includeSubscriptionBilling) ? """,{"name":"226_TenancyTenantSubscription.sql"}""" : "";
                var quota = includeQuotaReconciliation
                    ? """,{"name":"202_TenantResourceFile.sql"},{"name":"225_TenancyQuota.sql"},{"name":"229_TenancyQuotaMetricBinding.sql"},{"name":"324_IdentityMemberSeatOperations.sql"},{"name":"224_TenancyEntitlements.sql"},{"name":"325_TenancySubscriptionBilling.sql"},{"name":"226_TenancyTenantSubscription.sql"}"""
                    : "";
                var billing = includeSubscriptionBilling
                    ? """
                      ,{"name":"049_TenancyDomainAudit.sql"},{"name":"224_TenancyEntitlements.sql"},
                      {"name":"225_TenancyQuota.sql"},{"name":"264_TenancyLogCorrelation.sql"},
                      {"name":"325_TenancySubscriptionBilling.sql"},{"name":"376_SubscriptionRenewalSource.sql"},{"name":"377_SubscriptionPeriodSlots.sql"}
                      """
                    : "";
                var document = includeDocument
                    ? """
                      ,{"name":"001_Foundation.sql"},{"name":"053_DocumentHostFoundation.sql"},{"name":"093_DocumentAdminNetParity.sql"},
                      {"name":"094_MessagingStreamOwnership.sql"},{"name":"165_DocumentVersionDeletionAudit.sql"},{"name":"167_DocumentAccessLog.sql"},
                      {"name":"169_DocumentPreviewTask.sql"},{"name":"231_DocumentTagHotRecommended.sql"},{"name":"232_DocumentVersionRetentionSetting.sql"},
                      {"name":"269_PlatformDocumentLogCorrelation.sql"},{"name":"276_DocumentAnonymousPreviewRequester.sql"},{"name":"286_DocumentAccessLifecycle.sql"},
                      {"name":"288_DocumentQueryGovernance.sql"},{"name":"289_DocumentPreviewLifecycle.sql"},{"name":"356_DocumentRecentSearchIndex.sql"},
                      {"name":"366_DocumentTaxonomyWriteGuard.sql"},{"name":"383_DocumentItemWriteGuard.sql"},{"name":"384_DocumentShareCreation.sql"}
                      """
                    : "";
                var ways = includeRegistrationWays ? """{"name":"147_IdentityRegistrationPolicyAndWays.sql"},""" : "";
                var access = includeAccessSettings || includeOpenAccess ? """{"name":"031_IdentityApiKey.sql"},""" : "";
                if (includeAccessSettings)
                    access += """{"name":"149_IdentityLdapConnection.sql"},{"name":"151_IdentityOAuthProvider.sql"},""";
                if (includeOpenAccess)
                    access += """{"name":"138_IdentityOpenAccessClient.sql"},{"name":"140_IdentityOpenAccessClientQuota.sql"},""";
                var background = includeBackgroundJobs
                    ? """,{"name":"042_IdentitySignatureNonce.sql"},{"name":"151_IdentityOAuthProvider.sql"},{"name":"221_IdentityAccountChallenges.sql"},{"name":"363_IdentityChallengeDeliveryJournal.sql"}"""
                    : "";
                var administrators = includeSuperAdministrators
                    ? """,{"name":"005_SuperAdministrator.sql"},{"name":"006_SuperAdministratorAuditActor.sql"},{"name":"403_IdentityInteractiveLogin.sql"}"""
                    : "";
                var logout = includeLogoutWorker
                    ? """
                      ,{"name":"001_Foundation.sql"},{"name":"094_MessagingStreamOwnership.sql"},
                      {"name":"291_IdentityOidcSigningPolicy.sql"},{"name":"300_IdentityBrowserSession.sql"},
                      {"name":"302_IdentityOidcLogoutDelivery.sql"},{"name":"303_IdentityOidcKeyGovernance.sql"}
                      """
                    : includeOidcManagement ? """,{"name":"302_IdentityOidcLogoutDelivery.sql"}""" : "";
                await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), $$$"""
                    {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                      {"name":"002_Identity.sql"},{"name":"003_AuthorizationContext.sql"},
                      {"name":"009_UuidBinaryContract.sql"},{{{directory}}}{"name":"015_HostRoleDataScope.sql"},
                      {"name":"082_IdentityUserProfile.sql"},{"name":"084_IdentityOrganizationUnitProjection.sql"},
                      {{{ways}}}{{{access}}}{"name":"216_IdentityOidcProtocolState.sql"},{"name":"217_IdentityOidcSession.sql"},
                      {"name":"223_TenancyTenantMembership.sql"},
                      {"name":"275_IdentityOrganizationUserUnitProjection.sql"}{{{logout}}}{{{administrators}}}{{{background}}}{{{subscriptions}}}{{{billing}}}{{{quota}}}{{{document}}}]}}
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
                // 身份登录和传统 Outbox 索引是独立于基线记账的增量。
                var incrementCount = (includeSuperAdministrators ? 1 : 0) + (includeDocument || includeLogoutWorker ? 1 : 0);
                Assert.AreEqual(1 + incrementCount, (await migrator.MigrateAsync(token)).ExecutedScriptCount);
                await verify(admin, settings, oceanBase, root.FullName, token);
            }
            finally
            {
                root.Delete(true);
            }
        });

    private static async Task VerifyIdentityHostReadsAsync(MySqlConnection admin, MySqlConnectionStringBuilder settings,
        bool oceanBase, string contentRoot, CancellationToken token)
    {
        Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
        settings.UserID = oceanBase ? "identity_reader@test" : "identity_reader";
        settings.Password = Guid.NewGuid().ToString("N");
        await ExecuteAsync($"""
            CREATE USER 'identity_reader'@'%' IDENTIFIED BY '{settings.Password}';
            GRANT SELECT ON fullnet_identity.SchemaVersions TO 'identity_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_uuid_contract_state TO 'identity_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user TO 'identity_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_user_profile TO 'identity_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_organization_user_unit_projection TO 'identity_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_organization_unit_projection TO 'identity_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_role TO 'identity_reader'@'%';
            GRANT SELECT ON fullnet_identity.fn_identity_role_permission TO 'identity_reader'@'%';
            """);
        if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'identity_reader'@'%'");

        await using var provider = IdentityDatabaseServices(settings, oceanBase, contentRoot)
            .AddScoped<IdentityReadContext>()
            .AddScoped<IUserFieldProjectionResolver>(sp => sp.GetRequiredService<IdentityReadContext>())
            .AddScoped<IPermissionSnapshotReader>(sp => sp.GetRequiredService<IdentityReadContext>())
            .AddScoped<IActiveTenantContextResolver>(sp => sp.GetRequiredService<IdentityReadContext>())
            .AddScoped<HostUserQueryService>()
            .AddScoped<HostRoleQueryService>()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        await VerifyHostUserAndRolePagesAsync(admin, services, context, token);
    }

    private static IServiceCollection IdentityDatabaseServices(MySqlConnectionStringBuilder settings, bool oceanBase,
        string contentRoot)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = (oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb).ToString(),
            ["Database:ConnectionString"] = settings.ConnectionString,
            ["Database:MySqlGuidStorageMode"] = "Binary16",
            ["Database:OceanBaseTenant"] = oceanBase ? "test" : null,
            ["FullNet:FrameworkManifest:ContentRoot"] = contentRoot,
        }).Build();
        return new ServiceCollection().AddLogging()
            .AddScoped<ICurrentTenant, CurrentTenantAccessor>()
            .AddSingleton<IClock, SystemClock>()
            .AddSingleton<IIdGenerator, GuidV7IdGenerator>()
            .AddFullNetDapper(config, "Testing", migrationHost: true);
    }

    private static async Task VerifyHostUserAndRolePagesAsync(MySqlConnection admin, IServiceProvider services,
        ICurrentTenantContextWriter context, CancellationToken token)
    {
        var access = services.GetRequiredService<IdentityReadContext>();
        var tenant = access.Tenant.Id;
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var unit = Guid.CreateVersion7();
        var role = Guid.CreateVersion7();
        var otherRole = Guid.CreateVersion7();
        // 同名租户记录与同部门标识的异租户隶属关系都不能污染 Host 查询。
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_identity_user
                (Id,ScopeKey,TenantId,Username,NormalizedUsername,DisplayName,PasswordHash,IsActive,SecurityStamp,CreatedAtUtc)
            VALUES (@first,'host',NULL,'alpha','ALPHA','甲','unused',1,'a',UTC_TIMESTAMP()),
                   (@second,'host',NULL,'beta','BETA','乙_%','unused',1,'b',UTC_TIMESTAMP()),
                   (@third,@scope,@tenant,'beta','BETA','乙_%','unused',1,'c',UTC_TIMESTAMP());
            INSERT INTO fn_identity_user_profile (UserId,PhoneNumber,Email)
            VALUES (@second,'13800005678','beta@example.invalid');
            INSERT INTO fn_identity_organization_unit_projection
                (TenantId,UnitId,Name,IsActive,SourceVersion,SourceUpdatedAtUtc,ProjectedAtUtc)
            VALUES (@tenant,@unit,'研发',1,1,UTC_TIMESTAMP(),UTC_TIMESTAMP());
            INSERT INTO fn_identity_organization_user_unit_projection
                (TenantId,AssignmentId,UserId,UnitId,IsActive,SourceVersion,SourceUpdatedAtUtc)
            VALUES (@tenant,@assignment,@second,@unit,1,1,UTC_TIMESTAMP()),
                   (@other,@unrelated,@first,@unit,1,1,UTC_TIMESTAMP());
            INSERT INTO fn_identity_role (Id,ScopeKey,TenantId,Code,Name,IsSystem,IsActive,CreatedAtUtc)
            VALUES (@role,'host',NULL,'beta','角色_%',0,1,UTC_TIMESTAMP()),
                   (@systemRole,'host',NULL,'alpha','角色甲',1,0,UTC_TIMESTAMP()),
                   (@otherRole,@scope,@tenant,'beta','角色_%',0,1,UTC_TIMESTAMP());
            INSERT INTO fn_identity_role_permission (RoleId,PermissionCode)
            VALUES (@role,'identity.users.read'),(@otherRole,'tenant.only');
            """, new
        {
            first, second, third = Guid.CreateVersion7(), tenant, scope = $"tenant:{tenant:N}", unit,
            assignment = Guid.CreateVersion7(), other = Guid.CreateVersion7(), unrelated = Guid.CreateVersion7(),
            role, otherRole, systemRole = Guid.CreateVersion7(),
        }, cancellationToken: token));

        var users = services.GetRequiredService<HostUserQueryService>();
        var roles = services.GetRequiredService<HostRoleQueryService>();
        var page = (await users.ListAsync(first, 2, 1, true, token, new(Status: "active"))).Value!;
        Assert.AreEqual(2L, page.Total);
        Assert.AreEqual(second, page.Items.Single().Id);
        Assert.AreEqual("****5678", page.Items.Single().Profile?.PhoneNumber);
        Assert.HasCount(0, (await users.ListAsync(first, int.MaxValue, 100, false, token)).Value!.Items);
        var export = (await users.ExportAsync(first, true, token)).Value!;
        CollectionAssert.AreEqual(new[] { first, second }, export.Select(user => user.Id).ToArray());
        Assert.AreEqual("****5678", export[1].Profile?.PhoneNumber);
        var organization = new HostUserListFilter(OrganizationTenantId: tenant, OrganizationUnitId: unit);
        Assert.AreEqual(second, (await users.ListAsync(first, 1, 10, false, token, organization)).Value!.Items.Single().Id);
        Assert.IsFalse((await users.ListAsync(first, 1, 10, false, token,
            organization with { OrganizationTenantId = Guid.CreateVersion7() })).IsSuccess);
        Assert.HasCount(0, (await users.ListAsync(first, 1, 10, false, token, new(Phone: "1380000"))).Value!.Items);
        var masked = new HostUserListFilter(DisplayName: "_%", Phone: "5678", Email: "beta@");
        Assert.AreEqual(second, (await users.ListAsync(first, 1, 10, false, token, masked)).Value!.Items.Single().Id);
        access.Reveal = true;
        var revealed = (await users.ListAsync(first, 1, 10, true, token, new(Phone: "1380000"))).Value!;
        Assert.AreEqual("13800005678", revealed.Items.Single().Profile?.PhoneNumber);
        access.Readable = false;
        Assert.IsFalse((await users.ListAsync(first, 1, 10, false, token, masked)).IsSuccess);

        var rolePage = (await roles.ListAsync(2, 1, token)).Value!;
        Assert.AreEqual(2L, rolePage.Total);
        Assert.AreEqual(role, rolePage.Items.Single().Id);
        var filter = new HostRoleListFilter(Code: "bet", Name: "_%", Status: "active", RoleType: "custom");
        var filtered = (await roles.ListAsync(1, 10, token, filter)).Value!;
        Assert.AreEqual(1L, filtered.Total);
        Assert.AreEqual("identity.users.read", filtered.Items.Single().PermissionCodes.Single());
        Assert.HasCount(0, (await roles.ListAsync(int.MaxValue, 100, token)).Value!.Items);

        context.SetTenant(access.Tenant);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => users.ListAsync(first, 1, 10, false, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => users.ExportAsync(first, false, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => roles.ListAsync(1, 10, token));
    }

    // 固定授权和活动租户输入，所有业务查询仍经过正式的 Dapper 执行边界。
    private sealed class IdentityReadContext : IUserFieldProjectionResolver, IPermissionSnapshotReader,
        IActiveTenantContextResolver
    {
        public TenantContext Tenant { get; } = new(Guid.CreateVersion7(), "test", "测试租户");
        public bool Readable { get; set; } = true;
        public bool Reveal { get; set; }

        public Task<UserFieldProjection> ResolveAsync(Guid userId, Guid? tenantId, string resourceKey,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new UserFieldProjection(resourceKey, Readable ? ["phone_number", "email"] : []));

        public Task<PermissionSnapshot> ReadAsync(Guid userId, string scopeKey, Guid? tenantId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PermissionSnapshot(Reveal ? [IdentityUserManagementPermissions.RevealPhoneNumber] : [], false));

        public Task<TenantContext?> ResolveActiveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(tenantId == Tenant.Id ? Tenant : null);

        public Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(
            IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, TenantContext>>(tenantIds.Contains(Tenant.Id)
                ? new Dictionary<Guid, TenantContext> { [Tenant.Id] = Tenant }
                : new Dictionary<Guid, TenantContext>());
    }
}
