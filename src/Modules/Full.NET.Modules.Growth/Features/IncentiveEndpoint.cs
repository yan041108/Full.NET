using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class IncentiveEndpoint
{
    internal static void Map(IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/growth").WithTags("GrowthIncentives");
        group.MapGet("/me/progress", async (HttpContext http, CheckinAccess access, AdvancedIncentives service,
            IApiResultMapper mapper, CancellationToken token) =>
            await access.ProductActorAsync(http, token).ConfigureAwait(false) is { } actor
                ? mapper.Map(await service.ProgressAsync(actor, token).ConfigureAwait(false), http)
                : Denied<GrowthProgress>(mapper, http))
            .WithName("growthGetMyProgress").Produces<GrowthProgress>()
            .RequireAuthorization(Policy(GrowthAuthorizationContributor.ProgressRead));

        group.MapPost("/me/checkins/makeups", async (CheckinInput input, HttpContext http, CheckinAccess access,
            CheckinService service, IApiResultMapper mapper, CancellationToken token) =>
            await access.ResolveAsync(http, token).ConfigureAwait(false) is { } actor
                ? mapper.Map(await service.MakeupAsync(actor, input, token).ConfigureAwait(false), http)
                : Denied<CheckinItem>(mapper, http))
            .WithName("growthMakeUpCheckin").Produces<CheckinItem>()
            .RequireAuthorization(Policy(GrowthAuthorizationContributor.Read), Policy(GrowthAuthorizationContributor.Makeup));

        group.MapGet("/contributions", async (int? page, HttpContext http, CheckinAccess access, AdvancedIncentives service,
            IApiResultMapper mapper, CancellationToken token) =>
            await access.ParticipantAsync(http, token).ConfigureAwait(false) is { } actor
                ? mapper.Map(await service.ListAsync(actor, page ?? 1, token).ConfigureAwait(false), http)
                : Denied<ContributionItem[]>(mapper, http))
            .WithName("growthListContributions").Produces<ContributionItem[]>()
            .RequireAuthorization(Policy(GrowthAuthorizationContributor.ContributionRead));

        group.MapPost("/contributions", async (ContributionInput input, HttpContext http, CheckinAccess access, AdvancedIncentives service,
            IApiResultMapper mapper, CancellationToken token) =>
            await access.ParticipantAsync(http, token).ConfigureAwait(false) is { } actor
                ? mapper.Map(await service.SubmitAsync(actor, input, token).ConfigureAwait(false), http)
                : Denied<ContributionItem>(mapper, http))
            .WithName("growthSubmitContribution").Produces<ContributionItem>()
            .RequireAuthorization(Policy(GrowthAuthorizationContributor.ContributionSubmit));

        group.MapPost("/contributions/{id:guid}/decisions", async (Guid id, ContributionDecision input, HttpContext http,
            CheckinAccess access, AdvancedIncentives service, IApiResultMapper mapper, CancellationToken token) =>
            await access.ParticipantAsync(http, token).ConfigureAwait(false) is { } actor
                ? mapper.Map(await service.DecideAsync(actor, id, input, token).ConfigureAwait(false), http)
                : Denied<ContributionItem>(mapper, http))
            .WithName("growthDecideContribution").Produces<ContributionItem>()
            .RequireAuthorization(Policy(GrowthAuthorizationContributor.ContributionReview));

        group.ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
    }

    private static string Policy(string permission) => FullNetPermissionPolicies.For(permission);

    private static IResult Denied<T>(IApiResultMapper mapper, HttpContext http) => mapper.Map(
        Result<T>.Failure(new("growth.incentive.denied", "Incentive access denied.", ErrorType.Forbidden)), http);
}
