using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class RecoveryEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth/rewards").WithTags("GrowthRewards");
        group.MapGet("", async (Guid programId, string kind, string status, Guid? after, HttpContext http,
            CheckinAccess guard, RewardRecovery service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.ListAsync(actor, programId, kind, status, after, token).ConfigureAwait(false), http);
        })
        .WithName("growthListRewards").Produces<RewardPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.RewardRead));

        group.MapGet("/{id}", async (Guid id, Guid programId, string kind, int? beforeAttempt, HttpContext http,
            CheckinAccess guard, RewardRecovery service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.InspectAsync(actor, id, programId, kind, token, beforeAttempt).ConfigureAwait(false), http);
        })
        .WithName("growthInspectReward").Produces<RewardInspection>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.RewardRead));

        group.MapPost("/{id}/recoveries", async (Guid id, RecoveryCommand command, HttpContext http,
            CheckinAccess guard, RewardRecovery service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.RecoverAsync(actor, id, command, token).ConfigureAwait(false), http);
        })
        .WithName("growthRecoverReward").Produces<RecoveryResult>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.RewardRecover));
    }

    private static IResult Deny(HttpContext http, IApiResultMapper mapper) =>
        mapper.Map(Result<RecoveryResult>.Failure(new("growth.rewards.denied", "Access denied.", ErrorType.Forbidden)), http);
}
