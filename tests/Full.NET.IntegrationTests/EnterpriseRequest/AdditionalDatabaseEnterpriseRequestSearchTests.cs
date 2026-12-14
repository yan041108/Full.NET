using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Organization.Contracts;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.EnterpriseRequest.Contracts;
using Full.NET.Modules.EnterpriseRequest.Generated;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.EnterpriseRequest;

/// <summary>
/// 在真实 PostgreSQL/Oracle 隔离库上回归企业申请的方括号搜索：
/// 方括号只在 SQL Server 中是 LIKE 通配符，旧逻辑无条件输出 ~[ 会让 Oracle 报“转义字符后必须是通配符”。
/// 同时覆盖手写搜索入口以及生成器产出的主单/明细列表过滤。
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseEnterpriseRequestSearchTests
{
    private const string RequestsPath = "/api/v1/enterprise_request/enterprise-requests";

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Search_and_generated_filters_treat_square_brackets_as_literals(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var token = timeout.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString, includeEnterpriseRequest: true);
        await factory.InitializeAsync(token, useSchemaTemplate: false);

        using var client = factory.CreateClientForHost("localhost");
        var accessToken = await EnterpriseRequestAssertions.LoginAndEnterAcmeTenantAsync(client, token);
        var organizationUnitId = await EnterpriseRequestAssertions.CreateOrganizationUnitAsync(client, accessToken, token);

        var bracketedNumber = $"BR-{Guid.NewGuid():N}".Substring(0, 16);
        var controlNumber = $"CT-{Guid.NewGuid():N}".Substring(0, 16);
        var tenantId = await CreateAggregateAsync(client, accessToken, organizationUnitId, bracketedNumber,
            "专项 [Q1] 预算申请", "服务器 [机架A] 采购", token);
        await CreateAggregateAsync(client, accessToken, organizationUnitId, controlNumber,
            "普通运维申请", "日常耗材", token);

        // 1. 手写搜索入口：命中含方括号的主单；无匹配时也必须正常返回空页而不是数据库错误。
        using (var matched = await SendAuthenticatedGetAsync(client, accessToken,
            $"{RequestsPath}/search?q={Uri.EscapeDataString("[Q1]")}", token))
        {
            Assert.AreEqual(HttpStatusCode.OK, matched.StatusCode, await matched.Content.ReadAsStringAsync(token));
            using var json = await JsonDocument.ParseAsync(await matched.Content.ReadAsStreamAsync(token), cancellationToken: token);
            var hits = json.RootElement.GetProperty("items");
            Assert.AreEqual(1, hits.GetArrayLength());
            Assert.AreEqual(bracketedNumber, hits[0].GetProperty("number").GetString());
        }

        using (var missing = await SendAuthenticatedGetAsync(client, accessToken,
            $"{RequestsPath}/search?q={Uri.EscapeDataString("[Q2]")}", token))
        {
            Assert.AreEqual(HttpStatusCode.OK, missing.StatusCode, await missing.Content.ReadAsStringAsync(token));
            using var json = await JsonDocument.ParseAsync(await missing.Content.ReadAsStreamAsync(token), cancellationToken: token);
            Assert.AreEqual(0, json.RootElement.GetProperty("items").GetArrayLength());
        }

        // 2. 生成器主单列表：filterTitle 走已生成的 Provider 感知 Pattern。
        using (var list = await SendAuthenticatedGetAsync(client, accessToken,
            $"{RequestsPath}?page=1&pageSize=50&filterTitle={Uri.EscapeDataString("[Q1]")}", token))
        {
            Assert.AreEqual(HttpStatusCode.OK, list.StatusCode, await list.Content.ReadAsStringAsync(token));
            using var json = await JsonDocument.ParseAsync(await list.Content.ReadAsStreamAsync(token), cancellationToken: token);
            var items = json.RootElement.GetProperty("items");
            Assert.AreEqual(1, items.GetArrayLength());
            Assert.AreEqual(bracketedNumber, items[0].GetProperty("requestNumber").GetString());
        }

        // 3. 生成器明细查询：明细 HTTP 路由未在样例开放，直接在租户作用域调用生成的 QueryService，
        //    覆盖明细契约中同名的 Provider 感知 Pattern。
        var actorUserId = await EnterpriseRequestAssertions.GetCurrentUserIdAsync(client, accessToken, token);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>()
                .SetTenant(new TenantContext(tenantId, "acme", "Acme"));
            var detailQueries = scope.ServiceProvider.GetRequiredService<EnterpriseRequestDetailQueryService>();
            var detailResult = await detailQueries.ListAsync(
                actorUserId,
                isSuperAdministrator: false,
                page: 1,
                pageSize: 50,
                token,
                new EnterpriseRequestDetailListQuery { FilterItemDescription = "[机架A]" });
            Assert.IsTrue(detailResult.IsSuccess, detailResult.Error?.Message);
            Assert.AreEqual(1, detailResult.Value!.Items.Count);
            StringAssert.Contains(detailResult.Value.Items[0].ItemDescription, "[机架A]");
        }
    }

    private static async Task<Guid> CreateAggregateAsync(
        HttpClient client,
        string accessToken,
        Guid organizationUnitId,
        string requestNumber,
        string title,
        string itemDescription,
        CancellationToken token)
    {
        // StringDecimalJsonConverter 要求小数以精确字符串传输，数字令牌会被拒绝。
        var body = new
        {
            master = new
            {
                requestNumber,
                title,
                status = EnterpriseRequestStatusKeys.Draft,
                totalAmount = "100.5",
                applicantUserId = Guid.NewGuid(),
            },
            details = new[]
            {
                new
                {
                    lineNumber = 1,
                    itemDescription,
                    quantity = "1",
                    unitPrice = "100.5",
                    lineAmount = "100.5",
                },
            },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{RequestsPath}/aggregate")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add(OrganizationRequestHeaders.OrganizationUnitId, organizationUnitId.ToString("D"));
        using var response = await client.SendAsync(request, token);
        // 聚合端点约定返回 200 OK 而非 201 Created。
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(token));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        return payload.RootElement.GetProperty("master").GetProperty("tenantId").GetGuid();
    }

    private static async Task<HttpResponseMessage> SendAuthenticatedGetAsync(
        HttpClient client,
        string accessToken,
        string path,
        CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await client.SendAsync(request, token);
    }
}
