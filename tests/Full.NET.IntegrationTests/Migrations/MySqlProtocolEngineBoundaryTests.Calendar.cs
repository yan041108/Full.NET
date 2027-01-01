using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Messaging.Abstractions;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Calendar.Contracts;
using Full.NET.Modules.Calendar.Features.ManageMyPersonalSchedules;
using Full.NET.Modules.Calendar.Persistence;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 日程隔离与 Outbox 原子写入")]
    [DataRow(true, DisplayName = "OceanBase 日程隔离与 Outbox 原子写入")]
    public Task Distributed_calendar_and_outbox(bool oceanBase) => WithDatabaseAsync(oceanBase, VerifyCalendarAsync);

    private static async Task VerifyCalendarAsync(MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        await using var admin = new MySqlConnection(settings.ConnectionString);
        await admin.OpenAsync(token);
        await using var command = admin.CreateCommand();
        async Task ExecuteAsync(string sql)
        {
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(token);
        }
        if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
        await ExecuteAsync("CREATE DATABASE fullnet_calendar");
        settings.Database = "fullnet_calendar";
        var root = Directory.CreateTempSubdirectory("fullnet-calendar-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"001_Foundation.sql"},{"name":"009_UuidBinaryContract.sql"},
                  {"name":"094_MessagingStreamOwnership.sql"},{"name":"132_CalendarPersonalSchedule.sql"}]}}
                """, token);
            var options = new DatabaseOptions
            {
                Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
                ConnectionString = settings.ConnectionString,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
                OceanBaseTenant = oceanBase ? "test" : null,
            };
            var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));
            Assert.AreEqual(2, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            // 在独立夹具中恢复旧版索引和记账状态，确认升级只执行新增步骤。
            await ExecuteAsync("DROP INDEX IX_fn_outbox_message_ClaimOrder ON fullnet_calendar.fn_outbox_message");
            command.CommandText = """
                DELETE FROM fullnet_calendar.SchemaVersions
                WHERE ScriptName=@IndexScript
                """;
            command.Parameters.AddWithValue("@IndexScript", $"Full.NET.Migrations.DbUp.Migrations.{options.Provider}.435_OutboxClaimOrder.sql");
            Assert.AreEqual(1, await command.ExecuteNonQueryAsync(token));
            command.Parameters.Clear();
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            command.CommandText = """
                SELECT GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX)
                FROM INFORMATION_SCHEMA.STATISTICS
                WHERE TABLE_SCHEMA='fullnet_calendar' AND TABLE_NAME='fn_outbox_message'
                    AND INDEX_NAME='IX_fn_outbox_message_ClaimOrder'
                """;
            Assert.AreEqual("ProcessedAtUtc,DeadLetteredAtUtc,OccurredAtUtc,Id,NextAttemptAtUtc,LockedUntilUtc",
                await command.ExecuteScalarAsync(token) as string);
            await ExecuteAsync("""
                INSERT INTO fullnet_calendar.fn_messaging_stream_ownership
                  (MessageType,SchemaVersion,TopicCode,CurrentOwner,PreviousOwner,CutoffEventId,
                   CutoffOccurredAtUtc,Reason,CreatedAtUtc,UpdatedAtUtc)
                VALUES ('test.calendar.created',1,'test.calendar',0,0,UNHEX('01989ABCDEF070008000000000000001'),
                   UTC_TIMESTAMP(6),'test',UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))
                """);

            // 限制为一次性库的读写账号，复用单连接池，避免用管理员权限掩盖租户身份核对问题。
            settings.UserID = oceanBase ? "calendar_app@test" : "calendar_app";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"CREATE USER 'calendar_app'@'%' IDENTIFIED BY '{settings.Password}'");
            await ExecuteAsync("GRANT SELECT ON fullnet_calendar.SchemaVersions TO 'calendar_app'@'%'");
            await ExecuteAsync("GRANT SELECT ON fullnet_calendar.fn_uuid_contract_state TO 'calendar_app'@'%'");
            await ExecuteAsync("GRANT SELECT,INSERT,UPDATE,DELETE ON fullnet_calendar.fn_calendar_personal_schedule TO 'calendar_app'@'%'");
            await ExecuteAsync("GRANT SELECT,INSERT ON fullnet_calendar.fn_outbox_message TO 'calendar_app'@'%'");
            if (!oceanBase)
                await ExecuteAsync("GRANT SELECT ON fullnet_calendar.fn_messaging_stream_ownership TO 'calendar_app'@'%'");
            settings.Pooling = true;
            settings.MaximumPoolSize = 1;
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = options.Provider.ToString(),
                ["Database:ConnectionString"] = settings.ConnectionString,
                ["Database:MySqlGuidStorageMode"] = "Binary16",
                ["Database:OceanBaseTenant"] = options.OceanBaseTenant,
                ["FullNet:FrameworkManifest:ContentRoot"] = root.FullName,
            }).Build();
            await using var services = new ServiceCollection().AddLogging()
                .AddScoped<ICurrentTenant, CurrentTenantAccessor>()
                .AddFullNetDapper(config, "Testing", migrationHost: true)
                .AddFullNetMemoryPack()
                .AddScoped<PersonalScheduleManagementService>()
                .AddScoped<PersonalScheduleQueryService>()
                .BuildServiceProvider();
            if (oceanBase)
            {
                // 数据库租户必须可核实。单独授权租户视图，不给运行账号系统库的通用权限。
                await using var denied = services.CreateAsyncScope();
                ((ICurrentTenantContextWriter)denied.ServiceProvider.GetRequiredService<ICurrentTenant>()).SetHost();
                var start = DateTimeOffset.UtcNow;
                var error = await Assert.ThrowsExactlyAsync<MySqlException>(() =>
                    denied.ServiceProvider.GetRequiredService<PersonalScheduleManagementService>().CreateAsync(
                        Guid.CreateVersion7(), new("拒绝写入", start, start.AddHours(1)), token));
                Assert.AreEqual(1142, error.Number);
                command.CommandText = "SELECT COUNT(*) FROM fullnet_calendar.fn_calendar_personal_schedule";
                Assert.AreEqual(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));
                await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'calendar_app'@'%'");
                await ExecuteAsync("GRANT EXECUTE ON PROCEDURE fullnet_calendar.fn_messaging_lock_producer TO 'calendar_app'@'%'");
                await using var app = new MySqlConnection(settings.ConnectionString);
                await app.OpenAsync(token);
                await using var limited = app.CreateCommand();
                limited.CommandText = "UPDATE fn_messaging_stream_ownership SET CurrentOwner=1 WHERE MessageType='test.calendar.created' AND SchemaVersion=1";
                var forbidden = await Assert.ThrowsExactlyAsync<MySqlException>(() => limited.ExecuteNonQueryAsync(token));
                Assert.AreEqual(1142, forbidden.Number);
            }
            await VerifyDdlDeniedAsync(settings.ConnectionString, token);
            // 从独立会话竞争同一主键，证明过程返回后行锁仍由外层业务事务持有。
            async Task CheckLockAsync(bool held)
            {
                await using var transaction = await admin.BeginTransactionAsync(token);
                await using var probe = admin.CreateCommand();
                probe.Transaction = transaction;
                probe.CommandText = """
                    SELECT CurrentOwner FROM fullnet_calendar.fn_messaging_stream_ownership
                    WHERE MessageType='test.calendar.created' AND SchemaVersion=1 FOR UPDATE NOWAIT
                    """;
                if (held)
                {
                    var conflict = await Assert.ThrowsExactlyAsync<MySqlException>(() => probe.ExecuteScalarAsync(token));
                    Assert.AreEqual(oceanBase ? 1205 : 3572, conflict.Number);
                }
                else
                {
                    Assert.AreEqual((sbyte)0, await probe.ExecuteScalarAsync(token));
                }
                await transaction.RollbackAsync(token);
            }
            // 用隔离库管理员模拟进程运行期间发生的外部切流，应用账号不得修改所有权。
            async Task SetOwnerAsync(int owner)
            {
                command.CommandText = """
                    UPDATE fullnet_calendar.fn_messaging_stream_ownership SET CurrentOwner=@owner
                    WHERE MessageType='test.calendar.created' AND SchemaVersion=1
                    """;
                command.Parameters.Clear();
                command.Parameters.AddWithValue("@owner", owner);
                Assert.AreEqual(1, await command.ExecuteNonQueryAsync(token));
                command.Parameters.Clear();
            }
            await ExerciseCalendarAsync(services, CheckLockAsync, SetOwnerAsync, token);
            await ExerciseOutboxAsync(admin, settings, oceanBase, root.FullName, token);
            if (oceanBase)
            {
                Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                await ExecuteAsync("DROP PROCEDURE fullnet_calendar.fn_messaging_lock_producer");
                await ExecuteAsync("CREATE PROCEDURE fullnet_calendar.fn_messaging_lock_producer() SELECT 0");
                var drift = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
                StringAssert.Contains(drift.Message, "锁定过程定义发生变化");
            }
            await ExecuteAsync("UPDATE fullnet_calendar.SchemaVersions SET ExecutorId='unfinished'");
            await using var scope = services.CreateAsyncScope();
            ((ICurrentTenantContextWriter)scope.ServiceProvider.GetRequiredService<ICurrentTenant>()).SetHost();
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
                scope.ServiceProvider.GetRequiredService<PersonalScheduleQueryService>()
                    .ListAsync(Guid.CreateVersion7(), 1, 5, null, null, null, token));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task ExerciseCalendarAsync(ServiceProvider services, Func<bool, Task> checkLock,
        Func<int, Task> setOwner, CancellationToken token)
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var owner = Guid.CreateVersion7();
        var start = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.FromHours(8)).AddTicks(1234560);
        var create = new CreatePersonalScheduleRequest("分布式日程", start, start.AddHours(1));
        var update = new UpdatePersonalScheduleRequest("变更日程", start, start.AddHours(1), 1);
        var count = new SqlStatement("test.calendar.events", """
            SELECT COUNT(*) FROM fn_outbox_message WHERE TenantId=@TenantId AND MessageType='test.calendar.created'
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
        await using var scopeA = services.CreateAsyncScope();
        await using var scopeB = services.CreateAsyncScope();
        var a = scopeA.ServiceProvider;
        var b = scopeB.ServiceProvider;
        ((ICurrentTenantContextWriter)a.GetRequiredService<ICurrentTenant>()).SetTenant(new TenantContext(first, "a", "甲"));
        ((ICurrentTenantContextWriter)b.GetRequiredService<ICurrentTenant>()).SetTenant(new TenantContext(second, "b", "乙"));
        var writes = a.GetRequiredService<PersonalScheduleManagementService>();
        var reads = a.GetRequiredService<PersonalScheduleQueryService>();
        var queries = a.GetRequiredService<IQueryExecutor>();
        var transaction = a.GetRequiredService<ICommandTransaction>();
        var outbox = a.GetRequiredService<IOutboxWriter>();
        Task<Guid> StoreAsync(bool fail, bool withMetadata = false) => transaction.ExecuteAsync<Guid>(async ct =>
        {
            var result = await writes.CreateAsync(owner, create, ct);
            Assert.IsTrue(result.IsSuccess);
            var id = result.Value!.Id;
            if (withMetadata)
                await outbox.AddAsync("test.calendar.created", 1, id, IntegrationEventMetadata.Create("calendar", "test"), ct);
            else
                await outbox.AddAsync("test.calendar.created", 1, id, ct);
            await checkLock(true);
            if (fail) throw new ApplicationException("模拟业务写入后失败");
            return id;
        }, token);

        await Assert.ThrowsExactlyAsync<ApplicationException>(() => StoreAsync(true));
        await checkLock(false);
        foreach (var nonLegacy in new[] { 1, 2 })
        {
            await setOwner(nonLegacy);
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => StoreAsync(false));
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => StoreAsync(false, withMetadata: true));
            Assert.AreEqual(0L, await queries.QuerySingleOrDefaultAsync<long>(count, cancellationToken: token));
            Assert.AreEqual(0L, (await reads.ListAsync(owner, 1, 1, null, null, null, token)).Value!.Total);
        }
        await setOwner(0);
        Assert.AreEqual(0L, await queries.QuerySingleOrDefaultAsync<long>(count, cancellationToken: token));
        Assert.AreEqual(0L, (await reads.ListAsync(owner, 1, 1, null, null, null, token)).Value!.Total);
        var id = await StoreAsync(false);
        await checkLock(false);
        var other = (await b.GetRequiredService<PersonalScheduleManagementService>().CreateAsync(owner, create, token)).Value!;
        Assert.AreEqual(1L, await queries.QuerySingleOrDefaultAsync<long>(count, cancellationToken: token));
        Assert.AreEqual(0L, await b.GetRequiredService<IQueryExecutor>().QuerySingleOrDefaultAsync<long>(
            count, new Dictionary<string, object?> { ["TenantId"] = first }, token));
        var page = (await reads.ListAsync(owner, 1, 1, null, null, null, token)).Value!;
        Assert.AreEqual(1L, page.Total);
        var item = page.Items.Single();
        Assert.AreEqual(id, item.Id);
        Assert.AreEqual(create.Content, item.Content);
        Assert.AreEqual(start.ToUniversalTime(), item.StartAtUtc);
        Assert.AreEqual(TimeSpan.Zero, item.StartAtUtc.Offset);
        Assert.IsNull(item.CompletedAtUtc);
        Assert.IsFalse((await reads.GetAsync(owner, other.Id, token)).IsSuccess);
        Assert.IsFalse((await writes.UpdateAsync(owner, other.Id, update, token)).IsSuccess);
        Assert.IsFalse((await writes.DeleteAsync(owner, other.Id, 1, token)).IsSuccess);
        Assert.AreEqual(other, (await b.GetRequiredService<PersonalScheduleQueryService>().GetAsync(owner, other.Id, token)).Value);
        Assert.IsTrue((await writes.UpdateAsync(owner, id, update, token)).IsSuccess);
        Assert.IsFalse((await writes.DeleteAsync(owner, id, 1, token)).IsSuccess);
        Assert.IsTrue((await writes.DeleteAsync(owner, id, 2, token)).IsSuccess);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() =>
            a.GetRequiredService<ICommandExecutor>().ExecuteAsync(PersonalScheduleSql.InsertHost, null, token));
    }
}
