extern alias workerhost;

using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Domain;
using Full.NET.Modules.Notifications.Execution;
using Full.NET.Modules.Notifications.Features.ManageRecipientEndpoints;
using Full.NET.Modules.Notifications.Features.ProjectWorkflowNotifications;
using Full.NET.Modules.Notifications.Providers;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Execution;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;
using RealOutboxProcessor = workerhost::Full.NET.Host.Worker.OutboxProcessor;
using RealOutboxOptions = workerhost::Full.NET.Host.Worker.OutboxWorkerOptions;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowDynamicCcApiTests
{
    /// <summary>API 和 Worker 共用本轮加密材料，邮件只发送给隔离的本机 TLS 收件器。</summary>
    private static (Dictionary<string, string?> Settings, Action<IServiceCollection> Configure) SmtpServices(ControlledSmtpInbox inbox)
    {
        var protection = new EphemeralDataProtectionProvider();
        var settings = new Dictionary<string, string?>
        {
            ["Notifications:Providers:Smtp:Enabled"] = "true",
            ["Notifications:SecretReferences:email.smtp:0"] = "test://smtp"
        };
        return (settings, services =>
        {
            services.AddSingleton<IDataProtectionProvider>(protection);
            services.RemoveAll<ISmtpMailTransport>();
            services.AddSingleton<ISmtpMailTransport>(inbox.CreateTransport());
            services.RemoveAll<INotificationSecretResolver>();
            services.AddSingleton<INotificationSecretResolver>(new ControlledSmtpInbox.ProtocolSecretResolver());
            services.PostConfigure<NotificationDeliveryWorkerOptions>(options =>
            {
                options.BatchSize = 1;
                options.MaxConcurrency = 1;
                options.RetryDelaySeconds = 1;
            });
        });
    }

    /// <summary>使用真实时间和常驻服务。禁止直接调用单轮扫描、事件转发或邮件投递来代替轮询。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, false)]
    [DataRow(DatabaseProvider.MySql, true)]
    public async Task Hosted_timeout_sends_reminder_then_escalation_to_distinct_inboxes(DatabaseProvider provider, bool startTls)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = budget.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await using var smtp = new ControlledSmtpInbox(startTls);
        var (settings, configure) = SmtpServices(smtp);
        await using var factory = new FullNetApiFactory(provider, connection, settings, configureTestServices: configure);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var admin = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(admin, token);
        var supervisor = (await GetCurrentUserAsync(admin, access, token)).Id;
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var reviewer = await factory.CreateHostIdentityAsync($"timed.{Guid.CreateVersion7():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosApprove, InboxPermissions.Read]);
        using var handler = Client(factory, reviewer);
        var draft = await CreateProfileAsync(admin, access, "workflow-timer", "email.smtp", smtp.Configuration, "test://smtp", token);
        var profile = await PublishAndEnableAsync(admin, access, draft, token);
        const string reviewerMail = "reviewer@example.test", supervisorMail = "supervisor@example.test";
        const string reminder = "workflow.todo.reminder", escalation = "workflow.todo.escalation";
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            var endpoints = scope.ServiceProvider.GetRequiredService<RecipientEndpointStore>();
            foreach (var (user, address) in new[] { (reviewer.UserId, reviewerMail), (supervisor, supervisorMail) })
                Assert.IsTrue((await endpoints.UpsertAsync(user, profile.LatestPublishedVersionId!.Value,
                    "email", address, NotificationRecipientEndpointStatuses.Verified, token)).IsSuccess);
        }
        foreach (var scene in new[] { reminder, escalation })
        {
            await CreateProducerSceneAsync(admin, access, "workflow", scene, "transactional", ["inbox", "email"], token);
            await CreateAndPublishBindingAsync(admin, access, scene + ".mail", "workflow", scene, profile.ProfileKey, "email", token);
            Assert.IsTrue(WorkflowNotificationTemplateCatalog.TryGet(scene, out var definition));
            var text = scene == reminder ? "待办 {todoId} 第 {reminderSequence} 次催办" : "升级待办 {todoId}";
            var template = await PostAsync(admin, "/api/v1/notifications/templates", new
            {
                templateKey = scene + ".email", channelKey = "email", contentCategoryKey = "transactional",
                draftSubject = scene, draftBody = new { text }, parameterSchema = definition!.ParameterSchema
            }, HttpStatusCode.Created);
            await PostAsync(admin, $"/api/v1/notifications/templates/{template.GetProperty("id").GetGuid():D}/publish",
                new PublishNotificationTemplateRequest(template.GetProperty("version").GetInt64(), "c1"));
        }

        var form = await FormAsync(admin, "member", [supervisor, reviewer.UserId]);
        var version = await PublishAsync(admin, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "review" } }),
            Node("review", "human.approval", new
            {
                nextNodeKeys = new[] { "end" },
                assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { reviewer.UserId } } } },
                timeoutPolicy = new { dueAfterMinutes = 1, reminderIntervalMinutes = 1, maxReminderCount = 2,
                    escalationAfterMinutes = 2, escalationRecipientUserId = supervisor }
            }),
            Node("end", "end", new { })]);

        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection, settings,
            "Workflow.TimeoutDelivery", nameof(WorkflowTodoTimeoutHostedProcessor),
            additionalHostedServiceNames: [typeof(RealOutboxProcessor).Name, nameof(NotificationDeliveryHostedProcessor)],
            configureServices: services =>
            {
                services.AddOptions<RealOutboxOptions>();
                services.AddHostedService<RealOutboxProcessor>();
            }, configureTargetServices: configure);
        // 宿主按运行时类型名筛选服务，别名不会匹配。启动前即检查整个投递链，避免缺少服务时等待邮件超时。
        var loops = worker.Services.GetServices<IHostedService>().ToArray();
        Assert.AreEqual(1, loops.OfType<WorkflowTodoTimeoutHostedProcessor>().Count());
        Assert.AreEqual(1, loops.OfType<RealOutboxProcessor>().Count());
        Assert.AreEqual(1, loops.OfType<NotificationDeliveryHostedProcessor>().Count());
        await worker.StartAsync(token);
        try
        {
            var start = await StartResponseAsync(admin, version, "timer-email", new { });
            var todo = start.GetProperty("activeTodoId").GetGuid();
            var instance = start.GetProperty("id").GetGuid();
            var path = $"/api/v1/workflow/instances/{instance:D}";
            var initial = await admin.GetFromJsonAsync<JsonElement>(path, token);
            var due = initial.GetProperty("dueAtUtc").GetDateTimeOffset();
            Assert.IsTrue(due > DateTimeOffset.UtcNow);
            await VerifyMailAsync(reviewerMail, reminder, $"待办 {todo:D} 第 1 次催办", due);
            await VerifyMailAsync(supervisorMail, escalation, $"升级待办 {todo:D}", due.AddMinutes(1));
            var current = await admin.GetFromJsonAsync<JsonElement>(path, token);
            Assert.AreEqual("escalated", current.GetProperty("timeoutStatusKey").GetString());
            Assert.AreEqual(1, current.GetProperty("reminderCount").GetInt32());
            await VerifyInboxAsync(handler, reminder);
            await VerifyInboxAsync(admin, escalation);
            Assert.IsFalse(smtp.HasPendingConnection);

            async Task VerifyMailAsync(string mailbox, string scene, string expectedText, DateTimeOffset earliest)
            {
                var received = await smtp.ReceiveAsync("accepted", token).WaitAsync(TimeSpan.FromSeconds(165), token);
                Assert.IsTrue(DateTimeOffset.UtcNow >= earliest);
                Assert.IsTrue(received.Authenticated);
                Assert.IsNotNull(received.Message);
                Assert.AreEqual(mailbox, received.Message.To.Mailboxes.Single().Address);
                Assert.AreEqual(scene, received.Message.Subject);
                StringAssert.Contains(received.Message.TextBody, expectedText);
            }

            async Task VerifyInboxAsync(HttpClient recipient, string scene)
            {
                var page = await recipient.GetFromJsonAsync<JsonElement>("/api/v1/notifications/my-inbox-messages?page=1&pageSize=20", token);
                var row = page.GetProperty("items").EnumerateArray().Single(item =>
                    item.TryGetProperty("sceneKey", out var key) && key.GetString() is reminder or escalation);
                Assert.AreEqual(scene, row.GetProperty("sceneKey").GetString());
                Assert.AreEqual(todo, row.GetProperty("deepLink").GetProperty("resourceId").GetGuid());
            }
        }
        finally
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await worker.StopAsync(stop.Token);
        }
    }

    /// <summary>真实办理、抄送、站内信及本机 TLS 邮件。按批驱动正式 Worker，以便精确检查拒收与重试之间的状态。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, false)]
    [DataRow(DatabaseProvider.MySql, true)]
    public async Task Completed_task_projects_cc_and_retries_only_the_requested_mail(DatabaseProvider provider, bool startTls)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = budget.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await using var inbox = new ControlledSmtpInbox(startTls);
        var (settings, configure) = SmtpServices(inbox);
        await using var factory = new FullNetApiFactory(provider, connection, settings, configureTestServices: configure);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        using var client = factory.CreateClientForHost("localhost");
        var access = await LoginAsHostAdminAsync(client, token);
        var actor = (await GetCurrentUserAsync(client, access, token)).Id;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        var reviewer = await factory.CreateHostIdentityAsync($"task.{Guid.CreateVersion7():N}",
            [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosComplete, WorkflowPermissions.CcRead]);
        using var handler = Client(factory, reviewer);
        // 办理权限不能用于读取消息中心的通知策略。
        using (var denied = await handler.GetAsync("/api/v1/notifications/producer-scenes?page=1&pageSize=100", token))
        {
            Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
            var problem = await denied.Content.ReadFromJsonAsync<JsonElement>(token);
            Assert.AreEqual("authorization.permission_denied", problem.GetProperty("code").GetString());
        }
        const string mailbox = "workflow@example.test";
        const string scene = "workflow.activity.completed";
        var draft = await CreateProfileAsync(client, access, "workflow-listener", "email.smtp", inbox.Configuration, "test://smtp", token);
        var profile = await PublishAndEnableAsync(client, access, draft, token);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            var result = await scope.ServiceProvider.GetRequiredService<RecipientEndpointStore>().UpsertAsync(actor,
                profile.LatestPublishedVersionId!.Value, "email", mailbox, NotificationRecipientEndpointStatuses.Verified, token);
            Assert.IsTrue(result.IsSuccess);
        }
        await CreateProducerSceneAsync(client, access, "workflow", scene, "transactional", ["inbox", "email"], token);
        await CreateAndPublishBindingAsync(client, access, "workflow-task-mail", "workflow", scene, profile.ProfileKey, "email", token);
        await PublishWorkflowChannelAsync(client, scene, "email", "流程办理完成");

        var form = await FormAsync(client, "members", [actor, reviewer.UserId]);
        var version = await PublishAsync(client, form, [
            Node("start", "start", new { nextNodeKeys = new[] { "task" } }),
            Node("task", "human.task", new
            {
                nextNodeKeys = new[] { "cc" }, taskPolicy = new { completionModeKey = "all" },
                assigneePolicy = new { sources = new[] { new { resolverKindKey = "specified_users", userIds = new[] { reviewer.UserId } } } },
                listeners = new[] { new { listenerKey = "done", eventKey = "completed", actionKey = "notify.initiator.email", actionVersion = 1 } }
            }),
            Cc("cc", "end", new { resolverKindKey = "initiator" }),
            Node("end", "end", new { })]);
        var start = await StartResponseAsync(client, version, "listener-mail", new { });
        var instance = start.GetProperty("id").GetGuid();
        var todo = start.GetProperty("activeTodoId").GetGuid();
        var runtime = await handler.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/todos/{todo:D}/runtime", token);
        var complete = new
        {
            expectedRevision = runtime.GetProperty("revision").GetInt64(),
            expectedFormRevision = runtime.GetProperty("submissionRevision").GetInt64(),
            fieldPatch = new { }, idempotencyKey = "task-completed"
        };
        for (var i = 0; i < 2; i++) await PostAsync(handler, $"/api/v1/workflow/todos/{todo:D}/complete", complete);
        await DrainAsync(factory);
        await using DbConnection db = provider == DatabaseProvider.SqlServer ? new SqlConnection(connection)
            : new MySqlConnection(Migration114To126RecoveryTestSupport.MySqlQueryConnectionString(connection));
        Assert.AreEqual("completed", await StatusAsync(db, instance));

        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection, settings,
            "Workflow.TaskNotifications", nameof(RealOutboxProcessor), configureServices: services =>
            {
                services.AddOptions<RealOutboxOptions>();
                services.AddSingleton<RealOutboxProcessor>();
            }, configureTargetServices: configure);
        var pump = worker.Services.GetRequiredService<RealOutboxProcessor>();
        for (var i = 0; i < 8 && await pump.ProcessOnceAsync(token) != 0; i++) { }
        var events = (await db.QueryAsync<(byte[] Payload, int Processed)>(
            "SELECT Payload,CASE WHEN ProcessedAtUtc IS NULL THEN 0 ELSE 1 END AS Processed FROM fn_outbox_message WHERE MessageType=@type",
            new { type = WorkflowNotificationIntegrationEventTypes.ActivityListenerRequested })).ToArray();
        Assert.HasCount(2, events);
        Assert.IsTrue(events.All(item => item.Processed == 1), "办理和抄送事件均须由真实 Outbox 消费完成。");

        const string messages = "/api/v1/notifications/my-inbox-messages?page=1&pageSize=20";
        var mine = $"/api/v1/workflow/cc/mine?instanceId={instance:D}&page=1";
        var copies = await handler.GetFromJsonAsync<JsonElement>(mine, token);
        Assert.AreEqual(0, copies.GetArrayLength());
        async Task<JsonElement[]> ReadInboxAsync()
        {
            var page = await client.GetFromJsonAsync<JsonElement>(messages, token);
            return page.GetProperty("items").EnumerateArray().Where(row =>
                row.TryGetProperty("deepLink", out var link) && link.ValueKind == JsonValueKind.Object &&
                link.GetProperty("resourceId").GetGuid() == instance).ToArray();
        }
        var rows = await ReadInboxAsync();
        var copy = rows.Single(row => row.GetProperty("sceneKey").GetString() == "workflow.cc.assigned");
        var activity = rows.Single(row => row.GetProperty("sceneKey").GetString() == scene);
        Assert.AreEqual("workflow_instance", activity.GetProperty("deepLink").GetProperty("resourceTypeKey").GetString());
        await PostAsync(client, $"/api/v1/notifications/my-inbox-messages/{copy.GetProperty("id").GetGuid():D}/read", new { });
        var cc = (await client.GetFromJsonAsync<JsonElement>(mine, token)).EnumerateArray().Single();
        Assert.IsTrue(!cc.TryGetProperty("readAtUtc", out var read) || read.ValueKind == JsonValueKind.Null);
        await PostAsync(client, $"/api/v1/workflow/cc/{cc.GetProperty("id").GetGuid():D}/read", new { });

        async Task<Guid> EmailIdAsync()
        {
            var page = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications/deliveries", token);
            return page.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("channelKey").GetString() == "email")
                .GetProperty("id").GetGuid();
        }
        var id = await EmailIdAsync();
        async Task<int> SendBatchAsync()
        {
            await using var scope = worker.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<NotificationDeliveryBatchProcessor>().ProcessPendingAsync(token);
        }
        async Task<string> DeliverAsync(string outcome)
        {
            var pending = inbox.ReceiveAsync(outcome, token);
            Assert.AreEqual(1, await SendBatchAsync());
            var received = await pending.WaitAsync(TimeSpan.FromSeconds(10), token);
            Assert.IsTrue(received.Authenticated);
            Assert.IsNotNull(received.Message);
            Assert.AreEqual(mailbox, received.Message.To.Mailboxes.Single().Address);
            StringAssert.Contains(received.Message.TextBody, instance.ToString("D"));
            Assert.IsFalse(string.IsNullOrWhiteSpace(received.Message.MessageId));
            return received.Message.MessageId;
        }
        var first = await DeliverAsync("temporary_rejection");
        var retry = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
        Assert.AreEqual("transient", retry.Attempts.Single().ResultCategoryKey);
        Assert.IsNotNull(retry.NextAttemptAtUtc);
        // 模拟事件更换信封后重放，不能重建站内信、清除已读或绕开原投递的退避时间。
        await using (var scope = worker.Services.CreateAsyncScope())
        {
            var listener = scope.ServiceProvider.GetServices<IIntegrationEventHandler>()
                .Single(item => item.EventType == WorkflowNotificationIntegrationEventTypes.ActivityListenerRequested);
            foreach (var item in events)
                await listener.HandleAsync(new IntegrationEventContext(Guid.CreateVersion7(), listener.EventType, 1, null, null, DateTimeOffset.UtcNow),
                    item.Payload, token);
        }
        Assert.AreEqual(id, await EmailIdAsync());
        var replay = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
        Assert.AreEqual(retry.NextAttemptAtUtc, replay.NextAttemptAtUtc);
        var after = await ReadInboxAsync();
        Assert.AreEqual(rows.Length, after.Length);
        Assert.AreEqual("read", after.Single(row => row.GetProperty("id").GetGuid() == copy.GetProperty("id").GetGuid()).GetProperty("status").GetString());
        var delay = retry.NextAttemptAtUtc.Value - DateTimeOffset.UtcNow;
        if (delay > TimeSpan.Zero) await Task.Delay(delay + TimeSpan.FromMilliseconds(50), token);
        Assert.AreEqual(first, await DeliverAsync("accepted"));
        var sent = await NotificationDeliveryWorkerAssertions.GetDeliveryAsync(client, access, id, token);
        Assert.AreEqual("sent", sent.StatusKey);
        Assert.HasCount(2, sent.Attempts);
        Assert.AreEqual(0, await SendBatchAsync());
        Assert.IsFalse(inbox.HasPendingConnection);
        Assert.AreEqual("completed", await StatusAsync(db, instance));
    }
}
