using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Ai;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Identity;

namespace Full.NET.IntegrationTests.Data;

/// <summary>复用业务断言，在每种新库的独立数据库或 Schema 中执行真实 HTTP 和持久化操作。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseBusinessScenarioTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Knowledge_file_versions_preserve_source_permissions_and_recover(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, deadline.Token);
        using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await AiKnowledgeFileVersionsApiAssertions.VerifyAsync(factory);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Authentication_events_paginate_and_export_with_required_audit(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, deadline.Token);
        using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await AuthenticationEventAssertions.VerifyAsync(factory, deadline.Token);
    }
}
