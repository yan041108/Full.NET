using System.Net;
using Full.NET.Abstractions.Results;
using Full.NET.Hosting.Api;
using Full.NET.Hosting.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Full.NET.UnitTests.Hosting;

/// <summary>API 接入上限与在途并发过载保护。</summary>
[TestClass]
public sealed class ApiServerLimitsAndInFlightRateLimitTests
{
    [TestMethod]
    public void Kestrel_limits_cover_the_2000_in_flight_design_target()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFullNetApiServerLimits();
        using var app = builder.Build();

        var kestrel = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;
        Assert.AreEqual(
            FullNetApiServerLimitsExtensions.MaxConcurrentConnections,
            kestrel.Limits.MaxConcurrentConnections);
        Assert.AreEqual(
            FullNetApiServerLimitsExtensions.MaxConcurrentUpgradedConnections,
            kestrel.Limits.MaxConcurrentUpgradedConnections);
        var transport = app.Services.GetRequiredService<IOptions<SocketTransportOptions>>().Value;
        Assert.AreEqual(FullNetApiServerLimitsExtensions.ListenBacklog, transport.Backlog);
        Assert.IsGreaterThanOrEqualTo(
            FullNetApiServerLimitsExtensions.DesignTargetInFlight,
            transport.Backlog);
    }

    [TestMethod]
    public void Configured_connection_limit_only_changes_the_kestrel_socket_budget()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["ApiServerLimits:MaxConcurrentConnections"] = "6144";
        builder.AddFullNetApiServerLimits();
        using var app = builder.Build();

        var limits = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits;
        Assert.AreEqual(6144L, limits.MaxConcurrentConnections);
        Assert.AreEqual(FullNetApiServerLimitsExtensions.MaxConcurrentUpgradedConnections,
            limits.MaxConcurrentUpgradedConnections);
        Assert.AreEqual(FullNetApiServerLimitsExtensions.ListenBacklog,
            app.Services.GetRequiredService<IOptions<SocketTransportOptions>>().Value.Backlog);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("")]
    [DataRow("invalid")]
    [DataRow("2147483648")]
    public void Invalid_configured_connection_limit_fails_during_host_configuration(string limit)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["ApiServerLimits:MaxConcurrentConnections"] = limit;

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.AddFullNetApiServerLimits());
    }

    [TestMethod]
    public void Rate_limiting_options_default_in_flight_limit_matches_design_target()
    {
        var options = new RateLimitingOptions();
        Assert.AreEqual(2000, options.MaxConcurrentInFlightRequests);
        Assert.AreEqual(1200, options.GlobalApiPermitLimitPerMinute);
    }

    [TestMethod]
    public void Rate_limiting_validator_rejects_negative_in_flight_limit()
    {
        var validator = new RateLimitingOptionsValidator();
        var failed = validator.Validate(
            Options.DefaultName,
            new RateLimitingOptions { MaxConcurrentInFlightRequests = -1 });
        Assert.IsTrue(failed.Failed);

        var accepted = validator.Validate(
            Options.DefaultName,
            new RateLimitingOptions { MaxConcurrentInFlightRequests = 0 });
        Assert.IsTrue(accepted.Succeeded);
    }

    [TestMethod]
    public async Task In_flight_limit_rejects_excess_requests_and_keeps_health_reachable()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApiServerLimits:MaxConcurrentConnections"] = "6144",
            ["RateLimiting:EnableGlobalApiLimit"] = "false",
            ["RateLimiting:MaxConcurrentInFlightRequests"] = "1",
        });
        builder.AddFullNetApiServerLimits();
        builder.Services.AddSingleton<IApiResultMapper, RejectedRequestMapper>();
        builder.Services.AddFullNetRateLimiter(builder.Configuration);
        builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
        await using var app = builder.Build();
        app.UseRateLimiter();
        app.MapGet("/hold", async () =>
        {
            entered.TrySetResult();
            await hold.Task.ConfigureAwait(false);
            return Microsoft.AspNetCore.Http.Results.Ok();
        });
        app.MapGet("/health/live", () => Microsoft.AspNetCore.Http.Results.Ok());
        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var first = client.GetAsync("/hold");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        using var rejected = await client.GetAsync("/hold");
        Assert.AreEqual(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        using var health = await client.GetAsync("/health/live");
        Assert.AreEqual(HttpStatusCode.OK, health.StatusCode);

        hold.TrySetResult();
        using var completed = await first;
        Assert.AreEqual(HttpStatusCode.OK, completed.StatusCode);
    }

    /// <summary>把限流拒绝映射为 429，避免测试依赖完整本地化管道。</summary>
    private sealed class RejectedRequestMapper : IApiResultMapper
    {
        public IResult Map<T>(Result<T> result, HttpContext httpContext) =>
            Microsoft.AspNetCore.Http.Results.StatusCode(StatusCodes.Status429TooManyRequests);

        public IResult MapException(Exception exception, HttpContext httpContext) =>
            Microsoft.AspNetCore.Http.Results.StatusCode(StatusCodes.Status500InternalServerError);
    }
}
