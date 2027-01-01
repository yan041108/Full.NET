using System.Text.Json;
using Full.NET.Data.Abstractions;
using Full.NET.Modules.Identity.Contracts;
using Full.NET.Modules.Organization.Contracts;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;
using Full.NET.Modules.Workflow.Persistence;
using NSubstitute;

namespace Full.NET.UnitTests.Workflow;

/// <summary>动态来源绑定发布字段、先行活动和真实身份，不能由请求构造环境身份或预判当前办理完成。</summary>
[TestClass]
public sealed class WorkflowDynamicAssigneeTests
{
    [TestMethod]
    public void Remote_users_require_one_direct_synchronous_producer_and_an_explicit_output()
    {
        var draft = Graph(new { resolverKindKey = "connector_users", fieldKey = "users" });
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(draft).IsSuccess);
        WorkflowDefinitionDraft WithTrigger(string type, string output)
        {
            var nodes = draft.Nodes.ToArray();
            nodes[1] = new("first", type, 1, JsonSerializer.SerializeToElement(new
            {
                nextNodeKeys = new[] { "second" }, fieldPolicies = new { users = "editable", other = "editable" },
                connectorPolicy = new { connectorKey = "directory.review", connectorVersion = 1, inputFields = new { },
                    outputFields = new Dictionary<string, string> { [output] = "recipients" } }
            }));
            return draft with { Nodes = nodes };
        }
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(WithTrigger("integration.async_trigger", "users")).IsSuccess);
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(WithTrigger("integration.trigger", "other")).IsSuccess);
        var valid = WithTrigger("integration.trigger", "users");
        Assert.IsTrue(WorkflowDefinitionCompiler.Compile(valid).IsSuccess);
        // 忽略码会保留人员字段原值，不能把它当成本次调用的人员来源。
        var stale = valid.Nodes.ToArray();
        using var ignored = JsonDocument.Parse(stale[1].Config.GetRawText().Replace("\"inputFields\":",
            "\"codePath\":\"code\",\"acceptedCodes\":[0],\"ignoredCodes\":[409],\"inputFields\":", StringComparison.Ordinal));
        stale[1] = stale[1] with { Config = ignored.RootElement.Clone() };
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(valid with { Nodes = stale }).IsSuccess);
        var bypass = valid.Nodes.ToList();
        bypass[0] = bypass[0] with { Config = JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "route" } }) };
        bypass.Insert(1, new("route", "control.route", 1, JsonSerializer.SerializeToElement(new
        {
            nextNodeKeys = new[] { "first" },
            routePolicy = new { modeKey = "rules", targets = new[] { new
            {
                targetKey = "jump", nodeKey = "second", regionKey = "direct", maximumIterations = 1,
                condition = new { fieldKey = "title", @operator = "equals", value = "selected" }
            } } }
        })));
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(valid with { Nodes = bypass }).IsSuccess);
    }

    [TestMethod]
    public async Task Missing_remote_receipt_cannot_use_form_users_or_empty_handling()
    {
        var actor = Guid.CreateVersion7();
        var hosts = Substitute.For<IHostUserBatchSelectionDirectory>();
        var resolver = new WorkflowAssigneeResolver(hosts, Substitute.For<ITenantMemberSelectionDirectory>(),
            Substitute.For<IIdentityRoleMemberDirectory>(), Substitute.For<IWorkflowOrganizationAssigneeDirectory>());
        var policy = new WorkflowAssigneePolicy([new(WorkflowAssigneePolicy.ConnectorUsers, [], [], null, null, FieldKey: "users")]);
        var context = new WorkflowAssigneeRuntimeContext(new Dictionary<string, JsonElement> { ["users"] = JsonSerializer.SerializeToElement(actor) },
            new Dictionary<string, IReadOnlyList<WorkflowPreviousActorRecord>>());
        Assert.IsFalse((await resolver.ResolveAsync(policy, [], new(null, "host", "host"), actor, context: context, allowEmpty: true)).IsSuccess);
        Assert.AreEqual(0, hosts.ReceivedCalls().Count());
    }

    [TestMethod]
    public void Dynamic_source_configuration_is_closed()
    {
        foreach (var source in new object[] { new { resolverKindKey = "form_users", fieldKey = "users" }, new { resolverKindKey = "form_units", fieldKey = "units" },
            new { resolverKindKey = "previous_node_actors", nodeKey = "first" } })
            Assert.IsTrue(WorkflowAssigneePolicy.TryReadPolicy(JsonSerializer.SerializeToElement(new { sources = new[] { source } }), out _));
        foreach (var source in new object[] { new { resolverKindKey = "form_users", fieldKey = "users", actorUserId = Guid.CreateVersion7() },
            new { resolverKindKey = "previous_node_participants", nodeKey = "first", userIds = new[] { Guid.CreateVersion7() } },
            new { resolverKindKey = "previous_node_actors", nodeKey = "first", userIds = new[] { Guid.CreateVersion7() } }, new { resolverKindKey = "form_units", fieldKey = "" } })
            Assert.IsFalse(WorkflowAssigneePolicy.TryReadPolicy(JsonSerializer.SerializeToElement(new { sources = new[] { source } }), out _));
    }
    [TestMethod]
    [DataRow("previous_node_actors")]
    [DataRow("previous_node_participants")]
    public void Previous_node_must_be_a_dominating_human_activity(string kind)
    {
        Assert.IsTrue(WorkflowDefinitionCompiler.Compile(Graph(new { resolverKindKey = kind, nodeKey = "first" })).IsSuccess);
        foreach (var key in new[] { "second", "end", "missing" })
            Assert.IsFalse(WorkflowDefinitionCompiler.Compile(Graph(new { resolverKindKey = kind, nodeKey = key })).IsSuccess);
        var graph = Graph(new { resolverKindKey = kind, nodeKey = "first" });
        var edges = new Dictionary<string, string[]> { ["start"] = ["first", "second"], ["first"] = ["second"], ["second"] = ["end"], ["end"] = [] };
        Assert.IsFalse(WorkflowDynamicAssigneeDefinitionRules.ValidateGraph(graph, edges, "start"));
    }
    [TestMethod]
    [DataRow("first", true)]
    [DataRow("second", false)]
    public void Dynamic_route_must_preserve_previous_actors(string target, bool valid)
    {
        var nodes = Graph(new { resolverKindKey = "previous_node_actors", nodeKey = "first" }).Nodes.ToList();
        nodes[0] = nodes[0] with { Config = JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "route" } }) };
        nodes.Insert(1, new("route", "control.route", 1, JsonSerializer.SerializeToElement(new
        {
            nextNodeKeys = new[] { "first" },
            routePolicy = new { modeKey = "rules", targets = new[] { new
            {
                targetKey = "jump", nodeKey = target, regionKey = "direct", maximumIterations = 1,
                condition = new { fieldKey = "title", @operator = "equals", value = "selected" }
            } } }
        })));
        var draft = new WorkflowDefinitionDraft(1, nodes, "automation");
        Assert.AreEqual(valid, WorkflowDefinitionCompiler.Compile(draft).IsSuccess);
        Assert.AreEqual(valid, WorkflowRuntimePlan.TryCreate(draft, out _));
    }

    [TestMethod]
    public async Task Participant_history_cannot_fall_back_to_actions_or_truncate_a_large_group()
    {
        var hosts = Substitute.For<IHostUserBatchSelectionDirectory>();
        var resolver = new WorkflowAssigneeResolver(hosts, Substitute.For<ITenantMemberSelectionDirectory>(),
            Substitute.For<IIdentityRoleMemberDirectory>(), Substitute.For<IWorkflowOrganizationAssigneeDirectory>());
        var actor = Guid.CreateVersion7();
        var step = Guid.CreateVersion7();
        var policy = new WorkflowAssigneePolicy([new(WorkflowAssigneePolicy.PreviousParticipants, [], [], null, null, PreviousNodeKey: "first")]);
        var context = new WorkflowAssigneeRuntimeContext(new Dictionary<string, JsonElement>(),
            new Dictionary<string, IReadOnlyList<WorkflowPreviousActorRecord>> { ["first"] = [new("first", step, actor)] });
        var missing = await resolver.ResolveAsync(policy, [], new(null, "host", "host"), actor, context: context, allowEmpty: true);
        Assert.IsFalse(missing.IsSuccess);
        var members = Enumerable.Range(0, 21).Select(_ => new WorkflowPreviousActorRecord("first", step, Guid.CreateVersion7())).ToArray();
        context = context with { PreviousParticipants = new Dictionary<string, IReadOnlyList<WorkflowPreviousActorRecord>> { ["first"] = members } };
        var oversized = await resolver.ResolveAsync(policy, [], new(null, "host", "host"), actor, context: context, allowEmpty: true);
        Assert.IsFalse(oversized.IsSuccess);
        Assert.AreEqual(0, hosts.ReceivedCalls().Count());
    }

    [TestMethod]
    public void Form_sources_require_published_reference_field_types()
    {
        var graph = Graph(new { resolverKindKey = "form_users", fieldKey = "users" });
        var options = new Dictionary<string, JsonElement> { ["options"] = JsonSerializer.SerializeToElement(new[] { Guid.CreateVersion7().ToString("D") }) };
        Assert.IsTrue(WorkflowDefinitionCompiler.Compile(graph, new(1, 1, [new("main", [new("users", "select", false, options)])])).IsSuccess);
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(graph, new(1, 1, [new("main", [new("users", "text", false, new Dictionary<string, JsonElement>())])])).IsSuccess);
        Assert.IsFalse(WorkflowDefinitionCompiler.Compile(graph, new(1, 1, [new("main", [new("other", "select", false, options)])])).IsSuccess);
    }
    [TestMethod]
    public async Task Form_users_are_revalidated_in_the_current_identity_scope()
    {
        var actor = Guid.CreateVersion7(); var hosts = Substitute.For<IHostUserBatchSelectionDirectory>();
        hosts.FindActiveHostUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, HostUserDirectoryEntry> { [actor] = new(actor, "actor", "Actor") });
        var resolver = new WorkflowAssigneeResolver(hosts, Substitute.For<ITenantMemberSelectionDirectory>(), Substitute.For<IIdentityRoleMemberDirectory>(), Substitute.For<IWorkflowOrganizationAssigneeDirectory>());
        var policy = new WorkflowAssigneePolicy([new(WorkflowAssigneePolicy.FormUsers, [], [], null, null, FieldKey: "users")]);
        var context = new WorkflowAssigneeRuntimeContext(new Dictionary<string, JsonElement> { ["users"] = JsonSerializer.SerializeToElement(actor) }, new Dictionary<string, IReadOnlyList<WorkflowPreviousActorRecord>>());
        var result = await resolver.ResolveAsync(policy, [], new(null, "host", "host"), Guid.CreateVersion7(), context: context);
        Assert.IsTrue(result.IsSuccess); CollectionAssert.AreEqual(new[] { actor }, result.Value!.ToArray());
        hosts.FindActiveHostUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, HostUserDirectoryEntry>());
        Assert.IsFalse((await resolver.ResolveAsync(policy, [], new(null, "host", "host"), Guid.CreateVersion7(), context: context)).IsSuccess);
        Assert.IsFalse((await resolver.ResolveAsync(policy, [], new(null, "host", "host"), Guid.CreateVersion7())).IsSuccess);
    }
    [TestMethod]
    [DataRow("previous_node_actors")]
    [DataRow("previous_node_participants")]
    public async Task Current_activity_reference_defers_until_a_durable_continuation_observes_real_participants(string kind)
    {
        var statement = kind == WorkflowAssigneePolicy.PreviousActors
            ? WorkflowDynamicAssigneeSql.ListPreviousActors : WorkflowDynamicAssigneeSql.ListPreviousParticipants;
        var actor = Guid.CreateVersion7(); var step = Guid.CreateVersion7(); var query = Substitute.For<IQueryExecutor>();
        query.QueryAsync<WorkflowPreviousActorRecord>(statement, Arg.Any<object?>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new WorkflowPreviousActorRecord("first", step, actor) });
        var hosts = Substitute.For<IHostUserBatchSelectionDirectory>();
        hosts.FindActiveHostUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, HostUserDirectoryEntry> { [actor] = new(actor, "actor", "Actor") });
        var resolver = new WorkflowAssigneeResolver(hosts, Substitute.For<ITenantMemberSelectionDirectory>(), Substitute.For<IIdentityRoleMemberDirectory>(), Substitute.For<IWorkflowOrganizationAssigneeDirectory>());
        var preparation = new WorkflowHumanActivityPreparation(new(resolver), query, WorkflowTodoManagementTestDependencies.CreateStarterSelectionPreparation());
        Assert.IsTrue(WorkflowRuntimePlan.TryCreate(Graph(new { resolverKindKey = kind, nodeKey = "first" }), out var plan));
        Assert.IsTrue(plan!.TryResolveAfterHuman("first", out var next));
        var deferred = await preparation.PrepareAsync(next, new(null, "host", "host"), actor, default, instanceId: Guid.CreateVersion7(), completingNodeKey: "first");
        Assert.IsFalse(deferred.TryGet("second", out _)); Assert.AreEqual(0, hosts.ReceivedCalls().Count());
        var unbound = await preparation.PrepareAsync(next, new(null, "host", "host"), actor, default, instanceId: Guid.CreateVersion7());
        Assert.IsTrue(unbound.TryGet("second",out var missing)); Assert.IsFalse(missing.IsSuccess);
        await query.DidNotReceive().QueryAsync<WorkflowPreviousActorRecord>(statement,
            Arg.Any<object?>(), Arg.Any<CancellationToken>());
        // 普通实例同样必须核对协作来源，不能把该隔离读取误算为提前读取本次活动处理人。
        await query.Received(2).QuerySingleOrDefaultAsync<WorkflowCollaborationOriginRecord>(WorkflowCollaborationRelaySql.FindOrigin,
            Arg.Any<object?>(), Arg.Any<CancellationToken>());
        var epoch=Guid.CreateVersion7();
        var resumed = await preparation.PrepareAsync(next, new(null, "host", "host"), actor, default, instanceId: Guid.CreateVersion7(), executionEpochId: epoch);
        Assert.IsTrue(resumed.TryGet("second", out var snapshot)); Assert.IsTrue(snapshot.IsSuccess);
        CollectionAssert.AreEqual(new[] { actor }, snapshot.Value!.Task!.MemberUserIds.ToArray());
        var participantQueries = query.ReceivedCalls()
            .Where(call => Equals(call.GetArguments()[0], statement)).ToArray();
        Assert.HasCount(1, participantQueries);
        var participantParameters = (IReadOnlyDictionary<string, object?>)participantQueries[0].GetArguments()[1]!;
        Assert.AreEqual(epoch, participantParameters["ExecutionEpochId"]);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Form_department_claims_require_current_membership_in_the_frozen_department(bool stillMember)
    {
        var actor = Guid.CreateVersion7(); var unit = Guid.CreateVersion7(); var tenantUsers = Substitute.For<ITenantMemberSelectionDirectory>();
        tenantUsers.FindActiveTenantMembersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, TenantUserDirectoryEntry> { [actor] = new(actor, "actor", "Actor") });
        var organizations = Substitute.For<IWorkflowOrganizationAssigneeDirectory>();
        organizations.FindActiveUnitMemberUserIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), 21, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<Guid>> { [unit] = new[] { actor } });
        organizations.IsActiveMemberOfAnyUnitAsync(actor, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(stillMember);
        var roles = Substitute.For<IIdentityRoleMemberDirectory>();
        var resolver = new WorkflowAssigneeResolver(Substitute.For<IHostUserBatchSelectionDirectory>(), tenantUsers, roles, organizations);
        var policy = new WorkflowAssigneePolicy([new(WorkflowAssigneePolicy.FormUnits, [], [], null, null, FieldKey: "units")]);
        var context = new WorkflowAssigneeRuntimeContext(new Dictionary<string, JsonElement> { ["units"] = JsonSerializer.SerializeToElement(unit) },
            new Dictionary<string, IReadOnlyList<WorkflowPreviousActorRecord>>());
        var scope = new Full.NET.Modules.Workflow.Features.WorkflowManagementScope(Guid.CreateVersion7(), "tenant", "tenant:test");
        var capture = new WorkflowAssigneeResolutionCapture();
        var result = await resolver.ResolveAsync(policy, [], scope, actor, capture: capture, context: context);
        Assert.IsTrue(result.IsSuccess);
        var frozen = capture.Create(actor, result.Value!);
        Assert.AreEqual(unit, frozen.Sources[0].Memberships[0].SourceId);
        var authorizer = new WorkflowClaimCandidateAuthorizer(resolver, roles, organizations, Substitute.For<IDataTransactionState>());
        Assert.AreEqual(stillMember, await authorizer.IsCurrentCandidateAsync(policy, scope, actor, actor, default, frozen));
    }

    [TestMethod]
    [DataRow("connector_users", true)]
    [DataRow("connector_users", false)]
    [DataRow("form_users", true)]
    [DataRow("form_users", false)]
    [DataRow("previous_node_actors", true)]
    [DataRow("previous_node_actors", false)]
    [DataRow("previous_node_participants", true)]
    [DataRow("previous_node_participants", false)]
    public async Task Dynamic_claims_never_infer_original_members_without_a_frozen_source(string kind, bool hasSnapshot)
    {
        var actor = Guid.CreateVersion7(); var hosts = Substitute.For<IHostUserBatchSelectionDirectory>();
        hosts.FindActiveHostUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, HostUserDirectoryEntry> { [actor] = new(actor, "actor", "Actor") });
        var roles = Substitute.For<IIdentityRoleMemberDirectory>(); var organizations = Substitute.For<IWorkflowOrganizationAssigneeDirectory>();
        var resolver = new WorkflowAssigneeResolver(hosts, Substitute.For<ITenantMemberSelectionDirectory>(), roles, organizations);
        var source = new WorkflowAssigneeSource(kind, [], [], null, null, FieldKey: kind is "form_users" or "connector_users" ? "users" : null,
            PreviousNodeKey: kind is "previous_node_actors" or "previous_node_participants" ? "first" : null);
        var authorizer = new WorkflowClaimCandidateAuthorizer(resolver, roles, organizations, Substitute.For<IDataTransactionState>());
        var snapshot = hasSnapshot ? new WorkflowAssigneeResolutionSnapshot(1, actor, [actor], [new("assignee_policy", 0, source, [actor], [])]) : null;
        Assert.AreEqual(hasSnapshot, await authorizer.IsCurrentCandidateAsync(new([source]), new(null, "host", "host"), actor, actor, default, snapshot));
    }
    private static WorkflowDefinitionDraft Graph(object source) => new(1,
    [new("start", "start", 1, JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "first" } })),
     new("first", "human.task", 1, JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "second" }, taskPolicy = new { completionModeKey = "all" } })),
     new("second", "human.task", 1, JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" }, taskPolicy = new { completionModeKey = "all" }, assigneePolicy = new { sources = new[] { source } } })),
     new("end", "end", 1, JsonSerializer.SerializeToElement(new { }))], "automation");
}
