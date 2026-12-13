namespace Full.NET.Data.CodeGeneration.Schema;

/// <summary>
/// 集中保存只读数据库目录查询，供 CLI 连接读取与 Host IQueryExecutor 共用，避免双写漂移。
/// </summary>
public static class DatabaseCatalogQueries
{
    /// <summary>PostgreSQL 只读当前 schema，排除系统目录。</summary>
    public const string ListTablesPostgreSql = "SELECT table_name AS TableName FROM information_schema.tables WHERE table_schema = current_schema() AND table_type = 'BASE TABLE'";

    /// <summary>当前 schema 的视图。</summary>
    public const string ListViewsPostgreSql = "SELECT table_name AS TableName FROM information_schema.views WHERE table_schema = current_schema()";

    /// <summary>只读取 Oracle 当前用户拥有的普通表。</summary>
    public const string ListTablesOracle = "SELECT LOWER(table_name) AS TableName FROM user_tables WHERE nested = 'NO' AND secondary = 'N'";

    /// <summary>只读取 Oracle 当前用户的视图。</summary>
    public const string ListViewsOracle = "SELECT LOWER(view_name) AS TableName FROM user_views WHERE 1 = 1";

    /// <summary>PostgreSQL 当前 schema 列信息。</summary>
    public const string ListColumnsPostgreSql = """
        SELECT column_name AS ColumnName, data_type AS DataType, udt_name AS ColumnType,
               is_nullable AS IsNullable, character_maximum_length AS MaxLength,
               numeric_precision AS NumericPrecision, numeric_scale AS NumericScale,
               ordinal_position AS OrdinalPosition
        FROM information_schema.columns
        WHERE table_schema = current_schema() AND table_name = @TableName
        ORDER BY ordinal_position
        """;

    /// <summary>RAW 使用字节长度，字符列使用字符数。</summary>
    public const string ListColumnsOracle = """
        SELECT column_name AS ColumnName, data_type AS DataType, data_type AS ColumnType,
               CASE nullable WHEN 'Y' THEN 'YES' ELSE 'NO' END AS IsNullable,
               CASE data_type WHEN 'RAW' THEN data_length ELSE char_length END AS MaxLength,
               data_precision AS NumericPrecision, data_scale AS NumericScale, column_id AS OrdinalPosition
        FROM user_tab_columns WHERE table_name = UPPER(@TableName)
        ORDER BY column_id
        """;

    /// <summary>SQL Server 默认 dbo 基础表，排除视图。</summary>
    public const string ListTablesSqlServer =
        """
        SELECT TABLE_NAME AS TableName
        FROM INFORMATION_SCHEMA.TABLES
        WHERE TABLE_SCHEMA = 'dbo'
          AND TABLE_TYPE = 'BASE TABLE'
        """;

    /// <summary>MySQL 当前库基础表，排除视图。</summary>
    public const string ListTablesMySql =
        """
        SELECT TABLE_NAME AS TableName
        FROM INFORMATION_SCHEMA.TABLES
        WHERE TABLE_SCHEMA = DATABASE()
          AND TABLE_TYPE = 'BASE TABLE'
        """;

    /// <summary>SQL Server 默认 dbo 视图。</summary>
    public const string ListViewsSqlServer =
        """
        SELECT TABLE_NAME AS TableName
        FROM INFORMATION_SCHEMA.TABLES
        WHERE TABLE_SCHEMA = 'dbo'
          AND TABLE_TYPE = 'VIEW'
        """;

    /// <summary>MySQL 当前库视图。</summary>
    public const string ListViewsMySql =
        """
        SELECT TABLE_NAME AS TableName
        FROM INFORMATION_SCHEMA.TABLES
        WHERE TABLE_SCHEMA = DATABASE()
          AND TABLE_TYPE = 'VIEW'
        """;

    /// <summary>精确定位当前库单个基础表，避免下载完整目录。</summary>
    public const string FindTableSqlServer = ListTablesSqlServer + " AND TABLE_NAME = @TableName";

    /// <summary>精确定位当前库单个基础表，避免下载完整目录。</summary>
    public const string FindTableMySql = ListTablesMySql + " AND TABLE_NAME = @TableName";

    /// <summary>精确定位当前库单个视图，避免下载完整目录。</summary>
    public const string FindViewSqlServer = ListViewsSqlServer + " AND TABLE_NAME = @TableName";

    /// <summary>精确定位当前库单个视图，避免下载完整目录。</summary>
    public const string FindViewMySql = ListViewsMySql + " AND TABLE_NAME = @TableName";

    /// <summary>SQL Server 单表列元数据，按序数排序。</summary>
    public const string ListColumnsSqlServer =
        """
        SELECT COLUMN_NAME AS ColumnName,
               DATA_TYPE AS DataType,
               DATA_TYPE AS ColumnType,
               IS_NULLABLE AS IsNullable,
               CHARACTER_MAXIMUM_LENGTH AS MaxLength,
               NUMERIC_PRECISION AS NumericPrecision,
               NUMERIC_SCALE AS NumericScale,
               ORDINAL_POSITION AS OrdinalPosition
        FROM INFORMATION_SCHEMA.COLUMNS
        WHERE TABLE_SCHEMA = 'dbo'
          AND TABLE_NAME = @TableName
        ORDER BY ORDINAL_POSITION
        """;

    /// <summary>MySQL 单表列元数据，按序数排序。</summary>
    public const string ListColumnsMySql =
        """
        SELECT COLUMN_NAME AS ColumnName,
               DATA_TYPE AS DataType,
               COLUMN_TYPE AS ColumnType,
               IS_NULLABLE AS IsNullable,
               CHARACTER_MAXIMUM_LENGTH AS MaxLength,
               NUMERIC_PRECISION AS NumericPrecision,
               NUMERIC_SCALE AS NumericScale,
               ORDINAL_POSITION AS OrdinalPosition
        FROM INFORMATION_SCHEMA.COLUMNS
        WHERE TABLE_SCHEMA = DATABASE()
          AND TABLE_NAME = @TableName
        ORDER BY ORDINAL_POSITION
        """;

    /// <summary>
    /// 目录表名只允许 ASCII 标识符，防止把路径或通配送进元数据查询。
    /// </summary>
    public static bool IsSafeTableName(string? tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName)
            || tableName.Length > 64)
        {
            return false;
        }

        if (!char.IsAsciiLetter(tableName[0]))
        {
            return false;
        }

        for (var index = 1; index < tableName.Length; index++)
        {
            var character = tableName[index];
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                return false;
            }
        }

        return true;
    }
}
