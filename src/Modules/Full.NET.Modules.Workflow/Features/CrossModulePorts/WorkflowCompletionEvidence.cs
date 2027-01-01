using Full.NET.Abstractions.Tenancy;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Contracts;

namespace Full.NET.Modules.Workflow.Features.CrossModulePorts;

/// <summary>完成消息只用于定位，受益人、版本和终态均以工作流持久化记录为准。</summary>
internal sealed class WorkflowCompletionEvidence(IQueryExecutor queries, ICurrentTenant tenant) : IWorkflowCompletionEvidence
{
    private static readonly SqlStatement Find = new("workflow.find_completion_evidence", """
        SELECT CompletedAtUtc FROM fn_workflow_instance
        WHERE TenantId = @TenantId AND TenantScopeKey = @TenantScopeKey AND ScopeKey = 'tenant'
          AND Id = @InstanceId AND StartedById = @UserId AND DefinitionVersionId = @DefinitionVersionId
          AND BusinessType = @BusinessType AND BusinessId = @BusinessId
          AND StatusKey = 'completed' AND CompletedAtUtc IS NOT NULL
        """, SqlDataScope.TenantRequired, SqlTenantBinding.CurrentTenantId);

    public Task<DateTimeOffset?> FindAsync(WorkflowInstanceCompletedIntegrationEvent fact,
        Guid definitionVersionId, CancellationToken token) =>
        tenant.Id is not Guid id ? Task.FromResult<DateTimeOffset?>(null) :
            queries.QuerySingleOrDefaultAsync<DateTimeOffset?>(Find, new Dictionary<string, object?>
            {
                ["TenantScopeKey"] = $"tenant:{id:N}", ["InstanceId"] = fact.InstanceId,
                ["UserId"] = fact.RecipientUserId, ["DefinitionVersionId"] = definitionVersionId,
                ["BusinessType"] = fact.BusinessType, ["BusinessId"] = fact.BusinessId
            }, token);
}
