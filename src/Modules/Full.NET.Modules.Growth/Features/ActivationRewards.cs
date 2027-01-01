using System.Globalization;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Growth.Domain;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.Configuration;

namespace Full.NET.Modules.Growth.Features;

internal sealed record ActivationRule(Guid ProgramId, int Version, TimeZoneInfo Zone, DateTimeOffset From, DateTimeOffset Until)
{
    internal bool Covers(ProductActivation fact) => fact.OccurredAtUtc >= From && fact.OccurredAtUtc < Until;

    private static bool Instant(string? value, out DateTimeOffset result) =>
        DateTimeOffset.TryParseExact(value, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result);

    internal static ActivationRule? Read(IConfiguration configuration, ProductAdmission product)
    {
        var entries = configuration.GetSection("FullNet:Growth:ActivationRewards").GetChildren()
            .Where(x => Guid.TryParse(x["TenantId"], out var tenant) && tenant == product.TenantId
                && x["ProductCode"] == product.ProductCode && int.TryParse(x["AdmissionVersion"], out var version)
                && version == product.Version).Take(2).ToArray();
        if (entries.Length != 1)
            return null;
        var item = entries[0];
        if (!bool.TryParse(item["Enabled"], out var enabled) || !enabled
            || !Guid.TryParse(item["ProgramId"], out var program) || program == Guid.Empty
            || !int.TryParse(item["Version"], out var ruleVersion) || ruleVersion < 1
            || !Instant(item["FromUtc"], out var from) || !Instant(item["UntilUtc"], out var until) || until <= from
            || item["TimeZoneId"] is not { Length: > 0 and <= 96 } zoneId
            || !TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone) || (!zone.HasIanaId && zone.Id != "UTC"))
            return null;
        return new(program, ruleVersion, zone, from, until);
    }
}

internal sealed record ActivationStatus(string Status, string Amount, int? ActivityDate);

