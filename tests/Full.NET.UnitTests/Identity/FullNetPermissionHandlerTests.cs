using System.Security.Claims;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Full.NET.Modules.Identity;
using Full.NET.Modules.Tenancy;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace Full.NET.UnitTests.Identity;

/// <summary>单元测试（Identity）：Full Net Permission Handler。</summary>
[TestClass]
public sealed class FullNetPermissionHandlerTests
{
    [TestMethod]
    public async Task Policy_provider_only_builds_policies_for_known_exact_codes()
    {
        var catalog = AuthorizationCatalog.Create(
            [new IdentityAuthorizationContributor(), new TenancyAuthorizationContributor()]);
        var provider = new FullNetPermissionPolicyProvider(
            Options.Create(new AuthorizationOptions()),
            catalog);

        var known = await provider.GetPolicyAsync(
            FullNetPermissionPolicyProvider.CreatePolicyName(
                "tenancy.tenants.read"));
        var unknown = await provider.GetPolicyAsync(
            FullNetPermissionPolicyProvider.CreatePolicyName(
                "tenancy.tenants.unknown"));

        Assert.IsNotNull(known);
        Assert.IsNull(unknown);
    }

    [TestMethod]
    public async Task Exact_permission_claim_succeeds()
    {
        var requirement = new FullNetPermissionRequirement("tenancy.tenants.read");
        var principal = CreatePrincipal("tenancy.tenants.read");
        var context = new AuthorizationHandlerContext(
            [requirement],
            principal,
            null);

        await CreateHandler().HandleAsync(context);

        Assert.IsTrue(context.HasSucceeded);
    }

    [TestMethod]
    public async Task Permission_claim_without_effective_scope_is_rejected()
    {
        var requirement = new FullNetPermissionRequirement("tenancy.tenants.read");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(IdentityClaimTypes.Permission, "tenancy.tenants.read")],
            "unit-test"));
        var context = new AuthorizationHandlerContext(
            [requirement],
            principal,
            null);

        await CreateHandler().HandleAsync(context);

        Assert.IsFalse(context.HasSucceeded);
    }

    [TestMethod]
    [DataRow("TENANCY.TENANTS.READ")]
    [DataRow("tenancy.tenants")]
    [DataRow("tenancy.tenants.read.extra")]
    public async Task Case_or_prefix_variants_do_not_succeed(string claimValue)
    {
        var requirement = new FullNetPermissionRequirement("tenancy.tenants.read");
        var context = new AuthorizationHandlerContext(
            [requirement],
            CreatePrincipal(claimValue),
            null);

        await CreateHandler().HandleAsync(context);

        Assert.IsFalse(context.HasSucceeded);
    }

    [TestMethod]
    public async Task Super_administrator_claim_succeeds_only_for_matching_catalog_scope()
    {
        var hostRequirement = new FullNetPermissionRequirement("host.only");
        var tenantRequirement = new FullNetPermissionRequirement("platform.dashboard.read");
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(IdentityClaimTypes.SuperAdministrator, "true"),
                new Claim(IdentityClaimTypes.Scope, "tenant:01981a3f00c070008000000000000001"),
                new Claim(IdentityClaimTypes.ActorScope, "tenant:01981a3f00c070008000000000000001"),
                new Claim(IdentityClaimTypes.TenantId, "01981a3f-00c0-7000-8000-000000000001"),
            ],
            "unit-test"));
        var context = new AuthorizationHandlerContext(
            [hostRequirement, tenantRequirement],
            principal,
            null);

        await CreateHandler(Guid.Parse("01981a3f-00c0-7000-8000-000000000001")).HandleAsync(context);

        Assert.IsFalse(context.HasSucceeded);
        Assert.IsTrue(context.PendingRequirements.Contains(hostRequirement));
        Assert.IsFalse(context.PendingRequirements.Contains(tenantRequirement));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Tenant_admin_claim_requires_current_member_permission(bool stillGranted)
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        const string permission = IdentityTenantMembershipPermissions.Invite;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(IdentityClaimTypes.Permission, permission),
            new Claim(IdentityClaimTypes.Scope, $"tenant:{tenantId:N}"),
            new Claim(IdentityClaimTypes.ActorScope, "host"),
            new Claim(IdentityClaimTypes.TenantId, tenantId.ToString("D")),
            new Claim(FullNetIdentityClaimTypes.Subject, userId.ToString("D"))
        ], "unit-test"));
        var snapshots = Substitute.For<IPermissionSnapshotReader>();
        snapshots.ReadAsync(userId, "host", tenantId, Arg.Any<CancellationToken>())
            .Returns(new PermissionSnapshot(stillGranted ? [permission] : [], false));
        var context = new AuthorizationHandlerContext([new FullNetPermissionRequirement(permission)], principal, null);

        await CreateHandler(tenantId, snapshots).HandleAsync(context);

        Assert.AreEqual(stillGranted, context.HasSucceeded);
    }

    private static ClaimsPrincipal CreatePrincipal(string permission)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(IdentityClaimTypes.Permission, permission),
                new Claim(IdentityClaimTypes.Scope, "host"),
                new Claim(IdentityClaimTypes.ActorScope, "host"),
            ],
            "unit-test"));
    }

    private static FullNetPermissionHandler CreateHandler(Guid? tenantId = null, IPermissionSnapshotReader? snapshots = null)
    {
        var tenant = new CurrentTenantAccessor();
        if (tenantId is { } id) tenant.SetTenant(new TenantContext(id, "acme", "测试租户")); else tenant.SetHost();
        var queries = Substitute.For<IQueryExecutor>();
        queries.QuerySingleOrDefaultAsync<int>(Arg.Any<SqlStatement>(), Arg.Any<object>(), Arg.Any<CancellationToken>())
            .Returns(1);
        return new(new PermissionClaimEvaluator(AuthorizationCatalog.Create(
            [
                new IdentityAuthorizationContributor(),
                new TenancyAuthorizationContributor(),
                new HostOnlyContributor(),
            ])), new IdentityTenantResourceAccess(queries, tenant), new HttpContextAccessor(),
            snapshots ?? Substitute.For<IPermissionSnapshotReader>());
    }

    private sealed class HostOnlyContributor : IAuthorizationCatalogContributor
    {
        public AuthorizationModuleDefinition Module { get; } =
            new("host-only", "Host 专用", 99);

        public IReadOnlyCollection<PermissionDefinition> Permissions { get; } =
        [new PermissionDefinition("host.only", "仅 Host", AuthorizationScope.Host)];

        public IReadOnlyCollection<NavigationDefinition> Navigation { get; } = [];
    }
}
