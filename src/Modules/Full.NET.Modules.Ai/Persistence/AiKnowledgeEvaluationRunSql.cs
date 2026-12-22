using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Ai.Persistence;

/// <summary>策略、领取和原操作身份均写入本模块；所有 SQL 使用可信 scope，模型调用不加入事务。</summary>
internal static class AiKnowledgeEvaluationRunSql
{
    private const string StrategyColumns="s.Id,s.KnowledgeBaseId,s.TenantId,s.CreatedById,s.Name,s.HeadRevisionId,s.HeadRevisionNo,s.Version,r.Id AS RevisionId,r.RevisionNo,r.RequestKey,r.RequestHash,r.DefinitionJson,r.DefinitionHash,r.CreatedAtUtc";
    private const string RunColumns="run.Id,run.KnowledgeBaseId,run.TenantId,run.StrategyId,run.StrategyRevisionId,run.CreatedById,run.SessionId,run.RequestKey,run.RequestHash,run.PlanJson,run.PlanHash,run.Version,run.CreatedAtUtc";
    private const string CaseColumns="c.Id,c.RunId,c.SampleId,c.Sequence,c.Version,c.StateKey,c.ReasonCode,c.ExecutionToken,c.CloseRequestKey,c.CloseRequestHash,c.RequestKey,c.RequestHash,c.ResultJson,c.ResultHash,c.DurationMs,c.StartedAtUtc,c.FinishedAtUtc,c.ReviewId,review.BaselineSupports,review.CandidateSupports,c.CreatedAtUtc";
    internal static SqlStatement For(DatabaseProvider provider,bool scoped,string purpose)=>Statements[(provider is DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle,scoped,purpose)];

