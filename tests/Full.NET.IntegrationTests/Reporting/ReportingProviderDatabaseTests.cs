using System.Collections.Concurrent;
using System.Security.Claims;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Reporting.Configuration;
using Full.NET.Modules.Reporting.Contracts;
using Full.NET.Modules.Reporting.Features.ExecuteDefinitions;
using Full.NET.Modules.Reporting.Features.ManageDataSources;
using Full.NET.Modules.Reporting.Features.ManageDefinitionGrants;
using Full.NET.Modules.Reporting.Features.ManageDefinitions;
using Full.NET.Modules.Reporting.Features.ManageExportTasks;
using Full.NET.Modules.Reporting.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Reporting;

[TestClass]
[DoNotParallelize]
public sealed class ReportingProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Reporting_catalog_and_export_respect_leases_and_tenant_scope(DatabaseProvider provider)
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
        var scenario = new ReportingProviderDatabaseScenario();
        await using var factory = new FullNetApiFactory(provider, connection,
            configureTestServices: services => services.AddSingleton(scenario.Tenants));
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await scenario.VerifyAsync(factory.Services, token);
    }
}

/// <summary>六库使用真实作用域、授权事务与导出队列；在生成或上传之前记录租约并拒绝外部访问。</summary>
internal sealed class ReportingProviderDatabaseScenario : IClock
{
    private readonly TenantContext _first = new(Guid.CreateVersion7(), "report-a", "报表租户甲");
    private readonly TenantContext _other = new(Guid.CreateVersion7(), "report-b", "报表租户乙");
    private readonly Guid _actor = Guid.CreateVersion7();
    private readonly Guid _definition = Guid.CreateVersion7();
    private readonly Guid _source = Guid.CreateVersion7();
    private readonly Guid _group = Guid.CreateVersion7();
    private readonly RecordingAuthority _authority = new();
    public DateTimeOffset UtcNow { get; } = new(2025, 1, 1, 12, 0, 0, TimeSpan.Zero);
    internal IActiveTenantContextResolver Tenants => new FixtureTenants(_first, _other);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var current = sp.GetRequiredService<ICurrentTenant>();
        var writer = sp.GetRequiredService<ICurrentTenantContextWriter>();
        var query = sp.GetRequiredService<IQueryExecutor>();
        var multi = sp.GetRequiredService<IMultiResultQueryExecutor>();
        var commands = sp.GetRequiredService<ICommandExecutor>();
        var database = sp.GetRequiredService<IOptions<DatabaseOptions>>();
        var resolver = sp.GetRequiredService<IActiveTenantContextResolver>();
        var definitions = new ReportingDefinitionQueryService(query, multi, database);
        var grants = new ReportingDefinitionGrantService(query, commands, sp.GetRequiredService<ICommandTransaction>(),
            definitions, resolver, current, this, sp.GetRequiredService<IIdGenerator>(), database);
        var catalog = new ReportingExecutionCatalog(query, multi, definitions, current, database);
        writer.SetHost();
        await SeedDefinitionAsync(commands, token);

        var sources = new ReportingDataSourceQueryService(query, database);
        var sourcePage = Read(await sources.ListAsync(1, 1, null, "provider-dialect-source", true, token));
        Assert.AreEqual(_source, sourcePage.Items.Single().Id);
        var sourceTail = Read(await sources.ListAsync(int.MaxValue, 100, null, "provider-dialect-source", true, token));
        Assert.AreEqual(1L, sourceTail.Total);
        Assert.IsEmpty(sourceTail.Items);
        Assert.AreEqual(_definition, Read(await definitions.ListAsync(_group, null, token)).Items.Single().Id);
        var versions = Read(await definitions.ListVersionsAsync(_definition, token, 1, 1));
        Assert.AreEqual(1, versions.Items.Single().VersionNumber);
        var grant = Read(await grants.SetAsync(_definition, _first.Id, new(true, 0), _actor, token));
        Assert.AreEqual(1, grant.Version);
        Assert.AreEqual(_first.Id, Read(await grants.ListAsync(_definition, 1, 10, token)).Items.Single().TenantId);
        var conflict = await grants.SetAsync(_definition, _first.Id, new(false, 0), _actor, token);
        Assert.AreEqual(ReportingErrorCodes.GrantVersionConflict, conflict.Error?.Code);

