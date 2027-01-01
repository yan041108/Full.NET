using System.Security.Claims;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Security;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

/// <summary>FluentValidation 规则；只校验输入形状，不访问数据库。</summary>
namespace Full.NET.Modules.Identity.Oidc;

internal sealed class IdentityOidcAccessSessionValidator(
    IQueryExecutor queryExecutor,
    IClock clock,
    ICurrentTenantContextWriter tenantContextWriter,
    IOptions<IdentityOidcOptions> oidcOptions,
    IOptions<IdentityOptions> identityOptions,
    HttpRequestAuthorityMemo? requestMemo = null)
{
    private readonly IdentityOidcOptions _oidcOptions = oidcOptions.Value;
    private readonly IdentityOptions _identityOptions = identityOptions.Value;
    private readonly IClock _clock = clock;
    private static readonly object OidcSessionMemoKeyPrefix = new();

    public async Task<bool> IsValidAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default,
        string? expectedAudience = null)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (!_oidcOptions.Enable
            || string.IsNullOrWhiteSpace(_oidcOptions.Issuer)
            || !TryReadOidcClaims(principal, out var userId, out var applicationSessionId, out var tokenUse))
        {
            return false;
        }

        var issuer = principal.FindFirstValue(JwtRegisteredClaimNames.Iss);
        if (!string.Equals(issuer, _oidcOptions.Issuer, StringComparison.Ordinal))
        {
            return false;
        }

        if (!IsAudienceValid(principal, expectedAudience ?? _identityOptions.Audience))
        {
            return false;
        }

        if (!string.Equals(tokenUse, IdentityOidcPrincipalFactory.TokenUseAccess, StringComparison.Ordinal))
        {
            return false;
        }

        var memoKey = (OidcSessionMemoKeyPrefix, applicationSessionId, expectedAudience ?? _identityOptions.Audience);
        if (requestMemo?.TryGetValue(memoKey, out bool cached) == true)
        {
            return cached;
        }

        // 权威表为 HostOnly，但工具执行期间也会复验会话；查询后必须恢复调用者的可信上下文。
        var wasHost = tenantContextWriter.IsHost;
        var previousTenant = tenantContextWriter.Id is Guid tenantId
            ? new TenantContext(tenantId, tenantContextWriter.Identifier!, tenantContextWriter.Name!)
            : null;
        tenantContextWriter.SetHost();
        IdentityOidcApplicationSessionValidationRecord? record;
        try
        {
            record = await queryExecutor.QuerySingleOrDefaultAsync<IdentityOidcApplicationSessionValidationRecord>(
                    IdentityOidcSessionSql.FindApplicationSessionValidationById,
                    IdentitySqlParameters.Create(("ApplicationSessionId", applicationSessionId)),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        // OIDC 与普通 JWT 共用可重试容量语义；拒绝本次授权，finally 仍恢复可信租户上下文。
        catch (ServiceCapacityExceededException)
        {
            throw;
        }
        catch (Exception)
        {
            // 无权威结果时中止请求，保留 finally 中的租户上下文恢复。
            throw new ServiceDependencyUnavailableException();
        }
        finally
        {
            if (previousTenant is not null)
            {
                tenantContextWriter.SetTenant(previousTenant);
            }
            else if (wasHost)
            {
                tenantContextWriter.SetHost();
            }
            else
            {
                tenantContextWriter.Clear();
            }
        }

        if (!IsActive(record, userId, _clock.UtcNow))
        {
            requestMemo?.SetValue(memoKey, false);
            return false;
        }

        var actorScope = principal.FindFirstValue(IdentityClaimTypes.ActorScope) ?? string.Empty;
        var effectiveScope = principal.FindFirstValue(IdentityClaimTypes.Scope) ?? string.Empty;
        if (!string.Equals(actorScope, record!.ActorScope, StringComparison.Ordinal)
            || !string.Equals(effectiveScope, record.EffectiveScope, StringComparison.Ordinal))
        {
            requestMemo?.SetValue(memoKey, false);
            return false;
        }

        var tenantClaim = principal.FindFirstValue(IdentityClaimTypes.TenantId);
        var accepted = record.ActiveTenantId.HasValue
            ? Guid.TryParse(tenantClaim, out var tokenTenantId)
                && tokenTenantId == record.ActiveTenantId.Value
            : string.IsNullOrEmpty(tenantClaim);
        requestMemo?.SetValue(memoKey, accepted);
        return accepted;
    }

    private static bool IsAudienceValid(ClaimsPrincipal principal, string expectedAudience)
    {
        var audiences = principal.FindAll(JwtRegisteredClaimNames.Aud)
            .Select(claim => claim.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToArray();
        if (audiences.Length == 0)
        {
            var legacyAudience = principal.FindFirstValue(JwtRegisteredClaimNames.Aud);
            if (!string.IsNullOrWhiteSpace(legacyAudience))
            {
                audiences = [legacyAudience];
            }
        }

        return audiences.Any(audience =>
            string.Equals(audience, expectedAudience, StringComparison.Ordinal));
    }

    private static bool TryReadOidcClaims(
        ClaimsPrincipal principal,
        out Guid userId,
        out Guid applicationSessionId,
        out string tokenUse)
    {
        userId = Guid.Empty;
        applicationSessionId = Guid.Empty;
        tokenUse = principal.FindFirstValue(FullNetIdentityClaimTypes.TokenUse) ?? string.Empty;
        return Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId)
            && Guid.TryParse(
                principal.FindFirstValue(FullNetIdentityClaimTypes.ApplicationSessionId),
                out applicationSessionId);
    }

    private bool IsActive(
        IdentityOidcApplicationSessionValidationRecord? record,
        Guid userId,
        DateTimeOffset now) =>
        record is not null
        && record.UserId == userId
        && record.IsActive
        && !record.ApplicationRevokedAtUtc.HasValue
        && record.ApplicationExpiresAtUtc > now
        && !record.CenterRevokedAtUtc.HasValue
        && record.CenterExpiresAtUtc > now
        && !(record.LockoutEndUtc > now)
        && string.Equals(record.CenterSecurityStamp, record.UserSecurityStamp, StringComparison.Ordinal)
        && !PasswordChangeRequirementEvaluator.IsRequired(
            record.MustChangePassword,
            record.PasswordChangedAtUtc,
            now,
            _identityOptions.PasswordExpirationDays);
}
