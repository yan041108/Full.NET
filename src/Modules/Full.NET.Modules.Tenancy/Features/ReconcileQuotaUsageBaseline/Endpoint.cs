using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features.ReconcileQuotaUsageBaseline;

/// <summary>注册配额用量基线的 Host 对账入口，试运行和写入均要求用量基线对账权限。</summary>
internal static class Endpoint
{
    /// <summary>映射按租户分页执行的基线对账命令。</summary>
    /// <param name="endpoints">承载配额治理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(
                "/api/v1/tenancy/quota/usage-baseline",
                async (
                    ReconcileTenantQuotaUsageBaselineRequest request,
                    TenantQuotaUsageBaselineService service,
                    IApiResultMapper mapper,
                    HttpContext httpContext,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ReconcileAsync(request, cancellationToken)
                        .ConfigureAwait(false);
                    return mapper.Map(result, httpContext);
                })
            .WithTags("TenancyTenantQuota")
            .WithName("tenancyReconcileQuotaUsageBaseline")
            .Produces<ReconcileTenantQuotaUsageBaselineResponse>(StatusCodes.Status200OK)
            .RequireAuthorization(FullNetPermissionPolicies.For(
                TenancyTenantQuotaPermissions.ReconcileUsageBaseline));
    }
}
