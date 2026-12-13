using System.Globalization;
using System.Text.Json;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Data;
using Full.NET.Migrations.DbUp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Reporting;

[TestClass]
[DoNotParallelize]
public sealed class ReportingCutoverDatabaseTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Cutover_combines_blockers_and_pages_owned_file_evidence(DatabaseProvider provider)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var ct = timeout.Token;
        var oracle = provider == DatabaseProvider.Oracle;
        await using var database = await AdditionalDatabaseFixture.StartAsync(provider, ct);
        var options = Options.Create(new DatabaseOptions { Provider = provider, ConnectionString = database.ConnectionString });
        await new DbUpMigrationRunner(options, NullLoggerFactory.Instance).MigrateAsync(ct);
        if (oracle)
        {
            var schema = new OracleConnectionStringBuilder(database.ConnectionString).UserID;
            var grant = await database.ExecuteInContainerAsync(["sh", "-c", $"""
                sqlplus -s '/ as sysdba' <<'SQL'
                whenever sqlerror exit failure
                alter session set container=FREEPDB1;
                grant select on sys.v_$pdbs to {schema};
                exit
                SQL
                """], ct);
            Assert.AreEqual(0L, grant.ExitCode, "Oracle 主库探测权限配置失败。");
        }

        await using var write = RelationalProvider.Create(provider, database.ConnectionString);
        await write.OpenAsync(ct);
        await using var read = RelationalProvider.Create(provider, database.ConnectionString, nativeSql: true);
        await read.OpenAsync(ct);
        var tenant = Guid.CreateVersion7();
        var task = Guid.Parse("01941f29-7c00-7000-8000-000000000001");
        var orphan = Guid.Parse("01941f29-7c00-7000-8000-000000000002");
        var ready = Guid.Parse("01941f29-7c00-7000-8000-000000000003");
        var pending = Guid.Parse("01941f29-7c00-7000-8000-000000000004");
        var created = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc).AddTicks(1234560);
        var sha = new string('a', 64);
        var folder = Path.Combine(FullNetApiFactory.FindRepositoryRoot(), "eng", "deploy", "reporting-cutover");
        var dialect = provider.ToString().ToLowerInvariant();

        async Task<string> ReadSql(string suffix) => await File.ReadAllTextAsync(Path.Combine(folder, dialect + suffix + ".sql"), ct);
        async Task<string[]> ReadRows(string sql)
        {
            await using var command = read.CreateCommand();
            command.CommandText = sql.Trim().TrimEnd(';');
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<string>();
            while (await reader.ReadAsync(ct))
                rows.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
            return [.. rows];
        }

        var count = await ReadSql("");
        CollectionAssert.AreEqual(new[] { "0" }, await ReadRows(count));
        await write.ExecuteAsync(new CommandDefinition("""
            INSERT INTO fn_reporting_export_task (Id, TenantId, DefinitionId, VersionNumber, DefinitionKey,
                DefinitionName, FormatKey, ParametersJson, StatusKey, RequestedByUserId, CreatedAtUtc, LeaseId)
            VALUES (@Task, @Tenant, @Task, 1, 'cutover', 'cutover', 'excel', '{}', 'processing', @Task, @Created, @Task)
            """, new { task, tenant, created }, cancellationToken: ct));
        foreach (var (id, resource, status) in new[] { (ready, task, "ready"), (pending, task, "pending"), (orphan, orphan, "pending") })
        {
            await write.ExecuteAsync(new CommandDefinition("""
                INSERT INTO fn_files_tenant_resource_file (Id, TenantId, OwnerModuleKey, ResourceId,
                    OriginalFileName, ContentType, SizeBytes, ContentHash, ProviderKey, StorageKey, StatusKey,
                    CreatedByUserId, CreatedAtUtc)
                VALUES (@Id, @Tenant, 'reporting', @Resource, 'reporting-rows-fixture', 'application/octet-stream', 42,
                    @Sha, 'local', @StorageKey, @Status, @Task, @Created)
                """, new { id, tenant, resource, sha, status, task, created, StorageKey = id.ToString("N") }, cancellationToken: ct));
        }
        CollectionAssert.AreEqual(new[] { "2" }, await ReadRows(count));
        var blockers = count.Split("-- Result projection", 2)[0] + await ReadSql("-blockers");
        CollectionAssert.AreEqual(new[] { $"{tenant:D}\t{task:D}\t1111" },
            await ReadRows(blockers.Replace("{{TAKE}}", "1").Replace("{{FILTER}}", "")));
        var cursor = oracle ? $"HEXTORAW('{task:N}')" : $"CAST('{task:D}' AS uuid)";
        CollectionAssert.AreEqual(new[] { $"{tenant:D}\t{orphan:D}\t0010" },
            await ReadRows(blockers.Replace("{{TAKE}}", "1").Replace("{{FILTER}}", $" AND b.ResourceId > {cursor}")));

        var files = (await ReadSql("-files")).Replace("{{TENANT_ID}}", tenant.ToString("D"))
            .Replace("{{TASK_ID}}", task.ToString("D")).Replace("{{TAKE}}", "1");
        CollectionAssert.AreEqual(new[] { $"{ready:D}\tready\t42\t{sha}\t2026-12-13T00:00:00.123456Z\t0" },
            await ReadRows(files.Replace("{{AFTER_FILE_ID}}", "")));
        CollectionAssert.AreEqual(new[] { $"{pending:D}\tpending\t42\t{sha}\t2026-12-13T00:00:00.123456Z\t0" },
            await ReadRows(files.Replace("{{AFTER_FILE_ID}}", ready.ToString("D"))));

        var evidence = (await ReadSql("-evidence")).Replace("{{TENANT_ID}}", tenant.ToString("D"));
        using var article = JsonDocument.Parse((await ReadRows(evidence.Replace("{{TASK_ID}}", task.ToString("D")))).Single());
        Assert.AreEqual(2, article.RootElement.GetProperty("unresolvedFileCount").GetInt32());
        Assert.AreEqual(1, article.RootElement.GetProperty("hasRowIdentityPrefix").GetInt32());
        Assert.AreEqual(ready.ToString("D"), article.RootElement.GetProperty("latestReadyFileId").GetString());
        using var orphanEvidence = JsonDocument.Parse((await ReadRows(evidence.Replace("{{TASK_ID}}", orphan.ToString("D")))).Single());
        Assert.AreEqual(0, orphanEvidence.RootElement.GetProperty("taskExists").GetInt32());
        Assert.AreEqual(1, orphanEvidence.RootElement.GetProperty("unresolvedFileCount").GetInt32());
        if (!oracle)
        {
            await read.ExecuteAsync(new CommandDefinition("SET default_transaction_read_only = on", cancellationToken: ct));
            CollectionAssert.AreEqual(new[] { "-1" }, await ReadRows(count));
        }
    }
}
