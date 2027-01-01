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
using Full.NET.Modules.Workflow.Contracts;

namespace Full.NET.Modules.Growth.Features;

/// <summary>只接收服务端核实过的来源。业务日按发生时间确定，延迟投递不占用次日名额。</summary>
internal sealed class DailyTaskRecorder(DailyTaskStore store, ICommandTransaction transaction, IOutboxWriter outbox,
    IIdGenerator ids, IClock clock, DailyTaskRules rules, CampaignStore campaigns, IPointsProgramReader programs, GrowthSettlement gate,
    DailySlotStore slots, IProductRegionDirectory regions)
{
    internal async Task<DailyTaskRow?> RecordAsync(DailyRule rule, Guid user, string kind, Guid source,
        DateTimeOffset occurred, Func<bool> admitted, CancellationToken token, int? expectedVersion = null, LoginEntryRow? entry = null)
    {
        var now = clock.UtcNow;
        if (source == Guid.Empty || user == Guid.Empty || occurred > now || !rule.Covers(occurred)
            || kind is not ("Login" or "Workflow" or "Learning"))
            return null;
        // 已登记的登录凭证在暂停期间仍须核销；旧计划或已封闭版本不得再生成任务。
        var plan = await programs.GetCurrentAsync(rule.Product, rule.AdmissionVersion, token).ConfigureAwait(false);
        if (plan is null || plan.Id != rule.ProgramId)
            return null;
        await gate.PrepareAsync(rule.Product, rule.ProgramId, token).ConfigureAwait(false);
        var day = CheckinRules.Key(CheckinRules.Day(occurred, rule.Zone));
        // 已登记登录在进入事务中完成地域核验并占位，跨日处理不能依赖之后变更的地域清单。
        if (entry is not null && (kind != "Login" || entry.TenantId != rule.TenantId || entry.ProductCode != rule.Product
            || entry.ProgramId != rule.ProgramId || entry.UserId != user || entry.SourceId != source
            || entry.AdmissionVersion != rule.AdmissionVersion || entry.RuleVersion != expectedVersion || entry.ActivityDate != day))
            return null;
        var claiming = false;
        bool Valid() => admitted() && rules.Read().Contains(rule);
        try
        {
            return await transaction.ExecuteAsync<DailyTaskRow?>(async ct =>
            {
                if (!Valid())
                    return null;
                // 以原件时间选取不可变版本，迟到事件可命中已结束版本。登录确认还必须匹配用户看到的版本。
                var campaign = await campaigns.EffectiveAsync(rule, occurred, ct).ConfigureAwait(false);
                // 升级前已登记的登录凭证仍须转为有终态的原件，不能因此阻塞计划清算。
                if (campaign is null || (campaign.BudgetLimit <= 0 && kind != "Login") || (kind == "Login" && expectedVersion != campaign.VersionNo))
                    return null;
                var amount = kind switch
                {
                    "Login" => campaign.LoginAmount,
                    "Learning" => campaign.LearningAmount,
                    _ => campaign.WorkflowAmount
                };
                if (amount is < 1 or > 4)
                    return null;
                var row = new DailyTaskRow(ids.NewId(), rule.TenantId, rule.Product, rule.ProgramId, user, kind,
                    source, rule.AdmissionVersion, campaign.VersionNo, rule.Zone.Id, day, amount, "Submitted", null, occurred, now);
                var winner = await store.WinnerAsync(rule.Product, user, kind, day, source, ct).ConfigureAwait(false);
                if (winner is not null)
                    return winner.ProgramId == row.ProgramId && winner.ActivityDate == day ? winner : null;
                bool Eligible() => entry is not null || campaign.Eligible(regions, user, occurred);
                if (!Eligible() || !await gate.EnterAsync(rule.Product, rule.ProgramId, plan.Version, ct).ConfigureAwait(false))
                    return null;
                if (campaign.Grouped(kind))
                {
                    if (entry is not null)
                    {
                        if (!await slots.OwnsAsync(entry, ct).ConfigureAwait(false))
                            throw new InvalidOperationException("growth.login_entry.slot_missing");
                    }
                    else
                    {
                        if (await slots.OwnerAsync(rule.Product, user, day, ct).ConfigureAwait(false) is not null)
                            return null;
                        claiming = true;
                        await slots.ClaimAsync(campaign, user, day, kind, source, ct).ConfigureAwait(false);
                        claiming = false;
                    }
                }
                if (await store.InsertAsync(row, ct).ConfigureAwait(false) != 1)
                    throw new InvalidOperationException("growth.task.insert_failed");
                await outbox.AddAsync(GrowthRewardEvents.Requested, 1, row.Reward(),
                    IntegrationEventMetadata.Create(row.Id.ToString("D"), "fullnet.growth"), ct).ConfigureAwait(false);
                if (!Valid() || !Eligible())
                    throw new InvalidOperationException("growth.task.admission_changed");
                return row;
            }, token).ConfigureAwait(false);
        }
        catch (DataCommandException ex) when (ex.Kind == DataCommandFailureKind.UniqueConstraint)
        {
            // 冲突事务回滚后再取胜方，不把其他产品或计划的结果回显给当前用户。
            var winner = await store.WinnerAsync(rule.Product, user, kind, day, source, token).ConfigureAwait(false);
            if (winner is null && claiming && await slots.OwnerAsync(rule.Product, user, day, token).ConfigureAwait(false) is not null)
                return null;
            if (winner is null)
                throw;
            return Valid() && winner.ProgramId == rule.ProgramId && winner.ActivityDate == day ? winner : null;
        }
    }
}

/// <summary>复用工作流完成事件扇出。无授权、未配置或非指定版本的实例不会触发奖励。</summary>
internal sealed class WorkflowTaskSink(ICurrentTenant tenant, DailyTaskRules rules, DailyTaskRecorder recorder,
    IProductAdmission products, ITenantMemberSelectionDirectory members,
    IEnumerable<IWorkflowCompletionEvidence> evidence) : IWorkflowInstanceCompletedSink
{
    public async Task HandleAsync(IntegrationEventContext context, WorkflowInstanceCompletedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken)
    {
        if (tenant.Id is not Guid id || context.TenantId != id || context.MessageId == Guid.Empty
            || context.MessageType != WorkflowNotificationIntegrationEventTypes.InstanceCompleted || context.SchemaVersion != 1
            || evidence.SingleOrDefault() is not { } reader)
            return;
        var user = integrationEvent.RecipientUserId;
        var candidates = rules.Read().Where(x => x.TenantId == id && x.WorkflowVersion.HasValue
            && x.BusinessType == integrationEvent.BusinessType && x.Covers(integrationEvent.OccurredAtUtc));
        foreach (var rule in candidates)
        {
            var original = await reader.FindAsync(integrationEvent, rule.WorkflowVersion!.Value, cancellationToken).ConfigureAwait(false);
            if (original is not { } occurred || !rule.Covers(occurred))
                continue;
            bool Admitted() => products.MaintenanceScopes().Any(x => x.TenantId == id && x.ProductCode == rule.Product
                && x.Version == rule.AdmissionVersion && x.Users.Contains(user));
            if (!Admitted() || await members.FindActiveTenantMemberAsync(user, cancellationToken).ConfigureAwait(false) is null)
                return;
            await recorder.RecordAsync(rule, user, "Workflow", integrationEvent.InstanceId, occurred, Admitted, cancellationToken)
                .ConfigureAwait(false);
            return;
        }
    }
}
