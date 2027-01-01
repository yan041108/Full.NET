using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageRegistrationWays;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class RegistrationWayQueryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Registration_way_pages_filter_by_tenant_name_and_status(DatabaseProvider provider)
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
        var scenario = new RegistrationWayQueryScenario();
        await using (var seed = factory.Services.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>用同名异租户记录验证平台筛选，并验证租户请求不能借筛选条件访问管理入口。</summary>
internal sealed class RegistrationWayQueryScenario
{
    private readonly TenantContext _tenant = new(Guid.CreateVersion7(), "ways-a", "租户甲");
    private readonly Guid _way = Guid.CreateVersion7();
    private readonly Guid _position = Guid.CreateVersion7();

    internal async Task SeedAsync(IServiceProvider services, CancellationToken token)
    {
        ((ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>()).SetHost();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var now = DateTimeOffset.UtcNow;
        foreach (var tenantId in new[] { _tenant.Id, Guid.CreateVersion7() })
        {
            var role = Guid.CreateVersion7();
            await commands.ExecuteAsync(IdentitySql.InsertRole, new InsertIdentityRole(
                role, tenantId, $"tenant:{tenantId:N}", "way-role", "注册角色", false, true, false,
                RoleDataScopeKinds.All, now, null, 1), token);

            Task<int> AddAsync(Guid id, string code, bool enabled, int order) =>
                commands.ExecuteAsync(RegistrationWaySql.Insert, new RegistrationWayRecord
                {
                    Id = id, TenantId = tenantId, Code = code, Name = $"入口-{code}", IsEnabled = enabled,
                    SortOrder = order, RoleId = role, OrganizationUnitId = Guid.CreateVersion7(),
                    PositionId = id == _way ? _position : null, CreatedAtUtc = now, Version = 1,
                }, token);

            await AddAsync(Guid.CreateVersion7(), "join-a", true, 1);
            if (tenantId != _tenant.Id) continue;
            await AddAsync(_way, "join-b", true, 1);
            await AddAsync(Guid.CreateVersion7(), "join-c", false, 0);
            await AddAsync(Guid.CreateVersion7(), "other", true, 0);
        }
    }

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        var query = services.GetRequiredService<RegistrationWayQueryService>();
        context.SetHost();
        var page = Read(await query.ListAsync(2, 1, _tenant.Id, " join- ", true, token));
        Assert.AreEqual(2L, page.Total);
        var way = page.Items.Single();
        Assert.AreEqual(_way, way.Id);
        Assert.AreEqual(_position, way.PositionId);
        Assert.AreEqual(way, Read(await query.GetByIdAsync(_way, token)));
        Assert.AreEqual(IdentityErrorCodes.RegistrationWayNotFound, (await query.GetByIdAsync(Guid.CreateVersion7(), token)).Error?.Code);

        var all = Read(await query.ListAsync(0, 101, _tenant.Id, " ", null, token));
        Assert.AreEqual(1, all.Page);
        Assert.AreEqual(100, all.PageSize);
        Assert.AreEqual(4L, all.Total);
        Assert.AreEqual("join-c", all.Items.First().Code);
        Assert.AreEqual("join-c", Read(await query.ListAsync(1, 10, _tenant.Id, null, false, token)).Items.Single().Code);
        Assert.AreEqual(3L, Read(await query.ListAsync(1, 10, null, "入口-join-", true, token)).Total);
        var beyond = Read(await query.ListAsync(int.MaxValue, 100, _tenant.Id, null, null, token));
        Assert.AreEqual(4L, beyond.Total);
        Assert.IsEmpty(beyond.Items);

        context.SetTenant(_tenant);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => query.ListAsync(1, 10, _tenant.Id, null, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => query.GetByIdAsync(_way, token));
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
