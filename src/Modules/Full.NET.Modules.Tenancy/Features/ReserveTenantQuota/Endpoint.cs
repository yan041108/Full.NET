using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features.ReserveTenantQuota;

/// <summary>注册按目标租户执行的配额预留、确认和释放入口，三者均要求配额预留权限。</summary>
internal static class Endpoint
{
    /// <summary>将配额状态写入命令映射到租户管理路由。</summary>
    /// <param name="endpoints">承载配额管理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenancy/tenants/{tenantId:guid}/quota")
            .WithTags("TenancyTenantQuota");

        group.MapPost("/reserve", async (
            Guid tenantId,
            ReserveTenantQuotaRequest request,
            TenantQuotaReservationService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ReserveAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyReserveTenantQuota")
        .Produces<ReserveTenantQuotaResponse>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantQuotaPermissions.Reserve));

        group.MapPost("/confirm", async (
            Guid tenantId,
            ConfirmTenantQuotaRequest request,
            TenantQuotaReservationService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ConfirmAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyConfirmTenantQuota")
        .Produces<TenantQuotaMetricResponse>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantQuotaPermissions.Reserve));

        group.MapPost("/release", async (
            Guid tenantId,
            ReleaseTenantQuotaRequest request,
            TenantQuotaReservationService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ReleaseAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyReleaseTenantQuota")
        .Produces<TenantQuotaMetricResponse>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantQuotaPermissions.Reserve));
    }
}
