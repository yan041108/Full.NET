using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.DataScope;
using Full.NET.Modules.Organization.Contracts;
using Full.NET.Modules.Organization.DataScope;
using Full.NET.Modules.Organization.Features.HostUserManagementReference;
using Full.NET.Modules.Organization.Features.ManageReportingLines;
using Full.NET.Modules.Organization.Features.ManageTenantPositionLevels;
using Full.NET.Modules.Organization.Features.ManageTenantPositions;
using Full.NET.Modules.Organization.Features.ManageTenantUnits;
using Full.NET.Modules.Organization.Features.ManageTenantUserPositions.Queries;
using Full.NET.Modules.Organization.Features.ManageTenantUserUnits;
using Full.NET.Modules.Organization.Features.ManageTenantUserUnits.Queries;
using Full.NET.Modules.Organization.Features.ManageUnitLeadership;
using Full.NET.Modules.Organization.Features.RegistrationAssignments;
using Full.NET.Modules.Organization.HostDashboard;
using Full.NET.Modules.Organization.TenantUnits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Organization;

[TestClass]
[DoNotParallelize]
public sealed class OrganizationProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Organization_preserves_membership_and_scope_boundaries(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = deadline.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await new OrganizationProviderDatabaseScenario().VerifyAsync(factory.Services, token);
    }
}

/// <summary>使用同一组互有重叠的租户机构键检查六库组织查询与写入边界。</summary>
internal sealed class OrganizationProviderDatabaseScenario
{
    private readonly Guid _tenant = Guid.CreateVersion7();
    private readonly Guid _foreignTenant = Guid.CreateVersion7();
    private readonly Guid _actor = Guid.CreateVersion7();
    private readonly Guid _other = Guid.CreateVersion7();
    private readonly Guid _root = Guid.CreateVersion7();
    private readonly Guid _child = Guid.CreateVersion7();
    private readonly Guid _outside = Guid.CreateVersion7();
    private readonly Guid _disabled = Guid.CreateVersion7();
    private readonly Guid _foreignUnit = Guid.CreateVersion7();
    private readonly Guid _position = Guid.CreateVersion7();
    private readonly Guid _level = Guid.CreateVersion7();
    private readonly Guid _intent = Guid.CreateVersion7();

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = sp.GetRequiredService<ICurrentTenant>();
        var context = (ICurrentTenantContextWriter)tenant;
        var query = sp.GetRequiredService<IQueryExecutor>();
        var commands = sp.GetRequiredService<ICommandExecutor>();
        var database = sp.GetRequiredService<IOptions<DatabaseOptions>>();
        var clock = sp.GetRequiredService<IClock>();
        context.SetHost();
        await SeedAsync(commands, clock.UtcNow, token);

        var memberships = new TenantOrganizationUserMembershipReader(query, database);
        var membershipTargets = new TenantOrganizationMembershipTarget[]
        {
            new(_tenant, _root), new(_tenant, _child), new(_tenant, _root), new(_foreignTenant, _foreignUnit),
        };
        Assert.AreEqual(2L, await memberships.CountDistinctActiveMembersAsync(membershipTargets, token));
        var crossed = new TenantOrganizationMembershipTarget[] { new(_tenant, _foreignUnit), new(_foreignTenant, _root) };
        Assert.AreEqual(0L, await memberships.CountDistinctActiveMembersAsync(crossed, token));
        Assert.AreEqual(0L, await memberships.CountDistinctActiveMembersAsync([new(_tenant, _disabled)], token));
        var directory = new TenantOrganizationUnitDirectory(query, database);
        Assert.IsTrue(await directory.AreActiveUnitsAsync(membershipTargets, token));
        Assert.IsFalse(await directory.AreActiveUnitsAsync(crossed, token));
        Assert.IsFalse(await directory.AreActiveUnitsAsync([new(_tenant, _disabled)], token));

        var hostReference = new HostUserManagementReferenceService(query, context,
            new FixtureTenantResolver(new TenantContext(_tenant, "org-fixture", "组织验证")), new FixtureMembers(_actor), database);
        var reference = Read(await hostReference.GetReferenceAsync(_tenant, token, [_actor], unitSearch: "a-root"));
        Assert.AreEqual(_root, reference.Units.Single().Id);
        Assert.AreEqual(_position, reference.UserPositions.Single().PositionId);
        Assert.HasCount(2, reference.UserUnits);
        Assert.IsTrue(tenant.IsHost);

