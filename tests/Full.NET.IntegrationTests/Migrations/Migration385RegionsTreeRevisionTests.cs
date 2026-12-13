using System.Data.Common;
using Dapper;
using Full.NET.Data.Abstractions;
using Full.NET.Data.Providers;
using Full.NET.IntegrationTests.Data;
using Full.NET.Migrations.DbUp;
using Microsoft.Data.SqlClient;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>版本行迁移只依赖自身，直接重放指定资源，冻结在 385 并模拟建表后尚未写入版本的中断。</summary>
[TestClass]
[DoNotParallelize]
public sealed class Migration385RegionsTreeRevisionTests
{
    [TestMethod]
    [DataRow(DatabaseProvider.SqlServer)]
    [DataRow(DatabaseProvider.MySql)]
    [DataRow(DatabaseProvider.PostgreSql)]
    [DataRow(DatabaseProvider.Oracle)]
    public async Task Unjournaled_replay_restores_missing_row_and_preserves_advanced_revision(DatabaseProvider provider)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await using var extra = provider is DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            ? await AdditionalDatabaseFixture.StartAsync(provider, deadline.Token) : null;
        await using DbConnection db = provider switch
        {
            DatabaseProvider.SqlServer => new SqlConnection(await SharedDatabaseFixture.CreateSqlServerDatabaseAsync()),
            DatabaseProvider.MySql => ReviewFixMigrationRecoverySupport.MySqlConnection(await SharedDatabaseFixture.CreateMySqlDatabaseAsync()),
            _ => RelationalProvider.Create(provider, extra!.ConnectionString, nativeSql: true)
        };
        await db.OpenAsync(deadline.Token);
        var assembly = typeof(DbUpMigrationRunner).Assembly;
        var name = assembly.GetManifestResourceNames().Single(resource =>
            resource.EndsWith($".Migrations.{provider}.385_RegionsTreeRevision.sql", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
        var sql = await reader.ReadToEndAsync(deadline.Token);
        await ExecuteScriptAsync(sql[..sql.IndexOf("INSERT INTO", StringComparison.Ordinal)]);
        await ExecuteScriptAsync(sql);
        const string read = "SELECT Revision FROM fn_regions_tree_revision";
        Assert.AreEqual(1L, await db.QuerySingleAsync<long>(read));
        await db.ExecuteAsync("UPDATE fn_regions_tree_revision SET Revision = 17 WHERE Revision = 1");
        await ExecuteScriptAsync(sql);
        Assert.AreEqual(17L, await db.QuerySingleAsync<long>(read));

        async Task ExecuteScriptAsync(string script)
        {
            // Oracle 通过一条驱动命令执行一个语句，沿用 Migrator 的语句边界。
            var statements = provider == DatabaseProvider.Oracle
                ? script.ReplaceLineEndings("\n").Split(";\n", StringSplitOptions.RemoveEmptyEntries)
                : [script];
            foreach (var statement in statements)
            {
                if (!string.IsNullOrWhiteSpace(statement))
                {
                    await db.ExecuteAsync(new CommandDefinition(statement, cancellationToken: deadline.Token));
                }
            }
        }
    }
}
