using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Ai;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Platform;

namespace Full.NET.IntegrationTests.Data;

/// <summary>在隔离库中验证唯一键冲突后返回稳定业务结果，避免在已失败的事务内继续读取。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseConflictTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Release_notes_preserve_version_and_read_idempotency(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, deadline.Token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await factory.InitializeAsync(deadline.Token, useSchemaTemplate: false);
        await PlatformReleaseNoteAssertions.VerifyAsync(factory, deadline.Token);
    }

    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Agent_run_creation_and_lease_fencing_are_idempotent(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, deadline.Token);
        await using var factory = new FullNetApiFactory(provider, database.ConnectionString);
        await factory.InitializeAsync(deadline.Token, useSchemaTemplate: false);
        await AiAgentRunLeasePersistenceAssertions.VerifyAsync(factory);
    }
}
