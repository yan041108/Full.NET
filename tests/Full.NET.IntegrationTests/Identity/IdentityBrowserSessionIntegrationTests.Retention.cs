using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Identity.Oidc;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Hosting;
using OpenIddict.Abstractions;

namespace Full.NET.IntegrationTests.Identity;

public sealed partial class IdentityBrowserSessionIntegrationTests
{
    /// <summary>真实轮换后中断写回。分别验证孤立凭据撤权与保留清理，不让兑换拒绝改变清理样本。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql, false)]
    [DataRow(DatabaseProvider.Oracle, false)]
    [DataRow(DatabaseProvider.MySql, false)]
    [DataRow(DatabaseProvider.SqlServer, false)]
    [DataRow(DatabaseProvider.PostgreSql, true)]
    [DataRow(DatabaseProvider.Oracle, true)]
    [DataRow(DatabaseProvider.MySql, true)]
    [DataRow(DatabaseProvider.SqlServer, true)]
    public async Task Orphaned_refresh_respects_revocation_or_retention_without_affecting_another_login(
        DatabaseProvider provider, bool revoke)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var ct = deadline.Token;
        await using var database = await CreateBrowserDatabaseAsync(provider, ct);
        var settings = IdentityBrowserTestSupport.Settings();
        settings["Identity:Oidc:Retention:Enabled"] = "true";
        settings["Identity:Oidc:Retention:RetentionDays"] = "30";
        var transport = new IdentityBrowserTestTransport();
        var rejectSave = false;
        using var factory = new FullNetApiFactory(provider, database.ConnectionString, settings,
            configureTestServices: services =>
            {
                Assert.IsFalse(services.Any(item => item.ServiceType == typeof(IHostedService)
                    && item.ImplementationType == typeof(IdentityOidcRetentionHostedProcessor)));
                services.AddSingleton<IHttpMessageHandlerBuilderFilter>(transport);
                var original = services.Last(item => item.ServiceType == typeof(ICommandExecutor));
                services.Replace(ServiceDescriptor.Scoped<ICommandExecutor>(sp =>
                    new RejectTicketSave((ICommandExecutor)original.ImplementationFactory!(sp),
                        () => rejectSave, () => false, timeout: true)));
            });
        transport.Factory = factory;
        await factory.InitializeAsync(ct, useSchemaTemplate: provider is DatabaseProvider.SqlServer or DatabaseProvider.MySql);
        using var browser = IdentityBrowserTestSupport.Browser(factory);
        await IdentityBrowserTestSupport.LoginBrowserAsync(browser);
        var user = await browser.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        var session = user.GetProperty("sessionId").GetGuid();
        await ExpireAccessScheduleAsync(factory);
        var before = transport.TokenRequests;
        string? issued = null;
        if (revoke)
        {
            // 仅在撤权用例内存中保留本次测试签发的凭据，断言和诊断均不得输出令牌正文。
            transport.Transform = async (request, response) =>
            {
                if (request.RequestUri!.AbsolutePath == "/connect/token" && response.IsSuccessStatusCode)
                {
                    // 解析缓冲副本，避免提前关闭 OpenIddict 随后还要读取的响应流。
                    using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
                    issued = body.RootElement.GetProperty("refresh_token").GetString();
                }
                return response;
            };
        }
        rejectSave = true;
        using var interrupted = await browser.GetAsync("/api/v1/me", ct);
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, interrupted.StatusCode);
        rejectSave = false;
        transport.Transform = null;
        using var denied = await browser.GetAsync("/api/v1/identity/browser/session", ct);
        Assert.AreEqual(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.AreEqual(before + 1, transport.TokenRequests);

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var queries = services.GetRequiredService<IQueryExecutor>();
        var orphan = (await queries.QueryAsync<Guid>(new SqlStatement("test.find_orphan_refresh",
            "SELECT Id FROM fn_identity_oidc_token WHERE Type = @Type AND Status = @Valid", SqlDataScope.HostOnly),
            IdentitySqlParameters.Create(("Type", OpenIddictConstants.TokenTypeIdentifiers.RefreshToken),
                ("Valid", OpenIddictConstants.Statuses.Valid)), ct)).Single();
        Assert.AreNotEqual(Guid.Empty, orphan);
        Assert.AreEqual(0, await queries.QuerySingleOrDefaultAsync<int>(new SqlStatement("test.no_orphan_ticket",
            "SELECT COUNT(*) FROM fn_identity_browser_session", SqlDataScope.HostOnly), cancellationToken: ct));

        using var active = IdentityBrowserTestSupport.Browser(factory);
        await IdentityBrowserTestSupport.LoginBrowserAsync(active);
        var other = await active.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        Assert.AreEqual(user.GetProperty("id").GetGuid(), other.GetProperty("id").GetGuid());
        Assert.AreNotEqual(session, other.GetProperty("sessionId").GetGuid());
        if (revoke)
        {
            Assert.IsFalse(string.IsNullOrEmpty(issued));
            Assert.IsTrue(await services.GetRequiredService<IdentityOidcSessionService>()
                .RevokeApplicationSessionAsync(session, ct));
            var result = await IdentityOidcRelyingPartyFixture.ExchangeRefreshTokenAsync(browser, issued,
                settings["Identity:Browser:ClientId"]!, settings["Identity:Browser:ClientSecret"], ct);
            Assert.AreEqual(HttpStatusCode.BadRequest, result.StatusCode);
            using var error = JsonDocument.Parse(result.RawBody);
            Assert.AreEqual(OpenIddictConstants.Errors.InvalidGrant, error.RootElement.GetProperty("error").GetString());
        }
        else
        {
            await VerifyOrphanRetentionAsync(provider, database.ConnectionString, settings, services, orphan, ct);
        }

        // 对照会话必须仍能真正兑换，不能只依靠未过期的访问令牌证明隔离。
        before = transport.TokenRequests;
        await ExpireAccessScheduleAsync(factory);
        var current = await active.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        Assert.AreEqual(other.GetProperty("sessionId").GetGuid(), current.GetProperty("sessionId").GetGuid());
        Assert.AreEqual(before + 1, transport.TokenRequests);
    }

    private static async Task VerifyOrphanRetentionAsync(DatabaseProvider provider, string connection,
        IReadOnlyDictionary<string, string?> settings, IServiceProvider services, Guid orphan, CancellationToken ct)
    {
        // 仅回拨孤立记录的库内日期。整秒边界避免不同数据库的时间精度干扰严格小于判断。
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var expires = now.AddDays(-30);
        Assert.AreEqual(1, await services.GetRequiredService<ICommandExecutor>().ExecuteAsync(
            new SqlStatement("test.age_orphan_refresh", """
                UPDATE fn_identity_oidc_token SET CreationDateUtc = @Created, ExpirationDateUtc = @Expires
                WHERE Id = @Id AND Status = @Valid
                """, SqlDataScope.HostOnly),
            IdentitySqlParameters.Create(("Id", orphan), ("Created", expires.AddDays(-1)), ("Expires", expires),
                ("Valid", OpenIddictConstants.Statuses.Valid)), ct));
        var queries = services.GetRequiredService<IQueryExecutor>();
        Task<int> CountAsync() => queries.QuerySingleOrDefaultAsync<int>(new SqlStatement("test.count_orphan_refresh",
            "SELECT COUNT(*) FROM fn_identity_oidc_token WHERE Id = @Id", SqlDataScope.HostOnly),
            IdentitySqlParameters.Create(("Id", orphan)), ct);
        // 使用正式 Worker 模块注册，保留单个清理循环。测试时钟仅作用于 Worker。
        var clock = new IdentityOidcProtocolLifecycleAssertions.MutableClock();
        using var worker = await IntegrationWorkerHostFactory.BuildAsync(provider, connection, settings,
            "OidcRetentionWorker", nameof(IdentityOidcRetentionHostedProcessor),
            configureServices: registrations => registrations.Replace(ServiceDescriptor.Singleton<IClock>(clock)));
        var processor = worker.Services.GetServices<IHostedService>().OfType<IdentityOidcRetentionHostedProcessor>().Single();
        clock.UtcNow = now.AddSeconds(-1);
        Assert.AreEqual(0, (await processor.ProcessOnceAsync(ct)).TotalDeleted);
        clock.UtcNow = now;
        Assert.AreEqual(0, (await processor.ProcessOnceAsync(ct)).TotalDeleted);
        clock.UtcNow = now.AddSeconds(1);
        var disabled = await services.GetRequiredService<IdentityOidcRetentionRunner>()
            .RunOnceAsync(new IdentityOidcRetentionOptions(), ct);
        Assert.AreEqual(0, disabled.TotalDeleted);
        Assert.AreEqual(1, await CountAsync());
        // 跨过边界由后台任务首次轮询自行清理，禁止手动调用掩盖宿主未启动的问题。
        await worker.StartAsync(ct);
        try
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(TimeSpan.FromSeconds(20));
            while (await CountAsync() != 0) await Task.Delay(100, wait.Token);
        }
        finally { await worker.StopAsync(ct); }
        Assert.AreEqual(0, (await processor.ProcessOnceAsync(ct)).TotalDeleted);
    }
}
