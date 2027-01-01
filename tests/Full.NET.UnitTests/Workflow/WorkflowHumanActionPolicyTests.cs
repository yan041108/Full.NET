using System.Text.Json;
using Full.NET.Modules.Workflow.Contracts;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.UnitTests.Workflow;

/// <summary>发布动作配置只收紧平台权限，意见和签名指针不能被客户端按钮绕过。</summary>
[TestClass]
public sealed class WorkflowHumanActionPolicyTests
{
    [TestMethod]
    [DataRow("human.approval")]
    [DataRow("human.group_approval")]
    [DataRow("human.task")]
    [DataRow("human.vote")]
    [DataRow("human.claim")]
    public void Delegation_is_a_separate_published_action_and_cannot_grant_business_decisions(string kind)
    {
        Assert.IsTrue(WorkflowHumanActionPolicy.TryRead(JsonSerializer.SerializeToElement(new {
            operationPermissions = new { @delegate = true, transfer = false }, signRequired = true, commentRequired = true
        }), out var policy, kind));
        Assert.IsTrue(policy!.Actions.SetEquals(["delegate"]));
        Assert.AreEqual(WorkflowErrorCodes.TodoActionForbidden, policy.Validate("transfer", "原因", Guid.CreateVersion7()).Error?.Code);
        Assert.AreEqual(WorkflowErrorCodes.TodoCommentRequired, policy.Validate("delegate", null, Guid.CreateVersion7()).Error?.Code);
        Assert.AreEqual(WorkflowErrorCodes.TodoSignatureRequired, policy.Validate("delegate", "委托", null).Error?.Code);
        Assert.IsTrue(policy.Validate("delegate", "委托", Guid.CreateVersion7()).IsSuccess);
    }

    [TestMethod]
    public void Custom_labels_cannot_enable_actions_or_spoof_their_display()
    {
        var input = JsonSerializer.SerializeToElement(new { operationPermissions = new { approve = true },
            actionLabels = new { approve = "确认入库", reject = "拒收" } });
        Assert.IsTrue(WorkflowHumanActionPolicy.TryRead(input, out var policy));
        Assert.AreEqual("确认入库", policy!.ActionLabels["approve"]);
        Assert.IsFalse(policy.Validate("reject", null, null).IsSuccess);
        foreach (var value in new[] { " ", " 拒绝", "x\nx", "<a>", "a\u202eb", new string('x', 129) })
            Assert.IsFalse(WorkflowHumanActionPolicy.TryRead(JsonSerializer.SerializeToElement(
                new { actionLabels = new { approve = value } }), out _));
        foreach (var labels in new[] { "null", "[]", """{"approve":false}""", """{"vote":"同意"}""",
            """{"approve":"yes","approve":"no"}""" })
            Assert.IsFalse(WorkflowHumanActionPolicy.TryRead(JsonSerializer.Deserialize<JsonElement>(
                "{\"actionLabels\":" + labels + "}"), out _));
    }

    [TestMethod]
    [DataRow("first", true)]
    [DataRow("second", false)]
    [DataRow("end", false)]
    [DataRow("missing", false)]
    public void Return_target_must_be_a_previous_returnable_node(string target, bool allowed)
    {
        var draft = new WorkflowDefinitionDraft(1, [
            new("start", "start", 1, JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "first" } })),
            new("first", "human.approval", 1, JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "second" } })),
            new("second", "human.approval", 1, JsonSerializer.SerializeToElement(new { nextNodeKeys = new[] { "end" }, returnTargetNodeKey = target })),
            new("end", "end", 1, JsonSerializer.SerializeToElement(new { })) ]);
        Assert.AreEqual(allowed, WorkflowDefinitionCompiler.Compile(draft).IsSuccess);
        Assert.AreEqual(allowed, WorkflowRuntimePlan.TryCreate(draft, out _));
    }

    [TestMethod]
    public void Pinned_return_target_never_enables_a_disabled_action()
    {
        var config = JsonSerializer.SerializeToElement(new { returnTargetNodeKey = "review" });
        Assert.IsTrue(WorkflowHumanActionPolicy.TryRead(config, out var policy));
        Assert.AreEqual("review", policy!.ReturnTargetNodeKey);
        Assert.IsFalse(WorkflowHumanActionPolicy.TryRead(config, out _, "human.claim"));
        Assert.IsFalse(WorkflowHumanActionPolicy.TryRead(config, out _, "human.vote"));
        Assert.IsFalse(WorkflowHumanActionPolicy.TryRead(JsonSerializer.SerializeToElement(new {
            returnTargetNodeKey = "review", operationPermissions = new { @return = false }
        }), out _));
    }

    [TestMethod]
    public void Published_action_and_required_evidence_are_independent_checks()
    {
        Assert.IsTrue(WorkflowHumanActionPolicy.TryRead(JsonSerializer.SerializeToElement(new {
            operationPermissions = new { approve = true, reject = false }, signRequired = true, commentRequired = true
        }), out var policy));
        Assert.AreEqual(WorkflowErrorCodes.TodoActionForbidden, policy!.Validate("reject", "原因", Guid.CreateVersion7()).Error?.Code);
        Assert.AreEqual(WorkflowErrorCodes.TodoCommentRequired, policy.Validate("approve", " ", Guid.CreateVersion7()).Error?.Code);
        Assert.AreEqual(WorkflowErrorCodes.TodoSignatureRequired, policy.Validate("approve", "同意", null).Error?.Code);
        Assert.AreEqual(WorkflowErrorCodes.TodoSignatureRequired, policy.Validate("approve", "同意", Guid.Empty).Error?.Code);
        Assert.IsTrue(policy.Validate("approve", "同意", Guid.CreateVersion7()).IsSuccess);
    }

    [TestMethod]
    [DataRow("{\"signRequired\":\"true\"}")]
    [DataRow("{\"operationPermissions\":{\"admin\":true}}")]
    [DataRow("{\"operationPermissions\":{\"approve\":1}}")]
    [DataRow("{\"operationPermissions\":{\"approve\":true,\"approve\":false}}")]
    public void Unknown_or_malformed_policy_is_rejected(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.IsFalse(WorkflowHumanActionPolicy.TryRead(document.RootElement, out _));
    }
}
