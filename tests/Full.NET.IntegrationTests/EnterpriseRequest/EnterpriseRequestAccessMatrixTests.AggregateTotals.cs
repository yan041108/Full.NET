using System.Net;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.EnterpriseRequest.Generated;

namespace Full.NET.IntegrationTests.EnterpriseRequest;

public sealed partial class EnterpriseRequestAccessMatrixTests
{
    /// <summary>聚合金额以事务内最终明细为准，失败后仍可用原编号和原版本重试。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Aggregate_totals_validate_final_rows_and_rollback_all_writes(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.SqlServer ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        using var factory = new FullNetApiFactory(provider, connection, includeEnterpriseRequest: true);
        await factory.InitializeAsync();
        using var client = factory.CreateClientForHost("localhost");
        var token = await EnterpriseRequestAssertions.LoginAndEnterAcmeTenantAsync(client, default);
        var unit = await EnterpriseRequestAssertions.CreateOrganizationUnitAsync(client, token, default);
        var actor = await EnterpriseRequestAssertions.GetCurrentUserIdAsync(client, token, default);
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var number = $"TOTAL-{Guid.CreateVersion7():N}";
        var master = new CreateEnterpriseRequestRequest(number, "初始申请", "Draft", 10m, actor);
        var initial = new CreateEnterpriseRequestAggregateRequest(master, [new(1, "第一行", 2m, 5m, 10m)]);
        var invalid = await SendAsync(client, HttpMethod.Post, Root + "/aggregate",
            initial with { Master = master with { TotalAmount = 11m } }, HttpStatusCode.BadRequest, unit);
        AssertInvalidTotal(invalid);
        var empty = await SendAsync(client, HttpMethod.Get, Root + "?filterRequestNumber=" + number, null, HttpStatusCode.OK);
        Assert.AreEqual(0, empty.GetProperty("items").GetArrayLength());

        var created = await SendAsync(client, HttpMethod.Post, Root + "/aggregate", initial, HttpStatusCode.OK, unit);
        var original = created.Deserialize<EnterpriseRequestAggregateResponse>(JsonSerializerOptions.Web)!;
        var row = original.Details.Single();
        var path = $"{Root}/{original.Master.Id:D}";
        var update = new UpdateEnterpriseRequestRequest(number, "修改申请", "Draft", 25m, actor, original.Master.Version);
        AssertInvalidTotal(await SendAsync(client, HttpMethod.Put, path, update, HttpStatusCode.BadRequest));

        // 旧合计仍为 10，改行并新增后为 25。主单沿用旧金额也必须拒绝并回滚已经发生的行修改。
        var changes = new UpdateEnterpriseRequestAggregateRequest(update, [new(2, "第二行", 2m, 5m, 10m)],
            [new(row.Id, row.Version, new(1, "更改第一行", 3m, 5m, 15m))], []);
        var aggregatePath = path + "/aggregate";
        AssertInvalidTotal(await SendAsync(client, HttpMethod.Put, aggregatePath,
            changes with { Master = update with { TotalAmount = 10m } }, HttpStatusCode.BadRequest));
        var unchanged = await SendAsync(client, HttpMethod.Get, aggregatePath, null, HttpStatusCode.OK);
        Assert.IsTrue(JsonElement.DeepEquals(created, unchanged), "主单、明细、版本与审计字段必须全部回滚。");

        var saved = await SendAsync(client, HttpMethod.Put, aggregatePath, changes, HttpStatusCode.OK);
        var document = saved.Deserialize<EnterpriseRequestAggregateResponse>(JsonSerializerOptions.Web)!;
        Assert.AreEqual(25m, document.Master.TotalAmount);
        Assert.AreEqual(2, document.Details.Count);
        var edited = document.Details.Single(item => item.Id == row.Id);
        Assert.AreEqual(15m, edited.LineAmount);
        var remove = new UpdateEnterpriseRequestAggregateRequest(update with { Version = document.Master.Version, TotalAmount = 10m },
            [], [], [new(edited.Id, edited.Version)]);
        var reduced = await SendAsync(client, HttpMethod.Put, aggregatePath, remove, HttpStatusCode.OK);
        Assert.AreEqual(1, reduced.GetProperty("details").GetArrayLength());
        Assert.AreEqual("10.00", reduced.GetProperty("master").GetProperty("totalAmount").GetString());
        Assert.IsTrue(JsonElement.DeepEquals(reduced, await SendAsync(client, HttpMethod.Get, aggregatePath, null, HttpStatusCode.OK)));

        static void AssertInvalidTotal(JsonElement problem)
        {
            Assert.AreEqual("validation.failed", problem.GetProperty("code").GetString());
            Assert.IsTrue(problem.GetProperty("errors").TryGetProperty("totalAmount", out _));
        }
    }
}
