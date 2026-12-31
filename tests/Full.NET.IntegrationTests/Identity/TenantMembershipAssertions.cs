using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Security.Claims;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Full.NET.Realtime;

namespace Full.NET.IntegrationTests.Identity;

/// <summary>租户成员：加入、移除与活跃租户守卫。</summary>
internal static class TenantMembershipAssertions
{
    public static async Task VerifySelfLeaveAndReturnToHostAsync(FullNetApiFactory factory)
    {
        await factory.InitializeAsync();
        using var hostClient = factory.CreateClientForHost("localhost");
        using var tenantClient = factory.CreateClientForHost("acme.localhost");
        var tenant = await IntegrationTestTenantContextHelper.GetCurrentTenantAsync(tenantClient);
        await VerifyLeaveCurrentTenantAsync(factory, hostClient, tenantClient, tenant.Id, default, includeConsumers: true);
    }

    public static async Task VerifyAsync(
        FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken);
        using var hostClient = factory.CreateClientForHost("localhost");
        using var tenantClient = factory.CreateClientForHost("acme.localhost");
        var acmeTenant = await IntegrationTestTenantContextHelper.GetCurrentTenantAsync(
            tenantClient,
            cancellationToken);

        var quotaToken = await factory.CreateHostAccessTokenAsync(
            ["tenancy.tenant_quota.read"],
            cancellationToken);
        var usedBefore = await ReadIdentitySeatsUsedAsync(
            hostClient,
            quotaToken,
            acmeTenant.Id,
            cancellationToken);

        var inviteToken = await factory.CreateHostAccessTokenAsync(
            [
                "identity.tenant_members.read",
                "identity.tenant_members.invite",
                "tenancy.tenants.switch",
            ],
            cancellationToken);
        var inviteTenantToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(
            hostClient,
            inviteToken,
            acmeTenant.Id,
            cancellationToken);

        var inviteEmail = $"member-{Guid.NewGuid():N}@example.com";
        using var inviteRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/identity/tenant-members/invitations")
        {
            Content = JsonContent.Create(new CreateTenantInvitationRequest(
                inviteEmail,
                TenantMemberRoles.Member)),
        };
        inviteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", inviteTenantToken);
        using var inviteResponse = await tenantClient.SendAsync(inviteRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, inviteResponse.StatusCode);
        var invitation = await inviteResponse.Content.ReadFromJsonAsync<CreateTenantInvitationResult>(
            cancellationToken);
        Assert.IsNotNull(invitation);
        Assert.IsFalse(string.IsNullOrWhiteSpace(invitation!.InvitationToken));
        Assert.AreEqual(inviteEmail, invitation.Invitation.TargetEmail);

        var inviteeUsername = $"invitee-{Guid.NewGuid():N}";
        var invitee = await factory.CreateHostIdentityAsync(
            inviteeUsername,
            ["tenancy.tenants.switch"],
            cancellationToken,
            password: FullNetApiFactory.TestPassword);
        await factory.EnsureHostUserProfileEmailAsync(
            invitee.UserId,
            inviteEmail,
            "Invitee User",
            cancellationToken);
        var inviteeHostToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(
            hostClient,
            inviteeUsername,
            FullNetApiFactory.TestPassword,
            cancellationToken);
        using var listRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/me/tenant-invitations");
        listRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", inviteeHostToken);
        using var listResponse = await hostClient.SendAsync(listRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, listResponse.StatusCode);
        var pendingInvitations = await listResponse.Content
            .ReadFromJsonAsync<PagedResult<MyTenantInvitationResponse>>(cancellationToken);
        Assert.IsNotNull(pendingInvitations);
        // 邀请签发后才创建账号。相同的资料邮箱不能使未绑定邀请可见，也不能据此按标识接受。
        Assert.IsNull(invitation.Invitation.TargetUserId);
        Assert.AreEqual(0L, pendingInvitations.Total);
        Assert.IsEmpty(pendingInvitations.Items);

