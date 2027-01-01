using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Workflow.Features.ManageMyTodos;

/// <summary>事务外定位待办或候选池时，仅对数据库死锁重试只读查询。</summary>
internal static class WorkflowTodoPreflightRead
{
    internal static async Task<T> ExecuteAsync<T>(Func<Task<T>> read, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return await read().ConfigureAwait(false);
            }
            catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.Deadlock && attempt < 2)
            {
                // Dapper 已记录失败语句；重读后仍由实例锁内的正式流程检查状态与回执。
                await Task.Delay(TimeSpan.FromMilliseconds(25 * (attempt + 1)), token).ConfigureAwait(false);
            }
        }
    }
}
