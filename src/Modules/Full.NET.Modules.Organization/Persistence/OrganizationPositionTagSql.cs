using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Organization.Persistence;

/// <summary>职位隶属聚合内的标签，读写始终按当前租户与任职标识限定。</summary>
internal sealed record OrganizationPositionTagRow(Guid AssignmentId, string TagName);

internal static class OrganizationPositionTagSql
{
    public static readonly SqlStatement List = new("organization.position_tags.list", """
        SELECT AssignmentId, TagName FROM fn_organization_position_tag
        WHERE TenantId=@TenantId AND AssignmentId IN @AssignmentIds
        ORDER BY AssignmentId, TagName
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement Clear = new("organization.position_tags.clear", """
        DELETE FROM fn_organization_position_tag WHERE TenantId=@TenantId AND AssignmentId=@AssignmentId
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement Insert = new("organization.position_tags.insert", """
        INSERT INTO fn_organization_position_tag (Id, TenantId, AssignmentId, TagName)
        VALUES (@Id, @TenantId, @AssignmentId, @TagName)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private const string ActiveAssignments = """
        FROM fn_organization_position_tag AS tag
        INNER JOIN fn_organization_user_position AS membership ON membership.Id=tag.AssignmentId AND membership.TenantId=tag.TenantId AND membership.IsActive=1
        INNER JOIN fn_organization_position AS positionObject ON positionObject.Id=membership.PositionId AND positionObject.TenantId=tag.TenantId AND positionObject.IsActive=1
        LEFT JOIN fn_organization_unit AS unit ON unit.Id=positionObject.UnitId AND unit.TenantId=tag.TenantId AND unit.IsActive=1
        WHERE tag.TenantId=@TenantId AND tag.TagName=@TagName AND (positionObject.UnitId IS NULL OR unit.Id IS NOT NULL)
        """;

    // 先合并同一用户的多个任职，第二十一人仅用于超限拒绝，禁止截断名单后继续。
    public static readonly SqlStatement Members = new("organization.workflow.tag_members",
        "SELECT ranked.UserId FROM (SELECT members.UserId, ROW_NUMBER() OVER (ORDER BY members.UserId) AS RowNumber " +
        "FROM (SELECT DISTINCT membership.UserId " + ActiveAssignments + ") AS members) AS ranked " +
        "WHERE ranked.RowNumber<=21 ORDER BY ranked.UserId", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement IsMember = new("organization.workflow.is_tag_member",
        "SELECT COUNT(1) " + ActiveAssignments + " AND membership.UserId=@UserId",
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
