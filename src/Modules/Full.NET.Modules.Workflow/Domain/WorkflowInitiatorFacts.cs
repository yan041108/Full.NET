using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Workflow.Persistence;
using Full.NET.Modules.Workflow.Serialization;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>每次新建运行计划只绑定一次发起人事实，不允许用办理人或表单重新赋值。</summary>
internal sealed class WorkflowInitiatorCondition(IReadOnlyList<WorkflowAssigneeSource> sources, WorkflowInitiatorLevel? level = null, WorkflowInitiatorTitle? title = null)
{
    public IReadOnlyList<WorkflowAssigneeSource> Sources { get; } = sources;
    public WorkflowInitiatorLevel? Level { get; } = level;
    public WorkflowInitiatorTitle? Title { get; } = title;
    public bool? Member { get; private set; }

    public bool TryBind(bool member)
    {
        if (Member.HasValue) return false;
        Member = member;
        return true;
    }
}

/// <summary>只保存该版本网关使用的布尔结果，不复制组织名册，也不赋予任何后续办理权限。</summary>
internal sealed record WorkflowInitiatorFacts(Guid InstanceId, Guid DefinitionVersionId, Guid ActorId, bool[] Memberships)
{
    internal static WorkflowStarterSelectionResolution? Freeze(WorkflowRuntimePlan plan, WorkflowStarterSelectionResolution selected,
        Guid instanceId, Guid versionId, Guid actorId)
    {
        if (plan.InitiatorConditions.Length == 0) return selected;
        if (plan.InitiatorConditions.Any(leaf => leaf.Member is null)) return null;
        var facts = new WorkflowInitiatorFacts(instanceId, versionId, actorId, plan.InitiatorConditions.Select(leaf => leaf.Member!.Value).ToArray());
        var snapshot = selected.Snapshot with { InitiatorFacts = facts };
        var json = JsonSerializer.Serialize(snapshot, WorkflowJsonSerializerContext.Default.WorkflowStarterSelectionSnapshot);
        if (Encoding.UTF8.GetByteCount(json) > 32768) return null;
        return selected with { Snapshot = snapshot, Json = json, Hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json))) };
    }

    internal static async Task<bool> RestoreAsync(WorkflowRuntimePlan plan, WorkflowInstanceRecord instance, IQueryExecutor query, CancellationToken token)
    {
        if (plan.InitiatorConditions.Length == 0) return true;
        var row = await query.QuerySingleOrDefaultAsync<WorkflowStarterSelectionRecord>(WorkflowStarterSelectionSql.Find,
            WorkflowSqlParameters.Create(("InstanceId", instance.Id), ("TenantScopeKey", instance.TenantScopeKey)), token).ConfigureAwait(false);
        if (row is null || Encoding.UTF8.GetByteCount(row.SelectionsJson) > 32768 ||
            row.SelectionsHash != Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(row.SelectionsJson)))) return false;
        try
        {
            var snapshot = JsonSerializer.Deserialize(row.SelectionsJson, WorkflowJsonSerializerContext.Default.WorkflowStarterSelectionSnapshot);
            return snapshot is { SchemaVersion: 1, InitiatorFacts: { } facts } &&
                facts.Restore(plan, instance.Id, instance.DefinitionVersionId, instance.StartedById);
        }
        catch (JsonException) { return false; }
    }

    internal bool Restore(WorkflowRuntimePlan plan, Guid instanceId, Guid versionId, Guid actorId)
    {
        if (InstanceId != instanceId || DefinitionVersionId != versionId || ActorId != actorId ||
            Memberships?.Length != plan.InitiatorConditions.Length) return false;
        for (var index = 0; index < Memberships.Length; index++)
            if (!plan.InitiatorConditions[index].TryBind(Memberships[index])) return false;
        return true;
    }
}
