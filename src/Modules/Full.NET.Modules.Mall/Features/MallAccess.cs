using System.Security.Claims;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Http;

namespace Full.NET.Modules.Mall.Features;

/// <summary>从会话和准入目录绑定购买人，产品与钱包标识不能由请求自行选择。</summary>
internal sealed class MallAccess(ICurrentTenant tenant, IProductAdmission products, ITenantMemberSelectionDirectory members)
{
    internal async Task<MallWallet?> ResolveAsync(HttpContext http, CancellationToken token)
    {
        if (!SessionBindingSnapshotReader.TryReadTenant(http.User, tenant.Id, out var binding))
            return null;
        var host = http.Request.Host.Value ?? string.Empty;
        var client = http.User.FindFirstValue(FullNetIdentityClaimTypes.OidcClientId);
        var access = products.Resolve(host, client, binding.UserId);
        if (access is null || access.TenantId != tenant.Id
            || await members.FindActiveTenantMemberAsync(binding.UserId, token).ConfigureAwait(false) is null)
            return null;
        bool StillAdmitted() => products.Resolve(host, client, binding.UserId) is { } current
            && current.TenantId == access.TenantId && current.ProductCode == access.ProductCode && current.Version == access.Version;
        return StillAdmitted() ? new(access.TenantId, access.ProductCode, binding.UserId, access.Version, StillAdmitted) : null;
    }
}
