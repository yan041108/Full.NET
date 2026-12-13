using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Migrations.DbUp;
using Microsoft.Data.SqlClient;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>版本行迁移只依赖自身，直接重放指定资源，冻结在 385 并模拟建表后尚未写入版本的中断。</summary>
[TestClass]
public sealed class Migration385RegionsTreeRevisionTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    public async Task Unjournaled_replay_restores_missing_row_and_preserves_advanced_revision(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var sqlServer = provider == DatabaseProvider.SqlServer;
        var cs = sqlServer ? await SharedDatabaseFixture.CreateSqlServerDatabaseAsync() : await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        await using DbConnection db = sqlServer ? new SqlConnection(cs) : ReviewFixMigrationRecoverySupport.MySqlConnection(cs);
        await db.OpenAsync(deadline.Token);
        var assembly = typeof(DbUpMigrationRunner).Assembly;
        var name = assembly.GetManifestResourceNames().Single(resource =>
            resource.EndsWith($".Migrations.{provider}.385_RegionsTreeRevision.sql", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
        var sql = await reader.ReadToEndAsync(deadline.Token);
        await db.ExecuteAsync(sql[..sql.IndexOf("INSERT INTO", StringComparison.Ordinal)]);
        await db.ExecuteAsync(sql);
        const string read = "SELECT Revision FROM fn_regions_tree_revision";
        Assert.AreEqual(1L, await db.QuerySingleAsync<long>(read));
        await db.ExecuteAsync("UPDATE fn_regions_tree_revision SET Revision = 17 WHERE Revision = 1");
        await db.ExecuteAsync(sql);
        Assert.AreEqual(17L, await db.QuerySingleAsync<long>(read));
    }
}
