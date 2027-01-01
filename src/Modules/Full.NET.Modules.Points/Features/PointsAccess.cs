using System.Security.Claims;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Http;

namespace Full.NET.Modules.Points.Features;

/// <summary>平台切换权限不能作为参与资格。管理请求也必须有当前产品的有效成员身份。</summary>
internal sealed class PointsAccess(IProductAdmission products, ITenantMemberSelectionDirectory members, ICurrentTenant tenant)
{
    internal async Task<Access?> ResolveAsync(HttpContext context, Guid? recipient, CancellationToken token)
    {
        var principal = context.User;
        if (!SessionBindingSnapshotReader.TryReadTenant(principal, tenant.Id, out var binding))
            return null;
        var actor = binding.UserId;
        var host = context.Request.Host.Value ?? string.Empty;
        var client = principal.FindFirstValue(FullNetIdentityClaimTypes.OidcClientId);
        var scope = products.Resolve(host, client, actor);
        if (scope is null || await members.FindActiveTenantMemberAsync(actor, token).ConfigureAwait(false) is null)
            return null;
        if (recipient is Guid target && (!scope.Users.Contains(target)
            || await members.FindActiveTenantMemberAsync(target, token).ConfigureAwait(false) is null))
            return null;
        // 仅重读本实例的配置，不在积分事务里发起身份查询或跨模块数据库操作。
        bool StillAdmitted()
        {
            var latest = products.Resolve(host, client, actor);
            return latest is not null && latest.ProductCode == scope.ProductCode && latest.TenantId == scope.TenantId
                && latest.Version == scope.Version && (!recipient.HasValue || latest.Users.Contains(recipient.Value));
        }
        return StillAdmitted() ? new(scope.TenantId, scope.ProductCode, scope.Version, actor, StillAdmitted) : null;
    }
}
