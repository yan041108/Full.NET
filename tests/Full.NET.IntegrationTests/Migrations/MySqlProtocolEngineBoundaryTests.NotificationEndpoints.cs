using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Notifications;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.ManageRecipientEndpoints;
using Full.NET.Modules.Notifications.Features.SendIdentityChallenge;
using Full.NET.Modules.Notifications.Features.VerifyRecipientEndpoints;
using Full.NET.Modules.Notifications.Persistence;
using Full.NET.Modules.Notifications.Providers.Smtp;
using Dapper;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 收件端点并发登记、验证码与身份邮件")]
    [DataRow(true, DisplayName = "OceanBase 收件端点并发登记、验证码与身份邮件")]
    public Task Distributed_recipient_endpoint_verification(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyRecipientEndpointAsync);

    private static async Task VerifyRecipientEndpointAsync(MySqlConnectionStringBuilder settings,
        bool oceanBase, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("fullnet-recipient-");
        try
        {
            settings.GuidFormat = MySqlGuidFormat.Binary16;
            await using var admin = new MySqlConnection(settings.ConnectionString);
            await admin.OpenAsync(token);
            Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
            if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
            await ExecuteAsync("CREATE DATABASE fullnet_recipient");
            settings.Database = "fullnet_recipient";
            await admin.ChangeDatabaseAsync(settings.Database, token);
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"009_UuidBinaryContract.sql"},{"name":"104_NotificationsPlatformExtension.sql"},
                  {"name":"108_NotificationsRecipientEndpointVerification.sql"}]}}
                """, token);
            var provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
            var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = provider, ConnectionString = settings.ConnectionString,
                OceanBaseTenant = oceanBase ? "test" : null, MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(1, (await runner.MigrateAsync(token)).ExecutedScriptCount);
            settings.UserID = oceanBase ? "recipient_app@test" : "recipient_app";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'recipient_app'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_recipient.SchemaVersions TO 'recipient_app'@'%';
                GRANT SELECT ON fullnet_recipient.fn_uuid_contract_state TO 'recipient_app'@'%';
                GRANT SELECT ON fullnet_recipient.fn_notifications_provider_profile TO 'recipient_app'@'%';
                GRANT SELECT ON fullnet_recipient.fn_notifications_provider_profile_version TO 'recipient_app'@'%';
                GRANT SELECT,INSERT,UPDATE,DELETE ON fullnet_recipient.fn_notifications_recipient_endpoint TO 'recipient_app'@'%';
                GRANT SELECT,INSERT,UPDATE,DELETE ON fullnet_recipient.fn_notifications_recipient_endpoint_challenge TO 'recipient_app'@'%';
                """);
            if (oceanBase) await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'recipient_app'@'%'");

            await using var inbox = new ControlledSmtpInbox(startTls: true);
            var version = await SeedEndpointProfilesAsync(admin, inbox, token);
            var clock = new NotificationOffsetClock();
            var race = new EndpointInsertRace();
            using var host = await BuildNotificationWorkerAsync(provider, settings.ConnectionString,
                "Full.NET.IntegrationTests.DistributedRecipient", services =>
                {
                    services.PostConfigure<FrameworkManifestMigrationOptions>(options => options.ContentRoot = root.FullName);
                    services.AddSingleton<IClock>(clock);
                    services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                    services.AddSingleton<ISmtpMailTransport>(inbox.CreateTransport());
                    services.AddSingleton<INotificationSecretResolver>(new ControlledSmtpInbox.ProtocolSecretResolver());
                    services.AddScoped<IRecipientEndpointVerificationMailSender, SmtpRecipientEndpointVerificationMailSender>();
                    services.AddScoped<IRecipientEndpointVerificationSmsSender, AliyunSmsRecipientEndpointVerificationSender>();
                    services.AddScoped<IdentityChallengeDeliveryPort>();
                    services.AddScoped<RecipientEndpointVerificationService>();
                    services.AddScoped(sp => ActivatorUtilities.CreateInstance<RecipientEndpointStore>(sp,
                        new EndpointInsertGate(sp.GetRequiredService<ICommandExecutor>(), race)));
                }, smtpEnabled: true);

            await using var first = host.Services.CreateAsyncScope();
            await using var second = host.Services.CreateAsyncScope();
            var left = first.ServiceProvider;
            var right = second.ServiceProvider;
            left.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            right.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            await VerifyEndpointRaceAsync(admin, left, right, version, inbox, clock, token);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task<Guid> SeedEndpointProfilesAsync(MySqlConnection admin,
        ControlledSmtpInbox inbox, CancellationToken token)
    {
        // 最早的一条已停用，另外两条创建时间相同。只有按主键排序后的首条启用配置可投递到测试收件箱。
        var profiles = Enumerable.Range(0, 3).Select(_ => Guid.CreateVersion7()).Order().ToArray();
        var created = DateTime.UtcNow;
        var selected = Guid.CreateVersion7();
        for (var i = 0; i < profiles.Length; i++)
        {
            await admin.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_notifications_provider_profile
                    (Id,ScopeKey,TenantScopeKey,ProfileKey,ProviderTypeKey,NonSecretConfigJson,SecretReference,IsEnabled,
                     DraftRevision,LatestPublishedVersionId,CreatedById,CreatedAtUtc,UpdatedAtUtc)
                    VALUES (@Profile,'host','host',@ProfileKey,'email.smtp',@Config,'test://recipient',@Enabled,
                            1,@Version,@Actor,@Created,@Created);
                INSERT INTO fn_notifications_provider_profile_version
                    (Id,ProfileId,VersionNumber,ProviderTypeKey,AdapterVersion,NonSecretConfigJson,SecretReference,
                     ContentHash,PublishedById,PublishedAtUtc)
                    VALUES (@Version,@Profile,1,'email.smtp','1.0.0',@Config,'test://recipient',REPEAT('a',64),@Actor,@Created);
                """, new { Profile = profiles[i], ProfileKey = $"smtp-{i}", Enabled = i == 0 ? 0 : 1,
                    Config = i == 1 ? JsonSerializer.Serialize(inbox.Configuration) : "{}",
                    Version = i == 1 ? selected : Guid.CreateVersion7(), Actor = Guid.CreateVersion7(),
                    Created = i == 0 ? created.AddHours(-1) : created }, cancellationToken: token));
        }
        return selected;
    }

    private static async Task VerifyEndpointRaceAsync(MySqlConnection admin, IServiceProvider left,
        IServiceProvider right, Guid version, ControlledSmtpInbox inbox, NotificationOffsetClock clock, CancellationToken token)
    {
        const string address = "recipient@example.test";
        var user = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var store = left.GetRequiredService<RecipientEndpointStore>();
        var peerStore = right.GetRequiredService<RecipientEndpointStore>();
        var verify = left.GetRequiredService<RecipientEndpointVerificationService>();
        var peer = right.GetRequiredService<RecipientEndpointVerificationService>();
        var request = new CreateMyRecipientEndpointRequest(version, "email", address);
        var registrations = await Task.WhenAll(store.CreateMineAsync(user, request, token),
            peerStore.CreateMineAsync(user, request, token));
        var endpoint = registrations.Single(result => result.IsSuccess).Value!;
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointConflict, registrations.Single(result => !result.IsSuccess).Error?.Code);
        Assert.AreEqual("pending", endpoint.VerificationStatusKey);
        Assert.AreNotEqual(address, endpoint.MaskedValue);
        Assert.AreEqual(endpoint.Id, (await store.ListMineAsync(user, token)).Value!.Single().Id);
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointNotFound, (await store.DeleteMineAsync(other, endpoint.Id, token)).Error?.Code);
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointNotFound, (await verify.SendCodeAsync(other, endpoint.Id, token)).Error?.Code);

        var context = right.GetRequiredService<ICurrentTenantContextWriter>();
        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "other", "其他租户"));
        Assert.HasCount(0, (await peerStore.ListMineAsync(user, token)).Value!);
        Assert.AreEqual(NotificationsErrorCodes.ProviderProfileNotFound, (await peerStore.CreateMineAsync(user, request, token)).Error?.Code);
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointNotFound, (await peerStore.DeleteMineAsync(user, endpoint.Id, token)).Error?.Code);
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointNotFound, (await peer.SendCodeAsync(user, endpoint.Id, token)).Error?.Code);
        context.SetHost();

        var mail = inbox.ReceiveAsync("accepted", token);
        var sent = await Task.WhenAll(verify.SendCodeAsync(user, endpoint.Id, token), peer.SendCodeAsync(user, endpoint.Id, token));
        Assert.AreEqual(1, sent.Count(result => result.IsSuccess));
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointVerificationSendCooldown, sent.Single(result => !result.IsSuccess).Error?.Code);
        var old = await ReadCodeAsync(mail);
        Assert.IsFalse(inbox.HasPendingConnection);
        clock.Offset = TimeSpan.FromMinutes(2);
        mail = inbox.ReceiveAsync("accepted", token);
        Assert.IsTrue((await verify.SendCodeAsync(user, endpoint.Id, token)).IsSuccess);
        var current = await ReadCodeAsync(mail);
        Assert.AreEqual(1L, await CountConsumedAsync(endpoint.Id));
        // 两次随机码可能相同，旧挑战的失效由数据库消费状态独立确认。
        var wrong = old != current ? old : WrongCode(current);
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointVerificationCodeInvalid,
            (await verify.VerifyCodeAsync(user, endpoint.Id, new(wrong), token)).Error?.Code);
        Assert.AreEqual(1L, await admin.QuerySingleAsync<long>(new CommandDefinition("""
            SELECT COUNT(*) FROM fn_notifications_recipient_endpoint_challenge
            WHERE RecipientEndpointId=@Id AND ConsumedAtUtc IS NULL AND AttemptCount=1
            """, new { Id = endpoint.Id }, cancellationToken: token)));
        var consumed = await Task.WhenAll(verify.VerifyCodeAsync(user, endpoint.Id, new(current), token),
            peer.VerifyCodeAsync(user, endpoint.Id, new(current), token));
        Assert.AreEqual("verified", consumed.Single(result => result.IsSuccess).Value!.VerificationStatusKey);
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointNotFound, consumed.Single(result => !result.IsSuccess).Error?.Code);
        Assert.AreEqual(2L, await CountConsumedAsync(endpoint.Id));
        Assert.IsTrue((await store.DeleteMineAsync(user, endpoint.Id, token)).IsSuccess);
        Assert.AreEqual(0L, await CountConsumedAsync(endpoint.Id));
        Assert.HasCount(0, (await store.ListMineAsync(user, token)).Value!);

        var replacement = (await store.CreateMineAsync(user, request, token)).Value!;
        Assert.AreNotEqual(endpoint.Id, replacement.Id);
        mail = inbox.ReceiveAsync("accepted", token);
        Assert.IsTrue((await verify.SendCodeAsync(user, replacement.Id, token)).IsSuccess);
        var expired = await ReadCodeAsync(mail);
        clock.Offset = TimeSpan.FromMinutes(18);
        Assert.AreEqual(NotificationsErrorCodes.RecipientEndpointVerificationChallengeMissing,
            (await verify.VerifyCodeAsync(user, replacement.Id, new(expired), token)).Error?.Code);
        mail = inbox.ReceiveAsync("accepted", token);
        Assert.IsTrue((await verify.SendCodeAsync(user, replacement.Id, token)).IsSuccess);
        var badCode = WrongCode(await ReadCodeAsync(mail));
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var failure = await verify.VerifyCodeAsync(user, replacement.Id, new(badCode), token);
            Assert.AreEqual(attempt < 5 ? NotificationsErrorCodes.RecipientEndpointVerificationCodeInvalid
                : NotificationsErrorCodes.RecipientEndpointVerificationAttemptsExhausted, failure.Error?.Code);
        }
        Assert.AreEqual("failed", (await store.ListMineAsync(user, token)).Value!.Single().VerificationStatusKey);

        var received = inbox.ReceiveAsync("accepted", token);
        var identity = left.GetRequiredService<IdentityChallengeDeliveryPort>();
        var outcome = await identity.SendWithOutcomeAsync(new(Guid.CreateVersion7(),
            IdentityAccountChallengePurpose.RegistrationEmailVerification, address, "test-credential",
            clock.UtcNow.AddMinutes(5), "test-identity-delivery", "en-US"), token);
        Assert.AreEqual(IdentityChallengeDeliveryOutcome.Accepted, outcome);
        var identityMail = await received.WaitAsync(TimeSpan.FromSeconds(10), token);
        Assert.IsTrue(identityMail.Authenticated);
        Assert.AreEqual("Full.NET registration verification", identityMail.Message!.Subject);
        Assert.AreEqual(address, identityMail.Message.To.Mailboxes.Single().Address);
        Assert.IsFalse(inbox.HasPendingConnection);

        Task<long> CountConsumedAsync(Guid id) => admin.QuerySingleAsync<long>(new CommandDefinition("""
            SELECT COUNT(*) FROM fn_notifications_recipient_endpoint_challenge
            WHERE RecipientEndpointId=@Id AND ConsumedAtUtc IS NOT NULL
            """, new { Id = id }, cancellationToken: token));

        static string WrongCode(string code) => code == "000000" ? "111111" : "000000";

        async Task<string> ReadCodeAsync(Task<ControlledSmtpInbox.Observation> incoming)
        {
            var observation = await incoming.WaitAsync(TimeSpan.FromSeconds(10), token);
            Assert.IsTrue(observation.Authenticated);
            Assert.AreEqual(address, observation.Message!.To.Mailboxes.Single().Address);
            var text = observation.Message.TextBody!;
            const string prefix = "Your verification code is ";
            Assert.IsTrue(text.StartsWith(prefix, StringComparison.Ordinal));
            var code = text.Substring(prefix.Length, 6);
            Assert.IsTrue(code.All(char.IsAsciiDigit));
            return code;
        }
    }

    // 强制两个独立事务都读到空键后才允许真正插入，避免把先后登记误判为并发覆盖。
    private sealed class EndpointInsertRace
    {
        private int _arrivals;
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task WaitAsync(CancellationToken token)
        {
            if (Interlocked.Increment(ref _arrivals) == 2) _ready.TrySetResult();
            return _ready.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
        }
    }

    private sealed class EndpointInsertGate(ICommandExecutor inner, EndpointInsertRace race) : ICommandExecutor
    {
        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
        {
            if (statement == NotificationRecipientEndpointSql.Insert) await race.WaitAsync(cancellationToken);
            return await inner.ExecuteAsync(statement, parameters, cancellationToken);
        }
    }
}
