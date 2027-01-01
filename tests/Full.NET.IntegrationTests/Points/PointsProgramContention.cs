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
    private sealed class Probe(ICommandExecutor inner, Func<Task>? beforeClaim = null) : ICommandExecutor
    {
        internal string? Miss { get; private set; }

        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null,
            CancellationToken cancellationToken = default)
        {
            if (beforeClaim is not null && statement == RedemptionSql.ClaimFreeze) await beforeClaim();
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
            if (!shared)
            {
                await CheckTransitionAsync(host, ledger, checker, actors[0], false, token);
                await CheckTransitionAsync(host, ledger, checker, actors[1], true, token);
                await CheckBudgetAsync(host, ledger, maker, actors[2], token);
            }
        }
    }

    // 在原快照读出后让另一账户预占额度。本次冻结不得覆盖刚提交的预算或回退版本。
    private static async Task CheckBudgetAsync(IServiceProvider host, PointsService ledger, Access maker,
        Participant actor, CancellationToken token)
    {
        var author = maker with { Product = actor.Owner.Product };
        var before = (await ledger.ProgramsAsync(author, token)).Value!.Single();
        await using var scope = host.CreateAsyncScope();
        var services = scope.ServiceProvider;
        ICurrentTenantContextWriter writer = services.GetRequiredService<CurrentTenantAccessor>();
        writer.SetTenant(new(author.TenantId, "test", "test"));
        var probe = new Probe(services.GetRequiredService<ICommandExecutor>(), async () =>
        {
            var grant = new SubmitGrant(Guid.CreateVersion7(), Guid.CreateVersion7(), "50", "checkout");
            Assert.IsTrue((await ledger.GrantAsync(author, actor.Program, grant, token)).IsSuccess);
        });
        var store = ActivatorUtilities.CreateInstance<PointsStore>(services, probe);
        var service = ActivatorUtilities.CreateInstance<PointsService>(services, store);
        var order = new Redemption(actor.Program, Guid.CreateVersion7(), 700);
        Assert.AreEqual("Frozen", (await service.FreezeAsync(actor.Owner, order, token)).Value?.Status);
        var after = (await ledger.ProgramsAsync(author, token)).Value!.Single();
        Assert.AreEqual(before.Version + 2, after.Version);
        Assert.AreEqual("50", after.Reserved);
        Assert.AreEqual(before.Issued, after.Issued);
        Assert.AreEqual("Released", (await ledger.SettleAsync(actor.Owner, order,
            RedemptionDecision.Release, Guid.CreateVersion7(), token)).Value?.Status);
        var check = (await ledger.CheckAsync(author, actor.Program, actor.Owner.Actor, token)).Value!;
        Assert.IsTrue(check.Balanced && check.BudgetBalanced);
    }

    // 在冻结读完计划后，由独立事务暂停，或暂停再以新准入版本启用。原请求必须回滚。
    private static async Task CheckTransitionAsync(IServiceProvider host, PointsService ledger, Access checker,
        Participant actor, bool resume, CancellationToken token)
    {
        var owner = actor.Owner;
        var approver = checker with { Product = owner.Product };
        await using var scope = host.CreateAsyncScope();
        var services = scope.ServiceProvider;
        ICurrentTenantContextWriter writer = services.GetRequiredService<CurrentTenantAccessor>();
        writer.SetTenant(new(owner.TenantId, "test", "test"));
        var probe = new Probe(services.GetRequiredService<ICommandExecutor>(), async () =>
        {
            var version = (await ledger.ProgramsAsync(approver, token)).Value!.Single().Version;
            Assert.IsTrue((await ledger.ChangeAsync(approver, actor.Program, version, "Paused", token)).IsSuccess);
            if (resume)
                Assert.IsTrue((await ledger.ChangeAsync(approver with { Version = 2 }, actor.Program,
                    version + 1, "Active", token)).IsSuccess);
        });
        var store = ActivatorUtilities.CreateInstance<PointsStore>(services, probe);
        var service = ActivatorUtilities.CreateInstance<PointsService>(services, store);
        var order = new Redemption(actor.Program, Guid.CreateVersion7(), 700);
        var result = await service.FreezeAsync(owner, order, token);
        Assert.AreEqual("points.operation.conflict", result.Error?.Code);
        Assert.AreEqual(RedemptionSql.ClaimFreeze.Name, probe.Miss);
        Assert.IsFalse((await ledger.RedemptionAsync(owner, order.OrderId, token)).IsSuccess);
        var wallet = (await ledger.WalletAsync(owner, actor.Program, token)).Value!;
        Assert.AreEqual("1000", wallet.Available);
        Assert.AreEqual("0", wallet.Frozen);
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
        var planMisses = attempts.Count(x => x.Miss == RedemptionSql.ClaimFreeze.Name);
        var accountMisses = attempts.Count(x => x.Miss == PointsSql.SaveAccount.Name);
        Console.WriteLine($"WALLET {provider} shared={shared} accounts={actors.Length} conflicts={conflicts} program={planMisses} account={accountMisses}");
        Assert.AreEqual(0, conflicts);
        Assert.AreEqual(0, accountMisses);
        Assert.AreEqual(conflicts, planMisses);

        foreach (var (actor, request, result, _) in attempts)
        {
            Assert.AreEqual("Frozen", result.Value?.Status);
            var wallet = (await ledger.WalletAsync(actor.Owner, actor.Program, token)).Value!;
            Assert.AreEqual("300", wallet.Available);
            Assert.AreEqual("700", wallet.Frozen);
            var receipt = (await ledger.FreezeAsync(actor.Owner, request, token)).Value!;
            Assert.AreEqual("Frozen", receipt.Status);
            Assert.AreEqual(result.Value, receipt);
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
