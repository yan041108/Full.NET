using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Tenancy.Features;

/// <summary>按产品的受控历史清单核验地域。时间段重叠、格式不明或缺少证明均拒绝命中。</summary>
internal sealed class ProductRegionDirectory(ICurrentTenant tenant, IConfiguration configuration) : IProductRegionDirectory
{
    private static bool Instant(string? value, out DateTimeOffset result) =>
        DateTimeOffset.TryParseExact(value, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result);

    public bool Matches(string productCode, int admissionVersion, Guid userId, DateTimeOffset at, string regionCode)
    {
        if (tenant.Id is not Guid scope || scope == Guid.Empty || userId == Guid.Empty || admissionVersion < 1
            || string.IsNullOrWhiteSpace(productCode) || string.IsNullOrWhiteSpace(regionCode))
            return false;
        var found = false;
        foreach (var entry in configuration.GetSection("FullNet:Tenancy:ProductRegions").GetChildren())
        {
            if (!Guid.TryParse(entry["TenantId"], out var owner) || owner != scope || entry["ProductCode"] != productCode
                || !Guid.TryParse(entry["UserId"], out var account) || account != userId
                || !int.TryParse(entry["AdmissionVersion"], out var version) || version != admissionVersion)
                continue;
            if (!Instant(entry["FromUtc"], out var start) || !Instant(entry["UntilUtc"], out var end) || start >= end)
                return false;
            if (at < start || at >= end)
                continue;
            if (found || entry["RegionCode"] != regionCode || !bool.TryParse(entry["Verified"], out var verified) || !verified)
                return false;
            found = true;
        }
        return found;
    }
}
