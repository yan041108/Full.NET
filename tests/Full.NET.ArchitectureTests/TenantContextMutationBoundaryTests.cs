namespace Full.NET.ArchitectureTests;

/// <summary>架构测试：TenantContextMutationBoundary 约束与回归门禁。</summary>
[TestClass]
public sealed class TenantContextMutationBoundaryTests
{
    private static readonly string[] ConcreteAccessorAllowlist =
    [
        "src/BuildingBlocks/Full.NET.Abstractions/Tenancy/CurrentTenantAccessor.cs",
        "src/Modules/Full.NET.Modules.Tenancy/TenancyModule.cs",
    ];

    private static readonly string[] ContextWriterAllowlist =
    [
        "src/BuildingBlocks/Full.NET.Abstractions/Tenancy/CurrentTenantAccessor.cs",
        "src/BuildingBlocks/Full.NET.Abstractions/Tenancy/ICurrentTenantContextWriter.cs",
        // 一次性迁移的固定Host作用域从旧宿主入口移至共享生命周期，仍只允许该精确文件。
        "src/BuildingBlocks/Full.NET.Hosting.Migrator/FullNetMigratorHost.cs",
        // CDC 流探测沿用监控 Worker 的独立 Host 作用域，不从外部消息推断租户。
        "src/BuildingBlocks/Full.NET.Messaging.Kafka/KafkaCdcMonitoringWorker.Streams.cs",
        // CDC 监控只在独立 Host 作用域读取投递状态，结束时清除上下文。
        "src/BuildingBlocks/Full.NET.Messaging.Kafka/KafkaCdcMonitoringWorker.cs",
        // 回退就绪检查只在独立 Host 作用域读取 CDC 状态，结束时清除上下文。
        "src/BuildingBlocks/Full.NET.Messaging.Kafka/KafkaConnectEventDeliveryRollbackReadinessReader.cs",
        // 死信投影 Worker 固定 Host 作用域读取全局投递表，结束时清除上下文。
        "src/BuildingBlocks/Full.NET.Messaging.Kafka/KafkaDeadLetterProjectionWorker.cs",
        "src/BuildingBlocks/Full.NET.Modularity/Messaging/IntegrationEventConsumerDispatcher.cs",
        "src/Hosts/Full.NET.Host.Worker/OutboxProcessor.cs",
        "src/Hosts/Full.NET.Host.Worker/OutboxRetentionProcessor.cs",
        "src/Hosts/Full.NET.Host.Worker/Program.cs",
        // 日程完成处理从已校验信封恢复持久化租户，结束后清除，不沿用请求身份。
        "src/Modules/Full.NET.Modules.Ai/Features/CompletePersonalSchedules/AiScheduleCompletionRequested.cs",
        "src/Modules/Full.NET.Modules.Ai/Features/IncrementalKnowledgeIndexing/AiKnowledgeDocumentMetadataUpdatedHandler.cs",
        // 补偿循环固定独立 Host；每条只从 AI 自有来源锚点恢复可信范围，不接管会话或收费派发。
        "src/Modules/Full.NET.Modules.Ai/Features/IncrementalKnowledgeIndexing/AiKnowledgeIncrementalRecoveryHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Ai/Features/IncrementalKnowledgeIndexing/AiKnowledgeIncrementalRecoveryWorker.cs",
        // 只从已校验 Outbox 信封建立独立消费范围，不接管会话，也不改变 Relay 外层 Host。
        "src/Modules/Full.NET.Modules.Ai/Features/IncrementalKnowledgeIndexing/AiKnowledgeSourceConfirmedHandler.cs",
        // 工具审计仅复制可信请求作用域，不从工具参数获取租户，不派发业务操作。
        "src/Modules/Full.NET.Modules.Ai/Features/ManageAgentTools/AiBackgroundToolAuditPort.cs",
        "src/Modules/Full.NET.Modules.Ai/Features/ManageAgentTools/AiToolAuditPort.cs",
        // AI 自有全局候选恢复独立范围；清理重验所有者/指针，生成重验冻结原会话，均不沿用父请求身份。
        "src/Modules/Full.NET.Modules.Ai/Knowledge/AiKnowledgeCleanupWorkerCoordinator.cs",
        // 校对准备协调器按持久化任务恢复可信租户，结束后清除上下文。
        "src/Modules/Full.NET.Modules.Ai/Knowledge/AiKnowledgeCorrectionPreparationCoordinator.cs",
        // 收费授权扫描只接受 AI 自有锚点；每项独立重验持久化原会话，结束后清除上下文。
        "src/Modules/Full.NET.Modules.Ai/Knowledge/AiKnowledgeIndexGrantProcessor.cs",
        "src/Modules/Full.NET.Modules.Ai/Knowledge/AiKnowledgeIndexWorkerCoordinator.cs",
        // 领取运行后按持久化记录恢复可信租户作用域，用于会话重验与预算结算。
        "src/Modules/Full.NET.Modules.Ai/Runtime/AiAgentRunCoordinator.cs",
        // 续租仅使用已领取的运行/Worker/纪元/版本，独立范围固定 Host，结束时清除上下文。
        "src/Modules/Full.NET.Modules.Ai/Runtime/AiAgentRunLeaseWatch.cs",
        // 只按历史终态的持久租户精确绑定修复账本，独立范围结束时清除，不派发模型或工具。
        "src/Modules/Full.NET.Modules.Ai/Runtime/AiAgentTerminalBudgetRepairProcessor.cs",
        // Worker 心跳写入 Global 作用域表，固定 Host 上下文，不从运行参数推断租户。
        "src/Modules/Full.NET.Modules.Ai/Runtime/AiAgentWorkerHeartbeatService.cs",
        // 独立清理作用域只接收已授权请求捕获的租户，结束时清除上下文，不用于新模型派发。
        "src/Modules/Full.NET.Modules.Ai/Streaming/AiChatCleanupScope.cs",
        "src/Modules/Full.NET.Modules.Ai/Streaming/AiChatGenerationLeaseMonitor.cs",
        // API 详情资格刷新只在独立作用域读取 Auditing HostOnly 检查点，结束时清除上下文。
        "src/Modules/Full.NET.Modules.Auditing/Retention/AuditDetailsCapturePolicyRefreshService.cs",
        // 详情到期清理与普通保留任务一样，仅在 Worker 独立作用域执行 HostOnly SQL，结束时清除上下文。
        "src/Modules/Full.NET.Modules.Auditing/Retention/AuditDetailsRetentionHostedService.cs",
        "src/Modules/Full.NET.Modules.Auditing/Retention/AuditingRetentionHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.CodeGeneration/Retention/CodeGenerationCheckpointRetentionHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.DataApproval/Execution/DataApprovalRequestApplicationRecoveryBatchProcessor.cs",
        "src/Modules/Full.NET.Modules.DataApproval/Execution/DataApprovalRequestRecoveryBatchProcessor.cs",
        "src/Modules/Full.NET.Modules.Document/Configuration/DocumentVersionRetentionSettingsBootstrap.cs",
        // 分享会话清理仅在 Worker 独立 Host 作用域访问 Document 自有表，finally 清除。
        "src/Modules/Full.NET.Modules.Document/Features/ManageHostDocumentShares/DocumentShareSessionCleanup.cs",
        "src/Modules/Full.NET.Modules.Document/PreviewTasks/DocumentPreviewTaskHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Document/Retention/DocumentVersionRetentionHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Files/Cleanup/DeletedHostFileBlobCleanupHostedProcessor.cs",
        // 上传从可信租户上下文捕获租户后临时调用 Host 配额端口，结束或异常均恢复原作用域。
        "src/Modules/Full.NET.Modules.Files/Features/FilesHostExecutionScope.cs",
        // Host 文件引用释放只处理已校验信封，独立 Host 作用域结束后清除。
        "src/Modules/Full.NET.Modules.Files/Features/HostFileReferenceClaims/HostFileReferenceReleaseRequestedHandler.cs",
        "src/Modules/Full.NET.Modules.Files/Features/TenantResourceFiles/TenantResourceFileStore.cs",
        // 工作流读能力清理在独立 Host 作用域执行，结束时清除上下文。
        "src/Modules/Full.NET.Modules.Files/Features/WorkflowReadCapabilities/WorkflowFileReadCapabilityCleanupHostedProcessor.cs",
        // 历史不可复用引用巡检仅在 Worker 独立作用域固定 Host，结束或异常均清除上下文。
        "src/Modules/Full.NET.Modules.Files/Reconciliation/ActiveHostFileReferenceClaimReconciliationHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Files/Reconciliation/PendingHostFileReconciliationHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Files/Reconciliation/PendingHostFileReferenceClaimReconciliationHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Files/Reconciliation/PendingTenantResourceFileReconciliationRunner.cs",
        "src/Modules/Full.NET.Modules.Identity/Features/AcceptTenantInvitation/AcceptTenantInvitationService.cs",
        "src/Modules/Full.NET.Modules.Identity/Features/AcceptTenantInvitation/IdentityTenantInvitationScope.cs",
        // Worker 巡检在独立作用域固定 Host，不接收请求租户参数，结束或异常均清除上下文。
        "src/Modules/Full.NET.Modules.Identity/Features/AccountChallenges/AccountChallengeReconciliationHostedProcessor.cs",
        // 租户默认角色初始化使用已授权引导上下文，结束后恢复调用方范围。
        "src/Modules/Full.NET.Modules.Identity/Features/Bootstrap/TenantDefaultRoleInitializer.cs",
        // 租户身份引导只使用可信开通上下文，结束后恢复原作用域。
        "src/Modules/Full.NET.Modules.Identity/Features/Bootstrap/TenantIdentityBootstrap.cs",
        "src/Modules/Full.NET.Modules.Identity/Features/ChangeSessionContext/IdentitySessionContextService.cs",
        // 单次请求内临时 Host 作用域，执行 HostOnly SQL 后恢复租户上下文。
        "src/Modules/Full.NET.Modules.Identity/Features/IdentityHostExecutionScope.cs",
        "src/Modules/Full.NET.Modules.Identity/Features/ManageTenantMembers/TenantMemberProvisionService.cs",
        // 自助同意仅以已验证 sub 访问 Identity Host 授权，操作结束恢复上下文。
        "src/Modules/Full.NET.Modules.Identity/Features/MyOidcAuthorizations/Endpoint.cs",
        // 本人进度限定可信 sub；Host 查询及原持久化租户的续办结束后恢复调用方范围。
        "src/Modules/Full.NET.Modules.Identity/Features/MyTenantRegistrations/MyTenantRegistrationService.cs",
        // 匿名注册目标取自事务内复核的注册方式；临时成员写入及 Host 意图登记均恢复原范围。
        "src/Modules/Full.NET.Modules.Identity/Features/RegisterAccount/RegistrationMemberEnrollmentWriter.cs",
        "src/Modules/Full.NET.Modules.Identity/Features/SelfServiceProfile/SelfServiceProfileMediaService.cs",
        "src/Modules/Full.NET.Modules.Identity/Features/SelfServiceProfile/SelfServiceProfileService.cs",
        // 席位编排只读取 Identity 已持久化工作项，临时 Host 读取及 Outbox 租户绑定均恢复原上下文。
        "src/Modules/Full.NET.Modules.Identity/Features/TenantSeatOperations/TenantSeatOperationProcessor.cs",
        // Worker 从本模块持久化意图恢复范围；外部席位调用不进入本地事务。
        "src/Modules/Full.NET.Modules.Identity/Features/TenantSeatOperations/TenantSeatRecoveryWorker.cs",
        "src/Modules/Full.NET.Modules.Identity/Middleware/IdentityOidcHostContextMiddleware.cs",
        // BFF 票据仅在 Identity 自有 Host 数据上编排，并在 finally 恢复调用方上下文。
        "src/Modules/Full.NET.Modules.Identity/Oidc/IdentityBrowserSession.cs",
        "src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcAccessSessionValidator.cs",
        // 账号安全操作在 Identity 自有 Host 数据上编排，并在 finally 恢复调用方上下文。
        "src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcAccountService.cs",
        // OIDC 登出在 Host 作用域撤销跨租户会话和授权记录，然后恢复原租户。
        "src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcAuthorizationService.cs",
        // 签名退役状态直接查权威库，必须在 finally 恢复 Bearer 调用方的可信上下文。
        "src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcKeyGovernance.cs",
        // 退出投递 Worker 每批建立独立 Host 作用域，不从外部通知输入建立租户。
        "src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcLogoutDelivery.cs",
        // 签名就绪探针在独立 DI 作用域读取 Host 权威并登记短期节点租约。
        "src/Modules/Full.NET.Modules.Identity/Oidc/IdentityOidcSigningReadiness.cs",
        "src/Modules/Full.NET.Modules.Identity/Retention/AuthenticationEventRetentionHostedProcessor.cs",
        // 临时认证状态回收在独立作用域固定 Host，不接收用户租户输入，finally 清除。
        "src/Modules/Full.NET.Modules.Identity/Retention/IdentityEphemeralStateRetentionHostedService.cs",
        "src/Modules/Full.NET.Modules.Identity/Retention/IdentityOidcRetentionHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Identity/Security/FullNetJwtBearerEvents.cs",
        // 独立权威授权仅复制父作用域的可信租户到新数据作用域，结束后清除，不修改请求租户。
        "src/Modules/Full.NET.Modules.Identity/Security/IndependentCurrentSessionAuthorization.cs",
        // 实时连接授权复制可信会话租户到独立作用域，结束后清除。
        "src/Modules/Full.NET.Modules.Identity/Security/RealtimeConnectionAuthorizer.cs",
        // 种子数据在 Host 作用域写入成员关系，租户来自已授权种子上下文而非请求参数。
        "src/Modules/Full.NET.Modules.Identity/Seeding/BootstrapAdminTenantMembershipSeedContributor.cs",
        // 开发 Overlay 仅把可信依赖交给既有种子实现；租户来自 local 目录并由其 finally 恢复。
        "src/Modules/Full.NET.Modules.Identity/Seeding/DevelopmentBootstrapAdminTenantMembershipSeedContributor.cs",
        "src/Modules/Full.NET.Modules.ImportExport/ImportTasks/ImportExportTaskRunner.cs",
        // 导入源保留清理在独立作用域按持久化任务恢复租户，结束时清除。
        "src/Modules/Full.NET.Modules.ImportExport/ImportTasks/ImportSourceRetentionProcessor.cs",
        "src/Modules/Full.NET.Modules.Jobs/Execution/JobExecutionHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Jobs/Execution/JobExecutionRunner.cs",
        "src/Modules/Full.NET.Modules.Jobs/Execution/JobWorkerHeartbeatService.cs",
        // 计划派发独立 Host 作用域，finally 清除；业务执行身份继续由执行器建立。
        "src/Modules/Full.NET.Modules.Jobs/Execution/JobsControlPlaneHostedProcessor.cs",
        "src/Modules/Full.NET.Modules.Jobs/Features/ManageHostJobExecutions/HostJobTriggerService.cs",
        "src/Modules/Full.NET.Modules.Jobs/Middleware/HostJobsHostContextMiddleware.cs",
        "src/Modules/Full.NET.Modules.Jobs/Middleware/HostJobsHostContextScope.cs",
        // 运维死信处理固定 Host 作用域，不从请求参数建立租户。
        "src/Modules/Full.NET.Modules.Messaging/Features/ManageOperationalDeadLetters/OperationalDeadLetterService.cs",
        // Kafka 重放进度写入独立 Host 作用域，结束时清除。
        "src/Modules/Full.NET.Modules.Messaging/Features/ReplayKafkaRange/KafkaReplayOperationProgress.cs",
        // Kafka 重放操作固定 Host 作用域读取全局投递状态，结束时清除。
        "src/Modules/Full.NET.Modules.Messaging/Features/ReplayKafkaRange/KafkaReplayOperationService.cs",
        // 投递所有权回退固定 Host 作用域，结束时清除上下文。
        "src/Modules/Full.NET.Modules.Messaging/Features/RollbackDeliveryOwner/DeliveryRollbackService.cs",
        // 并行投递仅为全局领取的持久任务创建独立 Host 范围；端点仍按 Intent 的可信租户键读取，finally 清除。
        "src/Modules/Full.NET.Modules.Notifications/Execution/NotificationDeliveryBatchProcessor.cs",
        // 通知仅按可信 Outbox Envelope 临时安装租户；完成、失败或取消后均恢复原上下文。
        "src/Modules/Full.NET.Modules.Notifications/Features/ProjectWorkflowNotifications/WorkflowNotificationProjectionService.cs",
        "src/Modules/Full.NET.Modules.Notifications/Features/ProjectWorkflowNotifications/WorkflowNotificationTenantScope.cs",
        "src/Modules/Full.NET.Modules.Organization/Features/HostUserManagementReference/Endpoint.cs",
        "src/Modules/Full.NET.Modules.Organization/Features/HostUserManagementReference/HostUserManagementReferenceService.cs",
        "src/Modules/Full.NET.Modules.Organization/Features/HostUserManagementReference/HostUserManagementTenantScope.cs",
        // 投影发布仅从 Organization 持久化源行建立租户；独立作用域 finally 清除。
        "src/Modules/Full.NET.Modules.Organization/Features/ManageTenantUserUnits/UserUnitProjectionPublicationHostedService.cs",
        // 注册分配只从已验证事件的本地工作项恢复租户，事务外复核活动成员后执行，finally 清除。
        "src/Modules/Full.NET.Modules.Organization/Features/RegistrationAssignments/RegistrationAssignmentWorker.cs",
        // 订阅履约 Worker 按持久化订单恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Payments/Features/SubscriptionBilling/SubscriptionFulfillmentWorker.cs",
        // Worker 仅按领取任务所属的活动租户恢复可信作用域，执行前重验原会话与版本授权。
        "src/Modules/Full.NET.Modules.Reporting/Features/ManageExportTasks/ReportingExportTaskRunner.cs",
        "src/Modules/Full.NET.Modules.Settings/Features/ManageDiagnosticPolicy/DiagnosticPolicyStore.cs",
        // 权益只读 Port 临时进入 Host 目录读取阶段与绑定，租户来自调用方可信作用域，结束后恢复。
        // Logo 消费者先校验可信解绑信封，仅通过 Files Port 临时进入 Host，成功、失败和取消后均恢复。
        "src/Modules/Full.NET.Modules.Tenancy/Features/HostFileReferences/TenantLogoUnboundIntegrationEventHandler.cs",
        "src/Modules/Full.NET.Modules.Tenancy/Features/ManageTenantEntitlements/TenantFeatureEntitlementPort.cs",
        // 订阅到期 Worker 按持久化订阅恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Tenancy/Features/SubscriptionBilling/TenantSubscriptionExpiryWorker.cs",
        "src/Modules/Full.NET.Modules.Tenancy/Features/TenancyHostExecutionScope.cs",
        "src/Modules/Full.NET.Modules.Tenancy/Features/TenantBranding/TenantBrandingMediaService.cs",
        "src/Modules/Full.NET.Modules.Tenancy/TenancyModule.cs",
        "src/Modules/Full.NET.Modules.Tenancy/TenantResolutionMiddleware.cs",
        // Webhook 后台批处理在独立作用域中固定 Host 上下文，结束后清除，避免沿用请求租户。
        "src/Modules/Full.NET.Modules.Webhooks/Delivery/WebhookDeliveryHostedProcessor.cs",
        // 工作流完成 Webhook 只从已校验信封恢复租户，结束后清除。
        "src/Modules/Full.NET.Modules.Webhooks/Features/DeliverWebhooks/WorkflowInstanceCompletedWebhookSink.cs",
        // 业务命令处理器按持久化实例恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/BusinessCommands/WorkflowBusinessCommandProcessor.cs",
        // 连接器处理器按持久化实例恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/Connectors/WorkflowConnectorProcessor.cs",
        // 活动工作处理器按持久化实例恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowActivityWorkProcessor.cs",
        // 异步屏障处理器按持久化实例恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowAsyncBarrierProcessor.cs",
        // 协作文件准备按持久化调用恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowCollaborationFilePreparationProcessor.cs",
        // 协作中继按持久化调用恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowCollaborationRelay.cs",
        // 工作流执行范围只安装已校验的持久化租户，结束后恢复。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowExecutionTenantScope.cs",
        // SLA 处理器按持久化实例恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowSlaProcessor.cs",
        // 子流程处理器按持久化实例恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowSubprocessProcessor.cs",
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowTodoTimeoutProcessor.cs",
        // 投票截止处理器按持久化实例恢复可信租户，结束时清除。
        "src/Modules/Full.NET.Modules.Workflow/Execution/WorkflowVoteDeadlineProcessor.cs",
        // 待办授权在独立作用域复核持久化办理人租户，结束后清除。
        "src/Modules/Full.NET.Modules.Workflow/Features/ManageMyTodos/WorkflowTodoActorAuthorization.cs",
    ];

