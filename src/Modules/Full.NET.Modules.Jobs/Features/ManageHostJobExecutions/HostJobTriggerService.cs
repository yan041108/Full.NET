using Full.NET.Abstractions.Ids;
using Full.NET.Abstractions.Messaging;
using Full.NET.Abstractions.Results;
using Full.NET.Abstractions.Time;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Jobs.Contracts;
using Full.NET.Modules.Jobs.Execution;
using Full.NET.Modules.Jobs.Features.ManageHostJobDefinitions;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Jobs.Middleware;
using Full.NET.Modules.Jobs.Persistence;

namespace Full.NET.Modules.Jobs.Features.ManageHostJobExecutions;

/// <summary>为启用的 Host 作业定义持久化一条手动执行记录，并在提交后尝试调度待执行任务。</summary>
internal sealed class HostJobTriggerService(
    IQueryExecutor queryExecutor,
    ICommandExecutor commandExecutor,
    ICommandTransaction transaction,
    HostJobExecutionQueryService queries,
    JobExecutionRunner runner,
    IClock clock,
    IIdGenerator idGenerator,
    ICurrentTenant currentTenant,
    ICurrentTenantContextWriter tenantContextWriter)
{
    /// <summary>建立新的手动执行记录，并尝试处理一批待执行任务。</summary>
    /// <param name="definitionId">要触发的已启用作业定义标识。</param>
    /// <param name="cancellationToken">调用取消令牌。</param>
    /// <returns>本次记录的查询快照，可能仍待执行；定义不存在或停用时返回失败。</returns>
    /// <remarks>调度或回查发生在创建事务之后；取消不撤销已提交的记录，重发请求可能新建另一条记录。</remarks>
    public Task<Result<HostJobExecutionResponse>> TriggerAsync(
        Guid definitionId,
        CancellationToken cancellationToken = default) =>
        HostJobsHostContextScope.RunAsync(
            currentTenant,
            tenantContextWriter,
            () => TriggerInHostContextAsync(definitionId, cancellationToken));

    private async Task<Result<HostJobExecutionResponse>> TriggerInHostContextAsync(
        Guid definitionId,
        CancellationToken cancellationToken)
    {
        var createResult = await transaction.ExecuteResultAsync(
                token => CreatePendingExecutionAsync(definitionId, token),
                cancellationToken)
            .ConfigureAwait(false);
        if (!createResult.IsSuccess)
        {
            return Result<HostJobExecutionResponse>.Failure(createResult.Error!);
        }

        await runner.ProcessPendingAsync(cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return await queries.GetByIdAsync(createResult.Value, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<Guid>> CreatePendingExecutionAsync(
        Guid definitionId,
        CancellationToken cancellationToken)
    {
        var definition = await queryExecutor.QuerySingleOrDefaultAsync<JobDefinitionRecord>(
                JobSql.FindDefinitionById,
                JobsSqlParameters.Create(("Id", definitionId)),
                cancellationToken)
            .ConfigureAwait(false);
        if (definition is null)
        {
            return HostJobDefinitionQueryService.DefinitionNotFound<Guid>();
        }

        if (!definition.IsEnabled)
        {
            return Result<Guid>.Failure(new Error(
                JobsErrorCodes.DefinitionDisabled,
                "The job definition is disabled.",
                ErrorType.Validation));
        }

        var executionId = idGenerator.NewId();
        var now = clock.UtcNow;
        await commandExecutor.ExecuteAsync(
                JobSql.InsertExecution,
                JobsSqlParameters.Create(
                    ("CorrelationJson", Full.NET.Abstractions.Observability.LogCorrelationContext.Capture().ToJson()),
                    ("Id", executionId),
                    ("JobDefinitionId", definitionId),
                    ("Status", JobExecutionStatuses.Pending),
                    ("TriggerKind", JobTriggerKinds.Manual),
                    ("CreatedAtUtc", now)
                ),
                cancellationToken)
            .ConfigureAwait(false);

        return Result<Guid>.Success(executionId);
    }
}
