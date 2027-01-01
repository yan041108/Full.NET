using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.EnterpriseRequest;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Features.ManageConnectorCalls;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using static Full.NET.IntegrationTests.Workflow.WorkflowDurableDelayApiTests;

namespace Full.NET.IntegrationTests.Workflow;

/// <summary>重启独立 Worker 后，按连接器的幂等能力验证持久回执、重试和挂起。</summary>
[TestClass]
public sealed partial class WorkflowConnectorWorkerRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, false)]
    [DataRow(DatabaseProvider.MySql, false)]
    [DataRow(DatabaseProvider.SqlServer, true)]
    [DataRow(DatabaseProvider.MySql, true)]
    public async Task Crashed_worker_reuses_saved_results_and_retries_only_idempotent_calls(
        DatabaseProvider provider, bool supportsIdempotency)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = budget.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var settings = ConnectorSettings(supportsIdempotency);
        using var api = new FullNetApiFactory(provider, connection, settings);
        await api.InitializeAsync(token, useSchemaTemplate: false);
        using var client = api.CreateClientForHost("localhost");
        await AuthorizeOperatorAsync(api, client);
        var version = await PublishAsync(client);

        await using DbConnection db = provider == DatabaseProvider.SqlServer
            ? new SqlConnection(connection)
            : new MySqlConnection(Migration114To126RecoveryTestSupport.MySqlQueryConnectionString(connection));
        await db.OpenAsync(token);

        var directory = Directory.CreateTempSubdirectory("fullnet-workflow-connector-process-");
        var processSettings = WorkerSettings(settings, directory, supportsIdempotency);
        var verified = false;
        try
        {
            var recorded = await StartInstanceAsync(client, version, "with-response");
            await using var source = await StartWorkerAsync("connector-source", 1);
            await WaitUntilAsync(() => HasCallStatusAsync(recorded, "result_ready"), "已完成请求的回执落库", token);
            var recordedBefore = (await ReadCallAsync(recorded))!;
            var receipt = recordedBefore.Attempts.Single();
            Assert.AreEqual("succeeded", receipt.OutcomeKey);
            Assert.AreEqual(200, receipt.HttpStatusCode);
            Assert.IsFalse(string.IsNullOrWhiteSpace(receipt.ResponseHash));
            Assert.AreEqual(0, await CountStepsAsync(recorded, "yes"));

            var uncertain = await StartInstanceAsync(client, version, "without-response");
            await WaitUntilAsync(() => Task.FromResult(directory.EnumerateFiles("*.request").Count() >= 2),
                "第二个请求进入等待回执的传输检查点", token);
            var uncertainBefore = (await ReadCallAsync(uncertain))!;
            var original = uncertainBefore.Attempts.Single();
            Assert.AreEqual("dispatched", uncertainBefore.StatusKey);
            Assert.AreEqual("inflight", original.StatusKey);
            await source.CrashAsync();

            // 新进程使用同一数据库及系统时钟，等原调度租约自然到期。
            await using var recovery = await StartWorkerAsync("connector-recovery", 2);
            Assert.AreNotEqual(source.Id, recovery.Id);
            await using var contender = supportsIdempotency ? await StartWorkerAsync("connector-recovery", 3) : null;
            if (contender is not null) Assert.AreNotEqual(recovery.Id, contender.Id);
            await WaitUntilAsync(async () => await InstanceStatusAsync(recorded) == "completed",
                "接管进程应用已落库回执并完成流程", token);
            var applied = (await ReadCallAsync(recorded))!;
            Assert.AreEqual("applied", applied.StatusKey);
            Assert.AreEqual(receipt, applied.Attempts.Single());
            Assert.IsTrue(applied.AppliedFormRevision > recordedBefore.InputFormRevision);
            Assert.AreEqual(1, await CountStepsAsync(recorded, "yes"));
            Assert.AreEqual(0, await CountStepsAsync(recorded, "no"));
            Assert.AreEqual(1, await CountStepsAsync(recorded, "end"));

            WorkflowConnectorCallResponse? remoteFailure = null;
            if (supportsIdempotency)
            {
                await WaitUntilAsync(async () => await InstanceStatusAsync(uncertain) == "completed",
                    "接管进程用原幂等键重试并完成流程", token);
                var completed = (await ReadCallAsync(uncertain))!;
                Assert.AreEqual(uncertainBefore.Id, completed.Id);
                Assert.AreEqual("applied", completed.StatusKey);
                Assert.IsFalse(completed.RequiresReconciliation);
                Assert.AreEqual(2, completed.AttemptCount);
                Assert.HasCount(2, completed.Attempts);
                Assert.AreEqual(original, completed.Attempts[0]);
                var retry = completed.Attempts[1];
                Assert.AreNotEqual(original.Id, retry.Id);
                Assert.AreEqual(original.LeaseGeneration + 1, retry.LeaseGeneration);
                Assert.AreEqual("received", retry.StatusKey);
                Assert.AreEqual("succeeded", retry.OutcomeKey);
                Assert.AreEqual(200, retry.HttpStatusCode);
                Assert.AreEqual(receipt.ResponseHash, retry.ResponseHash);
                Assert.AreEqual(1, await CountStepsAsync(uncertain, "yes"));
                Assert.AreEqual(0, await CountStepsAsync(uncertain, "no"));
                Assert.AreEqual(1, await CountStepsAsync(uncertain, "end"));
            }
            else
            {
                await AssertSuspendedAsync(uncertain, original, "workflow.connector.result_unconfirmed");

                var rejected = await StartInstanceAsync(client, version, "retry-503");
                await WaitUntilAsync(() => HasCallStatusAsync(rejected, "outcome_unknown"), "非幂等请求收到 503 后挂起", token);
                remoteFailure = (await ReadCallAsync(rejected))!;
                var rejectedAttempt = remoteFailure.Attempts.Single();
                Assert.AreEqual("outcome_unknown", rejectedAttempt.OutcomeKey);
                Assert.AreEqual(503, rejectedAttempt.HttpStatusCode);
                await AssertSuspendedAsync(rejected, rejectedAttempt, "workflow.connector.remote_failure");
            }

            // 所有接管进程退出后核对完整请求，同一次调用的重试必须复用请求体和幂等键。
            await recovery.CrashAsync();
            if (contender is not null) await contender.CrashAsync();
            var requestFiles = directory.GetFiles("*.request");
            Assert.HasCount(3, requestFiles);
            var requests = await Task.WhenAll(requestFiles.Select(async file =>
                JsonSerializer.Deserialize<RequestObservation>(await File.ReadAllTextAsync(file.FullName, token),
                    JsonSerializerOptions.Web)!));
            Assert.IsTrue(requests.All(item => item.Method == "POST"));
            var recordedRequest = requests.Single(item => item.Subject == "with-response");
            Assert.AreEqual(source.Id, recordedRequest.WorkerPid);
            Assert.AreEqual(recordedBefore.Id, recordedRequest.IdempotencyKey);
            Assert.IsFalse(recordedRequest.Replayed);
            var initialRequest = requests.Single(item => item.Subject == "without-response" && item.WorkerPid == source.Id);
            Assert.AreEqual(uncertainBefore.Id, initialRequest.IdempotencyKey);
            Assert.IsFalse(initialRequest.Replayed);

            if (contender is not null)
            {
                var retriedRequest = requests.Single(item => item.WorkerPid != source.Id);
                Assert.IsTrue(retriedRequest.WorkerPid == recovery.Id || retriedRequest.WorkerPid == contender.Id);
                Assert.AreEqual(initialRequest.Subject, retriedRequest.Subject);
                Assert.AreEqual(initialRequest.Body, retriedRequest.Body);
                Assert.AreEqual(initialRequest.IdempotencyKey, retriedRequest.IdempotencyKey);
                Assert.IsTrue(retriedRequest.Replayed);
                CollectionAssert.AreEquivalent(
                    new[] { $"{recordedBefore.Id:N}.receipt", $"{uncertainBefore.Id:N}.receipt" },
                    directory.GetFiles("*.receipt").Select(file => file.Name).ToArray());
            }
            else
            {
                var rejectedRequest = requests.Single(item => item.Subject == "retry-503");
                Assert.AreEqual(recovery.Id, rejectedRequest.WorkerPid);
                Assert.AreEqual(remoteFailure!.Id, rejectedRequest.IdempotencyKey);
            }

            verified = true;
        }
        finally
        {
            if (verified) directory.Delete(recursive: true);
            else Console.WriteLine($"连接器恢复失败的子进程日志目录：{directory.FullName}");
        }

        async Task AssertSuspendedAsync(Guid uncertain, WorkflowConnectorAttemptResponse original, string errorKey)
        {
            await WaitUntilAsync(() => HasCallStatusAsync(uncertain, "outcome_unknown"),
                "接管进程回收未确认请求的过期租约", token);
            var unresolved = (await ReadCallAsync(uncertain))!;
            Assert.AreEqual(errorKey, unresolved.ErrorKey);
            Assert.IsTrue(unresolved.RequiresReconciliation);
            Assert.AreEqual(original, unresolved.Attempts.Single());
            Assert.AreEqual("suspended", await InstanceStatusAsync(uncertain));
            var revision = await db.ExecuteScalarAsync<long>(new CommandDefinition(
                "SELECT Revision FROM fn_workflow_instance WHERE Id=@uncertain", new { uncertain }, cancellationToken: token));
            await PostAsync(client, $"/api/v1/workflow/instances/{uncertain:D}/resume",
                new { expectedRevision = revision, idempotencyKey = $"resume-{uncertain:N}" }, HttpStatusCode.Conflict);
            await PostAsync(client, $"/api/v1/workflow/instances/{uncertain:D}/connector-calls/{unresolved.Id:D}/reconcile",
                new ReconcileWorkflowConnectorRequest(revision, unresolved.Revision, "retry", null, "ticket:worker-crash",
                    "验证非幂等请求重试门禁", $"retry-{uncertain:N}"), HttpStatusCode.Conflict);
            // 同名的内部等待步骤在故障前已持久化。只有屏障释放才会创建网关续办。
            Assert.AreEqual(1, await db.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT COUNT(*) FROM fn_workflow_async_barrier
                WHERE InstanceId=@uncertain AND NodeKey='decide' AND ResumeWorkId IS NULL
                """, new { uncertain }, cancellationToken: token)));
            Assert.AreEqual(0, await CountStepsAsync(uncertain, "yes"));
            Assert.AreEqual(0, await CountStepsAsync(uncertain, "no"));
            Assert.AreEqual(0, await CountStepsAsync(uncertain, "end"));
        }

        Task<EnterpriseRequestWorkerProcess> StartWorkerAsync(string mode, int sequence) =>
            EnterpriseRequestWorkerProcess.StartAsync(api, directory.FullName, mode,
                Path.Combine(directory.FullName, "unused-gate"), sequence, additionalSettings: processSettings);

        Task<WorkflowConnectorCallResponse?> ReadCallAsync(Guid id) => ReadConnectorCallAsync(client, id, token);

        async Task<bool> HasCallStatusAsync(Guid id, string status) => (await ReadCallAsync(id))?.StatusKey == status;

        Task<string?> InstanceStatusAsync(Guid id) => db.ExecuteScalarAsync<string>(new CommandDefinition(
            "SELECT StatusKey FROM fn_workflow_instance WHERE Id=@id", new { id }, cancellationToken: token));

        Task<int> CountStepsAsync(Guid id, string node) => db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM fn_workflow_step WHERE InstanceId=@id AND NodeKey=@node",
            new { id, node }, cancellationToken: token));
    }

    private static async Task AuthorizeOperatorAsync(FullNetApiFactory api, HttpClient client)
    {
        var identity = await api.CreateHostIdentityAsync("connector-crash-" + Guid.NewGuid().ToString("N"),
        [
            WorkflowPermissions.FormsCreate, WorkflowPermissions.FormsPublish,
            WorkflowPermissions.DefinitionsCreate, WorkflowPermissions.DefinitionsPublish,
            WorkflowPermissions.InstancesStart, WorkflowPermissions.InstancesResume,
            WorkflowPermissions.ConnectorCallsRead, WorkflowPermissions.ConnectorCallsReconcile,
        ]);
        client.DefaultRequestHeaders.Authorization = new("Bearer", identity.AccessToken);
    }

    private static Dictionary<string, string?> WorkerSettings(
        Dictionary<string, string?> connector, DirectoryInfo directory, bool deduplicate) => new(connector)
    {
        ["RecoveryFixture:ConnectorRequestDirectory"] = directory.FullName,
        ["RecoveryFixture:ConnectorDeduplicateRequests"] = deduplicate.ToString(),
        ["Workflow:RecoveryWorker:LeaseSeconds"] = "30",
        ["Workflow:RecoveryWorker:RenewWhenRemainingSeconds"] = "10",
    };

    private static async Task<WorkflowConnectorCallResponse?> ReadConnectorCallAsync(
        HttpClient client, Guid id, CancellationToken token) =>
        (await client.GetFromJsonAsync<WorkflowConnectorCallPageResponse>(
            $"/api/v1/workflow/instances/{id:D}/connector-calls", token))!.Items.SingleOrDefault();

    private sealed record RequestObservation(int WorkerPid, string Subject, Guid IdempotencyKey, string Body, bool Replayed, string Method);

    private static Dictionary<string, string?> ConnectorSettings(bool supportsIdempotency) => new()
    {
        ["Workflow:HttpConnectors:0:Key"] = "test.crash",
        ["Workflow:HttpConnectors:0:Version"] = "1",
        ["Workflow:HttpConnectors:0:Target"] = "https://connector.example.org/crash",
        ["Workflow:HttpConnectors:0:AllowedScopes:0"] = "host",
        ["Workflow:HttpConnectors:0:SupportsIdempotency"] = supportsIdempotency.ToString(),
        ["Workflow:HttpConnectors:0:MaximumAttempts"] = "2",
        ["Workflow:HttpConnectors:0:TimeoutSeconds"] = "25",
        ["Workflow:HttpConnectors:0:RequestSchemaJson"] =
            """{"schemaVersion":1,"adapterVersion":1,"sections":[{"sectionKey":"main","fields":[{"fieldKey":"subject","fieldTypeKey":"text","required":true,"constraints":{}}]}]}""",
        ["Workflow:HttpConnectors:0:ResponseSchemaJson"] =
            """{"schemaVersion":1,"adapterVersion":1,"sections":[{"sectionKey":"main","fields":[{"fieldKey":"score","fieldTypeKey":"integer","required":true,"constraints":{}}]}]}""",
    };

    private static async Task<Guid> PublishAsync(HttpClient client)
    {
        var form = await PostAsync(client, "/api/v1/workflow/forms", new
        {
            formKey = "crash." + Guid.NewGuid().ToString("N"),
            draft = new
            {
                schemaVersion = 1, adapterVersion = 1,
                sections = new[]
                {
                    new
                    {
                        sectionKey = "main",
                        fields = new[]
                        {
                            new { fieldKey = "title", fieldTypeKey = "text", required = true, constraints = new { } },
                            new { fieldKey = "count", fieldTypeKey = "integer", required = false, constraints = new { } },
                        },
                    },
                },
            },
        }, HttpStatusCode.Created);
        var schema = await PostAsync(client, $"/api/v1/workflow/forms/{form.GetProperty("id").GetGuid():D}/publish",
            new { expectedRevision = 1 });
        return await PublishNodesAsync(client, schema.GetProperty("id").GetGuid(),
        [
            Node("start", "start", new { nextNodeKeys = new[] { "call" } }),
            Node("call", "integration.async_trigger", new
            {
                nextNodeKeys = new[] { "decide" },
                fieldPolicies = new { title = "readOnly", count = "editable" },
                connectorPolicy = new { connectorKey = "test.crash", connectorVersion = 1,
                    inputFields = new { subject = "title" }, outputFields = new { count = "score" } },
            }),
            Node("decide", "gateway.exclusive", new
            {
                nextNodeKeys = new[] { "yes", "no" },
                branches = new[] { new { branchKey = "yes", nextNodeKey = "yes",
                    condition = new { fieldKey = "count", @operator = "equals", value = 7 } } },
                defaultNextNodeKey = "no",
            }, ["call"]),
            Node("yes", "control.empty", new { nextNodeKeys = new[] { "end" } }),
            Node("no", "control.empty", new { nextNodeKeys = new[] { "end" } }),
            Node("end", "end", new { }),
        ]);
    }

    private static object Node(string key, string type, object config, string[]? dependencies = null) =>
        new { nodeKey = key, nodeTypeKey = type, nodeSchemaVersion = 1, config, awaitActivityNodeKeys = dependencies };

    private static async Task<Guid> StartInstanceAsync(HttpClient client, Guid version, string title) =>
        (await PostAsync(client, "/api/v1/workflow/instances", new
        {
            definitionVersionId = version, businessType = "external-recovery",
            businessId = Guid.NewGuid().ToString("N"), idempotencyKey = Guid.NewGuid().ToString("N"),
            initialValues = new { title, count = 1 },
        }, HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string checkpoint, CancellationToken token)
    {
        using var window = CancellationTokenSource.CreateLinkedTokenSource(token);
        window.CancelAfter(TimeSpan.FromSeconds(80));
        try
        {
            while (!await condition().WaitAsync(window.Token))
                await Task.Delay(150, window.Token);
        }
        catch (OperationCanceledException) when (window.IsCancellationRequested)
        {
            Assert.Fail($"等待恢复检查点超时。{checkpoint}");
        }
    }
}
