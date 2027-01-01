using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class ReferralChannelsEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth").WithTags("GrowthReferralChannels");
        group.MapGet("/me/referral-channels", (int? days, HttpContext http, CheckinAccess guard, ReferralChannels channels,
            IApiResultMapper mapper, CancellationToken token) => ReadAsync(days, http, guard, channels, mapper, true, token))
            .WithName("growthGetMyReferralChannels").Produces<ReferralChannelSummary>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
            .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralRead));

        group.MapGet("/referral-channels", (int? days, HttpContext http, CheckinAccess guard, ReferralChannels channels,
            IApiResultMapper mapper, CancellationToken token) => ReadAsync(days, http, guard, channels, mapper, false, token))
            .WithName("growthGetProductReferralChannels").Produces<ReferralChannelSummary>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
            .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralChannelsRead));
    }

    private static async Task<IResult> ReadAsync(int? days, HttpContext http, CheckinAccess guard, ReferralChannels channels,
        IApiResultMapper mapper, bool mine, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
        return actor is null ? mapper.Map(Promoters.Denied<ReferralChannelSummary>(), http)
            : mapper.Map(await channels.ReadAsync(actor, days ?? 30, mine, token).ConfigureAwait(false), http);
    }
}
