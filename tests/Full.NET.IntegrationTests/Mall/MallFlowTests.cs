using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Mall;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Mall.Features;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Mall;

/// <summary>独立数据库中手动控制两段投递顺序。事件来自真实 Outbox，消息重放使用独立事务。</summary>
[TestClass]
[DoNotParallelize]
public sealed class MallFlowTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Single_item_orders_reserve_settle_and_resume_from_persistent_evidence(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        var options = new DatabaseOptions { Provider = provider, ConnectionString = connection,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, CommandTimeoutSeconds = 180 };
        var runner = new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
            MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions());
        await runner.MigrateAsync(token);

        var tenant = Guid.CreateVersion7();
        var user = Guid.CreateVersion7();
        const string product = "education";
        const string prefix = "FullNet:Tenancy:Products:0:";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(), ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16",
            [prefix + "TenantId"] = tenant.ToString(), [prefix + "Code"] = product, [prefix + "Host"] = "test",
            [prefix + "ClientId"] = "mobile", [prefix + "Enabled"] = "true", [prefix + "Version"] = "1",
            [prefix + "Users:0"] = user.ToString()
        }).Build();
        var clock = new SystemClock();
        var secondUser = Guid.CreateVersion7();
        config[prefix + "Users:1"] = secondUser.ToString();
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(clock)
            .AddSingleton<IConfiguration>(config).AddScoped<CurrentTenantAccessor>()
            .AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<ICurrentTenantContextWriter>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<IProductAdmission, ProductAdmissionDirectory>()
            .AddScoped<ITenantMemberSelectionDirectory, TenantMemberSelectionDirectory>()
            .AddFullNetDapper(config, "Testing");
        services.AddFullNetMemoryPack();
        new PointsModule().AddServices(services, config);
        new MallModule().AddServices(services, config);
        new MallModule().AddBackgroundServices(services, config);
        await using var host = services.BuildServiceProvider(validateScopes: true);
        await using var first = host.CreateAsyncScope();
        await using var second = host.CreateAsyncScope();
        await using var relay = host.CreateAsyncScope();
        relay.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var queue = relay.ServiceProvider.GetRequiredService<IOutboxStore>();
        var sp = first.ServiceProvider;
        foreach (var providerScope in new[] { sp, second.ServiceProvider })
            providerScope.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "a", "A"));
        var hostCommands = relay.ServiceProvider.GetRequiredService<ICommandExecutor>();
        foreach (var id in new[] { user, secondUser })
        {
            await hostCommands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(id, null, "host", id.ToString("N"), id.ToString("N").ToUpperInvariant(),
                "Student", "disabled", true, 0, null, "stamp", clock.UtcNow, null, 1), token);
            await sp.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
                ("Id", Guid.CreateVersion7()), ("UserId", id), ("MemberRole", TenantMemberRoles.Member),
                ("Status", TenantMemberStatuses.Active), ("CreatedAtUtc", clock.UtcNow), ("UpdatedAtUtc", clock.UtcNow), ("Version", 1)), token);
        }
        var points = sp.GetRequiredService<PointsService>();
        var author = new Access(tenant, product, 1, Guid.CreateVersion7(), static () => true);
        var reviewer = author with { Actor = Guid.CreateVersion7() };
        var program = (await points.OpenAsync(author, new(Guid.CreateVersion7(), "500", 90), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(reviewer, program, 1, "Active", token)).IsSuccess);
        foreach (var id in new[] { user, secondUser })
        {
            var key = Guid.CreateVersion7();
            var grant = (await points.GrantAsync(author, program, new(key, id, "100", "test"), token)).Value!.Id;
            Assert.IsTrue((await points.ReviewAsync(reviewer, program, grant, new(key, id, "100", null, true), false, token)).IsSuccess);
        }
        var buyer = new MallWallet(tenant, product, user, 1, static () => true);
        var rival = buyer with { UserId = secondUser };
        var mall = sp.GetRequiredService<MallService>();
        var other = second.ServiceProvider.GetRequiredService<MallService>();
        var book = new Publication(Guid.CreateVersion7(), "实践", "并发入门", "正文仅对已兑换账号开放。", "30", 2);
        var sku = (await mall.PublishAsync(buyer, book, token)).Value!.Offer.Id;
        Assert.AreEqual(sku, (await mall.PublishAsync(buyer, book, token)).Value!.Offer.Id);
        Assert.IsFalse((await mall.PublishAsync(buyer, book with { BodyText = "改写" }, token)).IsSuccess);
        Assert.IsEmpty((await mall.CatalogAsync(buyer with { ProductCode = "other" }, 1, token)).Value!);
        var quote = (await mall.QuoteAsync(buyer, new(sku, 1), token)).Value!;
        Assert.AreEqual("100", quote.Balance);
        Assert.IsTrue(quote.Eligible);
        var request = new Checkout(Guid.CreateVersion7(), sku, 1, program, quote.Offer.Version, quote.Offer.Price);
        foreach (var quantity in new[] { 0, 2 })
        {
            Assert.IsFalse((await mall.QuoteAsync(buyer, new(sku, quantity), token)).IsSuccess);
            Assert.IsFalse((await mall.PlaceAsync(buyer, request with { Quantity = quantity }, token)).IsSuccess);
        }
        Assert.IsTrue((await mall.ReviseAsync(buyer, sku, new(1, "40", 2, true), token)).IsSuccess);
        Assert.IsFalse((await mall.PlaceAsync(buyer, request, token)).IsSuccess);
        var order = request with { RequestId = Guid.CreateVersion7(), Price = "40", Version = 2 };
        Assert.IsFalse((await mall.PlaceAsync(buyer with { StillAdmitted = static () => false }, order, token)).IsSuccess);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        var same = await Task.WhenAll(mall.PlaceAsync(buyer, order, token), other.PlaceAsync(buyer, order, token));
        Assert.IsTrue(same.All(x => x.IsSuccess));
        var original = same[0].Value!;
        Assert.AreEqual(original.Id, same[1].Value!.Id);
        Assert.IsFalse((await mall.PlaceAsync(buyer, order with { Price = "41" }, token)).IsSuccess);
        Assert.IsFalse((await mall.PlaceAsync(rival, order, token)).IsSuccess);
        Assert.IsFalse((await mall.PlaceAsync(buyer, order with { RequestId = Guid.CreateVersion7() }, token)).IsSuccess);
        Assert.IsFalse((await mall.ReadAsync(buyer, original.Id, token)).IsSuccess);
        Assert.IsFalse((await mall.ReviseAsync(buyer, sku, new(2, "50", 0, false), token)).IsSuccess);
        Assert.IsTrue((await mall.ReviseAsync(buyer, sku, new(2, "50", 2, false), token)).IsSuccess);
        Assert.IsEmpty((await mall.CatalogAsync(buyer, 1, token)).Value!);
        Assert.AreEqual(1, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single().Reserved);
        var messages = sp.GetServices<IIntegrationEventHandler>().ToArray();
        async Task<OutboxEnvelope> TakeAsync(string type)
        {
            var row = (await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token)).Single();
            Assert.AreEqual(type, row.MessageType);
            Assert.AreEqual(tenant, row.TenantId);
            return row;
        }
        async Task DeliverAsync(OutboxEnvelope row)
        {
            var handler = messages.Single(h => h.EventType == row.MessageType && h.SchemaVersion == row.SchemaVersion);
            var context = new IntegrationEventContext(row.Id, row.MessageType, row.SchemaVersion, row.TenantId, row.TraceId, row.OccurredAtUtc);
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
                handler.HandleAsync(context with { TenantId = Guid.CreateVersion7() }, row.Payload, token));
            await handler.HandleAsync(context, row.Payload, token);
            await handler.HandleAsync(context with { MessageId = Guid.CreateVersion7() }, row.Payload, token);
            await queue.MarkProcessedAsync(row.Id, row.LockId, token);
        }
        // 模拟积分事务提交后回执丢失。第二次投递从相同订单恢复，不能在扣分前泄露正文。
        var message = await TakeAsync(OrderRequested.Type);
        Assert.AreEqual(original.Id, (await mall.UnsettledAsync(rival, 1, token)).Value!.Single().Id);
        Assert.IsEmpty((await mall.UnsettledAsync(rival with { ProductCode = "other" }, 1, token)).Value!);
        Assert.IsFalse((await mall.InspectOrderAsync(rival with { ProductCode = "other" }, original.Id, token)).IsSuccess);
        Assert.AreEqual("Missing", (await mall.InspectOrderAsync(rival, original.Id, token)).Value!.PointsStatus);
        var lostContext = new IntegrationEventContext(message.Id, message.MessageType, message.SchemaVersion, message.TenantId,
            message.TraceId, message.OccurredAtUtc);
        foreach (var freeze in new[] { true, false })
        {
            var handler = ActivatorUtilities.CreateInstance<OrderHandler>(sp,
                new LostReceipt(sp.GetRequiredService<IMallLedger>(), freeze));
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => handler.HandleAsync(lostContext, message.Payload, token));
            var account = (await points.WalletAsync(author with { Actor = user }, program, token)).Value!;
            Assert.AreEqual(freeze ? "40" : "0", account.Frozen);
            if (!freeze)
                Assert.IsFalse((await mall.CancelAsync(buyer, original.Id, token)).IsSuccess);
            Assert.AreEqual("60", account.Available);
            Assert.IsFalse((await mall.ReadAsync(buyer, original.Id, token)).IsSuccess);
        }
        // 仅推进核查服务的时钟，不改变真实消息租约和积分批次的时钟。
        var later = new InspectionClock(clock.UtcNow.AddMinutes(6));
        var desk = ActivatorUtilities.CreateInstance<MallService>(sp, later);
        var desk2 = ActivatorUtilities.CreateInstance<MallService>(second.ServiceProvider, later);
        var check = (await desk.InspectOrderAsync(rival, original.Id, token)).Value!;
        Assert.AreEqual("Granted", check.Order.Status);
        Assert.AreEqual("Consumed", check.PointsStatus);
        Assert.AreEqual("Retry", check.Decision);
        var retryInput = new RetryOrder("Granted", "Consumed", 1, "扣分已提交，核查回执");
        Assert.IsFalse((await mall.RetryOrderAsync(rival, original.Id, retryInput, token)).IsSuccess);
        Assert.IsFalse((await desk.RetryOrderAsync(rival, original.Id, retryInput with { OrderStatus = "Pending" }, token)).IsSuccess);
        Assert.IsFalse((await desk.RetryOrderAsync(rival, original.Id, retryInput with { PointsStatus = "Frozen" }, token)).IsSuccess);
        Assert.IsFalse((await desk.RetryOrderAsync(rival, original.Id, retryInput with { AttemptNo = 2 }, token)).IsSuccess);
        // 即使商品下架，回执也必须完成原价订单。禁用期间保留未决，不误退库存。
        config[prefix + "Enabled"] = "false";
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            messages.Single(x => x.EventType == message.MessageType).HandleAsync(lostContext, message.Payload, token));
        Assert.AreEqual(1, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single().Reserved);
        Assert.AreEqual("Blocked", (await desk.InspectOrderAsync(rival, original.Id, token)).Value!.Decision);
        Assert.IsFalse((await desk.RetryOrderAsync(rival, original.Id, retryInput, token)).IsSuccess);
        config[prefix + "Enabled"] = "true";
        var retries = await Task.WhenAll(desk.RetryOrderAsync(rival, original.Id, retryInput, token),
            desk2.RetryOrderAsync(rival, original.Id, retryInput, token));
        Assert.IsTrue(retries.All(x => x.IsSuccess && x.Value!.AttemptNo == 1));
        var queued = (await desk.InspectOrderAsync(rival, original.Id, token)).Value!;
        Assert.AreEqual("Waiting", queued.Decision);
        Assert.AreEqual(rival.UserId, queued.History.Single().ActorId);
        Assert.IsFalse((await desk.RetryOrderAsync(buyer, original.Id, retryInput, token)).IsSuccess);
        Assert.IsFalse((await desk.RetryOrderAsync(rival, original.Id, retryInput with { Reason = "更改" }, token)).IsSuccess);
        Assert.IsFalse((await desk.RetryOrderAsync(rival, original.Id, retryInput with { AttemptNo = 2 }, token)).IsSuccess);
        await DeliverAsync(await TakeAsync(OrderRequested.Type));
        await DeliverAsync(message);
        Assert.IsTrue((await desk.RetryOrderAsync(rival, original.Id, retryInput, token)).IsSuccess);
        Assert.AreEqual("Closed", (await desk.InspectOrderAsync(rival, original.Id, token)).Value!.Decision);
        Assert.IsEmpty((await desk.UnsettledAsync(rival, 1, token)).Value!);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        Assert.AreEqual("Unread", (await mall.PlaceAsync(buyer, order, token)).Value!.Status);
        Assert.IsFalse((await mall.ReadAsync(buyer, original.Id, token)).IsSuccess);
        Assert.IsFalse((await mall.OpenAsync(rival, original.Id, token)).IsSuccess);
        Assert.AreEqual("Completed", (await mall.OpenAsync(buyer, original.Id, token)).Value!.Status);
        Assert.AreEqual("Completed", (await mall.OpenAsync(buyer, original.Id, token)).Value!.Status);
        Assert.IsFalse((await mall.RefundAsync(buyer, original.Id, token)).IsSuccess);
        Assert.AreEqual(book.BodyText, (await mall.ReadAsync(buyer, original.Id, token)).Value!.Text);
        Assert.IsFalse((await mall.ReadAsync(rival, original.Id, token)).IsSuccess);
        Assert.IsFalse((await mall.ReadAsync(buyer with { ProductCode = "other" }, original.Id, token)).IsSuccess);
        Assert.AreEqual("Completed", (await mall.PlaceAsync(buyer, order, token)).Value!.Status);
        Assert.AreEqual("40", (await mall.OrdersAsync(buyer, 1, token)).Value!.Single().Price);
        Assert.AreEqual(1, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single().Sold);
        Assert.IsTrue((await points.CheckAsync(author, program, user, token)).Value!.Balanced);

        Assert.IsFalse((await mall.CancelAsync(buyer, original.Id, token)).IsSuccess);
        // 两人竞争最后一份。余额不足时拒绝并归还名额，重新报价后同账号可以下单。
        var rare = (await mall.PublishAsync(buyer, book with { RequestId = Guid.CreateVersion7(), Capacity = 1,
            Title = "限量版", Price = "120" }, token)).Value!.Offer;
        var a = new Checkout(Guid.CreateVersion7(), rare.Id, 1, program, rare.Version, rare.Price);
        var b = a with { RequestId = Guid.CreateVersion7() };
        var race = await Task.WhenAll(mall.PlaceAsync(buyer, a, token), other.PlaceAsync(rival, b, token));
        Assert.AreEqual(1, race.Count(x => x.IsSuccess));
        var winner = race[0].IsSuccess ? buyer : rival;
        await DeliverAsync(await TakeAsync(OrderRequested.Type));
        Assert.AreEqual("Declined", (await mall.PlaceAsync(winner, race[0].IsSuccess ? a : b, token)).Value!.Status);
        Assert.AreEqual(1, (await mall.CatalogAsync(winner, 1, token)).Value!.Single().Available);
        Assert.IsTrue((await mall.ReviseAsync(buyer, rare.Id, new(1, "20", 1, true), token)).IsSuccess);
        var retry = a with { Price = "20", Version = 2, RequestId = Guid.CreateVersion7() };
        Assert.IsTrue((await mall.PlaceAsync(winner, retry, token)).IsSuccess);
        await DeliverAsync(await TakeAsync(OrderRequested.Type));
        Assert.AreEqual("Unread", (await mall.PlaceAsync(winner, retry, token)).Value!.Status);
        Assert.AreEqual(0, (await mall.CatalogAsync(winner, 1, token)).Value!.Single().Available);
        Assert.IsTrue((await points.CheckAsync(author, program, winner.UserId, token)).Value!.Balanced);

        // 分别让取消发生在冻结前、冻结已提交但 Worker 尚未登记交付时。第二个连接提交取消。
        var limited = (await mall.PublishAsync(buyer, book with { RequestId = Guid.CreateVersion7(), Capacity = 1,
            Title = "可取消", Price = "10" }, token)).Value!.Offer;
        var owner = author with { Actor = user };
        var before = (await points.WalletAsync(owner, program, token)).Value!.Available;
        var ledger = sp.GetRequiredService<IMallLedger>();
        foreach (var held in new[] { false, true })
        {
            var purchase = new Checkout(Guid.CreateVersion7(), limited.Id, 1, program, limited.Version, limited.Price);
            var pending = (await mall.PlaceAsync(buyer, purchase, token)).Value!;
            var delivery = await TakeAsync(OrderRequested.Type);
            Assert.IsFalse((await other.CancelAsync(rival, pending.Id, token)).IsSuccess);
            Assert.IsFalse((await other.CancelAsync(buyer with { ProductCode = "foreign" }, pending.Id, token)).IsSuccess);
            Assert.IsFalse((await other.CancelAsync(buyer with { StillAdmitted = static () => false }, pending.Id, token)).IsSuccess);
            Assert.AreEqual("Pending", (await mall.PlaceAsync(buyer, purchase, token)).Value!.Status);
            async Task CancelAsync()
            {
                var cancelled = await other.CancelAsync(buyer, pending.Id, token);
                Assert.AreEqual("Cancelling", cancelled.Value!.Status);
            }
            if (held)
            {
                var stale = ActivatorUtilities.CreateInstance<OrderHandler>(sp, new LostReceipt(ledger, false, CancelAsync));
                await stale.HandleAsync(new(delivery.Id, delivery.MessageType, delivery.SchemaVersion, delivery.TenantId,
                    delivery.TraceId, delivery.OccurredAtUtc), delivery.Payload, token);
            }
            else
                await CancelAsync();
            await CancelAsync();
            var close = await TakeAsync(OrderRequested.Type);
            Assert.AreEqual(held ? "10" : "0", (await points.WalletAsync(owner, program, token)).Value!.Frozen);
            Assert.IsFalse((await mall.QuoteAsync(buyer, new(limited.Id, 1), token)).Value!.Eligible);
            var lost = ActivatorUtilities.CreateInstance<OrderHandler>(sp, new LostReceipt(ledger, false));
            await Assert.ThrowsExactlyAsync<TimeoutException>(() => lost.HandleAsync(new(close.Id, close.MessageType,
                close.SchemaVersion, close.TenantId, close.TraceId, close.OccurredAtUtc), close.Payload, token));
            Assert.AreEqual("Cancelling", (await mall.PlaceAsync(buyer, purchase, token)).Value!.Status);
            Assert.AreEqual(1, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single(x => x.Offer.Id == limited.Id).Reserved);
            await DeliverAsync(close);
            await DeliverAsync(delivery);
            Assert.AreEqual("Cancelled", (await mall.CancelAsync(buyer, pending.Id, token)).Value!.Status);
            Assert.IsFalse((await mall.ReadAsync(buyer, pending.Id, token)).IsSuccess);
            var charge = new MallCharge(buyer, program, pending.Id, 10);
            if (!held)
                Assert.IsFalse(await ledger.FreezeAsync(charge, token));
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => ledger.ConfirmAsync(charge, Guid.CreateVersion7(), token));
            Assert.AreEqual(held ? "Released" : "Declined", (await points.RedemptionAsync(owner, pending.Id, token)).Value!.Status);
            Assert.IsTrue((await mall.QuoteAsync(buyer, new(limited.Id, 1), token)).Value!.Eligible);
            var wallet = (await points.WalletAsync(owner, program, token)).Value!;
            Assert.AreEqual("0", wallet.Frozen);
            Assert.AreEqual(before, wallet.Available);
            Assert.IsTrue((await points.CheckAsync(author, program, user, token)).Value!.Balanced);
            Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        }

        // 退分已提交但商城尚未取到回执时，权益已不可用，已售库存及限购仍需保留。
        var sale = new Checkout(Guid.CreateVersion7(), limited.Id, 1, program, limited.Version, limited.Price);
        var unread = (await mall.PlaceAsync(buyer, sale, token)).Value!;
        var issued = await TakeAsync(OrderRequested.Type);
        await DeliverAsync(issued);
        Assert.IsFalse((await mall.RefundAsync(rival, unread.Id, token)).IsSuccess);
        Assert.IsFalse((await mall.RefundAsync(buyer with { ProductCode = "foreign" }, unread.Id, token)).IsSuccess);
        Assert.IsFalse((await mall.RefundAsync(buyer with { StillAdmitted = static () => false }, unread.Id, token)).IsSuccess);
        Assert.AreEqual("Unread", (await mall.PlaceAsync(buyer, sale, token)).Value!.Status);
        var requests = await Task.WhenAll(mall.RefundAsync(buyer, unread.Id, token), other.RefundAsync(buyer, unread.Id, token));
        Assert.IsTrue(requests.All(x => x.IsSuccess && x.Value!.Status == "Refunding"));
        Assert.IsFalse((await mall.OpenAsync(buyer, unread.Id, token)).IsSuccess);
        var refund = await TakeAsync(OrderRequested.Type);
        var timeoutHandler = ActivatorUtilities.CreateInstance<OrderHandler>(sp, new LostReceipt(ledger, false));
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => timeoutHandler.HandleAsync(new(refund.Id, refund.MessageType,
            refund.SchemaVersion, refund.TenantId, refund.TraceId, refund.OccurredAtUtc), refund.Payload, token));
        Assert.AreEqual("Refunded", (await points.RedemptionAsync(owner, unread.Id, token)).Value!.Status);
        Assert.AreEqual(before, (await points.WalletAsync(owner, program, token)).Value!.Available);
        Assert.AreEqual("Refunding", (await mall.RefundAsync(buyer, unread.Id, token)).Value!.Status);
        Assert.IsFalse((await mall.ReadAsync(buyer, unread.Id, token)).IsSuccess);
        Assert.AreEqual(1, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single(x => x.Offer.Id == limited.Id).Sold);
        Assert.IsFalse((await mall.QuoteAsync(buyer, new(limited.Id, 1), token)).Value!.Eligible);
        await DeliverAsync(refund);
        Assert.AreEqual("Refunded", (await mall.RefundAsync(buyer, unread.Id, token)).Value!.Status);
        Assert.IsFalse((await mall.OpenAsync(buyer, unread.Id, token)).IsSuccess);
        Assert.AreEqual(0, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single(x => x.Offer.Id == limited.Id).Sold);
        Assert.IsTrue((await mall.QuoteAsync(buyer, new(limited.Id, 1), token)).Value!.Eligible);
        Assert.AreEqual(1, (await points.EntriesAsync(owner, program, 0, token)).Value!.Count(x => x.EntryKind == "Refunded"));
        Assert.IsTrue((await points.CheckAsync(author, program, user, token)).Value!.Balanced);

        // 同一用户再次兑换，旧订单退分重放不能撤销新权益。首次打开与退分只有一种结论。
        var again = (await mall.PlaceAsync(buyer, sale with { RequestId = Guid.CreateVersion7() }, token)).Value!;
        await DeliverAsync(await TakeAsync(OrderRequested.Type));
        Assert.AreEqual("Refunded", (await mall.RefundAsync(buyer, unread.Id, token)).Value!.Status);
        var choices = await Task.WhenAll(mall.OpenAsync(buyer, again.Id, token), other.RefundAsync(buyer, again.Id, token));
        Assert.AreEqual(1, choices.Count(x => x.IsSuccess));
        if (choices[1].IsSuccess)
            await DeliverAsync(await TakeAsync(OrderRequested.Type));
        Assert.AreEqual(choices[0].IsSuccess, (await mall.ReadAsync(buyer, again.Id, token)).IsSuccess);
        Assert.AreEqual(choices[0].IsSuccess ? 1 : 0, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single(x => x.Offer.Id == limited.Id).Sold);
        Assert.AreEqual(book.BodyText, (await mall.ReadAsync(buyer, original.Id, token)).Value!.Text);
        Assert.IsTrue((await points.CheckAsync(author, program, user, token)).Value!.Balanced);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));

        // 已打开的两笔订单分别验证驳回及批准。本人不能兼任裁决人，待审和驳回不影响原权益。
        var application = new AppealInput("正文与商品描述不符");
        var approve = new AppealDecision("Approve", "核实内容错误，批准退分");
        var reject = new AppealDecision("Reject", "已核对版本，内容与描述一致");
        var rareOrder = (await mall.PlaceAsync(winner, retry, token)).Value!;
        Assert.IsFalse((await mall.SubmitAppealAsync(winner, rareOrder.Id, application, token)).IsSuccess);
        Assert.IsTrue((await mall.OpenAsync(winner, rareOrder.Id, token)).IsSuccess);
        var staff = winner == buyer ? rival : buyer;
        var denied = (await mall.SubmitAppealAsync(winner, rareOrder.Id, application, token)).Value!;
        Assert.IsFalse((await mall.ReviewAppealAsync(winner, denied.Id, approve, token)).IsSuccess);
        Assert.IsFalse((await mall.ReviewAppealAsync(staff, denied.Id, new("Other", "不支持"), token)).IsSuccess);
        Assert.AreEqual("AppealDenied", (await mall.ReviewAppealAsync(staff, denied.Id, reject, token)).Value!.Status);
        Assert.IsFalse((await mall.ReviewAppealAsync(staff, denied.Id, approve, token)).IsSuccess);
        Assert.AreEqual(book.BodyText, (await mall.ReadAsync(winner, rareOrder.Id, token)).Value!.Text);
        Assert.AreEqual(reject.Note, (await mall.GetAppealAsync(winner, rareOrder.Id, token)).Value!.ReviewNote);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));

        Assert.IsFalse((await mall.SubmitAppealAsync(rival, original.Id, application, token)).IsSuccess);
        Assert.IsFalse((await mall.SubmitAppealAsync(buyer, original.Id, new(" "), token)).IsSuccess);
        var duplicates = await Task.WhenAll(mall.SubmitAppealAsync(buyer, original.Id, application, token),
            other.SubmitAppealAsync(buyer, original.Id, application, token));
        Assert.IsTrue(duplicates.All(x => x.IsSuccess));
        var appeal = duplicates[0].Value!;
        Assert.AreEqual(appeal.Id, duplicates[1].Value!.Id);
        Assert.AreEqual("Appealed", appeal.Status);
        Assert.IsFalse((await mall.SubmitAppealAsync(buyer, original.Id, new("改写"), token)).IsSuccess);
        Assert.IsFalse((await mall.GetAppealAsync(rival, original.Id, token)).IsSuccess);
        Assert.IsEmpty((await mall.ListAppealsAsync(rival with { ProductCode = "foreign" }, 1, token)).Value!);
        Assert.AreEqual(appeal.Id, (await mall.ListAppealsAsync(rival, 1, token)).Value!.First().Id);
        Assert.AreEqual(book.BodyText, (await mall.ReadAsync(buyer, original.Id, token)).Value!.Text);
        Assert.IsFalse((await mall.ReviewAppealAsync(rival with { StillAdmitted = static () => false }, appeal.Id, approve, token)).IsSuccess);
        // 先取得裁决权再发现原单准入版本不符，必须连同审核人和结论一起回滚，后续才能批准。
        Assert.IsFalse((await mall.ReviewAppealAsync(rival with { AdmissionVersion = rival.AdmissionVersion + 1 },
            appeal.Id, reject, token)).IsSuccess);
        Assert.AreEqual("Appealed", (await mall.GetAppealAsync(buyer, original.Id, token)).Value!.Status);
        var priorBalance = (await points.WalletAsync(owner, program, token)).Value!.Available;
        var approvals = await Task.WhenAll(mall.ReviewAppealAsync(rival, appeal.Id, approve, token),
            other.ReviewAppealAsync(rival, appeal.Id, approve, token));
        Assert.IsTrue(approvals.All(x => x.IsSuccess && x.Value!.Status == "AppealRefunding"));
        Assert.IsFalse((await mall.ReviewAppealAsync(rival, appeal.Id, reject, token)).IsSuccess);
        Assert.IsFalse((await mall.ReadAsync(buyer, original.Id, token)).IsSuccess);
        var approved = await TakeAsync(OrderRequested.Type);
        await Assert.ThrowsExactlyAsync<TimeoutException>(() => timeoutHandler.HandleAsync(new(approved.Id, approved.MessageType,
            approved.SchemaVersion, approved.TenantId, approved.TraceId, approved.OccurredAtUtc), approved.Payload, token));
        Assert.AreEqual("Refunded", (await desk.InspectOrderAsync(rival, original.Id, token)).Value!.PointsStatus);
        var nextDesk = ActivatorUtilities.CreateInstance<MallService>(sp, new InspectionClock(later.UtcNow.AddMinutes(6)));
        var secondRetry = new RetryOrder("AppealRefunding", "Refunded", 2, "核对已退分回执");
        Assert.IsTrue((await nextDesk.RetryOrderAsync(rival, original.Id, secondRetry, token)).IsSuccess);
        await DeliverAsync(await TakeAsync(OrderRequested.Type));
        await DeliverAsync(approved);
        var finalCheck = (await nextDesk.InspectOrderAsync(rival, original.Id, token)).Value!;
        Assert.AreEqual("Closed", finalCheck.Decision);
        Assert.HasCount(2, finalCheck.History);
        Assert.AreEqual(2, finalCheck.History[0].AttemptNo);
        Assert.AreEqual("AppealRefunded", (await mall.ReviewAppealAsync(rival, appeal.Id, approve, token)).Value!.Status);
        Assert.AreEqual(approve.Note, (await mall.GetAppealAsync(buyer, original.Id, token)).Value!.ReviewNote);
        Assert.IsFalse((await mall.ReadAsync(buyer, original.Id, token)).IsSuccess);
        Assert.AreEqual(1, (await mall.InventoryAsync(buyer, 1, token)).Value!.Single(x => x.Offer.Id == sku).Sold);
        Assert.IsTrue((await mall.ReviseAsync(buyer, sku, new(3, "10", 2, true), token)).IsSuccess);
        Assert.IsFalse((await mall.QuoteAsync(buyer, new(sku, 1), token)).Value!.Eligible);
        Assert.AreEqual(long.Parse(priorBalance, System.Globalization.CultureInfo.InvariantCulture) + 40,
            long.Parse((await points.WalletAsync(owner, program, token)).Value!.Available, System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsTrue((await points.CheckAsync(author, program, user, token)).Value!.Balanced);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
    }

    private sealed record InspectionClock(DateTimeOffset UtcNow) : IClock;

    private sealed class LostReceipt(IMallLedger inner, bool freeze, Func<Task>? afterFreeze = null) : IMallLedger
    {
        public Task<string?> AvailableAsync(MallWallet owner, Guid programId, CancellationToken token) =>
            inner.AvailableAsync(owner, programId, token);

        public Task<string> InspectAsync(MallCharge charge, Guid evidenceId, Guid? refundId, CancellationToken token) =>
            inner.InspectAsync(charge, evidenceId, refundId, token);

        public async Task<bool> FreezeAsync(MallCharge charge, CancellationToken token)
        {
            var held = await inner.FreezeAsync(charge, token);
            if (afterFreeze is not null)
                await afterFreeze();
            return freeze ? throw new TimeoutException() : held;
        }

        public async Task RefundAsync(MallCharge charge, Guid deliveryId, Guid revocationId, CancellationToken token)
        {
            await inner.RefundAsync(charge, deliveryId, revocationId, token);
            throw new TimeoutException();
        }

        public async Task CancelAsync(MallCharge charge, Guid evidenceId, CancellationToken token)
        {
            await inner.CancelAsync(charge, evidenceId, token);
            throw new TimeoutException();
        }

        public async Task ConfirmAsync(MallCharge charge, Guid evidenceId, CancellationToken token)
        {
            await inner.ConfirmAsync(charge, evidenceId, token);
            throw new TimeoutException();
        }
    }
}
