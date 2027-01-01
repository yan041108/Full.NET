using System.Data.Common;
using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Migrations.DbUp;
using Full.NET.Modules.Document.Persistence;
using Full.NET.Modules.Document.PreviewTasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Document;

/// <summary>真实双连接执行生产 SQL，覆盖领取所有权、取消竞争与租约恢复。</summary>
[TestClass]
public sealed class DocumentPreviewQueuePersistenceTests
{
    [TestMethod]
    public Task MySql_queue_transitions_preserve_single_owner() => VerifyAsync(DatabaseProvider.MySql);

    [TestMethod]
    public Task SqlServer_queue_transitions_preserve_single_owner() => VerifyAsync(DatabaseProvider.SqlServer);

    private static async Task VerifyAsync(DatabaseProvider provider)
    {
        var connectionString = provider == DatabaseProvider.SqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var runner = new DbUpMigrationRunner(Options.Create(new DatabaseOptions
        {
            Provider = provider, ConnectionString = connectionString,
            MySqlGuidStorageMode = MySqlGuidStorageMode.Binary16, CommandTimeoutSeconds = 300,
        }), NullLoggerFactory.Instance, MigrationContractOptionFactory.UuidOptions(), MigrationContractOptionFactory.NamingOptions());
        await runner.MigrateAsync();
        await using var first = Connect(provider, connectionString);
        await using var second = Connect(provider, connectionString);
        await first.OpenAsync();
        await second.OpenAsync();
        var owner = Guid.CreateVersion7();
        var item = Guid.CreateVersion7();
        await first.ExecuteAsync("""
            INSERT INTO fn_document_item (Id,TenantId,Title,CreatedAtUtc,CreatedByUserId,Version)
            VALUES (@Id,NULL,'Preview queue',@Now,@Owner,1)
            """, new { Id = item, Now = DateTime.UtcNow, Owner = owner });

        // 两个实例争抢同一行时只有一个领取版本，旧版本无法取消。
        var id = await SeedAsync(first, item, owner);
        var claims = await Task.WhenAll(ClaimAsync(provider, first), ClaimAsync(provider, second));
        var claimed = claims.SelectMany(rows => rows).Single();
        Assert.AreEqual(new Claim(id, 2, "processing"), claimed);
        Assert.AreEqual(0, await CancelAsync(first, id, 1));
        Assert.AreEqual("processing", await StatusAsync(first, id));
        Assert.AreEqual(1, await CancelAsync(first, id, claimed.Version));
        Assert.AreEqual("cancelled", await StatusAsync(first, id));
        Assert.AreEqual(0, await CompleteAsync(first, claimed, false));
        Assert.AreEqual(0, await CompleteAsync(first, claimed, true));

        id = await SeedAsync(first, item, owner);
        var cancel = CancelAsync(first, id, 1);
        var claim = ClaimAsync(provider, second);
        await Task.WhenAll(cancel, claim);
        Assert.AreEqual(1, cancel.Result + claim.Result.Count);
        Assert.AreEqual(cancel.Result == 1 ? "cancelled" : "processing", await StatusAsync(first, id));

        // 已被锁定的候选行须跳过，释放事务后可以正常领取。
        id = await SeedAsync(first, item, owner);
        var now = DateTime.UtcNow;
        await using (var transaction = await first.BeginTransactionAsync())
        {
            if (provider == DatabaseProvider.MySql)
            {
                var ids = await first.QueryAsync<Guid>(DocumentPreviewTaskSql.SelectClaimableIdsMySql.Text,
                    ClaimParameters(now), transaction);
                Assert.AreEqual(id, ids.Single());
            }
            else
            {
                var locked = await first.QuerySingleAsync<Claim>(DocumentPreviewTaskSql.ClaimPendingSqlServer.Text,
                    ClaimParameters(now), transaction);
                Assert.AreEqual(id, locked.Id);
            }

            Assert.HasCount(0, await ClaimAsync(provider, second));
            await transaction.RollbackAsync();
        }
        claimed = (await ClaimAsync(provider, second)).Single();
        Assert.AreEqual(id, claimed.Id);
        var stale = claimed with { Version = claimed.Version - 1 };
        Assert.AreEqual(0, await CompleteAsync(first, stale, false));
        Assert.AreEqual(0, await CompleteAsync(first, stale, true));
        Assert.AreEqual(1, await CompleteAsync(first, claimed, false));
        Assert.AreEqual("succeeded", await StatusAsync(first, id));

        // 等待真实文档根锁期间租约到期，Worker 获锁后须使用最新时间，旧尝试由新领取收口。
        id = await SeedAsync(first, item, owner);
        claimed = (await ClaimAsync(provider, first)).Single();
        var attemptId = Guid.CreateVersion7();
        Assert.AreEqual(1, await first.ExecuteAsync(DocumentPreviewTaskSql.BeginAttempt.Text,
            new { Id = id, claimed.Version, MaxAttempts = 3, Now = DateTime.UtcNow }));
        Assert.AreEqual(1, await first.ExecuteAsync(DocumentPreviewTaskSql.InsertAttempt.Text,
            new { AttemptId = attemptId, Id = id, claimed.Version, Now = DateTime.UtcNow }));
        using var api = new FullNetApiFactory(provider, connectionString);
        await using var scope = api.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CurrentTenantAccessor>().SetHost();
        var lifecycle = scope.ServiceProvider.GetRequiredService<DocumentPreviewLifecycle>();
        var task = await lifecycle.FindAsync(id, default);
        Assert.IsNotNull(task);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using (var held = await first.BeginTransactionAsync(timeout.Token))
        {
            var expires = DateTime.UtcNow.AddSeconds(2);
            var lockSql = provider == DatabaseProvider.SqlServer ? DocumentItemSql.LockSqlServer : DocumentItemSql.LockMySql;
            _ = await first.QuerySingleAsync(lockSql.Text, new { Id = item }, held);
            await first.ExecuteAsync("UPDATE fn_document_preview_task SET LeaseExpiresAtUtc=@Expires WHERE Id=@Id",
                new { Id = id, Expires = expires }, held);
            var completion = lifecycle.FailAsync(task, "fixture-failure", false, timeout.Token);
            var wait = expires - DateTime.UtcNow + TimeSpan.FromMilliseconds(100);
            if (wait > TimeSpan.Zero) await Task.Delay(wait, timeout.Token);
            Assert.IsFalse(completion.IsCompleted, "完成操作应等待已持有的文档根锁。");
            await held.CommitAsync(timeout.Token);
            await completion.WaitAsync(timeout.Token);
        }

        Assert.AreEqual("processing", await StatusAsync(first, id));
        Assert.AreEqual(0, await CompleteAsync(first, claimed, false));
        Assert.AreEqual(0, await CompleteAsync(first, claimed, true));
        var recovered = (await ClaimAsync(provider, second)).Single();
        Assert.AreEqual(new Claim(id, claimed.Version + 1, "processing"), recovered);
        Assert.AreEqual(1, await second.ExecuteAsync(DocumentPreviewTaskSql.ExpirePreviousAttempts.Text,
            new { Id = id, recovered.Version, Now = DateTime.UtcNow }));
        Assert.AreEqual("document.preview.lease_expired", await first.QuerySingleAsync<string>(
            "SELECT ErrorCode FROM fn_document_preview_attempt WHERE Id=@Id", new { Id = attemptId }));
        Assert.AreEqual(0, await CompleteAsync(first, claimed, false));
        Assert.AreEqual(1, await CompleteAsync(second, recovered, true));
        Assert.AreEqual("failed", await StatusAsync(first, id));

        // 无租约的历史记录只在有可恢复的源引用和超龄开始时间时才会被重新领取。
        var legacy = await SeedAsync(first, item, owner);
        var missingStart = await SeedAsync(first, item, owner);
        var recent = await SeedAsync(first, item, owner);
        var missingSource = await SeedAsync(first, item, owner);
        now = DateTime.UtcNow;
        await first.ExecuteAsync("""
            UPDATE fn_document_preview_task SET StatusKey='processing', StartedAtUtc=@StartedAtUtc WHERE Id=@Id
            """, new[]
        {
            new { Id = legacy, StartedAtUtc = (DateTime?)now.AddHours(-1) },
            new { Id = missingStart, StartedAtUtc = (DateTime?)null },
            new { Id = recent, StartedAtUtc = (DateTime?)now },
            new { Id = missingSource, StartedAtUtc = (DateTime?)now.AddHours(-1) },
        });
        await first.ExecuteAsync("UPDATE fn_document_preview_task SET SourceReferenceId=NULL WHERE Id=@Id", new { Id = missingSource });
        Assert.AreEqual(legacy, (await ClaimAsync(provider, first)).Single().Id);
        Assert.HasCount(0, await ClaimAsync(provider, second));
    }

