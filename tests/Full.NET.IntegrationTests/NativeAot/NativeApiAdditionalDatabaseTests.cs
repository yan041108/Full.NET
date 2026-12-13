using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Data;

namespace Full.NET.IntegrationTests.NativeAot;

/// <summary>在真实原生 API 进程上验证新库的非空标量、写入、租户切换及元数据读取。</summary>
[TestClass]
[DoNotParallelize]
public sealed class NativeApiAdditionalDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
#if FULLNET_TEST_ORACLE_NATIVE
    [DataRow(DatabaseProvider.Oracle)]
#endif
    public async Task Native_provider_executes_repeated_login_and_business_writes(DatabaseProvider provider)
    {
        var artifact = NativeApiArtifactLocator.RequireArtifact();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var token = timeout.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, token);
        await NativeApiDatabaseBootstrap.BootstrapAsync(provider, database.ConnectionString, token);
        await using var host = await NativeApiProcessHost.StartAsync(
            artifact, provider, database.ConnectionString, new Dictionary<string, string?>(),
            NativeAotTestTimeouts.ProcessStartup, token);
        using var client = host.CreateClient();
        await NativeApiE2EAssertions.VerifyProviderWritesAsync(client, host.LogFilePath, token);
        await host.StopGracefullyAsync(token);
        host.AssertNoFatalMarkersInLogs();
    }
}
