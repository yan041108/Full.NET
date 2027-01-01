using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Tenancy.Contracts;
using Full.NET.Modules.Tenancy.Features.ManageHostTenantPackages;
using Full.NET.Modules.Tenancy.Features.ManageHostTenants;
using Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions;
using Full.NET.Modules.Tenancy.Features.ManageTenantSubscriptions.Persistence;
using Full.NET.Modules.Tenancy.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Tenancy;

[TestClass]
[DoNotParallelize]
public sealed class TenancyManagementQueryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Tenancy_queries_preserve_filters_and_scope(DatabaseProvider provider)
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
        var scenario = new TenancyManagementQueryScenario();
        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.SeedAsync(scope.ServiceProvider, token);
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>以相近名称和相同订阅状态验证字面筛选、套餐分配计数及指定租户的历史。</summary>
internal sealed class TenancyManagementQueryScenario
{
    private static readonly DateTimeOffset Now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly TenantContext _first = new(Guid.CreateVersion7(), "catalog-a", "sample_%! tenant");
    private readonly TenantContext _second = new(Guid.CreateVersion7(), "catalog-b", "sample_%! tenant");
    private readonly Guid _package = Guid.CreateVersion7();
    private readonly Guid _nextPackage = Guid.CreateVersion7();
    private readonly Guid _expired = Guid.CreateVersion7();
    private readonly Guid _older = Guid.CreateVersion7();
    private readonly Guid _cancelled = Guid.CreateVersion7();
    private readonly Guid _otherSubscription = Guid.CreateVersion7();

