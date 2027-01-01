using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Tenancy.Features;

/// <summary>试点由产品方导入已核对的首次注册清单。浏览器不可提供或覆盖注册事实。</summary>
internal sealed class ProductRegistrationSource(ICurrentTenant tenant, IConfiguration configuration, IClock clock)
    : IProductRegistrationSource
{
    private static bool Id(string? value, out Guid id) => Guid.TryParse(value, out id) && id != Guid.Empty;

    public ProductRegistration? Find(string productCode, Guid participantId)
    {
        if (tenant.Id is not Guid scope || participantId == Guid.Empty)
            return null;
        var facts = new HashSet<ProductRegistration>();
        foreach (var entry in configuration.GetSection("FullNet:Tenancy:ProductRegistrations").GetChildren())
        {
            if (!Id(entry["TenantId"], out var id) || id != scope || entry["ProductCode"] != productCode
                || !Id(entry["Id"], out var source) || !Id(entry["UserId"], out var user)
                || !Id(entry["ParticipantId"], out var participant)
                || !DateTimeOffset.TryParseExact(entry["RegisteredAtUtc"], "yyyy-MM-dd'T'HH:mm:ss'Z'",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var occurred))
                continue;
            facts.Add(new(source, scope, productCode, user, participant, occurred));
        }

        var found = facts.Where(x => x.ParticipantId == participantId).Take(2).ToArray();
        // 冲突原件即使时间在未来也要拒绝，不能先过滤掉冲突，再把剩余事实当作权威。
        return found is [var fact] && fact.RegisteredAtUtc <= clock.UtcNow
            && facts.Count(x => x.Id == fact.Id || x.UserId == fact.UserId) == 1 ? fact : null;
    }
}