/// <summary>只扫描产品方已确认的事实。认证、组织成员变更和查询均无发放副作用。</summary>
internal sealed class ActivationRewards(ICurrentTenant tenant, IConfiguration configuration, IProductAdmission admission,
    IProductActivationSource source, IProductParticipantDirectory participants, ITenantMemberSelectionDirectory members,
    IPointsProgramReader programs, ActivationStore store, ActivationIdentities identities, MergeCases cases,
    GrowthSettlement gate, ICommandTransaction transaction, IOutboxWriter outbox,
    IIdGenerator ids, IClock clock) : IActivationApproval
{
    private bool ProofValid(string product, VerifiedParticipant evidence) =>
        participants.Verified(product).TryGetValue(evidence.Current.UserId, out var latest)
        && latest.Current == evidence.Current && latest.MergedFrom.SequenceEqual(evidence.MergedFrom);

    private bool Admitted(Guid tenantId, string product, int version, Guid user) =>
        tenant.Id == tenantId && admission.MaintenanceScopes().Any(x => x.TenantId == tenantId
            && x.ProductCode == product && x.Version == version && x.Users.Contains(user));

    private bool StillValid(ProductActivation fact, VerifiedParticipant evidence) =>
        Admitted(fact.TenantId, fact.ProductCode, fact.AdmissionVersion, fact.UserId)
        && evidence.Current == new ProductIdentity(fact.UserId, fact.ParticipantId) && ProofValid(fact.ProductCode, evidence)
        && source.List(fact.ProductCode, fact.AdmissionVersion).Contains(fact);

    private static ProductActivation Original(ActivationRow row) => new(row.SourceId, row.TenantId, row.ProductCode,
        row.UserId, row.ParticipantId, row.AdmissionVersion, row.OccurredAtUtc);

    public async Task<bool> CanApproveAsync(string product, Guid program, Guid reward, Guid user, CancellationToken token)
    {
        var row = await store.FindAsync(product, reward, token).ConfigureAwait(false);
        return row is not null && row.ProgramId == program && row.UserId == user && row.Amount == 50
            && await members.FindActiveTenantMemberAsync(user, token).ConfigureAwait(false) is not null
            && await SoleClaimAsync(row, token).ConfigureAwait(false);
    }

    private async Task<bool> SoleClaimAsync(ActivationRow row, CancellationToken token)
    {
        // 资格只会扩展。查询前后都要匹配同一证明，防止用旧组的原件数量批准新组的申请。
        if (!participants.Verified(row.ProductCode).TryGetValue(row.UserId, out var evidence)
            || !await identities.MatchesAsync(row.ProductCode, evidence, token).ConfigureAwait(false))
            return false;
        var claims = await store.ConflictsAsync(Original(row), token).ConfigureAwait(false);
        return claims.Count == 1 && claims[0].Id == row.Id
            && await identities.MatchesAsync(row.ProductCode, evidence, token).ConfigureAwait(false)
            && StillValid(Original(row), evidence);
    }

    internal async Task<string> DisplayStatusAsync(ActivationRow row, CancellationToken token) =>
        row.Status is "Submitted" or "Pending" && !await SoleClaimAsync(row, token).ConfigureAwait(false)
            ? "ReviewRequired" : row.Status;

    internal async Task<ActivationStatus?> StatusAsync(Participant actor, CancellationToken token)
    {
        var product = actor.Access;
        var user = actor.Binding.UserId;
        var row = await store.MineAsync(product.ProductCode, user, token).ConfigureAwait(false);
        participants.Verified(product.ProductCode).TryGetValue(user, out var evidence);
        if (evidence is { MergedFrom.Count: > 0 })
        {
            if (!await identities.MatchesAsync(product.ProductCode, evidence, token).ConfigureAwait(false))
                return new("ReviewRequired", "50", null);
            var history = await store.HistoryAsync(product.ProductCode, user, evidence.Current.ParticipantId, token)
                .ConfigureAwait(false);
            if ((history.Count > 1 && !await cases.RetainedAsync(product.ProductCode, history, token).ConfigureAwait(false))
                || !await identities.MatchesAsync(product.ProductCode, evidence, token).ConfigureAwait(false)
                || !ProofValid(product.ProductCode, evidence))
                return new("ReviewRequired", "50", null);
            if (row is null && history.Count > 0)
                return new(history[0].Status is "Pending" or "Submitted" ? "ReviewRequired" : "AlreadyUsed", "50", null);
        }
        if (row is not null)
            return new(await DisplayStatusAsync(row, token).ConfigureAwait(false), "50", row.ActivityDate);
        var rule = ActivationRule.Read(configuration, product);
        if (rule is null || actor.Plan.Id != rule.ProgramId)
            return null;
        var fact = source.List(product.ProductCode, product.Version).SingleOrDefault(x => x.UserId == user);
        if (fact is null || !rule.Covers(fact))
            return new("Unconfirmed", "50", null);
        // 重入账号只看到资格不可重复使用，不回显其他账号的钱包、发放结果或业务键。
        var used = await store.ConflictsAsync(fact, token).ConfigureAwait(false);
        if (evidence is null || !await identities.MatchesAsync(product.ProductCode, evidence, token).ConfigureAwait(false)
            || !StillValid(fact, evidence))
            return new("ReviewRequired", "50", null);
        if (used.Count != 0)
            return new("AlreadyUsed", "50", null);
        return new(actor.Plan.Accepting ? "Processing" : "Unavailable", "50", null);
    }

    internal async Task ScanAsync(ProductAdmission product, CancellationToken token)
    {
        if (tenant.Id != product.TenantId || ActivationRule.Read(configuration, product) is not { } rule)
            return;
        // 归并的是首次资格。即使没有新激活事实或生效计划，也要先固化身份方已确认的关联。
        var verified = participants.Verified(product.ProductCode);
        foreach (var evidence in verified.Values)
        {
            if (evidence.MergedFrom.Count == 0 || !product.Users.Contains(evidence.Current.UserId))
                continue;
            bool Valid() => Admitted(product.TenantId, product.ProductCode, product.Version, evidence.Current.UserId)
                && ActivationRule.Read(configuration, product) == rule && ProofValid(product.ProductCode, evidence);
            await identities.RecordMergeAsync(product.ProductCode, evidence, Valid, token).ConfigureAwait(false);
            await cases.ObserveAsync(product.ProductCode, evidence, Valid, token).ConfigureAwait(false);
        }
        var facts = source.List(product.ProductCode, product.Version);
        if (facts.Count == 0)
            return;
        var plan = await programs.GetCurrentAsync(product.ProductCode, product.Version, token).ConfigureAwait(false);
        if (plan is not { Accepting: true } || plan.Id != rule.ProgramId)
            return;
        foreach (var fact in facts)
        {
            token.ThrowIfCancellationRequested();
            if (!rule.Covers(fact) || !product.Users.Contains(fact.UserId)
                || (await store.ConflictsAsync(fact, token).ConfigureAwait(false)).Count != 0
                || !verified.TryGetValue(fact.UserId, out var evidence) || evidence.Current.ParticipantId != fact.ParticipantId
                || !await identities.MatchesAsync(product.ProductCode, evidence, token).ConfigureAwait(false)
                || await members.FindActiveTenantMemberAsync(fact.UserId, token).ConfigureAwait(false) is null)
                continue;
            await SubmitAsync(product, rule, fact, evidence, plan.Version, token).ConfigureAwait(false);
        }
    }

    private async Task SubmitAsync(ProductAdmission product, ActivationRule rule, ProductActivation fact,
        VerifiedParticipant evidence, int version, CancellationToken token)
    {
        var day = CheckinRules.Key(CheckinRules.Day(fact.OccurredAtUtc, rule.Zone));
        var row = new ActivationRow(ids.NewId(), fact.TenantId, fact.ProductCode, rule.ProgramId, fact.UserId,
            fact.ParticipantId, fact.Id, fact.AdmissionVersion, rule.Version, rule.Zone.Id, day, 50,
            "Submitted", null, fact.OccurredAtUtc, clock.UtcNow);
        bool Valid() => StillValid(fact, evidence) && ActivationRule.Read(configuration, product) == rule;
        if (!Valid())
            return;
        await gate.PrepareAsync(product.ProductCode, rule.ProgramId, token).ConfigureAwait(false);
        try
        {
            await transaction.ExecuteAsync(async ct =>
            {
                if (!await gate.EnterAsync(product.ProductCode, rule.ProgramId, version, ct).ConfigureAwait(false))
                    return false;
                if (!await identities.ReserveAsync(product.ProductCode, evidence, ct).ConfigureAwait(false))
                    return false;
                // 扫描和提交之间可能刚完成二次归并。锁住保留账号后重读历史，防止遗漏新并入的原单。
                if (evidence.MergedFrom.Count != 0 && (await store.ConflictsAsync(fact, ct).ConfigureAwait(false)).Count != 0)
                    return false;
                if (await store.InsertAsync(row, ct).ConfigureAwait(false) != 1)
                    throw new InvalidOperationException("growth.activation.insert_failed");
                await outbox.AddAsync(GrowthRewardEvents.Requested, 1, row.Reward(),
                    IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
                if (!Valid())
                    throw new InvalidOperationException("growth.activation.changed");
                return true;
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 仅在回滚后确认唯一键胜方，其他唯一约束错误仍由扫描器记录并重试。
            if ((await store.ConflictsAsync(fact, token).ConfigureAwait(false)).Count == 0
                && await identities.MatchesAsync(product.ProductCode, evidence, token).ConfigureAwait(false))
                throw;
        }
    }
}
