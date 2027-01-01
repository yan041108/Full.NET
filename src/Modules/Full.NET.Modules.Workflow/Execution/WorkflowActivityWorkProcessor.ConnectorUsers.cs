using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Persistence;

namespace Full.NET.Modules.Workflow.Execution;

internal sealed partial class WorkflowActivityWorkProcessor
{
    /// <summary>只读取触发本次工作的同步调用。人员必须来自已选定的成功响应，并与接纳后的工作输入逐项相同。</summary>
    private async Task<IReadOnlyDictionary<string, JsonElement>?> ReadConnectorUsersAsync(WorkflowDefinitionDraft draft,
        WorkflowActivityWorkRecord work, IReadOnlyDictionary<string, JsonElement> input, CancellationToken token)
    {
        var consumer = draft.Nodes.FirstOrDefault(node => node.NodeKey == work.NodeKey);
        if (consumer is null || work.SourceStepId is not { } step) return null;
        var fields = WorkflowDynamicAssigneeDefinitionRules.Sources(consumer)
            .Where(source => source.ResolverKindKey == WorkflowAssigneePolicy.ConnectorUsers)
            .Select(source => source.FieldKey!).Distinct(StringComparer.Ordinal).ToArray();
        if (fields.Length == 0) return null;

        var call = await query.QuerySingleOrDefaultAsync<WorkflowConnectorCallRecord>(WorkflowConnectorSql.Find,
            WorkflowSqlParameters.Create(("Id", step), ("TenantScopeKey", work.TenantScopeKey)), token).ConfigureAwait(false);
        if (call is not { ModeKey: "sync", StatusKey: "applied", SelectedAttemptId: { } attemptId } ||
            call.InstanceId != work.InstanceId || call.ContinuationNodeKey != work.NodeKey ||
            call.ParallelJoinId != work.ParallelJoinId || call.ParallelBranchKey != work.ParallelBranchKey ||
            call.AppliedFormRevision != work.InputFormRevision) return null;
        var producer = draft.Nodes.FirstOrDefault(node => node.NodeKey == call.NodeKey);
        if (producer is not { NodeTypeKey: "integration.trigger" } ||
            !WorkflowConnectorPolicy.TryRead(producer.Config, null, out var policy) ||
            policy!.ConnectorKey != call.ConnectorKey || policy.ConnectorVersion != call.ConnectorVersion ||
            !producer.Config.TryGetProperty("boundConnectorHash", out var bound) || bound.GetString() != call.ConnectorHash) return null;
        var attempt = await query.QuerySingleOrDefaultAsync<WorkflowConnectorAttemptRecord>(WorkflowConnectorSql.FindAttempt,
            WorkflowSqlParameters.Create(("Id", attemptId), ("CallId", step), ("TenantScopeKey", work.TenantScopeKey)), token).ConfigureAwait(false);
        if (attempt is not { StatusKey: "received", OutcomeKey: "succeeded", ResponseJson: { } json } ||
            attempt.RequestHash != call.RequestHash || Encoding.UTF8.GetByteCount(json) > WorkflowConnectorPolicy.MaximumResponseBytes ||
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))) != attempt.ResponseHash) return null;
        try
        {
            using var response = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            if (response.RootElement.ValueKind != JsonValueKind.Object || policy.ResponseAction(response.RootElement) != WorkflowResponseAction.Apply) return null;
            var results = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                if (!policy.OutputFields.TryGetValue(field, out var key) ||
                    !WorkflowConnectorParameters.TryReadPath(response.RootElement, key, out var actual) || actual.ValueKind == JsonValueKind.Undefined ||
                    !input.TryGetValue(field, out var accepted) || !JsonElement.DeepEquals(actual, accepted)) return null;
                results.Add(field, actual.Clone());
            }
            return results;
        }
        catch (JsonException) { return null; }
    }
}
