namespace Full.NET.Abstractions.Ids;

/// <summary>
/// 生成带 UTC 时间前缀的 UUID v7（RFC 9562），用于应用侧分配数据库逻辑主键。
/// </summary>
/// <remarks>
/// 该实现直接委托给 <see cref="Guid.CreateVersion7()"/>，使用系统时钟作为时间源；
/// 同一毫秒的 ID 使用随机后缀，不保证按生成顺序排列。数据库排序还取决于存储格式和比较规则，
/// 不能用 ID 推断事务提交顺序。此实现无共享可变状态，可作为单例使用。
/// </remarks>
public sealed class GuidV7IdGenerator : IIdGenerator
{
    /// <summary>
    /// 生成一个符合 UUID v7 规范的新 <see cref="Guid"/>，其前 48 位编码当前 UTC 时间戳。
    /// </summary>
    /// <returns>带 UTC 毫秒时间前缀的新 UUID v7。</returns>
    public Guid NewId() => Guid.CreateVersion7();
}
