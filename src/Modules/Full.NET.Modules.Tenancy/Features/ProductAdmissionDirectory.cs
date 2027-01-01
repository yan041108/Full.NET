using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Tenancy.Features;

/// <summary>产品登记来自部署配置。每次读取最新开通记录，禁止从请求携带的产品码反推权限。</summary>
internal sealed class ProductAdmissionDirectory(IConfiguration configuration, ICurrentTenant tenant) : IProductAdmission
{
    public ProductAdmission? Resolve(string host, string? clientId, Guid userId)
    {
        if (!tenant.IsAvailable || tenant.Id is not Guid id || userId == Guid.Empty || string.IsNullOrWhiteSpace(clientId))
            return null;

        var matches = Entries().Where(x => x.Scope.TenantId == id
            && x.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
            && x.Client == clientId).Take(2).ToArray();
        return matches.Length == 1 && matches[0].Scope.Users.Contains(userId) ? matches[0].Scope : null;
    }

    public IReadOnlyList<ProductAdmission> MaintenanceScopes() =>
        Entries().Select(x => x.Scope).ToArray();

    private IEnumerable<(ProductAdmission Scope, string Host, string Client)> Entries()
    {
        var sections = configuration.GetSection("FullNet:Tenancy:Products").GetChildren();
        foreach (var item in sections)
        {
            if (!Guid.TryParse(item["TenantId"], out var tenantId) || tenantId == Guid.Empty
                || !int.TryParse(item["Version"], out int version) || version < 1
                || !bool.TryParse(item["Enabled"], out bool enabled) || !enabled
                || item["Host"] is not { Length: > 0 } host || item["ClientId"] is not { Length: > 0 } client
                || item["Code"] is not { Length: > 0 and <= 48 } code
                || code.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-'))
                continue;

            var users = new HashSet<Guid>();
            foreach (var entry in item.GetSection("Users").GetChildren())
                if (Guid.TryParse(entry.Value, out var user) && user != Guid.Empty)
                    users.Add(user);
            yield return (new(tenantId, code, version, users), host, client);
        }
    }
}
