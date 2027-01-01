using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

/// <summary>每条路由绑定固定奖励类型和对应的本人权限，查询参数不能选择受益人或改换奖励类别。</summary>
internal static class MyRewardEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth/me/history").WithTags("GrowthHistory");
        group.MapGet("/checkins", (string? before, HttpContext http, CheckinAccess guard,
            MyRewardHistory history, IApiResultMapper mapper, CancellationToken token) =>
            ReadAsync("Checkin", before, http, guard, history, mapper, token))
        .WithName("growthListMyCheckinHistory").Produces<MyRewardPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.Read));

        group.MapGet("/logins", (string? before, HttpContext http, CheckinAccess guard,
            MyRewardHistory history, IApiResultMapper mapper, CancellationToken token) =>
            ReadAsync("Login", before, http, guard, history, mapper, token))
        .WithName("growthListMyLoginHistory").Produces<MyRewardPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReadTasks));

        group.MapGet("/workflows", (string? before, HttpContext http, CheckinAccess guard,
            MyRewardHistory history, IApiResultMapper mapper, CancellationToken token) =>
            ReadAsync("Workflow", before, http, guard, history, mapper, token))
        .WithName("growthListMyWorkflowHistory").Produces<MyRewardPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReadTasks));

        group.MapGet("/learning", (string? before, HttpContext http, CheckinAccess guard,
            MyRewardHistory history, IApiResultMapper mapper, CancellationToken token) =>
            ReadAsync("Learning", before, http, guard, history, mapper, token))
        .WithName("growthListMyLearningHistory").Produces<MyRewardPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReadTasks));

        group.MapGet("/activation", (string? before, HttpContext http, CheckinAccess guard,
            MyRewardHistory history, IApiResultMapper mapper, CancellationToken token) =>
            ReadAsync("Activation", before, http, guard, history, mapper, token))
        .WithName("growthListMyActivationHistory").Produces<MyRewardPage>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReadActivation));
    }

    private static async Task<IResult> ReadAsync(string kind, string? before, HttpContext http,
        CheckinAccess guard, MyRewardHistory history, IApiResultMapper mapper, CancellationToken token)
    {
        var actor = await guard.ProductActorAsync(http, token).ConfigureAwait(false);
        return mapper.Map(actor is null
            ? Result<MyRewardPage>.Failure(new("growth.history.denied", "Access denied.", ErrorType.Forbidden))
            : await history.ReadAsync(actor, kind, before, token).ConfigureAwait(false), http);
    }
}
