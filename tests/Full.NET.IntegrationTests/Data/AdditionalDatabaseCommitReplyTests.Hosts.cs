extern alias workerhost;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using DotNet.Testcontainers.Networks;
using OutboxProcessor = workerhost::Full.NET.Host.Worker.OutboxProcessor;
using OutboxWorkerOptions = workerhost::Full.NET.Host.Worker.OutboxWorkerOptions;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    /// <summary>同一 API 会话与 Outbox 后台循环跨越无主窗口，接续旧事件并处理新写入。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public Task PostgreSql_api_and_worker_resume_after_automatic_failover() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.StopPrimary, HostScenario.InProcess);

    private sealed partial class PostgreSqlHosts(string connection, string original, HostScenario scenario,
        INetwork network, string networkConnection) : IAsyncDisposable
    {
        private readonly NpgsqlConnection _blocker = new(original);
        private readonly PollObserver _polls = new();
        private readonly Dictionary<Guid, string> _messages = [];
        private FullNetApiFactory? _api;
        private IHost? _worker;
        private HttpClient _client = null!;
        private Guid _recipient;
        private Guid _pending;
        private int _initialFailures;
        private bool UsesNativeApi => scenario == HostScenario.NativeProcesses;
        private bool UsesNativeWorker => scenario is HostScenario.NativeWorker or HostScenario.NativeProcesses;
        private bool SeparateProcesses => scenario == HostScenario.SeparateProcesses || UsesNativeWorker;

        public async Task StartAsync(CancellationToken token)
        {
            // 分开两个连接池，避免 API 的探针替 Worker 恢复连接。两个宿主始终使用同一份节点清单。
            var redis = UsesNativeWorker ? await StartNativeRedisAsync(token)
                : await SharedDatabaseFixture.GetRedisConnectionStringAsync();
            var settings = new Dictionary<string, string?>
            {
                ["Cache:RedisConnectionString"] = redis,
                ["Realtime:RedisBackplaneConnectionString"] = redis,
                ["ConnectionStrings:redis"] = redis,
            };
            var browserOrigin = scenario == HostScenario.SeparateProcesses && VerifyVue ? BrowserOrigin() : null;
            _api = browserOrigin is not null && VerifyOidc
                ? await CreateOidcHostAsync(browserOrigin, settings)
                : new FullNetApiFactory(DatabaseProvider.PostgreSql, connection + ";Application Name=ha-api", settings);
            await _api.InitializeAsync(token, useSchemaTemplate: false);
            HostTestIdentity? browserUser = null;
            if (browserOrigin is not null)
            {
                // 默认按客户端互斥登录。让浏览器独立于收件箱读写探针，避免停主前撤销探针会话。
                browserUser = await _api.CreateHostIdentityAsync("ha-vue",
                    ["platform.dashboard.read", "identity.navigation.read"], token, password: FullNetApiFactory.TestPassword);
                if (!VerifyOidc) settings["Identity:AllowedOrigins:1"] = browserOrigin;
            }
            var user = await _api.CreateHostIdentityAsync("ha-inbox", [InboxPermissions.Read, InboxPermissions.Send],
                token, password: SeparateProcesses ? FullNetApiFactory.TestPassword : null);
            _recipient = user.UserId;
            if (SeparateProcesses)
            {
                if (browserOrigin is not null && UsePublishedOidc)
                    await StartPublishedOidcAsync(browserOrigin!, token);
                // 测试进程内的 OIDC 模式仍持有注入故障的服务，发布模式在独立容器服务。
                if (_oidcRoot is null || (UsePublishedOidc && !PublishedRotation))
                {
                    await _api.DisposeAsync();
                    _api = null;
                }
                if (UsesNativeApi) await StartNativeApiAsync(user.Username, token);
                else await StartApiProcessAsync(settings, user.Username, token);
            }
            else
            {
                _client = _api.CreateClientForHost("localhost");
                _client.DefaultRequestHeaders.Authorization = new("Bearer", user.AccessToken);
            }
            Assert.AreEqual(HttpStatusCode.OK, await HealthAsync("ready", token));

            // 用事务行锁让真实的 SKIP LOCKED 跳过首条事件。主库退出会释放锁，无需按时间猜测领取窗口。
            _pending = await SendAsync("切换时待处理", token);
            await _blocker.OpenAsync(token);
            await _blocker.BeginTransactionAsync(token);
            await using var command = new NpgsqlCommand(
                "SELECT id FROM fn_outbox_message WHERE messagetype = $1 FOR UPDATE", _blocker);
            command.Parameters.AddWithValue(NotificationRealtimeEventTypes.InboxMessageReceived);
            Assert.IsInstanceOfType<Guid>(await command.ExecuteScalarAsync(token));

            if (UsesNativeWorker) await StartNativeWorkerAsync(token);
            else if (SeparateProcesses) await StartWorkerProcessAsync(settings, token);
            else await StartWorkerLoopAsync(settings, token);
            await SendAsync("切换前已处理", token);
            await AwaitPostgreSqlAsync("切换前跳过锁定事件并处理下一条", ct => CheckEventsAsync(original, _pending, ct), token);
            if (browserUser is not null)
                await StartVueAsync(browserOrigin!, browserUser, token);
            _initialFailures = _polls.Failures;
        }

        private async Task StartWorkerLoopAsync(Dictionary<string, string?> settings, CancellationToken token)
        {
            _worker = await IntegrationWorkerHostFactory.BuildAsync(DatabaseProvider.PostgreSql,
                connection + ";Application Name=ha-worker", settings, "Full.NET.Ha.Worker", nameof(OutboxProcessor),
                configureServices: services =>
                {
                    services.AddOptions<OutboxWorkerOptions>().Configure(options =>
                    {
                        options.PollMilliseconds = 250;
                        options.MaximumIdlePollMilliseconds = 1000;
                    });
                    services.AddSingleton<ILogger<OutboxProcessor>>(_polls);
                    services.AddHostedService<OutboxProcessor>();
                });
            await _worker.StartAsync(token);
        }

        public async Task AssertUnavailableAsync(CancellationToken token)
        {
            if (_rotation is not null)
            {
                if (!LoseTicketReply) _rotation.Resume.TrySetResult();
            }
            else if (_vue is not null && !PublishedRotation) await _vue.StandardInput.WriteLineAsync("stopped");
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, await HealthAsync("ready", token));
            Assert.AreEqual(HttpStatusCode.OK, await HealthAsync("live", token));
            if (SeparateProcesses) await ExerciseDuringElectionAsync(token);
            else await AwaitPostgreSqlAsync("Worker 观测到轮询失败", _ => Task.FromResult(_polls.Failures > _initialFailures), token);
            // 接管后再向驱动暴露断线，让失败清理确实在可写的新主库上执行。
            if (_vue is not null && LoseTicketReply)
            {
                if (PublishedRotation) await DropPublishedReplyAsync(token);
                else _rotation!.Resume.TrySetResult();
            }
        }

        public async Task AssertRecoveredAsync(string leader, CancellationToken token)
        {
            await AwaitPostgreSqlAsync("API 就绪恢复", async ct => await HealthAsync("ready", ct) == HttpStatusCode.OK, token);
            await AwaitPostgreSqlAsync("Worker 补处理旧事件", ct => CheckEventsAsync(leader, null, ct), token);
            await SendAsync("新主库写入", token);
            await AwaitPostgreSqlAsync("Worker 处理新事件", ct => CheckEventsAsync(leader, null, ct), token);
            var page = await _client.GetFromJsonAsync<JsonElement>(
                InboxRoute, token);
            Assert.AreEqual((long)_messages.Count, page.GetProperty("total").GetInt64());
            CollectionAssert.AreEquivalent(_messages.Keys.ToArray(), page.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("id").GetGuid()).ToArray());
            if (UsesNativeWorker) await AssertNativeLogsAsync(token);
            if (_vue is not null) await AssertVueRecoveredAsync(leader, token);
        }

        public async Task AssertReplicatedAsync(string node, CancellationToken token)
        {
            await AwaitPostgreSqlAsync("各节点均已保存处理结果", ct => CheckEventsAsync(node, null, ct), token);
            if (SeparateProcesses) await AssertStoredMessagesAsync(node, token);
            if (_vue is not null && Rotate) await AssertRotationAsync(node, token);
            else if (_oidcRoot is not null)
            {
                Assert.AreEqual(_initialTicket, await ReadBrowserTicketAsync(node, token));
                if (UsePublishedOidc) Assert.AreEqual(_publishedRefresh, await ReadRefreshIdsAsync(node, token));
            }
        }

        private async Task<HttpStatusCode> HealthAsync(string name, CancellationToken token)
        {
            using var response = await _client.GetAsync("/health/" + name, token);
            return response.StatusCode;
        }

        private async Task<Guid> SendAsync(string title, CancellationToken token, bool duringElection = false)
        {
            using var response = await _client.PostAsJsonAsync("/api/v1/notifications/host-inbox-messages",
                new SendHostInboxMessageRequest(_recipient, title, "主备切换验证"), token);
            if (duringElection && IsElectionRejection(response.StatusCode)) return Guid.Empty;
            if (response.StatusCode != HttpStatusCode.Created)
                Assert.Fail($"发送 {title} 返回 {(int)response.StatusCode}。{await response.Content.ReadAsStringAsync(token)}");
            var message = await response.Content.ReadFromJsonAsync<InboxMessageResponse>(token);
            Assert.IsNotNull(message);
            Assert.AreNotEqual(Guid.Empty, message.Id);
            Assert.AreEqual(title, message.Title);
            _messages.Add(message.Id, title);
            return message.Id;
        }

        // 直接连到指定物理节点，按事件载荷中的业务 ID 对账，防止总数相同却出现丢失或重复。
        private async Task<bool> CheckEventsAsync(string node, Guid? pending, CancellationToken token)
        {
            var serializer = new MemoryPackIntegrationEventSerializer();
            await using var db = new NpgsqlConnection(node);
            await db.OpenAsync(token);
            await using var command = new NpgsqlCommand("""
                SELECT payload, attempts, processedatutc IS NOT NULL, deadletteredatutc IS NULL,
                       lockid IS NULL AND lockeduntilutc IS NULL
                FROM fn_outbox_message WHERE messagetype = $1
                """, db);
            command.Parameters.AddWithValue(NotificationRealtimeEventTypes.InboxMessageReceived);
            await using var reader = await command.ExecuteReaderAsync(token);
            var seen = new HashSet<Guid>();
            var ready = true;
            while (await reader.ReadAsync(token))
            {
                var item = serializer.Deserialize<InboxMessageReceivedIntegrationEvent>(reader.GetFieldValue<byte[]>(0));
                Assert.IsTrue(seen.Add(item.MessageId));
                Assert.AreEqual(_recipient, item.RecipientUserId);
                Assert.AreEqual("host", item.TenantScopeKey);
                Assert.AreEqual(_messages[item.MessageId], item.Title);
                Assert.IsTrue(reader.GetBoolean(3), "站内信事件进入死信。");
                var processed = item.MessageId != pending;
                if (processed && !reader.GetBoolean(2)) ready = false;
                else
                {
                    Assert.AreEqual(processed, reader.GetBoolean(2));
                    Assert.AreEqual(processed ? 1 : 0, reader.GetInt32(1));
                    Assert.IsTrue(reader.GetBoolean(4));
                }
            }
            return ready && seen.Count == _messages.Count;
        }

        public async ValueTask DisposeAsync()
        {
            _rotation?.Resume.TrySetCanceled();
            try
            {
                if (_worker is not null) await _worker.StopAsync(TimeSpan.FromSeconds(10));
            }
            finally
            {
                _worker?.Dispose();
                _client?.Dispose();
                try
                {
                    if (UsesNativeWorker) await StopNativeProcessesAsync();
                    else if (SeparateProcesses) await StopProcessesAsync();
                }
                finally
                {
                    try { if (_api is not null) await _api.DisposeAsync(); }
                    finally
                    {
                        try { await DisposePublishedOidcAsync(); }
                        finally
                        {
                            await _blocker.DisposeAsync();
                            _oidcRoot?.Delete(recursive: true);
                        }
                    }
                }
            }
        }
    }

    /// <summary>仅记录实际后台轮询的失败次数，避免通过手动调用处理器掩盖循环退出。</summary>
    private sealed class PollObserver : ILogger<OutboxProcessor>
    {
        private int _failures;
        public int Failures => Volatile.Read(ref _failures);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id == 3004) Interlocked.Increment(ref _failures);
        }
    }
}
