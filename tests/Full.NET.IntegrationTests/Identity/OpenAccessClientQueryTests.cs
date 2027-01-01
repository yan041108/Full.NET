using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Features.ManageOpenAccessClients;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class OpenAccessClientQueryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Open_access_clients_isolate_logs_and_count_successes_in_the_utc_day(DatabaseProvider provider)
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
        var scenario = new OpenAccessClientQueryScenario();
        await using (var seed = factory.Services.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>六库共用平台应用、异常租户绑定和跨日审计数据，区分认证前配额与平台管理读取。</summary>
internal sealed class OpenAccessClientQueryScenario : IClock
{
    private const string Prefix = "fnoa_sample_main";
    private const string OtherPrefix = "fnoa_sample_next";
    private static readonly DateTimeOffset Start = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly TenantContext _tenant = new(Guid.CreateVersion7(), "oa-tenant", "隔离租户");
    private readonly Guid _user = Guid.CreateVersion7();
    private readonly Guid _tenantUser = Guid.CreateVersion7();
    private readonly Guid _client = Guid.CreateVersion7();
    private readonly Guid _other = Guid.CreateVersion7();
    private readonly Guid _foreign = Guid.CreateVersion7();
    private readonly Guid _key = Guid.CreateVersion7();
    private readonly Guid _otherKey = Guid.CreateVersion7();
    public DateTimeOffset UtcNow { get; private set; } = Start;

    internal async Task SeedAsync(IServiceProvider services, CancellationToken token)
    {
        ((ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>()).SetHost();
        var commands = services.GetRequiredService<ICommandExecutor>();
        foreach (var id in new[] { _user, _tenantUser })
        {
            var host = id == _user;
            var name = host ? "oa-host" : "oa-tenant";
            await commands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(
                id, host ? null : _tenant.Id, host ? "host" : $"tenant:{_tenant.Id:N}", name, name.ToUpperInvariant(),
                name, "unused", true, 0, null, Guid.NewGuid().ToString("N"), Start, null, 1), token);
        }

        async Task AddAsync(Guid id, Guid key, Guid user, string prefix, int age, int? quota)
        {
            var name = $"oa-sample-{age}";
            await commands.ExecuteAsync(ApiKeySql.Insert, new ApiKeyRecord
            {
                Id = key, UserId = user, DisplayName = name, KeyPrefix = prefix, IsActive = true,
                KeyHash = new string((char)('a' + age), 64), PermissionsJson = """["access.read"]""",
                CreatedAtUtc = Start.AddMinutes(-age), Version = 1,
            }, token);
            await commands.ExecuteAsync(OpenAccessClientSql.Insert, new OpenAccessClientRecord
            {
                Id = id, ApiKeyId = key, Name = name, DailyRequestQuota = quota, CreatedByUserId = _user,
                CreatedAtUtc = Start.AddMinutes(-age), Version = 1,
            }, token);
        }
        await AddAsync(_client, _key, _user, Prefix, 2, 2);
        await AddAsync(_other, _otherKey, _user, OtherPrefix, 1, null);
        await AddAsync(_foreign, Guid.CreateVersion7(), _tenantUser, "fnoa_tenant_only", 0, 1);
    }

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        var queries = services.GetRequiredService<IQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var support = new OpenAccessClientAccessSupport(queries, commands, this, services.GetRequiredService<IIdGenerator>(), database);
        var clients = new OpenAccessClientQueryService(queries, database);
        var logs = new OpenAccessClientObservabilityService(queries, support, this, database);
        context.SetHost();

        var page = Read(await clients.ListAsync(2, 1, _user, " oa-host ", " sample- ", token));
        Assert.AreEqual(2L, page.Total);
        var item = page.Items.Single();
        Assert.AreEqual(_client, item.Id);
        Assert.AreEqual(Prefix, item.AccessKeyId);
        Assert.AreEqual("access.read", item.Permissions.Single());
        Assert.AreEqual(2, item.DailyRequestQuota);
        Assert.AreEqual(2L, Read(await clients.ListAsync(1, 10, null, null, "oa-sample", token)).Total);
        Assert.AreEqual(0L, Read(await clients.ListAsync(1, 10, _tenantUser, null, null, token)).Total);
        Assert.IsEmpty(Read(await clients.ListAsync(int.MaxValue, 100, null, null, null, token)).Items);
        Assert.AreEqual(IdentityErrorCodes.OpenAccessClientNotFound, (await clients.GetByIdAsync(_foreign, token)).Error?.Code);
        Assert.AreEqual(IdentityErrorCodes.OpenAccessClientNotFound, (await logs.GetUsageAsync(_foreign, token)).Error?.Code);
        Assert.AreEqual(IdentityErrorCodes.OpenAccessClientNotFound,
            (await logs.ListAccessLogsAsync(_foreign, 1, 10, null, null, null, token)).Error?.Code);

        context.Clear();
        await VerifyQuotaAsync(commands, support, token);
        context.SetHost();
        var end = Start.AddDays(1);
        var usage = Read(await logs.GetUsageAsync(_client, token));
        Assert.AreEqual(new OpenAccessClientUsageResponse(_client, 2, 2, 1, Start, end, true), usage);
        Assert.AreEqual(new OpenAccessClientUsageResponse(_other, null, 1, 0, Start, end, false),
            Read(await logs.GetUsageAsync(_other, token)));
        var successes = Read(await logs.ListAccessLogsAsync(_client, 2, 1, true, Start, end, token));
        Assert.AreEqual(2L, successes.Total);
        Assert.AreEqual("at-start", successes.Items.Single().ResultCode);
        var failure = Read(await logs.ListAccessLogsAsync(_client, 1, 10, false, Start, end, token)).Items.Single();
        Assert.AreEqual("rejected", failure.ResultCode);
        Assert.AreEqual(5L, Read(await logs.ListAccessLogsAsync(_client, 1, 10, null, null, null, token)).Total);
        Assert.IsEmpty(Read(await logs.ListAccessLogsAsync(_client, int.MaxValue, 100, null, null, null, token)).Items);

        context.SetTenant(_tenant);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => clients.ListAsync(1, 10, null, null, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => logs.ListAccessLogsAsync(_client, 1, 10, null, null, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => logs.GetUsageAsync(_client, token));
    }

    private async Task VerifyQuotaAsync(ICommandExecutor commands, OpenAccessClientAccessSupport support, CancellationToken token)
    {
        // 认证时尚未建立 Host 上下文，只允许匹配指纹的两类认证成功记录消耗当日配额。
        Task AuditAsync(DateTimeOffset at, string prefix, string code, bool success)
        {
            UtcNow = at;
            return support.WriteApiKeyAuditAsync(_user, prefix, code, success, new DefaultHttpContext(), token);
        }
        Task<int> EventAsync(string type) => commands.ExecuteAsync(IdentitySql.InsertAuthAudit, new AuthAuditEvent(
            Guid.CreateVersion7(), _user, null, OpenAccessClientAccessSupport.ComputeAccessKeyFingerprint(Prefix),
            type, "event", true, null, null, null, Start.AddMinutes(2)), token);

        Assert.IsNull(await support.TryGetQuotaExceededErrorAsync(_key, Prefix, token));
        await AuditAsync(Start.AddSeconds(-1), Prefix, "before", true);
        await AuditAsync(Start.AddDays(1), Prefix, "next-day", true);
        await AuditAsync(Start, Prefix, "at-start", true);
        await AuditAsync(Start, OtherPrefix, "other", true);
        await AuditAsync(Start.AddMinutes(1), Prefix, "rejected", false);
        await EventAsync("login");
        Assert.IsNull(await support.TryGetQuotaExceededErrorAsync(_key, Prefix, token));
        await EventAsync("signature_authentication");
        UtcNow = Start.AddHours(12);
        Assert.AreEqual(IdentityErrorCodes.OpenAccessClientQuotaExceeded,
            (await support.TryGetQuotaExceededErrorAsync(_key, Prefix, token))?.Code);
        Assert.IsNull(await support.TryGetQuotaExceededErrorAsync(_otherKey, OtherPrefix, token));
        UtcNow = Start.AddDays(1);
        Assert.IsNull(await support.TryGetQuotaExceededErrorAsync(_key, Prefix, token));
        UtcNow = Start.AddHours(12);
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
