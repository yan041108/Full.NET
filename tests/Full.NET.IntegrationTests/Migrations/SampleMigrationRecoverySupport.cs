using DbUp;
using Full.NET.Data.Abstractions;
using Full.NET.Data.MySql;
using Full.NET.Modules.EnterpriseRequest;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Migrations;

/// <summary>按正式应用程序集和独立日志执行单个样例迁移，不能混入框架迁移清单。</summary>
internal static class SampleMigrationRecoverySupport
{
    internal static int Run(DatabaseProvider provider, string connectionString, string script)
    {
        var migration = provider == DatabaseProvider.SqlServer
            ? DeployChanges.To.SqlDatabase(connectionString)
            : DeployChanges.To.MySqlDatabase(MySqlConnectionStringPolicy.Create(connectionString,
                MySqlGuidStorageMode.Binary16, allowUserVariables: true));
        var segment = provider == DatabaseProvider.SqlServer ? ".Migrations.SqlServer." : ".Migrations.MySql.";
        var result = migration.WithScriptsEmbeddedInAssembly(typeof(EnterpriseRequestModule).Assembly,
            name => name.Contains(segment, StringComparison.Ordinal) && name.EndsWith(script, StringComparison.Ordinal))
            .Build().PerformUpgrade();
        if (!result.Successful) throw new InvalidOperationException("Sample migration failed.", result.Error);
        return result.Scripts.Count();
    }

    /// <summary>
    /// PostgreSQL/Oracle 没有对应 DbUp 引擎，按嵌入式资源文件名顺序直接执行样例模块全部迁移脚本。
    /// 样例脚本只包含普通 DDL，不含 PL/SQL 块；框架自身迁移仍由 DbUpMigrationRunner/ProviderBaseline 负责。
    /// </summary>
    internal static void RunApplicationModule(DatabaseProvider provider, string connectionString)
    {
        if (provider != DatabaseProvider.PostgreSql && provider != DatabaseProvider.Oracle)
            throw new ArgumentOutOfRangeException(nameof(provider), provider, "仅支持 PostgreSQL 与 Oracle 的样例模块迁移。");
        var segment = provider == DatabaseProvider.PostgreSql ? ".Migrations.PostgreSql." : ".Migrations.Oracle.";
        var assembly = typeof(EnterpriseRequestModule).Assembly;
        var resourceNames = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(segment, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.IsTrue(resourceNames.Length > 0, "未找到企业申请样例迁移嵌入资源。");

        foreach (var resourceName in resourceNames)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"缺少嵌入资源 {resourceName}。");
            using var reader = new StreamReader(stream);
            var sql = reader.ReadToEnd();
            if (provider == DatabaseProvider.PostgreSql) RunPostgreSql(connectionString, sql);
            else RunOracle(connectionString, sql);
        }
    }

    private static void RunPostgreSql(string connectionString, string sql)
    {
        // Npgsql 支持单命令执行多语句，整个脚本一次性提交。
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private static void RunOracle(string connectionString, string sql)
    {
        // ODP.NET 不支持一次执行多条语句，按分号换行切分，与 ProviderBaseline 的处理方式保持一致。
        var statements = sql.Split(";\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(statement => statement.Trim())
            .Where(statement => statement.Length > 0);
        using var connection = new OracleConnection(connectionString);
        connection.Open();
        foreach (var statement in statements)
        {
            using var command = new OracleCommand(statement, connection);
            command.ExecuteNonQuery();
        }
    }
}
