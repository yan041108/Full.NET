using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Ai.Persistence;

/// <summary>本模块根锁、不可变修订和最终完整来源复核；Provider 仅改变固定方言，不拼接客户端值。</summary>
internal static class AiKnowledgeEvaluationSql
{
    private const string Columns = "d.Id,d.KnowledgeBaseId,d.TenantId,d.CreatedById,d.RequestKey AS CreateRequestKey,d.CreateHash,d.HeadRevisionId,d.HeadRevisionNo,d.Version,d.FootprintJson,d.FootprintHash,"
        + "a.Id AS ApprovalId,a.DecisionKey AS ApprovalState,r.Id AS RevisionId,r.RevisionNo,r.RequestKey,r.RequestHash,r.ContentJson,r.ContentHash,r.SourceJson,r.SourceHash,r.EditorUserId,r.CreatedAtUtc,r.RestoredFromRevisionId";
    private static string Scope(bool scoped, string alias) => scoped ? alias + ".TenantId=@TenantId" : alias + ".TenantId IS NULL";
    private static string From(bool scoped) => " FROM fn_ai_knowledge_evaluation_set AS d INNER JOIN fn_ai_knowledge_base AS k ON k.Id=d.KnowledgeBaseId"
        + " INNER JOIN fn_ai_knowledge_evaluation_revision AS r ON r.SetId=d.Id"
        + " LEFT JOIN fn_ai_knowledge_evaluation_approval AS a ON a.Id=d.ApprovalId AND a.SetId=d.Id AND a.RevisionId=r.Id"
        + " WHERE d.KnowledgeBaseId=@KnowledgeBaseId AND k.IsEnabled=1 AND " + Scope(scoped, "d") + " AND " + Scope(scoped, "k");

