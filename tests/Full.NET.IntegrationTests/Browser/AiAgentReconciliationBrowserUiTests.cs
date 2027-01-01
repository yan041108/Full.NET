using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Ai;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Ai.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Browser;

/// <summary>以真实宿主、Vue 和双库核对提交已生效但浏览器未收到响应时的重试。</summary>
[TestClass]
[TestCategory("BrowserUi")]
public sealed class AiAgentReconciliationBrowserUiTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Browser_retries_the_same_committed_reconciliation_after_response_loss(DatabaseProvider provider)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var origin = $"http://localhost:{port}";
        var connection = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var settings = AiAgentRuntimeTestSettings.ForIntegrationTests();
        settings["Identity:AllowedOrigins:0"] = origin;
        settings["Identity:AllowedOrigins:1"] = "http://localhost";
        settings["Identity:RequireSecureCookies"] = "false";
        settings["Tenancy:HostDomains:1"] = "127.0.0.1";
        using var factory = new FullNetApiFactory(provider, connection, settings);
        factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await factory.InitializeAsync();
        await AiAgentRunApiAssertions.SeedFreshWorkerHeartbeatAsync(factory);

        var owner = await factory.CreateHostIdentityAsync($"reconcile-browser-{Guid.CreateVersion7():N}",
            ["identity.navigation.read", "platform.dashboard.read", AiModelPermissions.Create, AiModelPermissions.Read,
                AiAgentRunPermissions.Create, AiAgentRunPermissions.Read, AiAgentRunPermissions.Reconcile],
            password: FullNetApiFactory.TestPassword);
        var address = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(address) };
        http.DefaultRequestHeaders.Host = "localhost";
        http.DefaultRequestHeaders.Authorization = new("Bearer", owner.AccessToken);
        using var created = await http.PostAsJsonAsync("/api/v1/ai/model-configs", new CreateAiModelConfigRequest(
            null, "浏览器对账夹具", "ollama", "https://provider.test", "metadata-only", null, null, false, true));
        Assert.AreEqual(HttpStatusCode.Created, created.StatusCode);
        var model = await created.Content.ReadFromJsonAsync<AiModelConfigResponse>();
        Assert.IsNotNull(model);
        await using DbConnection db = provider == DatabaseProvider.SqlServer
            ? new SqlConnection(connection)
            : new MySqlConnection(MySqlConnectionStringPolicy.Create(connection, MySqlGuidStorageMode.Binary16, allowUserVariables: false));
        var runId = await AiAgentReconciliationAssertions.PreparePendingRunAsync(http, db, model.Id);
        var before = await db.QuerySingleAsync<long>("SELECT Version FROM fn_ai_agent_run WHERE Id=@runId", new { runId });

        await VerifyBrowserAsync(provider, address, origin, owner.Username, runId);

        var run = await db.QuerySingleAsync<(long Version, string StatusKey)>(
            "SELECT Version, StatusKey FROM fn_ai_agent_run WHERE Id=@runId", new { runId });
        Assert.AreEqual((before + 1, "failed"), run);
        var ledger = await db.QuerySingleAsync<(string UsageStatus, string QuotaMonthKey, long ChargedTokens)>(
            "SELECT UsageStatus, QuotaMonthKey, ChargedTokens FROM fn_ai_operation_budget WHERE Id=@runId AND RunId=@runId", new { runId });
        Assert.AreEqual(("known", "2000-01", 12L), ledger);
        var terminalEvents = await db.QueryAsync<string>("""
            SELECT EventType FROM fn_ai_agent_event
            WHERE RunId=@runId AND EventType IN ('run.reconciled', 'run.failed') ORDER BY Sequence
            """, new { runId });
        CollectionAssert.AreEqual(new[] { "run.reconciled", "run.failed" }, terminalEvents.ToArray());
    }

    private static async Task VerifyBrowserAsync(DatabaseProvider provider, string address, string origin, string username, Guid runId)
    {
        var evidenceRoot = Environment.GetEnvironmentVariable("FULLNET_E2E_RECONCILIATION_EVIDENCE_ROOT");
        var output = evidenceRoot is null ? Directory.CreateTempSubdirectory("fullnet-reconciliation-ui-").FullName
            : Directory.CreateDirectory(Path.Combine(evidenceRoot, provider.ToString())).FullName;
        var playwrightDirectory = Path.Combine(FullNetApiFactory.FindRepositoryRoot(), "tests", "e2e", "admin-real-stack");
        var reportPath = Path.Combine(output, "browser.json");
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = playwrightDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { Path.Combine(playwrightDirectory, "node_modules", "@playwright", "test", "cli.js"),
            "test", "ai-agent-reconciliation-replay.spec.mjs", "--project", "vue-admin", "--output", Path.Combine(output, "browser") })
            start.ArgumentList.Add(argument);
        foreach (var key in new[] { "BOOTSTRAP", "VIEWER_PROVISION", "OIDC_FIXTURES" }) start.Environment["FULLNET_E2E_SKIP_" + key] = "1";
        start.Environment["FULLNET_E2E_API_URL"] = address;
        start.Environment["FULLNET_E2E_ADMIN_ORIGIN"] = origin;
        start.Environment["FULLNET_E2E_PASSWORD"] = FullNetApiFactory.TestPassword;
        start.Environment["FULLNET_E2E_RECONCILIATION_USERNAME"] = username;
        start.Environment["FULLNET_E2E_RECONCILIATION_RUN_ID"] = runId.ToString("D");
        start.Environment["FULLNET_E2E_L3_JSON_REPORT"] = reportPath;

        using var process = Process.Start(start) ?? throw new InvalidOperationException("未能启动对账浏览器用例。");
        var passed = false;
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            await process.WaitForExitAsync(timeout.Token);
            Assert.AreEqual(0, process.ExitCode, await stdout + Environment.NewLine + await stderr + Environment.NewLine + output);
            using var report = JsonDocument.Parse(await File.ReadAllTextAsync(reportPath, timeout.Token));
            var stats = report.RootElement.GetProperty("stats");
            Assert.AreEqual(1, stats.GetProperty("expected").GetInt32());
            foreach (var name in new[] { "unexpected", "skipped", "flaky" }) Assert.AreEqual(0, stats.GetProperty(name).GetInt32());
            passed = true;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
            if (passed && evidenceRoot is null) Directory.Delete(output, recursive: true);
            else Console.WriteLine("对账浏览器证据：" + output);
        }
    }
}
