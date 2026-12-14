namespace Full.NET.Data.Abstractions;

/// <summary>仅供独立权威授权边界使用的连接预留，不提高普通业务查询或 Worker 操作的优先级。</summary>
public interface IDatabaseAuthorizationReadScope
{
    /// <summary>当前宿主和连接池配置是否允许事务外独立授权；不代表此刻已有可用连接。</summary>
    bool HasIndependentReadCapacity { get; }

    /// <summary>当前独立数据作用域是否正在读取权威授权，供边界保留容量拒绝语义。</summary>
    bool IsActive { get; }

    /// <summary>在独立数据作用域内进入授权预留；未配置容量时立即拒绝，不回退普通或 Worker 通道。</summary>
    /// <returns>调用方持有并按后进先出释放的范围句柄；句柄本身不占用连接。</returns>
    /// <exception cref="Full.NET.Abstractions.Results.ServiceCapacityExceededException">当前宿主或连接池配置不支持独立授权读取。</exception>
    IDisposable Enter();
}