        var catalog = new OrganizationUnitProjectionCatalog(query, database);
        var head = Read(await catalog.ListAsync(_tenant, null, 2, token));
        Assert.IsTrue(head.HasMore);
        var tail = Read(await catalog.ListAsync(_tenant, head.NextAfterUnitId, 2, token));
        Assert.IsFalse(tail.HasMore);
        CollectionAssert.AreEquivalent(new[] { _root, _child, _outside, _disabled },
            head.Items.Concat(tail.Items).Select(item => item.UnitId).ToArray());

        var currentDirectory = new CurrentTenantOrganizationUnitDirectory(query, database, tenant);
        await Assert.ThrowsExactlyAsync<TenantContextMissingException>(() => currentDirectory.ListActiveUnitsAsync(1, 1, token));
        context.SetTenant(new TenantContext(_tenant, "org-fixture", "组织验证"));
        var resolver = new ScopeResolver();
        var filter = new DataScopeSqlFilterBuilder(new RoleDataScopeProjection([new IdentityOrganizationDataScopeSqlProjection()]));
        var units = new TenantUnitQueryService(query, resolver, filter, database);
        var unitAssignments = new TenantUserUnitListQueryService(query,
            new TenantUserUnitListScopeReader(query, resolver, filter, database), database);
        var first = Read(await unitAssignments.ListAsync(_actor, false, 1, 2, null, null, "org-a", cancellationToken: token));
        var second = Read(await unitAssignments.ListAsync(_actor, false, 2, 2, null, null, "org-a", cancellationToken: token));
        Assert.AreEqual(3L, first.Total);
        Assert.AreEqual(first.Total, second.Total);
        CollectionAssert.AreEquivalent(new[] { _root, _child, _disabled },
            first.Items.Concat(second.Items).Select(item => item.UnitId).ToArray());

        resolver.Scope = new(false, []);
        Assert.AreEqual(0L, Read(await unitAssignments.ListAsync(_actor, false, 1, 10, null, null, cancellationToken: token)).Total);
        resolver.Scope = new(false, [new(Guid.CreateVersion7(), RoleDataScopeKinds.OrganizationSubtree)]);
        var subtree = Read(await unitAssignments.ListAsync(_actor, false, 1, 10, null, null, cancellationToken: token));
        CollectionAssert.AreEquivalent(new[] { _root, _child }, subtree.Items.Select(item => item.UnitId).ToArray());
        Assert.AreEqual(2L, subtree.Total);
        resolver.Scope = new(true, []);

        Assert.AreEqual(3L, (await currentDirectory.ListActiveUnitsAsync(2, 1, token)).Total);
        Assert.IsEmpty(await currentDirectory.FindActiveUnitsAsync([_foreignUnit], token));
        var unitPage = Read(await units.ListAsync(_actor, false, int.MaxValue, 100, token));
        Assert.AreEqual(4L, unitPage.Total);
        Assert.IsEmpty(unitPage.Items);
        var positions = new TenantPositionQueryService(query, database);
        Assert.AreEqual(1L, Read(await positions.ListAsync(1, 10, token)).Total);
        Assert.AreEqual(_position, Read(await positions.ExportAsync(token)).Single().Id);
        Assert.IsEmpty(Read(await positions.ListAsync(int.MaxValue, 100, token)).Items);
        var levels = new TenantPositionLevelQueryService(query, database);
        Assert.AreEqual(_level, Read(await levels.ListAsync(1, 10, token)).Items.Single().Id);
        Assert.IsEmpty(Read(await levels.ListAsync(int.MaxValue, 100, token)).Items);
        var positionAssignments = new TenantUserPositionListQueryService(query, database);
        Assert.AreEqual(_position, Read(await positionAssignments.ListAsync(1, 10, _actor, null, cancellationToken: token)).Items.Single().PositionId);

