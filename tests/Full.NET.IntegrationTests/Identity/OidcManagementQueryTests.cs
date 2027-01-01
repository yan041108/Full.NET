using System.Security.Claims;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Features.ManageOidcAuthorizations;
using Full.NET.Modules.Identity.Features.ManageOidcClients;
using Full.NET.Modules.Identity.Features.ManageOidcLogoutDeliveries;
using Full.NET.Modules.Identity.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using LogoutEndpoint = Full.NET.Modules.Identity.Features.ManageOidcLogoutDeliveries.Endpoint;
using OwnEndpoint = Full.NET.Modules.Identity.Features.MyOidcAuthorizations.Endpoint;

namespace Full.NET.IntegrationTests.Identity;

[TestClass]
[DoNotParallelize]
public sealed class OidcManagementQueryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Oidc_management_pages_and_own_consents_respect_scope(DatabaseProvider provider)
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
        var scenario = new OidcManagementQueryScenario();
        await using (var seed = factory.Services.CreateAsyncScope())
        {
            await scenario.SeedAsync(seed.ServiceProvider, token);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        await scenario.VerifyAsync(scope.ServiceProvider, token);
    }
}

/// <summary>六库共用客户端、授权和投递记录，不启动签发服务或进行外部网络投递。</summary>
internal sealed class OidcManagementQueryScenario
{
    private readonly Guid _client = Guid.CreateVersion7();
    private readonly Guid _user = Guid.CreateVersion7();
    private readonly Guid _authorization = Guid.CreateVersion7();
    private readonly DateTimeOffset _now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);

    internal async Task SeedAsync(IServiceProvider services, CancellationToken token)
    {
        ((ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>()).SetHost();
        var commands = services.GetRequiredService<ICommandExecutor>();
        var second = Guid.CreateVersion7();
        Task<int> ClientAsync(Guid id, string client, int age) =>
            commands.ExecuteAsync(IdentityOidcSql.InsertApplication, new IdentityOidcApplication
            {
                Id = id, ClientId = client, ClientSecret = "unused", JsonWebKeySetJson = """{"keys":[]}""",
                DisplayName = "测试应用", ClientType = "confidential", Version = 2,
                PermissionsJson = """["scp:z","ept:token","scp:a"]""",
                RedirectUrisJson = """["https://rp.invalid/signin"]""",
                PostLogoutRedirectUrisJson = """["https://rp.invalid/signout"]""",
                PropertiesJson = """{"fullnet_require_mfa":true,"fullnet_is_first_party":true}""",
                CreatedAtUtc = _now.AddMinutes(-age), UpdatedAtUtc = _now,
            }, token);
        await ClientAsync(_client, "page-app-a", 2);
        await ClientAsync(second, "page-app-b", 1);
        await ClientAsync(Guid.CreateVersion7(), "other-app", 0);

        Task<int> GrantAsync(Guid id, Guid? client, Guid user, string status, string type, int age) =>
            commands.ExecuteAsync(IdentityOidcSql.InsertAuthorization, new IdentityOidcAuthorization
            {
                Id = id, ApplicationId = client, Subject = user.ToString("D"), Status = status, Type = type,
                ScopesJson = """["z","a"]""", Version = 3, CreationDateUtc = _now.AddMinutes(-age),
                CreatedAtUtc = _now.AddMinutes(-age), UpdatedAtUtc = _now,
            }, token);
        await GrantAsync(_authorization, _client, _user, "valid", "permanent", 2);
        await GrantAsync(Guid.CreateVersion7(), _client, _user, "valid", "ad_hoc", 1);
        await GrantAsync(Guid.CreateVersion7(), _client, _user, "revoked", "permanent", 3);
        await GrantAsync(Guid.CreateVersion7(), _client, Guid.CreateVersion7(), "valid", "permanent", 4);
        await GrantAsync(Guid.CreateVersion7(), second, _user, "valid", "ad_hoc", 5);
        await GrantAsync(Guid.CreateVersion7(), null, _user, "revoked", "permanent", 6);

        // 特意多写一条，校验分页上限和降序截断，不依赖 GUID 的跨库排序差异。
        var insert = new SqlStatement("test.insert_oidc_status", """
            INSERT INTO fn_identity_oidc_logout_delivery
                (Id, CenterSessionId, UserId, ClientId, TargetUri, StatusKey, AttemptCount,
                 NextAttemptAtUtc, LastErrorCode, CreatedAtUtc, DeliveredAtUtc)
            VALUES (@Id, @SessionId, @UserId, @ClientId, @TargetUri, @StatusKey, @Attempts,
                    @Created, @LastError, @Created, @Delivered)
            """, SqlDataScope.HostOnly);
        await services.GetRequiredService<ICommandTransaction>().ExecuteAsync(async ct =>
        {
            for (var index = 0; index <= 100; index++)
            {
                var created = _now.AddSeconds(-index);
                await commands.ExecuteAsync(insert, new
                {
                    Id = Guid.CreateVersion7(), SessionId = Guid.CreateVersion7(), UserId = _user,
                    ClientId = $"client-{index}", TargetUri = "https://rp.invalid/logout",
                    StatusKey = index == 0 ? "failed" : "delivered", Attempts = index == 0 ? 8 : 1,
                    Created = created, LastError = index == 0 ? "attempts_exhausted" : null,
                    Delivered = index == 0 ? (DateTimeOffset?)null : created,
                }, ct);
            }
            return true;
        }, token);
    }

    internal async Task VerifyAsync(IServiceProvider services, CancellationToken token)
    {
        var context = (ICurrentTenantContextWriter)services.GetRequiredService<ICurrentTenant>();
        var queries = services.GetRequiredService<IQueryExecutor>();
        var database = services.GetRequiredService<IOptions<DatabaseOptions>>();
        var clients = new OidcClientQueryService(queries, database);
        var grants = new OidcAuthorizationQueryService(queries, database);
        context.SetHost();

        var page = Read(await clients.ListAsync(2, 1, " page-app- ", token));
        Assert.AreEqual(2L, page.Total);
        var client = page.Items.Single();
        Assert.AreEqual(_client, client.Id);
        Assert.AreEqual("page-app-a", client.ClientId);
        Assert.AreEqual("a,z", string.Join(',', client.Scopes));
        Assert.IsTrue(client.RequireMfa && client.IsFirstParty);
        var detail = Read(await clients.GetByIdAsync(_client, token));
        Assert.AreEqual("https://rp.invalid/signin", detail.RedirectUris.Single());
        Assert.AreEqual("https://rp.invalid/signout", detail.PostLogoutRedirectUris.Single());
        Assert.IsEmpty(Read(await clients.ListAsync(int.MaxValue, 100, null, token)).Items);

        var subject = _user.ToString("D");
        var grantsPage = Read(await grants.ListAsync(2, 1, _client, $" {subject} ", " valid ", " app-a ", token));
        Assert.AreEqual(2L, grantsPage.Total);
        var grant = grantsPage.Items.Single();
        Assert.AreEqual(_authorization, grant.Id);
        Assert.AreEqual("page-app-a", grant.ClientId);
        Assert.AreEqual("a,z", string.Join(',', grant.Scopes));
        Assert.AreEqual(3, Read(await grants.GetByIdAsync(_authorization, token)).Version);
        var revoked = Read(await grants.ListAsync(1, 10, null, subject, "revoked", null, token));
        Assert.AreEqual(2L, revoked.Total);
        Assert.IsNull(revoked.Items.Single(row => row.ApplicationId is null).ClientId);
        Assert.IsEmpty(Read(await grants.ListAsync(int.MaxValue, 100, null, null, null, null, token)).Items);

        var deliveries = Body<IdentityOidcLogoutDeliveryResponse>(await LogoutEndpoint.ListAsync(queries, database, token));
        Assert.HasCount(100, deliveries);
        Assert.AreEqual("client-0", deliveries[0].ClientId);
        Assert.AreEqual(8, deliveries[0].AttemptCount);
        Assert.AreEqual("attempts_exhausted", deliveries[0].LastErrorCode);
        Assert.IsNull(deliveries[0].DeliveredAtUtc);
        Assert.AreEqual("client-99", deliveries[^1].ClientId);
        Assert.AreEqual(_now.AddSeconds(-99), deliveries[^1].DeliveredAtUtc);

        var tenant = new TenantContext(Guid.CreateVersion7(), "oidc-tenant", "测试租户");
        context.SetTenant(tenant);
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => clients.ListAsync(1, 10, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => clients.GetByIdAsync(_client, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => grants.ListAsync(1, 10, null, subject, null, null, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => grants.GetByIdAsync(_authorization, token));
        await Assert.ThrowsExactlyAsync<HostContextRequiredException>(() => LogoutEndpoint.ListAsync(queries, database, token));

        var http = new DefaultHttpContext();
        var denied = await OwnEndpoint.ListAsync(http, queries, database, context, token);
        Assert.AreEqual(StatusCodes.Status401Unauthorized, ((IStatusCodeHttpResult)denied).StatusCode);
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", subject)], "test"));
        http.Request.QueryString = new QueryString($"?subject={Guid.CreateVersion7():D}");
        var own = Body<OidcAuthorizationResponse>(await OwnEndpoint.ListAsync(http, queries, database, context, token));
        Assert.AreEqual(_authorization, own.Single().Id);
        Assert.AreEqual("no-store", http.Response.Headers.CacheControl.ToString());
        Assert.AreEqual(tenant.Id, context.Id);
    }

    private static T[] Body<T>(IResult result)
    {
        var rows = ((IValueHttpResult)result).Value as T[];
        Assert.IsNotNull(rows);
        return rows;
    }

    private static T Read<T>(Result<T> result) where T : class
    {
        Assert.IsTrue(result.IsSuccess, result.Error?.Code);
        Assert.IsNotNull(result.Value);
        return result.Value;
    }
}
