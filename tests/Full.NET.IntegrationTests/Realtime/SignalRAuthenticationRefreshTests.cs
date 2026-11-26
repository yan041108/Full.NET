using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Realtime;
using Full.NET.Realtime.SignalR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Realtime;

/// <summary>真实 Kestrel/WebSocket 验证续期协议与分组；身份权威替身不需要数据库。</summary>
[TestClass]
public sealed class SignalRAuthenticationRefreshTests
{
    [TestMethod]
    public async Task Refresh_preserves_connection_and_group_but_rejects_session_switch_and_revocation()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var authority = new TestAuthority();
        builder.Services.AddSingleton(authority);
        builder.Services.AddSingleton<IRealtimeConnectionAuthorizer>(authority);
        builder.Services.AddSingleton<ITenantActivityReadPort, ActiveTenants>();
        builder.Services.AddAuthentication("fixture").AddScheme<AuthenticationSchemeOptions, TokenHandler>("fixture", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddFullNetRealtimeSignalR(builder.Configuration, "Testing");
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapFullNetRealtime();
        await app.StartAsync(deadline.Token);
        var accessToken = "initial";
        await using var connection = new HubConnectionBuilder().WithUrl(app.Urls.Single() + "/hubs/notifications", options =>
        {
            options.Transports = HttpTransportType.WebSockets;
            options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
        }).WithAuthenticationRefresh(options => options.EnableAutoRefresh = false).Build();
        var message = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string>("probe", value => message.TrySetResult(value));
        connection.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        await connection.StartAsync(deadline.Token);
        var connectionId = connection.ConnectionId;
        accessToken = "renewed";
        await connection.RefreshAuthenticationAsync(deadline.Token);
        Assert.AreEqual(connectionId, connection.ConnectionId);
        var hub = app.Services.GetRequiredService<IHubContext<FullNetNotificationHub>>();
        await hub.Clients.Group(RealtimeGroups.User(TestAuthority.UserId, null))
            .SendAsync("probe", "after-refresh", deadline.Token);
        Assert.AreEqual("after-refresh", await message.Task.WaitAsync(deadline.Token));
        accessToken = "other-session";
        var rejected = await Assert.ThrowsAsync<HttpRequestException>(() => connection.RefreshAuthenticationAsync(deadline.Token));
        Assert.AreEqual(HttpStatusCode.Forbidden, rejected.StatusCode);
        Assert.AreEqual(connectionId, connection.ConnectionId);
        accessToken = "renewed";
        authority.Revoked = true;
        rejected = await Assert.ThrowsAsync<HttpRequestException>(() => connection.RefreshAuthenticationAsync(deadline.Token));
        Assert.AreEqual(HttpStatusCode.Forbidden, rejected.StatusCode);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(15), deadline.Token);
    }

    private sealed class TestAuthority : IRealtimeConnectionAuthorizer
    {
        internal static readonly Guid UserId = Guid.Parse("01912345-6789-7abc-8def-0123456789ab");
        internal bool Revoked;
        public Task<bool> IsAuthorizedAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(!Revoked);
        internal static ClaimsPrincipal Principal(string token) => new(new ClaimsIdentity([
            new Claim("sub", UserId.ToString("D")),
            new Claim("sid", token == "other-session" ? "01912345-6789-7abc-8def-0123456789ad" : "01912345-6789-7abc-8def-0123456789ac"),
            new Claim("fullnet_scope", "host"), new Claim("fullnet_actor_scope", "host"),
            new Claim("fullnet_security_stamp", "fixture-stamp"),
            new Claim("exp", DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture))
        ], "fixture"));
    }

    private sealed class TokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var header = Request.Headers.Authorization.ToString();
            var token = header.StartsWith("Bearer ", StringComparison.Ordinal) ? header[7..] : Request.Query["access_token"].ToString();
            return Task.FromResult(string.IsNullOrEmpty(token) ? AuthenticateResult.NoResult()
                : AuthenticateResult.Success(new AuthenticationTicket(TestAuthority.Principal(token),
                    new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(10) }, Scheme.Name)));
        }
    }

    private sealed class ActiveTenants : ITenantActivityReadPort
    {
        public Task<bool> IsActiveTenantAsync(Guid tenantId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<TenantActivityState> ReadActivityAsync(Guid tenantId, CancellationToken cancellationToken = default) => Task.FromResult(TenantActivityState.Active);
    }
}
