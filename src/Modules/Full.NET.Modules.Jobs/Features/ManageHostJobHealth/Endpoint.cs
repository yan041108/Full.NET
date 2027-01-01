using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Jobs.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobHealth;

/// <summary>注册 Host 作业健康与调度控制入口，提供积压和 Worker 状态。</summary>
internal static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/v1/jobs/host-health",
                async (
                    HostJobHealthQueryService queries,
                    IApiResultMapper mapper,
                    HttpContext httpContext,
                    CancellationToken cancellationToken) =>
                {
                    var result = await queries.GetAsync(cancellationToken)
                        .ConfigureAwait(false);
                    return mapper.Map(result, httpContext);
                })
            .WithTags("JobsHostJobHealth")
            .WithName("jobsGetHostJobHealth")
            .Produces<HostJobHealthResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireAuthorization(
                FullNetPermissionPolicies.For(HostJobPermissions.HealthRead));

        endpoints.MapPut("/api/v1/jobs/host-health/control", async (
            ChangeHostJobControlRequest request, HostJobHealthQueryService service, IApiResultMapper mapper,
            HttpContext httpContext, CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(httpContext.User.FindFirst("sub")?.Value, out var actorId))
                return Results.Unauthorized();
            var result = await service.ChangeAsync(actorId, request, cancellationToken).ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithTags("JobsHostJobHealth")
        .WithName("jobsChangeHostJobControl")
        .Produces<HostJobControlResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.HealthRead),
            FullNetPermissionPolicies.For(HostJobPermissions.HealthControl));
    }
}
