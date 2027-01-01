using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Dapper;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Growth;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Features.Login;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Features.CrossModulePorts;
using Full.NET.Serialization.MemoryPack;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Growth;

[TestClass]
[DoNotParallelize]
public sealed class AdvancedIncentiveTests
{
    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Makeup_and_contribution_award_once_and_consumption_never_reduces_growth(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token) : null;
        var connection = extra?.ConnectionString ?? (provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync());
        var db = new DatabaseOptions { Provider = provider, ConnectionString = connection,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, CommandTimeoutSeconds = 180 };
        var migrator = new DbUpMigrationRunner(Options.Create(db), NullLoggerFactory.Instance,
            MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions());
        await migrator.MigrateAsync(token);
        Assert.AreEqual(0, (await migrator.MigrateAsync(token)).ExecutedScriptCount);

        var tenant = Guid.CreateVersion7();
        var member = Guid.CreateVersion7();
        var author = Guid.CreateVersion7();
        var reviewer = Guid.CreateVersion7();
        const string product = "advanced";
        const string prefix = "FullNet:Tenancy:Products:0:";
        var flags = $"FullNet:Growth:Incentives:{tenant:N}:{product}:";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = provider.ToString(), ["Database:ConnectionString"] = connection,
            ["Database:MySqlGuidStorageMode"] = "Binary16",
            [prefix + "TenantId"] = tenant.ToString(), [prefix + "Code"] = product, [prefix + "Host"] = "test",
            [prefix + "ClientId"] = "mobile", [prefix + "Enabled"] = "true", [prefix + "Version"] = "1",
            [prefix + "Users:0"] = member.ToString(), [prefix + "Users:1"] = author.ToString(), [prefix + "Users:2"] = reviewer.ToString(),
            [flags + "LevelsEnabled"] = "true", [flags + "ContributionsEnabled"] = "true"
        }).Build();
        var clock = new Clock();
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(clock).AddSingleton<IConfiguration>(config)
            .AddScoped<CurrentTenantAccessor>().AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<ICurrentTenantContextWriter>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<IProductAdmission, ProductAdmissionDirectory>()
            .AddScoped<IProductRegionDirectory, ProductRegionDirectory>()
            .AddScoped<IProductLearningSource, ProductLearningSource>()
            .AddScoped<IProductActivationSource, ProductActivationSource>()
            .AddScoped<IProductRegistrationSource, ProductRegistrationSource>()
            .AddScoped<IProductReferralMilestoneSource, ProductReferralMilestoneSource>()
            .AddScoped<IProductReferralFeed, ProductReferralFeed>()
            .AddScoped<IProductParticipantDirectory, ProductParticipantDirectory>()
            .AddScoped<IWorkflowCompletionEvidence, WorkflowCompletionEvidence>()
            .AddScoped<ITenantMemberSelectionDirectory, TenantMemberSelectionDirectory>()
            .AddScoped<IInteractiveLoginEvidence, InteractiveLoginEvidence>()
            .AddFullNetDapper(config, "Testing");
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddFullNetMemoryPack();
        new PointsModule().AddServices(services, config);
        PointsModule.AddGrowthRouting(services, true);
        var module = new GrowthModule();
        module.AddServices(services, config);
        module.AddBackgroundServices(services, config);
        await using var root = services.BuildServiceProvider();
        await using var scope = root.CreateAsyncScope();
        await using var competing = root.CreateAsyncScope();
        await using var relay = root.CreateAsyncScope();
        relay.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var sp = scope.ServiceProvider;
        foreach (var context in new[] { sp, competing.ServiceProvider })
            context.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "advanced", "Advanced"));
        await relay.ServiceProvider.GetRequiredService<ICommandExecutor>().ExecuteAsync(IdentitySql.InsertUser,
            new IdentityUserRecord(member, null, "host", "advanced-member", "ADVANCED-MEMBER", "Member", "disabled", true,
                0, null, "stamp", clock.UtcNow, null, 1), token);
        await sp.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
            ("Id", Guid.CreateVersion7()), ("UserId", member), ("MemberRole", TenantMemberRoles.Member),
            ("Status", TenantMemberStatuses.Active), ("CreatedAtUtc", clock.UtcNow), ("UpdatedAtUtc", clock.UtcNow), ("Version", 1)), token);

        var points = sp.GetRequiredService<PointsService>();
        var owner = new Access(tenant, product, 1, author, static () => true);
        var approver = owner with { Actor = reviewer };
        var program = (await points.OpenAsync(owner, new(Guid.CreateVersion7(), "300", 90), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(approver, program, 1, "Active", token)).IsSuccess);
        var checkin = sp.GetRequiredService<CheckinService>();
        var activePlan = new CurrentPointsProgram(program, true, 2);
        var checkinScope = new CheckinScope(tenant, product, program, member, 1, TimeZoneInfo.Utc, true, static () => true, 2);
        await SubmitAsync(1, 20270101);
        clock.UtcNow = clock.UtcNow.AddDays(1);
        await SubmitAsync(2, 20270102);
        clock.UtcNow = clock.UtcNow.AddDays(2);
        var request = new CheckinInput(Guid.CreateVersion7(), program, 20270103);
        Assert.IsFalse((await checkin.MakeupAsync(checkinScope, request, token)).IsSuccess);
        config[flags + "MakeupsEnabled"] = "true";
        Assert.AreEqual(20270103, (await checkin.CalendarAsync(checkinScope, token)).Value!.MakeupDate);
        var retries = await Task.WhenAll(checkin.MakeupAsync(checkinScope, request, token),
            competing.ServiceProvider.GetRequiredService<CheckinService>().MakeupAsync(checkinScope,
                request with { RequestId = Guid.CreateVersion7() }, token));
        Assert.IsTrue(retries.All(result => result.IsSuccess));
        Assert.AreEqual(retries[0].Value!.Id, retries[1].Value!.Id);
        Assert.AreEqual("8", retries[1].Value!.Amount);
        await SubmitAsync(4, 20270104);
        Assert.IsNull((await checkin.CalendarAsync(checkinScope, token)).Value!.MakeupDate);

        var admission = sp.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single();
        var binding = new SessionBindingSnapshot(member, tenant, Guid.CreateVersion7(), "stamp", "host", $"tenant:{tenant:N}");
        var contribution = sp.GetRequiredService<AdvancedIncentives>();
        var editor = new Participant(admission, activePlan, binding with { UserId = author }, static () => true);
        var checker = editor with { Binding = binding with { UserId = reviewer } };
        var source = new ContributionInput(Guid.CreateVersion7(), member, "Suggestion");
        var registration = await contribution.SubmitAsync(editor, source, token);
        Assert.IsTrue(registration.IsSuccess);
        var id = registration.Value!.Id;
        Assert.AreEqual(id, (await contribution.SubmitAsync(editor, source, token)).Value!.Id);
        Assert.IsFalse((await contribution.SubmitAsync(editor, source with { Kind = "Correction" }, token)).IsSuccess);
        Assert.IsFalse((await contribution.DecideAsync(editor, id, new(true), token)).IsSuccess);
        Assert.IsTrue((await contribution.DecideAsync(checker, id, new(true), token)).IsSuccess);
        Assert.IsTrue((await contribution.DecideAsync(checker, id, new(true), token)).IsSuccess);
        Assert.IsFalse((await contribution.DecideAsync(checker, id, new(false), token)).IsSuccess);

        var queue = relay.ServiceProvider.GetRequiredService<IOutboxStore>();
        var handlers = sp.GetServices<IIntegrationEventHandler>().ToArray();
        var requests = await queue.AcquireAsync(20, TimeSpan.FromMinutes(1), token);
        Assert.AreEqual(5, requests.Count);
        foreach (var message in requests) await DeliverAsync(message);

        var submitted = await queue.AcquireAsync(20, TimeSpan.FromMinutes(1), token);
        Assert.AreEqual(5, submitted.Count);
        var serializer = sp.GetRequiredService<IIntegrationEventSerializer>();
        foreach (var message in submitted)
        {
            var receipt = serializer.Deserialize<GrowthReceipt>(message.Payload);
            await DeliverAsync(message);
            Assert.IsTrue((await points.ReviewAsync(approver, program, receipt.GrantId,
                new(receipt.RewardId, member, receipt.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture), null, true),
                false, token)).IsSuccess);
        }
        foreach (var message in await queue.AcquireAsync(20, TimeSpan.FromMinutes(1), token)) await DeliverAsync(message);
        Assert.AreEqual("Approved", (await contribution.ListAsync(checker, 1, token)).Value!.Single().Status);
        var self = new ProductActor(admission, binding, static () => true);
        var progress = (await contribution.ProgressAsync(self, token)).Value!;
        Assert.AreEqual("14", progress.Experience);
        Assert.AreEqual(2, progress.Level);
        Assert.IsTrue(progress.Achievements.Contains("active-member"));
        var wallet = owner with { Actor = member };
        Assert.AreEqual("47", (await points.WalletAsync(wallet, program, token)).Value!.Available);
        var ledger = sp.GetRequiredService<IMallLedger>();
        var charge = new MallCharge(new(tenant, product, member, 1, static () => true), program, Guid.CreateVersion7(), 11);
        Assert.IsTrue(await ledger.FreezeAsync(charge, token));
        await ledger.ConfirmAsync(charge, Guid.CreateVersion7(), token);
        Assert.AreEqual("36", (await points.WalletAsync(wallet, program, token)).Value!.Available);
        Assert.AreEqual(progress.Experience, (await contribution.ProgressAsync(self, token)).Value!.Experience);

        async Task SubmitAsync(int streak, int day)
        {
            var checkedIn = await checkin.SubmitAsync(checkinScope, new(Guid.CreateVersion7(), program, day), token);
            Assert.IsTrue(checkedIn.IsSuccess);
            Assert.AreEqual(streak, checkedIn.Value!.StreakDay);
        }

        async Task DeliverAsync(OutboxEnvelope row)
        {
            var handler = handlers.Single(item => item.EventType == row.MessageType);
            var context = new IntegrationEventContext(row.Id, row.MessageType, row.SchemaVersion, row.TenantId, row.TraceId, row.OccurredAtUtc);
            await handler.HandleAsync(context, row.Payload, token);
            await handler.HandleAsync(context with { MessageId = Guid.CreateVersion7() }, row.Payload, token);
            await queue.MarkProcessedAsync(row.Id, row.LockId, token);
        }
    }
}
