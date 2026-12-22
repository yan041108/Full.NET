using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;

namespace Full.NET.IntegrationTests.Api;

/// <summary>报表定义列表在真实双库上通过同一往返返回分页结果。</summary>
[TestClass]
public sealed class ReportingDefinitionListApiTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Definition_list_returns_a_paged_result_from_query_multiple(DatabaseProvider provider)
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

        using var response = await host.GetAsync("/api/v1/reporting/definitions?page=1&pageSize=20");
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.AreEqual(JsonValueKind.Array, page.GetProperty("items").ValueKind);
        Assert.IsTrue(page.GetProperty("total").GetInt64() >= 0);
        Assert.AreEqual(1, page.GetProperty("page").GetInt32());
        Assert.AreEqual(20, page.GetProperty("pageSize").GetInt32());
    }
}
