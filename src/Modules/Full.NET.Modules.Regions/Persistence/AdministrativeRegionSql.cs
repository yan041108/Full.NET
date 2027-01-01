using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Regions.Persistence;

/// <summary>
/// 行政区域与数据集清单的 Dapper SQL 语句集，全部使用 <see cref="SqlDataScope.HostOnly"/>。
/// </summary>
internal static class AdministrativeRegionSql
{
    private const string Projection = """
        Id, ParentId, Code, Name, ShortName, MergerName, ZipCode, CityCode, Level,
        RegionType, PinYin, Longitude, Latitude, DisplayOrder, Remark,
        CreatedAtUtc, UpdatedAtUtc, Version
        """;

    private const string ListWhereClause = """
        (@ParentId IS NULL OR ParentId = @ParentId)
          AND (@Name IS NULL OR Name LIKE @NamePattern)
          AND (@Code IS NULL OR Code LIKE @CodePattern)
          AND (@Level IS NULL OR Level = @Level)
        """;

    public static readonly SqlStatement GetTreeRevision = new(
        "regions.tree_revision.get",
        "SELECT Revision FROM fn_regions_tree_revision",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement LockTreeRevisionSqlServer = new(
        "regions.tree_revision.lock.sql_server",
        "SELECT Revision FROM fn_regions_tree_revision WITH (UPDLOCK, HOLDLOCK)",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement LockTreeRevisionForUpdate = new(
        "regions.tree_revision.lock.for_update",
        "SELECT Revision FROM fn_regions_tree_revision FOR UPDATE",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement AdvanceTreeRevision = new(
        "regions.tree_revision.advance",
        "UPDATE fn_regions_tree_revision SET Revision = Revision + 1 WHERE Revision > 0",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement TryAdvanceTreeRevision = new(
        "regions.tree_revision.try_advance",
        "UPDATE fn_regions_tree_revision SET Revision = Revision + 1 WHERE Revision = @Revision",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement CountDatasetVersion = new(
        "regions.dataset_manifest.count_version",
        "SELECT COUNT(*) FROM fn_regions_dataset_manifest WHERE DatasetKey = @DatasetKey AND DatasetVersion = @DatasetVersion",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListImportSnapshot = new(
        "regions.administrative_region.list_import_snapshot",
        $"SELECT {Projection} FROM fn_regions_administrative_region",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListSqlServer = new(
        "regions.administrative_region.list.sql_server",
        $"""
        SELECT {Projection}
        FROM fn_regions_administrative_region
        WHERE {ListWhereClause}
        ORDER BY DisplayOrder, Name, Code, Id
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListMySql = new(
        "regions.administrative_region.list.mysql",
        $"""
        SELECT {Projection}
        FROM fn_regions_administrative_region
        WHERE {ListWhereClause}
        ORDER BY DisplayOrder, Name, Code, Id
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Count = new(
        "regions.administrative_region.count",
        $"""
        SELECT COUNT(*)
        FROM fn_regions_administrative_region
        WHERE {ListWhereClause}
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindById = new(
        "regions.administrative_region.find_by_id",
        $"""
        SELECT {Projection}
        FROM fn_regions_administrative_region
        WHERE Id = @Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindByCode = new(
        "regions.administrative_region.find_by_code",
        $"""
        SELECT {Projection}
        FROM fn_regions_administrative_region
        WHERE Code = @Code
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListChildren = new(
        "regions.administrative_region.list_children",
        """
        SELECT region.Id, region.ParentId, region.Code, region.Name, region.Level, region.DisplayOrder,
               CASE WHEN EXISTS (
                   SELECT 1
                   FROM fn_regions_administrative_region AS child
                   WHERE child.ParentId = region.Id
               ) THEN 1 ELSE 0 END AS ChildCount
        FROM fn_regions_administrative_region AS region
        WHERE ((@ParentId IS NULL AND region.ParentId IS NULL) OR region.ParentId = @ParentId)
        ORDER BY region.DisplayOrder, region.Name, region.Code, region.Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement TreeSqlServer = new(
        "regions.administrative_region.tree.sql_server",
        CreateTreeText(false),
        SqlDataScope.HostOnly);
    public static readonly SqlStatement TreeMySql = new(
        "regions.administrative_region.tree.mysql",
        CreateTreeText(true),
        SqlDataScope.HostOnly);

    /// <summary>分布式库在递归结果上探测节点预算，递归成员仅应用深度谓词。</summary>
    public static readonly SqlStatement TreeDistributed = new(
        "regions.administrative_region.tree.distributed",
        CreateTreeText(mysql: true, outerLimit: true),
        SqlDataScope.HostOnly);

    // 局部请求仅遍历子树；MySQL 在递归阶段截断，SQL Server 用 TOP 提前结束读取。
    // 不在 SQL 中排序整棵树：服务仅在未超限时按各层排序，避免为拒绝大树仍遍历、排序全部节点。
    private static string CreateTreeText(bool mysql, bool outerLimit = false) =>
        "WITH " + (mysql ? "RECURSIVE " : "") + "RegionTree AS ("
        + "SELECT Id, ParentId, Code, Name, Level, DisplayOrder, 1 AS Depth "
        + "FROM fn_regions_administrative_region WHERE "
        + "((@ParentId IS NULL AND ParentId IS NULL) OR ParentId=@ParentId) "
        + "UNION ALL SELECT child.Id, child.ParentId, child.Code, child.Name, child.Level, child.DisplayOrder, parent.Depth+1 "
        + "FROM fn_regions_administrative_region child INNER JOIN RegionTree parent ON child.ParentId=parent.Id "
        + "WHERE parent.Depth < @MaxDepth" + (mysql && !outerLimit ? " LIMIT @MaxNodes" : "") + ") "
        + "SELECT " + (mysql ? "" : "TOP (@MaxNodes) ")
        + "Id, ParentId, Code, Name, Level, DisplayOrder FROM RegionTree" + (outerLimit ? " LIMIT @MaxNodes" : "");

    public static readonly SqlStatement ListParentLinks = new(
        "regions.administrative_region.list_parent_links",
        """
        SELECT Id, ParentId
        FROM fn_regions_administrative_region
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListCodeLinks = new(
        "regions.administrative_region.list_code_links",
        """
        SELECT region.Id, region.Code, parent.Code AS ParentCode
        FROM fn_regions_administrative_region AS region
        LEFT JOIN fn_regions_administrative_region AS parent
          ON parent.Id = region.ParentId
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Insert = new(
        "regions.administrative_region.insert",
        """
        INSERT INTO fn_regions_administrative_region
            (Id, ParentId, Code, Name, ShortName, MergerName, ZipCode, CityCode, Level,
             RegionType, PinYin, Longitude, Latitude, DisplayOrder, Remark,
             CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @ParentId, @Code, @Name, @ShortName, @MergerName, @ZipCode, @CityCode, @Level,
             @RegionType, @PinYin, @Longitude, @Latitude, @DisplayOrder, @Remark,
             @CreatedAtUtc, NULL, @Version)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement Update = new(
        "regions.administrative_region.update",
        """
        UPDATE fn_regions_administrative_region
        SET ParentId = @ParentId,
            Name = @Name,
            ShortName = @ShortName,
            MergerName = @MergerName,
            ZipCode = @ZipCode,
            CityCode = @CityCode,
            Level = @Level,
            RegionType = @RegionType,
            PinYin = @PinYin,
            Longitude = @Longitude,
            Latitude = @Latitude,
            DisplayOrder = @DisplayOrder,
            Remark = @Remark,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateImport = new(
        "regions.administrative_region.update_import",
        """
        UPDATE fn_regions_administrative_region
        SET ParentId = @ParentId,
            Name = @Name,
            ShortName = @ShortName,
            MergerName = @MergerName,
            ZipCode = @ZipCode,
            CityCode = @CityCode,
            Level = @Level,
            RegionType = @RegionType,
            PinYin = @PinYin,
            Longitude = @Longitude,
            Latitude = @Latitude,
            DisplayOrder = @DisplayOrder,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteSubtreeSqlServer = new(
        "regions.administrative_region.delete_subtree.sql_server",
        """
        WITH descendants AS (
            SELECT Id
            FROM fn_regions_administrative_region
            WHERE Id = @Id
            UNION ALL
            SELECT child.Id
            FROM fn_regions_administrative_region AS child
            INNER JOIN descendants AS parent ON child.ParentId = parent.Id
        )
        DELETE FROM fn_regions_administrative_region
        WHERE Id IN (SELECT Id FROM descendants)
          AND EXISTS (
              SELECT 1
              FROM fn_regions_administrative_region AS root
              WHERE root.Id = @Id AND root.Version = @Version
          )
        """,
        SqlDataScope.HostOnly);

    // InnoDB 逐行校验自引用外键。每轮只删除当前没有子节点的后代，根节点留到最后校验版本。
    public static readonly SqlStatement DeleteSubtreeLeavesMySql = new(
        "regions.administrative_region.delete_subtree_leaves.mysql",
        """
        WITH RECURSIVE descendants AS (
            SELECT Id
            FROM fn_regions_administrative_region
            WHERE Id = @Id AND Version = @Version
            UNION ALL
            SELECT child.Id
            FROM fn_regions_administrative_region AS child
            INNER JOIN descendants AS parent ON child.ParentId = parent.Id
        )
        DELETE target
        FROM fn_regions_administrative_region AS target
        INNER JOIN descendants AS subtree ON subtree.Id = target.Id
        LEFT JOIN fn_regions_administrative_region AS child ON child.ParentId = target.Id
        WHERE target.Id <> @Id AND child.Id IS NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteSubtreeRootMySql = new(
        "regions.administrative_region.delete_subtree_root.mysql",
        """
        DELETE FROM fn_regions_administrative_region
        WHERE Id = @Id AND Version = @Version
        """,
        SqlDataScope.HostOnly);

    /// <summary>在树版本锁内确定待删除的后代，根节点保留至最后按版本删除。</summary>
    public static readonly SqlStatement ListDescendantCodesDistributed = new(
        "regions.administrative_region.list_descendant_codes.distributed",
        """
        WITH RECURSIVE descendants AS (
            SELECT Id, Code FROM fn_regions_administrative_region WHERE Id = @Id AND Version = @Version
            UNION ALL
            SELECT child.Id, child.Code
            FROM fn_regions_administrative_region child INNER JOIN descendants parent ON child.ParentId = parent.Id
        )
        SELECT Code FROM descendants WHERE Id <> @Id
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement DetachParentsByCodes = new(
        "regions.administrative_region.detach_parents_by_codes",
        """
        UPDATE fn_regions_administrative_region
        SET ParentId = NULL
        WHERE Code IN @Codes AND ParentId IS NOT NULL
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteByCodes = new(
        "regions.administrative_region.delete_by_codes",
        """
        DELETE FROM fn_regions_administrative_region
        WHERE Code IN @Codes
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertManifest = new(
        "regions.dataset_manifest.insert",
        """
        INSERT INTO fn_regions_dataset_manifest
            (Id, DatasetKey, DatasetVersion, SourceDigest, RecordCount, AppliedAtUtc, AppliedByUserId)
        VALUES
            (@Id, @DatasetKey, @DatasetVersion, @SourceDigest, @RecordCount, @AppliedAtUtc, @AppliedByUserId)
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindLatestManifest = new(
        "regions.dataset_manifest.find_latest",
        """
        SELECT TOP (1)
            Id, DatasetKey, DatasetVersion, SourceDigest, RecordCount, AppliedAtUtc, AppliedByUserId
        FROM fn_regions_dataset_manifest
        WHERE DatasetKey = @DatasetKey
        ORDER BY AppliedAtUtc DESC, Id DESC
        """,
        SqlDataScope.HostOnly);

    public static readonly SqlStatement FindLatestManifestMySql = new(
        "regions.dataset_manifest.find_latest.mysql",
        """
        SELECT Id, DatasetKey, DatasetVersion, SourceDigest, RecordCount, AppliedAtUtc, AppliedByUserId
        FROM fn_regions_dataset_manifest
        WHERE DatasetKey = @DatasetKey
        ORDER BY AppliedAtUtc DESC, Id
        LIMIT 1
        """,
        SqlDataScope.HostOnly);
}
