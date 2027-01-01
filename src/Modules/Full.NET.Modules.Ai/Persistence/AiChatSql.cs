using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Ai.Persistence;

/// <summary>AI 聊天会话与消息 SQL。</summary>
internal static class AiChatSql
{
    private const string SessionColumns = """
        session.Id,
                  session.TenantId,
                  session.OwnerUserId,
                  session.ModelConfigId,
                  session.ModelName,
                  session.Title,
                  session.MessageCount,
                  session.LastMessageAtUtc,
                  session.IsGenerating,
                  session.CreatedAtUtc,
                  session.UpdatedAtUtc,
                  session.Version,
                  session.GenerationId,
                  session.GenerationExpiresAtUtc,
                  session.GenerationCancellationRequested
        """;

    private const string MessageColumns = """
        message.Id,
                  message.SessionId,
                  message.RoleKey,
                  message.Content,
                  message.StatusKey,
                  message.PromptTokens,
                  message.CompletionTokens,
                  message.CreatedAtUtc,
                  message.IsKnowledgeAnswer,
                  message.KnowledgeLineage
        """;

    private const string OwnerScopeClause = """
        session.OwnerUserId = @OwnerUserId
          AND (
            (@ScopeTenantId IS NULL AND session.TenantId IS NULL)
            OR session.TenantId = @ScopeTenantId
          )
        """;

