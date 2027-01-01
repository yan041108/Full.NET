using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Abstractions.Results;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.ManageDingTalkApprovalSync;
using Full.NET.Modules.Notifications.Providers.DingTalk;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using static Full.NET.IntegrationTests.Notifications.NotificationProfileBindingAssertions;
using static Full.NET.IntegrationTests.Workflow.WorkflowDurableDelayApiTests;

namespace Full.NET.IntegrationTests.Notifications;

/// <summary>使用真实数据库和独立 Worker 宿主验证钉钉创建占用、回执不明及安全补偿。</summary>
[TestClass]
public sealed class DingTalkApprovalSyncRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Unconfirmed_approval_creation_is_not_replayed(DatabaseProvider provider)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = budget.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());

        var secret = new ToggleSecretResolver();
        var transport = new ApprovalTransport();
        RegistrationRace? registrationRace = null;
        var callbackVariable = $"FULLNET_TEST_DINGTALK_APPROVAL_{Guid.NewGuid():N}";
        const string callbackSecret = "fixture-dingtalk-approval-callback-secret";
        var settings = new Dictionary<string, string?>
        {
            ["Notifications:Providers:DingTalk:Enabled"] = "true",
            ["Notifications:Providers:DingTalk:Workflow:Enabled"] = "true",
            ["Notifications:Providers:DingTalk:Workflow:ProcessCode"] = "local-approval",
            ["Notifications:Providers:DingTalk:Workflow:AgentId"] = "1",
            ["Notifications:Providers:DingTalk:Workflow:AppKey"] = "test-app",
            ["Notifications:Providers:DingTalk:Workflow:AppSecretReference"] = "test://app",
            ["Notifications:Providers:DingTalk:Workflow:CallbackSecretReference"] = $"env://{callbackVariable}",
            ["Notifications:Providers:DingTalk:Workflow:ReconciliationFieldName"] = "Full.NET 关联编号",
        };

        await using var api = new FullNetApiFactory(provider, connection, settings, configureTestServices: ConfigureApi);
        await api.InitializeAsync(token, useSchemaTemplate: false);
        using var client = api.CreateClientForHost("localhost");
        var operatorIdentity = await api.CreateHostIdentityAsync("dingtalk-sync-operator",
        [
            DingTalkApprovalSyncPermissions.Read, DingTalkApprovalSyncPermissions.Create, DingTalkApprovalSyncPermissions.Retry,
            DingTalkApprovalSyncPermissions.Reconcile, WorkflowPermissions.InstancesRead, WorkflowPermissions.InstancesStart,
            WorkflowPermissions.FormsCreate, WorkflowPermissions.FormsPublish,
            WorkflowPermissions.DefinitionsCreate, WorkflowPermissions.DefinitionsPublish
        ], token);
        client.DefaultRequestHeaders.Authorization = new("Bearer", operatorIdentity.AccessToken);
        using var primary = await BuildWorkerAsync("DingTalkApproval.Primary");
        using var replacement = await BuildWorkerAsync("DingTalkApproval.Replacement");

        var hostVersion = await PublishApprovalReferenceAsync(client);
        var hostInstance = await StartInstanceAsync(client, hostVersion, "preflight");
        var hostDetail = await client.GetFromJsonAsync<JsonElement>($"/api/v1/workflow/instances/{hostInstance:D}", token);
        Assert.AreEqual(hostInstance, hostDetail.GetProperty("id").GetGuid());
        using var tenantClient = api.CreateClientForHost("localhost");
        var tenantLogin = await LoginAsHostAdminAsync(tenantClient, token);
        tenantClient.DefaultRequestHeaders.Authorization = new("Bearer", await EnterAcmeTenantAsync(tenantClient, tenantLogin, token));
        var tenantVersion = await PublishApprovalReferenceAsync(tenantClient);
        var tenantInstance = await StartInstanceAsync(tenantClient, tenantVersion, "tenant-reference");

        await RegisterAsync(client, Guid.Empty, "empty", HttpStatusCode.BadRequest);
        await RegisterAsync(client, Guid.CreateVersion7(), "unknown", HttpStatusCode.NotFound);
        await RegisterAsync(client, tenantInstance, "foreign-tenant", HttpStatusCode.NotFound);
        await RegisterAsync(tenantClient, hostInstance, "foreign-host", HttpStatusCode.NotFound);

        using var limitedClient = api.CreateClientForHost("localhost");
        var creator = await api.CreateHostIdentityAsync("dingtalk-sync-creator",
            [DingTalkApprovalSyncPermissions.Read, DingTalkApprovalSyncPermissions.Create], token);
        limitedClient.DefaultRequestHeaders.Authorization = new("Bearer", creator.AccessToken);
        await RegisterAsync(limitedClient, hostInstance, "without-workflow-permission", HttpStatusCode.Forbidden);

        var unrelated = await api.CreateHostIdentityAsync("dingtalk-sync-non-participant",
            [DingTalkApprovalSyncPermissions.Read, DingTalkApprovalSyncPermissions.Create, WorkflowPermissions.InstancesRead], token);
        limitedClient.DefaultRequestHeaders.Authorization = new("Bearer", unrelated.AccessToken);
        await RegisterAsync(limitedClient, hostInstance, "without-participation", HttpStatusCode.Forbidden,
            WorkflowErrorCodes.InstanceForbidden);

        foreach (var owner in new[] { client, tenantClient })
        {
            var page = await owner.GetFromJsonAsync<PagedResult<DingTalkApprovalSyncResponse>>(Route, token);
            Assert.IsNotNull(page);
            Assert.AreEqual(0L, page.Total);
        }
        Assert.AreEqual(0, await PollAsync(primary, token));
        Assert.AreEqual(0, transport.Creates);

        // 已知从未发送的前置条件错误在修复凭据后允许人工重试。
        secret.Enabled = false;
        var sameInputRace = new RegistrationRace(hostInstance);
        Volatile.Write(ref registrationRace, sameInputRace);
        var original = new CreateDingTalkApprovalSyncRequest(hostInstance, "test_user", 1, "preflight", null);
        var concurrent = await Task.WhenAll(
            PostRegistrationAsync(client, original, HttpStatusCode.OK),
            PostRegistrationAsync(client, original with { OriginatorUserId = " test_user ", Title = " preflight ", Summary = " " },
                HttpStatusCode.OK));
        var preflight = concurrent[0]!;
        Assert.AreEqual(hostInstance, preflight.WorkflowInstanceId);
        Assert.AreEqual(preflight, concurrent[1]);
        Assert.IsNull(preflight.Summary);
        Assert.AreEqual(2, sameInputRace.Arrivals);
        Assert.AreEqual(1, sameInputRace.UniqueViolations);
        Volatile.Write(ref registrationRace, null);

        foreach (var changed in new[]
        {
            original with { OriginatorUserId = "other_user" },
            original with { DeptId = 2 },
            original with { Title = "different title" },
            original with { Summary = "different summary" }
        })
        {
            await PostRegistrationAsync(client, changed, HttpStatusCode.Conflict, NotificationsErrorCodes.ApprovalRegistrationConflict);
        }
        var hostMirrors = await client.GetFromJsonAsync<PagedResult<DingTalkApprovalSyncResponse>>(Route, token);
        Assert.IsNotNull(hostMirrors);
        Assert.AreEqual(1L, hostMirrors.Total);
        Assert.AreEqual(preflight, hostMirrors.Items.Single());
        Assert.AreEqual(0, await PollAsync(primary, token));
        var failed = await ReadAsync(preflight.Id);
        Assert.AreEqual(DingTalkApprovalSyncStatusKeys.OutboundFailed, failed.StatusKey);
        Assert.AreEqual("secret_missing", failed.LastErrorCode);
        Assert.AreEqual(0, transport.Creates);

        secret.Enabled = true;
        var accepted = await RetryAsync(preflight.Id, HttpStatusCode.OK);
        Assert.AreEqual(DingTalkApprovalSyncStatusKeys.Running, accepted!.StatusKey);
        Assert.AreEqual("confirmed-instance", accepted.DingTalkProcessInstanceId);
        Assert.IsNull(accepted.LastErrorCode);
        Assert.AreEqual(accepted, await PostRegistrationAsync(client, original, HttpStatusCode.OK));
        Assert.AreEqual(1, transport.Creates);

        var recoverable = await AssertUnconfirmedAsync(interrupt: false);
        var interrupted = await AssertUnconfirmedAsync(interrupt: true);
        var beforeConfirm = transport.Creates;
        transport.Approval = new DingTalkProcessInstanceSnapshot(
            "existing-provider-id", "COMPLETED", "agree", null, "test_user", interrupted.Id.ToString("N"));
        await ReconcileAsync(client, recoverable.Id, "existing-provider-id", HttpStatusCode.Conflict);

        // 即使查询结果中的关联字段吻合，也不能占用另一条镜像已经绑定的远端实例。
        transport.Approval = new DingTalkProcessInstanceSnapshot(
            "confirmed-instance", "RUNNING", null, null, "test_user", recoverable.Id.ToString("N"));
        await ReconcileAsync(client, recoverable.Id, "confirmed-instance", HttpStatusCode.Conflict);

        transport.Approval = new DingTalkProcessInstanceSnapshot(
            "existing-provider-id", "COMPLETED", "agree", null, "wrong-user", recoverable.Id.ToString("N"));
        await ReconcileAsync(client, recoverable.Id, "existing-provider-id", HttpStatusCode.Conflict);

        transport.Approval = new DingTalkProcessInstanceSnapshot(
            "existing-provider-id", "COMPLETED", "agree", null, "test_user", recoverable.Id.ToString("N"));
        var linked = await ReconcileAsync(client, recoverable.Id, "existing-provider-id", HttpStatusCode.OK);
        Assert.AreEqual("existing-provider-id", linked!.DingTalkProcessInstanceId);
        Assert.AreEqual(DingTalkApprovalSyncStatusKeys.Completed, linked.StatusKey);
        Assert.AreEqual("agree", linked.ExternalResultKey);
        Assert.IsFalse(linked.CanReconcile);
        var lookups = transport.Lookups;
        Assert.AreEqual(linked, await ReconcileAsync(client, recoverable.Id, "existing-provider-id", HttpStatusCode.OK));
        Assert.AreEqual(lookups, transport.Lookups);
        await ReconcileAsync(client, recoverable.Id, "other-provider-id", HttpStatusCode.Conflict);
        Assert.AreEqual(beforeConfirm, transport.Creates);

        await using DbConnection auditDb = provider switch
        {
            DatabaseProvider.SqlServer => new SqlConnection(connection),
            DatabaseProvider.MySql => new MySqlConnection(connection),
            _ => RelationalProvider.Create(provider, connection),
        };
        Assert.AreEqual(1, await auditDb.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM fn_notifications_domain_audit WHERE OperationKey='dingtalk_approval_sync.reconcile' AND OutcomeKey='succeeded'",
            cancellationToken: token)));

        var readOnly = await api.CreateHostIdentityAsync("dingtalk-sync-reader", [DingTalkApprovalSyncPermissions.Read]);
        using var reader = api.CreateClientForHost("localhost");
        reader.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", readOnly.AccessToken);
        using var denied = await reader.PostAsJsonAsync($"{Route}/{preflight.Id:D}/retry", new { }, token);
        Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
        await ReconcileAsync(reader, interrupted.Id, "existing-provider-id", HttpStatusCode.Forbidden);

        Environment.SetEnvironmentVariable(callbackVariable, callbackSecret);
        using var callbackClient = api.CreateClientForHost("localhost");
        try
        {
            await AssertTerminalSurvivesPollAsync(accepted, failPoll: false);
            var forFailedPoll = await RegisterWorkflowAsync("poll-failure");
            var running = await RetryAsync(forFailedPoll.Id, HttpStatusCode.OK);
            await AssertTerminalSurvivesPollAsync(running!, failPoll: true);
        }
        finally
        {
            Environment.SetEnvironmentVariable(callbackVariable, null);
        }

        var differentInputRace = new RegistrationRace(tenantInstance);
        Volatile.Write(ref registrationRace, differentInputRace);
        var tenantInput = new CreateDingTalkApprovalSyncRequest(tenantInstance, "test_user", 1, "tenant-reference", " summary ");
        var otherTenantInput = tenantInput with { Title = "different tenant draft" };
        var competing = await Task.WhenAll(
            tenantClient.PostAsJsonAsync(Route, tenantInput, token),
            tenantClient.PostAsJsonAsync(Route, otherTenantInput, token));
        using var firstReply = competing[0];
        using var secondReply = competing[1];
        var firstWon = firstReply.StatusCode == HttpStatusCode.OK;
        var winner = firstWon ? firstReply : secondReply;
        var loser = firstWon ? secondReply : firstReply;
        Assert.AreEqual(HttpStatusCode.OK, winner.StatusCode, await winner.Content.ReadAsStringAsync(token));
        Assert.AreEqual(HttpStatusCode.Conflict, loser.StatusCode, await loser.Content.ReadAsStringAsync(token));
        var conflict = await loser.Content.ReadFromJsonAsync<JsonElement>(token);
        Assert.AreEqual(NotificationsErrorCodes.ApprovalRegistrationConflict, conflict.GetProperty("code").GetString());
        var tenantMirror = await winner.Content.ReadFromJsonAsync<DingTalkApprovalSyncResponse>(token);
        Assert.IsNotNull(tenantMirror);
        Assert.AreEqual(tenantInstance, tenantMirror.WorkflowInstanceId);
        Assert.AreEqual(firstWon ? tenantInput.Title : otherTenantInput.Title, tenantMirror.Title);
        Assert.AreEqual("summary", tenantMirror.Summary);
        Assert.AreEqual(2, differentInputRace.Arrivals);
        Assert.AreEqual(1, differentInputRace.UniqueViolations);
        var tenantMirrors = await tenantClient.GetFromJsonAsync<PagedResult<DingTalkApprovalSyncResponse>>(Route, token);
        Assert.IsNotNull(tenantMirrors);
        Assert.AreEqual(1L, tenantMirrors.Total);
        Assert.AreEqual(tenantMirror, tenantMirrors.Items.Single());

        async Task AssertTerminalSurvivesPollAsync(DingTalkApprovalSyncResponse running, bool failPoll)
        {
            var processId = running.DingTalkProcessInstanceId!;
            var held = new HeldStatusQuery(processId);
            transport.StatusQuery = held;
            using var polling = CancellationTokenSource.CreateLinkedTokenSource(token);
            var pending = PollAsync(primary, polling.Token);
            try
            {
                await held.Entered.Task.WaitAsync(TimeSpan.FromSeconds(25), token);
                var finalStatus = failPoll ? "TERMINATED" : "COMPLETED";
                var finalResult = failPoll ? "cancel" : "agree";
                var first = await SendCallbackAsync(processId, finalStatus, finalResult, "2026-12-02T00:00:00Z");
                Assert.AreEqual(running.Id, first.SyncRecordId);
                Assert.AreEqual(failPoll ? DingTalkApprovalSyncStatusKeys.Terminated : DingTalkApprovalSyncStatusKeys.Completed, first.StatusKey);
                var terminal = await ReadAsync(running.Id);
                Assert.AreEqual(finalStatus, terminal.ExternalStatusKey);
                Assert.AreEqual(finalResult, terminal.ExternalResultKey);
                Assert.IsNull(terminal.LastErrorCode);
                Assert.IsNotNull(terminal.LastSyncedAtUtc);

                if (failPoll)
                    held.Result.SetException(new DingTalkTransportException(DingTalkTransportFailureKind.Transient, "模拟迟到的轮询失败。"));
                else
                    held.Result.SetResult(new DingTalkProcessInstanceSnapshot(processId, "TERMINATED", "cancel", null));

                Assert.AreEqual(0, await pending);
                foreach (var (status, result, time) in new (string Status, string? Result, string EventTime)[]
                {
                    (finalStatus, finalResult, "2026-12-02T00:00:00Z"),
                    ("COMPLETED", "refuse", "2026-12-01T00:00:00Z"),
                    ("TERMINATED", "cancel", "2026-12-01T00:00:00Z"),
                    ("RUNNING", null, "2026-12-01T00:00:00Z"),
                })
                {
                    var replay = await SendCallbackAsync(processId, status, result, time);
                    Assert.AreEqual(first, replay);
                    Assert.AreEqual(terminal, await ReadAsync(running.Id));
                }
            }
            finally
            {
                await polling.CancelAsync();
                try { await pending; }
                catch (OperationCanceledException) when (polling.IsCancellationRequested) { }
                transport.StatusQuery = null;
            }
        }

        async Task<DingTalkApprovalSyncCallbackAcceptedResponse> SendCallbackAsync(
            string processInstanceId, string status, string? result, string eventTime)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(new { processInstanceId, status, result, eventTime });
            using var request = new HttpRequestMessage(HttpMethod.Post, Route + "/callback") { Content = new ByteArrayContent(body) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.Add(DingTalkApprovalSyncCallbackVerifier.SignatureHeaderName,
                DingTalkApprovalSyncCallbackVerifier.Sign(body, callbackSecret));
            using var response = await callbackClient.SendAsync(request, token);
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            return (await response.Content.ReadFromJsonAsync<DingTalkApprovalSyncCallbackAcceptedResponse>(token))!;
        }

        void ConfigureApi(IServiceCollection services)
        {
            Configure(services);
            var descriptor = services.Last(service => service.ServiceType == typeof(ICommandExecutor));
            var createExecutor = descriptor.ImplementationFactory!;
            services.Replace(ServiceDescriptor.Scoped<ICommandExecutor>(provider => new RacingRegistrationExecutor(
                (ICommandExecutor)createExecutor(provider), () => Volatile.Read(ref registrationRace))));
        }

        void Configure(IServiceCollection services)
        {
            services.Replace(ServiceDescriptor.Singleton<INotificationSecretResolver>(secret));
            services.Replace(ServiceDescriptor.Singleton<IDingTalkTransport>(transport));
        }

        Task<IHost> BuildWorkerAsync(string name) => IntegrationWorkerHostFactory.BuildAsync(
            provider, connection, settings, name, "NoHostedLoop", configureTargetServices: Configure);

        async Task<DingTalkApprovalSyncResponse> AssertUnconfirmedAsync(bool interrupt)
        {
            var record = await RegisterWorkflowAsync(interrupt ? "interrupted" : "lost-response");
            var call = new HeldCreation();
            transport.Hold = call;
            var before = transport.Creates;
            using var dispatch = CancellationTokenSource.CreateLinkedTokenSource(token);
            var pending = PollAsync(primary, dispatch.Token);
            try
            {
                var dispatched = await call.Sent.Task.WaitAsync(TimeSpan.FromSeconds(25), token);
                Assert.AreEqual("Full.NET 关联编号", dispatched.CorrelationFieldName);
                Assert.AreEqual(record.Id.ToString("N"), dispatched.CorrelationValue);
                await AssertNeedsReconciliationAsync(record.Id);
                Assert.AreEqual(0, await PollAsync(replacement, token));
                Assert.AreEqual(before + 1, transport.Creates);

                if (interrupt)
                {
                    await dispatch.CancelAsync();
                    await Assert.ThrowsAsync<OperationCanceledException>(() => pending);
                }
                else
                {
                    call.Release.TrySetResult();
                    Assert.AreEqual(0, await pending);
                }

                await AssertNeedsReconciliationAsync(record.Id);
                Assert.AreEqual(0, await PollAsync(replacement, token));
                Assert.AreEqual(before + 1, transport.Creates);
            }
            finally
            {
                await dispatch.CancelAsync();
                try { await pending; }
                catch (OperationCanceledException) when (dispatch.IsCancellationRequested) { }
                transport.Hold = null;
            }
            return await ReadAsync(record.Id);
        }

        async Task AssertNeedsReconciliationAsync(Guid id)
        {
            var current = await ReadAsync(id);
            Assert.AreEqual(DingTalkApprovalSyncStatusKeys.OutboundUnknown, current.StatusKey);
            Assert.AreEqual("creation_reconciliation_pending", current.LastErrorCode);
            Assert.IsTrue(current.CanReconcile);
            Assert.IsNull(current.DingTalkProcessInstanceId);
            Assert.IsNull(current.LastSyncedAtUtc);
            await RetryAsync(id, HttpStatusCode.Conflict);
        }

        async Task<DingTalkApprovalSyncResponse> RegisterWorkflowAsync(string title)
        {
            var instanceId = await StartInstanceAsync(client, hostVersion, title);
            return (await RegisterAsync(client, instanceId, title, HttpStatusCode.OK))!;
        }

        async Task<DingTalkApprovalSyncResponse?> RegisterAsync(
            HttpClient owner, Guid instanceId, string title, HttpStatusCode expected, string? expectedCode = null) =>
            await PostRegistrationAsync(owner,
                new CreateDingTalkApprovalSyncRequest(instanceId, "test_user", 1, title, null), expected, expectedCode);

        async Task<DingTalkApprovalSyncResponse?> PostRegistrationAsync(
            HttpClient owner, CreateDingTalkApprovalSyncRequest request, HttpStatusCode expected, string? expectedCode = null)
        {
            using var response = await owner.PostAsJsonAsync(Route, request, token);
            Assert.AreEqual(expected, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            if (expectedCode is not null)
            {
                var problem = await response.Content.ReadFromJsonAsync<JsonElement>(token);
                Assert.AreEqual(expectedCode, problem.GetProperty("code").GetString());
            }
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<DingTalkApprovalSyncResponse>(token)
                : null;
        }

        async Task<DingTalkApprovalSyncResponse?> RetryAsync(Guid id, HttpStatusCode expected)
        {
            using var response = await client.PostAsJsonAsync($"{Route}/{id:D}/retry", new { }, token);
            Assert.AreEqual(expected, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<DingTalkApprovalSyncResponse>(token)
                : null;
        }

        async Task<DingTalkApprovalSyncResponse?> ReconcileAsync(HttpClient owner, Guid id, string processInstanceId, HttpStatusCode expected)
        {
            using var response = await owner.PostAsJsonAsync($"{Route}/{id:D}/reconcile",
                new ReconcileDingTalkApprovalSyncRequest(processInstanceId, "ticket:approval-recovery"), token);
            Assert.AreEqual(expected, response.StatusCode, await response.Content.ReadAsStringAsync(token));
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<DingTalkApprovalSyncResponse>(token)
                : null;
        }

        async Task<DingTalkApprovalSyncResponse> ReadAsync(Guid id) =>
            (await client.GetFromJsonAsync<DingTalkApprovalSyncResponse>($"{Route}/{id:D}", token))!;
    }

    private static async Task<Guid> PublishApprovalReferenceAsync(HttpClient client)
    {
        var form = await PostAsync(client, "/api/v1/workflow/forms", new
        {
            formKey = $"dingtalk.mirror.{Guid.NewGuid():N}",
            draft = new
            {
                schemaVersion = 1,
                adapterVersion = 1,
                sections = new[]
                {
                    new
                    {
                        sectionKey = "main",
                        fields = new[] { new { fieldKey = "flag", fieldTypeKey = "switch", required = false, constraints = new { } } }
                    }
                }
            }
        }, HttpStatusCode.Created);
        var formId = form.GetProperty("id").GetGuid();
        var formVersion = await PostAsync(client, $"/api/v1/workflow/forms/{formId:D}/publish", new { expectedRevision = 1 });
        return await PublishNodesAsync(client, formVersion.GetProperty("id").GetGuid(),
        [
            new { nodeKey = "start", nodeTypeKey = "start", nodeSchemaVersion = 1, config = new { nextNodeKeys = new[] { "end" } } },
            new { nodeKey = "end", nodeTypeKey = "end", nodeSchemaVersion = 1, config = new { } }
        ]);
    }

    private static async Task<Guid> StartInstanceAsync(HttpClient client, Guid definitionVersionId, string title)
    {
        var instance = await PostAsync(client, "/api/v1/workflow/instances", new
        {
            definitionVersionId,
            businessType = "dingtalk.mirror",
            businessId = title,
            initialValues = new { },
            idempotencyKey = title
        }, HttpStatusCode.Created);
        return instance.GetProperty("id").GetGuid();
    }

    private const string Route = "/api/v1/notifications/dingtalk/approval-sync";

    private static async Task<int> PollAsync(IHost host, CancellationToken token)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DingTalkApprovalSyncService>().ProcessPendingAsync(token);
    }

    /// <summary>在两次写入都到达数据库前暂停，确保触发真实唯一键竞争。</summary>
    private sealed class RegistrationRace(Guid workflowInstanceId)
    {
        public Guid WorkflowInstanceId { get; } = workflowInstanceId;
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Arrivals;
        public int UniqueViolations;
    }

    private sealed class RacingRegistrationExecutor(ICommandExecutor inner, Func<RegistrationRace?> getRace) : ICommandExecutor
    {
        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
        {
            var race = getRace();
            if (race is null || statement.Name != "notifications.dingtalk_approval_sync.insert"
                || parameters is not IReadOnlyDictionary<string, object?> values
                || !values.TryGetValue("WorkflowInstanceId", out var value) || value is not Guid id || id != race.WorkflowInstanceId)
            {
                return await inner.ExecuteAsync(statement, parameters, cancellationToken);
            }

            if (Interlocked.Increment(ref race.Arrivals) == 2)
            {
                race.Ready.TrySetResult();
            }

            await race.Ready.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            try
            {
                return await inner.ExecuteAsync(statement, parameters, cancellationToken);
            }
            catch (DataCommandException exception) when (exception.Kind == DataCommandFailureKind.UniqueConstraint)
            {
                Interlocked.Increment(ref race.UniqueViolations);
                throw;
            }
        }
    }

    private sealed class ToggleSecretResolver : INotificationSecretResolver
    {
        internal bool Enabled { get; set; }

        public ValueTask<string?> ResolveAsync(string providerTypeKey, string? secretReference, CancellationToken cancellationToken) =>
            ValueTask.FromResult<string?>(Enabled ? "fixture-secret" : null);
    }

    private sealed class HeldCreation
    {
        internal TaskCompletionSource<DingTalkCreateProcessInstanceCommand> Sent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed record HeldStatusQuery(string ProcessInstanceId)
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<DingTalkProcessInstanceSnapshot> Result { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class ApprovalTransport : IDingTalkTransport
    {
        private int creates;
        internal int Creates => Volatile.Read(ref creates);
        internal HeldCreation? Hold { get; set; }
        internal HeldStatusQuery? StatusQuery { get; set; }
        internal DingTalkProcessInstanceSnapshot? Approval { get; set; }
        internal int Lookups { get; private set; }

        public ValueTask<DingTalkAccessToken> GetAccessTokenAsync(string appKey, string appSecret, CancellationToken token) =>
            ValueTask.FromResult(new DingTalkAccessToken("fixture-token", DateTimeOffset.UtcNow.AddHours(1)));

        public async ValueTask<string> CreateProcessInstanceAsync(
            string accessToken, DingTalkCreateProcessInstanceCommand command, CancellationToken token)
        {
            Interlocked.Increment(ref creates);
            var hold = Hold;
            if (hold is null) return command.Title == "poll-failure" ? "poll-failure-instance" : "confirmed-instance";
            if (!hold.Sent.TrySetResult(command)) return "unexpected-duplicate";
            await hold.Release.Task.WaitAsync(token);
            throw new DingTalkTransportException(DingTalkTransportFailureKind.Unknown, "模拟创建回执丢失。");
        }

        public ValueTask<DingTalkProcessInstanceSnapshot> GetProcessInstanceAsync(
            string accessToken, string processInstanceId, CancellationToken token, string? correlationFieldName = null)
        {
            if (correlationFieldName is null)
            {
                var query = StatusQuery;
                if (query?.ProcessInstanceId != processInstanceId)
                    return ValueTask.FromResult(new DingTalkProcessInstanceSnapshot(processInstanceId, "RUNNING", null, null));

                query.Entered.TrySetResult();
                return new ValueTask<DingTalkProcessInstanceSnapshot>(query.Result.Task.WaitAsync(token));
            }

            Lookups++;
            Assert.AreEqual("Full.NET 关联编号", correlationFieldName);
            var approval = Approval;
            return ValueTask.FromResult(approval is not null && approval.ProcessInstanceId == processInstanceId
                ? approval
                : throw new DingTalkTransportException(DingTalkTransportFailureKind.Permanent, "钉钉审批实例不存在。"));
        }

        public ValueTask<string> CreateAndDeliverAsync(
            string accessToken, DingTalkCreateAndDeliverCommand command, CancellationToken token) =>
            throw new NotSupportedException("测试只使用审批创建接口。");
    }
}
