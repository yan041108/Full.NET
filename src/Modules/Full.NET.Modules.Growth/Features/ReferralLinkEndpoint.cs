using System.Threading.RateLimiting;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Growth.Features;

internal static class ReferralLinkEndpoint
{
    internal const string PreviewLimit = "growth-referral-preview";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth").WithTags("GrowthReferralLinks");
        group.MapGet("/me/referral-links", async (HttpContext http,
            CheckinAccess guard, ReferralLinks service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<ReferralLinkPage>(), http)
                : mapper.Map(await service.MineAsync(actor, token).ConfigureAwait(false), http);
        })
        .WithName("growthListMyReferralLinks").Produces<ReferralLinkPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralRead));

        group.MapPost("/me/referral-links", async (IssueReferralLink input, HttpContext http,
            CheckinAccess guard, ReferralLinks service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<ReferralLink>(), http)
                : mapper.Map(await service.IssueAsync(actor, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthIssueMyReferralLink").Produces<ReferralLink>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralWrite));

        group.MapPost("/me/referral-links/{id}/revocations", async (Guid id, HttpContext http,
            CheckinAccess guard, ReferralLinks service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<ReferralLink>(), http)
                : mapper.Map(await service.RevokeAsync(actor, id, token).ConfigureAwait(false), http);
        })
        .WithName("growthRevokeMyReferralLink").Produces<ReferralLink>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralWrite));

        group.MapPost("/referral-links/previews", async (PreviewReferralLink input, HttpContext http,
            ReferralLinks service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var authority = http.Request.IsHttps ? http.Request.Host.Value ?? string.Empty : string.Empty;
            return mapper.Map(await service.PreviewAsync(authority, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthPreviewReferralLink").Produces<ReferralLinkPreview>()
        .ProducesProblem(400).ProducesProblem(404).ProducesProblem(429)
        .AllowAnonymous().RequireRateLimiting(PreviewLimit);
    }
}

/// <summary>公开预览按来源网络限速。限速不参与归属、资格或后续奖励的判定。</summary>
internal sealed class ReferralPreviewRateLimit : IConfigureOptions<RateLimiterOptions>
{
    public void Configure(RateLimiterOptions options) =>
        options.AddPolicy(ReferralLinkEndpoint.PreviewLimit, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
}
