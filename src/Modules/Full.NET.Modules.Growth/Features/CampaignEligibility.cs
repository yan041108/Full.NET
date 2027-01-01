using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Growth.Features;

/// <summary>一个活动版本至多一个互斥组。组内首个登记的原件占用活动日，换版和更换计划不重置。</summary>
internal static class CampaignEligibility
{
    internal static bool ValidRegions(string? value)
    {
        if (value is null)
            return true;
        if (value.Length is < 2 or > 543)
            return false;
        var codes = value.Split(',');
        return codes.Length <= 32 && codes.Distinct(StringComparer.Ordinal).Count() == codes.Length
            && codes.All(code => code.Length is >= 2 and <= 16 && char.IsAsciiLetterUpper(code[0])
                && code[^1] != '-' && !code.Contains("--", StringComparison.Ordinal)
                && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '-'));
    }

    internal static bool Allowed(DailyRule rule, string? region) => rule.AllowedRegions is null
        ? region is null : region is not null && rule.AllowedRegions.Split(',').Contains(region, StringComparer.Ordinal);

    internal static bool ValidMode(string? mode, bool login, bool workflow, bool learning) => mode switch
    {
        "Independent" => true,
        "LoginWorkflow" => login && workflow,
        "LoginLearning" => login && learning,
        "WorkflowLearning" => workflow && learning,
        "Exclusive" => login && workflow && learning,
        _ => false
    };

    internal static bool Grouped(this CampaignRow row, string kind) => row.StackingMode switch
    {
        "Independent" => false,
        "LoginWorkflow" => kind is "Login" or "Workflow",
        "LoginLearning" => kind is "Login" or "Learning",
        "WorkflowLearning" => kind is "Workflow" or "Learning",
        "Exclusive" => true,
        _ => throw new InvalidOperationException("growth.campaign.unknown_stacking_mode")
    };

    internal static bool Eligible(this CampaignRow row, IProductRegionDirectory regions, Guid user, DateTimeOffset at) =>
        row.RegionCode is null || regions.Matches(row.ProductCode, row.AdmissionVersion, user, at, row.RegionCode);
}