        using var acceptByIdRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/me/tenant-invitations/{invitation.Invitation.Id:D}/accept");
        acceptByIdRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", inviteeHostToken);
        using var unproved = await hostClient.SendAsync(acceptByIdRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, unproved.StatusCode);
        using var acceptByToken = new HttpRequestMessage(HttpMethod.Post, "/api/v1/identity/tenant-invitations/accept")
        {
            Content = JsonContent.Create(new AcceptTenantInvitationRequest(invitation.InvitationToken)),
        };
        acceptByToken.Headers.Authorization = new AuthenticationHeaderValue("Bearer", inviteeHostToken);
        using var acceptResponse = await hostClient.SendAsync(acceptByToken, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, acceptResponse.StatusCode);
        var accepted = await acceptResponse.Content.ReadFromJsonAsync<AcceptTenantInvitationResponse>(
            cancellationToken);
        Assert.IsNotNull(accepted);
        Assert.AreEqual(acmeTenant.Id, accepted!.TenantId);
        Assert.AreEqual(invitee.UserId, accepted.UserId);
        Assert.AreEqual(TenantMemberStatuses.Active, accepted.Status);

        var usedAfter = await ReadIdentitySeatsUsedAsync(
            hostClient,
            quotaToken,
            acmeTenant.Id,
            cancellationToken);
        Assert.AreEqual(usedBefore + 1, usedAfter);

