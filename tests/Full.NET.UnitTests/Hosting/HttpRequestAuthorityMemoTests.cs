using Full.NET.Hosting.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.UnitTests.Hosting;

/// <summary>权威读复用只能发生在当前 HTTP 请求内；无请求上下文时不得保存结果。</summary>
[TestClass]
public sealed class HttpRequestAuthorityMemoTests
{
    [TestMethod]
    public void Same_http_context_reuses_stored_authority_result()
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var memo = new HttpRequestAuthorityMemo(accessor);
        var key = new object();

        memo.SetValue(key, true);

        Assert.IsTrue(memo.TryGetValue(key, out bool cached));
        Assert.IsTrue(cached);
    }

    [TestMethod]
    public void Independent_authorization_scopes_do_not_share_results_within_one_request()
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        using var services = new ServiceCollection().AddSingleton<IHttpContextAccessor>(accessor)
            .AddScoped<HttpRequestAuthorityMemo>().BuildServiceProvider();
        using var request = services.CreateScope();
        var entry = request.ServiceProvider.GetRequiredService<HttpRequestAuthorityMemo>();
        var key = new object();
        entry.SetValue(key, true);

        using var commit = services.CreateScope();
        var recheck = commit.ServiceProvider.GetRequiredService<HttpRequestAuthorityMemo>();
        Assert.IsFalse(recheck.TryGetValue(key, out bool _));
        recheck.SetValue(key, false);
        Assert.IsTrue(commit.ServiceProvider.GetRequiredService<HttpRequestAuthorityMemo>().TryGetValue(key, out bool revoked));
        Assert.IsFalse(revoked);
        Assert.IsTrue(entry.TryGetValue(key, out bool original));
        Assert.IsTrue(original);
    }

    [TestMethod]
    public void Missing_http_context_does_not_store_or_reuse_results()
    {
        var memo = new HttpRequestAuthorityMemo(new HttpContextAccessor());
        var key = new object();

        memo.SetValue(key, true);

        Assert.IsFalse(memo.TryGetValue(key, out bool cached));
        Assert.IsFalse(cached);
    }

    [TestMethod]
    public void Different_http_contexts_do_not_share_authority_results()
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var memo = new HttpRequestAuthorityMemo(accessor);
        var key = new object();
        memo.SetValue(key, "first");

        accessor.HttpContext = new DefaultHttpContext();

        Assert.IsFalse(memo.TryGetValue(key, out string? cached));
        Assert.IsNull(cached);
    }
}
