using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Tenancy.Features;

/// <summary>试点由产品方导入已验真的原件和完整性水位。公开请求不能写入此数据源。</summary>
internal sealed class ProductReferralMilestoneSource(ICurrentTenant tenant, IConfiguration configuration, IClock clock)
    : IProductReferralMilestoneSource
{
    public IReadOnlyList<ProductReferralMilestoneFeed> Read(string productCode)
    {
        if (tenant.Id is not Guid scope)
            return [];
        var now = clock.UtcNow;
        var reload = configuration.GetReloadToken();
        bool SameProduct(IConfiguration entry) => Id(entry["TenantId"], out var id) && id == scope && entry["ProductCode"] == productCode;

        // 先固定水位再读取原件，避免配置变更途中把新水位与旧事实配对。
        var checkpoints = configuration.GetSection("FullNet:Tenancy:ReferralMilestoneFeeds").GetChildren().Where(SameProduct)
            .Select(entry => (Version: Version(entry, out var version) ? version : 0, Through: entry["CompleteThroughUtc"]))
            .ToArray();
        if (checkpoints.Length == 0)
            return [];

        var facts = new HashSet<(int Version, ProductReferralMilestone Fact)>();
        foreach (var entry in configuration.GetSection("FullNet:Tenancy:ReferralMilestones").GetChildren().Where(SameProduct))
        {
            if (!Version(entry, out var version) || !Id(entry["Id"], out var id) || !Id(entry["UserId"], out var user)
                || !Id(entry["ParticipantId"], out var participant)
                || !Enum.TryParse<ProductReferralMilestoneKind>(entry["Kind"], out var kind) || !Enum.IsDefined(kind)
                || kind.ToString() != entry["Kind"]
                || !Time(entry["OccurredAtUtc"], out var occurred) || !Time(entry["ReceivedAtUtc"], out var received)
                || received < occurred || received > now)
                return [];
            facts.Add((version, new(id, user, participant, kind, occurred, received)));
        }

        // 相同原件可重复导入。重用原件标识或把它移到其他版本时，整个产品的快照失去核验依据。
        if (facts.Select(x => x.Fact.Id).Distinct().Count() != facts.Count)
            return [];

        var versions = checkpoints.ToLookup(entry => entry.Version);
        var byVersion = facts.ToLookup(x => x.Version, x => x.Fact);
        var result = new List<ProductReferralMilestoneFeed>();
        foreach (var group in versions)
        {
            if (group.Key > 0 && group.Take(2).ToArray() is [var checkpoint]
                && Time(checkpoint.Through, out var through) && through <= now)
                result.Add(new(scope, productCode, group.Key, through, byVersion[group.Key].ToArray()));
        }
        return reload.HasChanged ? [] : result;
    }

    private static bool Id(string? text, out Guid id) => Guid.TryParse(text, out id) && id != Guid.Empty;
    private static bool Version(IConfiguration entry, out int version) =>
        int.TryParse(entry["AdmissionVersion"], NumberStyles.None, CultureInfo.InvariantCulture, out version) && version > 0;
    private static bool Time(string? text, out DateTimeOffset instant) => DateTimeOffset.TryParseExact(text,
        "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out instant);
}
