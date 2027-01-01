using Full.NET.Modules.Notifications.Features.ProjectWorkflowNotifications;
using Full.NET.Modules.Workflow.Contracts;

namespace Full.NET.UnitTests.Notifications;

/// <summary>验证 Workflow 事件只映射为有界通知参数和稳定业务幂等键。</summary>
[TestClass]
public sealed class WorkflowNotificationRequestFactoryTests
{
    /// <summary>步骤通知与每次分配的去重键互相独立，模板不能暴露其他人的待办入口。</summary>
    [TestMethod]
    public void Assignment_listeners_deduplicate_by_real_assignment_and_reject_wrong_phase()
    {
        var item = new WorkflowActivityListenerRequestedIntegrationEvent(Guid.CreateVersion7(), Guid.CreateVersion7(),
            "review", "assigned", "assigned", "notify.initiator", 1, Guid.CreateVersion7(), "order", "one", DateTimeOffset.UtcNow);
        var assignment = new WorkflowAssignmentListenerRequestedIntegrationEvent(Guid.CreateVersion7(), item);
        var first = WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), assignment);
        Assert.AreEqual("workflow.activity.assigned", first.SceneKey);
        Assert.AreEqual(first.IdempotencyKey, WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), assignment).IdempotencyKey);
        Assert.AreNotEqual(first.IdempotencyKey, WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(),
            assignment with { AssignmentId = Guid.CreateVersion7() }).IdempotencyKey);
        var creation = item with { EventKey = "created" };
        Assert.AreEqual("workflow.activity.created", WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), creation).SceneKey);
        Assert.ThrowsExactly<InvalidOperationException>(() => WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), assignment with { Listener = creation }));
        Assert.ThrowsExactly<InvalidOperationException>(() => WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), assignment with { AssignmentId = Guid.Empty }));
        Assert.ThrowsExactly<InvalidOperationException>(() => WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), item));
    }

    [TestMethod]
    public void Cc_receipt_is_stable_across_redelivery_and_does_not_copy_business_content()
    {
        var cc = Guid.CreateVersion7();
        var value = new WorkflowActivityListenerRequestedIntegrationEvent(Guid.CreateVersion7(), Guid.CreateVersion7(),
            "copy", cc.ToString("N"), "assigned", "notify.cc", 1, Guid.CreateVersion7(), "hidden", "private", DateTimeOffset.UtcNow);
        var request = WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value);
        Assert.AreEqual("workflow.cc.assigned", request.SceneKey);
        Assert.AreEqual($"workflow-cc-{cc:N}", request.IdempotencyKey);
        Assert.AreEqual(request.IdempotencyKey, WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value).IdempotencyKey);
        Assert.IsFalse(request.Parameters.GetRawText().Contains("private", StringComparison.Ordinal));
        Assert.AreEqual(value.InstanceId, request.DeepLink!.ResourceId);
    }

    [TestMethod]
    public void Listener_replay_keeps_business_identity_and_uses_real_instance_link()
    {
        var value = new WorkflowActivityListenerRequestedIntegrationEvent(Guid.CreateVersion7(), Guid.CreateVersion7(),
            "review", "done", "completed", "notify.initiator", 1, Guid.CreateVersion7(), "order", "one", DateTimeOffset.UtcNow);
        var first = WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value);
        Assert.AreEqual(first.IdempotencyKey, WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value).IdempotencyKey);
        Assert.AreEqual("workflow.activity.completed", first.SceneKey);
        Assert.AreEqual("workflow_instance", first.DeepLink!.ResourceTypeKey);
        Assert.AreEqual(value.InstanceId, first.DeepLink.ResourceId);
        Assert.AreEqual(3, first.Parameters.EnumerateObject().Count());
        Assert.IsFalse(first.Parameters.TryGetProperty("todoId", out _));
        Assert.AreNotEqual(first.IdempotencyKey, WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value with { StepId = Guid.CreateVersion7() }).IdempotencyKey);
        Assert.ThrowsExactly<InvalidOperationException>(() => WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value with { ActionKey = "eval" }));
        Assert.ThrowsExactly<InvalidOperationException>(() => WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value with { ActionVersion = 2 }));
    }
    [TestMethod]
    public void Manual_reminders_keep_stable_business_deduplication_across_message_redelivery()
    {
        var value = new WorkflowTodoManualReminderRequestedIntegrationEvent(Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "contract", "C-004", 1, DateTimeOffset.UtcNow);
        var first = WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value);
        var replay = WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value);
        Assert.AreEqual(first.IdempotencyKey, replay.IdempotencyKey);
        Assert.AreEqual("workflow.todo.manual_reminder", first.SceneKey);
        Assert.AreEqual(1, first.Parameters.GetProperty("manualSequence").GetInt32());
        Assert.AreEqual(value.RequestId, first.Parameters.GetProperty("manualRequestId").GetGuid());
        Assert.IsFalse(first.Parameters.TryGetProperty("reminderSequence", out _));
        Assert.IsFalse(first.Parameters.TryGetProperty("requestedByUserId", out _));
        Assert.AreNotEqual(first.IdempotencyKey, WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(), value with { TodoId = Guid.CreateVersion7() }).IdempotencyKey);
    }
    /// <summary>待办事件应选择待办模板，并提供登录后定位所需的最小参数。</summary>
    [TestMethod]
    public void Assigned_event_maps_to_todo_scene_and_recipient()
    {
        var messageId = Guid.CreateVersion7();
        var integrationEvent = new WorkflowTodoAssignedIntegrationEvent(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "contract",
            "C-001",
            DateTimeOffset.Parse("2026-09-05T01:00:00Z"));

        var request = WorkflowNotificationRequestFactory.Create(messageId, integrationEvent);

        Assert.AreEqual("workflow", request.ProducerKey);
        Assert.AreEqual("workflow.todo.assigned", request.SceneKey);
        Assert.AreEqual("workflow.todo.assigned", request.TemplateKey);
        Assert.AreEqual($"workflow-{messageId:N}", request.IdempotencyKey);
        Assert.HasCount(1, request.Recipients);
        Assert.AreEqual(integrationEvent.RecipientUserId.ToString("N"), request.Recipients[0].RecipientKey);
        Assert.AreEqual(integrationEvent.InstanceId.ToString("D"), request.Parameters.GetProperty("instanceId").GetString());
        Assert.AreEqual(integrationEvent.TodoId.ToString("D"), request.Parameters.GetProperty("todoId").GetString());
        Assert.AreEqual(4, request.Parameters.EnumerateObject().Count());
    }

    /// <summary>实例终态必须选择独立场景，且不得伪造不存在的待办参数。</summary>
    [TestMethod]
    public void Terminal_events_map_to_distinct_scenes_without_todo_id()
    {
        var instanceId = Guid.CreateVersion7();
        var recipientId = Guid.CreateVersion7();
        var occurredAtUtc = DateTimeOffset.Parse("2026-09-05T02:00:00Z");
        var messageId = Guid.CreateVersion7();

        var completed = WorkflowNotificationRequestFactory.Create(messageId,
            new WorkflowInstanceCompletedIntegrationEvent(
                instanceId, recipientId, "contract", "C-002", occurredAtUtc));
        var rejected = WorkflowNotificationRequestFactory.Create(messageId,
            new WorkflowInstanceRejectedIntegrationEvent(
                instanceId, recipientId, "contract", "C-002", occurredAtUtc));
        var cancelled = WorkflowNotificationRequestFactory.Create(messageId,
            new WorkflowInstanceCancelledIntegrationEvent(
                instanceId, recipientId, "contract", "C-002", occurredAtUtc));

        Assert.AreEqual("workflow.instance.completed", completed.SceneKey);
        Assert.AreEqual("workflow.instance.rejected", rejected.SceneKey);
        Assert.AreEqual("workflow.instance.cancelled", cancelled.SceneKey);
        Assert.IsFalse(completed.Parameters.TryGetProperty("todoId", out _));
        Assert.AreEqual(3, completed.Parameters.EnumerateObject().Count());
    }

    /// <summary>超时信号必须保留待办深链，并选择各自的模板和收件人。</summary>
    [TestMethod]
    public void Timeout_signals_map_to_distinct_scenes_with_todo_deep_link()
    {
        var instanceId = Guid.CreateVersion7();
        var todoId = Guid.CreateVersion7();
        var reminderRecipient = Guid.CreateVersion7();
        var escalationRecipient = Guid.CreateVersion7();
        var occurredAtUtc = DateTimeOffset.Parse("2026-09-05T03:00:00Z");
        var reminder = WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(),
            new WorkflowTodoReminderRequestedIntegrationEvent(instanceId, todoId,
                reminderRecipient, "contract", "C-003", 2, occurredAtUtc));
        var escalation = WorkflowNotificationRequestFactory.Create(Guid.CreateVersion7(),
            new WorkflowTodoEscalationRequestedIntegrationEvent(instanceId, todoId,
                escalationRecipient, "contract", "C-003", occurredAtUtc));

        Assert.AreEqual("workflow.todo.reminder", reminder.SceneKey);
        Assert.AreEqual("workflow.todo.escalation", escalation.SceneKey);
        Assert.AreEqual(reminderRecipient.ToString("N"), reminder.Recipients[0].RecipientKey);
        Assert.AreEqual(escalationRecipient.ToString("N"), escalation.Recipients[0].RecipientKey);
        Assert.AreEqual(todoId.ToString("D"), reminder.Parameters.GetProperty("todoId").GetString());
        Assert.AreEqual(2, reminder.Parameters.GetProperty("reminderSequence").GetInt32());
    }
}
