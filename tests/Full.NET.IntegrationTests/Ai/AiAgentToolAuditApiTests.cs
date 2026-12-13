using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Ai.Contracts;

namespace Full.NET.IntegrationTests.Ai;

/// <summary>在两个真实提供程序上执行调用审计的总数和分页语句，目录读取权不包含调用审计。</summary>
[TestClass]
public sealed class AiAgentToolAuditApiTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.SqlServer)]
    public async Task Tool_audit_requires_its_own_permission_and_supports_paging(DatabaseProvider provider)
    {
        var database = provider == DatabaseProvider.MySql
            ? await SharedDatabaseFixture.CreateMySqlDatabaseAsync()
            : await SharedDatabaseFixture.CreateSqlServerDatabaseAsync();
        using var factory = new FullNetApiFactory(provider, database);
        await factory.InitializeAsync();
        using var client = factory.CreateClientForHost("localhost");
        const string path = "/api/v1/ai/agent-tool-calls";
        var reader = await factory.CreateHostIdentityAsync($"catalog-{Guid.NewGuid():N}", [AiAgentToolPermissions.CatalogRead]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reader.AccessToken);
        using var denied = await client.GetAsync(path);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);

        var auditor = await factory.CreateHostIdentityAsync($"audit-{Guid.NewGuid():N}", [AiAgentToolPermissions.CallsRead]);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auditor.AccessToken);
        using var first = await client.GetAsync(path + "?page=1&pageSize=20");
        Assert.AreEqual(HttpStatusCode.OK, first.StatusCode, await first.Content.ReadAsStringAsync());
        using var filtered = await client.GetAsync(path + "?page=2&pageSize=5&toolName=qa.missing&statusKey=failed");
        Assert.AreEqual(HttpStatusCode.OK, filtered.StatusCode, await filtered.Content.ReadAsStringAsync());
        using var json = JsonDocument.Parse(await filtered.Content.ReadAsStringAsync());
        Assert.AreEqual(2, json.RootElement.GetProperty("page").GetInt32());
        Assert.AreEqual(5, json.RootElement.GetProperty("pageSize").GetInt32());
        Assert.AreEqual(0L, json.RootElement.GetProperty("total").GetInt64());
        Assert.AreEqual(0, json.RootElement.GetProperty("items").GetArrayLength());
    }
}
