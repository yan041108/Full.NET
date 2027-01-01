using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class MergeCaseEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth/merge-cases").WithTags("GrowthMergeCases")
            .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CaseRead));

        group.MapGet("", async (string status, Guid? after, HttpContext http, CheckinAccess guard,
            MergeCases cases, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return mapper.Map(Result<MergeCasePage>.Failure(new("growth.cases.denied", "Access denied.", ErrorType.Forbidden)), http);
            return mapper.Map(await cases.ListAsync(actor, status, after, token).ConfigureAwait(false), http);
        })
        .WithName("growthListMergeCases").Produces<MergeCasePage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CaseRead));

        group.MapGet("/{id}", async (Guid id, HttpContext http, CheckinAccess guard,
            MergeCases cases, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return mapper.Map(Result<MergeCaseDetail>.Failure(new("growth.cases.denied", "Access denied.", ErrorType.Forbidden)), http);
            return mapper.Map(await cases.DetailAsync(actor, id, token).ConfigureAwait(false), http);
        })
        .WithName("growthGetMergeCase").Produces<MergeCaseDetail>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CaseRead));

        group.MapPost("/{id}/reviews", async (Guid id, MergeCaseCommand command, HttpContext http, CheckinAccess guard,
            MergeCases cases, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return mapper.Map(Result<MergeCaseRow>.Failure(new("growth.cases.denied", "Access denied.", ErrorType.Forbidden)), http);
            return mapper.Map(await cases.ReviewAsync(actor, id, command, token).ConfigureAwait(false), http);
        })
        .WithName("growthReviewMergeCase").Produces<MergeCaseRow>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.CaseReview));
    }
}
