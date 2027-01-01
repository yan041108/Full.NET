using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Organization.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Features;
using Full.NET.Modules.Workflow.Persistence;
using NSubstitute;

namespace Full.NET.UnitTests.Workflow;

/// <summary>动态抄送保持闭合配置、真实空来源和事务外来源快照，不预判正在完成的处理人。</summary>
[TestClass]
public sealed class WorkflowDynamicCcTests
{
    [TestMethod]
    public void Cc_fields_are_hidden_by_default_and_never_grant_writes_or_files()
    {
        var schema = new WorkflowFormSchema(1, 1, [new("section", [new("title", "text", true, new Dictionary<string, JsonElement>()),
            new("file", "attachment", false, new Dictionary<string, JsonElement>())])]);
        foreach (var key in new[] { "editable", "required", "invalid" })
            Assert.IsFalse(WorkflowCcNodeConfiguration.TryReadPolicy(JsonSerializer.SerializeToElement(new {
                recipientUserIds = new[] { Guid.CreateVersion7() }, fieldPolicies = new { title = key } }), out _));
        foreach (var field in new[] { "file", "unknown" })
            Assert.IsFalse(WorkflowCcVisibility.Validate(JsonSerializer.SerializeToElement(new {
                fieldPolicies = new Dictionary<string, string> { [field] = "readOnly" } }), schema));
        var config = JsonSerializer.SerializeToElement(new { fieldPolicies = new { title = "readOnly", file = "hidden" } });
        var values = new Dictionary<string, JsonElement> { ["title"] = JsonSerializer.SerializeToElement("original"),
            ["file"] = JsonSerializer.SerializeToElement(new[] { Guid.CreateVersion7() }) };
        Assert.IsTrue(WorkflowCcVisibility.TryCapture(config, schema, values, out var view));
        values["title"] = JsonSerializer.SerializeToElement("changed");
        Assert.AreEqual("original", view!.Values.Single().Value.GetString());
        Assert.IsTrue(WorkflowCcVisibility.TryCapture(JsonSerializer.SerializeToElement(new { }), schema, values, out view));
        Assert.IsNull(view);
    }

    [TestMethod]
    public void Cc_integers_retain_precision_including_detail_cells()
    {
        using var data = JsonDocument.Parse("""[{"a":9007199254740991,"b":9223372036854775807,"c":-9223372036854775808}]""");
        var display = Full.NET.Modules.Workflow.Features.ManageMyCc.WorkflowCcDisplayValue.Format(data.RootElement)[0];
        Assert.AreEqual(JsonValueKind.Number, display.GetProperty("a").ValueKind);
        Assert.AreEqual("9223372036854775807", display.GetProperty("b").GetString());
        Assert.AreEqual("-9223372036854775808", display.GetProperty("c").GetString());
        Assert.AreEqual(JsonValueKind.Number, data.RootElement[0].GetProperty("b").ValueKind);
    }

