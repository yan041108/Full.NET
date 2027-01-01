using System.Collections.Concurrent;
using System.Net;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Webhooks.Contracts;
using Full.NET.Modules.Webhooks.Delivery;
using Full.NET.Modules.Webhooks.Features.DeliverWebhooks;
using Full.NET.Modules.Webhooks.Features.DeliverWebhooks.Persistence;
using Full.NET.Modules.Webhooks.Features.ManageWebhookDeliveries;
using Full.NET.Modules.Webhooks.Features.ManageWebhookSubscriptions;
using Full.NET.Modules.Webhooks.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Webhooks;

[TestClass]
[DoNotParallelize]
public sealed class WebhookProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Fanout_and_delivery_preserve_subscription_and_lease_boundaries(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = deadline.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await new WebhookProviderDatabaseScenario().VerifyAsync(factory.Services, token);
    }
}

/// <summary>六库共用真实的扇出、领取及结果事务，接收端由进程内处理器模拟。</summary>
internal sealed class WebhookProviderDatabaseScenario : IClock
{
    private const string EventType = "webhook.dialect.fixture";
    private readonly TenantContext _first = new(Guid.CreateVersion7(), "webhook-a", "Webhook 租户甲");
    private readonly TenantContext _other = new(Guid.CreateVersion7(), "webhook-b", "Webhook 租户乙");
    private readonly WebhookSigningSecretProtector _protector = new(new EphemeralDataProtectionProvider());
    private readonly IOptions<WebhookDeliveryWorkerOptions> _worker = Options.Create(new WebhookDeliveryWorkerOptions { BatchSize = 1 });
    private readonly TestReceiver _receiver = new();
    public DateTimeOffset UtcNow { get; private set; } = new(2025, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = sp.GetRequiredService<ICurrentTenant>();
        var writer = sp.GetRequiredService<ICurrentTenantContextWriter>();
        var query = sp.GetRequiredService<IQueryExecutor>();
        var commands = sp.GetRequiredService<ICommandExecutor>();
        var transaction = sp.GetRequiredService<ICommandTransaction>();
        var ids = sp.GetRequiredService<IIdGenerator>();
        var database = sp.GetRequiredService<IOptions<DatabaseOptions>>();
        var subscriptions = new WebhookSubscriptionManagementService(query, commands, transaction, tenant, _protector, this, ids, database);
        var history = new WebhookDeliveryHistoryQueryService(query, tenant, database, this, _worker);

        writer.SetTenant(_first);
        var first = Read(await subscriptions.CreateAsync(Request("first"), token));
        var second = Read(await subscriptions.CreateAsync(Request("second"), token));
        var stopped = Read(await subscriptions.CreateAsync(Request("stopped"), token));
        Assert.IsFalse(Read(await subscriptions.SetStatusAsync(stopped.Id, new(false, stopped.Version), token)).IsActive);
        writer.SetTenant(_other);
        var foreign = Read(await subscriptions.CreateAsync(Request("foreign"), token));

        writer.SetHost();
        var eventId = ids.NewId();
        var enqueue = new WebhookEventEnqueueService(query, commands, this, ids, database);
        var payload = new WebhookEventEnvelope(EventType, eventId, _first.Id, UtcNow,
            new(ids.NewId(), ids.NewId(), "fixture", ids.NewId().ToString("D")));
        await transaction.ExecuteAsync(async ct =>
        {
            await enqueue.EnqueueAsync(_first.Id, EventType, eventId, payload, ct);
            await enqueue.EnqueueAsync(_first.Id, EventType, eventId, payload, ct);
            return true;
        }, token);

        writer.SetTenant(_first);
        var firstDelivery = Read(await history.ListAsync(first.Id, 1, 1, "pending", token));
        var secondDelivery = Read(await history.ListAsync(second.Id, 1, 1, "pending", token));
        Assert.AreEqual(1L, firstDelivery.Total);
        Assert.AreEqual(eventId, firstDelivery.Items.Single().EventId);
        Assert.AreEqual(1L, secondDelivery.Total);
        var empty = Read(await history.ListAsync(second.Id, 2, 1, "pending", token));
        Assert.AreEqual(1L, empty.Total);
        Assert.IsEmpty(empty.Items);
        Assert.IsEmpty(Read(await history.ListAsync(stopped.Id, 1, 10, null, token)).Items);
        writer.SetTenant(_other);
        Assert.IsEmpty(Read(await history.ListAsync(foreign.Id, 1, 10, null, token)).Items);
        Assert.AreEqual(WebhookErrorCodes.SubscriptionNotFound,
            (await history.GetAsync(first.Id, firstDelivery.Items.Single().Id, token)).Error?.Code);

        Assert.AreEqual(1, await ProcessAsync(services, token));
        Assert.AreEqual(1, await ProcessAsync(services, token));
        Assert.AreEqual(0, await ProcessAsync(services, token));
        writer.SetTenant(_first);
        var current = new[]
        {
            Read(await history.GetAsync(first.Id, firstDelivery.Items.Single().Id, token)),
            Read(await history.GetAsync(second.Id, secondDelivery.Items.Single().Id, token)),
        };
        var delayed = current.Single(item => item.StatusKey == "pending");
        Assert.AreEqual(503, delayed.LastHttpStatus);
        Assert.IsNotNull(delayed.NextAttemptAtUtc);
        UtcNow = delayed.NextAttemptAtUtc.Value;
        var workers = await Task.WhenAll(ProcessAsync(services, token), ProcessAsync(services, token));
        Assert.AreEqual(1, workers.Sum());
        Assert.AreEqual(2, _receiver.Counts[delayed.Id]);
        var retry = Read(await history.ListAttemptsAsync(delayed.SubscriptionId, delayed.Id, 1, 1, token));
        Assert.AreEqual(2L, retry.Total);
        var confirmed = retry.Items.Single();
        Assert.AreEqual("delivered", confirmed.OutcomeKey);
        Assert.AreEqual(true, confirmed.AppliedToDelivery);
        Assert.AreEqual("failed", Read(await history.ListAttemptsAsync(delayed.SubscriptionId, delayed.Id, 2, 1, token)).Items.Single().OutcomeKey);

        writer.SetHost();
        var abandoned = await SeedPendingAsync(commands, first.Id, UtcNow, token);
        await using (var claimant = services.CreateAsyncScope())
        {
            claimant.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            var claimed = (await Processor(claimant.ServiceProvider).ClaimAsync(token)).Single();
            Assert.AreEqual(abandoned, claimed.Id);
        }
        Assert.AreEqual(0, await ProcessAsync(services, token));
        UtcNow = UtcNow.AddSeconds(_worker.Value.LeaseSeconds + 1);
        Assert.AreEqual(1, await ProcessAsync(services, token));
        writer.SetTenant(_first);
        var attemptsAfterRecovery = Read(await history.ListAttemptsAsync(first.Id, abandoned, 1, 10, token));
        CollectionAssert.AreEqual(new[] { "delivered", "unconfirmed" },
            attemptsAfterRecovery.Items.Select(row => row.OutcomeKey).ToArray());

        if (database.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            writer.SetHost();
            await VerifyLockedHeadAsync(services, commands, first.Id, token);
        }

    }