    private static async Task<Guid> SeedAsync(DbConnection connection, Guid item, Guid owner)
    {
        var id = Guid.CreateVersion7();
        var source = Guid.CreateVersion7();
        var sourceReference = Guid.CreateVersion7();
        var now = DateTime.UtcNow;
        await connection.ExecuteAsync(DocumentPreviewTaskSql.Insert.Text, new
        {
            Id = id, DocumentItemId = item, VersionId = (Guid?)null, DocumentTitle = "Preview queue", SourceFileId = source,
            SourceFileName = "source.docx", SourceMimeType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            OutputFileId = (Guid?)null, StatusKey = "pending", ProviderKey = "disabled", ErrorCode = (string?)null,
            RequestedByUserId = owner, CreatedAtUtc = now, StartedAtUtc = (DateTime?)null, CompletedAtUtc = (DateTime?)null,
            Version = 1L, SourceReferenceId = sourceReference, OutputReferenceId = (Guid?)null, OutputOwnerId = (Guid?)null,
            AttemptCount = 0, NextAttemptAtUtc = (DateTime?)null, LeaseExpiresAtUtc = (DateTime?)null,
        });
        await connection.ExecuteAsync(DocumentPreviewReferenceSql.Insert.Text,
            new { Id = sourceReference, DocumentId = item, TaskId = id, FileId = source, Purpose = "source", Now = now });
        Assert.AreEqual(1, await connection.ExecuteAsync(DocumentPreviewReferenceSql.Claim.Text, new { Id = sourceReference }));
        return id;
    }

