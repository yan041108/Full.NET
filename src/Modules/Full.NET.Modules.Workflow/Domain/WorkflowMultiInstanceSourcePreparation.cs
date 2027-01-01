using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Organization.Contracts;

namespace Full.NET.Modules.Workflow.Domain;

/// <summary>调用方必须在Workflow本地事务外准备；目录仅使用当前受信作用域，返回溢出哨兵也必须整体拒绝。</summary>
internal sealed class WorkflowMultiInstanceSourcePreparation(IIdentityRoleMemberDirectory roles,
    IHostUserBatchSelectionDirectory hostUsers, ITenantMemberSelectionDirectory tenantMembers,
    IWorkflowOrganizationAssigneeDirectory units, ICurrentTenant tenant)
{
    public async Task<WorkflowMultiInstancePreparedSource?> PrepareAsync(WorkflowMultiInstancePolicy policy,
        IReadOnlyDictionary<string, JsonElement> input, CancellationToken token)
    {
        if (!tenant.IsAvailable || tenant.IsHost != (tenant.Id is null)) return null;
        Guid[] members = [];
        if (policy.SourceKey == "role_members")
        {
            if (policy.RoleIds is not { Count: > 0 } ids) return null;
            var found = await roles.FindActiveMemberUserIdsByRoleIdsAsync(ids, policy.MaximumCount + 1, token).ConfigureAwait(false);
            if (found.Count != ids.Count || ids.Any(id => !found.TryGetValue(id, out var users) ||
                users.Count > policy.MaximumCount || users.Distinct().Count() != users.Count)) return null;
            members = found.Values.SelectMany(users => users).Distinct().OrderBy(id => id.ToString("D"), StringComparer.Ordinal).ToArray();
        }
        if (!policy.TryFreeze(input, members, out var items)) return null;
        if (policy.ItemTypeKey is "user" or "department")
        {
            if (!WorkflowIdentifierCollection.TryRead(input[policy.FieldKey!], out var ids)) return null;
            if (policy.ItemTypeKey == "department" && tenant.Id is null) return null;
            if (ids.Length > 0)
            {
                // 表单选项只声明允许的标识，不能证明当前租户资格。
                var active = policy.ItemTypeKey == "department"
                    ? (await units.FindActiveUnitsAsync(ids, token).ConfigureAwait(false)).Keys
                    : tenant.Id is null
                        ? (await hostUsers.FindActiveHostUsersAsync(ids, token).ConfigureAwait(false)).Keys
                        : (await tenantMembers.FindActiveTenantMembersAsync(ids, token).ConfigureAwait(false)).Keys;
                if (!active.ToHashSet().SetEquals(ids)) return null;
            }
            if (policy.ItemTypeKey == "user") members = ids;
        }
        return new(items, policy.RoleIds, members);
    }
}

/// <summary>只保存来源事实；实际持久化仍须在父锁下复核同一次激活和输入修订。</summary>
internal sealed record WorkflowMultiInstancePreparedSource(IReadOnlyList<WorkflowMultiInstanceSeed> Items, IReadOnlyList<Guid>? RoleIds,
    IReadOnlyList<Guid> MemberIds);
