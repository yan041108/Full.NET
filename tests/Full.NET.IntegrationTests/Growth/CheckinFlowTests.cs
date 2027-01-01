using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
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
using Full.NET.Modules.Identity.Features.Login;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Growth;
using Full.NET.Modules.Growth.Persistence;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Features.CrossModulePorts;
using Full.NET.Modules.Growth.Features;
using Full.NET.Modules.Points;
using Full.NET.Modules.Points.Contracts;
using Full.NET.Modules.Points.Features;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features;
using Full.NET.Serialization.MemoryPack;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Growth;

/// <summary>独立数据库中手动控制两段投递顺序。事件来自真实 Outbox，消息重放使用独立事务。</summary>
[TestClass]
[DoNotParallelize]
public sealed class CheckinFlowTests
{
    private const int DaysThroughAppealExpiry = 105;

    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Checkin_reserves_once_ignores_late_pending_and_reports_exhaustion(DatabaseProvider provider)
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
        var clock = new TestClock { UtcNow = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(12)) };
        var services = new ServiceCollection().AddLogging().AddSingleton<IClock>(clock)
            .AddSingleton<IConfiguration>(config).AddScoped<CurrentTenantAccessor>()
            .AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<ICurrentTenantContextWriter>(sp => sp.GetRequiredService<CurrentTenantAccessor>())
            .AddScoped<IProductAdmission, ProductAdmissionDirectory>()
            .AddSingleton<IActiveTenantContextResolver>(new TestRetentionTenant(new(tenant, "a", "A")))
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
        new GrowthModule().AddServices(services, config);
        new GrowthModule().AddBackgroundServices(services, config);
        await using var host = services.BuildServiceProvider(validateScopes: true);
        await using var first = host.CreateAsyncScope();
        await using var second = host.CreateAsyncScope();
        await using var relay = host.CreateAsyncScope();
        relay.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var queue = relay.ServiceProvider.GetRequiredService<IOutboxStore>();
        var sp = first.ServiceProvider;
        foreach (var context in new[] { sp, second.ServiceProvider })
            context.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "a", "A"));
        var hostCommands = relay.ServiceProvider.GetRequiredService<ICommandExecutor>();
        await hostCommands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(user, null, "host", "student", "STUDENT",
            "Student", "disabled", true, 0, null, "stamp", clock.UtcNow, null, 1), token);
        var session = new RefreshSession(Guid.CreateVersion7(), user, Guid.CreateVersion7(), "mobile", new string('b', 64),
            clock.UtcNow.AddHours(1), null, null, null, tenant, clock.UtcNow.AddSeconds(-1), 1) { InteractiveLoginId = Guid.CreateVersion7() };
        await hostCommands.ExecuteAsync(IdentitySql.InsertRefreshSession, session, token);
        await sp.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
            ("Id", Guid.CreateVersion7()), ("UserId", user), ("MemberRole", TenantMemberRoles.Member),
            ("Status", TenantMemberStatuses.Active), ("CreatedAtUtc", clock.UtcNow), ("UpdatedAtUtc", clock.UtcNow), ("Version", 1)), token);
        var logins = sp.GetRequiredService<IInteractiveLoginEvidence>();
        var binding = new SessionBindingSnapshot(user, tenant, session.Id, "stamp", "host", $"tenant:{tenant:N}");
        Assert.IsNull(await logins.FindAsync(binding, "another-client", token));
        var evidence = await logins.FindAsync(binding, "mobile", token);
        Assert.IsNotNull(evidence);
        Assert.AreEqual(session.InteractiveLoginId, evidence.Id);
        var points = sp.GetRequiredService<PointsService>();
        var author = new Access(tenant, product, 1, Guid.CreateVersion7(), static () => true);
        var reviewer = author with { Actor = Guid.CreateVersion7() };
        var program = (await points.OpenAsync(author, new(Guid.CreateVersion7(), "60", 90), token)).Value!.Id;
        Assert.IsTrue((await points.ChangeAsync(reviewer, program, 1, "Active", token)).IsSuccess);
        var programs = sp.GetRequiredService<IPointsProgramReader>();
        Assert.AreEqual(new CurrentPointsProgram(program, true, 2), await programs.GetCurrentAsync(product, 1, token));

        var scope = new CheckinScope(tenant, product, program, user, 1, TimeZoneInfo.Utc, true, static () => true, 2);
        var service = sp.GetRequiredService<CheckinService>();
        var input = new CheckinInput(Guid.CreateVersion7(), program, (await service.CalendarAsync(scope, token)).Value!.Today);
        var checks = 0;
        Assert.IsFalse((await service.SubmitAsync(scope with { StillAdmitted = () => ++checks == 1 }, input, token)).IsSuccess);
        Assert.IsEmpty((await service.CalendarAsync(scope, token)).Value!.Days);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        var pair = await Task.WhenAll(service.SubmitAsync(scope, input, token),
            second.ServiceProvider.GetRequiredService<CheckinService>().SubmitAsync(scope, input with { RequestId = Guid.CreateVersion7() }, token));
        Assert.IsTrue(pair.All(x => x.IsSuccess));
        var checkin = pair[0].Value!;
        Assert.AreEqual(checkin.Id, pair[1].Value!.Id);
        Assert.AreEqual("Submitted", checkin.Status);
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

        var recovery = sp.GetRequiredService<RewardRecovery>();
        var inspectionScope = new ProductActor(sp.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single(),
            binding with { UserId = reviewer.Actor }, static () => true);
        var waiting = (await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Checkin", token)).Value!;
        Assert.AreEqual("Waiting", waiting.Decision);
        var retry = new RecoveryCommand(program, "Checkin", "Submitted", null, 0, "Retry");
        Assert.IsFalse((await recovery.RecoverAsync(inspectionScope, checkin.Id, retry, token)).IsSuccess);
        Assert.IsFalse((await recovery.InspectAsync(inspectionScope, checkin.Id, Guid.CreateVersion7(), "Checkin", token)).IsSuccess);
        Assert.IsFalse((await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Login", token)).IsSuccess);
        var listing = (await recovery.ListAsync(inspectionScope, program, "Checkin", "Submitted", null, token)).Value!;
        Assert.AreEqual(checkin.Id, listing.Items.Single().Id);
        Assert.IsEmpty((await recovery.ListAsync(inspectionScope, program, "Checkin", "Submitted", checkin.Id, token)).Value!.Items);

        // 暂扣第一份消息，验证原件重投与自动投递并存时只预占一次。
        var beforeRetry = clock.UtcNow;
        clock.UtcNow = beforeRetry.AddMinutes(6);
        var delayed = await TakeAsync(GrowthRewardEvents.Requested);
        var revoked = 0;
        Assert.IsFalse((await recovery.RecoverAsync(inspectionScope with { StillAdmitted = () => ++revoked < 3 },
            checkin.Id, retry, token)).IsSuccess);
        var retries = await Task.WhenAll(recovery.RecoverAsync(inspectionScope, checkin.Id, retry, token),
            second.ServiceProvider.GetRequiredService<RewardRecovery>().RecoverAsync(inspectionScope, checkin.Id, retry, token));
        Assert.AreEqual(1, retries.Count(x => x.IsSuccess));
        Assert.IsFalse((await recovery.RecoverAsync(inspectionScope, checkin.Id, retry with { AttemptNo = 1 }, token)).IsSuccess);
        var requeued = await TakeAsync(GrowthRewardEvents.Requested);
        CollectionAssert.AreEqual(delayed.Payload, requeued.Payload);
        await DeliverAsync(requeued);
        await DeliverAsync(delayed);
        var pending = await TakeAsync(GrowthRewardEvents.Changed);
        var serializer = sp.GetRequiredService<IIntegrationEventSerializer>();
        var forged = serializer.Deserialize<GrowthReceipt>(pending.Payload) with { Status = "Approved" };
        var fakeContext = new IntegrationEventContext(pending.Id, pending.MessageType, 1, tenant, null, pending.OccurredAtUtc);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            messages.Single(h => h.EventType == pending.MessageType).HandleAsync(fakeContext, serializer.Serialize(forged), token));
        var item = (await points.ReviewsAsync(reviewer, program, token)).Value!.Single();
        Assert.AreEqual(checkin.Id, item.RequestId);
        Assert.AreEqual("Checkin", item.OperationKind);
        var review = new ReviewRequest(item.RequestId, user, "3", null, true);
        Assert.IsTrue((await points.ReviewAsync(reviewer, program, item.Id, review, false, token)).IsSuccess);
        var sync = new RecoveryCommand(program, "Checkin", "Submitted", "Approved", 1, "Sync");
        var result = (await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Checkin", token)).Value!;
        Assert.AreEqual("Sync", result.Decision);
        Assert.AreEqual("Approved", result.PointsStatus);
        Assert.AreEqual(item.Id, result.GrantId);
        Assert.IsFalse((await recovery.RecoverAsync(inspectionScope, checkin.Id,
            sync with { ExpectedPointsStatus = "Pending" }, token)).IsSuccess);
        Assert.IsTrue((await recovery.RecoverAsync(inspectionScope, checkin.Id, sync, token)).IsSuccess);
        Assert.IsFalse((await recovery.RecoverAsync(inspectionScope, checkin.Id, sync, token)).IsSuccess);
        var aligned = (await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Checkin", token)).Value!;
        Assert.AreEqual("Aligned", aligned.Decision);
        Assert.AreEqual(2, aligned.AttemptNo);
        Assert.AreEqual(reviewer.Actor, aligned.History[0].OperatorId);
        Assert.IsFalse(aligned.Historical);
        Assert.AreEqual(2, aligned.History.Length);
        Assert.AreEqual("Sync", aligned.History[0].ActionCode);
        Assert.AreEqual(aligned.GrantId, aligned.History[0].GrantId);
        Assert.AreEqual("Submitted", aligned.History[0].PreviousStatus);
        Assert.AreEqual("Approved", aligned.History[0].NextStatus);
        Assert.AreEqual("Retry", aligned.History[1].ActionCode);
        Assert.IsNull(aligned.History[1].GrantId);
        var older = (await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Checkin", token, 2)).Value!;
        Assert.AreEqual(2, older.AttemptNo);
        Assert.AreEqual(1, older.History.Single().AttemptNo);
        Assert.IsFalse((await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Checkin", token, 0)).IsSuccess);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        await DeliverAsync(pending);
        clock.UtcNow = beforeRetry;
        Assert.AreEqual("Approved", (await service.CalendarAsync(scope, token)).Value!.Days.Single().Status);
        Assert.AreEqual("3", (await points.WalletAsync(author with { Actor = user }, program, token)).Value!.Available);
        Assert.IsTrue((await points.CheckAsync(reviewer, program, user, token)).Value!.BudgetBalanced);

        var rule = config.GetSection("FullNet:Growth:Tasks:0");
        var workflowVersion = Guid.CreateVersion7();
        rule["TenantId"] = tenant.ToString();
        rule["ProductCode"] = product;
        rule["ProgramId"] = program.ToString();
        rule["TimeZoneId"] = "UTC";
        rule["Enabled"] = "true";
        rule["AdmissionVersion"] = "1";
        rule["Version"] = "7";
        rule["FromUtc"] = "2020-01-01T00:00:00Z";
        rule["UntilUtc"] = "2100-01-01T00:00:00Z";
        rule["LoginClientId"] = "mobile";
        rule["WorkflowDefinitionVersionId"] = workflowVersion.ToString();
        rule["BusinessType"] = "graduation";
        rule["AllowedRegions"] = "CN-SH,CN-BJ";
        var region = config.GetSection("FullNet:Tenancy:ProductRegions:0");
        foreach (var key in new[] { "TenantId", "ProductCode", "AdmissionVersion", "FromUtc", "UntilUtc" })
            region[key] = rule[key];
        region["UserId"] = user.ToString();
        region["RegionCode"] = "CN-BJ";
        region["Verified"] = "true";
        var course = Guid.CreateVersion7();
        rule["LearningCourseId"] = course.ToString();
        var policy = sp.GetRequiredService<DailyTaskRules>().Read().Single();
        var recorder = sp.GetRequiredService<DailyTaskRecorder>();
        var campaigns = sp.GetRequiredService<CampaignService>();
        var configs = sp.GetRequiredService<CampaignStore>();
        var participantScope = sp.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single();
        var editor = new Participant(participantScope, new(program, true, 2), binding with { UserId = author.Actor }, static () => true);
        var approver = editor with { Binding = binding with { UserId = reviewer.Actor } };
        var instant = clock.UtcNow;
        clock.UtcNow = instant.AddDays(-3);
        static string Utc(DateTimeOffset value) => value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var boundary = instant.AddHours(-12);
        var draft = new CampaignDraft(Guid.CreateVersion7(), program, 7, Utc(clock.UtcNow), Utc(boundary), "2", "1", "1", RegionCode: "CN-SH");
        var one = (await campaigns.CreateAsync(editor, draft, token)).Value!;
        Assert.AreEqual(one.Id, (await campaigns.CreateAsync(editor, draft, token)).Value!.Id);
        Assert.IsFalse((await campaigns.CreateAsync(editor, draft with { LoginAmount = "4" }, token)).IsSuccess);
        var firstKey = new CampaignCommand(program, one.VersionNo);
        Assert.IsFalse((await campaigns.ChangeAsync(approver, one.Id, firstKey, CampaignAction.Publish, token)).IsSuccess);
        Assert.IsTrue((await campaigns.ChangeAsync(editor, one.Id, firstKey, CampaignAction.Simulate, token)).IsSuccess);
        Assert.IsFalse((await campaigns.ChangeAsync(editor, one.Id, firstKey, CampaignAction.Publish, token)).IsSuccess);
        Assert.IsTrue((await campaigns.ChangeAsync(approver, one.Id, firstKey, CampaignAction.Publish, token)).IsSuccess);
        var nextRule = new CampaignDraft(Guid.CreateVersion7(), program, 7, Utc(boundary), Utc(instant.AddDays(2)), "3", "4", "6", course, "CN-SH", "LoginWorkflow");
        Assert.IsFalse((await campaigns.CreateAsync(editor, nextRule with { LearningCourseId = Guid.CreateVersion7() }, token)).IsSuccess);
        Assert.IsFalse((await campaigns.CreateAsync(editor, nextRule with { RegionCode = null }, token)).IsSuccess);
        Assert.IsFalse((await campaigns.CreateAsync(editor, nextRule with { RegionCode = "CN-GD" }, token)).IsSuccess);
        var two = (await campaigns.CreateAsync(editor, nextRule, token)).Value!;
        Assert.IsFalse((await campaigns.CreateAsync(editor, nextRule with { RegionCode = "CN-BJ" }, token)).IsSuccess);
        Assert.IsFalse((await campaigns.CreateAsync(editor, nextRule with { StackingMode = "Independent" }, token)).IsSuccess);
        var secondKey = new CampaignCommand(program, two.VersionNo);
        Assert.IsTrue((await campaigns.ChangeAsync(editor, two.Id, secondKey, CampaignAction.Simulate, token)).IsSuccess);
        Assert.AreEqual("Scheduled", (await campaigns.ChangeAsync(approver, two.Id, secondKey, CampaignAction.Publish, token)).Value!.Status);
        Assert.AreEqual(one.VersionNo, (await configs.EffectiveAsync(policy, two.StartsAtUtc.AddSeconds(-1), token))!.VersionNo);
        Assert.AreEqual(two.VersionNo, (await configs.EffectiveAsync(policy, two.StartsAtUtc, token))!.VersionNo);
        clock.UtcNow = instant;
        Assert.IsTrue((await campaigns.ChangeAsync(approver, one.Id, firstKey, CampaignAction.Archive, token)).IsSuccess);
        Assert.IsNull(await recorder.RecordAsync(policy, user, "Login", evidence.Id, evidence.OccurredAtUtc,
            () => true, token, one.VersionNo));
        var loginActor = new Participant(participantScope, new(program, true, 2), binding, static () => true);
        var entryService = sp.GetRequiredService<LoginEntry>();
        var daily = sp.GetRequiredService<DailyTasks>();
        // 当前产品和账号都正确但地域不匹配，不能创建登录凭证、手动确认或后台任务。
        Assert.AreEqual(0, (await daily.CalendarAsync(loginActor, token))!.RuleVersion);
        Assert.IsFalse((await entryService.CaptureAsync(loginActor, token)).Value!.Recorded);
        Assert.IsNull(await daily.ConfirmAsync(loginActor, new(program, two.VersionNo, input.ActivityDate), token));
        Assert.IsNull(await recorder.RecordAsync(policy, user, "Workflow", Guid.CreateVersion7(), instant, () => true, token));
        region["RegionCode"] = "CN-SH";
        var attempts = 0;
        Assert.IsFalse((await entryService.CaptureAsync(loginActor with { StillAdmitted = () => ++attempts == 1 }, token)).IsSuccess);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        Assert.IsFalse((await entryService.CaptureAsync(loginActor with { Plan = new(program, false, 2) }, token)).Value!.Recorded);
        var captures = await Task.WhenAll(entryService.CaptureAsync(loginActor, token),
            second.ServiceProvider.GetRequiredService<LoginEntry>().CaptureAsync(loginActor, token));
        Assert.IsTrue(captures.All(x => x.IsSuccess && x.Value!.Recorded));
        var calendar = await daily.CalendarAsync(loginActor, token);
        Assert.IsTrue(calendar!.LoginQueued);
        Assert.IsTrue(calendar.GroupClaimed);
        Assert.AreEqual("LoginWorkflow", calendar.StackingMode);
        Assert.IsFalse(calendar.WorkflowEnabled);
        Assert.AreEqual("3", calendar.LearningAmount);
        Assert.IsNull(await recorder.RecordAsync(policy, user, "Workflow", Guid.CreateVersion7(), instant, () => true, token));
        Assert.IsFalse(calendar.CanConfirm);
        Assert.IsEmpty(calendar.Days);
        // 过午夜且原始会话已过期后，Worker 只依赖已经核验的产品进入凭证。
        clock.UtcNow = instant.AddDays(1);
        Assert.IsNull(await logins.FindAsync(binding, "mobile", token));
        Assert.IsFalse((await entryService.CaptureAsync(loginActor, token)).Value!.Recorded);
        var gate = sp.GetRequiredService<GrowthSettlement>();
        var loginVersion = (await programs.GetCurrentAsync(product, 1, token))!.Version;
        // 登录已登记、任务尚未生成时也必须拦截。
        Assert.IsFalse(await gate.TrySealAsync(product, program, loginVersion, token));
        var personal = sp.GetRequiredService<MyRewardHistory>();
        var self = new ProductActor(participantScope, binding, static () => true);
        var queued = (await personal.ReadAsync(self, "Login", null, token)).Value!.Items.Single();
        Assert.AreEqual("Queued", queued.Status);
        Assert.IsNull(queued.RewardId);
        Assert.IsNull(queued.Amount);
        Assert.AreEqual(two.VersionNo, queued.RuleVersion);
        var entered = await TakeAsync(LoginEntryRecorded.EventType);
        var originalEntry = serializer.Deserialize<LoginEntryRecorded>(entered.Payload);
        var entryContext = new IntegrationEventContext(entered.Id, entered.MessageType, 1, tenant, null, entered.OccurredAtUtc);
        var entryHandler = messages.Single(x => x.EventType == LoginEntryRecorded.EventType);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => entryHandler.HandleAsync(entryContext,
            serializer.Serialize(originalEntry with { EntryId = Guid.CreateVersion7() }), token));
        config[prefix + "Users:0"] = Guid.CreateVersion7().ToString();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => entryHandler.HandleAsync(entryContext, entered.Payload, token));
        config[prefix + "Users:0"] = user.ToString();
        region["Verified"] = "false";
        await DeliverAsync(entered);
        region["Verified"] = "true";
        Assert.IsFalse(await gate.TrySealAsync(product, program, loginVersion, token));
        var recorded = (await daily.CalendarAsync(loginActor, token))!.Days.Single();
        Assert.AreEqual(calendar.Today, recorded.ActivityDate);
        var saved = (await personal.ReadAsync(self, "Login", null, token)).Value!.Items.Single();
        Assert.AreEqual(recorded.Id, saved.RewardId);
        Assert.AreEqual("Submitted", saved.Status);
        Assert.AreEqual("3", saved.Amount);
        Assert.AreEqual("3", recorded.Amount);
        clock.UtcNow = instant;
        var manual = await daily.ConfirmAsync(loginActor, new(program, two.VersionNo, calendar.Today), token);
        Assert.AreEqual(recorded.Id, manual!.Id);
        var login = await Task.WhenAll(recorder.RecordAsync(policy, user, "Login", evidence.Id, evidence.OccurredAtUtc, () => true, token, two.VersionNo),
            second.ServiceProvider.GetRequiredService<DailyTaskRecorder>().RecordAsync(
                policy, user, "Login", Guid.CreateVersion7(), clock.UtcNow, () => true, token, two.VersionNo));
        Assert.AreEqual(login[0]!.Id, login[1]!.Id);
        var tasks = sp.GetRequiredService<DailyTaskStore>();
        Assert.AreEqual(login[0]!.Id, (await recovery.ListAsync(inspectionScope, program, "Login", "Submitted", null, token)).Value!.Items.Single().Id);
        async Task ApproveAsync(string kind)
        {
            await DeliverAsync(await TakeAsync(GrowthRewardEvents.Requested));
            await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
            var request = (await points.ReviewsAsync(reviewer, program, token)).Value!.Single();
            Assert.AreEqual(kind, request.OperationKind);
            Assert.IsTrue((await points.CheckAsync(reviewer, program, user, token)).Value!.BudgetBalanced);
            Assert.IsTrue((await points.ReviewAsync(reviewer, program, request.Id,
                new(request.RequestId, user, kind == "Workflow" ? "1" : "3", null, true), false, token)).IsSuccess);
            await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
            Assert.AreEqual("Approved", (await tasks.FindAsync(product, request.RequestId, token))!.Status);
        }
        await ApproveAsync("Login");
        var completed = clock.UtcNow.AddDays(-1);
        var instance = Guid.CreateVersion7();
        await SeedCompletionAsync(sp.GetRequiredService<ICommandExecutor>(), tenant, user, workflowVersion, instance, completed, token);
        var sink = sp.GetRequiredService<IWorkflowInstanceCompletedSink>();
        var fact = new WorkflowInstanceCompletedIntegrationEvent(instance, user, "graduation", "a1", completed);
        var envelope = new IntegrationEventContext(Guid.CreateVersion7(), WorkflowNotificationIntegrationEventTypes.InstanceCompleted,
            1, tenant, null, completed);
        await sink.HandleAsync(envelope, fact with { RecipientUserId = reviewer.Actor }, token);
        await sink.HandleAsync(envelope, fact with { BusinessId = "a2" }, token);
        await sink.HandleAsync(envelope with { TenantId = Guid.CreateVersion7() }, fact, token);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        await sink.HandleAsync(envelope, fact, token);
        await sink.HandleAsync(envelope with { MessageId = Guid.CreateVersion7() }, fact, token);
        await ApproveAsync("Workflow");
        var history = await tasks.ListAsync(product, program, user, 20200101, 20991231, token);
        Assert.HasCount(2, history);
        Assert.AreEqual("Workflow", history.Last().Kind);
        Assert.AreEqual(instance, history.Last().SourceId);
        Assert.AreEqual(one.VersionNo, history.Last().RuleVersion);
        Assert.AreEqual(1, history.Last().Amount);
        var pastTask = (await personal.ReadAsync(self, "Workflow", null, token)).Value!.Items.Single();
        Assert.AreEqual("Approved", pastTask.Status);
        Assert.AreEqual(one.VersionNo, pastTask.RuleVersion);
        Assert.AreEqual(two.VersionNo, history.First().RuleVersion);
        Assert.AreEqual(3, history.First().Amount);
        // 学习原件仅来自产品侧。未授权课程、未完成及未准入账号都不能占用当天名额。
        var learning = sp.GetRequiredService<LearningRewards>();
        var completion = config.GetSection("FullNet:Tenancy:LearningCompletions:0");
        completion["Id"] = Guid.CreateVersion7().ToString();
        completion["TenantId"] = tenant.ToString();
        completion["ProductCode"] = product;
        completion["CourseId"] = Guid.CreateVersion7().ToString();
        completion["AdmissionVersion"] = "1";
        completion["UserId"] = user.ToString();
        completion["OccurredAtUtc"] = Utc(instant);
        completion["Completed"] = "true";
        completion["Amount"] = "99";
        await learning.ScanAsync(participantScope, token);
        completion["CourseId"] = course.ToString();
        completion["Completed"] = "false";
        await learning.ScanAsync(participantScope, token);
        completion["Completed"] = "true";
        completion["UserId"] = reviewer.Actor.ToString();
        await learning.ScanAsync(participantScope, token);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        completion["UserId"] = user.ToString();
        Assert.AreEqual("3", (await daily.CalendarAsync(loginActor, token))!.LearningAmount);
        clock.UtcNow = CampaignRow.AtPrecision(instant.AddSeconds(5)).AddTicks(9);
        Assert.IsTrue((await campaigns.ChangeAsync(approver, two.Id, secondKey, CampaignAction.Stop, token)).IsSuccess);
        Assert.IsNull(await configs.EffectiveAsync(policy, clock.UtcNow, token));
        Assert.IsNotNull(await configs.EffectiveAsync(policy, instant, token));
        // 停止前已完成的凭证允许迟到。两个实例扫描、同日第二次完成均只产生一笔申请。
        await Task.WhenAll(learning.ScanAsync(participantScope, token),
            second.ServiceProvider.GetRequiredService<LearningRewards>().ScanAsync(participantScope, token));
        completion["Id"] = Guid.CreateVersion7().ToString();
        await learning.ScanAsync(participantScope, token);
        await ApproveAsync("Learning");
        var learned = (await personal.ReadAsync(self, "Learning", null, token)).Value!.Items.Single();
        Assert.AreEqual("Approved", learned.Status);
        Assert.AreEqual("3", learned.Amount);
        Assert.AreEqual(two.VersionNo, learned.RuleVersion);
        Assert.AreEqual(learned.RewardId, (await recovery.ListAsync(inspectionScope, program, "Learning", "Approved", null, token))
            .Value!.Items.Single().Id);
        Assert.AreEqual(new CampaignBudget(one.Id, program, "1", "0", "1", "0"),
            (await campaigns.BudgetAsync(approver, one.Id, token)).Value);
        Assert.AreEqual(new CampaignBudget(two.Id, program, "6", "0", "6", "0"),
            (await campaigns.BudgetAsync(approver, two.Id, token)).Value);
        Assert.IsFalse((await campaigns.BudgetAsync(approver with { StillAdmitted = static () => false }, two.Id, token)).IsSuccess);
        async Task<CampaignItem> PrepareAsync()
        {
            var thirdDraft = new CampaignDraft(Guid.CreateVersion7(), program, 7, Utc(instant.AddDays(1)), Utc(instant.AddDays(3)), "4", "1", "8", course, "CN-SH");
            var created = (await campaigns.CreateAsync(editor, thirdDraft, token)).Value!;
            var simulation = (await campaigns.ChangeAsync(editor, created.Id,
                new(program, created.VersionNo), CampaignAction.Simulate, token)).Value!;
            Assert.AreEqual("1", simulation.SampleLearning);
            Assert.AreEqual("8", simulation.EstimatedPoints);
            return created;
        }
        var left = await PrepareAsync();
        var right = await PrepareAsync();
        var race = await Task.WhenAll(
            campaigns.ChangeAsync(approver, left.Id, new(program, left.VersionNo), CampaignAction.Publish, token),
            second.ServiceProvider.GetRequiredService<CampaignService>().ChangeAsync(approver, right.Id,
                new(program, right.VersionNo), CampaignAction.Publish, token));
        Assert.AreEqual(1, race.Count(x => x.IsSuccess));
        var page = (await campaigns.ListAsync(approver, null, token)).Value!;
        Assert.HasCount(4, page.Items);
        Assert.AreEqual(1, page.Items.Count(x => x.Status == "Scheduled"));
        var scheduled = page.Items.Single(x => x.Status == "Scheduled");
        Assert.IsTrue((await campaigns.ChangeAsync(approver, scheduled.Id, new(program, scheduled.VersionNo),
            CampaignAction.Stop, token)).IsSuccess);
        var rescheduled = (await campaigns.CreateAsync(editor, nextRule with
        {
            RequestId = Guid.CreateVersion7(), StartsAtUtc = Utc(instant.AddMinutes(5)), BudgetLimit = "4", StackingMode = "Independent"
        }, token)).Value!;
        var rescheduledKey = new CampaignCommand(program, rescheduled.VersionNo);
        Assert.IsTrue((await campaigns.ChangeAsync(editor, rescheduled.Id, rescheduledKey, CampaignAction.Simulate, token)).IsSuccess);
        Assert.IsTrue((await campaigns.ChangeAsync(approver, rescheduled.Id, rescheduledKey, CampaignAction.Publish, token)).IsSuccess);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        // 同日切换活动，登录 3 + 学习 3 已占用 6 分。工作流 4 分超出剩余 3 分，整笔不发。
        clock.UtcNow = instant.AddMinutes(6);
        var excess = await recorder.RecordAsync(policy, user, "Workflow", Guid.CreateVersion7(), clock.UtcNow, () => true, token);
        Assert.AreEqual(4, excess!.Amount);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Requested));
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        Assert.AreEqual("NoBudget", (await tasks.FindAsync(product, excess.Id, token))!.Status);
        Assert.IsEmpty((await points.ReviewsAsync(reviewer, program, token)).Value!);
        // 新活动只有 4 分。登录、学习各 3 分且个人日限尚足，两个连接争用同一活动的最后额度。
        clock.UtcNow = instant.AddDays(1);
        var competingLogin = await recorder.RecordAsync(policy, user, "Login", Guid.CreateVersion7(), clock.UtcNow,
            () => true, token, rescheduled.VersionNo);
        var competingLearning = await recorder.RecordAsync(policy, user, "Learning", Guid.CreateVersion7(), clock.UtcNow,
            () => true, token);
        var requests = await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token);
        Assert.HasCount(2, requests);
        Assert.IsTrue(requests.All(x => x.MessageType == GrowthRewardEvents.Requested));
        async Task<bool> RaceAsync(IServiceProvider services, DailyTaskRow row)
        {
            var verified = await services.GetRequiredService<RewardSource>().VerifyAsync(row.Reward(), token);
            Assert.IsNotNull(verified);
            var result = await services.GetRequiredService<PointsService>().AcceptGrowthAsync(verified, static () => true, token);
            return result.IsSuccess;
        }
        var accepted = await Task.WhenAll(RaceAsync(sp, competingLogin!),
            RaceAsync(second.ServiceProvider, competingLearning!));
        Assert.IsTrue(accepted.Any(x => x));
        // 与真实投递一样用原键重试：胜方不新增预占，冲突方重新核对额度并返回无奖。
        foreach (var message in requests)
            await DeliverAsync(message);
        var receipts = await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token);
        Assert.HasCount(2, receipts);
        foreach (var message in receipts)
            await DeliverAsync(message);
        var finalRows = new[]
        {
            (await tasks.FindAsync(product, competingLogin!.Id, token))!,
            (await tasks.FindAsync(product, competingLearning!.Id, token))!
        };
        var reservedTask = finalRows.Single(x => x.Status == "Pending");
        var declinedTask = finalRows.Single(x => x.Status == "NoBudget");
        async Task RejectTaskAsync(DailyTaskRow row)
        {
            Assert.AreEqual("Pending", row.Status);
            Assert.IsTrue((await points.ReviewAsync(reviewer, program, row.GrantId!.Value,
                new(row.Id, user, row.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture), null, false), false, token)).IsSuccess);
            await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
            Assert.AreEqual("Rejected", (await tasks.FindAsync(product, row.Id, token))!.Status);
        }
        Assert.AreEqual(new CampaignBudget(rescheduled.Id, program, "4", "3", "0", "1"),
            (await campaigns.BudgetAsync(approver, rescheduled.Id, token)).Value);
        await RejectTaskAsync(reservedTask);
        Assert.AreEqual("4", (await campaigns.BudgetAsync(approver, rescheduled.Id, token)).Value!.Remaining);
        var afterRelease = await recorder.RecordAsync(policy, user, "Workflow", Guid.CreateVersion7(), clock.UtcNow,
            () => true, token);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Requested));
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        Assert.AreEqual("0", (await campaigns.BudgetAsync(approver, rescheduled.Id, token)).Value!.Remaining);
        await RejectTaskAsync((await tasks.FindAsync(product, afterRelease!.Id, token))!);
        Assert.AreEqual("NoBudget", (await tasks.FindAsync(product, declinedTask.Id, token))!.Status);
        Assert.AreEqual("0", (await campaigns.BudgetAsync(approver, two.Id, token)).Value!.Remaining);
        clock.UtcNow = instant;
        Assert.AreEqual("10", (await points.WalletAsync(author with { Actor = user }, program, token)).Value!.Available);

        // 两条不同任务在两个连接同时争抢名额。失败回滚不留空占位，驳回奖励也不重开当天名额。
        var grouped = (await campaigns.CreateAsync(editor, nextRule with
        {
            RequestId = Guid.CreateVersion7(), StartsAtUtc = Utc(instant.AddDays(2)),
            EndsAtUtc = Utc(instant.AddDays(4)), StackingMode = "WorkflowLearning"
        }, token)).Value!;
        var groupedKey = new CampaignCommand(program, grouped.VersionNo);
        Assert.IsTrue((await campaigns.ChangeAsync(editor, grouped.Id, groupedKey, CampaignAction.Simulate, token)).IsSuccess);
        Assert.IsTrue((await campaigns.ChangeAsync(approver, grouped.Id, groupedKey, CampaignAction.Publish, token)).IsSuccess);
        clock.UtcNow = instant.AddDays(2);
        var checksBeforeCommit = 0;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => recorder.RecordAsync(policy, user, "Learning",
            Guid.CreateVersion7(), clock.UtcNow, () => ++checksBeforeCommit == 1, token));
        Assert.IsFalse((await daily.CalendarAsync(loginActor, token))!.GroupClaimed);
        var groupRace = await Task.WhenAll(
            recorder.RecordAsync(policy, user, "Workflow", Guid.CreateVersion7(), clock.UtcNow, () => true, token),
            second.ServiceProvider.GetRequiredService<DailyTaskRecorder>().RecordAsync(policy, user, "Learning",
                Guid.CreateVersion7(), clock.UtcNow, () => true, token));
        var claimed = groupRace.Single(x => x is not null)!;
        var groupedDay = (await daily.CalendarAsync(loginActor, token))!;
        Assert.IsTrue(groupedDay.GroupClaimed);
        Assert.IsTrue(groupedDay.LoginEnabled);
        Assert.IsFalse(groupedDay.WorkflowEnabled);
        Assert.AreEqual("0", groupedDay.LearningAmount);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Requested));
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        await RejectTaskAsync((await tasks.FindAsync(product, claimed.Id, token))!);
        Assert.IsNull(await recorder.RecordAsync(policy, user, claimed.Kind == "Learning" ? "Workflow" : "Learning",
            Guid.CreateVersion7(), clock.UtcNow, () => true, token));
        clock.UtcNow = instant;
        var activation = sp.GetRequiredService<ActivationRewards>();
        var productScope = sp.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single();
        var actor = new Participant(productScope, new(program, true, 2), binding, static () => true);
        var activationRule = config.GetSection("FullNet:Growth:ActivationRewards:0");
        foreach (var field in new[] { "TenantId", "ProductCode", "ProgramId", "AdmissionVersion", "Version",
            "TimeZoneId", "FromUtc", "UntilUtc", "Enabled" })
            activationRule[field] = rule[field];
        // 成员、登录及工作流完成均不能代替产品方的首次激活事实。
        await activation.ScanAsync(productScope, token);
        Assert.AreEqual("Unconfirmed", (await activation.StatusAsync(actor, token))!.Status);
        var activationFact = config.GetSection("FullNet:Tenancy:ProductActivations:0");
        var person = config.GetSection("FullNet:Identity:ProductParticipants:0");
        var participant = Guid.CreateVersion7();
        foreach (var entry in new[] { activationFact, person })
        {
            entry["TenantId"] = tenant.ToString();
            entry["ProductCode"] = product;
            entry["UserId"] = user.ToString();
            entry["ParticipantId"] = participant.ToString();
        }
        activationFact["FirstActivation"] = "true";
        activationFact["Id"] = Guid.CreateVersion7().ToString();
        activationFact["AdmissionVersion"] = "1";
        activationFact["OccurredAtUtc"] = clock.UtcNow.AddHours(-1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        person["State"] = "Verified";
        person["ValidUntilUtc"] = "2025-01-01T00:00:00Z";
        await activation.ScanAsync(productScope, token);
        Assert.AreEqual("ReviewRequired", (await activation.StatusAsync(actor, token))!.Status);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        person["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
        await VerifyPromotersAsync(sp, second.ServiceProvider, config, actor, reviewer.Actor, hostCommands,
            async type => await DeliverAsync(await TakeAsync(type)), token);
        await Task.WhenAll(activation.ScanAsync(productScope, token),
            second.ServiceProvider.GetRequiredService<ActivationRewards>().ScanAsync(productScope, token));
        Assert.AreEqual("Submitted", (await activation.StatusAsync(actor, token))!.Status);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Requested));
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        var firstReward = (await points.ReviewsAsync(reviewer, program, token)).Value!.Single();
        Assert.AreEqual(firstReward.RequestId, (await recovery.ListAsync(inspectionScope, program, "Activation", "Pending", null, token)).Value!.Items.Single().Id);
        Assert.AreEqual("Activation", firstReward.OperationKind);
        var approve = new ReviewRequest(firstReward.RequestId, user, "50", null, true);
        Assert.IsFalse(await gate.TrySealAsync(product, program, (await programs.GetCurrentAsync(product, 1, token))!.Version, token));
        person["State"] = "MergePending";
        Assert.AreEqual("ReviewRequired", (await personal.ReadAsync(self, "Activation", null, token)).Value!.Items.Single().Status);
        Assert.IsFalse((await points.ReviewAsync(reviewer, program, firstReward.Id, approve, false, token)).IsSuccess);
        Assert.AreEqual("ReviewRequired", (await activation.StatusAsync(actor, token))!.Status);
        Assert.AreEqual("20", (await points.WalletAsync(author with { Actor = user }, program, token)).Value!.Available);
        person["State"] = "Verified";
        Assert.IsTrue((await points.ReviewAsync(reviewer, program, firstReward.Id, approve, false, token)).IsSuccess);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        Assert.AreEqual("Approved", (await activation.StatusAsync(actor, token))!.Status);
        Assert.AreEqual("70", (await points.WalletAsync(author with { Actor = user }, program, token)).Value!.Available);
        Assert.AreEqual("60", (await points.ProgramsAsync(author, token)).Value!.Single().Issued);
        activationRule["Version"] = "8";
        await activation.ScanAsync(productScope, token);
        // 换号、换业务键、换计划后按参与者拦截，不能读旧钱包或领取第二次。
        var replacement = Guid.CreateVersion7();
        await hostCommands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(replacement, null, "host",
            "returning", "RETURNING", "Returning", "disabled", true, 0, null, "other-stamp", clock.UtcNow, null, 1), token);
        await sp.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
            ("Id", Guid.CreateVersion7()), ("UserId", replacement), ("MemberRole", TenantMemberRoles.Member),
            ("Status", TenantMemberStatuses.Active), ("CreatedAtUtc", clock.UtcNow), ("UpdatedAtUtc", clock.UtcNow), ("Version", 1)), token);
        Assert.IsNotNull(await sp.GetRequiredService<ITenantMemberSelectionDirectory>().FindActiveTenantMemberAsync(replacement, token));
        config[prefix + "Users:1"] = replacement.ToString();
        activationFact["UserId"] = person["UserId"] = replacement.ToString();
        activationFact["Id"] = Guid.CreateVersion7().ToString();
        var refreshed = sp.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single();
        await activation.ScanAsync(refreshed, token);
        var otherProgram = Guid.CreateVersion7();
        activationRule["ProgramId"] = otherProgram.ToString();
        var reentry = actor with { Access = refreshed, Plan = new(otherProgram, true, 2), Binding = binding with { UserId = replacement } };
        Assert.AreEqual(new ActivationStatus("AlreadyUsed", "50", null), await activation.StatusAsync(reentry, token));

        // 新账号和新参与者均不同。归并只保留资格，不向新账号暴露旧原单，也不转移积分。
        var survivor = Guid.CreateVersion7();
        activationFact["ParticipantId"] = person["ParticipantId"] = survivor.ToString();
        person["MergedFrom:0:UserId"] = user.ToString();
        person["MergedFrom:0:ParticipantId"] = participant.ToString();
        var links = sp.GetRequiredService<ActivationIdentities>();
        var proof = sp.GetRequiredService<IProductParticipantDirectory>().Verified(product)[replacement];
        Assert.AreEqual("ReviewRequired", (await activation.StatusAsync(reentry, token))!.Status);
        // 目录已选中该产品，但提交前准入被撤回时，旧账号和新账号的关联必须一起回滚。
        config[prefix + "Enabled"] = "false";
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => activation.ScanAsync(refreshed, token));
        config[prefix + "Enabled"] = "true";
        Assert.IsFalse(await links.MatchesAsync(product, proof, token));
        Assert.IsTrue(await links.MatchesAsync(product, new(new(user, participant), []), token));
        activationRule["ProgramId"] = program.ToString();
        // 先撤下激活事实，证明归并可以独立完成，不以生成奖励为前提。
        activationFact["FirstActivation"] = "false";
        await Task.WhenAll(activation.ScanAsync(refreshed, token),
            second.ServiceProvider.GetRequiredService<ActivationRewards>().ScanAsync(refreshed, token));
        Assert.IsTrue(await links.MatchesAsync(product, proof, token));
        Assert.IsFalse(await links.MatchesAsync("other", proof, token));
        var otherTenant = second.ServiceProvider.GetRequiredService<CurrentTenantAccessor>();
        otherTenant.SetTenant(new(Guid.CreateVersion7(), "b", "B"));
        Assert.IsFalse(await second.ServiceProvider.GetRequiredService<ActivationIdentities>().MatchesAsync(product, proof, token));
        otherTenant.SetTenant(new(tenant, "a", "A"));
        Assert.IsFalse(await links.MatchesAsync(product, new(new(user, participant), []), token));
        Assert.IsFalse(await links.MatchesAsync(product, new(new(replacement, survivor), []), token));
        Assert.AreEqual(new ActivationStatus("AlreadyUsed", "50", null), await activation.StatusAsync(reentry, token));
        activationFact["FirstActivation"] = "true";
        await activation.ScanAsync(refreshed, token);
        Assert.IsNull(await sp.GetRequiredService<ActivationStore>().MineAsync(product, replacement, token));
        Assert.AreEqual("70", (await points.WalletAsync(author with { Actor = user }, program, token)).Value!.Available);
        // 模拟旧实例仅持有独立身份映射。即便产品事实仍有效，旧配置也不能拆掉已归并的关系。
        person["ProductCode"] = "offline";
        var stale = config.GetSection("FullNet:Identity:ProductParticipants:1");
        foreach (var key in new[] { "TenantId", "ParticipantId", "UserId", "State", "ValidUntilUtc" })
            stale[key] = person[key];
        stale["ProductCode"] = product;
        await activation.ScanAsync(refreshed, token);
        Assert.AreEqual("ReviewRequired", (await activation.StatusAsync(reentry with { Plan = actor.Plan }, token))!.Status);
        stale["ProductCode"] = "old";
        person["ProductCode"] = product;
        person["MergedFrom:1:UserId"] = Guid.CreateVersion7().ToString();
        person["MergedFrom:1:ParticipantId"] = Guid.CreateVersion7().ToString();
        Assert.AreEqual("ReviewRequired", (await activation.StatusAsync(reentry, token))!.Status);
        await activation.ScanAsync(refreshed, token);
        proof = sp.GetRequiredService<IProductParticipantDirectory>().Verified(product)[replacement];
        Assert.IsTrue(await links.MatchesAsync(product, proof, token));
        Assert.AreEqual(new ActivationStatus("AlreadyUsed", "50", null), await activation.StatusAsync(reentry, token));
        Assert.IsNull(await sp.GetRequiredService<ActivationStore>().MineAsync(product, replacement, token));
        activationRule["ProgramId"] = otherProgram.ToString();
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        Assert.IsTrue((await points.CheckAsync(reviewer, program, user, token)).Value!.BudgetBalanced);

        clock.UtcNow = clock.UtcNow.AddDays(1);
        Assert.IsNull(await logins.FindAsync(binding, "mobile", token));
        var next = (await service.CalendarAsync(scope, token)).Value!;
        Assert.IsFalse((await service.SubmitAsync(scope, input with { RequestId = Guid.CreateVersion7() }, token)).IsSuccess);
        Assert.IsTrue((await service.SubmitAsync(scope, new(Guid.CreateVersion7(), program, next.Today), token)).IsSuccess);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Requested));
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        var exhausted = (await service.CalendarAsync(scope, token)).Value!;
        Assert.AreEqual("NoBudget", exhausted.Days.First().Status);
        Assert.AreEqual(2, exhausted.StreakDay);
        clock.UtcNow = clock.UtcNow.AddDays(1);
        var third = (await service.CalendarAsync(scope, token)).Value!;
        Assert.IsTrue((await service.SubmitAsync(scope, new(Guid.CreateVersion7(), program, third.Today), token)).IsSuccess);
        config[prefix + "Enabled"] = "false";
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Requested));
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        config[prefix + "Enabled"] = "true";
        if (provider is DatabaseProvider.SqlServer or DatabaseProvider.MySql)
        {
            // 模拟脚本已执行而迁移日志缺失，再执行一次必须保留所有已签凭证及其终态。
            await using DbConnection db = provider == DatabaseProvider.SqlServer
                ? new SqlConnection(connection) : new MySqlConnection(connection);
            await db.OpenAsync(token);
            foreach (var script in new[] { "401_GrowthCheckin", "404_GrowthActivation", "405_GrowthCampaigns", "406_GrowthRecovery", "407_GrowthLoginEntry", "408_GrowthSettlement", "409_GrowthActivationIdentity", "410_GrowthMergeCases", "411_GrowthLearning", "413_GrowthCampaignBudget", "415_GrowthEligibility" })
            {
                await using var command = db.CreateCommand();
                await using var stream = typeof(DbUpMigrationRunner).Assembly.GetManifestResourceStream(
                    $"Full.NET.Migrations.DbUp.Migrations.{provider}.{script}.sql");
                Assert.IsNotNull(stream);
                using var reader = new StreamReader(stream);
                var sql = await reader.ReadToEndAsync(token);
                var batches = provider == DatabaseProvider.SqlServer
                    ? new DbUp.SqlServer.SqlConnectionManager(connection).SplitScriptIntoCommands(sql)
                    : new DbUp.MySql.MySqlConnectionManager(connection).SplitScriptIntoCommands(sql);
                foreach (var batch in batches)
                {
                    command.CommandText = batch;
                    await command.ExecuteNonQueryAsync(token);
                }
            }
            Assert.AreEqual("LoginWorkflow", (await configs.FindAsync(product, two.Id, token))!.StackingMode);
            Assert.AreEqual("CN-SH", (await configs.FindAsync(product, two.Id, token))!.RegionCode);
            Assert.AreEqual(6L, (await configs.FindAsync(product, two.Id, token))!.BudgetLimit);
            Assert.AreEqual(course, (await configs.FindAsync(product, two.Id, token))!.LearningCourseId);
            Assert.AreEqual("Archived", (await configs.FindAsync(product, one.Id, token))!.Status);
            Assert.AreEqual(evidence.Id, (await sp.GetRequiredService<LoginEntryStore>()
                .FindAsync(product, originalEntry.EntryId, token))!.SourceId);
            Assert.AreEqual(2, (await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Checkin", token)).Value!.AttemptNo);
            var preserved = await sp.GetRequiredService<ActivationStore>().MineAsync(product, user, token);
            Assert.IsNotNull(preserved);
            Assert.AreEqual(firstReward.Id, preserved.GrantId);
            Assert.AreEqual("Approved", preserved.Status);
            Assert.IsTrue(await links.MatchesAsync(product, proof, token));
        }
        var restored = (await service.CalendarAsync(scope, token)).Value!.Days;
        Assert.HasCount(3, restored);
        Assert.AreEqual(checkin.Id, restored.Last().Id);
        Assert.AreEqual("Approved", restored.Last().Status);
        var stopped = restored.First();
        Assert.AreEqual("Unavailable", stopped.Status);
        Assert.AreEqual("8", stopped.Amount);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        // 在隔离库模拟长时间停投。按真实冷却期追加处置，跨页后仍按最新序号防重。
        clock.UtcNow = clock.UtcNow.AddDays(1);
        var fourth = (await service.CalendarAsync(scope, token)).Value!;
        var backlog = (await service.SubmitAsync(scope, new(Guid.CreateVersion7(), program, fourth.Today), token)).Value!;
        for (var index = 0; index < 21; index++)
        {
            clock.UtcNow = clock.UtcNow.AddMinutes(6);
            Assert.IsTrue((await recovery.RecoverAsync(inspectionScope, backlog.Id, retry with { AttemptNo = index }, token)).IsSuccess);
        }
        var latest = (await recovery.InspectAsync(inspectionScope, backlog.Id, program, "Checkin", token)).Value!;
        Assert.AreEqual(20, latest.History.Length);
        Assert.AreEqual(21, latest.History[0].AttemptNo);
        Assert.AreEqual(2, latest.NextBefore);
        var earliest = (await recovery.InspectAsync(inspectionScope, backlog.Id, program, "Checkin", token, latest.NextBefore)).Value!;
        Assert.AreEqual(1, earliest.History.Single().AttemptNo);
        Assert.AreEqual(21, earliest.AttemptNo);
        Assert.IsNull(earliest.NextBefore);
        Assert.AreEqual("Waiting", earliest.Decision);

        var version = (await points.ProgramsAsync(author, token)).Value!.Single().Version;
        Assert.IsTrue((await points.ChangeAsync(author, program, version, "Paused", token)).IsSuccess);
        Assert.AreEqual(new CurrentPointsProgram(program, false, version + 1), await programs.GetCurrentAsync(product, 1, token));
        // 结算日较晚的申诉补差批次也到期后，才能完成原计划清算和归档。
        clock.UtcNow = clock.UtcNow.AddDays(DaysThroughAppealExpiry);
        Assert.IsTrue(await points.ExpireAsync(product, static () => true, token) > 0);
        Assert.IsTrue((await points.CheckAsync(reviewer, program, user, token)).Value!.BudgetBalanced);
        Assert.AreEqual(RewardProgramScope.Current, await programs.GetRewardScopeAsync(product, program, token));
        var successor = (await points.OpenAsync(author, new(Guid.CreateVersion7(), "120", 90), token)).Value!.Id;
        Assert.IsNull(await programs.GetRewardScopeAsync(product, successor, token));
        Assert.IsNull(await programs.GetRewardScopeAsync("another", program, token));
        var blocked = await points.SwitchAsync(reviewer, successor, new(program, version + 1, 1), token);
        Assert.IsFalse(blocked.IsSuccess);
        Assert.AreEqual("points.growth.unsettled", blocked.Error?.Code);
        Assert.IsFalse((await points.ChangeAsync(author, program, version + 1, "Clearing", token)).IsSuccess);
        Assert.AreEqual(program, (await programs.GetCurrentAsync(product, 1, token))!.Id);
        // 积分已受理但回执尚未同步时仍不得切换。所有重投共用一个原件。
        var backlogMessages = await queue.AcquireAsync(50, TimeSpan.FromMinutes(1), token);
        Assert.HasCount(22, backlogMessages);
        foreach (var request in backlogMessages)
            await DeliverAsync(request);
        Assert.IsFalse((await points.ChangeAsync(author, program, version + 1, "Clearing", token)).IsSuccess);
        await DeliverAsync(await TakeAsync(GrowthRewardEvents.Changed));
        // 新计划版本不符导致积分事务回滚，旧版停止写入，重试可复用同一清算版本。
        // 第二连接持有尚未结束的写事务时，清算不能越过该写入。
        var writerReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWriter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = second.ServiceProvider.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            var admitted = await second.ServiceProvider.GetRequiredService<GrowthSettlement>()
                .EnterAsync(product, program, version, ct);
            writerReady.SetResult();
            await releaseWriter.Task.WaitAsync(ct);
            return admitted;
        }, token);
        await writerReady.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        var switching = points.SwitchAsync(reviewer, successor, new(program, version + 1, 99), token);
        try
        {
            Assert.AreNotSame(switching, await Task.WhenAny(switching, Task.Delay(200, token)));
        }
        finally { releaseWriter.TrySetResult(); }
        Assert.IsTrue(await held);
        Assert.IsFalse((await switching).IsSuccess);
        var oldDay = (await service.CalendarAsync(scope, token)).Value!.Today;
        Assert.IsFalse((await service.SubmitAsync(scope, new(Guid.CreateVersion7(), program, oldDay), token)).IsSuccess);
        Assert.IsTrue((await points.SwitchAsync(reviewer, successor, new(program, version + 1, 1), token)).IsSuccess);
        Assert.IsFalse((await service.SubmitAsync(scope, new(Guid.CreateVersion7(), program, oldDay), token)).IsSuccess);
        Assert.IsEmpty(await queue.AcquireAsync(10, TimeSpan.FromMinutes(1), token));
        Assert.AreEqual(RewardProgramScope.Historical, await programs.GetRewardScopeAsync(product, program, token));
        Assert.AreEqual(RewardProgramScope.Current, await programs.GetRewardScopeAsync(product, successor, token));
        // 模拟切换后仍在原签到活动日。新计划看不到旧签到，也不能再次取得当天基础分。
        var switchedAt = clock.UtcNow;
        clock.UtcNow = instant;
        var switchedScope = scope with { ProgramId = successor, ProgramVersion = (await programs.GetCurrentAsync(product, 1, token))!.Version };
        var switchedCalendar = (await service.CalendarAsync(switchedScope, token)).Value!;
        Assert.IsEmpty(switchedCalendar.Days);
        Assert.IsFalse(switchedCalendar.CanCheckin);
        Assert.IsFalse((await service.SubmitAsync(switchedScope,
            new(Guid.CreateVersion7(), successor, switchedCalendar.Today), token)).IsSuccess);
        clock.UtcNow = switchedAt;
        var previous = (await recovery.ListAsync(inspectionScope, program, "Checkin", "Approved", null, token)).Value!;
        Assert.IsTrue(previous.Historical);
        Assert.AreEqual(checkin.Id, previous.Items.Single().Id);
        Assert.IsEmpty((await recovery.ListAsync(inspectionScope, successor, "Checkin", "Approved", null, token)).Value!.Items);
        Assert.IsFalse((await recovery.InspectAsync(inspectionScope, checkin.Id, successor, "Checkin", token)).IsSuccess);
        Assert.IsFalse((await recovery.RecoverAsync(inspectionScope, backlog.Id, retry with { AttemptNo = 21 }, token)).IsSuccess);
        Assert.IsTrue((await points.ChangeAsync(author, program, version + 2, "Archived", token)).IsSuccess);
        var archived = (await recovery.InspectAsync(inspectionScope, backlog.Id, program, "Checkin", token)).Value!;
        Assert.IsTrue(archived.Historical);
        Assert.AreEqual("Aligned", archived.Decision);
        Assert.AreEqual("Unavailable", archived.Status);
        Assert.AreEqual(21, archived.AttemptNo);
        var settled = (await recovery.InspectAsync(inspectionScope, checkin.Id, program, "Checkin", token)).Value!;
        Assert.AreEqual("Aligned", settled.Decision);
        Assert.AreEqual(aligned.GrantId, settled.GrantId);
        Assert.AreEqual(2, settled.History.Length);
        // 同一计划在暂停后清算失败，重新启用必须使用更高版本，不能复活过时的写入资格。
        Assert.IsTrue((await points.ChangeAsync(author, successor, 2, "Paused", token)).IsSuccess);
        Assert.IsFalse((await points.SwitchAsync(reviewer, Guid.CreateVersion7(), new(successor, 3, 1), token)).IsSuccess);
        Assert.IsTrue((await points.ChangeAsync(reviewer, successor, 3, "Active", token)).IsSuccess);
        var resumed = scope with { ProgramId = successor, ProgramVersion = 4 };
        var fresh = new CheckinInput(Guid.CreateVersion7(), successor, oldDay);
        Assert.IsFalse((await service.SubmitAsync(resumed with { ProgramVersion = 2 }, fresh, token)).IsSuccess);
        Assert.IsTrue((await service.SubmitAsync(resumed, fresh, token)).IsSuccess);
        Assert.AreEqual("Approved", (await personal.ReadAsync(self, "Activation", null, token)).Value!.Items.Single().Status);
        var changedUser = self with { Binding = binding with { UserId = replacement } };
        Assert.IsEmpty((await personal.ReadAsync(changedUser, "Activation", null, token)).Value!.Items);
        Assert.IsEmpty((await personal.ReadAsync(changedUser, "Login", null, token)).Value!.Items);
        Assert.IsEmpty((await personal.ReadAsync(self with { Access = self.Access with { ProductCode = "other" } },
            "Checkin", null, token)).Value!.Items);
        Assert.IsFalse((await personal.ReadAsync(self with { StillAdmitted = static () => false }, "Checkin", null, token)).IsSuccess);
        // 用隔离库历史样本使分页恰好落在两个计划同日签到之间，校验四种数据库各自的 UUID 排序。
        var sampleDay = DateOnly.FromDateTime(clock.UtcNow.AddDays(-DaysThroughAppealExpiry).UtcDateTime);
        var originals = sp.GetRequiredService<CheckinStore>();
        await sp.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            for (var offset = 0; offset < 19; offset++)
            {
                var dayKey = Full.NET.Modules.Growth.Domain.CheckinRules.Key(sampleDay.AddDays(offset));
                Assert.AreEqual(1, await originals.InsertAsync(new(Guid.CreateVersion7(), tenant, product, successor, user,
                    Guid.CreateVersion7(), 1, "UTC", dayKey, 1, 3, "Unavailable", Guid.CreateVersion7(), clock.UtcNow), ct));
            }
            return true;
        }, token);
        var recentPage = (await personal.ReadAsync(self, "Checkin", null, token)).Value!;
        Assert.HasCount(20, recentPage.Items);
        Assert.IsNotNull(recentPage.NextBefore);
        var earlierPage = (await personal.ReadAsync(self, "Checkin", recentPage.NextBefore, token)).Value!;
        Assert.HasCount(4, earlierPage.Items);
        Assert.IsNull(earlierPage.NextBefore);
        Assert.AreEqual(recentPage.Items.Last().ActivityDate, earlierPage.Items.First().ActivityDate);
        Assert.AreNotEqual(recentPage.Items.Last().ProgramId, earlierPage.Items.First().ProgramId);
        Assert.AreEqual(24, recentPage.Items.Concat(earlierPage.Items).Select(x => x.RewardId).Distinct().Count());
        Assert.AreEqual(checkin.Id, earlierPage.Items.Last().RewardId);
        Assert.IsFalse((await recovery.ListAsync(inspectionScope with { StillAdmitted = static () => false },
            program, "Checkin", "Approved", null, token)).IsSuccess);
        await VerifyMergeConflictAsync(sp, second.ServiceProvider, config, actor, (await sp.GetRequiredService<ActivationStore>()
            .MineAsync(product, user, token))!, token);
    }

    // 同一租户另一产品的两笔历史原件，其中一笔待审。归并后不得继续审批，也不能改写已到账原件。
    private static async Task VerifyMergeConflictAsync(IServiceProvider services, IServiceProvider other, IConfiguration config,
        Participant actor, ActivationRow original, CancellationToken token)
    {
        const string product = "other";
        var scope = config.GetSection("FullNet:Tenancy:Products:1");
        scope["TenantId"] = original.TenantId.ToString();
        scope["Code"] = product;
        scope["Enabled"] = "true";
        scope["Host"] = "other";
        scope["ClientId"] = "other";
        scope["Version"] = "1";
        scope["Users:0"] = original.UserId.ToString();
        var access = services.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single(x => x.ProductCode == product);
        var pending = original with { Id = Guid.CreateVersion7(), ProductCode = product, Status = "Pending", GrantId = Guid.CreateVersion7() };
        var prior = original with { Id = Guid.CreateVersion7(), ProductCode = product, UserId = Guid.CreateVersion7(),
            ParticipantId = Guid.CreateVersion7(), SourceId = Guid.CreateVersion7(), GrantId = Guid.CreateVersion7() };
        var store = services.GetRequiredService<ActivationStore>();
        await services.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            Assert.AreEqual(1, await store.InsertAsync(pending, ct));
            Assert.AreEqual(1, await store.InsertAsync(prior, ct));
            return true;
        }, token);

        var fact = config.GetSection("FullNet:Tenancy:ProductActivations:1");
        var proof = config.GetSection("FullNet:Identity:ProductParticipants:2");
        foreach (var item in new[] { fact, proof })
        {
            item["TenantId"] = pending.TenantId.ToString();
            item["ProductCode"] = product;
            item["UserId"] = pending.UserId.ToString();
            item["ParticipantId"] = pending.ParticipantId.ToString();
        }
        fact["Id"] = pending.SourceId.ToString();
        fact["FirstActivation"] = "true";
        fact["AdmissionVersion"] = "1";
        fact["OccurredAtUtc"] = pending.OccurredAtUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        proof["State"] = "Verified";
        proof["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
        var service = services.GetRequiredService<ActivationRewards>();
        Assert.IsTrue(await service.CanApproveAsync(product, pending.ProgramId, pending.Id, pending.UserId, token));
        // 两个已有组各有一笔原件。旧账号没有独立激活事实，不能因为没有领过奖励就省略它。
        var identities = services.GetRequiredService<ActivationIdentities>();
        var directory = services.GetRequiredService<IProductParticipantDirectory>();
        var additional = NewMember();
        var earlier = new VerifiedParticipant(new(prior.UserId, prior.ParticipantId), [NewMember()]);
        await identities.RecordMergeAsync(product, earlier, static () => true, token);
        proof["MergedFrom:0:UserId"] = additional.UserId.ToString();
        proof["MergedFrom:0:ParticipantId"] = additional.ParticipantId.ToString();
        var initial = directory.Verified(product)[pending.UserId];
        await identities.RecordMergeAsync(product, initial, static () => true, token);
        Assert.IsTrue(await service.CanApproveAsync(product, pending.ProgramId, pending.Id, pending.UserId, token));
        proof["MergedFrom:1:UserId"] = prior.UserId.ToString();
        proof["MergedFrom:1:ParticipantId"] = prior.ParticipantId.ToString();
        var incomplete = directory.Verified(product)[pending.UserId];
        await identities.RecordMergeAsync(product, incomplete, static () => true, token);
        Assert.IsFalse(await identities.MatchesAsync(product, incomplete, token));
        Assert.IsTrue(await identities.MatchesAsync(product, earlier, token));
        Assert.IsTrue(await identities.MatchesAsync(product, initial, token));
        Assert.IsFalse(await service.CanApproveAsync(product, pending.ProgramId, pending.Id, pending.UserId, token));

        proof["MergedFrom:2:UserId"] = earlier.MergedFrom[0].UserId.ToString();
        proof["MergedFrom:2:ParticipantId"] = earlier.MergedFrom[0].ParticipantId.ToString();
        var evidence = directory.Verified(product)[pending.UserId];
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            identities.RecordMergeAsync(product, evidence, static () => false, token));
        Assert.IsTrue(await identities.MatchesAsync(product, earlier, token));
        Assert.IsTrue(await identities.MatchesAsync(product, initial, token));
        await VerifyReservationLockAsync(services, other, product, initial, evidence, token);
        Assert.IsTrue(await identities.MatchesAsync(product, evidence, token));
        Assert.IsFalse(await identities.MatchesAsync(product, initial, token));
        Assert.IsFalse(await identities.MatchesAsync(product, earlier, token));
        Assert.IsFalse(await services.GetRequiredService<ICommandTransaction>().ExecuteAsync(ct =>
            identities.ReserveAsync(product, initial, ct), token));
        Assert.IsFalse(await service.CanApproveAsync(product, pending.ProgramId, pending.Id, pending.UserId, token));
        Assert.AreEqual("ReviewRequired", (await service.StatusAsync(actor with { Access = access }, token))!.Status);
        Assert.AreEqual("ReviewRequired", await service.DisplayStatusAsync(pending, token));
        Assert.AreEqual("Approved", await service.DisplayStatusAsync(prior, token));
        Assert.AreEqual(pending, await store.MineAsync(product, pending.UserId, token));
        Assert.AreEqual(prior, await store.MineAsync(product, prior.UserId, token));
        pending = await VerifyCasesAsync(services, other, new(access, actor.Binding, static () => true),
            evidence, pending, prior, token);

        // 旧清单重放、只提交已经退出的成员、让退出成员重新成为保留人，均不能拆组。
        await identities.RecordMergeAsync(product, initial, static () => true, token);
        await identities.RecordMergeAsync(product, earlier, static () => true, token);
        await identities.RecordMergeAsync(product, new(NewMember(), [additional]), static () => true, token);
        var reversed = new VerifiedParticipant(earlier.Current,
            [initial.Current, additional, earlier.MergedFrom.Single(), NewMember()]);
        await identities.RecordMergeAsync(product, reversed, static () => true, token);
        Assert.IsTrue(await identities.MatchesAsync(product, evidence, token));

        // 两个实例基于同一旧组各自追加不同成员，只允许一份完整证明生效。
        var a = NewMember();
        var b = NewMember();
        var left = evidence with { MergedFrom = [.. evidence.MergedFrom, a] };
        var right = evidence with { MergedFrom = [.. evidence.MergedFrom, b] };
        await Task.WhenAll(identities.RecordMergeAsync(product, left, static () => true, token),
            other.GetRequiredService<ActivationIdentities>().RecordMergeAsync(product, right, static () => true, token));
        var leftWon = await identities.MatchesAsync(product, left, token);
        Assert.AreNotEqual(leftWon, await identities.MatchesAsync(product, right, token));
        var complete = evidence with { MergedFrom = [.. evidence.MergedFrom, a, b] };
        Assert.IsFalse(await identities.MatchesAsync(product, complete, token));
        await identities.RecordMergeAsync(product, complete, static () => true, token);
        Assert.IsTrue(await identities.MatchesAsync(product, complete, token));

        // 新的保留人必须承接全部历史，两个账号各自的原件和钱包归属保持不变。
        var successor = new VerifiedParticipant(NewMember(), [.. complete.MergedFrom, complete.Current]);
        await identities.RecordMergeAsync(product, successor, static () => true, token);
        Assert.IsTrue(await identities.MatchesAsync(product, successor, token));
        Assert.IsFalse(await identities.MatchesAsync(product, complete, token));
        var claims = await store.HistoryAsync(product, successor.Current.UserId, successor.Current.ParticipantId, token);
        CollectionAssert.AreEquivalent(new[] { pending, prior }, claims.ToArray());
        Assert.IsNull(await store.MineAsync(product, successor.Current.UserId, token));
        Assert.IsFalse(await service.CanApproveAsync(product, pending.ProgramId, pending.Id, pending.UserId, token));

        // 模拟两个后续归并依次带来新原件，前一张未核工单失效，已核工单留存。
        var reader = new CaseReceipts();
        reader.Set(pending);
        reader.Set(prior);
        var cases = ActivatorUtilities.CreateInstance<MergeCases>(services, reader);
        scope["Users:1"] = successor.Current.UserId.ToString();
        var refreshed = services.GetRequiredService<IProductAdmission>().MaintenanceScopes().Single(x => x.ProductCode == product);
        var reviewer = new ProductActor(refreshed, actor.Binding with { UserId = Guid.CreateVersion7() }, static () => true);
        var rule = config.GetSection("FullNet:Growth:ActivationRewards:1");
        foreach (var field in config.GetSection("FullNet:Growth:ActivationRewards:0").GetChildren())
            rule[field.Key] = field.Value;
        rule["ProductCode"] = product;
        proof["UserId"] = successor.Current.UserId.ToString();
        proof["ParticipantId"] = successor.Current.ParticipantId.ToString();
        var oldMembers = successor.MergedFrom.ToList();
        foreach (var count in new[] { 3, 4 })
        {
            var member = NewMember();
            var extra = prior with { UserId = member.UserId, ParticipantId = member.ParticipantId,
                Id = Guid.CreateVersion7(), GrantId = Guid.CreateVersion7(), SourceId = Guid.CreateVersion7() };
            reader.Set(extra);
            await services.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
            {
                Assert.AreEqual(1, await store.InsertAsync(extra, ct));
                return true;
            }, token);
            oldMembers.Add(member);
            for (var index = 0; index < oldMembers.Count; index++)
            {
                proof[$"MergedFrom:{index}:UserId"] = oldMembers[index].UserId.ToString();
                proof[$"MergedFrom:{index}:ParticipantId"] = oldMembers[index].ParticipantId.ToString();
            }
            await service.ScanAsync(refreshed, token);
            var current = (await cases.ListAsync(reviewer, "Open", null, token)).Value!.Items.Single();
            Assert.AreEqual(count, current.ClaimCount);
        }
        var previous = (await cases.ListAsync(reviewer, "Superseded", null, token)).Value!.Items.Single();
        Assert.AreEqual(3, previous.ClaimCount);
        Assert.AreEqual(3, (await cases.DetailAsync(reviewer, previous.Id, token)).Value!.Claims.Length);
        Assert.IsFalse((await cases.ReviewAsync(reviewer, previous.Id, new("Escalate"), token)).IsSuccess);
        var latest = (await cases.ListAsync(reviewer, "Open", null, token)).Value!.Items.Single();
        Assert.AreEqual("Escalate", (await cases.DetailAsync(reviewer, latest.Id, token)).Value!.Action);
        Assert.IsFalse((await cases.ReviewAsync(reviewer, latest.Id, new("Retain"), token)).IsSuccess);
        Assert.AreEqual("Escalated", (await cases.ReviewAsync(reviewer, latest.Id, new("Escalate"), token)).Value!.Status);
        await service.ScanAsync(refreshed, token);
        Assert.IsEmpty((await cases.ListAsync(reviewer, "Open", null, token)).Value!.Items);
        Assert.AreEqual(2, (await cases.ListAsync(reviewer, "Retained", null, token)).Value!.Items.Single().ClaimCount);
        Assert.AreEqual("ReviewRequired", (await service.StatusAsync(actor with { Access = refreshed,
            Binding = actor.Binding with { UserId = successor.Current.UserId } }, token))!.Status);

        static ProductIdentity NewMember() => new(Guid.CreateVersion7(), Guid.CreateVersion7());
    }

    // 四库使用真实的增长持久化，隔离样本没有积分计划，只有积分原单查询使用受控回执。
    private static async Task<ActivationRow> VerifyCasesAsync(IServiceProvider services, IServiceProvider other,
        ProductActor owner, VerifiedParticipant group, ActivationRow pending, ActivationRow approved, CancellationToken token)
    {
        var product = owner.Access.ProductCode;
        var reader = new CaseReceipts();
        var left = ActivatorUtilities.CreateInstance<MergeCases>(services, reader);
        var right = ActivatorUtilities.CreateInstance<MergeCases>(other, reader);
        var reviewer = owner with { Binding = owner.Binding with { UserId = Guid.CreateVersion7() } };
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => left.ObserveAsync(product, group, static () => false, token));
        Assert.IsEmpty((await left.ListAsync(reviewer, "Open", null, token)).Value!.Items);
        await Task.WhenAll(left.ObserveAsync(product, group, static () => true, token),
            right.ObserveAsync(product, group, static () => true, token));
        var item = (await left.ListAsync(reviewer, "Open", null, token)).Value!.Items.Single();
        Assert.AreEqual(2, item.ClaimCount);
        Assert.IsFalse((await left.DetailAsync(reviewer with { Access = reviewer.Access with { ProductCode = "unrelated" } },
            item.Id, token)).IsSuccess);
        Assert.IsFalse((await left.ListAsync(reviewer with { StillAdmitted = static () => false }, "Open", null, token)).IsSuccess);
        var command = new MergeCaseCommand("Retain");
        reader.Set(approved);
        reader.Set(pending);
        Assert.AreEqual("Wait", (await left.DetailAsync(reviewer, item.Id, token)).Value!.Action);
        Assert.IsFalse((await left.ReviewAsync(reviewer, item.Id, command, token)).IsSuccess);
        var rejected = pending with { Status = "Rejected" };
        var transaction = services.GetRequiredService<ICommandTransaction>();
        await transaction.ExecuteAsync(async ct =>
        {
            var receipt = reader.Set(rejected);
            var state = new RewardState(pending.Reward(), pending.Status, pending.GrantId, pending.CreatedAtUtc);
            Assert.AreEqual(1, await services.GetRequiredService<ActivationStore>().ApplyAsync(state, receipt, ct));
            return true;
        }, token);
        Assert.IsFalse((await left.ReviewAsync(owner, item.Id, command, token)).IsSuccess);
        Assert.IsFalse((await left.ReviewAsync(reviewer, item.Id, new("Escalate"), token)).IsSuccess);
        reader.Set(pending);
        Assert.IsFalse((await left.ReviewAsync(reviewer, item.Id, command, token)).IsSuccess);
        reader.Set(rejected);
        var detail = (await left.DetailAsync(reviewer, item.Id, token)).Value!;
        Assert.AreEqual("Retain", detail.Action);
        Assert.IsTrue(detail.Claims.All(x => x.Aligned));
        var remaining = 1;
        Assert.IsFalse((await left.ReviewAsync(reviewer with { StillAdmitted = () => remaining-- > 0 },
            item.Id, command, token)).IsSuccess);
        var reviews = await Task.WhenAll(left.ReviewAsync(reviewer, item.Id, command, token),
            right.ReviewAsync(reviewer, item.Id, command, token));
        Assert.AreEqual(1, reviews.Count(x => x.IsSuccess));
        await left.ObserveAsync(product, group, static () => true, token);
        Assert.IsEmpty((await left.ListAsync(reviewer, "Open", null, token)).Value!.Items);
        var final = (await left.ListAsync(reviewer, "Retained", null, token)).Value!.Items.Single();
        Assert.AreEqual(reviewer.Binding.UserId, final.ReviewerId);
        Assert.IsNotNull(final.ReviewedAtUtc);
        Assert.IsTrue(await left.RetainedAsync(product, [approved, rejected], token));
        return rejected;
    }

    private sealed class CaseReceipts : IPointsProgramReader
    {
        private readonly Dictionary<Guid, GrowthReceipt> receipts = [];
        internal GrowthReceipt Set(ActivationRow row) => receipts[row.Id] = new(row.TenantId, row.ProductCode,
            row.ProgramId, row.UserId, row.Id, row.GrantId!.Value, row.Amount, row.Status, "Activation");
        public Task<GrowthLookup> InspectAsync(GrowthReward reward, CancellationToken token) =>
            Task.FromResult(new GrowthLookup(false, receipts.GetValueOrDefault(reward.RewardId)));
        public Task<CurrentPointsProgram?> GetCurrentAsync(string productCode, int admissionVersion, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<RewardProgramScope?> GetRewardScopeAsync(string productCode, Guid programId, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<bool> VerifyAsync(GrowthReceipt receipt, CancellationToken token) => throw new NotSupportedException();
    }

    private static async Task VerifyReservationLockAsync(IServiceProvider services, IServiceProvider other, string product,
        VerifiedParticipant initial, VerifiedParticipant combined, CancellationToken token)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = services.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            var admitted = await services.GetRequiredService<ActivationIdentities>().ReserveAsync(product, initial, ct);
            ready.TrySetResult();
            await release.Task.WaitAsync(ct);
            return admitted;
        }, token);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        var merging = other.GetRequiredService<ActivationIdentities>().RecordMergeAsync(product, combined, static () => true, token);
        try
        {
            Assert.AreNotSame(merging, await Task.WhenAny(merging, Task.Delay(200, token)));
        }
        finally { release.TrySetResult(); }
        Assert.IsTrue(await held);
        await merging;
    }

    // 在隔离库准备真实的已完成实例，走正式端口验证定义版本、业务键与发起人。
    private static async Task SeedCompletionAsync(ICommandExecutor commands, Guid tenant, Guid user, Guid version,
        Guid instance, DateTimeOffset completed, CancellationToken token)
    {
        var definition = Guid.CreateVersion7();
        var scope = $"tenant:{tenant:N}";
        var form = Guid.CreateVersion7();
        var published = Guid.CreateVersion7();
        await commands.ExecuteAsync(new SqlStatement("test.growth.form", """
            INSERT INTO fn_workflow_form_definition
                (Id, TenantId, ScopeKey, TenantScopeKey, FormKey, DraftSchemaJson, DraftRevision, StatusKey, Version, CreatedById, CreatedAtUtc)
            VALUES (@Id, @TenantId, 'tenant', @Scope, 'course', '{}', 1, 'active', 1, @UserId, @Completed)
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId),
            new Dictionary<string, object?> { ["Id"] = form, ["Scope"] = scope, ["UserId"] = user, ["Completed"] = completed }, token);
        await commands.ExecuteAsync(new SqlStatement("test.growth.published_form", """
            INSERT INTO fn_workflow_form_version (Id, FormDefinitionId, VersionNumber, SchemaVersion, AdapterVersion,
                ComponentCatalogVersion, FormSchemaJson, WebRenderSchemaJson, ContentHash, PublishedById, PublishedAtUtc)
            VALUES (@Id, @FormId, 1, 1, 1, 1, '{}', '{}', @Hash, @UserId, @Completed)
            """, SqlDataScope.Global), new Dictionary<string, object?> { ["Id"] = published, ["FormId"] = form,
                ["Hash"] = new string('f', 64), ["UserId"] = user, ["Completed"] = completed }, token);
        await commands.ExecuteAsync(new SqlStatement("test.growth.definition", """
            INSERT INTO fn_workflow_definition (Id, TenantId, ScopeKey, TenantScopeKey, DefinitionKey, CreatedById, CreatedAtUtc, Version)
            VALUES (@Id, @TenantId, 'tenant', @Scope, 'course', @UserId, @Completed, 1)
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId),
            new Dictionary<string, object?> { ["Id"] = definition, ["Scope"] = scope, ["UserId"] = user, ["Completed"] = completed }, token);
        await commands.ExecuteAsync(new SqlStatement("test.growth.version", """
            INSERT INTO fn_workflow_definition_version
                (Id, DefinitionId, FormVersionId, VersionNumber, SchemaVersion, CanonicalJson, ContentHash, PublishedById, PublishedAtUtc)
            VALUES (@Id, @DefinitionId, @Published, 1, 1, '{}', @Hash, @UserId, @Completed)
            """, SqlDataScope.Global), new Dictionary<string, object?> { ["Id"] = version, ["Published"] = published, ["DefinitionId"] = definition,
                ["Hash"] = new string('a', 64), ["UserId"] = user, ["Completed"] = completed }, token);
        await commands.ExecuteAsync(new SqlStatement("test.growth.instance", """
            INSERT INTO fn_workflow_instance
                (Id, TenantId, ScopeKey, TenantScopeKey, DefinitionVersionId, FormVersionId, BusinessType, BusinessId, StatusKey,
                 Revision, StartedById, StartedAtUtc, CompletedAtUtc)
            VALUES (@Id, @TenantId, 'tenant', @Scope, @DefinitionVersionId, @Published, 'graduation', 'a1', 'completed', 1, @UserId, @Completed, @Completed)
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId),
            new Dictionary<string, object?> { ["Id"] = instance, ["Published"] = published, ["Scope"] = scope, ["DefinitionVersionId"] = version,
                ["UserId"] = user, ["Completed"] = completed }, token);
    }

    // 使用真实成员、产品准入、身份目录以及两条独立数据库会话。
    private static async Task VerifyPromotersAsync(IServiceProvider first, IServiceProvider second, IConfiguration config,
        Participant participant, Guid reviewerId, ICommandExecutor hostCommands, Func<string, Task> deliverReferral, CancellationToken token)
    {
        var owner = new ProductActor(participant.Access, participant.Binding, static () => true);
        var reviewer = owner with { Binding = owner.Binding with { UserId = reviewerId } };
        var service = first.GetRequiredService<Promoters>();
        var other = second.GetRequiredService<Promoters>();
        var terms = config.GetSection("FullNet:Growth:Promoters:0");
        terms["TenantId"] = owner.Access.TenantId.ToString();
        terms["ProductCode"] = owner.Access.ProductCode;
        terms["TermsVersion"] = "1";
        terms["Terms"] = "同产品推广资格试点条款。";
        terms["Enabled"] = "false";
        var input = new ApplyPromoter(Guid.CreateVersion7(), 1);
        Assert.IsFalse((await service.ApplyAsync(owner, input, token)).IsSuccess);
        terms["Enabled"] = "true";
        Assert.IsNotNull((await service.MineAsync(owner, token)).Value!.RequestId);
        Assert.IsFalse((await service.ApplyAsync(owner, input with { TermsVersion = 2 }, token)).IsSuccess);
        var submits = await Task.WhenAll(service.ApplyAsync(owner, input, token),
            other.ApplyAsync(owner, input with { RequestId = Guid.CreateVersion7() }, token));
        Assert.AreEqual(1, submits.Count(x => x.IsSuccess));
        var firstItem = submits.Single(x => x.IsSuccess).Value!;
        var pending = await service.ListAsync(reviewer, "Pending", 1, token);
        Assert.AreEqual(firstItem.Id, pending.Value!.Single().Id);
        Assert.IsNull((await service.MineAsync(owner, token)).Value!.RequestId);
        var approve = new DecidePromoter(1, "Approved", "资格核验通过");
        Assert.IsFalse((await service.DecideAsync(owner, firstItem.Id, approve, token)).IsSuccess);
        Assert.IsFalse((await service.DecideAsync(reviewer with { Access = reviewer.Access with { ProductCode = "other" } },
            firstItem.Id, approve, token)).IsSuccess);
        terms["TermsVersion"] = "2";
        Assert.IsFalse((await service.DecideAsync(reviewer, firstItem.Id, approve, token)).IsSuccess);
        Assert.IsTrue((await service.DecideAsync(reviewer, firstItem.Id, new(1, "Rejected", "请阅读新版条款"),
            token)).IsSuccess);
        Assert.IsNotNull((await service.MineAsync(owner, token)).Value!.RequestId);
        var newInput = new ApplyPromoter(Guid.CreateVersion7(), 2);
        var next = (await service.ApplyAsync(owner, newInput, token)).Value!;
        Assert.AreNotEqual(firstItem.Id, next.Id);
        Assert.AreEqual(next.Id, (await service.ApplyAsync(owner, newInput, token)).Value!.Id);
        var decisions = await Task.WhenAll(service.DecideAsync(reviewer, next.Id, approve, token),
            other.DecideAsync(reviewer, next.Id, approve, token));
        Assert.IsTrue(decisions.All(x => x.IsSuccess && x.Value!.Version == 2));
        Assert.IsFalse((await service.DecideAsync(reviewer, next.Id, approve with { Note = "变更依据" }, token)).IsSuccess);
        Assert.AreEqual(1, (await service.MineAsync(owner, token)).Value!.History.Length);
        var code = await VerifyReferralLinksAsync(first, second, config, owner, reviewer, token);
        await VerifyReferralAttributionAsync(first, second, config, owner, reviewer, code, hostCommands, deliverReferral, token);
        var links = first.GetRequiredService<ReferralLinks>();
        var preview = new PreviewReferralLink(owner.Access.ProductCode, code);
        Assert.AreEqual("Paused", (await service.DecideAsync(reviewer, next.Id, new(2, "Paused", "暂停资格"), token)).Value!.Status);
        Assert.IsFalse((await links.PreviewAsync("education.test", preview, token)).IsSuccess);
        Assert.IsNull((await links.MineAsync(owner, token)).Value!.RequestId);
        Assert.AreEqual("Approved", (await service.DecideAsync(reviewer, next.Id, new(3, "Approved", "恢复资格"), token)).Value!.Status);
        Assert.IsFalse((await links.PreviewAsync("education.test", preview, token)).IsSuccess);
        Assert.IsNotNull((await links.MineAsync(owner, token)).Value!.RequestId);
        Assert.AreEqual("Revoked", (await service.DecideAsync(reviewer, next.Id, new(4, "Revoked", "撤销资格"), token)).Value!.Status);
        var final = (await service.MineAsync(owner, token)).Value!;
        CollectionAssert.AreEqual(new[] { "Revoked", "Approved", "Paused", "Approved" },
            final.History.Select(x => x.Status).ToArray());
        Assert.IsNull(final.RequestId);
    }

    private static async Task<string> VerifyReferralLinksAsync(IServiceProvider first, IServiceProvider second,
        IConfiguration config, ProductActor owner, ProductActor stranger, CancellationToken token)
    {
        var links = first.GetRequiredService<ReferralLinks>();
        var other = second.GetRequiredService<ReferralLinks>();
        var product = owner.Access.ProductCode;
        var policy = config.GetSection("FullNet:Growth:ReferralLinks:0");
        policy["TenantId"] = owner.Access.TenantId.ToString();
        policy["ProductCode"] = product;
        policy["Enabled"] = "true";
        policy["EntryUrl"] = "http://education.test/join";
        Assert.IsNull((await links.MineAsync(owner, token)).Value!.RequestId);
        policy["EntryUrl"] = "https://education.test/join";
        var key = (await links.MineAsync(owner, token)).Value!.RequestId!.Value;
        var issue = new IssueReferralLink(key, 1, null);
        Assert.IsFalse((await links.IssueAsync(stranger, issue, token)).IsSuccess);
        Assert.IsFalse((await links.IssueAsync(owner, issue with { ChannelNo = 11 }, token)).IsSuccess);
        var replies = await Task.WhenAll(links.IssueAsync(owner, issue, token), other.IssueAsync(owner, issue, token));
        Assert.IsTrue(replies.All(x => x.IsSuccess));
        var current = replies[0].Value!;
        Assert.AreEqual(current.Id, replies[1].Value!.Id);
        Assert.AreEqual(current.ShareUrl, replies[1].Value!.ShareUrl);
        Assert.AreEqual("https://education.test/join", new Uri(current.ShareUrl!).GetLeftPart(UriPartial.Path));
        string Code(ReferralLink row) => new Uri(row.ShareUrl!).Fragment[14..].Split('&')[0];
        Task<Result<ReferralLinkPreview>> PreviewAsync(ReferralLink row) =>
            links.PreviewAsync("education.test", new(product, Code(row)), token);

        Assert.AreEqual(1, (await PreviewAsync(current)).Value!.ChannelNo);
        Assert.IsFalse((await links.PreviewAsync("another.test", new(product, Code(current)), token)).IsSuccess);
        Assert.IsFalse((await links.PreviewAsync("education.test", new("elsewhere", Code(current)), token)).IsSuccess);
        Assert.IsFalse((await links.RevokeAsync(stranger, current.Id, token)).IsSuccess);
        Assert.AreEqual(0, (await links.MineAsync(stranger, token)).Value!.Items.Length);
        Assert.IsFalse((await links.IssueAsync(owner, issue with { ChannelNo = 2 }, token)).IsSuccess);

        var rotate = new IssueReferralLink(Guid.CreateVersion7(), 1, current.Id);
        var rotated = await Task.WhenAll(links.IssueAsync(owner, rotate, token),
            other.IssueAsync(owner, rotate with { RequestId = Guid.CreateVersion7() }, token));
        var next = rotated.Single(x => x.IsSuccess).Value!;
        Assert.AreEqual(2, next.Version);
        Assert.IsFalse((await PreviewAsync(current)).IsSuccess);
        Assert.IsTrue((await PreviewAsync(next)).IsSuccess);
        var side = (await links.IssueAsync(owner, new(Guid.CreateVersion7(), 2, null), token)).Value!;
        Assert.AreEqual(2, (await PreviewAsync(side)).Value!.ChannelNo);
        Assert.AreEqual("Revoked", (await links.RevokeAsync(owner, side.Id, token)).Value!.Status);
        Assert.AreEqual("Revoked", (await links.RevokeAsync(owner, side.Id, token)).Value!.Status);
        Assert.IsFalse((await PreviewAsync(side)).IsSuccess);

        var terms = config.GetSection("FullNet:Growth:Promoters:0");
        terms["TermsVersion"] = "3";
        Assert.IsFalse((await PreviewAsync(next)).IsSuccess);
        terms["TermsVersion"] = "2";
        var clock = (TestClock)first.GetRequiredService<IClock>();
        var started = clock.UtcNow;
        clock.UtcNow = next.ExpiresAtUtc;
        Assert.IsFalse((await PreviewAsync(next)).IsSuccess);
        clock.UtcNow = started;
        Assert.IsTrue((await PreviewAsync(next)).IsSuccess);
        return Code(next);
    }

    // 两个已验证会话反序确认来源。备用账号、晚到凭证和 24 小时边界单独断言。
    private static async Task VerifyReferralAttributionAsync(IServiceProvider first, IServiceProvider second,
        IConfiguration config, ProductActor inviter, ProductActor reviewer, string code, ICommandExecutor hostCommands,
        Func<string, Task> deliverReferral, CancellationToken token)
    {
        var service = first.GetRequiredService<ReferralAttribution>();
        var other = second.GetRequiredService<ReferralAttribution>();
        var links = first.GetRequiredService<ReferralLinks>();
        var clock = (TestClock)first.GetRequiredService<IClock>();
        var identityDir = first.GetRequiredService<IProductParticipantDirectory>();
        var product = inviter.Access.ProductCode;
        var start = clock.UtcNow;
        var old = identityDir.Verified(product)[inviter.Binding.UserId].Current;
        var registeredAt = start.AddMinutes(1);
        void Registration(int index, ProductIdentity person, DateTimeOffset timestamp)
        {
            var item = config.GetSection($"FullNet:Tenancy:ProductRegistrations:{index}");
            item["TenantId"] = inviter.Access.TenantId.ToString();
            item["ProductCode"] = product;
            item["Id"] = Guid.CreateVersion7().ToString();
            item["UserId"] = person.UserId.ToString();
            item["ParticipantId"] = person.ParticipantId.ToString();
            item["RegisteredAtUtc"] = timestamp.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        }
        ProductActor Recipient(int index)
        {
            var user = Guid.CreateVersion7();
            var identity = new ProductIdentity(user, Guid.CreateVersion7());
            var proof = config.GetSection($"FullNet:Identity:ProductParticipants:{index}");
            proof["TenantId"] = inviter.Access.TenantId.ToString();
            proof["ProductCode"] = product;
            proof["UserId"] = user.ToString();
            proof["ParticipantId"] = identity.ParticipantId.ToString();
            proof["State"] = "Verified";
            proof["ValidUntilUtc"] = "2100-01-01T00:00:00Z";
            Registration(index, identity, registeredAt);
            return inviter with { Binding = inviter.Binding with { UserId = user, SessionId = Guid.CreateVersion7() } };
        }
        Registration(40, old, start.AddHours(-12));
        var receiver = Recipient(41);
        var another = Recipient(42);
        var otherSession = receiver with { Binding = receiver.Binding with { SessionId = Guid.CreateVersion7() } };
        var channel3 = (await links.IssueAsync(inviter, new(Guid.CreateVersion7(), 3, null), token)).Value!;
        var path3 = new Uri(channel3.ShareUrl!).Fragment[14..].Split('&')[0];
        async Task<string> CaptureAsync(string value) =>
            (await service.CaptureAsync("education.test", new(product, value), token)).Value!.Reference;

        var unconfirmed = await CaptureAsync(path3);
        var invalidated = (await links.IssueAsync(inviter, new(Guid.CreateVersion7(), 4, null), token)).Value!;
        var invalidatedCode = new Uri(invalidated.ShareUrl!).Fragment[14..].Split('&')[0];
        var invalidatedSource = await CaptureAsync(invalidatedCode);
        clock.UtcNow = start.AddSeconds(1);
        var early = await CaptureAsync(code);
        clock.UtcNow = start.AddSeconds(2);
        var late = await CaptureAsync(path3);
        Assert.IsFalse((await service.ConfirmAsync(receiver, new(early), token)).IsSuccess);
        Assert.IsFalse((await service.ConfirmAsync(inviter, new(early), token)).IsSuccess);
        Assert.IsFalse((await service.CaptureAsync("invalid.test", new(product, code), token)).IsSuccess);
        clock.UtcNow = start.AddMinutes(2);
        Assert.IsTrue((await other.ConfirmAsync(otherSession, new(late), token)).IsSuccess);
        Assert.IsTrue((await service.ConfirmAsync(receiver, new(early), token)).IsSuccess);
        Assert.IsTrue((await other.ConfirmAsync(otherSession, new(early), token)).IsSuccess);
        Assert.IsFalse((await service.ConfirmAsync(another, new(early), token)).IsSuccess);
        Assert.IsTrue((await other.ConfirmAsync(otherSession, new(invalidatedSource), token)).IsSuccess);
        Assert.AreEqual("Revoked", (await links.RevokeAsync(inviter, invalidated.Id, token)).Value!.Status);
        Assert.AreEqual(3, (await other.MineAsync(otherSession, token)).Value!.ConfirmedSources);
        var registration = config.GetSection("FullNet:Tenancy:ProductRegistrations:41");
        var originalDate = registration["RegisteredAtUtc"];
        registration["RegisteredAtUtc"] = start.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        Assert.IsFalse((await service.BindAsync(receiver, token)).IsSuccess);
        registration["RegisteredAtUtc"] = originalDate;
        var programs = first.GetRequiredService<IPointsProgramReader>();
        var active = await programs.GetCurrentAsync(product, inviter.Access.Version, token);
        Assert.IsTrue(active is { Accepting: true });
        var campaign = config.GetSection("FullNet:Growth:ReferralCampaigns:0");
        campaign["TenantId"] = inviter.Access.TenantId.ToString();
        campaign["ProductCode"] = product;
        campaign["Enabled"] = "true";
        campaign["CampaignId"] = Guid.CreateVersion7().ToString();
        campaign["ProgramId"] = active!.Id.ToString();
        campaign["StartsAtUtc"] = "2025-01-01T00:00:00Z";
        campaign["EndsAtUtc"] = "2100-01-01T00:00:00Z";
        campaign["InviterPoints"] = "10";
        campaign["RecipientPoints"] = "3";
        campaign["InviterBudget"] = "10";
        campaign["RecipientBudget"] = "3";
        var recipientId = receiver.Binding.UserId;
        var account = "referral-" + recipientId.ToString("N");
        await hostCommands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(recipientId, null, "host", account,
            account.ToUpperInvariant(), "New member", "disabled", true, 0, null, "stamp", clock.UtcNow, null, 1), token);
        await first.GetRequiredService<ICommandExecutor>().ExecuteAsync(TenantMembershipSql.InsertMember, IdentitySqlParameters.Create(
            ("Id", Guid.CreateVersion7()), ("UserId", recipientId), ("MemberRole", TenantMemberRoles.Member),
            ("Status", TenantMemberStatuses.Active), ("CreatedAtUtc", clock.UtcNow), ("UpdatedAtUtc", clock.UtcNow), ("Version", 1)), token);
        config["FullNet:Tenancy:Products:0:Users:41"] = recipientId.ToString();
        var midnight = new DateTimeOffset(start.UtcDateTime.Date.AddDays(1));
        clock.UtcNow = midnight.AddTicks(-1);
        var outcomes = await Task.WhenAll(service.BindAsync(receiver, token), other.BindAsync(otherSession, token));
        Assert.IsTrue(outcomes.Any(x => x.IsSuccess));
        var result = (await service.BindAsync(receiver, token)).Value!;
        Assert.AreEqual("Attributed", result.Status);
        Assert.AreEqual<int?>(1, result.ChannelNo);
        Assert.AreEqual<DateTimeOffset?>(midnight.AddTicks(-TimeSpan.TicksPerMicrosecond), result.BoundAtUtc);
        Assert.AreEqual("Pending", result.BudgetStatus);
        var commitments = first.GetRequiredService<ReferralCommitments>();
        var id = result.BindingId!.Value;
        Assert.AreEqual("Pending", (await commitments.DetailAsync(inviter, id, token)).Value!.Status);
        Assert.IsFalse((await commitments.DetailAsync(inviter with { Access = inviter.Access with { ProductCode = "elsewhere" } },
            id, token)).IsSuccess);
        campaign["Enabled"] = "false";
        await deliverReferral(ReferralBudgetRequested.Type);
        Assert.AreEqual("Reserved", (await service.MineAsync(receiver, token)).Value!.BudgetStatus);
        var cases = first.GetRequiredService<ReferralCases>();
        Assert.IsFalse((await cases.FlagAsync(inviter, id, new("self"), token)).IsSuccess);
        var flagger = reviewer with { Binding = reviewer.Binding with { UserId = Guid.CreateVersion7() } };
        Assert.AreEqual("Pending", (await cases.FlagAsync(flagger, id, new("independent verification"), token)).Value!.Status);
        Assert.IsFalse((await cases.DecideReviewAsync(reviewer, id, new("Approve", "no seal yet"), token)).IsSuccess);
        Assert.AreEqual(id, (await other.BindAsync(otherSession, token)).Value!.BindingId);
        Assert.IsFalse((await service.ConfirmAsync(receiver, new(unconfirmed), token)).IsSuccess);
        Assert.AreEqual<int?>(1, (await other.MineAsync(otherSession, token)).Value!.ChannelNo);
        Assert.IsFalse((await service.ConfirmAsync(another with { Access = another.Access with { ProductCode = "elsewhere" } },
            new(unconfirmed), token)).IsSuccess);

        clock.UtcNow = midnight;
        var boundary = await CaptureAsync(code);
        clock.UtcNow = registeredAt.AddHours(24);
        Assert.IsFalse((await service.ConfirmAsync(another, new(boundary), token)).IsSuccess);
        Assert.AreEqual("WindowClosed", (await service.MineAsync(another, token)).Value!.Status);
        await VerifyReferralObservationAsync(first, config, inviter, receiver, flagger, reviewer, old.ParticipantId, id,
            registeredAt, clock, deliverReferral, token);
        await VerifyReferralChannelsAsync(first, inviter, receiver, midnight, clock, token);
        await VerifyReferralRetentionAsync(first, config, inviter, receiver, clock, early, unconfirmed, boundary, token);
        clock.UtcNow = start;
        config["FullNet:Identity:ProductParticipants:41:State"] = null;
        config["FullNet:Identity:ProductParticipants:42:State"] = null;
        config["FullNet:Tenancy:Products:0:Users:41"] = null;
    }

    private static async Task VerifyReferralChannelsAsync(IServiceProvider services, ProductActor inviter, ProductActor receiver,
        DateTimeOffset midnight, TestClock clock, CancellationToken token)
    {
        var channels = services.GetRequiredService<ReferralChannels>();
        Assert.IsFalse((await channels.ReadAsync(inviter, 8, false, token)).IsSuccess);
        Assert.IsFalse((await channels.ReadAsync(inviter with { StillAdmitted = static () => false }, 7, true, token)).IsSuccess);
        var product = (await channels.ReadAsync(inviter, 7, false, token)).Value!;
        CollectionAssert.AreEqual(Enumerable.Range(1, 10).ToArray(), product.Items.Select(x => x.ChannelNo).ToArray());
        Assert.AreEqual(new ReferralChannelItem(1, "2", "1", "1"), product.Items[0]);
        Assert.AreEqual(new ReferralChannelItem(3, "2", "0", "0"), product.Items[2]);
        // 被撤销的链接仍属于历史渠道。访问未完成归属时只计来源。
        Assert.AreEqual(new ReferralChannelItem(4, "1", "0", "0"), product.Items[3]);
        CollectionAssert.AreEqual(product.Items, (await channels.ReadAsync(inviter, 7, true, token)).Value!.Items);
        var empty = product.Items.Select(row => new ReferralChannelItem(row.ChannelNo, "0", "0", "0")).ToArray();
        CollectionAssert.AreEqual(empty, (await channels.ReadAsync(receiver, 7, true, token)).Value!.Items);
        var otherProduct = inviter with { Access = inviter.Access with { ProductCode = "elsewhere" } };
        CollectionAssert.AreEqual(empty, (await channels.ReadAsync(otherProduct, 7, false, token)).Value!.Items);
        await using var isolated = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var tenant = Guid.CreateVersion7();
        isolated.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(tenant, "other", "other"));
        var isolatedChannels = isolated.ServiceProvider.GetRequiredService<ReferralChannels>();
        var otherTenant = inviter with { Access = inviter.Access with { TenantId = tenant } };
        CollectionAssert.AreEqual(empty, (await isolatedChannels.ReadAsync(otherTenant, 7, false, token)).Value!.Items);

        // 边界当天零点纳入下一个 UTC 日，原渠道数据仍可按 30 日查询。
        clock.UtcNow = midnight.AddDays(6);
        var recent = (await channels.ReadAsync(inviter, 7, false, token)).Value!;
        Assert.AreEqual(midnight, recent.FromUtc);
        empty[0] = new(1, "1", "0", "0");
        CollectionAssert.AreEqual(empty, recent.Items);
        CollectionAssert.AreEqual(product.Items, (await channels.ReadAsync(inviter, 30, false, token)).Value!.Items);
    }

    private static async Task VerifyReferralRetentionAsync(IServiceProvider services, IConfiguration config, ProductActor inviter,
        ProductActor receiver, TestClock clock, string boundReference, string anonymousReference, string recentReference, CancellationToken token)
    {
        var store = services.GetRequiredService<PromoterStore>();
        var retention = services.GetRequiredService<ReferralSourceRetention>();
        var referrals = services.GetRequiredService<ReferralAttribution>();
        var channels = services.GetRequiredService<ReferralChannels>();
        var product = inviter.Access.ProductCode;
        static string Hash(string reference) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(reference)));
        Task<ReferralSourceRow?> ReadAsync(string hash, string? productCode = null, PromoterStore? source = null) =>
            (source ?? store).FindAsync<ReferralSourceRow>(ReferralAttributionSql.ByReference,
                PromoterStore.Args(productCode ?? product, ("ReferenceHash", hash)), token);

        var anonymous = (await ReadAsync(Hash(anonymousReference)))!;
        var winner = (await ReadAsync(Hash(boundReference)))!;
        Assert.IsNotNull(winner.ConfirmedAtUtc);
        clock.UtcNow = anonymous.ExpiresAtUtc.AddTicks(-TimeSpan.TicksPerMicrosecond);
        Assert.AreEqual(0, await retention.PruneBatchAsync(inviter.Access, token));
        clock.UtcNow = anonymous.ExpiresAtUtc;
        var report = (await channels.ReadAsync(inviter, 30, false, token)).Value!;
        Assert.AreEqual(1, await retention.PruneBatchAsync(inviter.Access, token));
        Assert.IsNull(await ReadAsync(Hash(anonymousReference)));
        Assert.IsNotNull(await ReadAsync(Hash(recentReference)));
        CollectionAssert.AreEqual(report.Items, (await channels.ReadAsync(inviter, 30, false, token)).Value!.Items);
        Assert.IsTrue((await referrals.ConfirmAsync(receiver, new(boundReference), token)).IsSuccess);
        clock.UtcNow = winner.ExpiresAtUtc;
        Assert.IsFalse((await referrals.ConfirmAsync(receiver, new(boundReference), token)).IsSuccess);
        Assert.AreEqual(winner, await ReadAsync(Hash(boundReference)));
        Assert.AreEqual("Attributed", (await referrals.MineAsync(receiver, token)).Value!.Status);

        async Task<(Guid Id, string Hash)> SeedAsync(PromoterStore target, string code, DateTimeOffset received, DateTimeOffset expires)
        {
            var id = Guid.CreateVersion7();
            var hash = Hash(id.ToString("N"));
            Assert.IsTrue(await target.WriteAsync(ReferralAttributionSql.Capture, PromoterStore.Args(code,
                ("Id", id), ("LinkId", anonymous.LinkId), ("ReferenceHash", hash), ("SequenceKey", id.ToString("N")),
                ("ReceivedAtUtc", received), ("ExpiresAtUtc", expires)), token));
            return (id, hash);
        }

        var now = clock.UtcNow;
        var old = now.AddDays(-31);
        var earlyCutoff = now.AddDays(-1);
        var tooYoung = await SeedAsync(store, product, now.AddMinutes(-1), now);
        var referenced = await SeedAsync(store, product, old, earlyCutoff);
        var bindingId = Guid.CreateVersion7();
        Assert.IsTrue(await store.WriteAsync(ReferralAttributionSql.Open, PromoterStore.Args(product, ("Id", bindingId),
            ("UserId", Guid.CreateVersion7()), ("ParticipantId", Guid.CreateVersion7()), ("RegistrationId", Guid.CreateVersion7()),
            ("RegisteredAtUtc", old)), token));
        // 模拟旧数据缺失来源确认列。存在归属引用仍必须保留该行。
        var attach = new SqlStatement("test.referral_retention_attach", """
            UPDATE fn_growth_referral SET SourceId = @SourceId
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
        Assert.IsTrue(await store.WriteAsync(attach, PromoterStore.Args(product, ("Id", bindingId), ("SourceId", referenced.Id)), token));
        var foreignProduct = await SeedAsync(store, "elsewhere", old, earlyCutoff);
        await using var foreign = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        foreign.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetTenant(new(Guid.CreateVersion7(), "outside", "Outside"));
        var foreignStore = foreign.ServiceProvider.GetRequiredService<PromoterStore>();
        var foreignSource = await SeedAsync(foreignStore, product, old, earlyCutoff);
        Assert.AreEqual(0, await foreign.ServiceProvider.GetRequiredService<ReferralSourceRetention>().PruneBatchAsync(inviter.Access, token));

        for (var i = 0; i < 100; i++)
            await SeedAsync(store, product, old, earlyCutoff);
        var tail = await SeedAsync(store, product, now.AddDays(-30), now);
        Assert.AreEqual(100, await retention.PruneBatchAsync(inviter.Access, token));
        Assert.IsNotNull(await ReadAsync(tail.Hash));
        var worker = services.GetServices<IHostedService>().OfType<ReferralMaintenanceWorker>().Single();
        const string enabled = "FullNet:Tenancy:Products:0:Enabled";
        var previous = config[enabled];
        config[enabled] = "false";
        try
        {
            await worker.RunOnceAsync(token);
            Assert.IsNotNull(await ReadAsync(tail.Hash));
        }
        finally
        {
            config[enabled] = previous;
        }
        await worker.RunOnceAsync(token);
        Assert.IsNull(await ReadAsync(tail.Hash));
        Assert.AreEqual(0, await retention.PruneBatchAsync(inviter.Access, token));
        Assert.IsNotNull(await ReadAsync(referenced.Hash));
        Assert.IsNotNull(await ReadAsync(tooYoung.Hash));
        Assert.IsNotNull(await ReadAsync(foreignProduct.Hash, "elsewhere"));
        Assert.IsNotNull(await ReadAsync(foreignSource.Hash, source: foreignStore));
    }

    private static async Task VerifyReferralObservationAsync(IServiceProvider services, IConfiguration config,
        ProductActor inviter, ProductActor receiver, ProductActor flagger, ProductActor reviewer,
        Guid inviterParticipant, Guid bindingId, DateTimeOffset registered,
        TestClock clock, Func<string, Task> deliverReferral, CancellationToken token)
    {
        var observations = services.GetRequiredService<ReferralObservations>();
        var worker = services.GetServices<IHostedService>().OfType<ReferralMaintenanceWorker>().Single();
        var start = clock.UtcNow;
        var user = receiver.Binding.UserId;
        var product = receiver.Access.ProductCode;
        var version = receiver.Access.Version;
        var tenant = receiver.Access.TenantId.ToString();
        var participant = services.GetRequiredService<IProductParticipantDirectory>().Verified(product)[user].Current.ParticipantId;
        static string Time(DateTimeOffset date) => date.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

        async Task<ReferralObservationDetail> Mine() =>
            (await observations.ReadAsync(receiver, bindingId, true, token)).Value!;
        var waiting = await Mine();
        Assert.AreEqual("AwaitingEvidence", waiting.Status);
        Assert.AreEqual(registered.AddDays(7), waiting.ObserveUntilUtc);
        Assert.AreEqual("0", waiting.InviterCandidatePoints);

        var feed = config.GetSection("FullNet:Tenancy:ReferralMilestoneFeeds:0");
        feed["TenantId"] = tenant;
        feed["ProductCode"] = product;
        feed["AdmissionVersion"] = version.ToString(System.Globalization.CultureInfo.InvariantCulture);
        void Fact(int index, string kind, DateTimeOffset occurred, DateTimeOffset received,
            Guid? account = null, Guid? owner = null, string? factId = null, int? admissionVersion = null)
        {
            var entry = config.GetSection($"FullNet:Tenancy:ReferralMilestones:{index}");
            entry["TenantId"] = tenant;
            entry["ProductCode"] = product;
            entry["AdmissionVersion"] = (admissionVersion ?? version).ToString(System.Globalization.CultureInfo.InvariantCulture);
            entry["Id"] = factId ?? Guid.CreateVersion7().ToString();
            entry["UserId"] = (account ?? user).ToString();
            entry["ParticipantId"] = (owner ?? participant).ToString();
            entry["Kind"] = kind;
            entry["OccurredAtUtc"] = Time(occurred);
            entry["ReceivedAtUtc"] = Time(received);
        }

        clock.UtcNow = registered.AddDays(4);
        feed["CompleteThroughUtc"] = Time(clock.UtcNow);
        var activation = registered.AddMinutes(1);
        var contact = registered.AddMinutes(2);
        Fact(0, "FirstActivation", activation, activation);
        Fact(1, "ContactVerified", contact, contact);
        Fact(2, "CoreTask", contact, contact, inviter.Binding.UserId, inviterParticipant);
        Fact(3, "CoreTask", contact, contact, admissionVersion: version + 1);
        Assert.AreEqual("0", (await Mine()).InviterCandidatePoints);

        var dayOne = registered.AddMinutes(3);
        Fact(4, "CoreTask", dayOne, dayOne);
        Fact(5, "ActiveDay", dayOne, dayOne);
        Fact(6, "ActiveDay", dayOne.AddMinutes(1), dayOne.AddMinutes(1));
        Fact(7, "ActiveDay", dayOne.AddDays(1), dayOne.AddDays(1));
        Fact(8, "ActiveDay", dayOne.AddDays(2), dayOne.AddDays(2));
        Fact(9, "ActiveDay", dayOne.AddDays(2), dayOne.AddDays(2),
            factId: config["FullNet:Tenancy:ReferralMilestones:8:Id"]);
        var observing = await Mine();
        Assert.AreEqual("Observing", observing.Status);
        Assert.AreEqual(3, observing.ActiveDays);
        Assert.AreEqual("10", observing.InviterCandidatePoints);
        Assert.AreEqual("3", observing.RecipientCandidatePoints);
        var row = new ReferralObservationBinding(bindingId, user, participant, version, registered, waiting.GraceUntilUtc, 40, 15);
        var trusted = services.GetRequiredService<IProductReferralMilestoneSource>().Read(product).Single().Facts;
        var capped = ReferralObservationRules.Evaluate(row, trusted, clock.UtcNow);
        Assert.AreEqual(40, capped.InviterPoints);
        Assert.AreEqual(15, capped.RecipientPoints);
        var afterDeadline = trusted.Where(fact => fact.Kind != ProductReferralMilestoneKind.CoreTask).Append(
            new ProductReferralMilestone(Guid.CreateVersion7(), user, participant, ProductReferralMilestoneKind.CoreTask,
                dayOne, waiting.GraceUntilUtc));
        Assert.IsFalse(ReferralObservationRules.Evaluate(row, afterDeadline, waiting.GraceUntilUtc).Qualified);
        Assert.IsFalse((await observations.ReadAsync(inviter, bindingId, true, token)).IsSuccess);
        Assert.IsFalse((await observations.ReadAsync(inviter with { Access = inviter.Access with { ProductCode = "elsewhere" } },
            bindingId, false, token)).IsSuccess);

        var observeEnd = waiting.ObserveUntilUtc;
        clock.UtcNow = observeEnd;
        Fact(10, "ActiveDay", observeEnd, observeEnd);
        Assert.AreEqual("Grace", (await Mine()).Status);
        Assert.AreEqual(3, (await Mine()).ActiveDays);

        var late = observeEnd.AddHours(1);
        clock.UtcNow = late;
        Fact(11, "BasicSetup", registered.AddDays(4), late);
        Fact(12, "AdvancedTask", registered.AddDays(5), late);
        feed["CompleteThroughUtc"] = Time(late);
        Assert.AreEqual("10", (await Mine()).InviterCandidatePoints);
        // 已发生的有效活动在宽限截止后送达时，不再改变候选积分或活跃日。
        clock.UtcNow = waiting.GraceUntilUtc.AddMinutes(2);
        Fact(13, "ActiveDay", registered.AddDays(5), clock.UtcNow);
        await worker.RunOnceAsync(token);
        Assert.AreEqual("AwaitingEvidence", (await Mine()).Status);

        feed["CompleteThroughUtc"] = Time(clock.UtcNow);
        Assert.AreEqual("PendingVerification", (await Mine()).Status);
        await Task.WhenAll(worker.RunOnceAsync(token), worker.RunOnceAsync(token));
        var final = await Mine();
        Assert.AreEqual("Qualified", final.Status);
        Assert.IsNotNull(final.VerifiedAtUtc);
        Assert.AreEqual(3, final.ActiveDays);
        Assert.AreEqual("10", final.InviterCandidatePoints);
        Assert.AreEqual("3", final.RecipientCandidatePoints);
        Assert.IsNull(final.Settlement);
        var commitments = services.GetRequiredService<ReferralCommitments>();
        Assert.AreEqual("Reserved", (await commitments.DetailAsync(inviter, bindingId, token)).Value!.Status);
        var cases = services.GetRequiredService<ReferralCases>();
        Assert.AreEqual("Pending", (await cases.ReviewAsync(flagger, bindingId, token)).Value!.Status);
        Assert.IsFalse((await cases.DecideReviewAsync(flagger, bindingId, new("Approve", "self review"), token)).IsSuccess);
        var review = new ReferralCaseDecision("Reject", "original risk finding");
        Assert.AreEqual("Rejected", (await cases.DecideReviewAsync(reviewer, bindingId, review, token)).Value!.Status);
        Assert.AreEqual("Rejected", (await cases.DecideReviewAsync(reviewer, bindingId, review, token)).Value!.Status);
        await worker.RunOnceAsync(token);
        await deliverReferral(ReferralSettlementRequested.Type);
        Assert.AreEqual("Released", (await commitments.DetailAsync(inviter, bindingId, token)).Value!.Status);
        Assert.AreEqual("10", (await Mine()).Settlement!.InviterReleased);
        await VerifyReferralAppealAsync(services, inviter, receiver, reviewer, bindingId, deliverReferral, token);
        var readEvidence = new SqlStatement("test.referral_observation_evidence", """
            SELECT EvidenceJson FROM fn_growth_referral_observation WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
        var evidence = await services.GetRequiredService<PromoterStore>().FindAsync<string>(readEvidence,
            PromoterStore.Args(product, ("Id", bindingId)), token);
        using var json = System.Text.Json.JsonDocument.Parse(evidence!);
        Assert.AreEqual(8, json.RootElement.GetProperty("facts").GetArrayLength());
        Assert.IsTrue(json.RootElement.GetProperty("completeThroughUtc").GetDateTimeOffset() >= waiting.GraceUntilUtc);
        Assert.AreEqual(final.BindingId, (await observations.ReadAsync(inviter, bindingId, false, token)).Value!.BindingId);
        // 冲突导入不能重算已经封存的结果。冲突前也不能造成跨参与者重复计分。
        config["FullNet:Tenancy:ReferralMilestones:9:Kind"] = "CoreTask";
        Assert.IsEmpty(services.GetRequiredService<IProductReferralMilestoneSource>().Read(product).ToArray());
        await worker.RunOnceAsync(token);
        Assert.AreEqual(final.VerifiedAtUtc, (await Mine()).VerifiedAtUtc);
        CollectionAssert.AreEqual(final.Milestones, (await Mine()).Milestones);
        feed["CompleteThroughUtc"] = null;
        clock.UtcNow = start;
    }

    private static async Task VerifyReferralAppealAsync(IServiceProvider services, ProductActor inviter,
        ProductActor receiver, ProductActor originalReviewer, Guid binding, Func<string, Task> deliver, CancellationToken token)
    {
        var cases = services.GetRequiredService<ReferralCases>();
        var distinctReviewer = originalReviewer with { Binding = originalReviewer.Binding with { UserId = Guid.CreateVersion7() } };
        var reason = new ReferralCaseNote("review the verified original facts");
        Assert.IsFalse((await cases.SubmitAppealAsync(distinctReviewer, binding, reason, token)).IsSuccess);
        var submitted = (await cases.SubmitAppealAsync(receiver, binding, reason, token)).Value!;
        Assert.AreEqual("Pending", submitted.Status);
        Assert.AreEqual(submitted.Id, (await cases.SubmitAppealAsync(receiver, binding, reason, token)).Value!.Id);
        Assert.IsFalse((await cases.AppealAsync(inviter, binding, true, token)).IsSuccess);
        Assert.IsFalse((await cases.SubmitAppealAsync(receiver, binding, new("different notes"), token)).IsSuccess);
        var decision = new ReferralCaseDecision("Approve", "independent evidence confirmed");
        Assert.IsFalse((await cases.DecideAppealAsync(receiver, submitted.Id, decision, token)).IsSuccess);
        Assert.IsFalse((await cases.DecideAppealAsync(originalReviewer, submitted.Id, decision, token)).IsSuccess);
        Assert.AreEqual("Approved", (await cases.DecideAppealAsync(distinctReviewer, submitted.Id, decision, token)).Value!.Status);
        await deliver(ReferralAppealApproved.Type);
        Assert.AreEqual("PendingBudget", (await cases.AppealAsync(receiver, binding, true, token)).Value!.Status);

        var points = services.GetRequiredService<PointsService>();
        var origin = (await services.GetRequiredService<ReferralCommitments>().ReadAsync(inviter.Access.ProductCode, binding, token))!;
        var access = new Access(origin.TenantId, origin.ProductCode, origin.AdmissionVersion, distinctReviewer.Binding.UserId, static () => true);
        Assert.AreEqual("1", (await points.IncreaseAppealFundAsync(access, origin.ProgramId, origin.CampaignId, new("13"), token)).Value!.PendingCount);
        var processor = services.GetRequiredService<ReferralAppealProcessor>();
        await processor.RetryFundedAsync(origin.ProductCode, token);
        var paid = (await cases.DecideAppealAsync(distinctReviewer, submitted.Id, decision, token)).Value!;
        Assert.AreEqual("Paid", paid.Status);
        Assert.AreEqual(10, paid.InviterSupplement);
        Assert.AreEqual(3, paid.RecipientSupplement);
        Assert.IsTrue(await processor.ProcessAsync(origin.ProductCode, submitted.Id, token));
        Assert.AreEqual("3", (await points.WalletAsync(access with { Actor = origin.RecipientId }, origin.ProgramId, token)).Value!.Available);
        var fund = (await points.AppealFundAsync(access, origin.ProgramId, origin.CampaignId, token)).Value!;
        Assert.AreEqual("13", fund.Issued);
        Assert.AreEqual("0", fund.PendingCount);
        Assert.IsTrue(fund.Balanced);
    }

    private sealed class TestRetentionTenant(TenantContext tenant) : IActiveTenantContextResolver
    {
        public Task<TenantContext?> ResolveActiveByIdAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<TenantContext?>(tenant.Id == tenantId ? tenant : null);

        public Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(IReadOnlyCollection<Guid> tenantIds,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<Guid, TenantContext>>(
                tenantIds.Contains(tenant.Id) ? new Dictionary<Guid, TenantContext> { [tenant.Id] = tenant } : new Dictionary<Guid, TenantContext>());
    }

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    }
}
