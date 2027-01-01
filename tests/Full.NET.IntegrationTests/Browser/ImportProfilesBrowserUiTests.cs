using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.EnterpriseRequest;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Full.NET.IntegrationTests.Browser;

/// <summary>浏览器用真实接口保存、恢复映射并创建可执行任务，不模拟配置或工作簿响应。</summary>
[TestClass]
[TestCategory("BrowserUi")]
public sealed class ImportProfilesBrowserUiTests
{
    [TestMethod]
    public async Task Personal_mapping_is_saved_restored_and_frozen_in_a_real_import_task()
    {
        var repository = FullNetApiFactory.FindRepositoryRoot(); using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop(); var origin = $"http://localhost:{port}";
        var evidence = Environment.GetEnvironmentVariable("FULLNET_IMPORT_PROFILES_UI_EVIDENCE");
        var temporary = evidence ?? Directory.CreateTempSubdirectory("fullnet-import-profiles-ui-").FullName; Directory.CreateDirectory(temporary);
        var (provider, connection) = await ImportBrowserDatabase.CreateAsync();
        using var factory = new FullNetApiFactory(provider, connection,
            new Dictionary<string, string?> { ["Identity:AllowedOrigins:0"] = origin, ["Identity:AllowedOrigins:1"] = "http://localhost",
                ["Identity:RequireSecureCookies"] = "false", ["Tenancy:HostDomains:1"] = "127.0.0.1", ["FullNet:ImportExport:RunSynchronously"] = "true" });
        factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0)); Process? process = null; var passed = false;
        try
        {
            await factory.InitializeAsync(); var address = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(address) }; client.DefaultRequestHeaders.Host = "localhost";
            client.DefaultRequestHeaders.Authorization = new("Bearer", await EnterpriseRequestAssertions.LoginAndEnterAcmeTenantAsync(client, default));
            var template = await client.GetByteArrayAsync("/api/v1/import-export/schemas/organization.tenant_positions/worksheets/positions/template");
            var code = "browser-" + Guid.CreateVersion7().ToString("N")[..12];
            await File.WriteAllBytesAsync(Path.Combine(temporary, "mapped.xlsx"), ImportProfilesApiTests.Workbook(template,
                [["名称", "ignored", "级别", "编号", "单位", "顺序"], ["浏览器映射职位", "extra", "", code, "", "23"]]));
            var start = new ProcessStartInfo("node") { WorkingDirectory = Path.Combine(repository, "tests/e2e/admin-real-stack"), UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var argument in new[] { Path.Combine(repository, "tests/e2e/admin-real-stack/node_modules/@playwright/test/cli.js"), "test", "import-profiles.spec.mjs",
                "--project", "vue-admin", "--workers", "1", "--output", Path.Combine(temporary, "browser") }) start.ArgumentList.Add(argument);
            foreach (var key in new[] { "FULLNET_E2E_SKIP_BOOTSTRAP", "FULLNET_E2E_SKIP_VIEWER_PROVISION", "FULLNET_E2E_SKIP_OIDC_FIXTURES" }) start.Environment[key] = "1";
            start.Environment["FULLNET_E2E_API_URL"] = address; start.Environment["FULLNET_E2E_ADMIN_ORIGIN"] = origin;
            start.Environment["FULLNET_E2E_PASSWORD"] = FullNetApiFactory.TestPassword; start.Environment["FULLNET_IMPORT_PROFILES_UI_EVIDENCE"] = temporary;
            start.Environment["FULLNET_E2E_L3_JSON_REPORT"] = Path.Combine(temporary, "browser.json");
            process = Process.Start(start)!; var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5)); await process.WaitForExitAsync(timeout.Token);
            Assert.AreEqual(0, process.ExitCode, await output + Environment.NewLine + await errors + Environment.NewLine + temporary);
            using var report = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(temporary, "browser.json"))); var stats = report.RootElement.GetProperty("stats");
            Assert.AreEqual(1, stats.GetProperty("expected").GetInt32()); foreach (var key in new[] { "unexpected", "skipped", "flaky" }) Assert.AreEqual(0, stats.GetProperty(key).GetInt32()); passed = true;
        }
        finally
        {
            if (process is { HasExited: false }) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); } process?.Dispose();
            if (passed && evidence is null) Directory.Delete(temporary, recursive: true); else Console.WriteLine("导入配置浏览器证据：" + temporary);
        }
    }
}

internal static class ImportBrowserDatabase
{
    // 由两个真实栈作业选择数据库，本地独立执行沿用 SQL Server。
    internal static async Task<(DatabaseProvider Provider, string Connection)> CreateAsync() =>
        Environment.GetEnvironmentVariable("FULLNET_E2E_DATABASE_PROVIDER") switch
        {
            null or "SqlServer" => (DatabaseProvider.SqlServer, await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()),
            "MySql" => (DatabaseProvider.MySql, await SharedDatabaseFixture.CreateMySqlDatabaseAsync()),
            var provider => throw new InvalidOperationException($"不支持导入浏览器验收提供程序 {provider}。")
        };
}
