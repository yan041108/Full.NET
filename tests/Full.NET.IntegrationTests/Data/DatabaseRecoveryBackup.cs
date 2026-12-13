using DotNet.Testcontainers.Containers;
using System.Text.RegularExpressions;
using Full.NET.Data.Abstractions;
using Full.NET.IntegrationTests.Ai;
using Microsoft.Data.SqlClient;
using Npgsql;
using Oracle.ManagedDataAccess.Client;

namespace Full.NET.IntegrationTests.Data;

/// <summary>通过测试容器的原生工具将备份恢复到独立登记的新库。</summary>
internal static class DatabaseRecoveryBackup
{
    internal static Task<string> RestoreAsync(DatabaseProvider provider, string sourceConnection,
        Func<Task> afterBackup, CancellationToken token) => provider switch
    {
        DatabaseProvider.SqlServer => RestoreSqlServerAsync(sourceConnection, afterBackup, token),
        DatabaseProvider.MySql => RestoreMySqlAsync(sourceConnection, afterBackup, token),
        _ => throw new ArgumentOutOfRangeException(nameof(provider), "恢复此库需要专用数据库夹具。")
    };

    internal static Task<string> RestoreAsync(DatabaseProvider provider, AdditionalDatabaseFixture source,
        Func<Task> afterBackup, CancellationToken token) => provider switch
    {
        DatabaseProvider.PostgreSql => RestorePostgreSqlAsync(source, afterBackup, token),
        DatabaseProvider.Oracle => RestoreOracleAsync(source, afterBackup, token),
        _ => throw new ArgumentOutOfRangeException(nameof(provider))
    };

