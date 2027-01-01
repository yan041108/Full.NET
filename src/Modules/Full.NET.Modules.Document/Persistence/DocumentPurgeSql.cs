using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Document.Persistence;

/// <summary>永久删除的关联行按固定清单有界清理，避免访问日志或分享历史形成无界末尾事务。</summary>
internal static class DocumentPurgeSql
{
    // 标识符只能来自编译期清单；保留操作者的唯一 ACL 到根删除，下一批仍能重新授权。
    // 每条清理语句必须是静态字段，禁止在列表初始化或 LINQ 投影中构造 SqlStatement。
    internal static readonly SqlStatement PurgeAttemptSqlServer = new(
        "document.host_recycle_bin.purge_attempt.sqlserver", "DELETE TOP (100) FROM fn_document_preview_attempt WHERE TaskId IN (SELECT Id FROM fn_document_preview_task WHERE DocumentItemId = @DocumentItemId)", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgePreviewTaskSqlServer = new(
        "document.host_recycle_bin.purge_preview_task.sql_server", "DELETE TOP (100) FROM fn_document_preview_task WHERE DocumentItemId = @DocumentItemId", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeAccessLogSqlServer = new(
        "document.host_recycle_bin.purge_access_log.sql_server", "DELETE TOP (100) FROM fn_document_access_log WHERE DocumentItemId = @DocumentItemId", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeTagAssignmentSqlServer = new(
        "document.host_recycle_bin.purge_tag_assignment.sql_server", "DELETE TOP (100) FROM fn_document_tag_assignment WHERE DocumentItemId = @DocumentItemId", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeVersionDeletionAuditSqlServer = new(
        "document.host_recycle_bin.purge_version_deletion_audit.sql_server", "DELETE TOP (100) FROM fn_document_version_deletion_audit WHERE DocumentItemId = @DocumentItemId", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeShareSessionSqlServer = new(
        "document.host_recycle_bin.purge_share_session.sql_server", "DELETE TOP (100) FROM fn_document_share_session WHERE DocumentId = @DocumentItemId", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeVersionOperationSqlServer = new(
        "document.host_recycle_bin.purge_version_operation.sql_server", "DELETE TOP (100) FROM fn_document_version_operation WHERE DocumentId = @DocumentItemId", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgePermissionSqlServer = new(
        "document.host_recycle_bin.purge_permission.sql_server", "DELETE TOP (100) FROM fn_document_permission WHERE DocumentId = @DocumentItemId AND UserId <> @ActorUserId", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeShareSqlServer = new(
        "document.host_recycle_bin.purge_share.sql_server", "DELETE TOP (100) FROM fn_document_share WHERE DocumentId = @DocumentItemId", SqlDataScope.HostOnly);

    internal static readonly SqlStatement PurgeAttemptMySql = new(
        "document.host_recycle_bin.purge_attempt.mysql", "DELETE FROM fn_document_preview_attempt WHERE TaskId IN (SELECT Id FROM fn_document_preview_task WHERE DocumentItemId = @DocumentItemId) LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgePreviewTaskMySql = new(
        "document.host_recycle_bin.purge_preview_task.my_sql", "DELETE FROM fn_document_preview_task WHERE DocumentItemId = @DocumentItemId LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeAccessLogMySql = new(
        "document.host_recycle_bin.purge_access_log.my_sql", "DELETE FROM fn_document_access_log WHERE DocumentItemId = @DocumentItemId LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeTagAssignmentMySql = new(
        "document.host_recycle_bin.purge_tag_assignment.my_sql", "DELETE FROM fn_document_tag_assignment WHERE DocumentItemId = @DocumentItemId LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeVersionDeletionAuditMySql = new(
        "document.host_recycle_bin.purge_version_deletion_audit.my_sql", "DELETE FROM fn_document_version_deletion_audit WHERE DocumentItemId = @DocumentItemId LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeShareSessionMySql = new(
        "document.host_recycle_bin.purge_share_session.my_sql", "DELETE FROM fn_document_share_session WHERE DocumentId = @DocumentItemId LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeVersionOperationMySql = new(
        "document.host_recycle_bin.purge_version_operation.my_sql", "DELETE FROM fn_document_version_operation WHERE DocumentId = @DocumentItemId LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgePermissionMySql = new(
        "document.host_recycle_bin.purge_permission.my_sql", "DELETE FROM fn_document_permission WHERE DocumentId = @DocumentItemId AND UserId <> @ActorUserId LIMIT 100", SqlDataScope.HostOnly);
    internal static readonly SqlStatement PurgeShareMySql = new(
        "document.host_recycle_bin.purge_share.my_sql", "DELETE FROM fn_document_share WHERE DocumentId = @DocumentItemId LIMIT 100", SqlDataScope.HostOnly);

    internal static IReadOnlyList<SqlStatement> Select(DatabaseProvider provider) => provider switch
    {
        DatabaseProvider.SqlServer => SqlServer,
        DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle
            or DatabaseProvider.TiDb or DatabaseProvider.OceanBase => MySql,
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "未登记文档回收站清理方言。"),
    };

    internal static readonly IReadOnlyList<SqlStatement> SqlServer =
    [
        PurgeAttemptSqlServer, PurgePreviewTaskSqlServer, PurgeAccessLogSqlServer, PurgeTagAssignmentSqlServer,
        PurgeVersionDeletionAuditSqlServer, PurgeShareSessionSqlServer, PurgeVersionOperationSqlServer,
        PurgePermissionSqlServer, PurgeShareSqlServer,
    ];
    internal static readonly IReadOnlyList<SqlStatement> MySql =
    [
        PurgeAttemptMySql, PurgePreviewTaskMySql, PurgeAccessLogMySql, PurgeTagAssignmentMySql,
        PurgeVersionDeletionAuditMySql, PurgeShareSessionMySql, PurgeVersionOperationMySql,
        PurgePermissionMySql, PurgeShareMySql,
    ];
}