        var provisionToken = await factory.CreateHostAccessTokenAsync(
            [
                "identity.tenant_members.read",
                "identity.tenant_members.provision",
                "tenancy.tenants.switch",
            ],
            cancellationToken);
        var provisionTenantToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(
            hostClient,
            provisionToken,
            acmeTenant.Id,
            cancellationToken);
        var provisionUsername = $"provisioned-{Guid.NewGuid():N}";
        var provisionPassword = FullNetApiFactory.TestPassword;
        using var provisionRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/identity/tenant-members/provision")
        {
            Content = JsonContent.Create(new ProvisionTenantMemberRequest(
                provisionUsername,
                "Provisioned Member",
                provisionPassword,
                TenantMemberRoles.Member,
                null)),
        };
        provisionRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            provisionTenantToken);
        using var provisionResponse = await tenantClient.SendAsync(provisionRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, provisionResponse.StatusCode);
        var provisionedMember = await provisionResponse.Content.ReadFromJsonAsync<TenantMemberResponse>(
            cancellationToken);
        Assert.IsNotNull(provisionedMember);
        Assert.AreEqual(acmeTenant.Id, provisionedMember!.TenantId);
        Assert.AreEqual(provisionUsername, provisionedMember.Username);
        Assert.AreEqual(TenantMemberStatuses.Active, provisionedMember.Status);

        var usedAfterProvision = await ReadIdentitySeatsUsedAsync(
            hostClient,
            quotaToken,
            acmeTenant.Id,
            cancellationToken);
        Assert.AreEqual(usedAfter + 1, usedAfterProvision);

        var provisionedLoginToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(
            hostClient,
            provisionUsername,
            provisionPassword,
            cancellationToken);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provisionedLoginToken));

        await VerifyLeaveCurrentTenantAsync(
            factory,
            hostClient,
            tenantClient,
            acmeTenant.Id,
            cancellationToken);

        await VerifyOwnerCannotLeaveCurrentTenantAsync(
            factory,
            hostClient,
            tenantClient,
            acmeTenant.Id,
            cancellationToken);

        await VerifyRevokedInvitationCannotBeAcceptedAsync(
            factory,
            hostClient,
            tenantClient,
            acmeTenant.Id,
            inviteTenantToken,
            cancellationToken);
    }

    private static async Task VerifyLeaveCurrentTenantAsync(
        FullNetApiFactory factory,
        HttpClient hostClient,
        HttpClient tenantClient,
        Guid tenantId,
        CancellationToken cancellationToken,
        bool includeConsumers = false)
    {
        var leaver = await factory.CreateHostIdentityAsync(
            $"leaver-{Guid.NewGuid():N}",
            // 普通账号自带上下文切换资格；角色显式授予 switch 代表平台全企业管理授权。
            [
                "identity.tenant_members.leave_self",
                .. includeConsumers ? new[] { IdentityTenantMembershipPermissions.Read } : Array.Empty<string>(),
            ],
            cancellationToken,
            password: FullNetApiFactory.TestPassword);
        await AddTenantMemberAsync(factory, tenantId, leaver.UserId, cancellationToken);

        TenantSummary? otherTenant = null;
        var otherDomain = "leave-b-" + Guid.NewGuid().ToString("N") + ".localhost";
        if (includeConsumers)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
            var provisioned = await scope.ServiceProvider.GetRequiredService<ITenantProvisioningService>().ProvisionAsync(
                new ProvisionTenantRequest("leave-b-" + Guid.NewGuid().ToString("N"), "Other membership", otherDomain), cancellationToken);
            Assert.IsTrue(provisioned.IsSuccess, provisioned.Error?.Code); otherTenant = provisioned.Value!;
            await AddTenantMemberAsync(factory, otherTenant.Id, leaver.UserId, cancellationToken);
        }
        using var otherClient = otherTenant is null ? null : factory.CreateClientForHost(otherDomain);
        string? otherToken = null;
        if (otherTenant is not null)
        {
            var otherHostToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(hostClient,
                leaver.Username, FullNetApiFactory.TestPassword, cancellationToken);
            otherToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(hostClient,
                otherHostToken, otherTenant.Id, cancellationToken);
        }

        // 夹具的直签令牌只含显式权限；经真实登录取得普通账号默认自助权限，不能借平台授权代替。
        var hostToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(
            hostClient, leaver.Username, FullNetApiFactory.TestPassword, cancellationToken);
        var tenantToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(
            hostClient,
            hostToken,
            tenantId,
            cancellationToken);
        if (includeConsumers)
        {
            Assert.AreEqual(HttpStatusCode.OK, await ReadMemberListStatusAsync(tenantClient, tenantToken, cancellationToken));
            Assert.AreEqual(HttpStatusCode.OK, await ReadMemberListStatusAsync(otherClient!, otherToken!, cancellationToken));
            // 平台显式管理授权独立于普通成员准入，不能因缺少成员记录误伤其受控管理操作。
            var platform = await factory.CreateHostIdentityAsync($"platform-{Guid.NewGuid():N}",
                [IdentityTenantMembershipPermissions.Read, "tenancy.tenants.switch"], cancellationToken,
                password: FullNetApiFactory.TestPassword);
            var platformHostToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(hostClient,
                platform.Username, FullNetApiFactory.TestPassword, cancellationToken);
            var platformTenantToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(hostClient,
                platformHostToken, tenantId, cancellationToken);
            Assert.AreEqual(HttpStatusCode.OK, await ReadMemberListStatusAsync(tenantClient, platformTenantToken, cancellationToken));
        }
        await using var consumers = includeConsumers ? new FrozenConsumerAssertions(factory, tenantToken, otherToken!) : null;
        if (consumers is not null) await consumers.AssertAsync(true, true, cancellationToken);
        using var meRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/identity/tenant-members/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
        using var meResponse = await tenantClient.SendAsync(meRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, meResponse.StatusCode);
        var member = await meResponse.Content.ReadFromJsonAsync<TenantMemberResponse>(cancellationToken);
        Assert.IsNotNull(member);
        Assert.AreEqual(leaver.UserId, member!.UserId);

        using var leaveRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/identity/tenant-members/me/leave")
        {
            Content = JsonContent.Create(new LeaveTenantMembershipRequest(member.Version)),
        };
        leaveRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
        using var leaveResponse = await tenantClient.SendAsync(leaveRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, leaveResponse.StatusCode);
        var left = await leaveResponse.Content.ReadFromJsonAsync<TenantMemberResponse>(cancellationToken);
        Assert.IsNotNull(left);
        Assert.AreEqual(TenantMemberStatuses.Removed, left!.Status);
        Assert.AreEqual(member.Version + 1, left.Version);
        Assert.AreEqual(member.Id, left.Id);
        Assert.AreEqual(leaver.UserId, left.UserId);
        Assert.AreEqual(tenantId, left.TenantId);

        // 在返回 Host 轮换凭据前验证，不能把轮换导致的拒绝冒充成员撤权。
        if (includeConsumers)
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, await ReadMemberListStatusAsync(tenantClient, tenantToken, cancellationToken));
            Assert.AreEqual(HttpStatusCode.OK, await ReadMemberListStatusAsync(otherClient!, otherToken!, cancellationToken));
            await consumers!.AssertAsync(false, true, cancellationToken);
            using var otherMemberRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/identity/tenant-members/me");
            otherMemberRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);
            using var otherMemberResponse = await otherClient!.SendAsync(otherMemberRequest, cancellationToken);
            Assert.AreEqual(HttpStatusCode.OK, otherMemberResponse.StatusCode);
            var otherMember = await otherMemberResponse.Content.ReadFromJsonAsync<TenantMemberResponse>(cancellationToken);
            Assert.IsNotNull(otherMember); Assert.AreEqual(otherTenant!.Id, otherMember.TenantId);
            Assert.AreEqual(leaver.UserId, otherMember.UserId); Assert.AreEqual(TenantMemberStatuses.Active, otherMember.Status);
            Assert.AreEqual(1, otherMember.Version);
        }

        // 本人状态接口保留 Removed 供核对；退出一家企业不能禁用全局账号。
        using var reviewRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/identity/tenant-members/me");
        reviewRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
        using var reviewResponse = await tenantClient.SendAsync(reviewRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, reviewResponse.StatusCode);
        var reviewed = await reviewResponse.Content.ReadFromJsonAsync<TenantMemberResponse>(cancellationToken);
        Assert.IsNotNull(reviewed);
        Assert.AreEqual(left.Id, reviewed.Id);
        Assert.AreEqual(TenantMemberStatuses.Removed, reviewed.Status);

        using var returnRequest = new HttpRequestMessage(HttpMethod.Put, "/api/v1/tenancy/context")
        {
            Content = JsonContent.Create(new ChangeTenantContextRequest(null)),
        };
        returnRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
        using var returnResponse = await hostClient.SendAsync(returnRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, returnResponse.StatusCode);
        var returned = await returnResponse.Content.ReadFromJsonAsync<TenantContextTokenResponse>(cancellationToken);
        Assert.IsNotNull(returned);
        Assert.IsNull(returned.Context.TenantId);
        Assert.AreEqual("host", returned.Context.Scope);
        using var accountRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        accountRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", returned.AccessToken);
        using var accountResponse = await hostClient.SendAsync(accountRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, accountResponse.StatusCode);
        using var account = JsonDocument.Parse(await accountResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(leaver.UserId, account.RootElement.GetProperty("id").GetGuid());
        Assert.AreEqual("host", account.RootElement.GetProperty("scope").GetString());

        using var reenterRequest = new HttpRequestMessage(HttpMethod.Put, "/api/v1/tenancy/context")
        {
            Content = JsonContent.Create(new ChangeTenantContextRequest(tenantId)),
        };
        reenterRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", returned.AccessToken);
        using var reenterResponse = await hostClient.SendAsync(reenterRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.Forbidden, reenterResponse.StatusCode);
        if (includeConsumers)
        {
            var returnedToB = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(hostClient,
                returned.AccessToken, otherTenant!.Id, cancellationToken);
            Assert.AreEqual(HttpStatusCode.OK, await ReadMemberListStatusAsync(otherClient!, returnedToB, cancellationToken));
            Assert.AreEqual(HttpStatusCode.OK, await ReadMemberListStatusAsync(otherClient!, otherToken!, cancellationToken));
        }
    }

    private static async Task<HttpStatusCode> ReadMemberListStatusAsync(HttpClient client, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/identity/tenant-members?pageSize=20");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, cancellationToken);
        return response.StatusCode;
    }

    /// <summary>同一后台作用域保留退出前冻结的绑定，不能靠新建会话或新建验证器掩盖陈旧准入。</summary>
    private sealed class FrozenConsumerAssertions : IAsyncDisposable
    {
        private readonly AsyncServiceScope _scope;
        private readonly IBackgroundSessionBindingValidator _bindings;
        private readonly IBackgroundSessionAuthorization _authorization;
        private readonly IRealtimeConnectionAuthorizer _realtime;
        private readonly (ClaimsPrincipal Principal, SessionBindingSnapshot Binding) _a, _b;

        internal FrozenConsumerAssertions(FullNetApiFactory factory, string tokenA, string tokenB)
        {
            _scope = factory.Services.CreateAsyncScope();
            _scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
            _bindings = _scope.ServiceProvider.GetRequiredService<IBackgroundSessionBindingValidator>();
            _authorization = _scope.ServiceProvider.GetRequiredService<IBackgroundSessionAuthorization>();
            _realtime = _scope.ServiceProvider.GetRequiredService<IRealtimeConnectionAuthorizer>();
            _a = Capture(tokenA); _b = Capture(tokenB);
        }

        internal async Task AssertAsync(bool expectedA, bool expectedB, CancellationToken cancellationToken)
        {
            foreach (var (captured, expected) in new[] { (_a, expectedA), (_b, expectedB) })
            {
                Assert.AreEqual(expected, await _bindings.IsValidAsync(captured.Binding, cancellationToken), "冻结后台绑定准入");
                Assert.AreEqual(expected, await _authorization.AuthorizeAsync(captured.Binding,
                    IdentityTenantMembershipPermissions.Read, cancellationToken) is not null, "后台业务授权");
                Assert.AreEqual(expected, await _realtime.IsAuthorizedAsync(captured.Principal, cancellationToken), "实时连接重复核证");
            }
        }

        private static (ClaimsPrincipal, SessionBindingSnapshot) Capture(string token)
        {
            // 仅解码本夹具真实登录并签发的凭据；生产入口仍使用已认证主体，不能接收客户端声明。
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new JsonWebToken(token).Claims, "factory-issued"));
            var tenantId = Guid.Parse(principal.FindFirstValue(FullNetIdentityClaimTypes.TenantId)!);
            Assert.IsTrue(SessionBindingSnapshotReader.TryReadTenant(principal, tenantId, out var binding));
            return (principal, binding);
        }

        public ValueTask DisposeAsync() => _scope.DisposeAsync();
    }

    private static async Task VerifyOwnerCannotLeaveCurrentTenantAsync(
        FullNetApiFactory factory,
        HttpClient hostClient,
        HttpClient tenantClient,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var owner = await factory.CreateHostIdentityAsync(
            $"owner-{Guid.NewGuid():N}",
            [
                "identity.tenant_members.leave_self",
                "tenancy.tenants.switch",
            ],
            cancellationToken,
            password: FullNetApiFactory.TestPassword);
        await AddTenantMemberAsync(
            factory,
            tenantId,
            owner.UserId,
            cancellationToken,
            TenantMemberRoles.Owner);

        var tenantToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(
            hostClient,
            owner.AccessToken,
            tenantId,
            cancellationToken);
        using var meRequest = new HttpRequestMessage(
            HttpMethod.Get,
            "/api/v1/identity/tenant-members/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
        using var meResponse = await tenantClient.SendAsync(meRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, meResponse.StatusCode);
        var member = await meResponse.Content.ReadFromJsonAsync<TenantMemberResponse>(cancellationToken);
        Assert.IsNotNull(member);

        using var leaveRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/identity/tenant-members/me/leave")
        {
            Content = JsonContent.Create(new LeaveTenantMembershipRequest(member!.Version)),
        };
        leaveRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tenantToken);
        using var leaveResponse = await tenantClient.SendAsync(leaveRequest, cancellationToken);
        Assert.IsFalse(leaveResponse.IsSuccessStatusCode);
        using var problem = JsonDocument.Parse(
            await leaveResponse.Content.ReadAsStringAsync(cancellationToken));
        Assert.AreEqual(
            IdentityErrorCodes.TenantOwnerProtected,
            problem.RootElement.GetProperty("code").GetString());
    }

    private static async Task VerifyRevokedInvitationCannotBeAcceptedAsync(
        FullNetApiFactory factory,
        HttpClient hostClient,
        HttpClient tenantClient,
        Guid tenantId,
        string inviteTenantToken,
        CancellationToken cancellationToken)
    {
        var inviteEmail = $"revoke-{Guid.NewGuid():N}@example.com";
        using var inviteRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/v1/identity/tenant-members/invitations")
        {
            Content = JsonContent.Create(new CreateTenantInvitationRequest(
                inviteEmail,
                TenantMemberRoles.Member)),
        };
        inviteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", inviteTenantToken);
        using var inviteResponse = await tenantClient.SendAsync(inviteRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, inviteResponse.StatusCode);
        var invitation = await inviteResponse.Content.ReadFromJsonAsync<CreateTenantInvitationResult>(
            cancellationToken);
        Assert.IsNotNull(invitation);

        var revokeToken = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(
            hostClient,
            await factory.CreateHostAccessTokenAsync(
                [
                    "identity.tenant_members.revoke_invitation",
                    "tenancy.tenants.switch",
                ],
                cancellationToken),
            tenantId,
            cancellationToken);
        using var revokeRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/identity/tenant-members/invitations/{invitation!.Invitation.Id:D}/revoke");
        revokeRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", revokeToken);
        using var revokeResponse = await tenantClient.SendAsync(revokeRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, revokeResponse.StatusCode);

        var inviteeUsername = $"revoke-target-{Guid.NewGuid():N}";
        var invitee = await factory.CreateHostIdentityAsync(
            inviteeUsername,
            ["tenancy.tenants.switch"],
            cancellationToken,
            password: FullNetApiFactory.TestPassword);
        await factory.EnsureHostUserProfileEmailAsync(
            invitee.UserId,
            inviteEmail,
            "Revoke Target",
            cancellationToken);
        var inviteeToken = await IntegrationTestAuthHelper.LoginAsHostUserAsync(
            hostClient,
            inviteeUsername,
            FullNetApiFactory.TestPassword,
            cancellationToken);
        // 即使出示正确凭据，撤销也必须阻止加入。
        using var acceptRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/identity/tenant-invitations/accept")
        {
            Content = JsonContent.Create(new AcceptTenantInvitationRequest(invitation.InvitationToken)),
        };
        acceptRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", inviteeToken);
        using var acceptResponse = await hostClient.SendAsync(acceptRequest, cancellationToken);
        Assert.AreEqual(HttpStatusCode.UnprocessableEntity, acceptResponse.StatusCode);
    }

    private static async Task AddTenantMemberAsync(
        FullNetApiFactory factory,
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken,
        string memberRole = TenantMemberRoles.Member)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var currentTenant = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        currentTenant.SetTenant(new TenantContext(tenantId, "acme", "Acme Corporation"));
        try
        {
            var now = DateTimeOffset.UtcNow;
            var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
            var rows = await command.ExecuteAsync(
                TenantMembershipSql.InsertMember,
                IdentitySqlParameters.Create(
                    ("Id", Guid.CreateVersion7()),
                    ("UserId", userId),
                    ("MemberRole", memberRole),
                    ("Status", TenantMemberStatuses.Active),
                    ("CreatedAtUtc", now),
                    ("UpdatedAtUtc", now),
                    ("Version", 1)),
                cancellationToken);
            Assert.AreEqual(1, rows);
        }
        finally
        {
            currentTenant.Clear();
        }
    }

    private static async Task<long> ReadIdentitySeatsUsedAsync(
        HttpClient hostClient,
        string accessToken,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/tenancy/tenants/{tenantId:D}/quota/metrics");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await hostClient.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var metrics = await response.Content.ReadFromJsonAsync<IReadOnlyList<TenantQuotaMetricResponse>>(
            cancellationToken);
        Assert.IsNotNull(metrics);
        var metric = metrics!.FirstOrDefault(item =>
            item.MetricCode == TenantQuotaMetricCodes.IdentitySeats
            && item.PeriodKey == TenantQuotaDefaults.PeriodKey);
        Assert.IsNotNull(metric);
        return metric!.UsedValue;
    }
}
