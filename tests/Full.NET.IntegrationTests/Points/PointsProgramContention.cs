using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Points.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Points;

/// <summary>固定用户、资金和请求数，只改变账户是否共享同一个计划，定位跨账户写竞争。</summary>
internal static class PointsProgramContention
{
    private sealed record Participant(Access Owner, Guid Program);

    // 透传真实执行器和作用域事务，只记录未命中的语句名，不捕获参数或用户标识。
    private sealed class Probe(ICommandExecutor inner) : ICommandExecutor
    {
        internal string? Miss { get; private set; }

        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            var rows = await inner.ExecuteAsync(statement, parameters, cancellationToken);
            if (rows != 1) Miss = statement.Name;
            return rows;
        }
    }

    internal static async Task VerifyAsync(IServiceProvider host, DatabaseProvider provider, PointsService ledger,
        Access maker, Access checker, CancellationToken token)
    {
        var users = Enumerable.Range(0, 16).Select(_ => Guid.CreateVersion7()).ToArray();
        foreach (var shared in new[] { true, false })
        {
            var actors = new List<Participant>();
            var program = Guid.Empty;
            for (var i = 0; i < users.Length; i++)
            {
                var product = shared ? "shared-plan" : $"own-plan-{i}";
                var author = maker with { Product = product };
                var approver = checker with { Product = product };
                if (!shared || i == 0)
                {
                    program = (await ledger.OpenAsync(author, new(Guid.CreateVersion7(), "16000", 1), token)).Value!.Id;
                    Assert.IsTrue((await ledger.ChangeAsync(approver, program, 1, "Active", token)).IsSuccess);
                }
                var key = Guid.CreateVersion7();
                var grant = (await ledger.GrantAsync(author, program, new(key, users[i], "1000", "checkout"), token)).Value!;
                Assert.IsTrue((await ledger.ReviewAsync(approver, program, grant.Id,
                    new(key, users[i], "1000", null, true), false, token)).IsSuccess);
                actors.Add(new(author with { Actor = users[i] }, program));
            }
            foreach (var count in new[] { 4, 16 })
                await RaceAsync(host, provider, ledger, maker, actors.Take(count).ToArray(), shared, token);
        }
    }

    private static async Task RaceAsync(IServiceProvider host, DatabaseProvider provider, PointsService ledger,
        Access maker, Participant[] actors, bool shared, CancellationToken token)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = actors.Select(async actor =>
        {
            await using var scope = host.CreateAsyncScope();
            var services = scope.ServiceProvider;
            ICurrentTenantContextWriter writer = services.GetRequiredService<CurrentTenantAccessor>();
            writer.SetTenant(new(actor.Owner.TenantId, "test", "test"));
            var probe = new Probe(services.GetRequiredService<ICommandExecutor>());
            var store = ActivatorUtilities.CreateInstance<PointsStore>(services, probe);
            var service = ActivatorUtilities.CreateInstance<PointsService>(services, store);
            var request = new Redemption(actor.Program, Guid.CreateVersion7(), 700);
            await gate.Task.WaitAsync(token);
            var result = await service.FreezeAsync(actor.Owner, request, token);
            return (actor, request, result, probe.Miss);
        }).ToArray();
        gate.SetResult();
        var attempts = await Task.WhenAll(tasks);
        Assert.IsTrue(attempts.Any(x => x.result.IsSuccess));
        var conflicts = attempts.Count(x => !x.result.IsSuccess);
        var planMisses = attempts.Count(x => x.Miss == PointsSql.SaveProgram.Name);
        var accountMisses = attempts.Count(x => x.Miss == PointsSql.SaveAccount.Name);
        Console.WriteLine($"WALLET {provider} shared={shared} accounts={actors.Length} conflicts={conflicts} program={planMisses} account={accountMisses}");
        if (!shared) Assert.AreEqual(0, conflicts);
        Assert.AreEqual(0, accountMisses);
        Assert.AreEqual(conflicts, planMisses);

        foreach (var (actor, request, result, miss) in attempts)
        {
            if (!result.IsSuccess)
            {
                Assert.AreEqual("points.operation.conflict", result.Error?.Code);
                Assert.AreEqual(PointsSql.SaveProgram.Name, miss);
                Assert.IsFalse((await ledger.RedemptionAsync(actor.Owner, request.OrderId, token)).IsSuccess);
            }
            // 重投之前独立核查每个账户，不能让后续补偿掩盖先前的部分提交。
            var wallet = (await ledger.WalletAsync(actor.Owner, actor.Program, token)).Value!;
            Assert.AreEqual(result.IsSuccess ? "300" : "1000", wallet.Available);
            Assert.AreEqual(result.IsSuccess ? "700" : "0", wallet.Frozen);
            var receipt = (await ledger.FreezeAsync(actor.Owner, request, token)).Value!;
            Assert.AreEqual("Frozen", receipt.Status);
            if (result.IsSuccess) Assert.AreEqual(result.Value, receipt);
            Assert.AreEqual(receipt, (await ledger.RedemptionAsync(actor.Owner, request.OrderId, token)).Value);
            var proof = Guid.CreateVersion7();
            var released = await ledger.SettleAsync(actor.Owner, request, RedemptionDecision.Release, proof, token);
            Assert.AreEqual("Released", released.Value?.Status);
            wallet = (await ledger.WalletAsync(actor.Owner, actor.Program, token)).Value!;
            Assert.AreEqual("1000", wallet.Available);
            Assert.AreEqual("0", wallet.Frozen);
            var check = (await ledger.CheckAsync(maker with { Product = actor.Owner.Product }, actor.Program,
                actor.Owner.Actor, token)).Value!;
            Assert.IsTrue(check.Balanced && check.BudgetBalanced);
        }
    }
}