    internal static SqlStatement ReadFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "read");
    internal static SqlStatement PageFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "page");
    internal static SqlStatement RevisionFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "revision");
    internal static SqlStatement ReplayFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "replay");
    internal static SqlStatement CreateReplayFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "create_replay");
    internal static SqlStatement LockFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "lock");
    internal static SqlStatement CurrentFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "current");
    internal static SqlStatement CurrentPageFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "current_page");
    internal static SqlStatement InsertFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "insert");
    internal static SqlStatement AppendFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "append");
    internal static SqlStatement AdvanceFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "advance");
    internal static SqlStatement ReviewFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "review");
    internal static SqlStatement ReviewReplayFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "review_replay");
    internal static SqlStatement ApproveFor(DatabaseProvider provider, bool scoped) => Get(provider, scoped, "approve");

    private static SqlStatement Get(DatabaseProvider provider, bool scoped, string operation) => Statements[(provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle, scoped, operation)];

    // 语句必须在静态字段初始化中构造；辅助方法只返回固定 SQL 文本。
    private static string Sql(string purpose, bool mysql, bool scoped)
    {
        var source = From(scoped);
        var audience = " AND " + AiKnowledgeFaqReadSql.AudienceForRoot(mysql, scoped);
        return purpose switch
        {
            "read" => "SELECT " + Columns + source + audience + " AND d.Id=@SetId AND r.Id=d.HeadRevisionId",
            "revision" => "SELECT " + Columns + source + audience + " AND d.Id=@SetId AND r.Id=@RevisionId",
            "replay" => "SELECT " + Columns + source + audience + " AND d.Id=@SetId AND r.RequestKey=@RequestKey",
            "create_replay" => "SELECT " + Columns + source + audience + " AND d.RequestKey=@RequestKey AND r.RevisionNo=1",
            "page" => "SELECT " + (mysql ? "" : "TOP (9) ") + Columns + source + audience
                + " AND r.Id=d.HeadRevisionId AND (@AfterId IS NULL OR d.Id>@AfterId) ORDER BY d.Id" + (mysql ? " LIMIT 9" : ""),
            "lock" => "SELECT k.Id FROM fn_ai_knowledge_base AS k" + (mysql ? "" : " WITH (UPDLOCK,HOLDLOCK)")
                + " WHERE k.Id=@KnowledgeBaseId AND k.IsEnabled=1 AND " + Scope(scoped, "k") + audience + (mysql ? " FOR UPDATE" : ""),
            // 根版本、分类和完整所有权/读者范围在同一条最终 SQL 中绑定；事务内只使用事务前权威端口取得的参数。
            "current" => "SELECT 1" + source + audience
                + " AND d.Id=@SetId AND d.Version=@ExpectedVersion AND d.HeadRevisionId=@ExpectedRevisionId AND d.FootprintHash=@ExpectedFootprintHash"
                + " AND r.Id=@RevisionId AND r.ContentHash=@ContentHash AND r.SourceHash=@SourceHash"
                + " AND k.Version=@KnowledgeVersion AND k.DataClassification=@Classification AND " + Qualified(mysql, scoped),
            "current_page" => CurrentPageSql(mysql, scoped, source, audience),
            "insert" => "INSERT INTO fn_ai_knowledge_evaluation_set (Id,KnowledgeBaseId,TenantId,CreatedById,RequestKey,CreateHash,HeadRevisionId,HeadRevisionNo,Version,FootprintJson,FootprintHash,CreatedAtUtc)"
                + " SELECT @SetId,k.Id," + (scoped ? "@TenantId" : "NULL") + ",@Actor,@RequestKey,@RequestHash,@RevisionId,1,1,@FootprintJson,@FootprintHash,@Now"
                + " FROM fn_ai_knowledge_base AS k WHERE k.Id=@KnowledgeBaseId AND k.OwnerUserId=@Actor AND k.IsEnabled=1 AND " + Scope(scoped, "k")
                + " AND k.Version=@KnowledgeVersion AND k.DataClassification=@Classification AND " + Qualified(mysql, scoped),
            "append" => "INSERT INTO fn_ai_knowledge_evaluation_revision (Id,SetId,RevisionNo,RequestKey,RequestHash,ContentJson,ContentHash,SourceJson,SourceHash,EditorUserId,CreatedAtUtc,RestoredFromRevisionId)"
                + " SELECT @RevisionId,d.Id,@RevisionNo,@RequestKey,@RequestHash,@ContentJson,@ContentHash,@FootprintJson,@FootprintHash,@Actor,@Now,@RestoredFromRevisionId"
                + " FROM fn_ai_knowledge_evaluation_set AS d WHERE d.Id=@SetId AND d.KnowledgeBaseId=@KnowledgeBaseId AND " + Scope(scoped, "d"),
            "advance" => "UPDATE fn_ai_knowledge_evaluation_set SET HeadRevisionId=@RevisionId,HeadRevisionNo=@RevisionNo,Version=Version+1,FootprintJson=@FootprintJson,FootprintHash=@FootprintHash,ApprovalId=NULL"
                + " WHERE Id=@SetId AND KnowledgeBaseId=@KnowledgeBaseId AND " + (scoped ? "TenantId=@TenantId" : "TenantId IS NULL")
                + " AND Version=@ExpectedVersion AND HeadRevisionId=@ExpectedRevisionId AND FootprintHash=@ExpectedFootprintHash",
            "review_replay" => "SELECT a.Id,a.RevisionId,a.RequestHash,a.DecisionKey FROM fn_ai_knowledge_evaluation_approval AS a"
                + " INNER JOIN fn_ai_knowledge_evaluation_set AS d ON d.Id=a.SetId WHERE d.Id=@SetId AND d.KnowledgeBaseId=@KnowledgeBaseId AND "
                + Scope(scoped, "d") + " AND a.RequestKey=@RequestKey",
            "review" => "INSERT INTO fn_ai_knowledge_evaluation_approval (Id,SetId,RevisionId,ReviewerUserId,DecisionKey,RequestKey,RequestHash,CreatedAtUtc)"
                + " SELECT @ApprovalId,d.Id,@RevisionId,@Actor,@Decision,@RequestKey,@RequestHash,@Now FROM fn_ai_knowledge_evaluation_set AS d"
                + " WHERE d.Id=@SetId AND d.KnowledgeBaseId=@KnowledgeBaseId AND " + Scope(scoped, "d")
                + " AND d.Version=@ExpectedVersion AND d.HeadRevisionId=@RevisionId",
            "approve" => "UPDATE fn_ai_knowledge_evaluation_set SET ApprovalId=@ApprovalId,Version=Version+1"
                + " WHERE Id=@SetId AND KnowledgeBaseId=@KnowledgeBaseId AND " + (scoped ? "TenantId=@TenantId" : "TenantId IS NULL")
                + " AND Version=@ExpectedVersion AND HeadRevisionId=@RevisionId AND FootprintHash=@ExpectedFootprintHash",
            _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "未知评测语句用途。"),
        };
    }

    private static string CurrentPageSql(bool mysql, bool scoped, string source, string audience)
    {
        var definitions = new List<string>();
        foreach (var column in new[] { "Id", "HeadRevisionId", "RevisionId" }) definitions.Add(column
            + (mysql ? " CHAR(36) PATH '$." : " uniqueidentifier '$.") + char.ToLowerInvariant(column[0]) + column[1..] + "'");
        definitions.Add(mysql ? "Version INT PATH '$.version'" : "Version int '$.version'");
        foreach (var column in new[] { "FootprintHash", "ContentHash", "SourceHash" }) definitions.Add(column
            + (mysql ? " VARCHAR(64) PATH '$." : " varchar(64) '$.") + char.ToLowerInvariant(column[0]) + column[1..] + "'");
        definitions.Add(mysql ? "FootprintJson LONGTEXT PATH '$.footprintJson'" : "FootprintJson nvarchar(max) '$.footprintJson'");
        var expected = mysql ? "JSON_TABLE(@SetBindingsJson,'$[*]' COLUMNS (" + string.Join(',', definitions) + ")) AS expected"
            : "OPENJSON(@SetBindingsJson) WITH (" + string.Join(',', definitions) + ") AS expected";
        string ExpectedId(string column) => mysql ? "UUID_TO_BIN(expected." + column + ",0)" : "expected." + column;
        return "SELECT d.Id" + source + audience + " AND EXISTS (SELECT 1 FROM " + expected
            + " WHERE d.Id=" + ExpectedId("Id") + " AND d.Version=expected.Version AND d.HeadRevisionId=" + ExpectedId("HeadRevisionId")
            + " AND d.FootprintHash=expected.FootprintHash AND r.Id=" + ExpectedId("RevisionId")
            + " AND r.ContentHash=expected.ContentHash AND r.SourceHash=expected.SourceHash AND "
            + Qualified(mysql, scoped).Replace("@FootprintJson", "expected.FootprintJson", StringComparison.Ordinal) + ")"
            + " AND k.Version=@KnowledgeVersion AND k.DataClassification=@Classification";
    }

    private static readonly SqlStatement ReadSqlServerHost = new("ai.knowledge_evaluation.read_sqlserver_host", Sql("read", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RevisionSqlServerHost = new("ai.knowledge_evaluation.revision_sqlserver_host", Sql("revision", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReplaySqlServerHost = new("ai.knowledge_evaluation.replay_sqlserver_host", Sql("replay", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CreateReplaySqlServerHost = new("ai.knowledge_evaluation.create_replay_sqlserver_host", Sql("create_replay", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement PageSqlServerHost = new("ai.knowledge_evaluation.page_sqlserver_host", Sql("page", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement LockSqlServerHost = new("ai.knowledge_evaluation.lock_sqlserver_host", Sql("lock", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CurrentSqlServerHost = new("ai.knowledge_evaluation.current_sqlserver_host", Sql("current", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CurrentPageSqlServerHost = new("ai.knowledge_evaluation.current_page_sqlserver_host", Sql("current_page", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertSqlServerHost = new("ai.knowledge_evaluation.insert_sqlserver_host", Sql("insert", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AppendSqlServerHost = new("ai.knowledge_evaluation.append_sqlserver_host", Sql("append", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AdvanceSqlServerHost = new("ai.knowledge_evaluation.advance_sqlserver_host", Sql("advance", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewReplaySqlServerHost = new("ai.knowledge_evaluation.review_replay_sqlserver_host", Sql("review_replay", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewSqlServerHost = new("ai.knowledge_evaluation.review_sqlserver_host", Sql("review", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ApproveSqlServerHost = new("ai.knowledge_evaluation.approve_sqlserver_host", Sql("approve", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReadSqlServerTenant = new("ai.knowledge_evaluation.read_sqlserver_tenant", Sql("read", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RevisionSqlServerTenant = new("ai.knowledge_evaluation.revision_sqlserver_tenant", Sql("revision", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReplaySqlServerTenant = new("ai.knowledge_evaluation.replay_sqlserver_tenant", Sql("replay", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CreateReplaySqlServerTenant = new("ai.knowledge_evaluation.create_replay_sqlserver_tenant", Sql("create_replay", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement PageSqlServerTenant = new("ai.knowledge_evaluation.page_sqlserver_tenant", Sql("page", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement LockSqlServerTenant = new("ai.knowledge_evaluation.lock_sqlserver_tenant", Sql("lock", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CurrentSqlServerTenant = new("ai.knowledge_evaluation.current_sqlserver_tenant", Sql("current", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CurrentPageSqlServerTenant = new("ai.knowledge_evaluation.current_page_sqlserver_tenant", Sql("current_page", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertSqlServerTenant = new("ai.knowledge_evaluation.insert_sqlserver_tenant", Sql("insert", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AppendSqlServerTenant = new("ai.knowledge_evaluation.append_sqlserver_tenant", Sql("append", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AdvanceSqlServerTenant = new("ai.knowledge_evaluation.advance_sqlserver_tenant", Sql("advance", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewReplaySqlServerTenant = new("ai.knowledge_evaluation.review_replay_sqlserver_tenant", Sql("review_replay", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewSqlServerTenant = new("ai.knowledge_evaluation.review_sqlserver_tenant", Sql("review", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ApproveSqlServerTenant = new("ai.knowledge_evaluation.approve_sqlserver_tenant", Sql("approve", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReadMySqlHost = new("ai.knowledge_evaluation.read_mysql_host", Sql("read", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RevisionMySqlHost = new("ai.knowledge_evaluation.revision_mysql_host", Sql("revision", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReplayMySqlHost = new("ai.knowledge_evaluation.replay_mysql_host", Sql("replay", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CreateReplayMySqlHost = new("ai.knowledge_evaluation.create_replay_mysql_host", Sql("create_replay", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement PageMySqlHost = new("ai.knowledge_evaluation.page_mysql_host", Sql("page", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement LockMySqlHost = new("ai.knowledge_evaluation.lock_mysql_host", Sql("lock", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CurrentMySqlHost = new("ai.knowledge_evaluation.current_mysql_host", Sql("current", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CurrentPageMySqlHost = new("ai.knowledge_evaluation.current_page_mysql_host", Sql("current_page", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertMySqlHost = new("ai.knowledge_evaluation.insert_mysql_host", Sql("insert", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AppendMySqlHost = new("ai.knowledge_evaluation.append_mysql_host", Sql("append", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AdvanceMySqlHost = new("ai.knowledge_evaluation.advance_mysql_host", Sql("advance", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewReplayMySqlHost = new("ai.knowledge_evaluation.review_replay_mysql_host", Sql("review_replay", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewMySqlHost = new("ai.knowledge_evaluation.review_mysql_host", Sql("review", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ApproveMySqlHost = new("ai.knowledge_evaluation.approve_mysql_host", Sql("approve", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReadMySqlTenant = new("ai.knowledge_evaluation.read_mysql_tenant", Sql("read", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RevisionMySqlTenant = new("ai.knowledge_evaluation.revision_mysql_tenant", Sql("revision", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReplayMySqlTenant = new("ai.knowledge_evaluation.replay_mysql_tenant", Sql("replay", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CreateReplayMySqlTenant = new("ai.knowledge_evaluation.create_replay_mysql_tenant", Sql("create_replay", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement PageMySqlTenant = new("ai.knowledge_evaluation.page_mysql_tenant", Sql("page", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement LockMySqlTenant = new("ai.knowledge_evaluation.lock_mysql_tenant", Sql("lock", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CurrentMySqlTenant = new("ai.knowledge_evaluation.current_mysql_tenant", Sql("current", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CurrentPageMySqlTenant = new("ai.knowledge_evaluation.current_page_mysql_tenant", Sql("current_page", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertMySqlTenant = new("ai.knowledge_evaluation.insert_mysql_tenant", Sql("insert", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AppendMySqlTenant = new("ai.knowledge_evaluation.append_mysql_tenant", Sql("append", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AdvanceMySqlTenant = new("ai.knowledge_evaluation.advance_mysql_tenant", Sql("advance", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewReplayMySqlTenant = new("ai.knowledge_evaluation.review_replay_mysql_tenant", Sql("review_replay", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewMySqlTenant = new("ai.knowledge_evaluation.review_mysql_tenant", Sql("review", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ApproveMySqlTenant = new("ai.knowledge_evaluation.approve_mysql_tenant", Sql("approve", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly IReadOnlyDictionary<(bool Mysql, bool Scoped, string Operation), SqlStatement> Statements = new Dictionary<(bool, bool, string), SqlStatement>
    {
        [(false, false, "read")] = ReadSqlServerHost,
        [(false, false, "revision")] = RevisionSqlServerHost,
        [(false, false, "replay")] = ReplaySqlServerHost,
        [(false, false, "create_replay")] = CreateReplaySqlServerHost,
        [(false, false, "page")] = PageSqlServerHost,
        [(false, false, "lock")] = LockSqlServerHost,
        [(false, false, "current")] = CurrentSqlServerHost,
        [(false, false, "current_page")] = CurrentPageSqlServerHost,
        [(false, false, "insert")] = InsertSqlServerHost,
        [(false, false, "append")] = AppendSqlServerHost,
        [(false, false, "advance")] = AdvanceSqlServerHost,
        [(false, false, "review_replay")] = ReviewReplaySqlServerHost,
        [(false, false, "review")] = ReviewSqlServerHost,
        [(false, false, "approve")] = ApproveSqlServerHost,
        [(false, true, "read")] = ReadSqlServerTenant,
        [(false, true, "revision")] = RevisionSqlServerTenant,
        [(false, true, "replay")] = ReplaySqlServerTenant,
        [(false, true, "create_replay")] = CreateReplaySqlServerTenant,
        [(false, true, "page")] = PageSqlServerTenant,
        [(false, true, "lock")] = LockSqlServerTenant,
        [(false, true, "current")] = CurrentSqlServerTenant,
        [(false, true, "current_page")] = CurrentPageSqlServerTenant,
        [(false, true, "insert")] = InsertSqlServerTenant,
        [(false, true, "append")] = AppendSqlServerTenant,
        [(false, true, "advance")] = AdvanceSqlServerTenant,
        [(false, true, "review_replay")] = ReviewReplaySqlServerTenant,
        [(false, true, "review")] = ReviewSqlServerTenant,
        [(false, true, "approve")] = ApproveSqlServerTenant,
        [(true, false, "read")] = ReadMySqlHost,
        [(true, false, "revision")] = RevisionMySqlHost,
        [(true, false, "replay")] = ReplayMySqlHost,
        [(true, false, "create_replay")] = CreateReplayMySqlHost,
        [(true, false, "page")] = PageMySqlHost,
        [(true, false, "lock")] = LockMySqlHost,
        [(true, false, "current")] = CurrentMySqlHost,
        [(true, false, "current_page")] = CurrentPageMySqlHost,
        [(true, false, "insert")] = InsertMySqlHost,
        [(true, false, "append")] = AppendMySqlHost,
        [(true, false, "advance")] = AdvanceMySqlHost,
        [(true, false, "review_replay")] = ReviewReplayMySqlHost,
        [(true, false, "review")] = ReviewMySqlHost,
        [(true, false, "approve")] = ApproveMySqlHost,
        [(true, true, "read")] = ReadMySqlTenant,
        [(true, true, "revision")] = RevisionMySqlTenant,
        [(true, true, "replay")] = ReplayMySqlTenant,
        [(true, true, "create_replay")] = CreateReplayMySqlTenant,
        [(true, true, "page")] = PageMySqlTenant,
        [(true, true, "lock")] = LockMySqlTenant,
        [(true, true, "current")] = CurrentMySqlTenant,
        [(true, true, "current_page")] = CurrentPageMySqlTenant,
        [(true, true, "insert")] = InsertMySqlTenant,
        [(true, true, "append")] = AppendMySqlTenant,
        [(true, true, "advance")] = AdvanceMySqlTenant,
        [(true, true, "review_replay")] = ReviewReplayMySqlTenant,
        [(true, true, "review")] = ReviewMySqlTenant,
        [(true, true, "approve")] = ApproveMySqlTenant,
    };

    /// <summary>所有累计来源在一个最终查询中核证；移出当前样例的来源也必须继续符合资格。</summary>
    internal static string Qualified(bool mysql, bool scoped)
    {
        var sources = mysql
            ? "JSON_TABLE(@FootprintJson,'$.sources[*]' COLUMNS (SourceJson LONGTEXT PATH '$')) AS f"
            : "OPENJSON(@FootprintJson,'$.sources') WITH (SourceJson nvarchar(max) '$') AS f";
        return "NOT EXISTS (SELECT 1 FROM " + sources + " WHERE CASE WHEN ("
            + AiKnowledgeFaqDraftSql.ReadableLeaves(mysql, scoped) + " AND " + AiKnowledgeFaqParentSql.Current(mysql, scoped)
            + " AND " + AiKnowledgeFaqFeedbackSql.Current(mysql, scoped, "f.SourceJson", "'feedback_derived'", "k.DataClassification") + ") THEN 1 ELSE 0 END<>1)";
    }
}