        writer.SetTenant(_first);
        Assert.AreEqual(_definition, Read(await catalog.ListAsync("provider-dialect-report", 1, 1, token)).Items.Single().Id);
        var exportQuery = new ReportingExportTaskQueryService(query, multi, database, current, null!, null!);
        var expired = Guid.CreateVersion7();
        var expiredLease = Guid.CreateVersion7();
        var live = Guid.CreateVersion7();
        var liveLease = Guid.CreateVersion7();
        await SeedTaskAsync(commands, expired, UtcNow.AddHours(-3), token, expiredLease, UtcNow.AddMinutes(-1));
        await SeedTaskAsync(commands, live, UtcNow.AddHours(-2), token, liveLease, UtcNow.AddHours(1));
        var page = Read(await exportQuery.ListAsync(1, 1, _definition, "processing", token));
        Assert.AreEqual(2L, page.Total);
        Assert.AreEqual(live, page.Items.Single().Id);
        var emptyPage = Read(await exportQuery.ListAsync(int.MaxValue, 100, _definition, "processing", token));
        Assert.AreEqual(2L, emptyPage.Total);
        Assert.IsEmpty(emptyPage.Items);
        var mine = Read(await exportQuery.ListMineAsync(_actor, 1, "processing", null, token));
        Assert.AreEqual(live, mine.Items.Single().Id);
        Assert.IsTrue(mine.HasMore);
        Assert.AreEqual(expired, Read(await exportQuery.ListMineAsync(_actor, 1, "processing", mine.NextCursor, token)).Items.Single().Id);

        // 两个 Worker 分别拥有作用域和游标；只有持有新租约的一方会进入权威校验。
        var claimed = await Task.WhenAll(WorkerAsync(services, resolver, new(), token), WorkerAsync(services, resolver, new(), token));
        Assert.AreEqual(1, claimed.Sum());
        Assert.IsTrue(_authority.Deliveries.TryGetValue(expired, out var attempts),
            "过期任务必须持新租约进入权限复核。");
        Assert.AreEqual(1, attempts.Count);
        Assert.AreNotEqual(expiredLease, attempts.Single());
        var record = await LoadAsync(query, database.Value.Provider, expired, token);
        Assert.AreEqual(ReportingExportTaskStatusKeys.Failed, record?.StatusKey);
        Assert.IsNull(record?.LeaseId);
        Assert.AreEqual(liveLease, (await LoadAsync(query, database.Value.Provider, live, token))?.LeaseId);

        if (database.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase)
            await VerifyDistributedLocksAsync(services, resolver, commands, token);

        writer.SetTenant(_other);
        Assert.IsEmpty(Read(await catalog.ListAsync("provider-dialect-report", 1, 10, token)).Items);
        Assert.IsFalse((await exportQuery.ListMineAsync(_actor, 1, "processing", mine.NextCursor, token)).IsSuccess);
        var foreign = Guid.CreateVersion7();
        await SeedTaskAsync(commands, foreign, UtcNow, token);
        writer.SetTenant(_first);
        await OwnedAsync(services, resolver, foreign, token);
        Assert.IsNull(await LoadAsync(query, database.Value.Provider, foreign, token));
        writer.SetTenant(_other);
        Assert.AreEqual(ReportingExportTaskStatusKeys.Queued, (await LoadAsync(query, database.Value.Provider, foreign, token))?.StatusKey);

