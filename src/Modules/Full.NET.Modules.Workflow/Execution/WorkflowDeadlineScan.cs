using Full.NET.Abstractions.Results;
using Full.NET.Modules.Workflow.Persistence;
using Microsoft.Extensions.Logging;

namespace Full.NET.Modules.Workflow.Execution;

/// <summary>按记录类型分开保存 Worker 的扫描位置。游标只用于调度，事务内仍须重新验证记录。</summary>
internal sealed class WorkflowDeadlineScan<TRow>(ILogger<WorkflowDeadlineScan<TRow>> logger)
    where TRow : IWorkflowDeadlineRow
{
    private readonly object sync = new();
    private (DateTimeOffset Due, Guid Id)? after;

    /// <summary>使用数据库返回的时间与标识作为复合游标，首次查询和尾页回绕均绑定空标识。</summary>
    public Dictionary<string, object?> Parameters(DateTimeOffset now, int batchSize, string limit = "Take")
    {
        (DateTimeOffset Due, Guid Id)? position;
        lock (sync) position = after;
        return WorkflowSqlParameters.Create(("Now", now), (limit, batchSize), ("HasAfter", position is null ? 0 : 1),
            ("AfterDueAtUtc", position?.Due ?? now), ("AfterId", position?.Id));
    }

    /// <summary>逐条处理，各自独立提交。失败项等待回绕后重新判断，不在当前事务中重试。</summary>
    /// <returns>实际完成的记录数。仅扫描到的无效、停用或并发失效记录不触发立即轮询。</returns>
    public async Task<int> ProcessAsync(IReadOnlyList<TRow> rows, int batchSize,
        Func<TRow, CancellationToken, Task<bool>> process, CancellationToken token)
    {
        var completed = 0;
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (await process(row, token).ConfigureAwait(false)) completed++;
            }
            catch (Exception error) when (!token.IsCancellationRequested &&
                error is not (ServiceCapacityExceededException or OutOfMemoryException))
            {
                logger.LogError(error, "Workflow deadline processing failed for {StepId}.", row.Id);
            }
        }

        // 按扫描行数翻页，避免一整页暂时无法执行的记录阻塞后续节点。中断时不越过未处理的页尾。
        token.ThrowIfCancellationRequested();
        lock (sync) after = rows.Count == batchSize ? (rows[^1].DueAtUtc, rows[^1].Id) : null;
        return completed;
    }
}