    [TestMethod]
    public void Production_code_does_not_depend_on_concrete_current_tenant_accessor()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var offenders = EnumerateProductionSources(root)
            .Where(item => item.Content.Contains(
                "CurrentTenantAccessor",
                StringComparison.Ordinal))
            .Select(item => item.Path)
            .Where(path => !ConcreteAccessorAllowlist.Contains(path, StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.HasCount(0, offenders, string.Join(Environment.NewLine, offenders));
    }

    [TestMethod]
    public void Tenant_context_write_capability_is_limited_to_reviewed_infrastructure_boundaries()
    {
        var root = ArchitectureRepositoryRoot.Find();
        var consumers = EnumerateProductionSources(root)
            .Where(item => item.Content.Contains(
                "ICurrentTenantContextWriter",
                StringComparison.Ordinal))
            .Select(item => item.Path)
            .Order(StringComparer.Ordinal)
            .ToArray();

        CollectionAssert.AreEqual(ContextWriterAllowlist, consumers, string.Join(Environment.NewLine, consumers));
    }

    private static IEnumerable<(string Path, string Content)> EnumerateProductionSources(
        string root)
    {
        var sourceRoot = Path.Combine(root, "src");
        return Directory
            .EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsGeneratedOutput(path))
            .Select(path => (
                Path: Path.GetRelativePath(root, path).Replace('\\', '/'),
                Content: File.ReadAllText(path)));
    }

    private static bool IsGeneratedOutput(string path)
    {
        var normalized = path.Replace('\\', '/');
        return normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
               || normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase);
    }
}
