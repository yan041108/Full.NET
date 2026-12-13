using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Full.NET.IntegrationTests.Data;

/// <summary>使用各库的原生工具恢复完整应用结构和数据，再以真实迁移器核对恢复状态。</summary>
[TestClass]
[DoNotParallelize]
public sealed class AdditionalDatabaseBackupRestoreTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Backup_restores_payload_and_migration_journal_in_an_empty_target(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(6));
        var ct = timeout.Token;
        var postgres = provider == DatabaseProvider.PostgreSql;
        await using var source = postgres
            ? await AdditionalDatabaseFixture.StartPostgreSqlAsync(ct)
            : await AdditionalDatabaseFixture.StartAsync(provider, ct);
        var sourceOptions = new DatabaseOptions { Provider = provider, ConnectionString = source.ConnectionString };
        Assert.IsGreaterThan(0, (await Migrator(sourceOptions).MigrateAsync(ct)).ExecutedScriptCount);

        await using var original = RelationalProvider.Create(provider, source.ConnectionString);
        await original.OpenAsync(ct);
        var row = new
        {
            Id = Guid.CreateVersion7(),
            Tenant = Guid.CreateVersion7(),
            Payload = new byte[] { 0, 1, 2, 128, 255 },
            Created = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc)
        };
        const string originalType = "恢复验证.待投递";
        await original.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_outbox_message (Id, TenantId, MessageType, SchemaVersion, ContentType, Payload, OccurredAtUtc)
            VALUES (@Id, @Tenant, @Kind, 1, 'application/octet-stream', @Payload, @Created)
            """, new { row.Id, row.Tenant, row.Payload, row.Created, Kind = originalType }, cancellationToken: ct));
        var sourceJournal = await ReadJournalAsync(original, ct);

        var restoredConnection = await DatabaseRecoveryBackup.RestoreAsync(provider, source, () => Task.CompletedTask, ct);
        await using var restored = RelationalProvider.Create(provider, restoredConnection);
        await restored.OpenAsync(ct);
        CollectionAssert.AreEqual(sourceJournal, await ReadJournalAsync(restored, ct));
        Assert.AreEqual(0, (await Migrator(new DatabaseOptions
            { Provider = provider, ConnectionString = restoredConnection }).MigrateAsync(ct)).ExecutedScriptCount);

        const string where = " WHERE Id=@Id AND TenantId=@Tenant";
        var bytes = await restored.QuerySingleAsync<byte[]>(new CommandDefinition(
            "SELECT Payload FROM fn_outbox_message" + where, row, cancellationToken: ct));
        CollectionAssert.AreEqual(row.Payload, bytes);
        Assert.AreEqual(originalType, await restored.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT MessageType FROM fn_outbox_message" + where, row, cancellationToken: ct)));
        Assert.AreEqual(row.Created, await restored.QuerySingleAsync<DateTime>(new CommandDefinition(
            "SELECT OccurredAtUtc FROM fn_outbox_message" + where, row, cancellationToken: ct)));
        Assert.AreEqual(1, await restored.ExecuteAsync(new CommandDefinition(
            "UPDATE fn_outbox_message SET MessageType='restored' " + where, row, cancellationToken: ct)));
        Assert.AreEqual(originalType, await original.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT MessageType FROM fn_outbox_message" + where, row, cancellationToken: ct)));
    }

    private static DbUpMigrationRunner Migrator(DatabaseOptions options) =>
        new(Options.Create(options), NullLoggerFactory.Instance);

    private static async Task<string[]> ReadJournalAsync(DbConnection db, CancellationToken ct) =>
        (await db.QueryAsync<string>(new CommandDefinition(
            "SELECT ScriptName || '=' || ScriptHash FROM SchemaVersions ORDER BY ScriptName", cancellationToken: ct))).ToArray();
}
