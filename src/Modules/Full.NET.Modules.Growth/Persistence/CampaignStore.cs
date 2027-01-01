using Full.NET.Data.Abstractions;
using Full.NET.Modules.Growth.Features;

namespace Full.NET.Modules.Growth.Persistence;

/// <summary>每个版本冻结来源及金额，审批只推进状态和对应的操作凭证。</summary>
internal sealed record CampaignRow(
    Guid Id,
    Guid TenantId,
    string ProductCode,
    Guid ProgramId,
    Guid RequestId,
    Guid SlotId,
    int VersionNo,
    int AdmissionVersion,
    int SourceVersion,
    string TimeZoneId,
    string? LoginClient,
    Guid? WorkflowVersionId,
    Guid? LearningCourseId,
    string? BusinessType,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    int LoginAmount,
    int WorkflowAmount,
    string Status,
    Guid CreatedById,
    DateTimeOffset CreatedAtUtc,
    long SampleLogins,
    long SampleWorkflows,
    long SampleLearning,
    DateTimeOffset? SimulatedAtUtc,
    Guid? ReviewedById,
    DateTimeOffset? ReviewedAtUtc,
    Guid? StoppedById,
    DateTimeOffset? StoppedAtUtc,
    Guid? ArchivedById,
    DateTimeOffset? ArchivedAtUtc,
    long BudgetLimit,
    string? RegionCode,
    string StackingMode)
{
    internal bool Matches(DailyRule source) =>
        TenantId == source.TenantId && ProductCode == source.Product && ProgramId == source.ProgramId
        && SourceVersion == source.Version && AdmissionVersion == source.AdmissionVersion
        && TimeZoneId == source.Zone.Id && LoginClient == source.LoginClient
        && WorkflowVersionId == source.WorkflowVersion && BusinessType == source.BusinessType
        && (!LearningCourseId.HasValue || LearningCourseId == source.LearningCourseId)
        && CampaignEligibility.Allowed(source, RegionCode)
        && CampaignEligibility.ValidMode(StackingMode, LoginAmount > 0, WorkflowAmount > 0, LearningCourseId.HasValue)
        && StartsAtUtc >= source.From && EndsAtUtc <= source.Until;

    // 各库列统一到微秒。截断而非四舍五入，避免停止瞬间仍被精度更高的查询参数命中。
    internal static DateTimeOffset AtPrecision(DateTimeOffset instant) =>
        instant.AddTicks(-(instant.Ticks % TimeSpan.TicksPerMicrosecond));

    internal long Estimate => checked(SampleLogins * LoginAmount + SampleWorkflows * WorkflowAmount + SampleLearning * LearningAmount);

    internal int LearningAmount => LearningCourseId.HasValue ? 3 : 0;
}

internal sealed class CampaignStore(IQueryExecutor queries, ICommandExecutor commands)
{
    private const string Projection = """
        SELECT Id, TenantId, ProductCode, ProgramId, RequestId, SlotId,
               VersionNo, AdmissionVersion, SourceVersion, TimeZoneId, LoginClient, WorkflowVersionId, LearningCourseId,
               BusinessType, StartsAtUtc, EndsAtUtc, LoginAmount, WorkflowAmount, Status,
               CreatedById, CreatedAtUtc, SampleLogins, SampleWorkflows, SampleLearning, SimulatedAtUtc, ReviewedById,
               ReviewedAtUtc, StoppedById, StoppedAtUtc, ArchivedById, ArchivedAtUtc, BudgetLimit, RegionCode, StackingMode
        FROM fn_growth_campaign
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
        """;


