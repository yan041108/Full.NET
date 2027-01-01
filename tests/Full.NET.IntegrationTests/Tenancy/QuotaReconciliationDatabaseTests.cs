using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Files.Features.TenantResourceFiles;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.HostUsers;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ReconcileQuotaReservationMetricIds;
using Full.NET.Modules.Tenancy.Features.ReconcileQuotaUsageBaseline;
using Full.NET.Modules.Tenancy.Features.ReserveTenantQuota.Persistence;
using Full.NET.Modules.Tenancy.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Tenancy;

[TestClass]
[DoNotParallelize]
public sealed class QuotaReconciliationDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Reconciliation_preserves_metric_ownership_and_concurrent_usage(DatabaseProvider provider)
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
        await using var factory = new FullNetApiFactory(provider, connection);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        var scenario = new QuotaReconciliationDatabaseScenario();
        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>真实数据库验证修复游标、权威用量和并发写入保护。</summary>
internal sealed class QuotaReconciliationDatabaseScenario : IClock
{
    private const string Seats = TenantQuotaMetricCodes.IdentitySeats;
    private const string Storage = TenantQuotaMetricCodes.FilesStorageBytes;
    private readonly TenantContext _first = Tenant("repair-a");
    private readonly TenantContext _other = Tenant("repair-b");
    private readonly TenantContext _missing = Tenant("repair-c");
    private readonly TenantContext _unsettled = Tenant("repair-d");
    private readonly TenantContext _suspended = Tenant("repair-e");
    private readonly Guid _seatMetric = Guid.CreateVersion7();
    private readonly Guid _otherMetric = Guid.CreateVersion7();
    private readonly Guid _winningMetric = Guid.CreateVersion7();
    public DateTimeOffset UtcNow { get; } = new(2032, 1, 1, 0, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var queries = services.GetRequiredService<IQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var options = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var ids = services.GetRequiredService<IIdGenerator>();
        await SeedAsync(services, commands, context, token);
        var repair = new TenantQuotaMetricIdReconciliationService(queries, commands, this, options);
        var dry = (await repair.ReconcileAsync(new(DryRun: true), token)).Value!;
        Assert.AreEqual(new ReconcileTenantQuotaMetricIdsResponse(503, 502, 1, true), dry);
        Assert.AreEqual(503L, await CountUnboundAsync());
        var applied = (await repair.ReconcileAsync(new(DryRun: false), token)).Value!;
        Assert.AreEqual(new ReconcileTenantQuotaMetricIdsResponse(503, 502, 1, false), applied);
        Assert.AreEqual(1L, await CountUnboundAsync());
        var bound = new SqlStatement("test.quota.bound_reservations", """
            SELECT COUNT(*) FROM fn_tenancy_quota_reservation
            WHERE TenantId=@TenantId AND MetricId=@MetricId AND MetricCode=@MetricCode AND Version=2
            """, SqlDataScope.HostOnly);
        Assert.AreEqual(501L, await queries.QuerySingleOrDefaultAsync<long>(bound,
            new { TenantId = _first.Id, MetricId = _seatMetric, MetricCode = Seats }, token));
        Assert.AreEqual(1L, await queries.QuerySingleOrDefaultAsync<long>(bound,
            new { TenantId = _other.Id, MetricId = _otherMetric, MetricCode = Seats }, token));
        Assert.AreEqual(new ReconcileTenantQuotaMetricIdsResponse(1, 0, 1, false),
            (await repair.ReconcileAsync(new(DryRun: false), token)).Value);
        var before = await ReadMetricAsync(_first.Id, Seats);
        Assert.AreEqual(12L, before!.UsedValue);
        Assert.AreEqual(1, before.Version);
        Assert.AreEqual(3L, (await ReadMetricAsync(_other.Id, Seats))!.ReservedValue);

        var members = new TenantActiveMemberCountPort(queries);
        var storage = new TenantResourceFileStorageUsagePort(queries);
        var baseline = new TenantQuotaUsageBaselineService(queries, commands, members, this, ids, options, storage);
        var candidates = await ReadAllPagesAsync(baseline, new(DryRun: true, MetricCode: Seats), token);
        Assert.Contains(_first.Id, candidates);
        Assert.Contains(_missing.Id, candidates);
        Assert.IsFalse(candidates.Contains(_unsettled.Id));
        Assert.IsFalse(candidates.Contains(_other.Id));
        Assert.IsFalse(candidates.Contains(_suspended.Id));
        Assert.IsNull(await ReadMetricAsync(_missing.Id, Seats));
        Assert.AreEqual(before, await ReadMetricAsync(_first.Id, Seats));

        await using var competingScope = services.CreateAsyncScope();
        ((ICurrentTenantContextWriter)competingScope.ServiceProvider.GetRequiredService<ICurrentTenant>()).SetHost();
        var competitor = competingScope.ServiceProvider.GetRequiredService<ICommandExecutor>();
        var racing = new CompetingWrites(commands, competitor, _missing.Id, _winningMetric, _seatMetric, UtcNow);
        var concurrent = new TenantQuotaUsageBaselineService(queries, racing, members, this, ids, options, storage);
        await ReadAllPagesAsync(concurrent, new(DryRun: false, MetricCode: Seats), token);
        Assert.IsTrue(racing.CreatedFirst);
        Assert.IsTrue(racing.UpdatedFirst);
        Assert.AreEqual(7L, (await ReadMetricAsync(_first.Id, Seats))!.UsedValue);
        var winner = (await ReadMetricAsync(_missing.Id, Seats))!;
        Assert.AreEqual(_winningMetric, winner.Id);
        Assert.AreEqual(9L, winner.UsedValue);
        Assert.AreEqual(1, winner.Version);

        await ReadAllPagesAsync(baseline, new(DryRun: false, MetricCode: Seats), token);
        var settled = (await ReadMetricAsync(_first.Id, Seats))!;
        Assert.AreEqual(1L, settled.UsedValue);
        Assert.AreEqual(3, settled.Version);
        Assert.AreEqual(1L, (await ReadMetricAsync(_missing.Id, Seats))!.UsedValue);
        Assert.AreEqual(10L, (await ReadMetricAsync(_unsettled.Id, Seats))!.UsedValue);
        Assert.AreEqual(11L, (await ReadMetricAsync(_other.Id, Seats))!.UsedValue);
        Assert.IsNull(await ReadMetricAsync(_suspended.Id, Seats));
        Assert.IsEmpty(await ReadAllPagesAsync(baseline, new(DryRun: false, MetricCode: Seats), token));

        await ReadAllPagesAsync(baseline, new(DryRun: false, MetricCode: Storage), token);
        Assert.AreEqual(300L, (await ReadMetricAsync(_first.Id, Storage))!.UsedValue);
        Assert.AreEqual(0L, (await ReadMetricAsync(_other.Id, Storage))!.UsedValue);
        Assert.IsEmpty(await ReadAllPagesAsync(baseline, new(DryRun: false, MetricCode: Storage), token));

        context.SetTenant(_other);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => repair.ReconcileAsync(new(), token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => baseline.ReconcileAsync(new(), token));

        Task<long> CountUnboundAsync() => queries.QuerySingleOrDefaultAsync<long>(new SqlStatement("test.quota.unbound_reservations",
            "SELECT COUNT(*) FROM fn_tenancy_quota_reservation WHERE MetricId IS NULL", SqlDataScope.HostOnly),
            cancellationToken: token);
        Task<TenantQuotaMetricRecord?> ReadMetricAsync(Guid tenant, string code) =>
            queries.QuerySingleOrDefaultAsync<TenantQuotaMetricRecord>(TenantQuotaSql.FindMetric,
                new { TenantId = tenant, MetricCode = code, PeriodKey = TenantQuotaDefaults.PeriodKey }, token);
    }

