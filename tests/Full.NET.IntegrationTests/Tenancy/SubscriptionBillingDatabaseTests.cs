using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Tenancy.Auditing;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenants;
using Full.NET.Modules.Tenancy.Features.ManageTenantEntitlements.Persistence;
using Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions.Persistence;
using Full.NET.Modules.Tenancy.Features.ReserveTenantQuota.Persistence;
using Full.NET.Modules.Tenancy.Features.SubscriptionBilling;
using Full.NET.Modules.Tenancy.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Tenancy;

[TestClass]
[DoNotParallelize]
public sealed class SubscriptionBillingDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Billing_uses_frozen_terms_and_expires_due_periods(DatabaseProvider provider)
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
        var scenario = new SubscriptionBillingDatabaseScenario();
        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>通过真实事务验证冻结报价、已确认回执的重复应用和到期处理。</summary>
internal sealed class SubscriptionBillingDatabaseScenario : IClock
{
    private readonly Guid _tenant = Guid.CreateVersion7();
    private readonly Guid _trialTenant = Guid.CreateVersion7();
    private readonly Guid _package = Guid.CreateVersion7();
    private readonly Guid _feature = Guid.CreateVersion7();
    private readonly Guid _replacement = Guid.CreateVersion7();
    private readonly Guid _trial = Guid.CreateVersion7();
    public DateTimeOffset UtcNow { get; private set; } = new(2031, 2, 1, 0, 0, 0, TimeSpan.Zero);

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        SetHost(services);
        var queries = services.GetRequiredService<IQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var ids = services.GetRequiredService<IIdGenerator>();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var transaction = services.GetRequiredService<ICommandTransaction>();
        var boundary = new TenantSubscriptionWriteBoundary(queries, commands, database, this);
        var offers = new TenantPackageOfferService(queries, commands, transaction, this, ids,
            new TenancyDomainAuditWriter(commands, ids, this), database);
        var billing = CreateBilling(services);
        await SeedAsync(commands, token);

        var offer = new UpsertTenantPackageOfferRequest(_trialTenant, Guid.CreateVersion7(), 12_500, "cny", 20,
            100_000, 30, [_feature], true, 0);
        Assert.AreEqual(1, Read(await offers.SaveAsync(_package, offer, token)).Version);
        var snapshot = Read(await offers.GetAsync(_package, token));
        Assert.AreEqual("CNY", snapshot.Currency);
        Assert.AreEqual(12_500L, snapshot.AmountMinor);
        Assert.AreEqual(_feature, snapshot.EntitlementIds.Single());
        var request = new CreatePaidTenantSubscriptionRequest(_package, snapshot.Version, UtcNow, Guid.CreateVersion7());
        var terms = Read(await billing.CreateAsync(_tenant, request, token));
        Assert.AreEqual(12_500L, terms.AmountMinor);
        Assert.AreEqual(UtcNow.AddDays(30), terms.EffectiveToUtc);
        var updated = Read(await offers.SaveAsync(_package, offer with
        {
            AmountMinor = 30_000, SeatLimit = 50, EntitlementIds = [_replacement], Version = snapshot.Version,
        }, token));
        Assert.AreEqual(2, updated.Version);
        Assert.AreEqual(_replacement, Read(await offers.GetAsync(_package, token)).EntitlementIds.Single());
        Assert.AreEqual(terms, Read(await billing.CreateAsync(_tenant, request, token)));
        var frozen = (await queries.QueryAsync<InvoiceEntitlementRecord>(SubscriptionInvoiceSql.ListEntitlements,
            new { Id = terms.SubscriptionId }, token)).Single();
        Assert.AreEqual(_feature, frozen.EntitlementId);

        var paid = new TenantSubscriptionPaymentReceipt(terms.SubscriptionId, terms.TenantId, terms.PaymentTenantId,
            terms.PaymentOperationId, Guid.CreateVersion7(), terms.MerchantConfigId, terms.AmountMinor, terms.Currency,
            "billing-fixture", UtcNow);
        Assert.AreEqual("tenancy.subscription_billing.receipt_mismatch",
            (await billing.ApplyVerifiedPaymentAsync(paid with { AmountMinor = updated.AmountMinor }, token)).Error?.Code);
        await commands.ExecuteAsync(new SqlStatement("test.billing.remove_storage_quota",
            "DELETE FROM fn_tenancy_quota_metric WHERE TenantId=@TenantId AND MetricCode=@MetricCode", SqlDataScope.HostOnly),
            new { TenantId = _tenant, MetricCode = TenantQuotaMetricCodes.FilesStorageBytes }, token);
        Assert.AreEqual("tenancy.subscription_billing.quota_baseline_required", (await billing.ApplyVerifiedPaymentAsync(paid, token)).Error?.Code);
        Assert.AreEqual("Pending", (await InvoiceAsync()).Phase);
        Assert.AreEqual("PastDue", (await SubscriptionAsync(_tenant, terms.SubscriptionId)).Status);
        Assert.AreEqual(0L, await CountBindingAsync());
        await AddQuotaAsync(commands, TenantQuotaMetricCodes.FilesStorageBytes, token);

