using DbUp.Engine.Transactions;
using DbUp.MySql;
using Full.NET.Data.MySql;
using MySqlConnector;

namespace Full.NET.Migrations.DbUp;

/// <summary>在 DbUp 打开目标会话时核对数据库引擎，之后复用原会话执行记账和迁移。</summary>
internal sealed class VerifiedMySqlMigrationConnectionManager(string connectionString)
    : DatabaseConnectionManager(_ => OpenVerifiedConnection(connectionString))
{
    // 复用 DbUp 的 MySQL 分隔符规则，保留包含存储过程和触发器的历史脚本行为。
    private readonly MySqlConnectionManager _scriptSplitter = new(connectionString);

    public override IEnumerable<string> SplitScriptIntoCommands(string scriptContents) =>
        _scriptSplitter.SplitScriptIntoCommands(scriptContents);

    private static MySqlConnection OpenVerifiedConnection(string connectionString)
    {
        var connection = new MySqlConnection(connectionString);
        try
        {
            connection.Open();
            MySqlServerIdentity.EnsureMySql(connection);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
