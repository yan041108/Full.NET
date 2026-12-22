using Full.NET.Data.Abstractions;
using Full.NET.Hosting.Security;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Persistence;

namespace Full.NET.Modules.Identity.Authorization;

internal sealed class PermissionSnapshotReader(
    IQueryExecutor queryExecutor,
    AuthorizationCatalog catalog,
    HttpRequestAuthorityMemo? requestMemo = null) : IPermissionSnapshotReader
{
    private static readonly object PermissionMemoKeyPrefix = new();

    /// <summary>
    /// 读取用户在指定身份作用域内的有效权限，并按授权目录过滤未知权限码。
    /// </summary>
    /// <param name="userId">待查询的用户标识。</param>
    /// <param name="scopeKey">当前身份作用域键。</param>
    /// <param name="tenantId">租户作用域下的租户标识；Host 作用域传入空值。</param>
    /// <param name="cancellationToken">用于取消数据库查询的令牌。</param>
    /// <returns>包含有效权限码和超级管理员状态的权限快照。</returns>
    public async Task<PermissionSnapshot> ReadAsync(
        Guid userId,
        string scopeKey,
        Guid? tenantId,
        CancellationToken cancellationToken = default)
    {
        var memoKey = (PermissionMemoKeyPrefix, userId, scopeKey, tenantId);
        if (requestMemo?.TryGetValue(memoKey, out PermissionSnapshot cached) == true)
        {
            return cached;
        }

        var authorizationParameters = IdentitySqlParameters.Create(
            ("UserId", userId),
            ("ScopeKey", scopeKey),
            ("TenantId", tenantId));
        var authorization = await queryExecutor.QueryAsync<IdentityAuthorizationRow>(
                IdentitySql.GetUserAuthorization,
                authorizationParameters,
                cancellationToken)
            .ConfigureAwait(false);
        var requiredScope = tenantId.HasValue
            ? AuthorizationScope.Tenant
            : string.Equals(scopeKey, "host", StringComparison.Ordinal)
                ? AuthorizationScope.Host
                : AuthorizationScope.Tenant;
        var knownPermissions = catalog.Permissions
            .Where(permission => (permission.Scope & requiredScope) != 0)
            .ToArray();
        var isSuperAdministrator = authorization.Any(item =>
            item.IsSuperAdministrator == true);
        var knownCodes = knownPermissions
            .Select(permission => permission.Code)
            .ToHashSet(StringComparer.Ordinal);
        var permissions = isSuperAdministrator
            ? knownPermissions.Select(permission => permission.Code)
            : authorization
                .Select(item => item.PermissionCode)
                .Where(code => code is not null && knownCodes.Contains(code))
                .Select(code => code!);

        if (!isSuperAdministrator && tenantId is Guid tenant && scopeKey == "host"
            && authorization.Any(item => item.AccountScopeKey == "host" && item.AccountTenantId is null))
        {
            var tenantGrants = await queryExecutor.QueryAsync<string>(IdentitySql.GetTenantMemberRolePermissions,
                    IdentitySqlParameters.Create(("UserId", userId), ("TenantId", tenant),
                        ("TenantScopeKey", $"tenant:{tenant:N}"), ("OwnerCode", TenantDefaultRoles.Owner),
                        ("AdminCode", TenantDefaultRoles.Admin), ("MemberCode", TenantDefaultRoles.Member)), cancellationToken)
                .ConfigureAwait(false);
            permissions = permissions.Concat(tenantGrants.Where(knownCodes.Contains));
        }

        // 统一账号可管理本人已授权的上下文；Host 租户目录与业务操作仍独立授权。
        if (authorization.Any(item => item.AccountScopeKey == "host" && item.AccountTenantId is null
            && item.AccountType is IdentityAccountTypes.NormalUser or IdentityAccountTypes.SysAdmin or IdentityAccountTypes.SuperAdmin))
            permissions = permissions.Concat(new[] { "identity.navigation.read", "tenancy.tenants.read", "tenancy.tenants.switch",
                IdentitySelfTenantRegistrationPermissions.Read, IdentitySelfTenantRegistrationPermissions.Continue }.Where(knownCodes.Contains));

        var snapshot = new PermissionSnapshot(
            permissions
            .Distinct(StringComparer.Ordinal)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray(),
            isSuperAdministrator);
        requestMemo?.SetValue(memoKey, snapshot);
        return snapshot;
    }
}
