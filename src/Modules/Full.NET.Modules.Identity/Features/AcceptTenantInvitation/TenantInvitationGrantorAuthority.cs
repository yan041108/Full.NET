using Full.NET.Modules.Identity.Authorization;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Security;

namespace Full.NET.Modules.Identity.Features.AcceptTenantInvitation;

/// <summary>按签发根的可信身份重新核对授权，后台恢复不使用过期请求声明或会话缓存。</summary>
internal interface ITenantInvitationGrantorAuthority
{
    Task<bool> IsAuthorizedAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken);
}

internal sealed class TenantInvitationGrantorAuthority(IPermissionSnapshotReader permissions, IdentityTenantResourceAccess access)
    : ITenantInvitationGrantorAuthority
{
    public async Task<bool> IsAuthorizedAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken)
    {
        if (await access.IsActorAllowedAsync(userId, "host", tenantId, cancellationToken).ConfigureAwait(false))
        {
            var host = await permissions.ReadAsync(userId, "host", tenantId, cancellationToken).ConfigureAwait(false);
            if (host.Permissions.Contains(IdentityTenantMembershipPermissions.Invite, StringComparer.Ordinal))
                return true;
        }

        var local = await permissions.ReadAsync(userId, $"tenant:{tenantId:N}", tenantId, cancellationToken).ConfigureAwait(false);
        return local.Permissions.Contains(IdentityTenantMembershipPermissions.Invite, StringComparer.Ordinal);
    }
}
