using System.Diagnostics;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.IntegrationTests.NativeAot;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Growth;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features;
using Full.NET.Modules.Tenancy.Persistence;
using Full.NET.Serialization.MemoryPack;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Growth;

[TestClass]
[DoNotParallelize]
public sealed class ReferralInstallmentTests
{
    private const string Product = "referral-product";
    private static readonly SqlStatement PendingMessages = new("test.referral_pending_messages", """
        SELECT Id, MessageType FROM fn_outbox_message
        WHERE TenantId = @TenantId AND ProcessedAtUtc IS NULL AND DeadLetteredAtUtc IS NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MessageOutcome = new("test.referral_message_outcome", """
        SELECT CASE WHEN DeadLetteredAtUtc IS NOT NULL THEN 2 WHEN ProcessedAtUtc IS NOT NULL THEN 1 ELSE 0 END
        FROM fn_outbox_message WHERE TenantId = @TenantId AND Id = @Id
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private sealed record PendingMessage(Guid Id, string MessageType);
    private sealed class Clock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public Task Product_facts_issue_only_deltas_and_a_new_risk_holds_the_remaining_reserve(DatabaseProvider provider) =>
        VerifyAsync(provider);

    internal static async Task VerifyAsync(DatabaseProvider provider, NativeWorkerArtifact? worker = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        if (worker is null)
        {
            var options = new DatabaseOptions { Provider = provider, ConnectionString = connection,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, CommandTimeoutSeconds = 180 };
            await new DbUpMigrationRunner(Options.Create(options), NullLoggerFactory.Instance,
                MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions()).MigrateAsync(token);
        }
        else
        {
            await NativeApiDatabaseBootstrap.BootstrapAsync(provider, connection, token);
        }

        var tenant = Guid.CreateVersion7();
        var inviter = Guid.CreateVersion7();
        var recipient = Guid.CreateVersion7();
        var participant = Guid.CreateVersion7();
        var key = Guid.CreateVersion7();
        // 夹具用过去的日期推进观察事实，使真实 Worker 的系统时钟可以处理早发和最终核销。
        var registered = worker is null
            ? new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero)
            : new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-12).AddHours(12));
        var clock = new Clock(registered);
        var config = Configuration(provider, connection, tenant, inviter, recipient, key);
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(clock).AddSingleton<IConfiguration>(config)
            .AddScoped<CurrentTenantAccessor>()
            .AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<IProductAdmission, ProductAdmissionDirectory>()
            .AddScoped<IProductRegionDirectory, ProductRegionDirectory>()
            .AddScoped<IProductActivationSource, ProductActivationSource>()
            .AddScoped<IProductParticipantDirectory, ProductParticipantDirectory>()
            .AddScoped<IProductReferralMilestoneSource, ProductReferralMilestoneSource>()
            .AddScoped<ProductReferralFeed>()
            .AddScoped<IProductReferralFeed>(sp => sp.GetRequiredService<ProductReferralFeed>())
            .AddScoped<ITenantMemberSelectionDirectory, TenantMemberSelectionDirectory>()
            .AddFullNetDapper(config, "Testing");
        services.AddFullNetMemoryPack();
        new PointsModule().AddServices(services, config);
        PointsModule.AddGrowthRouting(services, true);
        var growth = new GrowthModule();
        growth.AddServices(services, config);
        growth.AddBackgroundServices(services, config);
        await using var host = services.BuildServiceProvider(validateScopes: true);
        await using var scope = host.CreateAsyncScope();
        await using var parallel = host.CreateAsyncScope();
        await using var relay = host.CreateAsyncScope();
        relay.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "referral", "Referral"));
        parallel.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "referral", "Referral"));
        if (worker is not null)
            await AddTenantAsync(relay.ServiceProvider, tenant, registered, token);
        await AddMembersAsync(relay.ServiceProvider, sp, [inviter, recipient], registered, token);

        var product = sp.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single();
        var points = sp.GetRequiredService<PointsService>();
        var author = new Access(tenant, Product, 1, Guid.CreateVersion7(), static () => true);
        var reviewer = author with { Actor = Guid.CreateVersion7() };
        var plan = (await points.OpenAsync(author, new(Guid.CreateVersion7(), "1000", 90), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(reviewer, plan, 1, "Active", token)).IsSuccess);
        var activityDay = registered.Year * 10000 + registered.Month * 100 + registered.Day;
        var binding = new ReferralCommitment(Guid.CreateVersion7(), tenant, Product, plan, Guid.CreateVersion7(),
            inviter, recipient, Guid.CreateVersion7(), 1, activityDay, registered.AddDays(10), 100, 30, 100, 30);
        await SeedBindingAsync(sp.GetRequiredService<PromoterStore>(), binding, participant, registered, token);
        Assert.AreEqual("Reserved", (await points.ReserveReferralAsync(binding, static () => true, true, token)).Value);

        var evidence = sp.GetRequiredService<ProductReferralFeed>();
        var observations = sp.GetRequiredService<ReferralObservations>();
        var dispatcher = sp.GetRequiredService<ReferralSettlementDispatch>();
        var cases = sp.GetRequiredService<ReferralCases>();
        var queue = relay.ServiceProvider.GetRequiredService<IOutboxStore>();
        var reviewerActor = new ProductActor(product, new(reviewer.Actor, tenant, Guid.CreateVersion7(), "stamp", "host",
            $"tenant:{tenant:N}"), static () => true);
        var reader = sp.GetRequiredService<IReferralBudgetReader>();
        var queries = sp.GetRequiredService<IQueryExecutor>();
        var workerSettings = config.AsEnumerable().Where(pair => pair.Key.StartsWith("FullNet:", StringComparison.Ordinal) && pair.Value is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        Task DeliverNextAsync(string type) => worker is null
            ? DeliverAsync(sp, queue, type, token)
            : DeliverWithNativeWorkerAsync(worker, provider, connection, workerSettings, queries, type, token);

        ProductReferralEventInput Fact(string kind, int day, int minute = 0) =>
            new(Guid.CreateVersion7(), recipient, participant, kind, registered.AddDays(day).AddMinutes(minute));
        clock.UtcNow = registered.AddDays(4);
        var core = Fact("CoreTask", 0, 2);
        var first = new ProductReferralBatch(1, 1, [Fact("ContactVerified", 0, 1), core,
            Fact("ActiveDay", 0, 3), Fact("ActiveDay", 1), Fact("ActiveDay", 2)]);
        Assert.IsFalse((await evidence.AppendAsync(Product, Guid.CreateVersion7(), first, token)).IsSuccess);
        Assert.IsFalse((await evidence.AppendAsync(Product, key, first with { SequenceNo = 2 }, token)).IsSuccess);
        var accepted = await evidence.AppendAsync(Product, key, first, token);
        Assert.IsTrue(accepted.IsSuccess);
        Assert.AreEqual(accepted.Value, (await evidence.AppendAsync(Product, key, first, token)).Value);
        Assert.IsFalse((await evidence.AppendAsync(Product, key, first with { Events = [core] }, token)).IsSuccess);
        Assert.IsFalse((await evidence.AppendAsync(Product, key, first with { AdmissionVersion = 2 }, token)).IsSuccess);
        await observations.VerifyDueAsync(product, static () => true, token);
        await DeliverNextAsync(ReferralInstallmentRequested.Type);
        Assert.AreEqual(new ReferralInstallmentProgress(70, 30), await reader.InstallmentsAsync(binding, token));
        Assert.IsNull(await reader.SettlementAsync(binding, token));
        await AssertBudgetAsync(points, author, "100", "30", token);

        clock.UtcNow = registered.AddDays(7).AddHours(1);
        var changedFact = core with { Kind = "AdvancedTask" };
        Assert.IsFalse((await evidence.AppendAsync(Product, key, new(1, 2, [changedFact]), token)).IsSuccess);
        Assert.IsTrue((await evidence.AppendAsync(Product, key, new(1, 2, [Fact("BasicSetup", 6)]), token)).IsSuccess);
        await Task.WhenAll(observations.VerifyDueAsync(product, static () => true, token),
            parallel.ServiceProvider.GetRequiredService<ReferralObservations>().VerifyDueAsync(product, static () => true, token));
        await DeliverNextAsync(ReferralInstallmentRequested.Type);
        Assert.AreEqual(new ReferralInstallmentProgress(80, 30), await reader.InstallmentsAsync(binding, token));
        await AssertBudgetAsync(points, author, "110", "20", token);

        clock.UtcNow = registered.AddDays(8);
        Assert.IsTrue((await evidence.AppendAsync(Product, key, new(1, 3, [Fact("AdvancedTask", 6, 1)]), token)).IsSuccess);
        await observations.VerifyDueAsync(product, static () => true, token);
        var queued = (await queries.QueryAsync<PendingMessage>(PendingMessages, null, token)).Single();
        Assert.AreEqual(ReferralInstallmentRequested.Type, queued.MessageType);

        // 风险晚于候选投递。保留该事件以验证消费者在正式核销前重新读取审核决定。
        clock.UtcNow = clock.UtcNow.AddSeconds(1);
        Assert.IsTrue((await evidence.AppendAsync(Product, key, new(1, 4, [Fact("IdentityConflict", 8)]), token)).IsSuccess);
        await observations.VerifyDueAsync(product, static () => true, token);
        Assert.AreEqual(queued, (await queries.QueryAsync<PendingMessage>(PendingMessages, null, token)).Single());
        Assert.AreEqual("Pending", (await cases.ReviewAsync(reviewerActor, binding.Id, token)).Value!.Status);
        await AssertBudgetAsync(points, author, "110", "20", token);

        clock.UtcNow = binding.HoldUntilUtc.AddSeconds(1);
        Assert.IsTrue((await evidence.AppendAsync(Product, key, new(1, 5, [Fact("ActivityAnomaly", 8)]), token)).IsSuccess);
        await observations.VerifyDueAsync(product, static () => true, token);
        await dispatcher.EnqueueAsync(product, static () => true, token);
        Assert.AreEqual(queued, (await queries.QueryAsync<PendingMessage>(PendingMessages, null, token)).Single());
        Assert.AreEqual("Rejected", (await cases.DecideReviewAsync(reviewerActor, binding.Id,
            new("Reject", "Confirmed independent product risk"), token)).Value!.Status);
        // 先消费风险前已排队的候选，再投递最终结算，避免原单终态掩盖拒绝发放的判断。
        await DeliverNextAsync(ReferralInstallmentRequested.Type);
        await AssertBudgetAsync(points, author, "110", "20", token);
        await dispatcher.EnqueueAsync(product, static () => true, token);
        await DeliverNextAsync(ReferralSettlementRequested.Type);
        var final = await reader.SettlementAsync(binding, token);
        Assert.IsNotNull(final);
        Assert.IsFalse(final.Qualified);
        Assert.AreEqual(80L, final.InviterIssued);
        Assert.AreEqual(30L, final.RecipientIssued);
        await AssertBudgetAsync(points, author, "110", "0", token);
        Assert.AreEqual("80", (await points.WalletAsync(author with { Actor = inviter }, plan, token)).Value!.Available);
        Assert.AreEqual("30", (await points.WalletAsync(author with { Actor = recipient }, plan, token)).Value!.Available);
        var audit = (await points.CheckAsync(author, plan, inviter, token)).Value!;
        Assert.IsTrue(audit.Balanced && audit.BudgetBalanced);
    }

    private static IConfiguration Configuration(DatabaseProvider provider, string connection, Guid tenant, Guid inviter, Guid recipient, Guid key) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(), ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16",
            ["FullNet:Tenancy:Products:0:TenantId"] = tenant.ToString(), ["FullNet:Tenancy:Products:0:Code"] = Product,
            ["FullNet:Tenancy:Products:0:Version"] = "1", ["FullNet:Tenancy:Products:0:Enabled"] = "true",
            ["FullNet:Tenancy:Products:0:Host"] = "test", ["FullNet:Tenancy:Products:0:ClientId"] = "product",
            ["FullNet:Tenancy:Products:0:Users:0"] = inviter.ToString(), ["FullNet:Tenancy:Products:0:Users:1"] = recipient.ToString(),
            ["FullNet:Tenancy:ReferralProducers:0:TenantId"] = tenant.ToString(),
            ["FullNet:Tenancy:ReferralProducers:0:ProductCode"] = Product, ["FullNet:Tenancy:ReferralProducers:0:AdmissionVersion"] = "1",
            ["FullNet:Tenancy:ReferralProducers:0:ApiKeyId"] = key.ToString()
        }).Build();

    private static async Task AddTenantAsync(IServiceProvider host, Guid tenant, DateTimeOffset now, CancellationToken token)
    {
        Assert.AreEqual(1, await host.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantSql.Insert, new
        {
            Id = tenant, Identifier = "referral", Name = "Referral", Domain = "referral.fixture.test",
            IsActive = true, CreatedAtUtc = now, Version = 1, DefaultLocale = "zh-CN", TenantPackageId = (Guid?)null,
            LifecycleStatus = TenantLifecycleStatuses.Active, ProvisioningStatus = TenantProvisioningStatuses.Completed,
            ProvisioningStep = (string?)null,
        }, token));
    }

    private static async Task AddMembersAsync(IServiceProvider host, IServiceProvider tenant, Guid[] users, DateTimeOffset now, CancellationToken token)
    {
        foreach (var user in users)
        {
            var name = user.ToString("N");
            await host.GetRequiredService<ICommandExecutor>().ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(
                user, null, "host", name, name.ToUpperInvariant(), name, "disabled", true, 0, null, "stamp", now, null, 1), token);
            await tenant.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
                ("Id", Guid.CreateVersion7()), ("UserId", user), ("MemberRole", TenantMemberRoles.Member),
                ("Status", TenantMemberStatuses.Active), ("CreatedAtUtc", now), ("UpdatedAtUtc", now), ("Version", 1)), token);
        }
    }

    private static async Task SeedBindingAsync(PromoterStore store, ReferralCommitment item, Guid participant, DateTimeOffset now, CancellationToken token)
    {
        var insert = new SqlStatement("test.seed_referral_installment_origin", """
            INSERT INTO fn_growth_referral (Id, TenantId, ProductCode, UserId, ParticipantId, RegistrationId,
                RegisteredAtUtc, Version, SourceId, BoundAtUtc)
            VALUES (@Id, @TenantId, @ProductCode, @UserId, @ParticipantId, @RegistrationId, @Now, 1, @SourceId, @Now)
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
        Assert.IsTrue(await store.WriteAsync(insert, PromoterStore.Args(Product, ("Id", item.Id), ("UserId", item.RecipientId),
            ("ParticipantId", participant), ("RegistrationId", Guid.CreateVersion7()), ("SourceId", Guid.CreateVersion7()), ("Now", now)), token));
        Assert.IsTrue(await store.WriteAsync(ReferralCommitmentSql.Insert, PromoterStore.Args(Product, ("Id", item.Id),
            ("ProgramId", item.ProgramId), ("CampaignId", item.CampaignId), ("InviterId", item.InviterId), ("RecipientId", item.RecipientId),
            ("InviterParticipantId", item.InviterParticipantId), ("AdmissionVersion", item.AdmissionVersion), ("ActivityDay", item.ActivityDay),
            ("HoldUntilUtc", item.HoldUntilUtc), ("InviterPoints", item.InviterPoints), ("RecipientPoints", item.RecipientPoints),
            ("InviterBudget", item.InviterBudget), ("RecipientBudget", item.RecipientBudget)), token));
    }

    private static async Task DeliverAsync(IServiceProvider sp, IOutboxStore queue, string type, CancellationToken token)
    {
        var message = (await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token)).Single();
        Assert.AreEqual(type, message.MessageType);
        var handler = sp.GetServices<IIntegrationEventHandler>().Single(x => x.EventType == type);
        var context = new IntegrationEventContext(message.Id, message.MessageType, message.SchemaVersion, message.TenantId, message.TraceId, message.OccurredAtUtc);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            handler.HandleAsync(context with { TenantId = Guid.CreateVersion7() }, message.Payload, token));
        await handler.HandleAsync(context, message.Payload, token);
        await handler.HandleAsync(context with { MessageId = Guid.CreateVersion7() }, message.Payload, token);
        await queue.MarkProcessedAsync(message.Id, message.LockId, token);
    }

    private static async Task DeliverWithNativeWorkerAsync(NativeWorkerArtifact artifact, DatabaseProvider provider, string connection,
        IReadOnlyDictionary<string, string?> settings, IQueryExecutor queries, string type, CancellationToken token)
    {
        var message = (await queries.QueryAsync<PendingMessage>(PendingMessages, null, token)).Single();
        Assert.AreEqual(type, message.MessageType);

        // 每段在原件提交后启动进程，确认下一进程能从数据库恢复累计核销结果。
        await using var worker = await NativeWorkerProcessHost.StartAsync(artifact, provider, connection,
            NativeAotTestTimeouts.ProcessStartup, token, additionalSettings: settings);
        var elapsed = Stopwatch.StartNew();
        var state = 0;
        while (elapsed.Elapsed < TimeSpan.FromSeconds(45) && worker.ExitCode is null)
        {
            state = await queries.QuerySingleOrDefaultAsync<int>(MessageOutcome, new { message.Id }, token);
            if (state != 0)
                break;
            await Task.Delay(TimeSpan.FromMilliseconds(150), token);
        }

        Assert.AreEqual(1, state, $"{type} 未写入已处理终态。原生 Worker 日志：{worker.LogFilePath}");
        await worker.StopGracefullyAsync(TimeSpan.FromSeconds(30), token);
        worker.AssertNoFatalMarkersInLogs();
        Assert.AreEqual(0, worker.ExitCode, worker.LogFilePath);
    }

    private static async Task AssertBudgetAsync(PointsService points, Access access, string issued, string reserved, CancellationToken token)
    {
        var plan = (await points.ProgramsAsync(access, token)).Value!.Single();
        Assert.AreEqual(issued, plan.Issued);
        Assert.AreEqual(reserved, plan.Reserved);
    }
}
