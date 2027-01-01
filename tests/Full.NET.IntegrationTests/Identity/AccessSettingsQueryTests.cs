using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageHostApiKeys;
using Full.NET.Modules.Identity.Features.ManageLdapConnections;
using Full.NET.Modules.Identity.Features.ManageOAuthProviders;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class AccessSettingsQueryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Host_access_settings_filter_pages_and_reject_tenant_queries(DatabaseProvider provider)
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
        var scenario = new AccessSettingsQueryScenario();
        await using (var seed = factory.Services.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>六库使用相同的合成配置。准备阶段核对完整记录，管理查询阶段不需要解析任何受保护值。</summary>
internal sealed class AccessSettingsQueryScenario
{
    private readonly TenantContext _tenant = new(Guid.CreateVersion7(), "access-a", "租户甲");
    private readonly Guid _host = Guid.CreateVersion7();
    private readonly Guid _tenantUser = Guid.CreateVersion7();
    private readonly Guid _key = Guid.CreateVersion7();
    private readonly Guid _connection = Guid.CreateVersion7();
    private readonly Guid _provider = Guid.CreateVersion7();
    private readonly DateTimeOffset _now = new(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);

    internal async Task SeedAsync(IServiceProvider services, CancellationToken token)
    {
        ((ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>()).SetHost();
        var commands = services.GetRequiredService<ICommandExecutor>();
        foreach (var id in new[] { _host, _tenantUser })
        {
            var host = id == _host;
            var name = host ? "access-host" : "access-tenant";
            await commands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(
                id, host ? null : _tenant.Id, host ? "host" : $"tenant:{_tenant.Id:N}", name, name.ToUpperInvariant(),
                name, "unused", true, 0, null, Guid.NewGuid().ToString("N"), _now, null, 1), token);
        }

        Task<int> KeyAsync(Guid id, Guid user, string name, bool active, int age) =>
            commands.ExecuteAsync(ApiKeySql.Insert, new ApiKeyRecord
            {
                Id = id, UserId = user, DisplayName = name, IsActive = active, KeyPrefix = $"prefix-{age}",
                KeyHash = new string((char)('a' + age), 64), CreatedAtUtc = _now.AddMinutes(-age),
                PermissionsJson = """["access.read","access.read"]""", Version = 1,
            }, token);
        await KeyAsync(_key, _host, "sample-main", true, 2);
        await KeyAsync(Guid.CreateVersion7(), _host, "sample-new", true, 1);
        await KeyAsync(Guid.CreateVersion7(), _host, "sample-disabled", false, 3);
        await KeyAsync(Guid.CreateVersion7(), _tenantUser, "sample-main", true, 0);

        Task<int> DirectoryAsync(Guid id, Guid? tenant, string name, bool enabled) =>
            commands.ExecuteAsync(LdapConnectionSql.Insert, new LdapConnectionRecord
            {
                Id = id, TenantId = tenant, Name = name, Host = "directory.invalid", Port = 636, UseTls = true,
                BaseDn = "dc=test", BindDn = "cn=reader,dc=test", BindPasswordProtected = "directory-fixture",
                UserSearchFilter = "(uid={0})", UserAccountAttribute = "uid", EmployeeIdAttribute = "employeeNumber",
                SyncSearchBaseDn = "ou=people,dc=test", IsEnabled = enabled, CreatedAtUtc = _now, Version = 3,
            }, token);
        await DirectoryAsync(_connection, _tenant.Id, "sample-b", true);
        await DirectoryAsync(Guid.CreateVersion7(), null, "sample-a", true);
        await DirectoryAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), "sample-b", false);

        Task<int> ProviderAsync(Guid id, string key, string name, bool enabled) =>
            commands.ExecuteAsync(OAuthProviderSql.Insert, new OAuthProviderRecord
            {
                Id = id, ProviderKey = key, DisplayName = name, IsEnabled = enabled,
                Authority = "https://issuer.invalid", ClientId = "client", ClientSecretProtected = "oauth-fixture",
                Scopes = "openid profile", RedirectPath = "/callback", CreatedAtUtc = _now, Version = 2,
            }, token);
        await ProviderAsync(_provider, "sample-b", "示例", true);
        await ProviderAsync(Guid.CreateVersion7(), "sample-a", "示例", true);
        await ProviderAsync(Guid.CreateVersion7(), "sample-c", "示例", false);
        await ProviderAsync(Guid.CreateVersion7(), "sample-d", "其他", true);
        await ProviderAsync(Guid.CreateVersion7(), "other", "示例", true);

        var query = services.GetRequiredService<IQueryExecutor>();
        var directory = await query.QuerySingleOrDefaultAsync<LdapConnectionRecord>(
            LdapConnectionSql.FindById, IdentitySqlParameters.Create(("ConnectionId", _connection)), token);
        Assert.AreEqual("directory-fixture", directory?.BindPasswordProtected);
        var provider = await query.QuerySingleOrDefaultAsync<OAuthProviderRecord>(
            OAuthProviderSql.FindByProviderKey, IdentitySqlParameters.Create(("ProviderKey", "sample-b")), token);
        Assert.AreEqual("oauth-fixture", provider?.ClientSecretProtected);
    }

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        var keys = services.GetRequiredService<HostApiKeyQueryService>();
        var directories = services.GetRequiredService<LdapConnectionQueryService>();
        var providers = services.GetRequiredService<OAuthProviderQueryService>();
        context.SetHost();

        var keyPage = Read(await keys.ListAsync(2, 1, null, " sample- ", token, true));
        Assert.AreEqual(2L, keyPage.Total);
        var key = keyPage.Items.Single();
        Assert.AreEqual(_key, key.Id);
        Assert.AreEqual("access-host", key.Username);
        Assert.AreEqual("prefix-2", key.KeyPrefix);
        Assert.AreEqual("access.read", key.Permissions.Single());
        Assert.AreEqual(0L, Read(await keys.ListAsync(1, 10, _tenantUser, null, token)).Total);
        Assert.AreEqual("sample-disabled", Read(await keys.ListAsync(1, 10, _host, " ", token, false)).Items.Single().DisplayName);
        Assert.IsEmpty(Read(await keys.ListAsync(int.MaxValue, 100, _host, null, token)).Items);

        var directoryPage = Read(await directories.ListAsync(2, 1, null, " sample- ", true, token));
        Assert.AreEqual(2L, directoryPage.Total);
        var directory = directoryPage.Items.Single();
        Assert.AreEqual(_connection, directory.Id);
        Assert.AreEqual("uid", directory.UserAccountAttribute);
        Assert.AreEqual("employeeNumber", directory.EmployeeIdAttribute);
        Assert.IsNull(directory.DepartmentCodeAttribute);
        Assert.AreEqual(3, directory.Version);
        Assert.AreEqual(directory, Read(await directories.GetByIdAsync(_connection, token)));
        Assert.AreEqual(_connection, Read(await directories.ListAsync(1, 10, _tenant.Id, "sample-b", null, token)).Items.Single().Id);
        Assert.IsEmpty(Read(await directories.ListAsync(int.MaxValue, 100, null, null, null, token)).Items);

        var providerPage = Read(await providers.ListAsync(2, 1, " sample- ", " 示例 ", true, token));
        Assert.AreEqual(2L, providerPage.Total);
        var provider = providerPage.Items.Single();
        Assert.AreEqual(_provider, provider.Id);
        Assert.AreEqual("openid profile", provider.Scopes);
        Assert.AreEqual(2, provider.Version);
        Assert.AreEqual(provider, Read(await providers.GetByIdAsync(_provider, token)));
        Assert.AreEqual("sample-c", Read(await providers.ListAsync(1, 10, "sample", null, false, token)).Items.Single().ProviderKey);
        Assert.IsEmpty(Read(await providers.ListAsync(int.MaxValue, 100, null, null, null, token)).Items);

        context.SetTenant(_tenant);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => keys.ListAsync(1, 10, _host, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => directories.ListAsync(1, 10, _tenant.Id, null, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => directories.GetByIdAsync(_connection, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => providers.ListAsync(1, 10, null, null, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => providers.GetByIdAsync(_provider, token));
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