        await using (var other = services.CreateAsyncScope())
        {
            SetHost(other.ServiceProvider);
            var results = await Task.WhenAll(billing.ApplyVerifiedPaymentAsync(paid, token),
                CreateBilling(other.ServiceProvider).ApplyVerifiedPaymentAsync(paid, token));
            Assert.IsTrue(results.All(result => result.IsSuccess && result.Value));
        }
        Assert.AreEqual("Applied", (await InvoiceAsync()).Phase);
        Assert.AreEqual("Active", (await SubscriptionAsync(_tenant, terms.SubscriptionId)).Status);
        Assert.AreEqual(1L, await CountBindingAsync());
        Assert.AreEqual(1L, await CountAuditAsync(TenancyDomainAuditActionKeys.SubscriptionPaymentApplied));
        Assert.AreEqual(20L, await queries.QuerySingleOrDefaultAsync<long>(new SqlStatement(
            "test.billing.seat_limit", """
            SELECT LimitValue FROM fn_tenancy_quota_metric WHERE TenantId=@TenantId
                AND MetricCode=@MetricCode AND SourceSubscriptionId=@Id AND UsedValue=2
            """, SqlDataScope.HostOnly), new { TenantId = _tenant, MetricCode = TenantQuotaMetricCodes.IdentitySeats,
                Id = terms.SubscriptionId }, token));

        var refund = new TenantSubscriptionRefundReceipt(paid, Guid.CreateVersion7(), paid.AmountMinor);
        Assert.IsTrue((await billing.ApplyVerifiedRefundAsync(refund, token)).IsSuccess);
        Assert.IsTrue((await billing.ApplyVerifiedRefundAsync(refund, token)).IsSuccess);
        Assert.AreEqual("Refunded", (await InvoiceAsync()).Phase);
        Assert.AreEqual(1L, await CountAuditAsync(TenancyDomainAuditActionKeys.SubscriptionRefundApplied));
        var sweep = new TenantSubscriptionExpirySweep(queries, transaction, boundary, this, database);
        await sweep.SweepAsync(token);
        Assert.AreEqual("PastDue", (await SubscriptionAsync(_tenant, terms.SubscriptionId)).Status);
        Assert.AreEqual("Expired", (await SubscriptionAsync(_trialTenant, _trial)).Status);
        UtcNow = terms.EffectiveToUtc;
        await sweep.SweepAsync(token);
        var expired = await SubscriptionAsync(_tenant, terms.SubscriptionId);
        Assert.AreEqual("Expired", expired.Status);
        await sweep.SweepAsync(token);
        Assert.AreEqual(expired.Version, (await SubscriptionAsync(_tenant, terms.SubscriptionId)).Version);

        var tenant = new TenantContext(_tenant, "billing-main", "计费租户");
        ((ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>()).SetTenant(tenant);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => offers.GetAsync(_package, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => sweep.SweepAsync(token));

        async Task<SubscriptionInvoiceRecord> InvoiceAsync() =>
            (await queries.QuerySingleOrDefaultAsync<SubscriptionInvoiceRecord>(SubscriptionInvoiceSql.Find,
                new { TenantId = _tenant, Id = terms.SubscriptionId }, token))!;
        async Task<TenantSubscriptionRecord> SubscriptionAsync(Guid id, Guid subscriptionId) =>
            (await queries.QuerySingleOrDefaultAsync<TenantSubscriptionRecord>(TenantSubscriptionSql.FindById,
                new { TenantId = id, Id = subscriptionId }, token))!;
        Task<long> CountBindingAsync() => queries.QuerySingleOrDefaultAsync<long>(new SqlStatement("test.billing.binding_count",
            """
            SELECT COUNT(*) FROM fn_tenancy_tenant_entitlement_binding
            WHERE TenantId=@TenantId AND SourceSubscriptionId=@Id AND EntitlementId=@EntitlementId
            """, SqlDataScope.HostOnly), new { TenantId = _tenant, Id = terms.SubscriptionId, EntitlementId = _feature }, token);
        Task<long> CountAuditAsync(string action) => queries.QuerySingleOrDefaultAsync<long>(new SqlStatement("test.billing.audit_count",
            "SELECT COUNT(*) FROM fn_tenancy_domain_audit WHERE TenantId=@TenantId AND EntityId=@Id AND ActionKey=@Action",
            SqlDataScope.HostOnly), new { TenantId = _tenant, Id = terms.SubscriptionId, Action = action }, token);
    }

