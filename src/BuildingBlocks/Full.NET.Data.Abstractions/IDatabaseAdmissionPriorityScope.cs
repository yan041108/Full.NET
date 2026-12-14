namespace Full.NET.Data.Abstractions;

/// <summary>
/// 为必须在数据库压力下完成的 Worker 续租与终态写入声明关键准入范围。
/// </summary>
/// <remarks>
/// 业务模块不得使用此接口提高普通查询优先级；它只允许宿主可靠性边界消费部署时显式保留的连接配额。
/// </remarks>
public interface IDatabaseAdmissionPriorityScope
{
    /// <summary>进入可嵌套的关键数据库操作范围。</summary>
    /// <returns>
    /// 关键范围句柄；调用方应在操作结束时释放，嵌套范围按进入的逆序释放。
    /// </returns>
    /// <remarks>句柄仅声明后续连接申请的准入类别，不直接持有连接或配额；泄漏句柄会使后续操作仍被标记为关键操作。</remarks>
    IDisposable EnterCritical();
}
