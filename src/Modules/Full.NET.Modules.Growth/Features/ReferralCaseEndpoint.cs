using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static Full.NET.Modules.Growth.GrowthAuthorizationContributor;

namespace Full.NET.Modules.Growth.Features;

internal static class ReferralCaseEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth").WithTags("GrowthReferralCases");
        Contract<ReferralReviewDetail>(group.MapGet("/referrals/{id:guid}/review", (Guid id, HttpContext http, CheckinAccess access,
            ReferralCases cases, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, access, mapper, actor => cases.ReviewAsync(actor, id, ct), ct)),
            "growthGetReferralReview", ReferralReviewRead);
        Contract<ReferralReviewDetail>(group.MapPost("/referrals/{id:guid}/review-requests", (Guid id, ReferralCaseNote input,
            HttpContext http, CheckinAccess access, ReferralCases cases, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, access, mapper, actor => cases.FlagAsync(actor, id, input, ct), ct)),
            "growthFlagReferralReview", ReferralReviewFlag);
        Contract<ReferralReviewDetail>(group.MapPost("/referrals/{id:guid}/review-decisions", (Guid id, ReferralCaseDecision input,
            HttpContext http, CheckinAccess access, ReferralCases cases, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, access, mapper, actor => cases.DecideReviewAsync(actor, id, input, ct), ct)),
            "growthDecideReferralReview", ReferralReviewDecide);
        Contract<ReferralAppealDetail>(group.MapGet("/me/referrals/{id:guid}/appeal", (Guid id, HttpContext http, CheckinAccess access,
            ReferralCases cases, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, access, mapper, actor => cases.AppealAsync(actor, id, true, ct), ct)),
            "growthGetMyReferralAppeal", ReferralMine);
        Contract<ReferralAppealDetail>(group.MapPost("/me/referrals/{id:guid}/appeal", (Guid id, ReferralCaseNote input,
            HttpContext http, CheckinAccess access, ReferralCases cases, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, access, mapper, actor => cases.SubmitAppealAsync(actor, id, input, ct), ct)),
            "growthSubmitReferralAppeal", ReferralAppealCreate);
        Contract<ReferralAppealDetail>(group.MapGet("/referrals/{id:guid}/appeal", (Guid id, HttpContext http, CheckinAccess access,
            ReferralCases cases, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, access, mapper, actor => cases.AppealAsync(actor, id, false, ct), ct)),
            "growthGetReferralAppeal", ReferralAppealRead);
        Contract<ReferralAppealDetail>(group.MapPost("/referral-appeals/{id:guid}/decisions", (Guid id, ReferralCaseDecision input,
            HttpContext http, CheckinAccess access, ReferralCases cases, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, access, mapper, actor => cases.DecideAppealAsync(actor, id, input, ct), ct)),
            "growthDecideReferralAppeal", ReferralAppealDecide);
    }

    private static void Contract<T>(RouteHandlerBuilder endpoint, string name, string permission) =>
        endpoint.WithName(name).Produces<T>().ProducesProblem(400).ProducesProblem(401)
            .ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization(FullNetPermissionPolicies.For(permission));

    private static async Task<IResult> RunAsync<T>(HttpContext http, CheckinAccess access, IApiResultMapper mapper,
        Func<ProductActor, Task<Result<T>>> action, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        var actor = await access.ProductActorAsync(http, token).ConfigureAwait(false);
        return mapper.Map(actor is null ? Promoters.Denied<T>() : await action(actor).ConfigureAwait(false), http);
    }
}
