using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class ActivationEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/growth/me/activation", async (HttpContext http, CheckinAccess guard,
            ActivationRewards service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            var status = actor is null ? null : await service.StatusAsync(actor, token).ConfigureAwait(false);
            return mapper.Map(status is not null && actor!.StillAdmitted() ? Result<ActivationStatus>.Success(status)
                : Result<ActivationStatus>.Failure(new("growth.activation.denied",
                    "Activation unavailable.", ErrorType.Forbidden)), http);
        })
        .WithTags("GrowthActivation").WithName("growthGetMyActivation")
        .Produces<ActivationStatus>().ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReadActivation));
    }
}
