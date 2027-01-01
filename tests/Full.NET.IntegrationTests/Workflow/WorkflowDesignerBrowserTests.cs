using System.Diagnostics;
using Dapper;
using Full.NET.Modules.Workflow.Execution;
using Microsoft.Data.SqlClient;
using System.Net;
using Full.NET.Modules.Notifications.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Execution.Connectors;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net.Sockets;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.Modules.Workflow.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;

namespace Full.NET.IntegrationTests.Workflow;

/// <summary>使用真实登录、作用域目录与临时 SQL Server 验证设计器。跨租户协作由独立双租户用例验证。</summary>
[TestClass]
public sealed class WorkflowDesignerBrowserTests
{
    [TestMethod, TestCategory("BrowserUi")]
    public Task Author_and_publish_host_nodes_in_real_browser() => RunDesignerAsync("@host-nodes");

    /// <summary>独立验证子流程引用检查、固定版本选择及发起确认，不依赖其他节点用例的执行顺序。</summary>
    [TestMethod, TestCategory("BrowserUi")]
    public Task Validate_subprocess_references_in_real_browser() => RunDesignerAsync("@subprocess-references");

    /// <summary>同一浏览器从空白集合策略配置到真实办理，另从数据库独立核对身份、单项输入及最终回填。</summary>
    [TestMethod, TestCategory("BrowserUi")]
    public Task Execute_multi_instance_subprocess_in_real_browser() => RunDesignerAsync("@subprocess-multi");

