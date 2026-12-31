using System.Security.Claims;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Api;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Security;
using Full.NET.Modules.Identity.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Full.NET.Modules.Identity.Features.GetCurrentUser;

internal static class Endpoint
{
    /// <summary>映射当前登录用户资料与授权快照查询端点。</summary>
    /// <param name="endpoints">应用端点路由生成器。</param>
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/me", async (
            ClaimsPrincipal principal,
            IQueryExecutor queryExecutor,
            AccessSessionValidator sessionValidator,
            PermissionClaimEvaluator permissionClaimEvaluator,
            IApiResultMapper mapper,
            IClock clock,
            IOptions<IdentityOptions> options,
            IOptions<IdentityOidcOptions> oidcOptions,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (!Guid.TryParse(
                    principal.FindFirstValue(JwtRegisteredClaimNames.Sub),
                    out var userId)
                || !IdentityAccessSessionIdReader.TryRead(
                    principal,
                    oidcOptions.Value,
                    out var sessionId))
            {
                return mapper.Map(Unauthorized(), httpContext);
            }

            var actorScope = principal.FindFirstValue(IdentityClaimTypes.ActorScope)
                ?? string.Empty;
            if (string.IsNullOrWhiteSpace(actorScope))
            {
                return mapper.Map(Unauthorized(), httpContext);
            }

            var profile = sessionValidator.GetValidatedProfile(userId, sessionId, actorScope);
            if (profile is null)
            {
                // OIDC 和其他未投影资料的认证路径继续按已验证身份读取资料。
                var profileParameters = new Dictionary<string, object?>(2, StringComparer.Ordinal)
                {
                    ["UserId"] = userId,
                    ["ScopeKey"] = actorScope,
                };
                profile = await queryExecutor
                    .QuerySingleOrDefaultAsync<IdentityProfileRecord>(
                        IdentitySql.FindProfileByIdentity,
                        profileParameters,
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            if (profile is not { IsActive: true })
            {
                return mapper.Map(Unauthorized(), httpContext);
            }

            var tenantId = Guid.TryParse(
                principal.FindFirstValue(IdentityClaimTypes.TenantId),
                out var parsedTenantId)
                ? parsedTenantId
                : (Guid?)null;
            var scope = principal.FindFirstValue(IdentityClaimTypes.Scope) ?? string.Empty;
            var identityOptions = options.Value;
            var passwordChangeRequired = PasswordChangeRequirementEvaluator.IsRequired(
                profile.MustChangePassword,
                profile.PasswordChangedAtUtc,
                clock.UtcNow,
                identityOptions.PasswordExpirationDays);
            var isSuperAdministrator = !passwordChangeRequired
                && PermissionClaimEvaluator.IsSuperAdministrator(principal);
            var permissions = passwordChangeRequired
                ? Array.Empty<string>()
                : permissionClaimEvaluator.ResolvePermissions(principal);
            var response = new CurrentUserResponse(
                userId,
                profile.Username,
                profile.DisplayName,
                tenantId,
                actorScope,
                scope,
                isSuperAdministrator,
                permissions,
                sessionId,
                profile.PreferredLocale,
                profile.ProfileVersion,
                passwordChangeRequired);
            return mapper.Map(Result<CurrentUserResponse>.Success(response), httpContext);
        })
        .WithName("identityGetCurrentUser")
        .WithMetadata(new CurrentUserProfileMetadata())
        .WithTags("IdentityMe")
        .Produces<CurrentUserResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .RequireAuthorization();
    }

    private static Result<CurrentUserResponse> Unauthorized() =>
        Result<CurrentUserResponse>.Failure(new Error(
            Code: IdentityErrorCodes.SessionNotActive,
            Message: "The current session is no longer active.",
            Type: ErrorType.Unauthorized));
}

/// <summary>允许认证阶段为当前用户端点一并读取资料。</summary>
internal sealed class CurrentUserProfileMetadata;
