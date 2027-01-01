namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>核实后由产品服务记录的里程碑种类。一次普通登录不能替代活跃日或核心业务成功。</summary>
public enum ProductReferralMilestoneKind
{
    /// <summary>产品首次激活。</summary>
    FirstActivation = 1,

    /// <summary>产品首次确认一种联系方式，事实中不携带联系方式。</summary>
    ContactVerified = 2,

    /// <summary>产品基础设置完成。</summary>
    BasicSetup = 3,

    /// <summary>产品核实的核心任务成功。</summary>
    CoreTask = 4,

    /// <summary>产品核实的独立进阶任务成功。</summary>
    AdvancedTask = 5,

    /// <summary>产品认可的有效活跃事实，增长侧按活动日去重。</summary>
    ActiveDay = 6
}

/// <summary>稳定产品事实。收件时间由可信产品服务记录，用于裁决迟到事实。</summary>
public sealed record ProductReferralMilestone(Guid Id, Guid UserId, Guid ParticipantId,
    ProductReferralMilestoneKind Kind, DateTimeOffset OccurredAtUtc, DateTimeOffset ReceivedAtUtc);

/// <summary>可信快照覆盖指定租户、产品和准入版本内完整截止时间前收到的事实。</summary>
public sealed record ProductReferralMilestoneFeed(Guid TenantId, string ProductCode, int AdmissionVersion,
    DateTimeOffset CompleteThroughUtc, IReadOnlyList<ProductReferralMilestone> Facts);

/// <summary>可由产品权威源实现的只读契约。快照按当前租户隔离，调用方不提交原件或水位。</summary>
public interface IProductReferralMilestoneSource
{
    /// <summary>一次读取当前租户指定产品的各准入版本。冲突、缺失或不可核实的快照不返回。</summary>
    IReadOnlyList<ProductReferralMilestoneFeed> Read(string productCode);
}
