using System.Security.Cryptography;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Configuration;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageTenantMembers.Persistence;
using Full.NET.Modules.Identity.Oidc;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Seeding;
using Full.NET.Seeding.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class OidcTenantAuthorizationTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Issuance_rechecks_concurrent_revocations_and_seed_preserves_client(DatabaseProvider provider)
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
        await using var factory = new FullNetApiFactory(provider, connection, IdentityOidcProtocolAssertions.Settings);
        await factory.InitializeAsync(token, useSchemaTemplate: false);
        await using var scope = factory.Services.CreateAsyncScope();
        await new OidcTenantAuthorizationScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}

/// <summary>六库共用发行锁与 Baseline 重播场景，写入者和发行者各自拥有独立事务。</summary>
internal sealed class OidcTenantAuthorizationScenario(IServiceProvider services)
{
    private readonly Guid _user = Guid.CreateVersion7();
    private readonly Guid _role = Guid.CreateVersion7();
    private readonly Guid _center = Guid.CreateVersion7();
    private readonly Guid _member = Guid.CreateVersion7();
    private readonly TenantContext _tenant = new(Guid.CreateVersion7(), "oidc-scope", "发行租户");
    private readonly string _stamp = Guid.NewGuid().ToString("N");
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    internal async Task VerifyAsync(CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var queries = services.GetRequiredService<IQueryExecutor>();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var clock = services.GetRequiredService<IClock>();
        var authority = new IdentityOidcTenantAuthorization(queries, clock, new IdentityOptions(), database.Value.Provider);
        await VerifySeedAsync(queries, commands, database, clock, token);
        await commands.ExecuteAsync(IdentitySql.InsertUser, new IdentityUserRecord(
            _user, null, "host", "oidc-lock", "OIDC-LOCK", "发行用户", "unused", true, 0, null,
            _stamp, _now, null, 1), token);
        await commands.ExecuteAsync(IdentitySql.InsertRole, new InsertIdentityRole(
            _role, null, "host", "oidc-switch", "切换租户", false, true, false,
            RoleDataScopeKinds.All, _now, null, 1), token);
        await commands.ExecuteAsync(IdentitySql.EnsureUserRole, new { UserId = _user, RoleId = _role }, token);
        await commands.ExecuteAsync(IdentityOidcSessionSql.InsertCenterSession, new
        {
            Id = _center, UserId = _user, SecurityStamp = _stamp, CreatedAtUtc = _now, ExpiresAtUtc = _now.AddHours(1),
            RevokedAtUtc = (DateTimeOffset?)null, Version = 1, UpdatedAtUtc = _now,
        }, token);
        context.SetTenant(_tenant);
        await commands.ExecuteAsync(TenantMembershipSql.InsertMember, new
        {
            Id = _member, UserId = _user, MemberRole = TenantMemberRoles.Member, Status = TenantMemberStatuses.Active,
            CreatedAtUtc = _now, UpdatedAtUtc = _now, Version = 1,
        }, token);
        context.SetHost();

        var transaction = services.GetRequiredService<ICommandTransaction>();
        Task<bool> CheckAsync(Guid tenant, string stamp) => transaction.ExecuteAsync(
            ct => authority.LockAsync(_user, tenant, _center, stamp, ct), token);
        Task<int> GrantAsync() => commands.ExecuteAsync(IdentitySql.EnsureRolePermission,
            new { RoleId = _role, PermissionCode = "tenancy.tenants.switch" }, token);

        var other = Guid.CreateVersion7();
        Assert.IsTrue(await CheckAsync(_tenant.Id, _stamp));
        Assert.IsFalse(await CheckAsync(other, _stamp));
        Assert.IsFalse(await CheckAsync(_tenant.Id, "stale"));
        await GrantAsync();
        Assert.IsTrue(await CheckAsync(other, _stamp));
        await VerifyRevocationAsync(authority, other, IdentitySql.DeleteRolePermissions, new { RoleId = _role }, token);
        Assert.IsTrue(await CheckAsync(_tenant.Id, _stamp));
        await VerifyRevocationAsync(authority, _tenant.Id, TenantMembershipSql.UpdateMember, new
        {
            MemberId = _member, MemberRole = TenantMemberRoles.Member, Status = TenantMemberStatuses.Removed,
            UpdatedAtUtc = _now, Version = 1,
        }, token, _tenant);
        await GrantAsync();
        Assert.IsTrue(await CheckAsync(other, _stamp));
        await VerifyRevocationAsync(authority, other, IdentityOidcSessionSql.RevokeCenterSession,
            new { Id = _center, RevokedAtUtc = _now, UpdatedAtUtc = _now }, token);
    }

