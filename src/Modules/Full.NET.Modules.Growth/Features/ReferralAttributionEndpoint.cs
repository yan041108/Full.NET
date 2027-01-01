using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class ReferralAttributionEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/growth/referral-budget-commitments/{id:guid}", async (Guid id, HttpContext http,
            CheckinAccess guard, ReferralCommitments service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<ReferralBudgetDetail>(), http)
                : mapper.Map(await service.DetailAsync(actor, id, token).ConfigureAwait(false), http);
        })
        .WithTags("GrowthReferralBudgets").WithName("growthGetReferralBudget").Produces<ReferralBudgetDetail>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralBudgetRead));

        var group = endpoints.MapGroup("/api/v1/growth").WithTags("GrowthReferralAttribution");
        group.MapPost("/referral-sources", async (PreviewReferralLink input, HttpContext http,
            ReferralAttribution service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var authority = http.Request.IsHttps ? http.Request.Host.Value ?? string.Empty : string.Empty;
            return mapper.Map(await service.CaptureAsync(authority, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthCaptureReferralSource").Produces<ReferralSourceReceipt>()
        .ProducesProblem(400).ProducesProblem(404).ProducesProblem(409).ProducesProblem(429)
        .AllowAnonymous().RequireRateLimiting(ReferralLinkEndpoint.PreviewLimit);

        group.MapGet("/me/referrals", async (HttpContext http,
            CheckinAccess guard, ReferralAttribution service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<MyReferralAttribution>(), http)
                : mapper.Map(await service.MineAsync(actor, token).ConfigureAwait(false), http);
        })
        .WithName("growthGetMyReferral").Produces<MyReferralAttribution>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralMine));

        group.MapPost("/me/referral-sources/confirmations", async (ConfirmReferralSource input, HttpContext http,
            CheckinAccess guard, ReferralAttribution service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<ReferralSourceConfirmation>(), http)
                : mapper.Map(await service.ConfirmAsync(actor, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthConfirmMyReferralSource").Produces<ReferralSourceConfirmation>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409).ProducesProblem(404)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralConfirm));

        group.MapPost("/me/referral-bindings", async (HttpContext http,
            CheckinAccess guard, ReferralAttribution service, IApiResultMapper mapper, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<MyReferralAttribution>(), http)
                : mapper.Map(await service.BindAsync(actor, token).ConfigureAwait(false), http);
        })
        .WithName("growthBindMyReferral").Produces<MyReferralAttribution>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409).ProducesProblem(404)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralConfirm));
    }
}
