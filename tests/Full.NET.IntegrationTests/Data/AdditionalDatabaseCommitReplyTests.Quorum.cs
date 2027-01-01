using System.Diagnostics;
using DotNet.Testcontainers.Containers;
using Full.NET.Modules.Tenancy.Features.ManageHostTenantPackages;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    /// <summary>探测当前成员能否完成需要多数派的健康检查，不能只看客户端端口。</summary>
    private static async Task<bool> IsEtcdHealthyAsync(IContainer node, CancellationToken token) =>
        (await node.ExecAsync(["timeout", "5", "wget", "-q", "-O", "/dev/null",
            "http://127.0.0.1:2379/health"], token)).ExitCode == 0;

    /// <summary>保留一个运行中的 etcd 成员，检验租期届满后存量写事务、新命令和新连接都无法继续写入。</summary>
    private static async Task VerifyEtcdWriteProtectionAsync(IContainer[] members, IContainer survivor,
        IContainer returning, string primary, string connection, IServiceProvider app, PackageRecoveryState state,
        CancellationToken token)
    {
        // 创建真实的未提交修改。恢复后共用的业务断言会核对原版本、原名称和两条物理回执。
        await using var session = new NpgsqlConnection(primary);
        await session.OpenAsync(token);
        await using var transaction = await session.BeginTransactionAsync(token);
        await using var change = new NpgsqlCommand("""
            UPDATE fn_tenancy_tenant_package SET name = 'uncommitted-quorum'
            WHERE id = $1 AND version = 2
            """, session, transaction);
        change.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = state.Original.Id });
        Assert.AreEqual(1, await change.ExecuteNonQueryAsync(token));

        await returning.StopAsync(token);
        Assert.AreEqual(137L, await returning.GetExitCodeAsync(token));
        await AwaitPostgreSqlAsync("etcd 少数派无法通过健康检查", async ct => !await IsEtcdHealthyAsync(survivor, ct), token);
        // 仍能读取本机版本，排除所有协调进程都退出或探针本身不可用。
        var version = await survivor.ExecAsync(["wget", "-q", "-T", "3", "-O", "-",
            "http://127.0.0.1:2379/version"], token);
        Assert.AreEqual(0L, version.ExitCode);
        StringAssert.Contains(version.Stdout, "etcdserver");

        async Task<bool> AllFencedAsync(CancellationToken ct) =>
            (await Task.WhenAll(members.Select(node => IsPostgreSqlFencedAsync(node, ct)))).All(fenced => fenced);

        await AwaitPostgreSqlAsync("三节点全部停写", AllFencedAsync, token);
        await Assert.ThrowsAsync<NpgsqlException>(() => change.ExecuteNonQueryAsync(token));

        // 覆盖 patroni.yml 的 20 秒租期和至少一次额外的 2 秒选主循环，防止只采到切换间隙。
        var observation = Stopwatch.StartNew();
        do
        {
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            Assert.IsTrue(await AllFencedAsync(token), "失去多数派后出现可写节点或无法证实停写。");
        } while (observation.Elapsed < TimeSpan.FromSeconds(22));

        var packages = app.GetRequiredService<HostTenantPackageManagementService>();
        await Assert.ThrowsAsync<NpgsqlException>(() => packages.UpdateAsync(state.Actor, state.Original.Id,
            new("blocked-quorum", null, 2, Guid.CreateVersion7()), token));
        await using var fresh = new NpgsqlConnection(connection + ";Application Name=receipt-no-quorum");
        await Assert.ThrowsAsync<NpgsqlException>(() => fresh.OpenAsync(token));
        Assert.IsFalse(await IsEtcdHealthyAsync(survivor, token));
        Assert.IsTrue(await AllFencedAsync(token));

        // 只恢复第二个成员，第三个节点继续离线，直到应用确认版本 3 提交并复制。
        await returning.StartAsync(token);
        await AwaitPostgreSqlAsync("etcd 重新形成多数派", async ct => await IsEtcdHealthyAsync(survivor, ct)
            && await IsEtcdHealthyAsync(returning, ct), token);
    }
}
