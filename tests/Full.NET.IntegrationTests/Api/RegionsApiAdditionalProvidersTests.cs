using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Data;
using Full.NET.IntegrationTests.Regions;

namespace Full.NET.IntegrationTests.Api;

/// <summary>用隔离 PostgreSQL 和 Oracle 实库复用同一套行政区域管理与导入验收。</summary>
[TestClass]
[DoNotParallelize]
public sealed class RegionsApiAdditionalProvidersTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Administrative_regions_lifecycle_with_additional_provider(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, deadline.Token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await RegionsAdministrativeRegionAssertions.VerifyAsync(factory, deadline.Token, useSchemaTemplate: false);
    }
}