    private static readonly SqlStatement Insert = new("growth.insert_campaign", """
        INSERT INTO fn_growth_campaign
            (Id, TenantId, ProductCode, ProgramId, RequestId, SlotId,
             VersionNo, AdmissionVersion, SourceVersion, TimeZoneId, LoginClient, WorkflowVersionId, LearningCourseId,
             BusinessType, StartsAtUtc, EndsAtUtc, LoginAmount, WorkflowAmount, Status,
             CreatedById, CreatedAtUtc, SampleLogins, SampleWorkflows, SampleLearning, BudgetLimit, RegionCode, StackingMode)
        VALUES
            (@Id, @TenantId, @ProductCode, @ProgramId, @RequestId, @SlotId,
             @VersionNo, @AdmissionVersion, @SourceVersion, @TimeZoneId, @LoginClient, @WorkflowVersionId, @LearningCourseId,
             @BusinessType, @StartsAtUtc, @EndsAtUtc, @LoginAmount, @WorkflowAmount, @Status,
             @CreatedById, @CreatedAtUtc, @SampleLogins, @SampleWorkflows, @SampleLearning, @BudgetLimit, @RegionCode, @StackingMode)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement ById = new("growth.campaign_by_id", Projection + " AND Id = @Id", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ByRequest = new("growth.campaign_by_request", Projection + " AND RequestId = @RequestId", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement ByVersion = new("growth.campaign_by_version",
        Projection + " AND ProgramId = @ProgramId AND VersionNo = @VersionNo", SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    internal Task<CampaignRow?> VersionAsync(string product, Guid program, int version, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<CampaignRow>(ByVersion,
            Args(product, ("ProgramId", program), ("VersionNo", version)), token);

    private static readonly SqlStatement Latest = new("growth.latest_campaign_version", """
        SELECT COALESCE(MAX(VersionNo), 0) FROM fn_growth_campaign
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);
    private static readonly SqlStatement Recent = new("growth.list_campaigns", Projection + """
         AND VersionNo > @MinimumVersion AND VersionNo <= @MaximumVersion ORDER BY VersionNo DESC
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 只有已发布的版本占据排期位置，归档和暂停不能抹去历史顺序。
    private static readonly SqlStatement Head = new("growth.campaign_head", Projection + """
         AND VersionNo = (SELECT MAX(VersionNo) FROM fn_growth_campaign
            WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Status IN ('Published', 'Stopped', 'Archived'))
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    // 取消尚未开始的排期后允许提前替换，同时检查更早版本是否仍占用该区间。
    private static readonly SqlStatement Blocking = new("growth.campaign_blocking", """
        SELECT COUNT(*) FROM fn_growth_campaign
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode
          AND Status IN ('Published', 'Stopped', 'Archived') AND EndsAtUtc > @StartsAtUtc
          AND (StoppedAtUtc IS NULL OR (StoppedAtUtc > StartsAtUtc AND StoppedAtUtc > @StartsAtUtc))
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Effective = new("growth.effective_campaign", Projection + """
         AND ProgramId = @ProgramId AND AdmissionVersion = @AdmissionVersion AND SourceVersion = @SourceVersion
         AND Status IN ('Published', 'Stopped', 'Archived') AND ReviewedAtUtc <= @OccurredAtUtc
         AND StartsAtUtc <= @OccurredAtUtc AND EndsAtUtc > @OccurredAtUtc
         AND (StoppedAtUtc IS NULL OR StoppedAtUtc > @OccurredAtUtc)
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Sample = new("growth.campaign_sample", """
        SELECT COUNT(*) FROM fn_growth_task
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND ProgramId = @ProgramId
          AND Kind = @Kind AND OccurredAtUtc >= @FromUtc AND OccurredAtUtc < @UntilUtc
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static readonly SqlStatement Transition = new("growth.transition_campaign", """
        UPDATE fn_growth_campaign SET SlotId = @SlotId, Status = @Status,
          SampleLogins = @SampleLogins, SampleWorkflows = @SampleWorkflows, SampleLearning = @SampleLearning, SimulatedAtUtc = @SimulatedAtUtc,
          ReviewedById = @ReviewedById, ReviewedAtUtc = @ReviewedAtUtc, StoppedById = @StoppedById,
          StoppedAtUtc = @StoppedAtUtc, ArchivedById = @ArchivedById, ArchivedAtUtc = @ArchivedAtUtc
        WHERE TenantId = @TenantId AND ProductCode = @ProductCode AND Id = @Id
          AND ProgramId = @ProgramId AND VersionNo = @VersionNo AND Status = @PreviousStatus
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    private static Dictionary<string, object?> Args(string product, params (string Name, object? Value)[] pairs)
    {
        var values = new Dictionary<string, object?> { ["ProductCode"] = product };
        foreach (var (name, value) in pairs)
            values.Add(name, value);
        return values;
    }

    internal Task<CampaignRow?> FindAsync(string product, Guid id, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<CampaignRow>(ById, Args(product, ("Id", id)), token);

    internal Task<CampaignRow?> RequestAsync(string product, Guid request, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<CampaignRow>(ByRequest, Args(product, ("RequestId", request)), token);

    internal Task<int> LatestAsync(string product, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<int>(Latest, Args(product), token);

    internal Task<CampaignRow?> HeadAsync(string product, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<CampaignRow>(Head, Args(product), token);

    internal Task<IReadOnlyList<CampaignRow>> RecentAsync(string product, int minimum, int maximum, CancellationToken token) =>
        queries.QueryAsync<CampaignRow>(Recent, Args(product, ("MinimumVersion", minimum), ("MaximumVersion", maximum)), token);

    internal async Task<bool> BlocksAsync(CampaignRow row, CancellationToken token) =>
        await queries.QuerySingleOrDefaultAsync<long>(Blocking, Args(row.ProductCode,
            ("StartsAtUtc", row.StartsAtUtc)), token).ConfigureAwait(false) > 0;

    internal async Task<CampaignRow?> EffectiveAsync(DailyRule rule, DateTimeOffset occurred, CancellationToken token)
    {
        var result = await queries.QuerySingleOrDefaultAsync<CampaignRow>(Effective, Args(rule.Product,
            ("ProgramId", rule.ProgramId), ("AdmissionVersion", rule.AdmissionVersion),
            ("SourceVersion", rule.Version), ("OccurredAtUtc", CampaignRow.AtPrecision(occurred))), token).ConfigureAwait(false);
        return result is not null && result.Matches(rule) ? result : null;
    }

    internal Task<long> SampleAsync(CampaignRow row, string kind, DateTimeOffset until, CancellationToken token) =>
        queries.QuerySingleOrDefaultAsync<long>(Sample, Args(row.ProductCode, ("ProgramId", row.ProgramId),
            ("Kind", kind), ("FromUtc", until.AddDays(-30)), ("UntilUtc", until)), token);

    internal Task<int> InsertAsync(CampaignRow row, CancellationToken token) =>
        commands.ExecuteAsync(Insert, Args(row.ProductCode,
            ("Id", row.Id), ("ProgramId", row.ProgramId),
            ("RequestId", row.RequestId), ("SlotId", row.SlotId),
            ("VersionNo", row.VersionNo), ("AdmissionVersion", row.AdmissionVersion),
            ("SourceVersion", row.SourceVersion), ("TimeZoneId", row.TimeZoneId),
            ("LoginClient", row.LoginClient), ("WorkflowVersionId", row.WorkflowVersionId),
            ("LearningCourseId", row.LearningCourseId), ("BusinessType", row.BusinessType), ("StartsAtUtc", row.StartsAtUtc),
            ("EndsAtUtc", row.EndsAtUtc), ("LoginAmount", row.LoginAmount),
            ("WorkflowAmount", row.WorkflowAmount), ("Status", row.Status),
            ("CreatedById", row.CreatedById), ("CreatedAtUtc", row.CreatedAtUtc),
            ("SampleLogins", row.SampleLogins), ("SampleWorkflows", row.SampleWorkflows), ("SampleLearning", row.SampleLearning),
            ("BudgetLimit", row.BudgetLimit), ("RegionCode", row.RegionCode), ("StackingMode", row.StackingMode)), token);

    internal Task<int> ChangeAsync(CampaignRow row, string previous, CancellationToken token) =>
        commands.ExecuteAsync(Transition, Args(row.ProductCode,
            ("Id", row.Id), ("ProgramId", row.ProgramId), ("VersionNo", row.VersionNo), ("PreviousStatus", previous),
            ("SlotId", row.SlotId), ("Status", row.Status),
            ("SampleLogins", row.SampleLogins), ("SampleWorkflows", row.SampleWorkflows), ("SampleLearning", row.SampleLearning),
            ("SimulatedAtUtc", row.SimulatedAtUtc), ("ReviewedById", row.ReviewedById),
            ("ReviewedAtUtc", row.ReviewedAtUtc), ("StoppedById", row.StoppedById),
            ("StoppedAtUtc", row.StoppedAtUtc), ("ArchivedById", row.ArchivedById),
            ("ArchivedAtUtc", row.ArchivedAtUtc)), token);
}
