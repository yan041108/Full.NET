using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Document.Configuration;
using Full.NET.Modules.Document.Contracts;
using Full.NET.Modules.Document.Features;
using Full.NET.Modules.Document.Features.DocumentAccessLogs;
using Full.NET.Modules.Document.Features.ManageHostDocumentItems;
using Full.NET.Modules.Document.Features.ManageHostDocumentPermissions;
using Full.NET.Modules.Document.Features.ManageHostDocumentPreviewTasks;
using Full.NET.Modules.Document.Features.ManageHostDocumentShares;
using Full.NET.Modules.Document.Features.QueryHostDocumentAccessLogs;
using Full.NET.Modules.Document.Features.QueryHostDocumentStatistics;
using Full.NET.Modules.Document.Features.QueryHostRecycleBin;
using Full.NET.Modules.Document.Features.SearchHostDocuments;
using Full.NET.Modules.Document.Persistence;
using Full.NET.Modules.Document.PreviewTasks;
using Full.NET.Modules.Document.Retention;
using Full.NET.Modules.Document.Security;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Document;

[TestClass]
[DoNotParallelize]
public sealed class DocumentProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Document_paths_preserve_scope_locks_and_retention(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var token = timeout.Token;
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, token)
            : null;
        var connection = provider switch
        {
            DatabaseProvider.SqlServer => await SharedDatabaseFixture.CreateSqlServerDatabaseAsync(),
            DatabaseProvider.MySql => await SharedDatabaseFixture.CreateMySqlDatabaseAsync(),
            _ => extra!.ConnectionString,
        };
        var scenario = new DocumentProviderDatabaseScenario();
        await using var factory = new FullNetApiFactory(provider, connection,
            configureTestServices: services => services.AddSingleton<IClock>(scenario));
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>以同一组文档验证管理查询、权限快照、领取和释放事务。</summary>
internal sealed class DocumentProviderDatabaseScenario : IClock
{
    private readonly Guid _actor = Guid.CreateVersion7();
    private readonly Guid _other = Guid.CreateVersion7();
    private readonly Guid _item = Guid.CreateVersion7();
    private readonly Guid _restricted = Guid.CreateVersion7();
    private readonly Guid _deleted = Guid.CreateVersion7();
    private readonly Guid _category = Guid.CreateVersion7();
    private readonly Guid _current = Guid.CreateVersion7();
    private readonly Guid _share = Guid.CreateVersion7();
    private readonly Guid _oldSession = Guid.CreateVersion7();
    private readonly Guid _recentSession = Guid.CreateVersion7();
    private readonly Guid _firstTask = Guid.CreateVersion7();
    private readonly Guid _secondTask = Guid.CreateVersion7();
    public DateTimeOffset UtcNow { get; private set; } = new(2032, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var tenant = services.GetRequiredService<ICurrentTenant>();
        ((ICurrentTenantContextWriter)tenant).SetHost();
        var q = services.GetRequiredService<IQueryExecutor>();
        var c = services.GetRequiredService<ICommandExecutor>();
        var multi = services.GetRequiredService<IMultiResultQueryExecutor>();
        var transaction = services.GetRequiredService<ICommandTransaction>();
        var ids = services.GetRequiredService<IIdGenerator>();
        var options = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var actor = new FixtureActor(_actor, _other);
        var access = new DocumentAccessPolicy(q, actor);
        var guard = new DocumentMutationGuard(q, options);
        var taxonomy = new DocumentTaxonomyWriteGuard(q, options);
        var category = new DocumentItemCategoryReferenceService(q, options);
        var logs = new DocumentAccessLogRecorder(c, transaction, this, ids);
        var items = new HostDocumentItemQueryService(multi, q, null!, logs,
            new DocumentItemTagAssignmentService(q, c, taxonomy), options, access);
        var rights = new HostDocumentPermissionQueryService(q, transaction, options);
        var change = new HostDocumentPermissionManagementService(c, transaction, rights, this, ids, guard, actor, options, actor);
        await SeedAsync(c, token);
        await transaction.ExecuteAsync(async ct =>
        {
            await taxonomy.LockCategoriesAsync(ct);
            await taxonomy.LockTagsAsync(ct);
            Assert.IsTrue(await category.LockActiveAsync(_category, ct));
            Assert.IsTrue(await new DocumentItemWriteGuard(q, options).LockAsync(_item, ct));
            return true;
        }, token);

        var snapshot = Read(await rights.GetSnapshotAsync(_restricted, token));
        Assert.HasCount(1, Read(await change.SetPermissionsAsync(new(_restricted,
            [new(_other, ["read"])], "restricted", snapshot.Version), token)));
        var restricted = Read(await rights.GetSnapshotAsync(_restricted, token));
        Assert.AreEqual(snapshot.Version + 1, restricted.Version);
        Assert.AreEqual("restricted", restricted.VisibilityMode);
        Assert.IsFalse((await change.SetPermissionsAsync(new(_restricted, [], "host", snapshot.Version), token)).IsSuccess);
        var page = Read(await items.ListAsync(1, 1, cancellationToken: token, keyword: "fixture %_"));
        Assert.AreEqual(1L, page.Total);
        Assert.AreEqual(_item, page.Items.Single().Id);
        var history = Read(await items.ListVersionsAsync(_item, token, page: 2, pageSize: 1));
        Assert.AreEqual(3L, history.Total);
        Assert.AreEqual(2, history.Items.Single().VersionNumber);
        var search = new HostDocumentSearchService(q, actor, tenant, this, options);
        Assert.AreEqual(_item, Read(await search.SearchAsync("fixture %_", 1, token)).Items.Single().Id);
        await logs.RecordAsync(_item, "fixture %_ public", "download", "authenticated", _actor, null, token, Guid.CreateVersion7());
        var events = new HostDocumentAccessLogQueryService(multi, options, access);
        Assert.AreEqual(1L, Read(await events.ListAsync(1, 1, _item, "download", null, token)).Total);
        var stats = Read(await new HostDocumentStatisticsQueryService(q, options, access, this).GetAsync(token));
        Assert.AreEqual(1L, stats.Summary.TotalItems);
        Assert.AreEqual(1L, stats.ByType.Sum(row => row.Count));
        Assert.AreEqual(1L, stats.TodayDownloadCount);
        var shares = new HostDocumentShareQueryService(multi, q, options, access);
        var documentFilter = options.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase
            ? _item.ToString("D")[..13].ToUpperInvariant() : null;
        Assert.AreEqual(_share, Read(await shares.PageAsync(1, 1,
            new(ShareCode: "fixture-share", DocumentId: documentFilter, SortBy: "createdAt"), token)).Items.Single().Id);
        var recycle = new HostRecycleBinQueryService(multi, q, options, access);
        Assert.AreEqual(_deleted, Read(await recycle.ListAsync(1, 1, token)).Items.Single().Id);
        var previews = new HostDocumentPreviewTaskQueryService(q, multi, null!, options, access, logs, null!);
        Assert.AreEqual(2L, Read(await previews.ListAsync(1, 1, _item, "pending", token)).Total);

        var releases = new DocumentReferenceReleasePublisher(services.GetRequiredService<IOutboxWriter>());
        var previewOptions = new FixedOptions<DocumentOfficePreviewConversionOptions>(new() { TimeoutSeconds = 5 });
        var lifecycle = new DocumentPreviewLifecycle(q, c, transaction, null!, guard, releases, this, options, previewOptions);
        var runner = new DocumentPreviewTaskRunner(q, c, transaction, null!, null!, null!, this, options, previewOptions, lifecycle, ids);
        DocumentPreviewTaskRecord claimed;
        if (options.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
        {
            await using var held = services.CreateAsyncScope();
            ((ICurrentTenantContextWriter)held.ServiceProvider.GetRequiredService<ICurrentTenant>()).SetHost();
            claimed = await held.ServiceProvider.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
            {
                var heldId = await held.ServiceProvider.GetRequiredService<IQueryExecutor>().QuerySingleOrDefaultAsync<Guid>(
                    new SqlStatement("test.document.hold_preview",
                        "SELECT Id FROM fn_document_preview_task WHERE Id=@Id FOR UPDATE", SqlDataScope.HostOnly),
                    new { Id = _firstTask }, ct);
                Assert.AreEqual(_firstTask, heldId);
                return (await runner.ClaimAsync(1, ct).WaitAsync(TimeSpan.FromSeconds(10), ct)).Single();
            }, token);
            Assert.AreEqual(_secondTask, claimed.Id);
        }
        else
        {
            claimed = (await runner.ClaimAsync(1, token)).Single();
            Assert.AreEqual(_firstTask, claimed.Id);
        }
        var remaining = (await runner.ClaimAsync(1, token)).Single();
        Assert.AreNotEqual(claimed.Id, remaining.Id);
        Assert.IsEmpty(await runner.ClaimAsync(1, token));
        UtcNow = UtcNow.AddSeconds(lifecycle.LeaseSeconds);
        Assert.HasCount(2, await runner.ClaimAsync(2, token));
        Assert.AreEqual(0, await c.ExecuteAsync(DocumentPreviewTaskSql.MarkFailed,
            new { claimed.Id, claimed.Version, StatusKey = "failed", ErrorCode = "fixture", Now = UtcNow,
                CompletedAtUtc = UtcNow, NextAttemptAtUtc = (DateTimeOffset?)null }, token));

        var repo = new DocumentVersionRetentionSettingRepository(q, c, this, options);
        var prior = await repo.GetHostAsync(token);
        var version = prior?.Version ?? 0;
        Assert.IsTrue(await repo.TrySaveHostAsync(2, 1, 300, 10, version, token));
        Assert.IsTrue(await repo.TrySaveHostAsync(2, 1, 300, 9, version + 1, token));
        Assert.IsFalse(await repo.TrySaveHostAsync(2, 1, 300, 10, version + 1, token));
        var retentionOptions = new DocumentVersionRetentionOptions
        {
            MinimumRetainedVersionsPerItem = 2, MaximumRetainedHistoryVersions = 1, BatchSize = 10,
        };
        var deletion = new DocumentVersionDeletionService(q, c, transaction, releases, new FixedOptions<DocumentVersionRetentionOptions>(retentionOptions),
            this, ids, access, guard);
        var retained = await new DocumentVersionRetentionRunner(q, deletion, options).RunOnceAsync(retentionOptions, token);
        Assert.AreEqual(1, retained.VersionsDeleted);
        Assert.AreEqual(2L, Read(await items.ListVersionsAsync(_item, token, pageSize: 10)).Total);
        var purge = new HostRecycleBinManagementService(q, c, transaction, items, this, new DocumentCategoryGuard(c),
            new DocumentItemRestoreService(c, category, this, new DocumentItemTitleService(q)), access, guard, releases, options, lifecycle, ids, previewOptions);
        Assert.IsTrue(ReadBool(await purge.PurgeAsync(_deleted, token)));
        Assert.AreEqual(0L, Read(await recycle.ListAsync(1, 10, token)).Total);
        Assert.AreEqual(2L, await q.QuerySingleOrDefaultAsync<long>(new SqlStatement("test.document.reference_releases",
            "SELECT COUNT(*) FROM fn_outbox_message WHERE MessageType=@MessageType AND TenantId IS NULL", SqlDataScope.HostOnly),
            new { MessageType = DocumentFileReferenceEventTypes.Released }, token));

        await c.ExecuteAsync(DocumentDeletionFactSql.Insert,
            new { Id = Guid.CreateVersion7(), DocumentId = Guid.CreateVersion7(), ActorUserId = _actor, Now = UtcNow, RetainUntilUtc = UtcNow }, token);
        await lifecycle.MaintainAsync(token);
        Assert.AreEqual(0L, await q.QuerySingleOrDefaultAsync<long>(new SqlStatement("test.document.expired_facts",
            "SELECT COUNT(*) FROM fn_document_deletion_fact WHERE RetainUntilUtc<=@Now", SqlDataScope.HostOnly), new { Now = UtcNow }, token));
        using var cleanup = new DocumentShareSessionCleanup(services.GetRequiredService<IServiceScopeFactory>(),
            services.GetRequiredService<ILogger<DocumentShareSessionCleanup>>());
        await cleanup.RunOnceAsync(token);
        Assert.IsNull(await q.QuerySingleOrDefaultAsync<DocumentShareSessionRecord>(DocumentShareSessionSql.FindById, new { Id = _oldSession }, token));
        Assert.IsNotNull(await q.QuerySingleOrDefaultAsync<DocumentShareSessionRecord>(DocumentShareSessionSql.FindById, new { Id = _recentSession }, token));
        ((ICurrentTenantContextWriter)tenant).SetTenant(new TenantContext(Guid.CreateVersion7(), "doc-tenant", "隔离租户"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => items.ListAsync(1, 10, cancellationToken: token));
    }

    private async Task SeedAsync(ICommandExecutor c, CancellationToken token)
    {
        await c.ExecuteAsync(DocumentCategorySql.Insert, new
        {
            Id = _category, ParentId = (Guid?)null, Name = "Fixture category", SortOrder = 1, Code = "doc-fixture",
            Icon = (string?)null, Color = (string?)null, Description = (string?)null, CreatedAtUtc = UtcNow, Version = 1,
        }, token);
        foreach (var (id, suffix) in new[] { (_item, "public"), (_restricted, "restricted"), (_deleted, "deleted") })
            await c.ExecuteAsync(DocumentItemSql.Insert, new
            {
                Id = id, CategoryId = _category, Title = "fixture %_ " + suffix, Description = (string?)null, DocumentNo = "FIX-" + suffix,
                DocumentType = (int)HostDocumentType.Document, Status = (int)HostDocumentStatus.Published,
                Sort = 1, Thumbnail = (string?)null, CreatedAtUtc = UtcNow, CreatedByUserId = id == _restricted ? _other : _actor, Version = 1,
            }, token);

        foreach (var item in new[] { _item, _deleted })
        {
            var count = item == _item ? 3 : 1;
            var current = item == _item ? _current : Guid.CreateVersion7();
            for (var number = 1; number <= count; number++)
                await c.ExecuteAsync(DocumentItemSql.InsertVersion, new
                {
                    Id = number == count ? current : Guid.CreateVersion7(), DocumentItemId = item, FileId = Guid.CreateVersion7(),
                    VersionNumber = number, ContentHash = new string('0', 64), SizeBytes = 123L,
                    ChangeDescription = (string?)null, FileName = "fixture.txt", MimeType = "text/plain", Extension = "txt",
                    UploadedByUserId = _actor, CreatedAtUtc = UtcNow,
                }, token);
            await c.ExecuteAsync(new SqlStatement("test.document.set_current", """
                UPDATE fn_document_item SET CurrentVersionId=@Current, LastVersionNumber=@Count WHERE Id=@Id
                """, SqlDataScope.HostOnly), new { Id = item, Current = current, Count = count }, token);
        }
        await c.ExecuteAsync(DocumentItemSql.SoftDelete, new { Id = _deleted, DeletedAtUtc = UtcNow, DeletedByUserId = _actor, Version = 1 }, token);
        await c.ExecuteAsync(DocumentShareSql.Insert, new
        {
            Id = _share, DocumentId = _item, ActorUserId = _actor, RequestKey = Guid.CreateVersion7(), ShareCode = "fixture-share",
            CreatedAtUtc = UtcNow, ExpireTime = UtcNow.AddDays(1), PasswordHash = (string?)null, MaxAccessCount = 50, Version = 1,
        }, token);
        foreach (var (id, hours) in new[] { (_oldSession, -25), (_recentSession, -23) })
            await c.ExecuteAsync(DocumentShareSessionSql.Insert, new
            {
                Id = id, ShareId = _share, DocumentId = _item, VersionId = _current, RequestKey = Guid.CreateVersion7(),
                AccessRevision = 1L, PolicyRevision = 1L, CreatedAtUtc = UtcNow.AddDays(-2), ExpiresAtUtc = UtcNow.AddHours(hours),
            }, token);
        foreach (var (id, seconds) in new[] { (_firstTask, -2), (_secondTask, -1) })
            await c.ExecuteAsync(DocumentPreviewTaskSql.Insert, new
            {
                Id = id, DocumentItemId = _item, VersionId = _current, DocumentTitle = "fixture %_ public", SourceFileId = Guid.CreateVersion7(),
                SourceFileName = "fixture.docx", SourceMimeType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                OutputFileId = (Guid?)null, StatusKey = "pending", ProviderKey = "fixture", ErrorCode = (string?)null,
                RequestedByUserId = _actor, CreatedAtUtc = UtcNow.AddSeconds(seconds), StartedAtUtc = (DateTimeOffset?)null,
                CompletedAtUtc = (DateTimeOffset?)null, Version = 1, SourceReferenceId = Guid.CreateVersion7(), OutputReferenceId = (Guid?)null,
                OutputOwnerId = Guid.CreateVersion7(), AttemptCount = 0, NextAttemptAtUtc = (DateTimeOffset?)null, LeaseExpiresAtUtc = (DateTimeOffset?)null,
            }, token);
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private static bool ReadBool(Result<bool> result)
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        return result.Value;
    }

    private sealed class FixtureActor(Guid user, Guid other) : IDocumentActorContext, ICurrentSessionAuthorization, IHostUserBatchSelectionDirectory
    {
        public Guid? UserId => user;

        public Task<AuthorizedSessionActor?> AuthorizeAsync(string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult<AuthorizedSessionActor?>(permissionCode == HostDocumentPermissions.Read ? new(user, null, user) : null);

        public Task<AuthorizedSessionActor?> AuthorizeAllAsync(IReadOnlyCollection<string> permissionCodes, CancellationToken cancellationToken = default) =>
            Task.FromResult<AuthorizedSessionActor?>(permissionCodes.Count == 1 && permissionCodes.Contains(HostDocumentPermissions.Read)
                ? new(user, null, user) : null);

        public Task<IReadOnlyDictionary<Guid, HostUserDirectoryEntry>> FindActiveHostUsersAsync(
            IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, HostUserDirectoryEntry>>(userIds.Where(id => id == user || id == other)
                .ToDictionary(id => id, id => new HostUserDirectoryEntry(id, "fixture", "测试用户")));
    }

    private sealed class FixedOptions<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;
        public T Get(string? name) => value;
        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
