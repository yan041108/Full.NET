namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>产品方确认为新客的首次激活原件，成员激活与普通登录均不能替代。</summary>
/// <param name="Id">产品侧稳定业务标识。</param>
/// <param name="TenantId">开通租户。</param>
/// <param name="ProductCode">产品编码。</param>
/// <param name="UserId">激活账号。</param>
/// <param name="ParticipantId">产品范围内稳定参与者标识。</param>
/// <param name="AdmissionVersion">发生时开通版本。</param>
/// <param name="OccurredAtUtc">实际激活时间。</param>
public sealed record ProductActivation(Guid Id, Guid TenantId, string ProductCode, Guid UserId,
    Guid ParticipantId, int AdmissionVersion, DateTimeOffset OccurredAtUtc);

/// <summary>产品侧独立确认的首次激活事实源，按当前可信租户读取。</summary>
public interface IProductActivationSource
{
    /// <summary>列出指定产品和准入版本内唯一、有效的首次激活原件。</summary>
    /// <param name="productCode">当前产品。</param>
    /// <param name="admissionVersion">准入版本。</param>
    /// <returns>仅返回未发生业务键冲突的有效事实。</returns>
    IReadOnlyList<ProductActivation> List(string productCode, int admissionVersion);
}
