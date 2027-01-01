using System.Security.Claims;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ProductActor(ProductAdmission Access, SessionBindingSnapshot Binding, Func<bool> StillAdmitted);
internal sealed record Participant(ProductAdmission Access, CurrentPointsProgram Plan,
    SessionBindingSnapshot Binding, Func<bool> StillAdmitted);

/// <summary>只接受当前租户真实成员，按已登记的应用和站点确定产品，活动绑定单一计划及固定时区。</summary>
internal sealed class CheckinAccess(ICurrentTenant tenant, IProductAdmission products,
    ITenantMemberSelectionDirectory members, IPointsProgramReader programs, IConfiguration configuration)
{
    internal async Task<ProductActor?> ProductActorAsync(HttpContext http, CancellationToken token)
    {
        if (!SessionBindingSnapshotReader.TryReadTenant(http.User, tenant.Id, out var binding))
            return null;
        var host = http.Request.Host.Value ?? string.Empty;
        var client = http.User.FindFirstValue(FullNetIdentityClaimTypes.OidcClientId);
        var actor = binding.UserId;
        var access = products.Resolve(host, client, actor);
        if (access is null || await members.FindActiveTenantMemberAsync(actor, token).ConfigureAwait(false) is null)
            return null;
        bool StillAdmitted()
        {
            var latest = products.Resolve(host, client, actor);
            return latest is not null && latest.TenantId == access.TenantId && latest.ProductCode == access.ProductCode
                && latest.Version == access.Version;
        }
        return new(access, binding, StillAdmitted);
    }

    internal async Task<Participant?> ParticipantAsync(HttpContext http, CancellationToken token)
    {
        var actor = await ProductActorAsync(http, token).ConfigureAwait(false);
        if (actor is null)
            return null;
        var current = await programs.GetCurrentAsync(actor.Access.ProductCode, actor.Access.Version, token).ConfigureAwait(false);
        return current is null ? null : new(actor.Access, current, actor.Binding, actor.StillAdmitted);
    }

    internal async Task<CheckinScope?> ResolveAsync(HttpContext http, CancellationToken token)
    {
        if (await ParticipantAsync(http, token).ConfigureAwait(false) is not { } participant)
            return null;
        var access = participant.Access;
        var plan = participant.Plan.Id;

        (string Zone, bool Enabled)? ReadPolicy()
        {
            var entries = configuration.GetSection("FullNet:Growth:Checkins").GetChildren()
                .Where(x => Guid.TryParse(x["TenantId"], out var id) && id == access.TenantId
                    && x["ProductCode"] == access.ProductCode && Guid.TryParse(x["ProgramId"], out var program)
                    && program == plan).Take(2).ToArray();
            if (entries.Length != 1 || entries[0]["TimeZoneId"] is not { Length: > 0 and <= 96 } zone
                || !bool.TryParse(entries[0]["Enabled"], out var enabled))
                return null;
            return (zone, enabled);
        }

        var policy = ReadPolicy();
        if (policy is null || !TimeZoneInfo.TryFindSystemTimeZoneById(policy.Value.Zone, out var zone)
            || (!zone.HasIanaId && zone.Id != "UTC"))
            return null;

        bool StillAdmitted() => participant.StillAdmitted() && ReadPolicy() == policy;

        return StillAdmitted() ? new(access.TenantId, access.ProductCode, plan, participant.Binding.UserId, access.Version,
            zone, policy.Value.Enabled && participant.Plan.Accepting, StillAdmitted, participant.Plan.Version) : null;
    }
}
