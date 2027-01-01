namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>权威产品已接收的连续原件批次水位。时间由平台事务记录。</summary>
public sealed record ProductReferralCheckpoint(int AdmissionVersion, DateTimeOffset CompleteThroughUtc);

/// <summary>产品风控事件只触发复核，平台保留原事件编号和机器码。</summary>
public sealed record ProductReferralRisk(Guid SourceId, string Kind, DateTimeOffset OccurredAtUtc, DateTimeOffset ReceivedAtUtc);

public sealed record ProductReferralWindow(IReadOnlyList<ProductReferralMilestone> Milestones, IReadOnlyList<ProductReferralRisk> Risks);

/// <summary>当前租户内的签名产品事实。部署绑定了生产者后，该产品只使用持久化水位。</summary>
public interface IProductReferralFeed
{
    bool IsManaged(string productCode);

    Task<IReadOnlyList<ProductReferralCheckpoint>> CheckpointsAsync(string productCode, CancellationToken token);

    Task<ProductReferralWindow> WindowAsync(string productCode, int admissionVersion, Guid userId, Guid participantId,
        DateTimeOffset fromUtc, DateTimeOffset throughUtc, CancellationToken token);
}
