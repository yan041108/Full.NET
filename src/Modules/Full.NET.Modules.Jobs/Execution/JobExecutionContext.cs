namespace Full.NET.Modules.Jobs.Execution;

/// <summary>单次任务执行上下文；由 Runner 在领取后构造并传给执行器。</summary>
/// <remarks>这是传给进程内执行器的上下文，不是领取凭据；同一执行记录可因重试或租约恢复被多次调用。</remarks>
/// <param name="ExecutionId">执行记录的稳定标识；同一记录的重试保持不变，不是尝试标识。</param>
/// <param name="JobDefinitionId">关联的作业定义标识。</param>
/// <param name="JobKey">作业稳定业务键；用于跨模块事件与审计关联。</param>
/// <param name="HandlerKind">执行器稳定机器码，取值自 JobHandlerKinds。</param>
/// <param name="ArgsJson">Runner 读取的作业定义参数；执行器按 HandlerKind 反序列化，可为 <see langword="null"/>。</param>
/// <param name="TriggerKind">触发方式稳定机器码，取值自 JobTriggerKinds。</param>
public sealed record JobExecutionContext(
    Guid ExecutionId,
    Guid JobDefinitionId,
    string JobKey,
    string HandlerKind,
    string? ArgsJson,
    string TriggerKind)
{
    /// <summary>数据库领取次数，首次为 1，重新排期和过期租约接管都会增加该计数。</summary>
    internal int AttemptCount { get; init; } = 1;
}
