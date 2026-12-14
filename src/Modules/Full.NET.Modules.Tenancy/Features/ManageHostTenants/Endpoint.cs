using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features.ManageHostTenants;

/// <summary>注册 Host 租户目录、开通、身份初始化及成员查询等治理入口。</summary>
internal static class Endpoint
{
    /// <summary>按具体操作为 Host 租户管理路由绑定权限。</summary>
    /// <param name="endpoints">承载租户治理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenancy/tenants")
            .WithTags("TenancyHostTenants");

        group.MapGet("/", async (
            int? page,
            int? pageSize,
            string? identifier, string? name, string? domain, string? status,
            HostTenantQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.ListAsync(
                    page ?? 1,
                    pageSize ?? 20,
                    cancellationToken, new HostTenantListFilter(identifier, name, domain, status))
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyListHostTenants")
        .Produces<PagedResult<TenantSummary>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantManagementPermissions.HostTenantsRead));

        group.MapGet("/{tenantId:guid}", async (
            Guid tenantId,
            HostTenantQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.GetByIdAsync(tenantId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyGetHostTenant")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantManagementPermissions.HostTenantsRead));

        group.MapPost("/", async (
            ProvisionTenantRequest request,
            ITenantProvisioningService provisioning,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await provisioning.ProvisionAsync(request, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.Created(
                $"/api/v1/tenancy/tenants/{result.Value!.Id:D}",
                result.Value);
        })
        .WithName("tenancyCreateHostTenant")
        .Produces<TenantSummary>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantManagementPermissions.Create));

        group.MapPost("/{tenantId:guid}/initialize-identity", async (
            Guid tenantId, InitializeTenantIdentityRequest request, ITenantIdentityBootstrap bootstrap,
            ITenantProvisioningService provisioning,
            IApiResultMapper mapper, HttpContext http, CancellationToken token) =>
        {
            if (!await bootstrap.CanInitializeAsync(token).ConfigureAwait(false))
                return mapper.Map(Result<bool>.Failure(new Error("identity.tenant_bootstrap.forbidden",
                    "Only a platform super administrator can initialize tenant identities.", ErrorType.Forbidden)), http);
            var ready = await provisioning.ResumeIdentityAsync(tenantId, token).ConfigureAwait(false);
            return ready.IsSuccess
                ? mapper.Map(await bootstrap.InitializeAsync(tenantId, request, token).ConfigureAwait(false), http)
                : mapper.Map(ready, http);
        })
            .WithName("tenancyInitializeTenantIdentity")
            .Produces<TenantInitialMember[]>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireAuthorization(FullNetPermissionPolicies.For(TenantIdentityBootstrapPermissions.Initialize))
            .RequireRateLimiting("identity-tenant-owner-write");

        group.MapPut("/{tenantId:guid}", async (
            Guid tenantId,
            UpdateHostTenantRequest request,
            HostTenantManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.UpdateAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyUpdateHostTenant")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantManagementPermissions.Update));

        group.MapPost("/{tenantId:guid}/disable", async (
            Guid tenantId,
            HostTenantManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.DisableAsync(tenantId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyDisableHostTenant")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantManagementPermissions.Disable));

        group.MapPost("/{tenantId:guid}/enable", async (
            Guid tenantId,
            HostTenantManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.EnableAsync(tenantId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyEnableHostTenant")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantManagementPermissions.Enable));

        group.MapGet("/{tenantId:guid}/members", async (
            Guid tenantId,
            int? page,
            int? pageSize,
            HostTenantDirectoryQueryService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ListMembersAsync(
                    tenantId,
                    page ?? 1,
                    pageSize ?? 20,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyListHostTenantMembers")
        .Produces<HostTenantMembersPageResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            HostTenantDirectoryPermissions.ReadDirectory));

        group.MapGet("/{tenantId:guid}/administrators", async (
            Guid tenantId,
            int? page,
            int? pageSize,
            HostTenantDirectoryQueryService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.ListAdministratorsAsync(
                    tenantId,
                    page ?? 1,
                    pageSize ?? 20,
                    cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyListHostTenantAdministrators")
        .Produces<HostTenantAdministratorsPageResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            HostTenantDirectoryPermissions.ReadDirectory));

        group.MapPost("/{tenantId:guid}/package", async (
            Guid tenantId,
            AssignHostTenantPackageRequest request,
            HostTenantManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.AssignPackageAsync(tenantId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyAssignHostTenantPackage")
        .Produces<TenantSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantManagementPermissions.AssignPackage));

        Features.TenantBranding.Endpoint.MapHostTenantBranding(group);
    }
}
