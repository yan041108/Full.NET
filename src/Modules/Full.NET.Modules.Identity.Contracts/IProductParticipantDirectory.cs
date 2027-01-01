namespace Full.NET.Modules.Identity.Contracts;

/// <summary>身份方核实的一对产品账号和参与者标识。旧账号仅用于核对首次资格。</summary>
/// <param name="UserId">产品账号标识。</param>
/// <param name="ParticipantId">产品内的参与者标识。</param>
public sealed record ProductIdentity(Guid UserId, Guid ParticipantId);

/// <summary>同一产品的完整身份归并证明，只有保留账号可以承接后续的新事实。</summary>
/// <param name="Current">当前已核实的账号。</param>
/// <param name="MergedFrom">已经合并的历史身份，不含保留账号。</param>
public sealed record VerifiedParticipant(ProductIdentity Current, IReadOnlyList<ProductIdentity> MergedFrom);

/// <summary>提供当前租户的产品身份凭证。关联不明、合并中或超过留存期限均须暂停首次奖励。</summary>
public interface IProductParticipantDirectory
{
    /// <summary>只返回有效且互不重叠的证明，不根据手机号、设备或展示名推断。</summary>
    /// <param name="productCode">已授权的产品。</param>
    /// <returns>按保留账号标识索引的证明，不得用历史账号发起新的申请。</returns>
    IReadOnlyDictionary<Guid, VerifiedParticipant> Verified(string productCode);
}
