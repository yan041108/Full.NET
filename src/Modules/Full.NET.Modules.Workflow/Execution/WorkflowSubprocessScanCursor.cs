using Full.NET.Abstractions.Results;
using Full.NET.Modules.Workflow.Persistence;

namespace Full.NET.Modules.Workflow.Execution;

/// <summary>满页持续向后扫描；暂停或停用租户的等待不能占住整个扫描页。</summary>
internal sealed class WorkflowSubprocessScanCursor
{
    private readonly object gate = new();
    private (DateTimeOffset? UpdatedAtUtc, Guid? Id) cursor;
    public (DateTimeOffset? UpdatedAtUtc, Guid? Id) Read() { lock (gate) return cursor; }

    /// <summary>失败的调用等待下一轮按持久状态复核。只有完整检查一页后才翻页，防止中断时遗漏页尾。</summary>
    public async Task<int> ProcessPageAsync(IReadOnlyList<WorkflowSubprocessCallRecord> rows, int take,
        Func<WorkflowSubprocessCallRecord, CancellationToken, Task<bool>> process, CancellationToken token)
    {
        var processed = 0;
        List<Exception>? failures = null;
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (await process(row, token).ConfigureAwait(false)) processed++;
            }
            catch (Exception error) when (!token.IsCancellationRequested &&
                error is not (ServiceCapacityExceededException or OutOfMemoryException))
            {
                // 子调用各自拥有事务，单项异常不能阻止同页其他父流程继续执行。
                (failures ??= []).Add(error);
            }
        }
        token.ThrowIfCancellationRequested();
        lock (gate) cursor = rows.Count == take ? (rows[^1].UpdatedAtUtc, rows[^1].Id) : (null, null);
        if (failures is not null) throw new AggregateException("Workflow subprocess calls failed.", failures);
        return processed;
    }
}
