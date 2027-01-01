namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>由产品方确认的课程完成原件。只提供完成事实，奖励规则由增长模块确定。</summary>
/// <param name="Id">租户内不可复用的完成凭证。</param>
/// <param name="TenantId">原件所属租户。</param>
/// <param name="ProductCode">产品编码。</param>
/// <param name="UserId">实际完成账号。</param>
/// <param name="CourseId">课程标识。</param>
/// <param name="AdmissionVersion">发生时的开通版本。</param>
/// <param name="OccurredAtUtc">完成时间。</param>
public sealed record ProductLearning(Guid Id, Guid TenantId, string ProductCode, Guid UserId,
    Guid CourseId, int AdmissionVersion, DateTimeOffset OccurredAtUtc);

/// <summary>只在已验证的租户内读取受控课程完成清单。</summary>
public interface IProductLearningSource
{
    /// <summary>读取指定产品和准入版本的完成原件。</summary>
    /// <param name="productCode">当前产品编码。</param>
    /// <param name="admissionVersion">当前开通版本。</param>
    /// <returns>已排除凭证冲突的完成事实。</returns>
    IReadOnlyList<ProductLearning> List(string productCode, int admissionVersion);
}