    private static async Task<HashSet<Guid>> ReadAllPagesAsync(TenantQuotaUsageBaselineService service,
        ReconcileTenantQuotaUsageBaselineRequest request, CancellationToken token)
    {
        var candidates = new HashSet<Guid>();
        var cursors = new HashSet<Guid>();
        Guid? after = null;
        do
        {
            var result = await service.ReconcileAsync(request with { PageSize = 2, AfterTenantId = after }, token);
            Assert.IsTrue(result.IsSuccess, result.Error?.Code);
            var page = result.Value!;
            Assert.IsLessThanOrEqualTo(2, page.CandidateCount);
            if (request.DryRun) Assert.AreEqual(0, page.AppliedCount);
            foreach (var id in page.TenantIds) Assert.IsTrue(candidates.Add(id));
            after = page.NextAfterTenantId;
            Assert.AreEqual(!after.HasValue, page.IsComplete);
            if (after is { } cursor) Assert.IsTrue(cursors.Add(cursor));
        } while (after.HasValue);
        return candidates;
    }

    private async Task SeedAsync(IServiceProvider services, ICommandExecutor commands,
        ICurrentTenantContextWriter context, CancellationToken token)
    {
        foreach (var tenant in new[] { _first, _other, _missing, _unsettled, _suspended })
        {
            var active = tenant != _suspended;
            await commands.ExecuteAsync(TenantSql.Insert, new
            {
                tenant.Id, tenant.Identifier, tenant.Name, Domain = tenant.Identifier + ".fixture.test",
                IsActive = active, CreatedAtUtc = UtcNow, Version = 1, DefaultLocale = "zh-CN", TenantPackageId = (Guid?)null,
                LifecycleStatus = active ? TenantLifecycleStatuses.Active : TenantLifecycleStatuses.Suspended,
                ProvisioningStatus = TenantProvisioningStatuses.Completed, ProvisioningStep = (string?)null,
            }, token);
        }
        await commands.ExecuteAsync(TenantQuotaSql.InsertMetric, Metric(_seatMetric, _first.Id, 12, UtcNow), token);
        await commands.ExecuteAsync(TenantQuotaSql.InsertMetric, Metric(_otherMetric, _other.Id, 11, UtcNow), token);
        await commands.ExecuteAsync(TenantQuotaSql.InsertMetric, Metric(Guid.CreateVersion7(), _unsettled.Id, 10, UtcNow), token);
        await commands.ExecuteAsync(TenantQuotaSql.InsertMetric, Metric(Guid.CreateVersion7(), _suspended.Id, 1, UtcNow, "2031-01"), token);
        await commands.ExecuteAsync(new SqlStatement("test.quota.hold_existing_reservation",
            "UPDATE fn_tenancy_quota_metric SET ReservedValue=3 WHERE Id=@Id", SqlDataScope.HostOnly), new { Id = _otherMetric }, token);
        await services.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            // 501 条同归属空标识预留跨越 500 行边界，另有一个不同租户和一个仅匹配其他周期。
            for (var i = 0; i < 501; i++) await AddReservationAsync(_first.Id, ct);
            await AddReservationAsync(_other.Id, ct);
            await AddReservationAsync(_suspended.Id, ct);
            return true;
        }, token);

        foreach (var (tenant, status) in new[] { (_first, TenantMemberStatuses.Active), (_first, TenantMemberStatuses.Suspended),
                     (_missing, TenantMemberStatuses.Active) })
        {
            context.SetTenant(tenant);
            await commands.ExecuteAsync(TenantMembershipSql.InsertMember, new
            {
                Id = Guid.CreateVersion7(), UserId = Guid.CreateVersion7(), MemberRole = TenantMemberRoles.Member,
                Status = status, CreatedAtUtc = UtcNow, UpdatedAtUtc = UtcNow, Version = 1,
            }, token);
        }
        context.SetHost();
        await commands.ExecuteAsync(new SqlStatement("test.quota.unsettled_seat", """
            INSERT INTO fn_identity_member_seat_operation
                (Id,RequestKey,TenantId,UserId,MemberId,MemberVersion,Phase,CreatedAtUtc,DueAtUtc,Version,Attempt)
            VALUES (@Id,'fixture',@TenantId,@UserId,@MemberId,1,'Pending',@Now,@Now,1,1)
            """, SqlDataScope.HostOnly),
            new { Id = Guid.CreateVersion7(), TenantId = _unsettled.Id, UserId = Guid.CreateVersion7(), MemberId = Guid.CreateVersion7(), Now = UtcNow }, token);
        foreach (var (status, size) in new[] { ("ready", 100), ("ready", 200), ("pending", 400), ("released", 800) })
        {
            var id = Guid.CreateVersion7();
            await commands.ExecuteAsync(new SqlStatement("test.quota.resource_usage", """
                INSERT INTO fn_files_tenant_resource_file
                    (Id,TenantId,OwnerModuleKey,ResourceId,OriginalFileName,ContentType,SizeBytes,ContentHash,ProviderKey,StorageKey,StatusKey,CreatedByUserId,CreatedAtUtc)
                VALUES (@Id,@TenantId,'test',@Id,'fixture.txt','text/plain',@Size,@Hash,'test',@Key,@Status,@Id,@Now)
                """, SqlDataScope.HostOnly), new
            {
                Id = id, TenantId = _first.Id, Size = size, Hash = new string('0', 64), Key = id.ToString("N"), Status = status, Now = UtcNow,
            }, token);
        }

        Task<int> AddReservationAsync(Guid tenant, CancellationToken ct)
        {
            var id = Guid.CreateVersion7();
            return commands.ExecuteAsync(TenantQuotaSql.InsertReservation, new
            {
                Id = id, TenantId = tenant, MetricId = (Guid?)null, MetricCode = Seats, OperationId = id.ToString("N"),
                Amount = 1L, Status = TenantQuotaReservationStatuses.Reserved, ExpiresAtUtc = UtcNow.AddHours(1),
                CreatedAtUtc = UtcNow, UpdatedAtUtc = UtcNow,
            }, ct);
        }
    }

    private static object Metric(Guid id, Guid tenant, long used, DateTimeOffset now, string? period = null) => new
    {
        Id = id, TenantId = tenant, MetricCode = Seats, PeriodKey = period ?? TenantQuotaDefaults.PeriodKey,
        LimitValue = 100L, UsedValue = used, CreatedAtUtc = now, UpdatedAtUtc = now,
    };

    private static TenantContext Tenant(string key) => new(Guid.CreateVersion7(), key, key);

    private sealed class CompetingWrites(ICommandExecutor inner, ICommandExecutor competitor, Guid missing,
        Guid winningMetric, Guid staleMetric, DateTimeOffset now) : ICommandExecutor
    {
        public bool CreatedFirst { get; private set; }
        public bool UpdatedFirst { get; private set; }

        public async Task<int> ExecuteAsync(SqlStatement statement, object? parameters = null, CancellationToken cancellationToken = default)
        {
            // 通过独立连接在扫描之后、正式语句执行之前提交竞争写入。
            if (parameters is IReadOnlyDictionary<string, object?> p)
            {
                if (!CreatedFirst && statement == TenantQuotaSql.InsertMetric && Equals(p["TenantId"], missing))
                {
                    Assert.AreEqual(1, await competitor.ExecuteAsync(TenantQuotaSql.InsertMetric,
                        Metric(winningMetric, missing, 9, now), cancellationToken));
                    CreatedFirst = true;
                }
                if (!UpdatedFirst && statement == TenantQuotaSql.UpdateMetricUsedValue && Equals(p["MetricId"], staleMetric))
                {
                    Assert.AreEqual(1, await competitor.ExecuteAsync(TenantQuotaSql.UpdateMetricUsedValue,
                        new { MetricId = staleMetric, UsedValue = 7L, UpdatedAtUtc = now, Version = 1 }, cancellationToken));
                    UpdatedFirst = true;
                }
            }
            return await inner.ExecuteAsync(statement, parameters, cancellationToken);
        }
    }
}
