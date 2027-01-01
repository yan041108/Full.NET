using System.Globalization;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Tenancy.Features;

/// <summary>试点使用受控清单。相同原件折叠，同一凭证指向不同账号、产品、课程、版本或时间时全部拒绝。</summary>
internal sealed class ProductLearningSource(ICurrentTenant tenant, IConfiguration configuration, IClock clock)
    : IProductLearningSource
{
    private static bool Id(string? value, out Guid id) => Guid.TryParse(value, out id) && id != Guid.Empty;

    public IReadOnlyList<ProductLearning> List(string productCode, int admissionVersion)
    {
        if (tenant.Id is not Guid scope || scope == Guid.Empty || admissionVersion < 1)
            return [];
        var facts = new Dictionary<Guid, ProductLearning>();
        var invalid = new HashSet<Guid>();
        var now = clock.UtcNow;
        foreach (var entry in configuration.GetSection("FullNet:Tenancy:LearningCompletions").GetChildren())
        {
            if (!Id(entry["TenantId"], out var id) || id != scope || !Id(entry["Id"], out var source))
                continue;
            if (entry["ProductCode"] is not { Length: > 0 and <= 48 } product
                || !bool.TryParse(entry["Completed"], out var done) || !done
                || !Id(entry["UserId"], out var user) || !Id(entry["CourseId"], out var course)
                || !int.TryParse(entry["AdmissionVersion"], out var version) || version < 1
                || !DateTimeOffset.TryParseExact(entry["OccurredAtUtc"], "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var occurred)
                || occurred > now)
            {
                invalid.Add(source);
                continue;
            }
            var fact = new ProductLearning(source, scope, product, user, course, version, occurred);
            if (!facts.TryAdd(source, fact) && facts[source] != fact)
                invalid.Add(source);
        }
        return facts.Values.Where(x => x.ProductCode == productCode && x.AdmissionVersion == admissionVersion
            && !invalid.Contains(x.Id)).OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id).ToArray();
    }
}