    private async Task VerifyRevocationAsync(IdentityOidcTenantAuthorization authority, Guid target, SqlStatement revoke,
        object parameters, CancellationToken token, TenantContext? writerTenant = null)
    {
        await using var scope = services.CreateAsyncScope();
        var writer = scope.ServiceProvider;
        var context = (ICurrentTenantContextWriter)writer.GetRequiredService<ICurrentTenant>();
        if (writerTenant is null) context.SetHost();
        else context.SetTenant(writerTenant);

        // 先持有未提交的撤销写锁。发行事务已建立连接后才开始观察，提交后必须拒绝旧授权。
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = services.GetRequiredService<ICommandTransaction>();
        var pending = await writer.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            Assert.AreEqual(1, await writer.GetRequiredService<ICommandExecutor>().ExecuteAsync(revoke, parameters, ct));
            var check = reader.ExecuteAsync(async readToken =>
            {
                started.SetResult();
                return await authority.LockAsync(_user, target, _center, _stamp, readToken);
            }, token);
            await Task.WhenAny(started.Task, check).WaitAsync(TimeSpan.FromSeconds(10), ct);
            await Task.WhenAny(check, Task.Delay(200, ct));
            return (Check: check, CompletedBeforeCommit: check.IsCompleted);
        }, token);
        Assert.IsFalse(await pending.Check.WaitAsync(TimeSpan.FromSeconds(15), token));
        Assert.IsFalse(pending.CompletedBeforeCommit, "撤销事务提交前，发行检查应等待行锁。");
    }

    private async Task VerifySeedAsync(IQueryExecutor queries, ICommandExecutor commands, IOptions<DatabaseOptions> database,
        IClock clock, CancellationToken token)
    {
        using var key = RSA.Create(2048);
        var settings = new IdentityOidcOptions
        {
            Enable = true, ActiveSigningKeyId = "seed-key",
            SigningKeys = { ["seed-key"] = new() { PublicKeyPem = key.ExportRSAPublicKeyPem() } },
            Clients = [new() { ClientId = "seed-client", RedirectUris = ["https://rp.example/callback"] }],
        };
        var manager = services.GetRequiredService<IOpenIddictApplicationManager>();
        var contributor = new IdentityOidcClientSeedContributor(Options.Create(settings), manager,
            services.GetRequiredService<IOpenIddictScopeManager>(), queries, commands, services.GetRequiredService<IIdGenerator>(),
            clock, Options.Create(new IdentityBrowserOptions()), database, Options.Create(new IdentityOptions()));
        Task<SeedContributionResult> SeedAsync() => services.GetRequiredService<ICommandTransaction>().ExecuteAsync(
            ct => contributor.SeedAsync(new(Guid.CreateVersion7(), SeedProfile.Baseline, "Testing", "zh-CN", "oidc-seed"), ct), token);
        Assert.AreEqual(1, (await SeedAsync()).CreatedCount);
        var client = await manager.FindByClientIdAsync("seed-client", token);
        Assert.IsNotNull(client);
        var descriptor = new OpenIddictApplicationDescriptor();
        await manager.PopulateAsync(descriptor, client, token);
        descriptor.DisplayName = "管理员保留名称";
        await manager.UpdateAsync(client, descriptor, token);
        Assert.AreEqual(1, (await SeedAsync()).SkippedCount);
        var reloaded = await manager.FindByClientIdAsync("seed-client", token);
        Assert.IsNotNull(reloaded);
        Assert.AreEqual(descriptor.DisplayName, await manager.GetDisplayNameAsync(reloaded, token));
        Assert.AreEqual("seed-key", await queries.QuerySingleOrDefaultAsync<string>(
            IdentityOidcSigningPolicySql.FindActiveKey, cancellationToken: token));
        var registered = (await queries.QueryAsync<IdentityOidcSigningKeyRow>(
            IdentityOidcKeyGovernanceSql.Keys, cancellationToken: token)).Single(row => row.KeyId == "seed-key");
        Assert.AreEqual(IdentityOidcKeyMaterial.Hash(settings.SigningKeys["seed-key"]), registered.PublicKeyHash);
        Assert.IsNotNull(registered.LastActivatedAtUtc);
        using var replacement = RSA.Create(2048);
        settings.SigningKeys["seed-key"].PublicKeyPem = replacement.ExportRSAPublicKeyPem();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(SeedAsync);
    }
}
