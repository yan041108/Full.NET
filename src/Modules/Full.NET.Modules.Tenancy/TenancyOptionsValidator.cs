using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Tenancy;

/// <summary>验证用于识别 Host 请求的域名配置，防止无效值被当作 Host 域名。</summary>
internal sealed class TenancyOptionsValidator : IValidateOptions<TenancyOptions>
{
    /// <summary>检查列表非空引用，且各项为去重后的裸主机名；空列表允许通过。</summary>
    /// <param name="name">命名配置标识；本校验不区分配置名称。</param>
    /// <param name="options">包含 Host 域名列表的租户配置。</param>
    /// <returns>合法时返回成功；无效格式或忽略大小写后重复的域名返回配置错误。</returns>
    public ValidateOptionsResult Validate(string? name, TenancyOptions options)
    {
        if (options.HostDomains is null)
        {
            return ValidateOptionsResult.Fail(
                "Tenancy:HostDomains must not be null.");
        }

        var failures = new List<string>();
        var uniqueDomains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var domain in options.HostDomains)
        {
            if (string.IsNullOrWhiteSpace(domain)
                || !string.Equals(domain, domain.Trim(), StringComparison.Ordinal)
                || Uri.CheckHostName(domain) == UriHostNameType.Unknown)
            {
                failures.Add(
                    "Tenancy:HostDomains entries must be host names without "
                    + "scheme, port, path, wildcard, or surrounding whitespace.");
                continue;
            }

            if (!uniqueDomains.Add(domain))
            {
                failures.Add(
                    "Tenancy:HostDomains entries must be unique "
                    + "ignoring case.");
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
