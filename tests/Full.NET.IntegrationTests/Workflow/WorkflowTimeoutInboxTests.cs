extern alias workerhost;

using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Execution;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using static Full.NET.IntegrationTests.Workflow.WorkflowDurableDelayApiTests;
using RealOutboxProcessor = workerhost::Full.NET.Host.Worker.OutboxProcessor;
using RealOutboxOptions = workerhost::Full.NET.Host.Worker.OutboxWorkerOptions;

namespace Full.NET.IntegrationTests.Workflow;

/// <summary>由实际待办驱动超时扫描、事务事件和站内信，按业务时钟逐轮核对收件人和次数。</summary>
[TestClass]
public sealed class WorkflowTimeoutInboxTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Due_todos_notify_only_the_intended_recipient_and_survive_replay(DatabaseProvider provider)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = budget.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var clock = new TestClock();
        void UseClock(IServiceCollection services) => services.Replace(ServiceDescriptor.Singleton<IClock>(clock));
        await using var factory = new FullNetApiFactory(provider, connection, configureTestServices: UseClock);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        clock.UtcNow = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var start = clock.UtcNow;
        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection,
            new Dictionary<string, string?>(), "Workflow.TimeoutInbox", nameof(WorkflowTodoTimeoutHostedProcessor),
            configureServices: services =>
            {
                services.AddOptions<RealOutboxOptions>();
                services.AddSingleton<RealOutboxProcessor>();
            }, configureTargetServices: UseClock);
        var scanner = worker.Services.GetServices<IHostedService>().OfType<WorkflowTodoTimeoutHostedProcessor>().Single();
        var pump = worker.Services.GetRequiredService<RealOutboxProcessor>();
        var owner = await factory.CreateHostIdentityAsync($"designer.{Guid.CreateVersion7():N}",
            [WorkflowPermissions.FormsCreate, WorkflowPermissions.FormsPublish, WorkflowPermissions.DefinitionsCreate,
             WorkflowPermissions.DefinitionsPublish, WorkflowPermissions.InstancesStart, WorkflowPermissions.InstancesRead]);
        var assignee = await factory.CreateHostIdentityAsync($"assignee.{Guid.CreateVersion7():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosComplete, WorkflowPermissions.TodosApprove,
             WorkflowPermissions.TodosVote, WorkflowPermissions.ClaimPoolsRead, WorkflowPermissions.ClaimPoolsClaim,
             InboxPermissions.Read, InboxPermissions.MarkRead]);
        var supervisor = await factory.CreateHostIdentityAsync($"supervisor.{Guid.CreateVersion7():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosApprove, InboxPermissions.Read]);
        using var author = Client(owner);
        using var handler = Client(assignee);
        using var escalation = Client(supervisor);
        var version = await PublishFormAsync("note", false);

        var once = await StartAsync("once", 1, null);
        var repeated = await StartAsync("repeat", 2, 5);
        var only = await StartAsync("escalation-only", 0, 3);
        var simultaneous = await StartAsync("same-time", 1, 1);
        var finished = await StartAsync("completed", 1, 1);
        var runtime = await handler.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{finished.Todo:D}/runtime", token);
        await PostAsync(handler, $"/api/v1/workflow/todos/{finished.Todo:D}/complete", new
        {
            expectedRevision = runtime.GetProperty("revision").GetInt64(),
            expectedFormRevision = runtime.GetProperty("submissionRevision").GetInt64(),
            fieldPatch = new { }, idempotencyKey = "finish-before-due"
        });
        await DrainAsync();
        await AssertInboxesAsync([], []);
        clock.UtcNow = start.AddMinutes(1).AddSeconds(-1);
        Assert.AreEqual(0, await scanner.ProcessOnceAsync(token));

        // 两个独立作用域同时处理到期记录。升级优先，提前办结的待办不能再发信。
        clock.UtcNow = start.AddMinutes(1);
        await Task.WhenAll(scanner.ProcessOnceAsync(token), scanner.ProcessOnceAsync(token));
        Assert.AreEqual(0, await scanner.ProcessOnceAsync(token));
        await DrainAsync();
        await AssertInboxesAsync([once.Todo, repeated.Todo], [simultaneous.Todo]);
        var first = (await InboxAsync(handler)).Single(row => TodoId(row) == once.Todo).GetProperty("id").GetGuid();
        await PostAsync(handler, $"/api/v1/notifications/my-inbox-messages/{first:D}/read", new { });

        clock.UtcNow = start.AddMinutes(3).AddSeconds(-1);
        Assert.AreEqual(0, await scanner.ProcessOnceAsync(token));
        clock.UtcNow = start.AddMinutes(3);
        Assert.AreEqual(2, await scanner.ProcessOnceAsync(token));
        await DrainAsync();
        await AssertInboxesAsync([once.Todo, repeated.Todo, repeated.Todo], [simultaneous.Todo, only.Todo]);
        clock.UtcNow = start.AddMinutes(5);
        Assert.AreEqual(1, await scanner.ProcessOnceAsync(token));
        await DrainAsync();
        clock.UtcNow = start.AddMinutes(7);
        Assert.AreEqual(0, await scanner.ProcessOnceAsync(token));
        await AssertInboxesAsync([once.Todo, repeated.Todo, repeated.Todo], [simultaneous.Todo, only.Todo, repeated.Todo]);
        var current = await author.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{repeated.Instance:D}", token);
        Assert.AreEqual("escalated", current.GetProperty("timeoutStatusKey").GetString());
        Assert.AreEqual(2, current.GetProperty("reminderCount").GetInt32());
        using var denied = await escalation.GetAsync($"/api/v1/workflow/todos/{repeated.Todo:D}/runtime", token);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        using var allowed = await handler.GetAsync($"/api/v1/workflow/todos/{repeated.Todo:D}/runtime", token);
        Assert.AreEqual(HttpStatusCode.OK, allowed.StatusCode);

        // 保留原 Outbox 消息标识重投，验证消费幂等和已读状态，不依赖超时扫描去重。
        await using DbConnection db = provider == DatabaseProvider.SqlServer ? new SqlConnection(connection)
            : new MySqlConnection(Migration114To126RecoveryTestSupport.MySqlQueryConnectionString(connection));
        await using var scope = worker.Services.CreateAsyncScope();
        foreach (var type in new[] { WorkflowNotificationIntegrationEventTypes.TodoReminderRequested,
            WorkflowNotificationIntegrationEventTypes.TodoEscalationRequested })
        {
            var events = (await db.QueryAsync<(Guid Id, byte[] Payload, int Done)>(
                "SELECT Id,Payload,CASE WHEN ProcessedAtUtc IS NULL THEN 0 ELSE 1 END AS Done FROM fn_outbox_message WHERE MessageType=@type",
                new { type })).ToArray();
            Assert.HasCount(3, events);
            var consumer = scope.ServiceProvider.GetServices<IIntegrationEventHandler>().Single(item => item.EventType == type);
            foreach (var item in events)
            {
                Assert.AreEqual(1, item.Done);
                await consumer.HandleAsync(new IntegrationEventContext(item.Id, type, 1, null, null, clock.UtcNow), item.Payload, token);
            }
        }
        await AssertInboxesAsync([once.Todo, repeated.Todo, repeated.Todo], [simultaneous.Todo, only.Todo, repeated.Todo]);
        Assert.AreEqual("read", (await InboxAsync(handler)).Single(row => row.GetProperty("id").GetGuid() == first)
            .GetProperty("status").GetString());

        await VerifyFailureRecoveryAsync();
        await VerifyOtherActivitiesAsync();

        // 让两条较早的信号在落库后失败，验证同页靠后的催办和升级仍能到达各自收件箱。
        async Task VerifyFailureRecoveryAsync()
        {
            var failedReminder = await StartAsync("failure-reminder", 1, null);
            var failedEscalation = await StartAsync("failure-escalation", 0, 1);
            clock.UtcNow = clock.UtcNow.AddSeconds(10);
            var healthyReminder = await StartAsync("healthy-reminder", 1, null);
            var healthyEscalation = await StartAsync("healthy-escalation", 0, 1);
            clock.UtcNow = clock.UtcNow.AddMinutes(1);
            var failed = new[] { failedReminder.Instance, failedEscalation.Instance };
            var healthy = new[] { healthyReminder.Instance, healthyEscalation.Instance };
            var baseline = await CountEventsAsync();

            using (var faulty = await IntegrationWorkerHostFactory.BuildAsync(provider, connection,
                new Dictionary<string, string?>(), "Workflow.TimeoutRollback", nameof(WorkflowTodoTimeoutHostedProcessor),
                configureTargetServices: services =>
                {
                    UseClock(services);
                    var create = services.Last(item => item.ServiceType == typeof(IOutboxWriter)).ImplementationFactory!;
                    services.Replace(ServiceDescriptor.Scoped<IOutboxWriter>(sp => new FailAfterSignalWrite(
                        (IOutboxWriter)create(sp), failedReminder.Todo, failedEscalation.Todo)));
                }))
            {
                var scan = faulty.Services.GetServices<IHostedService>().OfType<WorkflowTodoTimeoutHostedProcessor>().Single();
                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var batch = await Assert.ThrowsExactlyAsync<AggregateException>(() => scan.ProcessOnceAsync(token));
                    Assert.HasCount(2, batch.InnerExceptions);
                    Assert.IsTrue(batch.InnerExceptions.All(error => error is IOException));
                    Assert.AreEqual(0, await CountLogsAsync(failed));
                    Assert.AreEqual(2, await CountLogsAsync(healthy));
                    Assert.AreEqual(baseline + 2, await CountEventsAsync());
                    Assert.AreEqual(2, await db.ExecuteScalarAsync<int>(
                        "SELECT COUNT(*) FROM fn_workflow_todo WHERE InstanceId IN @failed AND ReminderCount=0 AND EscalatedAtUtc IS NULL AND NextTimeoutSignalAtUtc IS NOT NULL",
                        new { failed }));
                }
            }

            await DrainAsync();
            await AssertInboxesAsync([once.Todo, repeated.Todo, repeated.Todo, healthyReminder.Todo],
                [simultaneous.Todo, only.Todo, repeated.Todo, healthyEscalation.Todo]);

            // 换回没有故障的 Worker，两个作用域并发重扫。已成功的记录不重发，回滚的记录各自只补一次。
            await Task.WhenAll(scanner.ProcessOnceAsync(token), scanner.ProcessOnceAsync(token));
            Assert.AreEqual(0, await scanner.ProcessOnceAsync(token));
            Assert.AreEqual(2, await CountLogsAsync(failed));
            Assert.AreEqual(2, await CountLogsAsync(healthy));
            Assert.AreEqual(baseline + 4, await CountEventsAsync());
            await DrainAsync();
            await AssertInboxesAsync([once.Todo, repeated.Todo, repeated.Todo, healthyReminder.Todo, failedReminder.Todo],
                [simultaneous.Todo, only.Todo, repeated.Todo, healthyEscalation.Todo, failedEscalation.Todo]);

            Task<int> CountLogsAsync(Guid[] instances) => db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM fn_workflow_execution_log WHERE InstanceId IN @instances AND TransitionKey IN ('todo.timeout.reminder.1','todo.timeout.escalated')",
                new { instances });
            Task<int> CountEventsAsync() => db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM fn_outbox_message WHERE MessageType IN (@reminder,@escalation)",
                new { reminder = WorkflowNotificationIntegrationEventTypes.TodoReminderRequested,
                    escalation = WorkflowNotificationIntegrationEventTypes.TodoEscalationRequested });
        }

        // 分组按实际席位通知，抢单只有领取后才存在办理人。
        async Task VerifyOtherActivitiesAsync()
        {
            var actor = assignee.UserId;
            var peer = supervisor.UserId;
            var known = (await InboxAsync(handler)).Concat(await InboxAsync(escalation))
                .Select(row => row.GetProperty("id").GetGuid()).ToHashSet();
            var nextNodeKeys = new[] { "end" };
            var timeoutPolicy = new { dueAfterMinutes = 1, maxReminderCount = 1, reminderIntervalMinutes = 2 };
            var assigneePolicy = Assign(actor);
            var approval = await StartNodeAsync("human.approval", new { nextNodeKeys, timeoutPolicy, assigneePolicy });
            var group = await StartNodeAsync("human.group_approval", new
            {
                nextNodeKeys, timeoutPolicy, groupApprovalPolicy = new { modeKey = "all" },
                groups = new[] { new { groupKey = "first", assigneePolicy }, new { groupKey = "second", assigneePolicy = Assign(peer) } }
            });
            var ballotId = await PublishFormAsync("reason", true);
            var vote = await StartNodeAsync("human.vote", new
            {
                nextNodeKeys, timeoutPolicy, assigneePolicy,
                votePolicy = new { ballotFormVersionId = ballotId, participationPercentage = 100, approvalPercentage = 100, allowAbstain = false }
            });
            var claim = await StartNodeAsync("human.claim", new { nextNodeKeys, timeoutPolicy, assigneePolicy, claimPolicy = new { allowRelease = true } });
            clock.UtcNow = clock.UtcNow.AddMinutes(1).AddSeconds(1);
            Assert.AreEqual(4, await scanner.ProcessOnceAsync(token));
            await DrainAsync();
            var firstSeat = await TodoAsync(group, actor);
            var otherSeat = await TodoAsync(group, peer);
            Guid[] beforeClaim = [await TodoAsync(approval, actor), firstSeat, await TodoAsync(vote, actor)];
            await CheckAsync(handler, beforeClaim);
            await CheckAsync(escalation, [otherSeat]);

            // 候选池的截止时间从到池开始计算。逾期后领取不会重置原截止。
            var pool = await db.QuerySingleAsync<Guid>("SELECT Id FROM fn_workflow_claim WHERE InstanceId=@claim", new { claim });
            await PostAsync(handler, $"/api/v1/workflow/claim-pools/{pool:D}/claim", new { expectedRevision = 1, idempotencyKey = "take-due" });
            var claimedTodo = await TodoAsync(claim, actor);
            Assert.AreEqual(1, await scanner.ProcessOnceAsync(token));
            Assert.AreEqual(0, await scanner.ProcessOnceAsync(token));
            await DrainAsync();
            await CheckAsync(handler, [.. beforeClaim, claimedTodo]);
            await CheckAsync(escalation, [otherSeat]);

            static object Assign(Guid user) => new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { user } } } };

            async Task<Guid> StartNodeAsync(string type, object config)
            {
                var started = await StartActivityAsync(type, type, config);
                return started.GetProperty("id").GetGuid();
            }

            Task<Guid> TodoAsync(Guid instance, Guid user) => db.QuerySingleAsync<Guid>(
                "SELECT Id FROM fn_workflow_todo WHERE InstanceId=@instance AND AssigneeUserId=@user AND StatusKey='active'", new { instance, user });

            async Task CheckAsync(HttpClient client, Guid[] expected)
            {
                var messages = (await InboxAsync(client)).Where(row => !known.Contains(row.GetProperty("id").GetGuid())).ToArray();
                CollectionAssert.AreEquivalent(expected, messages.Select(TodoId).ToArray());
                Assert.IsTrue(messages.All(row => row.GetProperty("sceneKey").GetString() == "workflow.todo.reminder"));
            }
        }

        async Task<Guid> PublishFormAsync(string fieldKey, bool required)
        {
            var form = await PostAsync(author, "/api/v1/workflow/forms", new
            {
                formKey = $"timeout.{Guid.CreateVersion7():N}",
                draft = new { schemaVersion = 1, adapterVersion = 1, sections = new[] {
                    new { sectionKey = "main", fields = new[] {
                        new { fieldKey, fieldTypeKey = "text", required, constraints = new { } } } } } }
            }, HttpStatusCode.Created);
            return (await PostAsync(author, $"/api/v1/workflow/forms/{form.GetProperty("id").GetGuid():D}/publish",
                new { expectedRevision = 1 })).GetProperty("id").GetGuid();
        }

        async Task<JsonElement> StartActivityAsync(string key, string type, object config)
        {
            var published = await PublishNodesAsync(author, version, [
                Node("start", "start", new { nextNodeKeys = new[] { "activity" } }),
                Node("activity", type, config), Node("end", "end", new { })]);
            return await PostAsync(author, "/api/v1/workflow/instances", new
            {
                definitionVersionId = published, businessType = "timeout", businessId = key, initialValues = new { }, idempotencyKey = key
            }, HttpStatusCode.Created);
        }

        HttpClient Client(HostTestIdentity user)
        {
            var client = factory.CreateClientForHost("localhost");
            client.DefaultRequestHeaders.Authorization = new("Bearer", user.AccessToken);
            return client;
        }

        async Task<(Guid Instance, Guid Todo)> StartAsync(string key, int count, int? escalate)
        {
            var policy = new Dictionary<string, object>
            {
                ["dueAfterMinutes"] = 1, ["maxReminderCount"] = count, ["reminderIntervalMinutes"] = 2
            };
            if (escalate.HasValue)
            {
                policy["escalationAfterMinutes"] = escalate.Value;
                policy["escalationRecipientUserId"] = supervisor.UserId;
            }
            var result = await StartActivityAsync(key, "human.task", new
            {
                nextNodeKeys = new[] { "end" }, timeoutPolicy = policy, taskPolicy = new { completionModeKey = "all" },
                assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { assignee.UserId } } } }
            });
            return (result.GetProperty("id").GetGuid(), result.GetProperty("activeTodoId").GetGuid());
        }

        async Task DrainAsync()
        {
            for (var i = 0; i < 12; i++)
                if (await pump.ProcessOnceAsync(token) == 0) return;
            Assert.Fail("超时通知事件未在预期批次内排空。");
        }

        async Task<JsonElement[]> InboxAsync(HttpClient recipient)
        {
            var page = await recipient.GetFromJsonAsync<JsonElement>("/api/v1/notifications/my-inbox-messages?page=1&pageSize=50", token);
            return page.GetProperty("items").EnumerateArray().Where(row => row.TryGetProperty("sceneKey", out var scene) &&
                scene.GetString() is "workflow.todo.reminder" or "workflow.todo.escalation").ToArray();
        }

        async Task AssertInboxesAsync(Guid[] reminders, Guid[] escalations)
        {
            await VerifyAsync(handler, "workflow.todo.reminder", reminders);
            await VerifyAsync(escalation, "workflow.todo.escalation", escalations);
        }

        async Task VerifyAsync(HttpClient recipient, string expectedScene, Guid[] expected)
        {
            var rows = await InboxAsync(recipient);
            CollectionAssert.AreEquivalent(expected, rows.Select(TodoId).ToArray(), expectedScene);
            foreach (var row in rows)
            {
                Assert.AreEqual("workflow", row.GetProperty("producerKey").GetString());
                Assert.AreEqual(expectedScene, row.GetProperty("sceneKey").GetString());
                Assert.AreEqual("workflow_todo", row.GetProperty("deepLink").GetProperty("resourceTypeKey").GetString());
            }
        }
    }

    private static Guid TodoId(JsonElement row) => row.GetProperty("deepLink").GetProperty("resourceId").GetGuid();

    private static object Node(string key, string type, object config) =>
        new { nodeKey = key, nodeTypeKey = type, nodeSchemaVersion = 1, config };

    /// <summary>保留真实事务和事件落库路径，在指定待办写完 Outbox 之后、事务提交之前注入故障。</summary>
    private sealed class FailAfterSignalWrite(IOutboxWriter inner, Guid reminder, Guid escalation) : IOutboxWriter
    {
        public Task AddAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TEvent>(
            string eventType, int schemaVersion, TEvent payload, CancellationToken cancellationToken = default) =>
            inner.AddAsync(eventType, schemaVersion, payload, cancellationToken);

        public async Task AddAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TEvent>(
            string eventType, int schemaVersion, TEvent payload, IntegrationEventMetadata metadata,
            CancellationToken cancellationToken = default)
        {
            await inner.AddAsync(eventType, schemaVersion, payload, metadata, cancellationToken);
            if (payload is WorkflowTodoReminderRequestedIntegrationEvent notice && notice.TodoId == reminder ||
                payload is WorkflowTodoEscalationRequestedIntegrationEvent alert && alert.TodoId == escalation)
                throw new IOException("Test fault after timeout event insert.");
        }
    }

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    }
}
