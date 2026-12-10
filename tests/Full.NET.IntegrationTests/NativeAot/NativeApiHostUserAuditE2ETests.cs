using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Data.SqlClient;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>由真实 Native Host.Api 执行敏感档案查看和登录解锁，检查两条审计记录均已落库。</summary>
[TestClass]
[DoNotParallelize]
public sealed class NativeApiHostUserAuditE2ETests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Native_host_user_actions_persist_typed_audit(DatabaseProvider provider)
    {
        var artifact = NativeApiArtifactLocator.RequireArtifact();
        var connectionString = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await NativeApiDatabaseBootstrap.BootstrapAsync(provider, connectionString);
        await using var host = await NativeApiProcessHost.StartAsync(artifact, provider, connectionString,
            new Dictionary<string, string?>(), NativeAotTestTimeouts.ProcessStartup);

        using var admin = host.CreateClient();
        var token = await NativeApiE2EAssertions.LoginAsync(admin, host.LogFilePath);
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var actor = await admin.GetFromJsonAsync<CurrentUserResponse>("/api/v1/me");
        Assert.IsNotNull(actor);

        var username = $"native-user-audit-{Guid.CreateVersion7():N}";
        const string phone = "13800000101";
        using var create = await admin.PostAsJsonAsync("/api/v1/identity/users", new
        {
            username,
            displayName = username,
            password = NativeApiE2EAssertions.AdminPassword,
            profile = new { fieldKeys = new[] { "phone_number" }, phoneNumber = phone },
        });
        await NativeApiE2EAssertions.AssertStatusAsync(create, HttpStatusCode.Created, "创建审计测试用户", nativeLogFilePath: host.LogFilePath);
        var target = await create.Content.ReadFromJsonAsync<HostUserResponse>();
        Assert.IsNotNull(target);
        var userPath = $"/api/v1/identity/users/{target.Id:D}";

        using var reveal = await admin.PostAsJsonAsync(userPath + "/reveal-profile-fields",
            new RevealHostUserProfileFieldsRequest(["phone_number"]));
        await NativeApiE2EAssertions.AssertStatusAsync(reveal, HttpStatusCode.OK, "查看测试用户手机号", nativeLogFilePath: host.LogFilePath);
        var revealed = await reveal.Content.ReadFromJsonAsync<RevealHostUserProfileFieldsResponse>();
        Assert.AreEqual(phone, revealed?.Values["phone_number"]);

        using var browser = host.CreateClient();
        browser.DefaultRequestHeaders.Add("Origin", "http://localhost");
        using var failedLogin = await browser.PostAsJsonAsync("/api/v1/auth/login",
            new LoginRequest(username, "Deliberately-incorrect-fixture-password!"));
        await NativeApiE2EAssertions.AssertStatusAsync(failedLogin, HttpStatusCode.Unauthorized, "建立一次登录失败状态", nativeLogFilePath: host.LogFilePath);

        using var unlock = await admin.PostAsync(userPath + "/unlock-login", content: null);
        await NativeApiE2EAssertions.AssertStatusAsync(unlock, HttpStatusCode.OK, "清除登录失败状态", nativeLogFilePath: host.LogFilePath);
        Assert.IsTrue((await unlock.Content.ReadFromJsonAsync<HostUserResponse>())?.IsActive == true);
        using var repeated = await admin.PostAsync(userPath + "/unlock-login", content: null);
        await NativeApiE2EAssertions.AssertStatusAsync(repeated, HttpStatusCode.UnprocessableEntity, "拒绝无锁定状态的重复解锁", nativeLogFilePath: host.LogFilePath);
        var problem = await repeated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.AreEqual(IdentityErrorCodes.LoginNotLocked, problem.GetProperty("code").GetString());

        await using DbConnection connection = provider == DatabaseProvider.SqlServer
            ? new SqlConnection(connectionString)
            : ReviewFixMigrationRecoverySupport.MySqlConnection(connectionString);
        foreach (var (eventType, resultCode) in new[]
        {
            ("host_user.profile_sensitive_field_revealed", $"target:{target.Id:D};fields:phone_number"),
            ("host_user.login_lockout_unlocked", $"target:{target.Id:D}"),
        })
        {
            var count = await connection.ExecuteScalarAsync<int>(
                """
                SELECT COUNT(*) FROM fn_identity_auth_audit
                WHERE UserId = @Actor AND ActorUserId = @Actor AND EventType = @EventType AND ResultCode = @ResultCode
                """, new { Actor = actor.Id, EventType = eventType, ResultCode = resultCode });
            Assert.AreEqual(1, count, eventType);
        }

        var openApi = await admin.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        using var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(artifact.RepositoryRoot,
            "contracts", "openapi", "fullnet-client-v1.openapi.json")));
        foreach (var operation in new[] { "reveal-profile-fields", "unlock-login" })
        {
            var route = $"/api/v1/identity/users/{{userId}}/{operation}";
            CollectionAssert.AreEquivalent(ResponseStatuses(snapshot.RootElement, route), ResponseStatuses(openApi, route), route);
        }
        await host.StopGracefullyAsync();
        host.AssertNoFatalMarkersInLogs();
    }

    private static string[] ResponseStatuses(JsonElement document, string route) => document.GetProperty("paths")
        .GetProperty(route).GetProperty("post").GetProperty("responses").EnumerateObject()
        .Select(status => status.Name).ToArray();
}
