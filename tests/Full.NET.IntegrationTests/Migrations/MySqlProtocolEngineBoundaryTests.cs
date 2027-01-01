using DotNet.Testcontainers.Builders;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.Data.MySql;
using Full.NET.Migrations.DbUp;
using Full.NET.Seeding.Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>验证 MySQL 协议兼容引擎不会误执行 Full.NET 的 MySQL 历史迁移。</summary>
[TestClass]
[DoNotParallelize]
public sealed partial class MySqlProtocolEngineBoundaryTests
{
    private const string OceanBaseImage = "quay.io/oceanbase/oceanbase-ce@sha256:31086a6900c21c479c2bcd942b6a28c53b17a51f4e9b9eb8eafcc596adfcd2e3";
    private const string TiDbImage = "registry-1.docker.io/pingcap/tidb@sha256:f2178ff6cd26f190c64a92cf867148ec6ee6fa31e214cc402bfbbb6bf5f70f26";

    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 误连保护与独立基线")]
    [DataRow(true, DisplayName = "OceanBase 误连保护与独立基线")]
    public async Task Reject_mysql_history_then_install_engine_specific_baseline(bool oceanBase)
        => await WithDatabaseAsync(oceanBase, VerifyMigrationAsync, reserveIndexSpace: true);

    private static async Task WithDatabaseAsync(bool oceanBase,
        Func<MySqlConnectionStringBuilder, bool, CancellationToken, Task> verify, bool reserveIndexSpace = false)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var token = deadline.Token;
        var password = oceanBase ? Guid.NewGuid().ToString("N") : string.Empty;
        var port = oceanBase ? 2881 : 4000;

