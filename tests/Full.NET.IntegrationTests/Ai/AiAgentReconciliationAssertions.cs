using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Messaging;
using Full.NET.IntegrationTests.NativeAot;
using Full.NET.Modules.Ai.Contracts;
using Full.NET.Modules.Ai.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Ai;

/// <summary>真实双库验证人工关闭、原月份账本、幂等证据、所有权及终态事件的同事务语义。</summary>
internal static class AiAgentReconciliationAssertions
{
    internal static async Task VerifyAsync(DatabaseProvider provider, string directConnection)
    {
        await using var proxy = NativeDatabaseFaultProxy.Start(provider, directConnection, out var proxiedConnection);
        var fault = new TerminalEventConnectionFault(proxy);
        using var factory = new FullNetApiFactory(provider, proxiedConnection,
            settingsOverrides: AiAgentRuntimeTestSettings.ForIntegrationTests(), configureTestServices: fault.Configure);
        factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await factory.InitializeAsync();
        await AiAgentRunApiAssertions.SeedFreshWorkerHeartbeatAsync(factory);
        var permissions = new[] { AiModelPermissions.Read, AiModelPermissions.Create, AiAgentRunPermissions.Create,
            AiAgentRunPermissions.Read, AiAgentRunPermissions.Reconcile };
        var owner = await factory.CreateHostIdentityAsync($"reconcile-owner-{Guid.NewGuid():N}", permissions);
        var other = await factory.CreateHostIdentityAsync($"reconcile-other-{Guid.NewGuid():N}", permissions);
        var reader = await factory.CreateHostIdentityAsync($"reconcile-reader-{Guid.NewGuid():N}",
            [AiAgentRunPermissions.Read, AiAgentRunPermissions.Create]);
        var address = new Uri(factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        using var client = CreateLocalClient(address);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
        using var modelResponse = await client.PostAsJsonAsync("/api/v1/ai/model-configs", new CreateAiModelConfigRequest(
            null, "对账模型", "ollama", "https://provider.test", "model", null, null, false, true));
        Assert.IsTrue(modelResponse.IsSuccessStatusCode, await modelResponse.Content.ReadAsStringAsync());
        var model = (await modelResponse.Content.ReadFromJsonAsync<AiModelConfigResponse>())!;
        await using DbConnection connection = provider == DatabaseProvider.SqlServer
            ? new SqlConnection(directConnection)
            : new MySqlConnection(MySqlConnectionStringPolicy.Create(directConnection, MySqlGuidStorageMode.Binary16, allowUserVariables: false));

        const string terminalEventsSql = "SELECT COUNT(*) FROM fn_ai_agent_event WHERE RunId = @Id AND EventType IN ('run.reconciled', 'run.failed')";
        const string chargedTokensSql = "SELECT ChargedTokens FROM fn_ai_operation_budget WHERE Id = @Id";
        foreach (var known in new[] { true, false })
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
            var runId = await PreparePendingRunAsync(client, connection, model.Id);
            var originalMonth = await connection.QuerySingleAsync<string>("SELECT QuotaMonthKey FROM fn_ai_operation_budget WHERE Id = @Id", new { Id = runId });
            var url = $"/api/v1/ai/agent/runs/{runId}/reconciliation";
            var snapshot = (await client.GetFromJsonAsync<AiAgentReconciliationResponse>(url))!;
            Assert.AreEqual("unknown", snapshot.UsageStatus); Assert.AreEqual(200L, snapshot.ReservedTokens); Assert.IsTrue(snapshot.CanReconcile);
            var request = new ReconcileAiAgentRunRequest(Guid.CreateVersion7(), snapshot.Version, new('A', 64), known ? 10 : null, known ? 2 : null, known ? 3 : null);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", reader.AccessToken);
            using var denied = await client.PostAsJsonAsync(url, request); Assert.AreEqual(HttpStatusCode.Forbidden, denied.StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", other.AccessToken);
            using var foreign = await client.GetAsync(url); Assert.AreEqual(HttpStatusCode.NotFound, foreign.StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.AccessToken);
            using var stale = await client.PostAsJsonAsync(url, request with { ExpectedVersion = snapshot.Version + 1 }); Assert.AreEqual(HttpStatusCode.Conflict, stale.StatusCode);

            if (known)
            {
                async Task AssertPendingAsync()
                {
                    Assert.AreEqual(snapshot, await client.GetFromJsonAsync<AiAgentReconciliationResponse>(url));
                    Assert.AreEqual(200L, await connection.QuerySingleAsync<long>(chargedTokensSql, new { Id = runId }));
                    Assert.AreEqual(0, await connection.QuerySingleAsync<int>(terminalEventsSql, new { Id = runId }));
                }

                // 阻断最后一条终态事件，验证此前的运行更新、结算及对账证据都没有被提交。
                await connection.ExecuteAsync("ALTER TABLE fn_ai_agent_event ADD CONSTRAINT CK_Test_ReconcileTerminalFault CHECK (EventType <> 'run.failed')");
                try
                {
                    using var failed = await client.PostAsJsonAsync(url, request);
                    Assert.AreEqual(HttpStatusCode.InternalServerError, failed.StatusCode);
                    var problem = await failed.Content.ReadFromJsonAsync<JsonElement>();
                    Assert.AreEqual("common.unexpected", problem.GetProperty("code").GetString());
                    await AssertPendingAsync();
                }
                finally
                {
                    await connection.ExecuteAsync(provider == DatabaseProvider.SqlServer
                        ? "ALTER TABLE fn_ai_agent_event DROP CONSTRAINT CK_Test_ReconcileTerminalFault"
                        : "ALTER TABLE fn_ai_agent_event DROP CHECK CK_Test_ReconcileTerminalFault");
                }

                var acceptedBeforeCut = proxy.AcceptedConnections;
                fault.RunId = runId;
                try
                {
                    using var disconnected = await client.PostAsJsonAsync(url, request);
                    Assert.AreEqual(HttpStatusCode.InternalServerError, disconnected.StatusCode);
                    Assert.IsTrue(proxy.CutConnections > 0, "终态事件插入之后必须切断夹具的真实数据库连接。");
                    await proxy.WaitForDrainAsync(TimeSpan.FromSeconds(10));
                }
                finally { proxy.Resume(); }

                // SqlClient 可能先取到刚被切断的池连接。只轮询同一会话的只读入口，写请求留到状态核对后。
                var recoveryDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
                while (true)
                {
                    using var ready = await client.GetAsync("/api/v1/me");
                    if (ready.StatusCode != HttpStatusCode.Unauthorized || DateTime.UtcNow >= recoveryDeadline)
                    {
                        Assert.AreEqual(HttpStatusCode.OK, ready.StatusCode, "原会话必须在连接恢复后重新可用。");
                        break;
                    }
                    await Task.Delay(100);
                }
                Assert.IsTrue(proxy.AcceptedConnections > acceptedBeforeCut, "恢复必须经过新建数据库连接。");
                await AssertPendingAsync();
            }

            AiAgentReconciliationResponse? committed = null;
            Guid[]? committedEvents = null;
            const string terminalIdsSql = "SELECT Id FROM fn_ai_agent_event WHERE RunId = @Id AND EventType IN ('run.reconciled', 'run.failed') ORDER BY Sequence";
            if (known)
            {
                // 在上游已经提交并返回成功后丢掉客户端响应，区分提交后的结果未知与提交前回滚。
                await using var responseProxy = await MessagingHttpFaultProxy.StartAsync(address);
                using var interruptedClient = CreateLocalClient(responseProxy.Address);
                interruptedClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
                var gate = responseProxy.Arm("POST", url, afterExecution: true);
                var pending = interruptedClient.PostAsJsonAsync(url, request);
                try
                {
                    await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
                    Assert.AreEqual(HttpStatusCode.OK, gate.StatusCode);
                    Assert.IsFalse(pending.IsCompleted, "成功响应仍被代理拦住时，调用方不能先收到确认。");
                    committed = await client.GetFromJsonAsync<AiAgentReconciliationResponse>(url);
                    Assert.IsNotNull(committed);
                    Assert.AreEqual(snapshot.Version + 1, committed.Version);
                    Assert.AreEqual("known", committed.UsageStatus);
                    Assert.AreEqual(originalMonth, committed.QuotaMonthKey);
                    Assert.AreEqual(12L, await connection.QuerySingleAsync<long>(chargedTokensSql, new { Id = runId }));
                    committedEvents = (await connection.QueryAsync<Guid>(terminalIdsSql, new { Id = runId })).ToArray();
                    Assert.HasCount(2, committedEvents);
                }
                finally
                {
                    gate.DropResponse = true;
                    gate.Release.TrySetResult();
                }
                await Assert.ThrowsAsync<HttpRequestException>(async () => { using var response = await pending; });
            }
            else
            {
                using var settled = await client.PostAsJsonAsync(url, request);
                Assert.IsTrue(settled.IsSuccessStatusCode, await settled.Content.ReadAsStringAsync());
            }
            using var replay = await client.PostAsJsonAsync(url, request); Assert.IsTrue(replay.IsSuccessStatusCode);
            using var alteredEvidence = await client.PostAsJsonAsync(url, request with { EvidenceDigest = new string('B', 64) });
            Assert.AreEqual(HttpStatusCode.Conflict, alteredEvidence.StatusCode);
            using var conflict = await client.PostAsJsonAsync(url, request with { ClientRequestId = Guid.CreateVersion7() }); Assert.AreEqual(HttpStatusCode.Conflict, conflict.StatusCode);
            var final = (await client.GetFromJsonAsync<AiAgentReconciliationResponse>(url))!;
            Assert.AreEqual(snapshot.Version + 1, final.Version);
            if (committed is not null)
            {
                Assert.AreEqual(committed, final);
                CollectionAssert.AreEqual(committedEvents!, (await connection.QueryAsync<Guid>(terminalIdsSql, new { Id = runId })).ToArray());
            }
            Assert.AreEqual("failed", final.StatusKey); Assert.IsFalse(final.CanReconcile);
            Assert.AreEqual(known ? "known" : "unknown", final.UsageStatus); Assert.AreEqual(originalMonth, final.QuotaMonthKey);
            Assert.AreEqual(known ? 10L : (long?)null, final.InputTokens); Assert.AreEqual(known ? 3L : (long?)null, final.CachedInputTokens);
            var count = await connection.QuerySingleAsync<int>(terminalEventsSql, new { Id = runId });
            Assert.AreEqual(2, count);
            var charged = await connection.QuerySingleAsync<long>(chargedTokensSql, new { Id = runId });
            Assert.AreEqual(known ? 12L : 200L, charged);
        }
    }

    internal static async Task<Guid> PreparePendingRunAsync(HttpClient client, DbConnection connection, Guid modelId)
    {
        using var created = await client.PostAsJsonAsync("/api/v1/ai/agent/runs", new CreateAiAgentRunRequest(
            Guid.CreateVersion7(), "fullnet-single-text-v1", modelId, "fixture", 100, 100));
        Assert.AreEqual(HttpStatusCode.Accepted, created.StatusCode);
        var run = await created.Content.ReadFromJsonAsync<CreateAiAgentRunResponse>();
        Assert.IsNotNull(run);
        // 只构造待核证的已派发历史，使用正式创建入口生成原运行与预算身份。
        Assert.AreEqual(1, await connection.ExecuteAsync("""
            UPDATE fn_ai_agent_run SET StatusKey = 'reconciliation_required', Version = Version + 1 WHERE Id = @Id
            """, new { Id = run.RunId }));
        Assert.AreEqual(1, await connection.ExecuteAsync("""
            UPDATE fn_ai_operation_budget SET UsageStatus = 'unknown', Outcome = 'failed', ChargedTokens = ReservedTokens,
                QuotaMonthKey = '2000-01'
            WHERE Id = @Id
            """, new { Id = run.RunId }));
        return run.RunId;
    }

    private static HttpClient CreateLocalClient(Uri address)
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = address,
            Timeout = TimeSpan.FromSeconds(30),
        };
        client.DefaultRequestHeaders.Host = "localhost";
        return client;
    }

    private sealed class TerminalEventConnectionFault(NativeDatabaseFaultProxy proxy)
    {
        internal Guid? RunId { get; set; }

        internal void Configure(IServiceCollection services)
        {
            var original = services.Last(descriptor => descriptor.ServiceType == typeof(ICommandExecutor));
            services.Replace(ServiceDescriptor.Scoped<ICommandExecutor>(provider => new Commands(
                (ICommandExecutor)(original.ImplementationInstance ?? original.ImplementationFactory?.Invoke(provider)
                    ?? ActivatorUtilities.CreateInstance(provider, original.ImplementationType!)), this)));
        }

        private sealed class Commands(ICommandExecutor inner, TerminalEventConnectionFault fault) : ICommandExecutor
        {
            public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null,
                CancellationToken cancellationToken = default)
            {
                var written = await inner.ExecuteAsync(statement, parameters, cancellationToken);
                if (written == 1 && statement.Name == AiAgentRunSql.InsertEvent.Name && fault.RunId is { } expectedRunId
                    && parameters is IReadOnlyDictionary<string, object?> values
                    && values.TryGetValue("RunId", out var runId) && Equals(runId, expectedRunId)
                    && values.TryGetValue("EventType", out var eventType) && Equals(eventType, "run.failed"))
                {
                    // 最后一条事件已写入但事务尚未提交，只断开本夹具代理的连接。
                    fault.RunId = null;
                    fault.Cut();
                }
                return written;
            }
        }

        private void Cut() => proxy.PauseAndCut();
    }
}
