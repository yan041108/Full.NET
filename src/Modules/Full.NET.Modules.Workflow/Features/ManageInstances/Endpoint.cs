using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Features;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Features.FormAttachments;
using Full.NET.Modules.Workflow.Features.ManageDefinitions;
using Full.NET.Modules.Workflow.Features.ManageMyTodos;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.Modules.Workflow.Features.ManageInstances;

internal static class Endpoint
{
    /// <summary>映射工作流实例启动、暂停、恢复、强制恢复、读取、取消、改派和执行轨迹端点。</summary>
    /// <param name="endpoints">应用端点路由构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/workflow/subprocess-starts/mine", async (int? page, WorkflowPendingStartService service,
            IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actor)) return Results.Unauthorized();
            context.Response.Headers.CacheControl = "no-store";
            return mapper.Map(await service.ListAsync(actor, page ?? 1, token).ConfigureAwait(false), context);
        }).WithName("workflowListMySubprocessStarts").WithTags("WorkflowInstances").Produces<WorkflowPendingStartPage>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesStart));

        endpoints.MapPost("/api/v1/workflow/subprocess-starts/{itemId:guid}/confirm", async (Guid itemId,
            ConfirmWorkflowSubprocessRequest request, WorkflowPendingStartService service,
            IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actor)) return Results.Unauthorized();
            context.Response.Headers.CacheControl = "no-store";
            var result = await service.ConfirmAsync(itemId, actor, request, token).ConfigureAwait(false);
            return result.IsSuccess ? Results.Created($"/api/v1/workflow/instances/{result.Value!.Id:D}", result.Value) : mapper.Map(result, context);
        }).WithName("workflowConfirmSubprocessStart").WithTags("WorkflowInstances").Produces<WorkflowInstanceResponse>(201)
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesStart));

        endpoints.MapGet("/api/v1/workflow/instances/{instanceId:guid}/reassignment-candidates", async (Guid instanceId,
            Guid todoId, int? page, int? pageSize, WorkflowTodoAssigneeCandidateQueryService service, IApiResultMapper mapper,
            HttpContext context, CancellationToken token) =>
        {
            if (!Guid.TryParse(context.User.FindFirst("sub")?.Value, out var actor) || actor == Guid.Empty)
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized);
            return mapper.Map(await service.ListReassignmentAsync(instanceId, todoId, actor, page ?? 1, pageSize ?? 20, token).ConfigureAwait(false), context);
        }).WithName("workflowListReassignmentCandidates").WithTags("WorkflowInstances").Produces<WorkflowReassignmentCandidatePageResponse>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRead), FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRecover));
        endpoints.MapGet("/api/v1/workflow/definition-versions/{versionId:guid}/starter-selections", async (Guid versionId,
            WorkflowStarterSelectionQueryService service, IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
            mapper.Map(await service.GetAsync(versionId, token).ConfigureAwait(false), context))
            .WithName("workflowGetStarterSelections").WithTags("WorkflowInstances").Produces<WorkflowStarterSelectionsResponse>()
            .ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesStart));
        endpoints.MapGet("/api/v1/workflow/definition-versions/{versionId:guid}/starter-selections/{selectionKey}/candidates", async (Guid versionId,
            string selectionKey, int? page, int? pageSize, WorkflowStarterSelectionQueryService service, IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
            mapper.Map(await service.ListAsync(versionId, selectionKey, page ?? 1, pageSize ?? 20, token).ConfigureAwait(false), context))
            .WithName("workflowListStarterSelectionCandidates").WithTags("WorkflowInstances").Produces<Full.NET.Modules.Workflow.Features.ManageDefinitions.WorkflowRecipientCandidatePageResponse>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesStart));
        endpoints.MapGet("/api/v1/workflow/instances/{instanceId:guid}/reminder-targets", async (Guid instanceId,
            WorkflowManualReminderService service, IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
            Guid.TryParse(context.User.FindFirst("sub")?.Value, out var actor)
                ? mapper.Map(await service.ListAsync(instanceId, actor, token).ConfigureAwait(false), context) : Results.Unauthorized())
            .WithName("workflowListManualReminderTargets").WithTags("WorkflowInstances").Produces<WorkflowManualReminderTargetsResponse>()
            .ProducesProblem(401).ProducesProblem(403).ProducesProblem(404)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRemind));
        endpoints.MapPost("/api/v1/workflow/instances/{instanceId:guid}/remind", async (Guid instanceId, RequestWorkflowManualReminder request,
            WorkflowManualReminderService service, IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
            Guid.TryParse(context.User.FindFirst("sub")?.Value, out var actor)
                ? mapper.Map(await service.RequestAsync(instanceId, actor, request, token).ConfigureAwait(false), context) : Results.Unauthorized())
            .WithName("workflowRequestManualReminder").WithTags("WorkflowInstances").Produces<WorkflowManualReminderResponse>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(429)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRemind));
        endpoints.MapPost("/api/v1/workflow/instances/{instanceId:guid}/withdraw", async (Guid instanceId, WithdrawWorkflowInstanceRequest request,
            WorkflowInstanceManagementService service, IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
            Guid.TryParse(context.User.FindFirst("sub")?.Value, out var actor)
                ? mapper.Map(await service.WithdrawAsync(instanceId, actor, request, token).ConfigureAwait(false), context)
                : Results.Unauthorized())
            .WithName("workflowWithdrawInstance").WithTags("WorkflowInstances").Produces<WorkflowInstanceResponse>()
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409)
            .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesWithdraw));
        endpoints.MapGet("/api/v1/workflow/instances", async (
            int? page,
            int? pageSize,
            string? statusKey,
            string? definitionKey,
            Guid? definitionVersionId,
            DateTimeOffset? startedFromUtc,
            DateTimeOffset? startedToUtc,
            WorkflowInstanceQueryService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
            TryGetActor(context, out var actorUserId) ? mapper.Map(
                await service.ListAsync(
                        actorUserId,
                        page ?? 1,
                        pageSize ?? 20,
                        statusKey,
                        definitionKey,
                        definitionVersionId,
                        startedFromUtc,
                        startedToUtc,
                        token)
                    .ConfigureAwait(false),
                context) : Results.Unauthorized())
        .WithName("workflowListInstances")
        .WithTags("WorkflowInstances")
        .Produces<PagedResult<WorkflowInstanceListItemResponse>>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesList));

        endpoints.MapGet("/api/v1/workflow/instances/mine", async (
            int? page,
            int? pageSize,
            string? statusKey,
            string? definitionKey,
            Guid? definitionVersionId,
            DateTimeOffset? startedFromUtc,
            DateTimeOffset? startedToUtc,
            WorkflowInstanceQueryService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.ListMineAsync(
                        actorUserId,
                        page ?? 1,
                        pageSize ?? 20,
                        statusKey,
                        definitionKey,
                        definitionVersionId,
                        startedFromUtc,
                        startedToUtc,
                        token)
                    .ConfigureAwait(false),
                context);
        })
        .WithName("workflowListMyInstances")
        .WithTags("WorkflowInstances")
        .Produces<PagedResult<WorkflowInstanceListItemResponse>>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRead));

        endpoints.MapPost("/api/v1/workflow/instances", async (
            StartWorkflowInstanceRequest request,
            WorkflowInstanceManagementService service,
            IEnumerable<WorkflowBusinessTypeOwnership> businessOwnerships,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            if (WorkflowBusinessStartPolicy.RequiresOwner(request.BusinessType, businessOwnerships))
                return mapper.Map(Result<WorkflowInstanceResponse>.Failure(new(WorkflowErrorCodes.BusinessOwnerRequired,
                    "Start this workflow from its business owner.", ErrorType.Forbidden)), context);
            var result = await service.StartAsync(actorUserId, request, token).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/workflow/instances/{result.Value!.Id:D}", result.Value)
                : mapper.Map(result, context);
        })
        .WithName("workflowStartInstance")
        .WithTags("WorkflowInstances")
        .Produces<WorkflowInstanceResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesStart));

        endpoints.MapPost("/api/v1/workflow/instances/{instanceId:guid}/cancel", async (
            Guid instanceId,
            CancelWorkflowInstanceRequest request,
            WorkflowInstanceManagementService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.CancelAsync(instanceId, actorUserId, request, token).ConfigureAwait(false),
                context);
        })
        .WithName("workflowCancelInstance")
        .WithTags("WorkflowInstances")
        .Produces<WorkflowInstanceResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesCancel));

        endpoints.MapPost("/api/v1/workflow/instances/{instanceId:guid}/pause", async (
            Guid instanceId,
            PauseWorkflowInstanceRequest request,
            WorkflowInstanceManagementService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.PauseAsync(instanceId, actorUserId, request, token).ConfigureAwait(false),
                context);
        })
        .WithName("workflowPauseInstance")
        .WithTags("WorkflowInstances")
        .Produces<WorkflowInstanceResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesPause));

        endpoints.MapPost("/api/v1/workflow/instances/{instanceId:guid}/resume", async (
            Guid instanceId,
            ResumeWorkflowInstanceRequest request,
            WorkflowInstanceManagementService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.ResumeAsync(instanceId, actorUserId, request, token).ConfigureAwait(false),
                context);
        })
        .WithName("workflowResumeInstance")
        .WithTags("WorkflowInstances")
        .Produces<WorkflowInstanceResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesResume));

        endpoints.MapPost("/api/v1/workflow/instances/{instanceId:guid}/recover", async (
            Guid instanceId,
            RecoverWorkflowInstanceRequest request,
            WorkflowInstanceRecoveryService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.RecoverAsync(instanceId, actorUserId, request, token).ConfigureAwait(false),
                context);
        })
        .WithName("workflowRecoverInstance")
        .WithTags("WorkflowInstances")
        .Produces<WorkflowInstanceResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRecover));

        endpoints.MapPost("/api/v1/workflow/instances/{instanceId:guid}/reassign", async (
            Guid instanceId,
            ReassignWorkflowInstanceRequest request,
            WorkflowInstanceRecoveryService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.ReassignAsync(instanceId, actorUserId, request, token)
                    .ConfigureAwait(false),
                context);
        })
        .WithName("workflowReassignInstance")
        .WithTags("WorkflowInstances")
        .Produces<WorkflowInstanceResponse>()
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRecover));

        endpoints.MapGet("/api/v1/workflow/instances/{instanceId:guid}", async (
            Guid instanceId,
            WorkflowInstanceManagementService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.GetAsync(instanceId, actorUserId, token).ConfigureAwait(false),
                context);
        })
        .WithName("workflowGetInstance")
        .WithTags("WorkflowInstances")
        .Produces<WorkflowInstanceResponse>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRead));

        endpoints.MapGet("/api/v1/workflow/instances/{instanceId:guid}/execution-logs", async (
            Guid instanceId,
            WorkflowInstanceManagementService service,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId))
            {
                return Results.Unauthorized();
            }

            return mapper.Map(
                await service.ListExecutionLogsAsync(instanceId, actorUserId, token).ConfigureAwait(false),
                context);
        })
        .WithName("workflowListInstanceExecutionLogs")
        .WithTags("WorkflowInstances")
        .Produces<IReadOnlyList<WorkflowExecutionLogResponse>>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRead));

        endpoints.MapGet("/api/v1/workflow/instances/{instanceId:guid}/form-attachments/{fileId:guid}/content", async (
            Guid instanceId,
            Guid fileId,
            WorkflowFormAttachmentAccessService attachmentAccess,
            IApiResultMapper mapper,
            HttpContext context,
            CancellationToken token) =>
        {
            if (!TryGetActor(context, out var actorUserId)) return Results.Unauthorized();
            var scope = WorkflowManagementScope.Resolve(
                context.RequestServices.GetRequiredService<ICurrentTenant>());
            var result = await attachmentAccess
                .OpenInstanceAttachmentAsync(instanceId, fileId, actorUserId, scope.TenantScopeKey, token)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(Result<object?>.Failure(result.Error!), context);
            }

            var content = result.Value!;
            return Results.File(
                content.Content,
                content.ContentType,
                content.OriginalFileName,
                enableRangeProcessing: true);
        })
        .WithName("workflowDownloadInstanceFormAttachment")
        .WithTags("WorkflowInstances")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(WorkflowPermissions.InstancesRead));
    }

    /// <summary>从已认证主体读取稳定用户标识。</summary>
    /// <param name="context">当前 HTTP 上下文。</param>
    /// <param name="actorUserId">解析成功后的操作人标识。</param>
    /// <returns>主体包含有效用户标识时返回 <see langword="true"/>。</returns>
    private static bool TryGetActor(HttpContext context, out Guid actorUserId) =>
        Guid.TryParse(context.User.FindFirst("sub")?.Value, out actorUserId);
}
