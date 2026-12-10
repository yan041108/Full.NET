using Full.NET.Modules.Identity.Contracts;

namespace Full.NET.Modules.Identity.Authorization;

/// <summary>租户开通时写入的角色预设。成员状态与职责决定默认角色的绑定。</summary>
internal static class TenantDefaultRoles
{
    internal const string Owner = "tenant-owner";
    internal const string Admin = "tenant-admin";
    internal const string Member = "tenant-member";

    private static readonly string[] MemberPermissions =
        [IdentityAuthorizationContributor.DashboardRead, "platform.my_tasks.read", IdentityTenantMembershipPermissions.LeaveSelf];
    private static readonly string[] AdminPermissions = [.. MemberPermissions,
        IdentityTenantMembershipPermissions.Read, IdentityTenantMembershipPermissions.Invite,
        IdentityTenantMembershipPermissions.Update, IdentityTenantMembershipPermissions.Remove,
        IdentityTenantMembershipPermissions.RevokeInvitation, IdentityTenantMembershipPermissions.Provision];

    internal static IReadOnlyList<TenantDefaultRole> All { get; } =
    [
        new(Owner, "Tenant Owner", [.. AdminPermissions, IdentityTenantMembershipPermissions.TransferOwnership]),
        new(Admin, "Tenant Administrator", AdminPermissions),
        new(Member, "Tenant Member", MemberPermissions),
    ];

    internal static bool ContainsPermission(string permission) =>
        All[0].Permissions.Contains(permission, StringComparer.Ordinal);
}

internal sealed record TenantDefaultRole(string Code, string Name, IReadOnlyList<string> Permissions);