    public static readonly SqlStatement InsertSession = new(
        "ai.insert_chat_session",
        """
        INSERT INTO fn_ai_chat_session
            (Id, TenantId, OwnerUserId, ModelConfigId, ModelName, Title, MessageCount,
             LastMessageAtUtc, IsGenerating, CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @OwnerUserId, @ModelConfigId, @ModelName, @Title, 0,
             NULL, 0, @CreatedAtUtc, NULL, 1)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindSessionById = new(
        "ai.find_chat_session_by_id",
        $"""
        SELECT {SessionColumns}
        FROM fn_ai_chat_session AS session
        WHERE session.Id = @SessionId
          AND {OwnerScopeClause}
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement UpdateSessionTitle = new(
        "ai.update_chat_session_title",
        $"""
        UPDATE fn_ai_chat_session
        SET Title = @Title,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @SessionId
          AND OwnerUserId = @OwnerUserId
          AND Version = @Version
          AND (
            (@ScopeTenantId IS NULL AND TenantId IS NULL)
            OR TenantId = @ScopeTenantId
          )
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement DeleteSession = new(
        "ai.delete_chat_session",
        $"""
        DELETE FROM fn_ai_chat_session
        WHERE Id = @SessionId
          AND OwnerUserId = @OwnerUserId
          AND (
            (@ScopeTenantId IS NULL AND TenantId IS NULL)
            OR TenantId = @ScopeTenantId
          )
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement DeleteMessagesBySession = new(
        "ai.delete_chat_messages_by_session",
        """
        DELETE FROM fn_ai_chat_message
        WHERE SessionId = @SessionId
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement TouchSessionAfterMessage = new(
        "ai.touch_chat_session_after_message",
        """
        UPDATE fn_ai_chat_session
        SET MessageCount = MessageCount + @MessageDelta,
            LastMessageAtUtc = @LastMessageAtUtc,
            Title = CASE WHEN @ReplaceTitle = 1 THEN @Title ELSE Title END,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @SessionId AND GenerationId = @GenerationId AND OwnerUserId = @OwnerUserId
          AND ((@ScopeTenantId IS NULL AND TenantId IS NULL) OR TenantId = @ScopeTenantId)
        """,
        SqlDataScope.Global);

    private const string HostSessions = " FROM fn_ai_chat_session AS session WHERE session.OwnerUserId = @OwnerUserId AND session.TenantId IS NULL";
    private const string TenantSessions = " FROM fn_ai_chat_session AS session WHERE session.OwnerUserId = @OwnerUserId AND session.TenantId = @TenantId";
    private const string SessionOrder = " ORDER BY session.UpdatedAtUtc DESC, session.CreatedAtUtc DESC, session.Id";
    private const string ServerPage = " OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY";
    private const string MySqlPage = " LIMIT @PageSize OFFSET @Offset";

    private const string HostPage = "SELECT COUNT(1)" + HostSessions + ";\nSELECT " + SessionColumns + HostSessions + SessionOrder;
    private const string TenantPage = "SELECT COUNT(1)" + TenantSessions + ";\nSELECT " + SessionColumns + TenantSessions + SessionOrder;
    public static readonly SqlStatement HostSessionsSqlServer = new(
        "ai.chat_sessions.list.host.sql_server", HostPage + ServerPage, SqlDataScope.HostOnly);
    public static readonly SqlStatement HostSessionsMySql = new(
        "ai.chat_sessions.list.host.mysql", HostPage + MySqlPage, SqlDataScope.HostOnly);
    public static readonly SqlStatement TenantSessionsSqlServer = new(
        "ai.chat_sessions.list.tenant.sql_server", TenantPage + ServerPage,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    public static readonly SqlStatement TenantSessionsMySql = new(
        "ai.chat_sessions.list.tenant.mysql", TenantPage + MySqlPage,
        SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public static readonly SqlStatement InsertMessage = new(
        "ai.insert_chat_message",
        """
        INSERT INTO fn_ai_chat_message
            (Id, SessionId, RoleKey, Content, StatusKey, PromptTokens, CompletionTokens, CreatedAtUtc)
        VALUES
            (@Id, @SessionId, @RoleKey, @Content, @StatusKey, @PromptTokens, @CompletionTokens, @CreatedAtUtc)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement UpdateMessage = new(
        "ai.update_chat_message",
        """
        UPDATE fn_ai_chat_message
        SET Content = @Content,
            StatusKey = @StatusKey,
            PromptTokens = @PromptTokens,
            CompletionTokens = @CompletionTokens
        WHERE Id = @MessageId
          AND SessionId = @SessionId
          AND EXISTS (SELECT 1 FROM fn_ai_chat_session
                      WHERE Id = @SessionId AND GenerationId = @GenerationId
                        AND (@RequiresLiveLease = 0 OR (IsGenerating = 1
                             AND GenerationCancellationRequested = 0 AND GenerationExpiresAtUtc > @Now)))
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListMessagesBySession = new(
        "ai.list_chat_messages_by_session",
        $"""
        SELECT {MessageColumns}
        FROM fn_ai_chat_message AS message
        WHERE message.SessionId = @SessionId
        ORDER BY message.CreatedAtUtc ASC, message.Id
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListMessageWindowSqlServer = new(
        "ai.chat.message_window.sqlserver",
        $"""
        SELECT {MessageColumns}
        FROM fn_ai_chat_message AS message
        WHERE message.SessionId = @SessionId
          AND (@HasBefore = 0 OR message.CreatedAtUtc < @BeforeCreatedAtUtc
               OR (message.CreatedAtUtc = @BeforeCreatedAtUtc AND message.Id < @BeforeMessageId))
        ORDER BY message.CreatedAtUtc DESC, message.Id DESC
        OFFSET 0 ROWS FETCH NEXT @Take ROWS ONLY
        """, SqlDataScope.Global);

    public static readonly SqlStatement ListMessageWindowMySql = new(
        "ai.chat.message_window.mysql",
        $"""
        SELECT {MessageColumns}
        FROM fn_ai_chat_message AS message
        WHERE message.SessionId = @SessionId
          AND (@HasBefore = 0 OR message.CreatedAtUtc < @BeforeCreatedAtUtc
               OR (message.CreatedAtUtc = @BeforeCreatedAtUtc AND message.Id < @BeforeMessageId))
        ORDER BY message.CreatedAtUtc DESC, message.Id DESC
        LIMIT @Take
        """, SqlDataScope.Global);

    public static readonly SqlStatement ListRecentMessagesForModel = new(
        "ai.list_recent_chat_messages_for_model",
        $"""
        SELECT {MessageColumns}
        FROM fn_ai_chat_message AS message
        WHERE message.SessionId = @SessionId
          AND message.StatusKey IN ('completed', 'cancelled')
          AND message.IsKnowledgeAnswer = 0 AND message.KnowledgeLineage IS NULL
        ORDER BY message.CreatedAtUtc DESC, message.Id DESC
        OFFSET 0 ROWS FETCH NEXT @Take ROWS ONLY
        """,
        SqlDataScope.Global);

    public static readonly string ListRecentMessagesForModelMySql = $"""
        SELECT {MessageColumns}
        FROM fn_ai_chat_message AS message
        WHERE message.SessionId = @SessionId
          AND message.StatusKey IN ('completed', 'cancelled')
          AND message.IsKnowledgeAnswer = 0 AND message.KnowledgeLineage IS NULL
        ORDER BY message.CreatedAtUtc DESC, message.Id DESC
        LIMIT @Take
        """;
}
