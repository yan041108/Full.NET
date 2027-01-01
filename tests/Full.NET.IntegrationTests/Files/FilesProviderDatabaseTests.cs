using System.Security.Cryptography;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Files.Cleanup;
using Full.NET.Modules.Files.Contracts;
using Full.NET.Modules.Files.Features.HostFileReferences;
using Full.NET.Modules.Files.Features.ManageHostFiles;
using Full.NET.Modules.Files.Features.ManageHostFolders;
using Full.NET.Modules.Files.Features.TenantResourceFiles;
using Full.NET.Modules.Files.Features.WorkflowReadCapabilities;
using Full.NET.Modules.Files.Reconciliation;
using Full.NET.Modules.Files.Storage;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Files;

[TestClass]
[DoNotParallelize]
public sealed class FilesProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Files_preserve_paging_reconciliation_and_read_boundaries(DatabaseProvider provider)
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
        await new FilesProviderDatabaseScenario().VerifyAsync(factory.Services, token);
    }
}

/// <summary>用真实文件元数据执行六库目录、对账和读取能力用例，对象存储与租户目录使用固定夹具。</summary>
internal sealed class FilesProviderDatabaseScenario : IClock
{
    private static readonly byte[] Blob = [1, 2, 3];
    private static readonly string ContentHash = Convert.ToHexStringLower(SHA256.HashData(Blob));
    private readonly Guid _actor = Guid.CreateVersion7();
    private readonly Guid _root = Guid.CreateVersion7();
    private readonly Guid _child = Guid.CreateVersion7();
    private readonly Guid _first = Guid.CreateVersion7();
    private readonly Guid _second = Guid.CreateVersion7();
    private readonly Guid _pending = Guid.CreateVersion7();
    private readonly Guid _activeClaim = Guid.CreateVersion7();
    private readonly Guid _pendingClaim = Guid.CreateVersion7();
    private readonly Guid _heldTombstone = Guid.CreateVersion7();
    private readonly Guid _deleted = Guid.CreateVersion7();
    private readonly Guid _tenant = Guid.CreateVersion7();
    private readonly Guid _recipient = Guid.CreateVersion7();
    private readonly Guid _resource = Guid.CreateVersion7();
    private readonly Guid _source = Guid.CreateVersion7();
    private readonly Guid _otherSource = Guid.CreateVersion7();
    private readonly Guid _pendingResource = Guid.CreateVersion7();
    private readonly Guid _pendingResourceOwner = Guid.CreateVersion7();

    public DateTimeOffset UtcNow { get; private set; } = new(2025, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var tenant = sp.GetRequiredService<ICurrentTenant>();
        var writer = (ICurrentTenantContextWriter)tenant;
        writer.SetHost();
        var query = sp.GetRequiredService<IQueryExecutor>();
        var commands = sp.GetRequiredService<ICommandExecutor>();
        var database = sp.GetRequiredService<IOptions<DatabaseOptions>>();
        var transactionState = sp.GetRequiredService<IDataTransactionState>();
        var ids = sp.GetRequiredService<IIdGenerator>();

        var objects = new FixtureStorage(_deleted.ToString("N"), _source.ToString("N"), _otherSource.ToString("N"), _pendingResource.ToString("N"));
        var registry = new FileStorageProviderRegistry([objects], Options.Create(new FileStorageOptions { DefaultProviderKey = objects.ProviderKey }));
        var directories = new FixtureTenants(_tenant, _recipient);
        await SeedAsync(commands, objects.ProviderKey, token);
        await VerifyHostAsync(query, commands, database, sp.GetRequiredService<ICommandTransaction>(), registry, objects, token);
        await VerifyTenantAsync(query, commands, database, transactionState, ids, tenant, writer, registry, directories, token);
    }

