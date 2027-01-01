using System.Security.Claims;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Security;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Oidc;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Full.NET.Modules.Identity.Security;

/// <summary>
/// 依据数据库中的会话与账号状态校验已签名的访问令牌，保证撤销、轮换和上下文切换立即生效。
/// </summary>
internal sealed class AccessSessionValidator(
    IQueryExecutor queryExecutor,
    IClock clock,
    IdentityOidcAccessSessionValidator oidcSessionValidator,
    IOptions<IdentityOidcOptions> oidcOptions,
    HttpRequestAuthorityMemo? requestMemo = null)
{
    private readonly IdentityOidcOptions _oidcOptions = oidcOptions.Value;
    private static readonly object SessionMemoKeyPrefix = new();
    private static readonly object ProfileMemoKeyPrefix = new();

    /// <summary>读取当前请求中与已校验身份关联的资料。未投影资料时由调用方回源。</summary>
    public IdentityProfileRecord? GetValidatedProfile(Guid userId, Guid sessionId, string actorScope) =>
        requestMemo?.TryGetValue((ProfileMemoKeyPrefix, userId, sessionId, actorScope), out IdentityProfileRecord profile) == true
            ? profile
            : null;

    /// <summary>在敏感写入边界重新读取权威会话，避免同一请求的快照掩盖撤销或到期。</summary>
    internal Task<bool> IsValidFreshAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) =>
        requestMemo is null
            ? IsValidAsync(principal, cancellationToken)
            : requestMemo.ReadFreshAsync(() => IsValidAsync(principal, cancellationToken));

    public async Task<bool> IsValidAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default,
        string? expectedOidcAudience = null,
        bool includeProfile = false)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var issuer = principal.FindFirstValue(JwtRegisteredClaimNames.Iss);
        if (_oidcOptions.Enable
            && !string.IsNullOrWhiteSpace(_oidcOptions.Issuer)
            && string.Equals(issuer, _oidcOptions.Issuer, StringComparison.Ordinal))
        {
            return await oidcSessionValidator.IsValidAsync(principal, cancellationToken, expectedOidcAudience)
                .ConfigureAwait(false);
        }

        // 专用资源方案只信任 OIDC，不接受普通 Identity 令牌。
        if (expectedOidcAudience is not null) return false;

        if (!TryReadRequiredClaims(
                principal,
                out var userId,
                out var sessionId,
                out var securityStamp,
                out var actorScope,
                out var effectiveScope))
        {
            return false;
        }

        // 同一 HTTP 请求内 JWT 校验与后续会话授权会重复读取同一会话；只复用本请求已完成的权威结果。
        var memoKey = (SessionMemoKeyPrefix, sessionId, securityStamp, actorScope, effectiveScope);
        if (requestMemo?.TryGetValue(memoKey, out bool cached) == true)
        {
            return cached;
        }

        IReadOnlyDictionary<string, object?> parameters =
            new Dictionary<string, object?>
            {
                ["SessionId"] = sessionId,
            };
        AccessSessionValidationRecord? record;
        try
        {
            record = includeProfile
                ? await queryExecutor.QuerySingleOrDefaultAsync<CurrentUserAccessSessionRecord>(
                    IdentitySql.FindCurrentUserAccessSessionById,
                    parameters,
                    cancellationToken)
                    .ConfigureAwait(false)
                : await queryExecutor.QuerySingleOrDefaultAsync<AccessSessionValidationRecord>(
                    IdentitySql.FindAccessSessionValidationById,
                    parameters,
                    cancellationToken)
                    .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        // 普通 JWT 与独立授权都必须保留容量拒绝，交由宿主返回可重试的 503；不得伪装成令牌失效。
        catch (ServiceCapacityExceededException)
        {
            throw;
        }
        catch (Exception)
        {
            // 权威读取失败必须中止请求。仅在确认会话失效后才允许客户端触发刷新。
            throw new ServiceDependencyUnavailableException();
        }

        if (!IsActive(record, userId, securityStamp))
        {
            requestMemo?.SetValue(memoKey, false);
            return false;
        }

        var effectiveTenantId = record!.ActiveTenantId ?? record.TenantId;
        var expectedScope = effectiveTenantId.HasValue
            ? $"tenant:{effectiveTenantId.Value:N}"
            : record.ScopeKey;
        if (!string.Equals(actorScope, record.ScopeKey, StringComparison.Ordinal)
            || !string.Equals(effectiveScope, expectedScope, StringComparison.Ordinal))
        {
            requestMemo?.SetValue(memoKey, false);
            return false;
        }

        var tenantClaim = principal.FindFirstValue(IdentityClaimTypes.TenantId);
        var accepted = effectiveTenantId.HasValue
            ? Guid.TryParse(tenantClaim, out var tokenTenantId)
                && tokenTenantId == effectiveTenantId.Value
            : string.IsNullOrEmpty(tenantClaim);
        requestMemo?.SetValue(memoKey, accepted);
        if (accepted && record is CurrentUserAccessSessionRecord withProfile)
        {
            // 只有完整性与作用域校验通过后才共享资料，且下一次请求仍从数据库校验。
            requestMemo?.SetValue((ProfileMemoKeyPrefix, userId, sessionId, actorScope), withProfile.ToProfile());
        }
        return accepted;
    }

    private bool IsActive(
        AccessSessionValidationRecord? record,
        Guid userId,
        string securityStamp) =>
        record is not null
        && record.UserId == userId
        && record.IsActive
        && record.ExpiresAtUtc > clock.UtcNow
        && !record.ConsumedAtUtc.HasValue
        && !record.RevokedAtUtc.HasValue
        && !(record.LockoutEndUtc > clock.UtcNow)
        && string.Equals(
            record.SecurityStamp,
            securityStamp,
            StringComparison.Ordinal);

    private static bool TryReadRequiredClaims(
        ClaimsPrincipal principal,
        out Guid userId,
        out Guid sessionId,
        out string securityStamp,
        out string actorScope,
        out string effectiveScope)
    {
        userId = Guid.Empty;
        sessionId = Guid.Empty;
        securityStamp = principal.FindFirstValue(IdentityClaimTypes.SecurityStamp)
            ?? string.Empty;
        actorScope = principal.FindFirstValue(IdentityClaimTypes.ActorScope)
            ?? string.Empty;
        effectiveScope = principal.FindFirstValue(IdentityClaimTypes.Scope)
            ?? string.Empty;
        return Guid.TryParse(
                principal.FindFirstValue(JwtRegisteredClaimNames.Sub),
                out userId)
            && Guid.TryParse(
                principal.FindFirstValue(IdentityClaimTypes.SessionId),
                out sessionId)
            && !string.IsNullOrWhiteSpace(securityStamp)
            && !string.IsNullOrWhiteSpace(actorScope)
            && !string.IsNullOrWhiteSpace(effectiveScope);
    }
}
