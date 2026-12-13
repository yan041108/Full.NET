-- 仅有效业务键参与唯一性校验。先建立条件唯一索引，再移除会误拦截部分空键的联合约束。
CREATE UNIQUE INDEX UX_fn_notifications_inbox_Intent_Recipient_Filtered ON fn_notifications_inbox_message (
    CASE WHEN IntentId IS NOT NULL THEN TenantScopeKey END,
    CASE WHEN IntentId IS NOT NULL THEN IntentId END,
    CASE WHEN IntentId IS NOT NULL THEN RecipientUserId END
);
ALTER TABLE fn_notifications_inbox_message DROP CONSTRAINT UX_fn_notifications_inbox_Intent_Recipient;
CREATE UNIQUE INDEX UX_fn_ai_knowledge_index_task_RebuildRequest_Filtered ON fn_ai_knowledge_index_task (
    CASE WHEN RebuildRequestId IS NOT NULL THEN DocumentId END,
    CASE WHEN RebuildRequestId IS NOT NULL THEN RebuildRequestId END
);
ALTER TABLE fn_ai_knowledge_index_task DROP CONSTRAINT UX_fn_ai_knowledge_index_task_RebuildRequest;
CREATE UNIQUE INDEX UX_fn_identity_user_profile_IdCardType_IdCardNumber_Filtered ON fn_identity_user_profile (
    CASE WHEN IdCardType IS NOT NULL AND IdCardNumber IS NOT NULL THEN IdCardType END,
    CASE WHEN IdCardType IS NOT NULL AND IdCardNumber IS NOT NULL THEN IdCardNumber END
);
ALTER TABLE fn_identity_user_profile DROP CONSTRAINT UX_fn_identity_user_profile_IdCardType_IdCardNumber;
CREATE UNIQUE INDEX UX_fn_mqtt_message_ScopeTenantKey_IdempotencyKey_Filtered ON fn_mqtt_message (
    CASE WHEN IdempotencyKey IS NOT NULL THEN COALESCE(TenantId, HEXTORAW('00000000000000000000000000000000')) END,
    CASE WHEN IdempotencyKey IS NOT NULL THEN IdempotencyKey END
);
ALTER TABLE fn_mqtt_message DROP CONSTRAINT UX_fn_mqtt_message_ScopeTenantKey_IdempotencyKey;
CREATE UNIQUE INDEX UX_fn_payment_order_TenantId_IdempotencyKey_Filtered ON fn_payment_order (
    CASE WHEN IdempotencyKey IS NOT NULL THEN TenantId END,
    CASE WHEN IdempotencyKey IS NOT NULL THEN IdempotencyKey END
);
ALTER TABLE fn_payment_order DROP CONSTRAINT UX_fn_payment_order_TenantId_IdempotencyKey;
CREATE UNIQUE INDEX UX_fn_tenancy_tenant_subscription_TenantPeriodSlot_Filtered ON fn_tenancy_tenant_subscription (
    CASE WHEN Status IN ('Trial','Active','PastDue') THEN TenantId END,
    CASE WHEN Status IN ('Trial','Active','PastDue') THEN CASE WHEN Status = 'PastDue' THEN 'pending' ELSE 'active' END END
);
ALTER TABLE fn_tenancy_tenant_subscription DROP CONSTRAINT UX_fn_tenancy_tenant_subscription_TenantPeriodSlot;
CREATE UNIQUE INDEX UX_fn_workflow_approval_slot_Sequence_Filtered ON fn_workflow_approval_slot (
    CASE WHEN SequenceNo IS NOT NULL THEN StepId END,
    CASE WHEN SequenceNo IS NOT NULL THEN SequenceNo END
);
ALTER TABLE fn_workflow_approval_slot DROP CONSTRAINT UX_fn_workflow_approval_slot_Sequence;
CREATE UNIQUE INDEX ux_fn_workflow_execution_epoch_iteration_Filtered ON fn_workflow_execution_epoch (
    CASE WHEN ParentEpochId IS NOT NULL THEN ParentEpochId END,
    CASE WHEN ParentEpochId IS NOT NULL THEN RegionKey END,
    CASE WHEN ParentEpochId IS NOT NULL THEN IterationNumber END
);
ALTER TABLE fn_workflow_execution_epoch DROP CONSTRAINT ux_fn_workflow_execution_epoch_iteration;
CREATE UNIQUE INDEX UX_fn_workflow_todo_Active_Assignee_Filtered ON fn_workflow_todo (
    CASE WHEN StatusKey = 'active' THEN StepId END,
    CASE WHEN StatusKey = 'active' THEN AssigneeUserId END
);
ALTER TABLE fn_workflow_todo DROP CONSTRAINT UX_fn_workflow_todo_Active_Assignee;
