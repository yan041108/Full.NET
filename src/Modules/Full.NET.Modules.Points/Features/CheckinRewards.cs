using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using static Full.NET.Modules.Points.Persistence.PointsStore;

namespace Full.NET.Modules.Points.Features;

/// <summary>只向可信调用方提供计划范围，不泄露他人的余额或预算。</summary>
internal sealed class PointsProgramReader(PointsStore store, ICurrentTenant tenant) : IPointsProgramReader
{
    public async Task<CurrentPointsProgram?> GetCurrentAsync(string productCode, int admissionVersion, CancellationToken token)
    {
        if (tenant.Id is not Guid tenantId)
            return null;
        var row = await store.OneAsync<ProgramRow>(PointsSql.CurrentProgram,
            Parameters(productCode, ("SlotId", tenantId)), token).ConfigureAwait(false);
        return row is null ? null : new(row.Id, row.Status == "Active" && row.AdmissionVersion == admissionVersion, row.Version);
    }

    public async Task<RewardProgramScope?> GetRewardScopeAsync(string productCode, Guid programId, CancellationToken token)
    {
        if (tenant.Id is not Guid tenantId || programId == Guid.Empty)
            return null;
        var row = await store.OneAsync<ProgramRow>(PointsSql.ProgramById,
            Parameters(productCode, ("ProgramId", programId)), token).ConfigureAwait(false);
        if (row is null || row.ProductCode != productCode || row.TenantId != tenantId)
            return null;

        // 计划切换后原件仍归属旧槽位。当前槽位可以为空，不能以最新计划代替指定计划。
        return row.Status switch
        {
            "Active" or "Paused" when row.SlotId == tenantId => RewardProgramScope.Current,
            "Clearing" or "Archived" when row.SlotId == programId => RewardProgramScope.Historical,
            _ => null
        };
    }

    public async Task<GrowthLookup> InspectAsync(GrowthReward reward, CancellationToken token)
    {
        if (tenant.Id != reward.TenantId || !PointsService.IsGrowth(reward.TaskCode))
            return new(true, null);
        var row = await store.OneAsync<RequestRow>(PointsSql.RequestByKey,
            Parameters(reward.ProductCode, ("ProgramId", reward.ProgramId), ("RequestId", reward.RewardId)), token)
            .ConfigureAwait(false);
        if (row is null)
            return new(false, null);
        if (row.TenantId != reward.TenantId || row.ProductCode != reward.ProductCode || row.ProgramId != reward.ProgramId
            || row.OperationKind != reward.TaskCode || row.UserId != reward.UserId || row.Amount != reward.Amount
            || row.CreatedById != reward.UserId || row.AdmissionVersion != reward.AdmissionVersion
            || row.OriginalId.HasValue || row.Reason != PointsService.GrowthReason(reward))
            return new(true, null);
        return new(false, new(row.TenantId, row.ProductCode, row.ProgramId, row.UserId, row.RequestId,
            row.Id, row.Amount, row.Status, row.OperationKind));
    }

    public async Task<bool> VerifyAsync(GrowthReceipt receipt, CancellationToken token)
    {
        if (tenant.Id != receipt.TenantId)
            return false;
        var row = await store.OneAsync<RequestRow>(PointsSql.RequestByKey,
            Parameters(receipt.ProductCode, ("ProgramId", receipt.ProgramId), ("RequestId", receipt.RewardId)), token)
            .ConfigureAwait(false);
        return row is not null && row.OperationKind == receipt.TaskCode && PointsService.IsGrowth(receipt.TaskCode) && row.Id == receipt.GrantId && row.UserId == receipt.UserId
            && row.Amount == receipt.Amount && (row.Status == receipt.Status
                || (receipt.Status == "Pending" && row.Status is "Approved" or "Rejected"));
    }
}

/// <summary>仅在组合根选中 Growth 时注册。回执与预占、审批结果使用相同积分事务。</summary>
internal sealed class GrowthReceiptWriter(IOutboxWriter outbox)
{
    internal Task PublishAsync(RequestRow row, string status, CancellationToken token) =>
        outbox.AddAsync(GrowthRewardEvents.Changed, 1, new GrowthReceipt(row.TenantId, row.ProductCode,
            row.ProgramId, row.UserId, row.RequestId, row.Id, row.Amount, status, row.OperationKind),
            IntegrationEventMetadata.Create(row.RequestId.ToString("D"), "fullnet.points"), token);
}

/// <summary>先在积分事务外核对增长任务原件，事务内以增长任务主键唯一受理。消息重复时复用原结果。</summary>
internal sealed class GrowthRewardHandler(IIntegrationEventSerializer serializer, ICurrentTenant tenant,
    IProductAdmission products, IGrowthRewardSource source, PointsService points) : IIntegrationEventHandler
{
    public string EventType => GrowthRewardEvents.Requested;
    public int SchemaVersion => 1;
    public IntegrationEventIdempotencyStrategy IdempotencyStrategy => IntegrationEventIdempotencyStrategy.NaturallyIdempotent;

    public async Task HandleAsync(IntegrationEventContext context, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        var reward = serializer.Deserialize<GrowthReward>(payload);
        if (context.MessageType != EventType || context.SchemaVersion != SchemaVersion || context.MessageId == Guid.Empty
            || reward.TenantId == Guid.Empty || reward.TenantId != tenant.Id || reward.TenantId != context.TenantId
            || reward.ProgramId == Guid.Empty || reward.RewardId == Guid.Empty || reward.UserId == Guid.Empty
            || !PointsService.IsGrowth(reward.TaskCode) || reward.Amount is <= 0 or > 103
            || (reward.TaskCode is "Login" or "Workflow" && reward.Amount is < 1 or > 4)
            || (reward.TaskCode == "Learning" && reward.Amount != 3)
            || (reward.TaskCode == "Activation" && reward.Amount != 50) || reward.AdmissionVersion < 1
            || await source.VerifyAsync(reward, cancellationToken).ConfigureAwait(false) is not { } verified
            || verified.Original != reward)
            throw new InvalidOperationException("points.growth_reward.invalid_source");

        bool IsAdmitted() => products.MaintenanceScopes().Any(x => x.TenantId == reward.TenantId
            && x.ProductCode == reward.ProductCode && x.Version == reward.AdmissionVersion && x.Users.Contains(reward.UserId));
        var result = await points.AcceptGrowthAsync(verified, IsAdmitted, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
            throw new InvalidOperationException("points.growth_reward.retry_required");
    }

    public Task HandleAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("points.growth_reward.context_required");
}
