using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions;

/// <summary>注册租户订阅列表、详情、创建及取消入口，分别校验所需权限。</summary>
internal static class Endpoint
{
    /// <summary>将订阅管理操作映射到指定目标租户的路由。</summary>
    /// <param name="endpoints">承载订阅管理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenancy/tenants/{tenantId:guid}/subscriptions")
            .WithTags("TenancyTenantSubscriptions");

        group.MapGet("/", async (
            Guid tenantId, int? page, int? pageSize, string? status,
            TenantSubscriptionQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.ListAsync(tenantId, cancellationToken, page ?? 1, pageSize ?? 20, status).ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyListTenantSubscriptions")
        .Produces<PagedResult<TenantSubscriptionResponse>>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantSubscriptionPermissions.Read));

        group.MapGet("/{subscriptionId:guid}", async (Guid tenantId, Guid subscriptionId, TenantSubscriptionQueryService queries,
            IApiResultMapper mapper, HttpContext context, CancellationToken token) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return mapper.Map(await queries.GetAsync(tenantId, subscriptionId, token).ConfigureAwait(false), context);
        })
        .WithName("tenancyGetTenantSubscription")
        .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(TenancyTenantSubscriptionPermissions.Read));

        group.MapPost("/", async (
            Guid tenantId,
            CreateTenantSubscriptionRequest request,
            TenantSubscriptionManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CreateAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyCreateTenantSubscription")
        .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantSubscriptionPermissions.Create));

        group.MapPost("/{subscriptionId:guid}/cancel", async (
            Guid tenantId,
            Guid subscriptionId,
            CancelTenantSubscriptionRequest request,
            TenantSubscriptionManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.CancelAsync(
                    tenantId,
                    subscriptionId,
                    request,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyCancelTenantSubscription")
        .Produces<TenantSubscriptionResponse>(StatusCodes.Status200OK)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantSubscriptionPermissions.Cancel));
    }
}
