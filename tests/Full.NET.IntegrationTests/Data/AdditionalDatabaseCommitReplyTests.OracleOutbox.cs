using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.NativeAot;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    private sealed class OracleOutboxRecoveryProbe(HttpClient api, Guid recipient) : IAsyncDisposable
    {
        private const string PollingFailure = "Outbox polling iteration failed";
        private readonly Dictionary<Guid, string> _messages = [];
        private readonly MemoryPackIntegrationEventSerializer _serializer = new();
        private NativeWorkerProcessHost? _worker;
        private HttpClient? _health;

        internal async Task StartWithLockedEventAsync(OracleConnection blocker, OracleTransaction held, string connection,
            string original, CancellationToken token)
        {
            var locked = await SendAsync("Oracle 停机前待处理", token);
            // 专用库还只有一条该类型的事件。只锁行，验证数据库在强停后撤销未提交事务。
            using (var command = blocker.CreateCommand())
            {
                command.Transaction = held;
                command.CommandText = "SELECT 1 FROM fn_outbox_message WHERE MessageType = :messageType FOR UPDATE";
                command.Parameters.Add("messageType", NotificationRealtimeEventTypes.InboxMessageReceived);
                await using var reader = await command.ExecuteReaderAsync(token);
                Assert.IsTrue(await reader.ReadAsync(token));
                Assert.IsFalse(await reader.ReadAsync(token));
            }

            var redis = await SharedDatabaseFixture.GetRedisConnectionStringAsync();
            var options = new Dictionary<string, string?>
            {
                ["Cache:RedisConnectionString"] = redis,
                ["Realtime:RedisBackplaneConnectionString"] = redis,
                ["ConnectionStrings:redis"] = redis,
                ["Realtime:Enabled"] = "true",
                ["Realtime:AllowSharedRedisInDevelopment"] = "true",
                ["OutboxWorker:PollMilliseconds"] = "250",
                ["OutboxWorker:MaximumIdlePollMilliseconds"] = "1000"
            };
            var executable = Path.Combine(AppContext.BaseDirectory,
                "Full.NET.Host.Worker" + (OperatingSystem.IsWindows() ? ".exe" : ""));
            _worker = await NativeWorkerProcessHost.StartAsync(
                new(FullNetApiFactory.FindRepositoryRoot(), AppContext.BaseDirectory, executable),
                DatabaseProvider.Oracle, connection, TimeSpan.FromSeconds(60), token,
                additionalSettings: options);
            _health = new HttpClient { BaseAddress = _worker.BaseAddress };
            Assert.AreNotEqual(Environment.ProcessId, _worker.ProcessId);
            await SendAsync("Oracle 停机前对照", token);
            await WaitForEventsAsync(original, locked, token);
            _worker.AssertNoFatalMarkersInLogs();
            Console.WriteLine($"Oracle Worker PID {_worker.ProcessId} 已处理对照事件，持锁事件仍在等待。");
        }

        internal async Task AssertUnavailableAsync(CancellationToken token)
        {
            await ExpectWorkerHealthAsync(HttpStatusCode.ServiceUnavailable, token);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(25));
            while (!(await NativeProcessLogReader.ReadAsync(_worker!.LogFilePath, wait.Token))
                .Contains(PollingFailure, StringComparison.Ordinal))
            {
                Assert.IsNull(_worker.ExitCode);
                await Task.Delay(250, wait.Token);
            }
        }

        internal async Task AssertRecoveredAsync(string direct, CancellationToken token)
        {
            // 从 API 恢复就绪开始观察原 Worker，记录最后一次读到的积压状态以定位超时。
            var recovery = Stopwatch.StartNew();
            await WaitForEventsAsync(direct, pending: null, token, budget: TimeSpan.FromSeconds(120));
            Console.WriteLine($"从 API 就绪到确认原 Worker 补处理完成：{recovery.Elapsed.TotalSeconds:F2} 秒。");
            await ExpectWorkerHealthAsync(HttpStatusCode.OK, token);
            await SendAsync("Oracle 恢复后新事件", token);
            await WaitForEventsAsync(direct, pending: null, token);
            var page = await api.GetFromJsonAsync<JsonElement>("/api/v1/notifications/my-inbox-messages?page=1&pageSize=100", token);
            Assert.AreEqual((long)_messages.Count, page.GetProperty("total").GetInt64());
            CollectionAssert.AreEquivalent(_messages.Keys.ToArray(), page.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("id").GetGuid()).ToArray());
            Assert.IsNull(_worker!.ExitCode, "原 Worker 应持续运行到恢复验证完成。");
            Console.WriteLine($"Oracle Worker PID {_worker.ProcessId} 已补处理积压和新事件，三条消息及 Outbox 逐项一致。");
        }

        private async Task ExpectWorkerHealthAsync(HttpStatusCode readiness, CancellationToken token)
        {
            Assert.IsNull(_worker!.ExitCode);
            using var live = await _health!.GetAsync("/health/live", token);
            Assert.AreEqual(HttpStatusCode.OK, live.StatusCode);
            using var ready = await _health.GetAsync("/health/ready", token);
            Assert.AreEqual(readiness, ready.StatusCode);
        }

        private async Task<Guid> SendAsync(string title, CancellationToken token)
        {
            var session = await api.GetFromJsonAsync<JsonElement>("/api/v1/identity/browser/session", token);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/notifications/host-inbox-messages");
            request.Headers.Add("Origin", api.BaseAddress!.GetLeftPart(UriPartial.Authority));
            request.Headers.Add("X-CSRF-Token", session.GetProperty("csrfToken").GetString());
            request.Content = JsonContent.Create(new SendHostInboxMessageRequest(recipient, title, "Oracle 崩溃恢复验证"));
            using var response = await api.SendAsync(request, token);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, title);
            var message = await response.Content.ReadFromJsonAsync<InboxMessageResponse>(token);
            Assert.IsNotNull(message);
            Assert.AreEqual(title, message.Title);
            _messages.Add(message.Id, title);
            return message.Id;
        }

        private async Task WaitForEventsAsync(string direct, Guid? pending, CancellationToken token, TimeSpan? budget = null)
        {
            await using var services = BuildServices(DatabaseProvider.Oracle, direct);
            await using var scope = services.CreateAsyncScope();
            var executor = scope.ServiceProvider.GetRequiredService<IQueryExecutor>();
            var statement = new SqlStatement("test.oracle_crash_outbox", """
                SELECT Payload, Attempts,
                       CASE WHEN ProcessedAtUtc IS NOT NULL THEN 1 ELSE 0 END AS Processed,
                       CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 1 ELSE 0 END AS DeadLettered,
                       CASE WHEN LockId IS NOT NULL OR LockedUntilUtc IS NOT NULL THEN 1 ELSE 0 END AS Locked
                FROM fn_outbox_message WHERE MessageType = @MessageType
                """, SqlDataScope.HostOnly);
            var parameters = new Dictionary<string, object?> { ["MessageType"] = NotificationRealtimeEventTypes.InboxMessageReceived };
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(budget ?? TimeSpan.FromSeconds(30));
            IReadOnlyList<OracleOutboxRow> rows = [];
            try
            {
                while (true)
                {
                    Assert.IsNull(_worker!.ExitCode);
                    rows = await executor.QueryAsync<OracleOutboxRow>(statement, parameters, wait.Token);
                    Assert.HasCount(_messages.Count, rows);
                    var seen = new HashSet<Guid>();
                    var ready = true;
                    foreach (var row in rows)
                    {
                        var evt = _serializer.Deserialize<InboxMessageReceivedIntegrationEvent>(row.Payload);
                        Assert.IsTrue(seen.Add(evt.MessageId));
                        Assert.AreEqual(recipient, evt.RecipientUserId);
                        Assert.AreEqual("host", evt.TenantScopeKey);
                        Assert.AreEqual(_messages[evt.MessageId], evt.Title);
                        Assert.AreEqual(0, row.DeadLettered);
                        var processed = evt.MessageId != pending;
                        if (processed && row.Processed == 0) ready = false;
                        else
                        {
                            Assert.AreEqual(processed ? 1 : 0, row.Processed);
                            Assert.AreEqual(processed ? 1 : 0, row.Attempts);
                            Assert.AreEqual(0, row.Locked);
                        }
                    }
                    if (ready) return;
                    await Task.Delay(250, wait.Token);
                }
            }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested)
            {
                var states = string.Join(", ", rows.Select(row =>
                    $"尝试 {row.Attempts}、已处理 {row.Processed}、持锁 {row.Locked}"));
                throw new TimeoutException($"等待 Oracle Outbox 超时。最后读到的状态为 [{states}]。", error);
            }
        }

        public async ValueTask DisposeAsync()
        {
            try { if (_worker is not null) await _worker.DisposeAsync(); }
            finally { _health?.Dispose(); }
        }

        private sealed class OracleOutboxRow
        {
            public byte[] Payload { get; set; } = [];
            public int Attempts { get; set; }
            public int Processed { get; set; }
            public int DeadLettered { get; set; }
            public int Locked { get; set; }
        }
    }
}
