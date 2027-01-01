using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Tenancy.Contracts;

namespace Full.NET.Modules.Growth.Features;

/// <summary>只核销部署范围内已完成的指定课程。成员与产品准入须在处理时仍有效。</summary>
internal sealed class LearningRewards(ICurrentTenant tenant, DailyTaskRules rules, DailyTaskRecorder recorder,
    IProductAdmission products, IProductLearningSource source, DailyTaskStore tasks, ITenantMemberSelectionDirectory members)
{
    internal async Task ScanAsync(ProductAdmission product, CancellationToken token)
    {
        if (tenant.Id != product.TenantId)
            return;
        var candidates = rules.Read().Where(x => x.TenantId == product.TenantId && x.Product == product.ProductCode
            && x.AdmissionVersion == product.Version && x.LearningCourseId.HasValue).ToArray();
        if (candidates.Length == 0)
            return;
        foreach (var fact in source.List(product.ProductCode, product.Version))
        {
            token.ThrowIfCancellationRequested();
            if (fact.TenantId != tenant.Id || fact.ProductCode != product.ProductCode
                || fact.AdmissionVersion != product.Version || !product.Users.Contains(fact.UserId))
                continue;
            var rule = candidates.SingleOrDefault(x => x.LearningCourseId == fact.CourseId && x.Covers(fact.OccurredAtUtc));
            if (rule is null || await tasks.HasLearningAsync(fact.Id, token).ConfigureAwait(false)
                || await members.FindActiveTenantMemberAsync(fact.UserId, token).ConfigureAwait(false) is null)
                continue;
            bool Admitted() => products.MaintenanceScopes().Any(x => x.TenantId == tenant.Id
                && x.ProductCode == fact.ProductCode && x.Version == fact.AdmissionVersion && x.Users.Contains(fact.UserId))
                && source.List(product.ProductCode, product.Version).Contains(fact);
            await recorder.RecordAsync(rule, fact.UserId, "Learning", fact.Id, fact.OccurredAtUtc, Admitted, token)
                .ConfigureAwait(false);
        }
    }
}
