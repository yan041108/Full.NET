using Cronos;
using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Features.ManageHostJobDefinitions;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Scheduling;
using Microsoft.Extensions.Options;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobSchedules;

/// <summary>
/// Host 任务计划创建、更新、暂停/恢复、删除与 Cron 预览管理服务。
/// 写入前固定时区（NormalizeTimeZoneId）并计算下一次 UTC 触发时刻；支持 Cron 周期性（Cronos 库解析 Standard 格式）
/// 与 OneTime 一次性两类触发器；Cron 预览端点提供表单输入时的下一次触发时刻即时反馈；
/// 创建/更新时校验：起始时间必须早于结束时间、一次性计划不携带 Cron、Cron 表达式合法；
/// 列表响应聚合 NumberOfErrors 供 UI 显示出错次数红色 Tag。
/// 删除前置校验：无 pending/running 未终结执行记录。
/// </summary>
internal sealed class HostJobScheduleService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    IClock clock,
    IIdGenerator idGenerator,
    IOptions<DatabaseOptions> databaseOptions)
{
    public async Task<Result<PagedResult<HostJobScheduleResponse>>> ListAsync(
        int page,
        int pageSize,
        Guid? jobDefinitionId,
        string? search,
        bool? isEnabled,
        string? triggerKind,
        CancellationToken cancellationToken = default,
        string? state = null)
    {
        var scheduleState = NormalizeOptional(state) ?? "all";
        if (scheduleState is not ("all" or "enabled" or "paused" or "completed" or "failure_limit"))
        {
            return Result<PagedResult<HostJobScheduleResponse>>.Failure(
                new Error(JobsErrorCodes.ScheduleValidationFailed, "The schedule state is invalid.", ErrorType.Validation));
        }

        if (page < 1 || pageSize is < 1 or > 200)
        {
            return Result<PagedResult<HostJobScheduleResponse>>.Failure(
                new Error(
                    JobsErrorCodes.ScheduleValidationFailed,
                    "The job schedule page is invalid.",
                    ErrorType.Validation));
        }

        var pattern = SqlSearchPattern.ContainsLiteral(search);
        // 只有 SQL Server 将左方括号解释为字符组。Oracle 拒绝对普通字符使用 ESCAPE。
        if (databaseOptions.Value.Provider != DatabaseProvider.SqlServer)
            pattern = pattern?.Replace("![", "[", StringComparison.Ordinal);
        // MySQL 的任务键和 Cron 列使用 ascii_bin。中文条件只需匹配名称和说明。
        var asciiPattern = pattern is not null && pattern.All(char.IsAscii) ? pattern : null;
        var parameters = JobsSqlParameters.Create(
            ("JobDefinitionId", jobDefinitionId),
            ("Search", pattern),
            ("AsciiSearch", asciiPattern),
            ("IsEnabled", isEnabled),
            ("ScheduleState", scheduleState),
            ("TriggerKind", NormalizeOptional(triggerKind)),
            ("Offset", ((long)page - 1) * pageSize),
            ("PageSize", pageSize)
        );
        var statement = databaseOptions.Value.Provider switch
        {
            DatabaseProvider.SqlServer => JobSql.ListSchedulesSqlServer,
            DatabaseProvider.MySql or DatabaseProvider.PostgreSql or DatabaseProvider.Oracle or DatabaseProvider.TiDb or DatabaseProvider.OceanBase => JobSql.ListSchedulesMySql,
            _ => throw new InvalidOperationException(
                "The configured database provider is not supported."),
        };
        var records = await queryExecutor.QueryAsync<JobScheduleDetailRecord>(
                statement,
                parameters,
                cancellationToken)
            .ConfigureAwait(false);
        var total = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                JobSql.CountSchedules,
                parameters,
                cancellationToken)
            .ConfigureAwait(false);
        return Result<PagedResult<HostJobScheduleResponse>>.Success(
            new PagedResult<HostJobScheduleResponse>(
                records.Select(Map).ToArray(),
                page,
                pageSize,
                total));
    }

    public async Task<Result<IReadOnlyList<HostJobScheduleDefinitionOptionResponse>>>
        ListDefinitionOptionsAsync(
            CancellationToken cancellationToken = default)
    {
        var records = await queryExecutor
            .QueryAsync<JobDefinitionOptionRecord>(
                JobSql.ListEnabledScheduleDefinitionOptions,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<HostJobScheduleDefinitionOptionResponse>>.Success(
            records.Select(record => new HostJobScheduleDefinitionOptionResponse(
                record.Id,
                record.JobKey,
                record.HandlerKind,
                record.DisplayName))
                .ToArray());
    }

    public Task<Result<HostJobScheduleCronPreviewResponse>> PreviewCronAsync(
        string cronExpression,
        string timeZoneId,
        int occurrenceCount = 5,
        CancellationToken cancellationToken = default,
        DateTimeOffset? startTime = null,
        DateTimeOffset? endTime = null,
        string? excludedDates = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var normalizedTimeZone = JobScheduleCalculator.NormalizeTimeZoneId(timeZoneId);
            var now = clock.UtcNow.ToUniversalTime();
            var expression = cronExpression.Trim();
            if (expression.Length is 0 or > 128 || startTime >= endTime || endTime <= now
                || excludedDates is { Length: > JobScheduleCalendar.MaxExcludedDates * 11 - 1 }
                || !JobScheduleCalendar.TryRead(excludedDates?.Split(','), out var calendar))
                return InvalidCronPreviewAsync();

            var occurrences = JobScheduleCalculator.GetNextCronOccurrences(
                expression, normalizedTimeZone, ScheduleAnchor(expression, now, startTime), occurrenceCount, endTime, calendar);
            if (occurrences.Count == 0) return InvalidCronPreviewAsync();
            return Task.FromResult(
                Result<HostJobScheduleCronPreviewResponse>.Success(
                    new HostJobScheduleCronPreviewResponse(
                        JobScheduleCalculator.DescribeCron(cronExpression),
                        occurrences[0],
                        occurrences)));
        }
        catch (CronFormatException)
        {
            return InvalidCronPreviewAsync();
        }
        catch (TimeZoneNotFoundException)
        {
            return InvalidCronPreviewAsync();
        }
        catch (InvalidTimeZoneException)
        {
            return InvalidCronPreviewAsync();
        }
        catch (ArgumentOutOfRangeException)
        {
            return InvalidCronPreviewAsync();
        }
        catch (InvalidOperationException)
        {
            return InvalidCronPreviewAsync();
        }
    }

    /// <summary>创建已完成的 Cron 预览验证失败结果，保持同步解析路径不产生额外状态。</summary>
    /// <returns>包含稳定验证错误码的已完成任务。</returns>
    private static Task<Result<HostJobScheduleCronPreviewResponse>> InvalidCronPreviewAsync() =>
        Task.FromResult(
            Result<HostJobScheduleCronPreviewResponse>.Failure(
                new Error(
                    JobsErrorCodes.ScheduleValidationFailed,
                    "The cron preview request is invalid.",
                    ErrorType.Validation)));

    public async Task<Result<HostJobScheduleResponse>> GetByIdAsync(
        Guid scheduleId,
        CancellationToken cancellationToken = default) =>
        await FindResultAsync(scheduleId, cancellationToken)
            .ConfigureAwait(false);

    public Task<Result<HostJobScheduleResponse>> CreateAsync(
        Guid actorUserId,
        CreateHostJobScheduleRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => CreateCoreAsync(actorUserId, request, token),
            cancellationToken);

    /// <summary>仅清零已暂停或已完成的周期计划。保留执行历史，恢复派发需要单独授权。</summary>
    public Task<Result<HostJobScheduleResponse>> ResetCountersAsync(
        Guid actorUserId, Guid scheduleId, ChangeHostJobScheduleStateRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync<HostJobScheduleResponse>(async token =>
        {
            var row = await queryExecutor.QuerySingleOrDefaultAsync<JobScheduleRecord>(
                JobSql.FindScheduleById, JobsSqlParameters.Create(("Id", scheduleId)), token).ConfigureAwait(false);
            if (row is null) return NotFound();
            if (row.Version != request.Version) return ConcurrencyConflict();
            if (row.IsEnabled || row.TriggerKind != JobTriggerKinds.Cron) return ValidationFailure();

            var affected = await commandExecutor.ExecuteAsync(JobSql.ResetScheduleCounters, JobsSqlParameters.Create(
                ("Id", scheduleId), ("Version", request.Version), ("UpdatedAtUtc", clock.UtcNow.ToUniversalTime()),
                ("UpdatedByUserId", actorUserId)), token).ConfigureAwait(false);
            if (affected == 0)
            {
                var active = await queryExecutor.QuerySingleOrDefaultAsync<long>(JobSql.CountActiveExecutionsBySchedule,
                    JobsSqlParameters.Create(("JobScheduleId", scheduleId)), token).ConfigureAwait(false);
                return active > 0 ? Result<HostJobScheduleResponse>.Failure(new Error(
                    JobsErrorCodes.ScheduleHasActiveExecutions, "The schedule still has active executions.", ErrorType.Conflict))
                    : ConcurrencyConflict();
            }
            return await FindResultAsync(scheduleId, token).ConfigureAwait(false);
        }, cancellationToken);

    public Task<Result<HostJobScheduleResponse>> PauseAsync(
        Guid actorUserId,
        Guid scheduleId,
        ChangeHostJobScheduleStateRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => ChangeStateAsync(
                actorUserId,
                scheduleId,
                request.Version,
                enable: false,
                token),
            cancellationToken);

    public Task<Result<HostJobScheduleResponse>> UpdateAsync(
        Guid actorUserId,
        Guid scheduleId,
        UpdateHostJobScheduleRequest request,
        bool canOverrideArgs = false,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => UpdateCoreAsync(
                actorUserId,
                scheduleId,
                request,
                canOverrideArgs,
                token),
            cancellationToken);

    public Task<Result<HostJobScheduleResponse>> ResumeAsync(
        Guid actorUserId,
        Guid scheduleId,
        ChangeHostJobScheduleStateRequest request,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => ChangeStateAsync(
                actorUserId,
                scheduleId,
                request.Version,
                enable: true,
                token),
            cancellationToken);

    /// <summary>
    /// 批量暂停任务计划；逐项调用单条暂停语义，不影响正在执行的作业实例。
    /// </summary>
    public Task<Result<BatchChangeHostJobScheduleStateResponse>> BatchPauseAsync(
        Guid actorUserId,
        BatchChangeHostJobScheduleStateRequest request,
        CancellationToken cancellationToken = default) =>
        BatchChangeStateAsync(actorUserId, request, enable: false, cancellationToken);

    /// <summary>
    /// 批量恢复任务计划；逐项调用单条恢复语义，不影响正在执行的作业实例。
    /// </summary>
    public Task<Result<BatchChangeHostJobScheduleStateResponse>> BatchResumeAsync(
        Guid actorUserId,
        BatchChangeHostJobScheduleStateRequest request,
        CancellationToken cancellationToken = default) =>
        BatchChangeStateAsync(actorUserId, request, enable: true, cancellationToken);

    /// <summary>
    /// 硬删除任务计划，对应 Admin.NET DeleteJobTrigger。
    /// 删除前置校验：无未终结执行记录（pending/running），否则拒绝以避免丢失运行证据。
    /// </summary>
    public Task<Result<bool>> DeleteAsync(
        Guid scheduleId,
        int version,
        CancellationToken cancellationToken = default) =>
        transaction.ExecuteResultAsync(
            token => DeleteCoreAsync(scheduleId, version, token),
            cancellationToken);

    private async Task<Result<HostJobScheduleResponse>> CreateCoreAsync(
        Guid actorUserId,
        CreateHostJobScheduleRequest request,
        CancellationToken cancellationToken)
    {
        var definition =
            await queryExecutor.QuerySingleOrDefaultAsync<JobDefinitionRecord>(
                    JobSql.FindDefinitionById,
                    JobsSqlParameters.Create(("Id", request.JobDefinitionId)),
                    cancellationToken)
                .ConfigureAwait(false);
        if (definition is null)
        {
            return HostJobDefinitionQueryService
                .DefinitionNotFound<HostJobScheduleResponse>();
        }

        if (!definition.IsEnabled)
        {
            return Failure(
                JobsErrorCodes.DefinitionDisabled,
                ErrorType.Validation,
                "The job definition is disabled.");
        }

        if (!JobRunOptions.ValidPolicy(definition, NormalizeArgs(request.Args), request.Policy)) return ValidationFailure();
        var normalized = Normalize(request);
        if (normalized is null || !await ValidSuccessorsAsync(request.JobDefinitionId, request.SuccessorIds, cancellationToken)
                .ConfigureAwait(false))
        {
            return ValidationFailure();
        }

        var now = clock.UtcNow.ToUniversalTime();
        var nextExecutionAtUtc = normalized.Value.TriggerKind switch
        {
            JobTriggerKinds.OneTime => normalized.Value.OneTimeAtUtc,
            JobTriggerKinds.Cron => FirstOccurrence(normalized.Value.CronExpression!, normalized.Value.TimeZoneId, now, normalized.Value.StartTime, request.Policy?.ExcludedDates),
            _ => null,
        };
        if (nextExecutionAtUtc is null
            || nextExecutionAtUtc <= now || nextExecutionAtUtc < normalized.Value.StartTime || nextExecutionAtUtc > normalized.Value.EndTime)
        {
            return ValidationFailure();
        }

        var scheduleId = idGenerator.NewId();
        await commandExecutor.ExecuteAsync(
                JobSql.InsertSchedule,
                JobsSqlParameters.Create(
                    ("Id", scheduleId),
                    ("JobDefinitionId", request.JobDefinitionId),
                    ("TriggerKind", normalized.Value.TriggerKind),
                    ("CronExpression", normalized.Value.CronExpression),
                    ("TimeZoneId", normalized.Value.TimeZoneId),
                    ("OneTimeAtUtc", normalized.Value.OneTimeAtUtc),
                    ("MisfirePolicy", normalized.Value.MisfirePolicy),
                    ("IsEnabled", !request.StartPaused),
                    ("NextExecutionAtUtc", nextExecutionAtUtc),
                    ("StartTime", normalized.Value.StartTime),
                    ("EndTime", normalized.Value.EndTime),
                    ("Args", normalized.Value.Args),
                    ("Description", normalized.Value.Description),
                    ("SchedulePolicyJson", JobRunOptions.StorePolicy(request.Policy)),
                    ("FailureLimit", request.Policy?.MaxConsecutiveFailures),
                    ("TotalFailureLimit", request.Policy?.MaxTotalFailures),
                    ("StartupGeneration", request.Policy?.RunOnStart == true ? (int?)0 : null),
                    ("SuccessorIdsJson", JobChain.StoreSuccessors(request.SuccessorIds)),
                    ("CreatedAtUtc", now),
                    ("CreatedByUserId", actorUserId),
                    ("Version", 1)
                ),
                cancellationToken)
            .ConfigureAwait(false);

        return await FindResultAsync(scheduleId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<HostJobScheduleResponse>> ChangeStateAsync(
        Guid actorUserId,
        Guid scheduleId,
        int version,
        bool enable,
        CancellationToken cancellationToken)
    {
        var schedule = await queryExecutor
            .QuerySingleOrDefaultAsync<JobScheduleRecord>(
                JobSql.FindScheduleById,
                JobsSqlParameters.Create(("Id", scheduleId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (schedule is null)
        {
            return NotFound();
        }

        var now = clock.UtcNow.ToUniversalTime();
        DateTimeOffset? nextExecutionAtUtc = schedule.NextExecutionAtUtc;
        if (enable)
        {
            // 恢复只清连续失败。累计失败已达上限时必须先提高或移除阈值，或重置计数。
            var policy = JobRunOptions.Policy(schedule);
            if (policy?.MaxTotalFailures <= schedule.NumberOfErrors) return ValidationFailure();
            if (schedule.CompletedAtUtc is not null || !await ValidSuccessorsAsync(schedule.JobDefinitionId,
                    JobChain.ReadSuccessors(schedule.SuccessorIdsJson), cancellationToken).ConfigureAwait(false))
            {
                return ValidationFailure();
            }

            nextExecutionAtUtc = string.Equals(
                    schedule.TriggerKind,
                    JobTriggerKinds.Cron,
                    StringComparison.Ordinal)
                ? FirstOccurrence(schedule.CronExpression!, schedule.TimeZoneId, now, schedule.StartTime, policy?.ExcludedDates)
                : schedule.OneTimeAtUtc;
            if (nextExecutionAtUtc is null || nextExecutionAtUtc > schedule.EndTime || schedule.EndTime <= now) return ValidationFailure();
        }

        var affected = await commandExecutor.ExecuteAsync(
                enable ? JobSql.ResumeSchedule : JobSql.PauseSchedule,
                JobsSqlParameters.Create(
                    ("Id", scheduleId),
                    ("NextExecutionAtUtc", nextExecutionAtUtc),
                    ("UpdatedAtUtc", now),
                    ("UpdatedByUserId", actorUserId),
                    ("NextVersion", version + 1),
                    ("Version", version)
                ),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected == 0)
        {
            return ConcurrencyConflict();
        }

        return await FindResultAsync(scheduleId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<HostJobScheduleResponse>> UpdateCoreAsync(
        Guid actorUserId,
        Guid scheduleId,
        UpdateHostJobScheduleRequest request,
        bool canOverrideArgs,
        CancellationToken cancellationToken)
    {
        var schedule = await queryExecutor
            .QuerySingleOrDefaultAsync<JobScheduleRecord>(
                JobSql.FindScheduleById,
                JobsSqlParameters.Create(("Id", scheduleId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (schedule is null)
        {
            return NotFound();
        }

        if (schedule.CompletedAtUtc is not null)
        {
            return ValidationFailure();
        }

        // 在读到原值后再判断变更，防止无权限清空已有覆盖，同时允许原样保留。
        if (!canOverrideArgs && NormalizeArgs(request.Args) != schedule.Args)
        {
            return Result<HostJobScheduleResponse>.Failure(new Error("authorization.permission_denied",
                "Overriding arguments requires permission to update definitions.", ErrorType.Forbidden));
        }

        if (request.Policy?.MaxRuns <= schedule.NumberOfRuns
            || request.Policy?.MaxTotalFailures <= schedule.NumberOfErrors) return ValidationFailure();
        if (!string.IsNullOrWhiteSpace(request.Args) || request.Policy?.RetryCount is > 0)
        {
            var definition = await queryExecutor.QuerySingleOrDefaultAsync<JobDefinitionRecord>(
                JobSql.FindDefinitionById, JobsSqlParameters.Create(("Id", schedule.JobDefinitionId)), cancellationToken)
                .ConfigureAwait(false);
            if (definition is null || !JobRunOptions.ValidPolicy(definition, NormalizeArgs(request.Args), request.Policy)) return ValidationFailure();
        }
        var normalized = Normalize(new CreateHostJobScheduleRequest(
            schedule.JobDefinitionId,
            request.TriggerKind,
            request.CronExpression,
            request.TimeZoneId,
            request.OneTimeAtUtc,
            request.MisfirePolicy,
            request.StartTime,
            request.EndTime,
            request.Args, Policy: request.Policy, Description: request.Description));
        var successors = request.SuccessorIds ?? JobChain.ReadSuccessors(schedule.SuccessorIdsJson);
        if (normalized is null || !await ValidSuccessorsAsync(schedule.JobDefinitionId, successors, cancellationToken)
                .ConfigureAwait(false))
        {
            return ValidationFailure();
        }

        var now = clock.UtcNow.ToUniversalTime();
        var nextExecutionAtUtc = normalized.Value.TriggerKind switch
        {
            JobTriggerKinds.OneTime => normalized.Value.OneTimeAtUtc,
            JobTriggerKinds.Cron => FirstOccurrence(normalized.Value.CronExpression!, normalized.Value.TimeZoneId, now, normalized.Value.StartTime, request.Policy?.ExcludedDates),
            _ => null,
        };
        if (nextExecutionAtUtc is null
            || nextExecutionAtUtc <= now || nextExecutionAtUtc < normalized.Value.StartTime || nextExecutionAtUtc > normalized.Value.EndTime)
        {
            return ValidationFailure();
        }

        var affected = await commandExecutor.ExecuteAsync(
                JobSql.UpdateSchedule,
                JobsSqlParameters.Create(
                    ("Id", scheduleId),
                    ("TriggerKind", normalized.Value.TriggerKind),
                    ("CronExpression", normalized.Value.CronExpression),
                    ("TimeZoneId", normalized.Value.TimeZoneId),
                    ("OneTimeAtUtc", normalized.Value.OneTimeAtUtc),
                    ("MisfirePolicy", normalized.Value.MisfirePolicy),
                    ("NextExecutionAtUtc", nextExecutionAtUtc),
                    ("StartTime", normalized.Value.StartTime),
                    ("EndTime", normalized.Value.EndTime),
                    ("Args", normalized.Value.Args),
                    ("Description", normalized.Value.Description),
                    ("SchedulePolicyJson", JobRunOptions.StorePolicy(request.Policy)),
                    ("FailureLimit", request.Policy?.MaxConsecutiveFailures),
                    ("TotalFailureLimit", request.Policy?.MaxTotalFailures),
                    ("StartupGeneration", request.Policy?.RunOnStart == true ? (int?)0 : null),
                    ("SuccessorIdsJson", JobChain.StoreSuccessors(successors)),
                    ("UpdatedAtUtc", now),
                    ("UpdatedByUserId", actorUserId),
                    ("NextVersion", request.Version + 1),
                    ("Version", request.Version)
                ),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected == 0)
        {
            return ConcurrencyConflict();
        }

        return await FindResultAsync(scheduleId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// 硬删除任务计划核心逻辑：校验无未终结执行记录后删除计划。
    /// 终态执行记录（succeeded/failed）无外键约束，删除计划后通过 JobScheduleId IS NULL 自然保留。
    /// </summary>
    private async Task<Result<bool>> DeleteCoreAsync(
        Guid scheduleId,
        int version,
        CancellationToken cancellationToken)
    {
        // 未终结执行记录存在时拒绝删除，避免丢失正在运行的任务证据。
        var activeExecutions = await queryExecutor.QuerySingleOrDefaultAsync<long>(
                JobSql.CountActiveExecutionsBySchedule,
                JobsSqlParameters.Create(("JobScheduleId", scheduleId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (activeExecutions > 0)
        {
            return Result<bool>.Failure(new Error(
                JobsErrorCodes.ScheduleHasActiveExecutions,
                "The job schedule still has active executions.",
                ErrorType.BusinessRule));
        }

        var affected = await commandExecutor.ExecuteAsync(
                JobSql.DeleteSchedule,
                JobsSqlParameters.Create(
                    ("Id", scheduleId),
                    ("Version", version)
                ),
                cancellationToken)
            .ConfigureAwait(false);
        if (affected == 0)
        {
            // 删除 0 行表示计划不存在或版本不匹配，统一回查区分。
            var existing = await FindRecordAsync(scheduleId, cancellationToken)
                .ConfigureAwait(false);
            return existing is null
                ? Result<bool>.Failure(new Error(
                    JobsErrorCodes.ScheduleNotFound,
                    "The job schedule was not found.",
                    ErrorType.NotFound))
                : Result<bool>.Failure(new Error(
                    JobsErrorCodes.ScheduleConcurrencyConflict,
                    "The job schedule changed concurrently.",
                    ErrorType.Conflict));
        }

        return Result<bool>.Success(true);
    }

    private async Task<Result<HostJobScheduleResponse>> FindResultAsync(
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        var schedule = await FindRecordAsync(scheduleId, cancellationToken)
            .ConfigureAwait(false);
        return schedule is null
            ? NotFound()
            : Result<HostJobScheduleResponse>.Success(Map(schedule));
    }

    private Task<JobScheduleDetailRecord?> FindRecordAsync(
        Guid scheduleId,
        CancellationToken cancellationToken) =>
        queryExecutor.QuerySingleOrDefaultAsync<JobScheduleDetailRecord>(
            JobSql.FindScheduleDetailById,
            JobsSqlParameters.Create(("Id", scheduleId)),
            cancellationToken);

    private static string? NormalizeOptional(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    internal static HostJobScheduleResponse Map(JobScheduleDetailRecord record) =>
        new(
            record.Id,
            record.JobDefinitionId,
            record.JobDefinitionJobKey,
            record.JobDefinitionDisplayName,
            record.TriggerKind,
            record.CronExpression,
            record.TimeZoneId,
            record.OneTimeAtUtc,
            record.MisfirePolicy,
            record.IsEnabled,
            record.NextExecutionAtUtc,
            record.LastExecutionAtUtc,
            record.CompletedAtUtc,
            record.NumberOfRuns,
            record.NumberOfErrors,
            record.StartTime,
            record.EndTime,
            record.Args,
            record.CreatedAtUtc,
            record.UpdatedAtUtc,
            record.Version,
            JobChain.ReadSuccessors(record.SuccessorIdsJson), JobRunOptions.Policy(record), record.FailureStreak, record.Description);

    private async Task<bool> ValidSuccessorsAsync(Guid first, Guid[]? successors, CancellationToken token) =>
        successors is null or { Length: 0 }
        || (await JobChain.LoadAsync(queryExecutor, first, successors, token).ConfigureAwait(false)).IsSuccess;

    // 预览、保存和恢复使用同一个基准。日历可以命中窗口起点，固定间隔从起点完整计时。
    private static DateTimeOffset ScheduleAnchor(string expression, DateTimeOffset now, DateTimeOffset? start)
    {
        if (start is not { } value || value <= now) return now;
        return JobScheduleCalculator.Interval(expression) > 0 ? value : value.AddTicks(-1);
    }

    private static DateTimeOffset? FirstOccurrence(
        string expression, string zone, DateTimeOffset now, DateTimeOffset? start, string[]? excludedDates)
    {
        if (!JobScheduleCalendar.TryRead(excludedDates, out var calendar)) return null;
        try { return JobScheduleCalculator.GetNextCronOccurrence(expression, zone, ScheduleAnchor(expression, now, start), calendar); }
        catch (InvalidOperationException) { return null; }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static NormalizedSchedule? Normalize(
        CreateHostJobScheduleRequest request)
    {
        try
        {
            var triggerKind = request.TriggerKind?.Trim();
            var misfirePolicy = request.MisfirePolicy?.Trim();
            if (misfirePolicy is not (
                    JobMisfirePolicies.Skip
                    or JobMisfirePolicies.FireOnce))
            {
                return null;
            }

            if (request.Policy?.MaxCatchUpRuns is { } limit &&
                (triggerKind != JobTriggerKinds.Cron || misfirePolicy != JobMisfirePolicies.FireOnce
                    || limit is < 2 or > JobScheduleCalculator.MaxCatchUpRuns))
            {
                return null;
            }

            if ((triggerKind != JobTriggerKinds.Cron && request.Policy?.ExcludedDates is { Length: > 0 }) ||
                !JobScheduleCalendar.TryRead(request.Policy?.ExcludedDates, out _))
                return null;

            // 起止时间窗口校验：StartTime 必须早于 EndTime，对应 Admin.NET 触发器时间窗口。
            var startTime = request.StartTime?.ToUniversalTime();
            var endTime = request.EndTime?.ToUniversalTime();
            if (startTime is not null && endTime is not null
                && startTime >= endTime)
            {
                return null;
            }

            // 说明仅供管理端展示和检索。统一拒绝无法作为 PostgreSQL 文本存储的空字符。
            var description = NormalizeOptional(request.Description);
            if (description is { Length: > 500 } || description?.Contains('\0') == true) return null;
            var args = NormalizeArgs(request.Args);
            if (args is { Length: > 500 } || request.Policy is { MaxRuns: < 1 } or { MaxConsecutiveFailures: < 1 } or { MaxTotalFailures: < 1 }
                or { RetryCount: < 0 or > 9 } or { RetryDelaySeconds: < 1 or > 86400 }
                or { ExecutionTimeoutSeconds: < 1 or > 86400 }
                || (triggerKind != JobTriggerKinds.Cron && (request.Policy?.RunOnStart == true
                    || request.Policy?.MaxRuns is not null || request.Policy?.MaxConsecutiveFailures is not null
                    || request.Policy?.MaxTotalFailures is not null)))
            {
                return null;
            }

            var timeZoneId = JobScheduleCalculator.NormalizeTimeZoneId(
                request.TimeZoneId);
            if (triggerKind == JobTriggerKinds.OneTime)
            {
                if (request.CronExpression is not null
                    || request.OneTimeAtUtc is null
                    || misfirePolicy != JobMisfirePolicies.FireOnce)
                {
                    return null;
                }

                return new NormalizedSchedule(
                    triggerKind,
                    null,
                    timeZoneId,
                    request.OneTimeAtUtc.Value.ToUniversalTime(),
                    misfirePolicy,
                    startTime,
                    endTime,
                    args, description);
            }

            if (triggerKind != JobTriggerKinds.Cron
                || string.IsNullOrWhiteSpace(request.CronExpression)
                || request.OneTimeAtUtc is not null)
            {
                return null;
            }

            var cronExpression = request.CronExpression.Trim();
            if (cronExpression.Length > 128) return null;
            if (JobScheduleCalculator.Interval(cronExpression) == 0) _ = JobScheduleCalculator.Parse(cronExpression);
            return new NormalizedSchedule(
                triggerKind,
                cronExpression,
                timeZoneId,
                null,
                misfirePolicy,
                startTime,
                endTime,
                args, description);
        }
        catch (CronFormatException)
        {
            return null;
        }
        catch (TimeZoneNotFoundException)
        {
            return null;
        }
        catch (InvalidTimeZoneException)
        {
            return null;
        }
    }

    /// <summary>
    /// 归一化任务计划参数：去空白，空字符串视为无参数（null）。
    /// 冻结到派发记录后只作用于首步，不传播给不同类型的后继。
    /// </summary>
    private static string? NormalizeArgs(string? args)
    {
        var normalized = args?.Trim();
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }

    private async Task<Result<BatchChangeHostJobScheduleStateResponse>> BatchChangeStateAsync(
        Guid actorUserId,
        BatchChangeHostJobScheduleStateRequest request,
        bool enable,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var items = request.Items ?? [];
        if (items.Count == 0)
        {
            return InvalidBatch(
                "At least one schedule item is required.");
        }

        if (items.Count > HostJobScheduleBatchLimits.MaxStateChangeCount)
        {
            return InvalidBatch(
                $"A maximum of {HostJobScheduleBatchLimits.MaxStateChangeCount} schedules is allowed per batch operation.");
        }

        var results = new List<BatchChangeHostJobScheduleStateResultItem>(items.Count);
        var succeeded = 0;
        foreach (var item in items)
        {
            var changeResult = enable
                ? await ResumeAsync(
                        actorUserId,
                        item.ScheduleId,
                        new ChangeHostJobScheduleStateRequest(item.Version),
                        cancellationToken)
                    .ConfigureAwait(false)
                : await PauseAsync(
                        actorUserId,
                        item.ScheduleId,
                        new ChangeHostJobScheduleStateRequest(item.Version),
                        cancellationToken)
                    .ConfigureAwait(false);
            if (changeResult.IsSuccess)
            {
                succeeded++;
                results.Add(new BatchChangeHostJobScheduleStateResultItem(
                    item.ScheduleId,
                    true,
                    changeResult.Value,
                    null,
                    null));
                continue;
            }

            results.Add(new BatchChangeHostJobScheduleStateResultItem(
                item.ScheduleId,
                false,
                null,
                changeResult.Error?.Code,
                changeResult.Error?.Message));
        }

        return Result<BatchChangeHostJobScheduleStateResponse>.Success(
            new BatchChangeHostJobScheduleStateResponse(succeeded, results));
    }

    private static Result<BatchChangeHostJobScheduleStateResponse> InvalidBatch(
        string message) =>
        Result<BatchChangeHostJobScheduleStateResponse>.Failure(
            new Error(
                JobsErrorCodes.ScheduleInvalidBatch,
                message,
                ErrorType.Validation));

    private static Result<HostJobScheduleResponse> ValidationFailure() =>
        Failure(
            JobsErrorCodes.ScheduleValidationFailed,
            ErrorType.Validation,
            "The job schedule is invalid.");

    private static Result<HostJobScheduleResponse> NotFound() =>
        Failure(
            JobsErrorCodes.ScheduleNotFound,
            ErrorType.NotFound,
            "The job schedule was not found.");

    private static Result<HostJobScheduleResponse> ConcurrencyConflict() =>
        Failure(
            JobsErrorCodes.ScheduleConcurrencyConflict,
            ErrorType.Conflict,
            "The job schedule changed concurrently.");

    private static Result<HostJobScheduleResponse> Failure(
        string code,
        ErrorType type,
        string message) =>
        Result<HostJobScheduleResponse>.Failure(new Error(code, message, type));

    private readonly record struct NormalizedSchedule(
        string TriggerKind,
        string? CronExpression,
        string TimeZoneId,
        DateTimeOffset? OneTimeAtUtc,
        string MisfirePolicy,
        DateTimeOffset? StartTime,
        DateTimeOffset? EndTime,
        string? Args,
        string? Description);
}
