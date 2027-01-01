using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class DailyTaskEndpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth/me").WithTags("GrowthDailyTasks");
        group.MapGet("/tasks", async (HttpContext http, CheckinAccess guard, DailyTasks service,
            IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            var calendar = actor is null ? null : await service.CalendarAsync(actor, token).ConfigureAwait(false);
            return calendar is null ? Deny(http, mapper) : mapper.Map(Result<TaskCalendar>.Success(calendar), http);
        })
        .WithName("growthListMyTasks").Produces<TaskCalendar>().ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ReadTasks));

        group.MapPost("/tasks/login-entry", async (HttpContext http, CheckinAccess guard,
            LoginEntry service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            return actor is null ? Deny(http, mapper)
                : mapper.Map(await service.CaptureAsync(actor, token).ConfigureAwait(false), http);
        })
        .WithName("growthRecordMyProductEntry").Produces<LoginEntryResult>()
        .ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.EnterProduct));

        group.MapPost("/tasks/login", async (LoginConfirmation input, HttpContext http, CheckinAccess guard,
            DailyTasks service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var actor = await guard.ParticipantAsync(http, token).ConfigureAwait(false);
            if (actor is null)
                return Deny(http, mapper);
            var result = await service.ConfirmAsync(actor, input, token).ConfigureAwait(false);
            return mapper.Map(result is null ? Result<TaskResult>.Failure(new("growth.tasks.changed",
                "Refresh the task calendar.", ErrorType.Conflict)) : Result<TaskResult>.Success(result), http);
        })
        .WithName("growthConfirmMyLogin").Produces<TaskResult>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.ConfirmLogin));
    }

    private static IResult Deny(HttpContext http, IApiResultMapper mapper) =>
        mapper.Map(Result<TaskCalendar>.Failure(new("growth.tasks.denied", "Tasks unavailable.", ErrorType.Forbidden)), http);
}
