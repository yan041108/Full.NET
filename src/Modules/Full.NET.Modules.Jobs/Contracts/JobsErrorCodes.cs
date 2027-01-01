namespace Full.NET.Modules.Jobs.Contracts;

/// <summary>
/// Jobs 模块对外发布的稳定错误码目录；所有错误码以 <c>jobs.</c> 前缀持久化。
/// </summary>
/// <remarks>
/// 机器码稳定性：发布后错误码前缀与字符串不可改名或删除，新增只能追加；
/// 调用方按精确匹配判断失败原因，<see cref="All"/> 返回当前已发布的全集用于审计与客户端校验。
/// </remarks>
public static class JobsErrorCodes
{
    /// <summary>Jobs 模块所有错误码的前缀。</summary>
    public const string Prefix = "jobs.";

    /// <summary>作业定义标识不存在或已删除。</summary>
    public const string DefinitionNotFound = "jobs.definition_not_found";

    /// <summary>乐观并发冲突：作业定义已被其他请求修改。</summary>
    public const string DefinitionConcurrencyConflict = "jobs.definition_concurrency_conflict";

    /// <summary>作业业务键已存在，禁止重复创建。</summary>
    public const string DefinitionJobKeyExists = "jobs.definition_job_key_exists";

    /// <summary>作业定义字段或调度参数校验失败。</summary>
    public const string DefinitionValidationFailed = "jobs.definition_validation_failed";

    /// <summary>创建/更新作业时必须指定有效的处理器种类。</summary>
    public const string HandlerKindRequired = "jobs.handler_kind_required";

    /// <summary>HTTP 处理器将敏感头放入普通 Headers 集合，必须移到 SensitiveHeaders。</summary>
    public const string SensitiveHeaderInPlainHeaders =
        "jobs.sensitive_header_in_plain_headers";

    /// <summary>作业定义已被禁用，禁止触发新的执行。</summary>
    public const string DefinitionDisabled = "jobs.definition_disabled";

    /// <summary>作业定义仍存在活跃计划或执行记录，禁止删除。</summary>
    public const string DefinitionHasActiveDependents = "jobs.definition_has_active_dependents";

    /// <summary>未在处理器注册表中找到对应 HandlerKind 的实现。</summary>
    public const string HandlerNotFound = "jobs.handler_not_found";

    /// <summary>执行标识不存在或属于其他租户。</summary>
    public const string ExecutionNotFound = "jobs.execution_not_found";

    /// <summary>执行已终结或当前状态不支持取消。</summary>
    public const string ExecutionNotCancellable = "jobs.execution_not_cancellable";

    /// <summary>该执行不是可重跑的终态或中止点。</summary>
    public const string ExecutionNotRestartable = "jobs.execution_not_restartable";

    /// <summary>计划标识不存在或已被删除。</summary>
    public const string ScheduleNotFound = "jobs.schedule_not_found";

    /// <summary>乐观并发冲突：任务计划已被其他请求修改。</summary>
    public const string ScheduleConcurrencyConflict =
        "jobs.schedule_concurrency_conflict";

    /// <summary>任务计划字段或 Cron/间隔表达式校验失败。</summary>
    public const string ScheduleValidationFailed =
        "jobs.schedule_validation_failed";

    /// <summary>仍有执行记录未结束时，禁止删除计划或重置其计数。</summary>
    public const string ScheduleHasActiveExecutions = "jobs.schedule_has_active_executions";

    /// <summary>批量计划状态变更请求无效或超出允许数量。</summary>
    public const string ScheduleInvalidBatch = "jobs.schedule_invalid_batch";

    /// <summary>已发布的全部 Jobs 错误码集合。</summary>
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(
    [
        DefinitionNotFound,
        DefinitionConcurrencyConflict,
        DefinitionJobKeyExists,
        DefinitionValidationFailed,
        HandlerKindRequired,
        SensitiveHeaderInPlainHeaders,
        DefinitionDisabled,
        DefinitionHasActiveDependents,
        HandlerNotFound,
        ExecutionNotFound,
        ExecutionNotCancellable,
        ExecutionNotRestartable,
        ScheduleNotFound,
        ScheduleConcurrencyConflict,
        ScheduleValidationFailed,
        ScheduleHasActiveExecutions,
        ScheduleInvalidBatch,
        DispatchStopped,
        ControlConflict,
        ControlInvalid,
        TriggerConflict,
    ]);

    /// <summary>紧急停调中，无法提交新的执行。</summary>
    public const string DispatchStopped = "jobs.dispatch_stopped";

    /// <summary>调度状态已改变，请刷新后确认。</summary>
    public const string ControlConflict = "jobs.control_conflict";

    /// <summary>调度模式或版本无效。</summary>
    public const string ControlInvalid = "jobs.control_invalid";

    /// <summary>请求标识已用于其他任务或执行顺序。</summary>
    public const string TriggerConflict = "jobs.trigger_conflict";
}
