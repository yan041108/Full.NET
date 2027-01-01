using System.Text.RegularExpressions;
using Full.NET.Data.Abstractions;
using MySqlConnector;
using System.Data.Common;

namespace Full.NET.Data.MySql;

/// <summary>通过原会话的 SQL 响应识别 MySQL 协议背后的数据库引擎。</summary>
public static class MySqlServerIdentity
{
    private const string VersionExpression = "CONCAT_WS(' ', VERSION(), @@version_comment)";
    private const string ReadIdentitySql = "SELECT " + VersionExpression;

    /// <summary>确认现有 MySQL 主库路径未连到需要独立 SQL 和迁移策略的分布式引擎。</summary>
    /// <param name="connection">已经打开且即将读取契约或提交迁移的数据库连接。</param>
    /// <param name="cancellationToken">取消数据库身份查询的令牌。</param>
    /// <exception cref="InvalidOperationException">无法读取服务器版本，或服务器属于 TiDB 或 OceanBase。</exception>
    public static async Task EnsureMySqlAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        // OceanBase 的协议握手可能只返回 MySQL 兼容版本号，使用服务器查询结果确认引擎。
        command.CommandText = ReadIdentitySql;
        command.CommandTimeout = 5;
        EnsureMySqlVersion(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string);
    }

    /// <summary>在 DbUp 使用同步命令的原始会话上执行同一引擎检查。</summary>
    /// <param name="connection">已打开的迁移连接。</param>
    /// <exception cref="InvalidOperationException">无法读取服务器版本，或服务器属于 TiDB 或 OceanBase。</exception>
    public static void EnsureMySql(DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = ReadIdentitySql;
        command.CommandTimeout = 5;
        EnsureMySqlVersion(command.ExecuteScalar() as string);
    }

    private static void EnsureMySqlVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidOperationException("无法确认 MySQL 服务器版本。");
        if (version.Contains("TiDB", StringComparison.OrdinalIgnoreCase)
            || version.Contains("OceanBase", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("MySQL 主库配置不能连接 TiDB 或 OceanBase。");
    }

    /// <summary>迁移和探针必须在各自当前会话中核对目标引擎、版本、数据库和数据库租户。</summary>
    internal static async Task VerifyTargetAsync(MySqlCommand command, DatabaseOptions options, string database, CancellationToken token)
    {
        command.CommandText = "SELECT DATABASE(), " + VersionExpression;
        string version;
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            if (!await reader.ReadAsync(token) || reader.IsDBNull(0) || reader.GetString(0) != database)
                throw new InvalidOperationException("连接的数据库与目标库不一致。");
            version = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
        }
        if (options.Provider == DatabaseProvider.TiDb)
        {
            if (!Regex.IsMatch(version, @"(?i)TiDB-v8\.5\.5(?:\s|$)"))
                throw new InvalidOperationException("目标不是已验证的 TiDB 版本。");
            command.CommandText = "SELECT @@GLOBAL.tidb_enable_check_constraint";
            if (Convert.ToString(await command.ExecuteScalarAsync(token)) is not ("1" or "ON" or "True"))
                throw new InvalidOperationException("TiDB 必须启用 CHECK 约束。");
        }
        else
        {
            if (options.Provider != DatabaseProvider.OceanBase || !version.Contains("OceanBase", StringComparison.OrdinalIgnoreCase)
                || !Regex.IsMatch(version, @"(?<![\d.])4\.3\.5\.6(?![\d.])") || string.IsNullOrWhiteSpace(options.OceanBaseTenant)
                || string.Equals(options.OceanBaseTenant, "sys", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("目标不是已验证的 OceanBase 版本或未指定业务租户。");
            command.CommandText = """
                SELECT TENANT_NAME FROM oceanbase.DBA_OB_TENANTS
                WHERE TENANT_ID=effective_tenant_id() AND TENANT_ID>1 AND @@ob_compatibility_mode='MYSQL'
                """;
            if (await command.ExecuteScalarAsync(token) as string != options.OceanBaseTenant)
                throw new InvalidOperationException("OceanBase 数据库租户或兼容模式不匹配。");
        }
    }
}
