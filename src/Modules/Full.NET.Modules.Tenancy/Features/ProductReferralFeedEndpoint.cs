using System.Text.Json;
using System.Text.Json.Serialization;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Full.NET.Modules.Tenancy.Features;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ProductReferralBatch))]
[JsonSerializable(typeof(ProductReferralAccepted))]
internal sealed partial class ProductReferralFeedJson : JsonSerializerContext;

internal static class ProductReferralFeedEndpoint
{
    private const string SignatureScheme = "FullNET.Signature";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/tenancy/products/{productCode}/referral-fact-batches", AppendAsync)
            .WithTags("ProductReferralFeed").WithName("tenancyAppendProductReferralFactBatch")
            .WithMetadata(new RequestSizeLimitAttribute(64 * 1024))
            .Produces<ProductReferralAccepted>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(409)
            .RequireAuthorization(new AuthorizeAttribute
            {
                AuthenticationSchemes = SignatureScheme,
                Policy = FullNetPermissionPolicies.For(ProductReferralFeed.AppendPermission),
            });
    }

    private static async Task<IResult> AppendAsync(string productCode, ProductReferralBatch input, HttpContext http, ProductReferralFeed feed,
        ICurrentApiKeyAuthorization credentials, ICurrentTenant tenant, ICurrentTenantContextWriter current,
        IActiveTenantContextResolver tenants, IApiResultMapper mapper, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        IResult Denied() => mapper.Map(Result<ProductReferralAccepted>.Failure(new(
            "tenancy.product_referral_feed.denied", "Signed product referral producer required.", ErrorType.Forbidden)), http);
        if (http.User.Identity is not { IsAuthenticated: true, AuthenticationType: SignatureScheme }
            || !Guid.TryParse(http.User.FindFirst(FullNetIdentityClaimTypes.ApiKeyId)?.Value, out var key)
            || await credentials.AuthorizeAsync([ProductReferralFeed.AppendPermission], token).ConfigureAwait(false) is null)
            return Denied();

        if (!tenant.IsHost)
            return mapper.Map(await feed.AppendAsync(productCode, key, input, token).ConfigureAwait(false), http);
        if (feed.ResolveHostPublisher(productCode, input.AdmissionVersion, key) is not { } owner
            || await tenants.ResolveActiveByIdAsync(owner, token).ConfigureAwait(false) is not { } target || target.Id != owner)
            return Denied();

        // Host 发布者只能进入部署绑定的活动租户。签名认证与精确权限已在 Host 权威上下文中确定。
        current.SetTenant(target);
        try
        {
            return mapper.Map(await feed.AppendAsync(productCode, key, input, token).ConfigureAwait(false), http);
        }
        finally
        {
            current.SetHost();
        }
    }
}
