using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.IntegrationTests.Api;

/// <summary>集成测试在 Host 与租户域之间切换上下文的共用辅助。</summary>
internal static class IntegrationTestTenantContextHelper
{
    /// <summary>邮箱邀请尚未绑定账号时，用签发的凭据接受邀请，避免把资料邮箱当成持有证明。</summary>
    public static async Task InviteMemberAsync(
        HttpClient owner, HttpClient member, Guid tenantId, Guid userId, string email)
    {
        using var invitation = await owner.PostAsJsonAsync("/api/v1/identity/tenant-members/invitations",
            new CreateTenantInvitationRequest(email, TenantMemberRoles.Member));
        Assert.AreEqual(HttpStatusCode.OK, invitation.StatusCode);
        var issued = await invitation.Content.ReadFromJsonAsync<CreateTenantInvitationResult>();
        Assert.IsNotNull(issued);
        Assert.AreEqual(tenantId, issued.Invitation.TenantId);
        using var response = await member.PostAsJsonAsync("/api/v1/identity/tenant-invitations/accept",
            new AcceptTenantInvitationRequest(issued.InvitationToken));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var accepted = await response.Content.ReadFromJsonAsync<AcceptTenantInvitationResponse>();
        Assert.IsNotNull(accepted);
        Assert.AreEqual(userId, accepted.UserId);
        Assert.AreEqual(tenantId, accepted.TenantId);
        Assert.AreEqual(TenantMemberStatuses.Active, accepted.Status);
    }

    public static async Task<TenantSummary> GetCurrentTenantAsync(
        HttpClient tenantClient,
        CancellationToken cancellationToken = default)
    {
        var tenant = await tenantClient.GetFromJsonAsync<TenantSummary>(
            "/api/v1/tenancy/current",
            cancellationToken);
        Assert.IsNotNull(tenant);
        return tenant!;
    }

    public static async Task<string> SwitchToTenantAsync(
        HttpClient hostClient,
        string hostAccessToken,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            "/api/v1/tenancy/context")
        {
            Content = JsonContent.Create(new ChangeTenantContextRequest(tenantId)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", hostAccessToken);
        using var response = await hostClient.SendAsync(request, cancellationToken);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var switched = await response.Content.ReadFromJsonAsync<TenantContextTokenResponse>(
            cancellationToken);
        Assert.IsNotNull(switched);
        Assert.IsFalse(string.IsNullOrWhiteSpace(switched!.AccessToken));
        return switched.AccessToken;
    }
}
