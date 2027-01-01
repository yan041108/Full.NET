using DotNet.Testcontainers.Builders;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenantPackages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    /// <summary>基础备份完成后才创建套餐，确保业务行和回执都必须通过流复制抵达备库。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public async Task PostgreSql_package_receipts_survive_standby_promotion()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var token = deadline.Token;
        const DatabaseProvider provider = DatabaseProvider.PostgreSql;
        var password = "Fn" + Guid.NewGuid().ToString("N");
        await using var network = new NetworkBuilder().Build();
        await network.CreateAsync(token);
        await using var primary = new ContainerBuilder("postgres:17-alpine")
            .WithNetwork(network).WithNetworkAliases("receipt-primary")
            .WithPortBinding(5432, true)
            .WithEnvironment("POSTGRES_PASSWORD", password)
            .WithCommand("-c", "synchronous_commit=remote_apply")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("PostgreSQL init process complete")
                .UntilCommandIsCompleted("pg_isready", "-h", "127.0.0.1", "-U", "postgres"))
            .Build();
        await primary.StartAsync(token);
        var first = $"{primary.Hostname}:{primary.GetMappedPublicPort(5432)}";
        var direct = $"Username=postgres;Password={password};Database=postgres;Pooling=false;Timeout=4";
        var source = $"Host={primary.Hostname};Port={primary.GetMappedPublicPort(5432)};{direct}";
        await MigratePackageDatabaseAsync(provider, source, false, token);
        var access = await primary.ExecAsync(["sh", "-ec", """
            echo 'host replication postgres samenet scram-sha-256' >> "$PGDATA/pg_hba.conf"
            psql -X -U postgres -v ON_ERROR_STOP=1 -c 'SELECT pg_reload_conf()'
            """.ReplaceLineEndings("\n")], token);
        Assert.AreEqual(0L, access.ExitCode);

        await using var standby = new ContainerBuilder("postgres:17-alpine")
            .WithNetwork(network).WithPortBinding(5432, true)
            .WithEnvironment("PGPASSWORD", password)
            .WithEntrypoint("sh", "-ec").WithCommand("""
                chown postgres:postgres "$PGDATA"
                chmod 700 "$PGDATA"
                su postgres -c 'pg_basebackup -D "$PGDATA" -R -X stream -c fast -w -d "host=receipt-primary user=postgres application_name=receipt_standby"'
                exec docker-entrypoint.sh postgres
                """.ReplaceLineEndings("\n"))
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("started streaming WAL from primary"))
            .Build();
        await standby.StartAsync(token);
        var second = $"{standby.Hostname}:{standby.GetMappedPublicPort(5432)}";
        var replica = $"Host={standby.Hostname};Port={standby.GetMappedPublicPort(5432)};{direct}";
        Assert.IsTrue(await ReadPgFlagAsync(replica, "SELECT pg_is_in_recovery()", token));
        // 在基础备份之后单独配置旧主库，提升后的新主库不会继续等待自己。
        await using (var admin = new NpgsqlConnection(source))
        {
            await admin.OpenAsync(token);
            await using var configure = new NpgsqlCommand(
                "ALTER SYSTEM SET synchronous_standby_names = 'receipt_standby'", admin);
            await configure.ExecuteNonQueryAsync(token);
        }
        Assert.IsTrue(await ReadPgFlagAsync(source, "SELECT pg_reload_conf()", token));
        while (!await ReadPgFlagAsync(source, """
            SELECT current_setting('synchronous_commit') = 'remote_apply' AND EXISTS (
                SELECT 1 FROM pg_stat_replication WHERE application_name = 'receipt_standby'
                AND state = 'streaming' AND sync_state = 'sync')
            """, token))
            await Task.Delay(150, token);

        // 把只读备库排在前面。整个过程中复用原应用连接池、服务作用域和主机列表。
        var connection = $"Host={second},{first};Username=postgres;Password={password};Database=postgres;"
            + "Target Session Attributes=read-write;Host Recheck Seconds=1;Timeout=4;Maximum Pool Size=4";
        await using var services = BuildServices(provider, connection);
        await using var scope = services.CreateAsyncScope();
        var state = await WriteBeforeRecoveryAsync(scope.ServiceProvider, token);
        var receipts = await ReadPackageReceiptsAsync(provider, source, token);
        Assert.AreEqual(2, receipts.Length);
        CollectionAssert.AreEqual(receipts, await ReadPackageReceiptsAsync(provider, replica, token));

        await primary.StopAsync(token);
        var queries = scope.ServiceProvider.GetRequiredService<HostTenantPackageQueryService>();
        await Assert.ThrowsAsync<NpgsqlException>(() => queries.GetByIdAsync(state.Original.Id, token));
        // 使用独立连接池排除旧主库残留连接断开造成的假阳性。
        await using (var fresh = new NpgsqlConnection(connection + ";Application Name=receipt-no-writer"))
            await Assert.ThrowsAsync<NpgsqlException>(() => fresh.OpenAsync(token));
        Assert.IsTrue(await ReadPgFlagAsync(replica, "SELECT pg_is_in_recovery()", token));
        Assert.IsTrue(await ReadPgFlagAsync(replica, "SELECT pg_promote(true, 30)", token));
        Assert.IsFalse(await ReadPgFlagAsync(replica, "SELECT pg_is_in_recovery()", token));
        // 只轮询读取，等待驱动重新探测主机角色。写命令只发一次。
        using var reconnect = CancellationTokenSource.CreateLinkedTokenSource(token);
        reconnect.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            try
            {
                Assert.AreEqual(state.Updated, (await queries.GetByIdAsync(state.Original.Id, reconnect.Token)).Value);
                break;
            }
            catch (NpgsqlException) { await Task.Delay(250, reconnect.Token); }
        }
        await MigratePackageDatabaseAsync(provider, connection, true, token);
        await VerifyRecoveredPackageAsync(scope.ServiceProvider, provider, replica, state, receipts, token);
    }

    /// <summary>Data Pump 恢复点以后的源库变更不能混入目标，旧回执必须仍能精确重放。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public async Task Oracle_package_receipts_survive_data_pump_restore()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = deadline.Token;
        const DatabaseProvider provider = DatabaseProvider.Oracle;
        await using var source = await AdditionalDatabaseFixture.StartAsync(provider, token);
        await MigratePackageDatabaseAsync(provider, source.ConnectionString, false, token);
        await using var original = BuildServices(provider, source.ConnectionString);
        await using var writer = original.CreateAsyncScope();
        var state = await WriteBeforeRecoveryAsync(writer.ServiceProvider, token);
        var receipts = await ReadPackageReceiptsAsync(provider, source.ConnectionString, token);
        Assert.AreEqual(2, receipts.Length);
        var restored = await DatabaseRecoveryBackup.RestoreAsync(provider, source, async () =>
        {
            var service = writer.ServiceProvider.GetRequiredService<HostTenantPackageManagementService>();
            var later = await service.UpdateAsync(state.Actor, state.Original.Id,
                new("source-only", null, 2, Guid.CreateVersion7()), token);
            Assert.AreEqual(3, later.Value?.Version);
        }, token);
        await MigratePackageDatabaseAsync(provider, restored, true, token);
        await using var target = BuildServices(provider, restored);
        await using var scope = target.CreateAsyncScope();
        await VerifyRecoveredPackageAsync(scope.ServiceProvider, provider, restored, state, receipts, token);
        var sourceRow = await writer.ServiceProvider.GetRequiredService<HostTenantPackageQueryService>()
            .GetByIdAsync(state.Original.Id, token);
        Assert.AreEqual("source-only", sourceRow.Value?.Name);
        Assert.AreEqual(3, (await ReadPackageReceiptsAsync(provider, source.ConnectionString, token)).Length);
    }

    private sealed record PackageRecoveryState(Guid Actor, CreateHostTenantPackageRequest Create,
        UpdateHostTenantPackageRequest Update, TenantPackageSummary Original, TenantPackageSummary Updated);

    private static async Task<PackageRecoveryState> WriteBeforeRecoveryAsync(IServiceProvider services, CancellationToken token)
    {
        var packages = services.GetRequiredService<HostTenantPackageManagementService>();
        var actor = Guid.CreateVersion7();
        var create = new CreateHostTenantPackageRequest("receipt-recovery", "初始套餐", null, Guid.CreateVersion7());
        var update = new UpdateHostTenantPackageRequest("恢复点", "提交完成", 1, Guid.CreateVersion7());
        var initial = (await packages.CreateAsync(actor, create, token)).Value;
        Assert.IsNotNull(initial);
        var updated = (await packages.UpdateAsync(actor, initial.Id, update, token)).Value;
        Assert.IsNotNull(updated);
        Assert.AreEqual(2, updated.Version);
        return new(actor, create, update, initial, updated);
    }

    private static async Task VerifyRecoveredPackageAsync(IServiceProvider services, DatabaseProvider provider,
        string connection, PackageRecoveryState state, string[] receipts, CancellationToken token)
    {
        var queries = services.GetRequiredService<HostTenantPackageQueryService>();
        var packages = services.GetRequiredService<HostTenantPackageManagementService>();
        var id = state.Original.Id;
        Assert.AreEqual(state.Updated, (await queries.GetByIdAsync(id, token)).Value);
        Assert.AreEqual(state.Original, (await packages.CreateAsync(state.Actor, state.Create, token)).Value);
        Assert.AreEqual(state.Updated, (await packages.UpdateAsync(state.Actor, id, state.Update, token)).Value);
        Assert.AreEqual(TenancyErrorCodes.PackageRequestConflict,
            (await packages.UpdateAsync(state.Actor, id, state.Update with { Name = "different" }, token)).Error?.Code);
        Assert.AreEqual(TenancyErrorCodes.PackageVersionConflict,
            (await packages.UpdateAsync(Guid.CreateVersion7(), id, state.Update, token)).Error?.Code);
        CollectionAssert.AreEqual(receipts, await ReadPackageReceiptsAsync(provider, connection, token));
        var next = new UpdateHostTenantPackageRequest("已恢复", null, 2, Guid.CreateVersion7());
        var newVersion = (await packages.UpdateAsync(state.Actor, id, next, token)).Value;
        Assert.AreEqual(state.Updated with { Name = next.Name, Description = null, Version = 3 }, newVersion);
        Assert.AreEqual(newVersion, (await queries.GetByIdAsync(id, token)).Value);
        Assert.AreEqual(3, (await ReadPackageReceiptsAsync(provider, connection, token)).Length);
    }

    private static async Task<string[]> ReadPackageReceiptsAsync(DatabaseProvider provider, string connection,
        CancellationToken token)
    {
        // 直接从指定节点读回物理回执，防止仅靠应用缓存或相同的版本号误判。
        await using var db = RelationalProvider.Create(provider, connection, nativeSql: true);
        await db.OpenAsync(token);
        await using var command = db.CreateCommand();
        command.CommandText = provider == DatabaseProvider.PostgreSql
            ? "SELECT id::text FROM fn_tenancy_package_receipt WHERE code='receipt-recovery' ORDER BY version"
            : "SELECT RAWTOHEX(Id) FROM fn_tenancy_package_receipt WHERE Code='receipt-recovery' ORDER BY Version";
        await using var reader = await command.ExecuteReaderAsync(token);
        var values = new List<string>();
        while (await reader.ReadAsync(token)) values.Add(reader.GetString(0));
        return values.ToArray();
    }

    private static async Task<bool> ReadPgFlagAsync(string connection, string sql, CancellationToken token)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(token);
        await using var command = new NpgsqlCommand(sql, db);
        var flag = await command.ExecuteScalarAsync(token);
        Assert.IsInstanceOfType<bool>(flag);
        return (bool)flag;
    }

    private static async Task MigratePackageDatabaseAsync(DatabaseProvider provider, string connection,
        bool recovered, CancellationToken token)
    {
        var options = new DatabaseOptions { Provider = provider, ConnectionString = connection };
        var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance);
        var result = await runner.MigrateAsync(token);
        if (recovered) Assert.AreEqual(0, result.ExecutedScriptCount);
        else Assert.IsTrue(result.ExecutedScriptCount > 0);
    }
}
