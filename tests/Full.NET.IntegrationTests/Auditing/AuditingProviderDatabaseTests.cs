using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Auditing;
using Full.NET.Modules.Auditing.Contracts;
using Full.NET.Modules.Auditing.Features.ExportHostAuditLogs;
using Full.NET.Modules.Auditing.Features.QueryHostAccessLogs;
using Full.NET.Modules.Auditing.Features.QueryHostAuditLogTrends;
using Full.NET.Modules.Auditing.Features.QueryHostExceptionLogs;
using Full.NET.Modules.Auditing.Features.QueryHostOperationLogs;
using Full.NET.Modules.Auditing.Features.QueryHostOutboundCallLogs;
using Full.NET.Modules.Auditing.Features.WriteAccessLogs;
using Full.NET.Modules.Auditing.HostDashboard;
using Full.NET.Modules.Auditing.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Auditing;

[TestClass]
[DoNotParallelize]
public sealed class AuditingProviderDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Auditing_queries_and_retention_preserve_database_boundaries(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(7));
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
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await using var scope = factory.Services.CreateAsyncScope();
        await new AuditingProviderDatabaseScenario().VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>在实际新增、读取及清理审计记录时验证分页、到期边界和并发锁。</summary>
internal sealed class AuditingProviderDatabaseScenario : IClock
{
    private const string Details = """{"schemaVersion":1,"requestCaptureState":"not_applicable","responseCaptureState":"not_applicable"}""";
    private readonly Guid _heldAccess = Guid.CreateVersion7();
    private readonly Guid _nextAccess = Guid.CreateVersion7();
    private readonly Guid _firstAccess = Guid.CreateVersion7();
    private readonly Guid _secondAccess = Guid.CreateVersion7();
    private readonly Guid _heldDetails = Guid.CreateVersion7();
    private readonly Guid _dueDetails = Guid.CreateVersion7();
    private readonly Guid _futureDetails = Guid.CreateVersion7();
    public DateTimeOffset UtcNow { get; private set; } = new(2032, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var tenant = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        tenant.SetHost();
        var query = services.GetRequiredService<IQueryExecutor>();
        var multi = services.GetRequiredService<IMultiResultQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var transaction = services.GetRequiredService<ICommandTransaction>();
        var ids = services.GetRequiredService<IIdGenerator>();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var contains = new AuditingContainsTimeRangePolicy(Options.Create(new AuditingQueryOptions()));
        var access = new HostAccessLogQueryService(query, multi, database, contains);
        var details = new HostOperationLogDetailsQueryService(query, this, database);
        var retention = new AuditingRetentionOptions
        {
            Enabled = true, BatchSize = 1, MaxBatchesPerRun = 4, AccessRetentionDays = 30,
            OperationRetentionDays = 30, ExceptionRetentionDays = 30, OutboundRetentionDays = 30,
        };
        var cutoff = UtcNow.AddDays(-30);
        await SeedAsync(commands, cutoff, token);
        await VerifyQueriesAsync(query, multi, database, contains, access, details, retention, token);

        var runner = new AuditingRetentionRunner(query, commands, transaction, this, database);
        var distributed = database.Value.Provider is DatabaseProvider.TiDb or DatabaseProvider.OceanBase;
        var first = distributed
            ? await WhileLockedAsync(services, "fn_auditing_access_log", _heldAccess, ct => runner.RunOnceAsync(retention, ct), token)
            : await runner.RunOnceAsync(retention, token);
        Assert.AreEqual(new AuditingRetentionResult(1, 1, 1, 1, 4), first);
        var dueAccess = await query.QuerySingleOrDefaultAsync<Guid>(new("test.audit.old_access",
            "SELECT Id FROM fn_auditing_access_log WHERE OccurredAtUtc < @Cutoff", SqlDataScope.HostOnly),
            new { Cutoff = cutoff }, token);
        Assert.AreEqual(distributed ? _heldAccess : _nextAccess, dueAccess);
        Assert.AreEqual(1, (await runner.RunOnceAsync(retention, token)).TotalDeleted);
        foreach (var table in new[] { "fn_auditing_access_log", "fn_auditing_operation_log", "fn_auditing_exception_log", "fn_auditing_outbound_call" })
            Assert.AreEqual(1L, await query.QuerySingleOrDefaultAsync<long>(new("test.audit.cutoff",
                $"SELECT COUNT(*) FROM {table} WHERE OccurredAtUtc = @Cutoff", SqlDataScope.HostOnly), new { Cutoff = cutoff }, token));

        var cleaner = new AuditDetailsRetentionRunner(query, commands, transaction, this, database);
        var limits = new AuditDetailsRetentionOptions { BatchSize = 1, MaxBatchesPerRun = 1 };
        var cleared = distributed
            ? await WhileLockedAsync(services, "fn_auditing_operation_log", _heldDetails, ct => cleaner.RunOnceAsync(limits, ct), token)
            : await cleaner.RunOnceAsync(limits, token);
        Assert.AreEqual(1, cleared.Cleared);
        Assert.IsTrue(cleared.MayHaveMore);
        var remaining = await query.QuerySingleOrDefaultAsync<Guid>(new("test.audit.expired_detail",
            "SELECT Id FROM fn_auditing_operation_log WHERE ContextJson IS NOT NULL AND DetailsExpiresAtUtc <= @Now",
            SqlDataScope.HostOnly), new { Now = UtcNow }, token);
        Assert.AreEqual(distributed ? _heldDetails : _dueDetails, remaining);

        var checkpoints = new AuditDetailsCleanupCheckpointStore(query, commands, transaction, this, ids, database);
        var initial = await checkpoints.RecordSuccessfulPassAsync(token);
        Assert.AreEqual(distributed ? UtcNow.AddMinutes(-1) : UtcNow, initial.OldestExpiredAtUtc);
        Assert.AreEqual(initial, await checkpoints.ReadAsync(token));
        Assert.AreEqual(1, (await cleaner.RunOnceAsync(limits, token)).Cleared);
        Assert.AreEqual(0, (await cleaner.RunOnceAsync(limits, token)).Cleared);
        Assert.AreEqual(2L, await query.QuerySingleOrDefaultAsync<long>(new("test.audit.preserved_details_summary",
            """
            SELECT COUNT(*) FROM fn_auditing_operation_log
            WHERE Id IN @Ids AND ActionKey = 'fixture.operation' AND ContextJson IS NULL AND DetailsExpiresAtUtc IS NULL
            """, SqlDataScope.HostOnly), new { Ids = new[] { _heldDetails, _dueDetails } }, token));
        UtcNow = UtcNow.AddSeconds(1);
        var caughtUp = await checkpoints.RecordSuccessfulPassAsync(token);
        Assert.IsNull(caughtUp.OldestExpiredAtUtc);
        UtcNow = UtcNow.AddMinutes(-1);
        await checkpoints.RecordSuccessfulPassAsync(token);
        Assert.AreEqual(caughtUp, await checkpoints.ReadAsync(token));
        Assert.IsTrue((await details.GetByIdAsync(_futureDetails, token)).IsSuccess);

        tenant.SetTenant(new TenantContext(Guid.CreateVersion7(), "audit-fixture", "审计夹具"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() =>
            access.ListAsync(1, 1, null, null, null, null, null, token));
    }

    private async Task VerifyQueriesAsync(IQueryExecutor query, IMultiResultQueryExecutor multi, IOptions<DatabaseOptions> database,
        AuditingContainsTimeRangePolicy contains, HostAccessLogQueryService access, HostOperationLogDetailsQueryService details,
        AuditingRetentionOptions retention, CancellationToken token)
    {
        var from = UtcNow.AddMinutes(-3);
        var first = Read(await access.ListCursorAsync(1, null, from, UtcNow, "GET", null, "/audit-fixture", token));
        Assert.IsTrue(first.HasMore);
        Assert.IsNotNull(first.NextCursor);
        var second = Read(await access.ListCursorAsync(1, first.NextCursor, from, UtcNow, "GET", null, "/audit-fixture", token));
        CollectionAssert.AreEquivalent(new[] { _firstAccess, _secondAccess }, new[] { first.Items.Single().Id, second.Items.Single().Id });
        Assert.IsFalse(second.HasMore);
        var largePage = Read(await access.ListAsync(int.MaxValue, 100, from, UtcNow, "GET", null, "/audit-fixture", token));
        Assert.AreEqual(2L, largePage.Total);
        Assert.IsEmpty(largePage.Items);
        var operation = new HostOperationLogQueryService(query, multi, database, contains);
        Assert.AreEqual(3L, Read(await operation.ListAsync(1, 1, from, UtcNow, "POST", null, "/audit-fixture", token)).Total);
        var exceptions = new HostExceptionLogQueryService(query, multi, database, contains);
        Assert.AreEqual(1L, Read(await exceptions.ListAsync(1, 1, from, UtcNow, "AuditFixture", "/audit-fixture", token)).Total);
        var outbound = new HostOutboundCallLogQueryService(query, multi, database, contains);
        Assert.AreEqual(1L, Read(await outbound.ListAsync(1, 1, from, UtcNow, "fixture", true, "probe", token)).Total);
        Assert.IsFalse((await details.GetByIdAsync(_dueDetails, token)).IsSuccess);
        Assert.IsTrue((await details.GetByIdAsync(_futureDetails, token)).IsSuccess);

        var options = Options.Create(new AuditingQueryOptions());
        var plan = new AuditingTrendTimeRangePolicy(options);
        var trend = new HostAuditLogTrendQueryService(query, database, plan);
        Assert.AreEqual(2L, Read(await trend.QueryAccessTrendAsync(from, UtcNow, 1, token)).Buckets.Sum(x => x.EventCount));
        Assert.AreEqual(3L, Read(await trend.QueryOperationTrendAsync(from, UtcNow, 1, token)).Buckets.Sum(x => x.EventCount));
        Assert.AreEqual(1L, Read(await trend.QueryExceptionTrendAsync(from, UtcNow, 1, token)).Buckets.Sum(x => x.EventCount));
        var capture = Options.Create(new AccessLogCaptureOptions { Enabled = true });
        var metrics = await new HostDashboardAuditMetricsReader(query, database, capture).ReadAsync(from, 1, token);
        Assert.AreEqual(2L, metrics.TodayRequestCount);
        Assert.HasCount(1, metrics.RecentActivities);
        Assert.IsNotNull(await new HostDashboardAuditTrendReader(query, database, plan, capture).ReadAccessTrendAsync(from, UtcNow, token));

        var exports = new HostAuditLogExportService(query, database, new AuditingExportTimeRangePolicy(options, Options.Create(retention), this));
        var request = new AuditLogExportRequest(from, UtcNow, PathContains: "/audit-fixture");
        var files = new[]
        {
            Read(await exports.ExportAccessAsync(request, false, token)),
            Read(await exports.ExportOperationAsync(request, false, token)),
            Read(await exports.ExportExceptionAsync(request, false, token)),
        };
        CollectionAssert.AreEqual(new[] { 2, 3, 1 }, files.Select(file => file.Metadata.RowCount).ToArray());
        Assert.IsTrue(files.All(file => !file.Metadata.IncludesSensitiveFields && file.FileBytes.Length > 0));
    }

    private async Task SeedAsync(ICommandExecutor commands, DateTimeOffset cutoff, CancellationToken token)
    {
        Task<int> Insert(string name, string columnsAndValues, object parameters) => commands.ExecuteAsync(
            new SqlStatement("test.audit.seed_" + name, $"INSERT INTO fn_auditing_{name} {columnsAndValues}", SqlDataScope.HostOnly),
            parameters, token);

        var recent = UtcNow.AddMinutes(-2);
        foreach (var (id, time) in new[] { (_heldAccess, cutoff.AddDays(-2)), (_nextAccess, cutoff.AddDays(-1)),
                     (Guid.CreateVersion7(), cutoff), (_firstAccess, recent), (_secondAccess, recent) })
            await Insert("access_log", """
                (Id, OccurredAtUtc, HttpMethod, RequestPath, StatusCode, DurationMs, IsAuthenticated)
                VALUES (@Id, @Occurred, 'GET', '/audit-fixture/access', 200, 1, 0)
                """, new { Id = id, Occurred = time });
        foreach (var (id, time, expiry) in new[] { (Guid.CreateVersion7(), cutoff.AddDays(-1), (DateTimeOffset?)null),
                     (Guid.CreateVersion7(), cutoff, null), (_heldDetails, recent, UtcNow.AddMinutes(-1)),
                     (_dueDetails, recent, UtcNow), (_futureDetails, recent, UtcNow.AddDays(1)) })
            await Insert("operation_log", """
                (Id, OccurredAtUtc, ActionKey, HttpMethod, RequestPath, StatusCode, DurationMs, Succeeded, ContextJson, DetailsExpiresAtUtc)
                VALUES (@Id, @Occurred, 'fixture.operation', 'POST', '/audit-fixture/operation', 200, 1, 1, @Context, @Expiry)
                """, new { Id = id, Occurred = time, Context = expiry is null ? null : Details, Expiry = expiry });
        foreach (var time in new[] { cutoff.AddDays(-1), cutoff, recent })
        {
            await Insert("exception_log", """
                (Id, OccurredAtUtc, ExceptionType, Message, HttpMethod, RequestPath)
                VALUES (@Id, @Occurred, 'AuditFixture', 'fixture', 'GET', '/audit-fixture/exception')
                """, new { Id = Guid.CreateVersion7(), Occurred = time });
            await Insert("outbound_call", """
                (Id, OccurredAtUtc, ProviderKey, OperationKey, DestinationHostCategory, StatusCode, Succeeded, DurationMs, RetryCount)
                VALUES (@Id, @Occurred, 'fixture', 'probe', 'local', 200, 1, 1, 0)
                """, new { Id = Guid.CreateVersion7(), Occurred = time });
        }
    }

    private static async Task<T> WhileLockedAsync<T>(
        IServiceProvider services, string table, Guid id, Func<CancellationToken, Task<T>> action, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var session = scope.ServiceProvider;
        ((ICurrentTenantContextWriter)session.GetRequiredService<ICurrentTenant>()).SetHost();
        return await session.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            Assert.AreEqual(id, await session.GetRequiredService<IQueryExecutor>().QuerySingleOrDefaultAsync<Guid>(
                new("test.audit.held_row", $"SELECT Id FROM {table} WHERE Id=@Id FOR UPDATE", SqlDataScope.HostOnly), new { Id = id }, ct));
            return await action(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
        }, token);
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
