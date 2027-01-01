using Dapper;
using DbUp;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Full.NET.Migrations.DbUp;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>验证已有计划升级，以及添加计划说明后尚未记账的恢复。</summary>
[TestClass]
public sealed class Migration399JobsScheduleDescriptionRecoveryTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer, false)]
    [DataRow(DatabaseProvider.MySql, false)]
    [DataRow(DatabaseProvider.SqlServer, true)]
    [DataRow(DatabaseProvider.MySql, true)]
    public async Task Partial_upgrade_preserves_existing_values_and_replays_once(DatabaseProvider provider, bool partial)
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
        await db.ExecuteAsync("CREATE TABLE fn_jobs_schedule (Id int NOT NULL PRIMARY KEY, NumberOfErrors int NOT NULL)");
        await db.ExecuteAsync("INSERT INTO fn_jobs_schedule (Id, NumberOfErrors) VALUES (1, 1), (2, 7)");
        if (partial)
        {
            await db.ExecuteAsync(sqlServer
                ? "ALTER TABLE fn_jobs_schedule ADD Description nvarchar(500) NULL"
                : "ALTER TABLE fn_jobs_schedule ADD Description varchar(500) NULL");
            await db.ExecuteAsync("UPDATE fn_jobs_schedule SET Description=@Note WHERE Id=1", new { Note = "日终汇总" });
        }
        var script = $"Full.NET.Migrations.DbUp.Migrations.{provider}.399_JobsScheduleDescription.sql";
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

        Assert.AreEqual(partial ? "日终汇总" : null,
            await db.QuerySingleAsync<string?>("SELECT Description FROM fn_jobs_schedule WHERE Id=1"));
        Assert.AreEqual(7, await db.QuerySingleAsync<int>(
            "SELECT NumberOfErrors FROM fn_jobs_schedule WHERE Id=2 AND Description IS NULL"));
    }
}
