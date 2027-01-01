using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class PromoterEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth").WithTags("GrowthPromoters");
        group.MapGet("/me/promoter-applications", async (HttpContext http,
            CheckinAccess guard, Promoters service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<MyPromoter>(), http)
                : mapper.Map(await service.MineAsync(actor, token).ConfigureAwait(false), http);
        })
        .WithName("growthGetMyPromoter").Produces<MyPromoter>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.PromoterMine));

        group.MapPost("/me/promoter-applications", async (ApplyPromoter input, HttpContext http,
            CheckinAccess guard, Promoters service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<PromoterItem>(), http)
                : mapper.Map(await service.ApplyAsync(actor, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthApplyPromoter").Produces<PromoterItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.PromoterApply));

        group.MapGet("/promoter-applications", async (string status, int? page, HttpContext http,
            CheckinAccess guard, Promoters service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<PromoterItem[]>(), http)
                : mapper.Map(await service.ListAsync(actor, status, page ?? 1, token).ConfigureAwait(false), http);
        })
        .WithName("growthListPromoters").Produces<PromoterItem[]>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.PromoterList));

        group.MapPost("/promoter-applications/{id}/decisions", async (Guid id, DecidePromoter input, HttpContext http,
            CheckinAccess guard, Promoters service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
            return actor is null ? mapper.Map(Promoters.Denied<PromoterItem>(), http)
                : mapper.Map(await service.DecideAsync(actor, id, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthDecidePromoter").Produces<PromoterItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.PromoterReview));
    }
}
