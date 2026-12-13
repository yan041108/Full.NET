using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.ImportExport;
using Full.NET.Modules.Cryptography.Contracts;

namespace Full.NET.IntegrationTests.Cryptography;

/// <summary>通过租户实际会话读取同一公钥的目录项与详情，覆盖两种数据库的执行路径。</summary>
[TestClass]
public sealed class TenantPublicKeyCatalogTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.SqlServer)]
    public async Task Tenant_can_open_the_published_public_key(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.MySql
            ? await SharedDatabaseFixture.CreateMySqlDatabaseAsync()
            : await SharedDatabaseFixture.CreateSqlServerDatabaseAsync();
        using var api = new FullNetApiFactory(provider, connection);
        await api.InitializeAsync();
        using var client = api.CreateClientForHost("localhost");
        var token = await ImportExportTaskAssertions.LoginAndEnterAcmeTenantAsync(client, default);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        const string path = "/api/v1/cryptography/keys";
        using var list = await client.GetAsync(path);
        Assert.AreEqual(HttpStatusCode.OK, list.StatusCode);
        var items = await list.Content.ReadFromJsonAsync<CryptographyKeyResponse[]>();
        var key = items!.Single(item => item.KeyKey == "host-integration-signing");
        using var detail = await client.GetAsync($"{path}/{key.Id:D}");
        Assert.AreEqual(HttpStatusCode.OK, detail.StatusCode);
        Assert.AreEqual(key, await detail.Content.ReadFromJsonAsync<CryptographyKeyResponse>());
    }
}
