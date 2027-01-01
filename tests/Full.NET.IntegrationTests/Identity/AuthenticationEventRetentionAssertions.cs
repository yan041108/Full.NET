using System.Data.Common;
using Dapper;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Api;
using Full.NET.IntegrationTests.Migrations;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Identity.Domain;
using Full.NET.Modules.Identity.Persistence;
using Full.NET.Modules.Identity.Retention;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Full.NET.IntegrationTests.Identity;

/// <summary>双库认证事件保留验证删除范围、并发批量边界和删除失败后的完整重试。</summary>
internal static class AuthenticationEventRetentionAssertions
{
    public static readonly IReadOnlyDictionary<string, string?> Settings =
        new Dictionary<string, string?>
        {
            ["Identity:AuthenticationEvents:Retention:Enabled"] = "true",
            ["Identity:AuthenticationEvents:Retention:RetentionDays"] = "365",
            ["Identity:AuthenticationEvents:Retention:BatchSize"] = "2",
            ["Identity:AuthenticationEvents:Retention:MaxBatchesPerRun"] = "1",
        };

    public static async Task VerifyAsync(FullNetApiFactory factory,
        CancellationToken cancellationToken = default)
    {
        await factory.InitializeAsync(cancellationToken, useSchemaTemplate: false);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenant = services.GetRequiredService<ICurrentTenantContextWriter>();
        tenant.SetHost();
        try
        {
            var command = services.GetRequiredService<ICommandExecutor>();
            var query = services.GetRequiredService<IQueryExecutor>();
            var oldId = Guid.CreateVersion7();
            var recentId = Guid.CreateVersion7();
            var now = DateTimeOffset.UtcNow;
            await InsertAsync(command, oldId, now.AddDays(-400), cancellationToken);
            await InsertAsync(command, recentId, now.AddDays(-1), cancellationToken);

            var result = await services.GetRequiredService<AuthenticationEventRetentionRunner>()
                .RunOnceAsync(new AuthenticationEventRetentionOptions
                {
                    Enabled = true, RetentionDays = 365, BatchSize = 2, MaxBatchesPerRun = 1
                }, cancellationToken);
            Assert.AreEqual(1, result.Deleted);

            var oldEvent = await query.QuerySingleOrDefaultAsync<AuthenticationEventResponse>(
                AuthenticationEventSql.GetById,
                IdentitySqlParameters.Create(("Id", oldId)), cancellationToken);
            var recentEvent = await query.QuerySingleOrDefaultAsync<AuthenticationEventResponse>(
                AuthenticationEventSql.GetById,
                IdentitySqlParameters.Create(("Id", recentId)), cancellationToken);
            Assert.IsNull(oldEvent);
            Assert.IsNotNull(recentEvent);

            var concurrentIds = Enumerable.Range(0, 4)
                .Select(_ => Guid.CreateVersion7()).ToArray();
            foreach (var id in concurrentIds)
            {
                await InsertAsync(command, id, now.AddDays(-400), cancellationToken);
            }

            // 两个独立 Worker scope 同时领取，必须各守住批量边界且不能重复删除。
            var concurrent = await Task.WhenAll(
                RunBatchAsync(factory, cancellationToken),
                RunBatchAsync(factory, cancellationToken));
            Assert.AreEqual(4, concurrent.Sum(item => item.Deleted));
            Assert.IsTrue(concurrent.All(item => item.Deleted <= 2));
            foreach (var id in concurrentIds)
            {
                Assert.IsNull(await query.QuerySingleOrDefaultAsync<AuthenticationEventResponse>(
                    AuthenticationEventSql.GetById,
                    IdentitySqlParameters.Create(("Id", id)), cancellationToken));
            }

            await VerifyFailedDeleteAsync(factory, command, recentId, now, cancellationToken);
        }
        finally
        {
            tenant.Clear();
        }
    }

