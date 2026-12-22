using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Security;
using Full.NET.Modules.Identity;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Tenancy;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace Full.NET.UnitTests.Identity;

/// <summary>单元测试（Identity）：Permission Snapshot Reader。</summary>
[TestClass]
public sealed class PermissionSnapshotReaderTests
{
    [TestMethod]
    public async Task Read_intersects_database_grants_with_the_code_catalog()
    {
        var query = new StubQueryExecutor([
                new IdentityAuthorizationRow("tenancy.tenants.switch", false),
                new IdentityAuthorizationRow("removed.permission", false),
                new IdentityAuthorizationRow("platform.dashboard.read", false),
                new IdentityAuthorizationRow("tenancy.tenants.switch", false),
            ]);
        var catalog = AuthorizationCatalog.Create(
            [new IdentityAuthorizationContributor(), new TenancyAuthorizationContributor()]);
        var reader = new PermissionSnapshotReader(query, catalog);

        var snapshot = await reader.ReadAsync(
            Guid.Parse("01981a3f-00c0-7000-8000-000000000010"),
            "host",
            null,
            default);

        CollectionAssert.AreEqual(
            new[] { "platform.dashboard.read", "tenancy.tenants.switch" },
            snapshot.Permissions.ToArray());
        Assert.IsFalse(snapshot.IsSuperAdministrator);
    }

    [TestMethod]
    public async Task Super_administrator_receives_all_catalog_permissions_for_effective_scope()
    {
        var query = new StubQueryExecutor(
            [new IdentityAuthorizationRow(null, true)]);
        var catalog = AuthorizationCatalog.Create(
            [new IdentityAuthorizationContributor(), new TenancyAuthorizationContributor()]);
        var reader = new PermissionSnapshotReader(query, catalog);

        var snapshot = await reader.ReadAsync(
            Guid.Parse("01981a3f-00c0-7000-8000-000000000010"),
            "host",
            Guid.Parse("01981a3f-00c0-7000-8000-000000000011"),
            default);

        Assert.IsTrue(snapshot.IsSuperAdministrator);
        var expectedTenantCatalogCodes = catalog.Permissions
            .Where(permission => (permission.Scope & AuthorizationScope.Tenant) != 0)
            .Select(permission => permission.Code)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();
        CollectionAssert.AreEqual(expectedTenantCatalogCodes, snapshot.Permissions.ToArray());
    }

    [TestMethod]
    [DataRow("host", true)]
    [DataRow("tenant:other", false)]
    [DataRow("service", false)]
    public async Task Roleless_canonical_user_receives_only_self_context_capabilities(string accountScope, bool eligible)
    {
        var catalog = AuthorizationCatalog.Create([new IdentityAuthorizationContributor(), new TenancyAuthorizationContributor()]);
        var reader = new PermissionSnapshotReader(new StubQueryExecutor([
            new IdentityAuthorizationRow(null, false, accountScope, null, IdentityAccountTypes.NormalUser)]), catalog);
        var snapshot = await reader.ReadAsync(Guid.CreateVersion7(), "host", null);
        CollectionAssert.AreEqual(eligible ? new[] { "identity.navigation.read", "identity.tenant_registrations.continue_self", "identity.tenant_registrations.read_self", "tenancy.tenants.read", "tenancy.tenants.switch" } : Array.Empty<string>(), snapshot.Permissions.ToArray());
        Assert.IsFalse(snapshot.IsSuperAdministrator);
    }

    [TestMethod]
    public async Task Same_http_request_reuses_permission_snapshot()
    {
        var query = Substitute.For<IQueryExecutor>();
        query.QueryAsync<IdentityAuthorizationRow>(
                IdentitySql.GetUserAuthorization,
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>())
            .Returns([new IdentityAuthorizationRow("tenancy.tenants.switch", false)]);
        var catalog = AuthorizationCatalog.Create(
            [new IdentityAuthorizationContributor(), new TenancyAuthorizationContributor()]);
        var reader = new PermissionSnapshotReader(
            query,
            catalog,
            new HttpRequestAuthorityMemo(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }));
        var userId = Guid.Parse("01981a3f-00c0-7000-8000-000000000010");

        var first = await reader.ReadAsync(userId, "host", null);
        var second = await reader.ReadAsync(userId, "host", null);

        CollectionAssert.AreEqual(first.Permissions.ToArray(), second.Permissions.ToArray());
        await query.Received(1).QueryAsync<IdentityAuthorizationRow>(
            IdentitySql.GetUserAuthorization, Arg.Any<object?>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task Missing_http_context_rereads_permission_snapshot()
    {
        var query = Substitute.For<IQueryExecutor>();
        query.QueryAsync<IdentityAuthorizationRow>(
                IdentitySql.GetUserAuthorization,
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>())
            .Returns([new IdentityAuthorizationRow("tenancy.tenants.switch", false)]);
        var catalog = AuthorizationCatalog.Create(
            [new IdentityAuthorizationContributor(), new TenancyAuthorizationContributor()]);
        var reader = new PermissionSnapshotReader(
            query,
            catalog,
            new HttpRequestAuthorityMemo(new HttpContextAccessor()));
        var userId = Guid.Parse("01981a3f-00c0-7000-8000-000000000010");

        await reader.ReadAsync(userId, "host", null);
        await reader.ReadAsync(userId, "host", null);

        await query.Received(2).QueryAsync<IdentityAuthorizationRow>(
            IdentitySql.GetUserAuthorization, Arg.Any<object?>(), Arg.Any<CancellationToken>());
    }

    private sealed class StubQueryExecutor(
        IReadOnlyList<IdentityAuthorizationRow> authorization)
        : IQueryExecutor
    {
        public Task<T?> QuerySingleOrDefaultAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<T>> QueryAsync<T>(
            SqlStatement statement,
            object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            Assert.AreEqual(IdentitySql.GetUserAuthorization, statement);
            return Task.FromResult<IReadOnlyList<T>>(
                authorization.Cast<T>().ToArray());
        }
    }
}
