namespace Full.NET.Abstractions.Ids;

/// <summary>
/// 为新实体或消息分配应用侧 UUID 标识，不依赖数据库生成主键。
/// </summary>
/// <remarks>
/// 不同实体或消息分别分配标识。同一对象在重试、引用和持久化时沿用已分配的标识，
/// 不要为每次尝试重新生成。此契约不保证单调顺序。
/// </remarks>
public interface IIdGenerator
{
    /// <summary>
    /// 生成一个新的全局唯一标识符。
    /// </summary>
    /// <returns>全局唯一的 <see cref="Guid"/>。</returns>
    Guid NewId();
}
