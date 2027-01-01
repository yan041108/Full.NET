using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Mall;
using Full.NET.Modules.Mall.Features;
using Full.NET.Modules.Mall.Persistence;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features;
using Full.NET.Serialization.MemoryPack;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Mall;

[TestClass]
[DoNotParallelize]
public sealed class PhysicalMallFlowTests
{
    private const string Product = "physical-shop";

    private sealed class Clock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Checkout_protects_address_and_replays_paid_partial_shipments(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        var options = new DatabaseOptions
        {
            Provider = provider, ConnectionString = connection, MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            CommandTimeoutSeconds = 180
        };
        var migration = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
            MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions());
        await migration.MigrateAsync(token);
        Assert.AreEqual(0, (await migration.MigrateAsync(token)).ExecutedScriptCount);

        var tenant = Guid.CreateVersion7();
        var purchaser = Guid.CreateVersion7();
        var operatorId = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var clock = new Clock(DateTimeOffset.UtcNow);
        const string prefix = "FullNet:Tenancy:Products:0:";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(), ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16",
            [$"FullNet:Mall:PhysicalProducts:{tenant:N}:{Product}:Enabled"] = "true",
            [prefix + "TenantId"] = tenant.ToString(), [prefix + "Code"] = Product, [prefix + "Host"] = "test",
            [prefix + "ClientId"] = "mobile", [prefix + "Enabled"] = "true", [prefix + "Version"] = "1",
            [prefix + "Users:0"] = purchaser.ToString(), [prefix + "Users:1"] = operatorId.ToString(),
            [prefix + "Users:2"] = other.ToString()
        }).Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(clock)
            .AddSingleton<IConfiguration>(config).AddScoped<CurrentTenantAccessor>()
            .AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<ICurrentTenantContextWriter>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<IProductAdmission, ProductAdmissionDirectory>()
            .AddScoped<ITenantMemberSelectionDirectory, TenantMemberSelectionDirectory>()
            .AddFullNetDapper(config, "Testing");
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddFullNetMemoryPack();
        new PointsModule().AddServices(services, config);
        var module = new MallModule();
        module.AddServices(services, config);
        module.AddBackgroundServices(services, config);
        await using var root = services.BuildServiceProvider(validateScopes: true);
        await using var first = root.CreateAsyncScope();
        await using var second = root.CreateAsyncScope();
        await using var relay = root.CreateAsyncScope();
        relay.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var sp = first.ServiceProvider;
        foreach (var scope in new[] { sp, second.ServiceProvider })
            scope.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "physical", "Physical"));

        var hostCommands = relay.ServiceProvider.GetRequiredService<ICommandExecutor>();
        foreach (var id in new[] { purchaser, operatorId, other })
        {
            await hostCommands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(
                id, null, "host", id.ToString("N"), id.ToString("N").ToUpperInvariant(),
                "Fixture", "disabled", true, 0, null, "stamp", clock.UtcNow, null, 1), token);
            await sp.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
                ("Id", Guid.CreateVersion7()), ("UserId", id), ("MemberRole", TenantMemberRoles.Member), ("Status", TenantMemberStatuses.Active),
                ("CreatedAtUtc", clock.UtcNow), ("UpdatedAtUtc", clock.UtcNow), ("Version", 1)), token);
        }

        var points = sp.GetRequiredService<PointsService>();
        var author = new Access(tenant, Product, 1, Guid.CreateVersion7(), static () => true);
        var reviewer = author with { Actor = Guid.CreateVersion7() };
        var plan = (await points.OpenAsync(author, new(Guid.CreateVersion7(), "2000", 90), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(reviewer, plan, 1, "Active", token)).IsSuccess);
        var requestId = Guid.CreateVersion7();
        var grant = (await points.GrantAsync(author, plan, new(requestId, purchaser, "400", "test"), token)).Value!.Id;
        Assert.IsTrue((await points.ReviewAsync(reviewer, plan, grant, new(requestId, purchaser, "400", null, true), false, token)).IsSuccess);

        var buyer = new MallWallet(tenant, Product, purchaser, 1, static () => true);
        var keeper = buyer with { UserId = operatorId };
        var stranger = buyer with { UserId = other };
        var service = sp.GetRequiredService<PhysicalMallService>();
        var concurrent = second.ServiceProvider.GetRequiredService<PhysicalMallService>();
        var warehouse = (await service.CreateWarehouseAsync(keeper, new("WH-A", "CN-SH", operatorId), token)).Value!;
        var preferred = (await service.CreateWarehouseAsync(keeper, new("WH-B", "CN-ZJ", other), token)).Value!;
        Assert.IsFalse((await service.CreateWarehouseAsync(keeper, new("WH-A", "CN-ZJ", other), token)).IsSuccess);
        var initial = (await service.PublishAsync(keeper, new(Guid.CreateVersion7(), warehouse.Id, "测试杯具", "31", 5, 4), token)).Value!;
        var address = new DeliveryAddress("CN-SH", "收件样本", "010-55779911", "虚构路三号");
        var oldQuote = (await service.QuoteAsync(buyer, new(initial.Id, 4, "CN-SH"), token)).Value!;
        var revision = await service.ReviseAsync(keeper, initial.Id, new(initial.Version, "30", 5, true), token);
        Assert.IsTrue(revision.IsSuccess);
        var offer = revision.Value!;
        Assert.AreEqual(initial.Version + 1, offer.Version);
        Assert.IsFalse((await service.PlaceAsync(buyer, new(oldQuote.RequestId, initial.Id, plan,
            initial.Version, 4, "31", address), token)).IsSuccess);
        Assert.IsFalse((await service.QuoteAsync(buyer, new(offer.Id, 4, "CN-ZJ"), token)).IsSuccess);
        Assert.IsFalse((await service.QuoteAsync(buyer, new(offer.Id, 5, "CN-SH"), token)).IsSuccess);
        var quote = (await service.QuoteAsync(buyer, new(offer.Id, 4, "CN-SH"), token)).Value!;
        Assert.AreEqual("120", quote.Total);
        Assert.IsTrue(quote.Eligible);
        var input = new PhysicalCheckout(quote.RequestId, offer.Id, quote.ProgramId, offer.Version, 4, offer.UnitPrice, address);
        var attempts = await Task.WhenAll(service.PlaceAsync(buyer, input, token), concurrent.PlaceAsync(buyer, input, token));
        Assert.IsTrue(attempts.All(x => x.IsSuccess));
        var order = attempts[0].Value!;
        Assert.AreEqual(order.Id, attempts[1].Value!.Id);
        Assert.IsFalse((await service.PlaceAsync(buyer, input with { Address = address with { Detail = "另一地址" } }, token)).IsSuccess);
        Assert.IsFalse((await service.GetAsync(stranger, order.Id, token)).IsSuccess);
        Assert.IsFalse((await service.RevealAddressAsync(keeper, warehouse.Id, order.Id, token)).IsSuccess);

        var query = sp.GetRequiredService<IQueryExecutor>();
        var raw = await query.QuerySingleOrDefaultAsync<string>(PhysicalSql.Address, MallStore.Args(Product,
            ("Id", order.Id), ("NowUtc", clock.UtcNow)), token);
        Assert.IsNotNull(raw);
        Assert.IsFalse(raw.Contains(address.Phone, StringComparison.Ordinal));
        Assert.IsFalse(raw.Contains(address.Detail, StringComparison.Ordinal));

        var queue = relay.ServiceProvider.GetRequiredService<IOutboxStore>();
        var handler = sp.GetServices<IIntegrationEventHandler>().Single(x => x.EventType == PhysicalOrderRequested.Type);
        var shipment = new WarehouseShipment(Guid.CreateVersion7(), "CARRIER", "PARCEL-TEST-123", [2, 1]);
        Assert.IsFalse((await service.ShipAsync(keeper, warehouse.Id, order.Id, shipment, token)).IsSuccess);
        var message = (await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token)).Single();
        Assert.AreEqual(PhysicalOrderRequested.Type, message.MessageType);
        var context = new IntegrationEventContext(message.Id, message.MessageType, message.SchemaVersion, message.TenantId,
            message.TraceId, message.OccurredAtUtc);
        var interrupted = ActivatorUtilities.CreateInstance<PhysicalOrderHandler>(sp,
            new LostConfirm(sp.GetRequiredService<IMallItemLedger>()));
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => interrupted.HandleAsync(context, message.Payload, token));
        Assert.AreEqual("Charging", (await service.GetAsync(buyer, order.Id, token)).Value!.Status);
        Assert.AreEqual("280", (await points.WalletAsync(author with { Actor = purchaser }, plan, token)).Value!.Available);
        Assert.IsFalse((await service.ShipAsync(keeper, warehouse.Id, order.Id, shipment, token)).IsSuccess);

        await handler.HandleAsync(context, message.Payload, token);
        await handler.HandleAsync(context with { MessageId = Guid.CreateVersion7() }, message.Payload, token);
        await queue.MarkProcessedAsync(message.Id, message.LockId, token);
        Assert.AreEqual("Ready", (await service.GetAsync(buyer, order.Id, token)).Value!.Status);
        Assert.IsFalse((await service.CancelAsync(buyer, order.Id, token)).IsSuccess);
        Assert.IsFalse((await service.RevealAddressAsync(stranger, warehouse.Id, order.Id, token)).IsSuccess);
        Assert.IsFalse((await service.RevealAddressAsync(stranger, preferred.Id, order.Id, token)).IsSuccess);
        Assert.AreEqual(address, (await service.RevealAddressAsync(keeper, warehouse.Id, order.Id, token)).Value);
        var audit = new SqlStatement("test.physical_address_audit", """
            SELECT COUNT(*) FROM fn_mall_address_access
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND OrderId = @Id AND OperatorId = @OperatorId
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
        Assert.AreEqual(1L, await query.QuerySingleOrDefaultAsync<long>(audit, MallStore.Args(Product,
            ("Id", order.Id), ("OperatorId", operatorId)), token));

        Assert.IsFalse((await service.ShipAsync(stranger, preferred.Id, order.Id, shipment, token)).IsSuccess);
        var firstBox = (await service.ShipAsync(keeper, warehouse.Id, order.Id, shipment, token)).Value!;
        Assert.AreEqual(firstBox.Id,
            (await service.ShipAsync(keeper, warehouse.Id, order.Id, shipment with { Units = [1, 2] }, token)).Value!.Id);
        Assert.IsFalse((await service.ShipAsync(keeper, warehouse.Id, order.Id, shipment with
        {
            RequestId = Guid.CreateVersion7(), TrackingNumber = "DIFFERENT-TRACK", Units = [2, 3]
        }, token)).IsSuccess);
        var failedIntercept = (await service.RequestSaleAsync(buyer, order.Id,
            new(Guid.CreateVersion7(), 3, "Cancel"), token)).Value!;
        var secondBox = (await service.ShipAsync(keeper, warehouse.Id, order.Id, shipment with
        {
            RequestId = Guid.CreateVersion7(), TrackingNumber = "PARCEL-TEST-456", Units = [3]
        }, token)).Value!;
        Assert.IsFalse((await service.DecideSaleAsync(keeper, warehouse.Id, failedIntercept.Id,
            new("Intercepted", "CARRIER-CLAIM"), token)).IsSuccess);
        Assert.IsTrue((await service.DecideSaleAsync(keeper, warehouse.Id, failedIntercept.Id,
            new("Rejected", "CARRIER-SHIPPED"), token)).IsSuccess);
        Assert.IsFalse((await service.SignAsync(stranger, order.Id, firstBox.Id, token)).IsSuccess);
        Assert.IsTrue((await service.SignAsync(buyer, order.Id, firstBox.Id, token)).IsSuccess);
        Assert.AreEqual("Ready", (await service.GetAsync(buyer, order.Id, token)).Value!.Status);
        Assert.IsTrue((await service.SignAsync(buyer, order.Id, secondBox.Id, token)).IsSuccess);
        Assert.IsTrue((await service.SignAsync(buyer, order.Id, firstBox.Id, token)).IsSuccess);
        Assert.AreEqual("Ready", (await service.GetAsync(buyer, order.Id, token)).Value!.Status);
        Assert.AreEqual(2, (await service.ShipmentsAsync(buyer, order.Id, token)).Value!.Length);
        var refundHandler = sp.GetServices<IIntegrationEventHandler>().Single(x => x.EventType == PhysicalRefundRequested.Type);
        async Task ApproveAndRefundAsync(int unit, string kind, string disposition, string expectedBalance)
        {
            var claim = new PhysicalSaleInput(Guid.CreateVersion7(), unit, kind);
            var sale = (await service.RequestSaleAsync(buyer, order.Id, claim, token)).Value!;
            Assert.AreEqual(sale.Id, (await service.RequestSaleAsync(buyer, order.Id, claim, token)).Value!.Id);
            var evidence = new PhysicalSaleDecision(disposition, $"WAREHOUSE-RECEIPT-{unit}");
            Assert.IsFalse((await service.DecideSaleAsync(buyer, warehouse.Id, sale.Id, evidence, token)).IsSuccess);
            Assert.IsTrue((await service.DecideSaleAsync(keeper, warehouse.Id, sale.Id, evidence, token)).IsSuccess);
            Assert.IsTrue((await service.DecideSaleAsync(keeper, warehouse.Id, sale.Id, evidence, token)).IsSuccess);
            var item = (await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token)).Single();
            Assert.AreEqual(PhysicalRefundRequested.Type, item.MessageType);
            var refund = new IntegrationEventContext(item.Id, item.MessageType, item.SchemaVersion, item.TenantId,
                item.TraceId, item.OccurredAtUtc);
            await refundHandler.HandleAsync(refund, item.Payload, token);
            await refundHandler.HandleAsync(refund with { MessageId = Guid.CreateVersion7() }, item.Payload, token);
            await queue.MarkProcessedAsync(item.Id, item.LockId, token);
            Assert.AreEqual(expectedBalance, (await points.WalletAsync(author with { Actor = purchaser }, plan, token)).Value!.Available);
            Assert.IsFalse((await service.RequestSaleAsync(buyer, order.Id, claim with { RequestId = Guid.CreateVersion7() }, token)).IsSuccess);
        }
        await ApproveAndRefundAsync(4, "Cancel", "Intercepted", "310");
        await ApproveAndRefundAsync(1, "Return", "Resellable", "340");
        await ApproveAndRefundAsync(3, "Return", "Damaged", "370");
        Assert.AreEqual("Completed", (await service.GetAsync(buyer, order.Id, token)).Value!.Status);
        var stock = await query.QuerySingleOrDefaultAsync<PhysicalSkuRow>(PhysicalSql.Sku, MallStore.Args(Product, ("Id", offer.Id)), token);
        Assert.AreEqual(0, stock!.Reserved);
        Assert.AreEqual(1, stock.Sold);
        Assert.AreEqual(1, stock.Damaged);
        Assert.IsTrue((await service.AuditStockAsync(keeper, warehouse.Id, offer.Id, token)).Value!.Balanced);
        Assert.IsFalse((await service.AuditStockAsync(stranger, preferred.Id, offer.Id, token)).IsSuccess);

        var cancelledSku = (await service.PublishAsync(keeper, new(Guid.CreateVersion7(), warehouse.Id, "待取消商品", "20", 2, 2), token)).Value!;
        // 四个原始订单各投递四次，库存只够一单。败方必须明确冲突，胜方重放必须指向同一订单。
        var requests = Enumerable.Range(0, 4).Select(_ => input with
        {
            RequestId = Guid.CreateVersion7(), SkuId = cancelledSku.Id, Version = cancelledSku.Version,
            Quantity = 2, UnitPrice = "20"
        }).ToArray();
        // 入口和事务开始时仍有权，事务写完后撤权。订单、库存与 Outbox 必须共同回滚。
        var checks = 0;
        var revoked = buyer with { StillAdmitted = () => ++checks < 3 };
        var rejected = await service.PlaceAsync(revoked, requests[0], token);
        Assert.AreEqual(3, checks);
        Assert.AreEqual("mall.order.conflict", rejected.Error?.Code);
        Assert.IsNull(await query.QuerySingleOrDefaultAsync<PhysicalOrderRow>(PhysicalSql.OrderByRequest,
            MallStore.Args(Product, ("RequestId", requests[0].RequestId)), token));
        await CheckReservationAsync(0);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var racers = Enumerable.Range(0, 16).Select(async i =>
        {
            await using var worker = root.CreateAsyncScope();
            worker.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "physical", "Physical"));
            var checkout = worker.ServiceProvider.GetRequiredService<PhysicalMallService>();
            await gate.Task.WaitAsync(token);
            return await checkout.PlaceAsync(buyer, requests[i % requests.Length], token);
        }).ToArray();
        gate.SetResult();
        var results = await Task.WhenAll(racers);
        Assert.AreEqual(4, results.Count(x => x.IsSuccess));
        var cancel = results.First(x => x.IsSuccess).Value!;
        var winningIndex = Array.FindIndex(results, x => x.IsSuccess) % requests.Length;
        for (var i = 0; i < results.Length; i++)
        {
            if (i % requests.Length == winningIndex) Assert.AreEqual(cancel.Id, results[i].Value?.Id);
            else Assert.AreEqual("mall.order.conflict", results[i].Error?.Code);
        }
        async Task CheckReservationAsync(int expected)
        {
            var row = await query.QuerySingleOrDefaultAsync<PhysicalSkuRow>(PhysicalSql.Sku,
                MallStore.Args(Product, ("Id", cancelledSku.Id)), token);
            Assert.AreEqual(expected, row!.Reserved);
            Assert.AreEqual(0, row.Sold);
            Assert.AreEqual(0, row.Damaged);
            Assert.IsTrue((await service.AuditStockAsync(keeper, warehouse.Id, cancelledSku.Id, token)).Value!.Balanced);
        }
        await CheckReservationAsync(2);
        Assert.AreEqual("Cancelling", (await service.CancelAsync(buyer, cancel.Id, token)).Value!.Status);
        var pending = await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token);
        Assert.HasCount(2, pending);
        foreach (var entry in pending)
        {
            await handler.HandleAsync(new(entry.Id, entry.MessageType, entry.SchemaVersion, entry.TenantId,
                entry.TraceId, entry.OccurredAtUtc), entry.Payload, token);
            await queue.MarkProcessedAsync(entry.Id, entry.LockId, token);
        }
        Assert.AreEqual("Cancelled", (await service.GetAsync(buyer, cancel.Id, token)).Value!.Status);
        // 库存释放后重放胜方，仍须返回原取消单，不能重新预留或再次发布。
        var replay = (await service.PlaceAsync(buyer, requests[winningIndex], token)).Value!;
        Assert.AreEqual(cancel.Id, replay.Id);
        Assert.AreEqual("Cancelled", replay.Status);
        await CheckReservationAsync(0);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        Assert.AreEqual("370", (await points.WalletAsync(author with { Actor = purchaser }, plan, token)).Value!.Available);
        Assert.IsTrue((await points.CheckAsync(author, plan, purchaser, token)).Value!.Balanced);
        await CheckRefundAndReversalAsync(sp, points, author, reviewer, stranger, plan, token);

        var retention = sp.GetRequiredService<PhysicalAddressRetention>();
        Assert.AreEqual(0, await retention.PruneAsync(Product, token));
        clock.UtcNow = clock.UtcNow.AddDays(31);
        Assert.AreEqual(2, await retention.PruneAsync(Product, token));
        Assert.AreEqual(0, await retention.PruneAsync(Product, token));
        Assert.AreEqual(1L, await query.QuerySingleOrDefaultAsync<long>(audit, MallStore.Args(Product,
            ("Id", order.Id), ("OperatorId", operatorId)), token));
    }

    private static async Task CheckRefundAndReversalAsync(IServiceProvider services, PointsService points, Access author,
        Access reviewer, MallWallet wallet, Guid plan, CancellationToken token)
    {
        var user = author with { Actor = wallet.UserId };
        async Task<Guid> GrantAsync(string amount)
        {
            var key = Guid.CreateVersion7();
            var id = (await points.GrantAsync(author, plan, new(key, user.Actor, amount, "测试发放"), token)).Value!.Id;
            Assert.IsTrue((await points.ReviewAsync(reviewer, plan, id, new(key, user.Actor, amount, null, true), false, token)).IsSuccess);
            return id;
        }
        async Task CheckAsync(string available, string debt)
        {
            var current = (await points.WalletAsync(user, plan, token)).Value!;
            Assert.AreEqual(available, current.Available);
            Assert.AreEqual(debt, current.Debt);
            var check = (await points.CheckAsync(author, plan, user.Actor, token)).Value!;
            Assert.IsTrue(check.Balanced && check.BudgetBalanced);
        }

        var original = await GrantAsync("100");
        var charge = new MallCharge(wallet, plan, Guid.CreateVersion7(), 90);
        var delivery = Guid.CreateVersion7();
        var ledger = services.GetRequiredService<IMallLedger>();
        var items = services.GetRequiredService<IMallItemLedger>();
        Assert.IsTrue(await ledger.FreezeAsync(charge, token));
        await items.ConfirmAsync(charge, delivery, 3, token);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => ledger.RefundAsync(charge, delivery, Guid.CreateVersion7(), token));
        await items.RefundUnitAsync(charge, delivery, 2, Guid.CreateVersion7(), token);
        await CheckAsync("40", "0");

        // 已经退回一件后，冲正只挂尚未退回的原消费。其余退件归还追偿抵扣，不重新发放已冲正批次。
        var adjust = new SubmitAdjustment(Guid.CreateVersion7(), user.Actor, original, "测试冲正");
        var reversal = (await points.AdjustAsync(author, plan, adjust, token)).Value!.Id;
        Assert.IsTrue((await points.ReviewAsync(reviewer, plan, reversal,
            new(adjust.RequestId, user.Actor, "100", original, true), true, token)).IsSuccess);
        await CheckAsync("0", "60");
        await GrantAsync("45");
        await CheckAsync("0", "15");
        var firstEvidence = Guid.CreateVersion7();
        await items.RefundUnitAsync(charge, delivery, 3, firstEvidence, token);
        await CheckAsync("15", "0");
        await items.RefundUnitAsync(charge, delivery, 1, Guid.CreateVersion7(), token);
        await items.RefundUnitAsync(charge, delivery, 3, firstEvidence, token);
        await CheckAsync("45", "0");
    }

    /// <summary>先让真实积分账本扣分，再丢弃跨模块回执。</summary>
    private sealed class LostConfirm(IMallItemLedger actual) : IMallItemLedger
    {
        public Task RefundUnitAsync(MallCharge charge, Guid evidenceId, int unitNumber, Guid refundEvidenceId, CancellationToken token) =>
            actual.RefundUnitAsync(charge, evidenceId, unitNumber, refundEvidenceId, token);

        public async Task ConfirmAsync(MallCharge charge, Guid evidenceId, int quantity, CancellationToken token)
        {
            await actual.ConfirmAsync(charge, evidenceId, quantity, token);
            throw new TimeoutException("测试丢弃扣分回执");
        }
    }
}
