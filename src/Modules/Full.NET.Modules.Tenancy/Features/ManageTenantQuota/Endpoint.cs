using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantQuota;

/// <summary>注册配额指标与用量诊断入口；诊断同时要求读取和用量基线对账权限。</summary>
internal static class Endpoint
{
    /// <summary>将指定租户的配额指标和用量操作映射到管理路由。</summary>
    /// <param name="endpoints">承载配额管理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/tenancy/tenants/{tenantId:guid}/quota/usage-diagnostic", async (
            Guid tenantId, string metricCode, TenantQuotaUsageDiagnosticService service, IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return mapper.Map(await service.GetAsync(tenantId, metricCode, token).ConfigureAwait(false), context);
        }).WithName("tenancyGetTenantQuotaUsageDiagnostic").WithTags("TenancyTenantQuota")
            .Produces<TenantQuotaUsageDiagnosticResponse>()
            .RequireAuthorization(FullNetPermissionPolicies.For(TenancyTenantQuotaPermissions.Read),
                FullNetPermissionPolicies.For(TenancyTenantQuotaPermissions.ReconcileUsageBaseline));
        endpoints.MapGet("/api/v1/tenancy/tenants/{tenantId:guid}/quota/usage", async (
            Guid tenantId, TenantQuotaUsageQueryService service, IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return mapper.Map(await service.GetAsync(tenantId, token).ConfigureAwait(false), context);
        }).WithName("tenancyGetTenantQuotaUsage").WithTags("TenancyTenantQuota")
            .Produces<TenantQuotaUsageSummaryResponse>(StatusCodes.Status200OK)
            .RequireAuthorization(FullNetPermissionPolicies.For(TenancyTenantQuotaPermissions.Read));

        var group = endpoints.MapGroup("/api/v1/tenancy/tenants/{tenantId:guid}/quota/metrics")
            .WithTags("TenancyTenantQuota");

        group.MapGet("/", async (
            Guid tenantId,
            TenantQuotaManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ListAsync(tenantId, cancellationToken).ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyListTenantQuotaMetrics")
        .Produces<IReadOnlyList<TenantQuotaMetricResponse>>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantQuotaPermissions.Read));

        group.MapPut("/", async (
            Guid tenantId,
            UpsertTenantQuotaMetricRequest request,
            TenantQuotaManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.UpsertAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyUpsertTenantQuotaMetric")
        .Produces<TenantQuotaMetricResponse>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantQuotaPermissions.Manage));
    }
}
