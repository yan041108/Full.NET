using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Growth.Features;

internal static class Endpoint
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/growth/me").WithTags("GrowthCheckins");
        group.MapGet("/checkins", async (HttpContext http, CheckinAccess guard, CheckinService service,
            IApiResultMapper mapper, CancellationToken token) =>
        {
            var scope = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            return scope is null ? Deny(http, mapper) :
                mapper.Map(await service.CalendarAsync(scope, token).ConfigureAwait(false), http);
        })
        .WithName("growthListMyCheckins")
        .Produces<CheckinCalendar>()
        .ProducesProblem(401).ProducesProblem(403)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.Read));

        group.MapPost("/checkins", async (CheckinInput input, HttpContext http, CheckinAccess guard,
            CheckinService service, IApiResultMapper mapper, CancellationToken token) =>
        {
            var scope = await guard.ResolveAsync(http, token).ConfigureAwait(false);
            return scope is null ? Deny(http, mapper) :
                mapper.Map(await service.SubmitAsync(scope, input, token).ConfigureAwait(false), http);
        })
        .WithName("growthCreateCheckin")
        .Produces<CheckinItem>()
        .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
        .RequireAuthorization(FullNetPermissionPolicies.For(GrowthAuthorizationContributor.Create));
    }

    private static IResult Deny(HttpContext http, IApiResultMapper mapper) =>
        mapper.Map(Result<CheckinItem>.Failure(new("growth.checkin.denied", "Check-in unavailable.", ErrorType.Forbidden)), http);
}
