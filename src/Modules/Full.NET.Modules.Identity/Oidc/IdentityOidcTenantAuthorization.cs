using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Security;

namespace Full.NET.Modules.Identity.Oidc;

/// <summary>在应用会话发行事务内重新验证租户访问范围和中心会话。调用方持锁至发行提交。</summary>
internal sealed class IdentityOidcTenantAuthorization(
    IQueryExecutor queryExecutor, IClock clock, IdentityOptions identityOptions, DatabaseProvider provider)
{
    private static readonly SqlStatement LockMembershipSqlServer = new("identity.oidc.lock_tenant_membership.sql_server", """
        SELECT 1 FROM fn_identity_tenant_member AS membership WITH (UPDLOCK, HOLDLOCK)
        INNER JOIN fn_identity_user AS actor WITH (UPDLOCK, HOLDLOCK) ON actor.Id = membership.UserId
        WHERE membership.UserId = @UserId AND membership.TenantId = @TenantId AND membership.Status = 'Active'
          AND actor.IsActive = 1 AND actor.ScopeKey = 'host' AND actor.TenantId IS NULL
        """, SqlDataScope.HostOnly);
    private static readonly SqlStatement LockMembershipMySql = new("identity.oidc.lock_tenant_membership.mysql", """
        SELECT 1 FROM fn_identity_tenant_member AS membership
        INNER JOIN fn_identity_user AS actor ON actor.Id = membership.UserId
        WHERE membership.UserId = @UserId AND membership.TenantId = @TenantId AND membership.Status = 'Active'
          AND actor.IsActive = 1 AND actor.ScopeKey = 'host' AND actor.TenantId IS NULL FOR UPDATE
        """, SqlDataScope.HostOnly);
    private static readonly SqlStatement LockHostAuthorizationSqlServer = new(
        "identity.oidc.lock_host_authorization.sql_server",
        """
        SELECT permission.PermissionCode, roleObject.IsSuperAdministrator,
               identityUser.ScopeKey AS AccountScopeKey, identityUser.TenantId AS AccountTenantId, identityUser.AccountType
        FROM fn_identity_user_role AS userRole WITH (UPDLOCK, HOLDLOCK)
        INNER JOIN fn_identity_role AS roleObject WITH (UPDLOCK, HOLDLOCK) ON roleObject.Id = userRole.RoleId
        INNER JOIN fn_identity_user AS identityUser WITH (UPDLOCK, HOLDLOCK) ON identityUser.Id = userRole.UserId
        LEFT JOIN fn_identity_role_permission AS permission WITH (UPDLOCK, HOLDLOCK) ON permission.RoleId = roleObject.Id
        WHERE userRole.UserId = @UserId AND identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL AND identityUser.IsActive = 1 AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL AND roleObject.IsActive = 1
        ORDER BY roleObject.Id, permission.PermissionCode
        """, SqlDataScope.HostOnly);
    private static readonly SqlStatement LockHostAuthorizationMySql = new(
        "identity.oidc.lock_host_authorization.mysql",
        """
        SELECT permission.PermissionCode, roleObject.IsSuperAdministrator,
               identityUser.ScopeKey AS AccountScopeKey, identityUser.TenantId AS AccountTenantId, identityUser.AccountType
        FROM fn_identity_user_role AS userRole
        INNER JOIN fn_identity_role AS roleObject ON roleObject.Id = userRole.RoleId
        INNER JOIN fn_identity_user AS identityUser ON identityUser.Id = userRole.UserId
        LEFT JOIN fn_identity_role_permission AS permission ON permission.RoleId = roleObject.Id
        WHERE userRole.UserId = @UserId AND identityUser.ScopeKey = 'host'
          AND identityUser.TenantId IS NULL AND identityUser.IsActive = 1 AND roleObject.ScopeKey = 'host'
          AND roleObject.TenantId IS NULL AND roleObject.IsActive = 1
        ORDER BY roleObject.Id, permission.PermissionCode FOR UPDATE
        """, SqlDataScope.HostOnly);
    private static readonly SqlStatement LockCenterSessionSqlServer = new(
        "identity.oidc.lock_center.sql_server",
        "SELECT Id, UserId, SecurityStamp, CreatedAtUtc, ExpiresAtUtc, RevokedAtUtc, Version, UpdatedAtUtc FROM fn_identity_oidc_center_session WITH (UPDLOCK, HOLDLOCK) WHERE Id = @Id",
        SqlDataScope.HostOnly);
    private static readonly SqlStatement LockCenterSessionMySql = new(
        "identity.oidc.lock_center.mysql",
        "SELECT Id, UserId, SecurityStamp, CreatedAtUtc, ExpiresAtUtc, RevokedAtUtc, Version, UpdatedAtUtc FROM fn_identity_oidc_center_session WHERE Id = @Id FOR UPDATE",
        SqlDataScope.HostOnly);

    // PostgreSQL 外连接的可空侧不在 FOR UPDATE OF 列表内，必须单独锁定实际授予切换权限的行。
    private static readonly SqlStatement LockSwitchPermission = new("identity.oidc.lock_switch_permission.postgresql", """
        SELECT permission.PermissionCode FROM fn_identity_role_permission AS permission
        INNER JOIN fn_identity_role AS roleObject ON roleObject.Id = permission.RoleId
        INNER JOIN fn_identity_user_role AS assignment ON assignment.RoleId = roleObject.Id
        WHERE assignment.UserId = @UserId AND roleObject.ScopeKey = 'host' AND roleObject.TenantId IS NULL
          AND roleObject.IsActive = 1 AND permission.PermissionCode = 'tenancy.tenants.switch'
        ORDER BY roleObject.Id FOR UPDATE
        """, SqlDataScope.HostOnly);

    internal async Task<bool> LockAsync(Guid userId, Guid tenantId, Guid centerSessionId, string securityStamp,
        CancellationToken token)
    {
        var host = SqlStatementSelector.SelectReference(provider, LockHostAuthorizationSqlServer,
            LockHostAuthorizationMySql, distributedReference: LockHostAuthorizationMySql);
        var user = IdentitySqlParameters.Create(("UserId", userId));
        var roles = await queryExecutor.QueryAsync<IdentityAuthorizationRow>(host, user, token).ConfigureAwait(false);
        var global = roles.Any(row => row.IsSuperAdministrator);
        if (!global && roles.Any(row => string.Equals(row.PermissionCode, "tenancy.tenants.switch", StringComparison.Ordinal)))
        {
            global = provider != DatabaseProvider.PostgreSql
                || (await queryExecutor.QueryAsync<string>(LockSwitchPermission, user, token).ConfigureAwait(false)).Count > 0;
        }

        // 默认自助能力只允许访问仍有活动成员关系的目标租户。
        if (!global)
        {
            var membership = SqlStatementSelector.SelectReference(provider, LockMembershipSqlServer,
                LockMembershipMySql, distributedReference: LockMembershipMySql);
            if (await queryExecutor.QuerySingleOrDefaultAsync<int>(membership,
                IdentitySqlParameters.Create(("UserId", userId), ("TenantId", tenantId)), token).ConfigureAwait(false) != 1)
                return false;
        }

        var center = SqlStatementSelector.SelectReference(provider, LockCenterSessionSqlServer,
            LockCenterSessionMySql, distributedReference: LockCenterSessionMySql);
        var session = await queryExecutor.QuerySingleOrDefaultAsync<IdentityOidcCenterSessionRow>(center,
            IdentitySqlParameters.Create(("Id", centerSessionId)), token).ConfigureAwait(false);
        return session is not null && session.UserId == userId && !session.RevokedAtUtc.HasValue
            && session.ExpiresAtUtc > clock.UtcNow
            && string.Equals(session.SecurityStamp, securityStamp, StringComparison.Ordinal)
            && await IsUserEligibleForAuthorizationAsync(userId, securityStamp, token).ConfigureAwait(false);
    }

    internal async Task<bool> IsUserEligibleForAuthorizationAsync(
        Guid userId,
        string centerSessionSecurityStamp,
        CancellationToken cancellationToken)
    {
        var user = await queryExecutor.QuerySingleOrDefaultAsync<IdentityUserRecord>(
                IdentitySql.FindHostUserById,
                IdentitySqlParameters.Create(("UserId", userId)),
                cancellationToken)
            .ConfigureAwait(false);
        return user is not null
            && user.IsActive
            && !(user.LockoutEndUtc > clock.UtcNow)
            && string.Equals(user.SecurityStamp, centerSessionSecurityStamp, StringComparison.Ordinal)
            && !PasswordChangeRequirementEvaluator.IsRequired(
                user.MustChangePassword,
                user.PasswordChangedAtUtc,
                clock.UtcNow,
                identityOptions.PasswordExpirationDays);
    }
}
