using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Jobs.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobDefinitions;

/// <summary>注册 Host 作业定义、分组和手动触发入口，按操作绑定权限。</summary>
internal static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/jobs/host-definitions")
            .WithTags("JobsHostJobDefinitions");

        group.MapGet("/", async (
            int? page,
            int? pageSize,
            string? jobKey, string? displayName, string? groupName, string? status,
            HostJobDefinitionQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.ListAsync(
                    page ?? 1,
                    pageSize ?? 20,
                    cancellationToken, new HostJobDefinitionListFilter(jobKey, displayName, groupName, status))
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsListHostJobDefinitions")
        .Produces<PagedResult<HostJobDefinitionResponse>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsRead));

        group.MapGet("/{definitionId:guid}", async (
            Guid definitionId,
            HostJobDefinitionQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.GetByIdAsync(definitionId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsGetHostJobDefinition")
        .Produces<HostJobDefinitionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsRead));

        group.MapPost("/", async (
            CreateHostJobDefinitionRequest request,
            HostJobDefinitionManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.CreateAsync(userId, request, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.Created(
                $"/api/v1/jobs/host-definitions/{result.Value!.Id:D}",
                result.Value);
        })
        .WithName("jobsCreateHostJobDefinition")
        .Produces<HostJobDefinitionResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsCreate));

        group.MapPut("/{definitionId:guid}", async (
            Guid definitionId,
            UpdateHostJobDefinitionRequest request,
            HostJobDefinitionManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.UpdateAsync(
                    userId,
                    definitionId,
                    request,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsUpdateHostJobDefinition")
        .Produces<HostJobDefinitionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsUpdate));

        group.MapPost("/{definitionId:guid}/disable", async (
            Guid definitionId,
            DisableHostJobDefinitionRequest request,
            HostJobDefinitionManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.SetEnabledAsync(
                    userId,
                    definitionId,
                    request.Version,
                    enabled: false,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsDisableHostJobDefinition")
        .Produces<HostJobDefinitionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsDisable));

        group.MapPost("/{definitionId:guid}/enable", async (
            Guid definitionId,
            EnableHostJobDefinitionRequest request,
            HostJobDefinitionManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.SetEnabledAsync(
                    userId,
                    definitionId,
                    request.Version,
                    enabled: true,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsEnableHostJobDefinition")
        .Produces<HostJobDefinitionResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsEnable));

        // 硬删除作业定义，对应 Admin.NET DeleteJobDetail；前置校验失败返回 ProblemDetails。
        group.MapPost("/{definitionId:guid}/delete", async (
            Guid definitionId,
            DeleteHostJobDefinitionRequest request,
            HostJobDefinitionManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.DeleteAsync(
                    definitionId,
                    request.Version,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.NoContent();
        })
        .WithName("jobsDeleteHostJobDefinition")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsDelete));

        // 查询作业分组去重列表，对应 Admin.NET ListJobGroup，供前端分组下拉使用。
        group.MapGet("/groups", async (
            HostJobDefinitionQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.ListGroupsAsync(cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsListHostJobGroups")
        .Produces<IReadOnlyList<HostJobGroupResponse>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsRead));

        group.MapPost("/{definitionId:guid}/trigger-chain", async (
            Guid definitionId,
            TriggerHostJobChainRequest request,
            Guid? requestId,
            Features.ManageHostJobExecutions.HostJobTriggerService trigger,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var actorId)) return Results.Unauthorized();
            var result = await trigger.TriggerChainAsync(definitionId, request, actorId, requestId, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess) return mapper.Map(result, httpContext);
            return Results.Created($"/api/v1/jobs/host-executions/{result.Value!.Id:D}", result.Value);
        })
        .WithName("jobsTriggerHostJobChain")
        .ProducesProblem(StatusCodes.Status409Conflict)
        .Produces<HostJobExecutionResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsTrigger));

        group.MapPost("/{definitionId:guid}/trigger", async (
            Guid definitionId,
            Guid? requestId,
            Features.ManageHostJobExecutions.HostJobTriggerService trigger,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var actorId)) return Results.Unauthorized();
            var result = await trigger.TriggerAsync(definitionId, actorId, requestId, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.Created(
                $"/api/v1/jobs/host-executions?jobDefinitionId={definitionId:D}",
                result.Value);
        })
        .WithName("jobsTriggerHostJobDefinition")
        .Produces<HostJobExecutionResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsTrigger));
    }

    private static bool TryResolveUserId(HttpContext httpContext, out Guid userId)
    {
        userId = default;
        var subject = httpContext.User.FindFirst("sub")?.Value;
        return Guid.TryParse(subject, out userId);
    }
}
