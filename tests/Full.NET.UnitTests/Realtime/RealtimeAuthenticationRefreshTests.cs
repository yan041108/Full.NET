using System.Security.Claims;
using Full.NET.Realtime;
using Full.NET.Realtime.SignalR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Full.NET.UnitTests.Realtime;

/// <summary>续期不得切换连接所属身份，旧校验结果也不得覆盖已发布的新身份。</summary>
[TestClass]
public sealed class RealtimeAuthenticationRefreshTests
{
    [TestMethod]
    public async Task Old_in_flight_validation_cannot_abort_a_refreshed_identity()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldResult = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldReads = 0;
        var authorizer = Substitute.For<IRealtimeConnectionAuthorizer>();
        authorizer.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            if (call.Arg<ClaimsPrincipal>()!.HasClaim("exp", "9999999999")) return Task.FromResult(true);
            if (Interlocked.Increment(ref oldReads) == 1) return Task.FromResult(true);
            entered.TrySetResult();
            return oldResult.Task;
        });
        using var services = new ServiceCollection().AddSingleton(authorizer).BuildServiceProvider();
        using var leases = new RealtimeConnectionLeases(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var original = Principal();
        var context = Context(original);
        Assert.IsTrue(await leases.RegisterAsync(context));
        var pending = leases.RevalidateAsync(CancellationToken.None);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var refreshed = Principal();
        refreshed.AddIdentity(new ClaimsIdentity([new Claim("exp", "9999999999")]));
        Assert.IsTrue(await leases.RefreshAsync("connection", original, refreshed, CancellationToken.None));
        oldResult.SetResult(false);
        await pending;
        context.DidNotReceive().Abort();
    }

    [TestMethod]
    public async Task Connection_removed_during_authorization_cannot_be_revived()
    {
        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var authorizer = Substitute.For<IRealtimeConnectionAuthorizer>();
        authorizer.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(true);
        using var services = new ServiceCollection().AddSingleton(authorizer).BuildServiceProvider();
        using var leases = new RealtimeConnectionLeases(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var original = Principal();
        Assert.IsTrue(await leases.RegisterAsync(Context(original)));
        authorizer.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(result.Task);
        var refresh = leases.RefreshAsync("connection", original, Principal(), CancellationToken.None);
        leases.Remove("connection");
        result.SetResult(true);
        Assert.IsFalse(await refresh);
    }

    [TestMethod]
    public async Task Duplicate_session_claims_and_authoritative_rejection_fail_closed()
    {
        var authorizer = Substitute.For<IRealtimeConnectionAuthorizer>();
        authorizer.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(true);
        using var services = new ServiceCollection().AddSingleton(authorizer).BuildServiceProvider();
        using var leases = new RealtimeConnectionLeases(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var original = Principal();
        Assert.IsTrue(await leases.RegisterAsync(Context(original)));
        var duplicate = Principal();
        ((ClaimsIdentity)duplicate.Identity!).AddClaim(original.FindFirst("sid")!);
        Assert.IsFalse(await leases.RefreshAsync("connection", original, duplicate, CancellationToken.None));
        authorizer.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(false);
        Assert.IsFalse(await leases.RefreshAsync("connection", original, Principal(), CancellationToken.None));
    }

    [TestMethod]
    public async Task Refresh_updates_the_lease_principal_and_keeps_the_existing_connection()
    {
        var authorizer = Substitute.For<IRealtimeConnectionAuthorizer>();
        authorizer.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(true);
        using var services = new ServiceCollection().AddSingleton(authorizer).BuildServiceProvider();
        using var leases = new RealtimeConnectionLeases(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var original = Principal();
        var context = Context(original);
        Assert.IsTrue(await leases.RegisterAsync(context));
        var refreshed = Principal();
        refreshed.AddIdentity(new ClaimsIdentity([new Claim("exp", "9999999999")]));
        Assert.IsTrue(await leases.RefreshAsync("connection", original, refreshed, CancellationToken.None));
        authorizer.ClearReceivedCalls();
        await leases.RevalidateAsync(CancellationToken.None);
        await authorizer.Received(1).IsAuthorizedAsync(
            Arg.Is<ClaimsPrincipal>(principal => principal!.HasClaim("exp", "9999999999")), Arg.Any<CancellationToken>());
        context.DidNotReceive().Abort();
    }

    [TestMethod]
    [DataRow("sub")]
    [DataRow("sid")]
    [DataRow("fullnet_scope")]
    [DataRow("fullnet_actor_scope")]
    [DataRow("fullnet_security_stamp")]
    public async Task Identity_changes_are_rejected_before_authoritative_lookup(string claim)
    {
        var authorizer = Substitute.For<IRealtimeConnectionAuthorizer>();
        authorizer.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>()).Returns(true);
        using var services = new ServiceCollection().AddSingleton(authorizer).BuildServiceProvider();
        using var leases = new RealtimeConnectionLeases(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
        var original = Principal();
        Assert.IsTrue(await leases.RegisterAsync(Context(original)));
        var changed = Principal();
        var identity = (ClaimsIdentity)changed.Identity!;
        identity.RemoveClaim(identity.FindFirst(claim)!);
        identity.AddClaim(new Claim(claim, Guid.NewGuid().ToString()));
        authorizer.ClearReceivedCalls();
        Assert.IsFalse(await leases.RefreshAsync("connection", original, changed, CancellationToken.None));
        await authorizer.DidNotReceive().IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public void Oidc_resource_token_requires_the_same_application_center_client_and_issuer()
    {
        var original = OidcPrincipal();
        Assert.IsTrue(RealtimeAuthenticationRefreshPolicy.HasSameIdentity(original, OidcPrincipal()));
        Assert.IsFalse(RealtimeAuthenticationRefreshPolicy.HasSameIdentity(original, Principal()));
        Assert.IsFalse(RealtimeAuthenticationRefreshPolicy.HasSameIdentity(Principal(), original));
        foreach (var type in new[] { "fn:application_session_id", "fn:center_session_id", "client_id", "iss" })
        {
            var candidate = OidcPrincipal();
            var identity = (ClaimsIdentity)candidate.Identity!;
            var originalClaim = identity.FindFirst(type)!;
            identity.AddClaim(originalClaim);
            Assert.IsFalse(RealtimeAuthenticationRefreshPolicy.HasSameIdentity(original, candidate), type + " duplicate");
            foreach (var claim in identity.FindAll(type).ToArray()) identity.RemoveClaim(claim);
            Assert.IsFalse(RealtimeAuthenticationRefreshPolicy.HasSameIdentity(original, candidate), type + " missing");
            identity.AddClaim(new Claim(type, Guid.NewGuid().ToString("D")));
            Assert.IsFalse(RealtimeAuthenticationRefreshPolicy.HasSameIdentity(original, candidate), type + " changed");
        }
    }

    private static ClaimsPrincipal OidcPrincipal()
    {
        var principal = Principal();
        var identity = (ClaimsIdentity)principal.Identity!;
        identity.RemoveClaim(identity.FindFirst("sid")!);
        identity.AddClaims([
            new Claim("fn:application_session_id", "01912345-6789-7abc-8def-0123456789ad"),
            new Claim("fn:center_session_id", "01912345-6789-7abc-8def-0123456789ae"),
            new Claim("client_id", "fullnet-admin-bff"),
            new Claim("iss", "https://identity.test/identity")]);
        return principal;
    }

    internal static ClaimsPrincipal Principal() => new(new ClaimsIdentity([
        new Claim("sub", "01912345-6789-7abc-8def-0123456789ab"),
        new Claim("sid", "01912345-6789-7abc-8def-0123456789ac"),
        new Claim("fullnet_scope", "host"), new Claim("fullnet_actor_scope", "host"),
        new Claim("fullnet_security_stamp", "fixture-stamp")], "fixture"));

    private static HubCallerContext Context(ClaimsPrincipal principal)
    {
        var context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("connection");
        context.User.Returns(principal);
        return context;
    }
}
