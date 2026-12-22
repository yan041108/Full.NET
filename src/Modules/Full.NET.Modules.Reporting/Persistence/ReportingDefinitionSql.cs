using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Reporting.Persistence;

/// <summary>报表定义与版本管理 SQL。</summary>
internal static class ReportingDefinitionSql
{
    internal const string DefinitionColumns = """
        definition.Id,
               definition.GroupId,
               definition.DataSourceId,
               definition.DefinitionKey,
               definition.Name,
               definition.Description,
               definition.QueryPortKey,
               definition.ParameterSchemaJson,
               definition.LayoutConfigJson,
               definition.LatestPublishedVersionNumber,
               definition.IsEnabled,
               definition.CreatedAtUtc,
               definition.UpdatedAtUtc,
               definition.Version
        """;

    internal const string VersionColumns = """
        version.Id,
               version.DefinitionId,
               version.VersionNumber,
               version.DataSourceId,
               version.QueryPortKey,
               version.ParameterSchemaJson,
               version.LayoutConfigJson,
               version.ChangeNote,
               version.PublishedByUserId,
               version.PublishedAtUtc
        """;

    public static readonly SqlStatement InsertDefinition = new(
        "reporting.insert_definition",
        """
        INSERT INTO fn_reporting_definition
            (Id, GroupId, DataSourceId, DefinitionKey, Name, Description, QueryPortKey,
             ParameterSchemaJson, LayoutConfigJson, LatestPublishedVersionNumber, IsEnabled,
             CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @GroupId, @DataSourceId, @DefinitionKey, @Name, @Description, @QueryPortKey,
             @ParameterSchemaJson, @LayoutConfigJson, @LatestPublishedVersionNumber, @IsEnabled,
             @CreatedAtUtc, @UpdatedAtUtc, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindDefinitionById = new(
        "reporting.find_definition_by_id",
        $"""
        SELECT {DefinitionColumns}
        FROM fn_reporting_definition AS definition
        WHERE definition.Id = @DefinitionId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindDefinitionByKey = new(
        "reporting.find_definition_by_key",
        $"""
        SELECT {DefinitionColumns}
        FROM fn_reporting_definition AS definition
        WHERE definition.DefinitionKey = @DefinitionKey
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListDefinitions = new(
        "reporting.list_definitions",
        $"""
        SELECT {DefinitionColumns}
        FROM fn_reporting_definition AS definition
        WHERE (@GroupId IS NULL OR definition.GroupId = @GroupId)
          AND (@NameContains IS NULL OR definition.Name LIKE '%' + @NameContains + '%')
        ORDER BY definition.Name, definition.Id
        """,
        SqlDataScope.HostOnly);

    public static readonly string ListDefinitionsMySql = $"""
        SELECT {DefinitionColumns}
        FROM fn_reporting_definition AS definition
        WHERE (@GroupId IS NULL OR definition.GroupId = @GroupId)
          AND (@NameContains IS NULL OR definition.Name LIKE CONCAT('%', @NameContains, '%'))
        ORDER BY definition.Name, definition.Id
        """;

    public static readonly SqlStatement UpdateDefinition = new(
        "reporting.update_definition",
        """
        UPDATE fn_reporting_definition
        SET GroupId = @GroupId,
            DataSourceId = @DataSourceId,
            Name = @Name,
            Description = @Description,
            QueryPortKey = @QueryPortKey,
            ParameterSchemaJson = @ParameterSchemaJson,
            LayoutConfigJson = @LayoutConfigJson,
            IsEnabled = @IsEnabled,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @DefinitionId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement PublishDefinition = new(
        "reporting.publish_definition",
        """
        UPDATE fn_reporting_definition
        SET LatestPublishedVersionNumber = @LatestPublishedVersionNumber,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @DefinitionId
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteDefinition = new(
        "reporting.delete_definition",
        """
        DELETE FROM fn_reporting_definition
        WHERE Id = @DefinitionId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteDefinitionVersions = new(
        "reporting.delete_definition_versions",
        """
        DELETE FROM fn_reporting_definition_version
        WHERE DefinitionId = @DefinitionId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertVersion = new(
        "reporting.insert_definition_version",
        """
        INSERT INTO fn_reporting_definition_version
            (Id, DefinitionId, VersionNumber, DataSourceId, QueryPortKey, ParameterSchemaJson,
             LayoutConfigJson, ChangeNote, PublishedByUserId, PublishedAtUtc)
        VALUES
            (@Id, @DefinitionId, @VersionNumber, @DataSourceId, @QueryPortKey, @ParameterSchemaJson,
             @LayoutConfigJson, @ChangeNote, @PublishedByUserId, @PublishedAtUtc)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListVersions = new(
        "reporting.list_definition_versions",
        $"""
        SELECT {VersionColumns}
        FROM fn_reporting_definition_version AS version
        WHERE version.DefinitionId = @DefinitionId
        ORDER BY version.VersionNumber DESC
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindVersionByNumber = new(
        "reporting.find_definition_version_by_number",
        $"""
        SELECT {VersionColumns}
        FROM fn_reporting_definition_version AS version
        WHERE version.DefinitionId = @DefinitionId
          AND version.VersionNumber = @VersionNumber
        """,
        SqlDataScope.HostOnly);
    public static readonly SqlStatement CountSummaries = new("reporting.countsummaries", "SELECT COUNT(1) FROM fn_reporting_definition WHERE (@GroupId IS NULL OR GroupId = @GroupId) AND (@NameContains IS NULL OR Name LIKE @NameContains)", SqlDataScope.HostOnly);
    public static readonly SqlStatement DefinitionExists = new("reporting.definitionexists", "SELECT COUNT(1) FROM fn_reporting_definition WHERE Id = @DefinitionId", SqlDataScope.HostOnly);
    public static readonly SqlStatement CountVersionSummaries = new("reporting.countversionsummaries", "SELECT COUNT(1) FROM fn_reporting_definition_version WHERE DefinitionId = @DefinitionId", SqlDataScope.HostOnly);
    public static readonly SqlStatement ListSummariesSqlServer = new(
        "reporting.definition_summaries.sqlserver",
        """
        SELECT Id, GroupId, DataSourceId, DefinitionKey, Name, Description, QueryPortKey, '' AS ParameterSchemaJson, '' AS LayoutConfigJson, LatestPublishedVersionNumber, IsEnabled, CreatedAtUtc, UpdatedAtUtc, Version FROM fn_reporting_definition WHERE (@GroupId IS NULL OR GroupId = @GroupId) AND (@NameContains IS NULL OR Name LIKE @NameContains) ORDER BY Name, Id OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement ListSummariesMySql = new(
        "reporting.definition_summaries.mysql",
        """
        SELECT Id, GroupId, DataSourceId, DefinitionKey, Name, Description, QueryPortKey, '' AS ParameterSchemaJson, '' AS LayoutConfigJson, LatestPublishedVersionNumber, IsEnabled, CreatedAtUtc, UpdatedAtUtc, Version FROM fn_reporting_definition WHERE (@GroupId IS NULL OR GroupId = @GroupId) AND (@NameContains IS NULL OR Name LIKE @NameContains) ORDER BY Name, Id LIMIT @PageSize OFFSET @Offset
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement ListVersionSummariesSqlServer = new(
        "reporting.version_summaries.sqlserver",
        """
        SELECT Id, DefinitionId, VersionNumber, DataSourceId, QueryPortKey, '' AS ParameterSchemaJson, '' AS LayoutConfigJson, ChangeNote, PublishedByUserId, PublishedAtUtc FROM fn_reporting_definition_version WHERE DefinitionId = @DefinitionId ORDER BY VersionNumber DESC, Id DESC OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """, SqlDataScope.HostOnly);
    public static readonly SqlStatement ListVersionSummariesMySql = new(
        "reporting.version_summaries.mysql",
        """
        SELECT Id, DefinitionId, VersionNumber, DataSourceId, QueryPortKey, '' AS ParameterSchemaJson, '' AS LayoutConfigJson, ChangeNote, PublishedByUserId, PublishedAtUtc FROM fn_reporting_definition_version WHERE DefinitionId = @DefinitionId ORDER BY VersionNumber DESC, Id DESC LIMIT @PageSize OFFSET @Offset
        """, SqlDataScope.HostOnly);

    /// <summary>同一往返返回报表定义总数与当前页。</summary>
    public static readonly SqlStatement PageSummariesSqlServer = new(
        "reporting.page_definition_summaries.sql_server",
        CountSummaries.Text.TrimEnd() + ";\n" + ListSummariesSqlServer.Text,
        SqlDataScope.HostOnly);

    /// <summary>同一往返返回报表定义总数与当前页。</summary>
    public static readonly SqlStatement PageSummariesMySql = new(
        "reporting.page_definition_summaries.mysql",
        CountSummaries.Text.TrimEnd() + ";\n" + ListSummariesMySql.Text,
        SqlDataScope.HostOnly);

    /// <summary>同一往返返回报表定义版本总数与当前页。</summary>
    public static readonly SqlStatement PageVersionSummariesSqlServer = new(
        "reporting.page_definition_version_summaries.sql_server",
        CountVersionSummaries.Text.TrimEnd() + ";\n" + ListVersionSummariesSqlServer.Text,
        SqlDataScope.HostOnly);

    /// <summary>同一往返返回报表定义版本总数与当前页。</summary>
    public static readonly SqlStatement PageVersionSummariesMySql = new(
        "reporting.page_definition_version_summaries.mysql",
        CountVersionSummaries.Text.TrimEnd() + ";\n" + ListVersionSummariesMySql.Text,
        SqlDataScope.HostOnly);
}
