using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class CampaignEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth/campaigns").WithTags("GrowthCampaigns");
        group.MapGet("", async (int? before, HttpContext http,
            CheckinAccess guard, CampaignService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.ListAsync(actor, before, token).ConfigureAwait(false), http);
        })
        .WithName("growthListCampaigns").Produces<CampaignPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CampaignRead));

        group.MapGet("/{id}/budget", async (Guid id, HttpContext http,
            CheckinAccess guard, CampaignService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.BudgetAsync(actor, id, token).ConfigureAwait(false), http);
        })
        .WithName("growthGetCampaignBudget").Produces<CampaignBudget>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CampaignRead));

        group.MapPost("", async (CampaignDraft input, HttpContext http,
            CheckinAccess guard, CampaignService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.CreateAsync(actor, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthCreateCampaign").Produces<CampaignItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CampaignCreate));

        group.MapPost("/{id}/simulations", async (Guid id, CampaignCommand input, HttpContext http,
            CheckinAccess guard, CampaignService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.ChangeAsync(actor, id, input, CampaignAction.Simulate, token).ConfigureAwait(false), http);
        })
        .WithName("growthSimulateCampaign").Produces<CampaignItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CampaignSimulate));

        group.MapPost("/{id}/reviews", async (Guid id, CampaignReview input, HttpContext http,
            CheckinAccess guard, CampaignService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            if (!input.Approve.HasValue)
                return mapper.Map(Result<CampaignItem>.Failure(new("growth.campaign.invalid",
                    "A review decision is required.", ErrorType.Validation)), http);
            return mapper.Map(await service.ChangeAsync(actor, id, new(input.ProgramId, input.VersionNo),
                input.Approve.Value ? CampaignAction.Publish : CampaignAction.Reject, token).ConfigureAwait(false), http);
        })
        .WithName("growthReviewCampaign").Produces<CampaignItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CampaignReview));

        group.MapPost("/{id}/stops", async (Guid id, CampaignCommand input, HttpContext http,
            CheckinAccess guard, CampaignService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.ChangeAsync(actor, id, input, CampaignAction.Stop, token).ConfigureAwait(false), http);
        })
        .WithName("growthStopCampaign").Produces<CampaignItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CampaignStop));

        group.MapPost("/{id}/archives", async (Guid id, CampaignCommand input, HttpContext http,
            CheckinAccess guard, CampaignService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            return mapper.Map(await service.ChangeAsync(actor, id, input, CampaignAction.Archive, token).ConfigureAwait(false), http);
        })
        .WithName("growthArchiveCampaign").Produces<CampaignItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CampaignArchive));
    }

    private static IResult Deny(HttpContext http, IApiResultMapper mapper) =>
        mapper.Map(Result<CampaignItem>.Failure(new("growth.campaign.denied", "Access denied.", ErrorType.Forbidden)), http);
}
