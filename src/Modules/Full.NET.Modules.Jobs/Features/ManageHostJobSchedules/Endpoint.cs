using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Jobs.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobSchedules;

/// <summary>注册 Host 调度管理、Cron 预览及批量暂停和恢复入口。</summary>
internal static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/jobs/host-schedules")
            .WithTags("JobsHostJobSchedules");

        group.MapGet("/", async (
            int? page,
            int? pageSize,
            Guid? jobDefinitionId,
            string? search,
            bool? isEnabled,
            string? triggerKind,
            string? state,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ListAsync(
                    page ?? 1,
                    pageSize ?? 20,
                    jobDefinitionId,
                    search,
                    isEnabled,
                    triggerKind,
                    cancellationToken, state)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsListHostJobSchedules")
        .Produces<PagedResult<HostJobScheduleResponse>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesRead));

        group.MapGet("/definition-options", async (
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ListDefinitionOptionsAsync(cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsListHostJobScheduleDefinitionOptions")
        .Produces<IReadOnlyList<HostJobScheduleDefinitionOptionResponse>>(
            StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesCreate));

        group.MapGet("/cron-preview", async (
            string cronExpression,
            string timeZoneId,
            int? occurrenceCount,
            DateTimeOffset? startTime,
            DateTimeOffset? endTime,
            string? excludedDates,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.PreviewCronAsync(
                    cronExpression,
                    timeZoneId,
                    Math.Clamp(occurrenceCount ?? 5, 1, 10),
                    cancellationToken, startTime, endTime, excludedDates)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsPreviewHostJobScheduleCron")
        .Produces<HostJobScheduleCronPreviewResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesCreate));

        group.MapGet("/{scheduleId:guid}", async (
            Guid scheduleId,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.GetByIdAsync(
                    scheduleId,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsGetHostJobSchedule")
        .Produces<HostJobScheduleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesRead));

        group.MapPost("/", async (
            CreateHostJobScheduleRequest request,
            IAuthorizationService authorization,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            if (!string.IsNullOrWhiteSpace(request.Args) && !(await authorization.AuthorizeAsync(
                    httpContext.User, httpContext, FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsUpdate))
                    .ConfigureAwait(false)).Succeeded)
            {
                return mapper.Map(Result<HostJobScheduleResponse>.Failure(new Error("authorization.permission_denied",
                    "Overriding arguments requires permission to update definitions.", ErrorType.Forbidden)), httpContext);
            }
            var result = await service.CreateAsync(
                    userId,
                    request,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.Created(
                $"/api/v1/jobs/host-schedules/{result.Value!.Id:D}",
                result.Value);
        })
        .WithName("jobsCreateHostJobSchedule")
        .Produces<HostJobScheduleResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesCreate));

        group.MapPut("/{scheduleId:guid}", async (
            Guid scheduleId,
            UpdateHostJobScheduleRequest request,
            IAuthorizationService authorization,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            // 调整后继会把其他任务加入定时调度，必须同时具备创建计划的权限。
            if (request.SuccessorIds is not null && !(await authorization.AuthorizeAsync(
                    httpContext.User, httpContext, FullNetPermissionPolicies.For(HostJobPermissions.SchedulesCreate))
                    .ConfigureAwait(false)).Succeeded)
            {
                return mapper.Map(Result<HostJobScheduleResponse>.Failure(new Error("authorization.permission_denied",
                    "Scheduling successors requires permission to create schedules.", ErrorType.Forbidden)), httpContext);
            }
            var canOverrideArgs = (await authorization.AuthorizeAsync(
                httpContext.User, httpContext, FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsUpdate))
                .ConfigureAwait(false)).Succeeded;
            var result = await service.UpdateAsync(
                    userId,
                    scheduleId,
                    request,
                    canOverrideArgs,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsUpdateHostJobSchedule")
        .Produces<HostJobScheduleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesUpdate));

        group.MapPost("/batch-pause", async (
            BatchChangeHostJobScheduleStateRequest request,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.BatchPauseAsync(
                    userId,
                    request,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsBatchPauseHostJobSchedules")
        .Produces<BatchChangeHostJobScheduleStateResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesPause));

        group.MapPost("/batch-resume", async (
            BatchChangeHostJobScheduleStateRequest request,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.BatchResumeAsync(
                    userId,
                    request,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsBatchResumeHostJobSchedules")
        .Produces<BatchChangeHostJobScheduleStateResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesResume));

        MapStateChange(group, "pause", enable: false);
        MapStateChange(group, "resume", enable: true);

        group.MapPost("/{scheduleId:guid}/trigger", async (
            Guid scheduleId, Guid requestId, ChangeHostJobScheduleStateRequest request,
            Features.ManageHostJobExecutions.HostJobTriggerService trigger,
            IApiResultMapper mapper, HttpContext httpContext, CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var actorId)) return Results.Unauthorized();
            var result = await trigger.TriggerScheduleAsync(scheduleId, request.Version, actorId, requestId, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess) return mapper.Map(result, httpContext);
            return Results.Created($"/api/v1/jobs/host-executions/{result.Value!.Id:D}", result.Value);
        })
        .WithName("jobsTriggerHostJobSchedule")
        .Produces<HostJobExecutionResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.SchedulesRead),
            FullNetPermissionPolicies.For(HostJobPermissions.DefinitionsTrigger));

        group.MapPost("/{scheduleId:guid}/reset-counters", async (
            Guid scheduleId, ChangeHostJobScheduleStateRequest request, HostJobScheduleService service,
            IApiResultMapper mapper, HttpContext httpContext, CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId)) return Results.Unauthorized();
            var result = await service.ResetCountersAsync(userId, scheduleId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("jobsResetHostJobScheduleCounters")
        .Produces<HostJobScheduleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(HostJobPermissions.SchedulesReset));

        // 硬删除任务计划，对应 Admin.NET DeleteJobTrigger；前置校验失败返回 ProblemDetails。
        group.MapPost("/{scheduleId:guid}/delete", async (
            Guid scheduleId,
            ChangeHostJobScheduleStateRequest request,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.DeleteAsync(
                    scheduleId,
                    request.Version,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.NoContent();
        })
        .WithName("jobsDeleteHostJobSchedule")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(HostJobPermissions.SchedulesDelete));
    }

    private static void MapStateChange(
        RouteGroupBuilder group,
        string action,
        bool enable)
    {
        group.MapPost($"/{{scheduleId:guid}}/{action}", async (
            Guid scheduleId,
            ChangeHostJobScheduleStateRequest request,
            HostJobScheduleService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryResolveUserId(httpContext, out var userId))
            {
                return Results.Unauthorized();
            }

            var result = enable
                ? await service.ResumeAsync(
                        userId,
                        scheduleId,
                        request,
                        cancellationToken)
                    .ConfigureAwait(false)
                : await service.PauseAsync(
                        userId,
                        scheduleId,
                        request,
                        cancellationToken)
                    .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName(enable ? "jobsResumeHostJobSchedule" : "jobsPauseHostJobSchedule")
        .Produces<HostJobScheduleResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(
            FullNetPermissionPolicies.For(
                enable
                    ? HostJobPermissions.SchedulesResume
                    : HostJobPermissions.SchedulesPause));
    }

    private static bool TryResolveUserId(
        HttpContext httpContext,
        out Guid userId)
    {
        userId = default;
        return Guid.TryParse(
            httpContext.User.FindFirst("sub")?.Value,
            out userId);
    }

}
