using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.UnitTests.Workflow;

/// <summary>验证办理人解析策略只接受闭合的来源键与参数集合。</summary>
[TestClass]
public sealed class WorkflowAssigneePolicyTests
{
    [TestMethod]
    public void Organization_member_and_leader_chain_sources_have_closed_typed_parameters()
    {
        var id = Guid.CreateVersion7();
        foreach (var source in new object[] {
            new { resolverKindKey = "tag_members", tagName = "审查组-A_1" },
            new { resolverKindKey = "position_members", positionIds = new[] { id } },
            new { resolverKindKey = "organization_unit_members", unitId = id },
            new { resolverKindKey = "initiator_leader_chain", maximumLevels = 3 },
            new { resolverKindKey = "initiator_direct_manager" },
        })
        {
            var config = JsonSerializer.SerializeToElement(new { assigneePolicy = new { sources = new[] { source } } });
            Assert.IsTrue(WorkflowAssigneePolicy.TryRead(config, out var policy)); Assert.AreEqual(1, policy.Sources.Count);
        }
        foreach (var source in new object[] {
            new { resolverKindKey = "tag_members", tagName = " QA" },
            new { resolverKindKey = "tag_members", tagName = new string('a', 33) },
            new { resolverKindKey = "tag_members", tagName = "QA", userIds = new[] { id } },
            new { resolverKindKey = "tag_members", tagName = 123 },
            new { resolverKindKey = "position_members", positionIds = new[] { id, id } },
            new { resolverKindKey = "position_members", positionIds = Enumerable.Range(0, 6).Select(_ => Guid.CreateVersion7()).ToArray() },
            new { resolverKindKey = "organization_unit_members", unitId = Guid.Empty },
            new { resolverKindKey = "initiator_leader_chain", maximumLevels = 0 },
            new { resolverKindKey = "initiator_leader_chain", maximumLevels = 21 },
            new { resolverKindKey = "initiator_leader_chain", maximumLevels = "3" },
            new { resolverKindKey = "initiator_direct_manager", unitId = id },
        }) AssertInvalid(new { sources = new[] { source } });
    }

    [TestMethod]
    public void Explicit_approval_members_do_not_inherit_an_implicit_initiator()
    {
        var config = JsonSerializer.SerializeToElement(new { approvalPolicy = new {
            modeKey = "all", approverUserIds = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() } } });
        Assert.IsTrue(WorkflowAssigneePolicy.TryRead(config, out var policy));
        Assert.AreEqual(0, policy.Sources.Count);
    }

    [TestMethod]
    [DataRow("{\"sources\":[{\"resolverKindKey\":\"initiator\"}],\"unexpected\":true}")]
    [DataRow("{\"sources\":[{\"resolverKindKey\":\"initiator\"}],\"sources\":[{\"resolverKindKey\":\"initiator\"}]}")]
    public void Policy_envelope_rejects_unknown_or_duplicate_properties(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.IsFalse(WorkflowAssigneePolicy.TryReadPolicy(document.RootElement, out _));
        using var config = JsonDocument.Parse("{\"assigneePolicy\":" + json + "}");
        Assert.IsFalse(WorkflowAssigneePolicy.TryRead(config.RootElement, out _));
    }

    /// <summary>缺失办理人策略时必须回落到默认发起人单人语义。</summary>
    [TestMethod]
    public void Missing_policy_defaults_to_initiator()
    {
        var config = JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" } });

        var valid = WorkflowAssigneePolicy.TryRead(config, out var policy);

        Assert.IsTrue(valid);
        Assert.AreEqual(1, policy.Sources.Count);
        Assert.AreEqual(WorkflowAssigneePolicy.Initiator, policy.Sources[0].ResolverKindKey);
    }

    /// <summary>支持的来源键必须按闭合结构解析。</summary>
    [TestMethod]
    public void Supported_sources_are_parsed()
    {
        var userId = Guid.CreateVersion7();
        var roleId = Guid.CreateVersion7();
        var unitId = Guid.CreateVersion7();
        var config = JsonSerializer.SerializeToElement(new
        {
            nextNodeKeys = new[] { "end" },
            assigneePolicy = new
            {
                sources = new object[]
                {
                    new { resolverKindKey = "specified_users", userIds = new[] { userId } },
                    new { resolverKindKey = "role_members", roleIds = new[] { roleId } },
                    new { resolverKindKey = "organization_unit_leader", unitId },
                    new { resolverKindKey = "initiator" },
                    new { resolverKindKey = "initiator_primary_unit_leader" },
                    new { resolverKindKey = "initiator_ancestor_unit_leader", ancestorLevel = 2 },
                },
            },
        });

        var valid = WorkflowAssigneePolicy.TryRead(config, out var policy);

        Assert.IsTrue(valid);
        Assert.AreEqual(6, policy.Sources.Count);
    }

    /// <summary>上级部门层级必须处于受控闭区间。</summary>
    [TestMethod]
    public void Ancestor_level_must_be_bounded()
    {
        AssertInvalid(new
        {
            sources = new[]
            {
                new { resolverKindKey = "initiator_ancestor_unit_leader", ancestorLevel = 0 },
            },
        });
        AssertInvalid(new
        {
            sources = new[]
            {
                new { resolverKindKey = "initiator_ancestor_unit_leader", ancestorLevel = 21 },
            },
        });
    }

    /// <summary>未知来源键、重复用户和越界数组必须失败关闭。</summary>
    [TestMethod]
    public void Invalid_assignee_policy_is_rejected()
    {
        var userId = Guid.CreateVersion7();
        AssertInvalid(new
        {
            sources = new[]
            {
                new { resolverKindKey = "manager_chain" },
            },
        });
        AssertInvalid(new
        {
            sources = new[]
            {
                new { resolverKindKey = "specified_users", userIds = new[] { userId, userId } },
            },
        });
        AssertInvalid(new
        {
            sources = Array.Empty<object>(),
        });
    }

    /// <summary>断言非法办理人策略被拒绝。</summary>
    /// <param name="assigneePolicy">待验证策略对象。</param>
    private static void AssertInvalid(object assigneePolicy)
    {
        var config = JsonSerializer.SerializeToElement(new
        {
            nextNodeKeys = new[] { "end" },
            assigneePolicy,
        });

        var valid = WorkflowAssigneePolicy.TryRead(config, out _);

        Assert.IsFalse(valid);
    }
}
