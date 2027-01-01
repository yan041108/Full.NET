using System.Text.Json;
using Full.NET.Modules.Workflow.Domain;

namespace Full.NET.UnitTests.Workflow;

/// <summary>来源监听器必须映射为闭合动作，未知脚本、动作和歧义配置明确拒绝。</summary>
[TestClass]
public sealed class WorkflowActivityListenerPolicyTests
{
    [TestMethod]
    [DataRow("created")]
    [DataRow("assigned")]
    [DataRow("completed")]
    [DataRow("rejected")]
    public void Webhooks_accept_only_explicit_phases_and_bounded_lowercase_keys(string phase)
    {
        var row = new { listenerKey = "review.v1", eventKey = phase, actionKey = "webhook.activity", actionVersion = 1 };
        var config = JsonSerializer.SerializeToElement(new { listeners = new[] { row } });
        Assert.IsTrue(WorkflowActivityListenerPolicy.TryRead("human.approval", config, out var listeners));
        Assert.AreEqual("webhook.activity", listeners.Single().Action);
        Assert.AreEqual(phase != "rejected", WorkflowActivityListenerPolicy.TryRead("notify.cc", config, out _));
        Assert.IsFalse(WorkflowActivityListenerPolicy.TryRead("human.approval",
            JsonSerializer.SerializeToElement(new { listeners = new[] { row with { listenerKey = "Bad" } } }), out _));
        Assert.IsTrue(WorkflowActivityListenerPolicy.TryRead("human.approval",
            JsonSerializer.SerializeToElement(new { listeners = new[] { new { row.listenerKey, row.eventKey, row.actionKey, row.actionVersion, enabled = false } } }), out var disabled));
        Assert.IsEmpty(disabled);
    }

    [TestMethod]
    [DataRow("human.approval")]
    [DataRow("human.group_approval")]
    [DataRow("human.task")]
    [DataRow("human.vote")]
    [DataRow("human.claim")]
    public void Human_activity_accepts_versioned_lifecycle_events(string kind)
    {
        var config = JsonSerializer.SerializeToElement(new { listeners = new[] {
            new { listenerKey = "created", eventKey = "created", actionKey = "notify.initiator.email", actionVersion = 1 },
            new { listenerKey = "assigned", eventKey = "assigned", actionKey = "notify.initiator", actionVersion = 1 },
            new { listenerKey = "passed", eventKey = "completed", actionKey = "notify.initiator", actionVersion = 1 },
            new { listenerKey = "failed", eventKey = "rejected", actionKey = "notify.initiator", actionVersion = 1 } } });
        Assert.IsTrue(WorkflowActivityListenerPolicy.TryRead(kind, config, out var listeners));
        Assert.HasCount(4, listeners);
        Assert.IsFalse(WorkflowActivityListenerPolicy.TryRead("control.empty", config, out _));
    }
    [TestMethod]
    [DataRow("created", true)]
    [DataRow("assigned", true)]
    [DataRow("completed", true)]
    [DataRow("rejected", false)]
    public void Copy_accepts_creation_assignment_and_completion(string eventKey, bool allowed)
    {
        var config = JsonSerializer.SerializeToElement(new { recipientUserIds = new[] { Guid.CreateVersion7() },
            listeners = new[] { new { listenerKey = "copy", eventKey, actionKey = "notify.initiator", actionVersion = 1 } } });
        Assert.AreEqual(allowed, WorkflowCcNodeConfiguration.TryReadPolicy(config, out _));
    }

    [TestMethod]
    [DataRow("human.task")]
    [DataRow("notify.cc")]
    public void Disabled_listeners_are_validated_and_reserve_their_key_without_running(string kind)
    {
        var paused = new { listenerKey = "paused", eventKey = "assigned", actionKey = "notify.initiator", actionVersion = 1, enabled = false };
        var active = paused with { listenerKey = "active", enabled = true };
        var config = JsonSerializer.SerializeToElement(new { listeners = new[] { paused, active } });
        Assert.IsTrue(WorkflowActivityListenerPolicy.TryRead(kind, config, out var listeners));
        Assert.AreEqual("active", listeners.Single().ListenerKey);
        foreach (var invalid in new object[] {
            new[] { paused, active with { listenerKey = "paused" } },
            new[] { paused with { actionKey = "eval" } },
            new[] { new { paused.listenerKey, paused.eventKey, paused.actionKey, paused.actionVersion, enabled = "false" } }
        })
            Assert.IsFalse(WorkflowActivityListenerPolicy.TryRead(kind, JsonSerializer.SerializeToElement(new { listeners = invalid }), out _));
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("{}")]
    [DataRow("[{\"listenerKey\":\"a\",\"eventKey\":\"started\",\"actionKey\":\"notify.initiator\",\"actionVersion\":1}]")]
    [DataRow("[{\"listenerKey\":\"a\",\"eventKey\":\"completed\",\"actionKey\":\"eval\",\"actionVersion\":1}]")]
    [DataRow("[{\"listenerKey\":\"a\",\"eventKey\":\"completed\",\"actionKey\":\"notify.initiator\",\"actionVersion\":\"1\"}]")]
    [DataRow("[{\"listenerKey\":\"a\",\"eventKey\":\"completed\",\"actionKey\":\"notify.initiator\",\"actionVersion\":2}]")]
    [DataRow("[{\"listenerKey\":\"a\",\"eventKey\":\"completed\",\"actionKey\":\"notify.initiator\",\"actionVersion\":1,\"script\":\"run()\"}]")]
    [DataRow("[{\"listenerKey\":\"a\",\"listenerKey\":\"b\",\"eventKey\":\"completed\",\"actionKey\":\"notify.initiator\",\"actionVersion\":1}]")]
    public void Unsafe_or_unsupported_listener_is_rejected(string json)
    {
        using var document = JsonDocument.Parse("{\"listeners\":" + json + "}");
        Assert.IsFalse(WorkflowActivityListenerPolicy.TryRead("human.approval", document.RootElement, out _));
    }
    [TestMethod]
    public void Duplicate_listener_identity_or_collection_is_rejected()
    {
        const string item = "{\"listenerKey\":\"a\",\"eventKey\":\"completed\",\"actionKey\":\"notify.initiator\",\"actionVersion\":1}";
        foreach (var json in new[] { "{\"listeners\":[" + item + "," + item + "]}", "{\"listeners\":[],\"listeners\":[]}" })
        {
            using var document = JsonDocument.Parse(json);
            Assert.IsFalse(WorkflowActivityListenerPolicy.TryRead("human.approval", document.RootElement, out _));
        }
    }
}
