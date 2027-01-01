namespace Full.NET.Modules.Tenancy.Contracts;

/// <summary>产品方核实的首次成功注册原件。成员加入、登录与首次激活不代表此次事实。</summary>
/// <param name="Id">产品侧不可变注册原件标识。</param>
/// <param name="TenantId">产品所属租户。</param>
/// <param name="ProductCode">所属产品编码。</param>
/// <param name="UserId">首次注册账号。</param>
/// <param name="ParticipantId">产品内稳定参与者标识。</param>
/// <param name="RegisteredAtUtc">产品首次注册提交成功时间。</param>
public sealed record ProductRegistration(Guid Id, Guid TenantId, string ProductCode, Guid UserId,
    Guid ParticipantId, DateTimeOffset RegisteredAtUtc);

/// <summary>按当前可信租户查询不可变的首次注册证明。缺失或冲突时不推断新客资格。</summary>
public interface IProductRegistrationSource
{
    /// <summary>读取本地证明快照，缺失或冲突时返回空。此调用不得启动数据库事务或执行网络读写。</summary>
    /// <param name="productCode">产品编码。</param>
    /// <param name="participantId">已核实的参与者标识。</param>
    ProductRegistration? Find(string productCode, Guid participantId);
}
