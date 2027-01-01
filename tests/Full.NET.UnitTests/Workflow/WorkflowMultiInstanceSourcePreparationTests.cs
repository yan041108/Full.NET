using System.Text.Json;
using Full.NET.Abstractions.Tenancy;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Organization.Contracts;
using Full.NET.Modules.Workflow.Domain;
using NSubstitute;

namespace Full.NET.UnitTests.Workflow;

/// <summary>真实角色来源只经最小目录，不接受任意主体数组，也不把未知角色当作可跳过空集合。</summary>
[TestClass]
public sealed class WorkflowMultiInstanceSourcePreparationTests
{
    private static WorkflowMultiInstanceSourcePreparation Service(IIdentityRoleMemberDirectory roles)
    {
        var tenant = new CurrentTenantAccessor();
        tenant.SetHost();
        return new(roles, Substitute.For<IHostUserBatchSelectionDirectory>(), Substitute.For<ITenantMemberSelectionDirectory>(),
            Substitute.For<IWorkflowOrganizationAssigneeDirectory>(), tenant);
    }

    [TestMethod]
    public async Task Multiple_roles_require_all_roles_and_deduplicate_before_applying_the_limit()
    {
        var first = Guid.CreateVersion7(); var second = Guid.CreateVersion7();
        var a = Guid.CreateVersion7(); var b = Guid.CreateVersion7();
        var roles = Substitute.For<IIdentityRoleMemberDirectory>();
        var found = new Dictionary<Guid, IReadOnlyList<Guid>> { [first] = [b, a], [second] = [b] };
        roles.FindActiveMemberUserIdsByRoleIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), 3, Arg.Any<CancellationToken>()).Returns(found);
        var service = Service(roles);
        var policy = Role(first) with { RoleIds = [first, second] };
        var input = new Dictionary<string, JsonElement>();
        var prepared = await service.PrepareAsync(policy, input, default);
        Assert.IsNotNull(prepared);
        CollectionAssert.AreEqual(new[] { a, b }.OrderBy(id => id.ToString("D"), StringComparer.Ordinal).ToArray(), prepared.MemberIds.ToArray());
        found[second] = [Guid.CreateVersion7()];
        Assert.IsNull(await service.PrepareAsync(policy, input, default));
        found.Remove(first);
        Assert.IsNull(await service.PrepareAsync(policy, input, default));
    }

    [TestMethod]
    public async Task Department_items_preserve_form_order_and_require_every_unit_in_the_current_tenant()
    {
        var tenant = new CurrentTenantAccessor(); tenant.SetHost();
        var units = Substitute.For<IWorkflowOrganizationAssigneeDirectory>();
        var service = new WorkflowMultiInstanceSourcePreparation(Substitute.For<IIdentityRoleMemberDirectory>(),
            Substitute.For<IHostUserBatchSelectionDirectory>(), Substitute.For<ITenantMemberSelectionDirectory>(), units, tenant);
        var a = Guid.CreateVersion7(); var b = Guid.CreateVersion7();
        var policy = Role(a) with { SourceKey = "collection_field", RoleIds = null, FieldKey = "units", ItemTypeKey = "department" };
        var input = new Dictionary<string, JsonElement> { ["units"] = JsonSerializer.SerializeToElement(new[] { b, a }) };
        Assert.IsNull(await service.PrepareAsync(policy, input, default));
        Assert.AreEqual(0, units.ReceivedCalls().Count());
        tenant.SetTenant(new(Guid.CreateVersion7(), "acme", "Acme"));
        var active = new Dictionary<Guid, WorkflowOrganizationUnitDirectoryEntry> { [a] = new(a, "a", "A") };
        units.FindActiveUnitsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(active);
        Assert.IsNull(await service.PrepareAsync(policy, input, default));
        active[b] = new(b, "b", "B");
        var prepared = await service.PrepareAsync(policy, input, default);
        Assert.IsNotNull(prepared);
        CollectionAssert.AreEqual(new[] { b, a }, prepared.Items.Select(seed => JsonSerializer.Deserialize<Guid>(seed.ValueJson)).ToArray());
    }

    private static WorkflowMultiInstancePolicy Role(Guid id, string empty = "reject") => new("parallel", "role_members", 2, null, null, [id], "member", 100, empty, new Dictionary<string, string>());
    [TestMethod]
    public async Task Active_role_snapshot_is_copied_and_overflow_is_rejected_without_truncation()
    {
        var id = Guid.CreateVersion7(); var members = new List<Guid> { Guid.CreateVersion7(), Guid.CreateVersion7() }; var roles = Substitute.For<IIdentityRoleMemberDirectory>();
        roles.FindActiveMemberUserIdsByRoleIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), 3, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<Guid>> { [id] = members });
        var service = Service(roles); var prepared = await service.PrepareAsync(Role(id), new Dictionary<string, JsonElement>(), default);
        Assert.IsNotNull(prepared); Assert.AreEqual(2, prepared.Items.Count); members.Add(Guid.CreateVersion7()); Assert.AreEqual(2, prepared.MemberIds.Count);
        Assert.IsNull(await service.PrepareAsync(Role(id), new Dictionary<string, JsonElement>(), default));
        await roles.Received(2).FindActiveMemberUserIdsByRoleIdsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids != null && ids.Count == 1 && ids.Contains(id)), 3, Arg.Any<CancellationToken>());
    }
    [TestMethod]
    public async Task Missing_role_is_not_an_explicitly_empty_active_role()
    {
        var id = Guid.CreateVersion7(); var roles = Substitute.For<IIdentityRoleMemberDirectory>();
        roles.FindActiveMemberUserIdsByRoleIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), 3, Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, IReadOnlyList<Guid>>());
        Assert.IsNull(await Service(roles).PrepareAsync(Role(id, "skip"), new Dictionary<string, JsonElement>(), default));
        roles.FindActiveMemberUserIdsByRoleIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), 3, Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, IReadOnlyList<Guid>> { [id] = [] });
        var empty = await Service(roles).PrepareAsync(Role(id, "skip"), new Dictionary<string, JsonElement>(), default);
        Assert.IsNotNull(empty); Assert.AreEqual(0, empty.Items.Count);
    }
    [TestMethod]
    public async Task Fixed_count_does_not_query_identity()
    {
        var roles = Substitute.For<IIdentityRoleMemberDirectory>(); var policy = new WorkflowMultiInstancePolicy("serial", "fixed_count", 2, 2, null, null, null, 100, "reject", new Dictionary<string, string>());
        Assert.IsNotNull(await Service(roles).PrepareAsync(policy, new Dictionary<string, JsonElement>(), default)); Assert.AreEqual(0, roles.ReceivedCalls().Count());
    }
}
