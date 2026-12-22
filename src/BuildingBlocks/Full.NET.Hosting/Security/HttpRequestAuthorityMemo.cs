using Microsoft.AspNetCore.Http;

namespace Full.NET.Hosting.Security;

/// <summary>
/// 在单个 HTTP 请求内复用权威读取结果。结果只写入当前 <see cref="HttpContext.Items"/>，
/// 不进入 FusionCache，也不跨请求保留。没有 HttpContext 时不保存任何值，后台作用域仍每次回源。
/// </summary>
/// <param name="accessor">当前 HTTP 请求访问器；无请求时读取失败且写入被忽略。</param>
public sealed class HttpRequestAuthorityMemo(IHttpContextAccessor accessor)
{
    /// <summary>读取当前请求已保存的权威结果；无请求上下文或尚未写入时返回 false。</summary>
    /// <param name="key">请求内唯一键；同一请求中相同权威读取必须使用同一键。</param>
    /// <param name="value">命中时返回已保存结果；未命中时为默认值。</param>
    /// <returns>当前请求已保存且类型匹配时返回 <see langword="true"/>。</returns>
    public bool TryGetValue<T>(object key, out T value)
    {
        ArgumentNullException.ThrowIfNull(key);
        var items = accessor.HttpContext?.Items;
        if (items is not null && items.TryGetValue(key, out var raw) && raw is T typed)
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
        var items = accessor.HttpContext?.Items;
        if (items is not null)
        {
            items[key] = value;
        }
    }
}