    private async Task VerifyHostAsync(IQueryExecutor query, ICommandExecutor commands, IOptions<DatabaseOptions> database,
        ICommandTransaction transaction, FileStorageProviderRegistry registry, FixtureStorage objects, CancellationToken token)
    {
        var folders = new HostFolderQueryService(query, database);
        var roots = Read(await folders.GetTreeAsync(cancellationToken: token));
        Assert.IsTrue(roots.Single(row => row.Id == _root).HasChildren);
        Assert.AreEqual(_child, Read(await folders.GetTreeAsync(_root, token)).Single().Id);
        Assert.AreEqual(2, await folders.GetDepthAsync(_child, token));

        var files = new HostFileQueryService(query, new HostFileContentReader(query, registry), database);
        var filters = HostFileListFilter.ForFolder(_child).WithFileNameContains("!%_")
            with { FromUtc = UtcNow.AddHours(-1), ToUtc = UtcNow.AddHours(1) };
        var first = Read(await files.ListAsync(1, 1, filters, token));
        var second = Read(await files.ListAsync(2, 1, filters, token));
        Assert.AreEqual(2L, first.Total);
        Assert.AreEqual(first.Total, second.Total);
        CollectionAssert.AreEquivalent(new[] { _first, _second }, new[] { first.Items.Single().Id, second.Items.Single().Id });
        Assert.IsEmpty(Read(await files.ListAsync(int.MaxValue, 100, filters, token)).Items);
        var references1 = Read(await files.ListReferencesAsync(_first, 1, 1, token));
        var references2 = Read(await files.ListReferencesAsync(_first, 2, 1, token));
        Assert.AreEqual(2L, references1.Total);
        CollectionAssert.AreEquivalent(new[] { _activeClaim, _pendingClaim },
            new[] { references1.Items.Single().Id, references2.Items.Single().Id });
        Assert.IsTrue(await transaction.ExecuteAsync(ct => files.TryAcquireHostFileRowLockAsync(_first, ct), token));

        var pending = new PendingHostFileReconciliationRunner(query, commands, registry, [], database, this);
        Assert.AreEqual(1, (await pending.RunOnceAsync(new() { Enabled = true, BatchSize = 1, MaxBatchesPerRun = 1 }, token)).Purged);
        Assert.AreEqual(0L, await CountHostFileAsync(query, _pending, token));

        var probe = new MissingClaimProbe();
        var pendingClaims = new PendingHostFileReferenceClaimReconciliationRunner(query, commands, [probe], database, this);
        var activeClaims = new ActiveHostFileReferenceClaimReconciliationRunner(query, commands, [probe], database, this);
        Assert.AreEqual(1, (await pendingClaims.RunOnceAsync(new() { BatchSize = 1, MaxBatchesPerRun = 1 }, token)).Released);
        Assert.AreEqual(1, (await activeClaims.RunOnceAsync(new() { BatchSize = 1, MaxBatchesPerRun = 1 }, token)).Released);
        Assert.IsTrue(Read(await files.ListReferencesAsync(_first, 1, 10, token)).Items.All(row => row.State == "released"));

        var cleanup = new DeletedHostFileBlobCleanupRunner(query, commands, registry, database, clock: this);
        var cleanupOptions = new DeletedHostFileBlobCleanupOptions { Enabled = true, BatchSize = 1, MaxBatchesPerRun = 1 };
        Assert.AreEqual(1, (await cleanup.RunOnceAsync(cleanupOptions, token)).BlobFailures);
        Assert.AreEqual(1, (await cleanup.RunOnceAsync(cleanupOptions, token)).Purged);
        Assert.AreEqual(0L, await CountHostFileAsync(query, _deleted, token));
        Assert.AreEqual(1L, await CountHostFileAsync(query, _heldTombstone, token));
        Assert.IsFalse(objects.Contains(_deleted.ToString("N")));
    }

