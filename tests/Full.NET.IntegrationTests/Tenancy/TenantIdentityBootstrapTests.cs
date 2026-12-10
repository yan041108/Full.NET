using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantOwnership;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.IntegrationTests.Tenancy;

/// <summary>通过真实平台开通、席位激活和会话切换验证租户角色授权。</summary>
[TestClass]
public sealed class TenantIdentityBootstrapTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Default_roles_follow_membership_and_are_isolated_on_retry_and_owner_transfer(DatabaseProvider provider)
    {
        var database = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var factory = new FullNetApiFactory(provider, database);
        await factory.InitializeAsync();
        using var platform = factory.CreateClientForHost("localhost");
        platform.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await IntegrationTestAuthHelper.LoginAsHostUserAsync(platform, "admin"));

        var suffix = Guid.CreateVersion7().ToString("N")[^10..];
        var first = await CreateTenantAsync(platform, "first-" + suffix);
        var second = await CreateTenantAsync(platform, "second-" + suffix);
        var owner = "owner-" + suffix;
        var secondOwner = "another-" + suffix;
        var shared = "shared-" + suffix;
        foreach (var username in new[] { owner, secondOwner, shared })
            await factory.CreateHostIdentityAsync(username, [], password: FullNetApiFactory.TestPassword);

        var request = new InitializeTenantIdentityRequest(new(owner), new(shared),
            new("new-" + suffix, $"new-{suffix}@example.com"), FullNetApiFactory.TestPassword);
        using (var conflict = await platform.PostAsJsonAsync($"/api/v1/tenancy/tenants/{first.Id:D}/initialize-identity",
            request with { Admin = new TenantInitialAccount(owner, $"existing-{suffix}@example.com"), Owner = new TenantInitialAccount(shared) }))
            Assert.AreEqual(HttpStatusCode.Conflict, conflict.StatusCode, await conflict.Content.ReadAsStringAsync());
        var staged = await InitializeAsync(platform, first.Id, request);
        CollectionAssert.AreEqual(new[] { TenantMemberRoles.Owner, TenantMemberRoles.Admin, TenantMemberRoles.Member },
            staged.Select(member => member.MemberRole).ToArray());
        Assert.IsTrue(staged.All(member => member.Status == TenantMemberStatuses.Active));
        Assert.IsTrue(staged.Single(member => member.MemberRole == TenantMemberRoles.Member).SetPasswordByEmail);
        CollectionAssert.AreEqual(staged, await InitializeAsync(platform, first.Id, request));

        await InitializeAsync(platform, second.Id, new(new(secondOwner), Member: new(shared),
            CurrentPassword: FullNetApiFactory.TestPassword));

        using var member = factory.CreateClientForHost("localhost");
        await SwitchAsync(member, shared, first.Id);
        using (var allowed = await member.GetAsync("/api/v1/identity/tenant-members/"))
            Assert.AreEqual(HttpStatusCode.OK, allowed.StatusCode);

        await SwitchAsync(member, shared, second.Id);
        using (var denied = await member.GetAsync("/api/v1/identity/tenant-members/"))
            Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);

        using var ownerSession = factory.CreateClientForHost("localhost");
        await SwitchAsync(ownerSession, owner, first.Id);
        var state = await ownerSession.GetFromJsonAsync<TenantOwnershipStateResponse>("/api/v1/identity/tenant-members/ownership");
        Assert.IsTrue(state!.CanTransfer);
        var members = await ownerSession.GetFromJsonAsync<PagedResult<TenantMemberResponse>>("/api/v1/identity/tenant-members/");
        var recipient = members!.Items.Single(person => person.Username == shared);
        var handoff = new TransferTenantOwnerRequest(Guid.CreateVersion7(), state.Owner!.Id, state.Owner.Version,
            recipient.Id, recipient.Version, FullNetApiFactory.TestPassword, null);
        using (var transferred = await ownerSession.PostAsJsonAsync("/api/v1/identity/tenant-members/ownership/transfer", handoff))
            Assert.AreEqual(HttpStatusCode.OK, transferred.StatusCode, await transferred.Content.ReadAsStringAsync());

        using (var stale = await ownerSession.PostAsJsonAsync("/api/v1/identity/tenant-members/ownership/transfer", handoff))
            Assert.AreEqual(HttpStatusCode.Forbidden, stale.StatusCode);

        await SwitchAsync(member, shared, first.Id);
        var recipientState = await member.GetFromJsonAsync<TenantOwnershipStateResponse>("/api/v1/identity/tenant-members/ownership");
        Assert.IsTrue(recipientState!.CanTransfer);
        Assert.AreEqual(recipient.UserId, recipientState.Owner!.UserId);
    }

    private static async Task<TenantSummary> CreateTenantAsync(HttpClient client, string identifier)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/tenancy/tenants",
            new ProvisionTenantRequest(identifier, identifier, identifier + ".localhost"));
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TenantSummary>())!;
    }

    private static async Task<TenantInitialMember[]> InitializeAsync(HttpClient client, Guid tenantId,
        InitializeTenantIdentityRequest request)
    {
        using var response = await client.PostAsJsonAsync($"/api/v1/tenancy/tenants/{tenantId:D}/initialize-identity", request);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TenantInitialMember[]>())!;
    }

    private static async Task SwitchAsync(HttpClient client, string username, Guid tenantId)
    {
        client.DefaultRequestHeaders.Authorization = null;
        var host = await IntegrationTestAuthHelper.LoginAsHostUserAsync(client, username);
        var tenant = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(client, host, tenantId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenant);
    }
}