        writer.SetHost();
        Assert.IsFalse(Read(await grants.SetAsync(_definition, _first.Id, new(false, grant.Version), _actor, token)).IsEnabled);
        writer.SetTenant(_first);
        Assert.IsEmpty(Read(await catalog.ListAsync("provider-dialect-report", 1, 10, token)).Items);
    }

    private async Task VerifyDistributedLocksAsync(IServiceProvider services, IActiveTenantContextResolver resolver,
        ICommandExecutor commands, CancellationToken token)
    {
        var head = Enumerable.Range(0, 16).Select(_ => Guid.CreateVersion7()).ToArray();
        for (var index = 0; index < head.Length; index++)
            await SeedTaskAsync(commands, head[index], UtcNow.AddMinutes(-30).AddSeconds(index), token);
        var tail = Guid.CreateVersion7();
        await SeedTaskAsync(commands, tail, UtcNow.AddMinutes(-20), token);
        var scan = new PendingTenantScanState();
        await using var holding = services.CreateAsyncScope();
        var sp = holding.ServiceProvider;
        sp.GetRequiredService<ICurrentTenantContextWriter>().SetTenant(_first);
        await sp.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            var ids = await sp.GetRequiredService<IQueryExecutor>().QueryAsync<Guid>(new("test.reporting.hold_queue_head",
                "SELECT Id FROM fn_reporting_export_task WHERE TenantId = @TenantId AND Id IN @Ids FOR UPDATE",
                SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId), new { Ids = head }, ct);
            Assert.HasCount(head.Length, ids);
            using var probe = CancellationTokenSource.CreateLinkedTokenSource(ct);
            probe.CancelAfter(TimeSpan.FromSeconds(20));
            await OwnedAsync(services, resolver, head[0], probe.Token);
            Assert.IsFalse(_authority.Deliveries.ContainsKey(head[0]));
            Assert.AreEqual(0, await WorkerAsync(services, resolver, scan, probe.Token));
            Assert.IsNotNull(scan.Read().Position);
            Assert.AreEqual(1, await WorkerAsync(services, resolver, scan, probe.Token));
            Assert.AreEqual(1, _authority.Deliveries[tail].Count);
            return true;
        }, token);
        await OwnedAsync(services, resolver, head[0], token);
        Assert.AreEqual(1, _authority.Deliveries[head[0]].Count);
    }

    private async Task<int> WorkerAsync(IServiceProvider services, IActiveTenantContextResolver resolver, PendingTenantScanState scan, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        return await Runner(scope.ServiceProvider, resolver, scan).ProcessPendingAsync(token);
    }

    private async Task OwnedAsync(IServiceProvider services, IActiveTenantContextResolver resolver, Guid id, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>().SetTenant(_first);
        await Runner(scope.ServiceProvider, resolver, new()).RunOwnedAsync(id, new ClaimsPrincipal(), token);
    }

    private ReportingExportTaskRunner Runner(IServiceProvider sp, IActiveTenantContextResolver resolver, PendingTenantScanState scan) =>
        new(sp.GetRequiredService<IQueryExecutor>(), sp.GetRequiredService<ICommandExecutor>(),
            sp.GetRequiredService<ICommandTransaction>(), null!, null!, null!, _authority, resolver,
            sp.GetRequiredService<ICurrentTenantContextWriter>(), this, sp.GetRequiredService<IIdGenerator>(),
            sp.GetRequiredService<IOptions<DatabaseOptions>>(), new ExportOptions(), scan, sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IDatabaseBulkWorkload>());

    private async Task SeedDefinitionAsync(ICommandExecutor commands, CancellationToken token)
    {
        await commands.ExecuteAsync(new("test.reporting.seed_group",
            "INSERT INTO fn_reporting_group (Id,Name,SortOrder,IsEnabled,CreatedAtUtc,Version) VALUES (@Id,'方言验证',0,1,@Now,1)",
            SqlDataScope.HostOnly), new { Id = _group, Now = UtcNow }, token);
        await commands.ExecuteAsync(new("test.reporting.seed_source", """
            INSERT INTO fn_reporting_data_source (Id,Name,ProviderKey,ServerHost,Port,DatabaseName,Username,PasswordProtected,
                TrustServerCertificate,IsEnabled,CreatedAtUtc,Version)
            VALUES (@Id,'provider-dialect-source','sql_server','localhost',1433,'fixture','fixture','fixture',0,1,@Now,1)
            """, SqlDataScope.HostOnly), new { Id = _source, Now = UtcNow }, token);
        await commands.ExecuteAsync(new("test.reporting.seed_definition", """
            INSERT INTO fn_reporting_definition (Id,GroupId,DataSourceId,DefinitionKey,Name,QueryPortKey,
                ParameterSchemaJson,LayoutConfigJson,LatestPublishedVersionNumber,IsEnabled,CreatedAtUtc,Version)
            VALUES (@Id,@GroupId,@SourceId,@DefinitionKey,'provider-dialect-report','report.test','[]','{}',1,1,@Now,1)
            """, SqlDataScope.HostOnly), new { Id = _definition, GroupId = _group, SourceId = _source,
                DefinitionKey = _definition.ToString("N"), Now = UtcNow }, token);
        await commands.ExecuteAsync(new("test.reporting.seed_version", """
            INSERT INTO fn_reporting_definition_version (Id,DefinitionId,VersionNumber,DataSourceId,QueryPortKey,
                ParameterSchemaJson,LayoutConfigJson,PublishedByUserId,PublishedAtUtc)
            VALUES (@Id,@Definition,1,@Source,'report.test','[]','{}',@Actor,@Now)
            """, SqlDataScope.HostOnly), new { Id = Guid.CreateVersion7(), Definition = _definition, Source = _source, Actor = _actor, Now = UtcNow }, token);
    }

    private Task<int> SeedTaskAsync(ICommandExecutor commands, Guid id, DateTimeOffset created, CancellationToken token,
        Guid? lease = null, DateTimeOffset? expiry = null) =>
        commands.ExecuteAsync(new("test.reporting.seed_export", """
            INSERT INTO fn_reporting_export_task (Id,TenantId,DefinitionId,VersionNumber,DefinitionKey,DefinitionName,
                FormatKey,ParametersJson,StatusKey,RequestedByUserId,CreatedAtUtc,LeaseId,LeaseExpiresAtUtc)
            VALUES (@Id,@TenantId,@Definition,1,'fixture','fixture','excel','{}',@Status,@Actor,@Created,@Lease,@Expiry)
            """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId), new { Id = id, Definition = _definition, Actor = _actor,
            Created = created, Lease = lease, Expiry = expiry, Status = lease.HasValue ? "processing" : "queued" }, token);

    private static Task<ReportingExportTaskRecord?> LoadAsync(IQueryExecutor query, DatabaseProvider provider, Guid id, CancellationToken token) =>
        query.QuerySingleOrDefaultAsync<ReportingExportTaskRecord>(ReportingExportTaskSql.FindByIdFor(provider), new { Id = id }, token);

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }

    private sealed class RecordingAuthority : IReportingExportTaskAuthority
    {
        internal ConcurrentDictionary<Guid, ConcurrentQueue<Guid>> Deliveries { get; } = new();

        public Task<Error?> ValidateAsync(ReportingExportTaskRecord task, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Deliveries.GetOrAdd(task.Id, _ => new()).Enqueue(task.LeaseId!.Value);
            return Task.FromResult<Error?>(ReportingExportTaskAuthority.Denied());
        }
    }

    private sealed class FixtureTenants(params TenantContext[] tenants) : IActiveTenantContextResolver
    {
        public Task<TenantContext?> ResolveActiveByIdAsync(Guid id, CancellationToken token = default) =>
            Task.FromResult(tenants.SingleOrDefault(tenant => tenant.Id == id));

        public Task<IReadOnlyDictionary<Guid, TenantContext>> ResolveActiveByIdsAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, TenantContext>>(tenants.Where(tenant => ids.Contains(tenant.Id)).ToDictionary(tenant => tenant.Id));
    }

    private sealed class ExportOptions : IOptionsMonitor<ReportingExportOptions>
    {
        public ReportingExportOptions CurrentValue { get; } = new() { BatchSize = 1 };
        public ReportingExportOptions Get(string? name) => CurrentValue;
        public IDisposable? OnChange(Action<ReportingExportOptions, string?> listener) => null;
    }
}
