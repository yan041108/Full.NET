using System.Data.Common;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Data;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Features;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Points;

/// <summary>独立测试库执行真实积分迁移与事务，竞争写入使用不同连接。</summary>
[TestClass]
[DoNotParallelize]
public sealed class PointsLedgerTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Ledger_reserves_once_and_replays_across_expiry(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        if (extra is not null)
        {
            var options = new DatabaseOptions { Provider = provider, ConnectionString = connection };
            await new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance).MigrateAsync(token);
        }
        else
        {
            // 只执行本批嵌入脚本。完整未记账重跑应保留原表与约束。
            await using DbConnection db = provider == DatabaseProvider.SqlServer
                ? new SqlConnection(connection) : new MySqlConnection(connection);
            await db.OpenAsync(token);
            await using var command = db.CreateCommand();
            await using var stream = typeof(DbUpMigrationRunner).Assembly.GetManifestResourceStream(
                $"Full.NET.Migrations.DbUp.Migrations.{provider}.400_PointsFoundation.sql");
            Assert.IsNotNull(stream);
            using var reader = new StreamReader(stream);
            var sql = await reader.ReadToEndAsync(token);
            command.CommandText = sql[..sql.IndexOf(provider == DatabaseProvider.SqlServer
                ? "IF OBJECT_ID(N'dbo.fn_points_account'" : "CREATE TABLE IF NOT EXISTS fn_points_account", StringComparison.Ordinal)];
            await command.ExecuteNonQueryAsync(token);
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(token);
            await command.ExecuteNonQueryAsync(token);

            // 旧原件按业务活动日回填，不能使用延迟入账日期。模拟升级提交后迁移日志丢失再重跑。
            var id = Guid.CreateVersion7();
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@Id";
            parameter.Value = provider == DatabaseProvider.SqlServer ? id : id.ToByteArray(bigEndian: true);
            command.Parameters.Add(parameter);
            command.CommandText = """
                INSERT INTO fn_points_grant_request
                    (Id, TenantId, ProductCode, ProgramId, UserId, RequestId, OperationKind, Amount,
                     Reason, CreatedById, Status, AdmissionVersion, CreatedAtUtc)
                VALUES (@Id, @Id, 'legacy', @Id, @Id, @Id, 'Workflow', 2,
                     'Workflow/20261230/019bc2b1-2a40-7cc3-8992-a80de51bf296', @Id, 'Pending', 1, '2027-01-02')
                """;
            await command.ExecuteNonQueryAsync(token);
            command.Parameters.Clear();
            foreach (var script in new[] { "412_PointsDailyTasks", "414_PointsCampaignBudget", "416_PointsRedemptions",
                "422_PointsRecovery", "426_PointsReferralBudgets", "431_PointsReferralSettlements", "433_PointsReferralAppeals",
                "438_PointsReferralInstallments", "440_PointsItemRefunds" })
            {
                await using var daily = typeof(DbUpMigrationRunner).Assembly.GetManifestResourceStream(
                    $"Full.NET.Migrations.DbUp.Migrations.{provider}.{script}.sql");
                Assert.IsNotNull(daily);
                using var dailyReader = new StreamReader(daily);
                var migration = await dailyReader.ReadToEndAsync(token);
                var batches = provider == DatabaseProvider.SqlServer
                    ? new DbUp.SqlServer.SqlConnectionManager(connection).SplitScriptIntoCommands(migration)
                    : new DbUp.MySql.MySqlConnectionManager(connection).SplitScriptIntoCommands(migration);
                foreach (var batch in batches.Concat(batches))
                {
                    command.CommandText = batch;
                    await command.ExecuteNonQueryAsync(token);
                }
            }
            command.CommandText = "SELECT ActivityDate FROM fn_points_grant_request WHERE ProductCode = 'legacy'";
            Assert.AreEqual(20261230, await command.ExecuteScalarAsync(token));
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(),
            ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16"
        }).Build();
        var clock = new TestClock();
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(clock)
            .AddScoped<CurrentTenantAccessor>()
            .AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddFullNetDapper(config, "Testing");
        new PointsModule().AddBackgroundServices(services, config);
        await using var host = services.BuildServiceProvider(validateScopes: true);
        var tenant = Guid.CreateVersion7();
        var access = new Access(tenant, "learn", 1, Guid.CreateVersion7(), static () => true);
        var reviewer = access with { Actor = Guid.CreateVersion7() };
        var user = access with { Actor = Guid.CreateVersion7() };
        PointsService Bind(IServiceProvider sp, Guid id)
        {
            ICurrentTenantContextWriter writer = sp.GetRequiredService<CurrentTenantAccessor>();
            writer.SetTenant(new(id, "test", "test"));
            return sp.GetRequiredService<PointsService>();
        }
        await using var first = host.CreateAsyncScope();
        await using var second = host.CreateAsyncScope();
        var points = Bind(first.ServiceProvider, tenant);
        var other = Bind(second.ServiceProvider, tenant);
        var open = new OpenProgram(Guid.CreateVersion7(), "100", 1);
        var plan = (await points.OpenAsync(access, open, token)).Value!.Id;
        Assert.IsFalse((await points.ChangeAsync(access, plan, 1, "Active", token)).IsSuccess);
        Assert.IsTrue((await points.ChangeAsync(reviewer, plan, 1, "Active", token)).IsSuccess);
        var grants = new[] { new SubmitGrant(Guid.CreateVersion7(), user.Actor, "100", "first"),
            new SubmitGrant(Guid.CreateVersion7(), user.Actor, "100", "second") };
        var revoked = access with { StillAdmitted = static () => false };
        Assert.IsFalse((await points.GrantAsync(revoked, plan, grants[0], token)).IsSuccess);
        Assert.IsEmpty((await points.ReviewsAsync(access, plan, token)).Value!);
        Assert.AreEqual("0", (await points.WalletAsync(user, null, token)).Value!.Pending);
        var results = await Task.WhenAll(points.GrantAsync(access, plan, grants[0], token),
            other.GrantAsync(access, plan, grants[1], token));
        Assert.AreEqual(1, results.Count(x => x.IsSuccess));
        var winner = Array.FindIndex(results, x => x.IsSuccess);
        var grant = grants[winner];
        var request = results[winner].Value!.Id;
        Assert.AreEqual(request, (await points.GrantAsync(access, plan, grant, token)).Value!.Id);
        Assert.IsFalse((await points.GrantAsync(access, plan, grant with { Amount = "1" }, token)).IsSuccess);
        Assert.AreEqual("100", (await points.WalletAsync(user, plan, token)).Value!.Pending);
        var review = new ReviewRequest(grant.RequestId, user.Actor, "100", null, true);
        Assert.IsFalse((await points.ReviewAsync(access, plan, request, review, false, token)).IsSuccess);
        Assert.IsFalse((await points.ReviewAsync(reviewer, plan, request, review with { Amount = "1" }, false, token)).IsSuccess);
        Assert.IsTrue((await points.ReviewAsync(reviewer, plan, request, review, false, token)).IsSuccess);
        Assert.IsTrue((await points.ReviewAsync(reviewer, plan, request, review, false, token)).IsSuccess);
        Assert.AreEqual("100", (await points.WalletAsync(user, null, token)).Value!.Available);
        Assert.IsFalse((await points.WalletAsync(user with { Product = "tools" }, plan, token)).IsSuccess);
        Assert.IsFalse((await points.WalletAsync(access, plan, token)).IsSuccess);
        await using var foreign = host.CreateAsyncScope();
        var tenantB = Guid.CreateVersion7();
        var pointsB = Bind(foreign.ServiceProvider, tenantB);
        Assert.IsFalse((await pointsB.WalletAsync(user with { TenantId = tenantB }, plan, token)).IsSuccess);
        // 同一参与者、同一申请键在两租户各两产品独立建账，金额不同以暴露串读。
        foreach (var (ledger, scope, amount) in new[]
        {
            (points, access with { Product = "tools" }, "11"),
            (pointsB, access with { TenantId = tenantB }, "22"),
            (pointsB, access with { TenantId = tenantB, Product = "tools" }, "33")
        })
        {
            var scopedPlan = (await ledger.OpenAsync(scope, open, token)).Value!.Id;
            var approver = scope with { Actor = reviewer.Actor };
            var owner = scope with { Actor = user.Actor };
            Assert.IsTrue((await ledger.ChangeAsync(approver, scopedPlan, 1, "Active", token)).IsSuccess);
            var scopedGrant = (await ledger.GrantAsync(scope, scopedPlan, grant with { Amount = amount }, token)).Value!.Id;
            Assert.IsTrue((await ledger.ReviewAsync(approver, scopedPlan, scopedGrant,
                review with { Amount = amount }, false, token)).IsSuccess);
            Assert.AreEqual(amount, (await ledger.WalletAsync(owner, null, token)).Value!.Available);
            Assert.IsEmpty((await ledger.EntriesAsync(owner, plan, 0, token)).Value!);
            Assert.IsFalse((await points.WalletAsync(user, scopedPlan, token)).IsSuccess);
        }
        Assert.AreEqual("100", (await points.WalletAsync(user, null, token)).Value!.Available);
        clock.UtcNow = clock.UtcNow.AddDays(1);
        Assert.AreEqual("0", (await points.WalletAsync(user, plan, token)).Value!.Available);
        var checks = 0;
        Assert.AreEqual(0, await points.ExpireAsync(access.Product, () => ++checks == 1, token));
        Assert.AreEqual(1, await points.ExpireAsync(access.Product, access.StillAdmitted, token));
        Assert.AreEqual(0, await points.ExpireAsync(access.Product, access.StillAdmitted, token));
        Assert.HasCount(3, (await points.EntriesAsync(user, plan, 0, token)).Value!);
        var check = (await points.CheckAsync(access, plan, user.Actor, token)).Value!;
        Assert.IsTrue(check.Balanced && check.BudgetBalanced);

        // 仅故障夹具篡改钱包快照，验证核查会限制账户且复核只重放原流水。
        var damaged = new SqlStatement("test.points.damage", """
            UPDATE fn_points_account SET Available = 7 WHERE TenantId = @TenantId AND ProgramId = @ProgramId AND UserId = @UserId
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
        await first.ServiceProvider.GetRequiredService<ICommandExecutor>().ExecuteAsync(damaged,
            new Dictionary<string, object?> { ["ProgramId"] = plan, ["UserId"] = user.Actor }, token);
        var mismatch = (await points.CheckAsync(access, plan, user.Actor, token)).Value!;
        Assert.IsTrue(!mismatch.Balanced && mismatch.CanRepair);
        Assert.IsTrue((await points.WalletAsync(user, plan, token)).Value!.Blocked);
        var fix = new SubmitAdjustment(Guid.CreateVersion7(), user.Actor, null, "test repair");
        var adjustment = (await points.AdjustAsync(access, plan, fix, token)).Value!.Id;
        var decision = new ReviewRequest(fix.RequestId, user.Actor, "0", null, true);
        Assert.IsFalse((await points.ReviewAsync(access, plan, adjustment, decision, true, token)).IsSuccess);
        Assert.IsTrue((await points.ReviewAsync(reviewer, plan, adjustment, decision, true, token)).IsSuccess);
        Assert.IsTrue((await points.CheckAsync(access, plan, user.Actor, token)).Value!.Balanced);
        Assert.IsFalse((await points.WalletAsync(user, plan, token)).Value!.Blocked);
        Assert.HasCount(4, (await points.EntriesAsync(user, plan, 0, token)).Value!);
        var version = (await points.ProgramsAsync(access, token)).Value!.Single().Version;
        Assert.IsTrue((await points.ChangeAsync(access, plan, version, "Paused", token)).IsSuccess);
        var next = (await points.OpenAsync(access, open with { RequestId = Guid.CreateVersion7() }, token)).Value!.Id;
        var change = new ProgramSwitch(plan, version + 1, 1);
        Assert.IsFalse((await points.SwitchAsync(access, next, change, token)).IsSuccess);
        Assert.IsFalse((await points.SwitchAsync(reviewer, next, change with { Version = 2 }, token)).IsSuccess);
        Assert.AreEqual(plan, (await points.WalletAsync(user, null, token)).Value!.ProgramId);
        Assert.IsTrue((await points.SwitchAsync(reviewer, next, change, token)).IsSuccess);
        Assert.AreEqual(next, (await points.WalletAsync(user, null, token)).Value!.ProgramId);
        Assert.AreEqual(plan, (await points.HistoryAsync(user, 1, token)).Value!.Single().ProgramId);
        Assert.IsEmpty((await points.HistoryAsync(user, 2, token)).Value!);
        Assert.IsEmpty((await points.HistoryAsync(access, 1, token)).Value!);
        Assert.IsEmpty((await points.HistoryAsync(user with { Product = "tools" }, 1, token)).Value!);
        var renewed = access with { Version = 2 };
        var renewedReviewer = reviewer with { Version = 2 };
        Assert.IsFalse((await points.GrantAsync(renewed, next, grant, token)).IsSuccess);
        Assert.IsTrue((await points.ChangeAsync(renewed, next, 2, "Paused", token)).IsSuccess);
        Assert.IsFalse((await points.ChangeAsync(renewed, next, 3, "Active", token)).IsSuccess);
        Assert.IsTrue((await points.ChangeAsync(renewedReviewer, next, 3, "Active", token)).IsSuccess);
        Assert.IsFalse((await points.GrantAsync(access, next, grant, token)).IsSuccess);
        var newGrant = (await points.GrantAsync(renewed, next, grant, token)).Value!.Id;
        Assert.IsTrue((await points.ReviewAsync(renewedReviewer, next, newGrant, review, false, token)).IsSuccess);
        var reverse = new SubmitAdjustment(Guid.CreateVersion7(), user.Actor, newGrant, "test reverse");
        var reverseId = (await points.AdjustAsync(renewed, next, reverse, token)).Value!.Id;
        var confirm = review with { RequestId = reverse.RequestId, OriginalId = newGrant };
        Assert.IsTrue((await points.ReviewAsync(renewedReviewer, next, reverseId, confirm, true, token)).IsSuccess);
        Assert.AreEqual("0", (await points.WalletAsync(user with { Version = 2 }, next, token)).Value!.Available);
        Assert.IsTrue((await points.CheckAsync(renewed, next, user.Actor, token)).Value!.Balanced);
        Assert.AreEqual(plan, (await points.WalletAsync(user, plan, token)).Value!.ProgramId);
        Assert.IsFalse((await points.GrantAsync(access, plan, grant with { RequestId = Guid.CreateVersion7() }, token)).IsSuccess);

        await CheckHotWalletAsync(host, provider, points, access with { Product = "hot" },
            reviewer with { Product = "hot" }, user with { Product = "hot" }, token);
        await PointsProgramContention.VerifyAsync(host, provider, points, access, reviewer, token);
        await CheckRedemptionsAsync(points, other, pointsB, access, reviewer, user, clock, token);
        await CheckRecoveryAsync(points, other, access, reviewer, user, clock, token);
        await CheckReferralBudgetAsync(points, other, first.ServiceProvider.GetRequiredService<IReferralBudgetReader>(),
            access, reviewer, clock, token);
    }

    // 每个调用均建独立作用域，共同起跑后只接受成功或明确的乐观冲突。
    // 对账前按原业务键确认结果，不把冲突次数当作资金拒绝次数。
    private static async Task CheckHotWalletAsync(IServiceProvider host, DatabaseProvider provider, PointsService ledger,
        Access maker, Access checker, Access owner, CancellationToken token)
    {
        var plan = (await ledger.OpenAsync(maker, new(Guid.CreateVersion7(), "1000", 1), token)).Value!.Id;
        Assert.IsTrue((await ledger.ChangeAsync(checker, plan, 1, "Active", token)).IsSuccess);
        var key = Guid.CreateVersion7();
        var grant = (await ledger.GrantAsync(maker, plan, new(key, owner.Actor, "1000", "checkout"), token)).Value!;
        Assert.IsTrue((await ledger.ReviewAsync(checker, plan, grant.Id,
            new(key, owner.Actor, "1000", null, true), false, token)).IsSuccess);

        var rounds = 0;
        foreach (var distinct in new[] { 1, 4 })
        {
            rounds++;
            var orders = Enumerable.Range(0, distinct).Select(_ => new Redemption(plan, Guid.CreateVersion7(), 700)).ToArray();
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = Enumerable.Range(0, distinct * 4).Select(async i =>
            {
                await using var scope = host.CreateAsyncScope();
                ICurrentTenantContextWriter writer = scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
                writer.SetTenant(new(owner.TenantId, "test", "test"));
                var service = scope.ServiceProvider.GetRequiredService<PointsService>();
                await start.Task.WaitAsync(token);
                return await service.FreezeAsync(owner, orders[i % distinct], token);
            }).ToArray();
            start.SetResult();
            var attempts = await Task.WhenAll(pending);
            foreach (var failed in attempts.Where(x => !x.IsSuccess))
                Assert.AreEqual("points.operation.conflict", failed.Error?.Code);
            Assert.IsTrue(attempts.Any(x => x.Value?.Status == "Frozen"));

            var receipts = new List<Receipt>();
            foreach (var order in orders)
            {
                var replay = await ledger.FreezeAsync(owner, order, token);
                Assert.IsTrue(replay.IsSuccess);
                Assert.AreEqual(replay.Value, (await ledger.RedemptionAsync(owner, order.OrderId, token)).Value);
                receipts.Add(replay.Value!);
            }
            for (var i = 0; i < attempts.Length; i++)
                if (attempts[i].IsSuccess) Assert.AreEqual(receipts[i % distinct], attempts[i].Value);
            Assert.AreEqual(distinct, receipts.Select(x => x.Id).Distinct().Count());
            Assert.AreEqual(1, receipts.Count(x => x.Status == "Frozen"));
            Assert.AreEqual(distinct - 1, receipts.Count(x => x.Status == "Declined"));
            var wallet = (await ledger.WalletAsync(owner, plan, token)).Value!;
            Assert.AreEqual("300", wallet.Available);
            Assert.AreEqual("700", wallet.Frozen);
            Assert.IsTrue((await ledger.CheckAsync(maker, plan, owner.Actor, token)).Value!.Balanced);

            // 模拟释放已提交但回执丢失。同一凭证重投，不得增加可用余额或多记流水。
            var winner = orders[receipts.FindIndex(x => x.Status == "Frozen")];
            var proof = Guid.CreateVersion7();
            var release = await ledger.SettleAsync(owner, winner, RedemptionDecision.Release, proof, token);
            Assert.AreEqual("Released", release.Value?.Status);
            Assert.AreEqual(release.Value, (await ledger.SettleAsync(owner, winner, RedemptionDecision.Release, proof, token)).Value);
            wallet = (await ledger.WalletAsync(owner, plan, token)).Value!;
            Assert.AreEqual("1000", wallet.Available);
            Assert.AreEqual("0", wallet.Frozen);
            var entries = (await ledger.EntriesAsync(owner, plan, 0, token)).Value!;
            Assert.AreEqual(rounds, entries.Count(x => x.FrozenDelta == "700" && x.AvailableDelta == "-700"));
            Assert.AreEqual(rounds, entries.Count(x => x.FrozenDelta == "-700" && x.AvailableDelta == "700"));
            var check = (await ledger.CheckAsync(maker, plan, owner.Actor, token)).Value!;
            Assert.IsTrue(check.Balanced && check.BudgetBalanced);
            Console.WriteLine($"WALLET {provider} requests={attempts.Length} orders={distinct} conflicts={attempts.Count(x => !x.IsSuccess)}");
        }
    }

    private static async Task CheckRedemptionsAsync(PointsService points, PointsService other, PointsService foreign,
        Access author, Access reviewer, Access user, TestClock clock, CancellationToken token)
    {
        var started = clock.UtcNow;
        foreach (var confirm in new[] { false, true })
        {
            var product = confirm ? "consume" : "release";
            var maker = author with { Product = product };
            var checker = reviewer with { Product = product };
            var owner = user with { Product = product };
            var plan = (await points.OpenAsync(maker, new(Guid.CreateVersion7(), "2000", 1), token)).Value!.Id;
            Assert.IsTrue((await points.ChangeAsync(checker, plan, 1, "Active", token)).IsSuccess);
            async Task<Guid> GrantAsync(string amount)
            {
                var key = Guid.CreateVersion7();
                var id = (await points.GrantAsync(maker, plan, new(key, owner.Actor, amount, "redemption"), token)).Value!.Id;
                Assert.IsTrue((await points.ReviewAsync(checker, plan, id, new(key, owner.Actor, amount, null, true),
                    false, token)).IsSuccess);
                return id;
            }
            var start = clock.UtcNow;
            await GrantAsync("500");
            var order = new Redemption(plan, Guid.CreateVersion7(), 600);
            var rejected = order with { OrderId = Guid.CreateVersion7() };
            Assert.AreEqual("Declined", (await points.FreezeAsync(owner, rejected, token)).Value!.Status);
            clock.UtcNow = start.AddHours(1);
            var secondGrant = await GrantAsync("300");
            clock.UtcNow = start.AddHours(2);
            await GrantAsync("1000");
            Assert.AreEqual("Declined", (await points.FreezeAsync(owner, rejected, token)).Value!.Status);
            Assert.IsFalse((await points.FreezeAsync(owner, order with { Amount = 0 }, token)).IsSuccess);
            var revoked = owner with { StillAdmitted = static () => false };
            Assert.IsFalse((await points.FreezeAsync(revoked, order, token)).IsSuccess);
            Assert.IsFalse((await points.RedemptionAsync(owner, order.OrderId, token)).IsSuccess);
            var frozen = (await points.FreezeAsync(owner, order, token)).Value!;
            Assert.AreEqual("Frozen", frozen.Status);
            Assert.AreEqual(frozen, (await points.FreezeAsync(owner, order, token)).Value);
            Assert.IsFalse((await points.FreezeAsync(owner, order with { Amount = 601 }, token)).IsSuccess);
            Assert.IsFalse((await points.FreezeAsync(checker, order, token)).IsSuccess);
            Assert.IsFalse((await points.RedemptionAsync(checker, order.OrderId, token)).IsSuccess);
            Assert.IsFalse((await points.RedemptionAsync(user, order.OrderId, token)).IsSuccess);
            Assert.IsFalse((await foreign.RedemptionAsync(owner, order.OrderId, token)).IsSuccess);
            Assert.IsFalse((await points.AdjustAsync(maker, plan, new(Guid.CreateVersion7(), owner.Actor, secondGrant, "reverse"), token)).IsSuccess);
            var wallet = (await points.WalletAsync(owner, plan, token)).Value!;
            Assert.AreEqual("1200", wallet.Available);
            Assert.AreEqual("600", wallet.Frozen);
            var batches = (await points.BatchesAsync(owner, plan, token)).Value!;
            CollectionAssert.AreEqual(new[] { "200", "1000" }, batches.Select(x => x.Remaining).ToArray());
            Assert.IsTrue((await points.CheckAsync(maker, plan, owner.Actor, token)).Value!.Balanced);
            clock.UtcNow = start.AddDays(1);
            var decision = confirm ? RedemptionDecision.Confirm : RedemptionDecision.Release;
            var evidence = Guid.CreateVersion7();
            Assert.IsFalse((await points.SettleAsync(revoked, order, decision, evidence, token)).IsSuccess);
            Assert.AreEqual(frozen, (await points.RedemptionAsync(owner, order.OrderId, token)).Value);
            var settled = (await points.SettleAsync(owner, order, decision, evidence, token)).Value!;
            Assert.AreEqual(confirm ? "Consumed" : "Released", settled.Status);
            Assert.AreEqual(settled, (await points.SettleAsync(owner, order, decision, evidence, token)).Value);
            Assert.IsFalse((await points.SettleAsync(owner, order, decision, Guid.CreateVersion7(), token)).IsSuccess);
            Assert.IsFalse((await points.SettleAsync(owner, order, confirm ? RedemptionDecision.Release : RedemptionDecision.Confirm,
                Guid.CreateVersion7(), token)).IsSuccess);
            wallet = (await points.WalletAsync(owner, plan, token)).Value!;
            Assert.AreEqual(confirm ? "1200" : "1300", wallet.Available);
            Assert.AreEqual("0", wallet.Frozen);
            var afterSale = Guid.CreateVersion7();
            Assert.IsFalse((await points.SettleAsync(owner, order, RedemptionDecision.Refund, afterSale, token)).IsSuccess);
            Assert.IsFalse((await points.SettleAsync(owner, order, RedemptionDecision.Refund, afterSale, token, Guid.CreateVersion7())).IsSuccess);
            Assert.IsFalse((await points.SettleAsync(owner, order, RedemptionDecision.Refund, evidence, token, evidence)).IsSuccess);
            var refund = await points.SettleAsync(owner, order, RedemptionDecision.Refund, afterSale, token, evidence);
            Assert.AreEqual(confirm, refund.IsSuccess);
            if (confirm)
            {
                Assert.AreEqual("Refunded", refund.Value!.Status);
                Assert.AreEqual(refund.Value, (await points.SettleAsync(owner, order, RedemptionDecision.Refund, afterSale, token, evidence)).Value);
                Assert.IsFalse((await points.SettleAsync(owner, order, RedemptionDecision.Refund, afterSale, token, Guid.CreateVersion7())).IsSuccess);
                Assert.IsFalse((await points.SettleAsync(owner, order, RedemptionDecision.Refund, Guid.CreateVersion7(), token, evidence)).IsSuccess);
                Assert.AreEqual(settled, (await points.SettleAsync(owner, order, decision, evidence, token)).Value);
            }
            Assert.AreEqual("1300", (await points.WalletAsync(owner, plan, token)).Value!.Available);
            var entries = (await points.EntriesAsync(owner, plan, 0, token)).Value!;
            Assert.AreEqual("500", entries[^1].ExpiredAmount);
            Assert.AreEqual("100", entries[^1].AvailableDelta);
            Assert.AreEqual("600", entries.Single(x => x.EntryKind == "Freeze").FrozenDelta);
            Assert.AreEqual("1800", (await points.ProgramsAsync(maker, token)).Value!.Single().Issued);

            // 两个连接同时冻结超过半数余额，败方按原键重试后确定拒绝。
            var a = new Redemption(plan, Guid.CreateVersion7(), 800);
            var b = a with { OrderId = Guid.CreateVersion7() };
            await Task.WhenAll(points.FreezeAsync(owner, a, token), other.FreezeAsync(owner, b, token));
            var replay = new[] { (await points.FreezeAsync(owner, a, token)).Value!, (await points.FreezeAsync(owner, b, token)).Value! };
            Assert.AreEqual(1, replay.Count(x => x.Status == "Frozen"));
            Assert.AreEqual(1, replay.Count(x => x.Status == "Declined"));
            var winner = replay[0].Status == "Frozen" ? a : b;
            Assert.IsFalse((await points.SettleAsync(owner, winner, RedemptionDecision.Release, evidence, token)).IsSuccess);
            var race = await Task.WhenAll(
                points.SettleAsync(owner, winner, RedemptionDecision.Release, Guid.CreateVersion7(), token),
                other.SettleAsync(owner, winner, RedemptionDecision.Confirm, Guid.CreateVersion7(), token));
            var final = race.Single(x => x.IsSuccess).Value!;
            Assert.AreEqual(final, (await points.RedemptionAsync(owner, winner.OrderId, token)).Value);
            wallet = (await points.WalletAsync(owner, plan, token)).Value!;
            var balance = final.Status == "Consumed" ? 500L : 1300L;
            Assert.AreEqual(balance.ToString(System.Globalization.CultureInfo.InvariantCulture), wallet.Available);
            Assert.AreEqual("0", wallet.Frozen);
            Assert.IsTrue((await points.CheckAsync(maker, plan, owner.Actor, token)).Value!.Balanced);

            // 同一订单同时冻结和关闭。谁先占到唯一键都不能留下冻结或允许后续确认。
            var disputed = new Redemption(plan, Guid.CreateVersion7(), 100);
            var cancelId = Guid.CreateVersion7();
            await Task.WhenAll(points.FreezeAsync(owner, disputed, token),
                other.SettleAsync(owner, disputed, RedemptionDecision.CancelPending, cancelId, token));
            var closed = (await points.SettleAsync(owner, disputed, RedemptionDecision.CancelPending, cancelId, token)).Value!;
            Assert.IsTrue(closed.Status is "Released" or "Declined");
            Assert.AreEqual(closed, (await other.SettleAsync(owner, disputed, RedemptionDecision.CancelPending, cancelId, token)).Value);
            Assert.IsFalse((await points.SettleAsync(owner, disputed, RedemptionDecision.Confirm, Guid.CreateVersion7(), token)).IsSuccess);
            Assert.IsFalse((await points.SettleAsync(owner, disputed with { Amount = 101 },
                RedemptionDecision.CancelPending, cancelId, token)).IsSuccess);
            Assert.AreEqual(closed, (await points.RedemptionAsync(owner, disputed.OrderId, token)).Value);
            var restored = (await points.WalletAsync(owner, plan, token)).Value!;
            Assert.AreEqual(wallet.Available, restored.Available);
            Assert.AreEqual("0", restored.Frozen);
            Assert.IsTrue((await points.CheckAsync(maker, plan, owner.Actor, token)).Value!.Balanced);

            // 余额全部冻结时不能借零可用额切换计划。原单确认后才允许切换并在旧计划退款。
            var last = new Redemption(plan, Guid.CreateVersion7(), balance);
            Assert.AreEqual("Frozen", (await points.FreezeAsync(owner, last, token)).Value!.Status);
            var version = (await points.ProgramsAsync(maker, token)).Value!.Single().Version;
            Assert.IsTrue((await points.ChangeAsync(checker, plan, version, "Paused", token)).IsSuccess);
            var next = (await points.OpenAsync(maker, new(Guid.CreateVersion7(), "2000", 1), token)).Value!.Id;
            Assert.IsFalse((await points.SwitchAsync(checker, next, new(plan, version + 1, 1), token)).IsSuccess);
            Assert.IsFalse((await points.FreezeAsync(owner, last with { OrderId = Guid.CreateVersion7() }, token)).IsSuccess);
            var deliveryId = Guid.CreateVersion7();
            Assert.AreEqual("Consumed", (await points.SettleAsync(owner, last, RedemptionDecision.Confirm,
                deliveryId, token)).Value!.Status);
            Assert.IsTrue((await points.SwitchAsync(checker, next, new(plan, version + 2, 1), token)).IsSuccess);
            if (confirm)
                clock.UtcNow = start.AddDays(2);
            Assert.AreEqual("Refunded", (await points.SettleAsync(owner, last, RedemptionDecision.Refund,
                Guid.CreateVersion7(), token, deliveryId)).Value!.Status);
            Assert.AreEqual("Refunded", (await points.RedemptionAsync(owner, last.OrderId, token)).Value!.Status);
            var historical = (await points.WalletAsync(owner, plan, token)).Value!;
            Assert.AreEqual((confirm ? 0L : balance).ToString(System.Globalization.CultureInfo.InvariantCulture), historical.Available);
            var refundRow = (await points.EntriesAsync(owner, plan, 0, token)).Value![^1];
            Assert.AreEqual((confirm ? balance : 0L).ToString(System.Globalization.CultureInfo.InvariantCulture), refundRow.ExpiredAmount);
            Assert.IsTrue((await points.CheckAsync(maker, plan, owner.Actor, token)).Value!.Balanced);
            var current = (await points.WalletAsync(owner, null, token)).Value!;
            Assert.AreEqual(next, current.ProgramId);
            Assert.AreEqual("0", current.Available);
            Assert.IsFalse((await points.FreezeAsync(owner, last with { ProgramId = next }, token)).IsSuccess);
        }
        clock.UtcNow = started;
    }

    // 每组独立产品、相同租户和会员，覆盖原单先后顺序、并发重投、后续批次到期和跨订单分摊。
    private static async Task CheckRecoveryAsync(PointsService points, PointsService other, Access author,
        Access reviewer, Access user, TestClock clock, CancellationToken token)
    {
        var started = clock.UtcNow;
        foreach (var product in new[] { "reverse", "refund", "race", "offset", "expired", "split", "mixed", "switch" })
        {
            clock.UtcNow = started;
            var maker = author with { Product = product };
            var checker = reviewer with { Product = product };
            var owner = user with { Product = product };
            var plan = (await points.OpenAsync(maker, new(Guid.CreateVersion7(), "3000", 1), token)).Value!.Id;
            Assert.IsTrue((await points.ChangeAsync(checker, plan, 1, "Active", token)).IsSuccess);
            async Task<Guid> IssueAsync(string amount)
            {
                var key = Guid.CreateVersion7();
                var id = (await points.GrantAsync(maker, plan, new(key, owner.Actor, amount, "受控发放"), token)).Value!.Id;
                Assert.IsTrue((await points.ReviewAsync(checker, plan, id,
                    new(key, owner.Actor, amount, null, true), false, token)).IsSuccess);
                return id;
            }
            async Task ConsumeAsync(Redemption order, Guid delivery)
            {
                Assert.AreEqual("Frozen", (await points.FreezeAsync(owner, order, token)).Value!.Status);
                Assert.AreEqual("Consumed", (await points.SettleAsync(owner, order,
                    RedemptionDecision.Confirm, delivery, token)).Value!.Status);
            }
            async Task CheckAsync(string available, string debt)
            {
                var wallet = (await points.WalletAsync(owner, plan, token)).Value!;
                Assert.AreEqual(available, wallet.Available, product);
                Assert.AreEqual(debt, wallet.Debt, product);
                var check = (await points.CheckAsync(maker, plan, owner.Actor, token)).Value!;
                Assert.IsTrue(check.Balanced && check.BudgetBalanced, product);
            }

            var original = await IssueAsync("1000");
            var order = new Redemption(plan, Guid.CreateVersion7(), product == "split" ? 400 : product == "mixed" ? 1100 : 800);
            var delivery = Guid.CreateVersion7();
            var proof = Guid.CreateVersion7();
            if (product == "mixed")
            {
                clock.UtcNow = started.AddMinutes(1);
                await IssueAsync("200");
            }
            await ConsumeAsync(order, delivery);
            var second = new Redemption(plan, Guid.CreateVersion7(), 400);
            var delivery2 = Guid.CreateVersion7();
            if (product == "split")
                await ConsumeAsync(second, delivery2);
            var request = new SubmitAdjustment(Guid.CreateVersion7(), owner.Actor, original, "原奖励冲正");
            var reversal = (await points.AdjustAsync(maker, plan, request, token)).Value!.Id;
            var decision = new ReviewRequest(request.RequestId, owner.Actor, "1000", original, true);
            Assert.IsFalse((await points.ReviewAsync(checker, plan, reversal,
                decision with { Amount = "200" }, true, token)).IsSuccess);
            async Task<bool> ReverseAsync() =>
                (await points.ReviewAsync(checker, plan, reversal, decision, true, token)).IsSuccess;
            async Task<bool> RefundAsync() =>
                (await other.SettleAsync(owner, order, RedemptionDecision.Refund, proof, token, delivery)).IsSuccess;
            if (product == "race")
            {
                var outcomes = await Task.WhenAll(ReverseAsync(), RefundAsync());
                Assert.IsTrue(outcomes.Any(x => x));
            }
            if (product == "refund")
                Assert.IsTrue(await RefundAsync());
            Assert.IsTrue(await ReverseAsync());
            Assert.IsTrue(await ReverseAsync());
            Assert.IsFalse((await points.AdjustAsync(maker, plan, request with { RequestId = Guid.CreateVersion7() }, token)).IsSuccess);
            if (product is "reverse" or "split" or "offset" or "expired")
                await CheckAsync("0", "800");
            if (product == "mixed")
                await CheckAsync("100", "1000");
            Guid? current = null;
            if (product == "switch")
            {
                var version = (await points.ProgramsAsync(maker, token)).Value!.Single().Version;
                Assert.IsTrue((await points.ChangeAsync(checker, plan, version, "Paused", token)).IsSuccess);
                Assert.IsFalse((await points.ChangeAsync(checker, plan, version + 1, "Clearing", token)).IsSuccess);
                Assert.IsTrue((await points.ChangeAsync(checker, plan, version + 1, "Active", token)).IsSuccess);
                await IssueAsync("300");
                clock.UtcNow = started.AddHours(1);
                await IssueAsync("500");
                await CheckAsync("0", "0");
                version = (await points.ProgramsAsync(maker, token)).Value!.Single().Version;
                Assert.IsTrue((await points.ChangeAsync(checker, plan, version, "Paused", token)).IsSuccess);
                current = (await points.OpenAsync(maker, new(Guid.CreateVersion7(), "2000", 1), token)).Value!.Id;
                Assert.IsTrue((await points.SwitchAsync(checker, current.Value, new(plan, version + 1, 1), token)).IsSuccess);
                clock.UtcNow = started.AddDays(1);
            }
            if (product is "offset" or "expired" or "split")
            {
                clock.UtcNow = started.AddHours(1);
                var offset = await IssueAsync(product == "split" ? "600" : "300");
                await CheckAsync("0", product == "split" ? "200" : "500");
                Assert.IsFalse((await points.AdjustAsync(maker, plan,
                    request with { RequestId = Guid.CreateVersion7(), OriginalId = offset }, token)).IsSuccess);
                if (product == "expired")
                    clock.UtcNow = clock.UtcNow.AddDays(1);
            }
            Assert.IsTrue(await RefundAsync());
            Assert.IsTrue(await RefundAsync());
            Assert.IsFalse((await other.SettleAsync(owner, order, RedemptionDecision.Refund,
                Guid.CreateVersion7(), token, delivery)).IsSuccess);
            if (product == "split")
            {
                // 不依赖数据库对 UUID 的排序。第一笔最多返还 400，第二笔未清和抵扣仍须合计 400。
                var partial = (await points.WalletAsync(owner, plan, token)).Value!;
                Assert.IsTrue((partial.Available, partial.Debt) is ("400", "200") or ("200", "0"));
                Assert.IsTrue((await other.SettleAsync(owner, second, RedemptionDecision.Refund,
                    Guid.CreateVersion7(), token, delivery2)).IsSuccess);
            }
            await CheckAsync(product switch { "offset" => "300", "split" => "600", "mixed" => "200", "switch" => "500", _ => "0" }, "0");
            if (current.HasValue)
            {
                var active = (await points.WalletAsync(owner, null, token)).Value!;
                Assert.AreEqual(current.Value, active.ProgramId);
                Assert.AreEqual("0", active.Available);
                Assert.AreEqual("0", active.Debt);
            }
            var entries = (await points.EntriesAsync(owner, plan, 0, token)).Value!;
            if (product is "offset" or "expired")
            {
                Assert.AreEqual("800", entries.Single(x => x.EntryKind == "Debt").DebtDelta);
                Assert.AreEqual("-300", entries.Single(x => x.EntryKind == "DebtOffset").DebtDelta);
                Assert.AreEqual("-500", entries.Single(x => x.EntryKind == "DebtCleared").DebtDelta);
                var returned = entries.Single(x => x.EntryKind == "OffsetReturned");
                Assert.AreEqual(product == "expired" ? "300" : "0", returned.ExpiredAmount);
                Assert.AreEqual(product == "expired" ? "0" : "300", returned.AvailableDelta);
            }
            if (product == "offset")
                Assert.AreEqual(started.AddHours(1).AddDays(1), (await points.BatchesAsync(owner, plan, token)).Value!.Single().ExpiresAtUtc);
        }
        clock.UtcNow = started;
    }

    private static async Task CheckReferralBudgetAsync(PointsService points, PointsService second, IReferralBudgetReader receipts,
        Access author, Access reviewer, TestClock clock, CancellationToken token)
    {
        var maker = author with { Product = "referral-budget" };
        var checker = reviewer with { Product = maker.Product };
        var plan = (await points.OpenAsync(maker, new(Guid.CreateVersion7(), "2000", 30), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(checker, plan, 1, "Active", token)).IsSuccess);
        var start = clock.UtcNow;
        var day = start.Year * 10000 + start.Month * 100 + start.Day;
        var campaign = Guid.CreateVersion7();
        var original = new ReferralCommitment(Guid.CreateVersion7(), maker.TenantId, maker.Product, plan, campaign,
            maker.Actor, Guid.CreateVersion7(), Guid.CreateVersion7(), 1, day, start.AddDays(10), 10, 3, 20, 3);
        var competing = original with { Id = Guid.CreateVersion7(), RecipientId = Guid.CreateVersion7() };
        static bool Admitted() => true;
        async Task<ReferralCommitment> CompeteAsync(ReferralCommitment left, ReferralCommitment right, string rejected)
        {
            var results = await Task.WhenAll(points.ReserveReferralAsync(left, Admitted, true, token),
                second.ReserveReferralAsync(right, Admitted, true, token));
            var orders = new[] { left, right };
            // CAS 竞争失败后按原件重试，仍只允许一笔预占成功。
            for (var i = 0; i < orders.Length; i++)
            {
                if (!results[i].IsSuccess)
                    results[i] = await points.ReserveReferralAsync(orders[i], Admitted, true, token);
            }
            Assert.AreEqual(1, results.Count(x => x.Value == "Reserved"));
            Assert.AreEqual(1, results.Count(x => x.Value == rejected));
            return orders[Array.FindIndex(results, x => x.Value == "Reserved")];
        }
        var winner = await CompeteAsync(original, competing, "NoBudget");
        Assert.AreEqual("13", (await points.ProgramsAsync(maker, token)).Value!.Single().Reserved);
        Assert.AreEqual("Reserved", (await points.ReserveReferralAsync(winner, Admitted, true, token)).Value);
        Assert.IsFalse((await points.ReserveReferralAsync(winner with { RecipientPoints = 2 }, Admitted, true, token)).IsSuccess);

        var quota = original with { CampaignId = Guid.CreateVersion7(), InviterBudget = 1000, RecipientBudget = 300 };
        ReferralCommitment QuotaOrder() => quota with { Id = Guid.CreateVersion7(), RecipientId = Guid.CreateVersion7() };
        var reservedOrders = new List<ReferralCommitment>();
        for (var i = 0; i < 8; i++)
        {
            var order = QuotaOrder();
            Assert.AreEqual("Reserved", (await points.ReserveReferralAsync(order, Admitted, true, token)).Value);
            reservedOrders.Add(order);
        }
        reservedOrders.Add(await CompeteAsync(QuotaOrder(), QuotaOrder(), "NoQuota"));
        var unavailable = quota with { Id = Guid.CreateVersion7(), RecipientId = Guid.CreateVersion7() };
        Assert.AreEqual("Unavailable", (await points.ReserveReferralAsync(unavailable, Admitted, false, token)).Value);
        Assert.AreEqual("Unavailable", (await points.ReserveReferralAsync(unavailable, Admitted, true, token)).Value);
        Assert.AreEqual("130", (await points.ProgramsAsync(maker, token)).Value!.Single().Reserved);
        var recipient = maker with { Actor = winner.RecipientId };
        Assert.IsFalse((await points.WalletAsync(recipient, plan, token)).IsSuccess);
        Assert.AreEqual("0", (await points.WalletAsync(recipient, null, token)).Value!.Available);
        var unrelated = new SubmitGrant(Guid.CreateVersion7(), Guid.CreateVersion7(), "5", "budget reconciliation");
        var grant = await points.GrantAsync(maker, plan, unrelated, token);
        Assert.IsTrue(grant.IsSuccess);
        Assert.IsTrue((await points.CheckAsync(maker, plan, unrelated.UserId, token)).Value!.BudgetBalanced);
        Assert.IsTrue((await points.ReviewAsync(checker, plan, grant.Value!.Id,
            new(unrelated.RequestId, unrelated.UserId, unrelated.Amount, null, false), false, token)).IsSuccess);
        var settlement = new ReferralSettlement(winner, true, 6, 2, winner.HoldUntilUtc);
        Assert.IsFalse((await points.SettleReferralAsync(settlement, Admitted, true, token)).IsSuccess);
        var installment = new ReferralInstallment(winner, Guid.CreateVersion7(), 4, 1, clock.UtcNow, "Automatic");
        var earlyRaces = await Task.WhenAll(points.PayReferralInstallmentAsync(installment, Admitted, true, token),
            second.PayReferralInstallmentAsync(installment, Admitted, true, token));
        Assert.IsTrue(earlyRaces.Any(x => x.Value == "Paid"));
        Assert.AreEqual("Paid", (await points.PayReferralInstallmentAsync(installment, Admitted, true, token)).Value);
        Assert.AreEqual("AlreadyCovered", (await points.PayReferralInstallmentAsync(
            installment with { CheckpointId = Guid.CreateVersion7(), InviterTarget = 3 }, Admitted, true, token)).Value);
        Assert.AreEqual(new ReferralInstallmentProgress(4, 1), await receipts.InstallmentsAsync(winner, token));
        Assert.IsTrue((await points.CheckAsync(maker, plan, recipient.Actor, token)).Value!.BudgetBalanced);
        clock.UtcNow = winner.HoldUntilUtc;
        Assert.IsFalse((await points.SettleReferralAsync(settlement with { RecipientPoints = 4 }, Admitted, true, token)).IsSuccess);
        Assert.IsFalse((await points.SettleReferralAsync(settlement with { Commitment = winner with { ProductCode = "other" } },
            Admitted, true, token)).IsSuccess);
        Assert.IsFalse((await points.SettleReferralAsync(settlement, Admitted, false, token)).IsSuccess);
        var admissionChecks = 0;
        Assert.IsFalse((await points.SettleReferralAsync(settlement, () => ++admissionChecks == 1, true, token)).IsSuccess);
        Assert.AreEqual("125", (await points.ProgramsAsync(maker, token)).Value!.Single().Reserved);
        Assert.AreEqual("1", (await points.WalletAsync(recipient, plan, token)).Value!.Available);
        Assert.IsNull(await receipts.SettlementAsync(winner, token));

        var competingSettlements = await Task.WhenAll(points.SettleReferralAsync(settlement, Admitted, true, token),
            second.SettleReferralAsync(settlement, Admitted, true, token));
        Assert.IsTrue(competingSettlements.Any(x => x.Value == "Settled"));
        Assert.AreEqual("Settled", (await points.SettleReferralAsync(settlement, Admitted, true, token)).Value);
        Assert.IsFalse((await points.SettleReferralAsync(settlement with { InviterPoints = 7 }, Admitted, true, token)).IsSuccess);
        Assert.AreEqual("Settled", (await points.ReserveReferralAsync(winner, Admitted, true, token)).Value);
        Assert.AreEqual("Settled", (await points.PayReferralInstallmentAsync(
            installment with { CheckpointId = Guid.CreateVersion7(), InviterTarget = 10 }, Admitted, true, token)).Value);
        Assert.AreEqual(new ReferralSettlementReceipt(true, 6, 2, clock.UtcNow, clock.UtcNow), await receipts.SettlementAsync(winner, token));
        Assert.IsNull(await receipts.SettlementAsync(winner with { TenantId = Guid.CreateVersion7() }, token));
        Assert.AreEqual("6", (await points.WalletAsync(maker, plan, token)).Value!.Available);
        Assert.AreEqual("2", (await points.WalletAsync(recipient, plan, token)).Value!.Available);
        var afterPayment = (await points.ProgramsAsync(maker, token)).Value!.Single();
        Assert.AreEqual("8", afterPayment.Issued);
        Assert.AreEqual("117", afterPayment.Reserved);

        foreach (var order in reservedOrders)
        {
            var rejected = new ReferralSettlement(order, false, 0, 0, clock.UtcNow);
            Assert.AreEqual("Released", (await points.SettleReferralAsync(rejected, Admitted, true, token)).Value);
            Assert.AreEqual("Released", (await points.SettleReferralAsync(rejected, Admitted, true, token)).Value);
        }
        Assert.AreEqual(new ReferralSettlementReceipt(false, 0, 0, clock.UtcNow, clock.UtcNow),
            await receipts.SettlementAsync(reservedOrders[0], token));
        var afterRelease = (await points.ProgramsAsync(maker, token)).Value!.Single();
        Assert.AreEqual("0", afterRelease.Reserved);
        Assert.AreEqual("8", afterRelease.Issued);
        var nextDay = clock.UtcNow.Year * 10000 + clock.UtcNow.Month * 100 + clock.UtcNow.Day;
        var next = winner with { Id = Guid.CreateVersion7(), RecipientId = Guid.CreateVersion7(), ActivityDay = nextDay,
            HoldUntilUtc = clock.UtcNow.AddDays(10) };
        Assert.AreEqual("NoBudget", (await points.ReserveReferralAsync(next, Admitted, true, token)).Value);
        var exhaustion = new SubmitGrant(Guid.CreateVersion7(), Guid.CreateVersion7(), "1992", "use remaining ordinary budget");
        var approved = (await points.GrantAsync(maker, plan, exhaustion, token)).Value!.Id;
        Assert.IsTrue((await points.ReviewAsync(checker, plan, approved,
            new(exhaustion.RequestId, exhaustion.UserId, exhaustion.Amount, null, true), false, token)).IsSuccess);
        var appeal = new ReferralAppealAward(winner, Guid.CreateVersion7(), 10, 2, clock.UtcNow);
        Assert.AreEqual("PendingBudget", (await points.PayReferralAppealAsync(appeal, Admitted, true, token)).Value);
        Assert.AreEqual("1", (await points.IncreaseAppealFundAsync(checker, plan, campaign, new("3"), token)).Value!.PendingCount);
        Assert.IsEmpty(await points.ReadyReferralAppealsAsync(maker.Product, token));
        Assert.AreEqual("4", (await points.IncreaseAppealFundAsync(checker, plan, campaign, new("4"), token)).Value!.BudgetLimit);
        Assert.IsFalse((await points.IncreaseAppealFundAsync(checker, plan, campaign, new("3"), token)).IsSuccess);
        CollectionAssert.AreEqual(new[] { appeal.AppealId }, (await points.ReadyReferralAppealsAsync(maker.Product, token)).ToArray());
        var appealRaces = await Task.WhenAll(points.PayReferralAppealAsync(appeal, Admitted, true, token),
            second.PayReferralAppealAsync(appeal, Admitted, true, token));
        Assert.IsTrue(appealRaces.Any(x => x.Value == "Paid"));
        Assert.AreEqual("Paid", (await points.PayReferralAppealAsync(appeal, Admitted, true, token)).Value);
        Assert.IsFalse((await points.PayReferralAppealAsync(appeal with { RecipientEntitled = 3 }, Admitted, true, token)).IsSuccess);
        Assert.AreEqual("10", (await points.WalletAsync(maker, plan, token)).Value!.Available);
        Assert.AreEqual("2", (await points.WalletAsync(recipient, plan, token)).Value!.Available);
        Assert.AreEqual("2000", (await points.ProgramsAsync(maker, token)).Value!.Single().Issued);
        var fund = (await points.AppealFundAsync(checker, plan, campaign, token)).Value!;
        Assert.AreEqual("4", fund.Issued);
        Assert.AreEqual("0", fund.PendingCount);
        Assert.IsTrue(fund.Balanced);
        foreach (var user in new[] { maker.Actor, recipient.Actor })
        {
            var audit = (await points.CheckAsync(maker, plan, user, token)).Value!;
            Assert.IsTrue(audit.Balanced && audit.BudgetBalanced);
        }
        clock.UtcNow = start;
        await CheckFullyPaidReferralMustCloseAsync(points, maker, checker, clock, token);
    }

    private static async Task CheckFullyPaidReferralMustCloseAsync(PointsService points, Access author, Access reviewer,
        TestClock clock, CancellationToken token)
    {
        var maker = author with { Product = "referral-fully-paid" };
        var checker = reviewer with { Product = maker.Product };
        var plan = (await points.OpenAsync(maker, new(Guid.CreateVersion7(), "20", 1), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(checker, plan, 1, "Active", token)).IsSuccess);
        var now = clock.UtcNow;
        var activityDay = now.Year * 10000 + now.Month * 100 + now.Day;
        var original = new ReferralCommitment(Guid.CreateVersion7(), maker.TenantId, maker.Product, plan, Guid.CreateVersion7(),
            maker.Actor, Guid.CreateVersion7(), Guid.CreateVersion7(), 1, activityDay, now.AddDays(10), 10, 3, 10, 3);
        static bool Admitted() => true;
        Assert.AreEqual("Reserved", (await points.ReserveReferralAsync(original, Admitted, true, token)).Value);
        Assert.AreEqual("Paid", (await points.PayReferralInstallmentAsync(
            new(original, Guid.CreateVersion7(), 10, 3, now, "Open"), Admitted, true, token)).Value);
        clock.UtcNow = now.AddDays(2);
        Assert.AreEqual(2, await points.ExpireAsync(maker.Product, Admitted, token));
        var current = (await points.ProgramsAsync(maker, token)).Value!.Single();
        Assert.AreEqual("0", current.Reserved);
        Assert.IsTrue((await points.ChangeAsync(checker, plan, current.Version, "Paused", token)).IsSuccess);
        Assert.IsFalse((await points.ChangeAsync(checker, plan, current.Version + 1, "Clearing", token)).IsSuccess);
        clock.UtcNow = original.HoldUntilUtc;
        Assert.AreEqual("Settled", (await points.SettleReferralAsync(
            new(original, true, 10, 3, clock.UtcNow), Admitted, true, token)).Value);
        current = (await points.ProgramsAsync(maker, token)).Value!.Single();
        Assert.AreEqual("13", current.Issued);
        Assert.IsTrue((await points.ChangeAsync(checker, plan, current.Version, "Clearing", token)).IsSuccess);
        clock.UtcNow = now;
    }

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);
    }
}
