using Full.NET.Abstractions.Results;

namespace Full.NET.Abstractions.Messaging;

/// <summary>
/// 命令级事务协调器：把多个命令写操作包裹在同一个本地数据库事务中，
/// 保证业务状态变更与 Outbox 写入的原子提交。
/// </summary>
/// <remarks>
/// 最外层操作负责开启并结束事务，嵌套操作共享当前事务，不得自行提交。
/// 嵌套操作异常退出后，即使外层捕获异常，所属事务也不能提交。
/// 操作委托不得自行管理连接或事务。
/// </remarks>
public interface ICommandTransaction
{
    /// <summary>
    /// 在事务内异步执行指定操作；最外层仅在委托正常返回且未取消时提交。
    /// </summary>
    /// <typeparam name="T">操作返回值类型。</typeparam>
    /// <param name="action">需要在事务中执行的异步委托。</param>
    /// <param name="cancellationToken">用于取消事务与操作的令牌。</param>
    /// <returns><paramref name="action"/> 的返回结果。</returns>
    /// <remarks>如果失败以 <see cref="Result{T}"/> 返回而不是抛出异常，请使用 <see cref="ExecuteResultAsync{T}"/>，由其处理回滚。</remarks>
    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken);

    /// <summary>
    /// 在当前作用域事务内执行 Result 操作；失败结果必须回滚，参与已有事务时使所属事务不可提交。
    /// </summary>
    /// <typeparam name="T">成功时的值类型。</typeparam>
    /// <param name="action">需要在事务中执行的异步 Result 委托。</param>
    /// <param name="cancellationToken">用于取消事务与操作的令牌。</param>
    /// <returns>封装成功值或错误的结果实例。</returns>
    async Task<Result<T>> ExecuteResultAsync<T>(
        Func<CancellationToken, Task<Result<T>>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ExecuteAsync(async token =>
            {
                var result = await action(token).ConfigureAwait(false);
                return result.IsSuccess ? result : throw new CommandResultRollbackException<T>(result);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (CommandResultRollbackException<T> rollback)
        {
            return rollback.Result;
        }
    }
}

/// <summary>默认事务适配内部信号：失败结果必须先通过异常路径回滚，再还原结果。</summary>
internal sealed class CommandResultRollbackException<T>(Result<T> result) : Exception
{
    public Result<T> Result { get; } = result;
}
