using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Messaging;
using Full.NET.IntegrationTests.Api;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Migrations.DbUp;
using Full.NET.Messaging.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.SerialNumbers.Persistence;
using Full.NET.Modules.Reporting.Domain;
using Full.NET.Modules.Tenancy.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Data;

/// <summary>独立数据库中覆盖 Migrator、应用 Dapper、租户边界和 Worker 领取路径。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseProviderTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Oracle_utc_clock_keeps_live_and_expired_leases_distinct_in_non_utc_sessions(bool positiveOffset)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = deadline.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(DatabaseProvider.Oracle, token);
        var connectionString = new OracleConnectionStringBuilder(database.ConnectionString) { MinPoolSize = 0, MaxPoolSize = 1 }.ConnectionString;
        await using var native = new OracleConnection(connectionString);
        await using var connection = RelationalProvider.Create(DatabaseProvider.Oracle, connectionString);
        var (offset, changeTimeZone) = positiveOffset
            ? ("+08:00", "ALTER SESSION SET TIME_ZONE = '+08:00'")
            : ("-05:00", "ALTER SESSION SET TIME_ZONE = '-05:00'");
        try
        {
            // 单连接池让原生时区设置与框架执行共享同一物理会话；先断言时区以排除连接重置造成的假通过。
            await native.OpenAsync(token);
            await using var configure = native.CreateCommand();
            configure.CommandText = changeTimeZone;
            await configure.ExecuteNonQueryAsync(token);
            await native.CloseAsync();
            await connection.OpenAsync(token);
            await using var clock = connection.CreateCommand();
            clock.CommandText = "SELECT SESSIONTIMEZONE FROM dual";
            Assert.AreEqual(offset, (string?)await clock.ExecuteScalarAsync(token));

            await using var window = connection.CreateCommand();
            window.CommandText = "SELECT CASE WHEN @FromUtc <= UTC_TIMESTAMP(6) AND UTC_TIMESTAMP(6) < @ToUtc THEN 1 ELSE 0 END FROM dual";
            var from = window.CreateParameter();
            from.ParameterName = "FromUtc";
            window.Parameters.Add(from);
            var to = window.CreateParameter();
            to.ParameterName = "ToUtc";
            window.Parameters.Add(to);
            var unused = window.CreateParameter();
            unused.ParameterName = "Unused";
            unused.Value = 1;
            window.Parameters.Add(unused);

            var now = DateTimeOffset.UtcNow;
            from.Value = now.AddMinutes(-2);
            to.Value = now.AddMinutes(2);
            Assert.AreEqual(1, Convert.ToInt32(await window.ExecuteScalarAsync(token)));
            // 重绑同一命令时必须采用新参数，结束的租约不可因时区偏移再次生效。
            from.Value = now.AddMinutes(-10);
            to.Value = now.AddMinutes(-2);
            Assert.AreEqual(0, Convert.ToInt32(await window.ExecuteScalarAsync(token)));
        }
        finally
        {
            await connection.CloseAsync();
            OracleConnection.ClearPool(native);
        }
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql, false, false)]
    [DataRow(DatabaseProvider.Oracle, false, false)]
    [DataRow(DatabaseProvider.Oracle, true, false)]
    [DataRow(DatabaseProvider.PostgreSql, false, true)]
    [DataRow(DatabaseProvider.Oracle, false, true)]
    public async Task Bootstrap_and_execute_application_commands(DatabaseProvider provider, bool interrupted, bool preset = false)
    {
        var oracle = provider == DatabaseProvider.Oracle;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token = timeout.Token;
        await using var db = await AdditionalDatabaseFixture.StartAsync(provider, token);
        var connectionString = db.ConnectionString;
        var options = new DatabaseOptions { Provider = provider, ConnectionString = connectionString, CommandTimeoutSeconds = 90 };
        if (preset)
        {
            await VerifyPresetAsync(options, token);
            return;
        }
        if (interrupted) await SimulateUnjournaledDdlAsync(options, token);
        var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance);
        // 新增业务脚本时同步验证本库的就绪清单，避免固定数量随迁移增长过期。
        var required = DatabaseSchemaRequirements.Read(provider, new FrameworkManifestMigrationOptions());
        Assert.IsTrue(required.Any(name => name.EndsWith(".386_CoarseActionPermissionSplit.sql", StringComparison.Ordinal)));
        Assert.AreEqual(required.Count, (await runner.MigrateAsync(token)).ExecutedScriptCount);
        Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(),
            ["Database:ConnectionString"] = connectionString
        }).Build();
        var tenant = new CurrentTenantAccessor();
        ICurrentTenantContextWriter writer = tenant;
        writer.SetHost();
        await using var services = new ServiceCollection().AddLogging().AddSingleton<ICurrentTenant>(tenant)
            .AddFullNetDapper(config, "Testing").BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var health = await sp.GetRequiredService<HealthCheckService>().CheckHealthAsync(token);
        Assert.AreEqual(HealthStatus.Healthy, health.Entries["database-schema-contract"].Status);
        var session = sp.GetRequiredService<IDatabaseSessionLock>();
        const string resource = "fullnet-provider-test";
        await using (var held = await session.TryAcquireAsync(resource, token))
        {
            Assert.IsNotNull(held);
            await ((IDatabaseSessionLockLease)held).EnsureHeldAsync(token);
            Assert.IsNull(await session.TryAcquireAsync(resource, token));
        }
        await using (var next = await session.TryAcquireAsync(resource, token)) Assert.IsNotNull(next);

        var commands = sp.GetRequiredService<ICommandExecutor>();
        var queries = sp.GetRequiredService<IQueryExecutor>();
        var insert = new SqlStatement("test.outbox.insert", """
            INSERT INTO fn_outbox_message (Id, TenantId, MessageType, SchemaVersion, ContentType, Payload, OccurredAtUtc)
            VALUES (@Id, @Owner, @Kind, 1, 'application/octet-stream', @Payload, @Instant)
            """, SqlDataScope.HostOnly);
        var id = Guid.CreateVersion7();
        var owner = Guid.CreateVersion7();
        var instant = DateTimeOffset.UtcNow;
        var args = new { Id = id, Owner = owner, Kind = "test.event", Payload = new byte[] { 1, 2, 3 }, Instant = instant };
        var transaction = sp.GetRequiredService<ICommandTransaction>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => transaction.ExecuteAsync<int>(async ct =>
        {
            await commands.ExecuteAsync(insert, args, ct);
            throw new InvalidOperationException("回滚验证");
        }, token));
        Assert.AreEqual(1, await commands.ExecuteAsync(insert, args, token));
        var duplicate = await Assert.ThrowsAsync<DataCommandException>(() => commands.ExecuteAsync(insert, args, token));
        Assert.AreEqual(DataCommandFailureKind.UniqueConstraint, duplicate.Kind);
        var read = new SqlStatement("test.outbox.read",
            "SELECT Id FROM fn_outbox_message WHERE TenantId = @TenantId ORDER BY Id LIMIT @Take OFFSET @Skip",
            SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
        writer.SetTenant(new TenantContext(Guid.CreateVersion7(), "other", "其他"));
        Assert.IsEmpty(await queries.QueryAsync<Guid>(read, new { Take = 1, Skip = 0 }, token));
        writer.SetTenant(new TenantContext(owner, "owner", "所属"));
        Assert.AreEqual(id, (await queries.QueryAsync<Guid>(read, new { Take = 1, Skip = 0 }, token)).Single());
        writer.SetHost();

        await CheckReportQueriesAsync(options, token);
        // Identity 种子枚举活动租户的共享 SQL 必须能在 PostgreSQL/Oracle 上执行。
        _ = await queries.QueryAsync<IdentityActiveTenantDirectoryEntry>(
            TenantSql.ListActiveForIdentitySeed,
            cancellationToken: token);
        var cdc = sp.GetRequiredService<ICdcPlatformHealthReader>();
        var capture = await cdc.ReadAsync(token);
        Assert.AreEqual(oracle ? "oracle" : "postgresql", capture.Provider);
        var high = await queries.QuerySingleOrDefaultAsync<long>(new SqlStatement("test.provider.log_position",
            oracle ? "SELECT DBMS_FLASHBACK.GET_SYSTEM_CHANGE_NUMBER FROM dual"
                : "SELECT CAST(pg_wal_lsn_diff(pg_current_wal_lsn(),'0/0') AS bigint)", SqlDataScope.HostOnly),
            cancellationToken: token);
        var position = oracle ? CdcDeliveryPosition.ForOracle(null, high) : CdcDeliveryPosition.ForPostgreSql(null, high);
        // 位点按真实源库校验。本机隔离库具有随机库名，不能使用容器的默认库名。
        var sourceDatabase = oracle ? "FREEPDB1" : new Npgsql.NpgsqlConnectionStringBuilder(connectionString).Database!;
        var positionHealth = await cdc.ReadSourcePositionAsync(sourceDatabase, position, token);
        Assert.IsTrue(positionHealth.Recoverable);
        if (oracle)
        {
            Assert.IsTrue(await cdc.ReadSourceTimeLagAsync(sourceDatabase, position, token) is >= 0);
            var future = CdcDeliveryPosition.ForOracle(null, long.MaxValue);
            Assert.IsNull(await cdc.ReadSourceTimeLagAsync(sourceDatabase, future, token));
        }
        Assert.IsNull((await cdc.ReadSourcePositionAsync("another_db", position, token)).Recoverable);
        Assert.IsNull(await cdc.ReadSourceTimeLagAsync("another_db", position, token));
        var guard = new SqlStatement("test.provider.item_guard",
            "SELECT 1 FROM fn_document_item_write_guard WHERE Id=@Id AND TenantId IS NULL FOR UPDATE",
            SqlDataScope.HostOnly);
        Assert.AreEqual(1, await transaction.ExecuteAsync(ct => queries.QuerySingleOrDefaultAsync<int>(guard,
            new { Id = Guid.Parse("01a12eb3-0272-733d-910a-117839ae8c66") }, ct), token));

        var rule = Guid.CreateVersion7();
        await commands.ExecuteAsync(new SqlStatement("test.provider.rule", """
            INSERT INTO fn_serialnumbers_rule
            (Id,RuleKey,DisplayName,Scope,ResetInterval,Pattern,MinimumValue,MaximumValue,DisplayOrder,IsEnabled,CreatedAtUtc,CreatedByUserId)
            VALUES (@Id,'test-rule','test',0,0,'test',1,2,1,1,@Now,@Actor)
            """, SqlDataScope.HostOnly), new { Id = rule, Now = instant, Actor = owner }, token);
        foreach (var expected in new long?[] { 1, 2, null })
        {
            var nextValue = await transaction.ExecuteAsync(ct => queries.QuerySingleOrDefaultAsync<long?>(
                SerialNumberSql.AllocateHostMySql, new
                {
                    CounterId = Guid.CreateVersion7(), RuleId = rule, ResetBucket = "202612",
                    MinimumValue = 1L, MaximumValue = 2L, UpdatedAtUtc = instant
                }, ct), token);
            Assert.AreEqual(expected, nextValue);
        }
        var backupTasks = new SqlStatement("test.provider.backup",
            "SELECT COUNT(*) FROM fn_platform_backup_task WHERE DatabaseProvider IN ('postgresql','oracle')",
            SqlDataScope.HostOnly);
        Assert.AreEqual(2L, await queries.QuerySingleOrDefaultAsync<long>(backupTasks, cancellationToken: token));
        var json = new SqlStatement("test.provider.json",
            "SELECT JSON_UNQUOTE(JSON_EXTRACT(IF(JSON_VALID(@Body), @Body, '{}'), '$.TraceId')) AS TraceId",
            SqlDataScope.HostOnly);
        Assert.AreEqual("abc", await queries.QuerySingleOrDefaultAsync<string>(json, new { Body = "{\"TraceId\":\"abc\"}" }, token));
        var bucket = new SqlStatement("test.provider.bucket",
            """
            SELECT COUNT(*) FROM fn_outbox_message
            WHERE DATE_ADD(@FromUtc, INTERVAL FLOOR(TIMESTAMPDIFF(MINUTE, @FromUtc, OccurredAtUtc) / @BucketMinutes) * @BucketMinutes MINUTE) = @FromUtc
            """, SqlDataScope.HostOnly);
        Assert.AreEqual(1L, await queries.QuerySingleOrDefaultAsync<long>(bucket,
            new { FromUtc = instant.AddMinutes(-2), BucketMinutes = 5 }, token));
        var optional = new SqlStatement("test.provider.optional",
            "SELECT COUNT(*) FROM fn_outbox_message WHERE (@Owner IS NULL OR TenantId=@Owner) AND '@Owner IS NULL'='@Owner IS NULL'",
            SqlDataScope.HostOnly);
        Assert.AreEqual(1L, await queries.QuerySingleOrDefaultAsync<long>(optional, new { Owner = (Guid?)null }, token));
        Assert.AreEqual(0L, await queries.QuerySingleOrDefaultAsync<long>(optional, new { Owner = Guid.CreateVersion7() }, token));

        var multi = sp.GetRequiredService<IMultiResultQueryExecutor>();
        var result = await multi.QueryMultipleAsync(new SqlStatement("test.provider.multi",
            "SELECT @Text AS Value; SELECT COUNT(*) AS Total FROM fn_outbox_message WHERE Id=@Id",
            SqlDataScope.HostOnly), new { Text = "组合查询", Id = id }, async (reader, _) =>
            (await reader.ReadSingleOrDefaultAsync<string>(), await reader.ReadSingleOrDefaultAsync<long>()));
        Assert.AreEqual(("组合查询", 1L), result);

        var heartbeat = new SqlStatement("test.provider.heartbeat", """
            INSERT INTO fn_jobs_worker_instance (InstanceId, TenantId, HostProfile, StartedAtUtc, LastHeartbeatAtUtc, WorkerVersion)
            VALUES (@InstanceId, NULL, @HostProfile, @StartedAtUtc, @LastHeartbeatAtUtc, @WorkerVersion)
            ON DUPLICATE KEY UPDATE LastHeartbeatAtUtc = VALUES(LastHeartbeatAtUtc), WorkerVersion = VALUES(WorkerVersion)
            """, SqlDataScope.HostOnly);
        foreach (var version in new[] { "first", "second" })
            await commands.ExecuteAsync(heartbeat, new { InstanceId = id, HostProfile = "worker", StartedAtUtc = instant,
                LastHeartbeatAtUtc = instant, WorkerVersion = version }, token);
        Assert.AreEqual("second", await queries.QuerySingleOrDefaultAsync<string>(
            new SqlStatement("test.provider.heartbeat_read", "SELECT WorkerVersion FROM fn_jobs_worker_instance WHERE InstanceId=@Id",
                SqlDataScope.HostOnly), new { Id = id }, token));

        var backlog = sp.GetRequiredService<IOutboxBacklogReader>();
        Assert.AreEqual(1L, (await backlog.ReadBacklogAsync(token)).PendingCount);
        Assert.AreEqual(1, (await backlog.ReadStreamBacklogsAsync(10, token)).Count);
        var store = sp.GetRequiredService<IOutboxStore>();
        var message = (await store.AcquireAsync(1, TimeSpan.FromMinutes(1), token)).Single();
        Assert.AreEqual(id, message.Id);
        Assert.AreEqual(owner, message.TenantId);
        CollectionAssert.AreEqual(args.Payload, message.Payload);
        Assert.IsTrue((message.OccurredAtUtc - instant).Duration() < TimeSpan.FromMilliseconds(1));
        Assert.IsEmpty(await store.AcquireAsync(1, TimeSpan.FromMinutes(1), token));
        await store.MarkProcessedAsync(id, message.LockId, token);
        Assert.IsEmpty(await store.AcquireAsync(1, TimeSpan.FromMinutes(1), token));

        var inbox = sp.GetRequiredService<IIntegrationEventInbox>();
        const string consumer = MessagingInboxTestSupport.ConsumerName;
        var envelope = MessagingInboxTestSupport.CreateEnvelope(args.Payload, id, owner);
        var fingerprints = new[] { new InboxMessageFingerprint(id, SHA256.HashData(args.Payload)) };
        Assert.AreEqual(InboxPrecheckStatus.Unknown, (await inbox.PrecheckBatchAsync(consumer, fingerprints, token)).Single().Status);
        await transaction.ExecuteAsync(async ct =>
        {
            Assert.AreEqual(InboxClaimStatus.Claimed, (await inbox.ClaimAsync(consumer, envelope, ct)).Status);
            await inbox.MarkProcessedAsync(consumer, id, ct);
            return true;
        }, token);
        Assert.AreEqual(InboxPrecheckStatus.AlreadyProcessed, (await inbox.PrecheckBatchAsync(consumer, fingerprints, token)).Single().Status);
        Assert.AreEqual(InboxClaimStatus.AlreadyProcessed, (await inbox.ClaimAsync(consumer, envelope, token)).Status);

        // 使用正式 API 测试宿主执行租户供给、引导账号、基线播种与浏览器登录。
        await using var api = new FullNetApiFactory(provider, connectionString);
        await api.InitializeAsync(token, useSchemaTemplate: false);
        using var client = api.CreateClientForHost("localhost");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { username = "admin", password = FullNetApiFactory.TestPassword })
        };
        request.Headers.Add("Origin", "http://localhost");
        using var response = await client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();

        // 空搜索条件仍需在真实驱动中绑定。仅检查执行计划会漏掉 PostgreSQL 多态参数的类型推断错误。
        var login = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(token);
        client.DefaultRequestHeaders.Authorization = new("Bearer", login.GetProperty("accessToken").GetString());
        string[] routes =
        [
            "identity/online-sessions",
            "identity/authorization-tree",
            "reporting/data-sources",
            "ai/agent/delegations",
            "ai/agent-tool-calls",
            "ai/mcp/remote-connections",
            "ai/model-configs",
            "code-generation/templates",
            "identity/api-keys",
            "payments/merchant-configs",
            "payments/orders",
            "serial-numbers/rules",
            "identity/users",
            // PostgreSQL/Oracle 复用 MySQL 分页语句；QueryMultiple 合并后的列表必须在真实驱动上执行。
            "workflow/instances",
            "workflow/instances/mine",
            "workflow/todos/mine",
            "workflow/todos/mine/history",
            "workflow/claim-pools",
            "mqtt/messages",
            "notifications/my-inbox-messages",
            "notifications/my-inbox-messages/sent",
            "reporting/definitions",
            "identity/roles",
            "me",
            "platform/host-dashboard-summary",
            "auditing/operation-logs",
            "workflow/definitions",
            "document/host/items",
            "code-generation/catalog/tables",
            "files/host-files",
            "settings/config-entries",
            "tenancy/tenants",
        ];
        var failed = new List<string>();
        foreach (var route in routes)
        {
            using var pageResponse = await client.GetAsync("/api/v1/" + route, token);
            if (!pageResponse.IsSuccessStatusCode) failed.Add($"{route} ({(int)pageResponse.StatusCode})");
        }
        Assert.IsEmpty(failed, string.Join(", ", failed));

        // 第二个会话需要读取旧会话 ID，覆盖 Oracle RAW(16) 的非空 Guid 列表。
        using var secondClient = api.CreateClientForHost("localhost");
        secondClient.DefaultRequestHeaders.Add("Origin", "http://localhost");
        using var again = await secondClient.PostAsJsonAsync("/api/v1/auth/login",
            new { username = "admin", password = FullNetApiFactory.TestPassword }, token);
        again.EnsureSuccessStatusCode();
    }

    // 外部报表保留客户数据库的列名和参数约定。直接在一次性实例上执行两个已登记的查询端口。
    private static async Task CheckReportQueriesAsync(DatabaseOptions options, CancellationToken token)
    {
        await using var connection = RelationalProvider.Create(options.Provider, options.ConnectionString, true);
        await connection.OpenAsync(token);
        var provider = options.Provider == DatabaseProvider.Oracle ? "oracle" : "postgresql";
        await using var command = connection.CreateCommand();
        command.CommandText = ReportingQueryPortCatalog.ResolveSql("reporting.database_engine_version", provider)!;
        Assert.IsNotNull(await command.ExecuteScalarAsync(token));
        var (sql, values) = ReportingExecutionSqlBuilder.Build("reporting.schema_inventory", provider,
            new Dictionary<string, object?> { ["TopN"] = 3 }, 1, 1);
        command.CommandText = sql;
        foreach (var (name, value) in values)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
        await using var rows = await command.ExecuteReaderAsync(token);
        Assert.AreEqual("SchemaName", rows.GetName(0));
        Assert.IsTrue(await rows.ReadAsync(token));
        Assert.IsFalse(await rows.ReadAsync(token));
    }

    private static async Task VerifyPresetAsync(DatabaseOptions options, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("fullnet-provider-scope-");
        try
        {
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"130_FilesFolder.sql"},{"name":"154_PlatformBackupExecutor.sql"},
                  {"name":"226_TenancyTenantSubscription.sql"},{"name":"382_PlatformBackupProviders.sql"}]}}
                """, token);
            var scoped = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));
            Assert.AreEqual(options.Provider == DatabaseProvider.Oracle ? 4 : 3, (await scoped.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(0, (await scoped.MigrateAsync(token)).ExecutedScriptCount);
            await using var connection = RelationalProvider.Create(options.Provider, options.ConnectionString, true);
            await connection.OpenAsync(token);
            await using var command = connection.CreateCommand();
            command.CommandText = options.Provider == DatabaseProvider.Oracle
                ? "SELECT COUNT(*) FROM user_tables WHERE table_name = 'FN_AI_AGENT_APPROVAL'"
                : "SELECT COUNT(*) FROM pg_tables WHERE schemaname=current_schema() AND tablename='fn_ai_agent_approval'";
            Assert.AreEqual(0, Convert.ToInt32(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));
            await VerifySubscriptionSlotsAsync(options, token);
            var full = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance);
            await Assert.ThrowsAsync<InvalidOperationException>(() => full.MigrateAsync(token));
        }
        finally
        {
            root.Delete(true);
        }
    }

    // 精简部署必须允许同一租户保留多条历史记录，同时阻止试用期与生效期重复占用当前槽。
    private static async Task VerifySubscriptionSlotsAsync(DatabaseOptions options, CancellationToken token)
    {
        await using var connection = RelationalProvider.Create(options.Provider, options.ConnectionString);
        await connection.OpenAsync(token);
        var tenantId = Guid.CreateVersion7();
        var now = DateTime.UtcNow;
        Task<int> InsertAsync(string status) => Dapper.SqlMapper.ExecuteAsync(connection, new Dapper.CommandDefinition(
            """
            INSERT INTO fn_tenancy_tenant_subscription
              (Id, TenantId, Status, CurrentPeriodStartUtc, CurrentPeriodEndUtc, CreatedAtUtc, UpdatedAtUtc)
            VALUES (@Id, @TenantId, @Status, @Now, @Until, @Now, @Now)
            """, new { Id = Guid.CreateVersion7(), TenantId = tenantId, Status = status, Now = now, Until = now.AddDays(1) },
            cancellationToken: token));
        Assert.AreEqual(1, await InsertAsync("Cancelled"));
        Assert.AreEqual(1, await InsertAsync("Cancelled"));
        Assert.AreEqual(1, await InsertAsync("PastDue"));
        Assert.AreEqual(1, await InsertAsync("Active"));
        var duplicate = await Assert.ThrowsAsync<System.Data.Common.DbException>(() => InsertAsync("Trial"));
        Assert.AreEqual(DataCommandFailureKind.UniqueConstraint, RelationalProvider.Classify(duplicate));
    }

    // 复现第一条 DDL 已隐式提交、执行进度尚未写入的窗口。只取基线第一条，不能跨越恢复边界。
    private static async Task SimulateUnjournaledDdlAsync(DatabaseOptions options, CancellationToken token)
    {
        const string name = "Full.NET.Migrations.DbUp.Baselines.Oracle.sql";
        using var reader = new StreamReader(typeof(DbUpMigrationRunner).Assembly.GetManifestResourceStream(name)!);
        var sql = (await reader.ReadToEndAsync(token)).ReplaceLineEndings("\n");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
        var first = sql[(sql.IndexOf('\n') + 1)..sql.IndexOf(';')];
        StringAssert.StartsWith(first, "CREATE TABLE fn_ai_agent_approval ");
        await using var connection = RelationalProvider.Create(options.Provider, options.ConnectionString, true);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE fn_platform_migration_step (Id NUMBER(1) PRIMARY KEY, ScriptHash VARCHAR2(64) NOT NULL, StepNumber NUMBER NOT NULL)";
        await command.ExecuteNonQueryAsync(token);
        command.CommandText = $"INSERT INTO fn_platform_migration_step (Id,ScriptHash,StepNumber) VALUES (1,'{hash}',0)";
        await command.ExecuteNonQueryAsync(token);
        command.CommandText = first;
        await command.ExecuteNonQueryAsync(token);
    }
}
