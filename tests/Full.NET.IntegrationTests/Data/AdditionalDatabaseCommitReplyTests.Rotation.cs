using Full.NET.Abstractions.Messaging;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Identity;
using Full.NET.IntegrationTests.Messaging;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using OpenIddict.Abstractions;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    private sealed partial class PostgreSqlHosts
    {
        private RotationGate? _rotation;
        private Guid _oldRefreshId;
        private Guid _newRefreshId;
        private Guid _leaseId;

        // 仅暂停真实兑换后的票据更新，分别控制写入前和提交应答到达前两个故障点。
        private sealed class RotationGate(IdentityBrowserUiTests.ProtocolDiagnostics diagnostics, string primary)
        {
            public readonly TaskCompletionSource Paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public readonly TaskCompletionSource Resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public int Exchanges => Volatile.Read(ref diagnostics.TokenRequests);
            public int SaveAttempts;
            public int CleanupAttempts;
            public int CleanupRows = -1;

            public void Register(IServiceCollection services)
            {
                var original = services.Last(item => item.ServiceType == typeof(ICommandExecutor));
                services.Replace(ServiceDescriptor.Scoped<ICommandExecutor>(sp =>
                    new PauseTicketSave((ICommandExecutor)original.ImplementationFactory!(sp), this)));
            }

            private async Task<int> LoseCommitReplyAsync(SqlStatement statement, object? parameters, CancellationToken token)
            {
                // 只有本次保存走独立连接。显式事务用来精确隔离提交应答，不改变生产端的清理与重连路径。
                var response = new MessagingDatabaseFaultProxy.ResponseGate();
                await using var proxy = CreateProxy(DatabaseProvider.PostgreSql, primary, response, out var connection);
                await using var services = BuildServices(DatabaseProvider.PostgreSql, connection);
                await using var scope = services.CreateAsyncScope();
                var transaction = scope.ServiceProvider.GetRequiredService<ICommandTransaction>();
                var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
                var pending = transaction.ExecuteAsync(async ct =>
                {
                    var rows = await commands.ExecuteAsync(statement, parameters, ct);
                    Assert.AreEqual(1, rows);
                    response.Arm();
                    return rows;
                }, token);
                try
                {
                    if (await Task.WhenAny(response.Held, pending).WaitAsync(TimeSpan.FromSeconds(25), token) == pending)
                    {
                        await pending;
                        Assert.Fail("票据提交应答未被拦截。");
                    }
                    Paused.TrySetResult();
                    await Resume.Task.WaitAsync(TimeSpan.FromSeconds(55), token);
                    Assert.IsFalse(pending.IsCompleted);
                }
                finally
                {
                    response.DropHeldConnection();
                    await ((Task)pending).WaitAsync(TimeSpan.FromSeconds(30), token)
                        .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
                return await pending;
            }

            private sealed class PauseTicketSave(ICommandExecutor inner, RotationGate gate) : ICommandExecutor
            {
                public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null,
                    CancellationToken cancellationToken = default)
                {
                    if (statement.Name == IdentityBrowserSessionSql.Replace.Name)
                    {
                        Interlocked.Increment(ref gate.SaveAttempts);
                        if (LoseTicketReply)
                        {
                            try { return await gate.LoseCommitReplyAsync(statement, parameters, cancellationToken); }
                            catch (Exception error) { gate.Paused.TrySetException(error); throw; }
                        }
                        gate.Paused.TrySetResult();
                        await gate.Resume.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                    }
                    if (LoseTicketReply && statement.Name == IdentityBrowserSessionSql.DiscardLeased.Name)
                    {
                        Interlocked.Increment(ref gate.CleanupAttempts);
                        return gate.CleanupRows = await inner.ExecuteAsync(statement, parameters, cancellationToken);
                    }
                    return await inner.ExecuteAsync(statement, parameters, cancellationToken);
                }
            }
        }

        private async Task PauseAfterRedemptionAsync(CancellationToken token)
        {
            Assert.AreEqual(1, _rotation!.Exchanges, "登录应只兑换一次授权码。");
            var initial = await ReadRefreshIdsAsync(original, token);
            Assert.AreEqual(Guid.Empty, initial.Redeemed);
            _oldRefreshId = initial.Valid;
            // 只提前本地票据的续期检查，不伪造令牌响应、凭据或数据库租约。
            await IdentityBrowserSessionIntegrationTests.ExpireAccessScheduleAsync(_api!);
            await _vue!.StandardInput.WriteLineAsync("rotate");
            await _rotation.Paused.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
            Assert.AreEqual(2, _rotation.Exchanges);
            var rotated = await ReadRefreshIdsAsync(original, token);
            Assert.AreEqual(_oldRefreshId, rotated.Redeemed);
            Assert.AreNotEqual(_oldRefreshId, rotated.Valid);
            _newRefreshId = rotated.Valid;
            if (LoseTicketReply)
            {
                Assert.AreEqual((_initialTicket.Id, _initialTicket.Version + 1), await ReadBrowserTicketAsync(original, token));
                Console.WriteLine("独立连接已读到票据新版本且租约已清空，提交应答仍被拦截。");
                return;
            }
            var lease = await ReadLeaseAsync(original, token);
            Assert.IsFalse(lease.Expired);
            _leaseId = lease.Id;
            Console.WriteLine("停主前旧刷新令牌已兑换，新令牌已签发，票据更新暂停且租约有效。");
        }

        // 专用空库只有一个 OIDC 客户端登录。只读取内部行标识和状态，禁止读取或记录令牌正文。
        private static async Task<(Guid Redeemed, Guid Valid)> ReadRefreshIdsAsync(string node, CancellationToken token)
        {
            await using var db = new NpgsqlConnection(node);
            await db.OpenAsync(token);
            await using var command = new NpgsqlCommand("SELECT id, status FROM fn_identity_oidc_token WHERE type = $1", db);
            command.Parameters.AddWithValue(OpenIddictConstants.TokenTypeIdentifiers.RefreshToken);
            await using var reader = await command.ExecuteReaderAsync(token);
            var rows = new Dictionary<string, Guid>();
            while (await reader.ReadAsync(token)) rows.Add(reader.GetString(1), reader.GetGuid(0));
            rows.Remove(OpenIddictConstants.Statuses.Redeemed, out var redeemed);
            Assert.IsTrue(rows.Remove(OpenIddictConstants.Statuses.Valid, out var valid));
            Assert.IsEmpty(rows);
            return (redeemed, valid);
        }

        private async Task<(Guid Id, bool Expired)> ReadLeaseAsync(string node, CancellationToken token)
        {
            await using var db = new NpgsqlConnection(node);
            await db.OpenAsync(token);
            await using var command = new NpgsqlCommand("""
                SELECT id, version, refreshleaseid, refreshleaseuntilutc <= CURRENT_TIMESTAMP
                FROM fn_identity_browser_session
                """, db);
            await using var reader = await command.ExecuteReaderAsync(token);
            Assert.IsTrue(await reader.ReadAsync(token));
            Assert.AreEqual(_initialTicket, (reader.GetGuid(0), reader.GetInt64(1)));
            var lease = (reader.GetGuid(2), reader.GetBoolean(3));
            Assert.IsFalse(await reader.ReadAsync(token));
            return lease;
        }

        private async Task WaitForLeaseExpiryAsync(string leader, CancellationToken token)
        {
            // 不修改租约到期时间。接管后原票据必须保持锁定，直到真实的 30 秒租约到期。
            await AwaitPostgreSqlAsync("新主库保留原刷新租约直至到期", async ct =>
            {
                var lease = await ReadLeaseAsync(leader, ct);
                Assert.AreEqual(_leaseId, lease.Id);
                return lease.Expired;
            }, token);
            if (_rotation is not null) Assert.AreEqual(2, _rotation.Exchanges);
        }

        private async Task AssertRotationAsync(string node, CancellationToken token)
        {
            if (PublishedRotation) await AssertPublishedExchangesAsync(2, token);
            else
            {
                Assert.AreEqual(2, _rotation!.Exchanges, "除登录和首次刷新外不得重放凭据。");
                Assert.AreEqual(1, _rotation.SaveAttempts);
            }
            Assert.AreEqual((_oldRefreshId, _newRefreshId), await ReadRefreshIdsAsync(node, token));
            if (LoseTicketReply)
            {
                if (_rotation is not null)
                {
                    Assert.AreEqual(1, _rotation.CleanupAttempts);
                    Assert.AreEqual(0, _rotation.CleanupRows);
                }
                else await AssertPublishedCleanupAsync(node, token);
                Assert.AreEqual((_initialTicket.Id, _initialTicket.Version + 1), await ReadBrowserTicketAsync(node, token));
                return;
            }
            await using var db = new NpgsqlConnection(node);
            await db.OpenAsync(token);
            await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM fn_identity_browser_session", db);
            Assert.AreEqual(0L, await command.ExecuteScalarAsync(token), "过期租约和旧浏览器票据必须一同清除。");
        }
    }
}
