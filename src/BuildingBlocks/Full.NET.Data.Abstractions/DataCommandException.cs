namespace Full.NET.Data.Abstractions;

/// <summary>
/// 表示数据执行边界已经识别、可由业务用例安全处理的命令失败。
/// </summary>
/// <param name="kind">与具体驱动无关的失败类别。</param>
/// <param name="innerException">保留用于诊断的原始驱动异常；不得把其详情直接返回给客户端。</param>
public sealed class DataCommandException(
    DataCommandFailureKind kind,
    Exception innerException)
    : Exception("The data command failed.", innerException)
{
    /// <summary>
    /// 获取当前命令失败的稳定分类；业务层可据此决定幂等恢复、重试或直接抛出 409。
    /// </summary>
    public DataCommandFailureKind Kind { get; } = kind;

    /// <summary>区分驱动原始故障与已分类的命令异常，保持调用方既有重试范围。</summary>
    /// <param name="exception">待检查的异常实例；不会递归展开内部异常。</param>
    /// <returns>异常本身继承自 <see cref="System.Data.Common.DbException"/> 时返回 <see langword="true"/>。</returns>
    /// <remarks>本判断不表示错误可重试。操作幂等性与重试上限仍由用例控制。</remarks>
    public static bool IsProviderException(Exception exception) => exception is System.Data.Common.DbException;
}

/// <summary>
/// 定义不暴露具体数据库 Provider 的稳定命令失败类别，用于 <see cref="DataCommandException"/>
/// 将驱动异常映射为业务层可决策的枚举值。
/// </summary>
/// <remarks>
/// 新增失败类别时需同步更新所有 Provider 特定的异常转换器：
/// 驱动使用各自的错误编号或 SQLSTATE。分类成功后保留原始异常作为内部异常，
/// 未识别的错误不强行归类。
/// </remarks>
public enum DataCommandFailureKind
{
    /// <summary>
    /// 唯一约束冲突：INSERT / UPDATE 目标行违反 UNIQUE INDEX（含 PRIMARY KEY）。
    /// </summary>
    /// <remarks>
    /// 业务层可据此安全触发幂等恢复逻辑：先按冲突键查现有行，若语义等价则返回成功，
    /// 否则抛出领域级冲突异常转化为 HTTP 409。禁止通过捕获通用 Exception 代替本分类。
    /// </remarks>
    UniqueConstraint = 1,

    /// <summary>
    /// 数据库检测到死锁并拒绝语句或事务；不得假设所有驱动都已回滚整个事务。
    /// </summary>
    /// <remarks>
    /// 调用方只能在整个事务单元可安全重放时执行有界重试，禁止仅重试事务中的单条命令，
    /// 否则可能破坏前置校验、写入与后置读取之间的一致性。
    /// </remarks>
    Deadlock = 2,

    /// <summary>明确的行值不合法：非空、外键/检查约束或字段长度失败；不包含连接、超时或未知错误。</summary>
    InvalidValue = 3,

    /// <summary>数据库拒绝在指定等待时间内获取锁；重试前必须结束本次事务。</summary>
    LockWaitExpired = 4,
}
