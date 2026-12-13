using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.NativeAot;
using Full.NET.IntegrationTests.Tenancy;

namespace Full.NET.IntegrationTests.Data;

/// <summary>用同一套业务断言验证托管 API，隔离 SQL 方言错误与原生裁剪错误。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseHttpWriteTests
{
    /// <summary>用已分配套餐验证列表、按 ID 回读和停用保护，计数必须能映射到 long。</summary>
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Host_tenant_package_management_returns_standard_contract(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, timeout.Token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await factory.InitializeAsync(timeout.Token, useSchemaTemplate: false);
        await TenancyHostTenantPackageManagementAssertions.VerifyAsync(factory, timeout.Token);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Managed_provider_executes_repeated_login_and_business_writes(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var token = timeout.Token;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, token);
        // 统一由 Migrator 播种 Development，确保两种宿主使用相同的 local 租户及权限。
        await NativeApiMigratorRunner.MigrateAsync(provider, database.ConnectionString, token);
        var archive = Directory.CreateTempSubdirectory("fullnet-provider-archive-");
        try
        {
            await using var factory = new FullNetApiFactory(provider, database.ConnectionString,
                new Dictionary<string, string?> { ["CodeGeneration:Artifacts:RootDirectory"] = archive.FullName });
            using var client = factory.CreateClientForHost("localhost");
            await NativeApiE2EAssertions.VerifyProviderWritesAsync(client, null, token);
        }
        finally
        {
            archive.Delete(true);
        }
    }
}
