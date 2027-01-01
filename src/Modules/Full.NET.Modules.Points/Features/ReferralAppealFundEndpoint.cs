using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Points.Features;

internal static class ReferralAppealFundEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/points/programs/{programId:guid}/referral-appeal-funds").WithTags("PointsReferralAppeals");
        group.MapGet("/{campaignId:guid}", (Guid programId, Guid campaignId, HttpContext http, PointsAccess guard,
            PointsService points, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, guard, mapper, access => points.AppealFundAsync(access, programId, campaignId, ct), ct))
            .WithName("pointsGetReferralAppealFund").Produces<ReferralAppealFundDetail>()
            .ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.ReadReferralAppealFund));
        group.MapPut("/{campaignId:guid}", (Guid programId, Guid campaignId, ReferralAppealFundInput input, HttpContext http,
            PointsAccess guard, PointsService points, IApiResultMapper mapper, CancellationToken ct) =>
            RunAsync(http, guard, mapper, access => points.IncreaseAppealFundAsync(access, programId, campaignId, input, ct), ct))
            .WithName("pointsIncreaseReferralAppealFund").Produces<ReferralAppealFundDetail>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization(FullNetPermissionPolicies.For(PointsPermissions.IncreaseReferralAppealFund));
    }

    private static async Task<IResult> RunAsync(HttpContext http, PointsAccess guard, IApiResultMapper mapper,
        Func<Access, Task<Result<ReferralAppealFundDetail>>> action, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        var access = await guard.ResolveAsync(http, null, token).ConfigureAwait(false);
        return mapper.Map(access is null ? Result<ReferralAppealFundDetail>.Failure(new(
            "points.product.denied", "Product access denied.", ErrorType.Forbidden)) : await action(access).ConfigureAwait(false), http);
    }
}
