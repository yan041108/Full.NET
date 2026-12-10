using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Persistence;

namespace Full.NET.Modules.Identity.Features.Bootstrap;

/// <summary>仅依赖 Identity 数据服务，供租户开通、Migrator 种子和首批成员事务共同使用。</summary>
internal sealed class TenantDefaultRoleInitializer(IQueryExecutor queries, ICommandExecutor commands,
    ICommandTransaction transaction, IDatabaseTransactionBoundSessionLock locks, ICurrentTenantContextWriter scope,
    AuthorizationCatalog catalog, IClock clock, IIdGenerator ids) : ITenantDefaultRoleInitializer
{
    public Task<Result<bool>> EnsureRolesAsync(Guid tenantId, CancellationToken cancellationToken) =>
        WithTenantLockAsync(tenantId, token => EnsureRolesCoreAsync(tenantId, token), cancellationToken);

    internal async Task<Result<bool>> EnsureRolesCoreAsync(Guid tenantId, CancellationToken token)
    {
        var scopeKey = $"tenant:{tenantId:N}";
        foreach (var template in TenantDefaultRoles.All)
        {
            var role = await queries.QuerySingleOrDefaultAsync<IdentityRoleRecord>(IdentitySql.FindRoleByScopeAndCode,
                IdentitySqlParameters.Create(("ScopeKey", scopeKey), ("Code", template.Code)), token).ConfigureAwait(false);
            if (role is not null)
            {
                if (role.TenantId != tenantId || !role.IsSystem || !role.IsActive || role.IsSuperAdministrator)
                    return Failure<bool>("identity.tenant_bootstrap.role_conflict", "A default tenant role code is already in use.", ErrorType.Conflict);
                continue;
            }

            var roleId = ids.NewId();
            var inserted = await commands.ExecuteAsync(IdentitySql.InsertRole,
                new InsertIdentityRole(roleId, tenantId, scopeKey, template.Code, template.Name, true, true, false,
                    RoleDataScopeKinds.All, clock.UtcNow, null, 1), token).ConfigureAwait(false);
            if (inserted != 1) throw new InvalidOperationException("Tenant default role was not persisted.");
            foreach (var permission in template.Permissions)
            {
                if (!catalog.PermissionsByCode.TryGetValue(permission, out var definition)
                    || (definition.Scope & AuthorizationScope.Tenant) == 0) continue;
                await commands.ExecuteAsync(IdentitySql.EnsureRolePermission,
                    IdentitySqlParameters.Create(("RoleId", roleId), ("PermissionCode", permission)), token).ConfigureAwait(false);
            }
        }
        return Result<bool>.Success(true);
    }

    internal async Task<Result<T>> WithTenantLockAsync<T>(Guid tenantId, Func<CancellationToken, Task<Result<T>>> action,
        CancellationToken cancellationToken)
    {
        if (!scope.IsHost || tenantId == Guid.Empty)
            return Failure<T>("identity.tenant_bootstrap.forbidden", "The tenant setup requires a host context.", ErrorType.Forbidden);

        // 与首任所有者交接共用锁。事务中只访问 Identity 表。
        await using var lease = await locks.TryAcquireAsync($"identity.tenant.owner:{tenantId:N}", cancellationToken).ConfigureAwait(false);
        if (lease is null) return Failure<T>("identity.tenant_bootstrap.conflict", "Tenant identity setup is already in progress.", ErrorType.Conflict);
        return await transaction.ExecuteResultAsync(async token =>
        {
            await lease.EnsureHeldAsync(token).ConfigureAwait(false);
            var result = await action(token).ConfigureAwait(false);
            await lease.EnsureHeldAsync(token).ConfigureAwait(false);
            return result;
        }, cancellationToken).ConfigureAwait(false);
    }

    private static Result<T> Failure<T>(string code, string message, ErrorType type) =>
        Result<T>.Failure(new Error(code, message, type));
}
