using System.Net;
using System.Net.Http.Headers;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Workflow.Execution;
using Full.NET.Modules.Workflow.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>同一截止时间的前三条记录分两页。模拟整页暂不可处理，验证后续真实执行、尾页回绕和重复扫描。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Deadline_scans_pass_blocked_pages_and_wrap_on_all_providers(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        var clock = new DeadlineClock();
        await using var factory = new FullNetApiFactory(provider, connection, configureTestServices: services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IClock>(clock));
        });
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        clock.UtcNow = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var actor = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var form = await FormAsync(client, "actor", [actor]);
        var ballot = await PostAsync(client, "/api/v1/workflow/forms", new
        {
            formKey = "ballot." + Guid.CreateVersion7().ToString("N"),
            draft = new { schemaVersion = 1, adapterVersion = 1, sections = new[] {
                new { sectionKey = "main", fields = new[] { new { fieldKey = "note", fieldTypeKey = "text", required = true, constraints = new { } } } } } }
        }, HttpStatusCode.Created);
        var ballotFormVersionId = (await PostAsync(client, $"/api/v1/workflow/forms/{ballot.GetProperty("id").GetGuid():D}/publish",
            new { expectedRevision = 1 })).GetProperty("id").GetGuid();
        var nextNodeKeys = new[] { "end" };
        var assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { actor } } } };
        var delays = await StartThreeAsync("timer.delay", new { nextNodeKeys,
            delayPolicy = new { modeKey = "relative", timeZoneKey = "UTC", duration = 1, unitKey = "minute" } });
        var votes = await StartThreeAsync("human.vote", new { nextNodeKeys, assigneePolicy,
            votePolicy = new { ballotFormVersionId, participationPercentage = 100, approvalPercentage = 100, allowAbstain = true, closeAfterSeconds = 60 } });
        var approvals = await StartThreeAsync("human.approval", new { nextNodeKeys, assigneePolicy,
            slaPolicy = new { dueAfterMinutes = 1, pauseModeKey = "elapsed", actionKey = "suspend" } });
        clock.UtcNow = clock.UtcNow.AddMinutes(1);
        var sqlServer = provider == DatabaseProvider.SqlServer;
        await SkipFirstPageAsync<WorkflowDelayRecord>(sqlServer ? WorkflowDelaySql.ListDueSqlServer : WorkflowDelaySql.ListDueMySql);
        await SkipFirstPageAsync<WorkflowDueVoteRecord>(sqlServer ? WorkflowVoteSql.FindDueSqlServer : WorkflowVoteSql.FindDueMySql, "BatchSize");
        await SkipFirstPageAsync<WorkflowSlaRecord>(sqlServer ? WorkflowSlaSql.ListDueSqlServer : WorkflowSlaSql.ListDueMySql);

        foreach (var count in new[] { 1, 2, 0 })
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            Assert.AreEqual(count, await services.GetRequiredService<WorkflowDelayProcessor>().ProcessPendingAsync(token), "delay");
            Assert.AreEqual(count, await ActivatorUtilities.CreateInstance<WorkflowVoteDeadlineProcessor>(services).ProcessDueAsync(token), "vote");
            Assert.AreEqual(count, await services.GetRequiredService<WorkflowSlaProcessor>().ProcessPendingAsync(token), "sla");
            await DrainAsync(factory);
            await CheckAsync(delays, "completed");
            // 截止时无人投票，缺少有效票需挂起等待处置。
            await CheckAsync(votes, "suspended");
            await CheckAsync(approvals, "suspended");

            async Task CheckAsync(Guid[] instances, string status)
            {
                var states = new List<string>();
                foreach (var instance in instances)
                {
                    var current = await services.GetRequiredService<IQueryExecutor>().QuerySingleOrDefaultAsync<WorkflowInstanceRecord>(
                        WorkflowSql.FindInstanceById, WorkflowSqlParameters.Create(("Id", instance), ("TenantScopeKey", "host")), token);
                    Assert.IsNotNull(current);
                    states.Add(current.StatusKey);
                }
                Assert.AreEqual(count == 1 ? 1 : 3, states.Count(item => item == status), status);
            }
        }

        async Task<Guid[]> StartThreeAsync(string type, object config)
        {
            var version = await PublishAsync(client, form, [
                Node("start", "start", new { nextNodeKeys = new[] { "deadline" } }),
                Node("deadline", type, config), Node("end", "end", new { })]);
            var ids = new Guid[3];
            for (var i = 0; i < ids.Length; i++)
                ids[i] = (await StartResponseAsync(client, version, $"{type}-{i}", new { })).GetProperty("id").GetGuid();
            return ids;
        }

        async Task SkipFirstPageAsync<T>(SqlStatement statement, string limit = "Take") where T : class, IWorkflowDeadlineRow
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var scan = scope.ServiceProvider.GetRequiredService<WorkflowDeadlineScan<T>>();
            var rows = await scope.ServiceProvider.GetRequiredService<IQueryExecutor>()
                .QueryAsync<T>(statement, scan.Parameters(clock.UtcNow, 2, limit), token);
            Assert.HasCount(2, rows);
            Assert.AreEqual(rows[0].DueAtUtc, rows[1].DueAtUtc);
            Assert.AreEqual(0, await scan.ProcessAsync(rows, 2, (_, _) => Task.FromResult(false), token));
        }
    }

    private sealed class DeadlineClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    }
}