    internal async Task SeedAsync(IServiceProvider services, CancellationToken token)
    {
        ((ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>()).SetHost();
        var commands = services.GetRequiredService<ICommandExecutor>();
        await AddPackageAsync(_package, "query-a", "sample_%! package", true);
        await AddPackageAsync(_nextPackage, "query-b", "sample_%! package", true);
        await AddPackageAsync(Guid.CreateVersion7(), "query-c", "sample_%! package", false);
        await AddPackageAsync(Guid.CreateVersion7(), "query-other", "sample-x package", true);
        await AddTenantAsync(_first, _package, true);
        await AddTenantAsync(_second, null, true);
        await AddTenantAsync(new TenantContext(Guid.CreateVersion7(), "catalog-c", "sample_%! tenant"), _package, false);
        await AddTenantAsync(new TenantContext(Guid.CreateVersion7(), "catalog-other", "sample-x tenant"), _nextPackage, true);
        await AddSubscriptionAsync(_expired, _first.Id, _package, "Expired", 60);
        await AddSubscriptionAsync(_older, _first.Id, _package, "Expired", 120);
        await AddSubscriptionAsync(_cancelled, _first.Id, _package, "Cancelled", 90);
        await AddSubscriptionAsync(_otherSubscription, _second.Id, null, "Expired", 60);
        Assert.AreEqual(1, await commands.ExecuteAsync(TenantSubscriptionSql.Cancel,
            new { Id = _cancelled, TenantId = _first.Id, Status = "Cancelled", CancelledAtUtc = Now.AddDays(-80),
                UpdatedAtUtc = Now, Version = 1 }, token));

        Task<int> AddPackageAsync(Guid id, string code, string name, bool active) =>
            commands.ExecuteAsync(TenantPackageSql.Insert,
                new { Id = id, Code = code, Name = name, Description = "页面测试", IsActive = active, CreatedAtUtc = Now, Version = 2 }, token);

        Task<int> AddTenantAsync(TenantContext tenant, Guid? package, bool active) =>
            commands.ExecuteAsync(TenantSql.Insert, new
            {
                tenant.Id, tenant.Identifier, tenant.Name, Domain = tenant.Identifier + ".fixture.test",
                IsActive = active, CreatedAtUtc = Now, Version = 3, DefaultLocale = "zh-CN", TenantPackageId = package,
                LifecycleStatus = active ? TenantLifecycleStatuses.Active : TenantLifecycleStatuses.Suspended,
                ProvisioningStatus = TenantProvisioningStatuses.Completed,
                ProvisioningStep = (string?)null,
            }, token);

        Task<int> AddSubscriptionAsync(Guid id, Guid tenant, Guid? package, string status, int age) =>
            commands.ExecuteAsync(TenantSubscriptionSql.Insert, new
            {
                Id = id, TenantId = tenant, PackageId = package, Status = status, TrialEndsAtUtc = (DateTimeOffset?)null,
                CurrentPeriodStartUtc = Now.AddDays(-age), CurrentPeriodEndUtc = Now.AddDays(30 - age),
                CreatedAtUtc = Now.AddDays(-age), UpdatedAtUtc = Now.AddDays(-age),
            }, token);
    }

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var queries = services.GetRequiredService<IQueryExecutor>();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var tenants = new HostTenantQueryService(queries, database);
        var packages = new HostTenantPackageQueryService(queries, database);
        var subscriptions = new TenantSubscriptionQueryService(queries, database);

        var tenantFilter = new HostTenantListFilter("catalog-", " sample_%! ", ".fixture.test", " active ");
        var tenantPage = Read(await tenants.ListAsync(2, 1, token, tenantFilter));
        Assert.AreEqual(2L, tenantPage.Total);
        var secondTenant = tenantPage.Items.Single();
        Assert.AreEqual(_second.Id, secondTenant.Id);
        Assert.IsNull(secondTenant.TenantPackageId);
        var firstTenant = Read(await tenants.GetByIdAsync(_first.Id, token));
        Assert.AreEqual(_package, firstTenant.TenantPackageId);
        Assert.AreEqual("query-a", firstTenant.TenantPackageCode);
        Assert.AreEqual("Completed", firstTenant.ProvisioningStatus);
        Assert.IsEmpty(Read(await tenants.ListAsync(int.MaxValue, 100, token, tenantFilter)).Items);
        Assert.AreEqual(TenancyErrorCodes.NotFound, (await tenants.GetByIdAsync(Guid.CreateVersion7(), token)).Error?.Code);

        var packageFilter = new HostTenantPackageListFilter("query-", "sample_%!", "active");
        var packagePage = Read(await packages.ListAsync(1, 1, token, packageFilter));
        Assert.AreEqual(2L, packagePage.Total);
        Assert.AreEqual(_package, packagePage.Items.Single().Id);
        Assert.AreEqual(2, packagePage.Items.Single().AssignedTenantCount);
        Assert.AreEqual(2, Read(await packages.GetByIdAsync(_package, token)).AssignedTenantCount);
        Assert.AreEqual(_nextPackage, Read(await packages.ListAsync(2, 1, token, packageFilter)).Items.Single().Id);
        Assert.AreEqual(1L, Read(await packages.ListAsync(1, 100, token, packageFilter with { Status = "inactive" })).Total);
        Assert.IsEmpty(Read(await packages.ListAsync(int.MaxValue, 100, token, packageFilter)).Items);
        Assert.AreEqual(TenancyErrorCodes.PackageNotFound, (await packages.GetByIdAsync(Guid.CreateVersion7(), token)).Error?.Code);

        var expiredPage = Read(await subscriptions.ListAsync(_first.Id, token, 1, 1, " Expired "));
        Assert.AreEqual(2L, expiredPage.Total);
        Assert.AreEqual(_expired, expiredPage.Items.Single().Id);
        var older = Read(await subscriptions.ListAsync(_first.Id, token, 2, 1, "Expired")).Items.Single();
        Assert.AreEqual(_older, older.Id);
        Assert.AreEqual(_first.Id, older.TenantId);
        var cancelled = Read(await subscriptions.GetAsync(_first.Id, _cancelled, token));
        Assert.AreEqual("Cancelled", cancelled.Status);
        Assert.AreEqual(Now.AddDays(-80), cancelled.CancelledAtUtc);
        Assert.AreEqual(TenancyErrorCodes.SubscriptionNotFound,
            (await subscriptions.GetAsync(_first.Id, _otherSubscription, token)).Error?.Code);
        Assert.IsEmpty(Read(await subscriptions.ListAsync(_first.Id, token, int.MaxValue, 100, "Expired")).Items);

        context.SetTenant(_second);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => tenants.ListAsync(1, 10, token, tenantFilter));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => tenants.GetByIdAsync(_first.Id, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => packages.ListAsync(1, 10, token, packageFilter));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => packages.GetByIdAsync(_package, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => subscriptions.ListAsync(_first.Id, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => subscriptions.GetAsync(_first.Id, _expired, token));
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
