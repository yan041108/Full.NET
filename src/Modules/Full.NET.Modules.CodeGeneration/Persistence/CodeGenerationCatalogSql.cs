using Full.NET.Data.Abstractions;
using Full.NET.Data.CodeGeneration.Schema;

namespace Full.NET.Modules.CodeGeneration.Persistence;

/// <summary>
/// Host 只读扫描当前库基础表与列；语句必须保持 HostOnly，且与 CLI 目录查询共用 SQL 文本。
/// </summary>
internal static class CodeGenerationCatalogSql
{
    public static readonly SqlStatement FindTableOracle = new(
        "codegen.catalog.find_table.oracle",
        DatabaseCatalogQueries.ListTablesOracle + " AND table_name = UPPER(@TableName)", SqlDataScope.HostOnly);

    public static readonly SqlStatement FindViewOracle = new(
        "codegen.catalog.find_view.oracle",
        DatabaseCatalogQueries.ListViewsOracle + " AND view_name = UPPER(@TableName)", SqlDataScope.HostOnly);

    public static readonly SqlStatement ListTablesOracle = new(
        "codegen.catalog.list_tables.oracle",
        DatabaseCatalogQueries.ListTablesOracle, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListViewsOracle = new(
        "codegen.catalog.list_views.oracle",
        DatabaseCatalogQueries.ListViewsOracle, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListColumnsOracle = new(
        "codegen.catalog.list_columns.oracle",
        DatabaseCatalogQueries.ListColumnsOracle, SqlDataScope.HostOnly);

    public static readonly SqlStatement FindTablePostgreSql = new(
        "codegen.catalog.find_table.postgresql",
        DatabaseCatalogQueries.ListTablesPostgreSql + " AND table_name = @TableName", SqlDataScope.HostOnly);

    public static readonly SqlStatement FindViewPostgreSql = new(
        "codegen.catalog.find_view.postgresql",
        DatabaseCatalogQueries.ListViewsPostgreSql + " AND table_name = @TableName", SqlDataScope.HostOnly);

    public static readonly SqlStatement ListTablesPostgreSql = new(
        "codegen.catalog.list_tables.postgresql",
        DatabaseCatalogQueries.ListTablesPostgreSql, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListViewsPostgreSql = new(
        "codegen.catalog.list_views.postgresql",
        DatabaseCatalogQueries.ListViewsPostgreSql, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListColumnsPostgreSql = new(
        "codegen.catalog.list_columns.postgresql",
        DatabaseCatalogQueries.ListColumnsPostgreSql, SqlDataScope.HostOnly);

    public static readonly SqlStatement FindTableSqlServer = new(
        "codegen.catalog.find_table.sqlserver",
        DatabaseCatalogQueries.FindTableSqlServer, SqlDataScope.HostOnly);

    public static readonly SqlStatement FindTableMySql = new(
        "codegen.catalog.find_table.mysql",
        DatabaseCatalogQueries.FindTableMySql, SqlDataScope.HostOnly);

    public static readonly SqlStatement FindViewSqlServer = new(
        "codegen.catalog.find_view.sqlserver",
        DatabaseCatalogQueries.FindViewSqlServer, SqlDataScope.HostOnly);

    public static readonly SqlStatement FindViewMySql = new(
        "codegen.catalog.find_view.mysql",
        DatabaseCatalogQueries.FindViewMySql, SqlDataScope.HostOnly);

    public static readonly SqlStatement ListTablesSqlServer = new(
        "codegen.catalog.list_tables.sql_server",
        DatabaseCatalogQueries.ListTablesSqlServer,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListTablesMySql = new(
        "codegen.catalog.list_tables.my_sql",
        DatabaseCatalogQueries.ListTablesMySql,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListViewsSqlServer = new(
        "codegen.catalog.list_views.sql_server",
        DatabaseCatalogQueries.ListViewsSqlServer,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListViewsMySql = new(
        "codegen.catalog.list_views.my_sql",
        DatabaseCatalogQueries.ListViewsMySql,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListColumnsSqlServer = new(
        "codegen.catalog.list_columns.sql_server",
        DatabaseCatalogQueries.ListColumnsSqlServer,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListColumnsMySql = new(
        "codegen.catalog.list_columns.my_sql",
        DatabaseCatalogQueries.ListColumnsMySql,
        SqlDataScope.HostOnly);
}

internal sealed class CodeGenerationCatalogTableRow
{
    public required string TableName { get; init; }
}

internal sealed class CodeGenerationCatalogColumnRow
{
    public required string ColumnName { get; init; }

    public required string DataType { get; init; }

    public required string ColumnType { get; init; }

    public required string IsNullable { get; init; }

    public long? MaxLength { get; init; }

    public int? NumericPrecision { get; init; }

    public int? NumericScale { get; init; }

    public int OrdinalPosition { get; init; }
}