    private static async Task VerifyFailedDeleteAsync(FullNetApiFactory factory, ICommandExecutor command,
        Guid recentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var oldestId = Guid.CreateVersion7();
        var blockedId = Guid.CreateVersion7();
        var nextBatchId = Guid.CreateVersion7();
        await InsertAsync(command, oldestId, now.AddDays(-403), cancellationToken);
        await InsertAsync(command, blockedId, now.AddDays(-402), cancellationToken);
        await InsertAsync(command, nextBatchId, now.AddDays(-401), cancellationToken);
        var ids = new[] { oldestId, blockedId, nextBatchId, recentId };

        await using DbConnection db = factory.Provider == DatabaseProvider.SqlServer
            ? new SqlConnection(factory.ConnectionString)
            : ReviewFixMigrationRecoverySupport.MySqlConnection(factory.ConnectionString);
        // 仅在独占测试库引用第二条过期记录，由数据库拒绝整批删除并暴露实际 Provider 错误。
        await db.ExecuteAsync(new CommandDefinition(factory.Provider == DatabaseProvider.SqlServer
            ? """
              CREATE TABLE fn_test_auth_retention_block (
                  AuditId uniqueidentifier NOT NULL PRIMARY KEY,
                  CONSTRAINT FK_Test_AuthRetentionBlock FOREIGN KEY (AuditId)
                      REFERENCES fn_identity_auth_audit (Id));
              """
            : """
              CREATE TABLE fn_test_auth_retention_block (
                  AuditId binary(16) NOT NULL PRIMARY KEY,
                  CONSTRAINT FK_Test_AuthRetentionBlock FOREIGN KEY (AuditId)
                      REFERENCES fn_identity_auth_audit (Id)) ENGINE=InnoDB;
              """, cancellationToken: cancellationToken));
        try
        {
            Assert.AreEqual(1, await db.ExecuteAsync(new CommandDefinition(
                "INSERT INTO fn_test_auth_retention_block (AuditId) VALUES (@Id)",
                new { Id = blockedId }, cancellationToken: cancellationToken)));
            var failure = await Assert.ThrowsExactlyAsync<DataCommandException>(() => RunBatchAsync(factory, cancellationToken));
            Assert.AreEqual(DataCommandFailureKind.InvalidValue, failure.Kind);
            Assert.IsTrue(failure.InnerException is SqlException { Number: 547 } or MySqlException { Number: 1451 });
            StringAssert.Contains(failure.InnerException!.Message, "FK_Test_AuthRetentionBlock");
            CollectionAssert.AreEquivalent(ids, await RemainingAsync());
        }
        finally
        {
            await db.ExecuteAsync("DROP TABLE fn_test_auth_retention_block");
        }

        Assert.AreEqual(new AuthenticationEventRetentionResult(2, 1), await RunBatchAsync(factory, cancellationToken));
        CollectionAssert.AreEquivalent(new[] { nextBatchId, recentId }, await RemainingAsync());
        Assert.AreEqual(new AuthenticationEventRetentionResult(1, 1), await RunBatchAsync(factory, cancellationToken));
        CollectionAssert.AreEquivalent(new[] { recentId }, await RemainingAsync());
        Assert.AreEqual(0, (await RunBatchAsync(factory, cancellationToken)).Deleted);

        async Task<Guid[]> RemainingAsync() => (await db.QueryAsync<Guid>(new CommandDefinition(
            "SELECT Id FROM fn_identity_auth_audit WHERE Id IN @Ids", new { Ids = ids },
            cancellationToken: cancellationToken))).ToArray();
    }

    private static async Task<AuthenticationEventRetentionResult> RunBatchAsync(
        FullNetApiFactory factory, CancellationToken cancellationToken)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ICurrentTenantContextWriter>();
        tenant.SetHost();
        try
        {
            return await scope.ServiceProvider.GetRequiredService<AuthenticationEventRetentionRunner>()
                .RunOnceAsync(new AuthenticationEventRetentionOptions
                {
                    Enabled = true, RetentionDays = 365, BatchSize = 2, MaxBatchesPerRun = 1
                }, cancellationToken);
        }
        finally
        {
            tenant.Clear();
        }
    }

    private static async Task InsertAsync(ICommandExecutor command, Guid id,
        DateTimeOffset occurredAtUtc, CancellationToken cancellationToken)
    {
        var audit = new AuthAuditEvent(id, null, null, new string('0', 64),
            "integration.retention", "integration.retention", true,
            null, null, null, occurredAtUtc);
        Assert.AreEqual(1, await command.ExecuteAsync(
            IdentitySql.InsertAuthAudit, audit, cancellationToken));
    }
}
