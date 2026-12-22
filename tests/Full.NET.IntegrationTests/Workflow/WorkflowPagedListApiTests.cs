using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;

namespace Full.NET.IntegrationTests.Workflow;

/// <summary>工作流实例、待办、历史与认领池列表在真实双库上通过同一往返返回分页结果。</summary>
[TestClass]
public sealed class WorkflowPagedListApiTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Paged_lists_return_query_multiple_results(DatabaseProvider provider)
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

        // 空库也必须成功执行 COUNT 与 LIST 的合并语句，避免只在有数据时才暴露驱动差异。
        string[] routes =
        [
            "/api/v1/workflow/instances?page=1&pageSize=20",
            "/api/v1/workflow/instances/mine?page=1&pageSize=20",
            "/api/v1/workflow/todos/mine?page=1&pageSize=20",
            "/api/v1/workflow/todos/mine/history?page=1&pageSize=20",
            "/api/v1/workflow/claim-pools?page=1&pageSize=20",
        ];
        foreach (var route in routes)
        {
            using var response = await host.GetAsync(route);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, route);
            var page = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.AreEqual(JsonValueKind.Array, page.GetProperty("items").ValueKind, route);
            // 认领池分页契约使用 totalCount，其余列表使用标准 total。
            var totalProperty = route.Contains("claim-pools", StringComparison.Ordinal) ? "totalCount" : "total";
            Assert.IsTrue(page.GetProperty(totalProperty).GetInt64() >= 0, route);
            Assert.AreEqual(1, page.GetProperty("page").GetInt32(), route);
            Assert.AreEqual(20, page.GetProperty("pageSize").GetInt32(), route);
        }
    }
}
