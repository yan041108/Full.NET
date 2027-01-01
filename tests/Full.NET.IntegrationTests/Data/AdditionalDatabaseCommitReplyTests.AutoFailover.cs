using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Tenancy.Features.ManageHostTenantPackages;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    private enum PostgreSqlFault { StopPrimary, FreezePrimary, DisconnectPrimary, LoseEtcdQuorum }

    /// <summary>由 Patroni 自主选主。旧主库退出后不发提升命令、不改应用配置，也不重试业务写入。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public Task PostgreSql_package_receipts_survive_automatic_failover_and_rejoin() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.StopPrimary);

    /// <summary>主库容器冻结期间由同步备库接管，旧进程被外部隔离后再恢复应用写入。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public Task PostgreSql_frozen_primary_is_fenced_before_writes_resume() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.FreezePrimary);

    /// <summary>只隔离原主库与 etcd，保留应用、复制及管理通道，核实旧主先停写、新主再接管。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public Task PostgreSql_primary_losing_etcd_is_fenced_before_failover() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.DisconnectPrimary);

    /// <summary>三个 etcd 成员逐个停机和恢复，验证少数派不能维持旧写事务或选出新写端。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public Task PostgreSql_losing_etcd_quorum_fences_writes_until_majority_returns() =>
        RunPostgreSqlFailoverAsync(PostgreSqlFault.LoseEtcdQuorum);

    private enum HostScenario { ServicesOnly, InProcess, SeparateProcesses, NativeWorker, NativeProcesses }

    private static async Task RunPostgreSqlFailoverAsync(PostgreSqlFault fault,
        HostScenario scenario = HostScenario.ServicesOnly)
    {
        var partition = fault == PostgreSqlFault.DisconnectPrimary;
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = deadline.Token;
        const DatabaseProvider provider = DatabaseProvider.PostgreSql;
        var password = "Fn" + Guid.NewGuid().ToString("N");
        var replicationPassword = "Fn" + Guid.NewGuid().ToString("N");
        var supplied = Environment.GetEnvironmentVariable("FULLNET_TEST_POSTGRES_HA_IMAGE");
        var imageName = supplied ?? $"fullnet-pg-ha-test:{Guid.NewGuid():N}";
        await using var image = supplied is null ? new ImageFromDockerfileBuilder()
            .WithDockerfileDirectory(Path.Combine(FullNetApiFactory.FindRepositoryRoot(),
                "tests", "Full.NET.IntegrationTests", "Data", "PostgreSqlHa"))
            .WithName(imageName).Build() : null;
        if (image is not null) await image.CreateAsync(token);
        await using var network = new NetworkBuilder().Build();
        await network.CreateAsync(token);
        await using var coordination = partition ? new NetworkBuilder().Build() : null;
        if (coordination is not null) await coordination.CreateAsync(token);
        using var docker = partition
            ? TestcontainersSettings.OS.DockerEndpointAuthConfig.GetDockerClientBuilder().Build() : null;

        // 协调服务仅在本轮网络内可达，测试镜像的 STOPSIGNAL 为 SIGKILL。
        IContainer Coordinator(string name) => new ContainerBuilder(imageName)
            .WithNetwork(coordination ?? network).WithNetworkAliases(name)
            .WithEntrypoint("etcd").WithCommand("--name", name, "--data-dir", "/tmp/etcd",
                "--listen-client-urls", "http://0.0.0.0:2379", "--advertise-client-urls", $"http://{name}:2379",
                "--listen-peer-urls", "http://0.0.0.0:2380", "--initial-advertise-peer-urls", $"http://{name}:2380",
                "--initial-cluster", "dcs1=http://dcs1:2380,dcs2=http://dcs2:2380,dcs3=http://dcs3:2380")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(2379))
            .Build();
        IContainer Member(string name) => new ContainerBuilder(imageName)
            .WithNetwork(network).WithNetworkAliases(name).WithPortBinding(5432, true)
            .WithEnvironment("PATRONI_NAME", name)
            .WithEnvironment("PATRONI_RESTAPI_CONNECT_ADDRESS", $"{name}:8008")
            .WithEnvironment("PATRONI_POSTGRESQL_CONNECT_ADDRESS", $"{name}:5432")
            .WithEnvironment("PATRONI_SUPERUSER_PASSWORD", password)
            .WithEnvironment("PATRONI_REPLICATION_PASSWORD", replicationPassword)
            .WithEntrypoint("sh", "-ec").WithCommand(
                "until wget -q -T 2 -O /dev/null http://dcs1:2379/health; do sleep 1; done; "
                + "exec /opt/patroni/bin/patroni /etc/patroni.yml")
            .Build();

        // 单独挂接低优先级的协调网卡，断开时不改变 SQL 端口的默认路由或复制节点的 DNS 别名。
        Task AttachAsync(IContainer node) => coordination is null ? Task.CompletedTask :
            docker!.Networks.ConnectNetworkAsync(coordination.Name, new()
            {
                Container = node.Id,
                EndpointConfig = new() { GwPriority = -1 }
            }, token);
        async Task StartMemberAsync(IContainer node)
        {
            await node.StartAsync(token);
            await AttachAsync(node);
        }

        await using var dcs1 = Coordinator("dcs1");
        await using var dcs2 = Coordinator("dcs2");
        await using var dcs3 = Coordinator("dcs3");
        await Task.WhenAll(dcs1.StartAsync(token), dcs2.StartAsync(token), dcs3.StartAsync(token));
        await using var original = Member("pg1");
        await using var second = Member("pg2");
        await using var third = Member("pg3");
        const string writable = "SELECT NOT pg_is_in_recovery() AND NOT current_setting('transaction_read_only')::boolean";
        const string streaming = """
            SELECT pg_is_in_recovery() AND current_setting('transaction_read_only')::boolean
                AND EXISTS (SELECT 1 FROM pg_stat_wal_receiver WHERE status='streaming')
            """;
        const string synchronous = """
            SELECT current_setting('synchronous_commit') = 'remote_apply' AND EXISTS (
                SELECT 1 FROM pg_stat_replication WHERE state='streaming' AND sync_state='sync')
            """;
        string Endpoint(IContainer node) => $"{node.Hostname}:{node.GetMappedPublicPort(5432)}";
        var login = $"Username=postgres;Password={password};Database=postgres;Timeout=3";
        string Direct(IContainer node) => $"Host={node.Hostname};Port={node.GetMappedPublicPort(5432)};{login};Pooling=false";
        Task<bool> Check(IContainer node, string sql, CancellationToken ct) => ReadPgFlagAsync(Direct(node), sql, ct);
        async Task<bool> ReplicatedAsync(IContainer[] nodes, string[] expected, CancellationToken ct)
        {
            foreach (var node in nodes)
            {
                var actual = await ReadPackageReceiptsAsync(provider, Direct(node), ct);
                if (!expected.SequenceEqual(actual)) return false;
            }
            return true;
        }

        await StartMemberAsync(original);
        await AwaitPostgreSqlAsync("初始主库", ct => Check(original, writable, ct), token);
        await Task.WhenAll(StartMemberAsync(second), StartMemberAsync(third));
        await AwaitPostgreSqlAsync("初始同步复制", async ct => await Check(original, synchronous, ct)
            && await Check(second, streaming, ct) && await Check(third, streaming, ct), token);
        var connection = $"Host={Endpoint(original)},{Endpoint(second)},{Endpoint(third)};{login};"
            + "Target Session Attributes=read-write;Host Recheck Seconds=1;Maximum Pool Size=4";
        var networkConnection = $"Host=pg1,pg2,pg3;{login};"
            + "Target Session Attributes=read-write;Host Recheck Seconds=1;Maximum Pool Size=4";
        await using var hosts = scenario == HostScenario.ServicesOnly ? null
            : new PostgreSqlHosts(connection, Direct(original), scenario, network, networkConnection);
        if (hosts is null) await MigratePackageDatabaseAsync(provider, connection, false, token);
        else await hosts.StartAsync(token);
        await using var services = BuildServices(provider, connection);
        await using var scope = services.CreateAsyncScope();
        var app = scope.ServiceProvider;
        if (fault == PostgreSqlFault.LoseEtcdQuorum)
        {
            // 先只停一台。两台协调节点存活时仍须能正常创建和更新套餐。
            await dcs3.StopAsync(token);
            Assert.AreEqual(137L, await dcs3.GetExitCodeAsync(token));
            await AwaitPostgreSqlAsync("两成员多数派", ct => IsEtcdHealthyAsync(dcs1, ct), token);
        }
        var state = await WriteBeforeRecoveryAsync(app, token);
        var receipts = await ReadPackageReceiptsAsync(provider, Direct(original), token);
        Assert.AreEqual(2, receipts.Length);

        // PostgreSQL 先报告 sync，Patroni 随后才在协调服务中登记可接管的同步成员。
        // 仅确认 WAL 收到就停主，可能让严格同步集群在没有合格候选者时拒绝选主。
        IContainer? candidate = null;
        await AwaitPostgreSqlAsync("Patroni 登记同步候选者", async ct =>
        {
            var secondReady = await CanTakeOverAsync(second, ct);
            var thirdReady = await CanTakeOverAsync(third, ct);
            if (secondReady == thirdReady) return false;
            candidate = secondReady ? second : third;
            return await Check(original, synchronous, ct);
        }, token);
        Assert.IsNotNull(candidate);
        CollectionAssert.AreEqual(receipts, await ReadPackageReceiptsAsync(provider, Direct(candidate), token));

        if (fault == PostgreSqlFault.LoseEtcdQuorum)
        {
            await VerifyEtcdWriteProtectionAsync([original, second, third], dcs1, dcs2,
                Direct(original), connection, app, state, token);
        }
        else if (fault == PostgreSqlFault.FreezePrimary)
        {
            // 必须先观测到冻结期间的选主，避免把后续强制停机触发的切换当成冻结恢复。
            await FenceFrozenPrimaryAsync(original, Direct(original), state.Original.Id, async ct =>
            {
                await AwaitPostgreSqlAsync("冻结期间同步备库接管", async probe =>
                    await Check(candidate, writable, probe) && await Check(candidate, synchronous, probe), ct);
                CollectionAssert.AreEqual(receipts, await ReadPackageReceiptsAsync(provider, Direct(candidate), ct));
            }, token);
        }
        else if (coordination is not null)
        {
            Assert.IsFalse(await IsPostgreSqlFencedAsync(original, token));
            // 保留实际持有行锁的旧写会话，防止只检查新建连接而遗漏存量事务。
            await using var session = new NpgsqlConnection(Direct(original));
            await session.OpenAsync(token);
            await using var transaction = await session.BeginTransactionAsync(token);
            await using var rowLock = new NpgsqlCommand(
                "SELECT version = 2 FROM fn_tenancy_tenant_package WHERE id = $1 FOR UPDATE", session, transaction);
            rowLock.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = state.Original.Id });
            Assert.IsTrue(await rowLock.ExecuteScalarAsync(token) is true);
            await docker!.Networks.DisconnectNetworkAsync(coordination.Name, new() { Container = original.Id }, token);
            // 切断后原事务仍能访问 SQL，再从容器内部确认自行停写。客户端断线不能单独证明已隔离。
            Assert.IsTrue(await rowLock.ExecuteScalarAsync(token) is true);
            await AwaitPostgreSqlAsync("旧主库自行停写", ct => IsPostgreSqlFencedAsync(original, ct), token);
            Assert.IsTrue(await Check(second, "SELECT pg_is_in_recovery()", token));
            Assert.IsTrue(await Check(third, "SELECT pg_is_in_recovery()", token));
            await Assert.ThrowsAsync<NpgsqlException>(() => rowLock.ExecuteScalarAsync(token));
        }
        else
        {
            if (scenario is HostScenario.SeparateProcesses or HostScenario.NativeWorker or HostScenario.NativeProcesses)
                await hosts!.AssertTrafficBeforeStopAsync(token);
            await original.StopAsync(token);
            Assert.AreEqual(137L, await original.GetExitCodeAsync(token));
            if (hosts is not null) await hosts.AssertUnavailableAsync(token);
        }

        // 多数派恢复后，原主库也可能重新当选。其他故障只有已登记的同步备库可接管。
        IContainer[] eligible = fault == PostgreSqlFault.LoseEtcdQuorum
            ? [original, second, third] : [second, third];
        IContainer? leader = null;
        await AwaitPostgreSqlAsync("唯一主库及同步备库", async ct =>
        {
            IContainer? writer = null;
            foreach (var node in eligible)
            {
                if (await Check(node, writable, ct))
                {
                    Assert.IsNull(writer, "检测到多个可写节点。");
                    writer = node;
                }
                else if (!await Check(node, streaming, ct)) return false;
            }
            if (writer is null || !await Check(writer, synchronous, ct)) return false;
            leader = writer;
            return true;
        }, token);
        Assert.IsNotNull(leader);
        if (fault != PostgreSqlFault.LoseEtcdQuorum) Assert.AreSame(candidate, leader);
        var replicas = eligible.Where(node => node != leader).ToArray();
        Assert.IsTrue(await Check(leader, writable, token));
        await AwaitPostgreSqlAsync("新主库同步候选者", async ct =>
            (await Task.WhenAll(replicas.Select(node => CanTakeOverAsync(node, ct)))).Count(ready => ready) == 1, token);
        if (partition) Assert.IsTrue(await IsPostgreSqlFencedAsync(original, token));
        var queries = app.GetRequiredService<HostTenantPackageQueryService>();
        await AwaitPostgreSqlAsync("应用重新发现主库", async ct =>
        {
            Assert.AreEqual(state.Updated, (await queries.GetByIdAsync(state.Original.Id, ct)).Value);
            return true;
        }, token);
        await VerifyRecoveredPackageAsync(app, provider, Direct(leader), state, receipts, token);
        var after = await ReadPackageReceiptsAsync(provider, Direct(leader), token);
        await AwaitPostgreSqlAsync("备库复制版本 3", ct => ReplicatedAsync(replicas, after, ct), token);
        if (hosts is not null) await hosts.AssertRecoveredAsync(Direct(leader), token);

        // 复用原容器及数据目录。旧主库必须跟上离线期间的版本，再验证后续新写入也能复制。
        if (partition)
        {
            Assert.IsTrue(await IsPostgreSqlFencedAsync(original, token));
            await AttachAsync(original);
        }
        else if (fault is PostgreSqlFault.StopPrimary or PostgreSqlFault.FreezePrimary)
            await original.StartAsync(token);
        else
        {
            await dcs3.StartAsync(token);
            await AwaitPostgreSqlAsync("三个 etcd 成员全部恢复", async ct => await IsEtcdHealthyAsync(dcs1, ct)
                && await IsEtcdHealthyAsync(dcs2, ct) && await IsEtcdHealthyAsync(dcs3, ct), token);
        }
        if (fault != PostgreSqlFault.LoseEtcdQuorum)
        {
            await AwaitPostgreSqlAsync("旧主库追平", async ct => await Check(original, streaming, ct)
                && Enumerable.SequenceEqual(after, await ReadPackageReceiptsAsync(provider, Direct(original), ct)), token);
            replicas = [.. replicas, original];
        }
        Assert.IsTrue(await Check(leader, writable, token));
        foreach (var replica in replicas) Assert.IsTrue(await Check(replica, streaming, token));
        var updated = await app.GetRequiredService<HostTenantPackageManagementService>().UpdateAsync(
            state.Actor, state.Original.Id, new("重新加入后", null, 3, Guid.CreateVersion7()), token);
        Assert.AreEqual(4, updated.Value?.Version);
        var final = await ReadPackageReceiptsAsync(provider, Direct(leader), token);
        Assert.AreEqual(4, final.Length);
        Assert.AreEqual(2, replicas.Length);
        await AwaitPostgreSqlAsync("两台备库复制新回执", ct => ReplicatedAsync(replicas, final, ct), token);
        if (hosts is not null)
            foreach (var node in new[] { original, second, third })
                await hosts.AssertReplicatedAsync(Direct(node), token);
        if (fault == PostgreSqlFault.FreezePrimary)
        {
            // 同时检查业务行，避免只靠回执主键判断旧主库是否丢弃了冻结前的未提交改名。
            foreach (var node in new[] { original, second, third })
                await AssertRecoveredPackageRowAsync(Direct(node), updated.Value!, token);
        }
    }

    private static async Task<bool> CanTakeOverAsync(IContainer node, CancellationToken ct) =>
        (await node.ExecAsync(["wget", "-q", "-T", "2", "-O", "/dev/null",
            "http://127.0.0.1:8008/synchronous"], ct)).ExitCode == 0;

    /// <summary>直接检查原容器的 postmaster 和本地套接字，只有明确停机或只读恢复才算停写。</summary>
    private static async Task<bool> IsPostgreSqlFencedAsync(IContainer node, CancellationToken token)
    {
        var status = await node.ExecAsync(["pg_ctl", "status", "-D", "/var/lib/postgresql/data/pgdata"], token);
        if (status.ExitCode == 3) return true;
        Assert.AreEqual(0L, status.ExitCode);
        var sql = await node.ExecAsync(["psql", "-XAtq", "-U", "postgres", "-d", "postgres", "-c",
            "SELECT pg_is_in_recovery() AND current_setting('transaction_read_only')::boolean"], token);
        return sql.ExitCode == 0 && sql.Stdout.Trim() == "t";
    }

    /// <summary>只轮询观测操作，保留最后一次驱动异常和阶段，避免故障超时被误判为切换成功。</summary>
    private static async Task AwaitPostgreSqlAsync(string stage, Func<CancellationToken, Task<bool>> probe,
        CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(75));
        NpgsqlException? failure = null;
        try
        {
            while (true)
            {
                try
                {
                    if (await probe(timeout.Token)) return;
                    failure = null;
                }
                catch (NpgsqlException error) when (error.IsTransient) { failure = error; }
                await Task.Delay(500, timeout.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"等待 PostgreSQL {stage}超时。", failure);
        }
    }
}
