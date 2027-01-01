using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Notifications;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Notifications.Features.ManageHostAnnouncements;
using Full.NET.Modules.Notifications.Features.ManageMyHostAnnouncements;
using Full.NET.Modules.Notifications.Features.ManageMyInboxMessages;
using Full.NET.Modules.Organization.Contracts;
using Full.NET.Realtime;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Migrations;

public sealed partial class MySqlProtocolEngineBoundaryTests
{
    [TestMethod]
    [DataRow(false, DisplayName = "TiDB 公告目标、回执和站内信隔离")]
    [DataRow(true, DisplayName = "OceanBase 公告目标、回执和站内信隔离")]
    public Task Distributed_notification_announcement_and_inbox(bool oceanBase) =>
        WithDatabaseAsync(oceanBase, VerifyAnnouncementAndInboxAsync);

    private static async Task VerifyAnnouncementAndInboxAsync(
        MySqlConnectionStringBuilder settings, bool oceanBase, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("fullnet-notification-inbox-");
        try
        {
            settings.GuidFormat = MySqlGuidFormat.Binary16;
            await using var admin = new MySqlConnection(settings.ConnectionString);
            await admin.OpenAsync(token);
            Task<int> ExecuteAsync(string sql) => admin.ExecuteAsync(new CommandDefinition(sql, cancellationToken: token));
            if (!oceanBase) await ExecuteAsync("SET GLOBAL tidb_enable_check_constraint = ON");
            await ExecuteAsync("CREATE DATABASE fullnet_inbox");
            settings.Database = "fullnet_inbox";
            await admin.ChangeDatabaseAsync(settings.Database, token);
            var manifest = new FrameworkManifestMigrationOptions { ContentRoot = root.FullName };
            // 公告发布会锁定消息流所有权，站内信的可空 IntentId 也要求保留意图表。
            await File.WriteAllTextAsync(Path.Combine(root.FullName, manifest.RelativePath), """
                {"migrationInventory":{"selectionStatus":"preset-test","scripts":[
                  {"name":"001_Foundation.sql"},{"name":"009_UuidBinaryContract.sql"},
                  {"name":"028_NotificationsAnnouncement.sql"},{"name":"029_NotificationsInboxMessage.sql"},
                  {"name":"094_MessagingStreamOwnership.sql"},{"name":"104_NotificationsPlatformExtension.sql"},
                  {"name":"106_NotificationsAnnouncementLifecycle.sql"},
                  {"name":"142_NotificationsAnnouncementReadReceipt.sql"}]}}
                """, token);
            var provider = oceanBase ? DatabaseProvider.OceanBase : DatabaseProvider.TiDb;
            var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
            {
                Provider = provider, ConnectionString = settings.ConnectionString, OceanBaseTenant = oceanBase ? "test" : null,
                MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16,
            }), NullLoggerFactory.Instance, Options.Create(new UuidBinaryContractOptions()),
                Options.Create(new PreV1NamingContractOptions()), Options.Create(manifest));
            Assert.AreEqual(2, (await runner.MigrateAsync(token)).ExecutedScriptCount);

            settings.UserID = oceanBase ? "inbox_app@test" : "inbox_app";
            settings.Password = Guid.NewGuid().ToString("N");
            await ExecuteAsync($"""
                CREATE USER 'inbox_app'@'%' IDENTIFIED BY '{settings.Password}';
                GRANT SELECT ON fullnet_inbox.SchemaVersions TO 'inbox_app'@'%';
                GRANT SELECT ON fullnet_inbox.fn_uuid_contract_state TO 'inbox_app'@'%';
                GRANT SELECT ON fullnet_inbox.fn_notifications_inbox_message TO 'inbox_app'@'%';
                GRANT SELECT,INSERT,UPDATE ON fullnet_inbox.fn_notifications_announcement TO 'inbox_app'@'%';
                GRANT SELECT,INSERT ON fullnet_inbox.fn_notifications_announcement_target_user TO 'inbox_app'@'%';
                GRANT SELECT,INSERT ON fullnet_inbox.fn_notifications_announcement_target_organization TO 'inbox_app'@'%';
                GRANT SELECT,INSERT ON fullnet_inbox.fn_notifications_announcement_read_receipt TO 'inbox_app'@'%';
                GRANT INSERT ON fullnet_inbox.fn_outbox_message TO 'inbox_app'@'%';
                """);
            if (oceanBase)
            {
                await ExecuteAsync("GRANT SELECT ON oceanbase.DBA_OB_TENANTS TO 'inbox_app'@'%'");
                await ExecuteAsync("GRANT EXECUTE ON PROCEDURE fullnet_inbox.fn_messaging_lock_producer TO 'inbox_app'@'%'");
            }
            else await ExecuteAsync("GRANT SELECT ON fullnet_inbox.fn_messaging_stream_ownership TO 'inbox_app'@'%'");

