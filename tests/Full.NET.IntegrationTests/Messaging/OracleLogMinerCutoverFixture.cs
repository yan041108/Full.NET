using System.Text.RegularExpressions;
using Full.NET.IntegrationTests.Data;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>只在用例独占的 Oracle 容器开启归档并创建 LogMiner 测试账号。</summary>
internal sealed class OracleLogMinerCutoverFixture(AdditionalDatabaseFixture database, string capturePassword) : IAsyncDisposable
{
    internal const string CaptureUser = "C##FN_CDC_TEST";
    internal const string ContainerDatabase = "FREE";
    internal const string PluggableDatabase = "FREEPDB1";
    internal string ConnectionString => database.ConnectionString;
    internal string CapturePassword => capturePassword;

    internal static async Task<OracleLogMinerCutoverFixture> StartAsync(CancellationToken token)
    {
        var database = await AdditionalDatabaseFixture.StartDedicatedOracleAsync(token);
        var capturePassword = "Fn" + Guid.NewGuid().ToString("N")[..24];
        try
        {
            var result = await database.ExecuteInContainerAsync(["sh", "-c", $$"""
                sqlplus -s '/ as sysdba' <<'SQL'
                whenever sqlerror exit failure
                alter system set db_recovery_file_dest_size=3G scope=both;
                alter system set db_recovery_file_dest='/opt/oracle/oradata' scope=both;
                shutdown immediate
                startup mount
                alter database archivelog;
                alter database open;
                alter pluggable database all open;
                alter database add supplemental log data;
                create user {{CaptureUser}} identified by "{{capturePassword}}" container=all;
                grant create session, set container, select any transaction, logmining, create table, create sequence,
                    select any table, flashback any table, lock any table, unlimited tablespace to {{CaptureUser}} container=all;
                grant select_catalog_role, execute_catalog_role to {{CaptureUser}} container=all;
                grant execute on sys.dbms_logmnr to {{CaptureUser}} container=all;
                grant execute on sys.dbms_logmnr_d to {{CaptureUser}} container=all;
                grant select on sys.v_$database to {{CaptureUser}} container=all;
                grant select on sys.v_$log to {{CaptureUser}} container=all;
                grant select on sys.v_$log_history to {{CaptureUser}} container=all;
                grant select on sys.v_$logmnr_logs to {{CaptureUser}} container=all;
                grant select on sys.v_$logmnr_contents to {{CaptureUser}} container=all;
                grant select on sys.v_$logmnr_parameters to {{CaptureUser}} container=all;
                grant select on sys.v_$logfile to {{CaptureUser}} container=all;
                grant select on sys.v_$archived_log to {{CaptureUser}} container=all;
                grant select on sys.v_$archive_dest_status to {{CaptureUser}} container=all;
                grant select on sys.v_$transaction to {{CaptureUser}} container=all;
                grant select on sys.v_$mystat to {{CaptureUser}} container=all;
                grant select on sys.v_$statname to {{CaptureUser}} container=all;
                alter system register;
                exit
                SQL
                """], token);
            // 不把启动命令、口令或连接描述符写入测试报告。
            var codes = Regex.Matches(result.Stdout + result.Stderr, @"\b(?:ORA|SP2)-\d{4,5}\b").Select(match => match.Value).Distinct();
            Assert.AreEqual(0L, result.ExitCode, "启动 Oracle LogMiner 测试实例失败。" + string.Join(", ", codes));
            return new(database, capturePassword);
        }
        catch { await database.DisposeAsync(); throw; }
    }

    public ValueTask DisposeAsync() => database.DisposeAsync();
}
