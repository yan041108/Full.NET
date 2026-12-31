using Microsoft.AspNetCore.Http;

namespace Full.NET.Hosting.Security;

/// <summary>
/// 仅在同一 HTTP 请求的同一依赖注入作用域内复用权威读取结果。结果只写入当前 <see cref="HttpContext.Items"/>，
/// 不进入 FusionCache，也不跨请求保留。没有 HttpContext 时不保存任何值，后台作用域仍每次回源。
/// </summary>
/// <param name="accessor">当前 HTTP 请求访问器；无请求时读取失败且写入被忽略。</param>
public sealed class HttpRequestAuthorityMemo(IHttpContextAccessor accessor)
{
    // 独立授权作用域仍能看到原请求的 Items。提交前的复核必须重新读取会话、权限与租户状态。
    private readonly object scopeKey = new();
    private readonly AsyncLocal<bool> freshRead = new();

    /// <summary>在一次权威复核期间回源，保留同一请求其他执行路径的快照。</summary>
    /// <param name="read">要回源执行的权威读取。</param>
    public async Task<T> ReadFreshAsync<T>(Func<Task<T>> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var previous = freshRead.Value;
        freshRead.Value = true;
        try { return await read().ConfigureAwait(false); }
        finally { freshRead.Value = previous; }
    }

    /// <summary>读取当前请求已保存的权威结果；无请求上下文或尚未写入时返回 false。</summary>
    /// <param name="key">请求内唯一键；同一请求中相同权威读取必须使用同一键。</param>
    /// <param name="value">命中时返回已保存结果；未命中时为默认值。</param>
    /// <returns>当前请求已保存且类型匹配时返回 <see langword="true"/>。</returns>
    public bool TryGetValue<T>(object key, out T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        var items = freshRead.Value ? null : accessor.HttpContext?.Items;
        if (items is not null && items.TryGetValue((scopeKey, key), out var raw) && raw is T typed)
        {
            value = typed;
            return true;
        }

        value = default!;
        return false;
    }

    /// <summary>把权威结果写入当前请求；无请求上下文时忽略，避免后台作用域误复用。</summary>
    /// <param name="key">请求内唯一键。</param>
    /// <param name="value">已完成的权威结果；禁止写入 <see langword="null"/>。</param>
    public void SetValue(object key, object value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        var items = freshRead.Value ? null : accessor.HttpContext?.Items;
        if (items is not null)
        {
            items[(scopeKey, key)] = value;
        }
    }
}
