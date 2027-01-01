using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Tenancy.Features;

/// <summary>试点导入受控的产品激活清单。应用请求不能创建、覆盖或选择事实，重复导入相同原件无副作用。</summary>
internal sealed class ProductActivationSource(ICurrentTenant tenant, IConfiguration configuration, IClock clock)
    : IProductActivationSource
{
    private static bool Id(string? value, out Guid id) => Guid.TryParse(value, out id) && id != Guid.Empty;

    public IReadOnlyList<ProductActivation> List(string productCode, int admissionVersion)
    {
        if (tenant.Id is not Guid scope || scope == Guid.Empty || admissionVersion <= 0)
            return [];
        var facts = new HashSet<ProductActivation>();
        foreach (var entry in configuration.GetSection("FullNet:Tenancy:ProductActivations").GetChildren())
        {
            if (!Id(entry["TenantId"], out var id) || id != scope || entry["ProductCode"] != productCode
                || !bool.TryParse(entry["FirstActivation"], out var first) || !first
                || !Id(entry["Id"], out var source) || !Id(entry["UserId"], out var user)
                || !Id(entry["ParticipantId"], out var participant)
                || !int.TryParse(entry["AdmissionVersion"], out var version) || version <= 0
                || !DateTimeOffset.TryParseExact(entry["OccurredAtUtc"], "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var occurred)
                || occurred > clock.UtcNow)
                continue;
            facts.Add(new(source, scope, productCode, user, participant, version, occurred));
        }
        var bySource = facts.ToLookup(x => x.Id);
        var byUser = facts.ToLookup(x => x.UserId);
        var byParticipant = facts.ToLookup(x => x.ParticipantId);
        return facts.Where(x => x.AdmissionVersion == admissionVersion && bySource[x.Id].Count() == 1
            && byUser[x.UserId].Count() == 1 && byParticipant[x.ParticipantId].Count() == 1).ToArray();
    }
}
