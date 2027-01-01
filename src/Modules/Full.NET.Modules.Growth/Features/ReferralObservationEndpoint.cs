using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class ReferralObservationEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth").WithTags("GrowthReferralObservations");
        group.MapGet("/me/referral-observations/{id:guid}", (Guid id, HttpContext http, CheckinAccess guard,
            ReferralObservations observations, IApiResultMapper mapper, CancellationToken token) =>
            ReadAsync(id, http, guard, observations, mapper, true, token))
            .WithName("growthGetMyReferralObservation").Produces<ReferralObservationDetail>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralMine));

        group.MapGet("/referral-observations/{id:guid}", (Guid id, HttpContext http, CheckinAccess guard,
            ReferralObservations observations, IApiResultMapper mapper, CancellationToken token) =>
            ReadAsync(id, http, guard, observations, mapper, false, token))
            .WithName("growthGetReferralObservation").Produces<ReferralObservationDetail>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReferralObservationRead));
    }

    private static async Task<IResult> ReadAsync(Guid id, HttpContext http, CheckinAccess guard,
        ReferralObservations observations, IApiResultMapper mapper, bool mine, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
        return actor is null ? mapper.Map(Promoters.Denied<ReferralObservationDetail>(), http)
            : mapper.Map(await observations.ReadAsync(actor, id, mine, token).ConfigureAwait(false), http);
    }
}