        var builder = oceanBase
            ? new ContainerBuilder(OceanBaseImage)
                .WithEnvironment("MODE", "SLIM")
                .WithEnvironment("OB_TENANT_PASSWORD", password)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("boot success!"))
            : new ContainerBuilder(TiDbImage)
                .WithCommand("--store=unistore", "--path=/tmp/fullnet", "--host=0.0.0.0")
                .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("server is running MySQL protocol"));

        // 两个数据库都只接受来自本机的测试连接，避免临时管理账号暴露给局域网。
        await using var container = builder.WithPortBinding(port, true)
            .WithCreateParameterModifier(parameters =>
            {
                var bindings = parameters.HostConfig?.PortBindings
                    ?? throw new InvalidOperationException("测试容器缺少数据库端口绑定。");
                bindings[$"{port}/tcp"][0].HostIP = "127.0.0.1";
            })
            .Build();
        await container.StartAsync(token);
        if (oceanBase && reserveIndexSpace)
        {
            // SLIM 默认只有 256 MiB。完整安装时后台合并曾耗尽 2 GiB，仅扩容这两类临时容器。
            const int dataSizeGiB = 8;
            var resize = await container.ExecAsync(["obclient", "-h127.0.0.1", "-P2881", "-uroot@sys", "-A", "-e",
                $"ALTER SYSTEM SET datafile_size='{dataSizeGiB}G'"], token);
            Assert.AreEqual(0L, resize.ExitCode, resize.Stderr);

            // ALTER 返回只表示参数已受理，等待单节点报告实际容量，避免首批 DDL 与扩容竞争。
            const long requiredBytes = (long)dataSizeGiB << 30;
            long capacity = 0;
            for (var attempt = 0; attempt < 60; attempt++)
            {
                var probe = await container.ExecAsync(["obclient", "-h127.0.0.1", "-P2881", "-uroot@sys", "-AN", "-e",
                    "SELECT DATA_DISK_CAPACITY FROM oceanbase.GV$OB_SERVERS"], token);
                Assert.AreEqual(0L, probe.ExitCode, probe.Stderr);
                capacity = long.Parse(probe.Stdout.Trim(), System.Globalization.CultureInfo.InvariantCulture);
                if (capacity >= requiredBytes) break;
                await Task.Delay(TimeSpan.FromSeconds(1), token);
            }
            Assert.IsTrue(capacity >= requiredBytes, $"OceanBase 临时数据文件未扩容到 {dataSizeGiB} GiB，实际容量 {capacity} 字节。");
        }

        var configuration = new MySqlConnectionStringBuilder
        {
            Server = container.Hostname,
            Port = container.GetMappedPublicPort(port),
            UserID = oceanBase ? "root@test" : "root",
            Password = password,
            SslMode = MySqlSslMode.None,
            Pooling = false,
        };
        await verify(configuration, oceanBase, token);
    }

    private static async Task VerifyMigrationAsync(MySqlConnectionStringBuilder configuration, bool oceanBase, CancellationToken token)
    {
        const string databaseName = "fullnet_engine_boundary";
        await using var admin = new MySqlConnection(configuration.ConnectionString);
        await admin.OpenAsync(token);
        await using var command = admin.CreateCommand();
        command.CommandText = "CREATE DATABASE fullnet_engine_boundary";
        await command.ExecuteNonQueryAsync(token);

        configuration.Database = databaseName;
        var options = Options.Create(new DatabaseOptions
        {
            Provider = DatabaseProvider.MySql,
            ConnectionString = configuration.ConnectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
        });
        var migrator = new DbUpMigrationRunner(options, NullLoggerFactory.Instance);
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => migrator.MigrateAsync(token));
        Assert.AreEqual("MySQL 主库配置不能连接 TiDB 或 OceanBase。", error.GetBaseException().Message);

        var lease = new SeedExecutionLease(options, Options.Create(new SeedOptions()));
        var seedError = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
        {
            await using var handle = await lease.AcquireAsync(token);
        });
        Assert.AreEqual("MySQL 主库配置不能连接 TiDB 或 OceanBase。", seedError.Message);

        command.CommandText = "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=@Database";
        command.Parameters.AddWithValue("@Database", databaseName);
        Assert.AreEqual(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));

        // 误连检查结束后才建立探针表，单独验证两个协议实现的参数与事务语义。
        await VerifyProtocolAsync(configuration.ConnectionString, oceanBase, token);
        if (!oceanBase)
        {
            // 只在一次性容器内启用约束，实际部署必须由管理员预先配置。
            command.CommandText = "SET GLOBAL tidb_enable_check_constraint = ON";
            await command.ExecuteNonQueryAsync(token);
        }
        foreach (var slim in new[] { true, false })
        {
            configuration.Database = slim ? "fullnet_slim" : "fullnet_full";
            command.CommandText = slim ? "CREATE DATABASE fullnet_slim" : "CREATE DATABASE fullnet_full";
            await command.ExecuteNonQueryAsync(token);
            await VerifyBaselineAsync(configuration.ConnectionString, oceanBase, slim, token);
        }
    }

    private static async Task VerifyBaselineAsync(string connectionString, bool oceanBase, bool slim, CancellationToken token)
    {
        var options = new DatabaseOptions
        {
            Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb,
            ConnectionString = connectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            OceanBaseTenant = oceanBase ? "test" : null,
        };
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        var manifest = new FrameworkManifestMigrationOptions();
        var root = Directory.CreateTempSubdirectory("fullnet-distributed-manifest-");
        manifest.ContentRoot = root.FullName;
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = options.Provider.ToString(),
                ["Database:ConnectionString"] = connectionString,
                ["Database:MySqlGuidStorageMode"] = "Binary16",
                ["Database:OceanBaseTenant"] = options.OceanBaseTenant,
                ["FullNet:FrameworkManifest:ContentRoot"] = root.FullName,
            }).Build();
            await using var services = new ServiceCollection().AddLogging()
                .AddFullNetDapper(configuration, "Testing", migrationHost: true).BuildServiceProvider();
            async Task AssertHealthAsync(HealthStatus expected)
            {
                var report = await services.GetRequiredService<HealthCheckService>().CheckHealthAsync(token);
                Assert.AreEqual(expected, report.Entries["database-schema-contract"].Status);
                Assert.AreEqual(HealthStatus.Healthy, report.Entries["database-connectivity"].Status);
            }
            await AssertHealthAsync(HealthStatus.Unhealthy);
            var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                Options.Create(new UuidBinaryContractOptions()), Options.Create(new PreV1NamingContractOptions()),
                Options.Create(manifest));

            if (slim)
            {
                options.Provider = oceanBase ? DatabaseProvider.TiDb : DatabaseProvider.OceanBase;
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
                options.Provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
                if (oceanBase)
                {
                    options.OceanBaseTenant = "different";
                    await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
                    options.OceanBaseTenant = "test";
                }
                Assert.AreEqual(0L, await CountAsync("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()"));
                var path = Path.Combine(root.FullName, manifest.RelativePath);
                await File.WriteAllTextAsync(path, """
                    {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                      {"name":"009_UuidBinaryContract.sql"},{"name":"383_DocumentItemWriteGuard.sql"}]}}
                    """, token);
                Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                await AssertHealthAsync(HealthStatus.Healthy);
                await File.WriteAllTextAsync(path, """
                    {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                      {"name":"009_UuidBinaryContract.sql"},{"name":"383_DocumentItemWriteGuard.sql"},{"name":"385_RegionsTreeRevision.sql"}]}}
                    """, token);
                await AssertHealthAsync(HealthStatus.Unhealthy);
            }

            var fullScriptCount = DatabaseSchemaRequirements.ProviderScripts(options.Provider, null).Length;
            Assert.AreEqual(slim ? 1 : fullScriptCount, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            await AssertHealthAsync(HealthStatus.Healthy);
            Assert.AreEqual(slim ? 2L : fullScriptCount, await CountAsync("SELECT COUNT(*) FROM SchemaVersions WHERE ExecutorId IS NULL"));
            if (slim)
            {
                // 模拟增量在建表记账完成、初始行尚未写入时停机，重跑不能再次建表。
                command.CommandText = "DELETE FROM fn_regions_tree_revision";
                await command.ExecuteNonQueryAsync(token);
                command.CommandText = "UPDATE SchemaVersions SET CompletedSteps=1 WHERE ScriptNumber=1";
                await command.ExecuteNonQueryAsync(token);
                await AssertHealthAsync(HealthStatus.Unhealthy);
                command.CommandText = "ALTER TABLE fn_regions_tree_revision ADD COLUMN UnexpectedColumn INT NULL";
                await command.ExecuteNonQueryAsync(token);
                var drift = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
                StringAssert.Contains(drift.Message, "已记账的表定义发生变化");
                Assert.AreEqual(0L, await CountAsync("SELECT COUNT(*) FROM fn_regions_tree_revision"));
                command.CommandText = "ALTER TABLE fn_regions_tree_revision DROP COLUMN UnexpectedColumn";
                await command.ExecuteNonQueryAsync(token);
                Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                Assert.AreEqual(0, (await runner.MigrateAsync(token)).ExecutedScriptCount);
                await AssertHealthAsync(HealthStatus.Healthy);
                command.CommandText = "CREATE TABLE unexpected_object (Id INT PRIMARY KEY)";
                await command.ExecuteNonQueryAsync(token);
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
                command.CommandText = "DROP TABLE unexpected_object";
                await command.ExecuteNonQueryAsync(token);
                // 模拟在途步骤，结果未知时不能自动清除执行权。
                command.CommandText = "UPDATE SchemaVersions SET ExecutorId='other' WHERE ScriptNumber=1";
                await command.ExecuteNonQueryAsync(token);
                await AssertHealthAsync(HealthStatus.Unhealthy);
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
                command.CommandText = "UPDATE SchemaVersions SET ExecutorId=NULL, ScriptHash=REPEAT('0',64) WHERE ScriptNumber=1";
                await command.ExecuteNonQueryAsync(token);
                await AssertHealthAsync(HealthStatus.Unhealthy);
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.MigrateAsync(token));
            }
        }
        finally
        {
            root.Delete(true);
        }

        async Task<long> CountAsync(string query)
        {
            command.CommandText = query;
            return Convert.ToInt64(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture);
        }

        // 冻结基线 346 张表与记账表单独计数。逐张检查有序增量引入的表，避免只核对总量。
        var addedTables = new HashSet<string>(StringComparer.Ordinal);
        foreach (var resource in DatabaseSchemaRequirements.ProviderScripts(options.Provider, null).Skip(1))
        {
            using var script = new StreamReader(typeof(DbUpMigrationRunner).Assembly.GetManifestResourceStream(resource)!);
            while (await script.ReadLineAsync(token) is { } line)
                if (line.StartsWith("CREATE TABLE ", StringComparison.Ordinal))
                    Assert.IsTrue(addedTables.Add(line.Split(' ')[2].Trim('`')));
        }
        Assert.AreEqual(slim ? 4L : 347L + addedTables.Count, await CountAsync("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()"));
        Assert.AreEqual(slim ? 0L : 7L, await CountAsync("""
            SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()
              AND TABLE_NAME IN ('fn_points_program','fn_points_account','fn_points_grant_request',
                                 'fn_points_batch','fn_points_ledger','fn_growth_checkin','fn_growth_task')
            """));
        if (!slim)
        {
            command.CommandText = "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()";
            await using var tables = await command.ExecuteReaderAsync(token);
            while (await tables.ReadAsync(token)) addedTables.Remove(tables.GetString(0));
            Assert.HasCount(0, addedTables);
        }
        Assert.AreEqual(1L, await CountAsync("SELECT COUNT(*) FROM fn_uuid_contract_state WHERE Id=1 AND SchemaMode='Binary16'"));
        Assert.AreEqual(1L, await CountAsync("SELECT COUNT(*) FROM fn_document_item_write_guard WHERE TenantId IS NULL"));
        Assert.AreEqual(1L, await CountAsync("SELECT COUNT(*) FROM fn_regions_tree_revision WHERE Revision=1"));
        if (slim) return;
        Assert.AreEqual(277L, await CountAsync("SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE()"));
        Assert.AreEqual(370L, await CountAsync(oceanBase
            ? "SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE TABLE_SCHEMA=DATABASE() AND CONSTRAINT_TYPE='CHECK'"
            : "SELECT COUNT(*) FROM information_schema.TIDB_CHECK_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE()"));
        if (oceanBase)
            Assert.AreEqual(5L, await CountAsync("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE()"));
    }

    private static async Task VerifyProtocolAsync(string connectionString, bool oceanBase, CancellationToken token)
    {
        await using var connection = new MySqlConnection(MySqlConnectionStringPolicy.Create(
            connectionString, MySqlGuidStorageMode.Binary16, allowUserVariables: false));
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = oceanBase
            ? "SELECT CONCAT(@@ob_compatibility_mode, '/', TENANT_NAME) FROM oceanbase.DBA_OB_TENANTS WHERE TENANT_ID = effective_tenant_id()"
            : "SELECT VERSION()";
        var identity = (string?)await command.ExecuteScalarAsync(token);
        if (oceanBase)
            Assert.AreEqual("MYSQL/test", identity);
        else
            StringAssert.Contains(identity, "TiDB-v8.5.5");

        command.CommandText = "SET SESSION time_zone = '+00:00'";
        await command.ExecuteNonQueryAsync(token);
        command.CommandText = "CREATE TABLE protocol_probe (Id BINARY(16) PRIMARY KEY, Stamp DATETIME(6) NOT NULL, Payload JSON NOT NULL)";
        await command.ExecuteNonQueryAsync(token);

        var id = Guid.CreateVersion7();
        var stamp = new DateTime(2026, 12, 27, 1, 2, 3, DateTimeKind.Utc).AddTicks(4567890);
        await using var transaction = await connection.BeginTransactionAsync(token);
        command.Transaction = transaction;
        command.Parameters.AddWithValue("@Id", id);
        command.Parameters.AddWithValue("@Stamp", stamp);
        command.Parameters.AddWithValue("@Text", "测试");
        command.CommandText = "INSERT INTO protocol_probe VALUES (@Id, @Stamp, JSON_OBJECT('name', @Text))";
        Assert.AreEqual(1, await command.ExecuteNonQueryAsync(token));
        var duplicate = await Assert.ThrowsExactlyAsync<MySqlException>(() => command.ExecuteNonQueryAsync(token));
        Assert.AreEqual(1062, duplicate.Number);
        command.CommandText = "UPDATE protocol_probe SET Stamp=@Stamp WHERE Id=@Id";
        Assert.AreEqual(1, await command.ExecuteNonQueryAsync(token));
        command.CommandText = "SELECT HEX(Id), Stamp, JSON_UNQUOTE(JSON_EXTRACT(Payload, '$.name')) FROM protocol_probe";
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            Assert.IsTrue(await reader.ReadAsync(token));
            Assert.AreEqual(id.ToString("N").ToUpperInvariant(), reader.GetString(0));
            Assert.AreEqual(stamp, reader.GetDateTime(1));
            Assert.AreEqual("测试", reader.GetString(2));
        }

        await transaction.RollbackAsync(token);
        command.Transaction = null;
        command.CommandText = "SELECT COUNT(*) FROM protocol_probe";
        Assert.AreEqual(0L, Convert.ToInt64(await command.ExecuteScalarAsync(token), System.Globalization.CultureInfo.InvariantCulture));
    }
}
