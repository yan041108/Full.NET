using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenants;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantLifecycle;

/// <summary>注册 Host 租户生命周期入口，分别校验读取、暂停、恢复和关闭权限。</summary>
internal static class Endpoint
{
    /// <summary>映射以目标租户标识定位的生命周期路由。</summary>
    /// <param name="endpoints">承载租户治理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenancy/tenants")
            .WithTags("TenancyTenantLifecycle");

        group.MapGet("/{tenantId:guid}/lifecycle", async (Guid tenantId, HostTenantQueryService queries,
            IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
            mapper.Map(await queries.GetByIdAsync(tenantId, token).ConfigureAwait(false), context))
            .WithName("tenancyGetTenantLifecycle")
            .Produces<TenantSummary>()
            .RequireAuthorization(FullNetPermissionPolicies.For(TenancyTenantLifecyclePermissions.Read));

        group.MapPost("/{tenantId:guid}/suspend", async (
            Guid tenantId,
            SuspendTenantRequest request,
            TenantLifecycleManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.SuspendAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancySuspendTenant")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantLifecyclePermissions.Suspend));

        group.MapPost("/{tenantId:guid}/reactivate", async (
            Guid tenantId,
            ReactivateTenantRequest request,
            TenantLifecycleManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ReactivateAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyReactivateTenant")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantLifecyclePermissions.Reactivate));

        group.MapPost("/{tenantId:guid}/close", async (
            Guid tenantId,
            CloseTenantRequest request,
            TenantLifecycleManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CloseAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyCloseTenant")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantLifecyclePermissions.Close));

    }
}
