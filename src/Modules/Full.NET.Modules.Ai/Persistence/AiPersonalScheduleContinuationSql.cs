using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Ai.Persistence;

/// <summary>会话内完整且有界的派生身份；超出窗口拒绝，不只按最近模型消息或展示引用核证。</summary>
internal static class AiPersonalScheduleContinuationSql
{
    // 语句必须在静态字段初始化中构造；辅助方法只返回固定 SQL 文本。
    private static string ContinuationSql(bool mysql, bool tenant) =>
        "SELECT " + (mysql ? "" : "TOP (65) ") + "message.Id,message.SessionId,message.RoleKey,'' AS Content,message.StatusKey,"
        + "message.PromptTokens,message.CompletionTokens,message.CreatedAtUtc,message.IsKnowledgeAnswer,message.KnowledgeLineage "
        + "FROM fn_ai_chat_message AS message INNER JOIN fn_ai_chat_session AS session ON session.Id=message.SessionId "
        + "WHERE session.Id=@SessionId AND session.OwnerUserId=@OwnerUserId AND "
        + (tenant ? "session.TenantId=@TenantId" : "session.TenantId IS NULL")
        + " AND message.RoleKey='assistant' AND message.StatusKey='completed' AND (message.IsKnowledgeAnswer=1 OR message.KnowledgeLineage IS NOT NULL) "
        + "ORDER BY message.CreatedAtUtc DESC,message.Id DESC" + (mysql ? " LIMIT 65" : "");
    private static readonly SqlStatement SqlServerHost = new("ai.personal_schedule_continuation.sqlserver_host", ContinuationSql(false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement SqlServerTenant = new("ai.personal_schedule_continuation.sqlserver_tenant", ContinuationSql(false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MySqlHost = new("ai.personal_schedule_continuation.mysql_host", ContinuationSql(true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement MySqlTenant = new("ai.personal_schedule_continuation.mysql_tenant", ContinuationSql(true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    internal static SqlStatement For(DatabaseProvider provider, bool tenant) => provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle ? tenant ? MySqlTenant : MySqlHost : tenant ? SqlServerTenant : SqlServerHost;
}