    private async Task VerifyTenantAsync(IQueryExecutor query, ICommandExecutor commands, IOptions<DatabaseOptions> database,
        IDataTransactionState transactionState, IIdGenerator ids, ICurrentTenant tenant, ICurrentTenantContextWriter writer,
        FileStorageProviderRegistry registry, FixtureTenants directories, CancellationToken token)
    {
        var quota = new NullTenantFileStorageQuotaPort();
        var reconciler = new PendingTenantResourceFileReconciliationRunner(query, commands, registry, [], directories, writer, database, this, quota);
        Assert.AreEqual(1, (await reconciler.RunOnceAsync(new() { BatchSize = 1, MaxBatchesPerRun = 1 }, token)).Promoted);
        writer.SetTenant(directories.Resolve(_tenant));
        Assert.AreEqual("ready", await query.QuerySingleOrDefaultAsync<string>(new("test.files.tenant_status",
            "SELECT StatusKey FROM fn_files_tenant_resource_file WHERE TenantId=@TenantId AND Id=@Id",
            SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId), new { Id = _pendingResource }, token));

        var capabilities = new WorkflowFileReadCapabilityStore(query, commands, tenant, transactionState, this, ids, directories, registry, database);
        var expires = UtcNow.AddMinutes(2);
        var call = Guid.CreateVersion7();
        var awaitingExpiry = Guid.CreateVersion7();
        var first = Read(await capabilities.IssueAsync(new(call, "input", "fixture", _source, _resource, _recipient, expires), token));
        var second = Read(await capabilities.IssueAsync(new(awaitingExpiry, "input", "fixture", _source, _resource, _recipient, expires), token));
        writer.SetTenant(directories.Resolve(_recipient));
        Assert.IsNotNull(await capabilities.DescribeAsync(first.Id, call, token));
        Assert.IsNull(await capabilities.DescribeAsync(first.Id, awaitingExpiry, token));
        Assert.IsTrue(await capabilities.ReleaseIssuedAsync(call, token));
        Assert.IsNotNull(await capabilities.DescribeAsync(first.Id, call, token));

        writer.SetTenant(directories.Resolve(_tenant));
        Assert.IsTrue(await capabilities.ReleaseIssuedAsync(call, token));
        writer.SetTenant(directories.Resolve(_recipient));
        Assert.IsNull(await capabilities.DescribeAsync(first.Id, call, token));
        Assert.IsNotNull(await capabilities.DescribeAsync(second.Id, awaitingExpiry, token));
        UtcNow = expires;
        Assert.IsNull(await capabilities.DescribeAsync(second.Id, awaitingExpiry, token));
        writer.SetHost();
        Assert.AreEqual(1, await capabilities.ExpireAsync(token));
        Assert.AreEqual(0, await capabilities.ExpireAsync(token));

        var tenantFiles = new TenantResourceFileStore(query, commands, writer, transactionState, registry, [], this, ids,
            Options.Create(new LocalFileStorageOptions()), quota, directories, database);
        writer.SetTenant(directories.Resolve(_tenant));
        Assert.IsTrue(await tenantFiles.ReleaseOwnedAsync("workflow", _resource, token));
        writer.SetTenant(directories.Resolve(_recipient));
        Assert.AreEqual(1L, await query.QuerySingleOrDefaultAsync<long>(new("test.files.isolated_owned",
            "SELECT COUNT(*) FROM fn_files_tenant_resource_file WHERE TenantId=@TenantId AND Id=@Id AND StatusKey='ready'",
            SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId), new { Id = _otherSource }, token));
    }

    private async Task SeedAsync(ICommandExecutor commands, string provider, CancellationToken token)
    {
        Task<int> Insert(string table, string sql, object args) => commands.ExecuteAsync(new("test.files.seed_" + table,
            "INSERT INTO " + table + " " + sql, SqlDataScope.HostOnly), args, token);
        foreach (var (id, parent, name) in new[] { (_root, (Guid?)null, "fixture-root"), (_child, (Guid?)_root, "fixture-child") })
            await Insert("fn_files_folder", """
                (Id,ParentId,TenantId,Name,DisplayOrder,Revision,CreatedAtUtc,CreatedByUserId)
                VALUES (@Id,@Parent,NULL,@Name,0,0,@Now,@Actor)
                """, new { Id = id, Parent = parent, Name = name, Now = UtcNow, Actor = _actor });
        foreach (var (id, state, name, folder, age, deleted, storage) in new[] {
                     (_first, "ready", "fixture!%_one.bin", (Guid?)_child, 0, (DateTimeOffset?)null, provider),
                     (_second, "ready", "fixture!%_two.bin", (Guid?)_child, 0, null, provider),
                     (_pending, "pending", "pending.bin", null, -60, null, provider),
                     (_heldTombstone, "ready", "held.bin", null, -70, UtcNow.AddMinutes(-20), "missing_storage"),
                     (_deleted, "ready", "deleted.bin", null, -70, UtcNow.AddMinutes(-19), provider) })
            await Insert("fn_files_file", """
                (Id,TenantId,FolderId,OriginalFileName,ContentType,SizeBytes,ProviderKey,StorageKey,
                 ContentHash,StorageState,CreatedAtUtc,CreatedByUserId,DeletedAtUtc)
                VALUES (@Id,NULL,@Folder,@Name,'application/octet-stream',3,@Provider,@Key,
                @Hash,@State,@Created,@Actor,@Deleted)
                """, new { Id = id, Folder = folder, Name = name, Provider = storage, Key = id.ToString("N"),
                    Hash = ContentHash, State = state, Created = UtcNow.AddMinutes(age), Actor = _actor, Deleted = deleted });

        foreach (var (id, state, confirmed) in new[] { (_pendingClaim, "pending", (DateTimeOffset?)null), (_activeClaim, "active", UtcNow.AddHours(-1)) })
            await Insert("fn_files_file_reference_claim", """
                (Id,IdempotencyKey,FileId,ConsumerModule,ConsumerReferenceId,State,ContentHash,SizeBytes,
                 CreatedAtUtc,UpdatedAtUtc,ConfirmedAtUtc)
                VALUES (@Id,@Key,@FileId,'files_fixture',@Reference,@State,@Hash,3,@Created,@Created,@Confirmed)
                """, new { Id = id, Key = id.ToString("N"), FileId = _first, Reference = Guid.CreateVersion7(),
                    State = state, Hash = ContentHash, Created = UtcNow.AddHours(-1), Confirmed = confirmed });

        foreach (var (id, tenant, owner, state, created) in new[] {
                     (_source, _tenant, _resource,"ready", UtcNow), (_otherSource, _recipient, _resource, "ready", UtcNow),
                     (_pendingResource, _tenant, _pendingResourceOwner, "pending", UtcNow.AddHours(-1)) })
            await Insert("fn_files_tenant_resource_file", """
                (Id,TenantId,OwnerModuleKey,ResourceId,OriginalFileName,ContentType,SizeBytes,ContentHash,
                 ProviderKey,StorageKey,StatusKey,CreatedByUserId,CreatedAtUtc)
                VALUES (@Id,@Tenant,'workflow',@Owner,'fixture.bin','application/octet-stream',3,@Hash,@Provider,@Key,@State,@Actor,@Created)
                """, new { Id = id, Tenant = tenant, Owner = owner, Hash = ContentHash, Provider = provider,
                    Key = id.ToString("N"), State = state, Actor = _actor, Created = created });
    }

