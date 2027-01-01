namespace Full.NET.Modules.Workflow.Contracts;

/// <summary>在当前租户内核实指定定义版本的已完成实例。</summary>
public interface IWorkflowCompletionEvidence
{
    /// <summary>核实实际发起人和业务标识，返回实例记录中的完成时间。</summary>
    /// <param name="fact">待核实的完成通知。</param>
    /// <param name="definitionVersionId">允许参加的已发布定义版本标识。</param>
    /// <param name="token">取消令牌。</param>
    /// <returns>实例不匹配或未完成时为空。</returns>
    Task<DateTimeOffset?> FindAsync(WorkflowInstanceCompletedIntegrationEvent fact, Guid definitionVersionId, CancellationToken token);
}
