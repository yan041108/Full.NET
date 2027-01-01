using System.Diagnostics;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Full.NET.IntegrationTests.Messaging;

/// <summary>
/// SQL Server CDC 集成测试辅助：检测 Agent、启用 CDC，并支持外部实例连接串。
/// </summary>
internal static class SqlServerCdcTestSupport
{
    internal const string ExternalConnectionEnvironmentVariable =
        "FULLNET_TEST_SQLSERVER_CDC_CONNECTION_STRING";

    internal sealed record CdcEnablementResult(
        bool Succeeded,
        string? FailureReason,
        bool AgentUnavailable,
        bool UsedExternalInstance);

    internal static bool TryGetExternalConnectionString(out string connectionString)
    {
        connectionString = Environment.GetEnvironmentVariable(
            ExternalConnectionEnvironmentVariable) ?? string.Empty;
        return !string.IsNullOrWhiteSpace(connectionString);
    }

    internal static async Task<string> ResolveConnectionStringAsync()
    {
        if (TryGetExternalConnectionString(out var external))
        {
            return external;
        }

        return await SharedDatabaseFixture.CreateSqlServerDatabaseAsync();
    }

    internal static async Task<CdcEnablementResult> TryEnableCdcAsync(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var usedExternal = TryGetExternalConnectionString(out _);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        if (!await IsSqlServerAgentRunningAsync(connection))
        {
            if (!usedExternal)
            {
                return new CdcEnablementResult(
                    false,
                    "SQL Server Agent is not running; CDC capture jobs cannot start.",
                    AgentUnavailable: true,
                    usedExternal);
            }
        }

        try
        {
            await EnableDatabaseAsync(connection);
            await EnableOutboxTableAsync(connection);
            return new CdcEnablementResult(true, null, false, usedExternal);
        }
        catch (Exception exception)
        {
            return new CdcEnablementResult(
                false,
                exception.Message,
                AgentUnavailable: false,
                usedExternal);
        }
    }

    internal static async Task EnableOutboxTableAsync(SqlConnection connection)
    {
        const string enableSql = """
            IF NOT EXISTS (
                SELECT 1
                FROM cdc.change_tables
                WHERE capture_instance = N'fullnet_fn_messaging_outbox_event')
            BEGIN
                EXEC sys.sp_cdc_enable_table
                    @source_schema = N'dbo',
                    @source_name = N'fn_messaging_outbox_event',
                    @role_name = NULL,
                    @capture_instance = N'fullnet_fn_messaging_outbox_event',
                    @supports_net_changes = 0;
            END
            """;
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                await connection.ExecuteAsync(enableSql);
                return;
            }
            catch (SqlException error) when (elapsed.Elapsed < TimeSpan.FromSeconds(60) &&
                error.Errors.Cast<SqlError>().Any(item => item.Number == 14258
                    || item.Message.Contains("14258:", StringComparison.Ordinal)))
            {
                // 数据库已能连接时 Agent 仍可能在启动，创建捕获作业要等 Agent 就绪。
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }
    }

    internal static async Task EnableDatabaseAsync(SqlConnection connection)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await connection.ExecuteAsync("""
                    IF EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND is_cdc_enabled = 0)
                        EXEC sys.sp_cdc_enable_db;
                    """);
                return;
            }
            catch (SqlException error) when (attempt < 3 &&
                error.Errors.Cast<SqlError>().Any(item => item.Number == 1205
                    || item.Message.Contains("1205:", StringComparison.Ordinal)))
            {
                // CDC 元数据存储过程可能把死锁包在自己的错误中，重试仅限已回滚的短事务。
                await Task.Delay(TimeSpan.FromMilliseconds(attempt * 200));
            }
        }
    }

    internal static string BuildInconclusiveMessage(CdcEnablementResult result)
    {
        if (result.AgentUnavailable && !result.UsedExternalInstance)
        {
            return "SQL Server CDC could not be enabled in the Testcontainers instance "
                + "(SQL Server Agent/capture job gap). "
                + "See docs/verification/sqlserver-cdc-ci-debt.md.";
        }

        return "SQL Server CDC could not be enabled: "
            + (result.FailureReason ?? "unknown error")
            + ". See docs/verification/sqlserver-cdc-ci-debt.md.";
    }

    private static async Task<bool> IsSqlServerAgentRunningAsync(SqlConnection connection)
    {
        try
        {
            var status = await connection.QuerySingleOrDefaultAsync<string?>(
                """
                SELECT TOP (1) status_desc
                FROM sys.dm_server_services
                WHERE servicename LIKE N'SQL Server Agent (%'
                """);
            return string.Equals(status, "Running", StringComparison.OrdinalIgnoreCase);
        }
        catch (SqlException)
        {
            return false;
        }
    }
}
