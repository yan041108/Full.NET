using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Jobs;
using Full.NET.Modules.Jobs.Contracts;

namespace Full.NET.IntegrationTests.Api;

/// <summary>通过真实 Host API 验证作业启用权限、版本守卫以及关联计划不被隐式重置。</summary>
[TestClass]
[DoNotParallelize]
public sealed class JobsDefinitionEnableTests
{
    [TestMethod]
    public async Task Enable_preserves_schedules_with_sql_server() =>
        await VerifyAsync(DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync());

    [TestMethod]
    public async Task Enable_preserves_schedules_with_mysql() =>
        await VerifyAsync(DatabaseProvider.MySql, await SharedDatabaseFixture.CreateMySqlDatabaseAsync());

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Enable_preserves_schedules_with_additional_provider(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, timeout.Token);
        await VerifyAsync(provider, database.ConnectionString, timeout.Token);
    }

    private static async Task VerifyAsync(
        DatabaseProvider provider, string connectionString, CancellationToken token = default)
    {
        using var factory = new FullNetApiFactory(provider, connectionString);
        await factory.InitializeAsync(token);
        using var client = factory.CreateClientForHost("localhost");
        var admin = await JobsHostDefinitionAssertions.LoginAsHostAdminAsync(client, token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        const string definitions = "/api/v1/jobs/host-definitions";
        using var created = await client.PostAsJsonAsync(definitions,
            new CreateHostJobDefinitionRequest(JobsWellKnownKeys.Ping, JobHandlerKinds.Ping, null, "重新启用测试", null, null), token);
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var job = await created.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(job);
        var path = $"{definitions}/{job.Id:D}";
        var active = await JobsScheduleAssertions.CreateCronScheduleAsync(client, admin, job.Id, token);
        var paused = await JobsScheduleAssertions.CreatePausedScheduleAsync(client, admin, job.Id, token);
        var disableOnly = await factory.CreateHostAccessTokenAsync(
            [HostJobPermissions.DefinitionsRead, HostJobPermissions.DefinitionsDisable], token);
        var enableOnly = await factory.CreateHostAccessTokenAsync(
            [HostJobPermissions.DefinitionsRead, HostJobPermissions.DefinitionsEnable], token);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", disableOnly);
        using var stop = await client.PostAsJsonAsync(path + "/disable", new DisableHostJobDefinitionRequest(job.Version), token);
        Assert.AreEqual(HttpStatusCode.OK, stop.StatusCode);
        var disabled = await stop.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(disabled);
        Assert.IsFalse(disabled.IsEnabled);
        var request = new EnableHostJobDefinitionRequest(disabled.Version);
        using var denied = await client.PostAsJsonAsync(path + "/enable", request, token);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.AreEqual("authorization.permission_denied",
            (await denied.Content.ReadFromJsonAsync<JsonElement>(token)).GetProperty("code").GetString());

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", enableOnly);
        using var invalid = await client.PostAsJsonAsync(path + "/enable", new EnableHostJobDefinitionRequest(0), token);
        Assert.AreEqual(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var stale = await client.PostAsJsonAsync(path + "/enable", new EnableHostJobDefinitionRequest(job.Version), token);
        Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.AreEqual(JobsErrorCodes.DefinitionConcurrencyConflict,
            (await stale.Content.ReadFromJsonAsync<JsonElement>(token)).GetProperty("code").GetString());
        using var missing = await client.PostAsJsonAsync($"{definitions}/{Guid.CreateVersion7():D}/enable", request, token);
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        using var start = await client.PostAsJsonAsync(path + "/enable", request, token);
        Assert.AreEqual(HttpStatusCode.OK, start.StatusCode);
        var enabled = await start.Content.ReadFromJsonAsync<HostJobDefinitionResponse>(token);
        Assert.IsNotNull(enabled);
        Assert.IsTrue(enabled.IsEnabled);
        Assert.AreEqual(disabled.Version + 1, enabled.Version);
        using var repeated = await client.PostAsJsonAsync(path + "/enable", new EnableHostJobDefinitionRequest(enabled.Version), token);
        Assert.AreEqual(HttpStatusCode.Conflict, repeated.StatusCode);
        using var cannotDisable = await client.PostAsJsonAsync(path + "/disable", new DisableHostJobDefinitionRequest(enabled.Version), token);
        Assert.AreEqual(HttpStatusCode.Forbidden, cannotDisable.StatusCode);
        Assert.AreEqual(enabled, await client.GetFromJsonAsync<HostJobDefinitionResponse>(path, token));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        foreach (var schedule in new[] { active, paused })
        {
            var readBack = await client.GetFromJsonAsync<HostJobScheduleResponse>(
                $"/api/v1/jobs/host-schedules/{schedule.Id:D}", token);
            Assert.AreEqual(schedule, readBack);
        }

        await OpenApiJobsHostDefinitionsContractAssertions.VerifyAsync(client, token);
    }
}
