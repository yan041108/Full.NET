using System.Data.Common;
using System.Net;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.EnterpriseRequest;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Workflow.Features.ManageConnectorCalls;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using static Full.NET.IntegrationTests.Workflow.WorkflowDurableDelayApiTests;

namespace Full.NET.IntegrationTests.Workflow;

public sealed partial class WorkflowConnectorWorkerRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Idempotent_connector_stops_after_budget_is_exhausted(DatabaseProvider provider)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = budget.Token;
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var settings = ConnectorSettings(supportsIdempotency: true);
        using var api = new FullNetApiFactory(provider, connection, settings);
        await api.InitializeAsync(token, useSchemaTemplate: false);
        using var client = api.CreateClientForHost("localhost");
        await AuthorizeOperatorAsync(api, client);
        var version = await PublishAsync(client);

        await using DbConnection db = provider == DatabaseProvider.SqlServer
            ? new SqlConnection(connection)
            : new MySqlConnection(Migration114To126RecoveryTestSupport.MySqlQueryConnectionString(connection));
        await db.OpenAsync(token);
        var directory = Directory.CreateTempSubdirectory("fullnet-workflow-connector-exhaustion-");
        var processSettings = WorkerSettings(settings, directory, deduplicate: false);
        var verified = false;
        try
        {
            var unavailable = await StartInstanceAsync(client, version, "retry-503");
            await using var source = await StartWorkerAsync(1);
            var failed = await WaitForExhaustionAsync(unavailable);
            Assert.HasCount(2, failed.Attempts);
            foreach (var attempt in failed.Attempts) AssertUnavailable(attempt);
            Assert.HasCount(2, directory.GetFiles("*.request"), "每次已记账的尝试只允许一次实际 HTTP 请求。");

            var interrupted = await StartInstanceAsync(client, version, "retry-crash");
            await WaitUntilAsync(() => Task.FromResult(directory.EnumerateFiles("*.request").Count() >= 4),
                "最后一次请求已发出但尚未收到响应", token);
            var beforeCrash = (await ReadCallAsync(interrupted))!;
            Assert.AreEqual("dispatched", beforeCrash.StatusKey);
            Assert.HasCount(2, beforeCrash.Attempts);
            AssertUnavailable(beforeCrash.Attempts[0]);
            Assert.AreEqual("inflight", beforeCrash.Attempts[1].StatusKey);
            Assert.IsNull(beforeCrash.Attempts[1].HttpStatusCode);
            await source.CrashAsync();

            // 接管进程使用系统时钟回收最后一代租约。原 HTTP 结果缺失仍须保留为对账事实。
            await using var recovery = await StartWorkerAsync(2);
            Assert.AreNotEqual(source.Id, recovery.Id);
            var exhausted = await WaitForExhaustionAsync(interrupted);
            Assert.AreEqual(beforeCrash.Id, exhausted.Id);
            CollectionAssert.AreEqual(beforeCrash.Attempts.ToArray(), exhausted.Attempts.ToArray());
            var stillFailed = (await ReadCallAsync(unavailable))!;
            Assert.AreEqual(failed.StatusKey, stillFailed.StatusKey);
            Assert.AreEqual(failed.Revision, stillFailed.Revision);
            CollectionAssert.AreEqual(failed.Attempts.ToArray(), stillFailed.Attempts.ToArray());

            await recovery.CrashAsync();
            var files = directory.GetFiles("*.request");
            Assert.HasCount(4, files);
            var requests = await Task.WhenAll(files.Select(async file =>
                JsonSerializer.Deserialize<RequestObservation>(await File.ReadAllTextAsync(file.FullName, token),
                    JsonSerializerOptions.Web)!));
            Assert.IsTrue(requests.All(request => request.WorkerPid == source.Id && request.Method == "POST"));
            AssertRepeatedRequest("retry-503", failed.Id);
            AssertRepeatedRequest("retry-crash", exhausted.Id);
            verified = true;

            void AssertRepeatedRequest(string subject, Guid callId)
            {
                var attempts = requests.Where(request => request.Subject == subject).ToArray();
                Assert.HasCount(2, attempts);
                Assert.IsTrue(attempts.All(request => request.IdempotencyKey == callId));
                Assert.AreEqual(attempts[0].Body, attempts[1].Body);
            }
        }
        finally
        {
            if (verified) directory.Delete(recursive: true);
            else Console.WriteLine($"重试耗尽演练失败的子进程日志目录：{directory.FullName}");
        }

        Task<EnterpriseRequestWorkerProcess> StartWorkerAsync(int sequence) =>
            EnterpriseRequestWorkerProcess.StartAsync(api, directory.FullName, "connector-recovery",
                Path.Combine(directory.FullName, "unused-gate"), sequence, additionalSettings: processSettings);

        Task<WorkflowConnectorCallResponse?> ReadCallAsync(Guid id) => ReadConnectorCallAsync(client, id, token);

        async Task<WorkflowConnectorCallResponse> WaitForExhaustionAsync(Guid id)
        {
            await WaitUntilAsync(async () => (await ReadCallAsync(id))?.StatusKey == "outcome_unknown",
                "重试耗尽后进入对账", token);
            var call = (await ReadCallAsync(id))!;
            Assert.AreEqual("workflow.connector.retry_exhausted", call.ErrorKey);
            Assert.AreEqual(2, call.AttemptCount);
            Assert.IsTrue(call.RequiresReconciliation);
            var instance = await db.QuerySingleAsync<(string Status, long Revision)>(new CommandDefinition(
                "SELECT StatusKey, Revision FROM fn_workflow_instance WHERE Id=@id", new { id }, cancellationToken: token));
            Assert.AreEqual("suspended", instance.Status);
            await PostAsync(client, $"/api/v1/workflow/instances/{id:D}/resume",
                new { expectedRevision = instance.Revision, idempotencyKey = "resume-exhausted" }, HttpStatusCode.Conflict);
            await PostAsync(client, $"/api/v1/workflow/instances/{id:D}/connector-calls/{call.Id:D}/reconcile",
                new ReconcileWorkflowConnectorRequest(instance.Revision, call.Revision, "retry", null,
                    "ticket:exhausted", "验证重试耗尽后的人工重试门禁", "retry-exhausted"), HttpStatusCode.Conflict);
            Assert.AreEqual(1, await db.ExecuteScalarAsync<int>(new CommandDefinition(
                """
                SELECT COUNT(*) FROM fn_workflow_async_barrier
                WHERE InstanceId=@id AND NodeKey='decide' AND ResumeWorkId IS NULL
                """, new { id }, cancellationToken: token)));
            Assert.AreEqual(0, await db.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM fn_workflow_step WHERE InstanceId=@id AND NodeKey IN ('yes','no','end')",
                new { id }, cancellationToken: token)));
            return call;
        }
    }

    private static void AssertUnavailable(WorkflowConnectorAttemptResponse attempt)
    {
        Assert.AreEqual("received", attempt.StatusKey);
        Assert.AreEqual("retryable", attempt.OutcomeKey);
        Assert.AreEqual(503, attempt.HttpStatusCode);
        Assert.AreEqual("workflow.connector.remote_failure", attempt.ErrorKey);
    }
}
