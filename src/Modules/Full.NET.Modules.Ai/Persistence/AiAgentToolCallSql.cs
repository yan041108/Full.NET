using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Ai.Persistence;

/// <summary>Agent Tool 调用审计 SQL。</summary>
internal static class AiAgentToolCallSql
{
    // CALL 在 MySQL 中是保留字，双库的投影、筛选和排序共用明确的审计行别名。
    private const string Columns = """
        auditRow.Id,
                  auditRow.TenantId,
                  auditRow.ActorUserId,
                  auditRow.ToolName,
                  auditRow.PermissionCode,
                  auditRow.StatusKey,
                  auditRow.DurationMs,
                  auditRow.InputSummary,
                  auditRow.OutputSummary,
                  auditRow.ErrorCode,
                  auditRow.TraceId,
                  auditRow.RunId,
                  auditRow.ArgumentsHash,
                  auditRow.ApprovalId,
                  auditRow.CreatedAtUtc
        """;

    private const string Filters = """
        (@FilterTenantId IS NULL OR auditRow.TenantId = @FilterTenantId)
          AND (@ToolName IS NULL OR auditRow.ToolName = @ToolName)
          AND (@StatusKey IS NULL OR auditRow.StatusKey = @StatusKey)
        """;

    public static readonly SqlStatement InsertCall = new(
        "ai.insert_agent_tool_call",
        """
        INSERT INTO fn_ai_agent_tool_call
            (Id, TenantId, ActorUserId, ToolName, PermissionCode, StatusKey, DurationMs,
             InputSummary, OutputSummary, ErrorCode, TraceId, RunId, StepId, ArgumentsHash,
             ApprovalId, ReceiptId, CreatedAtUtc, CorrelationJson)
        VALUES
            (@Id, @TenantId, @ActorUserId, @ToolName, @PermissionCode, @StatusKey, @DurationMs,
             @InputSummary, @OutputSummary, @ErrorCode, @TraceId, @RunId, @StepId, @ArgumentsHash,
             @ApprovalId, @ReceiptId, @CreatedAtUtc, @CorrelationJson)
        """,
        SqlDataScope.Global);

    // Host 审计允许按租户筛选，租户页还须由执行器强制注入自身 TenantId。
    private const string HostCalls = " FROM fn_ai_agent_tool_call AS auditRow WHERE " + Filters;
    private const string TenantCalls = " FROM fn_ai_agent_tool_call AS auditRow WHERE auditRow.TenantId = @TenantId AND " + Filters;
    private const string Order = " ORDER BY auditRow.CreatedAtUtc DESC, auditRow.Id DESC";
    private const string ServerPage = " OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";
    private const string MySqlPage = " LIMIT @PageSize OFFSET @Offset";
    private const string HostBatch = "SELECT COUNT(1)" + HostCalls + ";\nSELECT " + Columns + HostCalls + Order;
    private const string TenantBatch = "SELECT COUNT(1)" + TenantCalls + ";\nSELECT " + Columns + TenantCalls + Order;

    public static readonly SqlStatement HostSqlServer = new("ai.agent_calls.host.sql_server", HostBatch + ServerPage, SqlDataScope.HostOnly);
    public static readonly SqlStatement HostMySql = new("ai.agent_calls.host.mysql", HostBatch + MySqlPage, SqlDataScope.HostOnly);
    public static readonly SqlStatement TenantSqlServer = new("ai.agent_calls.tenant.sql_server", TenantBatch + ServerPage,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    public static readonly SqlStatement TenantMySql = new("ai.agent_calls.tenant.mysql", TenantBatch + MySqlPage,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
}
