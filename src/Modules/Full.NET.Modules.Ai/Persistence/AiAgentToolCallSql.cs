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

    private const string ScopeClause = """
        (@ScopeTenantId IS NULL OR auditRow.TenantId = @ScopeTenantId)
          AND (@FilterTenantId IS NULL OR auditRow.TenantId = @FilterTenantId)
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

    public static readonly string ListCallsSqlServer = $"""
        SELECT {Columns}
        FROM fn_ai_agent_tool_call AS auditRow
        WHERE {ScopeClause}
        ORDER BY auditRow.CreatedAtUtc DESC, auditRow.Id DESC
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """;

    public static readonly string CountCallsSqlServer = $"""
        SELECT COUNT(1)
        FROM fn_ai_agent_tool_call AS auditRow
        WHERE {ScopeClause}
        """;

    public static readonly string ListCallsMySql = $"""
        SELECT {Columns}
        FROM fn_ai_agent_tool_call AS auditRow
        WHERE {ScopeClause}
        ORDER BY auditRow.CreatedAtUtc DESC, auditRow.Id DESC
        LIMIT @PageSize OFFSET @Offset
        """;

    public static readonly string CountCallsMySql = $"""
        SELECT COUNT(1)
        FROM fn_ai_agent_tool_call AS auditRow
        WHERE {ScopeClause}
        """;
}
