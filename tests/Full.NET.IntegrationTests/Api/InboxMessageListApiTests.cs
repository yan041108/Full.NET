using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;

namespace Full.NET.IntegrationTests.Api;

/// <summary>站内信列表在真实双库上执行合并分页，标题 contains 使用有界时间窗。</summary>
[TestClass]
public sealed class InboxMessageListApiTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Inbox_lists_return_paged_results_and_reject_a_partial_contains_window(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync();
        using var host = factory.CreateClientForHost("localhost");
        host.DefaultRequestHeaders.Authorization = new(
            "Bearer",
            await IntegrationTestAuthHelper.LoginAsHostUserAsync(host, "admin"));

        await AssertPagedOk(host, "/api/v1/notifications/my-inbox-messages?page=1&pageSize=20");
        await AssertPagedOk(host, "/api/v1/notifications/my-inbox-messages?page=1&pageSize=20&title=notice");
        await AssertPagedOk(host, "/api/v1/notifications/my-inbox-messages/sent?page=1&pageSize=20");
        await AssertPagedOk(host, "/api/v1/notifications/my-inbox-messages/sent?page=1&pageSize=20&title=notice");

        using var partial = await host.GetAsync(
            "/api/v1/notifications/my-inbox-messages?page=1&pageSize=20&title=notice&fromUtc=2026-12-20T00:00:00Z");
        Assert.AreEqual(HttpStatusCode.BadRequest, partial.StatusCode);
    }

    private static async Task AssertPagedOk(HttpClient host, string route)
    {
        using var response = await host.GetAsync(route);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, route);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.AreEqual(JsonValueKind.Array, page.GetProperty("items").ValueKind, route);
        Assert.IsTrue(page.GetProperty("total").GetInt64() >= 0, route);
        Assert.AreEqual(1, page.GetProperty("page").GetInt32(), route);
        Assert.AreEqual(20, page.GetProperty("pageSize").GetInt32(), route);
    }
}