    private static async Task RunDesignerAsync(string scenario)
    {
        static WorkflowFormSchema Shape(string field) => new(1, 1, [new("main", [
            new(field, "text", true, new Dictionary<string, JsonElement>())])]);
        var reviewer = Guid.CreateVersion7();
        var personnel = new WorkflowFormSchema(1, 1, [new("main", [new("recipient", "select", true,
            new Dictionary<string, JsonElement> { ["options"] = JsonSerializer.SerializeToElement(new[] { reviewer.ToString("D") }) })])]);
        var connectors = new WorkflowConnectorCatalog([
            new("browser.check", 1, new Uri("https://connector.example.org/check"), new HashSet<string> { "host" },
                Shape("subject"), Shape("result"), true, 10, 3, null),
            new("browser.decide", 1, new Uri("https://connector.example.org/decision"), new HashSet<string> { "host" },
                Shape("subject"), new(1, 1, [new("main", [
                    new("data.allowed", "switch", true, new Dictionary<string, JsonElement>())])]), true, 10, 3, null),
            new("browser.wire", 1, new Uri("https://connector.example.org/wire"), new HashSet<string> { "host" },
                Shape("header.X-Workflow-Label"), new(1, 1, [new("main", [
                    new("data.result", "text", true, new Dictionary<string, JsonElement>()),
                    new("meta.code", "integer", true, new Dictionary<string, JsonElement>())])]), true, 10, 3, null),
            new("browser.directory", 1, new Uri("https://connector.example.org/directory"), new HashSet<string> { "host" },
                Shape("subject"), personnel, true, 10, 3, null),
            new("browser.retired", 1, new Uri("https://connector.example.org/retired"), new HashSet<string> { "host" },
                Shape("subject"), Shape("result"), false, 10, 1, null, false)
        ]);
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
        var origin = $"http://localhost:{port}";
        var connection = await SharedDatabaseFixture.CreateSqlServerDatabaseAsync();
        using var factory = new FullNetApiFactory(DatabaseProvider.SqlServer, connection,
            new Dictionary<string, string?> { ["Identity:AllowedOrigins:0"] = origin, ["Identity:AllowedOrigins:1"] = "http://localhost", ["Tenancy:HostDomains:1"] = "127.0.0.1", ["Identity:RequireSecureCookies"] = "false" },
            configureTestServices: services => services.Replace(ServiceDescriptor.Singleton(connectors)));
        factory.UseKestrel(options => options.Listen(IPAddress.Loopback, 0)); await factory.InitializeAsync(useSchemaTemplate: false);
        var name = "design.browser." + Guid.CreateVersion7().ToString("N");
        var identity = await factory.CreateHostIdentityAsync(name, WorkflowPermissions.All.Concat(["identity.navigation.read", "platform.dashboard.read", NotificationPlatformPermissions.ProducerScenesRead]).ToArray(), password: FullNetApiFactory.TestPassword);
        var users = new List<Guid> { identity.UserId };
        for (var index = 1; index < 4; index++)
            users.Add((await factory.CreateHostIdentityAsync($"reviewer.{Guid.CreateVersion7():N}", [WorkflowPermissions.TodosRead, WorkflowPermissions.TodosApprove], identityId: index == 1 ? reviewer : null)).UserId);
        var temporary = Directory.CreateTempSubdirectory("fullnet-workflow-designer-ui-").FullName; var passed = false; Process? process = null;
        try
        {
            var repository = FullNetApiFactory.FindRepositoryRoot();
            var start = new ProcessStartInfo("node") { WorkingDirectory = Path.Combine(repository, "tests", "e2e", "admin-real-stack"), UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var argument in new[] { Path.Combine(start.WorkingDirectory, "node_modules", "@playwright", "test", "cli.js"), "test", "workflow-designer-nodes.spec.mjs", "--project", "vue-admin", "--workers", "1", "--output", Path.Combine(temporary, "browser") }) start.ArgumentList.Add(argument);
            start.ArgumentList.Add("--grep");
            start.ArgumentList.Add(scenario);
            foreach (var key in new[] { "BOOTSTRAP", "VIEWER_PROVISION", "OIDC_FIXTURES" }) start.Environment["FULLNET_E2E_SKIP_" + key] = "1";
            start.Environment["FULLNET_E2E_API_URL"] = factory.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            start.Environment["FULLNET_E2E_ADMIN_ORIGIN"] = origin; start.Environment["FULLNET_E2E_PASSWORD"] = FullNetApiFactory.TestPassword;
            start.Environment["FULLNET_E2E_DESIGNER_USERNAME"] = name;
            start.Environment["FULLNET_E2E_DESIGNER_DIRECTORY"] = temporary;
            start.Environment["FULLNET_E2E_DESIGNER_USERS"] = string.Join(",", users);
            start.Environment["FULLNET_E2E_L3_JSON_REPORT"] = Path.Combine(temporary, "browser.json");
            process = Process.Start(start)!; var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            var exited = process.WaitForExitAsync(timeout.Token);
            var marker = Path.Combine(temporary, "multi-instance.txt");
            // 测试宿主只运行 API，浏览器提交后用真实后台处理器推进事务，避免在测试中写入模拟完成状态。
            while (scenario == "@subprocess-multi" && !exited.IsCompleted)
            {
                if (File.Exists(marker))
                {
                    await using var scope = factory.Services.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<WorkflowSubprocessProcessor>().ProcessPendingAsync(timeout.Token);
                    await scope.ServiceProvider.GetRequiredService<WorkflowActivityWorkProcessor>().ProcessPendingAsync(timeout.Token);
                }
                await Task.WhenAny(exited, Task.Delay(250, timeout.Token));
            }
            await exited;
            Assert.AreEqual(0, process.ExitCode, await output + Environment.NewLine + await errors + Environment.NewLine + temporary);
            using var report = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(temporary, "browser.json"))); var stats = report.RootElement.GetProperty("stats");
            Assert.AreEqual(1, stats.GetProperty("expected").GetInt32()); Assert.AreEqual(0, stats.GetProperty("unexpected").GetInt32()); Assert.AreEqual(0, stats.GetProperty("skipped").GetInt32());
            using var result = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(temporary, "result.json")));
            var actual = result.RootElement.EnumerateArray().Select(item => item.GetString()!).ToArray();
            string[] expected = scenario != "@host-nodes" ? ["process.subprocess"] : WorkflowNodeTypeCatalog.Current.NodeTypes
                .Where(node => node.Designable && node.Publishable && node.NodeTypeKey != "process.collaboration")
                .Select(node => node.NodeTypeKey).ToArray();
            CollectionAssert.AreEquivalent(expected, actual);
            if (scenario == "@subprocess-multi")
            {
                var root = Guid.Parse(await File.ReadAllTextAsync(marker));
                await using var db = new SqlConnection(connection);
                var items = (await db.QueryAsync<(Guid Starter, string Input, string Status)>("""
                    SELECT child.StartedById, item.InputJson, item.StatusKey
                    FROM fn_workflow_subprocess_item item JOIN fn_workflow_instance child ON child.Id = item.ChildInstanceId
                    WHERE item.InstanceId = @root ORDER BY item.SequenceNo
                    """, new { root })).ToArray();
                var starters = new[] { users[2], users[1] };
                CollectionAssert.AreEqual(starters, items.Select(item => item.Starter).ToArray());
                Assert.IsTrue(items.All(item => item.Status == "succeeded"));
                CollectionAssert.AreEqual(new[] { "blue", "green" }, items.Select(item =>
                    JsonSerializer.Deserialize<JsonElement>(item.Input).GetProperty("subject").GetString()).ToArray());
                var json = await db.QuerySingleAsync<string>("SELECT SubmissionJson FROM fn_workflow_form_submission WHERE InstanceId = @root", new { root });
                var resultValues = JsonSerializer.Deserialize<JsonElement>(json);
                Assert.IsTrue(resultValues.GetProperty("accepted").GetBoolean());
                Assert.AreEqual(12, resultValues.GetProperty("total").GetInt32());
                CollectionAssert.AreEqual(starters, resultValues.GetProperty("actors").EnumerateArray().Select(item => item.GetGuid()).ToArray());
            }
            passed = true;
        }
        finally
        {
            if (process is { HasExited: false }) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            process?.Dispose(); if (passed) Directory.Delete(temporary, recursive: true); else Console.WriteLine("流程设计器浏览器证据：" + temporary);
        }
    }
}
