using Full.NET.Data.Abstractions;

namespace Full.NET.Modules.Workflow.Persistence;

/// <summary>Workflow 模块参数化 SQL 语句集；跨 Host/Tenant 查询必须显式携带 TenantScopeKey。</summary>
internal static class WorkflowSql
{
    public static readonly SqlStatement InsertDomainAudit = new(
        "workflow.domain_audit.insert",
        """
        INSERT INTO fn_workflow_domain_audit
            (Id, TenantId, ScopeKey, InstanceId, OperationKey, ActorUserId,
             ResourceTypeKey, ResourceId, OutcomeKey, DetailJson, CreatedAtUtc, CorrelationJson)
        VALUES
            (@Id, @TenantId, @ScopeKey, @InstanceId, @OperationKey, @ActorUserId,
             @ResourceTypeKey, @ResourceId, @OutcomeKey, @DetailJson, @CreatedAtUtc, @CorrelationJson)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListDefinitions = new(
        "workflow.definition.list",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, DefinitionKey, DraftId,
               LatestPublishedVersionId, BusinessTitleTemplate, StatusKey, CreatedById, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_workflow_definition
        WHERE TenantScopeKey = @TenantScopeKey
        ORDER BY DefinitionKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindDefinitionById = new(
        "workflow.definition.find_by_id",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, DefinitionKey, DraftId,
               LatestPublishedVersionId, BusinessTitleTemplate, StatusKey, CreatedById, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_workflow_definition
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListDefinitionDrafts = new(
        "workflow.definition_draft.list",
        """
        SELECT draft.Id, draft.DefinitionId, draft.DraftJson, draft.DraftRevision,
               draft.ContentHash, draft.UpdatedById, draft.UpdatedAtUtc
        FROM fn_workflow_definition_draft AS draft
        INNER JOIN fn_workflow_definition AS definition ON definition.Id = draft.DefinitionId
        WHERE definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertDefinition = new(
        "workflow.definition.insert",
        """
        INSERT INTO fn_workflow_definition
            (Id, TenantId, ScopeKey, TenantScopeKey, DefinitionKey, DraftId,
             LatestPublishedVersionId, BusinessTitleTemplate, StatusKey, CreatedById, CreatedAtUtc, UpdatedAtUtc, Version)
        VALUES
            (@Id, @TenantId, @ScopeKey, @TenantScopeKey, @DefinitionKey, @DraftId,
             NULL, @BusinessTitleTemplate, 'active', @CreatedById, @CreatedAtUtc, NULL, 1)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertDefinitionDraft = new(
        "workflow.definition_draft.insert",
        """
        INSERT INTO fn_workflow_definition_draft
            (Id, DefinitionId, DraftJson, DraftRevision, ContentHash, UpdatedById, UpdatedAtUtc)
        VALUES
            (@Id, @DefinitionId, @DraftJson, 1, @ContentHash, @UpdatedById, @UpdatedAtUtc)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement UpdateDefinitionDraft = new(
        "workflow.definition_draft.update",
        """
        UPDATE fn_workflow_definition_draft
        SET DraftJson = @DraftJson,
            DraftRevision = DraftRevision + 1,
            ContentHash = @ContentHash,
            UpdatedById = @UpdatedById,
            UpdatedAtUtc = @UpdatedAtUtc
        WHERE DefinitionId = @DefinitionId
          AND DraftRevision = @ExpectedRevision
          AND EXISTS (
              SELECT 1 FROM fn_workflow_definition AS definition
              WHERE definition.Id = fn_workflow_definition_draft.DefinitionId
                AND definition.TenantScopeKey = @TenantScopeKey)
        """,
        SqlDataScope.Global);

    /// <summary>更新定义级业务标题模板草稿元数据。</summary>
    public static readonly SqlStatement UpdateDefinitionBusinessTitleTemplate = new(
        "workflow.definition.update_business_title_template",
        """
        UPDATE fn_workflow_definition
        SET BusinessTitleTemplate = @BusinessTitleTemplate,
            UpdatedAtUtc = @UpdatedAtUtc
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>更新定义启停或归档状态。</summary>
    public static readonly SqlStatement UpdateDefinitionStatus = new(
        "workflow.definition.update_status",
        """
        UPDATE fn_workflow_definition
        SET StatusKey = @StatusKey,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND Version = @ExpectedVersion
        """,
        SqlDataScope.Global);

    /// <summary>仅由已锁定定义且完成全部版本引用检查的删除事务调用，外键继续裁决并发引用。</summary>
    public static readonly SqlStatement DeleteDefinitionVersion = new(
        "workflow.definition_version.delete",
        """
        DELETE version
        FROM fn_workflow_definition_version AS version
        INNER JOIN fn_workflow_definition AS definition
            ON definition.Id = version.DefinitionId
        WHERE version.Id = @Id
          AND definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>先占用草稿修订号，串行化同一草稿的并发发布。</summary>
    public static readonly SqlStatement ClaimDefinitionDraftForPublish = new(
        "workflow.definition_draft.claim_publish",
        """
        UPDATE fn_workflow_definition_draft
        SET DraftRevision = DraftRevision + 1,
            UpdatedById = @UpdatedById,
            UpdatedAtUtc = @UpdatedAtUtc
        WHERE DefinitionId = @DefinitionId
          AND DraftRevision = @ExpectedRevision
          AND EXISTS (
              SELECT 1 FROM fn_workflow_definition AS definition
              WHERE definition.Id = fn_workflow_definition_draft.DefinitionId
                AND definition.TenantScopeKey = @TenantScopeKey)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindNextDefinitionVersionNumber = new(
        "workflow.definition_version.find_next_number",
        """
        SELECT COALESCE(MAX(version.VersionNumber), 0) + 1
        FROM fn_workflow_definition_version AS version
        INNER JOIN fn_workflow_definition AS definition ON definition.Id = version.DefinitionId
        WHERE version.DefinitionId = @DefinitionId
          AND definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertDefinitionVersion = new(
        "workflow.definition_version.insert",
        """
        INSERT INTO fn_workflow_definition_version
            (Id, DefinitionId, FormVersionId, VersionNumber, SchemaVersion,
             CanonicalJson, ContentHash, BusinessTitleTemplate, PublishedById, PublishedAtUtc)
        VALUES
            (@Id, @DefinitionId, @FormVersionId, @VersionNumber, @SchemaVersion,
             @CanonicalJson, @ContentHash, @BusinessTitleTemplate, @PublishedById, @PublishedAtUtc)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement SetLatestDefinitionVersion = new(
        "workflow.definition.set_latest_version",
        """
        UPDATE fn_workflow_definition
        SET LatestPublishedVersionId = @VersionId,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListDefinitionVersions = new(
        "workflow.definition_version.list",
        """
        SELECT version.Id, version.DefinitionId, version.FormVersionId, version.VersionNumber,
               version.SchemaVersion, version.CanonicalJson, version.ContentHash,
               version.BusinessTitleTemplate, version.PublishedById, version.PublishedAtUtc
        FROM fn_workflow_definition_version AS version
        INNER JOIN fn_workflow_definition AS definition ON definition.Id = version.DefinitionId
        WHERE version.DefinitionId = @DefinitionId
          AND definition.TenantScopeKey = @TenantScopeKey
        ORDER BY version.VersionNumber DESC
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListFormDefinitions = new(
        "workflow.form_definition.list",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, FormKey, DraftSchemaJson,
               DraftRevision, LatestPublishedVersionId, StatusKey, Version, CreatedById, CreatedAtUtc,
               UpdatedAtUtc
        FROM fn_workflow_form_definition
        WHERE TenantScopeKey = @TenantScopeKey
        ORDER BY FormKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindFormDefinitionById = new(
        "workflow.form_definition.find_by_id",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, FormKey, DraftSchemaJson,
               DraftRevision, LatestPublishedVersionId, StatusKey, Version, CreatedById, CreatedAtUtc,
               UpdatedAtUtc
        FROM fn_workflow_form_definition
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertFormDefinition = new(
        "workflow.form_definition.insert",
        """
        INSERT INTO fn_workflow_form_definition
            (Id, TenantId, ScopeKey, TenantScopeKey, FormKey, DraftSchemaJson,
             DraftRevision, LatestPublishedVersionId, StatusKey, Version, CreatedById, CreatedAtUtc, UpdatedAtUtc)
        VALUES
            (@Id, @TenantId, @ScopeKey, @TenantScopeKey, @FormKey, @DraftSchemaJson,
             1, NULL, 'active', 1, @CreatedById, @CreatedAtUtc, NULL)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement UpdateFormDraft = new(
        "workflow.form_definition.update_draft",
        """
        UPDATE fn_workflow_form_definition
        SET DraftSchemaJson = @DraftSchemaJson,
            DraftRevision = DraftRevision + 1,
            UpdatedAtUtc = @UpdatedAtUtc
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND DraftRevision = @ExpectedRevision
          AND StatusKey <> 'archived'
        """,
        SqlDataScope.Global);

    /// <summary>更新表单启停或归档状态。</summary>
    public static readonly SqlStatement UpdateFormStatus = new(
        "workflow.form_definition.update_status",
        """
        UPDATE fn_workflow_form_definition
        SET StatusKey = @StatusKey,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND Version = @ExpectedVersion
        """,
        SqlDataScope.Global);

    /// <summary>列出表单下全部不可变版本。</summary>
    public static readonly SqlStatement ListFormVersions = new(
        "workflow.form_version.list",
        """
        SELECT version.Id, version.FormDefinitionId, version.VersionNumber,
               version.SchemaVersion, version.AdapterVersion,
               version.ComponentCatalogVersion, version.FormSchemaJson,
               version.WebRenderSchemaJson, version.ContentHash,
               version.PublishedById, version.PublishedAtUtc
        FROM fn_workflow_form_version AS version
        INNER JOIN fn_workflow_form_definition AS definition
            ON definition.Id = version.FormDefinitionId
        WHERE version.FormDefinitionId = @FormDefinitionId
          AND definition.TenantScopeKey = @TenantScopeKey
        ORDER BY version.VersionNumber DESC
        """,
        SqlDataScope.Global);

    /// <summary>统计仍引用指定表单版本的运行或暂停实例数量。</summary>
    public static readonly SqlStatement CountRunningInstancesByFormVersion = new(
        "workflow.instance.count_running_by_form_version",
        """
        SELECT COUNT(1)
        FROM fn_workflow_instance AS instance
        INNER JOIN fn_workflow_form_version AS version
            ON version.Id = instance.FormVersionId
        INNER JOIN fn_workflow_form_definition AS definition
            ON definition.Id = version.FormDefinitionId
        WHERE instance.FormVersionId = @FormVersionId
          AND definition.TenantScopeKey = @TenantScopeKey
          AND instance.StatusKey IN ('active', 'suspended')
        """,
        SqlDataScope.Global);

    /// <summary>删除未被运行实例引用的表单版本。</summary>
    public static readonly SqlStatement DeleteFormVersion = new(
        "workflow.form_version.delete",
        """
        DELETE version
        FROM fn_workflow_form_version AS version
        INNER JOIN fn_workflow_form_definition AS definition
            ON definition.Id = version.FormDefinitionId
        WHERE version.Id = @Id
          AND definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>回写表单最新已发布版本指针。</summary>
    public static readonly SqlStatement SetLatestFormVersion = new(
        "workflow.form_definition.set_latest_version",
        """
        UPDATE fn_workflow_form_definition
        SET LatestPublishedVersionId = @VersionId,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindNextFormVersionNumber = new(
        "workflow.form_version.find_next_number",
        """
        SELECT COALESCE(MAX(version.VersionNumber), 0) + 1
        FROM fn_workflow_form_version AS version
        INNER JOIN fn_workflow_form_definition AS definition
            ON definition.Id = version.FormDefinitionId
        WHERE version.FormDefinitionId = @FormDefinitionId
          AND definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertFormVersion = new(
        "workflow.form_version.insert",
        """
        INSERT INTO fn_workflow_form_version
            (Id, FormDefinitionId, VersionNumber, SchemaVersion, AdapterVersion,
             ComponentCatalogVersion, FormSchemaJson, WebRenderSchemaJson,
             ContentHash, PublishedById, PublishedAtUtc)
        VALUES
            (@Id, @FormDefinitionId, @VersionNumber, @SchemaVersion, @AdapterVersion,
             @ComponentCatalogVersion, @FormSchemaJson, @WebRenderSchemaJson,
             @ContentHash, @PublishedById, @PublishedAtUtc)
        """,
        SqlDataScope.Global);

    /// <summary>发布时推进草稿修订号，使同一 ExpectedRevision 只能成功一次。</summary>
    public static readonly SqlStatement PublishFormVersion = new(
        "workflow.form_definition.publish",
        """
        UPDATE fn_workflow_form_definition
        SET LatestPublishedVersionId = @VersionId,
            DraftRevision = DraftRevision + 1,
            UpdatedAtUtc = @UpdatedAtUtc,
            Version = Version + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND DraftRevision = @ExpectedRevision
          AND StatusKey = 'active'
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindDefinitionByKey = new(
        "workflow.definition.find_by_key",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, DefinitionKey, DraftId,
               LatestPublishedVersionId, BusinessTitleTemplate, StatusKey, CreatedById, CreatedAtUtc, UpdatedAtUtc, Version
        FROM fn_workflow_definition
        WHERE TenantScopeKey = @TenantScopeKey
          AND DefinitionKey = @DefinitionKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindDefinitionDraftByDefinition = new(
        "workflow.definition_draft.find_by_definition",
        """
        SELECT draft.Id, draft.DefinitionId, draft.DraftJson, draft.DraftRevision,
               draft.ContentHash, draft.UpdatedById, draft.UpdatedAtUtc
        FROM fn_workflow_definition_draft AS draft
        INNER JOIN fn_workflow_definition AS definition
            ON definition.Id = draft.DefinitionId
        WHERE draft.DefinitionId = @DefinitionId
          AND definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindDefinitionVersionById = new(
        "workflow.definition_version.find_by_id",
        """
        SELECT version.Id, version.DefinitionId, version.FormVersionId, version.VersionNumber,
               version.SchemaVersion, version.CanonicalJson, version.ContentHash,
               version.BusinessTitleTemplate, version.PublishedById, version.PublishedAtUtc
        FROM fn_workflow_definition_version AS version
        INNER JOIN fn_workflow_definition AS definition
            ON definition.Id = version.DefinitionId
        WHERE version.Id = @Id
          AND definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindFormDefinitionByKey = new(
        "workflow.form_definition.find_by_key",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, FormKey, DraftSchemaJson,
               DraftRevision, LatestPublishedVersionId, StatusKey, Version, CreatedById, CreatedAtUtc,
               UpdatedAtUtc
        FROM fn_workflow_form_definition
        WHERE TenantScopeKey = @TenantScopeKey
          AND FormKey = @FormKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindFormVersionById = new(
        "workflow.form_version.find_by_id",
        """
        SELECT version.Id, version.FormDefinitionId, version.VersionNumber,
               version.SchemaVersion, version.AdapterVersion,
               version.ComponentCatalogVersion, version.FormSchemaJson,
               version.WebRenderSchemaJson, version.ContentHash,
               version.PublishedById, version.PublishedAtUtc
        FROM fn_workflow_form_version AS version
        INNER JOIN fn_workflow_form_definition AS definition
            ON definition.Id = version.FormDefinitionId
        WHERE version.Id = @Id
          AND definition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindInstanceById = new(
        "workflow.instance.find_by_id",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, DefinitionVersionId,
               FormVersionId, BusinessType, BusinessId, BusinessTitle, StatusKey, Revision,
               StartedById, StartedAtUtc, CompletedAtUtc, CancelledById,
               CancelledAtUtc, CancellationReason, LeaseOwnerKey, LeaseExpiresAtUtc
        FROM fn_workflow_instance
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>
    /// 查找当前作用域内仍占用业务键的实例；暂停与运行同等占用，避免恢复时撞唯一约束。
    /// </summary>
    public static readonly SqlStatement FindActiveInstanceByBusinessKey = new(
        "workflow.instance.find_active_by_business_key",
        """
        SELECT Id, TenantId, ScopeKey, TenantScopeKey, DefinitionVersionId,
               FormVersionId, BusinessType, BusinessId, BusinessTitle, StatusKey, Revision,
               StartedById, StartedAtUtc, CompletedAtUtc, CancelledById,
               CancelledAtUtc, CancellationReason, LeaseOwnerKey, LeaseExpiresAtUtc
        FROM fn_workflow_instance
        WHERE TenantScopeKey = @TenantScopeKey
          AND BusinessType = @BusinessType
          AND BusinessId = @BusinessId
          AND StatusKey IN ('active', 'suspended')
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindRuntimeAsset = new(
        "workflow.runtime_asset.find",
        """
        SELECT version.Id AS DefinitionVersionId, version.FormVersionId,
               version.CanonicalJson, formVersion.FormSchemaJson, version.BusinessTitleTemplate,
               definition.StatusKey AS DefinitionStatusKey
        FROM fn_workflow_definition_version AS version
        INNER JOIN fn_workflow_definition AS definition
            ON definition.Id = version.DefinitionId
        INNER JOIN fn_workflow_form_version AS formVersion
            ON formVersion.Id = version.FormVersionId
        INNER JOIN fn_workflow_form_definition AS formDefinition
            ON formDefinition.Id = formVersion.FormDefinitionId
        WHERE version.Id = @DefinitionVersionId
          AND definition.TenantScopeKey = @TenantScopeKey
          AND formDefinition.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertInstance = new(
        "workflow.instance.insert",
        """
        INSERT INTO fn_workflow_instance
            (Id, TenantId, ScopeKey, TenantScopeKey, DefinitionVersionId, FormVersionId,
             BusinessType, BusinessId, BusinessTitle, StatusKey, Revision, StartedById, StartedAtUtc,
             CompletedAtUtc, CancelledById, CancelledAtUtc, CancellationReason,
             LeaseOwnerKey, LeaseExpiresAtUtc)
        VALUES
            (@Id, @TenantId, @ScopeKey, @TenantScopeKey, @DefinitionVersionId, @FormVersionId,
             @BusinessType, @BusinessId, @BusinessTitle, 'active', 1, @StartedById, @StartedAtUtc,
             NULL, NULL, NULL, NULL, NULL, NULL)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertStep = new(
        "workflow.step.insert",
        """
        INSERT INTO fn_workflow_step
            (Id, InstanceId, ExecutionEpochId, NodeKey, NodeTypeKey, StatusKey, AssignedUserId,
             DueAtUtc, AttemptCount, Revision, ExecutionSequence, StartedAtUtc, CompletedAtUtc)
        VALUES
            (@Id, @InstanceId, @ExecutionEpochId, @NodeKey, 'human.approval', 'active', @AssignedUserId,
             NULL, 0, 1, @ExecutionSequence, @StartedAtUtc, NULL)
        """,
        SqlDataScope.Global);

    /// <summary>写入携带单人或多人审批门槛快照的人工步骤。</summary>
    public static readonly SqlStatement InsertApprovalStep = new(
        "workflow.approval_step.insert",
        """
        INSERT INTO fn_workflow_step
            (Id, InstanceId, ExecutionEpochId, NodeKey, NodeTypeKey, StatusKey, AssignedUserId,
             DueAtUtc, AttemptCount, Revision, ExecutionSequence,
             ApprovalModeKey, RequiredApprovalCount, ApprovalSlotCount,
             StartedAtUtc, CompletedAtUtc, AssigneeSnapshotJson, AssigneeSnapshotHash)
        VALUES
            (@Id, @InstanceId, @ExecutionEpochId, @NodeKey, 'human.approval', 'active', @AssignedUserId,
             NULL, 0, 1, @ExecutionSequence,
             @ApprovalModeKey, @RequiredApprovalCount, @ApprovalSlotCount,
             @StartedAtUtc, NULL, @AssigneeSnapshotJson, @AssigneeSnapshotHash)
        """,
        SqlDataScope.Global);

    /// <summary>写入已经同步完成的抄送步骤；抄送不产生待办，也不占用处理人。</summary>
    public static readonly SqlStatement InsertCompletedCcStep = new(
        "workflow.step.insert_completed_cc",
        """
        INSERT INTO fn_workflow_step
            (Id, InstanceId, ExecutionEpochId, NodeKey, NodeTypeKey, StatusKey, AssignedUserId,
             DueAtUtc, AttemptCount, Revision, ExecutionSequence, StartedAtUtc, CompletedAtUtc, AssigneeSnapshotJson, AssigneeSnapshotHash, ParallelJoinId, ParallelBranchKey)
        SELECT @Id, instance.Id, @ExecutionEpochId, @NodeKey, 'notify.cc', 'completed', NULL,
             NULL, 0, 1, @ExecutionSequence, @StartedAtUtc, @CompletedAtUtc, @AssigneeSnapshotJson, @AssigneeSnapshotHash, @ParallelJoinId, @ParallelBranchKey
        FROM fn_workflow_instance AS instance
        WHERE instance.Id=@InstanceId AND instance.TenantScopeKey=@TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>写入已经同步完成的排他网关步骤；网关只记录路由决策，不产生待办。</summary>
    public static readonly SqlStatement InsertCompletedGatewayStep = new(
        "workflow.step.insert_completed_gateway",
        """
        INSERT INTO fn_workflow_step
            (Id, InstanceId, ExecutionEpochId, NodeKey, NodeTypeKey, StatusKey, AssignedUserId,
             DueAtUtc, AttemptCount, Revision, ExecutionSequence, StartedAtUtc, CompletedAtUtc, ParallelJoinId, ParallelBranchKey)
        VALUES
            (@Id, @InstanceId, @ExecutionEpochId, @NodeKey, 'gateway.exclusive', 'completed', NULL,
             NULL, 0, 1, @ExecutionSequence, @StartedAtUtc, @CompletedAtUtc, @ParallelJoinId, @ParallelBranchKey)
        """,
        SqlDataScope.Global);

    /// <summary>空活动保留独立激活步骤，不产生表单或外部副作用。</summary>
    public static readonly SqlStatement InsertCompletedEmptyStep = new("workflow.step.insert_completed_empty", """
        INSERT INTO fn_workflow_step
            (Id, InstanceId, ExecutionEpochId, NodeKey, NodeTypeKey, StatusKey, AssignedUserId,
             DueAtUtc, AttemptCount, Revision, ExecutionSequence, StartedAtUtc, CompletedAtUtc, ParallelJoinId, ParallelBranchKey)
        VALUES (@Id, @InstanceId, @ExecutionEpochId, @NodeKey, 'control.empty', 'completed', NULL,
            NULL, 0, 1, @ExecutionSequence, @StartedAtUtc, @CompletedAtUtc, @ParallelJoinId, @ParallelBranchKey)
        """, SqlDataScope.Global);

    /// <summary>读取同一实例已经产生的抄送人，用于满足既有实例级唯一约束。</summary>
    public static readonly SqlStatement ListCcRecipientIdsByInstance = new(
        "workflow.cc.list_recipient_ids_by_instance",
        """
        SELECT cc.RecipientUserId
        FROM fn_workflow_cc AS cc
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = cc.InstanceId
        WHERE cc.InstanceId = @InstanceId
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>写入单个实例级抄送知识记录。</summary>
    public static readonly SqlStatement InsertCc = new(
        "workflow.cc.insert",
        """
        INSERT INTO fn_workflow_cc
            (Id, InstanceId, StepId, RecipientUserId, CreatedAtUtc, ReadAtUtc)
        VALUES
            (@Id, @InstanceId, @StepId, @RecipientUserId, @CreatedAtUtc, NULL)
        """,
        SqlDataScope.Global);

    /// <summary>按时间倒序读取 SQL Server 上当前用户的有界抄送记录。</summary>
    public static readonly SqlStatement ListMyCcSqlServer = new(
        "workflow.cc.list_mine.sqlserver",
        """
        SELECT cc.Id, cc.InstanceId, cc.StepId, step.NodeKey,
               cc.RecipientUserId, instance.BusinessType, instance.BusinessId,
               instance.BusinessTitle, cc.CreatedAtUtc, cc.ReadAtUtc
        FROM fn_workflow_cc AS cc
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = cc.InstanceId
        LEFT JOIN fn_workflow_step AS step ON step.Id = cc.StepId
        WHERE instance.TenantScopeKey = @TenantScopeKey
          AND cc.RecipientUserId = @RecipientUserId
          AND (@FilterInstance = 0 OR cc.InstanceId = @InstanceId)
        ORDER BY cc.CreatedAtUtc DESC, cc.Id DESC
        OFFSET @Offset ROWS FETCH NEXT @Take ROWS ONLY
        """,
        SqlDataScope.Global);

    /// <summary>按时间倒序读取 MySQL 上当前用户的有界抄送记录。</summary>
    public static readonly SqlStatement ListMyCcMySql = new(
        "workflow.cc.list_mine.mysql",
        """
        SELECT cc.Id, cc.InstanceId, cc.StepId, step.NodeKey,
               cc.RecipientUserId, instance.BusinessType, instance.BusinessId,
               instance.BusinessTitle, cc.CreatedAtUtc, cc.ReadAtUtc
        FROM fn_workflow_cc AS cc
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = cc.InstanceId
        LEFT JOIN fn_workflow_step AS step ON step.Id = cc.StepId
        WHERE instance.TenantScopeKey = @TenantScopeKey
          AND cc.RecipientUserId = @RecipientUserId
          AND (@FilterInstance = 0 OR cc.InstanceId = @InstanceId)
        ORDER BY cc.CreatedAtUtc DESC, cc.Id DESC
        LIMIT @Take OFFSET @Offset
        """,
        SqlDataScope.Global);

    /// <summary>在可信租户和当前用户边界内读取单条抄送记录。</summary>
    public static readonly SqlStatement FindOwnCcById = new(
        "workflow.cc.find_own_by_id",
        """
        SELECT cc.Id, cc.InstanceId, cc.StepId, step.NodeKey,
               cc.RecipientUserId, instance.BusinessType, instance.BusinessId,
               instance.BusinessTitle, cc.CreatedAtUtc, cc.ReadAtUtc
        FROM fn_workflow_cc AS cc
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = cc.InstanceId
        LEFT JOIN fn_workflow_step AS step ON step.Id = cc.StepId
        WHERE cc.Id = @Id
          AND cc.RecipientUserId = @RecipientUserId
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>读取首次知会的接收人快照，排除其他实例、办理节点和已回退的步骤。</summary>
    public static readonly SqlStatement FindOwnCcSnapshot = new("workflow.cc.find_own_snapshot", """
        SELECT step.AssigneeSnapshotJson, step.AssigneeSnapshotHash
        FROM fn_workflow_cc AS cc
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = cc.InstanceId
        INNER JOIN fn_workflow_step AS step ON step.Id = cc.StepId AND step.InstanceId = cc.InstanceId
        WHERE cc.Id = @Id AND cc.RecipientUserId = @RecipientUserId AND cc.InstanceId = @InstanceId
          AND instance.TenantScopeKey = @TenantScopeKey AND step.NodeTypeKey = 'notify.cc'
          AND step.StatusKey = 'completed' AND step.AssigneeSnapshotJson IS NOT NULL AND step.AssigneeSnapshotHash IS NOT NULL
        """, SqlDataScope.Global);

    /// <summary>仅为当前用户尚未阅读的租户内抄送记录写入首次已读时间。</summary>
    public static readonly SqlStatement MarkOwnCcRead = new(
        "workflow.cc.mark_own_read",
        """
        UPDATE fn_workflow_cc
        SET ReadAtUtc = @ReadAtUtc
        WHERE Id = @Id
          AND RecipientUserId = @RecipientUserId
          AND ReadAtUtc IS NULL
          AND EXISTS (
              SELECT 1
              FROM fn_workflow_instance AS instance
              WHERE instance.Id = fn_workflow_cc.InstanceId
                AND instance.TenantScopeKey = @TenantScopeKey)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertTodo = new(
        "workflow.todo.insert",
        """
        INSERT INTO fn_workflow_todo
            (Id, InstanceId, StepId, AssigneeUserId, StatusKey, Revision,
             ArrivedAtUtc, CompletedAtUtc, ResultActionKey, DueAtUtc,
             NextReminderAtUtc, EscalateAtUtc, MaxReminderCount, ReminderIntervalMinutes, ReminderCount,
             EscalationRecipientUserId, EscalatedAtUtc, NextTimeoutSignalAtUtc)
        VALUES
            (@Id, @InstanceId, @StepId, @AssigneeUserId, 'active', 1,
             @ArrivedAtUtc, NULL, NULL, @DueAtUtc, @NextReminderAtUtc,
             @EscalateAtUtc, @MaxReminderCount, @ReminderIntervalMinutes, 0, @EscalationRecipientUserId,
             NULL, @NextTimeoutSignalAtUtc)
        """,
        SqlDataScope.Global);

    /// <summary>写入节点激活时固化的一人一票审批席位。</summary>
    public static readonly SqlStatement InsertApprovalSlot = new(
        "workflow.approval_slot.insert",
        """
        INSERT INTO fn_workflow_approval_slot
            (Id, InstanceId, StepId, TodoId, AssigneeUserId, DecisionKey,
             Revision, CreatedAtUtc, DecidedAtUtc)
        VALUES
            (@Id, @InstanceId, @StepId, @TodoId, @AssigneeUserId, NULL,
             1, @CreatedAtUtc, NULL)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertFormSubmission = new(
        "workflow.form_submission.insert",
        """
        INSERT INTO fn_workflow_form_submission
            (Id, InstanceId, FormVersionId, SubmissionJson, DataClassificationSummary,
             Revision, UpdatedById, UpdatedAtUtc)
        VALUES
            (@Id, @InstanceId, @FormVersionId, @SubmissionJson, 'none',
             1, @UpdatedById, @UpdatedAtUtc)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindFormSubmissionByInstance = new(
        "workflow.form_submission.find_by_instance",
        """
        SELECT submission.Id, submission.InstanceId, submission.FormVersionId,
               submission.SubmissionJson, submission.DataClassificationSummary,
               submission.Revision, submission.UpdatedById, submission.UpdatedAtUtc
        FROM fn_workflow_form_submission AS submission
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = submission.InstanceId
        WHERE submission.InstanceId = @InstanceId
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement UpdateFormSubmissionWithRevision = new(
        "workflow.form_submission.update_with_revision",
        """
        UPDATE fn_workflow_form_submission
        SET SubmissionJson = @SubmissionJson,
            Revision = Revision + 1,
            UpdatedById = @UpdatedById,
            UpdatedAtUtc = @UpdatedAtUtc
        WHERE InstanceId = @InstanceId
          AND FormVersionId = @FormVersionId
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertActionRecord = new(
        "workflow.action_record.insert",
        """
        INSERT INTO fn_workflow_action_record
            (Id, InstanceId, StepId, TodoId, ActionKey, ActorUserId,
             InstanceRevision, IdempotencyKey, CommentSummary, CreatedAtUtc)
        VALUES
            (@Id, @InstanceId, @StepId, @TodoId, @ActionKey, @ActorUserId,
             @InstanceRevision, @IdempotencyKey, @CommentSummary, @CreatedAtUtc)
        """,
        SqlDataScope.Global);

    /// <summary>写入多人审批动作及其确定性响应快照，避免后续票数变化污染幂等回放。</summary>
    public static readonly SqlStatement InsertApprovalActionRecord = new(
        "workflow.approval_action_record.insert",
        """
        INSERT INTO fn_workflow_action_record
            (Id, InstanceId, StepId, TodoId, ActionKey, ActorUserId,
             InstanceRevision, IdempotencyKey, CommentSummary, CreatedAtUtc,
             ResultStatusKey, ResultTodoId)
        VALUES
            (@Id, @InstanceId, @StepId, @TodoId, @ActionKey, @ActorUserId,
             @InstanceRevision, @IdempotencyKey, @CommentSummary, @CreatedAtUtc,
             @ResultStatusKey, @ResultTodoId)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement InsertExecutionLog = new(
        "workflow.execution_log.insert",
        """
        INSERT INTO fn_workflow_execution_log
            (Id, InstanceId, StepId, TransitionKey, FromStatusKey, ToStatusKey,
             IdempotencyKey, Summary, CreatedAtUtc, CorrelationJson)
        VALUES
            (@Id, @InstanceId, @StepId, @TransitionKey, @FromStatusKey, @ToStatusKey,
             @IdempotencyKey, @Summary, @CreatedAtUtc, @CorrelationJson)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindActionReceipt = new(
        "workflow.action_record.find_receipt",
        """
        SELECT action.ActionKey, action.ActorUserId, action.InstanceRevision,
               action.IdempotencyKey, log.Summary AS RequestHash,
               COALESCE(action.ResultTodoId, result_todo.Id) AS ResultTodoId,
               action.ResultStatusKey, action.TodoId
        FROM fn_workflow_action_record AS action
        LEFT JOIN fn_workflow_execution_log AS log
         ON log.InstanceId = action.InstanceId
         AND log.IdempotencyKey = action.IdempotencyKey
         AND log.TransitionKey <> 'step.reactivated'
        LEFT JOIN fn_workflow_execution_log AS result_log
          ON result_log.InstanceId = action.InstanceId
         AND result_log.IdempotencyKey = action.IdempotencyKey
         AND result_log.TransitionKey = 'step.reactivated'
        LEFT JOIN fn_workflow_todo AS result_todo
          ON result_todo.StepId = result_log.StepId
        WHERE action.InstanceId = @InstanceId
          AND action.IdempotencyKey = @IdempotencyKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListExecutionLogsSqlServer = new(
        "workflow.execution_log.list.sqlserver",
        """
        SELECT TOP (@Take) log.Id, log.InstanceId, log.StepId, log.TransitionKey,
               log.FromStatusKey, log.ToStatusKey, log.IdempotencyKey,
               log.Summary, log.CreatedAtUtc
        FROM fn_workflow_execution_log AS log
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = log.InstanceId
        WHERE log.InstanceId = @InstanceId
          AND instance.TenantScopeKey = @TenantScopeKey
        ORDER BY log.CreatedAtUtc, log.Id
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement ListExecutionLogsMySql = new(
        "workflow.execution_log.list.mysql",
        """
        SELECT log.Id, log.InstanceId, log.StepId, log.TransitionKey,
               log.FromStatusKey, log.ToStatusKey, log.IdempotencyKey,
               log.Summary, log.CreatedAtUtc
        FROM fn_workflow_execution_log AS log
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = log.InstanceId
        WHERE log.InstanceId = @InstanceId
          AND instance.TenantScopeKey = @TenantScopeKey
        ORDER BY log.CreatedAtUtc, log.Id
        LIMIT @Take
        """,
        SqlDataScope.Global);

    /// <summary>列出当前用户在运行中实例上的活动待办；暂停实例不得出现在我的待办。</summary>
    public static readonly SqlStatement ListMineSqlServer = new(
        "workflow.todo.list_mine.sqlserver",
        """
        SELECT TOP (@Take) todo.Id, todo.InstanceId, todo.StepId, todo.AssigneeUserId,
               todo.StatusKey, todo.ArrivedAtUtc, todo.CompletedAtUtc,
               todo.ResultActionKey, todo.Revision
        FROM fn_workflow_todo AS todo
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
        WHERE instance.TenantScopeKey = @TenantScopeKey
          AND todo.AssigneeUserId = @AssigneeUserId
          AND todo.StatusKey = 'active'
          AND instance.StatusKey = 'active'
        ORDER BY todo.ArrivedAtUtc DESC, todo.Id DESC
        """,
        SqlDataScope.Global);

    /// <summary>列出当前用户在运行中实例上的活动待办；暂停实例不得出现在我的待办。</summary>
    public static readonly SqlStatement ListMineMySql = new(
        "workflow.todo.list_mine.mysql",
        """
        SELECT todo.Id, todo.InstanceId, todo.StepId, todo.AssigneeUserId,
               todo.StatusKey, todo.ArrivedAtUtc, todo.CompletedAtUtc,
               todo.ResultActionKey, todo.Revision
        FROM fn_workflow_todo AS todo
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
        WHERE instance.TenantScopeKey = @TenantScopeKey
          AND todo.AssigneeUserId = @AssigneeUserId
          AND todo.StatusKey = 'active'
          AND instance.StatusKey = 'active'
        ORDER BY todo.ArrivedAtUtc DESC, todo.Id DESC
        LIMIT @Take
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindTodoById = new(
        "workflow.todo.find_by_id",
        """
        SELECT todo.Id, todo.InstanceId, todo.StepId, todo.AssigneeUserId,
               todo.StatusKey, todo.ArrivedAtUtc, todo.CompletedAtUtc,
               todo.ResultActionKey, todo.Revision, step.NodeKey, step.Revision AS StepRevision,
               step.ApprovalModeKey, step.RequiredApprovalCount, step.ApprovalSlotCount,
               step.ParallelJoinId, step.ParallelBranchKey, parallelJoin.JoinNodeKey AS ParallelJoinNodeKey, step.NodeTypeKey
        FROM fn_workflow_todo AS todo
        INNER JOIN fn_workflow_instance AS instance
            ON instance.Id = todo.InstanceId
        INNER JOIN fn_workflow_step AS step
            ON step.Id = todo.StepId
        LEFT JOIN fn_workflow_parallel_join AS parallelJoin
            ON parallelJoin.Id = step.ParallelJoinId
        WHERE todo.Id = @Id
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>在可信实例内读取当前待办尚未决定的审批席位。</summary>
    public static readonly SqlStatement FindApprovalSlotByTodo = new(
        "workflow.approval_slot.find_by_todo",
        """
        SELECT slot.Id, slot.Revision
        FROM fn_workflow_approval_slot AS slot
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = slot.InstanceId
        WHERE slot.TodoId = @TodoId
          AND slot.AssigneeUserId = @AssigneeUserId
          AND slot.DecisionKey IS NULL
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>在可信实例内读取待改派 Todo 对应的审批席位；旧单人步骤没有席位并返回空。</summary>
    public static readonly SqlStatement FindApprovalSlotForReassignment = new(
        "workflow.approval_slot.find_for_reassignment",
        """
        SELECT slot.Id, slot.Revision
        FROM fn_workflow_approval_slot AS slot
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = slot.InstanceId
        WHERE slot.TodoId = @TodoId
          AND slot.DecisionKey IS NULL
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>在可信实例内检查目标用户是否已经持有同一步骤的审批席位。</summary>
    public static readonly SqlStatement FindApprovalSlotByStepAssignee = new(
        "workflow.approval_slot.find_by_step_assignee",
        """
        SELECT slot.Id, slot.Revision
        FROM fn_workflow_approval_slot AS slot
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = slot.InstanceId
        WHERE slot.StepId = @StepId
          AND slot.AssigneeUserId = @AssigneeUserId
          AND slot.Id <> @ExcludedSlotId
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>按步骤聚合已持久化票数，作为收敛判断的唯一权威。</summary>
    public static readonly SqlStatement FindApprovalTallyByStepSqlServer = new(
        "workflow.approval_slot.find_tally_by_step.sqlserver",
        """
        SELECT
            CAST(SUM(CASE WHEN DecisionKey = 'approve' THEN 1 ELSE 0 END) AS BIGINT) AS ApprovedCount,
            CAST(SUM(CASE WHEN DecisionKey = 'reject' THEN 1 ELSE 0 END) AS BIGINT) AS RejectedCount,
            CAST(SUM(CASE WHEN DecisionKey IS NULL THEN 1 ELSE 0 END) AS BIGINT) AS PendingCount
        FROM fn_workflow_approval_slot
        WHERE StepId = @StepId
        """,
        SqlDataScope.Global);

    /// <summary>MySQL SUM 默认返回 DECIMAL；显式 CAST 为 SIGNED 以匹配 Dapper int 投影。</summary>
    public static readonly SqlStatement FindApprovalTallyByStepMySql = new(
        "workflow.approval_slot.find_tally_by_step.mysql",
        """
        SELECT
            CAST(SUM(CASE WHEN DecisionKey = 'approve' THEN 1 ELSE 0 END) AS SIGNED) AS ApprovedCount,
            CAST(SUM(CASE WHEN DecisionKey = 'reject' THEN 1 ELSE 0 END) AS SIGNED) AS RejectedCount,
            CAST(SUM(CASE WHEN DecisionKey IS NULL THEN 1 ELSE 0 END) AS SIGNED) AS PendingCount
        FROM fn_workflow_approval_slot
        WHERE StepId = @StepId
        """,
        SqlDataScope.Global);

    /// <summary>在实例级 CAS 成功后分配下一步骤执行序号；同一事务内不存在并发写入者。</summary>
    public static readonly SqlStatement FindNextStepExecutionSequence = new(
        "workflow.step.find_next_execution_sequence",
        """
        SELECT COALESCE(MAX(ExecutionSequence), 0) + 1
        FROM fn_workflow_step
        WHERE InstanceId = @InstanceId
        """,
        SqlDataScope.Global);

    /// <summary>按最近完成顺序列出当前有效链上的可退回人工审批步骤。</summary>
    public static readonly SqlStatement ListTodoReturnTargetsSqlServer = new(
        "workflow.todo_return_target.list.sqlserver",
        """
        SELECT step.Id AS StepId, step.NodeKey, step.AssignedUserId AS AssigneeUserId,
               step.ExecutionSequence,
               step.StartedAtUtc, step.CompletedAtUtc
        FROM fn_workflow_step AS step
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = step.InstanceId
        WHERE step.InstanceId = @InstanceId
          AND step.Id IN @AncestorStepIds
          AND step.NodeTypeKey IN ('human.approval', 'human.group_approval', 'human.task')
          AND step.StatusKey = 'completed'
          AND step.ExecutionSequence IS NOT NULL
          AND step.CompletedAtUtc IS NOT NULL
          AND instance.StatusKey = 'active'
          AND instance.TenantScopeKey = @TenantScopeKey
        ORDER BY step.ExecutionSequence DESC, step.Id DESC
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.Global);

    /// <summary>按最近完成顺序列出当前有效链上的可退回人工审批步骤。</summary>
    public static readonly SqlStatement ListTodoReturnTargetsMySql = new(
        "workflow.todo_return_target.list.mysql",
        """
        SELECT step.Id AS StepId, step.NodeKey, step.AssignedUserId AS AssigneeUserId,
               step.ExecutionSequence,
               step.StartedAtUtc, step.CompletedAtUtc
        FROM fn_workflow_step AS step
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = step.InstanceId
        WHERE step.InstanceId = @InstanceId
          AND step.Id IN @AncestorStepIds
          AND step.NodeTypeKey IN ('human.approval', 'human.group_approval', 'human.task')
          AND step.StatusKey = 'completed'
          AND step.ExecutionSequence IS NOT NULL
          AND step.CompletedAtUtc IS NOT NULL
          AND instance.StatusKey = 'active'
          AND instance.TenantScopeKey = @TenantScopeKey
        ORDER BY step.ExecutionSequence DESC, step.Id DESC
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.Global);

    /// <summary>提交退回时在可信实例内重新锁定一个有效人工审批目标。</summary>
    public static readonly SqlStatement FindTodoReturnTarget = new(
        "workflow.todo_return_target.find",
        """
        SELECT step.Id AS StepId, step.NodeKey, step.AssignedUserId AS AssigneeUserId,
               step.ExecutionSequence,
               step.StartedAtUtc, step.CompletedAtUtc
        FROM fn_workflow_step AS step
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = step.InstanceId
        WHERE step.Id = @TargetStepId
          AND step.InstanceId = @InstanceId
          AND step.Id IN @AncestorStepIds
          AND step.NodeTypeKey IN ('human.approval', 'human.group_approval', 'human.task')
          AND step.StatusKey = 'completed'
          AND step.ExecutionSequence IS NOT NULL
          AND step.CompletedAtUtc IS NOT NULL
          AND instance.StatusKey = 'active'
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement FindActiveTodoByInstance = new(
        "workflow.todo.find_active_by_instance",
        """
        SELECT todo.Id, todo.InstanceId, todo.StepId, todo.AssigneeUserId,
               todo.StatusKey, todo.ArrivedAtUtc, todo.CompletedAtUtc,
               todo.ResultActionKey, todo.Revision
        FROM fn_workflow_todo AS todo
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
        WHERE todo.InstanceId = @InstanceId
          AND todo.StatusKey = 'active'
          AND instance.TenantScopeKey = @TenantScopeKey
          AND NOT EXISTS (
              SELECT 1 FROM fn_workflow_todo AS earlier
              WHERE earlier.InstanceId = todo.InstanceId
                AND earlier.StatusKey = 'active'
                AND earlier.Id < todo.Id)
        """,
        SqlDataScope.Global);

    /// <summary>读取实例当前活动多人审批步骤的权威票数进度。</summary>
    public static readonly SqlStatement FindActiveStepApprovalProgressByInstance = new(
        "workflow.instance.find_active_step_approval_progress",
        """
        SELECT step.NodeKey,
               step.ApprovalModeKey,
               step.RequiredApprovalCount,
               COALESCE(SUM(CASE WHEN slot.DecisionKey = 'approve' THEN 1 ELSE 0 END), 0) AS ApprovedCount,
               COALESCE(SUM(CASE WHEN slot.DecisionKey = 'reject' THEN 1 ELSE 0 END), 0) AS RejectedCount,
               COALESCE(SUM(CASE WHEN slot.DecisionKey IS NULL THEN 1 ELSE 0 END), 0) AS PendingCount
        FROM fn_workflow_step AS step
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = step.InstanceId
        LEFT JOIN (
            SELECT member.StepId, member.DecisionKey
            FROM fn_workflow_approval_slot AS member
            INNER JOIN fn_workflow_step AS owner ON owner.Id = member.StepId
            WHERE owner.InstanceId = @InstanceId AND owner.ApprovalModeKey <> 'group'
            UNION ALL
            SELECT approvalGroup.StepId,
                   CASE approvalGroup.StatusKey WHEN 'approved' THEN 'approve' WHEN 'rejected' THEN 'reject'
                        WHEN 'cancelled' THEN 'cancelled' ELSE NULL END AS DecisionKey
            FROM fn_workflow_approval_group AS approvalGroup
            WHERE approvalGroup.InstanceId = @InstanceId
        ) AS slot ON slot.StepId = step.Id
        WHERE step.InstanceId = @InstanceId
          AND step.StatusKey = 'active'
          AND step.ApprovalModeKey IS NOT NULL
          AND step.ApprovalModeKey <> 'single'
          AND instance.TenantScopeKey = @TenantScopeKey
        GROUP BY step.NodeKey, step.ApprovalModeKey, step.RequiredApprovalCount
        """,
        SqlDataScope.Global);

    /// <summary>读取实例详情所需的活动待办超时摘要。</summary>
    public static readonly SqlStatement FindActiveTodoTimeoutByInstance = new(
        "workflow.todo.find_active_timeout_by_instance",
        """
        SELECT todo.Id, todo.DueAtUtc, todo.ReminderCount, todo.EscalatedAtUtc
        FROM fn_workflow_todo AS todo
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
        WHERE todo.InstanceId = @InstanceId
          AND todo.StatusKey = 'active'
          AND instance.TenantScopeKey = @TenantScopeKey
          AND NOT EXISTS (
              SELECT 1 FROM fn_workflow_todo AS earlier
              WHERE earlier.InstanceId = todo.InstanceId
                AND earlier.StatusKey = 'active'
                AND earlier.Id < todo.Id)
        """,
        SqlDataScope.Global);

    /// <summary>读取运行或暂停实例上仍活动的步骤与待办，供生命周期转换保留原节点。</summary>
    public static readonly SqlStatement FindActiveWorkByInstance = new(
        "workflow.instance.find_active_work",
        """
        SELECT todo.Id AS TodoId, todo.Revision AS TodoRevision,
               step.Id AS StepId, step.Revision AS StepRevision
        FROM fn_workflow_todo AS todo
        INNER JOIN fn_workflow_step AS step ON step.Id = todo.StepId
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
        WHERE todo.InstanceId = @InstanceId
          AND todo.StatusKey = 'active'
          AND step.StatusKey = 'active'
          AND instance.StatusKey IN ('active', 'suspended')
          AND instance.TenantScopeKey = @TenantScopeKey
          AND NOT EXISTS (
              SELECT 1 FROM fn_workflow_todo AS earlier
              WHERE earlier.InstanceId = todo.InstanceId
                AND earlier.StatusKey = 'active'
                AND earlier.Id < todo.Id)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement IsInstanceParticipant = new(
        "workflow.instance.is_participant",
        """
        SELECT CASE WHEN EXISTS (
            SELECT 1
            FROM fn_workflow_todo AS todo
            INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
            WHERE todo.InstanceId = @InstanceId
              AND todo.AssigneeUserId = @ActorUserId
              AND instance.TenantScopeKey = @TenantScopeKey
        ) OR EXISTS (
            SELECT 1
            FROM fn_workflow_cc AS cc
            INNER JOIN fn_workflow_instance AS instance ON instance.Id = cc.InstanceId
            WHERE cc.InstanceId = @InstanceId
              AND cc.RecipientUserId = @ActorUserId
              AND instance.TenantScopeKey = @TenantScopeKey
        ) THEN 1 ELSE 0 END
        """,
        SqlDataScope.Global);

    /// <summary>以待办修订号和处理人共同保护完成动作；受影响行为零表示冲突或越权。</summary>
    public static readonly SqlStatement CompleteTodoWithRevision = new(
        "workflow.todo.complete_with_revision",
        """
        UPDATE fn_workflow_todo
        SET StatusKey = 'completed',
            CompletedAtUtc = @CompletedAtUtc,
            ResultActionKey = @ResultActionKey,
            Revision = Revision + 1
        WHERE Id = @Id
          AND AssigneeUserId = @AssigneeUserId
          AND StatusKey = 'active'
          AND Revision = @Revision
          AND EXISTS (
              SELECT 1
              FROM fn_workflow_instance AS instance
              WHERE instance.Id = fn_workflow_todo.InstanceId
                AND instance.TenantScopeKey = @TenantScopeKey)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CompleteStepWithRevision = new(
        "workflow.step.complete_with_revision",
        """
        UPDATE fn_workflow_step
        SET StatusKey = @StatusKey,
            CompletedAtUtc = @CompletedAtUtc,
            Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND StatusKey = 'active'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>以席位修订号保护一人一票决定，防止同一办理人重复投票。</summary>
    public static readonly SqlStatement DecideApprovalSlotWithRevision = new(
        "workflow.approval_slot.decide_with_revision",
        """
        UPDATE fn_workflow_approval_slot
        SET DecisionKey = @DecisionKey,
            DecidedAtUtc = @DecidedAtUtc,
            Revision = Revision + 1
        WHERE Id = @Id
          AND StepId = @StepId
          AND TodoId = @TodoId
          AND AssigneeUserId = @AssigneeUserId
          AND DecisionKey IS NULL
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>步骤尚未收敛时仅推进修订号，序列化同一步骤的并发投票。</summary>
    public static readonly SqlStatement AdvanceApprovalStepWithRevision = new(
        "workflow.approval_step.advance_with_revision",
        """
        UPDATE fn_workflow_step
        SET Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND StatusKey = 'active'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>步骤收敛后关闭尚未投票的其他个人待办。</summary>
    public static readonly SqlStatement CancelPendingApprovalTodosByStep = new(
        "workflow.approval_todo.cancel_pending_by_step",
        """
        UPDATE fn_workflow_todo
        SET StatusKey = 'cancelled',
            CompletedAtUtc = @CompletedAtUtc,
            ResultActionKey = 'cancel',
            Revision = Revision + 1
        WHERE StepId = @StepId
          AND StatusKey IN ('active', 'before_countersign')
        """,
        SqlDataScope.Global);

    /// <summary>步骤收敛后取消尚未投票的审批席位，保证票数事实不再变化。</summary>
    public static readonly SqlStatement CancelPendingApprovalSlotsByStep = new(
        "workflow.approval_slot.cancel_pending_by_step",
        """
        UPDATE fn_workflow_approval_slot
        SET DecisionKey = 'cancelled',
            DecidedAtUtc = @DecidedAtUtc,
            Revision = Revision + 1
        WHERE StepId = @StepId
          AND DecisionKey IS NULL
        """,
        SqlDataScope.Global);

    /// <summary>实例取消时收敛所有步骤的未决席位；保留已提交投票，且不依赖活动待办仍存在。</summary>
    public static readonly SqlStatement CancelPendingApprovalSlotsByInstance = new(
        "workflow.approval_slot.cancel_pending_by_instance",
        """
        UPDATE fn_workflow_approval_slot
        SET DecisionKey = 'cancelled',
            DecidedAtUtc = @DecidedAtUtc,
            Revision = Revision + 1
        WHERE InstanceId = @InstanceId
          AND DecisionKey IS NULL
        """,
        SqlDataScope.Global);

    /// <summary>把发起退回的当前活动步骤关闭为 returned。</summary>
    public static readonly SqlStatement ReturnStepWithRevision = new(
        "workflow.step.return_with_revision",
        """
        UPDATE fn_workflow_step
        SET StatusKey = 'returned',
            CompletedAtUtc = @CompletedAtUtc,
            Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND StatusKey = 'active'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CompleteInstanceWithRevision = new(
        "workflow.instance.complete_with_revision",
        """
        UPDATE fn_workflow_instance
        SET StatusKey = @StatusKey,
            CompletedAtUtc = @CompletedAtUtc,
            Revision = Revision + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND StatusKey = 'active'
          AND Revision = @Revision
          AND (@StatusKey <> 'completed' OR NOT EXISTS (SELECT 1 FROM fn_workflow_activity_work AS work
              WHERE work.InstanceId = @Id AND work.StatusKey IN ('pending', 'leased')))
        """,
        SqlDataScope.Global);

    /// <summary>线性审批进入下一节点时只推进实例修订号，终态时间保持为空。</summary>
    public static readonly SqlStatement AdvanceInstanceWithRevision = new(
        "workflow.instance.advance_with_revision",
        """
        UPDATE fn_workflow_instance
        SET Revision = Revision + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND StatusKey = 'active'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);



    /// <summary>办理事务读取 Todo 联表前先锁实例，防止 Todo 共享锁与实例写锁形成反向等待；终态也允许回执重放。</summary>
    public static readonly SqlStatement LockInstanceForTodoAction = new(
        "workflow.instance.lock_for_todo_action",
        """
        UPDATE fn_workflow_instance
        SET Revision = Revision
        WHERE Id = @Id AND TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>以实例行为锁串行多人审批和生命周期动作，但不提前改变对外修订号。</summary>
    public static readonly SqlStatement LockInstanceForMultiApproval = new(
        "workflow.instance.lock_for_multi_approval",
        """
        UPDATE fn_workflow_instance
        SET Revision = Revision
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND StatusKey IN ('active', 'suspended')
          AND Revision = @Revision
        """,
        SqlDataScope.Global);



    public static readonly SqlStatement CancelTodoWithRevision = new(
        "workflow.todo.cancel_with_revision",
        """
        UPDATE fn_workflow_todo
        SET StatusKey = 'cancelled',
            CompletedAtUtc = @CompletedAtUtc,
            ResultActionKey = 'cancel',
            Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND StatusKey = 'active'
          AND Revision = @Revision
          AND EXISTS (
              SELECT 1
              FROM fn_workflow_instance AS instance
              WHERE instance.Id = fn_workflow_todo.InstanceId
                AND instance.TenantScopeKey = @TenantScopeKey)
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CancelStepWithRevision = new(
        "workflow.step.cancel_with_revision",
        """
        UPDATE fn_workflow_step
        SET StatusKey = 'cancelled',
            CompletedAtUtc = @CompletedAtUtc,
            Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND StatusKey = 'active'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>取消运行中或已暂停实例，并释放执行租约；终态不得命中。</summary>
    public static readonly SqlStatement CancelInstanceWithRevision = new(
        "workflow.instance.cancel_with_revision",
        """
        UPDATE fn_workflow_instance
        SET StatusKey = 'cancelled',
            CancelledById = @CancelledById,
            CancelledAtUtc = @CancelledAtUtc,
            CancellationReason = @CancellationReason,
            LeaseOwnerKey = NULL,
            LeaseExpiresAtUtc = NULL,
            Revision = Revision + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND StatusKey IN ('active', 'suspended')
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>
    /// 把运行中的实例暂停并释放租约；步骤和待办保持活动以便恢复后继续。
    /// </summary>
    public static readonly SqlStatement SuspendInstanceWithRevision = new(
        "workflow.instance.suspend_with_revision",
        """
        UPDATE fn_workflow_instance
        SET StatusKey = 'suspended',
            LeaseOwnerKey = NULL,
            LeaseExpiresAtUtc = NULL,
            Revision = Revision + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND StatusKey = 'active'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>
    /// 把已暂停实例恢复为运行中，并从原活动节点继续，不得新建步骤或待办。
    /// </summary>
    public static readonly SqlStatement ResumeInstanceWithRevision = new(
        "workflow.instance.resume_with_revision",
        """
        UPDATE fn_workflow_instance
        SET StatusKey = 'active',
            Revision = Revision + 1
        WHERE Id = @Id
          AND TenantScopeKey = @TenantScopeKey
          AND StatusKey = 'suspended'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>查询原待办上的活动加签链。</summary>
    public static readonly SqlStatement FindActiveCountersignChainByOriginTodo = new(
        "workflow.countersign_chain.find_active_by_origin_todo",
        """
        SELECT chain.Id, chain.InstanceId, chain.StepId, chain.OriginTodoId,
               chain.DirectionKey, chain.StatusKey, chain.CreatedByUserId, chain.CreatedAtUtc
        FROM fn_workflow_countersign_chain AS chain
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = chain.InstanceId
        WHERE chain.OriginTodoId = @OriginTodoId
          AND chain.StatusKey = 'active'
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>按待办标识查询所属加签项。</summary>
    public static readonly SqlStatement FindCountersignItemByTodoId = new(
        "workflow.countersign_item.find_by_todo",
        """
        SELECT item.Id, item.ChainId, item.SequenceNo, item.AssigneeUserId,
               item.TodoId, item.StatusKey, chain.DirectionKey, chain.OriginTodoId,
               chain.InstanceId, chain.StepId, chain.StatusKey AS ChainStatusKey
        FROM fn_workflow_countersign_item AS item
        INNER JOIN fn_workflow_countersign_chain AS chain ON chain.Id = item.ChainId
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = chain.InstanceId
        WHERE item.TodoId = @TodoId
          AND instance.TenantScopeKey = @TenantScopeKey
        """,
        SqlDataScope.Global);

    /// <summary>列出加签链的全部有序加签项。</summary>
    public static readonly SqlStatement ListCountersignItemsByChain = new(
        "workflow.countersign_item.list_by_chain",
        """
        SELECT item.Id, item.ChainId, item.SequenceNo, item.AssigneeUserId,
               item.TodoId, item.StatusKey
        FROM fn_workflow_countersign_item AS item
        WHERE item.ChainId = @ChainId
        ORDER BY item.SequenceNo
        """,
        SqlDataScope.Global);

    /// <summary>插入新的加签链。</summary>
    public static readonly SqlStatement InsertCountersignChain = new(
        "workflow.countersign_chain.insert",
        """
        INSERT INTO fn_workflow_countersign_chain
            (Id, InstanceId, StepId, OriginTodoId, DirectionKey, StatusKey,
             CreatedByUserId, CreatedAtUtc)
        VALUES
            (@Id, @InstanceId, @StepId, @OriginTodoId, @DirectionKey, 'active',
             @CreatedByUserId, @CreatedAtUtc)
        """,
        SqlDataScope.Global);

    /// <summary>插入新的加签项。</summary>
    public static readonly SqlStatement InsertCountersignItem = new(
        "workflow.countersign_item.insert",
        """
        INSERT INTO fn_workflow_countersign_item
            (Id, ChainId, SequenceNo, AssigneeUserId, TodoId, StatusKey)
        VALUES
            (@Id, @ChainId, @SequenceNo, @AssigneeUserId, @TodoId, @StatusKey)
        """,
        SqlDataScope.Global);

    /// <summary>把原办理人待办挂起为等待前加签。</summary>
    public static readonly SqlStatement SuspendOriginTodoForBeforeCountersign = new(
        "workflow.todo.suspend_for_before_countersign",
        """
        UPDATE fn_workflow_todo
        SET StatusKey = 'before_countersign',
            Revision = Revision + 1
        WHERE Id = @Id
          AND AssigneeUserId = @AssigneeUserId
          AND StatusKey = 'active'
          AND Revision = @Revision
          AND EXISTS (
              SELECT 1
              FROM fn_workflow_instance AS instance
              WHERE instance.Id = fn_workflow_todo.InstanceId
                AND instance.TenantScopeKey = @TenantScopeKey
                AND instance.StatusKey = 'active')
        """,
        SqlDataScope.Global);

    /// <summary>前加签恢复使用新激活，关闭旧待办并保留其原始输入。</summary>
    public static readonly SqlStatement CloseOriginTodoAfterBeforeCountersign = new(
        "workflow.todo.close_after_before_countersign",
        """
        UPDATE fn_workflow_todo
        SET StatusKey = 'cancelled',
            CompletedAtUtc = @CompletedAtUtc,
            ResultActionKey = 'cancel',
            Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND Revision = @Revision
          AND StatusKey = 'before_countersign'
          AND EXISTS (
              SELECT 1
              FROM fn_workflow_instance AS instance
              WHERE instance.Id = fn_workflow_todo.InstanceId
                AND instance.TenantScopeKey = @TenantScopeKey
                AND instance.StatusKey = 'active')
        """,
        SqlDataScope.Global);

    /// <summary>同一原席位绑定新激活的待办，不重建或丢失一人一票身份。</summary>
    public static readonly SqlStatement RebindApprovalSlotForCountersignResume = new(
        "workflow.approval_slot.rebind_countersign_resume",
        """
        UPDATE fn_workflow_approval_slot
        SET TodoId = @NewTodoId,
            Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND TodoId = @TodoId
          AND DecisionKey IS NULL
          AND Revision = @Revision
          AND EXISTS (
              SELECT 1 FROM fn_workflow_todo AS todo
              INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
              WHERE todo.Id = @NewTodoId
                AND todo.InstanceId = fn_workflow_approval_slot.InstanceId
                AND todo.StepId = fn_workflow_approval_slot.StepId
                AND todo.AssigneeUserId = fn_workflow_approval_slot.AssigneeUserId
                AND todo.StatusKey = 'active'
                AND instance.StatusKey = 'active'
                AND instance.TenantScopeKey = @TenantScopeKey)
        """,
        SqlDataScope.Global);

    /// <summary>更新加签项状态并关联待办。</summary>
    public static readonly SqlStatement ActivateCountersignItem = new(
        "workflow.countersign_item.activate",
        """
        UPDATE fn_workflow_countersign_item
        SET StatusKey = @StatusKey,
            TodoId = @TodoId
        WHERE Id = @Id
          AND ChainId = @ChainId
          AND StatusKey = 'pending'
        """,
        SqlDataScope.Global);

    /// <summary>完成加签项。</summary>
    public static readonly SqlStatement CompleteCountersignItem = new(
        "workflow.countersign_item.complete",
        """
        UPDATE fn_workflow_countersign_item
        SET StatusKey = 'completed'
        WHERE Id = @Id
          AND ChainId = @ChainId
          AND StatusKey = 'active'
        """,
        SqlDataScope.Global);

    /// <summary>取消加签链。</summary>
    public static readonly SqlStatement CancelCountersignChain = new(
        "workflow.countersign_chain.cancel",
        """
        UPDATE fn_workflow_countersign_chain
        SET StatusKey = 'cancelled'
        WHERE Id = @Id
          AND OriginTodoId = @OriginTodoId
          AND StatusKey = 'active'
        """,
        SqlDataScope.Global);

    /// <summary>取消加签链下仍未完成的加签项。</summary>
    public static readonly SqlStatement CancelPendingCountersignItems = new(
        "workflow.countersign_item.cancel_pending",
        """
        UPDATE fn_workflow_countersign_item
        SET StatusKey = 'cancelled'
        WHERE ChainId = @ChainId
          AND StatusKey IN ('pending', 'active')
        """,
        SqlDataScope.Global);

    /// <summary>完成加签链。</summary>
    public static readonly SqlStatement CompleteCountersignChain = new(
        "workflow.countersign_chain.complete",
        """
        UPDATE fn_workflow_countersign_chain
        SET StatusKey = 'completed'
        WHERE Id = @Id
          AND StatusKey = 'active'
        """,
        SqlDataScope.Global);

    /// <summary>查询加签链中下一个待激活的加签项。</summary>
    public static readonly SqlStatement FindNextPendingCountersignItem = new(
        "workflow.countersign_item.find_next_pending",
        """
        SELECT TOP (1) item.Id, item.ChainId, item.SequenceNo, item.AssigneeUserId,
               item.TodoId, item.StatusKey
        FROM fn_workflow_countersign_item AS item
        WHERE item.ChainId = @ChainId
          AND item.StatusKey = 'pending'
        ORDER BY item.SequenceNo
        """,
        SqlDataScope.Global);

    /// <summary>查询加签链中下一个待激活的加签项（MySQL）。</summary>
    public static readonly SqlStatement FindNextPendingCountersignItemMySql = new(
        "workflow.countersign_item.find_next_pending_mysql",
        """
        SELECT item.Id, item.ChainId, item.SequenceNo, item.AssigneeUserId,
               item.TodoId, item.StatusKey
        FROM fn_workflow_countersign_item AS item
        WHERE item.ChainId = @ChainId
          AND item.StatusKey = 'pending'
        ORDER BY item.SequenceNo
        LIMIT 1
        """,
        SqlDataScope.Global);

    /// <summary>写入并行汇合状态记录。</summary>
    public static readonly SqlStatement InsertParallelJoin = new(
        "workflow.parallel_join.insert",
        """
        INSERT INTO fn_workflow_parallel_join
            (Id, InstanceId, ExecutionEpochId, ForkNodeKey, JoinNodeKey, GatewayTypeKey, RequiredBranchCount,
             ArrivedBranchCount, StatusKey, Revision, CreatedAtUtc, CompletedAtUtc, ForkStepId)
        SELECT @Id, @InstanceId, @ExecutionEpochId, @ForkNodeKey, @JoinNodeKey, @GatewayTypeKey, @RequiredBranchCount,
             0, 'waiting', 1, @CreatedAtUtc, NULL, step.Id
        FROM fn_workflow_execution_epoch AS epoch
        INNER JOIN fn_workflow_step AS step ON step.Id=@ForkStepId AND step.InstanceId=epoch.InstanceId AND step.ExecutionEpochId=epoch.Id AND step.NodeKey=@ForkNodeKey
        WHERE epoch.Id=@ExecutionEpochId AND epoch.InstanceId=@InstanceId AND epoch.StatusKey='active'
        """,
        SqlDataScope.Global);

    /// <summary>幂等写入并行分支到达事实。</summary>
    public static readonly SqlStatement InsertParallelBranchArrival = new(
        "workflow.parallel_branch_arrival.insert",
        """
        INSERT INTO fn_workflow_parallel_branch_arrival
            (Id, ParallelJoinId, BranchKey, ArrivedAtUtc, InstanceId, SourceStepId)
        VALUES
            (@Id, @ParallelJoinId, @BranchKey, @ArrivedAtUtc, @InstanceId, @SourceStepId)
        """,
        SqlDataScope.Global);

    /// <summary>原子递增汇合到达分支数，并在全部到达时完成汇合。</summary>
    public static readonly SqlStatement IncrementParallelJoinArrival = new(
        "workflow.parallel_join.increment_arrival",
        """
        UPDATE fn_workflow_parallel_join
        SET StatusKey = CASE
                WHEN ArrivedBranchCount + 1 >= RequiredBranchCount THEN 'completed'
                ELSE StatusKey END,
            CompletedAtUtc = CASE
                WHEN ArrivedBranchCount + 1 >= RequiredBranchCount THEN @CompletedAtUtc
                ELSE CompletedAtUtc END,
            ArrivedBranchCount = ArrivedBranchCount + 1,
            Revision = Revision + 1
        WHERE Id = @Id
          AND InstanceId = @InstanceId
          AND StatusKey = 'waiting'
          AND Revision = @Revision
        """,
        SqlDataScope.Global);

    /// <summary>读取实例上的并行汇合状态。</summary>
    public static readonly SqlStatement FindParallelJoinById = new(
        "workflow.parallel_join.find_by_id",
        """
        SELECT joinState.Id, joinState.InstanceId, joinState.ForkNodeKey, joinState.JoinNodeKey,
               joinState.GatewayTypeKey, joinState.RequiredBranchCount, joinState.ArrivedBranchCount,
               joinState.StatusKey, joinState.Revision, joinState.CreatedAtUtc, joinState.CompletedAtUtc, joinState.ExecutionEpochId, joinState.ForkStepId
        FROM fn_workflow_parallel_join AS joinState
        WHERE joinState.Id = @Id
          AND joinState.InstanceId = @InstanceId
        """,
        SqlDataScope.Global);

    /// <summary>列出实例上的并行汇合状态及分支到达情况。</summary>
    public static readonly SqlStatement ListParallelJoinsByInstance = new(
        "workflow.parallel_join.list_by_instance",
        """
        SELECT joinState.Id, joinState.ForkNodeKey, joinState.JoinNodeKey, joinState.GatewayTypeKey,
               joinState.RequiredBranchCount, joinState.ArrivedBranchCount, joinState.StatusKey,
               arrival.BranchKey, arrival.ArrivedAtUtc
        FROM fn_workflow_parallel_join AS joinState
        LEFT JOIN fn_workflow_parallel_branch_arrival AS arrival
            ON arrival.ParallelJoinId = joinState.Id
        WHERE joinState.InstanceId = @InstanceId
        ORDER BY joinState.CreatedAtUtc, arrival.BranchKey
        """,
        SqlDataScope.Global);

    /// <summary>取消实例上仍在等待的并行汇合状态。</summary>
    public static readonly SqlStatement CancelWaitingParallelJoinsByInstance = new(
        "workflow.parallel_join.cancel_waiting_by_instance",
        """
        UPDATE fn_workflow_parallel_join
        SET StatusKey = 'cancelled',
            Revision = Revision + 1,
            CompletedAtUtc = @CompletedAtUtc
        WHERE InstanceId = @InstanceId
          AND StatusKey = 'waiting'
        """,
        SqlDataScope.Global);

    /// <summary>写入已经同步完成的并行网关步骤。</summary>
    public static readonly SqlStatement InsertCompletedParallelGatewayStep = new(
        "workflow.step.insert_completed_parallel_gateway",
        """
        INSERT INTO fn_workflow_step
            (Id, InstanceId, ExecutionEpochId, NodeKey, NodeTypeKey, StatusKey, AssignedUserId,
             DueAtUtc, AttemptCount, Revision, ExecutionSequence,
             ParallelJoinId, ParallelBranchKey, StartedAtUtc, CompletedAtUtc)
        VALUES
            (@Id, @InstanceId, @ExecutionEpochId, @NodeKey, @NodeTypeKey, 'completed', NULL,
             NULL, 0, 1, @ExecutionSequence,
             @ParallelJoinId, @ParallelBranchKey, @StartedAtUtc, @CompletedAtUtc)
        """,
        SqlDataScope.Global);

    /// <summary>写入携带并行上下文的人工审批步骤。</summary>
    public static readonly SqlStatement InsertParallelApprovalStep = new(
        "workflow.parallel_approval_step.insert",
        """
        INSERT INTO fn_workflow_step
            (Id, InstanceId, ExecutionEpochId, NodeKey, NodeTypeKey, StatusKey, AssignedUserId,
             DueAtUtc, AttemptCount, Revision, ExecutionSequence,
             ApprovalModeKey, RequiredApprovalCount, ApprovalSlotCount,
             ParallelJoinId, ParallelBranchKey, StartedAtUtc, CompletedAtUtc, AssigneeSnapshotJson, AssigneeSnapshotHash)
        VALUES
            (@Id, @InstanceId, @ExecutionEpochId, @NodeKey, 'human.approval', 'active', @AssignedUserId,
             NULL, 0, 1, @ExecutionSequence,
             @ApprovalModeKey, @RequiredApprovalCount, @ApprovalSlotCount,
             @ParallelJoinId, @ParallelBranchKey, @StartedAtUtc, NULL, @AssigneeSnapshotJson, @AssigneeSnapshotHash)
        """,
        SqlDataScope.Global);

    /// <summary>按实例、实际代次和汇合节点键查找等待状态；不能跨轮次猜测最新同名分叉。</summary>
    public static readonly SqlStatement FindWaitingParallelJoinByInstanceAndJoinNode = new(
        "workflow.parallel_join.find_waiting_by_instance_and_join_node",
        """
        SELECT joinState.Id
        FROM fn_workflow_parallel_join AS joinState
        WHERE joinState.InstanceId = @InstanceId
          AND joinState.ExecutionEpochId = @ExecutionEpochId
          AND joinState.JoinNodeKey = @JoinNodeKey
          AND joinState.StatusKey = 'waiting'
        """,
        SqlDataScope.Global);

    /// <summary>终态同时关闭可办理和前加签暂停待办，避免遗留可恢复的旧激活。</summary>
    public static readonly SqlStatement CancelAllActiveTodosByInstance = new(
        "workflow.todo.cancel_all_active_by_instance",
        """
        UPDATE fn_workflow_todo
        SET StatusKey = 'cancelled',
            CompletedAtUtc = @CompletedAtUtc,
            ResultActionKey = @ResultActionKey,
            Revision = Revision + 1
        WHERE InstanceId = @InstanceId
          AND StatusKey IN ('active', 'before_countersign')
        """,
        SqlDataScope.Global);

    /// <summary>实例终态关闭全部未决加签项，不保留可被重新激活的候选。</summary>
    public static readonly SqlStatement CancelCountersignItemsByInstance = new(
        "workflow.countersign_item.cancel_by_instance",
        """
        UPDATE fn_workflow_countersign_item
        SET StatusKey = 'cancelled'
        WHERE StatusKey IN ('pending', 'active')
          AND ChainId IN (
              SELECT chain.Id FROM fn_workflow_countersign_chain AS chain
              INNER JOIN fn_workflow_instance AS instance ON instance.Id = chain.InstanceId
              WHERE instance.Id = @InstanceId AND instance.TenantScopeKey = @TenantScopeKey)
        """, SqlDataScope.Global);

    /// <summary>关闭作用域内实例的活动链，已完成或已取消事实保持原状。</summary>
    public static readonly SqlStatement CancelCountersignChainsByInstance = new(
        "workflow.countersign_chain.cancel_by_instance",
        """
        UPDATE fn_workflow_countersign_chain
        SET StatusKey = 'cancelled'
        WHERE InstanceId = @InstanceId AND StatusKey = 'active'
          AND EXISTS (SELECT 1 FROM fn_workflow_instance AS instance
              WHERE instance.Id = fn_workflow_countersign_chain.InstanceId AND instance.TenantScopeKey = @TenantScopeKey)
        """, SqlDataScope.Global);

    /// <summary>关闭实例上全部活动步骤，供并行分支驳回或取消时收敛兄弟分支。</summary>
    public static readonly SqlStatement CancelAllActiveStepsByInstance = new(
        "workflow.step.cancel_all_active_by_instance",
        """
        UPDATE fn_workflow_step
        SET StatusKey = @StatusKey,
            CompletedAtUtc = @CompletedAtUtc,
            Revision = Revision + 1
        WHERE InstanceId = @InstanceId
          AND StatusKey = 'active'
        """,
        SqlDataScope.Global);

    private const string InstanceListSelectColumns = """
        instance.Id,
        instance.DefinitionVersionId,
        definition.DefinitionKey,
        instance.BusinessType,
        instance.BusinessId,
        instance.BusinessTitle,
        instance.StatusKey,
        instance.StartedById,
        instance.StartedAtUtc,
        instance.CompletedAtUtc
        """;

    private const string InstanceListJoinClause = """
        FROM fn_workflow_instance AS instance
        INNER JOIN fn_workflow_definition_version AS version
            ON version.Id = instance.DefinitionVersionId
        INNER JOIN fn_workflow_definition AS definition
            ON definition.Id = version.DefinitionId
        """;

    private const string InstanceListFilterClause = """
        WHERE instance.TenantScopeKey = @TenantScopeKey
          AND (@StartedById IS NULL OR instance.StartedById = @StartedById)
          AND (@StatusKey IS NULL OR instance.StatusKey = @StatusKey)
          AND (@DefinitionKey IS NULL OR definition.DefinitionKey = @DefinitionKey)
          AND (@DefinitionVersionId IS NULL OR instance.DefinitionVersionId = @DefinitionVersionId)
          AND (@StartedFromUtc IS NULL OR instance.StartedAtUtc >= @StartedFromUtc)
          AND (@StartedToUtc IS NULL OR instance.StartedAtUtc <= @StartedToUtc)
        """;

    /// <summary>统计当前作用域内满足筛选条件的实例总数。</summary>
    public static readonly SqlStatement CountInstancesFilteredSqlServer = new(
        "workflow.instance.count_filtered.sqlserver",
        $"""
        SELECT COUNT(1)
        {InstanceListJoinClause}
        {InstanceListFilterClause}
          AND {WorkflowCollaborationListSql.AllowsSqlServer}
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CountInstancesFilteredMySql = new(
        "workflow.instance.count_filtered.mysql",
        $"""
        SELECT COUNT(1)
        {InstanceListJoinClause}
        {InstanceListFilterClause}
          AND {WorkflowCollaborationListSql.AllowsMySql}
        """,
        SqlDataScope.Global);

    internal static readonly SqlStatement CountInstancesFilteredDistributed = new("workflow.instance.count_filtered.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(CountInstancesFilteredMySql.Text), SqlDataScope.Global);

    /// <summary>分页查询当前作用域内满足筛选条件的实例（SQL Server）。</summary>
    public static readonly SqlStatement PageInstancesFilteredSqlServer = new(
        "workflow.instance.page_filtered.sqlserver",
        $"""
        SELECT {InstanceListSelectColumns}
        {InstanceListJoinClause}
        {InstanceListFilterClause}
          AND {WorkflowCollaborationListSql.AllowsSqlServer}
        ORDER BY instance.StartedAtUtc DESC, instance.Id ASC
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.Global);

    /// <summary>分页查询当前作用域内满足筛选条件的实例（MySQL）。</summary>
    public static readonly SqlStatement PageInstancesFilteredMySql = new(
        "workflow.instance.page_filtered.mysql",
        $"""
        SELECT {InstanceListSelectColumns}
        {InstanceListJoinClause}
        {InstanceListFilterClause}
          AND {WorkflowCollaborationListSql.AllowsMySql}
        ORDER BY instance.StartedAtUtc DESC, instance.Id ASC
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.Global);

    internal static readonly SqlStatement PageInstancesFilteredDistributed = new("workflow.instance.page_filtered.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(PageInstancesFilteredMySql.Text), SqlDataScope.Global);

    /// <summary>同一往返返回实例总数与当前页。</summary>
    public static readonly SqlStatement PageInstancesWithCountSqlServer = new(
        "workflow.instance.page_with_count.sqlserver",
        CountInstancesFilteredSqlServer.Text.TrimEnd() + ";\n" + PageInstancesFilteredSqlServer.Text,
        SqlDataScope.Global);

    /// <summary>同一往返返回实例总数与当前页。</summary>
    public static readonly SqlStatement PageInstancesWithCountMySql = new(
        "workflow.instance.page_with_count.mysql",
        CountInstancesFilteredMySql.Text.TrimEnd() + ";\n" + PageInstancesFilteredMySql.Text,
        SqlDataScope.Global);

    internal static readonly SqlStatement PageInstancesWithCountDistributed = new("workflow.instance.page_with_count.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(PageInstancesWithCountMySql.Text), SqlDataScope.Global);

    private const string TodoListSelectColumns = """
        todo.Id,
        todo.InstanceId,
        todo.StepId,
        todo.StatusKey,
        todo.ArrivedAtUtc,
        todo.CompletedAtUtc,
        todo.ResultActionKey,
        todo.Revision,
        instance.BusinessType,
        instance.BusinessId,
        instance.BusinessTitle,
        instance.StatusKey AS InstanceStatusKey,
        definition.DefinitionKey,
        step.NodeKey
        """;

    private const string TodoListJoinClause = """
        FROM fn_workflow_todo AS todo
        INNER JOIN fn_workflow_instance AS instance ON instance.Id = todo.InstanceId
        INNER JOIN fn_workflow_definition_version AS version
            ON version.Id = instance.DefinitionVersionId
        INNER JOIN fn_workflow_definition AS definition
            ON definition.Id = version.DefinitionId
        INNER JOIN fn_workflow_step AS step ON step.Id = todo.StepId
        """;

    private const string TodoListSharedFilterClause = """
          AND instance.TenantScopeKey = @TenantScopeKey
          AND todo.AssigneeUserId = @AssigneeUserId
          AND (@DefinitionKey IS NULL OR definition.DefinitionKey = @DefinitionKey)
          AND (@BusinessType IS NULL OR instance.BusinessType = @BusinessType)
          AND (@ResultActionKey IS NULL OR todo.ResultActionKey = @ResultActionKey)
        """;

    /// <summary>统计当前用户待办数量。</summary>
    public static readonly SqlStatement CountPendingTodosFilteredSqlServer = new(
        "workflow.todo.count_pending_filtered.sqlserver",
        $"""
        SELECT COUNT(1)
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('active', 'before_countersign')
          AND instance.StatusKey = 'active'
          {TodoListSharedFilterClause}
          AND (@ArrivedFromUtc IS NULL OR todo.ArrivedAtUtc >= @ArrivedFromUtc)
          AND (@ArrivedToUtc IS NULL OR todo.ArrivedAtUtc <= @ArrivedToUtc)
          AND {WorkflowCollaborationListSql.AllowsSqlServer}
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CountPendingTodosFilteredMySql = new(
        "workflow.todo.count_pending_filtered.mysql",
        $"""
        SELECT COUNT(1)
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('active', 'before_countersign')
          AND instance.StatusKey = 'active'
          {TodoListSharedFilterClause}
          AND (@ArrivedFromUtc IS NULL OR todo.ArrivedAtUtc >= @ArrivedFromUtc)
          AND (@ArrivedToUtc IS NULL OR todo.ArrivedAtUtc <= @ArrivedToUtc)
          AND {WorkflowCollaborationListSql.AllowsMySql}
        """,
        SqlDataScope.Global);

    internal static readonly SqlStatement CountPendingTodosFilteredDistributed = new("workflow.todo.count_pending_filtered.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(CountPendingTodosFilteredMySql.Text), SqlDataScope.Global);

    /// <summary>分页查询当前用户待办（SQL Server）。</summary>
    public static readonly SqlStatement PagePendingTodosFilteredSqlServer = new(
        "workflow.todo.page_pending_filtered.sqlserver",
        $"""
        SELECT {TodoListSelectColumns}
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('active', 'before_countersign')
          AND instance.StatusKey = 'active'
          {TodoListSharedFilterClause}
          AND (@ArrivedFromUtc IS NULL OR todo.ArrivedAtUtc >= @ArrivedFromUtc)
          AND (@ArrivedToUtc IS NULL OR todo.ArrivedAtUtc <= @ArrivedToUtc)
          AND {WorkflowCollaborationListSql.AllowsSqlServer}
        ORDER BY todo.ArrivedAtUtc DESC, todo.Id ASC
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.Global);

    /// <summary>分页查询当前用户待办（MySQL）。</summary>
    public static readonly SqlStatement PagePendingTodosFilteredMySql = new(
        "workflow.todo.page_pending_filtered.mysql",
        $"""
        SELECT {TodoListSelectColumns}
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('active', 'before_countersign')
          AND instance.StatusKey = 'active'
          {TodoListSharedFilterClause}
          AND (@ArrivedFromUtc IS NULL OR todo.ArrivedAtUtc >= @ArrivedFromUtc)
          AND (@ArrivedToUtc IS NULL OR todo.ArrivedAtUtc <= @ArrivedToUtc)
          AND {WorkflowCollaborationListSql.AllowsMySql}
        ORDER BY todo.ArrivedAtUtc DESC, todo.Id ASC
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.Global);

    internal static readonly SqlStatement PagePendingTodosFilteredDistributed = new("workflow.todo.page_pending_filtered.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(PagePendingTodosFilteredMySql.Text), SqlDataScope.Global);

    /// <summary>统计当前用户已办数量。</summary>
    public static readonly SqlStatement CountHistoryTodosFilteredSqlServer = new(
        "workflow.todo.count_history_filtered.sqlserver",
        $"""
        SELECT COUNT(1)
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('completed', 'cancelled')
          AND todo.CompletedAtUtc IS NOT NULL
          {TodoListSharedFilterClause}
          AND (@CompletedFromUtc IS NULL OR todo.CompletedAtUtc >= @CompletedFromUtc)
          AND (@CompletedToUtc IS NULL OR todo.CompletedAtUtc <= @CompletedToUtc)
          AND {WorkflowCollaborationListSql.AllowsSqlServer}
        """,
        SqlDataScope.Global);

    public static readonly SqlStatement CountHistoryTodosFilteredMySql = new(
        "workflow.todo.count_history_filtered.mysql",
        $"""
        SELECT COUNT(1)
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('completed', 'cancelled')
          AND todo.CompletedAtUtc IS NOT NULL
          {TodoListSharedFilterClause}
          AND (@CompletedFromUtc IS NULL OR todo.CompletedAtUtc >= @CompletedFromUtc)
          AND (@CompletedToUtc IS NULL OR todo.CompletedAtUtc <= @CompletedToUtc)
          AND {WorkflowCollaborationListSql.AllowsMySql}
        """,
        SqlDataScope.Global);

    internal static readonly SqlStatement CountHistoryTodosFilteredDistributed = new("workflow.todo.count_history_filtered.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(CountHistoryTodosFilteredMySql.Text), SqlDataScope.Global);

    /// <summary>分页查询当前用户已办（SQL Server）。</summary>
    public static readonly SqlStatement PageHistoryTodosFilteredSqlServer = new(
        "workflow.todo.page_history_filtered.sqlserver",
        $"""
        SELECT {TodoListSelectColumns}
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('completed', 'cancelled')
          AND todo.CompletedAtUtc IS NOT NULL
          {TodoListSharedFilterClause}
          AND (@CompletedFromUtc IS NULL OR todo.CompletedAtUtc >= @CompletedFromUtc)
          AND (@CompletedToUtc IS NULL OR todo.CompletedAtUtc <= @CompletedToUtc)
          AND {WorkflowCollaborationListSql.AllowsSqlServer}
        ORDER BY todo.CompletedAtUtc DESC, todo.Id ASC
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY
        """,
        SqlDataScope.Global);

    /// <summary>分页查询当前用户已办（MySQL）。</summary>
    public static readonly SqlStatement PageHistoryTodosFilteredMySql = new(
        "workflow.todo.page_history_filtered.mysql",
        $"""
        SELECT {TodoListSelectColumns}
        {TodoListJoinClause}
        WHERE todo.StatusKey IN ('completed', 'cancelled')
          AND todo.CompletedAtUtc IS NOT NULL
          {TodoListSharedFilterClause}
          AND (@CompletedFromUtc IS NULL OR todo.CompletedAtUtc >= @CompletedFromUtc)
          AND (@CompletedToUtc IS NULL OR todo.CompletedAtUtc <= @CompletedToUtc)
          AND {WorkflowCollaborationListSql.AllowsMySql}
        ORDER BY todo.CompletedAtUtc DESC, todo.Id ASC
        LIMIT @PageSize OFFSET @Offset
        """,
        SqlDataScope.Global);

    internal static readonly SqlStatement PageHistoryTodosFilteredDistributed = new("workflow.todo.page_history_filtered.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(PageHistoryTodosFilteredMySql.Text), SqlDataScope.Global);

    /// <summary>同一往返返回待办总数与当前页。</summary>
    public static readonly SqlStatement PagePendingTodosWithCountSqlServer = new(
        "workflow.todo.page_pending_with_count.sqlserver",
        CountPendingTodosFilteredSqlServer.Text.TrimEnd() + ";\n" + PagePendingTodosFilteredSqlServer.Text,
        SqlDataScope.Global);

    /// <summary>同一往返返回待办总数与当前页。</summary>
    public static readonly SqlStatement PagePendingTodosWithCountMySql = new(
        "workflow.todo.page_pending_with_count.mysql",
        CountPendingTodosFilteredMySql.Text.TrimEnd() + ";\n" + PagePendingTodosFilteredMySql.Text,
        SqlDataScope.Global);

    internal static readonly SqlStatement PagePendingTodosWithCountDistributed = new("workflow.todo.page_pending_with_count.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(PagePendingTodosWithCountMySql.Text), SqlDataScope.Global);

    /// <summary>同一往返返回已办总数与当前页。</summary>
    public static readonly SqlStatement PageHistoryTodosWithCountSqlServer = new(
        "workflow.todo.page_history_with_count.sqlserver",
        CountHistoryTodosFilteredSqlServer.Text.TrimEnd() + ";\n" + PageHistoryTodosFilteredSqlServer.Text,
        SqlDataScope.Global);

    /// <summary>同一往返返回已办总数与当前页。</summary>
    public static readonly SqlStatement PageHistoryTodosWithCountMySql = new(
        "workflow.todo.page_history_with_count.mysql",
        CountHistoryTodosFilteredMySql.Text.TrimEnd() + ";\n" + PageHistoryTodosFilteredMySql.Text,
        SqlDataScope.Global);

    internal static readonly SqlStatement PageHistoryTodosWithCountDistributed = new("workflow.todo.page_history_with_count.distributed",
        WorkflowCollaborationListSql.UseDistributedProof(PageHistoryTodosWithCountMySql.Text), SqlDataScope.Global);
}
