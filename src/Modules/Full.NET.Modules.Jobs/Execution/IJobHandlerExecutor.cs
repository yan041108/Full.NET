namespace Full.NET.Modules.Jobs.Execution;

/// <summary>按稳定 HandlerKind 注册并由 Runner 调用的任务执行扩展点。</summary>
public interface IJobHandlerExecutor
{
    /// <summary>执行器对应的稳定 HandlerKind，用于任务路由匹配。</summary>
    string HandlerKind { get; }

    /// <summary>执行一次领取对应的任务，按 <see cref="HandlerKind"/> 解析参数。</summary>
    /// <param name="context">单次任务执行上下文，包含执行标识、作业定义、HandlerKind、参数 JSON 与触发方式等。</param>
    /// <param name="cancellationToken">用于取消任务执行的令牌。</param>
    /// <returns>表示本次处理完成的任务；执行状态由 Runner 按当前租约另行写入。</returns>
    /// <exception cref="RetryableJobException">发生瞬时失败，且再次执行不会造成不安全的副作用。</exception>
    /// <remarks>重试或租约恢复可能再次传入同一执行标识；有副作用的实现必须考虑重复执行并响应取消。</remarks>
    Task ExecuteAsync(
        JobExecutionContext context,
        CancellationToken cancellationToken);
}
