using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Jobs.Persistence;

/// <summary>
/// Jobs 模块 SQL 语句集合。覆盖三大聚合：
/// 1) JobDefinition 定义：分页列表（SQL Server/MySQL 适配）、按 Id/JobKey 查找、启用分组去重、
///    插入、更新、禁用、硬删除、活跃计划/执行计数防御性校验；
/// 2) JobSchedule 计划：按定义分页列表（含关联定义 JOIN）、按 Id 查找详情、启用定义下拉选项、
///    插入、更新、暂停/恢复、硬删除、按定义级联清理；
/// 3) JobExecution 执行：按定义分页列表、按 Id 查找、插入待处理、申领租约、更新状态/错误/重试、
///    按定义清空终态记录。
/// Host 作用域语句均限定 TenantId IS NULL。
/// </summary>
internal static class JobSql
{
    public static readonly SqlStatement ListDefinitionsSqlServer =
        new(
            "jobs.list_host_definitions.sql_server",
            """
            SELECT Id, TenantId, JobKey, HandlerKind, ArgsJson, DisplayName, Description, GroupName, IsEnabled,
                   AllowConcurrentExecutions,
                   CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version,
                   RetryCount, RetryDelaySeconds, ExecutionTimeoutSeconds, MaxConcurrentExecutions
            FROM fn_jobs_definition
            WHERE TenantId IS NULL
            ORDER BY JobKey
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement ListDefinitionsMySql =
        new(
            "jobs.list_host_definitions.mysql",
            """
            SELECT Id, TenantId, JobKey, HandlerKind, ArgsJson, DisplayName, Description, GroupName, IsEnabled,
                   AllowConcurrentExecutions,
                   CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version,
                   RetryCount, RetryDelaySeconds, ExecutionTimeoutSeconds, MaxConcurrentExecutions
            FROM fn_jobs_definition
            WHERE TenantId IS NULL
            ORDER BY JobKey
            LIMIT @PageSize OFFSET @Offset
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement CountDefinitions =
        new(
            "jobs.count_host_definitions",
            """
            SELECT COUNT(*)
            FROM fn_jobs_definition
            WHERE TenantId IS NULL
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement FindDefinitionById =
        new(
            "jobs.find_host_definition_by_id",
            """
            SELECT Id, TenantId, JobKey, HandlerKind, ArgsJson, DisplayName, Description, GroupName, IsEnabled,
                   AllowConcurrentExecutions,
                   CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version,
                   RetryCount, RetryDelaySeconds, ExecutionTimeoutSeconds, MaxConcurrentExecutions
            FROM fn_jobs_definition
            WHERE Id = @Id AND TenantId IS NULL
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement FindDefinitionsByIds =
        new(
            "jobs.find_host_definitions_by_ids",
            """
            SELECT Id, TenantId, JobKey, HandlerKind, ArgsJson, DisplayName, Description, GroupName, IsEnabled,
                   AllowConcurrentExecutions,
                   CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version,
                   RetryCount, RetryDelaySeconds, ExecutionTimeoutSeconds, MaxConcurrentExecutions
            FROM fn_jobs_definition
            WHERE TenantId IS NULL
              AND Id IN @Ids
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement FindDefinitionByJobKey =
        new(
            "jobs.find_host_definition_by_job_key",
            """
            SELECT Id, TenantId, JobKey, HandlerKind, ArgsJson, DisplayName, Description, GroupName, IsEnabled,
                   AllowConcurrentExecutions,
                   CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version,
                   RetryCount, RetryDelaySeconds, ExecutionTimeoutSeconds, MaxConcurrentExecutions
            FROM fn_jobs_definition
            WHERE JobKey = @JobKey AND TenantId IS NULL
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertDefinition =
        new(
            "jobs.insert_host_definition",
            """
            INSERT INTO fn_jobs_definition
                (Id, TenantId, JobKey, HandlerKind, ArgsJson, DisplayName, Description, GroupName, IsEnabled,
                 AllowConcurrentExecutions,
                 CreatedAtUtc, UpdatedAtUtc, CreatedByUserId, UpdatedByUserId, Version,
                 RetryCount, RetryDelaySeconds, ExecutionTimeoutSeconds, MaxConcurrentExecutions)
            VALUES
                (@Id, NULL, @JobKey, @HandlerKind, @ArgsJson, @DisplayName, @Description, @GroupName, @IsEnabled,
                 @AllowConcurrentExecutions,
                 @CreatedAtUtc, NULL, @CreatedByUserId, NULL, @Version,
                 @RetryCount, @RetryDelaySeconds, @ExecutionTimeoutSeconds, @MaxConcurrentExecutions)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateDefinition =
        new(
            "jobs.update_host_definition",
            """
            UPDATE fn_jobs_definition
            SET DisplayName = @DisplayName,
                Description = @Description,
                GroupName = @GroupName,
                HandlerKind = @HandlerKind,
                ArgsJson = @ArgsJson,
                AllowConcurrentExecutions = @AllowConcurrentExecutions,
                MaxConcurrentExecutions = @MaxConcurrentExecutions,
                RetryCount = @RetryCount,
                RetryDelaySeconds = @RetryDelaySeconds,
                ExecutionTimeoutSeconds = @ExecutionTimeoutSeconds,
                UpdatedAtUtc = @UpdatedAtUtc,
                UpdatedByUserId = @UpdatedByUserId,
                Version = @NextVersion
            WHERE Id = @Id
              AND TenantId IS NULL
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement DisableDefinition =
        new(
            "jobs.disable_host_definition",
            """
            UPDATE fn_jobs_definition
            SET IsEnabled = 0,
                UpdatedAtUtc = @UpdatedAtUtc,
                UpdatedByUserId = @UpdatedByUserId,
                Version = @NextVersion
            WHERE Id = @Id
              AND TenantId IS NULL
              AND IsEnabled = 1
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement EnableDefinition =
        new(
            "jobs.enable_host_definition",
            """
            UPDATE fn_jobs_definition
            SET IsEnabled = 1,
                UpdatedAtUtc = @UpdatedAtUtc,
                UpdatedByUserId = @UpdatedByUserId,
                Version = @NextVersion
            WHERE Id = @Id
              AND TenantId IS NULL
              AND IsEnabled = 0
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertExecution =
        new(
            "jobs.insert_host_execution",
            """
            INSERT INTO fn_jobs_execution
            (Id, TenantId, JobDefinitionId, Status, TriggerKind,
                 ErrorMessage, StartedAtUtc, FinishedAtUtc,
                 LeaseId, LeaseExpiresAtUtc, NextAttemptAtUtc,
                 AttemptCount, CreatedAtUtc, CorrelationJson, ChainJson)
            VALUES
            (@Id, NULL, @JobDefinitionId, @Status, @TriggerKind,
                 NULL, NULL, NULL, NULL, NULL, NULL, 0, @CreatedAtUtc, @CorrelationJson, @ChainJson)
            """,
            SqlDataScope.HostOnly);

    /// <summary>后继只在上一步成功落账的事务中排队。已删除、停用或改版的定义不能接收旧计划。</summary>
    public static readonly SqlStatement InsertSuccessor = new(
        "jobs.insert_host_execution_successor",
        """
        INSERT INTO fn_jobs_execution
            (Id, TenantId, JobDefinitionId, Status, TriggerKind, AttemptCount, CreatedAtUtc, CorrelationJson, ChainJson,
             JobScheduleId, ScheduledForUtc)
        SELECT @Id, NULL, d.Id, @Status, @TriggerKind, 0, @CreatedAtUtc, @CorrelationJson, @ChainJson,
               @JobScheduleId, @ScheduledForUtc
        FROM fn_jobs_definition d
        WHERE d.TenantId IS NULL AND d.Id = @JobDefinitionId AND d.IsEnabled = 1 AND d.Version = @Version
        """, SqlDataScope.HostOnly);

    /// <summary>保留已完成步骤的成功结果，并标记后继未能入队。</summary>
    public static readonly SqlStatement StopChain = new(
        "jobs.stop_host_execution_chain",
        """
        UPDATE fn_jobs_execution SET ChainJson = @ChainJson
        WHERE TenantId IS NULL AND Id = @Id AND Status = @SucceededStatus
        """, SqlDataScope.HostOnly);

    // 队列分组沿用 ReadBacklog 的到期边界。先按持久化状态筛选，再细分待处理记录。
    private const string ExecutionListFilter = """
        e.TenantId IS NULL
          AND (@JobDefinitionId IS NULL OR e.JobDefinitionId = @JobDefinitionId)
          AND (@JobScheduleId IS NULL OR e.JobScheduleId = @JobScheduleId)
          AND (@Status IS NULL OR e.Status = @Status)
          AND (@FromUtc IS NULL OR e.CreatedAtUtc >= @FromUtc)
          AND (@ToUtc IS NULL OR e.CreatedAtUtc <= @ToUtc)
          AND (@QueueState = 0
               OR (@QueueState = 1 AND e.NextAttemptAtUtc IS NULL)
               OR (@QueueState = 2 AND e.NextAttemptAtUtc > @ObservedAtUtc)
               OR (@QueueState = 3 AND e.NextAttemptAtUtc <= @ObservedAtUtc))
        """;

    public static readonly SqlStatement ListExecutionsSqlServer =
        new(
            "jobs.list_host_executions.sql_server",
            $$"""
            SELECT e.Id, e.TenantId, e.JobDefinitionId, e.JobScheduleId,
                   e.Status, e.TriggerKind, e.ScheduledForUtc,
                   e.ErrorMessage, e.StartedAtUtc, e.FinishedAtUtc,
                   e.LeaseId, e.LeaseExpiresAtUtc, e.NextAttemptAtUtc,
                   e.AttemptCount, e.CreatedAtUtc,
                   d.JobKey, e.ChainJson, e.RunOptionsJson, e.AttemptLogJson, e.RestartExecutionId
            FROM fn_jobs_execution e
            INNER JOIN fn_jobs_definition d ON d.Id = e.JobDefinitionId
            WHERE {{ExecutionListFilter}}
            ORDER BY e.CreatedAtUtc DESC, e.Id
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement ListExecutionsMySql =
        new(
            "jobs.list_host_executions.mysql",
            $$"""
            SELECT e.Id, e.TenantId, e.JobDefinitionId, e.JobScheduleId,
                   e.Status, e.TriggerKind, e.ScheduledForUtc,
                   e.ErrorMessage, e.StartedAtUtc, e.FinishedAtUtc,
                   e.LeaseId, e.LeaseExpiresAtUtc, e.NextAttemptAtUtc,
                   e.AttemptCount, e.CreatedAtUtc,
                   d.JobKey, e.ChainJson, e.RunOptionsJson, e.AttemptLogJson, e.RestartExecutionId
            FROM fn_jobs_execution e
            INNER JOIN fn_jobs_definition d ON d.Id = e.JobDefinitionId
            WHERE {{ExecutionListFilter}}
            ORDER BY e.CreatedAtUtc DESC, e.Id
            LIMIT @PageSize OFFSET @Offset
            """,
            SqlDataScope.Global);

    public static readonly SqlStatement CountExecutions =
        new(
            "jobs.count_host_executions",
            $$"""
            SELECT COUNT(*)
            FROM fn_jobs_execution e
            WHERE {{ExecutionListFilter}}
            """,
            SqlDataScope.Global);

    // 两种详情查询共用投影，保持与 JobExecutionRecord 的 AOT 序号一致。
    private const string ExecutionDetailProjection =
            """
            SELECT e.Id, e.TenantId, e.JobDefinitionId, e.JobScheduleId,
                   e.Status, e.TriggerKind, e.ScheduledForUtc,
                   e.ErrorMessage, e.StartedAtUtc, e.FinishedAtUtc,
                   e.LeaseId, e.LeaseExpiresAtUtc, e.NextAttemptAtUtc,
                   e.AttemptCount, e.CreatedAtUtc,
                   d.JobKey, e.ChainJson, e.RunOptionsJson, e.AttemptLogJson, e.RestartExecutionId
            FROM fn_jobs_execution e
            INNER JOIN fn_jobs_definition d ON d.Id = e.JobDefinitionId AND d.TenantId IS NULL
            WHERE e.TenantId IS NULL
            """;

    public static readonly SqlStatement FindExecutionById =
        new(
            "jobs.find_host_execution_by_id",
            ExecutionDetailProjection + " AND e.Id = @Id",
            SqlDataScope.Global);

    public static readonly SqlStatement FindChainExecutions =
        new(
            "jobs.find_host_chain_executions",
            ExecutionDetailProjection + " AND e.Id IN @Ids",
            SqlDataScope.HostOnly);

    public static readonly SqlStatement FindScheduleById =
        new(
            "jobs.find_host_schedule_by_id",
            """
            SELECT s.Id, s.TenantId, s.JobDefinitionId, s.TriggerKind, s.CronExpression,
                   s.TimeZoneId, s.OneTimeAtUtc, s.MisfirePolicy, s.IsEnabled,
                   s.NextExecutionAtUtc, s.LastExecutionAtUtc, s.CompletedAtUtc,
                   s.NumberOfRuns, s.NumberOfErrors, s.StartTime, s.EndTime, s.Args,
                   s.CreatedAtUtc, s.CreatedByUserId, s.UpdatedAtUtc, s.UpdatedByUserId,
                   s.Version, d.AllowConcurrentExecutions, s.SuccessorIdsJson,
                   s.SchedulePolicyJson, s.FailureStreak, s.StartupGeneration, d.MaxConcurrentExecutions
            FROM fn_jobs_schedule AS s
            INNER JOIN fn_jobs_definition AS d
                ON d.Id = s.JobDefinitionId AND d.TenantId IS NULL
            WHERE s.Id = @Id AND s.TenantId IS NULL
            """,
            SqlDataScope.HostOnly);

    private const string ScheduleDetailProjection = """
        s.Id, s.TenantId, s.JobDefinitionId, s.TriggerKind, s.CronExpression,
        s.TimeZoneId, s.OneTimeAtUtc, s.MisfirePolicy, s.IsEnabled,
        s.NextExecutionAtUtc, s.LastExecutionAtUtc, s.CompletedAtUtc,
        s.NumberOfRuns, s.NumberOfErrors, s.StartTime, s.EndTime, s.Args,
        s.CreatedAtUtc, s.CreatedByUserId, s.UpdatedAtUtc, s.UpdatedByUserId,
        s.Version, d.JobKey AS JobDefinitionJobKey, d.DisplayName AS JobDefinitionDisplayName, s.SuccessorIdsJson,
        s.SchedulePolicyJson, s.FailureStreak, s.StartupGeneration, s.Description
        """;

    // 暂停与完成都可能是禁用状态。列表与总数共享状态条件，阈值只反映当前计数。
    private const string ScheduleListWhereClause = """
        s.TenantId IS NULL
          AND (@JobDefinitionId IS NULL
               OR s.JobDefinitionId = @JobDefinitionId)
          AND (@TriggerKind IS NULL
               OR s.TriggerKind = @TriggerKind)
          AND (@IsEnabled IS NULL
               OR s.IsEnabled = @IsEnabled)
          AND (@ScheduleState = 'all'
               OR (@ScheduleState = 'completed' AND s.CompletedAtUtc IS NOT NULL)
               OR (s.CompletedAtUtc IS NULL AND (
                   (@ScheduleState = 'enabled' AND s.IsEnabled = 1)
                   OR (@ScheduleState = 'paused' AND s.IsEnabled = 0)
                   OR (@ScheduleState = 'failure_limit' AND s.IsEnabled = 0
                       AND ((s.FailureLimit IS NOT NULL AND s.FailureStreak >= s.FailureLimit)
                            OR (s.TotalFailureLimit IS NOT NULL AND s.NumberOfErrors >= s.TotalFailureLimit))))))
          AND (@Search IS NULL
               OR d.DisplayName LIKE @Search ESCAPE '!'
               OR d.JobKey LIKE @AsciiSearch ESCAPE '!'
               OR s.Description LIKE @Search ESCAPE '!'
               OR s.CronExpression LIKE @AsciiSearch ESCAPE '!')
        """;

    public static readonly SqlStatement FindScheduleDetailById =
        new(
            "jobs.find_host_schedule_detail_by_id",
            $$"""
            SELECT {{ScheduleDetailProjection}}
            FROM fn_jobs_schedule AS s
            INNER JOIN fn_jobs_definition AS d
                ON d.Id = s.JobDefinitionId AND d.TenantId IS NULL
            WHERE s.Id = @Id AND s.TenantId IS NULL
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ListSchedulesSqlServer =
        new(
            "jobs.list_host_schedules.sql_server",
            $$"""
            SELECT {{ScheduleDetailProjection}}
            FROM fn_jobs_schedule AS s
            INNER JOIN fn_jobs_definition AS d
                ON d.Id = s.JobDefinitionId AND d.TenantId IS NULL
            WHERE {{ScheduleListWhereClause}}
            ORDER BY s.CreatedAtUtc DESC, s.Id
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ListSchedulesMySql =
        new(
            "jobs.list_host_schedules.mysql",
            $$"""
            SELECT {{ScheduleDetailProjection}}
            FROM fn_jobs_schedule AS s
            INNER JOIN fn_jobs_definition AS d
                ON d.Id = s.JobDefinitionId AND d.TenantId IS NULL
            WHERE {{ScheduleListWhereClause}}
            ORDER BY s.CreatedAtUtc DESC, s.Id
            LIMIT @PageSize OFFSET @Offset
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement CountSchedules =
        new(
            "jobs.count_host_schedules",
            $$"""
            SELECT COUNT(*)
            FROM fn_jobs_schedule AS s
            INNER JOIN fn_jobs_definition AS d
                ON d.Id = s.JobDefinitionId AND d.TenantId IS NULL
            WHERE {{ScheduleListWhereClause}}
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ListEnabledScheduleDefinitionOptions =
        new(
            "jobs.list_enabled_schedule_definition_options",
            """
            SELECT Id, JobKey, HandlerKind, DisplayName
            FROM fn_jobs_definition
            WHERE TenantId IS NULL
              AND IsEnabled = 1
            ORDER BY DisplayName, JobKey
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertSchedule =
        new(
            "jobs.insert_host_schedule",
            """
            INSERT INTO fn_jobs_schedule
                (Id, TenantId, JobDefinitionId, TriggerKind, CronExpression,
                 TimeZoneId, OneTimeAtUtc, MisfirePolicy, IsEnabled,
                 NextExecutionAtUtc, LastExecutionAtUtc, CompletedAtUtc,
                 NumberOfRuns, NumberOfErrors, StartTime, EndTime, Args,
                 CreatedAtUtc, CreatedByUserId, UpdatedAtUtc, UpdatedByUserId,
                 Version, SuccessorIdsJson, SchedulePolicyJson, FailureLimit, TotalFailureLimit, StartupGeneration, Description)
            VALUES
                (@Id, NULL, @JobDefinitionId, @TriggerKind, @CronExpression,
                 @TimeZoneId, @OneTimeAtUtc, @MisfirePolicy, @IsEnabled,
                 @NextExecutionAtUtc, NULL, NULL,
                 0, 0, @StartTime, @EndTime, @Args,
                 @CreatedAtUtc, @CreatedByUserId, NULL, NULL, @Version, @SuccessorIdsJson, @SchedulePolicyJson, @FailureLimit, @TotalFailureLimit, @StartupGeneration, @Description)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement PauseSchedule =
        new(
            "jobs.pause_host_schedule",
            """
            UPDATE fn_jobs_schedule
            SET IsEnabled = 0,
                UpdatedAtUtc = @UpdatedAtUtc,
                UpdatedByUserId = @UpdatedByUserId,
                Version = @NextVersion
            WHERE Id = @Id
              AND TenantId IS NULL
              AND IsEnabled = 1
              AND CompletedAtUtc IS NULL
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    /// <summary>清零后保持暂停，保留上次派发时间和启动代次。恢复时重新计算下一次时间。</summary>
    public static readonly SqlStatement ResetScheduleCounters = new(
        "jobs.reset_host_schedule_counters",
        """
        UPDATE fn_jobs_schedule
        SET NumberOfRuns = 0, NumberOfErrors = 0, FailureStreak = 0,
            CompletedAtUtc = NULL, NextExecutionAtUtc = NULL,
            UpdatedByUserId = @UpdatedByUserId, UpdatedAtUtc = @UpdatedAtUtc, Version = Version + 1
        WHERE TenantId IS NULL AND Id = @Id AND Version = @Version
          AND IsEnabled = 0 AND TriggerKind = 'cron'
          AND NOT EXISTS (
              SELECT 1 FROM fn_jobs_execution
              WHERE TenantId IS NULL AND JobScheduleId = @Id
                AND Status IN ('pending', 'running', 'cancelling')
          )
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement UpdateSchedule =
        new(
            "jobs.update_host_schedule",
            """
            UPDATE fn_jobs_schedule
            SET TriggerKind = @TriggerKind,
                CronExpression = @CronExpression,
                TimeZoneId = @TimeZoneId,
                OneTimeAtUtc = @OneTimeAtUtc,
                MisfirePolicy = @MisfirePolicy,
                NextExecutionAtUtc = @NextExecutionAtUtc,
                StartTime = @StartTime,
                EndTime = @EndTime,
                Args = @Args,
                SuccessorIdsJson = @SuccessorIdsJson,
                SchedulePolicyJson = @SchedulePolicyJson,
                FailureLimit = @FailureLimit,
                TotalFailureLimit = @TotalFailureLimit,
                Description = @Description,
                StartupGeneration = CASE WHEN @StartupGeneration = 0 THEN COALESCE(StartupGeneration, 0) ELSE NULL END,
                UpdatedAtUtc = @UpdatedAtUtc,
                UpdatedByUserId = @UpdatedByUserId,
                Version = @NextVersion
            WHERE Id = @Id
              AND TenantId IS NULL
              AND CompletedAtUtc IS NULL
              AND (@TotalFailureLimit IS NULL OR NumberOfErrors < @TotalFailureLimit)
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ResumeSchedule =
        new(
            "jobs.resume_host_schedule",
            """
            UPDATE fn_jobs_schedule
            SET IsEnabled = 1, FailureStreak = 0,
                NextExecutionAtUtc = @NextExecutionAtUtc,
                UpdatedAtUtc = @UpdatedAtUtc,
                UpdatedByUserId = @UpdatedByUserId,
                Version = @NextVersion
            WHERE Id = @Id
              AND TenantId IS NULL
              AND IsEnabled = 0
              AND CompletedAtUtc IS NULL
              AND (TotalFailureLimit IS NULL OR NumberOfErrors < TotalFailureLimit)
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement SelectDueSchedulesSqlServer =
        new(
            "jobs.select_due_host_schedules.sql_server",
            """
            SELECT TOP (@BatchSize)
                   s.Id, s.TenantId, s.JobDefinitionId, s.TriggerKind,
                   s.CronExpression, s.TimeZoneId, s.OneTimeAtUtc,
                   s.MisfirePolicy, s.IsEnabled, s.NextExecutionAtUtc,
                   s.LastExecutionAtUtc, s.CompletedAtUtc,
                   s.NumberOfRuns, s.NumberOfErrors, s.StartTime, s.EndTime, s.Args,
                   s.CreatedAtUtc, s.CreatedByUserId,
                   s.UpdatedAtUtc, s.UpdatedByUserId, s.Version,
                   d.AllowConcurrentExecutions, s.SuccessorIdsJson,
                   s.SchedulePolicyJson, s.FailureStreak, s.StartupGeneration, d.MaxConcurrentExecutions
            FROM fn_jobs_schedule AS s WITH (UPDLOCK, READPAST, ROWLOCK)
            INNER JOIN fn_jobs_definition AS d
                ON d.Id = s.JobDefinitionId
               AND d.TenantId IS NULL
               AND d.IsEnabled = 1
            WHERE s.TenantId IS NULL
              AND s.IsEnabled = 1
              AND s.CompletedAtUtc IS NULL
              AND EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1 AND DispatchMode = 'running')
              AND (s.NextExecutionAtUtc <= @Now OR (s.StartupGeneration < @StartupGeneration
                   AND s.CreatedAtUtc <= @Started AND (s.StartTime IS NULL OR s.StartTime <= @Started)
                   AND (s.EndTime IS NULL OR s.EndTime >= @Now)))
            ORDER BY s.NextExecutionAtUtc, s.Id
            """,
            SqlDataScope.HostOnly);

    private const string DueScheduleQueryMySql =
        """
        SELECT s.Id, s.TenantId, s.JobDefinitionId, s.TriggerKind,
               s.CronExpression, s.TimeZoneId, s.OneTimeAtUtc,
               s.MisfirePolicy, s.IsEnabled, s.NextExecutionAtUtc,
               s.LastExecutionAtUtc, s.CompletedAtUtc,
               s.NumberOfRuns, s.NumberOfErrors, s.StartTime, s.EndTime, s.Args,
               s.CreatedAtUtc, s.CreatedByUserId,
               s.UpdatedAtUtc, s.UpdatedByUserId, s.Version,
               d.AllowConcurrentExecutions, s.SuccessorIdsJson,
               s.SchedulePolicyJson, s.FailureStreak, s.StartupGeneration, d.MaxConcurrentExecutions
        FROM fn_jobs_schedule AS s
        INNER JOIN fn_jobs_definition AS d
            ON d.Id = s.JobDefinitionId
           AND d.TenantId IS NULL
           AND d.IsEnabled = 1
        WHERE s.TenantId IS NULL
          AND s.IsEnabled = 1
          AND s.CompletedAtUtc IS NULL
          AND EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1 AND DispatchMode = 'running')
          AND (s.NextExecutionAtUtc <= @Now OR (s.StartupGeneration < @StartupGeneration
               AND s.CreatedAtUtc <= @Started AND (s.StartTime IS NULL OR s.StartTime <= @Started)
               AND (s.EndTime IS NULL OR s.EndTime >= @Now)))
        """;

    public static readonly SqlStatement SelectDueSchedulesMySql = new(
        "jobs.select_due_host_schedules.mysql",
        DueScheduleQueryMySql + "\nORDER BY s.NextExecutionAtUtc, s.Id LIMIT @BatchSize FOR UPDATE SKIP LOCKED",
        SqlDataScope.HostOnly);

    // 保留启动触发的空排序键；只锁本轮选出的计划和启用定义，避免锁住整段候选范围。
    public static readonly SqlStatement SelectDueSchedulesDistributed = new(
        "jobs.select_due_host_schedules.distributed",
        DueScheduleQueryMySql + """

          AND (@AfterId IS NULL
               OR (@AfterTime IS NULL AND (s.NextExecutionAtUtc IS NOT NULL
                   OR (s.NextExecutionAtUtc IS NULL AND s.Id > @AfterId)))
               OR s.NextExecutionAtUtc > @AfterTime
               OR (s.NextExecutionAtUtc = @AfterTime AND s.Id > @AfterId))
        ORDER BY s.NextExecutionAtUtc, s.Id LIMIT @Limit
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement LockDueScheduleDistributed = new(
        "jobs.lock_due_host_schedule.distributed",
        """
        SELECT Id FROM fn_jobs_schedule
        WHERE Id = @Id AND TenantId IS NULL AND Version = @Version
          AND IsEnabled = 1 AND CompletedAtUtc IS NULL
        FOR UPDATE NOWAIT
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement LockScheduleDefinitionDistributed = new(
        "jobs.lock_schedule_host_definition.distributed",
        """
        SELECT Id FROM fn_jobs_definition
        WHERE Id = @JobDefinitionId AND TenantId IS NULL AND IsEnabled = 1
          AND AllowConcurrentExecutions = @AllowConcurrentExecutions
          AND ((MaxConcurrentExecutions IS NULL AND @MaxConcurrentExecutions IS NULL)
               OR MaxConcurrentExecutions = @MaxConcurrentExecutions)
        FOR UPDATE NOWAIT
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement InsertScheduledExecution =
        new(
            "jobs.insert_scheduled_host_execution",
            """
            INSERT INTO fn_jobs_execution
            (Id, TenantId, JobDefinitionId, JobScheduleId,
                 Status, TriggerKind, ScheduledForUtc,
                 ErrorMessage, StartedAtUtc, FinishedAtUtc,
                 LeaseId, LeaseExpiresAtUtc, NextAttemptAtUtc,
                 AttemptCount, CreatedAtUtc, CorrelationJson, ChainJson, RunOptionsJson)
            VALUES
            (@Id, NULL, @JobDefinitionId, @JobScheduleId,
                 @Status, @TriggerKind, @ScheduledForUtc,
                 @ErrorMessage, NULL, @FinishedAtUtc, NULL, NULL, NULL, 0, @CreatedAtUtc, @CorrelationJson, @ChainJson, @RunOptionsJson)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement AdvanceSchedule =
        new(
            "jobs.advance_host_schedule",
            """
            UPDATE fn_jobs_schedule
            SET IsEnabled = @IsEnabled,
                NextExecutionAtUtc = @NextExecutionAtUtc,
                LastExecutionAtUtc =
                    COALESCE(@LastExecutionAtUtc, LastExecutionAtUtc),
                NumberOfRuns = NumberOfRuns + @CreatedRuns,
                NumberOfErrors = NumberOfErrors + @DispatchErrors,
                FailureStreak = FailureStreak + @DispatchErrors,
                StartupGeneration = @NextGeneration,
                CompletedAtUtc = @CompletedAtUtc,
                UpdatedAtUtc = @UpdatedAtUtc,
                Version = @NextVersion
            WHERE Id = @Id
              AND TenantId IS NULL
              AND IsEnabled = 1
              AND CompletedAtUtc IS NULL
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ReadBacklogSqlServer =
        new(
            "jobs.read_backlog.sql_server",
            """
            SELECT COUNT_BIG(*) AS PendingCount,
                   MIN(
                       CASE WHEN NextAttemptAtUtc IS NULL
                                      OR NextAttemptAtUtc <= @ObservedAtUtc
                           THEN CreatedAtUtc
                       END
                   ) AS OldestClaimableCreatedAtUtc,
                   COUNT_BIG(
                       CASE WHEN NextAttemptAtUtc IS NOT NULL
                                      AND NextAttemptAtUtc <= @ObservedAtUtc
                           THEN 1
                       END
                   ) AS DueRetryCount,
                   MIN(
                       CASE WHEN NextAttemptAtUtc IS NOT NULL
                                      AND NextAttemptAtUtc <= @ObservedAtUtc
                           THEN NextAttemptAtUtc
                       END
                   ) AS OldestDueRetryAtUtc
            FROM fn_jobs_execution
            WHERE TenantId IS NULL
              AND Status = @PendingStatus
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ReadBacklogMySql =
        new(
            "jobs.read_backlog.my_sql",
            """
            SELECT COUNT(*) AS PendingCount,
                   MIN(
                       CASE WHEN NextAttemptAtUtc IS NULL
                                      OR NextAttemptAtUtc <= @ObservedAtUtc
                           THEN CreatedAtUtc
                       END
                   ) AS OldestClaimableCreatedAtUtc,
                   COALESCE(
                       SUM(
                           CASE WHEN NextAttemptAtUtc IS NOT NULL
                                          AND NextAttemptAtUtc <= @ObservedAtUtc
                               THEN 1
                               ELSE 0
                           END
                       ),
                       0
                   ) AS DueRetryCount,
                   MIN(
                       CASE WHEN NextAttemptAtUtc IS NOT NULL
                                      AND NextAttemptAtUtc <= @ObservedAtUtc
                           THEN NextAttemptAtUtc
                       END
                   ) AS OldestDueRetryAtUtc
            FROM fn_jobs_execution
            WHERE TenantId IS NULL
              AND Status = @PendingStatus
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement AcquireExecutionsSqlServer =
        new(
            "jobs.acquire_host_executions.sql_server",
            """
            ;WITH Candidate AS
            (
                SELECT e.*,
                       CASE WHEN d.AllowConcurrentExecutions = 0 THEN 1 ELSE d.MaxConcurrentExecutions END AS ConcurrencyLimit,
                       CASE WHEN d.AllowConcurrentExecutions = 0 OR d.MaxConcurrentExecutions IS NOT NULL THEN (
                           SELECT COUNT(*) FROM fn_jobs_execution r
                           WHERE r.TenantId IS NULL AND r.JobDefinitionId = e.JobDefinitionId
                             AND r.Status IN (@RunningStatus, @CancellingStatus)
                       ) ELSE 0 END AS OccupiedSlots,
                       ROW_NUMBER() OVER (
                           PARTITION BY CASE
                               WHEN d.AllowConcurrentExecutions = 0 OR d.MaxConcurrentExecutions IS NOT NULL
                                   THEN e.JobDefinitionId
                               ELSE e.Id
                           END, e.Status
                           ORDER BY e.CreatedAtUtc, e.Id
                       ) AS OverlapRank
                FROM fn_jobs_execution e WITH (UPDLOCK, READPAST, ROWLOCK)
                INNER JOIN fn_jobs_definition d
                    ON d.Id = e.JobDefinitionId
                   AND d.TenantId IS NULL
                WHERE e.TenantId IS NULL
                  AND EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1 AND DispatchMode IN ('running', 'paused'))
                  AND (
                      (e.Status = @PendingStatus
                       AND (e.LeaseExpiresAtUtc IS NULL OR e.LeaseExpiresAtUtc <= @Now)
                       AND (e.NextAttemptAtUtc IS NULL OR e.NextAttemptAtUtc <= @Now))
                      OR (e.Status = @RunningStatus AND e.LeaseExpiresAtUtc <= @Now)
                  )
            ),
            Pending AS
            (
                SELECT TOP (@BatchSize)
                       Id, TenantId, JobDefinitionId, JobScheduleId, Status,
                       TriggerKind, ScheduledForUtc, ErrorMessage, StartedAtUtc,
                       FinishedAtUtc, LeaseId, LeaseExpiresAtUtc, NextAttemptAtUtc,
                       AttemptCount, CreatedAtUtc, ChainJson, RunOptionsJson, AttemptLogJson, RestartExecutionId
                FROM Candidate
                WHERE ConcurrencyLimit IS NULL OR Status = @RunningStatus
                   OR OverlapRank + OccupiedSlots <= ConcurrencyLimit
                ORDER BY CreatedAtUtc, Id
            )
            UPDATE Pending
            SET Status = @RunningStatus,
                LeaseId = @LeaseId,
                LeaseExpiresAtUtc = @LeaseExpiresAtUtc,
                NextAttemptAtUtc = NULL,
                StartedAtUtc = COALESCE(StartedAtUtc, @Now),
                AttemptCount = AttemptCount + 1
            OUTPUT inserted.Id, inserted.TenantId, inserted.JobDefinitionId,
                   inserted.JobScheduleId, inserted.Status, inserted.TriggerKind,
                   inserted.ScheduledForUtc, inserted.ErrorMessage,
                   inserted.StartedAtUtc, inserted.FinishedAtUtc, inserted.LeaseId,
                   inserted.LeaseExpiresAtUtc, inserted.NextAttemptAtUtc,
                   inserted.AttemptCount, inserted.CreatedAtUtc,
                   CAST(NULL AS varchar(64)) AS JobKey, inserted.ChainJson,
                   inserted.RunOptionsJson, inserted.AttemptLogJson, inserted.RestartExecutionId;
            """,
            SqlDataScope.HostOnly);

    private const string ClaimableExecutionSource =
        """
        FROM fn_jobs_execution e
        INNER JOIN fn_jobs_definition d
            ON d.Id = e.JobDefinitionId
           AND d.TenantId IS NULL
        INNER JOIN (
            SELECT inner_e.Id, inner_e.Status,
                   CASE WHEN inner_d.AllowConcurrentExecutions = 0 THEN 1 ELSE inner_d.MaxConcurrentExecutions END AS ConcurrencyLimit,
                   CASE WHEN inner_d.AllowConcurrentExecutions = 0 OR inner_d.MaxConcurrentExecutions IS NOT NULL THEN (
                       SELECT COUNT(*) FROM fn_jobs_execution r
                       WHERE r.TenantId IS NULL AND r.JobDefinitionId = inner_e.JobDefinitionId
                         AND r.Status IN (@RunningStatus, @CancellingStatus)
                   ) ELSE 0 END AS OccupiedSlots,
                   ROW_NUMBER() OVER (
                       PARTITION BY CASE
                           WHEN inner_d.AllowConcurrentExecutions = 0 OR inner_d.MaxConcurrentExecutions IS NOT NULL
                               THEN inner_e.JobDefinitionId
                           ELSE inner_e.Id
                       END, inner_e.Status
                       ORDER BY inner_e.CreatedAtUtc, inner_e.Id
                   ) AS OverlapRank
            FROM fn_jobs_execution inner_e
            INNER JOIN fn_jobs_definition inner_d
                ON inner_d.Id = inner_e.JobDefinitionId
               AND inner_d.TenantId IS NULL
            WHERE inner_e.TenantId IS NULL
              AND EXISTS (SELECT 1 FROM fn_jobs_control WHERE ControlKey = 1 AND DispatchMode IN ('running', 'paused'))
              AND (
                  (inner_e.Status = @PendingStatus
                   AND (inner_e.LeaseExpiresAtUtc IS NULL
                        OR inner_e.LeaseExpiresAtUtc <= @Now)
                   AND (inner_e.NextAttemptAtUtc IS NULL
                        OR inner_e.NextAttemptAtUtc <= @Now))
                  OR (inner_e.Status = @RunningStatus
                      AND inner_e.LeaseExpiresAtUtc <= @Now)
              )
        ) ranked ON ranked.Id = e.Id
        WHERE (ranked.ConcurrencyLimit IS NULL OR ranked.Status = @RunningStatus
           OR ranked.OverlapRank + ranked.OccupiedSlots <= ranked.ConcurrencyLimit)
        """;

    public static readonly SqlStatement SelectClaimableExecutionIdsMySql = new(
        "jobs.select_claimable_host_execution_ids.mysql",
        "SELECT e.Id\n" + ClaimableExecutionSource + "\nORDER BY e.CreatedAtUtc, e.Id LIMIT @BatchSize FOR UPDATE SKIP LOCKED",
        SqlDataScope.HostOnly);

    // 游标只过滤外层结果，保持原并发排名和占用量计算覆盖整组待领取任务。
    public static readonly SqlStatement SelectClaimableExecutionsDistributed = new(
        "jobs.select_claimable_host_executions.distributed",
        "SELECT e.Id, e.NextAttemptAtUtc, e.CreatedAtUtc\n" + ClaimableExecutionSource + """

          AND (@AfterId IS NULL OR e.CreatedAtUtc > @AfterTime
               OR (e.CreatedAtUtc = @AfterTime AND e.Id > @AfterId))
        ORDER BY e.CreatedAtUtc, e.Id LIMIT @Limit
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement LockClaimableExecutionDistributed = new(
        "jobs.lock_claimable_host_execution.distributed",
        """
        SELECT Id FROM fn_jobs_execution WHERE Id = @Id AND TenantId IS NULL
          AND ((Status = @PendingStatus
                AND (LeaseExpiresAtUtc IS NULL OR LeaseExpiresAtUtc <= @Now)
                AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= @Now))
               OR (Status = @RunningStatus AND LeaseExpiresAtUtc <= @Now))
        FOR UPDATE NOWAIT
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement ClaimExecutionsDistributed = new(
        "jobs.claim_host_executions.distributed",
        """
        UPDATE fn_jobs_execution
        SET Status = @RunningStatus, LeaseId = @LeaseId, LeaseExpiresAtUtc = @LeaseExpiresAtUtc,
            NextAttemptAtUtc = NULL, StartedAtUtc = COALESCE(StartedAtUtc, @Now),
            AttemptCount = AttemptCount + 1
        WHERE TenantId IS NULL AND Id IN @Ids
          AND ((Status = @PendingStatus
                AND (LeaseExpiresAtUtc IS NULL OR LeaseExpiresAtUtc <= @Now)
                AND (NextAttemptAtUtc IS NULL OR NextAttemptAtUtc <= @Now))
               OR (Status = @RunningStatus AND LeaseExpiresAtUtc <= @Now))
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement ClaimExecutionsByIdsMySql =
        new(
            "jobs.claim_host_executions_by_ids.mysql",
            """
            UPDATE fn_jobs_execution
            SET Status = @RunningStatus,
                LeaseId = @LeaseId,
                LeaseExpiresAtUtc = @LeaseExpiresAtUtc,
                NextAttemptAtUtc = NULL,
                StartedAtUtc = COALESCE(StartedAtUtc, @Now),
                AttemptCount = AttemptCount + 1
            WHERE TenantId IS NULL
              AND Id IN @Ids
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement SelectExecutionsByLeaseMySql =
        new(
            "jobs.select_host_executions_by_lease.mysql",
            """
            SELECT e.Id, e.TenantId, e.JobDefinitionId, e.JobScheduleId,
                   e.Status, e.TriggerKind, e.ScheduledForUtc,
                   e.ErrorMessage, e.StartedAtUtc, e.FinishedAtUtc,
                   e.LeaseId, e.LeaseExpiresAtUtc, e.NextAttemptAtUtc,
                   e.AttemptCount, e.CreatedAtUtc,
                   d.JobKey, e.ChainJson, e.RunOptionsJson, e.AttemptLogJson, e.RestartExecutionId
            FROM fn_jobs_execution e
            INNER JOIN fn_jobs_definition d ON d.Id = e.JobDefinitionId
            WHERE e.LeaseId = @LeaseId
            ORDER BY e.CreatedAtUtc, e.Id
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement RenewExecutionLease =
        new(
            "jobs.renew_host_execution_lease",
            """
            UPDATE fn_jobs_execution
            SET LeaseExpiresAtUtc = @LeaseExpiresAtUtc
            WHERE TenantId IS NULL
              AND LeaseId = @LeaseId
              AND Status IN (@RunningStatus, @CancellingStatus)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement CancelPendingExecution =
        new(
            "jobs.cancel_pending_host_execution",
            """
            UPDATE fn_jobs_execution
            SET Status = @CancelledStatus,
                FinishedAtUtc = @FinishedAtUtc,
                LeaseId = NULL,
                LeaseExpiresAtUtc = NULL,
                NextAttemptAtUtc = NULL,
                ErrorMessage = NULL
            WHERE Id = @Id
              AND TenantId IS NULL
              AND Status = @PendingStatus
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement RequestCancelRunningExecution =
        new(
            "jobs.request_cancel_running_host_execution",
            """
            UPDATE fn_jobs_execution
            SET Status = @CancellingStatus
            WHERE Id = @Id
              AND TenantId IS NULL
              AND Status = @RunningStatus
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement IsExecutionCancellationRequested =
        new(
            "jobs.is_host_execution_cancellation_requested",
            """
            SELECT COUNT(*)
            FROM fn_jobs_execution
            WHERE Id = @Id
              AND TenantId IS NULL
              AND Status = @CancellingStatus
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkExecutionCancelled =
        new(
            "jobs.mark_host_execution_cancelled",
            """
            UPDATE fn_jobs_execution
            SET AttemptLogJson = @AttemptLogJson,
                Status = @CancelledStatus,
                FinishedAtUtc = @FinishedAtUtc,
                LeaseId = NULL,
                LeaseExpiresAtUtc = NULL,
                NextAttemptAtUtc = NULL,
                ErrorMessage = NULL
            WHERE Id = @Id
              AND LeaseId = @LeaseId
              AND Status IN (@RunningStatus, @CancellingStatus)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement FinalizeExpiredCancellationRequests =
        new(
            "jobs.finalize_expired_host_execution_cancellations",
            """
            UPDATE fn_jobs_execution
            SET Status = @CancelledStatus,
                FinishedAtUtc = @FinishedAtUtc,
                LeaseId = NULL,
                LeaseExpiresAtUtc = NULL,
                NextAttemptAtUtc = NULL,
                ErrorMessage = NULL
            WHERE TenantId IS NULL
              AND Status = @CancellingStatus
              AND LeaseExpiresAtUtc <= @Now
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkExecutionSucceeded =
        new(
            "jobs.mark_host_execution_succeeded",
            """
            UPDATE fn_jobs_execution
            SET AttemptLogJson = @AttemptLogJson,
                Status = @SucceededStatus,
                FinishedAtUtc = @FinishedAtUtc,
                LeaseId = NULL,
                LeaseExpiresAtUtc = NULL,
                NextAttemptAtUtc = NULL,
                ErrorMessage = NULL
            WHERE Id = @Id
              AND LeaseId = @LeaseId
              AND Status = @RunningStatus
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement MarkExecutionFailed =
        new(
            "jobs.mark_host_execution_failed",
            """
            UPDATE fn_jobs_execution
            SET AttemptLogJson = @AttemptLogJson,
                Status = @FailedStatus,
                FinishedAtUtc = @FinishedAtUtc,
                LeaseId = NULL,
                LeaseExpiresAtUtc = NULL,
                NextAttemptAtUtc = NULL,
                ErrorMessage = @ErrorMessage
            WHERE Id = @Id
              AND LeaseId = @LeaseId
              AND Status = @RunningStatus
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement RescheduleExecution =
        new(
            "jobs.reschedule_host_execution",
            """
            UPDATE fn_jobs_execution
            SET AttemptLogJson = @AttemptLogJson,
                Status = @PendingStatus,
                FinishedAtUtc = NULL,
                LeaseId = NULL,
                LeaseExpiresAtUtc = NULL,
                NextAttemptAtUtc = @NextAttemptAtUtc,
                ErrorMessage = @ErrorMessage
            WHERE Id = @Id
              AND LeaseId = @LeaseId
              AND Status = @RunningStatus
            """,
            SqlDataScope.HostOnly);

    /// <summary>查询已启用作业定义的去重分组名，对应 Admin.NET ListJobGroup。</summary>
    public static readonly SqlStatement ListJobGroups =
        new(
            "jobs.list_host_job_groups",
            """
            SELECT DISTINCT GroupName
            FROM fn_jobs_definition
            WHERE TenantId IS NULL
              AND GroupName IS NOT NULL
              AND GroupName <> ''
            ORDER BY GroupName
            """,
            SqlDataScope.HostOnly);

    /// <summary>统计作业定义下仍处于启用状态的计划数，用于删除前置校验。</summary>
    public static readonly SqlStatement CountActiveSchedulesByDefinition =
        new(
            "jobs.count_active_schedules_by_definition",
            """
            SELECT COUNT(*)
            FROM fn_jobs_schedule
            WHERE TenantId IS NULL
              AND JobDefinitionId = @JobDefinitionId
              AND IsEnabled = 1
            """,
            SqlDataScope.HostOnly);

    /// <summary>统计作业定义下未终结的执行记录数（pending/running/cancelling），用于删除前置校验。</summary>
    public static readonly SqlStatement CountActiveExecutionsByDefinition =
        new(
            "jobs.count_active_executions_by_definition",
            """
            SELECT COUNT(*)
            FROM fn_jobs_execution
            WHERE TenantId IS NULL
              AND JobDefinitionId = @JobDefinitionId
              AND Status IN ('pending', 'running', 'cancelling')
            """,
            SqlDataScope.HostOnly);

    /// <summary>
    /// 判断作业定义是否已有有效 running/cancelling 租约，供调度物化 gate 使用。
    /// </summary>
    public static readonly SqlStatement HasActiveRunningForDefinition =
        new(
            "jobs.has_active_running_for_definition",
            """
            SELECT COUNT(*)
            FROM fn_jobs_execution
            WHERE TenantId IS NULL
              AND JobDefinitionId = @JobDefinitionId
              AND Status IN (@RunningStatus, @CancellingStatus)
              AND LeaseExpiresAtUtc > @Now
            """,
            SqlDataScope.HostOnly);

    /// <summary>删除作业定义关联的全部计划，解除外键约束后才能删除定义本身。</summary>
    public static readonly SqlStatement DeleteSchedulesByDefinition =
        new(
            "jobs.delete_schedules_by_definition",
            """
            DELETE FROM fn_jobs_schedule
            WHERE TenantId IS NULL
              AND JobDefinitionId = @JobDefinitionId
            """,
            SqlDataScope.HostOnly);

    /// <summary>硬删除作业定义，调用前必须已清理关联计划并确认无活跃执行。</summary>
    public static readonly SqlStatement DeleteDefinition =
        new(
            "jobs.delete_host_definition",
            """
            DELETE FROM fn_jobs_definition
            WHERE Id = @Id
              AND TenantId IS NULL
              AND IsEnabled = 0
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    /// <summary>统计任务计划下未终结的执行记录数，用于删除前置校验。</summary>
    public static readonly SqlStatement CountActiveExecutionsBySchedule =
        new(
            "jobs.count_active_executions_by_schedule",
            """
            SELECT COUNT(*)
            FROM fn_jobs_execution
            WHERE TenantId IS NULL
              AND JobScheduleId = @JobScheduleId
              AND Status IN ('pending', 'running', 'cancelling')
            """,
            SqlDataScope.HostOnly);

    /// <summary>硬删除任务计划，调用前必须确认无活跃执行。</summary>
    public static readonly SqlStatement DeleteSchedule =
        new(
            "jobs.delete_host_schedule",
            """
            DELETE FROM fn_jobs_schedule
            WHERE Id = @Id
              AND TenantId IS NULL
              AND Version = @Version
            """,
            SqlDataScope.HostOnly);

    /// <summary>清空作业定义下的终态执行记录（成功/失败/已取消），保留 pending/running/cancelling。</summary>
    public static readonly SqlStatement ClearExecutionsByDefinition =
        new(
            "jobs.clear_executions_by_definition",
            """
            DELETE TOP (500) FROM fn_jobs_execution
            WHERE TenantId IS NULL
              AND JobDefinitionId = @JobDefinitionId
              AND Status IN ('succeeded', 'failed', 'cancelled')
              AND CreatedAtUtc <= @CutoffUtc
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ClearExecutionsByDefinitionMySql =
        new(
            "jobs.clear_executions_by_definition.mysql",
            """
            DELETE FROM fn_jobs_execution
            WHERE TenantId IS NULL
              AND JobDefinitionId = @JobDefinitionId
              AND Status IN ('succeeded', 'failed', 'cancelled')
              AND CreatedAtUtc <= @CutoffUtc
            ORDER BY CreatedAtUtc, Id LIMIT 500
            """,
            SqlDataScope.HostOnly);

    // 计数在执行终态事务内递增。MySQL 按赋值顺序求值，两次判定均需使用递增前的值。
    private const string PauseOnFailure = """
        ((FailureLimit IS NOT NULL AND FailureStreak + 1 >= FailureLimit)
        OR (TotalFailureLimit IS NOT NULL AND NumberOfErrors + 1 >= TotalFailureLimit))
        """;

    /// <summary>递增任务计划出错次数，执行记录终态为 failed 时由执行器调用。</summary>
    public static readonly SqlStatement IncrementScheduleErrorCount =
        new(
            "jobs.increment_schedule_error_count",
            $"""
            UPDATE fn_jobs_schedule
            SET Version = Version + CASE WHEN {PauseOnFailure} AND IsEnabled = 1 THEN 1 ELSE 0 END,
                IsEnabled = CASE WHEN {PauseOnFailure} THEN 0 ELSE IsEnabled END,
                FailureStreak = FailureStreak + 1,
                NumberOfErrors = NumberOfErrors + 1
            WHERE Id = @Id
              AND TenantId IS NULL
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement ResetFailureStreak = new(
        "jobs.reset_failure_streak",
        "UPDATE fn_jobs_schedule SET FailureStreak = 0 WHERE TenantId IS NULL AND Id = @Id AND FailureStreak > 0",
        SqlDataScope.HostOnly);

    // 只有一个事务能占用该中止点，回执与新执行同时提交或回滚。
    public static readonly SqlStatement ReserveRestart = new(
        "jobs.reserve_restart",
        """
        UPDATE fn_jobs_execution SET RestartExecutionId = @RestartId
        WHERE TenantId IS NULL AND Id = @Id AND Status = @Status AND RestartExecutionId IS NULL
        """, SqlDataScope.HostOnly);

    public static readonly SqlStatement UpsertWorkerHeartbeat =
        new(
            "jobs.upsert_worker_heartbeat",
            """
            MERGE fn_jobs_worker_instance AS target
            USING (SELECT @InstanceId AS InstanceId) AS source
                ON target.InstanceId = source.InstanceId
            WHEN MATCHED THEN
                UPDATE SET LastHeartbeatAtUtc = @LastHeartbeatAtUtc,
                           WorkerVersion = @WorkerVersion
            WHEN NOT MATCHED THEN
                INSERT (InstanceId, TenantId, HostProfile, StartedAtUtc,
                        LastHeartbeatAtUtc, WorkerVersion)
                VALUES (@InstanceId, NULL, @HostProfile, @StartedAtUtc,
                        @LastHeartbeatAtUtc, @WorkerVersion);
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement UpsertWorkerHeartbeatMySql =
        new(
            "jobs.upsert_worker_heartbeat.mysql",
            """
            INSERT INTO fn_jobs_worker_instance
                (InstanceId, TenantId, HostProfile, StartedAtUtc,
                 LastHeartbeatAtUtc, WorkerVersion)
            VALUES
                (@InstanceId, NULL, @HostProfile, @StartedAtUtc,
                 @LastHeartbeatAtUtc, @WorkerVersion)
            ON DUPLICATE KEY UPDATE
                LastHeartbeatAtUtc = VALUES(LastHeartbeatAtUtc),
                WorkerVersion = VALUES(WorkerVersion)
            """,
            SqlDataScope.HostOnly);

    public static readonly SqlStatement DeleteExpiredWorkerInstances = new(
        "jobs.delete_expired_worker_instances",
        "DELETE TOP (500) FROM fn_jobs_worker_instance WHERE TenantId IS NULL AND LastHeartbeatAtUtc < @CutoffUtc",
        SqlDataScope.HostOnly);
    public static readonly SqlStatement DeleteExpiredWorkerInstancesMySql = new(
        "jobs.delete_expired_worker_instances.mysql",
        "DELETE FROM fn_jobs_worker_instance WHERE TenantId IS NULL AND LastHeartbeatAtUtc < @CutoffUtc ORDER BY LastHeartbeatAtUtc, InstanceId LIMIT 500",
        SqlDataScope.HostOnly);

    public static readonly SqlStatement ListWorkerInstances =
        new(
            "jobs.list_worker_instances",
            """
            SELECT InstanceId, HostProfile, StartedAtUtc,
                   LastHeartbeatAtUtc, WorkerVersion
            FROM fn_jobs_worker_instance
            WHERE TenantId IS NULL AND LastHeartbeatAtUtc >= @RecentSinceUtc
            ORDER BY LastHeartbeatAtUtc DESC, InstanceId
            """,
            SqlDataScope.HostOnly);    public static readonly SqlStatement CountDefinitionsFiltered = new(
        "jobs.countdefinitions.filtered",
        CountDefinitions.Text + " AND (@JobKey IS NULL OR JobKey LIKE @JobKey ESCAPE '!') AND (@DisplayName IS NULL OR DisplayName LIKE @DisplayName ESCAPE '!') AND (@GroupName IS NULL OR GroupName = @GroupName) AND (@Status IS NULL OR (@Status = 'enabled' AND IsEnabled = 1) OR (@Status = 'disabled' AND IsEnabled = 0))", CountDefinitions.Scope, CountDefinitions.TenantBinding);
    public static readonly SqlStatement ListDefinitionsSqlServerFiltered = new(
        "jobs.listdefinitionssqlserver.filtered",
        ListDefinitionsSqlServer.Text.Replace("ORDER BY", " AND (@JobKey IS NULL OR JobKey LIKE @JobKey ESCAPE '!') AND (@DisplayName IS NULL OR DisplayName LIKE @DisplayName ESCAPE '!') AND (@GroupName IS NULL OR GroupName = @GroupName) AND (@Status IS NULL OR (@Status = 'enabled' AND IsEnabled = 1) OR (@Status = 'disabled' AND IsEnabled = 0)) ORDER BY", StringComparison.Ordinal),
        ListDefinitionsSqlServer.Scope, ListDefinitionsSqlServer.TenantBinding);
    public static readonly SqlStatement ListDefinitionsMySqlFiltered = new(
        "jobs.listdefinitionsmysql.filtered",
        ListDefinitionsMySql.Text.Replace("ORDER BY", " AND (@JobKey IS NULL OR JobKey LIKE @JobKey ESCAPE '!') AND (@DisplayName IS NULL OR DisplayName LIKE @DisplayName ESCAPE '!') AND (@GroupName IS NULL OR GroupName = @GroupName) AND (@Status IS NULL OR (@Status = 'enabled' AND IsEnabled = 1) OR (@Status = 'disabled' AND IsEnabled = 0)) ORDER BY", StringComparison.Ordinal),
        ListDefinitionsMySql.Scope, ListDefinitionsMySql.TenantBinding);

}
