using System.Text.Json;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Persistence;
using Full.NET.Modules.Jobs.Serialization;

namespace Full.NET.Modules.Jobs.Execution;

/// <summary>仅冻结本次计划的参数、重试和单次执行超时覆盖，避免排队、重领时读取已被修改的计划。</summary>
internal sealed record JobRunOptions(string? Args, int? RetryCount, int? RetryDelaySeconds, int? ExecutionTimeoutSeconds = null)
{
    private static JobsJsonSerializerContext Json => JobsJsonSerializerContext.Default;

    internal static string? StorePolicy(JobSchedulePolicy? policy) =>
        policy is null ? null : JsonSerializer.Serialize(policy, Json.JobSchedulePolicy);

    internal static JobSchedulePolicy? Policy(JobScheduleRecord row) =>
        row.SchedulePolicyJson is null ? null : JsonSerializer.Deserialize(row.SchedulePolicyJson, Json.JobSchedulePolicy);

    internal static string? Snapshot(JobScheduleRecord row, JobSchedulePolicy? policy) =>
        row.Args is null && policy?.RetryCount is null && policy?.RetryDelaySeconds is null
            && policy?.ExecutionTimeoutSeconds is null
            ? null : JsonSerializer.Serialize(new JobRunOptions(row.Args, policy?.RetryCount, policy?.RetryDelaySeconds,
                policy?.ExecutionTimeoutSeconds), Json.JobRunOptions);

    internal static JobRunOptions? Read(JobExecutionRecord row) =>
        row.RunOptionsJson is null ? null : JsonSerializer.Deserialize(row.RunOptionsJson, Json.JobRunOptions);

    internal static bool ValidPolicy(JobDefinitionRecord definition, string? args, JobSchedulePolicy? policy)
    {
        if (!ValidArgs(definition.HandlerKind, args)) return false;
        if (definition.HandlerKind != JobHandlerKinds.Http || policy?.RetryCount is not > 0) return true;
        // 显式要求自动重试时，在保存前检查本轮实际使用的 HTTP 方法。
        try
        {
            return (args ?? definition.ArgsJson) is { } json
                && JsonSerializer.Deserialize(json, Json.HttpJobArgs) is { } value
                && HttpJobArgsValidator.IsSafeToRetry(value.Method);
        }
        catch (JsonException) { return false; }
    }

    internal static bool ValidArgs(string handlerKind, string? args)
    {
        if (args is null) return true;
        // Ping 不接收参数。未知执行器须先提供参数校验，避免保存后到执行时才失败。
        if (handlerKind != JobHandlerKinds.Http || args.Length > 500) return false;
        try
        {
            // HTTP 覆盖是整份替换，不能继承旧凭据到不同地址，也不允许在计划中指定密钥引用。
            var value = JsonSerializer.Deserialize(args, Json.HttpJobArgs);
            return value is { SecretHeaders: null } && HttpJobArgsValidator.TryValidate(value, true, out _);
        }
        catch (JsonException) { return false; }
    }

    internal static JobAttemptResponse[] Attempts(JobExecutionRecord row) =>
        row.AttemptLogJson is null ? [] : JsonSerializer.Deserialize(row.AttemptLogJson, Json.JobAttemptResponseArray) ?? [];

    internal static string Append(JobExecutionRecord row, DateTimeOffset start, DateTimeOffset finish,
        string status, string? error = null, DateTimeOffset? retryAt = null)
    {
        // 只写入模块机器码，禁止原始异常、地址及凭据进入操作员可见的尝试详情。
        var code = error is null ? null : error.StartsWith("jobs.", StringComparison.Ordinal)
            && error.Length <= 96 && error.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_')
                ? error : "jobs.handler_failed";
        var attempt = new JobAttemptResponse(row.AttemptCount, start, finish, status, code, retryAt);
        JobAttemptResponse[] attempts = [.. Attempts(row).TakeLast(31), attempt];
        return JsonSerializer.Serialize(attempts, Json.JobAttemptResponseArray);
    }
}
