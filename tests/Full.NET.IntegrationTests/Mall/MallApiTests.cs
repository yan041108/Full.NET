using System.Net;
using System.Net.Http.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;

namespace Full.NET.IntegrationTests.Mall;

/// <summary>真实宿主核对商品权限、本人订单及正文隔离。</summary>
[TestClass]
public sealed class MallApiTests
{
    [TestMethod]
    public async Task Mall_routes_enforce_membership_and_prevent_reading_before_completion()
    {
        await using var api = new FullNetApiFactory(DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());
        await api.InitializeAsync();
        using var client = api.CreateClientForHost("localhost");
        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));
        var file = Path.Combine(FullNetApiFactory.FindRepositoryRoot(), "contracts", "openapi", "mall-redemptions-v1.json");
        using var fixture = JsonDocument.Parse(await File.ReadAllTextAsync(file));
        var seen = new HashSet<string>();
        foreach (var path in fixture.RootElement.GetProperty("paths").EnumerateArray())
        {
            var url = path.GetProperty("path").GetString()!;
            foreach (var op in path.GetProperty("operations").EnumerateArray())
            {
                var method = new HttpMethod(op.GetProperty("method").GetString()!);
                var operationId = op.GetProperty("operationId").GetString()!;
                Assert.IsTrue(seen.Add(operationId));
                OpenApiPilotContractAssertions.AssertOperation(document.RootElement, url, method, operationId, "MallRedemptions",
                    op.GetProperty("successStatus").GetInt32(), "application/json",
                    op.TryGetProperty("requestSchema", out _) ? "application/json" : null);
                var id = Guid.CreateVersion7().ToString();
                using var request = new HttpRequestMessage(method, url.Replace("{program}", id, StringComparison.Ordinal)
                    .Replace("{id}", id, StringComparison.Ordinal).Replace("{user}", id, StringComparison.Ordinal));
                using var response = await client.SendAsync(request);
                Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode, operationId);
            }
        }
        Assert.HasCount(18, seen);
        using var host = api.CreateClientForHost("localhost");
        using var author = api.CreateClientForHost("acme.localhost");
        using var reviewer = api.CreateClientForHost("acme.localhost");
        using var owner = api.CreateClientForHost("acme.localhost");
        var tenant = await IntegrationTestTenantContextHelper.GetCurrentTenantAsync(author);
        var config = api.Services.GetRequiredService<IConfiguration>().GetSection("FullNet:Tenancy:Products:0");
        config["TenantId"] = tenant.Id.ToString();
        config["Host"] = "acme.localhost";
        config["Code"] = "alpha";
        config["ClientId"] = "fullnet-admin";
        config["Version"] = "1";
        config["Enabled"] = "true";

        var participant = $"mall-{Guid.CreateVersion7():N}";
        async Task<Guid> SignInAsync(HttpClient client, int index, params string[] rights)
        {
            var identity = await api.CreateHostIdentityAsync(index == 2 ? participant : $"mall-{Guid.CreateVersion7():N}",
                [.. rights, "tenancy.tenants.switch"], password: FullNetApiFactory.TestPassword);
            config[$"Users:{index}"] = identity.UserId.ToString();
            await using var scope = api.Services.CreateAsyncScope();
            var current = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
            current.SetTenant(new TenantContext(tenant.Id, "acme", "Acme Corporation"));
            try
            {
                var command = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
                Assert.AreEqual(1, await command.ExecuteAsync(TenantMembershipSql.InsertMember,
                    IdentitySqlParameters.Create(("Id", Guid.CreateVersion7()), ("UserId", identity.UserId),
                        ("MemberRole", TenantMemberRoles.Member), ("Status", TenantMemberStatuses.Active),
                        ("CreatedAtUtc", DateTimeOffset.UtcNow), ("UpdatedAtUtc", DateTimeOffset.UtcNow), ("Version", 1))));
            }
            finally { current.Clear(); }
            var token = await IntegrationTestTenantContextHelper.SwitchToTenantAsync(host, identity.AccessToken, tenant.Id);
            client.DefaultRequestHeaders.Authorization = new("Bearer", token);
            return identity.UserId;
        }

        static async Task<Guid> PostAsync(HttpClient client, string path, object input)
        {
            using var response = await client.PostAsJsonAsync(path, input);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        await SignInAsync(author, 0, "points.programs.create", "mall.inventory.read", "mall.inventory.publish", "mall.inventory.revise", "mall.orders.read", "mall.appeals.read", "mall.orders.inspect");
        await SignInAsync(reviewer, 1, "points.budgets.approve", "mall.quotes.create", "mall.orders.read", "mall.readings.read", "mall.orders.cancel", "mall.readings.open", "mall.orders.refund", "mall.appeals.read", "mall.after_sales.approve", "mall.orders.inspect", "mall.orders.recover");
        await SignInAsync(owner, 2, "points.wallets.read", "mall.catalog.read", "mall.quotes.create", "mall.orders.create", "mall.orders.read", "mall.readings.read", "mall.orders.cancel", "mall.readings.open", "mall.orders.refund", "mall.appeals.create");
        const string programs = "/api/v1/points/programs";
        var program = await PostAsync(author, programs, new { requestId = Guid.CreateVersion7(), budgetLimit = "90", validDays = 30 });
        await PostAsync(reviewer, $"{programs}/{program}/activations", new { version = 1 });
        const string root = "/api/v1/mall";
        var input = new { requestId = Guid.CreateVersion7(), category = "入门", title = "标题", bodyText = "限定正文", price = "40", capacity = 1 };
        using var denied = await owner.PostAsJsonAsync(root + "/inventory", input);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        using var published = await author.PostAsJsonAsync(root + "/inventory", input);
        Assert.AreEqual(HttpStatusCode.OK, published.StatusCode, await published.Content.ReadAsStringAsync());
        var catalog = await owner.GetFromJsonAsync<JsonElement>(root + "/catalog");
        var skuId = catalog[0].GetProperty("id").GetGuid();
        Assert.IsFalse(catalog[0].TryGetProperty("bodyText", out _));
        using var noWallet = await reviewer.PostAsJsonAsync(root + "/quotes", new { skuId, quantity = 1 });
        Assert.AreEqual(HttpStatusCode.Forbidden, noWallet.StatusCode);
        using var quote = await owner.PostAsJsonAsync(root + "/quotes", new { skuId, quantity = 1 });
        Assert.AreEqual("0", (await quote.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("balance").GetString());
        var draft = new { skuId, programId = program, version = 1, requestId = Guid.CreateVersion7(), price = "40", quantity = 1 };
        using var invalid = await owner.PostAsJsonAsync(root + "/orders", draft with { quantity = 2 });
        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        var order = await PostAsync(owner, root + "/orders", draft);
        Assert.AreEqual(order, await PostAsync(owner, root + "/orders", draft));
        Assert.AreEqual(0, (await reviewer.GetFromJsonAsync<JsonElement>(root + "/orders")).GetArrayLength());
        using var hidden = await owner.GetAsync($"{root}/orders/{order}/reading");
        Assert.AreEqual(HttpStatusCode.NotFound, hidden.StatusCode);
        foreach (var action in new[] { "openings", "refunds" })
        {
            var url = $"{root}/orders/{order}/{action}";
            using var noRight = await author.PostAsync(url, null);
            Assert.AreEqual(HttpStatusCode.Forbidden, noRight.StatusCode);
            using var notOwner = await reviewer.PostAsync(url, null);
            Assert.AreEqual(HttpStatusCode.NotFound, notOwner.StatusCode);
            using var premature = await owner.PostAsync(url, null);
            Assert.AreEqual(HttpStatusCode.Conflict, premature.StatusCode);
        }
        const string operations = root + "/operations/orders";
        using var privateList = await owner.GetAsync(operations);
        Assert.AreEqual(HttpStatusCode.Forbidden, privateList.StatusCode);
        var items = await author.GetFromJsonAsync<JsonElement>(operations);
        Assert.AreEqual(order, items[0].GetProperty("id").GetGuid());
        using var inspection = await author.GetAsync($"{operations}/{order}");
        Assert.AreEqual(HttpStatusCode.OK, inspection.StatusCode);
        Assert.IsTrue(inspection.Headers.CacheControl?.NoStore == true);
        var state = await inspection.Content.ReadFromJsonAsync<JsonElement>();
        Assert.AreEqual("Missing", state.GetProperty("pointsStatus").GetString());
        Assert.AreEqual("Waiting", state.GetProperty("decision").GetString());
        Assert.IsFalse(state.GetProperty("order").TryGetProperty("userId", out _));
        var retry = new { orderStatus = "Pending", pointsStatus = "Missing", attemptNo = 1, reason = "核对队列" };
        var retryUrl = $"{operations}/{order}/retries";
        using var inspectOnly = await author.PostAsJsonAsync(retryUrl, retry);
        Assert.AreEqual(HttpStatusCode.Forbidden, inspectOnly.StatusCode);
        using var waiting = await reviewer.PostAsJsonAsync(retryUrl, retry);
        Assert.AreEqual(HttpStatusCode.Conflict, waiting.StatusCode);
        using var invalidRetry = await reviewer.PostAsJsonAsync(retryUrl, retry with { attemptNo = 0 });
        Assert.AreEqual(HttpStatusCode.BadRequest, invalidRetry.StatusCode);
        var appealUrl = $"{root}/orders/{order}/appeal";
        using var noQueue = await owner.GetAsync(root + "/appeals");
        Assert.AreEqual(HttpStatusCode.Forbidden, noQueue.StatusCode);
        using var pendingAppeal = await owner.PostAsJsonAsync(appealUrl, new { reason = "无法打开" });
        Assert.AreEqual(HttpStatusCode.Conflict, pendingAppeal.StatusCode);
        using var noCase = await owner.GetAsync(appealUrl);
        Assert.AreEqual(HttpStatusCode.NotFound, noCase.StatusCode);
        using var noSubmit = await reviewer.PostAsJsonAsync(appealUrl, new { reason = "测试" });
        Assert.AreEqual(HttpStatusCode.Forbidden, noSubmit.StatusCode);
        using var empty = await author.GetAsync(root + "/appeals");
        Assert.AreEqual(HttpStatusCode.OK, empty.StatusCode);
        Assert.IsTrue(empty.Headers.CacheControl?.NoStore == true);
        var decisionUrl = $"{root}/appeals/{order}/decisions";
        var review = new { outcome = "Approve", note = "已核实" };
        using var noReview = await author.PostAsJsonAsync(decisionUrl, review);
        Assert.AreEqual(HttpStatusCode.Forbidden, noReview.StatusCode);
        using var unknown = await reviewer.PostAsJsonAsync(decisionUrl, review);
        Assert.AreEqual(HttpStatusCode.NotFound, unknown.StatusCode);
        var cancel = $"{root}/orders/{order}/cancellations";
        using var forbidden = await author.PostAsync(cancel, null);
        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var foreign = await reviewer.PostAsync(cancel, null);
        Assert.AreEqual(HttpStatusCode.NotFound, foreign.StatusCode);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var accepted = await owner.PostAsync(cancel, null);
            Assert.AreEqual(HttpStatusCode.OK, accepted.StatusCode);
            var receipt = await accepted.Content.ReadFromJsonAsync<JsonElement>();
            Assert.AreEqual(order, receipt.GetProperty("id").GetGuid());
            Assert.AreEqual("Cancelling", receipt.GetProperty("status").GetString());
        }
        config["Enabled"] = "false";
        using var revokedCancel = await owner.PostAsync(cancel, null);
        Assert.AreEqual(HttpStatusCode.Forbidden, revokedCancel.StatusCode);
        using var revoked = await owner.GetAsync(root + "/orders");
        Assert.AreEqual(HttpStatusCode.Forbidden, revoked.StatusCode);
    }
}