    private static async Task<string> RestorePostgreSqlAsync(AdditionalDatabaseFixture source, Func<Task> afterBackup,
        CancellationToken token)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var target = "fullnet_restored_" + suffix;
        var archive = $"/tmp/fullnet-backup-{suffix}.dump";
        var connection = new NpgsqlConnectionStringBuilder(source.ConnectionString);
        try
        {
            await ExecuteAsync(source, "pg_dump",
                ["pg_dump", "-U", "postgres", "-Fc", "-f", archive, connection.Database!], token);
            await afterBackup();
            await ExecuteAsync(source, "createdb", ["createdb", "-U", "postgres", "-T", "template0", target], token);
            await ExecuteAsync(source, "pg_restore",
                ["pg_restore", "-U", "postgres", "--exit-on-error", "--single-transaction", "-d", target, archive], token);
            connection.Database = target;
            return connection.ConnectionString;
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await ExecuteAsync(source, "PostgreSQL 备份清理", ["rm", "-f", "--", archive], cleanup.Token);
        }
    }

    private static async Task<string> RestoreOracleAsync(AdditionalDatabaseFixture source, Func<Task> afterBackup,
        CancellationToken token)
    {
        await using var target = await AdditionalDatabaseFixture.StartAsync(DatabaseProvider.Oracle, token);
        var from = new OracleConnectionStringBuilder(source.ConnectionString);
        var to = new OracleConnectionStringBuilder(target.ConnectionString);
        var suffix = Guid.NewGuid().ToString("N")[..20];
        var directory = "FN_DUMP_" + suffix;
        var path = "/tmp/fn-dump-" + suffix;
        await ExecuteAsync(source, "mkdir", ["mkdir", "-m", "700", path], token);
        var createdDirectory = false;
        try
        {
            await ExecuteAsync(source, "Oracle directory", ["sh", "-c", $"""
                sqlplus -s '/ as sysdba' <<'SQL'
                whenever sqlerror exit failure
                alter session set container=FREEPDB1;
                create directory {directory} as '{path}';
                grant read, write on directory {directory} to {from.UserID}, {to.UserID};
                exit
                SQL
                """], token);
            createdDirectory = true;
            await ExecuteAsync(source, "expdp",
                ["expdp", $"{from.UserID}/{from.Password}@//127.0.0.1:1521/FREEPDB1", $"SCHEMAS={from.UserID}",
                    $"DIRECTORY={directory}", "DUMPFILE=fullnet.dmp", "LOGFILE=export.log", "EXCLUDE=STATISTICS"], token);
            await afterBackup();
            await ExecuteAsync(source, "impdp",
                ["impdp", $"{to.UserID}/{to.Password}@//127.0.0.1:1521/FREEPDB1", $"REMAP_SCHEMA={from.UserID}:{to.UserID}",
                    $"DIRECTORY={directory}", "DUMPFILE=fullnet.dmp", "LOGFILE=import.log"], token);
            return target.ConnectionString;
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            if (createdDirectory)
                await ExecuteAsync(source, "Oracle directory 清理", ["sh", "-c", $"""
                    sqlplus -s '/ as sysdba' <<'SQL'
                    whenever sqlerror exit failure
                    alter session set container=FREEPDB1;
                    drop directory {directory};
                    exit
                    SQL
                    """], cleanup.Token);
            await ExecuteAsync(source, "Oracle 备份清理", ["rm", "-f", "--",
                path + "/fullnet.dmp", path + "/export.log", path + "/import.log"], cleanup.Token);
            await ExecuteAsync(source, "Oracle 备份目录清理", ["rmdir", "--", path], cleanup.Token);
        }
    }

    private static async Task ExecuteAsync(AdditionalDatabaseFixture database, string operation, IList<string> arguments,
        CancellationToken token)
    {
        var result = await database.ExecuteInContainerAsync(arguments, token);
        // 只引用厂商错误码，不转发连接参数、转储内容或工具输出。
        var codes = Regex.Matches(result.Stdout + result.Stderr, @"\b(?:ORA|UDI)-\d{5}\b").Select(match => match.Value).Distinct();
        Assert.AreEqual(0L, result.ExitCode, $"{operation} 失败。{string.Join(", ", codes)}");
    }

    private static async Task<string> RestoreSqlServerAsync(string sourceConnection, Func<Task> afterBackup, CancellationToken token)
    {
        var container = await SharedDatabaseFixture.GetOrStartSqlServerAsync();
        var source = SharedDatabaseFixture.GetSqlServerDatabaseName(sourceConnection);
        var media = $"/var/opt/mssql/data/a06_recovery_{Guid.NewGuid():N}.bak";
        var ownedMedia = new HashSet<string>(StringComparer.Ordinal) { media };
        var ownedDatabases = new HashSet<string>(StringComparer.Ordinal) { source };
        await using var admin = new SqlConnection(await SharedDatabaseFixture.GetSqlServerMasterConnectionStringAsync());
        await admin.OpenAsync(token);
        try
        {
            await AiRecoveryBackupTransport.BackupSqlServerAsync(admin, source, media, ownedDatabases, ownedMedia, token);
            await afterBackup();
            return await SharedDatabaseFixture.RegisterRestoredSqlServerDatabaseAsync(target =>
            {
                ownedDatabases.Add(target);
                return AiRecoveryBackupTransport.RestoreSqlServerAsync(admin, target, media, ownedDatabases, ownedMedia, token);
            });
        }
        finally { await RemoveMediaAsync(container, media); }
    }

    private static async Task<string> RestoreMySqlAsync(string sourceConnection, Func<Task> afterBackup, CancellationToken token)
    {
        var container = await SharedDatabaseFixture.GetOrStartMySqlAsync();
        var source = SharedDatabaseFixture.GetMySqlDatabaseName(sourceConnection);
        var targetConnection = await SharedDatabaseFixture.CreateMySqlDatabaseAsync();
        var target = SharedDatabaseFixture.GetMySqlDatabaseName(targetConnection);
        var media = $"/tmp/fullnet-database-recovery-{Guid.NewGuid():N}.sql";
        try
        {
            await RunMySqlAsync("""
                set -euC
                MYSQL_PWD="$MYSQL_ROOT_PASSWORD" timeout 90s mysqldump -uroot --single-transaction --no-tablespaces --hex-blob --set-gtid-purged=OFF -- "$1" > "$2"
                test -s "$2"
                """, source);
            await afterBackup();
            await RunMySqlAsync("""
                set -eu
                MYSQL_PWD="$MYSQL_ROOT_PASSWORD" timeout 90s mysql -uroot -- "$1" < "$2"
                """, target);
            return targetConnection;
        }
        finally { await RemoveMediaAsync(container, media); }

        async Task RunMySqlAsync(string command, string database)
        {
            var result = await container.ExecAsync(["sh", "-c", command, "fullnet-database-recovery", database, media], token);
            Assert.AreEqual(0L, result.ExitCode, "MySQL 原生备份或恢复失败。");
        }
    }

    private static async Task RemoveMediaAsync(IContainer container, string media)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var result = await container.ExecAsync(["rm", "-f", "--", media], deadline.Token);
        Assert.AreEqual(0L, result.ExitCode, "无法清理本次测试备份文件。");
    }
}