    private static async Task<IReadOnlyList<Claim>> ClaimAsync(DatabaseProvider provider, DbConnection connection)
    {
        var parameters = ClaimParameters(DateTime.UtcNow);
        if (provider == DatabaseProvider.SqlServer)
            return (await connection.QueryAsync<Claim>(DocumentPreviewTaskSql.ClaimPendingSqlServer.Text, parameters, commandTimeout: 10)).AsList();

        await using var transaction = await connection.BeginTransactionAsync();
        var ids = (await connection.QueryAsync<Guid>(DocumentPreviewTaskSql.SelectClaimableIdsMySql.Text,
            parameters, transaction, commandTimeout: 10)).AsList();
        IReadOnlyList<Claim> rows = [];
        if (ids.Count > 0)
        {
            parameters.Add("Ids", ids);
            Assert.AreEqual(ids.Count, await connection.ExecuteAsync(DocumentPreviewTaskSql.ClaimByIdsMySql.Text, parameters, transaction));
            rows = (await connection.QueryAsync<Claim>(DocumentPreviewTaskSql.SelectByIds.Text, parameters, transaction)).AsList();
            Assert.AreEqual(ids.Count, rows.Count);
            Assert.IsTrue(rows.All(row => row.StatusKey == "processing"));
        }
        await transaction.CommitAsync();
        return rows;
    }

    private static DynamicParameters ClaimParameters(DateTime now) => new(new
    {
        BatchSize = 1, Now = now, ExpiredBefore = now.AddMinutes(-5), LeaseExpiresAtUtc = now.AddMinutes(30),
    });

    private static Task<int> CancelAsync(DbConnection connection, Guid id, long version) => connection.ExecuteAsync(
        DocumentPreviewTaskSql.Cancel.Text, new { Id = id, Version = version, Now = DateTime.UtcNow });

    private static Task<int> CompleteAsync(DbConnection connection, Claim claim, bool failed) => connection.ExecuteAsync(
        (failed ? DocumentPreviewTaskSql.MarkFailed : DocumentPreviewTaskSql.MarkSucceeded).Text,
        new
        {
            claim.Id, claim.Version, Now = DateTime.UtcNow, CompletedAtUtc = DateTime.UtcNow, StatusKey = "failed",
            NextAttemptAtUtc = (DateTime?)null, OutputFileId = Guid.CreateVersion7(), ErrorCode = "fixture-failure",
        });

    private static Task<string> StatusAsync(DbConnection connection, Guid id) => connection.QuerySingleAsync<string>(
        "SELECT StatusKey FROM fn_document_preview_task WHERE Id=@Id", new { Id = id });

    private static DbConnection Connect(DatabaseProvider provider, string connectionString) => provider == DatabaseProvider.SqlServer
        ? new SqlConnection(connectionString)
        : new MySqlConnection(MySqlConnectionStringPolicy.Create(connectionString, MySqlGuidStorageMode.Binary16, allowUserVariables: false));

    private sealed record Claim(Guid Id, long Version, string StatusKey)
    {
        // 生产 SQL 返回完整任务，夹具只读取状态和领取版本。
        private Claim() : this(default, default, string.Empty) { }
    }
}