    private static Task<long> CountHostFileAsync(IQueryExecutor query, Guid id, CancellationToken token) =>
        query.QuerySingleOrDefaultAsync<long>(new("test.files.host_exists",
            "SELECT COUNT(*) FROM fn_files_file WHERE Id=@Id AND TenantId IS NULL", SqlDataScope.HostOnly), new { Id = id }, token);

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private sealed class FixtureTenants(params Guid[] ids) : IIdentityActiveTenantDirectory, IActiveTenantContextResolver
    {
        internal TenantContext Resolve(Guid id) => new(id, id.ToString("N"), "Files 验证租户");
        public Task<bool> IsActiveTenantAsync(Guid id, CancellationToken token = default) => Task.FromResult(ids.Contains(id));
        public Task<IReadOnlyList<IdentityActiveTenantDirectoryEntry>> ListActiveTenantsAsync(CancellationToken token = default) =>
            Task.FromResult<IReadOnlyList<IdentityActiveTenantDirectoryEntry>>(ids.Select(id => new IdentityActiveTenantDirectoryEntry(id, id.ToString("N"), "Files 验证租户")).ToArray());
        public Task<TenantContext?> ResolveActiveByIdAsync(Guid id, CancellationToken token = default) =>
            Task.FromResult<TenantContext?>(ids.Contains(id) ? Resolve(id) : null);
        public Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(IReadOnlyCollection<Guid> input, CancellationToken token = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, TenantContext>>(input.Intersect(ids).ToDictionary(id => id, Resolve));
    }

    private sealed class FixtureStorage(params string[] existing) : IFileStorageProvider
    {
        private readonly HashSet<string> _keys = new(existing, StringComparer.Ordinal);
        public string ProviderKey => "files_fixture";
        internal bool Contains(string key) => _keys.Contains(key);
        public Task SaveAsync(string key, Stream content, CancellationToken token) => throw new NotSupportedException();
        public Task<Stream> OpenReadAsync(string key, CancellationToken token) =>
            Contains(key) ? Task.FromResult<Stream>(new MemoryStream(Blob, writable: false)) : throw new FileNotFoundException();
        public Task DeleteAsync(string key, CancellationToken token)
        {
            _keys.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class MissingClaimProbe : IHostImmutableFileReferenceClaimProbe
    {
        private static readonly HostFileReferenceClaimProbeResult Missing = new(HostFileReferenceClaimProbeOutcome.NotFound);
        public string ConsumerModule => "files_fixture";
        public Task<HostFileReferenceClaimProbeResult> ProbeReferenceAsync(Guid reference, Guid file, CancellationToken token = default) =>
            Task.FromResult(Missing);
        public Task<IReadOnlyDictionary<Guid, HostFileReferenceClaimProbeResult>> ProbeReferencesAsync(
            IReadOnlyList<HostFileReferenceClaimProbeRequest> requests, CancellationToken token = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, HostFileReferenceClaimProbeResult>>(requests.ToDictionary(x => x.ClaimId, _ => Missing));
    }
}
