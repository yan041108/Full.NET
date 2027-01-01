using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Payments.Connectivity;
using Full.NET.Modules.Payments.Contracts;
using Full.NET.Modules.Payments.Features.SubscriptionBilling;
using Full.NET.Modules.Payments.Persistence;
using Full.NET.Modules.Tenancy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Full.NET.IntegrationTests.Api;

/// <summary>正式双库验证未知退款只能恢复单一原意图，参数冲突不领取、不改版本、不调用渠道。</summary>
[TestClass]
public sealed class PaymentRefundRecoveryMatchApiTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Multiple_refunds_reserve_remaining_amount_and_replay_original_receipts(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.SqlServer ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var channel = new RefundChannel { Unknown = false, AllowMultiple = true };
        await using var factory = new FullNetApiFactory(provider, connection, configureTestServices: services =>
            services.Replace(ServiceDescriptor.Singleton<IWeChatNativePayClient>(channel)));
        await factory.InitializeAsync();
        using var host = factory.CreateClientForHost("localhost");
        host.DefaultRequestHeaders.Authorization = new("Bearer", await IntegrationTestAuthHelper.LoginAsHostUserAsync(host, "admin"));
        var tenant = (await host.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available"))!
            .Single(item => item.Identifier == "acme").Id;
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>();
        var now = DateTimeOffset.UtcNow;
        var merchant = Guid.CreateVersion7();
        var order = Guid.CreateVersion7();
        var workId = Guid.CreateVersion7();
        await commands.ExecuteAsync(PaymentMerchantConfigSql.Insert, P(("Id", merchant), ("TenantId", tenant), ("Name", "partial"),
            ("ChannelKey", "wechat_native"), ("AppId", "test"), ("MerchantId", "test"), ("CertificateSerialNo", "test"),
            ("NotifyUrl", "https://example.com/notify"), ("ReturnUrl", null), ("ApiV3KeyProtected", "test-only"),
            ("PrivateKeyProtected", "test-only"), ("IsDefault", false), ("IsEnabled", true), ("CreatedAtUtc", now),
            ("UpdatedAtUtc", now), ("Version", 1)));
        await commands.ExecuteAsync(PaymentOrderSql.Insert, P(("Id", order), ("TenantId", tenant), ("MerchantConfigId", merchant),
            ("ChannelKey", "wechat_native"), ("OutTradeNo", order.ToString("N")), ("TradeStateKey", "succeeded"), ("AmountMinor", 100L),
            ("Currency", "CNY"), ("Subject", "partial"), ("Description", null), ("CodeUrl", null), ("ProviderTransactionId", "paid"),
            ("FailMessage", null), ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("PaidAtUtc", now), ("Version", 1),
            ("IdempotencyKey", workId), ("RequestHash", new string('A', 64))));
        await commands.ExecuteAsync(SubscriptionFulfillmentSql.Insert, P(("Id", workId), ("SubscriptionId", Guid.CreateVersion7()),
            ("TenantId", tenant), ("BeneficiaryTenantId", tenant), ("MerchantConfigId", merchant), ("AmountMinor", 100L),
            ("Currency", "CNY"), ("EffectiveFromUtc", now), ("EffectiveToUtc", now.AddDays(30)), ("Now", now)));
        var path = $"/api/v1/payments/orders/{order:D}/refunds";
        var totals = $"/api/v1/payments/refunds/orders/{order:D}/totals";
        var first = new CreatePaymentRefundRequest(30L, "partial", Guid.CreateVersion7());
        using var paid = await host.PostAsJsonAsync(path, first);
        Assert.AreEqual(HttpStatusCode.Created, paid.StatusCode);
        var before = await host.GetFromJsonAsync<PaymentRefundTotals>(totals);
        Assert.IsNotNull(before);
        Assert.AreEqual(30L, before.SucceededMinor);
        var second = new CreatePaymentRefundRequest(70L, "remaining", Guid.CreateVersion7());
        var attempts = await Task.WhenAll(host.PostAsJsonAsync(path, second),
            host.PostAsJsonAsync(path, second with { AmountMinor = 80, RequestId = Guid.CreateVersion7() }));
        using var allowed = attempts[0];
        using var rejected = attempts[1];
        Assert.AreEqual(HttpStatusCode.Created, allowed.StatusCode);
        Assert.IsTrue(rejected.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict);
        using var replay = await host.PostAsJsonAsync(path, second);
        Assert.AreEqual(HttpStatusCode.Created, replay.StatusCode);
        Assert.AreEqual((await allowed.Content.ReadFromJsonAsync<PaymentRefundResponse>())!.Id,
            (await replay.Content.ReadFromJsonAsync<PaymentRefundResponse>())!.Id);
        using var changed = await host.PostAsJsonAsync(path, second with { AmountMinor = 69 });
        Assert.AreEqual(HttpStatusCode.Conflict, changed.StatusCode);
        var after = await host.GetFromJsonAsync<PaymentRefundTotals>(totals);
        Assert.IsNotNull(after);
        Assert.AreEqual(100L, after.SucceededMinor);
        Assert.AreEqual(0L, after.InFlightMinor);
        Assert.IsGreaterThan(before.Version, after.Version);
        Assert.AreEqual(2, channel.OutRefundNos.Count);

        var sp = scope.ServiceProvider;
        var serializer = sp.GetRequiredService<IIntegrationEventSerializer>();
        var queue = sp.GetRequiredService<IOutboxStore>();
        var refunds = (await queue.AcquireAsync(25, TimeSpan.FromMinutes(1), default))
            .Where(row => row.MessageType == PaymentRefundSucceededFact.EventType)
            .OrderByDescending(row => serializer.Deserialize<PaymentRefundSucceededFact>(row.Payload).RefundAmountMinor).ToArray();
        Assert.AreEqual(2, refunds.Length);
        var consumer = ActivatorUtilities.CreateInstance<PaymentRefundFactHandler>(sp);
        foreach (var message in refunds) await consumer.HandleAsync(message.Payload, default);
        var work = await sp.GetRequiredService<IQueryExecutor>().QuerySingleOrDefaultAsync<SubscriptionFulfillmentRecord>(
            SubscriptionFulfillmentSql.Find, P(("Id", workId)));
        Assert.IsNotNull(work);
        Assert.AreEqual("ReadyRefund", work.Phase);
        Assert.AreEqual(30L, work.RefundAmountMinor);
        Assert.AreEqual((await paid.Content.ReadFromJsonAsync<PaymentRefundResponse>())!.Id, work.LastRefundId);
    }

    [TestMethod] [DataRow(DatabaseProvider.SqlServer)] [DataRow(DatabaseProvider.MySql)]
    public async Task Unknown_refund_recovery_rejects_changed_intent_and_preserves_original_provider_identity(DatabaseProvider provider)
    {
        var connection = provider == DatabaseProvider.SqlServer ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var channel = new RefundChannel();
        using var factory = new FullNetApiFactory(provider, connection, configureTestServices: services =>
            services.Replace(ServiceDescriptor.Singleton<IWeChatNativePayClient>(channel)));
        await factory.InitializeAsync(); using var host = factory.CreateClientForHost("localhost");
        host.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN");
        host.DefaultRequestHeaders.Authorization = new("Bearer", await IntegrationTestAuthHelper.LoginAsHostUserAsync(host, "admin"));
        var tenant = (await host.GetFromJsonAsync<TenantContextSummary[]>("/api/v1/tenancy/available"))!.Single(item => item.Identifier == "acme").Id;
        await using var scope = factory.Services.CreateAsyncScope(); scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        var commands = scope.ServiceProvider.GetRequiredService<ICommandExecutor>(); var now = DateTimeOffset.UtcNow;
        var merchant = Guid.CreateVersion7(); var order = Guid.CreateVersion7();
        await commands.ExecuteAsync(PaymentMerchantConfigSql.Insert, P(("Id", merchant), ("TenantId", tenant), ("Name", "refund-recovery"),
            ("ChannelKey", "wechat_native"), ("AppId", "test"), ("MerchantId", "test"), ("CertificateSerialNo", "test"),
            ("NotifyUrl", "https://example.com/notify"), ("ReturnUrl", null), ("ApiV3KeyProtected", "test-only"), ("PrivateKeyProtected", "test-only"),
            ("IsDefault", false), ("IsEnabled", true), ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("Version", 1)));
        await commands.ExecuteAsync(PaymentOrderSql.Insert, P(("Id", order), ("TenantId", tenant), ("MerchantConfigId", merchant),
            ("ChannelKey", "wechat_native"), ("OutTradeNo", order.ToString("N")), ("TradeStateKey", "succeeded"), ("AmountMinor", 100L),
            ("Currency", "CNY"), ("Subject", "original"), ("Description", null), ("CodeUrl", null), ("ProviderTransactionId", "original-payment"),
            ("FailMessage", null), ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("PaidAtUtc", now), ("Version", 1),
            ("IdempotencyKey", Guid.CreateVersion7()), ("RequestHash", new string('A', 64))));
        var path = $"/api/v1/payments/orders/{order:D}/refunds";
        using var first = await host.PostAsJsonAsync(path, new CreatePaymentRefundRequest(29, "original"));
        Assert.AreEqual(HttpStatusCode.Conflict, first.StatusCode);
        Assert.AreEqual(PaymentErrorCodes.RefundProviderUnknown, (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        await using var database = MyTasksApiTests.Open(provider, connection); await database.OpenAsync();
        var original = (await scope.ServiceProvider.GetRequiredService<IQueryExecutor>().QueryAsync<PaymentRefundRecord>(
            PaymentRefundSql.ListUnsettledByOrderId, P(("OrderId", order)))).Single();
        var orderVersion = await database.ExecuteScalarAsync<int>("SELECT Version FROM fn_payment_order WHERE Id=@Id", new { Id = order });
        var conflictTitle = "本次退款参数与原退款意图不一致，请核对原退款记录。";
        foreach (var request in new[] { new CreatePaymentRefundRequest(30, "original"), new(29, "changed"), new(null, "original") })
            await AssertConflictAsync(request);
        host.DefaultRequestHeaders.AcceptLanguage.Clear(); host.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");
        conflictTitle = "The refund parameters do not match the original refund intent. Check the original refund record.";
        await AssertConflictAsync(new(30, "original"));
        host.DefaultRequestHeaders.AcceptLanguage.Clear(); host.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN");
        conflictTitle = "本次退款参数与原退款意图不一致，请核对原退款记录。";
        // 持久化所有者元数据损坏也不能把原意图带入其他商户或租户。
        foreach (var field in new[] { "TenantId", "MerchantConfigId", "Currency" })
        {
            if (field == "Currency") await database.ExecuteAsync("UPDATE fn_payment_refund SET Currency='USD' WHERE Id=@Id", new { Id = original.Id });
            else if (field == "TenantId") await database.ExecuteAsync("UPDATE fn_payment_refund SET TenantId=@Other WHERE Id=@Id", new { Id = original.Id, Other = Guid.CreateVersion7() });
            else await database.ExecuteAsync("UPDATE fn_payment_refund SET MerchantConfigId=@Other WHERE Id=@Id", new { Id = original.Id, Other = Guid.CreateVersion7() });
            await AssertConflictAsync(new(29, "original"));
            await database.ExecuteAsync("UPDATE fn_payment_refund SET TenantId=@TenantId,MerchantConfigId=@MerchantConfigId,Currency=@Currency WHERE Id=@Id", original);
        }
        foreach (var state in new[] { "provider_unknown", "processing", "failed" })
        {
            var duplicate = Guid.CreateVersion7();
            await InsertAdditionalRefundAsync(duplicate, state, state == "failed" ? "abnormal-provider-refund" : null);
            await AssertConflictAsync(new(29, "original"));
            await database.ExecuteAsync("DELETE FROM fn_payment_refund WHERE Id=@Id", new { Id = duplicate });
        }
        var historical = Guid.CreateVersion7();
        await InsertAdditionalRefundAsync(historical, "failed", null);
        Assert.AreEqual(orderVersion, await database.ExecuteScalarAsync<int>("SELECT Version FROM fn_payment_order WHERE Id=@Id", new { Id = order }));
        channel.Unknown = false;
        using var recovered = await host.PostAsJsonAsync(path, new CreatePaymentRefundRequest(29, " original "));
        Assert.AreEqual(HttpStatusCode.Created, recovered.StatusCode, await recovered.Content.ReadAsStringAsync());
        var receipt = await recovered.Content.ReadFromJsonAsync<JsonElement>();
        Assert.AreEqual(original.Id, receipt.GetProperty("id").GetGuid()); Assert.AreEqual(original.OutRefundNo, receipt.GetProperty("outRefundNo").GetString());
        Assert.AreEqual("29", receipt.GetProperty("amountMinor").GetString());
        Assert.AreEqual(2, channel.OutRefundNos.Count); Assert.AreEqual(channel.OutRefundNos[0], channel.OutRefundNos[1]);
        Assert.AreEqual(2, await database.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM fn_payment_refund WHERE OrderId=@Id", new { Id = order }));
        Assert.AreEqual(1, await database.ExecuteScalarAsync<int>("SELECT Version FROM fn_payment_refund WHERE Id=@Id", new { Id = historical }));

        Task<int> InsertAdditionalRefundAsync(Guid id, string state, string? providerRefundId) => commands.ExecuteAsync(PaymentRefundSql.Insert,
            P(("Id", id), ("TenantId", tenant), ("OrderId", order), ("MerchantConfigId", merchant), ("OutTradeNo", original.OutTradeNo),
                ("OutRefundNo", id.ToString("N")), ("RefundStateKey", state), ("AmountMinor", 29L), ("Currency", "CNY"), ("Reason", "original"),
                ("ProviderRefundId", providerRefundId), ("FailMessage", null), ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("CompletedAtUtc", null), ("Version", 1)));

        async Task AssertConflictAsync(CreatePaymentRefundRequest body)
        {
            using var response = await host.PostAsJsonAsync(path, body);
            Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode, await response.Content.ReadAsStringAsync());
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.AreEqual(PaymentErrorCodes.RefundRequestConflict, problem.GetProperty("code").GetString());
            Assert.AreEqual(conflictTitle, problem.GetProperty("title").GetString());
            Assert.AreEqual(1, channel.OutRefundNos.Count);
            Assert.AreEqual(original.Version, await database.ExecuteScalarAsync<int>("SELECT Version FROM fn_payment_refund WHERE Id=@Id", new { Id = original.Id }));
        }
    }

    private static Dictionary<string, object?> P(params (string Key, object? Value)[] items) => items.ToDictionary(item => item.Key, item => item.Value);

    private sealed class RefundChannel : IWeChatNativePayClient
    {
        internal bool Unknown = true;
        internal bool AllowMultiple;
        internal List<string> OutRefundNos { get; } = [];
        public Task<WeChatNativePayResult> CreateNativeOrderAsync(PaymentMerchantConfigRecord merchantConfig, string outTradeNo, long amountMinor, string currency, string description, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<WeChatTransactionQueryResult> QueryTransactionByOutTradeNoAsync(PaymentMerchantConfigRecord merchantConfig, string outTradeNo, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<WeChatRefundQueryResult> QueryDomesticRefundAsync(PaymentMerchantConfigRecord merchantConfig, string outRefundNo, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<WeChatRefundResult> CreateDomesticRefundAsync(PaymentMerchantConfigRecord merchantConfig, string outTradeNo, string outRefundNo, long amountMinor, long totalMinor, string currency, string reason, CancellationToken cancellationToken = default)
        {
            Assert.AreEqual(100L, totalMinor);
            Assert.AreEqual("CNY", currency);
            if (AllowMultiple)
                Assert.IsTrue(amountMinor is 30 or 70);
            else
            {
                Assert.AreEqual(29L, amountMinor);
                Assert.AreEqual("original", reason);
            }
            OutRefundNos.Add(outRefundNo); if (Unknown) throw new HttpRequestException("provider response unknown");
            return Task.FromResult(AllowMultiple
                ? WeChatRefundResult.Success("provider-" + outRefundNo, "SUCCESS")
                : WeChatRefundResult.Success("original-provider-refund", "PROCESSING"));
        }
    }
}