    // 语句必须在静态字段初始化中构造；辅助方法只返回固定 SQL 文本。
    private static string Sql(string purpose, bool mysql, bool scoped)
    {
        string Scope(string alias)=>scoped?alias+".TenantId=@TenantId":alias+".TenantId IS NULL";
        var root=" FROM fn_ai_knowledge_evaluation_strategy AS s INNER JOIN fn_ai_knowledge_evaluation_strategy_revision AS r ON r.StrategyId=s.Id WHERE s.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("s");
        var runs=" FROM fn_ai_knowledge_evaluation_run AS run WHERE run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run");
        var cases=" FROM fn_ai_knowledge_evaluation_case AS c INNER JOIN fn_ai_knowledge_evaluation_run AS run ON run.Id=c.RunId LEFT JOIN fn_ai_knowledge_evaluation_case_review AS review ON review.Id=c.ReviewId AND review.CaseId=c.Id AND review.RunId=run.Id WHERE run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run");
        return purpose switch
        {
            "strategy" => "SELECT "+StrategyColumns+root+" AND s.Id=@StrategyId AND r.Id=@StrategyRevisionId",
            "strategy_head" => "SELECT "+StrategyColumns+root+" AND s.Id=@StrategyId AND r.Id=s.HeadRevisionId",
            "strategy_replay" => "SELECT "+StrategyColumns+root+" AND s.Id=@StrategyId AND r.RequestKey=@RequestKey",
            "strategies" => "SELECT "+(mysql?"":"TOP (9) ")+StrategyColumns+root+" AND r.Id=s.HeadRevisionId AND (@AfterId IS NULL OR s.Id>@AfterId) ORDER BY s.Id"+(mysql?" LIMIT 9":""),
            "insert_strategy" => "INSERT INTO fn_ai_knowledge_evaluation_strategy (Id,KnowledgeBaseId,TenantId,CreatedById,Name,HeadRevisionId,HeadRevisionNo,Version,CreatedAtUtc) VALUES (@StrategyId,@KnowledgeBaseId,"+(scoped?"@TenantId":"NULL")+",@Actor,@Name,@StrategyRevisionId,1,1,@Now)",
            "append_strategy" => "INSERT INTO fn_ai_knowledge_evaluation_strategy_revision (Id,StrategyId,RevisionNo,RequestKey,RequestHash,DefinitionJson,DefinitionHash,CreatedById,CreatedAtUtc) SELECT @StrategyRevisionId,s.Id,@RevisionNo,@RequestKey,@RequestHash,@DefinitionJson,@DefinitionHash,@Actor,@Now FROM fn_ai_knowledge_evaluation_strategy AS s WHERE s.Id=@StrategyId AND s.KnowledgeBaseId=@KnowledgeBaseId AND s.HeadRevisionId=@StrategyRevisionId AND "+Scope("s"),
            "advance_strategy" => "UPDATE fn_ai_knowledge_evaluation_strategy SET Name=@Name,HeadRevisionId=@StrategyRevisionId,HeadRevisionNo=HeadRevisionNo+1,Version=Version+1 WHERE Id=@StrategyId AND KnowledgeBaseId=@KnowledgeBaseId AND "+(scoped?"TenantId=@TenantId":"TenantId IS NULL")+" AND Version=@ExpectedStrategyVersion",
            "run" => "SELECT "+RunColumns+runs+" AND run.Id=@RunId",
            "run_replay" => "SELECT "+RunColumns+runs+" AND run.RequestKey=@RequestKey",
            "runs" => "SELECT "+(mysql?"":"TOP (9) ")+RunColumns+runs+" AND (@AfterId IS NULL OR run.Id>@AfterId) ORDER BY run.Id"+(mysql?" LIMIT 9":""),
            "insert_run" => "INSERT INTO fn_ai_knowledge_evaluation_run (Id,KnowledgeBaseId,TenantId,StrategyId,StrategyRevisionId,CreatedById,SessionId,RequestKey,RequestHash,PlanJson,PlanHash,Version,CreatedAtUtc) VALUES (@RunId,@KnowledgeBaseId,"+(scoped?"@TenantId":"NULL")+",@StrategyId,@StrategyRevisionId,@Actor,@SessionId,@RequestKey,@RequestHash,@PlanJson,@PlanHash,1,@Now)",
            "cases" => "SELECT "+CaseColumns+cases+" ORDER BY c.Sequence",
            "case" => "SELECT "+CaseColumns+cases+" AND c.Id=@CaseId",
            "insert_case" => "INSERT INTO fn_ai_knowledge_evaluation_case (Id,RunId,SampleId,Sequence,Version,StateKey,CreatedAtUtc) SELECT @CaseId,run.Id,@SampleId,@Sequence,1,'not_run',@Now FROM fn_ai_knowledge_evaluation_run AS run WHERE run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND run.CreatedById=@Actor AND run.SessionId=@SessionId AND "+Scope("run"),
            "insert_operation" => "INSERT INTO fn_ai_knowledge_evaluation_operation (Id,RunId,CaseId,KnowledgeBaseId,TenantId,StageKey,ModelConfigId,ModelConfigVersion,CreatedAtUtc) SELECT @OperationId,run.Id,c.Id,run.KnowledgeBaseId,run.TenantId,@StageKey,@ModelConfigId,@ModelConfigVersion,@Now FROM fn_ai_knowledge_evaluation_case AS c INNER JOIN fn_ai_knowledge_evaluation_run AS run ON run.Id=c.RunId WHERE c.Id=@CaseId AND run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run"),
            // 原创建者及原会话只能领取一次；未知或运行中不回退 not_run。
            "claim" => "UPDATE fn_ai_knowledge_evaluation_case SET StateKey=@StateKey,ReasonCode=@ReasonCode,ExecutionToken=@ExecutionToken,RequestKey=@RequestKey,RequestHash=@RequestHash,Version=Version+1,StartedAtUtc=@Now,FinishedAtUtc=@FinishedAtUtc WHERE Id=@CaseId AND RunId=@RunId AND Version=@ExpectedCaseVersion AND StateKey='not_run' AND EXISTS (SELECT 1 FROM fn_ai_knowledge_evaluation_run AS run WHERE run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run")+" AND run.CreatedById=@Actor AND run.SessionId=@SessionId)",
            // 完成写入只接受原领取令牌。即便调用者已断开也只保存安全状态，不能再次派发。
            "complete" => "UPDATE fn_ai_knowledge_evaluation_case SET StateKey=@StateKey,ReasonCode=@ReasonCode,ResultJson=@ResultJson,ResultHash=@ResultHash,DurationMs=@DurationMs,FinishedAtUtc=@Now,Version=Version+1 WHERE Id=@CaseId AND RunId=@RunId AND StateKey='running' AND ExecutionToken=@ExecutionToken AND EXISTS (SELECT 1 FROM fn_ai_knowledge_evaluation_run AS run WHERE run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run")+")",
            "close_unknown" => "UPDATE fn_ai_knowledge_evaluation_case SET StateKey='unknown',ReasonCode='operator_closed_unknown',CloseRequestKey=@RequestKey,CloseRequestHash=@RequestHash,FinishedAtUtc=@Now,Version=Version+1 WHERE Id=@CaseId AND RunId=@RunId AND Version=@ExpectedCaseVersion AND StateKey='running' AND EXISTS (SELECT 1 FROM fn_ai_knowledge_evaluation_run AS run WHERE run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run")+")",
            "touch_run" => "UPDATE fn_ai_knowledge_evaluation_run SET Version=Version+1 WHERE Id=@RunId AND KnowledgeBaseId=@KnowledgeBaseId AND "+(scoped?"TenantId=@TenantId":"TenantId IS NULL"),
            "operations" => "SELECT operation.Id,operation.StageKey,operation.ModelConfigId,operation.ModelConfigVersion,ledger.Id AS LedgerId,ledger.UsageStatus,ledger.Outcome,ledger.QuotaMonthKey,ledger.PriceVersionId,ledger.Currency,ledger.ReservedCost,ledger.ChargedCost,ledger.SettledAtUtc FROM fn_ai_knowledge_evaluation_operation AS operation INNER JOIN fn_ai_knowledge_evaluation_run AS run ON run.Id=operation.RunId LEFT JOIN fn_ai_operation_budget AS ledger ON ledger.Id=operation.Id AND ledger.ModelConfigId=operation.ModelConfigId AND "+"ledger.ScopeKey=@ScopeKey"+" WHERE run.Id=@RunId AND operation.CaseId=@CaseId AND operation.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run")+" AND "+Scope("operation")+" ORDER BY operation.CreatedAtUtc,operation.Id",
            "review_replay" => "SELECT review.Id,review.RunId,review.CaseId,review.ResultHash,review.ReviewerUserId,review.BaselineSupports,review.CandidateSupports,review.RequestKey,review.RequestHash,review.CreatedAtUtc FROM fn_ai_knowledge_evaluation_case_review AS review INNER JOIN fn_ai_knowledge_evaluation_run AS run ON run.Id=review.RunId WHERE run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run")+" AND review.CaseId=@CaseId AND review.RequestKey=@RequestKey",
            "insert_review" => "INSERT INTO fn_ai_knowledge_evaluation_case_review (Id,RunId,CaseId,ResultHash,ReviewerUserId,BaselineSupports,CandidateSupports,RequestKey,RequestHash,CreatedAtUtc) SELECT @ReviewId,run.Id,c.Id,@ResultHash,@Actor,@BaselineSupports,@CandidateSupports,@RequestKey,@RequestHash,@Now FROM fn_ai_knowledge_evaluation_case AS c INNER JOIN fn_ai_knowledge_evaluation_run AS run ON run.Id=c.RunId WHERE c.Id=@CaseId AND run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND c.StateKey='succeeded' AND c.ResultHash=@ResultHash AND c.ReviewId=@ReviewId AND "+Scope("run"),
            "review" => "UPDATE fn_ai_knowledge_evaluation_case SET ReviewId=@ReviewId,Version=Version+1 WHERE Id=@CaseId AND RunId=@RunId AND Version=@ExpectedCaseVersion AND ResultHash=@ResultHash AND StateKey='succeeded' AND EXISTS (SELECT 1 FROM fn_ai_knowledge_evaluation_run AS run WHERE run.Id=@RunId AND run.KnowledgeBaseId=@KnowledgeBaseId AND "+Scope("run")+")",
            "strategy_entries" => EntriesSql("strategy", mysql, scoped, Scope),
            "run_entries" => EntriesSql("run", mysql, scoped, Scope),
            // 完整候选、模型目的地以及批准集合及全部保留来源在同一次最终查询核对。
            "current" => CurrentSql(mysql, scoped),
            _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "未知评测运行语句用途。"),
        };
    }

    private static string EntriesSql(string kind, bool mysql, bool scoped, Func<string, string> scope)
    {
        var alias=kind=="strategy"?"s":"run";
        return "SELECT "+(mysql?"":"TOP (9) ")+alias+".Id,"+alias+(kind=="strategy"?".HeadRevisionId":".StrategyRevisionId")+" AS RevisionId,"+alias+".Version,"+alias+".CreatedAtUtc FROM fn_ai_knowledge_evaluation_"+kind+" AS "+alias
            +" WHERE "+alias+".KnowledgeBaseId=@KnowledgeBaseId AND "+scope(alias)+" AND (@AfterId IS NULL OR "+alias+".Id>@AfterId)"
            +" AND EXISTS (SELECT 1 FROM fn_ai_knowledge_base AS k WHERE k.Id=@KnowledgeBaseId AND k.OwnerUserId=@Actor AND k.IsEnabled=1 AND "+scope("k")+") ORDER BY "+alias+".Id"+(mysql?" LIMIT 9":"");
    }

    private static string CurrentSql(bool mysql, bool scoped)
    {
        var current=AiKnowledgeEvaluationSql.CurrentFor(mysql?DatabaseProvider.MySql:DatabaseProvider.SqlServer,scoped).Text
            .Replace("@FaqFeedbackReadAllowed","@EvaluationFeedbackReadAllowed",StringComparison.Ordinal)
            +" AND d.ApprovalId=@SetApprovalId AND a.DecisionKey='approved' AND d.HeadRevisionId=r.Id AND (@RequireOwner=0 OR k.OwnerUserId=@Actor)"
            +" AND k.EmbeddingModelConfigId=@ModelConfigId AND k.EmbeddingModelVersion=@ModelConfigVersion"
            +" AND (@GenerationModelConfigId IS NULL OR (k.GenerationModelConfigId=@GenerationModelConfigId AND k.GenerationModelVersion=@GenerationModelConfigVersion))";
        return AiKnowledgeRetrievalSql.CombinedSourcesFor(mysql?DatabaseProvider.MySql:DatabaseProvider.SqlServer,scoped,true).Text
            .Replace(" ORDER BY DocumentId"," WHERE EXISTS ("+current+") ORDER BY DocumentId",StringComparison.Ordinal);
    }

    private static readonly SqlStatement StrategySqlServerHost = new("ai.knowledge_evaluation_run.strategy_sqlserver_host", Sql("strategy", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategyHeadSqlServerHost = new("ai.knowledge_evaluation_run.strategy_head_sqlserver_host", Sql("strategy_head", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategyReplaySqlServerHost = new("ai.knowledge_evaluation_run.strategy_replay_sqlserver_host", Sql("strategy_replay", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategiesSqlServerHost = new("ai.knowledge_evaluation_run.strategies_sqlserver_host", Sql("strategies", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertStrategySqlServerHost = new("ai.knowledge_evaluation_run.insert_strategy_sqlserver_host", Sql("insert_strategy", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AppendStrategySqlServerHost = new("ai.knowledge_evaluation_run.append_strategy_sqlserver_host", Sql("append_strategy", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AdvanceStrategySqlServerHost = new("ai.knowledge_evaluation_run.advance_strategy_sqlserver_host", Sql("advance_strategy", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunSqlServerHost = new("ai.knowledge_evaluation_run.run_sqlserver_host", Sql("run", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunReplaySqlServerHost = new("ai.knowledge_evaluation_run.run_replay_sqlserver_host", Sql("run_replay", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunsSqlServerHost = new("ai.knowledge_evaluation_run.runs_sqlserver_host", Sql("runs", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertRunSqlServerHost = new("ai.knowledge_evaluation_run.insert_run_sqlserver_host", Sql("insert_run", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CasesSqlServerHost = new("ai.knowledge_evaluation_run.cases_sqlserver_host", Sql("cases", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CaseSqlServerHost = new("ai.knowledge_evaluation_run.case_sqlserver_host", Sql("case", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertCaseSqlServerHost = new("ai.knowledge_evaluation_run.insert_case_sqlserver_host", Sql("insert_case", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertOperationSqlServerHost = new("ai.knowledge_evaluation_run.insert_operation_sqlserver_host", Sql("insert_operation", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ClaimSqlServerHost = new("ai.knowledge_evaluation_run.claim_sqlserver_host", Sql("claim", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CompleteSqlServerHost = new("ai.knowledge_evaluation_run.complete_sqlserver_host", Sql("complete", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CloseUnknownSqlServerHost = new("ai.knowledge_evaluation_run.close_unknown_sqlserver_host", Sql("close_unknown", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement TouchRunSqlServerHost = new("ai.knowledge_evaluation_run.touch_run_sqlserver_host", Sql("touch_run", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement OperationsSqlServerHost = new("ai.knowledge_evaluation_run.operations_sqlserver_host", Sql("operations", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewReplaySqlServerHost = new("ai.knowledge_evaluation_run.review_replay_sqlserver_host", Sql("review_replay", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertReviewSqlServerHost = new("ai.knowledge_evaluation_run.insert_review_sqlserver_host", Sql("insert_review", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewSqlServerHost = new("ai.knowledge_evaluation_run.review_sqlserver_host", Sql("review", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategyEntriesSqlServerHost = new("ai.knowledge_evaluation_run.strategy_entries_sqlserver_host", Sql("strategy_entries", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunEntriesSqlServerHost = new("ai.knowledge_evaluation_run.run_entries_sqlserver_host", Sql("run_entries", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CurrentSqlServerHost = new("ai.knowledge_evaluation_run.current_sqlserver_host", Sql("current", false, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategySqlServerTenant = new("ai.knowledge_evaluation_run.strategy_sqlserver_tenant", Sql("strategy", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategyHeadSqlServerTenant = new("ai.knowledge_evaluation_run.strategy_head_sqlserver_tenant", Sql("strategy_head", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategyReplaySqlServerTenant = new("ai.knowledge_evaluation_run.strategy_replay_sqlserver_tenant", Sql("strategy_replay", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategiesSqlServerTenant = new("ai.knowledge_evaluation_run.strategies_sqlserver_tenant", Sql("strategies", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertStrategySqlServerTenant = new("ai.knowledge_evaluation_run.insert_strategy_sqlserver_tenant", Sql("insert_strategy", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AppendStrategySqlServerTenant = new("ai.knowledge_evaluation_run.append_strategy_sqlserver_tenant", Sql("append_strategy", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AdvanceStrategySqlServerTenant = new("ai.knowledge_evaluation_run.advance_strategy_sqlserver_tenant", Sql("advance_strategy", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunSqlServerTenant = new("ai.knowledge_evaluation_run.run_sqlserver_tenant", Sql("run", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunReplaySqlServerTenant = new("ai.knowledge_evaluation_run.run_replay_sqlserver_tenant", Sql("run_replay", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunsSqlServerTenant = new("ai.knowledge_evaluation_run.runs_sqlserver_tenant", Sql("runs", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertRunSqlServerTenant = new("ai.knowledge_evaluation_run.insert_run_sqlserver_tenant", Sql("insert_run", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CasesSqlServerTenant = new("ai.knowledge_evaluation_run.cases_sqlserver_tenant", Sql("cases", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CaseSqlServerTenant = new("ai.knowledge_evaluation_run.case_sqlserver_tenant", Sql("case", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertCaseSqlServerTenant = new("ai.knowledge_evaluation_run.insert_case_sqlserver_tenant", Sql("insert_case", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertOperationSqlServerTenant = new("ai.knowledge_evaluation_run.insert_operation_sqlserver_tenant", Sql("insert_operation", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ClaimSqlServerTenant = new("ai.knowledge_evaluation_run.claim_sqlserver_tenant", Sql("claim", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CompleteSqlServerTenant = new("ai.knowledge_evaluation_run.complete_sqlserver_tenant", Sql("complete", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CloseUnknownSqlServerTenant = new("ai.knowledge_evaluation_run.close_unknown_sqlserver_tenant", Sql("close_unknown", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement TouchRunSqlServerTenant = new("ai.knowledge_evaluation_run.touch_run_sqlserver_tenant", Sql("touch_run", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement OperationsSqlServerTenant = new("ai.knowledge_evaluation_run.operations_sqlserver_tenant", Sql("operations", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewReplaySqlServerTenant = new("ai.knowledge_evaluation_run.review_replay_sqlserver_tenant", Sql("review_replay", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertReviewSqlServerTenant = new("ai.knowledge_evaluation_run.insert_review_sqlserver_tenant", Sql("insert_review", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewSqlServerTenant = new("ai.knowledge_evaluation_run.review_sqlserver_tenant", Sql("review", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategyEntriesSqlServerTenant = new("ai.knowledge_evaluation_run.strategy_entries_sqlserver_tenant", Sql("strategy_entries", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunEntriesSqlServerTenant = new("ai.knowledge_evaluation_run.run_entries_sqlserver_tenant", Sql("run_entries", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CurrentSqlServerTenant = new("ai.knowledge_evaluation_run.current_sqlserver_tenant", Sql("current", false, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategyMySqlHost = new("ai.knowledge_evaluation_run.strategy_mysql_host", Sql("strategy", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategyHeadMySqlHost = new("ai.knowledge_evaluation_run.strategy_head_mysql_host", Sql("strategy_head", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategyReplayMySqlHost = new("ai.knowledge_evaluation_run.strategy_replay_mysql_host", Sql("strategy_replay", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategiesMySqlHost = new("ai.knowledge_evaluation_run.strategies_mysql_host", Sql("strategies", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertStrategyMySqlHost = new("ai.knowledge_evaluation_run.insert_strategy_mysql_host", Sql("insert_strategy", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AppendStrategyMySqlHost = new("ai.knowledge_evaluation_run.append_strategy_mysql_host", Sql("append_strategy", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement AdvanceStrategyMySqlHost = new("ai.knowledge_evaluation_run.advance_strategy_mysql_host", Sql("advance_strategy", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunMySqlHost = new("ai.knowledge_evaluation_run.run_mysql_host", Sql("run", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunReplayMySqlHost = new("ai.knowledge_evaluation_run.run_replay_mysql_host", Sql("run_replay", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunsMySqlHost = new("ai.knowledge_evaluation_run.runs_mysql_host", Sql("runs", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertRunMySqlHost = new("ai.knowledge_evaluation_run.insert_run_mysql_host", Sql("insert_run", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CasesMySqlHost = new("ai.knowledge_evaluation_run.cases_mysql_host", Sql("cases", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CaseMySqlHost = new("ai.knowledge_evaluation_run.case_mysql_host", Sql("case", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertCaseMySqlHost = new("ai.knowledge_evaluation_run.insert_case_mysql_host", Sql("insert_case", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertOperationMySqlHost = new("ai.knowledge_evaluation_run.insert_operation_mysql_host", Sql("insert_operation", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ClaimMySqlHost = new("ai.knowledge_evaluation_run.claim_mysql_host", Sql("claim", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CompleteMySqlHost = new("ai.knowledge_evaluation_run.complete_mysql_host", Sql("complete", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CloseUnknownMySqlHost = new("ai.knowledge_evaluation_run.close_unknown_mysql_host", Sql("close_unknown", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement TouchRunMySqlHost = new("ai.knowledge_evaluation_run.touch_run_mysql_host", Sql("touch_run", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement OperationsMySqlHost = new("ai.knowledge_evaluation_run.operations_mysql_host", Sql("operations", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewReplayMySqlHost = new("ai.knowledge_evaluation_run.review_replay_mysql_host", Sql("review_replay", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement InsertReviewMySqlHost = new("ai.knowledge_evaluation_run.insert_review_mysql_host", Sql("insert_review", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement ReviewMySqlHost = new("ai.knowledge_evaluation_run.review_mysql_host", Sql("review", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategyEntriesMySqlHost = new("ai.knowledge_evaluation_run.strategy_entries_mysql_host", Sql("strategy_entries", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement RunEntriesMySqlHost = new("ai.knowledge_evaluation_run.run_entries_mysql_host", Sql("run_entries", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement CurrentMySqlHost = new("ai.knowledge_evaluation_run.current_mysql_host", Sql("current", true, false), SqlDataScope.HostOnly);
    private static readonly SqlStatement StrategyMySqlTenant = new("ai.knowledge_evaluation_run.strategy_mysql_tenant", Sql("strategy", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategyHeadMySqlTenant = new("ai.knowledge_evaluation_run.strategy_head_mysql_tenant", Sql("strategy_head", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategyReplayMySqlTenant = new("ai.knowledge_evaluation_run.strategy_replay_mysql_tenant", Sql("strategy_replay", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategiesMySqlTenant = new("ai.knowledge_evaluation_run.strategies_mysql_tenant", Sql("strategies", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertStrategyMySqlTenant = new("ai.knowledge_evaluation_run.insert_strategy_mysql_tenant", Sql("insert_strategy", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AppendStrategyMySqlTenant = new("ai.knowledge_evaluation_run.append_strategy_mysql_tenant", Sql("append_strategy", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement AdvanceStrategyMySqlTenant = new("ai.knowledge_evaluation_run.advance_strategy_mysql_tenant", Sql("advance_strategy", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunMySqlTenant = new("ai.knowledge_evaluation_run.run_mysql_tenant", Sql("run", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunReplayMySqlTenant = new("ai.knowledge_evaluation_run.run_replay_mysql_tenant", Sql("run_replay", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunsMySqlTenant = new("ai.knowledge_evaluation_run.runs_mysql_tenant", Sql("runs", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertRunMySqlTenant = new("ai.knowledge_evaluation_run.insert_run_mysql_tenant", Sql("insert_run", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CasesMySqlTenant = new("ai.knowledge_evaluation_run.cases_mysql_tenant", Sql("cases", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CaseMySqlTenant = new("ai.knowledge_evaluation_run.case_mysql_tenant", Sql("case", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertCaseMySqlTenant = new("ai.knowledge_evaluation_run.insert_case_mysql_tenant", Sql("insert_case", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertOperationMySqlTenant = new("ai.knowledge_evaluation_run.insert_operation_mysql_tenant", Sql("insert_operation", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ClaimMySqlTenant = new("ai.knowledge_evaluation_run.claim_mysql_tenant", Sql("claim", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CompleteMySqlTenant = new("ai.knowledge_evaluation_run.complete_mysql_tenant", Sql("complete", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CloseUnknownMySqlTenant = new("ai.knowledge_evaluation_run.close_unknown_mysql_tenant", Sql("close_unknown", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement TouchRunMySqlTenant = new("ai.knowledge_evaluation_run.touch_run_mysql_tenant", Sql("touch_run", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement OperationsMySqlTenant = new("ai.knowledge_evaluation_run.operations_mysql_tenant", Sql("operations", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewReplayMySqlTenant = new("ai.knowledge_evaluation_run.review_replay_mysql_tenant", Sql("review_replay", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement InsertReviewMySqlTenant = new("ai.knowledge_evaluation_run.insert_review_mysql_tenant", Sql("insert_review", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ReviewMySqlTenant = new("ai.knowledge_evaluation_run.review_mysql_tenant", Sql("review", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement StrategyEntriesMySqlTenant = new("ai.knowledge_evaluation_run.strategy_entries_mysql_tenant", Sql("strategy_entries", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement RunEntriesMySqlTenant = new("ai.knowledge_evaluation_run.run_entries_mysql_tenant", Sql("run_entries", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement CurrentMySqlTenant = new("ai.knowledge_evaluation_run.current_mysql_tenant", Sql("current", true, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly IReadOnlyDictionary<(bool Mysql,bool Scoped,string Purpose),SqlStatement> Statements = new Dictionary<(bool, bool, string), SqlStatement>
    {
        [(false, false, "strategy")] = StrategySqlServerHost,
        [(false, false, "strategy_head")] = StrategyHeadSqlServerHost,
        [(false, false, "strategy_replay")] = StrategyReplaySqlServerHost,
        [(false, false, "strategies")] = StrategiesSqlServerHost,
        [(false, false, "insert_strategy")] = InsertStrategySqlServerHost,
        [(false, false, "append_strategy")] = AppendStrategySqlServerHost,
        [(false, false, "advance_strategy")] = AdvanceStrategySqlServerHost,
        [(false, false, "run")] = RunSqlServerHost,
        [(false, false, "run_replay")] = RunReplaySqlServerHost,
        [(false, false, "runs")] = RunsSqlServerHost,
        [(false, false, "insert_run")] = InsertRunSqlServerHost,
        [(false, false, "cases")] = CasesSqlServerHost,
        [(false, false, "case")] = CaseSqlServerHost,
        [(false, false, "insert_case")] = InsertCaseSqlServerHost,
        [(false, false, "insert_operation")] = InsertOperationSqlServerHost,
        [(false, false, "claim")] = ClaimSqlServerHost,
        [(false, false, "complete")] = CompleteSqlServerHost,
        [(false, false, "close_unknown")] = CloseUnknownSqlServerHost,
        [(false, false, "touch_run")] = TouchRunSqlServerHost,
        [(false, false, "operations")] = OperationsSqlServerHost,
        [(false, false, "review_replay")] = ReviewReplaySqlServerHost,
        [(false, false, "insert_review")] = InsertReviewSqlServerHost,
        [(false, false, "review")] = ReviewSqlServerHost,
        [(false, false, "strategy_entries")] = StrategyEntriesSqlServerHost,
        [(false, false, "run_entries")] = RunEntriesSqlServerHost,
        [(false, false, "current")] = CurrentSqlServerHost,
        [(false, true, "strategy")] = StrategySqlServerTenant,
        [(false, true, "strategy_head")] = StrategyHeadSqlServerTenant,
        [(false, true, "strategy_replay")] = StrategyReplaySqlServerTenant,
        [(false, true, "strategies")] = StrategiesSqlServerTenant,
        [(false, true, "insert_strategy")] = InsertStrategySqlServerTenant,
        [(false, true, "append_strategy")] = AppendStrategySqlServerTenant,
        [(false, true, "advance_strategy")] = AdvanceStrategySqlServerTenant,
        [(false, true, "run")] = RunSqlServerTenant,
        [(false, true, "run_replay")] = RunReplaySqlServerTenant,
        [(false, true, "runs")] = RunsSqlServerTenant,
        [(false, true, "insert_run")] = InsertRunSqlServerTenant,
        [(false, true, "cases")] = CasesSqlServerTenant,
        [(false, true, "case")] = CaseSqlServerTenant,
        [(false, true, "insert_case")] = InsertCaseSqlServerTenant,
        [(false, true, "insert_operation")] = InsertOperationSqlServerTenant,
        [(false, true, "claim")] = ClaimSqlServerTenant,
        [(false, true, "complete")] = CompleteSqlServerTenant,
        [(false, true, "close_unknown")] = CloseUnknownSqlServerTenant,
        [(false, true, "touch_run")] = TouchRunSqlServerTenant,
        [(false, true, "operations")] = OperationsSqlServerTenant,
        [(false, true, "review_replay")] = ReviewReplaySqlServerTenant,
        [(false, true, "insert_review")] = InsertReviewSqlServerTenant,
        [(false, true, "review")] = ReviewSqlServerTenant,
        [(false, true, "strategy_entries")] = StrategyEntriesSqlServerTenant,
        [(false, true, "run_entries")] = RunEntriesSqlServerTenant,
        [(false, true, "current")] = CurrentSqlServerTenant,
        [(true, false, "strategy")] = StrategyMySqlHost,
        [(true, false, "strategy_head")] = StrategyHeadMySqlHost,
        [(true, false, "strategy_replay")] = StrategyReplayMySqlHost,
        [(true, false, "strategies")] = StrategiesMySqlHost,
        [(true, false, "insert_strategy")] = InsertStrategyMySqlHost,
        [(true, false, "append_strategy")] = AppendStrategyMySqlHost,
        [(true, false, "advance_strategy")] = AdvanceStrategyMySqlHost,
        [(true, false, "run")] = RunMySqlHost,
        [(true, false, "run_replay")] = RunReplayMySqlHost,
        [(true, false, "runs")] = RunsMySqlHost,
        [(true, false, "insert_run")] = InsertRunMySqlHost,
        [(true, false, "cases")] = CasesMySqlHost,
        [(true, false, "case")] = CaseMySqlHost,
        [(true, false, "insert_case")] = InsertCaseMySqlHost,
        [(true, false, "insert_operation")] = InsertOperationMySqlHost,
        [(true, false, "claim")] = ClaimMySqlHost,
        [(true, false, "complete")] = CompleteMySqlHost,
        [(true, false, "close_unknown")] = CloseUnknownMySqlHost,
        [(true, false, "touch_run")] = TouchRunMySqlHost,
        [(true, false, "operations")] = OperationsMySqlHost,
        [(true, false, "review_replay")] = ReviewReplayMySqlHost,
        [(true, false, "insert_review")] = InsertReviewMySqlHost,
        [(true, false, "review")] = ReviewMySqlHost,
        [(true, false, "strategy_entries")] = StrategyEntriesMySqlHost,
        [(true, false, "run_entries")] = RunEntriesMySqlHost,
        [(true, false, "current")] = CurrentMySqlHost,
        [(true, true, "strategy")] = StrategyMySqlTenant,
        [(true, true, "strategy_head")] = StrategyHeadMySqlTenant,
        [(true, true, "strategy_replay")] = StrategyReplayMySqlTenant,
        [(true, true, "strategies")] = StrategiesMySqlTenant,
        [(true, true, "insert_strategy")] = InsertStrategyMySqlTenant,
        [(true, true, "append_strategy")] = AppendStrategyMySqlTenant,
        [(true, true, "advance_strategy")] = AdvanceStrategyMySqlTenant,
        [(true, true, "run")] = RunMySqlTenant,
        [(true, true, "run_replay")] = RunReplayMySqlTenant,
        [(true, true, "runs")] = RunsMySqlTenant,
        [(true, true, "insert_run")] = InsertRunMySqlTenant,
        [(true, true, "cases")] = CasesMySqlTenant,
        [(true, true, "case")] = CaseMySqlTenant,
        [(true, true, "insert_case")] = InsertCaseMySqlTenant,
        [(true, true, "insert_operation")] = InsertOperationMySqlTenant,
        [(true, true, "claim")] = ClaimMySqlTenant,
        [(true, true, "complete")] = CompleteMySqlTenant,
        [(true, true, "close_unknown")] = CloseUnknownMySqlTenant,
        [(true, true, "touch_run")] = TouchRunMySqlTenant,
        [(true, true, "operations")] = OperationsMySqlTenant,
        [(true, true, "review_replay")] = ReviewReplayMySqlTenant,
        [(true, true, "insert_review")] = InsertReviewMySqlTenant,
        [(true, true, "review")] = ReviewMySqlTenant,
        [(true, true, "strategy_entries")] = StrategyEntriesMySqlTenant,
        [(true, true, "run_entries")] = RunEntriesMySqlTenant,
        [(true, true, "current")] = CurrentMySqlTenant,
    };
}
