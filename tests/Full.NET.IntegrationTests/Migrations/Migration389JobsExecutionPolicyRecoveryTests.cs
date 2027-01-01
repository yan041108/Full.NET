using Dapper;
using DbUp;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Full.NET.Migrations.DbUp;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>仅执行 389，模拟已有定义且重试次数列已添加、迁移尚未记账时恢复。</summary>
[TestClass]
public sealed class Migration389JobsExecutionPolicyRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Partial_upgrade_preserves_existing_values_and_replays_once(DatabaseProvider provider)
    {
        var sqlServer = provider == DatabaseProvider.SqlServer;
        var connectionString = sqlServer
            ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()
            : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await using System.Data.Common.DbConnection db = sqlServer
            ? new SqlConnection(connectionString)
            : new MySqlConnection(MySqlConnectionStringPolicy.Create(
                connectionString, MySqlGuidStorageMode.Binary16, allowUserVariables: true));
        await db.OpenAsync();
        await db.ExecuteAsync("CREATE TABLE fn_jobs_definition (Id int NOT NULL PRIMARY KEY, RetryCount int NULL)");
        await db.ExecuteAsync("INSERT INTO fn_jobs_definition (Id, RetryCount) VALUES (1, 2), (2, NULL)");
        var script = $"Full.NET.Migrations.DbUp.Migrations.{provider}.389_JobsExecutionPolicy.sql";
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var builder = sqlServer
                ? DeployChanges.To.SqlDatabase(connectionString)
                : DeployChanges.To.MySqlDatabase(MySqlConnectionStringPolicy.Create(
                    connectionString, MySqlGuidStorageMode.Binary16, allowUserVariables: true));
            var result = builder.WithScriptsEmbeddedInAssembly(typeof(DbUpMigrationRunner).Assembly,
                name => name == script).Build().PerformUpgrade();
            Assert.IsTrue(result.Successful, result.Error?.Message);
            Assert.AreEqual(1 - attempt, result.Scripts.Count());
        }

        Assert.AreEqual(2, await db.QuerySingleAsync<int>("SELECT RetryCount FROM fn_jobs_definition WHERE Id=1"));
        Assert.AreEqual(1, await db.QuerySingleAsync<int>("""
            SELECT COUNT(*) FROM fn_jobs_definition WHERE Id=2 AND RetryCount IS NULL
              AND RetryDelaySeconds IS NULL AND ExecutionTimeoutSeconds IS NULL
            """));
    }
}
