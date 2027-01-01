using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Growth.Features;

/// <summary>规则使用半开时间区间，禁止重叠版本、跨产品复用来源和运行中更换活动时区。</summary>
internal sealed record DailyRule(Guid TenantId, string Product, Guid ProgramId, int AdmissionVersion,
    int Version, DateTimeOffset From, DateTimeOffset Until, TimeZoneInfo Zone, string? LoginClient,
    Guid? WorkflowVersion, string? BusinessType, Guid? LearningCourseId = null, string? AllowedRegions = null)
{
    internal bool Covers(DateTimeOffset time) => From <= time && time < Until;
}

internal sealed class DailyTaskRules(IConfiguration configuration)
{
    private static bool Instant(string? value, out DateTimeOffset result) =>
        DateTimeOffset.TryParseExact(value, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result);

    private static bool Id(string? value, out Guid id) => Guid.TryParse(value, out id) && id != Guid.Empty;

    // 配置异常时拒绝受理，不做首项命中或推断默认产品。客户端来自 Host 登录，需在全局唯一绑定。
    internal IReadOnlyList<DailyRule> Read()
    {
        var rules = new List<DailyRule>();
        var checkins = configuration.GetSection("FullNet:Growth:Checkins").GetChildren().ToArray();
        var invalid = new HashSet<(Guid Tenant, string Product)>();
        foreach (var item in configuration.GetSection("FullNet:Growth:Tasks").GetChildren())
        {
            if (!bool.TryParse(item["Enabled"], out var enabled) || !enabled)
                continue;
            var client = item["LoginClientId"];
            var business = item["BusinessType"];
            var regions = item["AllowedRegions"];
            Guid? course = Id(item["LearningCourseId"], out var courseId) ? courseId : null;
            Guid? workflow = Id(item["WorkflowDefinitionVersionId"], out var versionId) ? versionId : null;
            if (!Id(item["TenantId"], out var tenant) || item["ProductCode"] is not { Length: > 0 and <= 48 } product)
                continue;
            if (!Id(item["ProgramId"], out var program)
                || !int.TryParse(item["AdmissionVersion"], out var admission) || admission < 1
                || !int.TryParse(item["Version"], out var version) || version < 1
                || !Instant(item["FromUtc"], out var from) || !Instant(item["UntilUtc"], out var until) || from >= until
                || item["TimeZoneId"] is not { Length: > 0 and <= 96 } zoneId
                || !TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone) || (!zone.HasIanaId && zone.Id != "UTC")
                || (client is not null && (string.IsNullOrWhiteSpace(client) || client.Length > 64))
                // 签到基础分和每日任务共用一个活动日，不能从另一个时区获得额外日限额。
                || checkins.Any(x => Id(x["TenantId"], out var owner) && owner == tenant && x["ProductCode"] == product
                    && bool.TryParse(x["Enabled"], out var active) && active && x["TimeZoneId"] != zone.Id)
                || item.GetSection("AllowedRegions").GetChildren().Any() || !CampaignEligibility.ValidRegions(regions)
                || (item["LearningCourseId"] is not null && !course.HasValue)
                || (client is null && !workflow.HasValue && !course.HasValue) || (workflow.HasValue != (business is not null))
                || (business is not null && (string.IsNullOrWhiteSpace(business) || business.Length > 64)))
            {
                invalid.Add((tenant, product));
                continue;
            }
            if (rules.Any(prior => tenant == prior.TenantId && product == prior.Product
                && (zone.Id != prior.Zone.Id || version == prior.Version || (from < prior.Until && until > prior.From))))
                invalid.Add((tenant, product));
            rules.Add(new(tenant, product, program, admission, version, from, until, zone, client, workflow, business, course, regions));
        }

        // 对共享来源逐项关闭，其他产品配置出错不能中断本租户独立的业务任务。
        var result = new List<DailyRule>();
        foreach (var rule in rules)
        {
            if (invalid.Contains((rule.TenantId, rule.Product)))
                continue;
            var login = rule.LoginClient;
            var workflow = rule.WorkflowVersion;
            foreach (var other in rules)
            {
                if (other.TenantId == rule.TenantId && other.Product == rule.Product)
                    continue;
                if (string.Equals(login, other.LoginClient, StringComparison.OrdinalIgnoreCase))
                    login = null;
                if (other.TenantId == rule.TenantId && other.WorkflowVersion == workflow)
                    workflow = null;
            }
            if (login is not null || workflow.HasValue || rule.LearningCourseId.HasValue)
                result.Add(rule with { LoginClient = login, WorkflowVersion = workflow, BusinessType = workflow.HasValue ? rule.BusinessType : null });
        }
        return result;
    }

    internal DailyRule? Current(Participant actor, DateTimeOffset now) => Read().SingleOrDefault(x =>
        x.TenantId == actor.Access.TenantId && x.Product == actor.Access.ProductCode && x.ProgramId == actor.Plan.Id
        && x.AdmissionVersion == actor.Access.Version && x.Covers(now));
}
