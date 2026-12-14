using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features.ReconcileQuotaReservationMetricIds;

/// <summary>注册历史预留指标标识的 Host 对账入口，试运行和写入均要求指标对账权限。</summary>
internal static class Endpoint
{
    /// <summary>映射历史预留对账命令。</summary>
    /// <param name="endpoints">承载配额治理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                "/api/v1/tenancy/quota/reservations/reconcile-metric-ids",
                async (
                    ReconcileTenantQuotaMetricIdsRequest request,
                    TenantQuotaMetricIdReconciliationService service,
                    IApiResultMapper mapper,
                    HttpContext httpContext,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ReconcileAsync(request, cancellationToken)
                        .ConfigureAwait(false);
                    return mapper.Map(result, httpContext);
                })
            .WithTags("TenancyTenantQuota")
            .WithName("tenancyReconcileQuotaReservationMetricIds")
            .Produces<ReconcileTenantQuotaMetricIdsResponse>(StatusCodes.Status200OK)
            .RequireAuthorization(FullNetPermissionPolicies.For(
                TenancyTenantQuotaPermissions.ReconcileMetricIds));
    }
}
