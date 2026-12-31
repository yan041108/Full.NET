using System.Security.Claims;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Hosting.Security;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Full.NET.Modules.Identity.Security;

/// <summary>交互工具逐次重查身份与权限；不把已验证 JWT 的权限声明作为长期授权。</summary>
internal sealed class CurrentSessionAuthorization(
    IHttpContextAccessor http,
    AccessSessionValidator sessions,
    IPermissionSnapshotReader permissions,
    ICurrentTenant tenant,
    IActiveTenantContextResolver tenants,
    IdentityTenantResourceAccess access,
    IClock clock,
    IOptions<IdentityOidcOptions> oidcOptions,
    HttpRequestAuthorityMemo? requestMemo = null) : ICurrentSessionAuthorization
{
    private readonly IdentityOidcOptions _oidcOptions = oidcOptions.Value;

    /// <inheritdoc />
    public Task<AuthorizedSessionActor?> AuthorizeAsync(string permissionCode, CancellationToken cancellationToken = default) =>
        AuthorizeAllAsync([permissionCode], cancellationToken);

    /// <inheritdoc />
    public Task<AuthorizedSessionActor?> AuthorizeAllAsync(IReadOnlyCollection<string> permissionCodes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);
        // 在第一个等待前冻结集合，避免调用方在校验期间删除必需权限。
        var required = permissionCodes.ToArray();
        if (required.Length == 0 || required.Any(string.IsNullOrWhiteSpace))
            return Task.FromResult<AuthorizedSessionActor?>(null);
        // 业务读取、派发和输出之间可能发生撤权，不能沿用 HTTP 入口的权限快照。
        return requestMemo is null
            ? AuthorizeCoreAsync(required, cancellationToken)
            : requestMemo.ReadFreshAsync(() => AuthorizeCoreAsync(required, cancellationToken));
    }

    private async Task<AuthorizedSessionActor?> AuthorizeCoreAsync(string[] required, CancellationToken cancellationToken)
    {
        var principal = http.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true
            || principal.HasClaim(claim => claim.Type == FullNetIdentityClaimTypes.ApiKeyId)
            || principal.FindFirstValue(FullNetIdentityClaimTypes.PasswordChangeRequired) == "true"
            || !long.TryParse(principal.FindFirstValue("exp"), out var expires)
            || expires <= clock.UtcNow.ToUnixTimeSeconds()
            || !await sessions.IsValidAsync(principal, cancellationToken,
                http.HttpContext?.Items[FullNetJwtBearerEvents.McpAudienceKey] as string).ConfigureAwait(false)) return null;
        if (!Guid.TryParse(principal.FindFirstValue(FullNetIdentityClaimTypes.Subject), out var userId)
            || !IdentityAccessSessionIdReader.TryRead(principal, _oidcOptions, out var sessionId)) return null;
        var tenantClaim = principal.FindFirstValue(FullNetIdentityClaimTypes.TenantId);
        Guid? tenantId = Guid.TryParse(tenantClaim, out var parsed) ? parsed : null;
        if (tenantId != tenant.Id || (tenantId is null && !tenant.IsHost)) return null;
        if (tenantId is { } id && await tenants.ResolveActiveByIdAsync(id, cancellationToken).ConfigureAwait(false) is null) return null;
        if (!await access.IsAllowedAsync(principal, required, cancellationToken).ConfigureAwait(false)) return null;
        var snapshot = await permissions.ReadAsync(userId,
            principal.FindFirstValue(FullNetIdentityClaimTypes.ActorScope)!, tenantId, cancellationToken).ConfigureAwait(false);
        // 权威会话和权限读取可能等待到 JWT 到期，交付授权前必须再次检查原令牌时间。
        if (expires <= clock.UtcNow.ToUnixTimeSeconds()) return null;
        return required.All(code => snapshot.Permissions.Contains(code, StringComparer.Ordinal))
            ? new(userId, tenantId, sessionId) : null;
    }

}