    [TestMethod]
    public void Cc_snapshot_rejects_damaged_and_rebound_receipts()
    {
        var member = Guid.CreateVersion7();
        var receipt = new WorkflowCcDelivery(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "cc",
            new(new Dictionary<string, JsonElement> { ["title"] = JsonSerializer.SerializeToElement("first") }));
        var original = new WorkflowAssigneeResolutionSnapshot(1, member, [member], []);
        var json = JsonSerializer.Serialize(original, Full.NET.Modules.Workflow.Serialization.WorkflowJsonSerializerContext.Default.WorkflowAssigneeResolutionSnapshot);
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json)));
        var bound = receipt.Bind(json, hash);
        Assert.AreEqual("first", WorkflowCcDelivery.Read(bound.Json, bound.Hash)!.CcDelivery!.View.Values["title"].GetString());
        Assert.IsNull(WorkflowCcDelivery.Read(bound.Json.Replace("first", "other", StringComparison.Ordinal), bound.Hash));
        Assert.Throws<InvalidOperationException>(() => receipt.Bind(bound.Json, bound.Hash));
    }

    [TestMethod]
    public void Configuration_requires_one_recipient_mode_and_rejects_human_handling()
    {
        var user = Guid.CreateVersion7();
        Assert.IsTrue(WorkflowCcNodeConfiguration.TryReadPolicy(JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" }, recipientUserIds = new[] { user } }), out var legacy));
        Assert.AreEqual(WorkflowAssigneePolicy.SpecifiedUsers, legacy.Sources.Single().ResolverKindKey);
        Assert.IsTrue(WorkflowCcNodeConfiguration.TryReadPolicy(Config(new { resolverKindKey = "flow_administrators" }), out _));
        Assert.IsFalse(WorkflowCcNodeConfiguration.TryReadPolicy(JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" }, recipientUserIds = new[] { user }, recipientPolicy = new { sources = new[] { new { resolverKindKey = "initiator" } } } }), out _));
        Assert.IsFalse(WorkflowCcNodeConfiguration.TryReadPolicy(JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" }, recipientPolicy = new { sources = new[] { new { resolverKindKey = "initiator" } }, handling = new { whenEmpty = new { actionKey = "auto_pass" } } } }), out _));
        Assert.IsFalse(WorkflowCcNodeConfiguration.TryReadPolicy(Config(new { resolverKindKey = "initiator", tenantId = Guid.CreateVersion7() }), out _));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Empty_active_role_records_zero_recipients_but_missing_role_is_invalid(bool exists)
    {
        var role = Guid.CreateVersion7(); var roles = Substitute.For<IIdentityRoleMemberDirectory>();
        roles.FindActiveMemberUserIdsByRoleIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), 21, Arg.Any<CancellationToken>()).Returns(exists ? new Dictionary<Guid, IReadOnlyList<Guid>> { [role] = [] } : []);
        var coordinator = Coordinator(Substitute.For<IHostUserBatchSelectionDirectory>(), roles);
        Assert.IsTrue(WorkflowCcNodeConfiguration.TryReadPolicy(Config(new { resolverKindKey = "role_members", roleIds = new[] { role } }), out var policy));
        var result = await coordinator.ResolveCcAsync(policy, new(null, "host", "host"), Guid.CreateVersion7(), Context(), default);
        Assert.AreEqual(exists, result.IsSuccess);
        if (exists)
        {
            Assert.HasCount(0, result.Value!.UserIds); using var parsed = JsonDocument.Parse(result.Value.ResolutionJson);
            Assert.AreEqual(0, parsed.RootElement.GetProperty("memberUserIds").GetArrayLength()); Assert.AreEqual("recipient_policy", parsed.RootElement.GetProperty("sources")[0].GetProperty("originKey").GetString());
        }
    }

    [TestMethod]
    [DataRow("null", true)]
    [DataRow("[]", true)]
    [DataRow("\"\"", true)]
    [DataRow("\"not-an-identity\"", false)]
    [DataRow("[\"00000000-0000-0000-0000-000000000000\"]", false)]
    public async Task Empty_bound_field_differs_from_invalid_identity_input(string json, bool expected)
    {
        var resolver = new WorkflowAssigneeResolver(Substitute.For<IHostUserBatchSelectionDirectory>(), Substitute.For<ITenantMemberSelectionDirectory>(), Substitute.For<IIdentityRoleMemberDirectory>(), Substitute.For<IWorkflowOrganizationAssigneeDirectory>());
        using var document = JsonDocument.Parse(json); var context = Context(new Dictionary<string, JsonElement> { ["people"] = document.RootElement });
        var policy = new WorkflowAssigneePolicy([new(WorkflowAssigneePolicy.FormUsers, [], [], null, null, FieldKey: "people")]);
        var result = await resolver.ResolveAsync(policy, [], new(null, "host", "host"), Guid.CreateVersion7(), context: context, allowEmpty: true);
        Assert.AreEqual(expected, result.IsSuccess);
    }

    [TestMethod]
    public async Task Current_completing_actor_is_deferred_before_creating_a_cc_snapshot()
    {
        var query = Substitute.For<IQueryExecutor>(); var roles = Substitute.For<IIdentityRoleMemberDirectory>();
        var preparation = new WorkflowHumanActivityPreparation(Coordinator(Substitute.For<IHostUserBatchSelectionDirectory>(), roles), query, WorkflowTodoManagementTestDependencies.CreateStarterSelectionPreparation());
        Assert.IsTrue(WorkflowCcNodeConfiguration.TryReadPolicy(Config(new { resolverKindKey = "previous_node_actors", nodeKey = "review" }), out var policy));
        var transition = new WorkflowRuntimeTransition(null, true, [new("cc", "notify.cc", [], null, policy)], null);
        var prepared = await preparation.PrepareAsync(transition, new(null, "host", "host"), Guid.CreateVersion7(), default, completingNodeKey: "review");
        Assert.IsFalse(prepared.TryGetCc("cc", out _)); Assert.AreEqual(0, roles.ReceivedCalls().Count());
    }

    [TestMethod]
    public async Task Inactive_recipient_is_not_silently_removed_from_a_mixed_set()
    {
        var first = Guid.CreateVersion7(); var revoked = Guid.CreateVersion7(); var hosts = Substitute.For<IHostUserBatchSelectionDirectory>();
        hosts.FindActiveHostUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, HostUserDirectoryEntry> { [first] = new(first, "first", "First") });
        var result = await Coordinator(hosts, Substitute.For<IIdentityRoleMemberDirectory>()).ResolveCcAsync(new([new(WorkflowAssigneePolicy.SpecifiedUsers, [first, revoked], [], null, null)]), new(null, "host", "host"), Guid.CreateVersion7(), Context(), default);
        Assert.IsFalse(result.IsSuccess);
    }

    private static WorkflowHumanActivityAssigneeCoordinator Coordinator(IHostUserBatchSelectionDirectory hosts, IIdentityRoleMemberDirectory roles) =>
        new(new(hosts, Substitute.For<ITenantMemberSelectionDirectory>(), roles, Substitute.For<IWorkflowOrganizationAssigneeDirectory>()));
    private static JsonElement Config(object source) => JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" }, recipientPolicy = new { sources = new[] { source } } });
    private static WorkflowAssigneeRuntimeContext Context(IReadOnlyDictionary<string, JsonElement>? values = null) => new(values ?? new Dictionary<string, JsonElement>(), new Dictionary<string, IReadOnlyList<WorkflowPreviousActorRecord>>());
}
