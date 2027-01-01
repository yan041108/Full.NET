using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Growth.Persistence;

// UNION 中的金额占位值会让 MySQL 和 Oracle 提升数值类型，按列映射并转换回积分整数。
internal sealed class MyRewardRow
{
    public Guid Id { get; init; }
    public Guid ProgramId { get; init; }
    public int ActivityDate { get; init; }
    public int Amount { get; init; }
    public required string Status { get; init; }
    public int RuleVersion { get; init; }
}

/// <summary>同类奖励在一个计划内每天至多一条。活动日与原计划共同定位下一页，不依赖今天的活动清单。</summary>
internal sealed class MyRewardStore(IQueryExecutor queries)
{
    private const string Checkins = """
        SELECT Id, ProgramId, ActivityDate, Amount, Status, 0 AS RuleVersion
        FROM fn_growth_checkin
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId
        """;
    private const string Tasks = """
        SELECT Id, ProgramId, ActivityDate, Amount, Status, RuleVersion
        FROM fn_growth_task
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND UserId = @UserId
        """;
    // 登录任务和进入凭证同页读取，任务生成后沿用同一个分页位置，不按两个奖励展示。
    private const string Logins = Tasks + " AND Kind = 'Login' UNION ALL " + """
        SELECT e.Id, e.ProgramId, e.ActivityDate, 0 AS Amount, 'Queued' AS Status, e.RuleVersion
        FROM fn_growth_entry e
        WHERE e.TenantId = @TenantId AND e.ProductCode = @ProductCode AND e.UserId = @UserId
          AND NOT EXISTS (SELECT 1 FROM fn_growth_task t
              WHERE t.TenantId = e.TenantId AND t.ProductCode = e.ProductCode AND t.UserId = e.UserId
                AND t.ProgramId = e.ProgramId AND t.Kind = 'Login' AND t.ActivityDate = e.ActivityDate)
        """;
    private const string Workflows = Tasks + " AND Kind = 'Workflow'";
    private const string Learning = Tasks + " AND Kind = 'Learning'";
    private const string Start = """
        SELECT Id, ProgramId, ActivityDate, Amount, Status, RuleVersion FROM (
            SELECT Id, ProgramId, ActivityDate, Amount, Status, RuleVersion,
                ROW_NUMBER() OVER (ORDER BY ActivityDate DESC, ProgramId DESC) AS PositionNo FROM (
        """;
    private const string Cursor = """
         WHERE ActivityDate < @BeforeDay OR (ActivityDate = @BeforeDay AND ProgramId < @BeforeProgram)
        """;
    private const string End = " ) history_rows WHERE PositionNo <= 21 ORDER BY PositionNo";

    private static string PageText(string source, bool more) =>
        Start + source + " ) originals " + (more ? Cursor : "") + End;

    private static readonly SqlStatement CheckinPage = new("growth.my_checkin_history", PageText(Checkins, false), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MoreCheckins = new("growth.more_checkin_history", PageText(Checkins, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement LoginPage = new("growth.my_login_history", PageText(Logins, false), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MoreLogins = new("growth.more_login_history", PageText(Logins, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement WorkflowPage = new("growth.my_workflow_history", PageText(Workflows, false), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement LearningPage = new("growth.my_learning_history", PageText(Learning, false), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MoreWorkflows = new("growth.more_workflow_history", PageText(Workflows, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement MoreLearning = new("growth.more_learning_history", PageText(Learning, true), SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<IReadOnlyList<MyRewardRow>> ReadAsync(string product, Guid user, string kind,
        int beforeDay, Guid beforeProgram, CancellationToken token)
    {
        var args = new Dictionary<string, object?> { ["ProductCode"] = product, ["UserId"] = user };
        var more = beforeDay != 0;
        if (more)
        {
            args.Add("BeforeDay", beforeDay);
            args.Add("BeforeProgram", beforeProgram);
        }
        var statement = kind switch
        {
            "Checkin" => more ? MoreCheckins : CheckinPage,
            "Login" => more ? MoreLogins : LoginPage,
            "Workflow" => more ? MoreWorkflows : WorkflowPage,
            "Learning" => more ? MoreLearning : LearningPage,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        return queries.QueryAsync<MyRewardRow>(statement, args, token);
    }
}
