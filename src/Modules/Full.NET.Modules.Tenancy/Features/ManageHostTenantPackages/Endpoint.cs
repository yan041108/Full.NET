using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Full.NET.Modules.Tenancy.Features.ManageHostTenantPackages;

/// <summary>注册 Host 套餐目录的读取、创建、更新和停用入口。</summary>
internal static class Endpoint
{
    /// <summary>映射套餐管理路由，并为各操作绑定相应权限。</summary>
    /// <param name="endpoints">承载套餐管理路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenancy/tenant-packages")
            .WithTags("TenancyHostTenantPackages");

        group.MapGet("/", async (
            int? page,
            int? pageSize,
            string? code, string? name, string? status,
            HostTenantPackageQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.ListAsync(
                    page ?? 1,
                    pageSize ?? 20,
                    cancellationToken, new HostTenantPackageListFilter(code, name, status))
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyListHostTenantPackages")
        .Produces<PagedResult<TenantPackageSummary>>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantPackagePermissions.Read));

        group.MapGet("/{packageId:guid}", async (
            Guid packageId,
            HostTenantPackageQueryService queries,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await queries.GetByIdAsync(packageId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyGetHostTenantPackage")
        .Produces<TenantPackageSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantPackagePermissions.Read));

        group.MapPost("/", async (
            CreateHostTenantPackageRequest request,
            HostTenantPackageManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetActor(httpContext, out var actorId)) return Unauthorized(mapper, httpContext);
            var result = await service.CreateAsync(actorId, request, cancellationToken)
                .ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return mapper.Map(result, httpContext);
            }

            return Results.Created(
                $"/api/v1/tenancy/tenant-packages/{result.Value!.Id:D}",
                result.Value);
        })
        .WithName("tenancyCreateHostTenantPackage")
        .Produces<TenantPackageSummary>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantPackagePermissions.Create));

        group.MapPut("/{packageId:guid}", async (
            Guid packageId,
            UpdateHostTenantPackageRequest request,
            HostTenantPackageManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!TryGetActor(httpContext, out var actorId)) return Unauthorized(mapper, httpContext);
            var result = await service.UpdateAsync(actorId, packageId, request, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyUpdateHostTenantPackage")
        .Produces<TenantPackageSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantPackagePermissions.Update));

        group.MapPost("/{packageId:guid}/disable", async (
            Guid packageId,
            HostTenantPackageManagementService service,
            IApiResultMapper mapper,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var result = await service.DisableAsync(packageId, cancellationToken)
                .ConfigureAwait(false);
            return mapper.Map(result, httpContext);
        })
        .WithName("tenancyDisableHostTenantPackage")
        .Produces<TenantPackageSummary>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .RequireAuthorization(FullNetPermissionPolicies.For(
            TenancyTenantPackagePermissions.Disable));
    }

    private static bool TryGetActor(HttpContext context, out Guid actorId)
    {
        actorId = Guid.Empty;
        var subjects = context.User.FindAll(JwtRegisteredClaimNames.Sub).ToArray();
        return subjects.Length == 1 && Guid.TryParse(subjects[0].Value, out actorId) && actorId != Guid.Empty;
    }

    private static IResult Unauthorized(IApiResultMapper mapper, HttpContext context) =>
        mapper.Map(Result<TenantPackageSummary>.Failure(new Error(IdentityErrorCodes.SessionNotActive,
            "The current session is no longer active.", ErrorType.Unauthorized)), context);
}
