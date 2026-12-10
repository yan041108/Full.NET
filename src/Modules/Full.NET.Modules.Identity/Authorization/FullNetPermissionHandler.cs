using Full.NET.Modules.Identity.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Full.NET.Modules.Identity.Authorization;

/// <summary>
/// 权限码授权 Handler。调用 PermissionClaimEvaluator.HasPermission 统一判断当前主体
/// 是否持有目标权限；超级管理员通过 Claim 动态投影获得全部在作用域内的权限，
/// 而非在令牌中膨胀式地列出权限码。统一账号进入租户业务还须实时核对成员或平台准入。
/// </summary>
internal sealed class FullNetPermissionHandler(PermissionClaimEvaluator evaluator, IdentityTenantResourceAccess access,
    IHttpContextAccessor http, IPermissionSnapshotReader snapshots)
    : AuthorizationHandler<FullNetPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        FullNetPermissionRequirement requirement)
    {
        var cancellationToken = (context.Resource as HttpContext ?? http.HttpContext)?.RequestAborted ?? default;
        if (evaluator.HasPermission(context.User, requirement.PermissionCode)
            && await access.IsAllowedAsync(context.User, [requirement.PermissionCode], cancellationToken).ConfigureAwait(false)
            && await IsCurrentTenantGrantAsync(context.User, requirement.PermissionCode, cancellationToken).ConfigureAwait(false))
        {
            context.Succeed(requirement);
        }

    }

    private async Task<bool> IsCurrentTenantGrantAsync(System.Security.Claims.ClaimsPrincipal principal, string permission,
        CancellationToken cancellationToken)
    {
        // 职责调整立即收回默认业务权限，避免旧会话仍可执行管理员动作。本人退出回执保留原语义。
        if (!TenantDefaultRoles.ContainsPermission(permission) || permission == Contracts.IdentityTenantMembershipPermissions.LeaveSelf
            || PermissionClaimEvaluator.IsSuperAdministrator(principal)
            || principal.FindFirst(IdentityClaimTypes.ActorScope)?.Value != "host"
            || !Guid.TryParse(principal.FindFirst(IdentityClaimTypes.TenantId)?.Value, out var tenantId))
            return true;

        if (!Guid.TryParse(principal.FindFirst(Contracts.FullNetIdentityClaimTypes.Subject)?.Value, out var userId))
            return false;
        var grants = await snapshots.ReadAsync(userId, "host", tenantId, cancellationToken).ConfigureAwait(false);
        return grants.Permissions.Contains(permission, StringComparer.Ordinal);
    }
}
