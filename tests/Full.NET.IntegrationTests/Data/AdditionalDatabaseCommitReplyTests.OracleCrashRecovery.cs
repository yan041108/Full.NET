using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Identity;
using Full.NET.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Data;

public sealed partial class AdditionalDatabaseCommitReplyTests
{
    /// <summary>旧实例强制退出后，以同一数据卷启动新实例，核对会话、回执和 Outbox 恢复。</summary>
    [TestMethod]
    [TestCategory("RequiresDocker")]
    public async Task Oracle_browser_session_and_receipts_survive_crash_restart_on_second_address()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        var token = deadline.Token;
        const DatabaseProvider provider = DatabaseProvider.Oracle;
        var image = Environment.GetEnvironmentVariable("FULLNET_TEST_ORACLE_FREE_IMAGE")
            ?? "gvenzl/oracle-free:23-slim-faststart";
        var password = "Fn" + Guid.NewGuid().ToString("N")[..24];
        await using var volume = new VolumeBuilder().Build();
        await volume.CreateAsync(token);

        IContainer CreateInstance(int port) => new ContainerBuilder(image)
            .WithVolumeMount(volume, "/opt/oracle/oradata")
            .WithPortBinding(port, 1521)
            .WithCreateParameterModifier(p => p.HostConfig!.PortBindings["1521/tcp"][0].HostIP = "127.0.0.1")
            .WithEnvironment("ORACLE_PASSWORD", password)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("DATABASE IS READY TO USE"))
            .Build();

        await using var original = CreateInstance(0);
        await original.StartAsync(token);
        var source = new OracleConnectionStringBuilder(await AdditionalDatabaseFixture.CreateOracleSchemaAsync(original, token))
            { Pooling = false };
        var sourcePort = original.GetMappedPublicPort(1521);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var recoveryPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        Assert.AreNotEqual(sourcePort, recoveryPort);
        var appConnection = new OracleConnectionStringBuilder(source.ConnectionString)
        {
            // 仅配置连接建立阶段的备用地址，应用请求仍由原 API 和原连接池执行。
            Pooling = true,
            DataSource = $"(DESCRIPTION=(CONNECT_TIMEOUT=3)(TRANSPORT_CONNECT_TIMEOUT=2)(RETRY_COUNT=0)"
                + $"(ADDRESS_LIST=(LOAD_BALANCE=OFF)(FAILOVER=ON)(ADDRESS=(PROTOCOL=TCP)(HOST=127.0.0.1)(PORT={sourcePort}))"
                + $"(ADDRESS=(PROTOCOL=TCP)(HOST=127.0.0.1)(PORT={recoveryPort})))(CONNECT_DATA=(SERVICE_NAME=FREEPDB1)))"
        }.ConnectionString;

        var transport = new IdentityBrowserTestTransport();
        using var api = new FullNetApiFactory(provider, appConnection, IdentityBrowserTestSupport.Settings(),
            configureTestServices: services => services.AddSingleton<IHttpMessageHandlerBuilderFilter>(transport));
        transport.Factory = api;
        await api.InitializeAsync(token, useSchemaTemplate: false);
        using var browser = IdentityBrowserTestSupport.Browser(api);
        await IdentityBrowserTestSupport.LoginBrowserAsync(browser);
        var identity = await browser.GetFromJsonAsync<JsonElement>("/api/v1/me", token);
        var exchanges = transport.TokenRequests;
        Assert.AreEqual(1, exchanges);
        await ExpectOracleHealthAsync(browser, HttpStatusCode.OK, token);

        await using var services = BuildServices(provider, appConnection);
        await using var scope = services.CreateAsyncScope();
        var state = await WriteBeforeRecoveryAsync(scope.ServiceProvider, token);
        var receipts = await ReadPackageReceiptsAsync(provider, source.ConnectionString, token);
        Assert.HasCount(2, receipts);
        var previous = await ReadOracleInstanceAsync(source.ConnectionString, token);
        await using var outbox = new OracleOutboxRecoveryProbe(browser, identity.GetProperty("id").GetGuid());

        // 持有未提交的版本，证明实例恢复同时保留已提交结果并撤销未完成工作。
        var abandoned = new OracleConnection(source.ConnectionString);
        var confirmedCrash = false;
        try
        {
            await abandoned.OpenAsync(token);
            var transaction = abandoned.BeginTransaction();
            using var update = abandoned.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = "UPDATE fn_tenancy_tenant_package SET Name='uncommitted' WHERE Code='receipt-recovery'";
            Assert.AreEqual(1, await update.ExecuteNonQueryAsync(token));
            await outbox.StartWithLockedEventAsync(abandoned, transaction, appConnection, source.ConnectionString, token);
            using var docker = TestcontainersSettings.OS.DockerEndpointAuthConfig.GetDockerClientBuilder().Build();
            await docker.Containers.KillContainerAsync(original.Id, new ContainerKillParameters { Signal = "SIGKILL" }, token);
            await docker.Containers.WaitContainerAsync(original.Id, token);
            var killed = (await docker.Containers.InspectContainerAsync(original.Id, token)).State;
            Assert.IsNotNull(killed);
            Assert.IsFalse(killed.Running);
            Assert.IsFalse(killed.OOMKilled);
            Assert.AreEqual(137L, killed.ExitCode);
            confirmedCrash = true;
        }
        finally
        {
            // 这里的旧连接已随实例退出。其释放错误不会改变 Oracle 的持久化结果。
            try { await abandoned.DisposeAsync(); }
            catch (OracleException) when (confirmedCrash) { }
        }

        await ExpectOracleHealthAsync(browser, HttpStatusCode.ServiceUnavailable, token);
        await outbox.AssertUnavailableAsync(token);
        using (var outage = await browser.GetAsync("/api/v1/me", token))
        {
            Assert.AreEqual(HttpStatusCode.ServiceUnavailable, outage.StatusCode);
            var problem = await outage.Content.ReadFromJsonAsync<JsonElement>(token);
            Assert.AreEqual(IdentityErrorCodes.BrowserSessionUnavailable, problem.GetProperty("code").GetString());
        }

        // 只有确认旧实例已退出后，才允许为同一数据卷启动新的数据库进程。
        await using var recovered = CreateInstance(recoveryPort);
        await recovered.StartAsync(token);
        Assert.AreNotEqual(original.Id, recovered.Id);
        var direct = new OracleConnectionStringBuilder(source.ConnectionString)
        {
            DataSource = $"127.0.0.1:{recoveryPort}/FREEPDB1"
        }.ConnectionString;
        var current = await ReadOracleInstanceAsync(direct, token);
        Assert.AreEqual(previous.DatabaseId, current.DatabaseId);
        Assert.AreNotEqual(previous.Server, current.Server);
        await ExpectOracleHealthAsync(browser, HttpStatusCode.OK, token);
        await outbox.AssertRecoveredAsync(direct, token);
        using (var resumed = await browser.GetAsync("/api/v1/identity/browser/session", token))
            Assert.AreEqual(HttpStatusCode.OK, resumed.StatusCode);
        var after = await browser.GetFromJsonAsync<JsonElement>("/api/v1/me", token);
        Assert.AreEqual(identity.GetProperty("id").GetGuid(), after.GetProperty("id").GetGuid());
        Assert.AreEqual(identity.GetProperty("sessionId").GetGuid(), after.GetProperty("sessionId").GetGuid());
        Assert.AreEqual(exchanges, transport.TokenRequests);
        await MigratePackageDatabaseAsync(provider, direct, true, token);
        await VerifyRecoveredPackageAsync(scope.ServiceProvider, provider, direct, state, receipts, token);
    }

    private static async Task ExpectOracleHealthAsync(HttpClient browser, HttpStatusCode readiness, CancellationToken token)
    {
        using var live = await browser.GetAsync("/health/live", token);
        Assert.AreEqual(HttpStatusCode.OK, live.StatusCode);
        using var ready = await browser.GetAsync("/health/ready", token);
        Assert.AreEqual(readiness, ready.StatusCode);
    }

    private static async Task<(long DatabaseId, string Server)> ReadOracleInstanceAsync(string connection, CancellationToken token)
    {
        await using var db = new OracleConnection(connection);
        await db.OpenAsync(token);
        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT DbId, SYS_CONTEXT('USERENV', 'SERVER_HOST'), Database_Role, Open_Mode FROM v$database
            """;
        await using var reader = await command.ExecuteReaderAsync(token);
        Assert.IsTrue(await reader.ReadAsync(token));
        Assert.AreEqual("PRIMARY", reader.GetString(2));
        Assert.AreEqual("READ WRITE", reader.GetString(3));
        return (reader.GetInt64(0), reader.GetString(1));
    }
}
