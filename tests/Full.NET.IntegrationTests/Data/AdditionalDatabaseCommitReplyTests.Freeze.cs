using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Full.NET.Modules.Tenancy.Contracts;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    /// <summary>冻结原容器内的 PostgreSQL 和 Patroni，保留待决提交，接管后由容器外部终止旧写端。</summary>
    private static async Task FenceFrozenPrimaryAsync(IContainer original, string primary, Guid packageId,
        Func<CancellationToken, Task> verifyTakeover, CancellationToken token)
    {
        using var docker = TestcontainersSettings.OS.DockerEndpointAuthConfig.GetDockerClientBuilder().Build();
        // 超时长于选主观察窗口，防止把客户端超时误判为旧进程已被隔离。
        await using var session = new NpgsqlConnection(primary + ";Command Timeout=150");
        await session.OpenAsync(token);
        await using var transaction = await session.BeginTransactionAsync(token);
        await using var change = new NpgsqlCommand("""
            UPDATE fn_tenancy_tenant_package SET name = 'pending-freeze'
            WHERE id = $1 AND version = 2
            """, session, transaction);
        change.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = packageId });
        Assert.AreEqual(1, await change.ExecuteNonQueryAsync(token));

        var id = original.Id;
        Task commit;
        try
        {
            await docker.Containers.PauseContainerAsync(id, token);
            var frozen = (await docker.Containers.InspectContainerAsync(id, token)).State;
            Assert.IsNotNull(frozen);
            Assert.IsTrue(frozen.Running && frozen.Paused);
            commit = transaction.CommitAsync(token);
            await verifyTakeover(token);
            var elected = (await docker.Containers.InspectContainerAsync(id, token)).State;
            Assert.IsNotNull(elected);
            Assert.IsTrue(elected.Running && elected.Paused);
            Assert.AreEqual(frozen.Pid, elected.Pid);
            Assert.IsFalse(commit.IsCompleted, "旧会话应在接管期间保持待决。");
        }
        finally
        {
            // 不直接解冻带有待执行 COMMIT 的旧写端。即使用例失败也要清除暂停状态。
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await original.StopAsync(cleanup.Token);
        }

        Assert.AreEqual(137L, await original.GetExitCodeAsync(token));
        var stopped = (await docker.Containers.InspectContainerAsync(id, token)).State;
        Assert.IsNotNull(stopped);
        Assert.IsFalse(stopped.Running || stopped.Paused);
        await Assert.ThrowsAsync<NpgsqlException>(() => commit.WaitAsync(TimeSpan.FromSeconds(10), token));
    }

    private static async Task AssertRecoveredPackageRowAsync(string connection, TenantPackageSummary expected,
        CancellationToken token)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(token);
        await using var query = new NpgsqlCommand("""
            SELECT name = $2 AND version = $3 FROM fn_tenancy_tenant_package WHERE id = $1
            """, db);
        query.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = expected.Id });
        query.Parameters.Add(new NpgsqlParameter<string> { TypedValue = expected.Name });
        query.Parameters.Add(new NpgsqlParameter<int> { TypedValue = expected.Version });
        Assert.IsTrue(await query.ExecuteScalarAsync(token) is true);
    }
}