    private async Task SeedAsync(ICommandExecutor commands, CancellationToken token)
    {
        await AddTenantAsync(_tenant, "billing-main", TenantLifecycleStatuses.Active);
        await AddTenantAsync(_trialTenant, "billing-trial", TenantLifecycleStatuses.Suspended);
        await commands.ExecuteAsync(TenantPackageSql.Insert, new { Id = _package, Code = "billing-fixture", Name = "计费套餐",
            Description = (string?)null, IsActive = true, CreatedAtUtc = UtcNow, Version = 1 }, token);
        await commands.ExecuteAsync(new SqlStatement("test.billing.enable_enforcement",
            "UPDATE fn_tenancy_settings SET EntitlementEnforcementPhase='Enforced' WHERE Id=@Id", SqlDataScope.HostOnly),
            new { Id = TenancySettingsConstants.SettingsId }, token);
        foreach (var (id, code) in new[] { (_feature, "fixture.billing.before"), (_replacement, "fixture.billing.after") })
            await commands.ExecuteAsync(TenantEntitlementSql.InsertCatalog, new
            {
                Id = id, Code = code, Name = code, Description = (string?)null, EntitlementType = TenantEntitlementTypes.Feature,
                CreatedAtUtc = UtcNow, UpdatedAtUtc = UtcNow,
            }, token);
        foreach (var metric in new[] { TenantQuotaMetricCodes.IdentitySeats, TenantQuotaMetricCodes.FilesStorageBytes })
            await AddQuotaAsync(commands, metric, token);
        await commands.ExecuteAsync(TenantSubscriptionSql.Insert, new
        {
            Id = _trial, TenantId = _trialTenant, PackageId = _package, Status = "Trial", TrialEndsAtUtc = UtcNow,
            CurrentPeriodStartUtc = UtcNow.AddDays(-1), CurrentPeriodEndUtc = UtcNow.AddDays(1),
            CreatedAtUtc = UtcNow.AddDays(-1), UpdatedAtUtc = UtcNow.AddDays(-1),
        }, token);

        Task<int> AddTenantAsync(Guid id, string key, string lifecycle) => commands.ExecuteAsync(TenantSql.Insert, new
        {
            Id = id, Identifier = key, Name = key, Domain = key + ".fixture.test", IsActive = lifecycle == TenantLifecycleStatuses.Active,
            TenantPackageId = (Guid?)null, CreatedAtUtc = UtcNow, Version = 1, DefaultLocale = "zh-CN", LifecycleStatus = lifecycle,
            ProvisioningStatus = TenantProvisioningStatuses.Completed, ProvisioningStep = (string?)null,
        }, token);
    }

    private Task<int> AddQuotaAsync(ICommandExecutor commands, string code, CancellationToken token) =>
        commands.ExecuteAsync(TenantQuotaSql.InsertMetric, new
        {
            Id = Guid.CreateVersion7(), TenantId = _tenant, MetricCode = code, PeriodKey = TenantQuotaDefaults.PeriodKey,
            LimitValue = 100L, UsedValue = 2L, CreatedAtUtc = UtcNow, UpdatedAtUtc = UtcNow,
        }, token);

    private TenantSubscriptionBillingService CreateBilling(IServiceProvider services)
    {
        var queries = services.GetRequiredService<IQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var ids = services.GetRequiredService<IIdGenerator>();
        return new(queries, commands, services.GetRequiredService<ICommandTransaction>(), this, ids, database,
            new TenantSubscriptionWriteBoundary(queries, commands, database, this),
            new TenantHostPackageBinder(queries, commands, this), new TenancyDomainAuditWriter(commands, ids, this));
    }

    private static void SetHost(IServiceProvider services) =>
        ((ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>()).SetHost();

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
