using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.NativeAot;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    /// <summary>通过独立 JIT 进程在选主期间反复读写，核对 HTTP 应答、三份业务数据和 Outbox。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public Task PostgreSql_api_and_worker_processes_reconcile_requests_across_failover() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.StopPrimary, HostScenario.SeparateProcesses);

    private sealed partial class PostgreSqlHosts
    {
        private const string InboxRoute = "/api/v1/notifications/my-inbox-messages?page=1&pageSize=100";
        private NativeApiProcessHost _apiProcess = null!;
        private NativeWorkerProcessHost _workerProcess = null!;
        private HttpClient _workerHealth = null!;

        // 复用进程生命周期与日志捕获。只启动随测试程序集构建的 JIT apphost，不使用原生发布产物。
        private static string Executable(string host) => Path.Combine(AppContext.BaseDirectory,
            "Full.NET.Host." + host + (OperatingSystem.IsWindows() ? ".exe" : ""));

        private async Task StartApiProcessAsync(Dictionary<string, string?> settings, string username, CancellationToken token)
        {
            var executable = Executable("Api");
            _apiProcess = await NativeApiProcessHost.StartAsync(
                new(FullNetApiFactory.FindRepositoryRoot(), AppContext.BaseDirectory, executable, new FileInfo(executable).Length),
                DatabaseProvider.PostgreSql, connection + ";Application Name=ha-api-process", settings,
                TimeSpan.FromSeconds(60), token);
            _client = _apiProcess.CreateClient();
            _client.DefaultRequestHeaders.Authorization = new("Bearer",
                await IntegrationTestAuthHelper.LoginAsHostUserAsync(_client, username, cancellationToken: token));
        }

        private async Task StartWorkerProcessAsync(Dictionary<string, string?> settings, CancellationToken token)
        {
            // 与 API 测试宿主一致，仅在 Testing 环境复用测试 Redis。
            settings["Realtime:AllowSharedRedisInDevelopment"] = "true";
            settings["OutboxWorker:PollMilliseconds"] = "250";
            settings["OutboxWorker:MaximumIdlePollMilliseconds"] = "1000";
            // 完整 Worker 同时启动多种后台循环，给它独立的连接池预算。
            var workerConnection = new NpgsqlConnectionStringBuilder(connection)
            {
                MaxPoolSize = 20, ApplicationName = "ha-worker-process"
            };
            _workerProcess = await NativeWorkerProcessHost.StartAsync(
                new(FullNetApiFactory.FindRepositoryRoot(), AppContext.BaseDirectory, Executable("Worker")),
                DatabaseProvider.PostgreSql, workerConnection.ConnectionString, TimeSpan.FromSeconds(60), token,
                additionalSettings: settings);
            _workerHealth = new HttpClient { BaseAddress = _workerProcess.BaseAddress };
            Assert.AreNotEqual(Environment.ProcessId, _apiProcess.ProcessId);
            Assert.AreNotEqual(Environment.ProcessId, _workerProcess.ProcessId);
            Assert.AreNotEqual(_apiProcess.ProcessId, _workerProcess.ProcessId);
            Assert.AreEqual(HttpStatusCode.OK, await WorkerHealthAsync("ready", token));
        }

        public async Task AssertTrafficBeforeStopAsync(CancellationToken token)
        {
            Assert.IsTrue(await ReadInboxAsync(token));
            await SendAsync("停主前最后一条", token);
            await AwaitPostgreSqlAsync("原 Worker 完成停主前最后一条消息", ct => CheckEventsAsync(original, _pending, ct), token);
            if (UsesNativeWorker) await AssertNativeLogsAsync(token);
            else _workerProcess.AssertNoFatalMarkersInLogs();
            if (_vue is not null && PublishedRotation) await PausePublishedRotationAsync(token);
            else if (_rotation is not null) await PauseAfterRedemptionAsync(token);
        }

        private int _unauthorized;
        private int _unavailable;

        private bool IsElectionRejection(HttpStatusCode status)
        {
            // 访问会话无法回源校验时按既有策略拒绝访问，容量拒绝另计。其他非预期状态必须失败。
            if (status == HttpStatusCode.Unauthorized) _unauthorized++;
            else if (status == HttpStatusCode.ServiceUnavailable) _unavailable++;
            else return false;
            return true;
        }

        private async Task<bool> ReadInboxAsync(CancellationToken token, bool duringElection = false)
        {
            using var response = await _client.GetAsync(InboxRoute, token);
            if (duringElection && IsElectionRejection(response.StatusCode)) return false;
            if (response.StatusCode != HttpStatusCode.OK)
                Assert.Fail($"读取收件箱返回 {(int)response.StatusCode}。{await response.Content.ReadAsStringAsync(token)}");
            var page = await response.Content.ReadFromJsonAsync<JsonElement>(token);
            Assert.AreEqual((long)_messages.Count, page.GetProperty("total").GetInt64());
            return true;
        }

        private async Task<HttpStatusCode> WorkerHealthAsync(string probe, CancellationToken token)
        {
            using var response = await _workerHealth.GetAsync("/health/" + probe, token);
            return response.StatusCode;
        }

        private async Task ExerciseDuringElectionAsync(CancellationToken token)
        {
            Assert.AreEqual(HttpStatusCode.OK, await WorkerHealthAsync("live", token));
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, await WorkerHealthAsync("ready", token));
            var rounds = 0;
            var failedReads = 0;
            var failedWrites = 0;
            // 故障期间继续用原会话发送独立请求。每次生成新标题，绝不重发不确定的写操作。
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(75));
            while (true)
            {
                await AssertAliveAsync(timeout.Token);
                // 一旦 API 恢复就绪，原令牌必须立即可用，不能用后续成功掩盖就绪后的认证失败。
                var ready = await HealthAsync("ready", timeout.Token);
                var unavailable = ready == HttpStatusCode.ServiceUnavailable;
                if (!unavailable) Assert.AreEqual(HttpStatusCode.OK, ready);
                var read = await ReadInboxAsync(timeout.Token, unavailable);
                var written = await SendAsync($"选主期间-{++rounds}", timeout.Token, unavailable) != Guid.Empty;
                if (!read) failedReads++;
                if (!written) failedWrites++;
                if (!unavailable && read && written && await WorkerHealthAsync("ready", timeout.Token) == HttpStatusCode.OK) break;
                await Task.Delay(1000, timeout.Token);
            }

            Assert.IsTrue(failedReads > 0 && failedWrites > 0, "未观测到无主期间的业务读写失败。");
            var workerLog = UsesNativeWorker ? (await _nativeWorker!.GetLogsAsync(ct: token)).Stdout
                : await NativeProcessLogReader.ReadAsync(_workerProcess.LogFilePath, token);
            StringAssert.Contains(workerLog, "Outbox polling iteration failed");
            var api = UsesNativeApi ? $"Native API PID {_nativeApiPid}" : $"JIT API PID {_apiProcess.ProcessId}";
            var worker = UsesNativeWorker ? $"Native Worker PID {_nativeWorkerPid}" : $"JIT Worker PID {_workerProcess.ProcessId}";
            Console.WriteLine($"{api}, {worker}，"
                + $"读写各 {rounds} 次，读失败 {failedReads} 次，写失败 {failedWrites} 次，"
                + $"401 共 {_unauthorized} 次，503 共 {_unavailable} 次。");
        }

        private async Task AssertAliveAsync(CancellationToken token)
        {
            if (UsesNativeApi)
                await AssertNativeProcessAsync(_nativeApi!, _nativeApiPid, token);
            else Assert.IsNull(_apiProcess.ExitCode, $"API 意外退出，日志 {_apiProcess.LogFilePath}");
            if (UsesNativeWorker)
                await AssertNativeProcessAsync(_nativeWorker!, _nativeWorkerPid, token);
            else Assert.IsNull(_workerProcess.ExitCode, $"Worker 意外退出，日志 {_workerProcess.LogFilePath}");
        }

        private async Task AssertStoredMessagesAsync(string node, CancellationToken token)
        {
            // 读取该用户的全部业务行，不能按成功响应过滤，否则会漏掉失败响应对应的意外提交。
            await AssertAliveAsync(token);
            await using var db = new NpgsqlConnection(node);
            await db.OpenAsync(token);
            await using var command = new NpgsqlCommand("""
                SELECT id, title FROM fn_notifications_inbox_message
                WHERE recipientuserid = $1 AND tenantscopekey = 'host' AND tenantid IS NULL
                """, db);
            command.Parameters.AddWithValue(_recipient);
            await using var reader = await command.ExecuteReaderAsync(token);
            var remaining = new Dictionary<Guid, string>(_messages);
            while (await reader.ReadAsync(token))
            {
                Assert.IsTrue(remaining.Remove(reader.GetGuid(0), out var title), $"存在未获成功应答的消息 {reader.GetString(1)}。");
                Assert.AreEqual(title, reader.GetString(1));
            }
            Assert.IsEmpty(remaining);
        }

        private async Task StopProcessesAsync()
        {
            _workerHealth?.Dispose();
            try
            {
                try { await StopVueAsync(); }
                finally
                {
                    if (_workerProcess is not null) await _workerProcess.DisposeAsync();
                }
            }
            finally
            {
                if (_apiProcess is not null) await _apiProcess.DisposeAsync();
            }
        }
    }
}
