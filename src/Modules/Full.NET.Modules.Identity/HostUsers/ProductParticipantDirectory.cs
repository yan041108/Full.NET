using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Identity.HostUsers;

/// <summary>隔离试点只使用身份方提供的已核验映射。同一范围内有歧义时拒绝猜测合并方向。</summary>
internal sealed class ProductParticipantDirectory(ICurrentTenant tenant, IConfiguration configuration, IClock clock)
    : IProductParticipantDirectory
{
    public IReadOnlyDictionary<Guid, VerifiedParticipant> Verified(string productCode)
    {
        var result = new Dictionary<Guid, VerifiedParticipant>();
        if (tenant.Id is not Guid scope || scope == Guid.Empty || string.IsNullOrWhiteSpace(productCode))
            return result;

        // 即使一条声明已过期或处在合并中，也不能让另一条重叠声明单独通过。
        var accounts = new HashSet<Guid>();
        var people = new HashSet<Guid>();
        var ambiguousAccounts = new HashSet<Guid>();
        var ambiguousPeople = new HashSet<Guid>();
        var candidates = new List<VerifiedParticipant>();
        var now = clock.UtcNow;
        foreach (var entry in configuration.GetSection("FullNet:Identity:ProductParticipants").GetChildren())
        {
            if (!Guid.TryParse(entry["TenantId"], out var id) || id != scope || entry["ProductCode"] != productCode)
                continue;
            var current = Read(entry);
            var previous = entry.GetSection("MergedFrom");
            // 归并证明是集合。配置数组换序不能让同一份证明在提交前复核时失效。
            var merged = previous.GetChildren().Select(Read).OrderBy(x => x.ParticipantId).ToArray();
            if (entry["State"] != "Verified" || !Valid(current) || previous.Value is not null
                || merged.Length > 15 || !merged.All(Valid) || previous.GetChildren().Any(x => x.GetSection("MergedFrom").Exists())
                || !DateTimeOffset.TryParseExact(entry["ValidUntilUtc"], "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var until)
                || until <= now)
                continue;
            candidates.Add(new(current, merged));
        }
        foreach (var candidate in candidates)
        {
            if (candidate.MergedFrom.Append(candidate.Current).Any(x =>
                ambiguousAccounts.Contains(x.UserId) || ambiguousPeople.Contains(x.ParticipantId)))
                continue;
            result.Add(candidate.Current.UserId, candidate);
        }
        return result;

        ProductIdentity Read(IConfigurationSection item)
        {
            Guid.TryParse(item["UserId"], out var account);
            Guid.TryParse(item["ParticipantId"], out var person);
            if (!accounts.Add(account))
                ambiguousAccounts.Add(account);
            if (!people.Add(person))
                ambiguousPeople.Add(person);
            return new(account, person);
        }

        static bool Valid(ProductIdentity member) => member.UserId != Guid.Empty && member.ParticipantId != Guid.Empty;
    }
}
