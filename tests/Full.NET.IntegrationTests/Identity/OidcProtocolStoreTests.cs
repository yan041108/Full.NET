using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Oidc.Stores;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Abstractions.OpenIddictExceptions;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class OidcProtocolStoreTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Protocol_stores_match_exact_values_redeem_once_and_prune_eligible_rows(DatabaseProvider provider)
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
        await using var scope = factory.Services.CreateAsyncScope();
        await new OidcProtocolStoreScenario(scope.ServiceProvider).VerifyAsync(token);
    }
}

/// <summary>在六种提供程序中执行相同的 OpenIddict 存储调用，使用固定时钟区分创建顺序和保留阈值。</summary>
internal sealed class OidcProtocolStoreScenario(IServiceProvider services) : IClock
{
    private static readonly DateTimeOffset Threshold = new(2032, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public DateTimeOffset UtcNow { get; private set; } = Threshold.AddDays(1);
    private readonly Guid _application = Guid.CreateVersion7();
    private readonly Guid _authorization = Guid.CreateVersion7();

    internal async Task VerifyAsync(CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        context.SetHost();
        var queries = services.GetRequiredService<IQueryExecutor>();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var sql = new IdentityOidcStoreSqlResolver(services.GetRequiredService<IOptions<DatabaseOptions>>());
        var applications = new IdentityOidcApplicationStore(queries, commands, this, sql);
        var authorizations = new IdentityOidcAuthorizationStore(queries, commands, this, sql);
        var scopes = new IdentityOidcScopeStore(queries, commands, this, sql);
        var tokens = new IdentityOidcTokenStore(queries, commands, this, sql);
        await VerifyLookupsAsync(applications, scopes, token);

        await authorizations.CreateAsync(Grant(_authorization, Statuses.Valid, Threshold.AddDays(-1)), token);
        var revoked = Guid.CreateVersion7();
        var code = NewToken(_authorization, TokenTypeIdentifiers.Private.AuthorizationCode);
        await tokens.CreateAsync(code, token);
        UtcNow = UtcNow.AddMinutes(1);
        await authorizations.CreateAsync(Grant(revoked, Statuses.Revoked, Threshold.AddDays(-1)), token);
        var refresh = NewToken(_authorization, TokenTypeIdentifiers.RefreshToken);
        await tokens.CreateAsync(refresh, token);
        Assert.AreEqual(_authorization, (await authorizations.ListAsync(1, 1, token).ToArrayAsync(token)).Single().Id);
        Assert.AreEqual(code.Id, (await tokens.ListAsync(1, 1, token).ToArrayAsync(token)).Single().Id);

        // 回滚后必须仍可领取同一版本，提交后两个独立作用域只能有一个赢家。
        var transaction = services.GetRequiredService<ICommandTransaction>();
        await Assert.ThrowsExactlyAsync<RollbackProbeException>(() => transaction.ExecuteAsync<int>(async ct =>
        {
            Assert.IsTrue(await RedeemAsync(tokens, await FetchAsync(tokens, code.Id, ct), ct));
            throw new RollbackProbeException();
        }, token));
        var original = await FetchAsync(tokens, code.Id, token);
        Assert.AreEqual(1L, original.Version);
        Assert.IsNull(original.RedemptionDateUtc);
        await VerifyRaceAsync(tokens, code.Id, token);
        await VerifyRaceAsync(tokens, refresh.Id, token);

        var blocked = NewToken(revoked, TokenTypeIdentifiers.Private.AuthorizationCode);
        await tokens.CreateAsync(blocked, token);
        Assert.IsFalse(await RedeemAsync(tokens, blocked, token));
        Assert.IsNull((await FetchAsync(tokens, blocked.Id, token)).RedemptionDateUtc);
        await VerifyRetentionAsync(authorizations, tokens, revoked, token);

        context.SetTenant(new TenantContext(Guid.CreateVersion7(), "store-tenant", "隔离租户"));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => applications.ListAsync(1, 0, token).ToArrayAsync(token).AsTask());
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => scopes.FindByResourceAsync("urn:sample:Read", token).ToArrayAsync(token).AsTask());
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => tokens.PruneAsync(Threshold, token).AsTask());
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => authorizations.PruneAsync(Threshold, token).AsTask());
    }

    private async Task VerifyLookupsAsync(IdentityOidcApplicationStore applications, IdentityOidcScopeStore scopes,
        CancellationToken token)
    {
        const string redirect = "https://rp.invalid/SignIn?x=1&y=2";
        const string logout = "https://rp.invalid/AfterLogout";
        const string resource = "urn:sample:Read";
        var scopeId = Guid.CreateVersion7();
        foreach (var exact in new[] { true, false })
        {
            UtcNow = UtcNow.AddMinutes(1);
            await applications.CreateAsync(new IdentityOidcApplication
            {
                Id = exact ? _application : Guid.CreateVersion7(), ClientId = exact ? "store-a" : "store-b",
                ClientType = ClientTypes.Public,
                RedirectUrisJson = exact ? """["https://rp.invalid/SignIn?x=1&y=2"]""" : """["https://rp.invalid/signin?x=1&y=2"]""",
                PostLogoutRedirectUrisJson = exact ? """["https://rp.invalid/AfterLogout"]""" : """["https://rp.invalid/afterlogout"]""",
            }, token);
            await scopes.CreateAsync(new IdentityOidcScope
            {
                Id = exact ? scopeId : Guid.CreateVersion7(), Name = exact ? "store.read" : "store.write",
                ResourcesJson = exact ? """["urn:sample:Other","urn:sample:Read"]""" : """["urn:sample:read"]""",
            }, token);
        }
        Assert.AreEqual(_application, (await applications.ListAsync(1, 1, token).ToArrayAsync(token)).Single().Id);
        Assert.AreEqual(scopeId, (await scopes.ListAsync(1, 1, token).ToArrayAsync(token)).Single().Id);
        Assert.AreEqual(_application, (await applications.FindByRedirectUriAsync(redirect, token).ToArrayAsync(token)).Single().Id);
        Assert.AreEqual(_application, (await applications.FindByPostLogoutRedirectUriAsync(logout, token).ToArrayAsync(token)).Single().Id);
        Assert.AreEqual(scopeId, (await scopes.FindByResourceAsync(resource, token).ToArrayAsync(token)).Single().Id);
        Assert.IsEmpty(await applications.FindByRedirectUriAsync(redirect + " ", token).ToArrayAsync(token));
        Assert.IsEmpty(await scopes.FindByResourceAsync("urn:sample", token).ToArrayAsync(token));
    }

    private async Task VerifyRaceAsync(IdentityOidcTokenStore first, Guid id, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var other = scope.ServiceProvider;
        ((ICurrentTenantContextWriter)other.GetRequiredService<ICurrentTenant>()).SetHost();
        var second = new IdentityOidcTokenStore(other.GetRequiredService<IQueryExecutor>(),
            other.GetRequiredService<ICommandExecutor>(), this,
            new IdentityOidcStoreSqlResolver(other.GetRequiredService<IOptions<DatabaseOptions>>()));
        var left = await FetchAsync(first, id, token);
        var right = await FetchAsync(second, id, token);
        var attempts = await Task.WhenAll(RedeemAsync(first, left, token), RedeemAsync(second, right, token));
        Assert.AreEqual(1, attempts.Count(success => success));
        var stored = await FetchAsync(first, id, token);
        Assert.AreEqual(Statuses.Redeemed, stored.Status);
        Assert.AreEqual(2L, stored.Version);
        Assert.AreEqual(UtcNow, stored.RedemptionDateUtc);
        Assert.IsFalse(await RedeemAsync(first, stored, token));
    }

    private async Task<bool> RedeemAsync(IdentityOidcTokenStore store, IdentityOidcToken value, CancellationToken token)
    {
        await store.SetRedemptionDateAsync(value, UtcNow, token);
        try
        {
            await store.UpdateAsync(value, token);
            return true;
        }
        catch (ConcurrencyException)
        {
            return false;
        }
    }

    private async Task VerifyRetentionAsync(IdentityOidcAuthorizationStore grants, IdentityOidcTokenStore tokens,
        Guid referenced, CancellationToken token)
    {
        var expiredGrant = Guid.CreateVersion7();
        var old = Threshold.AddDays(-1);
        await grants.CreateAsync(Grant(expiredGrant, Statuses.Revoked, old), token);
        await grants.CreateAsync(Grant(Guid.CreateVersion7(), Statuses.Revoked, Threshold), token);
        var expired = NewToken(expiredGrant, TokenTypeIdentifiers.RefreshToken);
        expired.CreationDateUtc = old;
        expired.ExpirationDateUtc = Threshold.AddSeconds(-1);
        await tokens.CreateAsync(expired, token);
        var boundary = NewToken(_authorization, TokenTypeIdentifiers.RefreshToken);
        boundary.CreationDateUtc = old;
        boundary.ExpirationDateUtc = Threshold;
        await tokens.CreateAsync(boundary, token);

        Assert.AreEqual(0L, await grants.PruneAsync(Threshold, token));
        Assert.AreEqual(1L, await tokens.PruneAsync(Threshold, token));
        Assert.AreEqual(1L, await grants.PruneAsync(Threshold, token));
        Assert.AreEqual(0L, await tokens.PruneAsync(Threshold, token));
        Assert.AreEqual(0L, await grants.PruneAsync(Threshold, token));
        Assert.IsNotNull(await grants.FindByIdAsync(referenced.ToString("D"), token));
        Assert.IsNull(await grants.FindByIdAsync(expiredGrant.ToString("D"), token));
        Assert.IsNotNull(await tokens.FindByIdAsync(boundary.Id.ToString("D"), token));
    }

    private IdentityOidcAuthorization Grant(Guid id, string status, DateTimeOffset created) => new()
    {
        Id = id, ApplicationId = _application, Subject = "sample", Status = status,
        Type = AuthorizationTypes.Permanent, CreationDateUtc = created,
    };

    private IdentityOidcToken NewToken(Guid authorization, string type) => new()
    {
        Id = Guid.CreateVersion7(), ApplicationId = _application, AuthorizationId = authorization,
        Type = type, Status = Statuses.Valid, Subject = "sample", CreationDateUtc = UtcNow,
    };

    private static async Task<IdentityOidcToken> FetchAsync(IdentityOidcTokenStore store, Guid id, CancellationToken token)
    {
        var value = await store.FindByIdAsync(id.ToString("D"), token);
        Assert.IsNotNull(value);
        return value;
    }

    private sealed class RollbackProbeException : Exception { }
}
