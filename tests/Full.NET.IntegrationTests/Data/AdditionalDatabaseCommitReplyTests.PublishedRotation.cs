using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Identity;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    private sealed partial class PostgreSqlHosts
    {
        private IContainer? _publishedReplyProxy;
        private NpgsqlConnection? _publishedRotationLock;

        private async Task StartPublishedReplyProxyAsync(CancellationToken token)
        {
            var script = Path.Combine(FullNetApiFactory.FindRepositoryRoot(),
                "tests", "Full.NET.IntegrationTests", "Data", "PostgreSqlHa", "hold-pg1-reply.mjs");
            _publishedReplyProxy = new ContainerBuilder("node:24.20.0-alpine")
                .WithNetwork(network).WithNetworkAliases("oidc-pg1-proxy")
                .WithBindMount(script, "/hold-pg1-reply.mjs", AccessMode.ReadOnly)
                .WithEntrypoint("node").WithCommand("/hold-pg1-reply.mjs")
                .WithPortBinding(8080, true)
                .WithCreateParameterModifier(p => p.HostConfig!.PortBindings["8080/tcp"][0].HostIP = "127.0.0.1")
                .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(8080).ForPath("/state")))
                .Build();
            await _publishedReplyProxy.StartAsync(token);
        }

        private HttpClient CreateReplyProxyClient() => new()
        {
            BaseAddress = new Uri($"http://127.0.0.1:{_publishedReplyProxy!.GetMappedPublicPort(8080)}"),
            Timeout = TimeSpan.FromSeconds(4)
        };

        private async Task PausePublishedRotationAsync(CancellationToken token)
        {
            await AssertPublishedExchangesAsync(1, token);
            _oldRefreshId = _publishedRefresh.Valid;
            await IdentityBrowserSessionIntegrationTests.ExpireAccessScheduleAsync(_api!);
            var db = _publishedRotationLock = new NpgsqlConnection(original);
            await db.OpenAsync(token);
            // 只拦截原租约持有者的新票据写入。触发器和锁只存在于隔离测试库。
            await using (var install = new NpgsqlCommand("""
                SELECT pg_advisory_lock(608129);
                CREATE FUNCTION test_hold_ticket_rotation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    PERFORM pg_advisory_xact_lock(608129);
                    RETURN NEW;
                END;
                $$;
                CREATE TRIGGER test_hold_ticket_rotation
                BEFORE UPDATE OF ciphertext ON fn_identity_browser_session
                FOR EACH ROW WHEN (OLD.refreshleaseid IS NOT NULL AND NEW.version = OLD.version + 1)
                EXECUTE FUNCTION test_hold_ticket_rotation();
                """, db))
                await install.ExecuteNonQueryAsync(token);
            if (LoseTicketReply)
            {
                // 即使删除零行也记录一次语句执行，确认失败清理确实到达新主库。
                await using var audit = new NpgsqlCommand("""
                    CREATE TABLE test_published_ticket_cleanup (rows_deleted bigint NOT NULL);
                    CREATE FUNCTION test_record_ticket_cleanup() RETURNS trigger LANGUAGE plpgsql AS $$
                    BEGIN
                        INSERT INTO test_published_ticket_cleanup SELECT COUNT(*) FROM removed_tickets;
                        RETURN NULL;
                    END;
                    $$;
                    CREATE TRIGGER test_record_ticket_cleanup
                    AFTER DELETE ON fn_identity_browser_session REFERENCING OLD TABLE AS removed_tickets
                    FOR EACH STATEMENT EXECUTE FUNCTION test_record_ticket_cleanup();
                    """, db);
                await audit.ExecuteNonQueryAsync(token);
            }
            await _vue!.StandardInput.WriteLineAsync("rotate");
            var port = 0;
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(20));
            await using (var activity = new NpgsqlCommand("""
                SELECT client_port FROM pg_stat_activity
                WHERE application_name = 'ha-published-oidc' AND wait_event_type = 'Lock'
                  AND wait_event = 'advisory' AND lower(ltrim(query)) LIKE 'update fn_identity_browser_session%'
                """, db))
            {
                while (port == 0)
                {
                    if (await activity.ExecuteScalarAsync(wait.Token) is int activePort) port = activePort;
                    else await Task.Delay(100, wait.Token);
                }
            }
            await AssertPublishedExchangesAsync(2, wait.Token);
            var (redeemed, valid) = await ReadRefreshIdsAsync(original, wait.Token);
            Assert.AreEqual(_oldRefreshId, redeemed);
            Assert.AreNotEqual(_oldRefreshId, valid);
            _newRefreshId = valid;
            var lease = await ReadLeaseAsync(original, wait.Token);
            Assert.IsFalse(lease.Expired);
            _leaseId = lease.Id;
            if (LoseTicketReply)
            {
                using var proxy = CreateReplyProxyClient();
                using (var held = await proxy.PostAsync($"/hold?port={port}", null, wait.Token))
                    held.EnsureSuccessStatusCode();
                await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(608129)", db);
                Assert.AreEqual(true, await unlock.ExecuteScalarAsync(wait.Token));
                // 同时等到服务端确实发回数据及独立连接能看见已提交版本。
                while (true)
                {
                    var status = await proxy.GetFromJsonAsync<JsonElement>("/state", wait.Token);
                    Assert.IsTrue(status.GetProperty("connected").GetBoolean());
                    await using var version = new NpgsqlCommand("SELECT version FROM fn_identity_browser_session", db);
                    if (status.GetProperty("bytes").GetInt64() > 0
                        && (long)(await version.ExecuteScalarAsync(wait.Token))! == _initialTicket.Version + 1)
                        break;
                    await Task.Delay(100, wait.Token);
                }
                Assert.AreEqual((_initialTicket.Id, _initialTicket.Version + 1), await ReadBrowserTicketAsync(original, wait.Token));
                Console.WriteLine("发布版票据已提交，独立连接读到新版本，驱动尚未取得应答。");
            }
            else
            {
                // 保留持锁连接。原主退出时才会中断等待中的更新。
                Console.WriteLine("发布版已完成兑换，原票据更新仍在等待数据库锁。");
            }
        }

        private async Task DropPublishedReplyAsync(CancellationToken token)
        {
            using var proxy = CreateReplyProxyClient();
            using var response = await proxy.PostAsync("/drop", null, token);
            response.EnsureSuccessStatusCode();
        }

        private static async Task AssertPublishedCleanupAsync(string node, CancellationToken token)
        {
            await using var db = new NpgsqlConnection(node);
            await db.OpenAsync(token);
            await using var command = new NpgsqlCommand("SELECT rows_deleted FROM test_published_ticket_cleanup", db);
            await using var reader = await command.ExecuteReaderAsync(token);
            Assert.IsTrue(await reader.ReadAsync(token), "新主库必须收到失败清理命令。");
            Assert.AreEqual(0L, reader.GetInt64(0), "失败清理必须保留已提交的新票据。");
            Assert.IsFalse(await reader.ReadAsync(token), "失败清理只能执行一次。");
        }

        private async Task AssertPublishedExchangesAsync(int expected, CancellationToken token)
        {
            // 仅统计框架记录的 HTTP 传输事件，不输出日志正文、凭据、Cookie 或网络载荷。
            var (stdout, _) = await _publishedOidc!.GetLogsAsync(timestampsEnabled: false, ct: token);
            var count = 0;
            foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.Contains("Sending HTTP request {HttpMethod} {Uri}", StringComparison.Ordinal)) continue;
                using var entry = JsonDocument.Parse(line);
                if (entry.RootElement.TryGetProperty("Uri", out var uri)
                    && Uri.TryCreate(uri.GetString(), UriKind.Absolute, out var target)
                    && target.AbsolutePath == "/connect/token")
                    count++;
            }
            Assert.AreEqual(expected, count, "发布版只能按预期次数调用真实令牌端点。");
        }
    }
}
