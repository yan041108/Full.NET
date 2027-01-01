using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    // 独立 Worker 身份只能改 Outbox，生产者账号仍然只有 INSERT 权限。
    private static async Task ExerciseOutboxAsync(MySqlConnection admin, MySqlConnectionStringBuilder producer,
        bool oceanBase, string root, CancellationToken token)
    {
        var worker = new MySqlConnectionStringBuilder(producer.ConnectionString)
        {
            UserID = oceanBase ? "outbox_worker@test" : "outbox_worker",
            Password = Guid.NewGuid().ToString("N"),
            MaximumPoolSize = 2,
        };
        await using var command = admin.CreateCommand();
        async Task ExecuteAsync(string sql)
        {
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(token);
        }
        await ExecuteAsync($"CREATE USER 'outbox_worker'@'%' IDENTIFIED BY '{worker.Password}'");
        await ExecuteAsync("GRANT SELECT ON fullnet_calendar.SchemaVersions TO 'outbox_worker'@'%'");
        await ExecuteAsync("GRANT SELECT ON fullnet_calendar.fn_uuid_contract_state TO 'outbox_worker'@'%'");
        await ExecuteAsync("GRANT SELECT,UPDATE ON fullnet_calendar.fn_outbox_message TO 'outbox_worker'@'%'");
        if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'outbox_worker'@'%'");
        await VerifyDdlDeniedAsync(worker.ConnectionString, token);
        await using var services = OutboxServices(worker, oceanBase, root);
        await using var first = services.CreateAsyncScope();
        await using var second = services.CreateAsyncScope();
        var a = HostStore(first.ServiceProvider);
        var b = HostStore(second.ServiceProvider);
        var lease = TimeSpan.FromMinutes(2);
        await ExecuteAsync("""
            INSERT INTO fullnet_calendar.fn_outbox_message
                (Id, MessageType, SchemaVersion, ContentType, Payload, OccurredAtUtc)
            VALUES (UNHEX('01989ABCDEF070008000000000000002'), 'test.poison', 1, 'invalid', X'01', '2020-01-01')
            """);
        await using (var blocker = await admin.BeginTransactionAsync(token))
        {
            command.Transaction = blocker;
            await ExecuteAsync("""
                SELECT Id FROM fullnet_calendar.fn_outbox_message
                WHERE Id=UNHEX('01989ABCDEF070008000000000000002') FOR UPDATE
                """);
            var message = (await a.AcquireAsync(1, lease, token)).Single();
            Assert.AreEqual("test.calendar.created", message.MessageType);
            Assert.IsNotNull(message.TenantId);
            Assert.AreEqual(1, message.Attempts);
            Assert.AreEqual(0, (await b.AcquireAsync(1, lease, token)).Count);
            await a.RenewLeaseAsync([message.Id], message.LockId, lease + lease, token);
            await a.MarkProcessedAsync(message.Id, message.LockId, token);
            await blocker.RollbackAsync(token);
            command.Transaction = null;
        }

        // 同时竞争剩余一条消息，随后用数据库时间模拟崩溃后的租约过期。
        var batches = await Task.WhenAll(a.AcquireAsync(1, lease, token), b.AcquireAsync(1, lease, token));
        var old = batches.SelectMany(batch => batch).Single();
        Assert.AreEqual("test.poison", old.MessageType);
        await ExecuteAsync("""
            UPDATE fullnet_calendar.fn_outbox_message SET LockedUntilUtc = UTC_TIMESTAMP(6) - INTERVAL 1 SECOND
            WHERE MessageType='test.poison'
            """);
        await Assert.ThrowsExactlyAsync<OutboxLeaseLostException>(() => a.RenewLeaseAsync([old.Id], old.LockId, lease, token));
        await Assert.ThrowsExactlyAsync<OutboxConcurrencyException>(() => a.MarkProcessedAsync(old.Id, old.LockId, token));
        var current = (await b.AcquireAsync(1, lease, token)).Single();
        Assert.AreEqual(old.Id, current.Id);
        Assert.AreNotEqual(old.LockId, current.LockId);
        Assert.AreEqual(2, current.Attempts);
        await Assert.ThrowsExactlyAsync<OutboxConcurrencyException>(() =>
            a.MarkFailedAsync(old.Id, old.LockId, "旧持有者", DateTimeOffset.UtcNow, token));
        await Assert.ThrowsExactlyAsync<OutboxConcurrencyException>(() =>
            a.MarkDeadLetterAsync(old.Id, old.LockId, "旧持有者", "expired", DateTimeOffset.UtcNow, token));
        await b.MarkFailedAsync(current.Id, current.LockId, "重试", DateTimeOffset.UtcNow.AddDays(1), token);
        Assert.AreEqual(0, (await a.AcquireAsync(1, lease, token)).Count);
        await ExecuteAsync("UPDATE fullnet_calendar.fn_outbox_message SET NextAttemptAtUtc=UTC_TIMESTAMP(6) WHERE MessageType='test.poison'");
        var retry = (await a.AcquireAsync(1, lease, token)).Single();
        Assert.AreEqual(3, retry.Attempts);
        await a.MarkDeadLetterAsync(retry.Id, retry.LockId, "毒消息", OutboxDeadLetterReasons.MaxAttemptsExceeded, DateTimeOffset.UtcNow, token);
        Assert.AreEqual(0, (await b.AcquireAsync(2, lease, token)).Count);
        command.CommandText = """
            SELECT COUNT(*) FROM fullnet_calendar.fn_outbox_message WHERE LockId IS NULL AND LockedUntilUtc IS NULL AND
            ((MessageType='test.poison' AND DeadLetteredAtUtc IS NOT NULL AND ProcessedAtUtc IS NULL)
            OR (MessageType='test.calendar.created' AND ProcessedAtUtc IS NOT NULL AND DeadLetteredAtUtc IS NULL))
            """;
        Assert.AreEqual(2L, Convert.ToInt64(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));

        // 同一批次的首条已完成时，续租必须只延长仍持有的批尾，不得复活已完成消息。
        await ExecuteAsync("""
            INSERT INTO fullnet_calendar.fn_outbox_message
                (Id, MessageType, SchemaVersion, ContentType, Payload, OccurredAtUtc)
            VALUES (UNHEX('01989ABCDEF070008000000000000004'), 'test.tail', 1, 'test', X'01', '2020-01-02'),
                   (UNHEX('01989ABCDEF070008000000000000003'), 'test.head', 1, 'test', X'01', '2020-01-02')
            """);
        var pair = await a.AcquireAsync(2, lease, token);
        Assert.AreEqual(2, pair.Count);
        Assert.AreEqual("test.head", pair[0].MessageType);
        Assert.AreEqual("test.tail", pair[1].MessageType);
        Assert.AreEqual(pair[0].LockId, pair[1].LockId);
        await a.MarkProcessedAsync(pair[0].Id, pair[0].LockId, token);
        await a.RenewLeaseAsync([pair[0].Id, pair[1].Id], pair[1].LockId, lease + lease, token);
        command.CommandText = """
            SELECT COUNT(*) FROM fullnet_calendar.fn_outbox_message WHERE
            (MessageType='test.head' AND ProcessedAtUtc IS NOT NULL AND LockedUntilUtc IS NULL)
            OR (MessageType='test.tail' AND LockedUntilUtc > UTC_TIMESTAMP(6) + INTERVAL 3 MINUTE)
            """;
        Assert.AreEqual(2L, Convert.ToInt64(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));
        await a.MarkProcessedAsync(pair[1].Id, pair[1].LockId, token);
        await VerifyCompletionAfterLeaseExpiryAsync(admin, a, b, token);
        await VerifyInterruptedClaimAsync(services, command, b, token);
    }

    private static async Task VerifyCompletionAfterLeaseExpiryAsync(MySqlConnection admin,
        IOutboxStore owner, IOutboxStore observer, CancellationToken token)
    {
        await using var command = admin.CreateCommand();
        command.CommandText = """
            INSERT INTO fullnet_calendar.fn_outbox_message (Id, MessageType, SchemaVersion, ContentType, Payload, OccurredAtUtc)
            VALUES (UNHEX('01989ABCDEF070008000000000000007'), 'test.expiry_during_completion', 1, 'test', X'01', UTC_TIMESTAMP(6))
            """;
        await command.ExecuteNonQueryAsync(token);
        var original = (await owner.AcquireAsync(1, TimeSpan.FromSeconds(2), token)).Single();
        await using var blocker = await admin.BeginTransactionAsync(token);
        command.Transaction = blocker;
        command.CommandText = """
            SELECT Id FROM fullnet_calendar.fn_outbox_message
            WHERE Id=UNHEX('01989ABCDEF070008000000000000007') FOR UPDATE
            """;
        await command.ExecuteScalarAsync(token);

        // 外部事务释放行锁前让原租约自然到期，确认 UPDATE 使用取锁后的数据库时间。
        var confirmation = owner.MarkProcessedAsync(original.Id, original.LockId, token);
        await Task.Delay(TimeSpan.FromMilliseconds(2200), token);
        var waitedForLock = !confirmation.IsCompleted;
        await blocker.RollbackAsync(token);
        await Assert.ThrowsExactlyAsync<OutboxConcurrencyException>(() => confirmation);
        Assert.IsTrue(waitedForLock);
        var recovered = (await observer.AcquireAsync(1, TimeSpan.FromMinutes(1), token)).Single();
        Assert.AreEqual(original.Id, recovered.Id);
        Assert.AreNotEqual(original.LockId, recovered.LockId);
        Assert.AreEqual(2, recovered.Attempts);
        await observer.MarkProcessedAsync(recovered.Id, recovered.LockId, token);
    }

    // 仅断开一次性容器内本用例持有的事务连接。外层事务将真实领取 SQL 停在提交之前。
    private static async Task VerifyInterruptedClaimAsync(ServiceProvider services, MySqlCommand admin,
        IOutboxStore observer, CancellationToken token)
    {
        admin.CommandText = """
            INSERT INTO fullnet_calendar.fn_outbox_message
                (Id, MessageType, SchemaVersion, ContentType, Payload, OccurredAtUtc)
            VALUES (UNHEX('01989ABCDEF070008000000000000006'), 'test.disconnect', 1, 'test', X'01', UTC_TIMESTAMP(6))
            """;
        await admin.ExecuteNonQueryAsync(token);
        await using var scope = services.CreateAsyncScope();
        var store = HostStore(scope.ServiceProvider);
        var transaction = scope.ServiceProvider.GetRequiredService<ICommandTransaction>();
        var queries = scope.ServiceProvider.GetRequiredService<IQueryExecutor>();
        var lease = TimeSpan.FromMinutes(2);
        OutboxEnvelope? interrupted = null;
        var disconnected = false;
        try
        {
            await transaction.ExecuteAsync<bool>(async ct =>
            {
                var probe = new SqlStatement("test.outbox.connection", "SELECT CONNECTION_ID()", SqlDataScope.HostOnly);
                var session = await queries.QuerySingleOrDefaultAsync<long>(probe, cancellationToken: ct);
                Assert.IsTrue(session > 0);
                interrupted = (await store.AcquireAsync(1, lease, ct)).Single();
                Assert.AreEqual("test.disconnect", interrupted.MessageType);
                Assert.AreEqual(0, (await observer.AcquireAsync(1, lease, ct)).Count);
                admin.CommandText = FormattableString.Invariant($"KILL CONNECTION {session}");
                await admin.ExecuteNonQueryAsync(ct);
                disconnected = true;
                // KILL 可能异步生效。只有原连接确实无法再读时才退出事务，避免 COMMIT 与断连竞速。
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
                    Assert.AreEqual(session, await queries.QuerySingleOrDefaultAsync<long>(probe, cancellationToken: ct));
                }
                Assert.Fail("原事务连接仍可用，未成功注入断连。");
                return true;
            }, token);
            Assert.Fail("连接中断后外层事务不应提交成功。");
        }
        catch (Exception error) when (disconnected && (IsDisconnectFailure(error)
            || error is AggregateException aggregate && aggregate.InnerExceptions.All(IsDisconnectFailure)))
        {
            // 断连可同时中断查询和回滚，事务边界会保留两个异常。最终状态由独立会话核实。
        }

        Assert.IsNotNull(interrupted);
        admin.CommandText = """
            SELECT COUNT(*) FROM fullnet_calendar.fn_outbox_message WHERE MessageType='test.disconnect'
            AND Attempts=0 AND LockId IS NULL AND LockedUntilUtc IS NULL AND ProcessedAtUtc IS NULL
            """;
        Assert.AreEqual(1L, Convert.ToInt64(await admin.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));
        // 断连命令返回时服务端可能还在释放悲观锁。恢复期限必须明显短于原租约，不能靠到期重领通过。
        using var release = CancellationTokenSource.CreateLinkedTokenSource(token);
        release.CancelAfter(TimeSpan.FromSeconds(90));
        OutboxEnvelope? recovered;
        do
        {
            recovered = (await observer.AcquireAsync(1, lease, release.Token)).SingleOrDefault();
            if (recovered is null) await Task.Delay(TimeSpan.FromSeconds(1), release.Token);
        } while (recovered is null);
        Assert.AreEqual(interrupted.Id, recovered.Id);
        Assert.AreNotEqual(interrupted.LockId, recovered.LockId);
        Assert.AreEqual(1, recovered.Attempts);
        await Assert.ThrowsExactlyAsync<OutboxConcurrencyException>(() =>
            observer.MarkProcessedAsync(interrupted.Id, interrupted.LockId, token));
        await observer.MarkProcessedAsync(recovered.Id, recovered.LockId, token);
    }

    private static bool IsDisconnectFailure(Exception error) => error is MySqlException or IOException or InvalidOperationException;

    // 在一次性验证库尝试实际 DDL。查询和更新同一张表的授权不能授予改变表结构的能力。
    private static async Task VerifyDdlDeniedAsync(string connectionString, CancellationToken token)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = "ALTER TABLE fn_outbox_message ADD COLUMN ForbiddenProbe INT NULL";
        var error = await Assert.ThrowsExactlyAsync<MySqlException>(() => command.ExecuteNonQueryAsync(token));
        Assert.IsTrue(error.Number is 1044 or 1142 or 8121, $"意外的 DDL 失败编号 {error.Number}。");
    }

    private static ServiceProvider OutboxServices(MySqlConnectionStringBuilder worker, bool oceanBase, string root)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = oceanBase ? "OceanBase" : "TiDb",
            ["Database:ConnectionString"] = worker.ConnectionString,
            ["Database:MySqlGuidStorageMode"] = "Binary16",
            ["Database:OceanBaseTenant"] = oceanBase ? "test" : null,
            ["FullNet:FrameworkManifest:ContentRoot"] = root,
        }).Build();
        return new ServiceCollection().AddLogging()
            .AddScoped<ICurrentTenant, CurrentTenantAccessor>()
            .AddFullNetDapper(config, "Testing", migrationHost: true)
            .BuildServiceProvider();
    }

    private static IOutboxStore HostStore(IServiceProvider provider)
    {
        ((ICurrentTenantContextWriter)provider.GetRequiredService<ICurrentTenant>()).SetHost();
        return provider.GetRequiredService<IOutboxStore>();
    }
}
