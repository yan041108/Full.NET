using System.Net;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Full.NET.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    // 同一宿主机模拟三个可用区。只启动 observer，避免预置 SLIM 单节点数据和 SSH 服务。
    private const string StartObserver = """
        cd /root/demo
        export LD_LIBRARY_PATH=/root/demo/lib
        mkdir -p store/{clog,slog,sstable} etc
        until test -f /tmp/rs; do sleep 0.2; done
        exec bin/observer -N -i eth0 -p 2881 -P 2882 -n fullnet -c 27 -z "$ZONE" \
          -d /root/demo/store -r "$(cat /tmp/rs)" -l WARN \
          -o production_mode=false,cpu_count=4,memory_limit=6G,__min_full_resource_pool_memory=1073741824,system_memory=1G,datafile_size=2G,log_disk_size=10G,enable_syslog_wf=false,enable_syslog_recycle=true,max_syslog_file_count=3
        """;

    /// <summary>停掉实际 Outbox 主副本，验证跨区选主后租约仍然有效，且到期后只有一个接管者。</summary>
    [TestMethod]
    public async Task OceanBase_outbox_recovers_after_table_leader_stop()
    {
        await WithOceanBaseClusterAsync(VerifyOutboxLeaderStopAsync);
    }

    private static async Task WithOceanBaseClusterAsync(
        Func<MySqlConnectionStringBuilder, IContainer[], string[], CancellationToken, Task> verify)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var token = deadline.Token;
        await using var network = new NetworkBuilder().Build();
        await network.CreateAsync(token);
        var password = Guid.NewGuid().ToString("N");
        IContainer Node(string zone) => new ContainerBuilder("quay.io/oceanbase/oceanbase-ce@sha256:31086a6900c21c479c2bcd942b6a28c53b17a51f4e9b9eb8eafcc596adfcd2e3")
            .WithNetwork(network).WithEnvironment("ZONE", zone)
            .WithEnvironment("FN_TENANT_PASSWORD", password)
            .WithEntrypoint("/bin/bash", "-ec").WithCommand(StartObserver.ReplaceLineEndings("\n"))
            .WithPortBinding(2881, true)
            .WithCreateParameterModifier(p =>
            {
                var limits = p.HostConfig!;
                limits.PortBindings["2881/tcp"][0].HostIP = "127.0.0.1";
                limits.Memory = limits.MemorySwap = 7L << 30;
                limits.NanoCPUs = 4_000_000_000;
            }).Build();
        await using var first = Node("z1");
        await using var second = Node("z2");
        await using var third = Node("z3");
        IContainer[] nodes = [first, second, third];
        await Task.WhenAll(nodes.Select(node => node.StartAsync(token)));
        var addresses = await Task.WhenAll(nodes.Select(async node =>
        {
            var result = await node.ExecAsync(["hostname", "-i"], token);
            return IPAddress.Parse(result.Stdout.Trim()).ToString();
        }));
        Assert.AreEqual(3, addresses.Distinct().Count());
        var roots = string.Join(";", addresses.Select(ip => $"{ip}:2882:2881"));
        await Task.WhenAll(nodes.Select(async node =>
        {
            var ready = await node.ExecAsync(["bash", "-ec", """
                echo "$1" > /tmp/rs.tmp
                mv /tmp/rs.tmp /tmp/rs
                until obclient -h127.0.0.1 -P2881 -uroot@sys -A -e 'SELECT 1' >/dev/null 2>&1; do sleep 1; done
                """.ReplaceLineEndings("\n"), "observer", roots], token);
            Assert.AreEqual(0L, ready.ExitCode);
        }));

        // 地址仅来自本次容器，并已解析为 IP。非事务建群指令只能发送一次。
        var zones = string.Join(",", addresses.Select((ip, i) => $"ZONE 'z{i + 1}' SERVER '{ip}:2882'"));
        var setup = await first.ExecAsync(["obclient", "-h127.0.0.1", "-P2881", "-uroot@sys", "-A", "-e", $"""
            ALTER SYSTEM BOOTSTRAP {zones};
            CREATE RESOURCE UNIT fn_unit MAX_CPU=2, MEMORY_SIZE='2G', LOG_DISK_SIZE='3G';
            CREATE RESOURCE POOL fn_pool UNIT='fn_unit', UNIT_NUM=1, ZONE_LIST=('z1','z2','z3');
            """], token);
        Assert.AreEqual(0L, setup.ExitCode, setup.Stderr);
        // 建池后检查三个区的资源单元和系统日志流同步状态。租户未创建时不计入已分配内存。
        using var allocation = CancellationTokenSource.CreateLinkedTokenSource(token);
        allocation.CancelAfter(TimeSpan.FromMinutes(2));
        // 4.3.5.6 冷启动时即使系统流已同步，立即建租户仍可能返回 4672。保留预热时间，再核对实时状态。
        await Task.Delay(TimeSpan.FromMinutes(1), allocation.Token);
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), allocation.Token);
            var status = await first.ExecAsync(["obclient", "-h127.0.0.1", "-P2881", "-uroot@sys", "-AN", "-e", """
                SELECT COUNT(DISTINCT u.ZONE) FROM oceanbase.DBA_OB_UNITS u
                JOIN oceanbase.DBA_OB_RESOURCE_POOLS p ON u.RESOURCE_POOL_ID=p.RESOURCE_POOL_ID
                JOIN oceanbase.GV$OB_LOG_STAT s ON u.SVR_IP=s.SVR_IP AND u.SVR_PORT=s.SVR_PORT
                WHERE p.NAME='fn_pool' AND u.STATUS='ACTIVE' AND s.TENANT_ID=1 AND s.LS_ID=1 AND s.IN_SYNC='YES'
                """], allocation.Token);
            Assert.AreEqual(0L, status.ExitCode, status.Stderr);
            if (status.Stdout.Trim() == "3") break;
        }
        var tenant = await first.ExecAsync(["obclient", "-h127.0.0.1", "-P2881", "-uroot@sys", "-A", "-e", """
            CREATE TENANT test REPLICA_NUM=3, PRIMARY_ZONE='z1;z2;z3', LOCALITY='F@z1,F@z2,F@z3',
                RESOURCE_POOL_LIST=('fn_pool') SET ob_compatibility_mode='mysql';
            """], token);
        Assert.AreEqual(0L, tenant.ExitCode, tenant.Stderr);
        // 先通过容器内回环连接设置随机密码，再允许本机端口映射经 Docker 网关访问该测试租户。
        var access = await first.ExecAsync(["bash", "-ec", """
            while read -r iface destination gateway rest; do
              if [[ "$destination" == "00000000" ]]; then
                printf -v ip '%d.%d.%d.%d' "0x${gateway:6:2}" "0x${gateway:4:2}" "0x${gateway:2:2}" "0x${gateway:0:2}"
                break
              fi
            done < /proc/net/route
            test -n "$ip"
            obclient -h127.0.0.1 -P2881 -uroot@test -A -e "ALTER USER root IDENTIFIED BY '$FN_TENANT_PASSWORD'; SET GLOBAL ob_tcp_invited_nodes='127.0.0.1,$ip';"
            """.ReplaceLineEndings("\n")], token);
        Assert.AreEqual(0L, access.ExitCode);
        var admin = new MySqlConnectionStringBuilder
        {
            Server = first.Hostname, Port = first.GetMappedPublicPort(2881), UserID = "root@test",
            Password = password, SslMode = MySqlSslMode.None, Pooling = false, DefaultCommandTimeout = 60,
        };
        await verify(admin, nodes, addresses, token);
    }

    private static async Task VerifyOutboxLeaderStopAsync(
        MySqlConnectionStringBuilder admin, IContainer[] nodes, string[] addresses, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("fullnet-ob-cluster-");
        try
        {
            var worker = new MySqlConnectionStringBuilder(admin.ConnectionString);
            await PrepareClusterOutboxAsync(worker, root.FullName, true, token);
            var leader = await ReadTableLeaderAsync(admin, addresses, "fullnet_cluster", "fn_outbox_message", token);
            Assert.IsTrue(leader >= 0);
            var peers = Enumerable.Range(0, 3).Where(i => i != leader).ToArray();
            ServiceProvider Services(int index)
            {
                worker.Port = nodes[index].GetMappedPublicPort(2881);
                return OutboxServices(worker, true, root.FullName);
            }
            await using var owner = Services(leader);
            await using var left = Services(peers[0]);
            await using var right = Services(peers[1]);
            await using var initial = owner.CreateAsyncScope();
            await using var a = left.CreateAsyncScope();
            await using var b = right.CreateAsyncScope();
            var storeA = HostStore(a.ServiceProvider);
            var storeB = HostStore(b.ServiceProvider);
            var lease = TimeSpan.FromSeconds(60);
            var old = (await HostStore(initial.ServiceProvider).AcquireAsync(1, lease, token)).Single();
            Assert.AreEqual(1, old.Attempts);
            Assert.AreEqual(leader, await ReadTableLeaderAsync(admin, addresses, "fullnet_cluster", "fn_outbox_message", token));
            await nodes[leader].StopAsync(token);
            admin.Port = nodes[peers[0]].GetMappedPublicPort(2881);
            await WaitForNewLeaderAsync(admin, nodes, addresses, peers, "fullnet_cluster", "fn_outbox_message", token);
            Assert.AreEqual(0, (await storeA.AcquireAsync(1, lease, token)).Count);
            Assert.AreEqual(0, (await storeB.AcquireAsync(1, lease, token)).Count);

            // 等待数据库时间自然到期，再由两个存活节点同时竞争，不能通过改账强制重领。
            await using var observer = new MySqlConnection(admin.ConnectionString);
            await observer.OpenAsync(token);
            await using var check = observer.CreateCommand();
            check.CommandText = """
                SELECT LockedUntilUtc <= UTC_TIMESTAMP(6) FROM fullnet_cluster.fn_outbox_message
                WHERE MessageType='test.node.stop' AND Attempts=1 AND ProcessedAtUtc IS NULL
                """;
            using var expiry = CancellationTokenSource.CreateLinkedTokenSource(token);
            expiry.CancelAfter(TimeSpan.FromSeconds(80));
            while (Convert.ToInt32(await check.ExecuteScalarAsync(expiry.Token), System.Globalization.CultureInfo.InvariantCulture) == 0)
                await Task.Delay(TimeSpan.FromSeconds(1), expiry.Token);
            var batches = await Task.WhenAll(storeA.AcquireAsync(1, lease, token), storeB.AcquireAsync(1, lease, token));
            var current = batches.SelectMany(batch => batch).Single();
            Assert.AreEqual(old.Id, current.Id);
            Assert.AreEqual(2, current.Attempts);
            Assert.AreNotEqual(old.LockId, current.LockId);
            await Assert.ThrowsExactlyAsync<OutboxLeaseLostException>(() => storeA.RenewLeaseAsync([old.Id], old.LockId, lease, token));
            await Assert.ThrowsExactlyAsync<OutboxConcurrencyException>(() => storeB.MarkProcessedAsync(old.Id, old.LockId, token));
            await storeA.MarkProcessedAsync(current.Id, current.LockId, token);
            Assert.AreEqual(0, (await storeB.AcquireAsync(1, lease, token)).Count);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task WaitForNewLeaderAsync(MySqlConnectionStringBuilder admin, IContainer[] nodes,
        string[] addresses, int[] peers, string database, string table, CancellationToken token)
    {
        using var election = CancellationTokenSource.CreateLinkedTokenSource(token);
        election.CancelAfter(TimeSpan.FromSeconds(40));
        // 切主期间可能出现握手超时或 RPC 失败。只轮询只读探针，两个节点须连续两次报告同一新主。
        var otherAdmin = new MySqlConnectionStringBuilder(admin.ConnectionString)
        {
            Port = nodes[peers[1]].GetMappedPublicPort(2881),
        };
        var previous = -1;
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), election.Token);
            try
            {
                var elected = await ReadTableLeaderAsync(admin, addresses, database, table, election.Token);
                if (peers.Contains(elected) && elected == await ReadTableLeaderAsync(otherAdmin, addresses, database, table, election.Token))
                {
                    if (previous == elected) break;
                    previous = elected;
                }
                else previous = -1;
            }
            catch (MySqlException error) when (!election.IsCancellationRequested && error.Number is not (1045 or 1142))
            {
                previous = -1;
                Console.WriteLine($"选主期间只读探针尚未就绪，错误码 {error.Number}。");
            }
        }
    }

    private static async Task<int> ReadTableLeaderAsync(MySqlConnectionStringBuilder settings, string[] addresses,
        string database, string table, CancellationToken token)
    {
        await using var connection = new MySqlConnection(settings.ConnectionString);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT SVR_IP, ROLE FROM oceanbase.DBA_OB_TABLE_LOCATIONS
            WHERE DATABASE_NAME=@Database AND TABLE_NAME=@Table AND REPLICA_TYPE='FULL'
            """;
        command.Parameters.AddWithValue("@Database", database);
        command.Parameters.AddWithValue("@Table", table);
        await using var reader = await command.ExecuteReaderAsync(token);
        var replicas = new HashSet<string>(StringComparer.Ordinal);
        var leader = -1;
        while (await reader.ReadAsync(token))
        {
            var ip = reader.GetString(0);
            Assert.IsTrue(replicas.Add(ip));
            if (reader.GetString(1) != "LEADER") continue;
            Assert.AreEqual(-1, leader);
            leader = Array.IndexOf(addresses, ip);
        }
        Assert.IsTrue(replicas.SetEquals(addresses));
        return leader;
    }
}