            var directory = new AnnouncementDirectory();
            using var host = await BuildNotificationWorkerAsync(provider, settings.ConnectionString,
                "Full.NET.IntegrationTests.DistributedInbox", services =>
                {
                    services.PostConfigure<FrameworkManifestMigrationOptions>(options => options.ContentRoot = root.FullName);
                    services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
                    services.AddSingleton<IRealtimePublisher>(NullRealtimePublisher.Instance);
                    services.AddSingleton<IHostUserBatchSelectionDirectory>(directory);
                    services.AddSingleton<IHostUserDisplayDirectory>(directory);
                    services.AddSingleton<IHostActiveUserCountReader>(directory);
                    services.AddSingleton<ITenantOrganizationUnitDirectory>(directory);
                    services.AddSingleton<ITenantOrganizationUserMembershipReader>(directory);
                    services.AddScoped<NotificationRealtimeDelivery>();
                    services.AddScoped<HostAnnouncementAudienceValidator>();
                    services.AddScoped<HostAnnouncementManagementService>();
                    services.AddScoped<HostAnnouncementQueryService>();
                    services.AddScoped<HostAnnouncementReadStatsQueryService>();
                    services.AddScoped<HostAnnouncementRecipientGuard>();
                    services.AddScoped<MyHostAnnouncementQueryService>();
                    services.AddScoped<MyHostAnnouncementManagementService>();
                    services.AddScoped<MyInboxQueryService>();
                });
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ICurrentTenantContextWriter>().SetHost();
            await VerifyAnnouncementAudienceAsync(admin, services, directory, token);
            await VerifyInboxDirectionsAsync(admin, services, directory, token);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static async Task VerifyAnnouncementAudienceAsync(MySqlConnection admin, IServiceProvider services,
        AnnouncementDirectory directory, CancellationToken token)
    {
        var actor = Guid.CreateVersion7();
        var member = directory.Users[0];
        var outsider = Guid.CreateVersion7();
        var management = services.GetRequiredService<HostAnnouncementManagementService>();
        var queries = services.GetRequiredService<HostAnnouncementQueryService>();
        var received = services.GetRequiredService<MyHostAnnouncementQueryService>();
        var reads = services.GetRequiredService<MyHostAnnouncementManagementService>();
        var stats = services.GetRequiredService<HostAnnouncementReadStatsQueryService>();

        var draft = (await management.CreateAsync(actor, new("direct", "body", AudienceKind: "users",
            TargetUserIds: directory.Users), token)).Value!;
        CollectionAssert.AreEqual(directory.Users.Order().ToArray(), draft.TargetUserIds.ToArray());
        Assert.IsFalse((await management.CreateAsync(actor, new("overflow", "body", AudienceKind: "users",
            TargetUserIds: [.. directory.Users, outsider]), token)).IsSuccess);
        var org = (await management.CreateAsync(actor, new("org-100%", "body", AudienceKind: "organizations",
            TargetOrganizations: [directory.Target, directory.Second, directory.Target]), token)).Value!;
        Assert.HasCount(2, org.TargetOrganizations);
        Assert.AreEqual(0L, (await received.ListAsync(member, 1, 10, null, token)).Value!.Total);
        foreach (var item in new[] { draft, org })
            Assert.IsTrue((await management.PublishAsync(actor, item.Id, item.Version, token)).IsSuccess);
        Assert.AreEqual(2L, await admin.QuerySingleAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM fn_outbox_message WHERE MessageType=@Type AND TenantId IS NULL",
            new { Type = NotificationRealtimeEventTypes.AnnouncementPublished }, cancellationToken: token)));
        var listed = (await queries.ListAsync(1, 10, new(Status: "published"), token)).Value!;
        Assert.AreEqual(2L, listed.Total);
        Assert.HasCount(100, listed.Items.Single(row => row.Id == draft.Id).TargetUserIds);
        Assert.HasCount(0, (await queries.ListAsync(int.MaxValue, 100, new(), token)).Value!.Items);

        // 非成员分别拥有匹配的租户或机构，不能把两段关系拼成有效成员。
        Assert.AreEqual(0L, (await received.ListAsync(outsider, 1, 10, null, token)).Value!.Total);
        Assert.IsFalse((await reads.MarkReadAsync(outsider, org.Id, token)).IsSuccess);
        Assert.AreEqual(2, (await received.GetUnreadCountAsync(member, token)).Value!.UnreadCount);
        var page = (await received.ListAsync(member, 1, 1, null, token)).Value!;
        Assert.AreEqual(2L, page.Total);
        var next = (await received.ListAsync(member, 2, 1, null, token)).Value!;
        Assert.AreNotEqual(page.Items.Single().Id, next.Items.Single().Id);
        Assert.HasCount(0, (await received.ListAsync(member, int.MaxValue, 100, null, token)).Value!.Items);
        Assert.IsTrue((await reads.MarkReadAsync(member, org.Id, token)).Value!.IsRead);
        Assert.IsTrue((await reads.MarkReadAsync(member, org.Id, token)).Value!.IsRead);
        Assert.AreEqual(1, (await received.GetUnreadCountAsync(member, token)).Value!.UnreadCount);
        var filtered = (await received.ListAsync(member, 1, 10, new("100%", true), token)).Value!;
        Assert.AreEqual(org.Id, filtered.Items.Single().Id);
        var receipts = (await stats.ListReceiptsAsync(org.Id, 1, 10, token)).Value!;
        Assert.AreEqual(1L, receipts.Total);
        Assert.AreEqual(member, receipts.Items.Single().UserId);
        Assert.HasCount(0, (await stats.ListReceiptsAsync(org.Id, int.MaxValue, 100, token)).Value!.Items);
        Assert.AreEqual(1L, (await stats.GetStatsAsync(org.Id, token)).Value!.ReadCount);
    }

    private static async Task VerifyInboxDirectionsAsync(MySqlConnection admin, IServiceProvider services,
        AnnouncementDirectory directory, CancellationToken token)
    {
        var sender = directory.Users[0];
        var recipient = directory.Users[1];
        var tenant = directory.Target.TenantId;
        var ids = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() }.Order().ToArray();
        var other = Guid.CreateVersion7();
        await admin.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_notifications_inbox_message
                (Id,TenantId,RecipientUserId,Title,Content,Status,CreatedAtUtc,CreatedByUserId,ScopeKey,TenantScopeKey)
            VALUES (@Second,NULL,@Recipient,'second','text','unread',@Created,@Sender,'host','host'),
                   (@First,NULL,@Recipient,'first','text','unread',@Created,@Sender,'host','host'),
                   (@Other,@Tenant,@Recipient,'tenant','private','unread',@Created,@Sender,'tenant',@Scope)
            """, new { First = ids[0], Second = ids[1], Other = other, Tenant = tenant, Scope = $"tenant:{tenant:N}",
                Sender = sender, Recipient = recipient, Created = DateTime.UtcNow }, cancellationToken: token));
        var inbox = services.GetRequiredService<MyInboxQueryService>();
        var first = (await inbox.ListAsync(recipient, 1, 1, cancellationToken: token)).Value!;
        Assert.AreEqual(2L, first.Total);
        Assert.AreEqual(ids[0], first.Items.Single().Id);
        Assert.AreEqual(ids[1], (await inbox.ListAsync(recipient, 2, 1, cancellationToken: token)).Value!.Items.Single().Id);
        var sent = (await inbox.ListSentAsync(sender, 1, 10, cancellationToken: token)).Value!;
        Assert.AreEqual(2L, sent.Total);
        CollectionAssert.AreEqual(ids, sent.Items.Select(row => row.Id).ToArray());
        Assert.AreEqual(0L, (await inbox.ListAsync(sender, 1, 10, cancellationToken: token)).Value!.Total);
        Assert.AreEqual(0L, (await inbox.ListSentAsync(recipient, 1, 10, cancellationToken: token)).Value!.Total);
        Assert.HasCount(0, (await inbox.ListAsync(recipient, int.MaxValue, 100, cancellationToken: token)).Value!.Items);
        Assert.HasCount(0, (await inbox.ListSentAsync(sender, int.MaxValue, 100, cancellationToken: token)).Value!.Items);
        services.GetRequiredService<ICurrentTenantContextWriter>().SetTenant(new TenantContext(tenant, "test", "测试租户"));
        Assert.AreEqual(other, (await inbox.ListAsync(recipient, 1, 10, cancellationToken: token)).Value!.Items.Single().Id);
        Assert.AreEqual(other, (await inbox.ListSentAsync(sender, 1, 10, cancellationToken: token)).Value!.Items.Single().Id);
        Assert.IsFalse((await inbox.GetAsync(recipient, ids[0], token)).IsSuccess);
    }

    // 仅替换跨模块目录端口。目标写入、可见性、回执与 Outbox 均使用真实通知服务和数据库。
    private sealed class AnnouncementDirectory : IHostUserBatchSelectionDirectory, IHostUserDisplayDirectory,
        IHostActiveUserCountReader, ITenantOrganizationUnitDirectory, ITenantOrganizationUserMembershipReader
    {
        public Guid[] Users { get; } = Enumerable.Range(0, 100).Select(_ => Guid.CreateVersion7()).ToArray();
        public HostAnnouncementTargetOrganization Target { get; } = new(Guid.CreateVersion7(), Guid.CreateVersion7());
        public HostAnnouncementTargetOrganization Second { get; } = new(Guid.CreateVersion7(), Guid.CreateVersion7());

        public Task<IReadOnlyDictionary<Guid, HostUserDirectoryEntry>> FindActiveHostUsersAsync(
            IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) => FindHostUsersAsync(userIds, cancellationToken);

        public Task<IReadOnlyDictionary<Guid, HostUserDirectoryEntry>> FindHostUsersAsync(
            IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, HostUserDirectoryEntry>>(Users.Intersect(userIds)
                .ToDictionary(id => id, id => new HostUserDirectoryEntry(id, "test", "测试用户")));

        public Task<long> CountActiveHostUsersAsync(CancellationToken cancellationToken) => Task.FromResult(Users.LongLength);

        public Task<bool> AreActiveUnitsAsync(IReadOnlyCollection<TenantOrganizationMembershipTarget> targets,
            CancellationToken cancellationToken) => Task.FromResult(targets.All(item => Matches(item.TenantId, item.OrganizationUnitId)));

        public Task<TenantOrganizationUnitDirectoryEntry?> FindActiveUnitAsync(Guid tenantId, Guid unitId,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> IsActiveMemberAsync(Guid tenantId, Guid organizationUnitId, Guid userId,
            CancellationToken cancellationToken) => Task.FromResult(userId == Users[0] && Matches(tenantId, organizationUnitId));

        public Task<IReadOnlyList<TenantOrganizationMembershipEntry>> ListActiveMembershipsAsync(Guid userId,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<TenantOrganizationMembershipEntry>>(
                userId == Users[0]
                    ? [new(Target.TenantId, Target.OrganizationUnitId), new(Second.TenantId, Second.OrganizationUnitId)]
                    : [new(Target.TenantId, Second.OrganizationUnitId), new(Second.TenantId, Target.OrganizationUnitId)]);

        public Task<long> CountDistinctActiveMembersAsync(IReadOnlyList<TenantOrganizationMembershipTarget> organizationTargets,
            CancellationToken cancellationToken) => Task.FromResult(organizationTargets.Any(item =>
                Matches(item.TenantId, item.OrganizationUnitId)) ? 1L : 0L);

        private bool Matches(Guid tenant, Guid unit) => (tenant, unit) == (Target.TenantId, Target.OrganizationUnitId)
            || (tenant, unit) == (Second.TenantId, Second.OrganizationUnitId);
    }
}