        var workflow = new WorkflowOrganizationAssigneeDirectory(query, database, tenant, sp.GetRequiredService<IDataTransactionState>());
        Assert.AreEqual(3L, (await workflow.ListActiveUnitsAsync(1, 1, token)).Total);
        Assert.AreEqual(_position, (await workflow.ListActivePositionsAsync(1, 1, token)).Items.Single().Id);
        await VerifyCommandsAsync(sp, units, resolver, token);
    }

    private async Task VerifyCommandsAsync(IServiceProvider sp, TenantUnitQueryService units, ScopeResolver resolver, CancellationToken token)
    {
        var query = sp.GetRequiredService<IQueryExecutor>();
        var commands = sp.GetRequiredService<ICommandExecutor>();
        var transaction = sp.GetRequiredService<ICommandTransaction>();
        var tenant = sp.GetRequiredService<ICurrentTenant>();
        var clock = sp.GetRequiredService<IClock>();
        var ids = sp.GetRequiredService<IIdGenerator>();
        var database = sp.GetRequiredService<IOptions<DatabaseOptions>>();
        var members = new FixtureMembers(_actor, _other);
        var reporting = new OrganizationReportingLineService(query, commands, transaction, members, resolver, tenant, clock, ids, database);
        Assert.AreEqual(1L, Read(await reporting.SetAsync(_actor, _actor, false, new(_other, 0), token)).Revision);
        var cycle = await reporting.SetAsync(_other, _actor, false, new(_actor, 0), token);
        Assert.AreEqual(OrganizationErrorCodes.ReportingLineCycle, cycle.Error?.Code);
        Assert.AreEqual(_other, Read(await reporting.GetAsync(_actor, _actor, false, token)).ManagerUserId);

        var leadership = new OrganizationUnitLeadershipService(query, commands, transaction, units, members, tenant, clock, database);
        Assert.AreEqual(1L, Read(await leadership.SetAsync(_root, _actor, false, new(_other, 1, 0), token)).Revision);
        Assert.AreEqual(OrganizationErrorCodes.UnitLeadershipConflict,
            (await leadership.SetAsync(_root, _actor, false, new(_actor, 1, 0), token)).Error?.Code);

        await commands.ExecuteAsync(RegistrationAssignmentSql.Enlist,
            new { Id = _intent, MemberId = Guid.CreateVersion7(), MemberVersion = 1, UserId = _actor,
                UnitId = _root, PositionId = (Guid?)null, Now = clock.UtcNow.AddMinutes(-1) }, token);
        // 两个租户标识仅用于数据库夹具，活动租户解析拒绝它们时恢复批次应跳过意图。
        var worker = new RegistrationAssignmentWorker(sp.GetRequiredService<IServiceScopeFactory>(), database,
            NullLogger<RegistrationAssignmentWorker>.Instance);
        await worker.RunBatchAsync(token);
        Assert.AreEqual("Skipped", (await query.QuerySingleOrDefaultAsync<RegistrationAssignmentRecord>(
            RegistrationAssignmentSql.Find, new { Id = _intent }, token))?.Status);
    }

    private async Task SeedAsync(ICommandExecutor commands, DateTimeOffset now, CancellationToken token)
    {
        Task<int> Insert(string target, string sql, object args) => commands.ExecuteAsync(
            new("test.organization.seed_" + target, "INSERT INTO " + target + " " + sql, SqlDataScope.HostOnly), args, token);

        foreach (var (id, name) in new[] { (_actor, "org-a"), (_other, "org-b") })
            await Insert("fn_identity_user", """
                (Id,ScopeKey,Username,NormalizedUsername,DisplayName,PasswordHash,IsActive,SecurityStamp,CreatedAtUtc)
                VALUES (@Id,'host',@Name,@Normalized,@Name,'fixture',1,'fixture',@Now)
                """, new { Id = id, Name = name, Normalized = name.ToUpperInvariant(), Now = now });

        foreach (var (id, tenant, parent, name, active) in new[] {
                     (_root, _tenant, (Guid?)null, "a-root", 1), (_child, _tenant, (Guid?)_root, "b-child", 1),
                     (_outside, _tenant, null, "c-outside", 1), (_disabled, _tenant, _root, "d-disabled", 0),
                     (_foreignUnit, _foreignTenant, null, "a-root", 1) })
            await Insert("fn_organization_unit", """
                (Id,TenantId,ParentId,Code,Name,DisplayOrder,IsActive,CreatedAtUtc,Version)
                VALUES (@Id,@Tenant,@Parent,@Name,@Name,0,@Active,@Now,1)
                """, new { Id = id, Tenant = tenant, Parent = parent, Name = name, Active = active, Now = now });

        await Insert("fn_organization_position_level", """
            (Id,TenantId,Code,Name,DisplayOrder,IsActive,CreatedAtUtc,Version)
            VALUES (@Id,@Tenant,'org-level','org-level',0,1,@Now,1)
            """, new { Id = _level, Tenant = _tenant, Now = now });
        await Insert("fn_organization_position", """
            (Id,TenantId,UnitId,PositionLevelId,Code,Name,DisplayOrder,IsActive,CreatedAtUtc,Version)
            VALUES (@Id,@Tenant,@Unit,@Level,'org-position','org-position',0,1,@Now,1)
            """, new { Id = _position, Tenant = _tenant, Unit = _root, Level = _level, Now = now });
        await Insert("fn_organization_user_position", """
            (Id,TenantId,UserId,PositionId,IsPrimary,IsActive,CreatedAtUtc,Version)
            VALUES (@Id,@Tenant,@UserId,@Position,1,1,@Now,1)
            """, new { Id = Guid.CreateVersion7(), Tenant = _tenant, UserId = _actor, Position = _position, Now = now });
        foreach (var (tenant, user, unit, primary, active) in new[] {
                     (_tenant, _actor, _root, 1, 1), (_tenant, _actor, _child, 0, 1), (_tenant, _actor, _disabled, 0, 0),
                     (_foreignTenant, _other, _foreignUnit, 1, 1) })
            await Insert("fn_organization_user_unit", """
                (Id,TenantId,UserId,UnitId,IsPrimary,IsActive,CreatedAtUtc,Version)
                VALUES (@Id,@Tenant,@UserId,@Unit,@Primary,@Active,@Now,1)
                """, new { Id = Guid.CreateVersion7(), Tenant = tenant, UserId = user, Unit = unit, Primary = primary, Active = active, Now = now });
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private sealed class ScopeResolver : IUserDataScopeResolver
    {
        internal EffectiveUserDataScope Scope { get; set; } = new(true, []);
        public Task<EffectiveUserDataScope> ResolveAsync(Guid userId, bool isSuperAdministrator, CancellationToken cancellationToken = default) => Task.FromResult(Scope);
    }

    private sealed class FixtureTenantResolver(TenantContext tenant) : IActiveTenantContextResolver
    {
        public Task<TenantContext?> ResolveActiveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<TenantContext?>(tenantId == tenant.Id ? tenant : null);

        public Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(IReadOnlyCollection<Guid> tenantIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, TenantContext>>(tenantIds.Where(id => id == tenant.Id)
                .Distinct().ToDictionary(id => id, _ => tenant));
    }

    internal sealed class FixtureMembers(params Guid[] members) : ITenantMemberSelectionDirectory, IHostUserDisplayDirectory
    {
        public Task<bool> IsCurrentActivationAsync(Guid memberId, Guid userId, int version, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<PagedResult<TenantUserDirectoryEntry>> ListActiveTenantMembersAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PagedResult<TenantUserDirectoryEntry>(members.Select(Entry).ToArray(), page, pageSize, members.Length));

        public Task<TenantUserDirectoryEntry?> FindActiveTenantMemberAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<TenantUserDirectoryEntry?>(members.Contains(userId) ? Entry(userId) : null);

        public Task<IReadOnlyDictionary<Guid, TenantUserDirectoryEntry>> FindActiveTenantMembersAsync(IReadOnlyCollection<Guid> userIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, TenantUserDirectoryEntry>>(userIds.Intersect(members).ToDictionary(id => id, Entry));

        public Task<IReadOnlyDictionary<Guid, HostUserDirectoryEntry>> FindHostUsersAsync(IReadOnlyCollection<Guid> userIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, HostUserDirectoryEntry>>(userIds.Intersect(members)
                .ToDictionary(id => id, id => new HostUserDirectoryEntry(id, "fixture-member", "测试成员")));

        private static TenantUserDirectoryEntry Entry(Guid id) => new(id, "fixture-member", "测试成员");
    }
}
