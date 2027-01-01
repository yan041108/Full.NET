using Full.NET.Modules.Points.Contracts;

namespace Full.NET.Modules.Growth.Persistence;

internal enum ReceiptTransition { Conflict, Apply, Ignore }

internal sealed record RewardState(GrowthReward Original, string Status, Guid? GrantId, DateTimeOffset CreatedAtUtc)
{
    internal Guid Id => Original.RewardId;
    internal Guid ProgramId => Original.ProgramId;
    internal Guid UserId => Original.UserId;
    internal string ProductCode => Original.ProductCode;
    internal int Amount => Original.Amount;

    /// <summary>消息消费与人工同步使用同一状态机，终态不可回退或互改。</summary>
    internal ReceiptTransition Transition(GrowthReceipt receipt)
    {
        if (Original.TenantId != receipt.TenantId || ProductCode != receipt.ProductCode || ProgramId != receipt.ProgramId
            || Id != receipt.RewardId || UserId != receipt.UserId || Amount != receipt.Amount
            || Original.TaskCode != receipt.TaskCode || receipt.GrantId == Guid.Empty
            || (GrantId.HasValue && GrantId != receipt.GrantId)
            || receipt.Status is not ("Pending" or "Approved" or "Rejected" or "NoBudget" or "Unavailable"))
            return ReceiptTransition.Conflict;
        if (Status == receipt.Status || (Status is "Approved" or "Rejected" && receipt.Status == "Pending"))
            return ReceiptTransition.Ignore;
        return Status == "Submitted" || (Status == "Pending" && receipt.Status is "Approved" or "Rejected")
            ? ReceiptTransition.Apply : ReceiptTransition.Conflict;
    }
}

/// <summary>按任务类型找回原件，避免跨表复用有效凭证。</summary>
internal sealed class RewardSource(CheckinStore checkins, DailyTaskStore tasks, ActivationStore activations, CampaignStore campaigns,
    IncentiveStore incentives) : IGrowthRewardSource
{
    internal async Task<RewardState?> FindAsync(string kind, string product, Guid id, CancellationToken token)
    {
        if (kind == "Checkin")
        {
            var row = await checkins.FindAsync(product, id, token).ConfigureAwait(false);
            return row is null ? null : new(row.Reward(), row.Status, row.GrantId, row.CreatedAtUtc);
        }
        if (kind == "Activation")
        {
            var row = await activations.FindAsync(product, id, token).ConfigureAwait(false);
            return row is null ? null : new(row.Reward(), row.Status, row.GrantId, row.CreatedAtUtc);
        }
        if (kind == "Contribution")
        {
            var row = await incentives.FindAsync(product, id, token).ConfigureAwait(false);
            return row is not null && (row.Status == "Submitted" || row.GrantId.HasValue)
                ? new(row.Reward(), row.Status, row.GrantId, row.CreatedAtUtc) : null;
        }
        if (kind is not ("Login" or "Workflow" or "Learning"))
            return null;
        var task = await tasks.FindAsync(product, id, token).ConfigureAwait(false);
        return task is null || task.Kind != kind ? null : new(task.Reward(), task.Status, task.GrantId, task.CreatedAtUtc);
    }

    public async Task<VerifiedGrowthReward?> VerifyAsync(GrowthReward reward, CancellationToken token)
    {
        if (reward.TaskCode is "Checkin" or "Activation" or "Contribution")
            return (await FindAsync(reward.TaskCode, reward.ProductCode, reward.RewardId, token).ConfigureAwait(false))?.Original == reward
                ? new(reward, null) : null;
        var row = await tasks.FindAsync(reward.ProductCode, reward.RewardId, token).ConfigureAwait(false);
        if (row is null || row.Reward() != reward)
            return null;
        // 只根据已保存的原件版本回查，活动停止、归档或重新排期均不能改用新额度。
        var campaign = await campaigns.VersionAsync(row.ProductCode, row.ProgramId, row.RuleVersion, token).ConfigureAwait(false);
        if (campaign is null || campaign.Status is not ("Published" or "Stopped" or "Archived")
            || campaign.TenantId != row.TenantId || campaign.ProductCode != row.ProductCode
            || campaign.AdmissionVersion != row.AdmissionVersion || campaign.BudgetLimit < 0
            || campaign.ReviewedAtUtc is null || campaign.ReviewedAtUtc > row.OccurredAtUtc
            || row.OccurredAtUtc < campaign.StartsAtUtc || row.OccurredAtUtc >= campaign.EndsAtUtc
            || campaign.StoppedAtUtc <= row.OccurredAtUtc)
            return null;
        var amount = row.Kind switch
        {
            "Login" => campaign.LoginAmount,
            "Workflow" => campaign.WorkflowAmount,
            "Learning" => campaign.LearningAmount,
            _ => 0
        };
        return amount == row.Amount && amount > 0 ? new(reward, new(campaign.Id, campaign.BudgetLimit)) : null;
    }

    internal Task<int> ApplyAsync(RewardState row, GrowthReceipt receipt, CancellationToken token) =>
        receipt.TaskCode switch
        {
            "Checkin" => checkins.ApplyAsync(row, receipt, token),
            "Activation" => activations.ApplyAsync(row, receipt, token),
            "Contribution" => incentives.ApplyAsync(row, receipt, token),
            "Login" or "Workflow" or "Learning" => tasks.ApplyAsync(row, receipt, token),
            _ => throw new InvalidOperationException("growth.receipt.unknown_task")
        };
}