    private async Task VerifyLockedHeadAsync(IServiceProvider services, ICommandExecutor commands, Guid subscription, CancellationToken token)
    {
        var head = new Guid[16];
        for (var index = 0; index < head.Length; index++)
            head[index] = await SeedPendingAsync(commands, subscription, UtcNow.AddMinutes(-2).AddSeconds(index), token);
        var tail = await SeedPendingAsync(commands, subscription, UtcNow, token);
        var scan = new DistributedQueueScanState();
        await using var holding = services.CreateAsyncScope();
        var sp = holding.ServiceProvider;
        sp.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        await sp.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            var rows = await sp.GetRequiredService<IQueryExecutor>().QueryAsync<Guid>(new("test.webhooks.lock_queue_head",
                "SELECT Id FROM fn_webhooks_delivery WHERE SubscriptionId = @Subscription AND Id IN @Ids FOR UPDATE",
                SqlDataScope.HostOnly), new { Subscription = subscription, Ids = head }, ct);
            Assert.HasCount(head.Length, rows);
            using var probe = CancellationTokenSource.CreateLinkedTokenSource(ct);
            probe.CancelAfter(TimeSpan.FromSeconds(15));
            Assert.AreEqual(0, await ProcessAsync(services, probe.Token, scan));
            Assert.IsNotNull(scan.Position);
            Assert.AreEqual(1, await ProcessAsync(services, probe.Token, scan));
            Assert.AreEqual(1, _receiver.Counts[tail]);
            Assert.IsFalse(head.Any(_receiver.Counts.ContainsKey));
            return true;
        }, token);
        Assert.AreEqual(1, await ProcessAsync(services, token, scan));
        Assert.AreEqual(1, _receiver.Counts[head[0]]);
    }

    private async Task<Guid> SeedPendingAsync(ICommandExecutor commands, Guid subscription, DateTimeOffset created, CancellationToken token)
    {
        var id = Guid.CreateVersion7();
        await commands.ExecuteAsync(WebhookDeliverySql.InsertDelivery, new
        {
            Id = id, SubscriptionId = subscription, EventId = Guid.CreateVersion7(), PayloadBody = "{}",
            PayloadDigest = new string('0', 64), Status = WebhookDeliveryStatuses.Pending,
            NextAttemptAtUtc = created, CreatedAtUtc = created, UpdatedAtUtc = created,
        }, token);
        return id;
    }

    private async Task<int> ProcessAsync(IServiceProvider services, CancellationToken token, DistributedQueueScanState? scan = null)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
        return await Processor(sp).ProcessPendingAsync(token, scan);
    }

    private WebhookDeliveryBatchProcessor Processor(IServiceProvider sp) =>
        new(sp.GetRequiredService<IQueryExecutor>(), sp.GetRequiredService<ICommandExecutor>(), sp.GetRequiredService<ICommandTransaction>(),
            _receiver, _protector, this, sp.GetRequiredService<IOptions<DatabaseOptions>>(), _worker,
            NullLogger<WebhookDeliveryBatchProcessor>.Instance, sp.GetRequiredService<IIdGenerator>(), new ActiveTenant(),
            sp.GetRequiredService<IDatabaseAdmissionPriorityScope>());

    private static CreateWebhookSubscriptionRequest Request(string name) =>
        new(EventType, "https://8.8.8.8/" + name, "fixture-webhook-signing-key");

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private sealed class ActiveTenant : ITenantActivityReadPort
    {
        public Task<bool> IsActiveTenantAsync(Guid tenantId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<TenantActivityState> ReadActivityAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(TenantActivityState.Active);
    }

    private sealed class TestReceiver : IHttpClientFactory
    {
        private int _sent;
        internal ConcurrentDictionary<Guid, int> Counts { get; } = new();
        public HttpClient CreateClient(string name) => new(new ResponseHandler(this));

        private sealed class ResponseHandler(TestReceiver owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = Guid.Parse(request.Headers.GetValues("X-FullNet-Delivery-Id").Single());
                owner.Counts.AddOrUpdate(id, 1, (_, count) => count + 1);
                var status = Interlocked.Increment(ref owner._sent) == 1 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.Accepted;
                return Task.FromResult(new HttpResponseMessage(status));
            }
        }
    }
}
