using Full.NET.Hosting.Api;
using Full.NET.Modules.Document.Contracts;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Document.Features.UpdateHostDocumentVersionRetention;

/// <summary>注册 Host 版本保留设置更新入口，要求文档更新权限。</summary>
internal static class Endpoint
{
    /// <summary>映射支持并发版本检查的保留设置更新路由。</summary>
    /// <param name="endpoints">承载文档设置路由的端点构建器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPut(
                "/api/v1/document/host/version-retention",
                async (
                    UpdateHostDocumentVersionRetentionRequest request,
                    DocumentVersionRetentionSettingService service,
                    IApiResultMapper mapper,
                    HttpContext httpContext,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.UpdateAsync(request, cancellationToken)
                        .ConfigureAwait(false);
                    return mapper.Map(result, httpContext);
                })
            .WithName("documentHostUpdateVersionRetentionSettings")
            .WithTags("DocumentHostSettings")
            .Accepts<UpdateHostDocumentVersionRetentionRequest>("application/json")
            .Produces<HostDocumentVersionRetentionSettingsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(FullNetPermissionPolicies.For(HostDocumentPermissions.Update));
    }
}
