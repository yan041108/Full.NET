using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;

namespace Full.NET.IntegrationTests.Settings;

/// <summary>租户字典分页扩大为长整型偏移后，复核参考 SQL 的转换与租户写入权限。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseSettingsTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Tenant_dictionary_management_preserves_scope_and_version(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, timeout.Token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await factory.InitializeAsync(timeout.Token, useSchemaTemplate: false);
        await SettingsTenantDictTypeManagementAssertions.VerifyAsync(factory, timeout.Token);
    }
}
