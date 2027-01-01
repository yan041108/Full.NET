-- OceanBase 候选基线，按建表、外键、不可变性保护和初始数据排序。
CREATE TABLE `fn_ai_agent_approval` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信范围',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识',
  `RunId` binary(16) NOT NULL COMMENT '所属运行',
  `OperationId` binary(16) NOT NULL COMMENT '工具操作幂等键',
  `SessionId` binary(16) NOT NULL COMMENT '绑定会话',
  `ToolName` varchar(128) NOT NULL COMMENT '工具名',
  `ToolVersion` int NOT NULL COMMENT '工具版本',
  `ArgumentsHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '参数摘要',
  `ArgumentsProtected` longtext NOT NULL COMMENT '受保护参数 JSON',
  `PolicyVersion` int NOT NULL COMMENT '策略版本',
  `PresentationJson` longtext NOT NULL COMMENT '可读展示 JSON',
  `RequestedBy` binary(16) NOT NULL COMMENT '发起人',
  `ApproverId` binary(16) DEFAULT NULL COMMENT '审批人',
  `DecisionKey` varchar(16) NOT NULL COMMENT '决策键',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期 UTC',
  `ConsumedAtUtc` datetime(6) DEFAULT NULL COMMENT '消费 UTC',
  `Version` bigint NOT NULL COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_agent_approval_Operation` (`OperationId`),
  KEY `IX_fn_ai_agent_approval_Run` (`RunId`,`CreatedAtUtc`),
  CONSTRAINT `CK_fn_ai_agent_approval_DecisionKey` CHECK ((`DecisionKey` in (_utf8mb4'pending',_utf8mb4'approved',_utf8mb4'denied')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 Agent 审批表';
CREATE TABLE `fn_ai_agent_checkpoint` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RunId` binary(16) NOT NULL COMMENT '所属运行',
  `Sequence` bigint NOT NULL COMMENT '检查点序号',
  `FormatVersion` int NOT NULL COMMENT '载荷格式版本',
  `FrameworkVersion` varchar(16) NOT NULL COMMENT '框架版本',
  `DefinitionVersion` int NOT NULL COMMENT '定义版本',
  `PayloadProtected` longtext NOT NULL COMMENT '受保护检查点载荷',
  `Checksum` varchar(64) NOT NULL COMMENT '载荷校验和',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_agent_checkpoint_Sequence` (`RunId`,`Sequence`),
  KEY `IX_fn_ai_agent_checkpoint_CreatedAt` (`CreatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 Agent 检查点表';
CREATE TABLE `fn_ai_agent_delegation` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信范围',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识',
  `GrantorUserId` binary(16) NOT NULL COMMENT '委托人',
  `GranteeUserId` binary(16) NOT NULL COMMENT '被委托人',
  `ToolName` varchar(128) DEFAULT NULL COMMENT '限定工具',
  `PermissionCode` varchar(128) DEFAULT NULL COMMENT '限定权限',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期 UTC',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '撤销 UTC',
  `Version` bigint NOT NULL COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_agent_delegation_Grantee` (`GranteeUserId`,`ExpiresAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 Agent 委托表';
CREATE TABLE `fn_ai_agent_event` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RunId` binary(16) NOT NULL COMMENT '所属运行',
  `Sequence` bigint NOT NULL COMMENT '事件序号',
  `EventType` varchar(64) NOT NULL COMMENT '事件类型',
  `PayloadVersion` int NOT NULL COMMENT '载荷版本',
  `Payload` longtext NOT NULL COMMENT '受控事件载荷',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_agent_event_Sequence` (`RunId`,`Sequence`),
  KEY `IX_fn_ai_agent_event_CreatedAt` (`CreatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 Agent 事件表';
CREATE TABLE `fn_ai_agent_run` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信租户 UUID 或 host',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识',
  `ActorUserId` binary(16) NOT NULL COMMENT '发起用户',
  `SessionId` binary(16) NOT NULL COMMENT '绑定会话',
  `ClientRequestId` binary(16) NOT NULL COMMENT '客户端幂等键',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整请求摘要',
  `DefinitionKey` varchar(64) NOT NULL COMMENT 'Agent 定义键',
  `DefinitionVersion` int NOT NULL COMMENT 'Agent 定义版本',
  `AuthorizationBindingId` binary(16) NOT NULL COMMENT '授权绑定标识',
  `SecurityStamp` varchar(64) NOT NULL COMMENT '冻结安全戳',
  `ActorScope` varchar(64) NOT NULL COMMENT '冻结 Actor 作用域',
  `EffectiveScope` varchar(64) NOT NULL COMMENT '冻结有效作用域',
  `StatusKey` varchar(32) NOT NULL COMMENT '运行状态',
  `BudgetJson` longtext NOT NULL COMMENT '冻结预算 JSON',
  `DeadlineAtUtc` datetime(6) NOT NULL COMMENT '运行截止 UTC',
  `Version` bigint NOT NULL COMMENT '乐观版本',
  `LeaseOwner` varchar(128) DEFAULT NULL COMMENT '租约持有者',
  `LeaseEpoch` bigint NOT NULL COMMENT '租约代次',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约到期 UTC',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  `SessionKind` varchar(32) NOT NULL DEFAULT 'refresh',
  `TraceParent` varchar(55) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '运行创建时的 W3C 上下文；仅作恢复追踪链接',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_agent_run_Client` (`ScopeKey`,`ActorUserId`,`ClientRequestId`),
  KEY `IX_fn_ai_agent_run_CreatedAt` (`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_agent_run_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'queued',_utf8mb4'running',_utf8mb4'completed',_utf8mb4'awaiting_approval',_utf8mb4'authorization_required',_utf8mb4'retry_scheduled',_utf8mb4'reconciliation_required',_utf8mb4'failed',_utf8mb4'cancelled',_utf8mb4'expired')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 Agent 持久运行表';
CREATE TABLE `fn_ai_agent_step` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RunId` binary(16) NOT NULL COMMENT '所属运行',
  `StepKey` varchar(64) NOT NULL COMMENT '步骤键',
  `Attempt` int NOT NULL COMMENT '尝试序号',
  `OperationId` binary(16) NOT NULL COMMENT '操作幂等标识',
  `StatusKey` varchar(16) NOT NULL COMMENT '步骤状态',
  `ModelConfigVersion` int DEFAULT NULL COMMENT '模型配置版本',
  `ToolVersion` int DEFAULT NULL COMMENT '工具版本',
  `PriceVersionId` binary(16) DEFAULT NULL COMMENT '价格版本',
  `InputTokens` bigint DEFAULT NULL COMMENT '输入 Token',
  `OutputTokens` bigint DEFAULT NULL COMMENT '输出 Token',
  `Cost` decimal(20,8) DEFAULT NULL COMMENT '步骤费用',
  `Currency` varchar(3) DEFAULT NULL COMMENT '币种',
  `TraceId` varchar(32) DEFAULT NULL COMMENT '跟踪标识',
  `ArgumentDigest` varchar(64) DEFAULT NULL COMMENT '参数摘要',
  `ErrorCode` varchar(64) DEFAULT NULL COMMENT '错误码',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_agent_step_Attempt` (`RunId`,`StepKey`,`Attempt`),
  UNIQUE KEY `UX_fn_ai_agent_step_Operation` (`OperationId`),
  KEY `IX_fn_ai_agent_step_CreatedAt` (`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_agent_step_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'started',_utf8mb4'committed',_utf8mb4'failed')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 Agent 步骤表';
CREATE TABLE `fn_ai_agent_tool_call` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ActorUserId` binary(16) NOT NULL COMMENT '操作者用户标识',
  `ToolName` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '工具名称',
  `PermissionCode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '权限码',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '状态键',
  `DurationMs` int DEFAULT NULL COMMENT '耗时(毫秒)',
  `InputSummary` varchar(512) NOT NULL COMMENT '输入摘要',
  `OutputSummary` varchar(512) DEFAULT NULL COMMENT '输出摘要',
  `ErrorCode` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '错误码',
  `TraceId` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '追踪标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `RunId` binary(16) DEFAULT NULL COMMENT '所属运行',
  `StepId` binary(16) DEFAULT NULL COMMENT '步骤标识',
  `ArgumentsHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '参数摘要',
  `ApprovalId` binary(16) DEFAULT NULL COMMENT '审批引用',
  `ReceiptId` binary(16) DEFAULT NULL COMMENT '业务回执引用',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_agent_tool_call_CreatedAtUtc` (`CreatedAtUtc` DESC,`Id`),
  KEY `IX_fn_ai_agent_tool_call_TenantId_CreatedAtUtc` (`TenantId`,`CreatedAtUtc` DESC,`Id`),
  KEY `IX_fn_ai_agent_tool_call_ToolName_CreatedAtUtc` (`ToolName`,`CreatedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_ai_agent_tool_call_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'started',_utf8mb4'succeeded',_utf8mb4'failed',_utf8mb4'denied',_utf8mb4'cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能智能体工具调用表';
CREATE TABLE `fn_ai_agent_worker_instance` (
  `InstanceId` binary(16) NOT NULL COMMENT '实例标识',
  `WorkerRole` varchar(32) NOT NULL COMMENT 'Worker 角色键',
  `RuntimeVersion` varchar(16) NOT NULL COMMENT '运行时版本',
  `HostProfile` varchar(128) NOT NULL COMMENT '宿主标识',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '启动 UTC',
  `LastHeartbeatAtUtc` datetime(6) NOT NULL COMMENT '最近心跳 UTC',
  PRIMARY KEY (`InstanceId`),
  KEY `IX_fn_ai_agent_worker_instance_Heartbeat` (`WorkerRole`,`RuntimeVersion`,`LastHeartbeatAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 Agent Worker 实例表';
CREATE TABLE `fn_ai_budget_scope` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信租户 UUID 或 host',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_budget_scope_ScopeKey` (`ScopeKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能预算作用域表';
CREATE TABLE `fn_ai_chat_message` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `SessionId` binary(16) NOT NULL COMMENT '会话标识',
  `RoleKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '角色键',
  `Content` longtext NOT NULL COMMENT '内容',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '状态键',
  `PromptTokens` int DEFAULT NULL COMMENT '提示 Token 数',
  `CompletionTokens` int DEFAULT NULL COMMENT '补全 Token 数',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `IsKnowledgeAnswer` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否携带知识来源依赖',
  `KnowledgeLineage` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin COMMENT '绑定答案消息及可信范围的版本化完整来源依赖',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_chat_message_SessionId_CreatedAtUtc` (`SessionId`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_chat_message_KnowledgeLineage` CHECK ((((`IsKnowledgeAnswer` = 0) and (`KnowledgeLineage` is null)) or ((`IsKnowledgeAnswer` = 1) and ((`KnowledgeLineage` is null) or (length(`KnowledgeLineage`) between 1 and 16384))))),
  CONSTRAINT `CK_fn_ai_chat_message_RoleKey` CHECK ((`RoleKey` in (_utf8mb4'user',_utf8mb4'assistant',_utf8mb4'system'))),
  CONSTRAINT `CK_fn_ai_chat_message_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'streaming',_utf8mb4'completed',_utf8mb4'cancelled',_utf8mb4'failed')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能对话消息表';
CREATE TABLE `fn_ai_chat_session` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `OwnerUserId` binary(16) NOT NULL COMMENT '所有者用户标识',
  `ModelConfigId` binary(16) NOT NULL COMMENT '模型配置标识',
  `ModelName` varchar(128) NOT NULL COMMENT '模型名称',
  `Title` varchar(256) NOT NULL COMMENT '标题',
  `MessageCount` int NOT NULL DEFAULT '0' COMMENT '消息数量',
  `LastMessageAtUtc` datetime(6) DEFAULT NULL COMMENT 'Last Message At(UTC)',
  `IsGenerating` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否正在生成',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `GenerationId` binary(16) DEFAULT NULL COMMENT '当前生成所有权标识',
  `GenerationExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '生成租约到期时间 UTC',
  `GenerationCancellationRequested` tinyint(1) NOT NULL DEFAULT '0' COMMENT '跨实例取消请求标志',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_chat_session_OwnerUserId_UpdatedAtUtc` (`OwnerUserId`,`UpdatedAtUtc` DESC,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能对话会话表';
CREATE TABLE `fn_ai_index_grant` (
  `Id` binary(16) NOT NULL COMMENT '授权逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；宿主为空',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '本模块知识库标识',
  `OwnerUserId` binary(16) NOT NULL COMMENT '原授权所有者标识',
  `ClientRequestId` binary(16) NOT NULL COMMENT '所有者在知识库内的幂等键',
  `KnowledgeBaseVersion` int NOT NULL COMMENT '冻结的知识库及模型批准修订',
  `ModelConfigId` binary(16) NOT NULL COMMENT '原批准向量模型配置',
  `ModelConfigVersion` int NOT NULL COMMENT '原批准模型配置修订',
  `SessionJson` text NOT NULL COMMENT '冻结原交互会话绑定；不包含访问令牌且不可替换',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '原授权到期时间 UTC；不得隐式延长',
  `DocumentLimit` int NOT NULL COMMENT '最多准入任务数；失败及未知不返还',
  `AdmittedDocuments` int NOT NULL COMMENT '已消耗的任务准入次数',
  `InputTokenLimitPerDocument` bigint NOT NULL COMMENT '每任务累计输入预留上限；不是费用硬限',
  `IsRevoked` tinyint(1) NOT NULL COMMENT '是否已由原所有者明确撤销',
  `Version` int NOT NULL COMMENT '准入和撤销共享并发修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '授权创建时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_index_grant_KnowledgeBaseId_OwnerUserId_ClientRequestId` (`KnowledgeBaseId`,`OwnerUserId`,`ClientRequestId`),
  KEY `FK_fn_ai_index_grant_ModelConfigId` (`ModelConfigId`),
  KEY `IX_fn_ai_index_grant_IsRevoked_ExpiresAtUtc_Id` (`IsRevoked`,`ExpiresAtUtc`,`Id`),
  KEY `IX_fn_ai_index_grant_KnowledgeBaseId_OwnerUserId_Id` (`KnowledgeBaseId`,`OwnerUserId`,`Id`),
  CONSTRAINT `CK_fn_ai_index_grant_State` CHECK (((`KnowledgeBaseVersion` >= 1) and (`ModelConfigVersion` >= 1) and (`DocumentLimit` between 1 and 64) and (`AdmittedDocuments` >= 0) and (`AdmittedDocuments` <= `DocumentLimit`) and (`InputTokenLimitPerDocument` between 1 and 1000000) and (`Version` >= 1) and (`IsRevoked` in (0,1)) and (char_length(`SessionJson`) between 1 and 4096)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='所有者原会话的有界增量收费授权；默认关闭且不可接管';
CREATE TABLE `fn_ai_index_grant_item` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '与原授权一致的可信租户；宿主为空',
  `GrantId` binary(16) NOT NULL COMMENT '原增量收费授权标识',
  `TaskId` binary(16) NOT NULL COMMENT '唯一原索引任务标识；禁止接管其他代次',
  `LastBatchOrdinal` int NOT NULL COMMENT '已顺序预留的最后批次序号；初始为负一',
  `ReservedInputTokens` bigint NOT NULL COMMENT '本任务已消耗的输入预留总量；不因未知或失败返还',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_index_grant_item_TaskId` (`TaskId`),
  KEY `IX_fn_ai_index_grant_item_GrantId` (`GrantId`),
  CONSTRAINT `CK_fn_ai_index_grant_item_State` CHECK (((`LastBatchOrdinal` between -(1) and 4095) and (`ReservedInputTokens` between 0 and 1000000)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='增量授权与原索引任务的不可替换绑定及累计输入预留';
CREATE TABLE `fn_ai_knowledge_active_generation` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentId` binary(16) NOT NULL COMMENT '唯一所属文档标识',
  `IndexTaskId` binary(16) NOT NULL COMMENT '唯一已完成索引任务标识',
  `VersionId` binary(16) NOT NULL COMMENT '来源版本标识',
  `PlanHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整文本计划 SHA256 摘要',
  `ManifestHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原始清单字节 SHA256 摘要',
  `ReceiptHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整回执 JSON 字节 SHA256 摘要',
  `ReceiptJson` mediumtext CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '无正文的完整有界批次回执',
  `LeaseToken` binary(16) NOT NULL COMMENT '原完成租约标识，仅用于内部重试',
  `ActivatedAtUtc` datetime(6) NOT NULL COMMENT '激活时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_active_generation_DocumentId` (`DocumentId`),
  UNIQUE KEY `UQ_fn_ai_knowledge_active_generation_IndexTaskId` (`IndexTaskId`),
  KEY `FK_fn_ai_knowledge_active_generation_VersionId` (`VersionId`),
  CONSTRAINT `CK_fn_ai_knowledge_active_generation_Receipt` CHECK (((json_valid(`ReceiptJson`) = 1) and (length(`ReceiptJson`) between 2 and 1048576)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库文档当前完整活动代次及原完成回执';
CREATE TABLE `fn_ai_knowledge_answer_feedback` (
  `Id` binary(16) NOT NULL COMMENT '反馈逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；宿主为空',
  `SessionId` binary(16) NOT NULL COMMENT '本人会话标识',
  `MessageId` binary(16) NOT NULL COMMENT '实际已完成知识答案标识',
  `ActorUserId` binary(16) NOT NULL COMMENT '提交用户标识',
  `RatingKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '固定评价机器码',
  `ReasonKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '固定原因机器码',
  `CitationIdsJson` varchar(512) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '实际答案引用标识数组',
  `LineageHash` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '完整答案依赖 SHA256 摘要',
  `StatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '待审核或已撤回状态',
  `Version` int NOT NULL COMMENT '乐观并发版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_answer_feedback_MessageId` (`MessageId`),
  CONSTRAINT `CK_fn_ai_knowledge_answer_feedback_State` CHECK (((`Version` >= 1) and (json_valid(`CitationIdsJson`) = 1) and (json_type(`CitationIdsJson`) = _utf8mb4'ARRAY') and (((`StatusKey` = _ascii'pending_review') and (length(`StatusKey`) = 14) and (`RatingKey` is not null) and (`ReasonKey` is not null) and (`LineageHash` is not null) and (length(`LineageHash`) = 64) and (not(regexp_like(`LineageHash`,_ascii'[^0-9a-f]'))) and (((`RatingKey` = _ascii'helpful') and (length(`RatingKey`) = 7) and (`ReasonKey` in (_ascii'accurate',_ascii'useful'))) or ((`RatingKey` = _ascii'unhelpful') and (length(`RatingKey`) = 9) and (`ReasonKey` in (_ascii'incomplete',_ascii'unsupported',_ascii'outdated',_ascii'other')))) and (length(`ReasonKey`) = (case `ReasonKey` when _ascii'accurate' then 8 when _ascii'useful' then 6 when _ascii'incomplete' then 10 when _ascii'unsupported' then 11 when _ascii'outdated' then 8 when _ascii'other' then 5 else 0 end))) or ((`StatusKey` = _ascii'withdrawn') and (length(`StatusKey`) = 9) and (`RatingKey` is null) and (`ReasonKey` is null) and (`LineageHash` is null) and (`CitationIdsJson` = _ascii'[]') and (length(`CitationIdsJson`) = 2)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='本人知识答案未审核反馈；撤回清空载荷，删除消息级联清理';
CREATE TABLE `fn_ai_knowledge_answer_observation` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户，Host为空',
  `KnowledgeBaseIdsJson` mediumtext NOT NULL COMMENT '服务器捕获的候选知识库身份，最多八项',
  `Refused` tinyint(1) NOT NULL COMMENT '实际受限回答协议的拒答标记',
  `DurationMs` decimal(20,3) DEFAULT NULL COMMENT '实际收费知识流水线毫秒，未观测为空',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '记录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_answer_observation_Bounds` CHECK (((`DurationMs` is null) or (`DurationMs` between 0 and 86400000)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='实际知识回答结果分类及单调时钟观测，不保存问题或答案';
CREATE TABLE `fn_ai_knowledge_answer_review` (
  `Id` binary(16) NOT NULL COMMENT '审核逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；宿主为空',
  `FeedbackId` binary(16) NOT NULL COMMENT '同模块反馈标识',
  `FeedbackVersion` int NOT NULL COMMENT '本次审核的反馈版本',
  `LineageHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '本次审核的完整来源摘要',
  `ReviewerUserId` binary(16) NOT NULL COMMENT '独立评审者标识',
  `DecisionKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定批准或拒绝机器码',
  `Version` int NOT NULL COMMENT '单调递增审核并发版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_answer_review_FeedbackId` (`FeedbackId`),
  CONSTRAINT `CK_fn_ai_knowledge_answer_review_State` CHECK (((`Version` >= 1) and (`FeedbackVersion` >= 1) and (`DecisionKey` in (_ascii'approved',_ascii'rejected')) and (length(`DecisionKey`) = 8) and (length(`LineageHash`) = 64) and (not(regexp_like(`LineageHash`,_ascii'[^0-9a-f]')))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='独立反馈标签审核；绑定反馈版本与来源，删除反馈级联清理';
CREATE TABLE `fn_ai_knowledge_base` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '所属租户标识',
  `OwnerUserId` binary(16) NOT NULL COMMENT '知识库所有者标识',
  `Name` varchar(200) NOT NULL COMMENT '知识库名称',
  `Description` varchar(2000) DEFAULT NULL COMMENT '知识库描述',
  `IsEnabled` tinyint(1) NOT NULL COMMENT '是否启用',
  `DataClassification` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '数据分类机器码',
  `EmbeddingModelConfigId` binary(16) DEFAULT NULL COMMENT '获批向量模型配置标识',
  `EmbeddingModelVersion` int DEFAULT NULL COMMENT '获批向量模型配置版本',
  `GenerationModelConfigId` binary(16) DEFAULT NULL COMMENT '获批生成模型配置标识',
  `GenerationModelVersion` int DEFAULT NULL COMMENT '获批生成模型配置版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL COMMENT '目录与审批乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_knowledge_base_OwnerScope` (`TenantId`,`OwnerUserId`,`CreatedAtUtc` DESC,`Id` DESC),
  CONSTRAINT `CK_fn_ai_knowledge_base_Classification` CHECK ((`DataClassification` in (_ascii'public',_ascii'internal',_ascii'restricted'))),
  CONSTRAINT `CK_fn_ai_knowledge_base_EmbeddingApproval` CHECK ((((`EmbeddingModelConfigId` is null) and (`EmbeddingModelVersion` is null)) or ((`EmbeddingModelConfigId` is not null) and (`EmbeddingModelVersion` is not null) and (`EmbeddingModelVersion` > 0)))),
  CONSTRAINT `CK_fn_ai_knowledge_base_GenerationApproval` CHECK ((((`GenerationModelConfigId` is null) and (`GenerationModelVersion` is null)) or ((`GenerationModelConfigId` is not null) and (`GenerationModelVersion` is not null) and (`GenerationModelVersion` > 0)))),
  CONSTRAINT `CK_fn_ai_knowledge_base_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='私有知识库目录及模型处理审批';
CREATE TABLE `fn_ai_knowledge_correction_head` (
  `Id` binary(16) NOT NULL COMMENT '文件版本 UUID，作为独立修订头身份',
  `SourceId` binary(16) NOT NULL COMMENT '当前工作台原解析快照',
  `RevisionId` binary(16) DEFAULT NULL COMMENT '当前人工修订，尚未修改时为空',
  `Version` int NOT NULL COMMENT '独立 CAS 版本，首次解析后为零',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '修订头更新时间 UTC',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_correction_head_Bounds` CHECK ((`Version` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='每文件版本的人工修订头，不自动切换发布或重解析结果';
CREATE TABLE `fn_ai_knowledge_correction_preparation` (
  `Id` binary(16) NOT NULL COMMENT '准备任务 UUID v7',
  `VersionId` binary(16) NOT NULL COMMENT '被冻结的原文件版本',
  `DocumentVersion` int NOT NULL COMMENT '入队时文档维护版本',
  `RequestKey` binary(16) NOT NULL COMMENT '客户端原请求重试身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整资源及原会话请求摘要',
  `ActorUserId` binary(16) NOT NULL COMMENT '原交互操作者',
  `SessionId` binary(16) NOT NULL COMMENT '原交互会话，不接受接管',
  `SessionKind` varchar(32) NOT NULL COMMENT '原交互会话类型',
  `SecurityStamp` varchar(128) NOT NULL COMMENT '原会话安全戳，不进入公开响应',
  `ActorScope` varchar(64) NOT NULL COMMENT '原会话声明范围',
  `EffectiveScope` varchar(64) NOT NULL COMMENT '原会话有效范围',
  `StateKey` varchar(16) NOT NULL COMMENT 'queued running completed failed cancelled',
  `AttemptCount` int NOT NULL COMMENT '领取次数，最多三次',
  `LeaseToken` binary(16) DEFAULT NULL COMMENT '当前领取身份',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约到期时间 UTC',
  `ParserRuntimeId` varchar(128) DEFAULT NULL COMMENT '首次领取冻结的服务端解析运行时',
  `SourceId` binary(16) DEFAULT NULL COMMENT '同一事务完成的原解析快照',
  `FailureCode` varchar(96) DEFAULT NULL COMMENT '受控失败机器码',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '入队时间 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近状态变化时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_correction_preparation_VersionId_RequestKey` (`VersionId`,`RequestKey`),
  KEY `IX_fn_ai_knowledge_correction_preparation_StateKey_Leas_e302433e` (`StateKey`,`LeaseExpiresAtUtc`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_correction_preparation_Bounds` CHECK (((`DocumentVersion` > 0) and (`AttemptCount` between 0 and 3) and (`StateKey` in (_utf8mb4'queued',_utf8mb4'running',_utf8mb4'completed',_utf8mb4'failed',_utf8mb4'cancelled')) and (((`StateKey` = _utf8mb4'running') and (`LeaseToken` is not null) and (`LeaseExpiresAtUtc` is not null) and (`ParserRuntimeId` is not null) and (`AttemptCount` > 0)) or ((`StateKey` <> _utf8mb4'running') and (`LeaseToken` is null) and (`LeaseExpiresAtUtc` is null))) and (((`StateKey` = _utf8mb4'completed') and (`SourceId` is not null) and (`ParserRuntimeId` is not null) and (`AttemptCount` > 0)) or ((`StateKey` <> _utf8mb4'completed') and (`SourceId` is null))) and (((`StateKey` in (_utf8mb4'failed',_utf8mb4'cancelled')) and (`FailureCode` is not null)) or ((`StateKey` not in (_utf8mb4'failed',_utf8mb4'cancelled')) and (`FailureCode` is null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='本地校对来源准备队列，仅解析不收费不发布';
CREATE TABLE `fn_ai_knowledge_correction_revision` (
  `Id` binary(16) NOT NULL COMMENT '人工修订 UUID v7',
  `VersionId` binary(16) NOT NULL COMMENT '所属不可变文件版本',
  `SourceId` binary(16) NOT NULL COMMENT '固定原解析快照',
  `ParentId` binary(16) DEFAULT NULL COMMENT '父修订，首次修订为空',
  `RequestKey` binary(16) NOT NULL COMMENT '原保存或恢复请求重试身份',
  `RequestHash` varchar(64) NOT NULL COMMENT '原规范请求摘要',
  `Payload` longblob NOT NULL COMMENT '规范修订线格式，最多十二 MiB',
  `PayloadHash` varchar(64) NOT NULL COMMENT '完整修订载荷摘要',
  `ReasonText` varchar(1000) NOT NULL COMMENT '人工说明，仅授权维护者可读',
  `ActorUserId` binary(16) NOT NULL COMMENT '实际修改者，不接受客户端声明',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '修订创建时间 UTC',
  `DocumentVersion` int NOT NULL COMMENT '提交后的文档维护版本',
  `HeadVersion` int NOT NULL COMMENT '提交后的独立修订头版本',
  `CleanupState` int NOT NULL COMMENT '零可读一清理中二正文已清理',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_correction_revision_VersionId_RequestKey` (`VersionId`,`RequestKey`),
  UNIQUE KEY `UX_fn_ai_knowledge_correction_revision_VersionId_HeadVersion` (`VersionId`,`HeadVersion`),
  CONSTRAINT `CK_fn_ai_knowledge_correction_revision_Bounds` CHECK (((length(`Payload`) <= 12582912) and (`CleanupState` in (0,1,2)) and (`DocumentVersion` > 0) and (`HeadVersion` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='不可变人工校对修订及审计，不直接代表已发布';
CREATE TABLE `fn_ai_knowledge_correction_source` (
  `Id` binary(16) NOT NULL COMMENT '解析快照 UUID v7',
  `VersionId` binary(16) NOT NULL COMMENT '所属不可变文件版本',
  `RequestKey` binary(16) NOT NULL COMMENT '原解析请求重试身份',
  `RequestHash` varchar(64) NOT NULL COMMENT '原规范解析请求摘要',
  `FileHash` varchar(64) NOT NULL COMMENT '原文件完整字节摘要',
  `ParserRuntimeId` varchar(128) NOT NULL COMMENT '服务端冻结的解析运行时',
  `SourceHash` varchar(64) NOT NULL COMMENT '完整解析及运行时共同指纹',
  `OriginalPayload` longblob NOT NULL COMMENT '完整原解析线格式，最多十六 MiB',
  `InitialPayload` longblob NOT NULL COMMENT '初始工作台分块线格式，最多十二 MiB',
  `InitialPayloadHash` varchar(64) NOT NULL COMMENT '初始工作台分块载荷摘要',
  `ActorUserId` binary(16) NOT NULL COMMENT '原解析操作者，不作为授权缓存',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '解析快照创建时间 UTC',
  `CleanupState` int NOT NULL COMMENT '零可读一清理中二正文已清理',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_correction_source_VersionId_RequestKey` (`VersionId`,`RequestKey`),
  KEY `IX_fn_ai_knowledge_correction_source_VersionId_CreatedAtUtc_Id` (`VersionId`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_correction_source_Bounds` CHECK (((length(`OriginalPayload`) <= 16777216) and (length(`InitialPayload`) <= 12582912) and (`CleanupState` in (0,1,2))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='不可变原解析及首次工作台分块快照，不授予来源权限';
CREATE TABLE `fn_ai_knowledge_directory` (
  `Id` binary(16) NOT NULL COMMENT '原文档 UUID v7',
  `FolderId` binary(16) DEFAULT NULL COMMENT '同库组织位置',
  `TagsJson` varchar(8192) NOT NULL COMMENT '规范人工标签不授予权限',
  `ResponsibleUserId` binary(16) DEFAULT NULL COMMENT '当前同库负责人',
  `LastRequestKey` binary(16) NOT NULL COMMENT '最近一次维护重试身份',
  `RequestHash` varchar(64) NOT NULL COMMENT '规范维护请求摘要',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '维护时刻',
  `Version` int NOT NULL COMMENT '独立组织版本',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_knowledge_directory_FolderId` (`FolderId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='与索引版本独立的文档组织信息';
CREATE TABLE `fn_ai_knowledge_document` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库标识',
  `Title` varchar(200) NOT NULL COMMENT '受授权保护的文档标题',
  `Description` varchar(2000) DEFAULT NULL COMMENT '受授权保护的文档描述',
  `IsDeleted` tinyint(1) NOT NULL COMMENT '权威删除状态',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间（UTC）',
  `Version` int NOT NULL COMMENT '文档元数据与授权并发版本',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_knowledge_document_BaseList` (`KnowledgeBaseId`,`IsDeleted`,`CreatedAtUtc` DESC,`Id` DESC),
  CONSTRAINT `CK_fn_ai_knowledge_document_IsDeleted` CHECK ((`IsDeleted` in (0,1))),
  CONSTRAINT `CK_fn_ai_knowledge_document_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库文档草稿及权威删除状态';
CREATE TABLE `fn_ai_knowledge_document_manifest` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键及所属索引任务标识',
  `FormatKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定清单格式版本',
  `PayloadHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整清单载荷 SHA256 摘要',
  `Payload` mediumblob NOT NULL COMMENT '包含完整解析策略、正文及原生来源坐标的有界计划',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_document_manifest_Corrections` CHECK ((((`FormatKey` = _ascii'knowledge-document-manifest-v1') and (length(`FormatKey`) = 30) and (length(`Payload`) between 8 and 16777215)) or ((`FormatKey` = _ascii'knowledge-docx-manifest-v1') and (length(`FormatKey`) = 26) and (length(`Payload`) between 8 and 8388608)) or ((`FormatKey` = _ascii'knowledge-correction-manifest-v1') and (length(`FormatKey`) = 32) and (length(`Payload`) between 8 and 16777215))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库索引任务不可替换的完整多格式解析计划';
CREATE TABLE `fn_ai_knowledge_document_member` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档标识',
  `UserId` binary(16) NOT NULL COMMENT '获授权用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_document_member_DocUser` (`DocumentId`,`UserId`),
  KEY `IX_fn_ai_knowledge_document_member_UserDoc` (`UserId`,`DocumentId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库文档独立明确用户授权';
CREATE TABLE `fn_ai_knowledge_document_org` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档标识',
  `OrganizationUnitId` binary(16) NOT NULL COMMENT '获授权机构标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_document_org_DocUnit` (`DocumentId`,`OrganizationUnitId`),
  KEY `IX_fn_ai_knowledge_document_org_UnitDoc` (`OrganizationUnitId`,`DocumentId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档机构授予';
CREATE TABLE `fn_ai_knowledge_document_role` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档标识',
  `RoleId` binary(16) NOT NULL COMMENT '获授权角色标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_document_role_DocRole` (`DocumentId`,`RoleId`),
  KEY `IX_fn_ai_knowledge_document_role_RoleDoc` (`RoleId`,`DocumentId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档角色授予';
CREATE TABLE `fn_ai_knowledge_evaluation_approval` (
  `Id` binary(16) NOT NULL COMMENT '审核 UUID v7',
  `SetId` binary(16) NOT NULL COMMENT '所属评估集',
  `RevisionId` binary(16) NOT NULL COMMENT '明确审核的不可变修订',
  `ReviewerUserId` binary(16) NOT NULL COMMENT '独立审核操作者',
  `DecisionKey` varchar(16) NOT NULL COMMENT 'approved 或 withdrawn，不代表模型已执行',
  `RequestKey` binary(16) NOT NULL COMMENT '审核幂等请求 UUID v7',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '绑定原头与审核人的请求摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '审核时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_approval_SetId_RequestKey` (`SetId`,`RequestKey`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_approval_Bounds` CHECK ((`DecisionKey` in (_utf8mb4'approved',_utf8mb4'withdrawn')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='准确冻结修订的独立审核追加记录';
CREATE TABLE `fn_ai_knowledge_evaluation_case` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `RunId` binary(16) NOT NULL COMMENT '所属实际运行',
  `SampleId` binary(16) NOT NULL COMMENT '原冻结集合样例',
  `Sequence` int NOT NULL COMMENT '从零开始的样例顺序',
  `Version` int NOT NULL COMMENT '并发版本',
  `StateKey` varchar(16) NOT NULL COMMENT 'not_run/running/succeeded/failed/unknown/skipped',
  `ReasonCode` varchar(128) DEFAULT NULL COMMENT '安全机器原因码',
  `ExecutionToken` binary(16) DEFAULT NULL COMMENT '本次领取令牌；终态不重新领取',
  `CloseRequestKey` binary(16) DEFAULT NULL COMMENT '明确关闭未知的原请求身份',
  `CloseRequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '明确关闭未知的原请求摘要',
  `RequestKey` binary(16) DEFAULT NULL COMMENT '原执行或跳过请求身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '原执行请求摘要',
  `ResultJson` mediumtext COMMENT '实际输出的闭合协议',
  `ResultHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '原实际输出摘要',
  `DurationMs` decimal(20,3) DEFAULT NULL COMMENT '单调时钟实际测量，缺失为空',
  `StartedAtUtc` datetime(6) DEFAULT NULL COMMENT '实际领取时间',
  `FinishedAtUtc` datetime(6) DEFAULT NULL COMMENT '实际结束时间',
  `ReviewId` binary(16) DEFAULT NULL COMMENT '当前追加人工判断',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '记录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_case_RunId_Sequence` (`RunId`,`Sequence`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_case_RunId_SampleId` (`RunId`,`SampleId`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_case_Bounds` CHECK (((`Sequence` >= 0) and (`Sequence` < 8) and (`Version` > 0) and (`StateKey` in (_utf8mb4'not_run',_utf8mb4'running',_utf8mb4'succeeded',_utf8mb4'failed',_utf8mb4'unknown',_utf8mb4'skipped')) and ((`DurationMs` is null) or (`DurationMs` between 0 and 86400000))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='实际样例状态与原结果，失败和跳过保留在分母';
CREATE TABLE `fn_ai_knowledge_evaluation_case_review` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `RunId` binary(16) NOT NULL COMMENT '所属运行',
  `CaseId` binary(16) NOT NULL COMMENT '准确样例',
  `ResultHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '被判断的实际输出摘要',
  `ReviewerUserId` binary(16) NOT NULL COMMENT '人工判断者',
  `BaselineSupports` tinyint(1) NOT NULL COMMENT '基线证据是否支持人工参考答案',
  `CandidateSupports` tinyint(1) NOT NULL COMMENT '候选证据是否支持人工参考答案',
  `RequestKey` binary(16) NOT NULL COMMENT '原人工判断请求身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '人工确认与版本摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '记录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_case_review_CaseId_RequestKey` (`CaseId`,`RequestKey`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_case_review_Bounds` CHECK ((1 = 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='准确实际结果的追加人工证据支持判断，不是模型评分';
CREATE TABLE `fn_ai_knowledge_evaluation_operation` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `RunId` binary(16) NOT NULL COMMENT '所属运行',
  `CaseId` binary(16) NOT NULL COMMENT '所属样例',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '服务器捕获的所属知识库',
  `TenantId` binary(16) DEFAULT NULL COMMENT '原可信租户，Host为空',
  `StageKey` varchar(48) NOT NULL COMMENT '服务器闭合阶段标识',
  `ModelConfigId` binary(16) NOT NULL COMMENT '该阶段批准模型',
  `ModelConfigVersion` int NOT NULL COMMENT '该阶段准确模型版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '记录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_operation_CaseId_StageKey` (`CaseId`,`StageKey`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_operation_Bounds` CHECK ((`ModelConfigVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='真实阶段原操作身份与运行及知识库显式归属，禁止按时间猜测';
CREATE TABLE `fn_ai_knowledge_evaluation_revision` (
  `Id` binary(16) NOT NULL COMMENT '修订 UUID v7',
  `SetId` binary(16) NOT NULL COMMENT '所属评估集',
  `RevisionNo` int NOT NULL COMMENT '从一开始的修订次序',
  `RequestKey` binary(16) NOT NULL COMMENT '本次追加的幂等请求 UUID v7',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '绑定原头和操作者的请求摘要',
  `ContentJson` mediumtext NOT NULL COMMENT '人工脱敏正文及显式草稿或冻结状态',
  `ContentHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '正文与该修订来源摘要',
  `SourceJson` mediumtext NOT NULL COMMENT '该修订不可变累计来源和贡献者足迹',
  `SourceHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '该修订来源摘要',
  `EditorUserId` binary(16) NOT NULL COMMENT '该修订编辑者，不能批准自身正文',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '修订创建时间 UTC',
  `RestoredFromRevisionId` binary(16) DEFAULT NULL COMMENT '明确恢复的本评估集历史修订',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_revision_SetId_RequestKey` (`SetId`,`RequestKey`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_revision_SetId_RevisionNo` (`SetId`,`RevisionNo`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_revision_Bounds` CHECK ((`RevisionNo` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工脱敏评估不可变修订，仅追加不覆盖';
CREATE TABLE `fn_ai_knowledge_evaluation_run` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户，Host为空',
  `StrategyId` binary(16) NOT NULL COMMENT '准确策略根',
  `StrategyRevisionId` binary(16) NOT NULL COMMENT '不可替换策略版本',
  `CreatedById` binary(16) NOT NULL COMMENT '运行原操作者',
  `SessionId` binary(16) NOT NULL COMMENT '执行必须复核的原交互会话',
  `RequestKey` binary(16) NOT NULL COMMENT '创建运行原请求身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原运行创建摘要',
  `PlanJson` mediumtext NOT NULL COMMENT '调用前冻结的全样例和全部阶段身份',
  `PlanHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原操作计划摘要',
  `Version` int NOT NULL COMMENT '运行并发版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '记录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_run_KnowledgeBaseId_RequestKey` (`KnowledgeBaseId`,`RequestKey`),
  KEY `IX_fn_ai_knowledge_evaluation_run_KnowledgeBaseId_Id` (`KnowledgeBaseId`,`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_run_Bounds` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='绑定原会话和原操作计划的评估运行，不自动重派';
CREATE TABLE `fn_ai_knowledge_evaluation_set` (
  `Id` binary(16) NOT NULL COMMENT '评估集 UUID v7',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；NULL 表示 Host',
  `CreatedById` binary(16) NOT NULL COMMENT '原始创建者',
  `RequestKey` binary(16) NOT NULL COMMENT '创建幂等请求 UUID v7',
  `CreateHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '创建请求与操作者完整摘要',
  `HeadRevisionId` binary(16) NOT NULL COMMENT '当前不可变修订',
  `HeadRevisionNo` int NOT NULL COMMENT '当前修订序号',
  `Version` int NOT NULL COMMENT '根乐观并发版本，批准也递增',
  `FootprintJson` mediumtext NOT NULL COMMENT '累计完整来源与正文贡献者，禁止清空',
  `FootprintHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '累计来源规范 JSON 摘要',
  `ApprovalId` binary(16) DEFAULT NULL COMMENT '当前修订最近独立审核记录',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_set_KnowledgeBaseId_RequestKey` (`KnowledgeBaseId`,`RequestKey`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_set_Bounds` CHECK (((`HeadRevisionNo` > 0) and (`Version` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库评估集根，当前头与累计不可降级来源';
CREATE TABLE `fn_ai_knowledge_evaluation_strategy` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户，Host为空',
  `CreatedById` binary(16) NOT NULL COMMENT '策略原创建者',
  `Name` varchar(160) NOT NULL COMMENT '人工命名',
  `HeadRevisionId` binary(16) NOT NULL COMMENT '当前不可变策略版本',
  `HeadRevisionNo` int NOT NULL COMMENT '当前策略版本序号',
  `Version` int NOT NULL COMMENT '根并发版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '记录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_knowledge_evaluation_strategy_KnowledgeBaseId_Id` (`KnowledgeBaseId`,`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_strategy_Bounds` CHECK (((`HeadRevisionNo` > 0) and (`Version` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识评估策略根；只追加不可变版本';
CREATE TABLE `fn_ai_knowledge_evaluation_strategy_revision` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `StrategyId` binary(16) NOT NULL COMMENT '所属策略根',
  `RevisionNo` int NOT NULL COMMENT '策略版本次序',
  `RequestKey` binary(16) NOT NULL COMMENT '原追加请求身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '绑定操作者和输入的请求摘要',
  `DefinitionJson` mediumtext NOT NULL COMMENT '闭合策略和完整输入定义',
  `DefinitionHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '规范定义摘要',
  `CreatedById` binary(16) NOT NULL COMMENT '本版创建者',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '记录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_strategy_revision_Strateg_0eeedec4` (`StrategyId`,`RevisionNo`),
  UNIQUE KEY `UX_fn_ai_knowledge_evaluation_strategy_revision_Strateg_3bfcea7d` (`StrategyId`,`RequestKey`),
  CONSTRAINT `CK_fn_ai_knowledge_evaluation_strategy_revision_Bounds` CHECK ((`RevisionNo` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='准确批准集合与完整来源的不可变策略版本';
CREATE TABLE `fn_ai_knowledge_faq` (
  `Id` binary(16) NOT NULL COMMENT 'FAQ UUID v7',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库',
  `ReservedDocumentId` binary(16) NOT NULL COMMENT '预留文档 UUID v7，草稿阶段不物化文档',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；NULL 表示 Host',
  `CreatedById` binary(16) NOT NULL COMMENT '原始创建者',
  `CreateRequestKey` binary(16) NOT NULL COMMENT '创建幂等请求 UUID v7',
  `CreateHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '创建请求完整摘要',
  `OriginKey` varchar(32) NOT NULL COMMENT 'independent、document_derived、faq_derived 或 feedback_derived，来源不可修改',
  `Basis` varchar(1024) DEFAULT NULL COMMENT '独立编写依据，派生内容必须为空',
  `SourceJson` mediumtext NOT NULL COMMENT '服务器冻结的完整文档来源协议',
  `SourceHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '不可变原始来源摘要',
  `HeadRevisionId` binary(16) NOT NULL COMMENT '当前草稿修订身份',
  `HeadVersion` int NOT NULL COMMENT '草稿头乐观并发版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  `PublicationId` binary(16) DEFAULT NULL COMMENT '当前发布身份；与正式发布头同事务推进',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_faq_ReservedDocumentId` (`ReservedDocumentId`),
  UNIQUE KEY `UX_fn_ai_knowledge_faq_KnowledgeBaseId_CreateRequestKey` (`KnowledgeBaseId`,`CreateRequestKey`),
  CONSTRAINT `CK_fn_ai_knowledge_faq_Bounds` CHECK (((`HeadVersion` > 0) and (((`OriginKey` = _utf8mb4'independent') and (`Basis` is not null)) or ((`OriginKey` in (_utf8mb4'document_derived',_utf8mb4'faq_derived',_utf8mb4'feedback_derived')) and (`Basis` is null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='标准问答草稿根，不可变原始来源与预留文档身份';
CREATE TABLE `fn_ai_knowledge_faq_query` (
  `Id` binary(16) NOT NULL COMMENT '问法占用 UUID v7',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库',
  `FaqId` binary(16) NOT NULL COMMENT '拥有当前问法的 FAQ',
  `QueryHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '版本一规范化完整问法摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '占用创建时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_faq_query_KnowledgeBaseId_QueryHash` (`KnowledgeBaseId`,`QueryHash`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='当前发布 FAQ 问法的库内唯一占用；撤销或替换在同一事务释放';
CREATE TABLE `fn_ai_knowledge_faq_release` (
  `Id` binary(16) NOT NULL COMMENT '同一 AI 发布身份 UUID v7',
  `FaqId` binary(16) NOT NULL COMMENT '所属 FAQ',
  `RevisionId` binary(16) NOT NULL COMMENT '冻结审核修订',
  `VersionId` binary(16) NOT NULL COMMENT '冻结完整索引知识版本',
  `SourceHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整原始来源摘要',
  `ContentHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '审核修订内容摘要',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '发布申请完整请求摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='FAQ 审核发布绑定与普通发布协议隔离，指针原子推进';
CREATE TABLE `fn_ai_knowledge_faq_revision` (
  `Id` binary(16) NOT NULL COMMENT '修订 UUID v7',
  `FaqId` binary(16) NOT NULL COMMENT '所属 FAQ',
  `RevisionNo` int NOT NULL COMMENT '从一开始的修订次序',
  `RequestKey` binary(16) NOT NULL COMMENT '本次修改幂等请求 UUID v7',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '绑定操作与原头的完整请求摘要',
  `ContentJson` mediumtext NOT NULL COMMENT '冻结问题同义问法答案分类及有效期',
  `ContentHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '绑定正文和原始来源的摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '修订创建时间 UTC',
  `RestoredFromRevisionId` binary(16) DEFAULT NULL COMMENT '恢复时引用的本 FAQ 历史修订',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_faq_revision_FaqId_RequestKey` (`FaqId`,`RequestKey`),
  UNIQUE KEY `UX_fn_ai_knowledge_faq_revision_FaqId_RevisionNo` (`FaqId`,`RevisionNo`),
  CONSTRAINT `CK_fn_ai_knowledge_faq_revision_Bounds` CHECK ((`RevisionNo` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='标准问答不可变草稿修订；仅追加不更新';
CREATE TABLE `fn_ai_knowledge_faq_source` (
  `Id` binary(16) NOT NULL COMMENT '索引知识版本 UUID v7',
  `FaqId` binary(16) NOT NULL COMMENT '所属 FAQ',
  `RevisionId` binary(16) NOT NULL COMMENT '准确不可变 FAQ 修订',
  `RevisionHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '修订正文及原始来源摘要',
  `SourceHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '不可变完整来源摘要',
  `DataClassification` varchar(32) NOT NULL COMMENT '当前来源交集最严格数据分类',
  `KnowledgeBaseVersion` int NOT NULL COMMENT '首次索引批准的知识库版本',
  `ModelConfigId` binary(16) NOT NULL COMMENT '首次索引批准的模型身份',
  `ModelConfigVersion` int NOT NULL COMMENT '首次索引批准的模型版本',
  `ModelFingerprint` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '包含目的地和受保护凭据的完整模型摘要',
  `BodyText` mediumtext NOT NULL COMMENT '服务器确定性生成的修订索引文本',
  `BodyHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'UTF-8 索引文本摘要',
  `SizeBytes` bigint NOT NULL COMMENT '索引文本 UTF-8 字节数',
  `RequestKey` binary(16) NOT NULL COMMENT '索引准入幂等请求 UUID v7',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '冻结修订头和明确收费确认的请求摘要',
  `ActorUserId` binary(16) NOT NULL COMMENT '首次请求可信主体',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_faq_source_RevisionId` (`RevisionId`),
  UNIQUE KEY `UX_fn_ai_knowledge_faq_source_FaqId_RequestKey` (`FaqId`,`RequestKey`),
  CONSTRAINT `CK_fn_ai_knowledge_faq_source_Bounds` CHECK (((`SizeBytes` between 1 and 131072) and (length(`BodyText`) <= 131072) and (`KnowledgeBaseVersion` > 0) and (`ModelConfigVersion` > 0) and (`DataClassification` in (_utf8mb4'public',_utf8mb4'internal',_utf8mb4'restricted'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='FAQ 不可变修订的数据库索引来源，无文件或普通导入凭证';
CREATE TABLE `fn_ai_knowledge_folder` (
  `Id` binary(16) NOT NULL COMMENT '文件夹 UUID v7',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '原知识库',
  `ParentId` binary(16) DEFAULT NULL COMMENT '同库父文件夹',
  `Name` varchar(200) NOT NULL COMMENT '人工名称',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时刻',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '维护时刻',
  `Version` int NOT NULL COMMENT '乐观并发版本',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_knowledge_folder_KnowledgeBaseId_ParentId` (`KnowledgeBaseId`,`ParentId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='仅组织内容不继承授权的库内文件夹';
CREATE TABLE `fn_ai_knowledge_generation` (
  `Id` binary(16) NOT NULL COMMENT '原索引任务 UUID v7',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档',
  `VersionId` binary(16) NOT NULL COMMENT '不可变文件版本',
  `PlanHash` varchar(64) NOT NULL COMMENT '规划摘要',
  `ManifestHash` varchar(64) NOT NULL COMMENT '清单摘要',
  `ReceiptHash` varchar(64) NOT NULL COMMENT '完整回执摘要',
  `ReceiptJson` longtext NOT NULL COMMENT '有界完整计量回执',
  `LeaseToken` binary(16) NOT NULL COMMENT '原完成租约身份',
  `ActivatedAtUtc` datetime(6) NOT NULL COMMENT '完成时刻',
  `CleanupState` int NOT NULL COMMENT '零可读一清理中二已清理',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_knowledge_generation_DocumentId_VersionId` (`DocumentId`,`VersionId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='完整索引代次与清理状态';
CREATE TABLE `fn_ai_knowledge_import` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档标识',
  `VersionId` binary(16) NOT NULL COMMENT '预先生成的版本标识',
  `RequestKey` binary(16) NOT NULL COMMENT '文档内稳定重试键',
  `ExpectedDocumentVersion` int NOT NULL COMMENT '请求预期文档并发版本',
  `OriginalFileName` varchar(255) NOT NULL COMMENT '安全来源文件名',
  `ContentType` varchar(128) NOT NULL COMMENT '经校验的内容类型',
  `ContentHash` varchar(64) NOT NULL COMMENT '重试匹配内容摘要',
  `SizeBytes` bigint NOT NULL COMMENT '重试匹配实际字节数',
  `ActorUserId` binary(16) NOT NULL COMMENT '授权上传主体',
  `FileId` binary(16) DEFAULT NULL COMMENT '已上传待绑定文件',
  `StateKey` varchar(32) NOT NULL COMMENT '持久化导入阶段',
  `FailureCode` varchar(160) DEFAULT NULL COMMENT '稳定失败码',
  `LeaseToken` binary(16) DEFAULT NULL COMMENT '有界执行租约令牌',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间（UTC）',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间（UTC）',
  `ParsingPolicyKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL DEFAULT 'default' COMMENT '导入时冻结的解析策略键，参与重试身份与索引计划摘要',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_import_DocRequest` (`DocumentId`,`RequestKey`),
  UNIQUE KEY `UQ_fn_ai_knowledge_import_Version` (`VersionId`),
  KEY `IX_fn_ai_knowledge_import_DocState` (`DocumentId`,`StateKey`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_import_Lease` CHECK ((((`LeaseToken` is null) and (`LeaseExpiresAtUtc` is null)) or ((`LeaseToken` is not null) and (`LeaseExpiresAtUtc` is not null)))),
  CONSTRAINT `CK_fn_ai_knowledge_import_Size` CHECK (((`SizeBytes` > 0) and (`SizeBytes` <= 8388608))),
  CONSTRAINT `CK_fn_ai_knowledge_import_State` CHECK ((`StateKey` in (_utf8mb4'awaiting_upload',_utf8mb4'file_uploaded',_utf8mb4'pending_confirmation',_utf8mb4'completed',_utf8mb4'cleanup_pending',_utf8mb4'failed'))),
  CONSTRAINT `CK_fn_ai_knowledge_import_Version` CHECK ((`ExpectedDocumentVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库持久化导入及文件补偿日志';
CREATE TABLE `fn_ai_knowledge_index_batch` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键及预算操作标识',
  `IndexTaskId` binary(16) NOT NULL COMMENT '所属索引任务代次',
  `BatchOrdinal` int NOT NULL COMMENT '任务内零起始批次号',
  `RequestHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整预算请求指纹',
  `InputCount` int NOT NULL COMMENT '批次输入数量',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_index_batch_IndexTaskId_BatchOrdinal` (`IndexTaskId`,`BatchOrdinal`),
  CONSTRAINT `CK_fn_ai_knowledge_index_batch_Bounds` CHECK (((`BatchOrdinal` >= 0) and (`BatchOrdinal` <= 4095) and (`InputCount` >= 1) and (`InputCount` <= 16)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库索引批次与稳定预算操作身份';
CREATE TABLE `fn_ai_knowledge_index_change` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的 UUID v7 主键',
  `DocumentId` binary(16) NOT NULL COMMENT 'AI 文档标识；每个文档只保留最新来源意图',
  `VersionId` binary(16) NOT NULL COMMENT '最新已确认的不可变文件版本标识',
  `VersionNumber` int NOT NULL COMMENT '单调递增的文件版本序号；重复和乱序消费不得回退',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '首次创建增量意图的 UTC 时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最新来源意图更新的 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_index_change_Document` (`DocumentId`),
  CONSTRAINT `CK_fn_ai_knowledge_index_change_Version` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='最新确认来源的增量索引意图；执行仍需当前会话授权';
CREATE TABLE `fn_ai_knowledge_index_session` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `IndexTaskId` binary(16) NOT NULL COMMENT '所属索引任务代次',
  `ActorUserId` binary(16) NOT NULL COMMENT '冻结执行者标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户标识',
  `SessionId` binary(16) NOT NULL COMMENT '原后台会话标识',
  `SessionKind` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '后台会话种类',
  `SecurityStamp` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '冻结安全戳',
  `ActorScope` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原会话执行者范围',
  `EffectiveScope` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原会话有效范围',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_index_session_IndexTaskId` (`IndexTaskId`),
  CONSTRAINT `CK_fn_ai_knowledge_index_session_SessionKind` CHECK ((`SessionKind` in (_utf8mb4'refresh',_utf8mb4'oidc-application')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库索引任务不可替换的会话绑定';
CREATE TABLE `fn_ai_knowledge_index_task` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键及索引任务代次',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档标识',
  `VersionId` binary(16) NOT NULL COMMENT '不可变来源文件版本标识',
  `DocumentVersion` int NOT NULL COMMENT '预期文档并发版本',
  `KnowledgeBaseVersion` int NOT NULL COMMENT '预期目录与授权版本',
  `ModelConfigId` binary(16) NOT NULL COMMENT '获批向量模型配置标识',
  `ModelConfigVersion` int NOT NULL COMMENT '获批精确模型配置版本',
  `StateKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '持久化索引阶段',
  `AttemptCount` int NOT NULL COMMENT '当前人工重试周期内领取次数',
  `FailureCode` varchar(160) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '稳定失败码',
  `LeaseToken` binary(16) DEFAULT NULL COMMENT '当前执行者租约令牌',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间（UTC）',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间（UTC）',
  `Generation` int NOT NULL DEFAULT '0' COMMENT '同一来源快照内的单调重建代次；既有任务为零',
  `RebuildRequestId` binary(16) DEFAULT NULL COMMENT '文档内幂等重建请求键；不是任务主键',
  `RebuildPreviousTaskId` binary(16) DEFAULT NULL COMMENT '显式重建时预期的上一任务；保留原任务与费用历史',
  `CorrectionSourceId` binary(16) DEFAULT NULL COMMENT '冻结的人工修订原解析 UUID，自动解析为空',
  `CorrectionRevisionId` binary(16) DEFAULT NULL COMMENT '冻结的人工修订 UUID，自动解析为空',
  `CorrectionHeadVersion` int DEFAULT NULL COMMENT '入队时冻结的人工修订头版本',
  `CorrectionSourceHash` varchar(64) DEFAULT NULL COMMENT '冻结的原解析及运行时共同指纹',
  `CorrectionPayloadHash` varchar(64) DEFAULT NULL COMMENT '冻结的规范人工修订载荷摘要',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_index_task_SourceGeneration` (`VersionId`,`DocumentVersion`,`KnowledgeBaseVersion`,`Generation`),
  UNIQUE KEY `UX_fn_ai_knowledge_index_task_RebuildRequest` (`DocumentId`,`RebuildRequestId`),
  KEY `IX_fn_ai_knowledge_index_task_StateTime` (`StateKey`,`LeaseExpiresAtUtc`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_index_task_Attempt` CHECK (((`AttemptCount` >= 0) and (`AttemptCount` <= 3))),
  CONSTRAINT `CK_fn_ai_knowledge_index_task_Correction` CHECK ((((`CorrectionSourceId` is null) and (`CorrectionRevisionId` is null) and (`CorrectionHeadVersion` is null) and (`CorrectionSourceHash` is null) and (`CorrectionPayloadHash` is null)) or ((`CorrectionSourceId` is not null) and (`CorrectionRevisionId` is not null) and (`CorrectionHeadVersion` is not null) and (`CorrectionHeadVersion` > 0) and (`CorrectionSourceHash` is not null) and (`CorrectionPayloadHash` is not null) and (char_length(`CorrectionSourceHash`) = 64) and (char_length(`CorrectionPayloadHash`) = 64)))),
  CONSTRAINT `CK_fn_ai_knowledge_index_task_Generation` CHECK ((((`Generation` = 0) and (`RebuildRequestId` is null) and (`RebuildPreviousTaskId` is null)) or ((`Generation` > 0) and (`RebuildRequestId` is not null) and (`RebuildPreviousTaskId` is not null) and (`RebuildPreviousTaskId` <> `Id`)))),
  CONSTRAINT `CK_fn_ai_knowledge_index_task_Lease` CHECK ((((`StateKey` = _ascii'running') and (`LeaseToken` is not null) and (`LeaseExpiresAtUtc` is not null)) or ((`StateKey` <> _ascii'running') and (`LeaseToken` is null) and (`LeaseExpiresAtUtc` is null)))),
  CONSTRAINT `CK_fn_ai_knowledge_index_task_Lifecycle` CHECK ((`StateKey` in (_ascii'queued',_ascii'running',_ascii'failed',_ascii'cancelled',_ascii'completed'))),
  CONSTRAINT `CK_fn_ai_knowledge_index_task_Versions` CHECK (((`DocumentVersion` > 0) and (`KnowledgeBaseVersion` > 0) and (`ModelConfigVersion` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库索引任务及有界执行租约';
CREATE TABLE `fn_ai_knowledge_index_vector` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键及所属预算批次标识',
  `ProviderKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '冻结模型提供程序键',
  `ModelId` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '冻结模型标识',
  `Dimensions` int NOT NULL COMMENT '向量维度',
  `FormatKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定向量格式版本',
  `DistanceKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定余弦距离规则',
  `PayloadHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整载荷 SHA256 摘要',
  `Payload` mediumblob NOT NULL COMMENT '由完整清单绑定的有界来源区间及小端向量载荷',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_index_vector_CorrectionFormats` CHECK (((`Dimensions` in (1536,3072)) and (`DistanceKey` = _ascii'cosine') and (length(`DistanceKey`) = 6) and (length(`Payload`) between 8 and 524288) and (((`FormatKey` = _ascii'knowledge-vector-batch-v1') and (length(`FormatKey`) = 25)) or ((`FormatKey` = _ascii'knowledge-pdf-vector-batch-v1') and (length(`FormatKey`) = 29)) or ((`FormatKey` = _ascii'knowledge-docx-vector-batch-v1') and (length(`FormatKey`) = 30)) or ((`FormatKey` = _ascii'knowledge-document-vector-batch-v1') and (length(`FormatKey`) = 34)) or ((`FormatKey` = _ascii'knowledge-correction-vector-v1') and (length(`FormatKey`) = 30)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库已结算文本及多格式向量批次派生数据';
CREATE TABLE `fn_ai_knowledge_member` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库标识',
  `UserId` binary(16) NOT NULL COMMENT '获授权用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_member_BaseUser` (`KnowledgeBaseId`,`UserId`),
  KEY `IX_fn_ai_knowledge_member_UserBase` (`UserId`,`KnowledgeBaseId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库明确成员授权';
CREATE TABLE `fn_ai_knowledge_org` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库标识',
  `OrganizationUnitId` binary(16) NOT NULL COMMENT '获授权机构标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_org_BaseUnit` (`KnowledgeBaseId`,`OrganizationUnitId`),
  KEY `IX_fn_ai_knowledge_org_UnitBase` (`OrganizationUnitId`,`KnowledgeBaseId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库机构授予';
CREATE TABLE `fn_ai_knowledge_publication` (
  `Id` binary(16) NOT NULL COMMENT '发布提案 UUID v7',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档',
  `GenerationId` binary(16) NOT NULL COMMENT '固定完整代次',
  `VersionId` binary(16) NOT NULL COMMENT '固定文件版本',
  `RequestKey` binary(16) NOT NULL COMMENT '原创建重试身份',
  `ActorUserId` binary(16) NOT NULL COMMENT '原维护主体',
  `SessionId` binary(16) NOT NULL COMMENT '原登录会话',
  `SessionKind` varchar(32) NOT NULL COMMENT '受信会话种类',
  `SecurityStamp` varchar(128) NOT NULL COMMENT '原安全戳',
  `ActorScope` varchar(32) NOT NULL COMMENT '原主体范围',
  `EffectiveScope` varchar(160) NOT NULL COMMENT '原生效范围',
  `SnapshotJson` longtext NOT NULL COMMENT '冻结来源与发布策略',
  `SnapshotHash` varchar(64) NOT NULL COMMENT '冻结策略摘要',
  `StateKey` varchar(32) NOT NULL COMMENT '待审核批准拒绝已发布',
  `EffectiveFromUtc` datetime(6) NOT NULL COMMENT '生效起点',
  `EffectiveToUtc` datetime(6) NOT NULL COMMENT '失效终点',
  `ExpectedHeadVersion` int NOT NULL COMMENT '审核绑定发布头版本',
  `DocumentVersion` int NOT NULL COMMENT '审核绑定当前维护版本',
  `KnowledgeBaseVersion` int NOT NULL COMMENT '审核绑定目录策略版本',
  `ReviewerUserId` binary(16) DEFAULT NULL COMMENT '独立审核主体',
  `ReviewedAtUtc` datetime(6) DEFAULT NULL COMMENT '人工决定时刻',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时刻',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最后推进时刻',
  `Version` int NOT NULL COMMENT '审核并发版本',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_knowledge_publication_DocumentId_RequestKey` (`DocumentId`,`RequestKey`),
  KEY `IX_fn_ai_knowledge_publication_DocumentId_CreatedAtUtc` (`DocumentId`,`CreatedAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='冻结发布审核提案与不可变内容证明';
CREATE TABLE `fn_ai_knowledge_publication_event` (
  `Id` binary(16) NOT NULL COMMENT '事件 UUID v7',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档',
  `PublicationId` binary(16) NOT NULL COMMENT '原发布身份',
  `ActorUserId` binary(16) NOT NULL COMMENT '当前动作主体',
  `SessionId` binary(16) NOT NULL COMMENT '原受信会话',
  `ActionKey` varchar(32) NOT NULL COMMENT '稳定动作码',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时刻',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='发布治理不可变动作审计';
CREATE TABLE `fn_ai_knowledge_publication_head` (
  `Id` binary(16) NOT NULL COMMENT '原文档 UUID v7',
  `PublicationId` binary(16) DEFAULT NULL COMMENT '当前发布提案下架为空',
  `Version` int NOT NULL COMMENT '发布切换并发版本',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '切换时刻',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='永久发布头与原子并发版本';
CREATE TABLE `fn_ai_knowledge_read_lease` (
  `Id` binary(16) NOT NULL COMMENT '读取租约 UUID v7',
  `GenerationId` binary(16) NOT NULL COMMENT '被保护完整代次',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户空为平台',
  `ActorUserId` binary(16) NOT NULL COMMENT '已授权读取主体',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '不可延长的读取期限',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '取得时刻',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_knowledge_read_lease_GenerationId_ExpiresAtUtc` (`GenerationId`,`ExpiresAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='有界代次读取保护不缓存授权';
CREATE TABLE `fn_ai_knowledge_role` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `KnowledgeBaseId` binary(16) NOT NULL COMMENT '所属知识库标识',
  `RoleId` binary(16) NOT NULL COMMENT '获授权角色标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_role_BaseRole` (`KnowledgeBaseId`,`RoleId`),
  KEY `IX_fn_ai_knowledge_role_RoleBase` (`RoleId`,`KnowledgeBaseId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库角色授予';
CREATE TABLE `fn_ai_knowledge_text_manifest` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键及所属索引任务标识',
  `FormatKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定清单格式版本',
  `PayloadHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整清单载荷 SHA256 摘要',
  `Payload` mediumblob NOT NULL COMMENT '不含正文的完整有界文本或PDF批次清单',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_ai_knowledge_text_manifest_Formats` CHECK (((((`FormatKey` = _ascii'knowledge-text-manifest-v1') and (length(`FormatKey`) = 26)) or ((`FormatKey` = _ascii'knowledge-pdf-manifest-v1') and (length(`FormatKey`) = 25))) and (length(`Payload`) between 8 and 131072)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库索引任务不可替换的完整文本或PDF计划';
CREATE TABLE `fn_ai_knowledge_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentId` binary(16) NOT NULL COMMENT '所属文档标识',
  `FileId` binary(16) DEFAULT NULL COMMENT '真实 Files 引用；FAQ 数据库修订时为空',
  `VersionNumber` int NOT NULL COMMENT '文档内连续文件版本号',
  `OriginalFileName` varchar(255) NOT NULL COMMENT '安全来源文件名',
  `ContentType` varchar(128) NOT NULL COMMENT '经校验的内容类型',
  `ContentHash` varchar(64) NOT NULL COMMENT '实际内容 SHA-256',
  `SizeBytes` bigint NOT NULL COMMENT '实际内容字节数',
  `UploadedByUserId` binary(16) NOT NULL COMMENT '上传主体标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间（UTC）',
  `ParsingPolicyKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL DEFAULT 'default' COMMENT '导入时冻结的解析策略键，参与重试身份与索引计划摘要',
  `FaqRevisionId` binary(16) DEFAULT NULL COMMENT 'FAQ 修订来源；与 FileId 二选一',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_ai_knowledge_version_DocNumber` (`DocumentId`,`VersionNumber`),
  KEY `IX_fn_ai_knowledge_version_DocList` (`DocumentId`,`CreatedAtUtc` DESC,`Id` DESC),
  CONSTRAINT `CK_fn_ai_knowledge_version_Number` CHECK ((`VersionNumber` > 0)),
  CONSTRAINT `CK_fn_ai_knowledge_version_Size` CHECK (((`SizeBytes` > 0) and (`SizeBytes` <= 8388608))),
  CONSTRAINT `CK_fn_ai_knowledge_version_SourceKind` CHECK ((((`FileId` is not null) and (`FaqRevisionId` is null)) or ((`FileId` is null) and (`FaqRevisionId` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='知识库不可变文件版本';
CREATE TABLE `fn_ai_mcp_remote_connection` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信租户 UUID 或 host',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识',
  `ConnectionKey` varchar(64) NOT NULL COMMENT '连接键',
  `DisplayName` varchar(128) NOT NULL COMMENT '显示名称',
  `EndpointUrl` varchar(512) NOT NULL COMMENT '远端端点',
  `ServiceTokenProtected` longtext NOT NULL COMMENT '受保护服务凭据',
  `OAuthScopesJson` longtext COMMENT 'OAuth 作用域 JSON',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_mcp_remote_connection_Key` (`ScopeKey`,`ConnectionKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 MCP 远端连接表';
CREATE TABLE `fn_ai_mcp_remote_tool_approval` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ConnectionId` binary(16) NOT NULL COMMENT '所属连接',
  `LocalToolName` varchar(160) NOT NULL COMMENT '本地工具名',
  `RemoteToolName` varchar(128) NOT NULL COMMENT '远端工具名',
  `ToolVersion` int NOT NULL COMMENT '工具版本',
  `InputSchemaJson` longtext NOT NULL COMMENT '输入 Schema JSON',
  `InputSchemaHash` varchar(64) NOT NULL COMMENT 'Schema 摘要',
  `SideEffectKey` varchar(16) NOT NULL COMMENT '副作用键',
  `PermissionCode` varchar(128) NOT NULL COMMENT '权限码',
  `ApprovalStatusKey` varchar(32) NOT NULL COMMENT '批准状态',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_mcp_remote_tool_approval_Local` (`ConnectionId`,`LocalToolName`),
  CONSTRAINT `CK_fn_ai_mcp_remote_tool_approval_ApprovalStatusKey` CHECK ((`ApprovalStatusKey` in (_utf8mb4'approved',_utf8mb4'disabled_drift',_utf8mb4'pending'))),
  CONSTRAINT `CK_fn_ai_mcp_remote_tool_approval_SideEffectKey` CHECK ((`SideEffectKey` in (_utf8mb4'none',_utf8mb4'read')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能 MCP 远端工具批准表';
CREATE TABLE `fn_ai_model_config` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `ProviderKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '存储提供程序键',
  `EndpointBaseUrl` varchar(512) NOT NULL COMMENT '接口基础地址',
  `ModelId` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '模型标识',
  `ApiKeyProtected` longtext COMMENT '受保护的 API 密钥',
  `OrganizationId` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '组织标识',
  `IsDefault` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否默认',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `LastTestedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Last Tested At(UTC)',
  `LastTestStatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '最近一次探测状态键',
  `LastTestMessage` varchar(512) DEFAULT NULL COMMENT '最近一次探测消息',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_model_config_IsEnabled_Name` (`IsEnabled`,`Name`,`Id`),
  KEY `IX_fn_ai_model_config_TenantId` (`TenantId`,`Name`,`Id`),
  CONSTRAINT `CK_fn_ai_model_config_LastTestStatusKey` CHECK (((`LastTestStatusKey` is null) or (`LastTestStatusKey` in (_utf8mb4'succeeded',_utf8mb4'failed')))),
  CONSTRAINT `CK_fn_ai_model_config_ProviderKey` CHECK ((`ProviderKey` in (_utf8mb4'openai_compatible',_utf8mb4'ollama')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能模型配置表';
CREATE TABLE `fn_ai_model_price` (
  `Id` binary(16) NOT NULL COMMENT '价格版本标识',
  `ModelConfigId` binary(16) NOT NULL COMMENT '所属模型配置',
  `ProviderKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '提供程序键',
  `ModelId` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '供应商模型名称',
  `Currency` varchar(3) NOT NULL COMMENT '价格币种',
  `InputPerMillion` decimal(20,8) NOT NULL COMMENT '每百万普通输入 Token 单价',
  `OutputPerMillion` decimal(20,8) NOT NULL COMMENT '每百万输出 Token 单价',
  `CachedInputPerMillion` decimal(20,8) NOT NULL COMMENT '每百万缓存输入 Token 单价',
  `ValidFromUtc` datetime(6) NOT NULL COMMENT '价格生效 UTC 时间',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_model_price_ModelVersion` (`ModelConfigId`,`ValidFromUtc`,`Id`),
  CONSTRAINT `CK_fn_ai_model_price_Rates` CHECK (((`InputPerMillion` between 0 and 1000000) and (`OutputPerMillion` between 0 and 1000000) and (`CachedInputPerMillion` between 0 and `InputPerMillion`)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能模型价格版本表';
CREATE TABLE `fn_ai_operation_budget` (
  `Id` binary(16) NOT NULL COMMENT '操作幂等标识',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信租户 UUID 或 host',
  `RunId` binary(16) DEFAULT NULL COMMENT '可空持久运行标识',
  `ModelConfigId` binary(16) NOT NULL COMMENT '模型配置标识',
  `ProviderKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '调用时提供程序键',
  `ModelId` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '调用时模型名称',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整请求绑定摘要',
  `QuotaMonthKey` varchar(7) NOT NULL COMMENT '原预留 UTC 月份',
  `ReservedTokens` bigint NOT NULL COMMENT '保守预留 Token',
  `ReservedCost` decimal(20,8) DEFAULT NULL COMMENT '预留费用且未知为空',
  `Currency` varchar(3) DEFAULT NULL COMMENT '固化价格币种',
  `PriceVersionId` binary(16) DEFAULT NULL COMMENT '固化价格版本',
  `InputPerMillion` decimal(20,8) DEFAULT NULL COMMENT '固化普通输入单价',
  `OutputPerMillion` decimal(20,8) DEFAULT NULL COMMENT '固化输出单价',
  `CachedInputPerMillion` decimal(20,8) DEFAULT NULL COMMENT '固化缓存输入单价',
  `ChargedTokens` bigint NOT NULL COMMENT '当前保守或已知 Token',
  `ChargedCost` decimal(20,8) DEFAULT NULL COMMENT '当前费用且未知为空',
  `InputTokens` bigint DEFAULT NULL COMMENT '已知普通及缓存输入 Token',
  `OutputTokens` bigint DEFAULT NULL COMMENT '已知输出 Token',
  `CachedInputTokens` bigint DEFAULT NULL COMMENT '已知缓存输入 Token',
  `UsageStatus` varchar(16) NOT NULL COMMENT 'reserved unknown known 计量状态',
  `Outcome` varchar(16) NOT NULL COMMENT '模型调用结果',
  `LegacyTracked` tinyint(1) NOT NULL COMMENT '是否占用兼容租户配额',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '预留创建 UTC 时间',
  `SettledAtUtc` datetime(6) DEFAULT NULL COMMENT '最近回执 UTC 时间',
  `TraceId` varchar(32) DEFAULT NULL COMMENT '受控跟踪标识',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ai_operation_budget_Month` (`ScopeKey`,`QuotaMonthKey`),
  KEY `IX_fn_ai_operation_budget_Run` (`ScopeKey`,`RunId`),
  CONSTRAINT `CK_fn_ai_operation_budget_Tokens` CHECK (((`ReservedTokens` > 0) and (`ChargedTokens` >= 0) and ((`InputTokens` is null) or (`InputTokens` >= 0)) and ((`OutputTokens` is null) or (`OutputTokens` >= 0)) and ((`CachedInputTokens` is null) or ((`CachedInputTokens` >= 0) and (`CachedInputTokens` <= `InputTokens`))))),
  CONSTRAINT `CK_fn_ai_operation_budget_Usage` CHECK (((`UsageStatus` in (_utf8mb4'reserved',_utf8mb4'unknown',_utf8mb4'known')) and (`Outcome` in (_utf8mb4'pending',_utf8mb4'succeeded',_utf8mb4'failed',_utf8mb4'cancelled'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能操作预算账本表';
CREATE TABLE `fn_ai_prompt` (
  `Id` binary(16) NOT NULL COMMENT '目录逻辑主键',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信宿主 host 或租户 UUID 规范串',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；宿主为空',
  `OwnerUserId` binary(16) NOT NULL COMMENT '目录创建者；不构成额外授权',
  `ClientRequestId` binary(16) NOT NULL COMMENT '创建者在作用域内的幂等键',
  `CreateHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '首版请求的规范载荷摘要',
  `Name` varchar(128) COLLATE utf8mb4_bin NOT NULL COMMENT '目录显示名称',
  `Revision` int NOT NULL COMMENT '目录并发修订号',
  `LastVersion` int NOT NULL COMMENT '最后追加的不可变版本号',
  `ActiveVersionId` binary(16) DEFAULT NULL COMMENT '显式发布版本；停用或未发布时为空',
  `Epoch` int NOT NULL COMMENT '停用撤销代次；重新发布不会恢复旧代次',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '目录创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_prompt_ScopeKey_OwnerUserId_ClientRequestId` (`ScopeKey`,`OwnerUserId`,`ClientRequestId`),
  UNIQUE KEY `UX_fn_ai_prompt_ScopeKey_Id` (`ScopeKey`,`Id`),
  KEY `IX_fn_ai_prompt_ScopeKey_CreatedAtUtc_Id` (`ScopeKey`,`CreatedAtUtc` DESC,`Id`),
  KEY `FK_fn_ai_prompt_ScopeKey_Id_ActiveVersionId` (`ScopeKey`,`Id`,`ActiveVersionId`),
  CONSTRAINT `CK_fn_ai_prompt_State` CHECK (((`Revision` >= 1) and (`LastVersion` >= 1) and (`Revision` >= `LastVersion`) and (`Epoch` >= 0) and (((`TenantId` is null) and (`ScopeKey` = _utf8mb4'host') and (length(`ScopeKey`) = 4)) or ((`TenantId` is not null) and (`ScopeKey` = lower(hex(`TenantId`))) and (length(`ScopeKey`) = 32))) and (length(`CreateHash`) = 64) and (not(regexp_like(`CreateHash`,_utf8mb4'[^0-9a-f]')))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='当前作用域的 Prompt 目录与发布指针；停用代次撤销旧运行';
CREATE TABLE `fn_ai_prompt_version` (
  `Id` binary(16) NOT NULL COMMENT '不可变版本逻辑主键',
  `PromptId` binary(16) NOT NULL COMMENT '所属 AI 目录',
  `ScopeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '与所属目录相同的可信作用域',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；宿主为空',
  `Version` int NOT NULL COMMENT '目录内不可变版本号',
  `FormatVersion` int NOT NULL COMMENT '闭合纯文本策略协议版本',
  `BodyJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '源生成规范正文；固定文本 Schema、零工具及无检索',
  `ModelConfigVersion` int NOT NULL COMMENT '草稿创建时绑定的模型配置修订号',
  `ProviderKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '绑定的提供程序稳定键',
  `ModelId` varchar(256) COLLATE utf8mb4_bin NOT NULL COMMENT '绑定的模型稳定标识',
  `BodyHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整规范正文和模型身份的 SHA256 摘要',
  `WasPublished` tinyint NOT NULL COMMENT '是否曾经显式发布；不因停用清除',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '版本创建者',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '版本创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_prompt_version_PromptId_Version` (`PromptId`,`Version`),
  UNIQUE KEY `UX_fn_ai_prompt_version_ScopeKey_PromptId_Id` (`ScopeKey`,`PromptId`,`Id`),
  CONSTRAINT `CK_fn_ai_prompt_version_State` CHECK (((`Version` >= 1) and (`FormatVersion` = 1) and (`ModelConfigVersion` >= 1) and (((`TenantId` is null) and (`ScopeKey` = _utf8mb4'host') and (length(`ScopeKey`) = 4)) or ((`TenantId` is not null) and (`ScopeKey` = lower(hex(`TenantId`))) and (length(`ScopeKey`) = 32))) and (length(`BodyHash`) = 64) and (not(regexp_like(`BodyHash`,_utf8mb4'[^0-9a-f]'))) and (json_valid(`BodyJson`) = 1) and (`WasPublished` in (0,1))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='不可变纯文本 Prompt 正文与模型身份；首次发布标记不改写正文';
CREATE TABLE `fn_ai_quota_reservation` (
  `Id` binary(16) NOT NULL COMMENT '生成预留 UUID v7 标识',
  `TenantId` binary(16) NOT NULL COMMENT '配额所属租户',
  `QuotaMonthKey` varchar(7) NOT NULL COMMENT '预留所属 UTC 月份',
  `ReservedTokens` bigint NOT NULL COMMENT '已占用的保守 Token 预算',
  `IsSettled` tinyint(1) NOT NULL COMMENT '是否已领取结算权',
  `ActualTokens` bigint DEFAULT NULL COMMENT '完整提供程序计量，未知时为空',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '预留创建时间 UTC',
  `SettledAtUtc` datetime(6) DEFAULT NULL COMMENT '结算完成时间 UTC',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_ai_quota_reservation_Tokens` CHECK (((`ReservedTokens` > 0) and ((`ActualTokens` is null) or (`ActualTokens` >= 0))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户 AI 用量预留与一次性结算凭据';
CREATE TABLE `fn_ai_schedule_completion_intent` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户，Host为空',
  `ScopeKey` varchar(32) NOT NULL COMMENT '可信范围唯一键',
  `OwnerUserId` binary(16) NOT NULL COMMENT '原运行主体',
  `RunId` binary(16) NOT NULL COMMENT '真实静态运行身份',
  `OperationId` binary(16) NOT NULL COMMENT '原写节点稳定操作身份',
  `RequestJson` mediumtext NOT NULL COMMENT '服务器冻结原会话与准确批准参数，不公开返回',
  `ScheduleId` binary(16) NOT NULL COMMENT '不可变准确日程目标，原操作唯一占用',
  `ExpectedVersion` int NOT NULL COMMENT '原操作准确pending版本，未知不得换新操作',
  `RequestDigest` char(64) NOT NULL COMMENT '不可变原请求摘要',
  `Outcome` varchar(16) NOT NULL COMMENT 'accepted或unknown或接收方completed或rejected',
  `ReceiptJson` mediumtext COMMENT '准确Calendar原操作回执，尚未确认时为空',
  `Version` int NOT NULL COMMENT '意图结果乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '意图提交UTC时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '结果核对UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_schedule_completion_intent_Operation` (`ScopeKey`,`OperationId`),
  UNIQUE KEY `UX_fn_ai_schedule_completion_intent_Target` (`ScopeKey`,`ScheduleId`,`ExpectedVersion`),
  CONSTRAINT `CK_fn_ai_schedule_completion_intent_Bounds` CHECK (((`Version` > 0) and (`ExpectedVersion` > 0) and (`ExpectedVersion` < 2147483647) and (((`Outcome` in (_utf8mb4'accepted',_utf8mb4'unknown')) and (`ReceiptJson` is null)) or ((`Outcome` in (_utf8mb4'completed',_utf8mb4'rejected')) and (`ReceiptJson` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='独立批准消费与不可变发送意图，同AI Outbox原子提交';
CREATE TABLE `fn_ai_tenant_quota` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `MonthlyTokenLimit` bigint DEFAULT NULL COMMENT '每月 Token 上限',
  `MonthlyRequestLimit` bigint DEFAULT NULL COMMENT '每月请求上限',
  `UsedTokensThisMonth` bigint NOT NULL DEFAULT '0' COMMENT '本月已用 Token 数',
  `UsedRequestsThisMonth` bigint NOT NULL DEFAULT '0' COMMENT '本月已用请求数',
  `QuotaMonthKey` varchar(7) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '配额月份键',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ai_tenant_quota_TenantId` (`TenantId`),
  CONSTRAINT `CK_fn_ai_tenant_quota_MonthlyRequestLimit` CHECK (((`MonthlyRequestLimit` is null) or (`MonthlyRequestLimit` >= 0))),
  CONSTRAINT `CK_fn_ai_tenant_quota_MonthlyTokenLimit` CHECK (((`MonthlyTokenLimit` is null) or (`MonthlyTokenLimit` >= 0))),
  CONSTRAINT `CK_fn_ai_tenant_quota_UsedRequestsThisMonth` CHECK ((`UsedRequestsThisMonth` >= 0)),
  CONSTRAINT `CK_fn_ai_tenant_quota_UsedTokensThisMonth` CHECK ((`UsedTokensThisMonth` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人工智能租户配额表';
CREATE TABLE `fn_auditing_access_log` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `HttpMethod` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'HTTP 方法',
  `RequestPath` varchar(512) NOT NULL COMMENT '请求路径',
  `StatusCode` int NOT NULL COMMENT 'HTTP 状态码',
  `DurationMs` int NOT NULL COMMENT '耗时(毫秒)',
  `UserId` binary(16) DEFAULT NULL COMMENT '用户标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `TraceId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪标识',
  `ClientIpFingerprint` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '客户端 IP 指纹',
  `IsAuthenticated` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否已认证',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_auditing_access_log_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_auditing_access_log_UserId_OccurredAtUtc` (`UserId`,`OccurredAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='审计访问日志表';
CREATE TABLE `fn_auditing_details_cleanup_state` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `StateKey` tinyint unsigned NOT NULL COMMENT '唯一状态键；固定为1',
  `LastSuccessfulCleanupAtUtc` datetime(6) NOT NULL COMMENT '最近成功清理并检查积压的时间(UTC)',
  `OldestExpiredAtUtc` datetime(6) DEFAULT NULL COMMENT '检查时最早未清理详情的到期时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_auditing_details_cleanup_state_StateKey` (`StateKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='操作详情清理共享检查点';
CREATE TABLE `fn_auditing_exception_log` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `ExceptionType` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '异常类型',
  `Message` varchar(1024) NOT NULL COMMENT '消息文本',
  `StackTrace` varchar(4000) DEFAULT NULL COMMENT '堆栈跟踪',
  `HttpMethod` varchar(16) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT 'HTTP 方法',
  `RequestPath` varchar(512) DEFAULT NULL COMMENT '请求路径',
  `UserId` binary(16) DEFAULT NULL COMMENT '用户标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `TraceId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪标识',
  `ClientIpFingerprint` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '客户端 IP 指纹',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_auditing_exception_log_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_auditing_exception_log_ExceptionType_OccurredAtUtc` (`ExceptionType`,`OccurredAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='审计异常日志表';
CREATE TABLE `fn_auditing_operation_log` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `ActionKey` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `HttpMethod` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'HTTP 方法',
  `RequestPath` varchar(512) NOT NULL COMMENT '请求路径',
  `StatusCode` int NOT NULL COMMENT 'HTTP 状态码',
  `DurationMs` int NOT NULL COMMENT '耗时(毫秒)',
  `Succeeded` tinyint(1) NOT NULL COMMENT '是否成功',
  `UserId` binary(16) DEFAULT NULL COMMENT '用户标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `TraceId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪标识',
  `ClientIpFingerprint` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '客户端 IP 指纹',
  `PermissionCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '权限码',
  `ContextJson` text COMMENT '版本化且受限的操作详情 JSON',
  `DetailsExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '操作详情绝对到期时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_auditing_operation_log_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_auditing_operation_log_UserId_OccurredAtUtc` (`UserId`,`OccurredAtUtc`),
  KEY `IX_fn_auditing_operation_log_ActionKey_OccurredAtUtc` (`ActionKey`,`OccurredAtUtc`),
  KEY `IX_fn_auditing_operation_log_DetailsExpiresAtUtc_Id` (`DetailsExpiresAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='审计操作日志表';
CREATE TABLE `fn_auditing_outbound_call` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `ProviderKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '存储提供程序键',
  `OperationKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `DestinationHostCategory` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '目标主机类别',
  `StatusCode` int NOT NULL COMMENT 'HTTP 状态码',
  `Succeeded` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否成功',
  `DurationMs` int NOT NULL COMMENT '耗时(毫秒)',
  `RetryCount` int NOT NULL DEFAULT '0' COMMENT '重试次数',
  `TraceId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪标识',
  `SafeErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '安全错误码',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `UserId` binary(16) DEFAULT NULL COMMENT '用户标识',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_auditing_outbound_call_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_auditing_outbound_call_ProviderKey_OccurredAtUtc` (`ProviderKey`,`OccurredAtUtc`),
  CONSTRAINT `CK_fn_auditing_outbound_call_DurationMs` CHECK ((`DurationMs` >= 0)),
  CONSTRAINT `CK_fn_auditing_outbound_call_RetryCount` CHECK ((`RetryCount` >= 0)),
  CONSTRAINT `CK_fn_auditing_outbound_call_StatusCode` CHECK ((`StatusCode` between 0 and 999))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='审计出站调用表';
CREATE TABLE `fn_calendar_personal_schedule` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `OwnerUserId` binary(16) NOT NULL COMMENT '所属用户标识',
  `Content` varchar(256) NOT NULL COMMENT '日程内容',
  `StartAtUtc` datetime(6) NOT NULL COMMENT '开始时间(UTC)',
  `EndAtUtc` datetime(6) NOT NULL COMMENT '结束时间(UTC)',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_calendar_personal_schedule_OwnerStartAtUtc` (`OwnerUserId`,`StartAtUtc`,`Id`),
  CONSTRAINT `CK_fn_calendar_personal_schedule_TimeRange` CHECK ((`EndAtUtc` >= `StartAtUtc`))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='用户个人日程表';
CREATE TABLE `fn_calendar_schedule_completion` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户，Host为空',
  `ScopeKey` varchar(32) NOT NULL COMMENT '可信范围唯一键',
  `OwnerUserId` binary(16) NOT NULL COMMENT '原操作本人主体',
  `RunId` binary(16) NOT NULL COMMENT '真实AI运行身份',
  `OperationId` binary(16) NOT NULL COMMENT '原写节点稳定操作身份',
  `ScheduleId` binary(16) NOT NULL COMMENT '准确个人日程身份，无跨模块外键',
  `ExpectedVersion` int NOT NULL COMMENT '原批准pending版本',
  `RequestDigest` char(64) NOT NULL COMMENT '不可更换原请求摘要',
  `Outcome` varchar(16) NOT NULL COMMENT 'completed或rejected实际事实',
  `Reason` varchar(48) DEFAULT NULL COMMENT '安全拒绝原因',
  `ActualVersion` int DEFAULT NULL COMMENT '成功CAS后的准确版本，拒绝为空',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '本操作实际完成UTC时间',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '原操作回执提交UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_calendar_schedule_completion_Operation` (`ScopeKey`,`OperationId`),
  CONSTRAINT `CK_fn_calendar_schedule_completion_Bounds` CHECK (((`ExpectedVersion` > 0) and (`ExpectedVersion` < 2147483647) and (((`Outcome` = _utf8mb4'completed') and (`Reason` is null) and (`ActualVersion` is not null) and (`ActualVersion` = (`ExpectedVersion` + 1)) and (`CompletedAtUtc` is not null)) or ((`Outcome` = _utf8mb4'rejected') and (`Reason` is not null) and (`Reason` in (_utf8mb4'authorization_unavailable',_utf8mb4'intent_expired',_utf8mb4'target_changed')) and (`ActualVersion` is null) and (`CompletedAtUtc` is null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='本人日程原操作Inbox及准确接收方回执，不保存日程正文';
CREATE TABLE `fn_codegeneration_run` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TemplateId` binary(16) DEFAULT NULL COMMENT '模板标识',
  `TemplateVersion` bigint DEFAULT NULL COMMENT '模板版本',
  `SourceApplyRunId` binary(16) DEFAULT NULL COMMENT '来源应用运行标识',
  `SucceededRollbackSourceApplyRunId` binary(16) GENERATED ALWAYS AS ((case when ((`OperationKind` = _ascii'rollback') and (`Status` = _ascii'succeeded')) then `SourceApplyRunId` else NULL end)) STORED COMMENT '成功回滚来源应用运行标识',
  `OperationKind` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作类型',
  `Status` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `ModuleKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '模块键',
  `EntityKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '实体键',
  `SchemaSha256` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT 'Schema SHA256',
  `ArtifactCount` int NOT NULL COMMENT '产物数量',
  `ManifestSha256` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '清单 SHA256',
  `ErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '错误码',
  `RequestedByUserId` binary(16) NOT NULL COMMENT '请求人用户标识',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '开始时间(UTC)',
  `FinishedAtUtc` datetime(6) NOT NULL COMMENT '结束时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_codegeneration_run_SucceededRollbackSourceApplyRunId` (`SucceededRollbackSourceApplyRunId`),
  KEY `IX_fn_codegeneration_run_StatusStarted` (`Status`,`StartedAtUtc` DESC,`Id`),
  KEY `IX_fn_codegeneration_run_SourceApplyRunId` (`SourceApplyRunId`),
  CONSTRAINT `CK_fn_codegeneration_run_ApplyTemplate` CHECK ((((`OperationKind` in (_ascii'preview',_ascii'apply')) and (`SourceApplyRunId` is null) and ((`OperationKind` = _ascii'apply') or (`Status` <> _ascii'running'))) or ((`OperationKind` = _ascii'rollback') and (`SourceApplyRunId` is not null) and (`TemplateId` is null) and (`TemplateVersion` is null)))),
  CONSTRAINT `CK_fn_codegeneration_run_Operation` CHECK ((`OperationKind` in (_ascii'preview',_ascii'apply',_ascii'rollback'))),
  CONSTRAINT `CK_fn_codegeneration_run_Outcome` CHECK (((((`Status` in (_utf8mb4'running',_utf8mb4'succeeded')) or ((`OperationKind` = _utf8mb4'apply') and (`Status` = _utf8mb4'failed'))) and (`ModuleKey` is not null) and (`EntityKey` is not null) and (`SchemaSha256` is not null) and regexp_like(`SchemaSha256`,_utf8mb4'^[0-9a-f]{64}$') and (((`OperationKind` in (_utf8mb4'preview',_utf8mb4'apply')) and (`ArtifactCount` > 0)) or ((`OperationKind` = _utf8mb4'rollback') and (`ArtifactCount` >= 0))) and (`ManifestSha256` is not null) and regexp_like(`ManifestSha256`,_utf8mb4'^[0-9a-f]{64}$') and (((`Status` <> _utf8mb4'failed') and (`ErrorCode` is null)) or ((`Status` = _utf8mb4'failed') and (`ErrorCode` is not null) and (char_length(`ErrorCode`) > 0)))) or ((`Status` = _utf8mb4'failed') and (`ModuleKey` is null) and (`EntityKey` is null) and (`SchemaSha256` is null) and (`ArtifactCount` = 0) and (`ManifestSha256` is null) and (`ErrorCode` is not null) and (char_length(`ErrorCode`) > 0)))),
  CONSTRAINT `CK_fn_codegeneration_run_Status` CHECK ((`Status` in (_ascii'running',_ascii'succeeded',_ascii'failed'))),
  CONSTRAINT `CK_fn_codegeneration_run_Template` CHECK ((((`TemplateId` is null) and (`TemplateVersion` is null)) or ((`TemplateId` is not null) and (`TemplateVersion` is not null) and (`TemplateVersion` > 0)))),
  CONSTRAINT `CK_fn_codegeneration_run_Time` CHECK ((`FinishedAtUtc` >= `StartedAtUtc`))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='代码生成运行表';
CREATE TABLE `fn_codegeneration_run_archive` (
  `Id` binary(16) NOT NULL COMMENT '与生成运行相同的应用 UUID v7',
  `SchemaJson` longtext NOT NULL COMMENT '当次规范 Schema，包含冻结关系输入',
  `SchemaSha256` varchar(64) NOT NULL COMMENT '规范 Schema 摘要',
  `GeneratorVersion` varchar(64) NOT NULL COMMENT '生成器版本',
  `ManifestSha256` varchar(64) NOT NULL COMMENT '当次产物或完整工作区清单摘要',
  `ZipSha256` varchar(64) NOT NULL COMMENT '保存的精确 zip 字节摘要',
  `FileName` varchar(256) NOT NULL COMMENT '鉴权下载的安全文件名',
  `ByteLength` bigint NOT NULL COMMENT '原始 zip 字节数',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '冻结的到期时刻，到期只删除包',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='代码生成不可变下载包元数据及独立保留期限';
CREATE TABLE `fn_codegeneration_template` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `SchemaJson` json NOT NULL,
  `SchemaSha256` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'Schema SHA256',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `DeletedAtUtc` datetime(6) DEFAULT NULL COMMENT '删除时间(UTC)',
  `DeletedByUserId` binary(16) DEFAULT NULL COMMENT '删除人用户标识',
  `IsDeleted` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否已软删除',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_codegeneration_template_ActiveUpdatedCreated` (`IsDeleted`,`UpdatedAtUtc` DESC,`CreatedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_codegeneration_template_DeleteAudit` CHECK ((((`IsDeleted` = false) and (`DeletedAtUtc` is null) and (`DeletedByUserId` is null)) or ((`IsDeleted` = true) and (`DeletedAtUtc` is not null) and (`DeletedByUserId` is not null)))),
  CONSTRAINT `CK_fn_codegeneration_template_SchemaSha256` CHECK (((char_length(`SchemaSha256`) = 64) and regexp_like(`SchemaSha256`,_ascii'^[0-9a-f]{64}$'))),
  CONSTRAINT `CK_fn_codegeneration_template_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='代码生成模板表';
CREATE TABLE `fn_cryptography_key` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `KeyKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '密钥键',
  `DisplayName` varchar(200) NOT NULL COMMENT '展示名称',
  `Description` varchar(1000) DEFAULT NULL COMMENT '说明',
  `Algorithm` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '算法',
  `Purpose` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '用途',
  `PublicKeyHex` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '公钥十六进制',
  `PublicKeyFingerprint` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '公钥指纹',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `SortOrder` int NOT NULL DEFAULT '0' COMMENT '排序',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_cryptography_key_KeyKey` (`KeyKey`),
  KEY `IX_fn_cryptography_key_SortOrder` (`SortOrder`,`KeyKey`),
  CONSTRAINT `CK_fn_cryptography_key_Status` CHECK ((`Status` in (_utf8mb4'active',_utf8mb4'retired')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='国密密钥目录表';
CREATE TABLE `fn_dataapproval_cmd_receipt` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7回执标识',
  `RequestId` binary(16) NOT NULL COMMENT '本模块拥有的审批请求',
  `InstanceId` binary(16) NOT NULL COMMENT '可信工作流根关联；无跨模块外键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '审批请求可信作用域',
  `CallId` binary(16) NOT NULL COMMENT '真实Workflow节点调用标识',
  `PhaseKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'execute执行或compensate补偿',
  `Generation` int NOT NULL COMMENT '固定协议请求代次',
  `InputHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'Workflow绑定输入摘要',
  `OutcomeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '实际所有者应用、取消、补偿或失败结果',
  `ResultJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '最小回执；不含规则快照',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '本地回执及Outbox提交UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_dataapproval_cmd_receipt_call` (`CallId`,`PhaseKey`,`Generation`,`TenantScopeKey`),
  KEY `ix_fn_dataapproval_cmd_receipt_request` (`RequestId`,`InstanceId`),
  CONSTRAINT `ck_fn_dataapproval_cmd_receipt_resultjson` CHECK (((`ResultJson` is null) or (json_valid(`ResultJson`) = 1))),
  CONSTRAINT `ck_fn_dataapproval_cmd_receipt_state` CHECK (((`Generation` between 1 and 1000) and (`PhaseKey` in (_utf8mb4'execute',_utf8mb4'compensate')) and (`OutcomeKey` in (_utf8mb4'applied',_utf8mb4'cancelled',_utf8mb4'compensated',_utf8mb4'declined',_utf8mb4'unknown'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='审批节点所有者效果回执及结果Outbox提交凭据';
CREATE TABLE `fn_dataapproval_request` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；Host 级为 NULL',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '租户作用域键',
  `ScenarioKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '场景键',
  `TargetEntityId` binary(16) NOT NULL COMMENT '目标实体标识',
  `StatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态键',
  `BeforeSnapshotJson` longtext COMMENT '变更前快照 JSON',
  `AfterSnapshotJson` longtext NOT NULL COMMENT '变更后快照 JSON',
  `WorkflowInstanceId` binary(16) DEFAULT NULL COMMENT '关联工作流实例标识',
  `WorkflowRevision` bigint DEFAULT NULL COMMENT '关联工作流实例修订号',
  `WorkflowDefinitionVersionId` binary(16) NOT NULL COMMENT '工作流定义版本标识',
  `SubmittedByUserId` binary(16) NOT NULL COMMENT '提交人用户标识',
  `SubmittedAtUtc` datetime(6) NOT NULL COMMENT '提交时间(UTC)',
  `ResolvedAtUtc` datetime(6) DEFAULT NULL COMMENT '结案时间(UTC)',
  `IdempotencyKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '幂等键',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `RecoveryStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL DEFAULT 'none' COMMENT '恢复状态键',
  `LastFailureCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '最近失败稳定错误码',
  `LastFailureMessage` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '最近失败说明',
  `LastRecoveryAttemptAtUtc` datetime(6) DEFAULT NULL COMMENT '最近恢复尝试时间(UTC)',
  `RecoveryAttemptCount` int NOT NULL DEFAULT '0' COMMENT '恢复尝试次数',
  `ApplicationStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL DEFAULT 'none' COMMENT '业务应用状态键',
  `LastApplicationFailureCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '最近应用失败稳定错误码',
  `LastApplicationFailureMessage` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '最近应用失败说明',
  `LastApplicationAttemptAtUtc` datetime(6) DEFAULT NULL COMMENT '最近应用尝试时间(UTC)',
  `ApplicationAttemptCount` int NOT NULL DEFAULT '0' COMMENT '应用尝试次数',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_dataapproval_request_Idempotency` (`TenantScopeKey`,`IdempotencyKey`),
  KEY `IX_fn_dataapproval_request_SubmittedAtUtc` (`TenantScopeKey`,`SubmittedAtUtc`,`Id`),
  KEY `IX_fn_dataapproval_request_PendingRecovery` (`StatusKey`,`RecoveryStatusKey`,`LastRecoveryAttemptAtUtc`,`SubmittedAtUtc`),
  KEY `IX_fn_dataapproval_request_PendingApplication` (`StatusKey`,`ApplicationStatusKey`,`LastApplicationAttemptAtUtc`,`SubmittedAtUtc`),
  CONSTRAINT `CK_fn_dataapproval_request_ApplicationStatusKey` CHECK ((`ApplicationStatusKey` in (_ascii'none',_ascii'pending_apply',_ascii'applied',_ascii'failed_retryable',_ascii'failed_terminal'))),
  CONSTRAINT `CK_fn_dataapproval_request_RecoveryStatusKey` CHECK ((`RecoveryStatusKey` in (_ascii'none',_ascii'pending_link',_ascii'failed_retryable',_ascii'failed_terminal'))),
  CONSTRAINT `CK_fn_dataapproval_request_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant'))),
  CONSTRAINT `CK_fn_dataapproval_request_StatusKey` CHECK ((`StatusKey` in (_ascii'pending',_ascii'in_review',_ascii'approved',_ascii'rejected',_ascii'cancelled'))),
  CONSTRAINT `CK_fn_dataapproval_request_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='数据审批请求表';
CREATE TABLE `fn_dataapproval_scenario` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；Host 级为 NULL',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '租户作用域键',
  `ScenarioKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '场景键',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否启用',
  `WorkflowDefinitionKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '工作流定义键',
  `WorkflowDefinitionVersionId` binary(16) DEFAULT NULL COMMENT '绑定的已发布工作流定义版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_dataapproval_scenario_ScenarioKey` (`TenantScopeKey`,`ScenarioKey`),
  CONSTRAINT `CK_fn_dataapproval_scenario_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant'))),
  CONSTRAINT `CK_fn_dataapproval_scenario_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='数据审批场景绑定表';
CREATE TABLE `fn_document_access_log` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentItemId` binary(16) NOT NULL COMMENT '文档项标识',
  `DocumentTitle` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '文档标题',
  `AccessTypeKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '访问类型键',
  `SourceKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '来源键',
  `ActorUserId` binary(16) DEFAULT NULL COMMENT '操作者用户标识',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `ClientIpFingerprint` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '客户端 IP 指纹',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  `OperationKey` varchar(192) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '逻辑访问身份，重试与 Range 请求归并',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_access_log_OperationKey` (`OperationKey`),
  KEY `IX_fn_document_access_log_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_document_access_log_DocumentItemId` (`DocumentItemId`,`OccurredAtUtc`),
  CONSTRAINT `CK_fn_document_access_log_AccessTypeKey` CHECK ((`AccessTypeKey` in (_utf8mb4'download',_utf8mb4'preview',_utf8mb4'share_access'))),
  CONSTRAINT `CK_fn_document_access_log_SourceKey` CHECK ((`SourceKey` in (_utf8mb4'authenticated',_utf8mb4'share')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档访问日志表';
CREATE TABLE `fn_document_category` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ParentId` binary(16) DEFAULT NULL COMMENT '父级标识',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `SortOrder` int NOT NULL DEFAULT '0' COMMENT '排序顺序',
  `IsDeleted` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否已软删除',
  `DeletedAtUtc` datetime(6) DEFAULT NULL COMMENT '删除时间(UTC)',
  `DeletedByUserId` binary(16) DEFAULT NULL COMMENT '删除人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `Code` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '编码',
  `Icon` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '图标',
  `Color` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '颜色',
  `Description` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '描述',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_category_Scope_Parent_Name` (`TenantId`,`ParentId`,`Name`),
  CONSTRAINT `CK_fn_document_category_DeleteAudit` CHECK ((((`IsDeleted` = false) and (`DeletedAtUtc` is null) and (`DeletedByUserId` is null)) or ((`IsDeleted` = true) and (`DeletedAtUtc` is not null) and (`DeletedByUserId` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档分类表';
CREATE TABLE `fn_document_category_guard` (
  `Id` binary(16) NOT NULL COMMENT '预生成的 UUID v7 Host 闸门标识',
  `Version` bigint NOT NULL COMMENT '取得锁时递增的闸门版本',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档分类树事务闸门表';
CREATE TABLE `fn_document_deletion_fact` (
  `Id` binary(16) NOT NULL COMMENT '应用 UUID v7 审计标识',
  `DocumentId` binary(16) NOT NULL COMMENT '被删除资源标识',
  `ActorUserId` binary(16) NOT NULL COMMENT '永久删除操作者',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '开始永久删除时间',
  `RetainUntilUtc` datetime(6) NOT NULL COMMENT '最小事实保留截止时间',
  `ReasonKey` varchar(32) NOT NULL COMMENT '删除原因机器码',
  `VersionCount` bigint NOT NULL COMMENT '开始删除时版本数量',
  `PreviewTaskCount` bigint NOT NULL COMMENT '开始删除时预览任务数量',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_deletion_fact_DocumentId` (`DocumentId`),
  KEY `IX_fn_document_deletion_fact_RetainUntilUtc` (`RetainUntilUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档永久删除最小事实，独立于父文档保留';
CREATE TABLE `fn_document_item` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `CategoryId` binary(16) DEFAULT NULL COMMENT '分类标识',
  `CurrentVersionId` binary(16) DEFAULT NULL COMMENT '当前版本标识',
  `Title` varchar(256) NOT NULL COMMENT '标题',
  `Description` varchar(2000) DEFAULT NULL COMMENT '描述',
  `IsDeleted` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否已软删除',
  `DeletedAtUtc` datetime(6) DEFAULT NULL COMMENT '删除时间(UTC)',
  `DeletedByUserId` binary(16) DEFAULT NULL COMMENT '删除人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `DocumentNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '文档编号',
  `DocumentType` int NOT NULL DEFAULT '99' COMMENT '文档类型',
  `SizeKb` bigint NOT NULL DEFAULT '0' COMMENT '大小(KB)',
  `Thumbnail` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '缩略图',
  `Status` int NOT NULL DEFAULT '2' COMMENT '状态',
  `LastAccessTime` datetime(6) DEFAULT NULL COMMENT '最后访问时间',
  `AccessCount` int NOT NULL DEFAULT '0' COMMENT '访问次数',
  `Sort` int NOT NULL DEFAULT '0' COMMENT '排序',
  `VisibilityMode` varchar(16) NOT NULL DEFAULT 'host' COMMENT '文档可见模式，host 或 restricted',
  `AccessRevision` bigint NOT NULL DEFAULT '1' COMMENT '文档访问修订号，撤销历史分享会话',
  `LastVersionNumber` int NOT NULL DEFAULT '0' COMMENT '已提交版本最大编号，删除后不回退',
  `IsPurging` tinyint(1) NOT NULL DEFAULT '0' COMMENT '永久删除正在分批清理，禁止恢复',
  PRIMARY KEY (`Id`),
  KEY `FK_fn_document_item_Category` (`CategoryId`),
  KEY `IX_fn_document_item_HostList` (`TenantId`,`IsDeleted`,`UpdatedAtUtc`,`Id`),
  KEY `IX_fn_document_item_Recent_Search` (`TenantId`,`IsDeleted`,`CreatedAtUtc` DESC,`Id` DESC),
  CONSTRAINT `CK_fn_document_item_DeleteAudit` CHECK ((((`IsDeleted` = false) and (`DeletedAtUtc` is null) and (`DeletedByUserId` is null)) or ((`IsDeleted` = true) and (`DeletedAtUtc` is not null) and (`DeletedByUserId` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档条目表';
CREATE TABLE `fn_document_item_write_guard` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_document_item_write_guard_HostScope` CHECK ((`TenantId` is null))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档item write guard表';
CREATE TABLE `fn_document_permission` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `DocumentId` binary(16) NOT NULL COMMENT '文档标识',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `Actions` int NOT NULL DEFAULT '0' COMMENT '用户动作位集合，读写删分享独立组合',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_permission_HostSubject` (`DocumentId`,`UserId`),
  UNIQUE KEY `UX_fn_document_permission_Scope_Document_User` (`TenantId`,`DocumentId`,`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档权限表';
CREATE TABLE `fn_document_permission_audit` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的治理审计标识',
  `DocumentId` binary(16) NOT NULL COMMENT '文档标识，不级联删除审计',
  `ActorUserId` binary(16) NOT NULL COMMENT '受信任治理操作者',
  `PreviousMode` varchar(16) NOT NULL COMMENT '变更前可见模式',
  `NewMode` varchar(16) NOT NULL COMMENT '变更后可见模式',
  `BeforeActionsJson` longtext NOT NULL COMMENT '变更前动作集合',
  `AfterActionsJson` longtext NOT NULL COMMENT '变更后动作集合',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '治理提交时间',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档权限治理审计表';
CREATE TABLE `fn_document_preview_attempt` (
  `Id` binary(16) NOT NULL COMMENT '应用 UUID v7 尝试标识',
  `TaskId` binary(16) NOT NULL COMMENT '预览任务标识',
  `ClaimVersion` bigint NOT NULL COMMENT '领取版本，用于拒绝迟到执行者',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '本次领取时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '本次结束时间',
  `ErrorCode` varchar(128) DEFAULT NULL COMMENT '稳定终止原因',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_preview_attempt_TaskId` (`TaskId`,`ClaimVersion`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档预览领取尝试事实';
CREATE TABLE `fn_document_preview_reference` (
  `Id` binary(16) NOT NULL COMMENT '不可复用的应用 UUID v7 引用标识',
  `DocumentId` binary(16) NOT NULL COMMENT '文档标识，无级联关系',
  `TaskId` binary(16) NOT NULL COMMENT '预览任务标识',
  `FileId` binary(16) NOT NULL COMMENT '源或预留输出文件标识',
  `Purpose` varchar(16) NOT NULL COMMENT 'source 或 output',
  `StateKey` varchar(24) NOT NULL COMMENT 'preparing claimed 或 released',
  `ReleaseAfterUtc` datetime(6) DEFAULT NULL COMMENT '有效租约保护截止时间',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '意图创建时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_preview_reference_TaskId` (`TaskId`,`Purpose`),
  KEY `IX_fn_document_preview_reference_FileId` (`FileId`,`StateKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档预览源及输出的独立引用意图';
CREATE TABLE `fn_document_preview_task` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentItemId` binary(16) NOT NULL COMMENT '文档项标识',
  `VersionId` binary(16) DEFAULT NULL COMMENT '版本标识',
  `DocumentTitle` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '文档标题',
  `SourceFileId` binary(16) NOT NULL COMMENT '源文件标识',
  `SourceFileName` varchar(260) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '源文件名',
  `SourceMimeType` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '源 MIME 类型',
  `OutputFileId` binary(16) DEFAULT NULL COMMENT '输出文件标识',
  `StatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '状态键',
  `ProviderKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '存储提供程序键',
  `ErrorCode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '错误码',
  `RequestedByUserId` binary(16) DEFAULT NULL COMMENT '请求人用户标识，匿名预览为空',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `StartedAtUtc` datetime(6) DEFAULT NULL COMMENT '开始时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `Version` bigint NOT NULL COMMENT '乐观并发版本号',
  `SourceReferenceId` binary(16) DEFAULT NULL COMMENT '源文件独立引用意图',
  `OutputReferenceId` binary(16) DEFAULT NULL COMMENT '输出文件独立引用意图',
  `OutputOwnerId` binary(16) DEFAULT NULL COMMENT '固定的文档创建者',
  `AttemptCount` int NOT NULL DEFAULT '0' COMMENT '已领取次数，含崩溃重领',
  `NextAttemptAtUtc` datetime(6) DEFAULT NULL COMMENT '失败退避后可领取时间',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '领取时固定的租约截止，热配置不提前回收',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_document_preview_task_StatusKey_CreatedAtUtc` (`StatusKey`,`CreatedAtUtc`,`Id`),
  KEY `IX_fn_document_preview_task_DocumentItemId` (`DocumentItemId`,`CreatedAtUtc`),
  CONSTRAINT `CK_fn_document_preview_task_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'preparing',_utf8mb4'pending',_utf8mb4'processing',_utf8mb4'succeeded',_utf8mb4'failed',_utf8mb4'cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Host 文档 Office 预览转换任务表';
CREATE TABLE `fn_document_share` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `DocumentId` binary(16) NOT NULL COMMENT '文档标识',
  `ShareCode` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '分享码',
  `PasswordHash` varchar(1024) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '密码哈希',
  `ExpireTime` datetime(6) NOT NULL COMMENT '过期时间',
  `MaxAccessCount` int DEFAULT NULL COMMENT '最大访问次数',
  `AccessCount` int NOT NULL DEFAULT '0' COMMENT '访问次数',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `PolicyRevision` bigint NOT NULL DEFAULT '1' COMMENT '分享策略修订号，不随访问计数变化',
  `ActorUserId` binary(16) DEFAULT NULL COMMENT '创建分享的 Host 用户标识，原有分享为空',
  `RequestKey` binary(16) DEFAULT NULL COMMENT '同一操作者对同一文档的创建请求键，原有分享为空',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_share_Scope_Code` (`TenantId`,`ShareCode`),
  UNIQUE KEY `UX_fn_document_share_DocumentId_ActorUserId_RequestKey` (`DocumentId`,`ActorUserId`,`RequestKey`),
  KEY `IX_fn_document_share_DocumentId` (`DocumentId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档分享表';
CREATE TABLE `fn_document_share_session` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的分享会话标识',
  `ShareId` binary(16) NOT NULL COMMENT '分享标识',
  `DocumentId` binary(16) NOT NULL COMMENT '文档标识',
  `VersionId` binary(16) NOT NULL COMMENT '固定文件版本标识',
  `RequestKey` binary(16) NOT NULL COMMENT '一次打开的请求幂等键',
  `AccessRevision` bigint NOT NULL COMMENT '文档授权修订',
  `PolicyRevision` bigint NOT NULL COMMENT '分享策略修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '首次扣次时间',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '不可延长的会话到期时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_share_session_ShareId_RequestKey` (`ShareId`,`RequestKey`),
  KEY `IX_fn_document_share_session_ExpiresAtUtc` (`ExpiresAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档分享访问会话表';
CREATE TABLE `fn_document_tag` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `Name` varchar(64) NOT NULL COMMENT '名称',
  `IsDeleted` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否已软删除',
  `DeletedAtUtc` datetime(6) DEFAULT NULL COMMENT '删除时间(UTC)',
  `DeletedByUserId` binary(16) DEFAULT NULL COMMENT '删除人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `Color` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '颜色',
  `UseCount` int NOT NULL DEFAULT '0' COMMENT '使用次数',
  `Code` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '编码',
  `Icon` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '图标',
  `Description` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '描述',
  `IsHot` tinyint(1) NOT NULL DEFAULT '0',
  `IsRecommended` tinyint(1) NOT NULL DEFAULT '0',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_tag_Scope_Name` (`TenantId`,`Name`),
  CONSTRAINT `CK_fn_document_tag_DeleteAudit` CHECK ((((`IsDeleted` = false) and (`DeletedAtUtc` is null) and (`DeletedByUserId` is null)) or ((`IsDeleted` = true) and (`DeletedAtUtc` is not null) and (`DeletedByUserId` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档标签表';
CREATE TABLE `fn_document_tag_assignment` (
  `DocumentItemId` binary(16) NOT NULL COMMENT '文档项标识',
  `TagId` binary(16) NOT NULL COMMENT '标签标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  PRIMARY KEY (`DocumentItemId`,`TagId`),
  KEY `FK_fn_document_tag_assignment_Tag` (`TagId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档标签关联表';
CREATE TABLE `fn_document_taxonomy_write_guard` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的固定 UUID v7 技术行标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '仅 Host 技术行，固定为 NULL',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_document_taxonomy_write_guard_HostScope` CHECK ((`TenantId` is null))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Host 分类与标签目录事务门禁';
CREATE TABLE `fn_document_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentItemId` binary(16) NOT NULL COMMENT '文档项标识',
  `FileId` binary(16) NOT NULL COMMENT '文件标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '内容哈希',
  `SizeBytes` bigint NOT NULL COMMENT '大小(字节)',
  `UploadedByUserId` binary(16) NOT NULL COMMENT '上传人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `ChangeDescription` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '变更说明',
  `FileName` varchar(260) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '文件名',
  `MimeType` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT 'MIME 类型',
  `Extension` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '文件扩展名',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_version_Item_Number` (`DocumentItemId`,`VersionNumber`),
  KEY `IX_fn_document_version_FileId` (`FileId`),
  CONSTRAINT `CK_fn_document_version_ContentHash` CHECK (((`ContentHash` is null) or ((char_length(`ContentHash`) = 64) and regexp_like(`ContentHash`,_ascii'^[0-9a-f]{64}$')))),
  CONSTRAINT `CK_fn_document_version_Number` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档版本表';
CREATE TABLE `fn_document_version_deletion_audit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DocumentItemId` binary(16) NOT NULL COMMENT '文档项标识',
  `VersionId` binary(16) NOT NULL COMMENT '版本标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `FileId` binary(16) NOT NULL COMMENT '文件标识',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_general_ci DEFAULT NULL COMMENT '内容哈希',
  `SizeBytes` bigint NOT NULL COMMENT '大小(字节)',
  `UploadedByUserId` binary(16) NOT NULL COMMENT '上传人用户标识',
  `VersionCreatedAtUtc` datetime(6) NOT NULL COMMENT 'Version Created At(UTC)',
  `DeletedAtUtc` datetime(6) NOT NULL COMMENT '删除时间(UTC)',
  `DeletedByUserId` binary(16) DEFAULT NULL COMMENT '删除人用户标识',
  `DeletedBySourceKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '删除来源键',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_version_deletion_audit_VersionId` (`VersionId`),
  KEY `IX_fn_document_version_deletion_audit_Item_DeletedAt` (`DocumentItemId`,`DeletedAtUtc`),
  CONSTRAINT `CK_fn_document_version_deletion_audit_Number` CHECK ((`VersionNumber` > 0)),
  CONSTRAINT `CK_fn_document_version_deletion_audit_SourceKey` CHECK ((`DeletedBySourceKey` in (_utf8mb4'manual',_utf8mb4'retention')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档历史版本删除审计表';
CREATE TABLE `fn_document_version_operation` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的操作标识',
  `RequestKey` binary(16) NOT NULL COMMENT '调用者提供的请求幂等键',
  `DocumentId` binary(16) NOT NULL COMMENT '文档标识',
  `ActorUserId` binary(16) NOT NULL COMMENT '受信调用者',
  `VersionId` binary(16) NOT NULL COMMENT '已提交版本标识',
  `FileId` binary(16) NOT NULL COMMENT '输入文件标识',
  `ChangeDescription` varchar(2000) DEFAULT NULL COMMENT '版本变更说明',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '提交时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_version_operation_Request` (`DocumentId`,`ActorUserId`,`RequestKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档版本幂等操作表';
CREATE TABLE `fn_document_version_retention_setting` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `MinimumRetainedVersionsPerItem` int NOT NULL COMMENT 'Minimum Retained Versions Per Item',
  `MaximumRetainedHistoryVersions` int NOT NULL COMMENT 'Maximum Retained History Versions',
  `PollSeconds` int NOT NULL COMMENT 'Poll Seconds',
  `BatchSize` int NOT NULL COMMENT 'Batch Size',
  `Version` bigint NOT NULL COMMENT '乐观并发版本号',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_document_version_retention_setting_Host` (`TenantId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文档version retention setting表';
CREATE TABLE `fn_files_file` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `OriginalFileName` varchar(260) NOT NULL COMMENT '原始文件名',
  `ContentType` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容类型',
  `SizeBytes` bigint NOT NULL COMMENT '大小(字节)',
  `ProviderKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `StorageKey` varchar(512) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '存储键',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '内容哈希',
  `StorageState` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `DeletedAtUtc` datetime(6) DEFAULT NULL COMMENT '删除时间(UTC)',
  `FolderId` binary(16) DEFAULT NULL,
  `Revision` bigint NOT NULL DEFAULT '0',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL,
  `UpdatedByUserId` binary(16) DEFAULT NULL,
  `UploadOperationKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '受控上传操作幂等键，未知发布结果禁止盲目重传',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_files_file_ProviderKey_StorageKey` (`ProviderKey`,`StorageKey`),
  UNIQUE KEY `UX_fn_files_file_UploadOperationKey` (`UploadOperationKey`),
  KEY `IX_fn_files_file_CreatedAtUtc` (`CreatedAtUtc`,`Id`),
  KEY `IX_fn_files_file_FolderId` (`FolderId`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_files_file_StorageState` CHECK ((`StorageState` in (_ascii'pending',_ascii'publishing',_ascii'ready')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文件文件表';
CREATE TABLE `fn_files_file_reference_claim` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `IdempotencyKey` varchar(128) NOT NULL COMMENT '幂等键',
  `FileId` binary(16) NOT NULL COMMENT '文件标识',
  `ConsumerModule` varchar(64) NOT NULL COMMENT '消费方模块',
  `ConsumerReferenceId` binary(16) NOT NULL COMMENT '消费方引用标识',
  `State` varchar(16) NOT NULL COMMENT '状态',
  `ContentHash` varchar(128) DEFAULT NULL COMMENT '内容哈希',
  `SizeBytes` bigint NOT NULL COMMENT '大小(字节)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `ConfirmedAtUtc` datetime(6) DEFAULT NULL COMMENT '确认时间(UTC)',
  `ReleasedAtUtc` datetime(6) DEFAULT NULL COMMENT '释放时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_files_file_reference_claim_IdempotencyKey` (`IdempotencyKey`),
  KEY `IX_fn_files_file_reference_claim_FileId_State` (`FileId`,`State`),
  KEY `IX_fn_files_file_reference_claim_State_UpdatedAtUtc` (`State`,`UpdatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文件文件引用声明表';
CREATE TABLE `fn_files_folder` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ParentId` binary(16) DEFAULT NULL COMMENT '父级标识',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `DisplayOrder` int NOT NULL DEFAULT '0' COMMENT '显示顺序',
  `Revision` bigint NOT NULL DEFAULT '0' COMMENT '修订号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `DeletedAtUtc` datetime(6) DEFAULT NULL COMMENT '删除时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_files_folder_ParentId_Name` (`ParentId`,`Name`),
  KEY `IX_fn_files_folder_ParentId` (`ParentId`,`DisplayOrder`,`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='文件虚拟目录表';
CREATE TABLE `fn_files_read_capability` (
  `Id` binary(16) NOT NULL COMMENT '不透明读取能力UUID v7',
  `CallId` binary(16) NOT NULL COMMENT '固定Workflow调用身份，无跨模块外键',
  `IssuerTenantId` binary(16) DEFAULT NULL COMMENT '签发租户，空表示Host',
  `IssuerScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信签发作用域',
  `RecipientTenantId` binary(16) DEFAULT NULL COMMENT '接收租户，空表示Host',
  `RecipientScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定可信接收作用域',
  `DirectionKey` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'input或result协议方向',
  `FieldKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '最初接收方字段键',
  `SourceFileId` binary(16) NOT NULL COMMENT 'Files内部原文件身份，不返回接收方',
  `OwnerReferenceId` binary(16) NOT NULL COMMENT '本地活动引用或租户资源所有权身份',
  `OriginalFileName` varchar(255) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '安全下载名快照',
  `ContentType` varchar(128) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '内容类型快照',
  `SizeBytes` bigint NOT NULL COMMENT '实际文件字节数快照',
  `ContentHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定小写SHA256内容摘要',
  `StatusKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'active或revoked状态',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '不可延长的读取截止UTC',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '能力首次签发UTC',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '撤销或到期收敛UTC',
  `Revision` bigint NOT NULL COMMENT '单调修订号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_files_read_capability_key` (`CallId`,`IssuerScopeKey`,`DirectionKey`,`FieldKey`,`SourceFileId`),
  KEY `ix_fn_files_read_capability_expiry` (`StatusKey`,`ExpiresAtUtc`,`Id`),
  KEY `ix_fn_files_read_capability_issuer` (`CallId`,`IssuerScopeKey`,`StatusKey`,`Id`),
  CONSTRAINT `ck_fn_files_read_capability_state` CHECK (((`Revision` > 0) and (`SizeBytes` > 0) and (`IssuerScopeKey` <> `RecipientScopeKey`) and (`DirectionKey` in (_utf8mb4'input',_utf8mb4'result')) and (`StatusKey` in (_utf8mb4'active',_utf8mb4'revoked')) and (`ExpiresAtUtc` > `CreatedAtUtc`) and (((`StatusKey` = _utf8mb4'active') and (`RevokedAtUtc` is null)) or ((`StatusKey` = _utf8mb4'revoked') and (`RevokedAtUtc` is not null))) and (((`IssuerTenantId` is null) and (`IssuerScopeKey` = _utf8mb4'host')) or ((`IssuerTenantId` is not null) and (`IssuerScopeKey` <> _utf8mb4'host'))) and (((`RecipientTenantId` is null) and (`RecipientScopeKey` = _utf8mb4'host')) or ((`RecipientTenantId` is not null) and (`RecipientScopeKey` <> _utf8mb4'host')))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='Workflow关联的不透明文件读取能力，接收方不获得原文件身份';
CREATE TABLE `fn_files_tenant_resource_file` (
  `Id` binary(16) NOT NULL COMMENT '文件 UUID v7 标识',
  `TenantId` binary(16) NOT NULL COMMENT '所属租户',
  `OwnerModuleKey` varchar(64) NOT NULL COMMENT '资源所属模块稳定键',
  `ResourceId` binary(16) NOT NULL COMMENT '所属业务资源标识',
  `OriginalFileName` varchar(255) NOT NULL COMMENT '安全下载文件名',
  `ContentType` varchar(128) NOT NULL COMMENT '内容类型',
  `SizeBytes` bigint NOT NULL COMMENT '实际文件字节数',
  `ContentHash` varchar(64) NOT NULL COMMENT '实际内容 SHA-256 摘要',
  `ProviderKey` varchar(64) NOT NULL COMMENT '存储提供程序稳定键',
  `StorageKey` varchar(256) NOT NULL COMMENT 'Files 生成的不可外传对象键',
  `StatusKey` varchar(16) NOT NULL COMMENT '上传发布及释放状态',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '已授权创建主体',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_files_tenant_resource_file_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'pending',_utf8mb4'ready',_utf8mb4'released')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户业务资源文件所有权与上传生命周期';
CREATE TABLE `fn_goview_project` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ProjectKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '项目稳定键',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `CanvasJson` longtext NOT NULL COMMENT 'Canvas(JSON)',
  `LatestPublishedVersionNumber` int NOT NULL DEFAULT '0' COMMENT '最新已发布版本号',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_goview_project_ProjectKey` (`ProjectKey`),
  CONSTRAINT `CK_fn_goview_project_LatestPublishedVersionNumber` CHECK ((`LatestPublishedVersionNumber` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='GoView项目表';
CREATE TABLE `fn_goview_project_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ProjectId` binary(16) NOT NULL COMMENT '项目标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `CanvasJson` longtext NOT NULL COMMENT 'Canvas(JSON)',
  `ChangeNote` varchar(512) DEFAULT NULL COMMENT '变更说明',
  `PublishedByUserId` binary(16) NOT NULL COMMENT '发布人用户标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_goview_project_version_ProjectId_VersionNumber` (`ProjectId`,`VersionNumber`),
  CONSTRAINT `CK_fn_goview_project_version_VersionNumber` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='GoView项目版本表';
CREATE TABLE `fn_identity_account_challenge` (
  `ChallengeId` binary(16) NOT NULL COMMENT '逻辑主键',
  `Purpose` tinyint NOT NULL COMMENT '挑战用途',
  `NormalizedEmail` varchar(320) NOT NULL COMMENT '规范化邮箱',
  `CredentialHash` char(64) NOT NULL COMMENT '凭据摘要',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  `ConsumedAtUtc` datetime(6) DEFAULT NULL COMMENT '消费时间(UTC)',
  `AttemptCount` int NOT NULL DEFAULT '0' COMMENT '尝试次数',
  `MaxAttempts` int NOT NULL COMMENT '最大尝试次数',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `DeliveryStateKey` varchar(16) DEFAULT NULL COMMENT '投递结果机器码；空值仅表示迁移前旧挑战',
  `DeliveryCompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '投递结果持久化时间(UTC)',
  `DeliveryReconciledAtUtc` datetime(6) DEFAULT NULL COMMENT '未确认投递撤销对账时间(UTC)',
  PRIMARY KEY (`ChallengeId`),
  KEY `IX_fn_identity_account_challenge_Purpose_NormalizedEmai_e46531a5` (`Purpose`,`NormalizedEmail`,`CreatedAtUtc` DESC,`ChallengeId`),
  CONSTRAINT `CK_fn_identity_account_challenge_CredentialHash` CHECK ((char_length(`CredentialHash`) = 64)),
  CONSTRAINT `CK_fn_identity_account_challenge_MaxAttempts` CHECK ((`MaxAttempts` between 1 and 20))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证账号操作挑战表';
CREATE TABLE `fn_identity_api_key` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `DisplayName` varchar(128) NOT NULL COMMENT '显示名称',
  `KeyPrefix` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '密钥前缀',
  `KeyHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '密钥哈希',
  `PermissionsJson` varchar(4000) NOT NULL COMMENT '权限集合(JSON)',
  `ExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '过期时间(UTC)',
  `IsActive` tinyint(1) NOT NULL COMMENT '是否启用',
  `LastUsedAtUtc` datetime(6) DEFAULT NULL COMMENT '最后使用时间(UTC)',
  `DisabledAtUtc` datetime(6) DEFAULT NULL COMMENT '禁用时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_api_key_KeyHash` (`KeyHash`),
  KEY `IX_fn_identity_api_key_UserCreatedAtUtc` (`UserId`,`CreatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证API 密钥表';
CREATE TABLE `fn_identity_auth_audit` (
  `UsernameFingerprint` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '用户名指纹',
  `EventType` varchar(64) NOT NULL COMMENT '事件类型',
  `ResultCode` varchar(128) NOT NULL COMMENT '结果码',
  `Succeeded` tinyint(1) NOT NULL COMMENT '是否成功',
  `IpAddress` varchar(64) DEFAULT NULL COMMENT 'IP 地址',
  `UserAgent` varchar(512) DEFAULT NULL COMMENT '用户代理',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `Id` binary(16) NOT NULL,
  `UserId` binary(16) DEFAULT NULL,
  `SessionId` binary(16) DEFAULT NULL,
  `ContextTenantId` binary(16) DEFAULT NULL,
  `ActorUserId` binary(16) DEFAULT NULL,
  `TraceId` varchar(64) DEFAULT NULL COMMENT '请求追踪标识',
  `AuthenticationMethod` varchar(40) DEFAULT NULL COMMENT '认证方式',
  `ClientId` varchar(128) DEFAULT NULL COMMENT 'OIDC 客户端标识',
  `CenterSessionId` binary(16) DEFAULT NULL COMMENT '中心会话标识',
  `ApplicationSessionId` binary(16) DEFAULT NULL COMMENT '应用会话标识',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_auth_audit_OccurredAt` (`OccurredAtUtc`),
  KEY `IX_fn_identity_auth_audit_EventType_OccurredAt` (`EventType`,`OccurredAtUtc` DESC),
  KEY `IX_fn_identity_auth_audit_User` (`UserId`,`OccurredAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证审计事件';
CREATE TABLE `fn_identity_browser_session` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `HandleHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '随机 Cookie 句柄的 SHA256 摘要',
  `Ciphertext` longtext NOT NULL COMMENT 'Data Protection 保护的令牌与防伪载荷',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '浏览器会话绝对过期时间',
  `Version` bigint NOT NULL COMMENT '票据凭据版本',
  `RefreshLeaseId` binary(16) DEFAULT NULL COMMENT '刷新或上下文变更租约标识',
  `RefreshLeaseUntilUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间，过期后必须重新登录',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_identity_browser_session_handle` (`HandleHash`),
  KEY `IX_fn_identity_browser_session_expires` (`ExpiresAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OIDC 浏览器服务端票据与刷新租约';
CREATE TABLE `fn_identity_ldap_connection` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '所属租户标识；为空表示 Host 级配置',
  `Name` varchar(128) NOT NULL COMMENT '显示名称',
  `Host` varchar(256) NOT NULL COMMENT 'LDAP 主机名',
  `Port` int NOT NULL DEFAULT '389' COMMENT 'LDAP 端口',
  `UseTls` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否启用 TLS',
  `BaseDn` varchar(512) NOT NULL COMMENT '目录根 DN',
  `BindDn` varchar(512) NOT NULL COMMENT '服务账号绑定 DN',
  `BindPasswordProtected` text NOT NULL COMMENT '受保护的服务账号密码',
  `UserSearchFilter` varchar(256) NOT NULL DEFAULT '(sAMAccountName={0})' COMMENT '用户搜索过滤器模板',
  `UserAccountAttribute` varchar(128) NOT NULL DEFAULT 'sAMAccountName' COMMENT '用户账号属性名',
  `EmployeeIdAttribute` varchar(128) DEFAULT NULL COMMENT '工号属性名',
  `DepartmentCodeAttribute` varchar(128) DEFAULT NULL COMMENT '部门编码属性名',
  `SyncSearchBaseDn` varchar(512) NOT NULL COMMENT '同步预览允许的搜索根 DN',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_ldap_connection_IsEnabled_Name` (`IsEnabled`,`Name`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='LDAP 目录连接配置表';
CREATE TABLE `fn_identity_member_seat_operation` (
  `Id` binary(16) NOT NULL COMMENT '工作项逻辑 UUID v7',
  `RequestKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '租户内稳定请求身份',
  `TenantId` binary(16) NOT NULL COMMENT '可信目标租户标识',
  `UserId` binary(16) NOT NULL COMMENT '待激活账号标识',
  `MemberId` binary(16) NOT NULL COMMENT '本模块成员关系标识',
  `InvitationId` binary(16) DEFAULT NULL COMMENT '可空的原始邀请标识',
  `PreviousRole` varchar(32) COLLATE utf8mb4_bin DEFAULT NULL COMMENT '激活失败时的原始成员角色',
  `PreviousStatus` varchar(32) COLLATE utf8mb4_bin DEFAULT NULL COMMENT '激活失败时的原始成员状态',
  `MemberVersion` int NOT NULL COMMENT '待激活成员的冻结并发版本',
  `InvitationVersion` int DEFAULT NULL COMMENT '接受邀请后的冻结并发版本',
  `Phase` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '席位恢复阶段',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '不含密码的创建请求摘要',
  `ErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '稳定失败机器码',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '工作项创建时间 UTC',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '下次恢复时间 UTC',
  `LeaseId` binary(16) DEFAULT NULL COMMENT '当前执行租约身份',
  `LeaseUntilUtc` datetime(6) DEFAULT NULL COMMENT '当前执行租约截止 UTC',
  `Version` int NOT NULL COMMENT '工作项乐观并发版本',
  `Attempt` int NOT NULL COMMENT '已取消后的新业务尝试序号，不复用旧配额消费键',
  `RegistrationWayId` binary(16) DEFAULT NULL COMMENT '开放注册的来源方式；邀请与管理员开通为空',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_member_seat_operation_TenantId_RequestKey` (`TenantId`,`RequestKey`),
  KEY `IX_fn_identity_member_seat_operation_Phase_DueAtUtc` (`Phase`,`DueAtUtc`),
  KEY `IX_fn_identity_member_seat_operation_User_Created` (`UserId`,`CreatedAtUtc` DESC,`Id` DESC)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='成员席位激活与取消的持久恢复工作项';
CREATE TABLE `fn_identity_navigation` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(64) NOT NULL COMMENT '作用域键',
  `ParentId` binary(16) DEFAULT NULL COMMENT '父级标识',
  `RouteName` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '路由名称',
  `Path` varchar(256) NOT NULL COMMENT '路由路径',
  `ComponentKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '组件键',
  `Title` varchar(128) NOT NULL COMMENT '标题',
  `Caption` varchar(256) NOT NULL COMMENT '显示标题',
  `Icon` varchar(64) NOT NULL COMMENT '图标',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `RequiredPermission` varchar(160) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '所需权限码',
  `IsSystem` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否系统内置',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `MenuType` varchar(16) NOT NULL DEFAULT 'menu',
  `Redirect` varchar(256) DEFAULT NULL,
  `LinkUrl` varchar(512) DEFAULT NULL,
  `IsHidden` tinyint(1) NOT NULL DEFAULT '0',
  `IsKeepAlive` tinyint(1) NOT NULL DEFAULT '0',
  `IsAffix` tinyint(1) NOT NULL DEFAULT '0',
  `IsEmbedded` tinyint(1) NOT NULL DEFAULT '0',
  `Remark` varchar(500) DEFAULT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_navigation_Scope_RouteName` (`ScopeKey`,`RouteName`),
  KEY `IX_fn_identity_navigation_Parent` (`ParentId`,`DisplayOrder`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证导航菜单表';
CREATE TABLE `fn_identity_oauth_authorization_state` (
  `Id` binary(16) NOT NULL COMMENT '状态标识（同时作为 OAuth state）',
  `ProviderKey` varchar(64) NOT NULL COMMENT '提供程序机器码',
  `CodeVerifier` varchar(128) NOT NULL COMMENT 'PKCE code_verifier',
  `Nonce` varchar(128) NOT NULL COMMENT 'OIDC nonce',
  `Mode` varchar(16) NOT NULL COMMENT 'login 或 bind',
  `UserId` binary(16) DEFAULT NULL COMMENT 'bind 模式下的当前用户',
  `ReturnUrl` varchar(2048) NOT NULL COMMENT '完成后重定向地址',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_oauth_authorization_state_ExpiresAtUtc` (`ExpiresAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OAuth/OIDC 授权状态临时表（多实例安全）';
CREATE TABLE `fn_identity_oauth_provider` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ProviderKey` varchar(64) NOT NULL COMMENT '稳定机器码',
  `DisplayName` varchar(128) NOT NULL COMMENT '显示名称',
  `Authority` varchar(512) NOT NULL COMMENT 'OIDC Issuer URL',
  `ClientId` varchar(256) NOT NULL COMMENT '客户端标识',
  `ClientSecretProtected` text NOT NULL COMMENT '受保护的客户端密钥',
  `Scopes` varchar(512) NOT NULL DEFAULT 'openid profile email' COMMENT '授权范围',
  `RedirectPath` varchar(256) NOT NULL DEFAULT '/api/v1/identity/oauth/callback' COMMENT '回调路径',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_oauth_provider_ProviderKey` (`ProviderKey`),
  KEY `IX_fn_identity_oauth_provider_IsEnabled_DisplayName` (`IsEnabled`,`DisplayName`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OAuth/OIDC 身份提供程序配置表';
CREATE TABLE `fn_identity_oauth_user_link` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `UserId` binary(16) NOT NULL COMMENT '本地用户标识',
  `ProviderKey` varchar(64) NOT NULL COMMENT '提供程序机器码',
  `Subject` varchar(256) NOT NULL COMMENT '外部主体标识',
  `Email` varchar(256) DEFAULT NULL COMMENT '外部邮箱（仅元数据）',
  `EmailVerified` tinyint(1) NOT NULL DEFAULT '0' COMMENT '邮箱是否已验证',
  `DisplayName` varchar(256) DEFAULT NULL COMMENT '外部显示名称',
  `LinkedAtUtc` datetime(6) NOT NULL COMMENT '绑定时间(UTC)',
  `LastUsedAtUtc` datetime(6) DEFAULT NULL COMMENT '最近使用时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_oauth_user_link_ProviderKey_Subject` (`ProviderKey`,`Subject`),
  UNIQUE KEY `UX_fn_identity_oauth_user_link_UserId_ProviderKey` (`UserId`,`ProviderKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OAuth/OIDC 外部身份与本地用户绑定表';
CREATE TABLE `fn_identity_oidc_application` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ClientId` varchar(256) NOT NULL COMMENT '客户端标识',
  `ClientSecret` longtext COMMENT '客户端密钥',
  `ConsentType` varchar(64) DEFAULT NULL COMMENT '同意类型',
  `DisplayName` varchar(256) DEFAULT NULL COMMENT '显示名称',
  `DisplayNamesJson` longtext COMMENT '本地化显示名称 JSON',
  `PermissionsJson` longtext COMMENT '权限 JSON',
  `PostLogoutRedirectUrisJson` longtext COMMENT '退出回调 JSON',
  `PropertiesJson` longtext COMMENT '附加属性 JSON',
  `RedirectUrisJson` longtext COMMENT '回调地址 JSON',
  `RequirementsJson` longtext COMMENT '要求 JSON',
  `ApplicationType` varchar(64) DEFAULT NULL COMMENT '应用类型',
  `JsonWebKeySetJson` longtext COMMENT 'JWKS JSON',
  `SettingsJson` longtext COMMENT '设置 JSON',
  `ClientType` varchar(64) DEFAULT NULL COMMENT '客户端类型',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_oidc_application_ClientId` (`ClientId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Identity OIDC 客户端应用表';
CREATE TABLE `fn_identity_oidc_application_session` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `CenterSessionId` binary(16) NOT NULL COMMENT '中心会话标识',
  `OidcApplicationId` binary(16) NOT NULL COMMENT 'OIDC 客户端应用标识',
  `ClientId` varchar(256) NOT NULL COMMENT 'OAuth client_id',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `ActorScope` varchar(64) NOT NULL COMMENT '演员原始作用域',
  `EffectiveScope` varchar(128) NOT NULL COMMENT '当前有效作用域',
  `ActiveTenantId` binary(16) DEFAULT NULL COMMENT '活动租户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期 UTC',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '撤销 UTC',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_oidc_application_session_CenterSessionId` (`CenterSessionId`),
  KEY `IX_fn_identity_oidc_application_session_UserId` (`UserId`),
  KEY `IX_fn_identity_oidc_application_session_UserId_ClientId` (`UserId`,`ClientId`),
  KEY `FK_fn_identity_oidc_application_session_Application` (`OidcApplicationId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Identity OIDC 应用会话表';
CREATE TABLE `fn_identity_oidc_authorization` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ApplicationId` binary(16) DEFAULT NULL COMMENT '所属客户端',
  `CreationDateUtc` datetime(6) DEFAULT NULL COMMENT '授权创建 UTC',
  `PropertiesJson` longtext COMMENT '附加属性 JSON',
  `ScopesJson` longtext COMMENT '作用域 JSON',
  `Status` varchar(64) DEFAULT NULL COMMENT '状态',
  `Subject` varchar(512) DEFAULT NULL COMMENT '主体',
  `Type` varchar(128) DEFAULT NULL COMMENT '授权类型',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_oidc_authorization_ApplicationId` (`ApplicationId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Identity OIDC 授权表';
CREATE TABLE `fn_identity_oidc_center_session` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `SecurityStamp` varchar(64) NOT NULL COMMENT '创建时安全戳快照',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期 UTC',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '撤销 UTC',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_oidc_center_session_UserId` (`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Identity OIDC 中心会话表';
CREATE TABLE `fn_identity_oidc_logout_delivery` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7，亦为 logout_token 的稳定 jti',
  `CenterSessionId` binary(16) NOT NULL COMMENT '应撤销的中心浏览器会话 sid',
  `UserId` binary(16) NOT NULL COMMENT '会话所属用户 sub',
  `ClientId` varchar(256) NOT NULL COMMENT '接收方 client_id 和令牌 audience',
  `TargetUri` varchar(2048) NOT NULL COMMENT '撤销事务冻结的部署许可 HTTPS 接收端',
  `StatusKey` varchar(16) NOT NULL COMMENT 'pending delivered 或 failed',
  `AttemptCount` int NOT NULL COMMENT '本轮已领取投递次数',
  `NextAttemptAtUtc` datetime(6) NOT NULL COMMENT '下次可重试时间',
  `LeaseId` binary(16) DEFAULT NULL COMMENT 'Worker 本次投递租约标识',
  `LeaseUntilUtc` datetime(6) DEFAULT NULL COMMENT 'Worker 租约截止时间',
  `LastErrorCode` varchar(64) DEFAULT NULL COMMENT '不含令牌或异常详情的稳定失败码',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '首次投递意图时间',
  `DeliveredAtUtc` datetime(6) DEFAULT NULL COMMENT '确认送达时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_identity_oidc_logout_delivery_session_client` (`CenterSessionId`,`ClientId`),
  KEY `IX_fn_identity_oidc_logout_delivery_due` (`StatusKey`,`NextAttemptAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OIDC 标准退出通知投递状态';
CREATE TABLE `fn_identity_oidc_scope` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `Name` varchar(256) NOT NULL COMMENT '作用域名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `DescriptionsJson` longtext COMMENT '本地化描述 JSON',
  `DisplayName` varchar(256) DEFAULT NULL COMMENT '显示名称',
  `DisplayNamesJson` longtext COMMENT '本地化显示名称 JSON',
  `PropertiesJson` longtext COMMENT '附加属性 JSON',
  `ResourcesJson` longtext COMMENT '资源 JSON',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_oidc_scope_Name` (`Name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Identity OIDC 作用域表';
CREATE TABLE `fn_identity_oidc_signing_key` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `KeyId` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '不可重新绑定材料的 kid',
  `PublicKeyHash` char(64) COLLATE utf8mb4_bin NOT NULL COMMENT '规范公钥 DER 的 SHA256',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '公钥登记时间 UTC',
  `LastActivatedAtUtc` datetime(6) DEFAULT NULL COMMENT '最近激活时间 UTC',
  `RetireAfterUtc` datetime(6) DEFAULT NULL COMMENT '所有合法协议令牌覆盖后的最早退役时间 UTC',
  `IsRetired` tinyint(1) NOT NULL COMMENT '已退役标志且不可重新激活',
  `Version` int NOT NULL COMMENT '治理行并发版本',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_identity_oidc_signing_key_KeyId` (`KeyId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='OIDC 签名公钥指纹与受控生命周期';
CREATE TABLE `fn_identity_oidc_signing_node` (
  `Id` binary(16) NOT NULL COMMENT '进程独立 UUID v7，重启不得继承',
  `RoleKey` varchar(16) COLLATE utf8mb4_bin NOT NULL COMMENT '签名角色 api 或 worker',
  `SigningManifest` char(64) COLLATE utf8mb4_bin NOT NULL COMMENT '本节点全部公开签名材料摘要',
  `EncryptionFingerprint` char(64) COLLATE utf8mb4_bin NOT NULL COMMENT '共享协议加密与令牌期限配置摘要',
  `PrivateKeysJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '本节点持有私钥的 kid 列表，不含私钥',
  `PolicyVersion` int NOT NULL COMMENT '本节点已观察的持久化策略版本',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '就绪租约到期时间 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近就绪确认时间 UTC',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_oidc_signing_node_Expires` (`ExpiresAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='OIDC 签名进程的短期就绪租约';
CREATE TABLE `fn_identity_oidc_signing_policy` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `PolicyKey` varchar(32) NOT NULL COMMENT '固定 default 策略标识',
  `ActiveKeyId` varchar(128) NOT NULL COMMENT '当前用于签发的密钥标识，不包含秘密',
  `Version` int NOT NULL COMMENT '持久化策略版本',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近激活时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_identity_oidc_signing_policy_key` (`PolicyKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OIDC 集群活动签名策略';
CREATE TABLE `fn_identity_oidc_token` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ApplicationId` binary(16) DEFAULT NULL COMMENT '所属客户端',
  `AuthorizationId` binary(16) DEFAULT NULL COMMENT '所属授权',
  `CreationDateUtc` datetime(6) DEFAULT NULL COMMENT '创建 UTC',
  `ExpirationDateUtc` datetime(6) DEFAULT NULL COMMENT '过期 UTC',
  `Payload` longtext COMMENT '载荷',
  `PropertiesJson` longtext COMMENT '附加属性 JSON',
  `RedemptionDateUtc` datetime(6) DEFAULT NULL COMMENT '兑换 UTC',
  `ReferenceId` varchar(256) DEFAULT NULL COMMENT '引用标识',
  `Status` varchar(64) DEFAULT NULL COMMENT '状态',
  `Subject` varchar(512) DEFAULT NULL COMMENT '主体',
  `Type` varchar(256) DEFAULT NULL COMMENT '令牌类型',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_oidc_token_ReferenceId` (`ReferenceId`),
  KEY `IX_fn_identity_oidc_token_ApplicationId` (`ApplicationId`),
  KEY `IX_fn_identity_oidc_token_AuthorizationId` (`AuthorizationId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Identity OIDC 令牌表';
CREATE TABLE `fn_identity_open_access_client` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ApiKeyId` binary(16) NOT NULL COMMENT '绑定的 API Key 标识',
  `Name` varchar(128) NOT NULL COMMENT '应用名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '应用描述',
  `Remark` varchar(256) DEFAULT NULL COMMENT '管理员备注',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `DailyRequestQuota` int DEFAULT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_open_access_client_ApiKeyId` (`ApiKeyId`),
  KEY `IX_fn_identity_open_access_client_Name` (`Name`,`CreatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OpenAccess 接入方应用表';
CREATE TABLE `fn_identity_organization_unit_projection` (
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `UnitId` binary(16) NOT NULL COMMENT '机构单元标识',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `IsActive` tinyint(1) NOT NULL COMMENT '是否启用',
  `SourceVersion` bigint NOT NULL COMMENT '源版本号',
  `SourceUpdatedAtUtc` datetime(6) NOT NULL COMMENT '源更新时间(UTC)',
  `ProjectedAtUtc` datetime(6) NOT NULL COMMENT '投影刷新时间(UTC)',
  PRIMARY KEY (`TenantId`,`UnitId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证机构单元投影表';
CREATE TABLE `fn_identity_organization_user_unit_projection` (
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `AssignmentId` binary(16) NOT NULL COMMENT '源隶属标识',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `UnitId` binary(16) NOT NULL COMMENT '部门标识',
  `IsActive` tinyint(1) NOT NULL COMMENT '是否启用',
  `SourceVersion` bigint NOT NULL COMMENT '源版本',
  `SourceUpdatedAtUtc` datetime(6) NOT NULL COMMENT '源更新时间 UTC',
  PRIMARY KEY (`TenantId`,`AssignmentId`),
  KEY `IX_fn_identity_organization_user_unit_projection_UnitUser` (`TenantId`,`UnitId`,`IsActive`,`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份模块机构隶属读投影';
CREATE TABLE `fn_identity_refresh_session` (
  `ClientId` varchar(64) NOT NULL COMMENT '客户端标识',
  `TokenHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '令牌哈希',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  `ConsumedAtUtc` datetime(6) DEFAULT NULL COMMENT '消费时间(UTC)',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '撤销时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `Id` binary(16) NOT NULL,
  `UserId` binary(16) NOT NULL,
  `FamilyId` binary(16) NOT NULL,
  `ReplacedById` binary(16) DEFAULT NULL,
  `ActiveTenantId` binary(16) DEFAULT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_refresh_session_TokenHash` (`TokenHash`),
  KEY `IX_fn_identity_refresh_session_Family` (`FamilyId`,`RevokedAtUtc`,`ExpiresAtUtc`),
  KEY `IX_fn_identity_refresh_session_User` (`UserId`,`RevokedAtUtc`,`ExpiresAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='用户刷新令牌会话';
CREATE TABLE `fn_identity_registration_invitation` (
  `InvitationId` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '目标租户标识',
  `NormalizedEmail` varchar(320) NOT NULL COMMENT '规范化邮箱',
  `CredentialHash` char(64) NOT NULL COMMENT '邀请凭据摘要',
  `RegistrationWayId` binary(16) NOT NULL COMMENT '注册方式标识',
  `Status` tinyint NOT NULL DEFAULT '0' COMMENT '邀请状态',
  `BoundUserId` binary(16) DEFAULT NULL COMMENT '已绑定账号标识',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  `ConsumedAtUtc` datetime(6) DEFAULT NULL COMMENT '凭据消费时间(UTC)',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '撤销时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`InvitationId`),
  KEY `FK_fn_identity_registration_invitation_RegistrationWay` (`RegistrationWayId`),
  KEY `IX_fn_identity_registration_invitation_TenantId_Normali_6d9152b8` (`TenantId`,`NormalizedEmail`,`Status`,`CreatedAtUtc` DESC,`InvitationId`),
  CONSTRAINT `CK_fn_identity_registration_invitation_CredentialHash` CHECK ((char_length(`CredentialHash`) = 64))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证注册邀请表';
CREATE TABLE `fn_identity_registration_policy` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `IsPublicRegistrationEnabled` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否允许公开注册入口',
  `RegistrationMode` tinyint NOT NULL DEFAULT '1' COMMENT '注册模式：0=禁用，1=仅邀请，2=开放',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='用户注册策略单例表';
CREATE TABLE `fn_identity_role` (
  `ScopeKey` varchar(64) NOT NULL COMMENT '作用域键',
  `Code` varchar(160) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '编码',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `IsSystem` tinyint(1) NOT NULL COMMENT '是否系统内置',
  `IsActive` tinyint(1) NOT NULL COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `IsSuperAdministrator` tinyint(1) NOT NULL DEFAULT '0',
  `Id` binary(16) NOT NULL,
  `TenantId` binary(16) DEFAULT NULL,
  `DataScopeKind` varchar(64) NOT NULL DEFAULT 'identity.data_scope.all',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_role_Scope_Code` (`ScopeKey`,`Code`),
  KEY `IX_fn_identity_role_Tenant` (`TenantId`,`IsActive`),
  CONSTRAINT `CK_fn_identity_role_SuperAdministratorScope` CHECK (((`IsSuperAdministrator` = false) or ((`IsSystem` = true) and (`TenantId` is null) and (`ScopeKey` = _utf8mb4'host'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证角色表';
CREATE TABLE `fn_identity_role_data_scope_unit` (
  `RoleId` binary(16) NOT NULL COMMENT '角色标识',
  `UnitId` binary(16) NOT NULL COMMENT '机构单元标识',
  PRIMARY KEY (`RoleId`,`UnitId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证角色数据范围机构表';
CREATE TABLE `fn_identity_role_field_grant` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RoleId` binary(16) NOT NULL COMMENT '角色标识',
  `ResourceKey` varchar(160) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '资源键',
  `FieldKey` varchar(160) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '字段键',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_role_field_grant_RoleResourceField` (`RoleId`,`ResourceKey`,`FieldKey`),
  KEY `IX_fn_identity_role_field_grant_RoleId` (`RoleId`),
  CONSTRAINT `CK_fn_identity_role_field_grant_FieldKey` CHECK ((char_length(`FieldKey`) between 1 and 160)),
  CONSTRAINT `CK_fn_identity_role_field_grant_ResourceKey` CHECK ((char_length(`ResourceKey`) between 3 and 160))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证角色字段授权表';
CREATE TABLE `fn_identity_role_permission` (
  `PermissionCode` varchar(160) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '权限码',
  `RoleId` binary(16) NOT NULL,
  PRIMARY KEY (`RoleId`,`PermissionCode`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证角色权限表';
CREATE TABLE `fn_identity_signature_nonce` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `AccessKeyId` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '访问密钥标识',
  `NonceDigest` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '随机数摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_signature_nonce_AccessKeyNonce` (`AccessKeyId`,`NonceDigest`),
  KEY `IX_fn_identity_signature_nonce_ExpiresAtUtc_Id` (`ExpiresAtUtc`,`Id`),
  CONSTRAINT `CK_fn_identity_signature_nonce_AccessKeyId` CHECK ((char_length(`AccessKeyId`) between 4 and 16)),
  CONSTRAINT `CK_fn_identity_signature_nonce_NonceDigest` CHECK ((char_length(`NonceDigest`) = 64))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证签名随机数表';
CREATE TABLE `fn_identity_tenant_invitation` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `TargetEmail` varchar(320) NOT NULL COMMENT '目标邮箱',
  `TargetUserId` binary(16) DEFAULT NULL COMMENT '目标用户标识',
  `InvitedByUserId` binary(16) NOT NULL COMMENT '邀请人用户标识',
  `MemberRole` varchar(32) NOT NULL COMMENT '成员角色',
  `TokenHash` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '邀请凭据摘要',
  `Status` varchar(32) NOT NULL COMMENT '邀请状态',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_tenant_invitation_TokenHash` (`TokenHash`),
  KEY `IX_fn_identity_tenant_invitation_TenantEmail` (`TenantId`,`TargetEmail`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份租户邀请表';
CREATE TABLE `fn_identity_tenant_member` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `MemberRole` varchar(32) NOT NULL COMMENT '成员角色',
  `Status` varchar(32) NOT NULL COMMENT '成员状态',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_tenant_member_TenantUser` (`TenantId`,`UserId`),
  KEY `IX_fn_identity_tenant_member_TenantId` (`TenantId`),
  KEY `IX_fn_identity_tenant_member_TenantId_MemberRole_Id` (`TenantId`,`MemberRole`,`Id`),
  KEY `IX_fn_identity_tenant_member_UserId_MemberRole` (`UserId`,`MemberRole`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份租户成员表';
CREATE TABLE `fn_identity_tenant_owner_transfer` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '所属企业标识',
  `OperationId` binary(16) NOT NULL COMMENT '调用方固定的交接操作标识',
  `ActorUserId` binary(16) NOT NULL COMMENT '实际交接操作者账号标识',
  `SourceMemberId` binary(16) DEFAULT NULL COMMENT '交接前所有者成员标识，首次建立为空',
  `SourceUserId` binary(16) DEFAULT NULL COMMENT '交接前所有者账号标识，首次建立为空',
  `SourcePreviousVersion` int DEFAULT NULL COMMENT '交接前源成员版本',
  `SourceVersion` int DEFAULT NULL COMMENT '交接后源成员版本',
  `TargetMemberId` binary(16) NOT NULL COMMENT '接收职责的成员标识',
  `TargetUserId` binary(16) NOT NULL COMMENT '接收职责的账号标识',
  `TargetPreviousVersion` int NOT NULL COMMENT '交接前目标成员版本',
  `TargetVersion` int NOT NULL COMMENT '交接后目标成员版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '交接事务提交事实时间(UTC)',
  `RequestDigest` char(64) NOT NULL COMMENT '仅绑定非敏感目标与版本的请求摘要',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_tenant_owner_transfer_TenantOperation` (`TenantId`,`OperationId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='企业所有者交接不可变回执及领域审计，不保存密码或TOTP';
CREATE TABLE `fn_identity_user` (
  `ScopeKey` varchar(64) NOT NULL COMMENT '作用域键',
  `Username` varchar(128) NOT NULL COMMENT '用户名',
  `NormalizedUsername` varchar(128) NOT NULL COMMENT '规范化用户名',
  `DisplayName` varchar(128) NOT NULL COMMENT '显示名称',
  `PasswordHash` varchar(1024) NOT NULL COMMENT '密码哈希',
  `IsActive` tinyint(1) NOT NULL COMMENT '是否启用',
  `FailedLoginCount` int NOT NULL DEFAULT '0' COMMENT '登录失败次数',
  `LockoutEndUtc` datetime(6) DEFAULT NULL COMMENT '锁定结束时间(UTC)',
  `SecurityStamp` varchar(64) NOT NULL COMMENT '安全戳',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `PreferredLocale` varchar(35) NOT NULL DEFAULT 'zh-CN',
  `ProfileVersion` int NOT NULL DEFAULT '1',
  `Id` binary(16) NOT NULL,
  `TenantId` binary(16) DEFAULT NULL,
  `AccountType` varchar(32) NOT NULL DEFAULT 'normal_user',
  `MustChangePassword` tinyint(1) NOT NULL DEFAULT '0',
  `PasswordChangedAtUtc` datetime(6) DEFAULT NULL,
  `RetiredAtUtc` datetime(6) DEFAULT NULL COMMENT 'Host 用户退役时间（UTC）；非空表示不可再启用',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_user_Scope_Username` (`ScopeKey`,`NormalizedUsername`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证用户表';
CREATE TABLE `fn_identity_user_mfa_recovery_code` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `CodeHash` binary(32) NOT NULL COMMENT '恢复码哈希',
  `ConsumedAtUtc` datetime(6) DEFAULT NULL COMMENT '消费时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_identity_user_mfa_recovery_code_UserId` (`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证 MFA 恢复码表';
CREATE TABLE `fn_identity_user_profile` (
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `Nickname` varchar(128) DEFAULT NULL COMMENT '昵称',
  `PhoneNumber` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL,
  `Email` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL,
  `EmployeeNumber` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL,
  `Gender` varchar(16) DEFAULT NULL COMMENT '性别',
  `JoinDateUtc` date DEFAULT NULL COMMENT '入职时间(UTC)',
  `SortOrder` int NOT NULL DEFAULT '100' COMMENT '排序顺序',
  `IdCardType` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL,
  `IdCardNumber` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL,
  `BirthDate` date DEFAULT NULL COMMENT '出生日期',
  `Ethnicity` varchar(64) DEFAULT NULL COMMENT '民族',
  `Address` varchar(512) DEFAULT NULL COMMENT '地址',
  `GraduatedSchool` varchar(256) DEFAULT NULL COMMENT '毕业院校',
  `EducationLevel` varchar(64) DEFAULT NULL COMMENT '学历',
  `PoliticalStatus` varchar(64) DEFAULT NULL COMMENT '政治面貌',
  `OfficePhone` varchar(32) DEFAULT NULL COMMENT '办公电话',
  `EmergencyContact` varchar(128) DEFAULT NULL COMMENT '紧急联系人',
  `EmergencyContactRelation` varchar(32) DEFAULT NULL,
  `EmergencyContactPhone` varchar(32) DEFAULT NULL COMMENT '紧急联系人电话',
  `EmergencyContactAddress` varchar(512) DEFAULT NULL COMMENT '紧急联系人地址',
  `Remark` varchar(512) DEFAULT NULL COMMENT '备注',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `AvatarFileId` binary(16) DEFAULT NULL,
  `SignatureFileId` binary(16) DEFAULT NULL,
  `AvatarClaimKey` varchar(200) DEFAULT NULL COMMENT '头像绑定代际引用键，空值兼容历史绑定',
  `SignatureClaimKey` varchar(200) DEFAULT NULL COMMENT '签名绑定代际引用键，空值兼容历史绑定',
  PRIMARY KEY (`UserId`),
  UNIQUE KEY `UX_fn_identity_user_profile_PhoneNumber` (`PhoneNumber`),
  UNIQUE KEY `UX_fn_identity_user_profile_Email` (`Email`),
  UNIQUE KEY `UX_fn_identity_user_profile_EmployeeNumber` (`EmployeeNumber`),
  UNIQUE KEY `UX_fn_identity_user_profile_IdCardType_IdCardNumber` (`IdCardType`,`IdCardNumber`),
  KEY `IX_fn_identity_user_profile_AvatarFileId` (`AvatarFileId`),
  KEY `IX_fn_identity_user_profile_SignatureFileId` (`SignatureFileId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证用户资料表';
CREATE TABLE `fn_identity_user_registration_way` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '所属租户标识',
  `Name` varchar(128) NOT NULL COMMENT '显示名称',
  `Code` varchar(64) NOT NULL COMMENT '稳定机器码',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `RoleId` binary(16) NOT NULL COMMENT '默认角色标识',
  `OrganizationUnitId` binary(16) NOT NULL COMMENT '默认机构单元标识',
  `PositionId` binary(16) DEFAULT NULL COMMENT '默认职位标识',
  `SortOrder` int NOT NULL DEFAULT '0' COMMENT '排序序号',
  `Remark` varchar(256) DEFAULT NULL COMMENT '管理员备注',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_identity_user_registration_way_TenantId_Name` (`TenantId`,`Name`),
  UNIQUE KEY `UX_fn_identity_user_registration_way_TenantId_Code` (`TenantId`,`Code`),
  KEY `FK_fn_identity_user_registration_way_Role` (`RoleId`),
  KEY `IX_fn_identity_user_registration_way_TenantId_SortOrder` (`TenantId`,`SortOrder`,`Name`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户用户注册方式表';
CREATE TABLE `fn_identity_user_role` (
  `UserId` binary(16) NOT NULL,
  `RoleId` binary(16) NOT NULL,
  PRIMARY KEY (`UserId`,`RoleId`),
  KEY `FK_fn_identity_user_role_Role` (`RoleId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证用户角色表';
CREATE TABLE `fn_identity_user_totp` (
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `SecretProtected` varchar(512) NOT NULL COMMENT '受保护密钥',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否启用',
  `ConfirmedAtUtc` datetime(6) DEFAULT NULL COMMENT '确认时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `LastAcceptedCounter` bigint DEFAULT NULL COMMENT '最近接受的中心登录 TOTP 步长，阻止重放',
  PRIMARY KEY (`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='身份认证用户 TOTP表';
CREATE TABLE `fn_import_export_profile` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7 逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '可信租户标识',
  `OwnerUserId` binary(16) NOT NULL COMMENT '不可变本人配置所有者',
  `SchemaKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '静态导入来源键',
  `WorksheetKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '静态工作表键',
  `Name` varchar(64) NOT NULL COMMENT '本人定义的有界配置名称',
  `HeaderFingerprint` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '有序目标表头的 SHA256 指纹，不表示业务规则版本',
  `ConfigurationJson` text NOT NULL COMMENT '规范化表头与字面列映射，不含业务行数据',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC 时间',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '最后修改 UTC 时间',
  `Version` bigint NOT NULL COMMENT '正整数并发版本',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_import_export_profile_Owner_Source` (`TenantId`,`OwnerUserId`,`SchemaKey`,`WorksheetKey`,`CreatedAtUtc` DESC,`Id` DESC),
  CONSTRAINT `CK_fn_import_export_profile_Config` CHECK ((json_valid(`ConfigurationJson`) and (length(`ConfigurationJson`) <= 16384))),
  CONSTRAINT `CK_fn_import_export_profile_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='按可信租户用户与静态来源隔离的个人导入列映射配置';
CREATE TABLE `fn_import_export_profile_scope` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7 逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '可信租户标识',
  `UserId` binary(16) NOT NULL COMMENT '可信用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '作用域首次创建 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_import_export_profile_scope_Tenant_User` (`TenantId`,`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='个人导入配置写入互斥作用域，不参与业务模块事务';
CREATE TABLE `fn_import_export_task` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `SchemaKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '结构键',
  `SchemaDisplayName` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '结构显示名',
  `WorksheetKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '工作表键',
  `SourceFileId` binary(16) NOT NULL COMMENT '源文件标识',
  `SourceFileName` varchar(260) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '源文件名',
  `StatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '状态键',
  `TotalRows` int NOT NULL COMMENT '总行数',
  `ValidRowCount` int NOT NULL COMMENT '有效行数',
  `InvalidRowCount` int NOT NULL COMMENT '无效行数',
  `PreviewRowsJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci COMMENT 'Preview Rows(JSON)',
  `ErrorCode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '错误码',
  `RequestedByUserId` binary(16) NOT NULL COMMENT '请求人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `PreviewCompletedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Preview Completed At(UTC)',
  `Version` bigint NOT NULL COMMENT '乐观并发版本号',
  `ProcessedRowCount` int NOT NULL DEFAULT '0',
  `SucceededRowCount` int NOT NULL DEFAULT '0',
  `ExecutionFailedRowCount` int NOT NULL DEFAULT '0',
  `NextLineNumber` int NOT NULL DEFAULT '0',
  `ExecutionRowsJson` longtext,
  `ErrorReceiptFileId` binary(16) DEFAULT NULL,
  `ExecutionStartedAtUtc` datetime(6) DEFAULT NULL,
  `ExecutionCompletedAtUtc` datetime(6) DEFAULT NULL,
  `LeaseId` binary(16) DEFAULT NULL COMMENT '当前执行租约标识',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '执行租约到期时间 UTC',
  `ColumnMappingJson` text COMMENT '创建时固化的有界列映射输入，后台不读取当前个人配置',
  `ActorSessionBindingJson` text COMMENT '本人显式排队操作绑定的会话，后台每阶段重新授权',
  `SourceExpiresAtUtc` datetime(6) NOT NULL DEFAULT ((utc_timestamp(6) + interval 7 day)) COMMENT '源工作簿固定保留截止时间，排队和执行中延后清理',
  `SourceReleaseStartedAtUtc` datetime(6) DEFAULT NULL COMMENT '源文件释放意图持久化时间，阻止重新排队',
  `SourceReleasedAtUtc` datetime(6) DEFAULT NULL COMMENT '源文件提供程序确认幂等释放完成的时间',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_import_export_task_TenantId_CreatedAtUtc` (`TenantId`,`CreatedAtUtc`,`Id`),
  KEY `IX_fn_import_export_task_SchemaKey` (`TenantId`,`SchemaKey`,`CreatedAtUtc`),
  KEY `IX_fn_import_export_task_TenantId_StatusKey_LeaseExpiresAtUtc` (`TenantId`,`StatusKey`,`LeaseExpiresAtUtc`,`CreatedAtUtc`,`Id`),
  KEY `IX_fn_import_export_task_Tenant_User_Created` (`TenantId`,`RequestedByUserId`,`CreatedAtUtc` DESC,`Id` DESC,`StatusKey`),
  KEY `ix_fn_import_export_task_source_retention` (`SourceReleasedAtUtc`,`SourceExpiresAtUtc`,`Id`,`TenantId`,`StatusKey`,`SourceReleaseStartedAtUtc`,`LeaseExpiresAtUtc`),
  CONSTRAINT `CK_fn_import_export_task_ActorSessionBindingJson` CHECK (((`ActorSessionBindingJson` is null) or (json_valid(`ActorSessionBindingJson`) and (length(`ActorSessionBindingJson`) <= 4096)))),
  CONSTRAINT `CK_fn_import_export_task_ColumnMappingJson` CHECK (((`ColumnMappingJson` is null) or (json_valid(`ColumnMappingJson`) and (length(`ColumnMappingJson`) <= 16896)))),
  CONSTRAINT `CK_fn_import_export_task_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'uploaded',_utf8mb4'preview_succeeded',_utf8mb4'preview_failed',_utf8mb4'queued',_utf8mb4'executing',_utf8mb4'execution_succeeded',_utf8mb4'execution_partial',_utf8mb4'execution_failed',_utf8mb4'canceled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='ImportExport 静态 Schema 导入任务表';
CREATE TABLE `fn_jobs_definition` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `JobKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '任务键',
  `DisplayName` varchar(200) NOT NULL COMMENT '显示名称',
  `Description` varchar(500) DEFAULT NULL COMMENT '描述',
  `IsEnabled` tinyint(1) NOT NULL COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `GroupName` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '分组名称',
  `AllowConcurrentExecutions` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否允许同一作业重叠执行',
  `HandlerKind` varchar(32) NOT NULL DEFAULT 'ping' COMMENT '内置执行器稳定机器码',
  `ArgsJson` longtext COMMENT '执行参数 JSON；ping 必须为 NULL',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_jobs_definition_JobKey` (`JobKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='后台任务定义表';
CREATE TABLE `fn_jobs_execution` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `JobDefinitionId` binary(16) NOT NULL COMMENT '任务定义标识',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `TriggerKind` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '触发类型',
  `ErrorMessage` varchar(2000) DEFAULT NULL COMMENT '错误消息',
  `StartedAtUtc` datetime(6) DEFAULT NULL COMMENT '开始时间(UTC)',
  `FinishedAtUtc` datetime(6) DEFAULT NULL COMMENT '结束时间(UTC)',
  `LeaseId` binary(16) DEFAULT NULL COMMENT '租约标识',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间(UTC)',
  `AttemptCount` int NOT NULL DEFAULT '0' COMMENT '尝试次数',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `NextAttemptAtUtc` datetime(6) DEFAULT NULL COMMENT '下次重试时间(UTC)',
  `JobScheduleId` binary(16) DEFAULT NULL COMMENT '任务调度标识',
  `ScheduledForUtc` datetime(6) DEFAULT NULL COMMENT '计划执行时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_jobs_execution_JobDefinitionCreatedAtUtc` (`JobDefinitionId`,`CreatedAtUtc`,`Id`),
  KEY `IX_fn_jobs_execution_PendingNextAttemptLease` (`Status`,`NextAttemptAtUtc`,`LeaseExpiresAtUtc`,`CreatedAtUtc`),
  KEY `IX_fn_jobs_execution_JobScheduleCreatedAtUtc` (`JobScheduleId`,`CreatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='后台任务执行记录表';
CREATE TABLE `fn_jobs_schedule` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `JobDefinitionId` binary(16) NOT NULL COMMENT '任务定义标识',
  `TriggerKind` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '触发类型',
  `CronExpression` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT 'Cron 表达式',
  `TimeZoneId` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '时区标识',
  `OneTimeAtUtc` datetime(6) DEFAULT NULL COMMENT '一次性触发时间(UTC)',
  `MisfirePolicy` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '错过触发策略',
  `IsEnabled` tinyint(1) NOT NULL COMMENT '是否启用',
  `NextExecutionAtUtc` datetime(6) DEFAULT NULL COMMENT '下次执行时间(UTC)',
  `LastExecutionAtUtc` datetime(6) DEFAULT NULL COMMENT '最后执行时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `NumberOfRuns` bigint NOT NULL DEFAULT '0' COMMENT '运行次数',
  `NumberOfErrors` bigint NOT NULL DEFAULT '0' COMMENT '错误次数',
  `StartTime` datetime(6) DEFAULT NULL COMMENT 'Start Time',
  `EndTime` datetime(6) DEFAULT NULL COMMENT '结束时间',
  `Args` varchar(500) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '调度参数(JSON)',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_jobs_schedule_JobDefinitionId` (`JobDefinitionId`),
  KEY `IX_fn_jobs_schedule_Due` (`TenantId`,`IsEnabled`,`NextExecutionAtUtc`,`Id`),
  CONSTRAINT `CK_fn_jobs_schedule_MisfirePolicy` CHECK ((`MisfirePolicy` in (_ascii'skip',_ascii'fire_once'))),
  CONSTRAINT `CK_fn_jobs_schedule_TriggerKind` CHECK ((`TriggerKind` in (_ascii'one_time',_ascii'cron'))),
  CONSTRAINT `CK_fn_jobs_schedule_TriggerShape` CHECK ((((`TriggerKind` = _ascii'one_time') and (`CronExpression` is null) and (`OneTimeAtUtc` is not null) and (`MisfirePolicy` = _ascii'fire_once')) or ((`TriggerKind` = _ascii'cron') and (`CronExpression` is not null) and (`OneTimeAtUtc` is null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='后台任务调度表';
CREATE TABLE `fn_jobs_worker_instance` (
  `InstanceId` binary(16) NOT NULL COMMENT 'Worker 实例标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `HostProfile` varchar(128) NOT NULL COMMENT '主机标识',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '启动时间(UTC)',
  `LastHeartbeatAtUtc` datetime(6) NOT NULL COMMENT '最近心跳(UTC)',
  `WorkerVersion` varchar(64) DEFAULT NULL COMMENT 'Worker 版本',
  PRIMARY KEY (`InstanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='后台任务 Worker 实例心跳表';
CREATE TABLE `fn_k3cloud_connection_config` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `BaseUrl` varchar(512) NOT NULL COMMENT '基础地址',
  `AcctId` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '账套标识',
  `Username` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '用户名',
  `PasswordProtected` longtext NOT NULL COMMENT '受保护的密码',
  `Lcid` int NOT NULL DEFAULT '2052' COMMENT '区域语言标识',
  `IsDefault` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否默认',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `LastTestedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Last Tested At(UTC)',
  `LastTestStatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '最近一次探测状态键',
  `LastTestMessage` varchar(512) DEFAULT NULL COMMENT '最近一次探测消息',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='金蝶云星空连接配置表';
CREATE TABLE `fn_k3cloud_document_sync` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ConnectionConfigId` binary(16) NOT NULL COMMENT '连接配置标识',
  `DocumentTypeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '单据类型键',
  `BusinessKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务键',
  `PayloadJson` longtext NOT NULL COMMENT 'Payload(JSON)',
  `StatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '状态键',
  `LastStepKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '最近步骤键',
  `ExternalBillId` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '外部单据标识',
  `ExternalBillNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '外部单据编号',
  `LastErrorCode` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '最后错误码',
  `LastErrorMessage` varchar(512) DEFAULT NULL COMMENT '最近一次错误消息',
  `SubmittedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Submitted At(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_k3cloud_document_sync_Connection_BusinessKey` (`ConnectionConfigId`,`DocumentTypeKey`,`BusinessKey`),
  KEY `IX_fn_k3cloud_document_sync_StatusKey` (`StatusKey`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_k3cloud_document_sync_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'pending',_utf8mb4'save_succeeded',_utf8mb4'submitted',_utf8mb4'save_failed',_utf8mb4'submit_failed',_utf8mb4'provider_unknown')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='金蝶云星空单据同步表';
CREATE TABLE `fn_messaging_cdc_heartbeat` (
  `Id` binary(16) NOT NULL COMMENT '固定 UUID v7 心跳身份',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '基础设施心跳更新时间',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_messaging_cdc_heartbeat_Id` CHECK ((`Id` = uuid_to_bin(_utf8mb4'01941f29-7c00-7000-8000-000000000001')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='CDC 基础设施心跳，不承载业务事件';
CREATE TABLE `fn_messaging_cutover_evidence` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的切流证明 UUID v7',
  `EventType` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '证明所属事件流的稳定消息类型',
  `SchemaVersion` int NOT NULL COMMENT '事件流结构版本',
  `ResourceFingerprint` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '环境配置与真实目标实例的 SHA256 摘要',
  `SourceDigest` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '权威样本完整摘要',
  `ShadowPositionDigest` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '完整影子扫描的固定起止位点摘要',
  `SampleCount` int NOT NULL COMMENT '已完整核对的样本数量',
  `VerifiedAtUtc` datetime(6) NOT NULL COMMENT '验证成功的 UTC 时间',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '证明失效的 UTC 时间',
  `OperatorUserId` binary(16) NOT NULL COMMENT '可信验证操作者标识',
  `Reason` varchar(512) NOT NULL COMMENT '请求生成证明的不可变运维理由',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_messaging_cutover_evidence_VerifiedAtUtc_Id` (`VerifiedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_messaging_cutover_evidence_SampleCount` CHECK ((`SampleCount` between 1 and 10000))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='切流影子验证与真实目标链路的短期证明';
CREATE TABLE `fn_messaging_dead_letter` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键，由应用生成 UUID v7',
  `ConsumerName` varchar(200) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原始失败消费者名称',
  `DlqTopic` varchar(249) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '真实死信 Topic',
  `DlqPartition` int NOT NULL COMMENT '死信分区编号',
  `DlqOffset` bigint NOT NULL COMMENT '死信分区中的唯一 Offset',
  `SourceTopic` varchar(249) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '首次失败来源 Topic',
  `SourcePartition` int NOT NULL COMMENT '首次失败来源分区',
  `SourceOffset` bigint NOT NULL COMMENT '首次失败来源 Offset',
  `MessageId` binary(16) DEFAULT NULL COMMENT '合法信封的消息标识，损坏消息可空',
  `MessageType` varchar(256) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '合法信封的稳定消息类型',
  `SchemaVersion` int DEFAULT NULL COMMENT '合法信封的结构版本',
  `TenantId` binary(16) DEFAULT NULL COMMENT '原事务可信租户标识，损坏或宿主消息可空',
  `Attempts` int NOT NULL COMMENT '失败时累计重试次数',
  `ErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '稳定失败原因码，不保存异常正文',
  `FirstFailedAtUtc` datetime(6) NOT NULL COMMENT '首次失败 UTC 时间',
  `LastFailedAtUtc` datetime(6) NOT NULL COMMENT '最近失败 UTC 时间',
  `CanReplay` tinyint(1) NOT NULL COMMENT '信封与消费者可用于受控重放',
  `ReplayedAtUtc` datetime(6) DEFAULT NULL COMMENT '首次受控重放提交的 UTC 时间',
  `SnapshotJson` longtext NOT NULL COMMENT '仅供内部重放的不可变消息快照，禁止直接返回客户端',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_messaging_dead_letter_DlqTopic_DlqPartition_DlqOffset` (`DlqTopic`,`DlqPartition`,`DlqOffset`),
  KEY `IX_fn_messaging_dead_letter_LastFailedAtUtc_Id` (`LastFailedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_messaging_dead_letter_Attempts` CHECK ((`Attempts` >= 0)),
  CONSTRAINT `CK_fn_messaging_dead_letter_Position` CHECK (((`DlqPartition` >= 0) and (`DlqOffset` >= 0) and (`SourcePartition` >= 0) and (`SourceOffset` >= 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='消息死信运维投影与不可变恢复快照';
CREATE TABLE `fn_messaging_domain_audit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ActionKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `EntityId` binary(16) NOT NULL COMMENT '实体标识',
  `Outcome` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '结果',
  `ActorUserId` binary(16) DEFAULT NULL COMMENT '操作者用户标识',
  `ActorDisplayName` varchar(128) DEFAULT NULL COMMENT '操作者显示名',
  `TraceId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪标识',
  `DiffSummaryJson` text COMMENT '差异摘要(JSON)',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_messaging_domain_audit_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  CONSTRAINT `CK_fn_messaging_domain_audit_Outcome` CHECK ((`Outcome` in (_ascii'requested',_ascii'success',_ascii'failure')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='消息投递领域审计表';
CREATE TABLE `fn_messaging_inbox_message` (
  `ConsumerName` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '消费者名称',
  `MessageId` binary(16) NOT NULL COMMENT '消息标识',
  `MessageType` varchar(256) NOT NULL COMMENT '消息类型',
  `SchemaVersion` int NOT NULL COMMENT 'Schema 版本',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `PayloadHash` binary(32) NOT NULL COMMENT '载荷哈希',
  `Status` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `Attempts` int NOT NULL DEFAULT '0' COMMENT '重试次数',
  `ReceivedAtUtc` datetime(6) NOT NULL COMMENT '接收时间(UTC)',
  `ProcessedAtUtc` datetime(6) DEFAULT NULL COMMENT '处理完成时间(UTC)',
  `LastErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '最后错误码',
  `LastError` varchar(512) DEFAULT NULL COMMENT '最后错误',
  PRIMARY KEY (`ConsumerName`,`MessageId`),
  CONSTRAINT `CK_fn_messaging_inbox_message_Attempts` CHECK ((`Attempts` >= 0)),
  CONSTRAINT `CK_fn_messaging_inbox_message_SchemaVersion` CHECK ((`SchemaVersion` > 0)),
  CONSTRAINT `CK_fn_messaging_inbox_message_Status` CHECK ((`Status` in (_utf8mb4'processing',_utf8mb4'processed',_utf8mb4'failed')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='消息收件箱，记录消费者幂等处理状态';
CREATE TABLE `fn_messaging_outbox_event` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `MessageType` varchar(256) NOT NULL COMMENT '消息类型',
  `SchemaVersion` int NOT NULL COMMENT 'Schema 版本',
  `ContentType` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容类型',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `PartitionKey` varchar(256) NOT NULL COMMENT '分区键',
  `CorrelationId` varchar(128) DEFAULT NULL COMMENT '关联标识',
  `CausationId` binary(16) DEFAULT NULL COMMENT '因果关联标识',
  `TraceParent` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪父级',
  `Producer` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '生产者标识',
  `Payload` longblob NOT NULL COMMENT '消息正文',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_messaging_outbox_event_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  CONSTRAINT `CK_fn_messaging_outbox_event_SchemaVersion` CHECK ((`SchemaVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='消息发件箱事件，供 CDC 中继投递';
CREATE TABLE `fn_messaging_replay_operation` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的重放操作 UUID v7',
  `RequestId` binary(16) NOT NULL COMMENT '客户端创建重试键，不作为逻辑主键',
  `EventType` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '权威目录中的事件类型',
  `SchemaVersion` int NOT NULL COMMENT '权威目录中的事件版本',
  `TopicCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '目标 Topic 机器码',
  `ConsumerName` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原业务 Inbox 订阅名',
  `RequestJson` longtext NOT NULL COMMENT '不可变的规范化请求，不包含载荷或凭据',
  `SnapshotJson` longtext COMMENT '固定资源和分区窗口及未确认意图',
  `State` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作稳定状态码',
  `AttemptCount` int NOT NULL COMMENT '已开始的执行代次数',
  `LeaseToken` binary(16) DEFAULT NULL COMMENT '当前或最近执行代次标识',
  `LeaseUntilUtc` datetime(6) DEFAULT NULL COMMENT '执行租约失效的 UTC 时间',
  `InFlightPartition` int DEFAULT NULL COMMENT '最近尚未确认消息的分区号',
  `InFlightOffset` bigint DEFAULT NULL COMMENT '最近尚未确认消息的 Broker 位点',
  `ProcessedCount` bigint NOT NULL COMMENT '已持久确认的新业务提交数量',
  `AlreadyProcessedCount` bigint NOT NULL COMMENT '已持久确认的 Inbox 去重数量',
  `RejectedCount` bigint NOT NULL COMMENT '已确认拒绝的尝试次数',
  `LastReasonCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '最近状态原因的稳定机器码',
  `OperatorUserId` binary(16) NOT NULL COMMENT '创建操作的可信用户标识',
  `OperatorDisplayName` varchar(128) NOT NULL COMMENT '创建时的操作者显示名快照',
  `Reason` varchar(512) NOT NULL COMMENT '创建操作时的不可变运维理由',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '操作创建的 UTC 时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近持久进度的 UTC 时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_messaging_replay_operation_RequestId` (`RequestId`),
  KEY `IX_fn_messaging_replay_operation_CreatedAtUtc_Id` (`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_messaging_replay_operation_Counts` CHECK (((`AttemptCount` >= 0) and (`ProcessedCount` >= 0) and (`AlreadyProcessedCount` >= 0) and (`RejectedCount` >= 0))),
  CONSTRAINT `CK_fn_messaging_replay_operation_Intent` CHECK ((((`InFlightPartition` is null) and (`InFlightOffset` is null)) or ((`InFlightPartition` >= 0) and (`InFlightOffset` >= 0)))),
  CONSTRAINT `CK_fn_messaging_replay_operation_Json` CHECK ((json_valid(`RequestJson`) and (length(`RequestJson`) <= 65536) and ((`SnapshotJson` is null) or (json_valid(`SnapshotJson`) and (length(`SnapshotJson`) <= 65536))))),
  CONSTRAINT `CK_fn_messaging_replay_operation_State` CHECK ((`State` in (_utf8mb4'prepared',_utf8mb4'running',_utf8mb4'partial',_utf8mb4'completed',_utf8mb4'cancel_requested',_utf8mb4'cancelled',_utf8mb4'result_unknown',_utf8mb4'blocked')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Host 范围重放操作与可恢复检查点';
CREATE TABLE `fn_messaging_rollback_operation` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的回退代次 UUID v7',
  `EventType` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作所属事件流的稳定消息类型',
  `SchemaVersion` int NOT NULL COMMENT '事件流结构版本，必须大于零',
  `Phase` int NOT NULL COMMENT '持久回退状态，包含外部动作意图与最终结果',
  `ResourcesJson` longtext COMMENT '暂停前冻结的控制资源快照，禁止向客户端返回',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '操作创建的 UTC 时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近一次状态迁移的 UTC 时间',
  `HasPauseIntent` tinyint(1) NOT NULL DEFAULT '0' COMMENT '曾经持久化暂停意图，恢复时不可丢失',
  `OperatorUserId` binary(16) DEFAULT NULL COMMENT '建立回退操作的可信操作者标识',
  `Reason` varchar(512) DEFAULT NULL COMMENT '建立回退操作的不可变运维理由',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_messaging_rollback_operation_CreatedAtUtc_Id` (`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_messaging_rollback_operation_Phase` CHECK ((`Phase` between 0 and 5)),
  CONSTRAINT `CK_fn_messaging_rollback_operation_SchemaVersion` CHECK ((`SchemaVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='事件交付回退操作与控制面恢复日志';
CREATE TABLE `fn_messaging_shadow_capture` (
  `Id` binary(16) NOT NULL COMMENT '采集控制记录的应用端 UUID v7 主键',
  `Generation` binary(16) NOT NULL COMMENT '当前采集代次，重新开始时生成新 UUID v7',
  `StartRequestId` binary(16) NOT NULL COMMENT '开始采集的幂等请求键',
  `MessageType` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '已登记的试点事件类型',
  `SchemaVersion` int NOT NULL COMMENT '已登记的事件版本',
  `State` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '采集状态 active、closed 或 blocked',
  `MaxEvents` int NOT NULL COMMENT '当前代次固定的消息预算',
  `MaxPayloadBytes` bigint NOT NULL COMMENT '当前代次固定的载荷字节预算',
  `CapturedCount` int NOT NULL COMMENT '与影子记录同事务确认的采集数量',
  `CapturedBytes` bigint NOT NULL COMMENT '已采集真实载荷字节总数',
  `MissingMetadataCount` int NOT NULL COMMENT '采集窗口内缺少元数据的业务写入数量',
  `LastReservedEventId` binary(16) DEFAULT NULL COMMENT '当前事务最后预留的真实 Legacy 消息标识',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '当前代次开始时间',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '当前代次不可延长的截止时间',
  `ClosedAtUtc` datetime(6) DEFAULT NULL COMMENT '实际关闭或阻断时间',
  `EndReason` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '关闭或阻断的稳定原因码',
  `OperatorUserId` binary(16) NOT NULL COMMENT '由可信认证上下文取得的操作者',
  `OperatorDisplayName` varchar(128) NOT NULL COMMENT '操作者显示名快照',
  `Reason` varchar(512) NOT NULL COMMENT '开始本代采集的人工理由',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '控制记录创建时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '控制记录最近更新时间',
  `StartExpectedGeneration` binary(16) DEFAULT NULL COMMENT '开始请求绑定的上一代，初次为空；用于完整幂等正文核对',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_messaging_shadow_capture_Generation` (`Generation`),
  UNIQUE KEY `UX_fn_messaging_shadow_capture_MessageType_SchemaVersion` (`MessageType`,`SchemaVersion`),
  CONSTRAINT `CK_fn_messaging_shadow_capture_Budget` CHECK (((`SchemaVersion` > 0) and (`MaxEvents` between 1 and 10000) and (`MaxPayloadBytes` between 1 and 33554432) and (`CapturedCount` between 0 and `MaxEvents`) and (`CapturedBytes` between 0 and `MaxPayloadBytes`) and (`MissingMetadataCount` >= 0))),
  CONSTRAINT `CK_fn_messaging_shadow_capture_State` CHECK ((`State` in (_utf8mb4'active',_utf8mb4'closed',_utf8mb4'blocked')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='按流唯一的受控影子采集会话';
CREATE TABLE `fn_messaging_shadow_event` (
  `Id` binary(16) NOT NULL COMMENT '原 Legacy 消息的 UUID v7，影子不另行生成身份',
  `CaptureGeneration` binary(16) NOT NULL COMMENT '来源采集代次，仅供隔离影子样本',
  `MessageType` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原始业务事件类型',
  `SchemaVersion` int NOT NULL COMMENT '原始业务事件版本',
  `ContentType` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原始序列化内容类型',
  `TenantId` binary(16) DEFAULT NULL COMMENT '原业务可信租户上下文',
  `PartitionKey` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '真实业务分区键，禁止临时伪造',
  `CorrelationId` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '原业务关联标识',
  `CausationId` binary(16) DEFAULT NULL COMMENT '原始因果消息标识',
  `TraceParent` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '经格式校验的 W3C 链路上下文',
  `Producer` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '真实业务生产者代码',
  `Payload` longblob NOT NULL COMMENT '原 Legacy 已序列化的同一份业务字节',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '原 Legacy 消息发生时间',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_messaging_shadow_event_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_messaging_shadow_event_CaptureGeneration_Id` (`CaptureGeneration`,`Id`),
  CONSTRAINT `CK_fn_messaging_shadow_event_Version` CHECK ((`SchemaVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='独立影子源；禁止作为正式业务发布源';
CREATE TABLE `fn_messaging_stream_ownership` (
  `MessageType` varchar(128) NOT NULL COMMENT '消息类型',
  `SchemaVersion` int NOT NULL COMMENT 'Schema 版本',
  `TopicCode` varchar(128) NOT NULL COMMENT '主题编码',
  `CurrentOwner` tinyint NOT NULL COMMENT '当前所有者',
  `PreviousOwner` tinyint NOT NULL COMMENT '上一任所有者',
  `CutoffEventId` binary(16) NOT NULL COMMENT '截止事件标识',
  `CutoffOccurredAtUtc` datetime(6) NOT NULL COMMENT '截止事件发生时间(UTC)',
  `CdcSourcePositionJson` longtext COMMENT 'CDC 源位置(JSON)',
  `OperatorUserId` binary(16) DEFAULT NULL COMMENT '操作人用户标识',
  `Reason` varchar(512) NOT NULL COMMENT '原因说明',
  `RollbackBoundaryEventId` binary(16) DEFAULT NULL COMMENT '回滚边界事件标识',
  `RollbackOccurredAtUtc` datetime(6) DEFAULT NULL COMMENT '回滚发生时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `RollbackState` tinyint NOT NULL DEFAULT '0' COMMENT '回滚状态',
  `RollbackGeneration` binary(16) DEFAULT NULL COMMENT '回滚代数',
  `RollbackPreparedAtUtc` datetime(6) DEFAULT NULL COMMENT '回滚准备时间(UTC)',
  `CdcKafkaBindingJson` longtext COMMENT '切流时冻结的 Kafka 资源身份与原窗口 JSON；缺失时禁止自动回退',
  PRIMARY KEY (`MessageType`,`SchemaVersion`),
  CONSTRAINT `CK_fn_messaging_stream_ownership_CurrentOwner` CHECK ((`CurrentOwner` between 0 and 2)),
  CONSTRAINT `CK_fn_messaging_stream_ownership_PreviousOwner` CHECK ((`PreviousOwner` between 0 and 2)),
  CONSTRAINT `CK_fn_messaging_stream_ownership_RollbackState` CHECK ((`RollbackState` between 0 and 1)),
  CONSTRAINT `CK_fn_messaging_stream_ownership_SchemaVersion` CHECK ((`SchemaVersion` between 1 and 65535))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='消息流发布所有权与回滚边界';
CREATE TABLE `fn_mqtt_client` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ClientKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '客户端键',
  `DisplayName` varchar(200) NOT NULL COMMENT '展示名称',
  `Description` varchar(1000) DEFAULT NULL COMMENT '说明',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `SortOrder` int NOT NULL DEFAULT '0' COMMENT '排序',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_mqtt_client_ClientKey` (`ClientKey`),
  KEY `IX_fn_mqtt_client_SortOrder` (`SortOrder`,`ClientKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='MQTT 客户端目录表';
CREATE TABLE `fn_mqtt_message` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识',
  `ClientId` binary(16) DEFAULT NULL COMMENT '客户端标识',
  `Topic` varchar(256) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '主题',
  `PayloadSizeBytes` int NOT NULL COMMENT '载荷大小(字节)',
  `Qos` int NOT NULL COMMENT 'QoS',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `IdempotencyKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '幂等键',
  `SummaryMessage` varchar(2000) DEFAULT NULL COMMENT '摘要或错误',
  `PublishedAtUtc` datetime(6) DEFAULT NULL COMMENT '发布时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人',
  `PayloadDigest` varchar(64) DEFAULT NULL COMMENT '原 UTF-8 正文 SHA-256 摘要；历史记录为空',
  `ScopeTenantKey` binary(16) GENERATED ALWAYS AS (coalesce(`TenantId`,0x00000000000000000000000000000000)) STORED COMMENT '作用域租户键；Host 空租户使用全零哨兵以进入唯一索引',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_mqtt_message_ScopeTenantKey_IdempotencyKey` (`ScopeTenantKey`,`IdempotencyKey`),
  KEY `FK_fn_mqtt_message_Client` (`ClientId`),
  KEY `IX_fn_mqtt_message_CreatedAtUtc` (`CreatedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_mqtt_message_Qos` CHECK ((`Qos` between 0 and 2)),
  CONSTRAINT `CK_fn_mqtt_message_Status` CHECK ((`Status` in (_ascii'pending',_ascii'published',_ascii'failed')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='MQTT 消息发布记录表';
CREATE TABLE `fn_notifications_announcement` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `Title` varchar(200) NOT NULL COMMENT '标题',
  `Content` varchar(4000) NOT NULL COMMENT '内容',
  `Kind` varchar(32) NOT NULL DEFAULT 'announcement',
  `AudienceKind` varchar(32) NOT NULL DEFAULT 'all',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `PublishedAtUtc` datetime(6) DEFAULT NULL COMMENT '发布时间(UTC)',
  `PublishedByUserId` binary(16) DEFAULT NULL,
  `RetractedAtUtc` datetime(6) DEFAULT NULL,
  `RetractedByUserId` binary(16) DEFAULT NULL,
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `ArchivedAtUtc` datetime(6) DEFAULT NULL COMMENT '公告移出日常管理列表的时间(UTC)；NULL 表示未归档',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_notifications_announcement_CreatedAtUtc` (`CreatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知公告表';
CREATE TABLE `fn_notifications_announcement_read_receipt` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `AnnouncementId` binary(16) NOT NULL COMMENT '公告标识',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `ReadAtUtc` datetime(6) NOT NULL COMMENT '已读时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_notifications_announcement_read_receipt_AnnouncementUser` (`AnnouncementId`,`UserId`),
  KEY `IX_fn_notifications_announcement_read_receipt_User_ReadAtUtc` (`UserId`,`ReadAtUtc`,`AnnouncementId`),
  KEY `IX_fn_notif_ann_read_rcpt_Announcement_ReadAt` (`AnnouncementId`,`ReadAtUtc`,`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知公告已读回执表';
CREATE TABLE `fn_notifications_announcement_target_organization` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `AnnouncementId` binary(16) NOT NULL COMMENT '公告标识',
  `TenantId` binary(16) NOT NULL COMMENT '机构所属租户标识',
  `OrganizationUnitId` binary(16) NOT NULL COMMENT '机构单元标识',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_announcement_target_organization` (`AnnouncementId`,`TenantId`,`OrganizationUnitId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='公告机构受众表';
CREATE TABLE `fn_notifications_announcement_target_user` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `AnnouncementId` binary(16) NOT NULL COMMENT '公告标识',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_announcement_target_user` (`AnnouncementId`,`UserId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='公告用户受众表';
CREATE TABLE `fn_notifications_binding` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `BindingKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '场景绑定稳定键',
  `DraftDispatchModeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '草稿路由模式键',
  `DraftJson` longtext NOT NULL COMMENT '草稿(JSON)',
  `DraftRevision` bigint NOT NULL COMMENT '草稿修订号',
  `LatestPublishedVersionId` binary(16) DEFAULT NULL COMMENT '最新已发布版本标识',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_binding_Scope_Key` (`TenantScopeKey`,`BindingKey`),
  CONSTRAINT `CK_fn_notifications_binding_Mode` CHECK ((`DraftDispatchModeKey` in (_utf8mb4'single',_utf8mb4'fan_out',_utf8mb4'failover',_utf8mb4'match'))),
  CONSTRAINT `CK_fn_notifications_binding_Revision` CHECK ((`DraftRevision` > 0)),
  CONSTRAINT `CK_fn_notifications_binding_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant'))),
  CONSTRAINT `CK_fn_notifications_binding_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知场景绑定表';
CREATE TABLE `fn_notifications_binding_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `BindingId` binary(16) NOT NULL COMMENT '场景绑定标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `ProducerKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务生产者键',
  `SceneKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务场景键',
  `ChannelKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '渠道键',
  `DispatchModeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '路由模式键',
  `BindingTargetsJson` longtext NOT NULL COMMENT '绑定目标(JSON)',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容哈希',
  `PublishedById` binary(16) NOT NULL COMMENT '发布人标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_binding_version_Number` (`BindingId`,`VersionNumber`),
  UNIQUE KEY `UX_fn_notifications_binding_version_Hash` (`BindingId`,`ContentHash`),
  CONSTRAINT `CK_fn_notifications_binding_version_Mode` CHECK ((`DispatchModeKey` in (_utf8mb4'single',_utf8mb4'fan_out',_utf8mb4'failover',_utf8mb4'match'))),
  CONSTRAINT `CK_fn_notifications_binding_version_Number` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知场景绑定版本表';
CREATE TABLE `fn_notifications_delivery` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `IntentId` binary(16) NOT NULL COMMENT '通知意图标识',
  `RecipientId` binary(16) NOT NULL COMMENT '收件人标识',
  `ChannelKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '渠道键',
  `ProviderProfileVersionId` binary(16) DEFAULT NULL COMMENT '渠道配置版本标识',
  `BindingVersionId` binary(16) DEFAULT NULL COMMENT '场景绑定版本标识',
  `StatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '投递状态键',
  `Revision` bigint NOT NULL DEFAULT '1' COMMENT '修订号',
  `LeaseOwnerKey` varchar(128) DEFAULT NULL COMMENT '租约持有者键',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间(UTC)',
  `LeaseGeneration` bigint NOT NULL DEFAULT '1' COMMENT '租约世代',
  `NextAttemptAtUtc` datetime(6) DEFAULT NULL COMMENT '下次重试时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `ContentSnapshotJson` longtext COMMENT '按收件人冻结的内容快照(JSON)',
  `PreferenceVersion` bigint DEFAULT NULL COMMENT '发送决策读取的偏好版本',
  `PolicyDecisionKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '发送政策决策键',
  `SuppressionReasonCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '抑制原因码',
  `AttemptBudgetUsed` bigint NOT NULL DEFAULT '0' COMMENT '已消耗的自动尝试预算',
  `DispatchLeaseGeneration` bigint DEFAULT NULL COMMENT '最近一次越过外发边界的租约世代，不证明厂商已调用成功',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_delivery_Recipient_Channel_Profile` (`RecipientId`,`ChannelKey`,`ProviderProfileVersionId`),
  KEY `FK_fn_notifications_delivery_Intent` (`IntentId`),
  KEY `FK_fn_notifications_delivery_ProfileVersion` (`ProviderProfileVersionId`),
  KEY `FK_fn_notifications_delivery_BindingVersion` (`BindingVersionId`),
  KEY `IX_fn_notifications_delivery_Created` (`CreatedAtUtc`,`Id`),
  KEY `IX_fn_notifications_delivery_Lease` (`StatusKey`,`NextAttemptAtUtc`,`LeaseExpiresAtUtc`),
  CONSTRAINT `CK_fn_notifications_delivery_LeaseGen` CHECK ((`LeaseGeneration` > 0)),
  CONSTRAINT `CK_fn_notifications_delivery_Revision` CHECK ((`Revision` > 0)),
  CONSTRAINT `CK_fn_notifications_delivery_Status` CHECK ((`StatusKey` in (_ascii'persisted',_ascii'accepted',_ascii'sent',_ascii'delivered',_ascii'unknown',_ascii'read',_ascii'failed',_ascii'suppressed',_ascii'dead_lettered')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知渠道投递表';
CREATE TABLE `fn_notifications_delivery_attempt` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DeliveryId` binary(16) NOT NULL COMMENT '投递标识',
  `AttemptNumber` int NOT NULL COMMENT '尝试序号',
  `LeaseOwnerKey` varchar(128) DEFAULT NULL COMMENT '租约持有者键',
  `LeaseGeneration` bigint NOT NULL COMMENT '租约世代',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间(UTC)',
  `ResultCategoryKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '结果类别键',
  `StatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '尝试状态键',
  `ProviderMessageId` varchar(128) DEFAULT NULL COMMENT '厂商消息标识',
  `ErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '错误码',
  `ReceiptDigest` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '回执摘要',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '开始时间(UTC)',
  `FinishedAtUtc` datetime(6) DEFAULT NULL COMMENT '结束时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_attempt_Delivery_Number` (`DeliveryId`,`AttemptNumber`),
  KEY `IX_fn_notifications_attempt_Started` (`StartedAtUtc`,`Id`),
  KEY `IX_fn_notifications_delivery_attempt_ProviderMessageId` (`ProviderMessageId`,`DeliveryId`),
  CONSTRAINT `CK_fn_notifications_attempt_LeaseGen` CHECK ((`LeaseGeneration` > 0)),
  CONSTRAINT `CK_fn_notifications_attempt_Number` CHECK ((`AttemptNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知投递尝试表';
CREATE TABLE `fn_notifications_dingtalk_approval_sync` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '租户作用域键',
  `WorkflowInstanceId` binary(16) NOT NULL COMMENT '工作流实例标识',
  `IdempotencyKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '幂等键',
  `DingTalkProcessInstanceId` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '钉钉审批实例标识',
  `ProcessCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '审批模板编码',
  `OriginatorUserId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '发起人 userId',
  `DeptId` bigint NOT NULL COMMENT '部门标识',
  `Title` varchar(256) NOT NULL COMMENT '审批标题',
  `Summary` varchar(2000) DEFAULT NULL COMMENT '审批摘要',
  `StatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '镜像状态键',
  `ExternalStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '钉钉状态',
  `ExternalResultKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '钉钉结果',
  `LastErrorCode` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '最近错误码',
  `LastSyncedAtUtc` datetime(6) DEFAULT NULL COMMENT '最近同步时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_dingtalk_approval_sync_Scope_Workflow` (`TenantScopeKey`,`WorkflowInstanceId`),
  KEY `IX_fn_notifications_dingtalk_approval_sync_StatusKey` (`StatusKey`,`UpdatedAtUtc`,`CreatedAtUtc`),
  KEY `IX_fn_notifications_dingtalk_approval_sync_ProcessInstance` (`DingTalkProcessInstanceId`),
  CONSTRAINT `CK_fn_notifications_dingtalk_approval_sync_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'pending_outbound',_utf8mb4'outbound_failed',_utf8mb4'running',_utf8mb4'completed',_utf8mb4'terminated')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='钉钉审批镜像同步记录表';
CREATE TABLE `fn_notifications_domain_audit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `IntentId` binary(16) DEFAULT NULL COMMENT '通知意图标识',
  `OperationKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `ActorUserId` binary(16) NOT NULL COMMENT '操作者用户标识',
  `ResourceTypeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '资源类型键',
  `ResourceId` binary(16) NOT NULL COMMENT '资源标识',
  `OutcomeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作结果键',
  `DetailJson` longtext COMMENT '审计详情(JSON)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `FK_fn_notifications_domain_audit_Intent` (`IntentId`),
  KEY `IX_fn_notifications_domain_audit_Created` (`CreatedAtUtc`,`Id`),
  KEY `IX_fn_notifications_domain_audit_Resource` (`ResourceTypeKey`,`ResourceId`,`CreatedAtUtc`),
  CONSTRAINT `CK_fn_notifications_domain_audit_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知领域审计表';
CREATE TABLE `fn_notifications_inbox_message` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `RecipientUserId` binary(16) NOT NULL COMMENT '接收人用户标识',
  `Title` varchar(200) NOT NULL COMMENT '标题',
  `Content` varchar(4000) NOT NULL COMMENT '内容',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `ReadAtUtc` datetime(6) DEFAULT NULL COMMENT '已读时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) DEFAULT NULL COMMENT '创建人用户标识',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL DEFAULT 'host' COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL DEFAULT 'host' COMMENT '租户作用域唯一键',
  `IntentId` binary(16) DEFAULT NULL COMMENT '通知意图标识',
  `ArchivedAtUtc` datetime(6) DEFAULT NULL COMMENT '个人归档时间（UTC），不改变已读状态',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '业务撤回时间（UTC），不承诺收回外发消息',
  `RevocationReason` varchar(128) DEFAULT NULL COMMENT '业务撤回的审计原因',
  `DeepLinkJson` varchar(512) DEFAULT NULL COMMENT '登录后受控资源引用，不构成访问授权',
  `ProducerKey` varchar(128) DEFAULT NULL COMMENT '生成通知的业务生产者稳定键',
  `SceneKey` varchar(128) DEFAULT NULL COMMENT '业务场景稳定键，用于收件箱筛选',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_inbox_Intent_Recipient` (`TenantScopeKey`,`IntentId`,`RecipientUserId`),
  KEY `IX_fn_notifications_inbox_message_RecipientCreatedAtUtc` (`RecipientUserId`,`CreatedAtUtc`,`Id`),
  KEY `IX_fn_notifications_inbox_message_RecipientUnread` (`RecipientUserId`,`Status`,`Id`),
  KEY `FK_fn_notifications_inbox_message_Intent` (`IntentId`),
  KEY `IX_fn_notifications_inbox_Scope_Unread` (`TenantScopeKey`,`RecipientUserId`,`Status`,`Id`),
  CONSTRAINT `CK_fn_notifications_inbox_message_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知收件箱消息表';
CREATE TABLE `fn_notifications_intent` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `ProducerKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务生产者键',
  `SceneKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务场景键',
  `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '幂等键',
  `TemplateVersionId` binary(16) NOT NULL COMMENT '模板版本标识',
  `BindingVersionId` binary(16) DEFAULT NULL COMMENT '场景绑定版本标识',
  `PolicyCategoryKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '政策类别键',
  `DispatchModeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '路由模式键',
  `RouteSnapshotJson` longtext NOT NULL COMMENT '路由快照(JSON)',
  `ParameterSnapshotJson` longtext NOT NULL COMMENT '参数快照(JSON)',
  `StatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '意图状态键',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `Revision` bigint NOT NULL DEFAULT '1' COMMENT '修订号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_intent_Idempotency` (`TenantScopeKey`,`ProducerKey`,`IdempotencyKey`),
  KEY `FK_fn_notifications_intent_TemplateVersion` (`TemplateVersionId`),
  KEY `FK_fn_notifications_intent_BindingVersion` (`BindingVersionId`),
  KEY `IX_fn_notifications_intent_Created` (`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_notifications_intent_Mode` CHECK ((`DispatchModeKey` in (_utf8mb4'single',_utf8mb4'fan_out',_utf8mb4'failover',_utf8mb4'match'))),
  CONSTRAINT `CK_fn_notifications_intent_Policy` CHECK ((`PolicyCategoryKey` in (_utf8mb4'mandatory',_utf8mb4'transactional',_utf8mb4'informational',_utf8mb4'marketing'))),
  CONSTRAINT `CK_fn_notifications_intent_Revision` CHECK ((`Revision` > 0)),
  CONSTRAINT `CK_fn_notifications_intent_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知意图表';
CREATE TABLE `fn_notifications_intent_attachment` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `IntentId` binary(16) NOT NULL COMMENT '通知意图标识',
  `FileId` binary(16) NOT NULL COMMENT '附件文件标识',
  `SortOrder` int NOT NULL COMMENT '排序序号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_intent_attachment_IntentFile` (`IntentId`,`FileId`),
  KEY `IX_fn_notifications_intent_attachment_IntentId` (`IntentId`),
  KEY `IX_fn_notifications_intent_attachment_FileId` (`FileId`),
  CONSTRAINT `CK_fn_notifications_intent_attachment_SortOrder` CHECK ((`SortOrder` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知意图邮件附件投影表';
CREATE TABLE `fn_notifications_preference` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `ChannelKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '渠道键',
  `ChannelOptedOut` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否关闭该渠道',
  `MarketingConsentGranted` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否授予营销同意',
  `QuietHoursJson` longtext COMMENT '静默时段(JSON)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_preference_Scope_User_Channel` (`TenantScopeKey`,`UserId`,`ChannelKey`),
  CONSTRAINT `CK_fn_notifications_preference_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant'))),
  CONSTRAINT `CK_fn_notifications_preference_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知偏好表';
CREATE TABLE `fn_notifications_producer_scene` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `ProducerKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务生产者键',
  `SceneKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务场景键',
  `PolicyCategoryKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '目录声明的政策类别键',
  `AllowedChannelKeysJson` longtext NOT NULL COMMENT '目录声明的合法渠道键(JSON)',
  `EmergencyOverrideAllowed` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否允许在静默时段紧急覆盖',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '目录项是否启用；停用后新意图失败关闭',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_producer_scene_Scene` (`TenantScopeKey`,`ProducerKey`,`SceneKey`),
  CONSTRAINT `CK_fn_notifications_producer_scene_Policy` CHECK ((`PolicyCategoryKey` in (_utf8mb4'mandatory',_utf8mb4'transactional',_utf8mb4'informational',_utf8mb4'marketing'))),
  CONSTRAINT `CK_fn_notifications_producer_scene_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant'))),
  CONSTRAINT `CK_fn_notifications_producer_scene_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知业务生产者与场景受控目录表';
CREATE TABLE `fn_notifications_provider_profile` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `ProfileKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '渠道配置稳定键',
  `ProviderTypeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '渠道类型键',
  `NonSecretConfigJson` longtext NOT NULL COMMENT '非密钥配置(JSON)',
  `SecretReference` varchar(256) DEFAULT NULL COMMENT '密钥引用',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否启用',
  `DraftRevision` bigint NOT NULL COMMENT '草稿修订号',
  `LatestPublishedVersionId` binary(16) DEFAULT NULL COMMENT '最新已发布版本标识',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_provider_profile_Scope_Key` (`TenantScopeKey`,`ProfileKey`),
  CONSTRAINT `CK_fn_notifications_provider_profile_Revision` CHECK ((`DraftRevision` > 0)),
  CONSTRAINT `CK_fn_notifications_provider_profile_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant'))),
  CONSTRAINT `CK_fn_notifications_provider_profile_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知渠道配置表';
CREATE TABLE `fn_notifications_provider_profile_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ProfileId` binary(16) NOT NULL COMMENT '渠道配置标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `ProviderTypeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '渠道类型键',
  `AdapterVersion` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '适配器版本',
  `NonSecretConfigJson` longtext NOT NULL COMMENT '非密钥配置(JSON)',
  `SecretReference` varchar(256) DEFAULT NULL COMMENT '密钥引用',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容哈希',
  `PublishedById` binary(16) NOT NULL COMMENT '发布人标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_profile_version_Number` (`ProfileId`,`VersionNumber`),
  UNIQUE KEY `UX_fn_notifications_profile_version_Hash` (`ProfileId`,`ContentHash`),
  CONSTRAINT `CK_fn_notifications_profile_version_Number` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知渠道配置版本表';
CREATE TABLE `fn_notifications_quota_counter` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `PolicyId` binary(16) NOT NULL COMMENT '配额政策标识',
  `WindowStartUtc` datetime(6) NOT NULL COMMENT '窗口起点(UTC)',
  `WindowSeconds` int NOT NULL COMMENT '窗口长度（秒）',
  `ReservedCount` int NOT NULL DEFAULT '0' COMMENT '累计预留次数；含已核销与暂挂对账',
  `ConsumedCount` int NOT NULL DEFAULT '0' COMMENT '成功核销次数',
  `ReleasedCount` int NOT NULL DEFAULT '0' COMMENT '确定未发送而释放的次数；释放后额度回到窗口',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_quota_counter_Window` (`PolicyId`,`WindowStartUtc`),
  CONSTRAINT `CK_fn_notifications_quota_counter_Counts` CHECK (((`ReservedCount` >= 0) and (`ConsumedCount` >= 0) and (`ReleasedCount` >= 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知发送配额窗口计数器；在飞占用=ReservedCount-ReleasedCount';
CREATE TABLE `fn_notifications_quota_policy` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `DimensionKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '配额维度键：provider/tenant/producer/scene',
  `DimensionValue` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '配额维度取值；* 表示该维度全部取值',
  `WindowSeconds` int NOT NULL COMMENT '固定窗口长度（秒）；窗口起点按 Unix 时间对齐',
  `MaxCount` int NOT NULL COMMENT '单个窗口内允许的发送上限（不含已释放的确定未发送）',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '政策是否启用；停用的政策不再参与配额解析',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_quota_policy_Scope` (`TenantScopeKey`,`DimensionKey`,`DimensionValue`),
  CONSTRAINT `CK_fn_notifications_quota_policy_Dimension` CHECK ((`DimensionKey` in (_utf8mb4'provider',_utf8mb4'tenant',_utf8mb4'producer',_utf8mb4'scene'))),
  CONSTRAINT `CK_fn_notifications_quota_policy_MaxCount` CHECK ((`MaxCount` > 0)),
  CONSTRAINT `CK_fn_notifications_quota_policy_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant'))),
  CONSTRAINT `CK_fn_notifications_quota_policy_Version` CHECK ((`Version` > 0)),
  CONSTRAINT `CK_fn_notifications_quota_policy_Window` CHECK ((`WindowSeconds` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知发送配额政策表；子租户精确声明优先于 host 通配声明';
CREATE TABLE `fn_notifications_quota_reservation` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DeliveryId` binary(16) NOT NULL COMMENT '投递标识',
  `PolicyId` binary(16) NOT NULL COMMENT '配额政策标识',
  `DimensionKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '配额维度键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `WindowStartUtc` datetime(6) NOT NULL COMMENT '预留所属窗口起点(UTC)',
  `LeaseGeneration` bigint NOT NULL COMMENT '预留所属领取世代；同一次领取只占额一次',
  `StateKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '预留状态：reserved/consumed/released/pending_reconciliation',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_quota_reservation_Attempt` (`DeliveryId`,`PolicyId`,`LeaseGeneration`),
  KEY `FK_fn_notifications_quota_reservation_Policy` (`PolicyId`),
  CONSTRAINT `CK_fn_notifications_quota_reservation_LeaseGen` CHECK ((`LeaseGeneration` > 0)),
  CONSTRAINT `CK_fn_notifications_quota_reservation_State` CHECK ((`StateKey` in (_utf8mb4'reserved',_utf8mb4'consumed',_utf8mb4'released',_utf8mb4'pending_reconciliation')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知发送配额预留台账；一次领取一批预留，按结果核销、释放或暂挂对账';
CREATE TABLE `fn_notifications_receipt` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ProviderTypeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '渠道类型键',
  `ProviderMessageId` varchar(128) DEFAULT NULL COMMENT '厂商消息标识',
  `ReceiptIdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '回执幂等键',
  `DeliveryId` binary(16) DEFAULT NULL COMMENT '投递标识',
  `ExternalStatusKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '外部回执状态键',
  `MappedStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '映射后的投递状态键',
  `PayloadDigest` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '载荷摘要',
  `ReceivedAtUtc` datetime(6) NOT NULL COMMENT '接收时间(UTC)',
  `ProcessedAtUtc` datetime(6) DEFAULT NULL COMMENT '处理完成时间(UTC)',
  `ProcessStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '回执处理状态键',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_receipt_Idempotency` (`ProviderTypeKey`,`ReceiptIdempotencyKey`),
  KEY `FK_fn_notifications_receipt_Delivery` (`DeliveryId`),
  KEY `IX_fn_notifications_receipt_Received` (`ReceivedAtUtc`,`Id`),
  KEY `IX_fn_notifications_receipt_ProcessStatusKey` (`ProcessStatusKey`,`ReceivedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_notifications_receipt_Mapped` CHECK ((`MappedStatusKey` in (_ascii'persisted',_ascii'accepted',_ascii'sent',_ascii'delivered',_ascii'unknown',_ascii'read',_ascii'failed',_ascii'suppressed',_ascii'dead_lettered')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知投递回执表';
CREATE TABLE `fn_notifications_recipient` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `IntentId` binary(16) NOT NULL COMMENT '通知意图标识',
  `RecipientTypeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '收件人类型键',
  `RecipientKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '收件人稳定键',
  `UserId` binary(16) DEFAULT NULL COMMENT '用户标识',
  `AddressDigest` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '地址摘要',
  `ResolutionStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '解析状态键',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_recipient_Intent_Key` (`IntentId`,`RecipientTypeKey`,`RecipientKey`),
  CONSTRAINT `CK_fn_notifications_recipient_Status` CHECK ((`ResolutionStatusKey` in (_utf8mb4'pending',_utf8mb4'resolved',_utf8mb4'failed')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知收件人表';
CREATE TABLE `fn_notifications_recipient_endpoint` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `ProviderProfileVersionId` binary(16) NOT NULL COMMENT '渠道配置版本标识',
  `EndpointKindKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '端点类型键',
  `ProtectedValue` varchar(1024) NOT NULL COMMENT '受保护的端点原值',
  `MaskedValue` varchar(128) NOT NULL COMMENT '脱敏后的端点值',
  `VerificationStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '端点验证状态键',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_endpoint_Scope_User_Profile_Kind` (`TenantScopeKey`,`UserId`,`ProviderProfileVersionId`,`EndpointKindKey`),
  KEY `FK_fn_notifications_endpoint_ProfileVersion` (`ProviderProfileVersionId`),
  CONSTRAINT `CK_fn_notifications_endpoint_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant'))),
  CONSTRAINT `CK_fn_notifications_endpoint_Verification` CHECK ((`VerificationStatusKey` in (_utf8mb4'pending',_utf8mb4'verified',_utf8mb4'failed')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知收件端点表';
CREATE TABLE `fn_notifications_recipient_endpoint_challenge` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RecipientEndpointId` binary(16) NOT NULL COMMENT '收件端点标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `CodeHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '验证码哈希',
  `AttemptCount` int NOT NULL DEFAULT '0' COMMENT '已尝试次数',
  `MaxAttempts` int NOT NULL DEFAULT '5' COMMENT '最大尝试次数',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  `ConsumedAtUtc` datetime(6) DEFAULT NULL COMMENT '消费时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_notifications_endpoint_challenge_Endpoint_Active` (`RecipientEndpointId`,`ConsumedAtUtc`,`ExpiresAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='收件端点验证码挑战表';
CREATE TABLE `fn_notifications_subscription_grant` (
  `Id` binary(16) NOT NULL COMMENT '应用生成的授权台账标识',
  `BindingId` binary(16) NOT NULL COMMENT '用户与应用绑定标识',
  `TemplateId` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '微信订阅模板标识',
  `AuthorizationId` binary(16) NOT NULL COMMENT '客户端订阅交互幂等标识，不代表厂商可信库存',
  `ReportedStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '首次客户端上报的不可变接受或拒绝状态，用于拒绝冲突重放',
  `StateKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '本地授权可用、预留、核销或待对账状态',
  `DeliveryId` binary(16) DEFAULT NULL COMMENT '预留该授权的投递标识',
  `LeaseGeneration` bigint DEFAULT NULL COMMENT '预留投递租约世代',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '本地授权事实登记时间（UTC）',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_subscription_grant_Authorization` (`BindingId`,`TemplateId`,`AuthorizationId`),
  KEY `IX_fn_notifications_subscription_grant_DeliveryId` (`DeliveryId`,`StateKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='一次性本地订阅同意台账，客户端记录不是厂商库存证明';
CREATE TABLE `fn_notifications_template` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `TemplateKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '模板稳定键',
  `ChannelKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '渠道键',
  `ContentCategoryKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容政策类别键',
  `DraftSubject` varchar(256) NOT NULL COMMENT '草稿主题',
  `DraftBodyJson` longtext NOT NULL COMMENT '草稿正文(JSON)',
  `DraftParameterSchemaJson` longtext NOT NULL COMMENT '草稿参数结构(JSON)',
  `DraftRevision` bigint NOT NULL COMMENT '草稿修订号',
  `LatestPublishedVersionId` binary(16) DEFAULT NULL COMMENT '最新已发布版本标识',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `LocaleTag` varchar(35) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL DEFAULT 'zh-CN',
  `DefaultLocaleTag` varchar(35) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL DEFAULT 'zh-CN',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_template_Scope_Key_Locale` (`TenantScopeKey`,`TemplateKey`,`LocaleTag`),
  CONSTRAINT `CK_fn_notifications_template_Category` CHECK ((`ContentCategoryKey` in (_ascii'mandatory',_ascii'transactional',_ascii'informational',_ascii'marketing'))),
  CONSTRAINT `CK_fn_notifications_template_Revision` CHECK ((`DraftRevision` > 0)),
  CONSTRAINT `CK_fn_notifications_template_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant'))),
  CONSTRAINT `CK_fn_notifications_template_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知模板表';
CREATE TABLE `fn_notifications_template_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TemplateId` binary(16) NOT NULL COMMENT '模板标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `SchemaVersion` int NOT NULL COMMENT 'Schema 版本',
  `Subject` varchar(256) NOT NULL COMMENT '主题',
  `BodyJson` longtext NOT NULL COMMENT 'Body(JSON)',
  `ParameterSchemaJson` longtext NOT NULL COMMENT '参数结构(JSON)',
  `ContentClassificationKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容安全分级键',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容哈希',
  `PublishedById` binary(16) NOT NULL COMMENT '发布人标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  `LocaleTag` varchar(35) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL DEFAULT 'zh-CN',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_template_version_Number` (`TemplateId`,`VersionNumber`),
  UNIQUE KEY `UX_fn_notifications_template_version_Hash` (`TemplateId`,`ContentHash`),
  CONSTRAINT `CK_fn_notifications_template_version_Number` CHECK ((`VersionNumber` > 0)),
  CONSTRAINT `CK_fn_notifications_template_version_Schema` CHECK ((`SchemaVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='通知模板版本表';
CREATE TABLE `fn_notifications_wechat_miniprogram_binding` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '租户作用域键',
  `UserId` binary(16) NOT NULL COMMENT '平台用户标识',
  `AppId` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '小程序 AppId',
  `ProviderProfileVersionId` binary(16) NOT NULL COMMENT '渠道配置版本',
  `OpenIdProtected` text NOT NULL COMMENT '受保护 OpenId',
  `OpenIdMask` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'OpenId 掩码',
  `OpenIdSha256Hex` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'OpenId 指纹',
  `UnionIdProtected` text COMMENT '受保护 UnionId',
  `UnionIdMask` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT 'UnionId 掩码',
  `VerificationStatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '绑定状态',
  `RecipientEndpointId` binary(16) DEFAULT NULL COMMENT '关联收件端点',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_notifications_wechat_miniprogram_binding_Scope_User_App` (`TenantScopeKey`,`UserId`,`AppId`),
  UNIQUE KEY `UX_fn_notifications_wechat_miniprogram_binding_Scope_App_OpenId` (`TenantScopeKey`,`AppId`,`OpenIdSha256Hex`),
  CONSTRAINT `CK_fn_notifications_wechat_miniprogram_binding_StatusKey` CHECK ((`VerificationStatusKey` in (_utf8mb4'verified',_utf8mb4'revoked')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='微信小程序 OpenId 绑定表';
CREATE TABLE `fn_notifications_wechat_miniprogram_subscription` (
  `BindingId` binary(16) NOT NULL COMMENT '绑定标识',
  `TemplateId` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '订阅模板标识',
  `StatusKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '授权状态',
  `AuthorizedAtUtc` datetime(6) NOT NULL COMMENT '授权时间(UTC)',
  PRIMARY KEY (`BindingId`,`TemplateId`),
  CONSTRAINT `CK_fn_notifications_wechat_miniprogram_subscription_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'accepted',_utf8mb4'rejected')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='微信小程序订阅消息授权表';
CREATE TABLE `fn_ocr_id_card_task` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `SourceFileId` binary(16) NOT NULL COMMENT '源文件标识',
  `StatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '状态键',
  `RecognizedName` varchar(64) DEFAULT NULL COMMENT '识别出的姓名',
  `RecognizedIdNumber` varchar(32) DEFAULT NULL COMMENT '识别出的证件号',
  `RecognizedGender` varchar(16) DEFAULT NULL COMMENT '识别出的性别',
  `RecognizedNation` varchar(32) DEFAULT NULL COMMENT '识别出的民族',
  `RecognizedAddress` varchar(256) DEFAULT NULL COMMENT '识别出的地址',
  `RecognizedBirthDate` varchar(32) DEFAULT NULL COMMENT '识别出的出生日期',
  `ConfirmedName` varchar(64) DEFAULT NULL COMMENT '确认后的姓名',
  `ConfirmedIdNumber` varchar(32) DEFAULT NULL COMMENT '确认后的证件号',
  `ConfirmedGender` varchar(16) DEFAULT NULL COMMENT '确认后的性别',
  `ConfirmedNation` varchar(32) DEFAULT NULL COMMENT '确认后的民族',
  `ConfirmedAddress` varchar(256) DEFAULT NULL COMMENT '确认后的地址',
  `ConfirmedBirthDate` varchar(32) DEFAULT NULL COMMENT '确认后的出生日期',
  `RawResultJson` longtext COMMENT 'Raw Result(JSON)',
  `FailureMessage` varchar(512) DEFAULT NULL COMMENT '失败消息',
  `RecognizedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Recognized At(UTC)',
  `ConfirmedAtUtc` datetime(6) DEFAULT NULL COMMENT '确认时间(UTC)',
  `RejectedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Rejected At(UTC)',
  `ConfirmedByUserId` binary(16) DEFAULT NULL COMMENT '确认人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_ocr_id_card_task_StatusKey` (`StatusKey`,`CreatedAtUtc` DESC,`Id` DESC),
  CONSTRAINT `CK_fn_ocr_id_card_task_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'pending',_utf8mb4'recognized',_utf8mb4'failed',_utf8mb4'confirmed',_utf8mb4'rejected',_utf8mb4'provider_unknown')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OCR身份证识别任务表';
CREATE TABLE `fn_ocr_provider_config` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ProviderKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '存储提供程序键',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `BaseUrl` varchar(512) NOT NULL COMMENT '基础地址',
  `ApiKeyProtected` longtext COMMENT '受保护的 API 密钥',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否启用',
  `LastTestedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Last Tested At(UTC)',
  `LastTestStatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '最近一次探测状态键',
  `LastTestMessage` varchar(512) DEFAULT NULL COMMENT '最近一次探测消息',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_ocr_provider_config_ProviderKey` (`ProviderKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='OCR提供程序配置表';
CREATE TABLE `fn_organization_position` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `Code` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '编码',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `UnitId` binary(16) DEFAULT NULL,
  `PositionLevelId` binary(16) DEFAULT NULL,
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_organization_position_Tenant_Code` (`TenantId`,`Code`),
  KEY `IX_fn_organization_position_Tenant_DisplayOrder` (`TenantId`,`DisplayOrder`,`Code`),
  KEY `FK_fn_organization_position_Unit` (`UnitId`),
  KEY `IX_fn_organization_position_Tenant_Unit` (`TenantId`,`UnitId`),
  KEY `FK_fn_organization_position_PositionLevel` (`PositionLevelId`),
  KEY `IX_fn_organization_position_Tenant_PositionLevel` (`TenantId`,`PositionLevelId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='组织机构岗位表';
CREATE TABLE `fn_organization_position_import` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '所属租户标识',
  `TaskId` binary(16) NOT NULL COMMENT '导入任务关联标识，不建立跨模块外键',
  `LineNumber` int NOT NULL COMMENT '原始工作簿行号，从一开始',
  `PayloadHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '不可变导入行载荷 SHA256 摘要',
  `PositionId` binary(16) DEFAULT NULL COMMENT '已完成的岗位标识，占位与业务写入同事务',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_organization_position_import_Tenant_Task_Line` (`TenantId`,`TaskId`,`LineNumber`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='岗位导入幂等回执';
CREATE TABLE `fn_organization_position_level` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `Code` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '编码',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_organization_position_level_Tenant_Code` (`TenantId`,`Code`),
  KEY `IX_fn_organization_position_level_Tenant_DisplayOrder` (`TenantId`,`DisplayOrder`,`Code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='组织机构职级表';
CREATE TABLE `fn_organization_registration_assignment` (
  `Id` binary(16) NOT NULL COMMENT '注册分配意图的应用端 UUID v7',
  `TenantId` binary(16) NOT NULL COMMENT '可信租户标识',
  `MemberId` binary(16) NOT NULL COMMENT '来源成员关系标识',
  `MemberVersion` int NOT NULL COMMENT '激活后的成员版本',
  `UserId` binary(16) NOT NULL COMMENT '目标账号标识',
  `UnitId` binary(16) NOT NULL COMMENT '目标机构单元标识',
  `PositionId` binary(16) DEFAULT NULL COMMENT '可选目标职位标识',
  `Status` varchar(16) NOT NULL COMMENT 'Pending、Completed 或 Skipped',
  `ErrorCode` varchar(160) DEFAULT NULL COMMENT '最近一次稳定错误码',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '激活事实时间',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '下次处理时间',
  `Version` bigint NOT NULL COMMENT '本地并发版本',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_organization_registration_assignment_Due` (`Status`,`DueAtUtc`,`Id`),
  CONSTRAINT `CK_fn_organization_registration_assignment_Status` CHECK ((`Status` in (_utf8mb4'Pending',_utf8mb4'Completed',_utf8mb4'Skipped'))),
  CONSTRAINT `CK_fn_organization_registration_assignment_Version` CHECK (((`Version` > 0) and (`MemberVersion` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='注册方式组织分配的持久恢复意图';
CREATE TABLE `fn_organization_reporting_guard` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUIDv7串行门闩标识',
  `TenantId` binary(16) NOT NULL COMMENT '可信租户标识；每个租户只有一个写门闩',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_organization_reporting_guard_tenant` (`TenantId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户直属汇报图写入串行门闩；不保存身份资料';
CREATE TABLE `fn_organization_reporting_line` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUIDv7汇报关系标识',
  `TenantId` binary(16) NOT NULL COMMENT '认证上下文中的可信租户标识',
  `EmployeeUserId` binary(16) NOT NULL COMMENT '当前租户的人员标识；身份由Identity验证',
  `ManagerUserId` binary(16) DEFAULT NULL COMMENT '明确直属上级标识；空值表示没有直属上级',
  `Revision` bigint NOT NULL COMMENT '直属关系的乐观锁修订',
  `UpdatedById` binary(16) NOT NULL COMMENT '认证上下文中的实际操作人',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近变更时间；统一UTC微秒精度',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_organization_reporting_line_employee` (`TenantId`,`EmployeeUserId`),
  CONSTRAINT `ck_fn_organization_reporting_line_state` CHECK (((`Revision` > 0) and (`EmployeeUserId` <> 0x00000000000000000000000000000000) and ((`ManagerUserId` is null) or ((`ManagerUserId` <> `EmployeeUserId`) and (`ManagerUserId` <> 0x00000000000000000000000000000000)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='人员明确配置的直属汇报关系；不从部门或职级推定';
CREATE TABLE `fn_organization_unit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ParentId` binary(16) DEFAULT NULL COMMENT '父级标识',
  `Code` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '编码',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_organization_unit_Tenant_Code` (`TenantId`,`Code`),
  KEY `FK_fn_organization_unit_Parent` (`ParentId`),
  KEY `IX_fn_organization_unit_Tenant_Parent` (`TenantId`,`ParentId`,`DisplayOrder`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='组织机构机构单元表';
CREATE TABLE `fn_organization_unit_leadership` (
  `Id` binary(16) NOT NULL COMMENT '复用机构逻辑主键的一对一配置标识',
  `TenantId` binary(16) NOT NULL COMMENT '由当前可信租户及所属机构确定的租户标识',
  `LeaderUserId` binary(16) DEFAULT NULL COMMENT '明确配置的负责人；空值表示尚无负责人',
  `Revision` bigint NOT NULL COMMENT '负责人配置的乐观锁修订',
  `UpdatedById` binary(16) NOT NULL COMMENT '认证上下文中的实际配置人标识',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近配置时间；统一UTC微秒精度',
  PRIMARY KEY (`Id`),
  CONSTRAINT `ck_fn_organization_unit_leadership_state` CHECK (((`Revision` > 0) and ((`LeaderUserId` is null) or (`LeaderUserId` <> 0x00000000000000000000000000000000))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='机构明确授权的负责人配置；不从隶属成员推定';
CREATE TABLE `fn_organization_user_position` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `PositionId` binary(16) NOT NULL COMMENT '岗位标识',
  `IsPrimary` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否主关联',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_organization_user_position_Tenant_User_Position` (`TenantId`,`UserId`,`PositionId`),
  KEY `FK_fn_organization_user_position_Position` (`PositionId`),
  KEY `IX_fn_organization_user_position_Tenant_User` (`TenantId`,`UserId`,`IsPrimary`),
  KEY `IX_fn_organization_user_position_Tenant_Position` (`TenantId`,`PositionId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='组织机构用户岗位表';
CREATE TABLE `fn_organization_user_unit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `UnitId` binary(16) NOT NULL COMMENT '机构单元标识',
  `IsPrimary` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否主关联',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `PublishedProjectionVersion` int NOT NULL DEFAULT '0' COMMENT '已发布读投影源版本',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_organization_user_unit_Tenant_User_Unit` (`TenantId`,`UserId`,`UnitId`),
  KEY `FK_fn_organization_user_unit_Unit` (`UnitId`),
  KEY `IX_fn_organization_user_unit_Tenant_User` (`TenantId`,`UserId`,`IsPrimary`),
  KEY `IX_fn_organization_user_unit_Tenant_Unit` (`TenantId`,`UnitId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='组织机构用户机构表';
CREATE TABLE `fn_outbox_message` (
  `SchemaVersion` int NOT NULL COMMENT 'Schema 版本',
  `ContentType` varchar(128) NOT NULL COMMENT '内容类型',
  `TraceId` varchar(32) DEFAULT NULL COMMENT '追踪标识',
  `Payload` longblob NOT NULL COMMENT '消息正文',
  `Attempts` int NOT NULL DEFAULT '0' COMMENT '重试次数',
  `Error` varchar(2000) DEFAULT NULL COMMENT '错误信息',
  `Id` binary(16) NOT NULL,
  `TenantId` binary(16) DEFAULT NULL,
  `LockId` binary(16) DEFAULT NULL,
  `MessageType` varchar(256) NOT NULL,
  `OccurredAtUtc` datetime(6) NOT NULL,
  `ProcessedAtUtc` datetime(6) DEFAULT NULL,
  `NextAttemptAtUtc` datetime(6) DEFAULT NULL,
  `LockedUntilUtc` datetime(6) DEFAULT NULL,
  `DeadLetteredAtUtc` datetime(6) DEFAULT NULL,
  `DeadLetterReasonCode` varchar(128) DEFAULT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_fn_outbox_message_Pending` (`ProcessedAtUtc`,`NextAttemptAtUtc`,`LockedUntilUtc`,`OccurredAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='事务发件箱消息，承载待发布的集成事件';
CREATE TABLE `fn_payment_merchant_config` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `ChannelKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '渠道键',
  `AppId` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '应用标识',
  `MerchantId` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '商户标识',
  `CertificateSerialNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '证书序列号',
  `NotifyUrl` varchar(512) NOT NULL COMMENT '通知回调地址',
  `ApiV3KeyProtected` longtext COMMENT '受保护的 API v3 密钥',
  `PrivateKeyProtected` longtext COMMENT '受保护的私钥',
  `IsDefault` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否默认',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `ReturnUrl` varchar(512) DEFAULT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_fn_payment_merchant_config_TenantId_ChannelKey` (`TenantId`,`ChannelKey`,`IsEnabled`,`Name`,`Id`),
  KEY `IX_fn_payment_merchant_config_IsEnabled_Name` (`IsEnabled`,`Name`,`Id`),
  CONSTRAINT `CK_fn_payment_merchant_config_ChannelKey` CHECK ((`ChannelKey` in (_utf8mb4'wechat_native',_utf8mb4'alipay_page')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='支付商户配置表';
CREATE TABLE `fn_payment_notify_receipt` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `MerchantConfigId` binary(16) NOT NULL COMMENT '商户配置标识',
  `ProviderNotifyId` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '渠道通知标识',
  `EventTypeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '事件类型键',
  `OutTradeNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '商户订单号',
  `ProcessStatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '回执处理状态键',
  `PayloadSummary` varchar(512) NOT NULL COMMENT '载荷摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_payment_notify_receipt_MerchantConfigId_ProviderNotifyId` (`MerchantConfigId`,`ProviderNotifyId`),
  CONSTRAINT `CK_fn_payment_notify_receipt_ProcessStatusKey` CHECK ((`ProcessStatusKey` in (_utf8mb4'processed',_utf8mb4'ignored_duplicate',_utf8mb4'rejected')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='支付渠道回执表';
CREATE TABLE `fn_payment_order` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `MerchantConfigId` binary(16) NOT NULL COMMENT '商户配置标识',
  `ChannelKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '渠道键',
  `OutTradeNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '商户订单号',
  `TradeStateKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '交易状态键',
  `AmountMinor` bigint NOT NULL COMMENT '金额(最小货币单位)',
  `Currency` varchar(8) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '币种',
  `Subject` varchar(128) NOT NULL COMMENT '主题',
  `Description` varchar(256) DEFAULT NULL COMMENT '描述',
  `CodeUrl` varchar(512) DEFAULT NULL COMMENT '付款码地址',
  `ProviderTransactionId` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '渠道交易标识',
  `FailMessage` varchar(512) DEFAULT NULL COMMENT '失败消息',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `PaidAtUtc` datetime(6) DEFAULT NULL COMMENT 'Paid At(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `IdempotencyKey` binary(16) DEFAULT NULL COMMENT '调用方固定的订单创建身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '创建请求摘要',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_payment_order_OutTradeNo` (`OutTradeNo`),
  UNIQUE KEY `UX_fn_payment_order_TenantId_IdempotencyKey` (`TenantId`,`IdempotencyKey`),
  KEY `IX_fn_payment_order_TenantId_CreatedAtUtc` (`TenantId`,`CreatedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_payment_order_AmountMinor` CHECK ((`AmountMinor` > 0)),
  CONSTRAINT `CK_fn_payment_order_ChannelKey` CHECK ((`ChannelKey` in (_utf8mb4'wechat_native',_utf8mb4'alipay_page'))),
  CONSTRAINT `CK_fn_payment_order_TradeStateKey` CHECK ((`TradeStateKey` in (_utf8mb4'created',_utf8mb4'awaiting_payment',_utf8mb4'succeeded',_utf8mb4'closed',_utf8mb4'failed',_utf8mb4'refunding',_utf8mb4'refunded',_utf8mb4'provider_unknown')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='支付订单表';
CREATE TABLE `fn_payment_refund` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `OrderId` binary(16) NOT NULL COMMENT '订单标识',
  `MerchantConfigId` binary(16) NOT NULL COMMENT '商户配置标识',
  `OutTradeNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '商户订单号',
  `OutRefundNo` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '商户退款号',
  `RefundStateKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '退款状态键',
  `AmountMinor` bigint NOT NULL COMMENT '金额(最小货币单位)',
  `Currency` varchar(8) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '币种',
  `Reason` varchar(128) NOT NULL COMMENT '原因说明',
  `ProviderRefundId` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '渠道退款标识',
  `FailMessage` varchar(512) DEFAULT NULL COMMENT '失败消息',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_payment_refund_OutRefundNo` (`OutRefundNo`),
  KEY `IX_fn_payment_refund_TenantId_CreatedAtUtc` (`TenantId`,`CreatedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_payment_refund_AmountMinor` CHECK ((`AmountMinor` > 0)),
  CONSTRAINT `CK_fn_payment_refund_RefundStateKey` CHECK ((`RefundStateKey` in (_utf8mb4'created',_utf8mb4'processing',_utf8mb4'succeeded',_utf8mb4'failed',_utf8mb4'closed',_utf8mb4'provider_unknown')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='支付退款表';
CREATE TABLE `fn_payment_subscription_fulfillment` (
  `Id` binary(16) NOT NULL COMMENT '支付创建幂等身份 UUID v7',
  `SubscriptionId` binary(16) NOT NULL COMMENT 'Tenancy 原始订阅',
  `TenantId` binary(16) NOT NULL COMMENT '支付收款租户',
  `BeneficiaryTenantId` binary(16) NOT NULL COMMENT '权益受益租户',
  `MerchantConfigId` binary(16) NOT NULL COMMENT '冻结收款商户',
  `AmountMinor` bigint NOT NULL COMMENT '冻结最小单位金额',
  `Currency` varchar(3) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '冻结规范币种',
  `EffectiveFromUtc` datetime(6) NOT NULL COMMENT '权益最早生效 UTC',
  `EffectiveToUtc` datetime(6) NOT NULL COMMENT '权益最晚生效 UTC',
  `PaymentOrderId` binary(16) DEFAULT NULL COMMENT '实际资金订单',
  `ProviderTransactionId` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '已验证渠道交易标识',
  `PaidAtUtc` datetime(6) DEFAULT NULL COMMENT '已验证支付时间 UTC',
  `LastRefundId` binary(16) DEFAULT NULL COMMENT '最近成功退款身份',
  `RefundAmountMinor` bigint NOT NULL COMMENT '最近已验证退款金额',
  `Phase` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '创建付款履约退款或核对阶段',
  `ErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '最近稳定失败码',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '下次恢复时间 UTC',
  `LeaseId` binary(16) DEFAULT NULL COMMENT '当前恢复租约身份',
  `LeaseUntilUtc` datetime(6) DEFAULT NULL COMMENT '当前租约到期 UTC',
  `Attempt` int NOT NULL COMMENT '连续恢复次数',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近更新时间 UTC',
  `Version` int NOT NULL COMMENT '工作项乐观并发版本',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_payment_subscription_fulfillment_Phase_DueAtUtc` (`Phase`,`DueAtUtc`),
  KEY `IX_fn_payment_subscription_fulfillment_SubscriptionId` (`SubscriptionId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='Payments 自有订阅履约恢复与资金绑定';
CREATE TABLE `fn_platform_backup_run` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TaskId` binary(16) NOT NULL COMMENT '任务标识',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '运行状态',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '开始时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `ArtifactFileName` varchar(260) DEFAULT NULL COMMENT '产物文件名',
  `ArtifactSizeBytes` bigint DEFAULT NULL COMMENT '产物大小(字节)',
  `ArtifactContentType` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '产物内容类型',
  `SummaryMessage` varchar(2000) DEFAULT NULL COMMENT '摘要或错误信息',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_platform_backup_run_TaskId_StartedAtUtc` (`TaskId`,`StartedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_platform_backup_run_Status` CHECK ((`Status` in (_utf8mb4'pending',_utf8mb4'running',_utf8mb4'succeeded',_utf8mb4'failed')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='平台授权备份运行结果表';
CREATE TABLE `fn_platform_backup_task` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TaskKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '任务键',
  `DisplayName` varchar(200) NOT NULL COMMENT '展示名称',
  `Description` varchar(1000) DEFAULT NULL COMMENT '说明',
  `DatabaseProvider` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '数据库提供程序',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `SortOrder` int NOT NULL DEFAULT '0' COMMENT '排序',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_platform_backup_task_TaskKey` (`TaskKey`),
  KEY `IX_fn_platform_backup_task_SortOrder` (`SortOrder`,`TaskKey`),
  CONSTRAINT `CK_fn_platform_backup_task_DatabaseProvider` CHECK ((`DatabaseProvider` in (_utf8mb4'sql_server',_utf8mb4'mysql',_utf8mb4'postgresql',_utf8mb4'oracle',_utf8mb4'all')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='平台授权备份任务目录表';
CREATE TABLE `fn_platform_release_note` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `VersionLabel` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '版本标签',
  `VersionSortKey` bigint NOT NULL COMMENT '版本排序键',
  `Title` varchar(200) NOT NULL COMMENT '标题',
  `Content` longtext NOT NULL COMMENT '正文内容',
  `Status` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态',
  `PublishedAtUtc` datetime(6) DEFAULT NULL COMMENT '发布时间(UTC)',
  `PublishedByUserId` binary(16) DEFAULT NULL COMMENT '发布人用户标识',
  `RetractedAtUtc` datetime(6) DEFAULT NULL COMMENT '撤回时间(UTC)',
  `RetractedByUserId` binary(16) DEFAULT NULL COMMENT '撤回人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_platform_release_note_VersionLabel` (`VersionLabel`),
  KEY `IX_fn_platform_release_note_VersionSortKey` (`VersionSortKey` DESC,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='平台更新日志表';
CREATE TABLE `fn_platform_release_note_read` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ReleaseNoteId` binary(16) NOT NULL COMMENT '更新日志标识',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `ReadAtUtc` datetime(6) NOT NULL COMMENT '已读时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_platform_release_note_read_User_ReleaseNote` (`UserId`,`ReleaseNoteId`),
  KEY `FK_fn_platform_release_note_read_ReleaseNote` (`ReleaseNoteId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='平台更新日志用户已读表';
CREATE TABLE `fn_pre_v1_naming_contract_state` (
  `Id` tinyint NOT NULL COMMENT '逻辑主键',
  `SchemaMode` varchar(16) NOT NULL COMMENT 'Schema 模式',
  `DestructiveDdlApprovalId` varchar(64) NOT NULL COMMENT '破坏性 DDL 审批标识',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_pre_v1_naming_contract_state_Id` CHECK ((`Id` = 1)),
  CONSTRAINT `CK_fn_pre_v1_naming_contract_state_SchemaMode` CHECK ((`SchemaMode` in (_utf8mb4'Contracting',_utf8mb4'Contracted')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='1.0 前命名契约迁移状态';
CREATE TABLE `fn_printing_template` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TemplateKey` varchar(128) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '模板稳定键',
  `Name` varchar(128) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '名称',
  `FormSchemaKey` varchar(128) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '表单结构键',
  `LayoutHtml` longtext COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '布局 HTML',
  `LatestPublishedVersionNumber` int NOT NULL DEFAULT '0' COMMENT '最新已发布版本号',
  `IsEnabled` bit(1) NOT NULL DEFAULT b'1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_printing_template_TemplateKey` (`TemplateKey`),
  CONSTRAINT `CK_fn_printing_template_LatestPublishedVersionNumber` CHECK ((`LatestPublishedVersionNumber` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='打印模板表';
CREATE TABLE `fn_printing_template_tenant_grant` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '获授租户标识，不建立跨模块外键',
  `TemplateId` binary(16) NOT NULL COMMENT '本模块打印模板定义标识',
  `VersionNumber` int NOT NULL COMMENT '明确获授的不可变发布版本',
  `GrantedByUserId` binary(16) NOT NULL COMMENT '授权操作人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '授权时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_printing_grant_Tenant_Template_Version` (`TenantId`,`TemplateId`,`VersionNumber`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='打印模板发布版本租户授权';
CREATE TABLE `fn_printing_template_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TemplateId` binary(16) NOT NULL COMMENT '模板标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `LayoutHtml` longtext COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '布局 HTML',
  `ChangeNote` varchar(512) COLLATE utf8mb4_unicode_ci DEFAULT NULL COMMENT '变更说明',
  `PublishedByUserId` binary(16) NOT NULL COMMENT '发布人用户标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_printing_template_version_TemplateId_VersionNumber` (`TemplateId`,`VersionNumber`),
  CONSTRAINT `CK_fn_printing_template_version_VersionNumber` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='打印模板版本表';
CREATE TABLE `fn_regions_administrative_region` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ParentId` binary(16) DEFAULT NULL COMMENT '父级区域标识',
  `Code` varchar(12) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '稳定区域编码',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `ShortName` varchar(64) DEFAULT NULL COMMENT '简称',
  `MergerName` varchar(256) DEFAULT NULL COMMENT '合并全称路径',
  `ZipCode` varchar(16) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '邮政编码',
  `CityCode` varchar(16) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '城市编码',
  `Level` int NOT NULL COMMENT '层级(1-5)',
  `RegionType` varchar(32) DEFAULT NULL COMMENT '区域类型',
  `PinYin` varchar(128) DEFAULT NULL COMMENT '拼音',
  `Longitude` decimal(10,6) DEFAULT NULL COMMENT '经度',
  `Latitude` decimal(10,6) DEFAULT NULL COMMENT '纬度',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `Remark` varchar(256) DEFAULT NULL COMMENT '备注',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_regions_administrative_region_Code` (`Code`),
  KEY `IX_fn_regions_administrative_region_ParentId` (`ParentId`,`DisplayOrder`,`Code`),
  CONSTRAINT `CK_fn_regions_administrative_region_Level` CHECK ((`Level` between 1 and 5))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='行政区域表';
CREATE TABLE `fn_regions_dataset_manifest` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DatasetKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '数据集键',
  `DatasetVersion` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '数据集版本',
  `SourceDigest` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '来源摘要',
  `RecordCount` int NOT NULL COMMENT '记录数',
  `AppliedAtUtc` datetime(6) NOT NULL COMMENT '应用时间(UTC)',
  `AppliedByUserId` binary(16) NOT NULL COMMENT '应用人用户标识',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_regions_dataset_manifest_Key_Version` (`DatasetKey`,`DatasetVersion`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='行政区域数据集应用清单表';
CREATE TABLE `fn_reporting_data_source` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `ProviderKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '存储提供程序键',
  `ServerHost` varchar(256) NOT NULL COMMENT '服务器主机',
  `Port` int NOT NULL COMMENT '端口',
  `DatabaseName` varchar(128) NOT NULL COMMENT '数据库名',
  `Username` varchar(128) NOT NULL COMMENT '用户名',
  `PasswordProtected` longtext NOT NULL COMMENT '受保护的密码',
  `TrustServerCertificate` tinyint(1) NOT NULL DEFAULT '0' COMMENT '是否信任服务器证书',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `LastTestedAtUtc` datetime(6) DEFAULT NULL COMMENT 'Last Tested At(UTC)',
  `LastTestStatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '最近一次探测状态键',
  `LastTestMessage` varchar(512) DEFAULT NULL COMMENT '最近一次探测消息',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_reporting_data_source_IsEnabled_Name` (`IsEnabled`,`Name`,`Id`),
  KEY `IX_fn_reporting_data_source_TenantId` (`TenantId`,`Name`,`Id`),
  CONSTRAINT `CK_fn_reporting_data_source_LastTestStatusKey` CHECK (((`LastTestStatusKey` is null) or (`LastTestStatusKey` in (_utf8mb4'succeeded',_utf8mb4'failed')))),
  CONSTRAINT `CK_fn_reporting_data_source_ProviderKey` CHECK ((`ProviderKey` in (_utf8mb4'sql_server',_utf8mb4'mysql',_utf8mb4'postgresql',_utf8mb4'oracle')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='报表数据源表';
CREATE TABLE `fn_reporting_definition` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `GroupId` binary(16) NOT NULL COMMENT '分组标识',
  `DataSourceId` binary(16) NOT NULL COMMENT '数据源标识',
  `DefinitionKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '定义稳定键',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `QueryPortKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '查询端口键',
  `ParameterSchemaJson` longtext NOT NULL COMMENT '参数结构(JSON)',
  `LayoutConfigJson` longtext NOT NULL COMMENT 'Layout Config(JSON)',
  `LatestPublishedVersionNumber` int NOT NULL DEFAULT '0' COMMENT '最新已发布版本号',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_reporting_definition_DefinitionKey` (`DefinitionKey`),
  KEY `IX_fn_reporting_definition_GroupId_Name` (`GroupId`,`Name`,`Id`),
  CONSTRAINT `CK_fn_reporting_definition_LatestPublishedVersionNumber` CHECK ((`LatestPublishedVersionNumber` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='报表定义表';
CREATE TABLE `fn_reporting_definition_tenant_grant` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `DefinitionId` binary(16) NOT NULL COMMENT '本模块定义身份',
  `TenantId` binary(16) NOT NULL COMMENT 'Host 明确授权的目标租户，无跨模块外键',
  `IsEnabled` bit(1) NOT NULL COMMENT '显式发布授权启用状态',
  `Version` int NOT NULL COMMENT '授权并发版本',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建 UTC 时间',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '可信创建主体',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新 UTC 时间',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '可信更新主体',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_reporting_def_grant_Tenant_Definition` (`TenantId`,`DefinitionId`),
  KEY `IX_fn_reporting_def_grant_Definition` (`DefinitionId`,`TenantId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='报表定义到租户的显式发布授权';
CREATE TABLE `fn_reporting_definition_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DefinitionId` binary(16) NOT NULL COMMENT '定义标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `DataSourceId` binary(16) NOT NULL COMMENT '数据源标识',
  `QueryPortKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '查询端口键',
  `ParameterSchemaJson` longtext NOT NULL COMMENT '参数结构(JSON)',
  `LayoutConfigJson` longtext NOT NULL COMMENT 'Layout Config(JSON)',
  `ChangeNote` varchar(512) DEFAULT NULL COMMENT '变更说明',
  `PublishedByUserId` binary(16) NOT NULL COMMENT '发布人用户标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_reporting_definition_version_DefinitionId_VersionNumber` (`DefinitionId`,`VersionNumber`),
  CONSTRAINT `CK_fn_reporting_definition_version_VersionNumber` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='报表定义版本表';
CREATE TABLE `fn_reporting_definition_version_tenant_grant` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '获授租户标识，不建立跨模块外键',
  `DefinitionId` binary(16) NOT NULL COMMENT '本模块报表定义标识',
  `VersionNumber` int NOT NULL COMMENT '明确获授的不可变发布版本',
  `GrantedByUserId` binary(16) NOT NULL COMMENT '授权操作人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '授权时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_reporting_grant_Tenant_Definition_Version` (`TenantId`,`DefinitionId`,`VersionNumber`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='报表发布版本租户授权';
CREATE TABLE `fn_reporting_export_task` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `DefinitionId` binary(16) NOT NULL COMMENT '定义标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `DefinitionKey` varchar(128) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '定义稳定键',
  `DefinitionName` varchar(128) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '定义名称',
  `FormatKey` varchar(32) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '格式键',
  `ParametersJson` longtext COLLATE utf8mb4_unicode_ci NOT NULL COMMENT 'Parameters(JSON)',
  `StatusKey` varchar(32) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '状态键',
  `OutputFileId` binary(16) DEFAULT NULL COMMENT '输出文件标识',
  `OutputFileName` varchar(260) COLLATE utf8mb4_unicode_ci DEFAULT NULL COMMENT '输出文件名',
  `RowCount` int NOT NULL DEFAULT '0' COMMENT '行数',
  `ErrorCode` varchar(128) COLLATE utf8mb4_unicode_ci DEFAULT NULL COMMENT '错误码',
  `ErrorMessage` varchar(1024) COLLATE utf8mb4_unicode_ci DEFAULT NULL COMMENT '错误消息',
  `RequestedByUserId` binary(16) NOT NULL COMMENT '请求人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `LeaseId` binary(16) DEFAULT NULL COMMENT '当前执行租约标识',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '执行租约到期时间 UTC',
  `ActorPermissionCodesJson` longtext COLLATE utf8mb4_unicode_ci COMMENT '创建时主体权限码快照 JSON，供 Worker 崩溃恢复重建授权',
  `ActorSessionBindingJson` varchar(2048) COLLATE utf8mb4_unicode_ci DEFAULT NULL COMMENT '私有原会话可信绑定；缺失时执行和下载失败关闭',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_reporting_export_task_TenantId_CreatedAtUtc` (`TenantId`,`CreatedAtUtc` DESC,`Id`),
  KEY `IX_fn_reporting_export_task_DefinitionId` (`TenantId`,`DefinitionId`,`CreatedAtUtc` DESC),
  KEY `IX_fn_reporting_export_task_TenantId_StatusKey_LeaseExpiresAtUtc` (`TenantId`,`StatusKey`,`LeaseExpiresAtUtc`,`CreatedAtUtc`,`Id`),
  KEY `IX_fn_reporting_export_task_Tenant_User_Created` (`TenantId`,`RequestedByUserId`,`CreatedAtUtc` DESC,`Id` DESC,`StatusKey`),
  CONSTRAINT `CK_fn_reporting_export_task_FormatKey` CHECK ((`FormatKey` = _utf8mb4'excel')),
  CONSTRAINT `CK_fn_reporting_export_task_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'queued',_utf8mb4'processing',_utf8mb4'succeeded',_utf8mb4'failed',_utf8mb4'canceled'))),
  CONSTRAINT `CK_fn_reporting_export_task_VersionNumber` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='报表导出任务表';
CREATE TABLE `fn_reporting_group` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ParentId` binary(16) DEFAULT NULL COMMENT '父级标识',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `SortOrder` int NOT NULL DEFAULT '0' COMMENT '排序顺序',
  `IsEnabled` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_reporting_group_ParentId_SortOrder` (`ParentId`,`SortOrder`,`Name`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='报表分组表';
CREATE TABLE `fn_seed_run` (
  `Profile` varchar(16) NOT NULL COMMENT '种子配置档',
  `EnvironmentName` varchar(64) NOT NULL COMMENT '环境名称',
  `Status` varchar(16) NOT NULL COMMENT '状态',
  `ApplicationVersion` varchar(64) NOT NULL COMMENT '应用版本',
  `CorrelationId` varchar(64) NOT NULL COMMENT '关联标识',
  `StartedAt` datetime(6) NOT NULL COMMENT '开始时间',
  `CompletedAt` datetime(6) DEFAULT NULL COMMENT '完成时间',
  `ErrorCode` varchar(128) DEFAULT NULL COMMENT '错误码',
  `Id` binary(16) NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_fn_seed_run_StartedAt` (`StartedAt`),
  CONSTRAINT `CK_fn_seed_run_Status` CHECK ((`Status` in (_utf8mb4'Running',_utf8mb4'Succeeded',_utf8mb4'Failed',_utf8mb4'Cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='种子数据执行运行记录';
CREATE TABLE `fn_seed_run_item` (
  `Contributor` varchar(128) NOT NULL COMMENT '贡献者名称',
  `ContributorVersion` int NOT NULL COMMENT '贡献者版本',
  `Status` varchar(16) NOT NULL COMMENT '状态',
  `CreatedCount` int NOT NULL COMMENT '新建数量',
  `UpdatedCount` int NOT NULL COMMENT '更新数量',
  `SkippedCount` int NOT NULL COMMENT '跳过数量',
  `StartedAt` datetime(6) NOT NULL COMMENT '开始时间',
  `CompletedAt` datetime(6) DEFAULT NULL COMMENT '完成时间',
  `ErrorCode` varchar(128) DEFAULT NULL COMMENT '错误码',
  `RunId` binary(16) NOT NULL,
  PRIMARY KEY (`RunId`,`Contributor`),
  CONSTRAINT `CK_fn_seed_run_item_Counts` CHECK (((`CreatedCount` >= 0) and (`UpdatedCount` >= 0) and (`SkippedCount` >= 0))),
  CONSTRAINT `CK_fn_seed_run_item_Status` CHECK ((`Status` in (_utf8mb4'Running',_utf8mb4'Succeeded',_utf8mb4'Failed',_utf8mb4'Cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='种子数据贡献者执行明细';
CREATE TABLE `fn_serialnumbers_allocation` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RuleId` binary(16) NOT NULL COMMENT '规则标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeTenantKey` binary(16) GENERATED ALWAYS AS (coalesce(`TenantId`,0x00000000000000000000000000000000)) STORED COMMENT '作用域租户键',
  `RuleKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '规则键',
  `ResetBucket` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '重置桶',
  `IdempotencyKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '幂等键',
  `SequenceValue` bigint NOT NULL COMMENT '序列值',
  `SerialNumber` varchar(128) NOT NULL COMMENT '序列号',
  `AllocatedAtUtc` datetime(6) NOT NULL COMMENT '分配时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_serialnumbers_allocation_Idempotency` (`ScopeTenantKey`,`RuleId`,`IdempotencyKey`),
  UNIQUE KEY `UX_fn_serialnumbers_allocation_Sequence` (`ScopeTenantKey`,`RuleId`,`ResetBucket`,`SequenceValue`),
  KEY `IX_fn_serialnumbers_allocation_RuleId` (`RuleId`),
  CONSTRAINT `CK_fn_serialnumbers_allocation_SequenceValue` CHECK ((`SequenceValue` >= 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='序列号分配记录表';
CREATE TABLE `fn_serialnumbers_approval_cmd` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7命令身份；重投复用同一标识',
  `ApprovalRequestId` binary(16) NOT NULL COMMENT 'DataApproval请求关联快照；不建立跨模块外键',
  `RuleId` binary(16) NOT NULL COMMENT 'SerialNumbers拥有的目标规则标识',
  `RequestedByUserId` binary(16) NOT NULL COMMENT '原始审批授权主体；不代表个人再次执行审批',
  `ScenarioKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定审批场景键',
  `InputHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '规范化授权输入的SHA256摘要',
  `BeforeSnapshotJson` longtext COLLATE utf8mb4_bin COMMENT '本次命令应用前的所有者规则快照',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'applied已应用、cancelled无效果取消、compensated已补偿',
  `AppliedVersion` bigint DEFAULT NULL COMMENT '规则实际应用后的修订；无效果取消为空',
  `CompensatedVersion` bigint DEFAULT NULL COMMENT '规则实际补偿后的修订；未补偿为空',
  `Revision` bigint NOT NULL COMMENT '凭据乐观并发修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '命令凭据创建UTC微秒时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '凭据最近变更UTC微秒时间',
  PRIMARY KEY (`Id`),
  KEY `ix_fn_serialnumbers_approval_cmd_rule` (`RuleId`),
  CONSTRAINT `ck_fn_serialnumbers_approval_cmd_snapshot` CHECK (((`BeforeSnapshotJson` is null) or (json_valid(`BeforeSnapshotJson`) = 1))),
  CONSTRAINT `ck_fn_serialnumbers_approval_cmd_state` CHECK (((`Revision` > 0) and (`ScenarioKey` in (_utf8mb4'serial_numbers.host_rule.update',_utf8mb4'serial_numbers.host_rule.disable')) and (((`StatusKey` = _utf8mb4'cancelled') and (`BeforeSnapshotJson` is null) and (`AppliedVersion` is null) and (`CompensatedVersion` is null)) or ((`StatusKey` = _utf8mb4'applied') and (`BeforeSnapshotJson` is not null) and (`AppliedVersion` is not null) and (`AppliedVersion` > 0) and (`CompensatedVersion` is null)) or ((`StatusKey` = _utf8mb4'compensated') and (`BeforeSnapshotJson` is not null) and (`AppliedVersion` is not null) and (`AppliedVersion` > 0) and (`CompensatedVersion` is not null) and (`CompensatedVersion` > `AppliedVersion`)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='流水号审批命令的应用及精确补偿凭据';
CREATE TABLE `fn_serialnumbers_counter` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RuleId` binary(16) NOT NULL COMMENT '规则标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeTenantKey` binary(16) GENERATED ALWAYS AS (coalesce(`TenantId`,0x00000000000000000000000000000000)) STORED COMMENT '作用域租户键',
  `ResetBucket` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '重置桶',
  `LastValue` bigint NOT NULL COMMENT '最后计数值',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_serialnumbers_counter_ScopeBucket` (`ScopeTenantKey`,`RuleId`,`ResetBucket`),
  KEY `IX_fn_serialnumbers_counter_RuleId` (`RuleId`),
  CONSTRAINT `CK_fn_serialnumbers_counter_LastValue` CHECK ((`LastValue` >= 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='序列号计数器表';
CREATE TABLE `fn_serialnumbers_rule` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `RuleKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '规则键',
  `DisplayName` varchar(128) NOT NULL COMMENT '显示名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `Scope` tinyint unsigned NOT NULL COMMENT '作用域',
  `ResetInterval` tinyint unsigned NOT NULL COMMENT '重置周期',
  `Pattern` varchar(128) NOT NULL COMMENT '编号模式',
  `MinimumValue` bigint NOT NULL COMMENT '最小值',
  `MaximumValue` bigint NOT NULL COMMENT '最大值',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `IsEnabled` tinyint(1) NOT NULL COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '创建人用户标识',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `UpdatedByUserId` binary(16) DEFAULT NULL COMMENT '更新人用户标识',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_serialnumbers_rule_RuleKey` (`RuleKey`),
  CONSTRAINT `CK_fn_serialnumbers_rule_ResetInterval` CHECK ((`ResetInterval` in (0,1,2,3))),
  CONSTRAINT `CK_fn_serialnumbers_rule_Scope` CHECK ((`Scope` in (0,1))),
  CONSTRAINT `CK_fn_serialnumbers_rule_ValueRange` CHECK (((`MinimumValue` >= 1) and (`MaximumValue` >= `MinimumValue`)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='序列号规则表';
CREATE TABLE `fn_settings_config_entry` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ConfigKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '配置键',
  `DisplayName` varchar(128) NOT NULL COMMENT '显示名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `ValueKind` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '值类型',
  `Value` varchar(4000) NOT NULL COMMENT '值',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `GroupName` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '分组名称',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_settings_config_entry_ConfigKey` (`ConfigKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='系统设置配置项表';
CREATE TABLE `fn_settings_dict_item` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DictTypeId` binary(16) NOT NULL COMMENT 'Dict Type标识',
  `Label` varchar(128) NOT NULL COMMENT '显示标签',
  `Value` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '值',
  `Color` varchar(32) DEFAULT NULL COMMENT '颜色',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_settings_dict_item_Type_Value` (`DictTypeId`,`Value`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='系统设置字典项表';
CREATE TABLE `fn_settings_dict_type` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL,
  `Code` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '编码',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `DisplayOrder` int NOT NULL COMMENT '显示顺序',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_settings_dict_type_Scope_Code` ((coalesce(`TenantId`,0x0000000000000000000000000000000000)),`Code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='系统设置字典类型表';
CREATE TABLE `fn_settings_domain_audit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ActionKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `EntityId` binary(16) NOT NULL COMMENT '实体标识',
  `Outcome` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '结果',
  `ActorUserId` binary(16) DEFAULT NULL COMMENT '操作者用户标识',
  `ActorDisplayName` varchar(128) DEFAULT NULL COMMENT '操作者显示名',
  `TraceId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪标识',
  `DiffSummaryJson` text COMMENT '差异摘要(JSON)',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_settings_domain_audit_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_settings_domain_audit_TenantId_OccurredAtUtc_Id` (`TenantId`,`OccurredAtUtc`,`Id`),
  KEY `ix_fn_settings_domain_audit_trace_time` (`TraceId`,`OccurredAtUtc` DESC),
  CONSTRAINT `CK_fn_settings_domain_audit_Outcome` CHECK ((`Outcome` in (_ascii'success',_ascii'failure')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='系统设置领域审计表';
CREATE TABLE `fn_settings_query_scheme` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；Host上下文为空',
  `ScopeKey` varchar(40) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信作用域键；Host为host，租户为tenant加冒号及无连字符UUID',
  `GridKey` varchar(128) NOT NULL COMMENT '业务所有者发布的稳定Grid键',
  `OwnerUserId` binary(16) NOT NULL COMMENT '不可变创建主体',
  `Name` varchar(64) NOT NULL COMMENT '创建者定义的有界方案名',
  `SchemaVersion` int NOT NULL COMMENT '保存时的业务查询Schema版本',
  `ConfigurationJson` text NOT NULL COMMENT '有界筛选排序和展示配置，不含查询结果',
  `IsShared` tinyint(1) NOT NULL COMMENT '仅当前租户可共享；Host必须为否',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建UTC时间',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '最后修改UTC时间',
  `Version` bigint NOT NULL COMMENT '正整数并发版本',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_settings_query_scheme_Owner_Created` (`ScopeKey`,`GridKey`,`OwnerUserId`,`CreatedAtUtc` DESC,`Id` DESC),
  KEY `IX_fn_settings_query_scheme_Shared_Created` (`ScopeKey`,`GridKey`,`IsShared`,`CreatedAtUtc` DESC,`Id` DESC),
  CONSTRAINT `CK_fn_settings_query_scheme_Config` CHECK ((length(`ConfigurationJson`) <= 16384)),
  CONSTRAINT `CK_fn_settings_query_scheme_Scope` CHECK ((((`TenantId` is null) and (`ScopeKey` = _utf8mb4'host')) or ((`TenantId` is not null) and (`ScopeKey` = concat(_utf8mb4'tenant:',lower(replace(bin_to_uuid(`TenantId`),_utf8mb4'-',_utf8mb4''))))))),
  CONSTRAINT `CK_fn_settings_query_scheme_Shared` CHECK (((`IsShared` = 0) or (`TenantId` is not null))),
  CONSTRAINT `CK_fn_settings_query_scheme_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='按可信用户和Host或租户上下文隔离的受控查询方案';
CREATE TABLE `fn_settings_query_scheme_default` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户；Host上下文为空',
  `ScopeKey` varchar(40) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信作用域键；Host为host，租户为tenant加冒号及无连字符UUID',
  `GridKey` varchar(128) NOT NULL COMMENT '业务所有者发布的稳定Grid键',
  `UserId` binary(16) NOT NULL COMMENT '当前用户身份',
  `DefaultSchemeId` binary(16) DEFAULT NULL COMMENT '个人选择；撤销共享或删除后读取时重新核对可见性',
  `Version` bigint NOT NULL COMMENT '默认选择自己的并发版本；未选择时可为零',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '首次建立用户上下文记录的UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_settings_query_scheme_default_User_Scope_Grid` (`UserId`,`ScopeKey`,`GridKey`),
  CONSTRAINT `CK_fn_settings_query_scheme_default_Scope` CHECK ((((`TenantId` is null) and (`ScopeKey` = _utf8mb4'host')) or ((`TenantId` is not null) and (`ScopeKey` = concat(_utf8mb4'tenant:',lower(replace(bin_to_uuid(`TenantId`),_utf8mb4'-',_utf8mb4''))))))),
  CONSTRAINT `CK_fn_settings_query_scheme_default_Version` CHECK ((`Version` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='每用户上下文与Grid的查询方案默认及写入互斥记录';
CREATE TABLE `fn_settings_user_grid_preference` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `UserId` binary(16) NOT NULL COMMENT '用户标识',
  `GridKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '表格键',
  `SchemaVersion` int NOT NULL COMMENT 'Schema 版本',
  `ColumnsJson` json NOT NULL,
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_settings_user_grid_preference_UserGrid` (`UserId`,`GridKey`),
  CONSTRAINT `CK_fn_settings_user_grid_preference_SchemaVersion` CHECK ((`SchemaVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='系统设置user grid preference表';
CREATE TABLE `fn_tenancy_domain_audit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ActionKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `EntityId` binary(16) NOT NULL COMMENT '实体标识',
  `Outcome` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '结果',
  `ActorUserId` binary(16) DEFAULT NULL COMMENT '操作者用户标识',
  `ActorDisplayName` varchar(128) DEFAULT NULL COMMENT '操作者显示名',
  `TraceId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '追踪标识',
  `DiffSummaryJson` text COMMENT '差异摘要(JSON)',
  `OccurredAtUtc` datetime(6) NOT NULL COMMENT '发生时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_tenancy_domain_audit_OccurredAtUtc_Id` (`OccurredAtUtc`,`Id`),
  KEY `IX_fn_tenancy_domain_audit_TenantId_OccurredAtUtc_Id` (`TenantId`,`OccurredAtUtc`,`Id`),
  CONSTRAINT `CK_fn_tenancy_domain_audit_Outcome` CHECK ((`Outcome` in (_ascii'success',_ascii'failure')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户领域审计表';
CREATE TABLE `fn_tenancy_entitlement_catalog` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `Code` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '权益编码',
  `Name` varchar(128) NOT NULL COMMENT '权益名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `EntitlementType` varchar(32) NOT NULL COMMENT '权益类型',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_entitlement_catalog_Code` (`Code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户权益目录表';
CREATE TABLE `fn_tenancy_invoice_entitlement` (
  `Id` binary(16) NOT NULL COMMENT '快照逻辑 UUID v7',
  `InvoiceId` binary(16) NOT NULL COMMENT '原始订阅报价',
  `EntitlementId` binary(16) NOT NULL COMMENT '冻结权益目录标识',
  `EntitlementCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '冻结稳定功能码',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_invoice_entitlement_InvoiceId_EntitlementId` (`InvoiceId`,`EntitlementId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='报价时冻结的功能权益快照';
CREATE TABLE `fn_tenancy_lifecycle_guard` (
  `Id` binary(16) NOT NULL COMMENT '固定的基础设施 UUID v7 标识',
  `Version` bigint NOT NULL COMMENT '领取事务锁时递增的修订',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户停止操作的全局事务串行门闩';
CREATE TABLE `fn_tenancy_offer_entitlement` (
  `Id` binary(16) NOT NULL COMMENT '映射逻辑 UUID v7',
  `OfferId` binary(16) NOT NULL COMMENT '报价所属套餐',
  `EntitlementId` binary(16) NOT NULL COMMENT '受控权益目录标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_offer_entitlement_OfferId_EntitlementId` (`OfferId`,`EntitlementId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='报价允许授予的功能目录映射';
CREATE TABLE `fn_tenancy_package_offer` (
  `Id` binary(16) NOT NULL COMMENT '复用套餐逻辑主键',
  `PaymentTenantId` binary(16) NOT NULL COMMENT '拥有收款商户的租户',
  `MerchantConfigId` binary(16) NOT NULL COMMENT '冻结收款商户配置',
  `AmountMinor` bigint NOT NULL COMMENT '最小货币单位金额',
  `Currency` varchar(3) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '规范大写币种',
  `SeatLimit` bigint NOT NULL COMMENT '席位限额',
  `StorageLimit` bigint NOT NULL COMMENT '存储字节限额',
  `DurationDays` int NOT NULL COMMENT '价格对应的有效天数',
  `IsActive` tinyint(1) NOT NULL COMMENT '是否允许创建新报价',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近更新时间 UTC',
  `Version` int NOT NULL COMMENT '报价乐观并发版本',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='可发布的套餐收款报价与限额';
CREATE TABLE `fn_tenancy_quota_metric` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `MetricCode` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '度量编码',
  `PeriodKey` varchar(32) NOT NULL COMMENT '周期键',
  `LimitValue` bigint NOT NULL COMMENT '上限',
  `UsedValue` bigint NOT NULL DEFAULT '0' COMMENT '已用量',
  `ReservedValue` bigint NOT NULL DEFAULT '0' COMMENT '预留量',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `SourceSubscriptionId` binary(16) DEFAULT NULL COMMENT '提供本限额的来源订阅；空值为独立人工配置',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_quota_metric_TenantMetricPeriod` (`TenantId`,`MetricCode`,`PeriodKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户配额度量表';
CREATE TABLE `fn_tenancy_quota_reservation` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `MetricCode` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '度量编码',
  `OperationId` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '幂等操作标识',
  `Amount` bigint NOT NULL COMMENT '预留数量',
  `Status` varchar(32) NOT NULL COMMENT '预留状态',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '过期时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `MetricId` binary(16) DEFAULT NULL COMMENT '实际配额记录标识；NULL 表示历史归属待对账',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_quota_reservation_Operation` (`TenantId`,`MetricCode`,`OperationId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户配额预留表';
CREATE TABLE `fn_tenancy_settings` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `EntitlementEnforcementPhase` varchar(32) NOT NULL DEFAULT 'Compatibility' COMMENT '权益强制执行阶段',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户运行时设置表';
CREATE TABLE `fn_tenancy_subscription_invoice` (
  `Id` binary(16) NOT NULL COMMENT '复用订阅逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '权益受益租户',
  `RequestId` binary(16) NOT NULL COMMENT '调用方固定创建身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '冻结购买输入摘要',
  `PackageId` binary(16) NOT NULL COMMENT '冻结套餐标识',
  `PackageVersion` int NOT NULL COMMENT '冻结套餐元数据版本',
  `OfferVersion` int NOT NULL COMMENT '冻结报价版本',
  `PaymentTenantId` binary(16) NOT NULL COMMENT '拥有收款商户的租户',
  `MerchantConfigId` binary(16) NOT NULL COMMENT '冻结收款商户',
  `PaymentOperationId` binary(16) NOT NULL COMMENT '原始支付创建幂等身份',
  `PaymentOrderId` binary(16) DEFAULT NULL COMMENT '已验证的实际支付订单',
  `ProviderTransactionId` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '已验证的渠道交易标识',
  `AmountMinor` bigint NOT NULL COMMENT '冻结最小单位金额',
  `Currency` varchar(3) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '冻结规范币种',
  `SeatLimit` bigint NOT NULL COMMENT '冻结席位限额',
  `StorageLimit` bigint NOT NULL COMMENT '冻结存储限额',
  `EffectiveFromUtc` datetime(6) NOT NULL COMMENT '权益生效时间 UTC',
  `EffectiveToUtc` datetime(6) NOT NULL COMMENT '权益到期时间 UTC',
  `Phase` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '待付款已履约退款或核对阶段',
  `LastRefundId` binary(16) DEFAULT NULL COMMENT '最近已接收的成功退款身份',
  `RefundAmountMinor` bigint NOT NULL COMMENT '最近已验证退款金额',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间 UTC',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近更新时间 UTC',
  `Version` int NOT NULL COMMENT '接收状态乐观并发版本',
  `Subject` varchar(128) COLLATE utf8mb4_bin NOT NULL COMMENT '冻结商品名称',
  `RenewalOfSubscriptionId` binary(16) DEFAULT NULL COMMENT '本次独立账单的原续期订阅',
  `RenewalSourceVersion` int DEFAULT NULL COMMENT '创建时核验的原订阅版本',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_subscription_invoice_TenantId_RequestId` (`TenantId`,`RequestId`),
  UNIQUE KEY `UX_fn_tenancy_subscription_invoice_PaymentOperationId` (`PaymentOperationId`),
  KEY `IX_fn_tenancy_subscription_invoice_TenantId_CreatedAtUtc` (`TenantId`,`CreatedAtUtc`),
  CONSTRAINT `ck_fn_tenancy_subscription_invoice_renewal_source` CHECK ((((`RenewalOfSubscriptionId` is null) and (`RenewalSourceVersion` is null)) or ((`RenewalOfSubscriptionId` is not null) and (`RenewalSourceVersion` is not null) and (`RenewalSourceVersion` > 0))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='订阅不可变报价及资金事实接收状态';
CREATE TABLE `fn_tenancy_tenant` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `Identifier` varchar(64) NOT NULL COMMENT '唯一标识符',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `Domain` varchar(255) NOT NULL COMMENT '域名',
  `IsActive` tinyint(1) NOT NULL COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `DefaultLocale` varchar(35) NOT NULL DEFAULT 'zh-CN' COMMENT '默认语言区域',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `TenantPackageId` binary(16) DEFAULT NULL,
  `LogoFileId` binary(16) DEFAULT NULL,
  `SystemTitle` varchar(128) DEFAULT NULL,
  `ContactPhone` varchar(32) DEFAULT NULL,
  `ContactEmail` varchar(256) DEFAULT NULL,
  `ContactAddress` varchar(512) DEFAULT NULL,
  `Copyright` varchar(256) DEFAULT NULL,
  `LifecycleStatus` varchar(32) NOT NULL DEFAULT 'Active' COMMENT '生命周期状态',
  `OwnerUserId` binary(16) DEFAULT NULL COMMENT '所有者用户标识',
  `ProvisioningStatus` varchar(32) NOT NULL DEFAULT 'Completed' COMMENT '开通状态',
  `ProvisioningStep` varchar(64) DEFAULT NULL COMMENT '开通步骤',
  `LogoClaimKey` varchar(200) DEFAULT NULL COMMENT '标志绑定代际引用键，空值兼容历史绑定',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_tenant_Identifier` (`Identifier`),
  UNIQUE KEY `UX_fn_tenancy_tenant_Domain` (`Domain`),
  KEY `FK_fn_tenancy_tenant_Package` (`TenantPackageId`),
  KEY `IX_fn_tenancy_tenant_LogoFileId` (`LogoFileId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户租户表';
CREATE TABLE `fn_tenancy_tenant_entitlement_binding` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `EntitlementId` binary(16) NOT NULL COMMENT '权益标识',
  `EffectiveFromUtc` datetime(6) NOT NULL COMMENT '生效时间(UTC)',
  `EffectiveToUtc` datetime(6) DEFAULT NULL COMMENT '失效时间(UTC)',
  `SourcePackageId` binary(16) DEFAULT NULL COMMENT '来源套餐标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `SourceSubscriptionId` binary(16) DEFAULT NULL COMMENT '自动授权的来源订阅；空值为独立人工授权',
  PRIMARY KEY (`Id`),
  KEY `IX_fn_tenancy_tenant_entitlement_binding_Tenant` (`TenantId`,`EntitlementId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户权益绑定表';
CREATE TABLE `fn_tenancy_tenant_package` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `Code` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '编码',
  `Name` varchar(128) NOT NULL COMMENT '名称',
  `Description` varchar(512) DEFAULT NULL COMMENT '描述',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_tenant_package_Code` (`Code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户租户套餐表';
CREATE TABLE `fn_tenancy_tenant_subscription` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `PackageId` binary(16) DEFAULT NULL COMMENT '套餐标识',
  `Status` varchar(32) NOT NULL COMMENT '订阅状态',
  `TrialEndsAtUtc` datetime(6) DEFAULT NULL COMMENT '试用结束(UTC)',
  `CurrentPeriodStartUtc` datetime(6) NOT NULL COMMENT '当前周期开始(UTC)',
  `CurrentPeriodEndUtc` datetime(6) NOT NULL COMMENT '当前周期结束(UTC)',
  `CancelledAtUtc` datetime(6) DEFAULT NULL COMMENT '取消时间(UTC)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `ActiveSubscriptionKey` varchar(8) GENERATED ALWAYS AS ((case when (`Status` in (_utf8mb4'Trial',_utf8mb4'Active')) then _utf8mb4'active' when (`Status` = _utf8mb4'PastDue') then _utf8mb4'pending' else NULL end)) STORED COMMENT '当前周期与待付款周期的唯一槽',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_tenancy_tenant_subscription_TenantPeriodSlot` (`TenantId`,`ActiveSubscriptionKey`),
  KEY `IX_fn_tenancy_tenant_subscription_TenantId` (`TenantId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='租户订阅表';
CREATE TABLE `fn_uuid_contract_state` (
  `Id` tinyint NOT NULL COMMENT '逻辑主键',
  `SchemaMode` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'Schema 模式',
  `DestructiveDdlApprovalId` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '破坏性 DDL 审批标识',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  CONSTRAINT `CK_fn_uuid_contract_state_Id` CHECK ((`Id` = 1)),
  CONSTRAINT `CK_fn_uuid_contract_state_SchemaMode` CHECK ((`SchemaMode` in (_utf8mb4'Contracting',_utf8mb4'Binary16')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='UUID 二进制契约迁移状态';
CREATE TABLE `fn_webhooks_delivery` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `SubscriptionId` binary(16) NOT NULL COMMENT '订阅标识',
  `EventId` binary(16) NOT NULL COMMENT '事件标识',
  `PayloadBody` longtext NOT NULL COMMENT '载荷正文',
  `PayloadDigest` varchar(128) NOT NULL COMMENT '载荷摘要',
  `Status` varchar(32) NOT NULL COMMENT '投递状态',
  `AttemptCount` int NOT NULL DEFAULT '0' COMMENT '尝试次数',
  `NextAttemptAtUtc` datetime(6) DEFAULT NULL COMMENT '下次重试(UTC)',
  `LastError` varchar(512) DEFAULT NULL COMMENT '最近错误',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_webhooks_delivery_EventSubscription` (`SubscriptionId`,`EventId`),
  KEY `IX_fn_webhooks_delivery_Pending` (`Status`,`NextAttemptAtUtc`,`CreatedAtUtc`),
  KEY `IX_fn_webhooks_delivery_SubscriptionCreatedId` (`SubscriptionId`,`CreatedAtUtc`,`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Webhook 投递表';
CREATE TABLE `fn_webhooks_delivery_attempt` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7尝试标识',
  `TenantId` binary(16) NOT NULL COMMENT '可信订阅所属企业',
  `SubscriptionId` binary(16) NOT NULL COMMENT '原订阅标识',
  `DeliveryId` binary(16) NOT NULL COMMENT '原投递标识',
  `ClaimVersion` int NOT NULL COMMENT '成功领取时的投递修订，作为本次执行隔离标识',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '领取提交的开始时间，不代表HTTP已发送',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '首次确认结果的UTC时间，未确认时为空',
  `OutcomeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'started、delivered或failed的首次完成状态',
  `HttpStatus` int DEFAULT NULL COMMENT '已知HTTP应答状态，非HTTP故障为空',
  `ErrorCode` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '安全失败分类，不存原始异常或正文',
  `AppliedToDelivery` tinyint(1) DEFAULT NULL COMMENT '该完成是否推进原租约版本的投递状态',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_webhooks_delivery_attempt_DeliveryClaim` (`DeliveryId`,`ClaimVersion`),
  CONSTRAINT `CK_fn_webhooks_delivery_attempt_Outcome` CHECK ((((`OutcomeKey` = _ascii'started') and (`CompletedAtUtc` is null) and (`AppliedToDelivery` is null)) or ((`OutcomeKey` in (_ascii'delivered',_ascii'failed')) and (`CompletedAtUtc` is not null) and (`AppliedToDelivery` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Webhook逐次尝试的开始及首次完成事实，完成后不可变';
CREATE TABLE `fn_webhooks_delivery_recovery` (
  `Id` binary(16) NOT NULL COMMENT '应用端 UUID v7 回执主键',
  `TenantId` binary(16) NOT NULL COMMENT '可信租户标识',
  `OperationId` binary(16) NOT NULL COMMENT '固定操作标识',
  `ActorUserId` binary(16) NOT NULL COMMENT '提交确认的操作者',
  `ActorSessionId` binary(16) NOT NULL COMMENT '提交确认时的会话',
  `SubscriptionId` binary(16) NOT NULL COMMENT '原订阅标识',
  `DeliveryId` binary(16) NOT NULL COMMENT '原投递标识',
  `EventId` binary(16) NOT NULL COMMENT '原事件标识',
  `PreviousVersion` int NOT NULL COMMENT '对账前投递修订',
  `Version` int NOT NULL COMMENT '确认后投递修订',
  `AttemptCount` int NOT NULL COMMENT '发送方原实际尝试次数',
  `PayloadSha256` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原 HTTP 请求体 SHA-256',
  `ReceiverReceiptSha256` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '权威接收方证据原始字节 SHA-256',
  `ConfirmedAtUtc` datetime(6) NOT NULL COMMENT '确认提交时间 UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_webhooks_delivery_recovery_TenantOperation` (`TenantId`,`OperationId`),
  CONSTRAINT `CK_fn_webhooks_delivery_recovery_Version` CHECK (((`PreviousVersion` >= 1) and (`Version` = (`PreviousVersion` + 1)) and (`AttemptCount` >= 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='接收方已提交投递的恢复确认和同事务审计';
CREATE TABLE `fn_webhooks_delivery_replay` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7回执主键',
  `TenantId` binary(16) NOT NULL COMMENT '可信企业标识',
  `OperationId` binary(16) NOT NULL COMMENT '客户端固定操作标识，重试不得替换',
  `ActorUserId` binary(16) NOT NULL COMMENT '实际操作者账号标识',
  `ActorSessionId` binary(16) NOT NULL COMMENT '提交时的原交互会话标识',
  `SubscriptionId` binary(16) NOT NULL COMMENT '原订阅标识',
  `DeliveryId` binary(16) NOT NULL COMMENT '原投递标识，不新建投递',
  `EventId` binary(16) NOT NULL COMMENT '保持不变的原业务事件身份',
  `PreviousVersion` int NOT NULL COMMENT '排队前终态失败投递修订',
  `Version` int NOT NULL COMMENT '排队成功后的投递修订',
  `AttemptCount` int NOT NULL COMMENT '排队时原已完成次数，不重置',
  `QueuedAtUtc` datetime(6) NOT NULL COMMENT '排队事务的UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_webhooks_delivery_replay_TenantOperation` (`TenantId`,`OperationId`),
  CONSTRAINT `CK_fn_webhooks_delivery_replay_Version` CHECK (((`PreviousVersion` >= 1) and (`Version` = (`PreviousVersion` + 1)) and (`AttemptCount` >= 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='手动重放的不可变排队回执及同事务领域审计';
CREATE TABLE `fn_webhooks_fanout_budget` (
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `EventType` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '事件类型',
  `UsedCount` int NOT NULL COMMENT '已保留订阅数量',
  PRIMARY KEY (`TenantId`,`EventType`),
  CONSTRAINT `ck_fn_webhooks_fanout_budget_used` CHECK ((`UsedCount` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Webhook 事件流扇出容量';
CREATE TABLE `fn_webhooks_key_rotation` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7主键及新公开密钥身份',
  `TenantId` binary(16) NOT NULL COMMENT '可信企业标识',
  `OperationId` binary(16) NOT NULL COMMENT '固定准备操作，未知结果不得替换',
  `ActorUserId` binary(16) NOT NULL COMMENT '准备操作者',
  `ActorSessionId` binary(16) NOT NULL COMMENT '准备提交时交互会话',
  `SubscriptionId` binary(16) NOT NULL COMMENT '原订阅标识',
  `PreviousKeyId` binary(16) NOT NULL COMMENT '准备时原活动密钥身份',
  `PreviousVersion` int NOT NULL COMMENT '准备前订阅修订',
  `PreparedVersion` int NOT NULL COMMENT '准备提交后订阅修订',
  `StateKey` varchar(16) NOT NULL COMMENT 'prepared或activated或cancelled',
  `ProtectedSecret` varchar(1024) DEFAULT NULL COMMENT '准备期间的加密秘密；激活或取消后清除',
  `ProtectedFingerprint` varchar(1024) NOT NULL COMMENT '隔离用途加密的原输入摘要，仅用于幂等核对',
  `PreparedAtUtc` datetime(6) NOT NULL COMMENT '准备提交UTC时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '激活或取消提交UTC时间',
  `CompletedVersion` int DEFAULT NULL COMMENT '完成提交后的订阅修订',
  `CompletedByUserId` binary(16) DEFAULT NULL COMMENT '实际完成操作者',
  `CompletedBySessionId` binary(16) DEFAULT NULL COMMENT '完成提交时交互会话',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_webhooks_key_rotation_TenantOperation` (`TenantId`,`OperationId`),
  CONSTRAINT `CK_fn_webhooks_key_rotation_State` CHECK (((`PreviousVersion` >= 1) and (`PreparedVersion` = (`PreviousVersion` + 1)) and (`Id` <> `PreviousKeyId`) and (((`StateKey` = _utf8mb4'prepared') and (`ProtectedSecret` is not null) and (`CompletedAtUtc` is null) and (`CompletedVersion` is null) and (`CompletedByUserId` is null) and (`CompletedBySessionId` is null)) or ((`StateKey` in (_utf8mb4'activated',_utf8mb4'cancelled')) and (`ProtectedSecret` is null) and (`CompletedAtUtc` is not null) and (`CompletedVersion` > `PreparedVersion`) and (`CompletedByUserId` is not null) and (`CompletedBySessionId` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='签名密钥准备及明确激活取消的同事务审计；完成后清除准备秘密';
CREATE TABLE `fn_webhooks_subscription` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) NOT NULL COMMENT '租户标识',
  `EventType` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '事件类型',
  `TargetUrl` varchar(2048) NOT NULL COMMENT '回调 URL',
  `SigningSecretHash` varchar(1024) NOT NULL COMMENT '受保护签名密钥',
  `IsActive` tinyint(1) NOT NULL DEFAULT '1' COMMENT '是否启用',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `Version` int NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `SigningKeyId` binary(16) NOT NULL COMMENT '当前签名密钥的公开标识；秘密仍受保护保存',
  `PreparedRotationId` binary(16) DEFAULT NULL COMMENT '当前唯一待处理轮换身份；完成后清空',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_webhooks_subscription_SigningKeyId` (`SigningKeyId`),
  KEY `IX_fn_webhooks_subscription_TenantEvent` (`TenantId`,`EventType`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Webhook 订阅表';
CREATE TABLE `fn_workflow_action_evidence` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) NOT NULL COMMENT '活动步骤标识',
  `TodoId` binary(16) NOT NULL COMMENT '实际办理待办标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户作用域键',
  `ActorUserId` binary(16) NOT NULL COMMENT '实际执行人标识',
  `OriginalAssigneeUserId` binary(16) NOT NULL COMMENT '原办理人标识快照',
  `ActionKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '稳定办理动作键',
  `IdempotencyKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '动作幂等键',
  `FormVersionId` binary(16) NOT NULL COMMENT '固定表单版本标识',
  `FormRevision` bigint NOT NULL COMMENT '签署提交表单修订号',
  `SubmissionHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '签署提交内容摘要',
  `FileId` binary(16) NOT NULL COMMENT '签名文件标识',
  `FileHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '实际签名文件内容摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '证据创建时间UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_action_evidence_request` (`InstanceId`,`IdempotencyKey`),
  KEY `fk_fn_workflow_action_evidence_step` (`StepId`),
  KEY `fk_fn_workflow_action_evidence_todo` (`TodoId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流动作签名证据';
CREATE TABLE `fn_workflow_action_record` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) DEFAULT NULL COMMENT '流程步骤标识',
  `TodoId` binary(16) DEFAULT NULL COMMENT '待办标识',
  `ActionKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `ActorUserId` binary(16) NOT NULL COMMENT '操作者用户标识',
  `InstanceRevision` bigint NOT NULL COMMENT '流程实例修订号',
  `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '幂等键',
  `CommentSummary` varchar(512) DEFAULT NULL COMMENT '动作意见摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `ResultStatusKey` varchar(16) DEFAULT NULL COMMENT '动作确定性结果状态键',
  `ResultTodoId` binary(16) DEFAULT NULL COMMENT '动作确定性结果待办标识',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_action_record_Instance_Idempotency` (`InstanceId`,`IdempotencyKey`),
  KEY `FK_fn_workflow_action_record_Step` (`StepId`),
  KEY `FK_fn_workflow_action_record_Todo` (`TodoId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流动作记录表';
CREATE TABLE `fn_workflow_activation_binding` (
  `Id` binary(16) NOT NULL COMMENT '绑定UUID v7身份',
  `InstanceId` binary(16) NOT NULL COMMENT '实际根实例身份',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '根实例可信作用域',
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '消费此绑定的真实执行代次',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定定义节点引用',
  `StepId` binary(16) NOT NULL COMMENT '唯一有效的实际活动步骤',
  `SourceEpochId` binary(16) NOT NULL COMMENT '实际步骤原始执行代次；继承不得改写',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '绑定创建UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_activation_binding_node` (`ExecutionEpochId`,`NodeKey`),
  KEY `fk_fn_workflow_activation_binding_epoch` (`ExecutionEpochId`,`InstanceId`),
  KEY `fk_fn_workflow_activation_binding_step` (`StepId`,`InstanceId`),
  KEY `fk_fn_workflow_activation_binding_source` (`StepId`,`SourceEpochId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流有效活动绑定；区域继承保留实际来源步骤身份';
CREATE TABLE `fn_workflow_activity_result` (
  `Id` binary(16) NOT NULL COMMENT '复用自动字段活动步骤的UUID v7标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属Workflow实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '活动绑定的可信租户作用域',
  `InputFormRevision` bigint NOT NULL COMMENT '固定输入主表单或分支修订号',
  `OutputFormRevision` bigint NOT NULL COMMENT '接纳输出后的表单或分支修订号',
  `InputHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定输入的SHA256摘要',
  `OutputHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '接纳输出的SHA256摘要',
  `InputJson` longtext NOT NULL COMMENT '本次活动不可变输入快照',
  `OutputJson` longtext NOT NULL COMMENT '本次活动接纳的完整输出快照',
  `PatchJson` longtext NOT NULL COMMENT '本次活动显式授权的字段补丁',
  `OutcomeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'applied已执行或skipped条件未命中',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '本次活动结果接纳时间',
  PRIMARY KEY (`Id`),
  KEY `fk_fn_workflow_activity_result_instance` (`InstanceId`),
  CONSTRAINT `ck_fn_workflow_activity_result_outcome` CHECK ((((`OutcomeKey` = _utf8mb4'applied') and (`OutputFormRevision` = (`InputFormRevision` + 1))) or ((`OutcomeKey` = _utf8mb4'skipped') and (`OutputFormRevision` = `InputFormRevision`))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流自动字段活动的不可变输入、输出与补丁事实';
CREATE TABLE `fn_workflow_activity_work` (
  `Id` binary(16) NOT NULL COMMENT '耐久工作标识',
  `InstanceId` binary(16) NOT NULL COMMENT '实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户作用域',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '续办节点键',
  `InputJson` longtext NOT NULL COMMENT '固定执行输入',
  `InputHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '输入摘要',
  `InputFormRevision` bigint NOT NULL COMMENT '输入表单修订号',
  `ExecutionSequence` bigint NOT NULL COMMENT '排队时执行序号',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '所属分叉激活标识',
  `ParallelBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '所属分支键',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '最早续办时间',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '工作状态',
  `LeaseGeneration` bigint NOT NULL COMMENT '租约代次',
  `AttemptCount` int NOT NULL COMMENT '领取次数',
  `LeaseOwnerKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '租约持有者',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约截止时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '工作结束时间',
  `ResultStatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '提交结果状态',
  `ResultTodoId` binary(16) DEFAULT NULL COMMENT '结果首待办标识',
  `ResumeBarrierId` binary(16) DEFAULT NULL COMMENT '服务器原屏障续办证明；普通工作项为空，不能由客户端提供',
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '真实执行代次；续办沿来源传递，重入不能复用旧同名活动',
  `CauseKindKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '显式推进因果类型；旧工作未知时为空，不按来源状态推断',
  `SourceStepId` binary(16) DEFAULT NULL COMMENT '续办输入的真实来源步骤；旧记录缺少证明时为空',
  `RouteDecisionId` binary(16) DEFAULT NULL COMMENT '实际路由应用收据；普通工作为空',
  `ReturnRoundId` binary(16) DEFAULT NULL COMMENT '原退回轮次入出收据；普通工作为空',
  PRIMARY KEY (`Id`),
  KEY `ix_fn_workflow_activity_work_due` (`StatusKey`,`DueAtUtc`,`Id`,`InstanceId`,`LeaseExpiresAtUtc`),
  KEY `fk_fn_workflow_activity_work_resume_barrier` (`ResumeBarrierId`),
  KEY `ix_fn_workflow_activity_work_epoch` (`InstanceId`,`ExecutionEpochId`,`Id`),
  KEY `fk_fn_workflow_activity_work_epoch` (`ExecutionEpochId`,`InstanceId`),
  KEY `fk_fn_workflow_activity_work_source` (`SourceStepId`,`InstanceId`),
  KEY `fk_fn_workflow_activity_work_route` (`RouteDecisionId`,`InstanceId`),
  KEY `fk_fn_workflow_activity_work_return` (`ReturnRoundId`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_activity_work_cause_kind` CHECK (((`CauseKindKey` is null) or (`CauseKindKey` in (_utf8mb4'sequence',_utf8mb4'fork',_utf8mb4'join',_utf8mb4'region',_utf8mb4'return')))),
  CONSTRAINT `ck_fn_workflow_activity_work_receipt` CHECK (((((case when (`ReturnRoundId` is null) then 0 else 1 end) + (case when (`RouteDecisionId` is null) then 0 else 1 end)) + (case when (`ResumeBarrierId` is null) then 0 else 1 end)) <= 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流耐久续办活动';
CREATE TABLE `fn_workflow_approval_group` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) NOT NULL COMMENT '所属分组审批步骤标识',
  `GroupKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '发布版本固定组键',
  `GroupName` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '发布版本固定组名',
  `SequenceNo` int NOT NULL COMMENT '发布版本固定组顺序',
  `ModeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定组内审批模式',
  `RequiredApprovalCount` int NOT NULL COMMENT '固定组内同意门槛',
  `SlotCount` int NOT NULL COMMENT '本次实际组内人数',
  `StatusKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '组内收敛状态',
  `Revision` bigint NOT NULL COMMENT '组状态乐观锁修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '组激活时间UTC',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '组收敛时间UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_approval_group_key` (`StepId`,`GroupKey`),
  UNIQUE KEY `uq_fn_workflow_approval_group_sequence` (`StepId`,`SequenceNo`),
  KEY `ix_fn_workflow_approval_group_instance_status` (`InstanceId`,`StatusKey`,`StepId`),
  CONSTRAINT `ck_fn_workflow_approval_group_state_306` CHECK (((`SequenceNo` between 1 and 8) and (`Revision` > 0) and (((`ModeKey` = _ascii'system') and (`SlotCount` = 0) and (`RequiredApprovalCount` = 0) and (`StatusKey` = _ascii'approved') and (`CompletedAtUtc` is not null)) or ((`ModeKey` in (_ascii'single',_ascii'all',_ascii'any',_ascii'nOfM',_ascii'percent',_ascii'sequential')) and (`SlotCount` between 1 and 20) and (`RequiredApprovalCount` between 1 and `SlotCount`) and ((`ModeKey` <> _ascii'single') or (`SlotCount` = 1)) and ((`ModeKey` not in (_ascii'all',_ascii'sequential')) or (`RequiredApprovalCount` = `SlotCount`)) and ((`ModeKey` <> _ascii'any') or (`RequiredApprovalCount` = 1)) and (((`StatusKey` = _ascii'active') and (`CompletedAtUtc` is null)) or ((`StatusKey` in (_ascii'approved',_ascii'rejected',_ascii'cancelled')) and (`CompletedAtUtc` is not null)))))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流独立审批组事实';
CREATE TABLE `fn_workflow_approval_slot` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) NOT NULL COMMENT '审批步骤标识',
  `TodoId` binary(16) DEFAULT NULL COMMENT '一对一待办标识',
  `AssigneeUserId` binary(16) NOT NULL COMMENT '席位办理人标识',
  `DecisionKey` varchar(16) DEFAULT NULL COMMENT '审批决定机器键',
  `Revision` bigint NOT NULL DEFAULT '1' COMMENT '席位修订号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '席位创建时间(UTC)',
  `DecidedAtUtc` datetime(6) DEFAULT NULL COMMENT '决定提交时间(UTC)',
  `SequenceNo` int DEFAULT NULL COMMENT '本次激活固定的审批顺序；旧席位为空',
  `GroupId` binary(16) DEFAULT NULL COMMENT '本次审批组标识；普通席位为空',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_workflow_approval_slot_Step_Assignee` (`StepId`,`AssigneeUserId`),
  UNIQUE KEY `UQ_fn_workflow_approval_slot_Todo` (`TodoId`),
  UNIQUE KEY `UX_fn_workflow_approval_slot_Sequence` (`StepId`,`SequenceNo`),
  KEY `FK_fn_workflow_approval_slot_Instance` (`InstanceId`),
  KEY `IX_fn_workflow_approval_slot_Step_Decision` (`StepId`,`DecisionKey`,`Id`),
  KEY `ix_fn_workflow_approval_slot_group_decision` (`GroupId`,`DecisionKey`,`SequenceNo`),
  CONSTRAINT `CK_fn_workflow_approval_slot_Activation` CHECK ((((`SequenceNo` is null) or (`SequenceNo` > 0)) and ((`TodoId` is not null) or ((`SequenceNo` is not null) and ((`DecisionKey` is null) or (`DecisionKey` = _utf8mb4'cancelled')))))),
  CONSTRAINT `CK_fn_workflow_approval_slot_Decision` CHECK (((`DecisionKey` is null) or (`DecisionKey` in (_utf8mb4'approve',_utf8mb4'reject',_utf8mb4'cancelled')))),
  CONSTRAINT `CK_fn_workflow_approval_slot_Revision` CHECK ((`Revision` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流多人审批席位表';
CREATE TABLE `fn_workflow_async_barrier` (
  `Id` binary(16) NOT NULL COMMENT '内部耐久等待步骤及屏障标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属原工作流实例',
  `TenantScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '可信Host或租户作用域',
  `NodeKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '依赖结果的原消费者节点键',
  `DependencyCallIdsJson` longtext NOT NULL COMMENT '本次等待绑定的原异步激活标识集合',
  `DependencyHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定依赖集合的SHA256摘要',
  `InputJson` longtext NOT NULL COMMENT '到达屏障时的原表单或分支快照',
  `InputHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原屏障输入的SHA256摘要',
  `InputFormRevision` bigint NOT NULL COMMENT '到达屏障时原主表单或分支修订',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '原并行或包容分叉执行身份',
  `ParallelBranchKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '原分叉中的稳定分支键',
  `StatusKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '屏障的耐久闭合状态',
  `LeaseGeneration` bigint NOT NULL COMMENT '阻止旧Worker释放屏障的租约世代',
  `LeaseOwnerKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '当前接纳Worker的唯一领取身份',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '当前接纳租约的UTC截止',
  `FailureCount` int NOT NULL COMMENT '连续准备或提交失败次数，正常等待不计失败',
  `Revision` bigint NOT NULL COMMENT '屏障乐观修订',
  `ResumeWorkId` binary(16) DEFAULT NULL COMMENT '已释放屏障唯一允许续办的原工作项',
  `OutputJson` longtext COMMENT '释放时实际当前表单或分支输入',
  `OutputHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '唯一续办工作项输入摘要',
  `OutputFormRevision` bigint DEFAULT NULL COMMENT '唯一续办工作项绑定的实际表单或分支修订',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '下次有界等待或安全接纳的UTC时间',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '原屏障建立时间UTC',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '释放、取消或不可恢复失败时间UTC',
  `ErrorKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '稳定错误码，不保存异常或原始载荷',
  PRIMARY KEY (`Id`),
  KEY `fk_fn_workflow_async_barrier_instance` (`InstanceId`),
  KEY `fk_fn_workflow_async_barrier_resume_work` (`ResumeWorkId`),
  KEY `ix_fn_workflow_async_barrier_due` (`StatusKey`,`DueAtUtc`,`Id`),
  KEY `ix_fn_workflow_async_barrier_instance` (`TenantScopeKey`,`InstanceId`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `ck_fn_workflow_async_barrier_lease` CHECK ((((`StatusKey` = _ascii'applying') and (`LeaseOwnerKey` is not null) and (`LeaseExpiresAtUtc` is not null)) or ((`StatusKey` <> _ascii'applying') and (`LeaseOwnerKey` is null) and (`LeaseExpiresAtUtc` is null)))),
  CONSTRAINT `ck_fn_workflow_async_barrier_release` CHECK (((`StatusKey` <> _ascii'released') or ((`ResumeWorkId` is not null) and (`OutputJson` is not null) and (`OutputHash` is not null) and (`OutputFormRevision` > 0) and (`CompletedAtUtc` is not null)))),
  CONSTRAINT `ck_fn_workflow_async_barrier_state` CHECK (((`StatusKey` in (_ascii'pending',_ascii'applying',_ascii'released',_ascii'cancelled',_ascii'failed')) and (`LeaseGeneration` >= 0) and (`FailureCount` between 0 and 8) and (`Revision` > 0) and (`InputFormRevision` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流异步结果消费者的耐久等待、租约与唯一续办回执';
CREATE TABLE `fn_workflow_branch_merge` (
  `ParallelJoinId` binary(16) NOT NULL COMMENT '所属分叉激活标识',
  `FormRevision` bigint NOT NULL COMMENT '合并后的表单修订号',
  `OutputJson` longtext NOT NULL COMMENT '固定合并结果',
  `MergedAtUtc` datetime(6) NOT NULL COMMENT '合并时间',
  PRIMARY KEY (`ParallelJoinId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流分支原子合并回执';
CREATE TABLE `fn_workflow_branch_state` (
  `ParallelJoinId` binary(16) NOT NULL COMMENT '所属分叉激活标识',
  `BranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '稳定分支键',
  `InputJson` longtext NOT NULL COMMENT '共同冻结输入',
  `InputFormRevision` bigint NOT NULL COMMENT '共同输入表单修订号',
  `OutputJson` longtext NOT NULL COMMENT '分支局部输出补丁',
  `Revision` bigint NOT NULL COMMENT '分支输出修订号',
  PRIMARY KEY (`ParallelJoinId`,`BranchKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流分支输入与独立输出';
CREATE TABLE `fn_workflow_business_cmd` (
  `Id` binary(16) NOT NULL COMMENT '复用真实业务步骤的应用端UUID v7标识',
  `InstanceId` binary(16) NOT NULL COMMENT '本模块根实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信实例租户作用域',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '发布资产中的业务节点键',
  `ContinuationNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '发布资产中的唯一结束节点',
  `ActionKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '实际所有者静态注册的动作键',
  `ActionVersion` int NOT NULL COMMENT '固定动作版本',
  `ActionHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '静态动作元数据SHA256摘要',
  `BindingJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '固定根业务绑定；不含业务快照',
  `InputHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '绑定的规范化协议摘要',
  `StatusKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '请求、效果等待、已应用、取消、补偿或故障状态',
  `CompensationRequested` tinyint(1) NOT NULL COMMENT '根取消后固化的补偿意图',
  `Generation` int NOT NULL COMMENT '可靠执行与补偿投递代次',
  `OwnerInputHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '所有者授权业务输入摘要',
  `AppliedVersion` bigint DEFAULT NULL COMMENT '实际应用后的所有者版本',
  `CompensatedVersion` bigint DEFAULT NULL COMMENT '实际补偿后的所有者版本',
  `ErrorCode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '受控机器错误码；不记录业务快照',
  `ResultJson` longtext COLLATE utf8mb4_bin COMMENT '实际所有者最小结果回执',
  `Revision` bigint NOT NULL COMMENT '本地乐观并发修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建UTC微秒时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新UTC微秒时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_business_cmd_node` (`InstanceId`,`NodeKey`),
  KEY `ix_fn_workflow_business_cmd_ready` (`StatusKey`,`UpdatedAtUtc`,`Id`),
  KEY `ix_fn_workflow_business_cmd_compensation` (`CompensationRequested`,`UpdatedAtUtc`,`Id`),
  CONSTRAINT `ck_fn_workflow_business_cmd_bindingjson` CHECK (((`BindingJson` is null) or (json_valid(`BindingJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_business_cmd_resultjson` CHECK (((`ResultJson` is null) or (json_valid(`ResultJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_business_cmd_state` CHECK (((`Revision` > 0) and (`ActionVersion` between 1 and 65535) and (`Generation` between 1 and 1000) and (`StatusKey` in (_utf8mb4'requested',_utf8mb4'result_ready',_utf8mb4'applied',_utf8mb4'compensating',_utf8mb4'cancelled',_utf8mb4'compensated',_utf8mb4'declined',_utf8mb4'faulted')) and ((`AppliedVersion` is null) or (`AppliedVersion` > 0)) and ((`CompensatedVersion` is null) or ((`AppliedVersion` is not null) and (`CompensatedVersion` > `AppliedVersion`))) and ((`StatusKey` not in (_utf8mb4'applied',_utf8mb4'result_ready')) or ((`OwnerInputHash` is not null) and (`AppliedVersion` is not null))) and ((`StatusKey` <> _utf8mb4'cancelled') or ((`AppliedVersion` is null) and (`CompensatedVersion` is null))) and ((`StatusKey` <> _utf8mb4'compensated') or ((`OwnerInputHash` is not null) and (`AppliedVersion` is not null) and (`CompensatedVersion` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流真实业务命令等待与精确补偿意图';
CREATE TABLE `fn_workflow_calendar` (
  `Id` binary(16) NOT NULL COMMENT '工作日历UUID v7标识',
  `TenantId` binary(16) DEFAULT NULL COMMENT '可信租户标识，Host为空',
  `ScopeKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信Host或Tenant作用域',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户复合作用域键',
  `CalendarKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '作用域内稳定日历键',
  `DisplayName` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '日历显示名称',
  `DraftJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '待发布工作日历闭合草稿',
  `Revision` bigint NOT NULL COMMENT '草稿及发布的乐观锁修订',
  `LatestVersionNumber` int DEFAULT NULL COMMENT '最近发布版本号，未发布为空',
  `CreatedById` binary(16) NOT NULL COMMENT '实际创建者标识',
  `UpdatedById` binary(16) NOT NULL COMMENT '实际最近修改者标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建UTC微秒时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近变更UTC微秒时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_calendar_scope_key` (`TenantScopeKey`,`CalendarKey`),
  KEY `ix_fn_workflow_calendar_scope_created` (`TenantScopeKey`,`CreatedAtUtc`,`Id`),
  KEY `ix_fn_workflow_calendar_latest` (`Id`,`LatestVersionNumber`),
  CONSTRAINT `ck_fn_workflow_calendar_draft` CHECK (json_valid(`DraftJson`)),
  CONSTRAINT `ck_fn_workflow_calendar_scope` CHECK ((((`TenantId` is null) and (`ScopeKey` = _utf8mb4'host') and (`TenantScopeKey` = _utf8mb4'host')) or ((`TenantId` is not null) and (`ScopeKey` = _utf8mb4'tenant') and (`TenantScopeKey` like _utf8mb4'tenant:%')))),
  CONSTRAINT `ck_fn_workflow_calendar_state` CHECK (((`Revision` > 0) and ((`LatestVersionNumber` is null) or (`LatestVersionNumber` > 0))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Workflow作用域内工作日历草稿与发布头';
CREATE TABLE `fn_workflow_calendar_version` (
  `Id` binary(16) NOT NULL COMMENT '工作日历不可变版本UUID v7标识',
  `CalendarId` binary(16) NOT NULL COMMENT '所属Workflow日历标识',
  `VersionNumber` int NOT NULL COMMENT '所属日历内单调发布版本号',
  `CanonicalJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定工作窗口、例外日及序列化时区规则',
  `ContentHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定发布快照SHA256摘要',
  `TimeZoneKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '发布时固定的时区标识',
  `PublishedById` binary(16) NOT NULL COMMENT '实际发布者标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布UTC微秒时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_calendar_version_number` (`CalendarId`,`VersionNumber`),
  CONSTRAINT `ck_fn_workflow_calendar_version_state` CHECK (((`VersionNumber` > 0) and (char_length(`ContentHash`) = 64) and json_valid(`CanonicalJson`)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='Workflow不可变工作日历版本，包含固定时区规则';
CREATE TABLE `fn_workflow_cc` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) DEFAULT NULL COMMENT '流程步骤标识',
  `RecipientUserId` binary(16) NOT NULL COMMENT '接收人用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `ReadAtUtc` datetime(6) DEFAULT NULL COMMENT '已读时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_cc_Instance_Recipient` (`InstanceId`,`RecipientUserId`),
  KEY `FK_fn_workflow_cc_Step` (`StepId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流抄送记录表';
CREATE TABLE `fn_workflow_claim` (
  `Id` binary(16) NOT NULL COMMENT '活动步骤及候选池标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属流程实例标识',
  `StatusKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '候选池状态：可领取、已领取、已完成或已取消',
  `Revision` bigint NOT NULL COMMENT '候选池并发修订号',
  `ClaimCycle` int NOT NULL COMMENT '实际领取代次，释放不能重置预算',
  `AllowRelease` tinyint(1) NOT NULL COMMENT '发布策略是否允许本人释放',
  `CurrentTodoId` binary(16) DEFAULT NULL COMMENT '当前实际领取待办标识',
  `CurrentAssigneeUserId` binary(16) DEFAULT NULL COMMENT '当前真实持有人标识',
  `DueAtUtc` datetime(6) DEFAULT NULL COMMENT '到达时确定且释放不重置的绝对截止时间',
  `NextReminderAtUtc` datetime(6) DEFAULT NULL COMMENT '剩余提醒时间，未领取不发个人提醒',
  `EscalateAtUtc` datetime(6) DEFAULT NULL COMMENT '绝对升级时间',
  `MaxReminderCount` int NOT NULL COMMENT '最大提醒次数',
  `ReminderIntervalMinutes` int NOT NULL COMMENT '提醒间隔分钟数',
  `ReminderCount` int NOT NULL COMMENT '已经发送的提醒次数',
  `EscalationRecipientUserId` binary(16) DEFAULT NULL COMMENT '升级接收人标识',
  `EscalatedAtUtc` datetime(6) DEFAULT NULL COMMENT '实际升级时间',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '候选池到达时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '候选池终结时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_claim_todo` (`CurrentTodoId`),
  KEY `ix_fn_workflow_claim_instance_status` (`InstanceId`,`StatusKey`),
  KEY `ix_fn_workflow_claim_due` (`StatusKey`,`DueAtUtc`,`Id`),
  CONSTRAINT `ck_fn_workflow_claim_policy` CHECK (((`Revision` >= 1) and (`ClaimCycle` between 0 and 32) and (`MaxReminderCount` >= 0) and (`ReminderCount` between 0 and `MaxReminderCount`) and (`ReminderIntervalMinutes` >= 0) and ((`MaxReminderCount` = 0) or (`ReminderIntervalMinutes` >= 1)))),
  CONSTRAINT `ck_fn_workflow_claim_state` CHECK ((((`StatusKey` = _utf8mb4'available') and (`ClaimCycle` < 32) and (`CurrentTodoId` is null) and (`CurrentAssigneeUserId` is null) and (`CompletedAtUtc` is null)) or ((`StatusKey` = _utf8mb4'claimed') and (`CurrentTodoId` is not null) and (`CurrentAssigneeUserId` is not null) and (`ClaimCycle` >= 1) and (`CompletedAtUtc` is null)) or ((`StatusKey` = _utf8mb4'completed') and (`ClaimCycle` >= 1) and (`CurrentTodoId` is not null) and (`CurrentAssigneeUserId` is not null) and (`CompletedAtUtc` is not null)) or ((`StatusKey` = _utf8mb4'cancelled') and (`CompletedAtUtc` is not null) and (((`CurrentTodoId` is null) and (`CurrentAssigneeUserId` is null)) or ((`CurrentTodoId` is not null) and (`CurrentAssigneeUserId` is not null))))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流候选领取池；到达时没有个人待办';
CREATE TABLE `fn_workflow_claim_attempt` (
  `Id` binary(16) NOT NULL COMMENT '实际领取事实标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属流程实例标识',
  `PoolId` binary(16) NOT NULL COMMENT '所属候选池标识',
  `TodoId` binary(16) NOT NULL COMMENT '当前实际待办标识',
  `AssigneeUserId` binary(16) NOT NULL COMMENT '当前真实持有人标识',
  `OriginalAssigneeUserId` binary(16) NOT NULL COMMENT '本次领取的原始持有人标识',
  `ClaimedByUserId` binary(16) NOT NULL COMMENT '实际执行领取或指派的用户标识',
  `AuthorizationKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '本次领取或指派的精确授权依据',
  `ClaimCycle` int NOT NULL COMMENT '本次领取代次',
  `StatusKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '领取事实状态：活动、释放、完成或取消',
  `Revision` bigint NOT NULL COMMENT '领取事实并发修订号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '真实领取时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '本次领取关闭时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_claim_attempt_todo` (`TodoId`),
  UNIQUE KEY `uq_fn_workflow_claim_attempt_cycle` (`PoolId`,`ClaimCycle`),
  KEY `ix_fn_workflow_claim_attempt_instance` (`InstanceId`,`StatusKey`),
  CONSTRAINT `ck_fn_workflow_claim_attempt_policy` CHECK (((`Revision` >= 1) and (`ClaimCycle` between 1 and 32) and ((`AuthorizationKey` = _utf8mb4'workflow.claim_pools.assign') or ((`AuthorizationKey` = _utf8mb4'workflow.claim_pools.claim') and (`ClaimedByUserId` = `OriginalAssigneeUserId`))))),
  CONSTRAINT `ck_fn_workflow_claim_attempt_state` CHECK ((((`StatusKey` = _utf8mb4'active') and (`CompletedAtUtc` is null)) or ((`StatusKey` in (_utf8mb4'released',_utf8mb4'completed',_utf8mb4'cancelled')) and (`CompletedAtUtc` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流每次真实领取历史；交接重绑同一领取事实';
CREATE TABLE `fn_workflow_claim_candidate` (
  `Id` binary(16) NOT NULL COMMENT '固定候选事实标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属流程实例标识',
  `PoolId` binary(16) NOT NULL COMMENT '所属候选池标识',
  `UserId` binary(16) NOT NULL COMMENT '实际解析且去重的候选人标识',
  `SequenceNo` int NOT NULL COMMENT '到达时稳定顺序',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_claim_candidate_user` (`PoolId`,`UserId`),
  UNIQUE KEY `uq_fn_workflow_claim_candidate_sequence` (`PoolId`,`SequenceNo`),
  KEY `fk_fn_workflow_claim_candidate_instance` (`InstanceId`),
  KEY `ix_fn_workflow_claim_candidate_user_pool` (`UserId`,`PoolId`),
  CONSTRAINT `ck_fn_workflow_claim_candidate_sequence` CHECK ((`SequenceNo` between 1 and 20))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流到达时固定的候选人，不授予后来领取时的权限';
CREATE TABLE `fn_workflow_collaboration_admission` (
  `Id` binary(16) NOT NULL COMMENT '调用UUID v7',
  `SourceTenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信源作用域',
  `TargetTenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '获准目标作用域',
  `DeliveryId` binary(16) NOT NULL COMMENT '源逻辑投递身份',
  `GrantId` binary(16) NOT NULL COMMENT '双边共享授权',
  `BindingJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '固定调用绑定，不含源私有正文',
  `BindingHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定绑定SHA256',
  `ProjectionJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '仅含获准字段的最小投影',
  `ProjectionHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '投影SHA256',
  `StatusKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '创建与关闭准入状态',
  `TargetInstanceId` binary(16) DEFAULT NULL COMMENT '目标提交的独立实例身份',
  `Revision` bigint NOT NULL COMMENT '共享准入CAS修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '源提交时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近推进时间',
  PRIMARY KEY (`Id`),
  KEY `ix_fn_workflow_collaboration_admission_pending` (`StatusKey`,`UpdatedAtUtc`,`Id`),
  KEY `fk_fn_workflow_collaboration_admission_grant` (`GrantId`),
  CONSTRAINT `ck_fn_workflow_collaboration_admission_json` CHECK (((json_valid(`BindingJson`) = 1) and (json_valid(`ProjectionJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_collaboration_admission_state` CHECK (((`Revision` > 0) and (`SourceTenantScopeKey` <> `TargetTenantScopeKey`) and (`StatusKey` in (_utf8mb4'requested',_utf8mb4'created',_utf8mb4'active',_utf8mb4'cancel_requested',_utf8mb4'cancelled',_utf8mb4'completed')) and ((`StatusKey` not in (_utf8mb4'created',_utf8mb4'active')) or (`TargetInstanceId` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流双方共享调用准入事实，仅协调创建与关闭';
CREATE TABLE `fn_workflow_collaboration_call` (
  `Id` binary(16) NOT NULL COMMENT '真实协作Step及调用UUID v7',
  `InstanceId` binary(16) NOT NULL COMMENT '本地源实例',
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '实际源执行代次',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信源作用域',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定源节点键',
  `ContinuationNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定唯一后继',
  `GrantId` binary(16) NOT NULL COMMENT '已接受的双边授权',
  `DeliveryId` binary(16) NOT NULL COMMENT '独立逻辑请求投递UUID v7',
  `BindingJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '真实源活动及固定授权版本证明',
  `BindingHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '绑定证明SHA256',
  `InputJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '不可变源输入',
  `InputHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '原输入SHA256',
  `InputFormRevision` bigint NOT NULL COMMENT '原输入修订',
  `ProjectionJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '仅含获准映射的固定投影',
  `ProjectionHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定投影SHA256',
  `ReservedActivities` int NOT NULL COMMENT '从源全局预算预留的目标切片',
  `StatusKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '请求生命周期',
  `Revision` bigint NOT NULL COMMENT '本地CAS修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '源事务提交意图时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '本地状态推进时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_collaboration_call_scope` (`Id`,`TenantScopeKey`),
  UNIQUE KEY `ux_fn_workflow_collaboration_call_epoch_node` (`InstanceId`,`ExecutionEpochId`,`NodeKey`),
  UNIQUE KEY `ux_fn_workflow_collaboration_call_delivery` (`DeliveryId`),
  KEY `fk_fn_workflow_collaboration_call_step` (`Id`,`InstanceId`),
  KEY `fk_fn_workflow_collaboration_call_epoch` (`Id`,`ExecutionEpochId`),
  KEY `fk_fn_workflow_collaboration_call_grant` (`GrantId`,`TenantScopeKey`),
  KEY `ix_fn_workflow_collaboration_call_instance` (`InstanceId`,`TenantScopeKey`,`StatusKey`),
  KEY `ix_fn_workflow_collaboration_call_preparing` (`StatusKey`,`UpdatedAtUtc`,`Id`),
  CONSTRAINT `ck_fn_workflow_collaboration_call_json` CHECK ((json_valid(`BindingJson`) and json_valid(`InputJson`) and json_valid(`ProjectionJson`))),
  CONSTRAINT `ck_fn_workflow_collaboration_call_state` CHECK (((`Revision` > 0) and (`InputFormRevision` > 0) and (`ReservedActivities` between 2 and 4096) and (`StatusKey` in (_utf8mb4'preparing',_utf8mb4'requested',_utf8mb4'accepted',_utf8mb4'result_ready',_utf8mb4'cancelling',_utf8mb4'cancelled',_utf8mb4'denied',_utf8mb4'completed'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流源协作调用及固定输入证明';
CREATE TABLE `fn_workflow_collaboration_control` (
  `Id` binary(16) NOT NULL COMMENT '协议回执UUID v7',
  `CallId` binary(16) NOT NULL COMMENT '唯一共享调用准入',
  `SourceTenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信原源作用域',
  `TargetTenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信目标发布作用域',
  `KindKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '创建、完成或关闭确认种类',
  `BodyJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '固定绑定及最小结果正文',
  `BodyHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '不可变正文SHA256',
  `EnvelopeMessageId` binary(16) DEFAULT NULL COMMENT '首次认证物理信封身份',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '发布、收件或已接纳状态',
  `Revision` bigint NOT NULL COMMENT '协议状态CAS修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '唯一发布UTC时间',
  `ReceivedAtUtc` datetime(6) DEFAULT NULL COMMENT '首次收件UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_collaboration_control_kind` (`CallId`,`KindKey`),
  UNIQUE KEY `ux_fn_workflow_collaboration_control_envelope` (`EnvelopeMessageId`),
  KEY `ix_fn_workflow_collaboration_control_pending` (`StatusKey`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `ck_fn_workflow_collaboration_control_json` CHECK ((json_valid(`BodyJson`) = 1)),
  CONSTRAINT `ck_fn_workflow_collaboration_control_state` CHECK (((`Revision` > 0) and (`SourceTenantScopeKey` <> `TargetTenantScopeKey`) and (`KindKey` in (_utf8mb4'created',_utf8mb4'completed',_utf8mb4'cancelled')) and (`StatusKey` in (_utf8mb4'published',_utf8mb4'received',_utf8mb4'applied')) and (((`StatusKey` = _utf8mb4'published') and (`EnvelopeMessageId` is null) and (`ReceivedAtUtc` is null)) or ((`StatusKey` in (_utf8mb4'received',_utf8mb4'applied')) and (`EnvelopeMessageId` is not null) and (`ReceivedAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流创建结果取消的最小耐久协议事实';
CREATE TABLE `fn_workflow_collaboration_delivery` (
  `Id` binary(16) NOT NULL COMMENT '逻辑请求投递身份',
  `CallId` binary(16) NOT NULL COMMENT '原本地源调用',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '由可信消息信封确定的作用域',
  `EnvelopeMessageId` binary(16) NOT NULL COMMENT '首次接收的物理消息身份',
  `BindingHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '已核对的持久绑定摘要',
  `StatusKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '收件与Relay生命周期',
  `Revision` bigint NOT NULL COMMENT '本地收件CAS修订',
  `ReceivedAtUtc` datetime(6) NOT NULL COMMENT '首次收件时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_collaboration_delivery_message` (`TenantScopeKey`,`EnvelopeMessageId`),
  KEY `ix_fn_workflow_collaboration_delivery_pending` (`StatusKey`,`ReceivedAtUtc`,`Id`),
  KEY `fk_fn_workflow_collaboration_delivery_call` (`CallId`,`TenantScopeKey`),
  CONSTRAINT `ck_fn_workflow_collaboration_delivery_state` CHECK (((`Revision` > 0) and (`StatusKey` in (_utf8mb4'received',_utf8mb4'dispatching',_utf8mb4'dispatched',_utf8mb4'rejected'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流源信封本地收件事实；目标Relay另建作用域';
CREATE TABLE `fn_workflow_collaboration_grant` (
  `Id` binary(16) NOT NULL COMMENT '双边协作授权UUID v7',
  `SourceTenantId` binary(16) DEFAULT NULL COMMENT '源租户；Host为空',
  `TargetTenantId` binary(16) DEFAULT NULL COMMENT '目标租户；Host为空',
  `SourceTenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '源方可信规范作用域',
  `TargetTenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '目标方可信规范作用域',
  `SourceDefinitionId` binary(16) NOT NULL COMMENT '源方同意的流程定义',
  `SourceFormVersionId` binary(16) NOT NULL COMMENT '源方同意的固定表单版本',
  `TargetDefinitionVersionId` binary(16) DEFAULT NULL COMMENT '目标方接受时固定的已发布版本',
  `SourceActorId` binary(16) NOT NULL COMMENT '源方提出同意的真实操作人',
  `TargetActorId` binary(16) DEFAULT NULL COMMENT '目标方接受同意的真实操作人',
  `OfferJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '源方固定字段及执行额度政策',
  `AcceptanceJson` longtext COLLATE utf8mb4_bin COMMENT '目标方固定映射人员及版本政策',
  `PolicyHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '绑定双方身份及完整政策的SHA256摘要',
  `TargetSummaryJson` longtext COLLATE utf8mb4_bin COMMENT '仅含获准投影的目标版本安全摘要',
  `TargetSummaryHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '目标版本安全摘要的SHA256',
  `ProposalKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '源操作人的提出幂等键',
  `ProposalHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '源提出请求的规范摘要',
  `Revision` bigint NOT NULL COMMENT '不可变同意及撤销的CAS修订',
  `StatusKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'proposed或active或revoked',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '授权绝对期限；微秒UTC',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '源提出时间',
  `AcceptedAtUtc` datetime(6) DEFAULT NULL COMMENT '目标接受时间',
  `RevokedAtUtc` datetime(6) DEFAULT NULL COMMENT '任一参与方撤销时间',
  `RevokedById` binary(16) DEFAULT NULL COMMENT '实际撤销操作人',
  `RevokedByScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '实际撤销操作的可信参与方作用域',
  `RevocationReason` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '撤销或拒绝的审计原因',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_collaboration_grant_proposal` (`SourceTenantScopeKey`,`SourceActorId`,`ProposalKey`),
  UNIQUE KEY `ux_fn_workflow_collaboration_grant_source_id` (`Id`,`SourceTenantScopeKey`),
  KEY `ix_fn_workflow_collaboration_grant_source` (`SourceTenantScopeKey`,`SourceDefinitionId`,`CreatedAtUtc`,`Id`),
  KEY `ix_fn_workflow_collaboration_grant_target` (`TargetTenantScopeKey`,`StatusKey`,`CreatedAtUtc`,`Id`),
  KEY `fk_fn_workflow_collaboration_grant_definition` (`SourceDefinitionId`),
  KEY `fk_fn_workflow_collaboration_grant_form` (`SourceFormVersionId`),
  KEY `fk_fn_workflow_collaboration_grant_target` (`TargetDefinitionVersionId`),
  CONSTRAINT `ck_fn_workflow_collaboration_grant_expiry` CHECK (((`ExpiresAtUtc` > `CreatedAtUtc`) and ((`AcceptedAtUtc` is null) or ((`AcceptedAtUtc` >= `CreatedAtUtc`) and (`AcceptedAtUtc` < `ExpiresAtUtc`))))),
  CONSTRAINT `ck_fn_workflow_collaboration_grant_scope` CHECK (((`SourceTenantScopeKey` <> `TargetTenantScopeKey`) and ((`SourceTenantId` is null) or (`TargetTenantId` is null) or (`SourceTenantId` <> `TargetTenantId`)) and (((`SourceTenantId` is null) and (`SourceTenantScopeKey` = _utf8mb4'host')) or ((`SourceTenantId` is not null) and (`SourceTenantScopeKey` like _utf8mb4'tenant:%'))) and (((`TargetTenantId` is null) and (`TargetTenantScopeKey` = _utf8mb4'host')) or ((`TargetTenantId` is not null) and (`TargetTenantScopeKey` like _utf8mb4'tenant:%'))))),
  CONSTRAINT `ck_fn_workflow_collaboration_grant_state` CHECK ((((`StatusKey` = _utf8mb4'proposed') and (`Revision` = 1) and (`TargetActorId` is null) and (`TargetDefinitionVersionId` is null) and (`AcceptanceJson` is null) and (`PolicyHash` is null) and (`TargetSummaryJson` is null) and (`TargetSummaryHash` is null) and (`AcceptedAtUtc` is null) and (`RevokedAtUtc` is null) and (`RevokedById` is null) and (`RevokedByScopeKey` is null) and (`RevocationReason` is null)) or ((`StatusKey` = _utf8mb4'active') and (`Revision` = 2) and (`TargetActorId` is not null) and (`TargetDefinitionVersionId` is not null) and (`AcceptanceJson` is not null) and (`PolicyHash` is not null) and (`TargetSummaryJson` is not null) and (`TargetSummaryHash` is not null) and (`AcceptedAtUtc` is not null) and (`RevokedAtUtc` is null) and (`RevokedById` is null) and (`RevokedByScopeKey` is null) and (`RevocationReason` is null)) or ((`StatusKey` = _utf8mb4'revoked') and (`RevokedAtUtc` is not null) and (`RevokedById` is not null) and (`RevokedByScopeKey` in (`SourceTenantScopeKey`,`TargetTenantScopeKey`)) and (`RevocationReason` is not null) and (((`Revision` = 2) and (`TargetActorId` is null) and (`TargetDefinitionVersionId` is null) and (`AcceptanceJson` is null) and (`PolicyHash` is null) and (`TargetSummaryJson` is null) and (`TargetSummaryHash` is null) and (`AcceptedAtUtc` is null)) or ((`Revision` = 3) and (`TargetActorId` is not null) and (`TargetDefinitionVersionId` is not null) and (`AcceptanceJson` is not null) and (`PolicyHash` is not null) and (`TargetSummaryJson` is not null) and (`TargetSummaryHash` is not null) and (`AcceptedAtUtc` is not null))))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流双边共享授权控制面；业务执行各在自己租户事务内';
CREATE TABLE `fn_workflow_collaboration_grant_action` (
  `Id` binary(16) NOT NULL COMMENT '授权操作收据UUID v7',
  `GrantId` binary(16) NOT NULL COMMENT '所属双边授权',
  `ActorTenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '实际操作人的可信作用域',
  `ActorUserId` binary(16) NOT NULL COMMENT '实际操作人',
  `OperationKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'propose或accept或revoke',
  `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '本授权内操作人的请求幂等键',
  `RequestHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '包含动作及修订的规范请求摘要',
  `ResponseJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '首次成功响应原文；重放不读取后续状态',
  `ResultRevision` bigint NOT NULL COMMENT '首次成功响应修订',
  `ResultStatusKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '首次成功响应状态',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '收据提交时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_collaboration_grant_action_key` (`GrantId`,`ActorTenantScopeKey`,`ActorUserId`,`IdempotencyKey`),
  CONSTRAINT `ck_fn_workflow_collaboration_grant_action_state` CHECK (((`OperationKey` in (_utf8mb4'propose',_utf8mb4'accept',_utf8mb4'revoke')) and (`ResultRevision` > 0) and (`ResultStatusKey` in (_utf8mb4'proposed',_utf8mb4'active',_utf8mb4'revoked'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流授权同意撤销审计及稳定幂等响应';
CREATE TABLE `fn_workflow_collaboration_origin` (
  `Id` binary(16) NOT NULL COMMENT '本地实例UUID v7',
  `CallId` binary(16) NOT NULL COMMENT '共享调用准入身份',
  `RootInstanceId` binary(16) NOT NULL COMMENT '本地独立目标根',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信目标作用域',
  `Depth` int NOT NULL COMMENT '实际全局调用深度',
  PRIMARY KEY (`Id`),
  KEY `ix_fn_workflow_collaboration_origin_call` (`CallId`,`TenantScopeKey`),
  KEY `ix_fn_workflow_collaboration_origin_root` (`RootInstanceId`,`TenantScopeKey`),
  CONSTRAINT `ck_fn_workflow_collaboration_origin_depth` CHECK ((`Depth` between 1 and 8))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流目标和后代的真实协作来源';
CREATE TABLE `fn_workflow_connector_attempt` (
  `Id` binary(16) NOT NULL COMMENT '本次HTTP尝试UUID v7标识',
  `CallId` binary(16) NOT NULL COMMENT '本次尝试所属固定连接器激活',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '原激活可信租户作用域',
  `LeaseGeneration` bigint NOT NULL COMMENT '发起HTTP时固定的租约世代',
  `LeaseOwnerKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '发起HTTP的固定Worker身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '本次尝试固定请求摘要',
  `StatusKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'inflight在途或received已收到结果',
  `OutcomeKey` varchar(24) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '确定成功、拒绝、失败、可重试或未知结果',
  `ResponseJson` longtext COMMENT '有界原始响应，仅归本次尝试且不进入普通日志',
  `ResponseHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '有界响应的SHA256摘要',
  `HttpStatusCode` int DEFAULT NULL COMMENT '实际收到的HTTP状态码',
  `ErrorKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '无凭据和异常原文的稳定错误机器码',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '本次外部调用持久建立时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '收到本次结果的时间，可能晚于租约或实例取消',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_connector_attempt_lease` (`CallId`,`LeaseGeneration`),
  CONSTRAINT `ck_fn_workflow_connector_attempt_state` CHECK (((`LeaseGeneration` > 0) and (((`StatusKey` = _utf8mb4'inflight') and (`OutcomeKey` is null) and (`CompletedAtUtc` is null)) or ((`StatusKey` = _utf8mb4'received') and (`OutcomeKey` in (_utf8mb4'succeeded',_utf8mb4'rejected',_utf8mb4'failed',_utf8mb4'retryable',_utf8mb4'outcome_unknown')) and (`CompletedAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流连接器每次外部调用的不可变请求与迟到响应事实';
CREATE TABLE `fn_workflow_connector_call` (
  `Id` binary(16) NOT NULL COMMENT '复用连接器步骤的UUID v7激活标识及稳定业务幂等键',
  `InstanceId` binary(16) NOT NULL COMMENT '所属Workflow实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '激活时绑定的可信租户作用域',
  `NodeKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '不可变定义中的连接器节点键',
  `ContinuationNodeKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '结果接纳后才推进的固定后继节点键',
  `ConnectorKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '部署侧固定连接器键',
  `ConnectorVersion` int NOT NULL COMMENT '激活绑定的连接器配置版本',
  `ConnectorHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定连接器完整配置的SHA256摘要',
  `ModeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'sync同步等待或async耐久分发',
  `InputJson` longtext NOT NULL COMMENT '激活不可变表单输入快照',
  `InputHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原表单输入的SHA256摘要',
  `InputFormRevision` bigint NOT NULL COMMENT '固定输入所属主表单或分支修订号',
  `RequestJson` longtext NOT NULL COMMENT '按发布映射形成的最小请求体，不含凭据',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定业务请求体的SHA256摘要',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '激活所属分叉汇合身份',
  `ParallelBranchKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '激活所属稳定分支键',
  `StatusKey` varchar(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '分发、结果等待、接纳、拒绝、未知或取消状态',
  `CurrentAttemptId` binary(16) DEFAULT NULL COMMENT '当前HTTP尝试身份，读取时必须同时匹配本激活',
  `SelectedAttemptId` binary(16) DEFAULT NULL COMMENT '被接纳的固定响应尝试身份',
  `LeaseGeneration` bigint NOT NULL COMMENT 'HTTP分发或结果接纳的租约世代',
  `LeaseOwnerKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '当前Worker租约所有者',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '当前租约UTC截止时间',
  `AttemptCount` int NOT NULL COMMENT '已持久建立的HTTP尝试次数',
  `ApplyAttemptCount` int NOT NULL COMMENT '结果接纳准备的有界尝试次数',
  `LastErrorKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '激活当前稳定错误码，不含异常或凭据原文',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '首次分发或退避后下一次可执行时间',
  `CancelRequestedAtUtc` datetime(6) DEFAULT NULL COMMENT '取消请求时间，已在途副作用仍保留对账事实',
  `Revision` bigint NOT NULL COMMENT '激活当前状态的并发裁决修订号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '连接器激活创建时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '当前激活收敛时间',
  `AppliedFormRevision` bigint DEFAULT NULL COMMENT '结果接纳后的主表单或分支修订号',
  PRIMARY KEY (`Id`),
  KEY `fk_fn_workflow_connector_call_instance` (`InstanceId`),
  KEY `ix_fn_workflow_connector_call_due` (`StatusKey`,`DueAtUtc`,`Id`),
  KEY `ix_fn_workflow_connector_call_instance` (`TenantScopeKey`,`InstanceId`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `ck_fn_workflow_connector_call_lease` CHECK ((((`StatusKey` in (_ascii'dispatched',_ascii'applying')) and (`LeaseOwnerKey` is not null) and (`LeaseExpiresAtUtc` is not null)) or ((`StatusKey` not in (_ascii'dispatched',_ascii'applying')) and (`LeaseOwnerKey` is null) and (`LeaseExpiresAtUtc` is null)))),
  CONSTRAINT `ck_fn_workflow_connector_call_state` CHECK (((`StatusKey` in (_ascii'pending',_ascii'dispatched',_ascii'retryable',_ascii'result_ready',_ascii'applying',_ascii'applied',_ascii'outcome_unknown',_ascii'failed',_ascii'rejected',_ascii'cancelled')) and (`ModeKey` in (_ascii'sync',_ascii'async')) and (`ConnectorVersion` > 0) and (`InputFormRevision` > 0) and (`LeaseGeneration` >= 0) and (`AttemptCount` between 0 and 5) and (`Revision` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流受控连接器激活与当前分发接纳状态';
CREATE TABLE `fn_workflow_connector_resolution` (
  `Id` binary(16) NOT NULL COMMENT '对账操作UUID v7标识',
  `CallId` binary(16) NOT NULL COMMENT '被对账的原连接器激活',
  `InstanceId` binary(16) NOT NULL COMMENT '原激活所属实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户作用域',
  `ActorUserId` binary(16) NOT NULL COMMENT '具有精确对账权限的真实操作人',
  `ActionKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '闭合对账动作键',
  `AttemptId` binary(16) DEFAULT NULL COMMENT '接纳的真实原尝试标识',
  `EvidenceReference` varchar(256) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci DEFAULT NULL COMMENT '人工核对的凭据或工单引用',
  `Reason` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci NOT NULL COMMENT '操作人明确填写的对账理由',
  `IdempotencyKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '同活动同操作人的语义幂等键',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '规范对账请求SHA256摘要',
  `ResponseJson` longtext NOT NULL COMMENT '首次已提交对账响应快照',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '首次对账提交时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_connector_resolution_request` (`TenantScopeKey`,`CallId`,`ActorUserId`,`IdempotencyKey`),
  KEY `fk_fn_workflow_connector_resolution_call` (`CallId`),
  KEY `fk_fn_workflow_connector_resolution_instance` (`InstanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流连接器人工对账证据与不可变首次操作回执';
CREATE TABLE `fn_workflow_countersign_chain` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) NOT NULL COMMENT '流程步骤标识',
  `OriginTodoId` binary(16) NOT NULL COMMENT '发起加签的原待办标识',
  `DirectionKey` varchar(16) NOT NULL COMMENT '加签方向键',
  `StatusKey` varchar(16) NOT NULL COMMENT '加签链状态键',
  `CreatedByUserId` binary(16) NOT NULL COMMENT '发起加签的用户标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `ActiveOriginKey` binary(16) GENERATED ALWAYS AS ((case when (`StatusKey` = _utf8mb4'active') then `OriginTodoId` else NULL end)) STORED COMMENT '活动加签链占用键',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_countersign_chain_ActiveOrigin` (`ActiveOriginKey`),
  KEY `FK_fn_workflow_countersign_chain_Instance` (`InstanceId`),
  KEY `FK_fn_workflow_countersign_chain_Step` (`StepId`),
  KEY `FK_fn_workflow_countersign_chain_OriginTodo` (`OriginTodoId`),
  CONSTRAINT `CK_fn_workflow_countersign_chain_Direction` CHECK ((`DirectionKey` in (_utf8mb4'before',_utf8mb4'after'))),
  CONSTRAINT `CK_fn_workflow_countersign_chain_Status` CHECK ((`StatusKey` in (_utf8mb4'active',_utf8mb4'completed',_utf8mb4'cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流加签链表';
CREATE TABLE `fn_workflow_countersign_item` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ChainId` binary(16) NOT NULL COMMENT '所属加签链标识',
  `SequenceNo` int NOT NULL COMMENT '加签顺序号',
  `AssigneeUserId` binary(16) NOT NULL COMMENT '加签办理人标识',
  `TodoId` binary(16) DEFAULT NULL COMMENT '关联待办标识',
  `StatusKey` varchar(16) NOT NULL COMMENT '加签项状态键',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_workflow_countersign_item_Chain_Sequence` (`ChainId`,`SequenceNo`),
  UNIQUE KEY `UX_fn_workflow_countersign_item_Todo` (`TodoId`),
  KEY `IX_fn_workflow_countersign_item_Chain_Status` (`ChainId`,`StatusKey`,`SequenceNo`),
  CONSTRAINT `CK_fn_workflow_countersign_item_Sequence` CHECK ((`SequenceNo` > 0)),
  CONSTRAINT `CK_fn_workflow_countersign_item_Status` CHECK ((`StatusKey` in (_utf8mb4'pending',_utf8mb4'active',_utf8mb4'completed',_utf8mb4'cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流加签项表';
CREATE TABLE `fn_workflow_definition` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `DefinitionKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '流程定义稳定键',
  `DraftId` binary(16) DEFAULT NULL COMMENT '当前草稿标识',
  `LatestPublishedVersionId` binary(16) DEFAULT NULL COMMENT '最新已发布版本标识',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `Version` bigint NOT NULL DEFAULT '1' COMMENT '乐观并发版本号',
  `BusinessTitleTemplate` varchar(256) DEFAULT NULL,
  `StatusKey` varchar(16) NOT NULL DEFAULT 'active',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_definition_Scope_DefinitionKey` (`TenantScopeKey`,`DefinitionKey`),
  CONSTRAINT `CK_fn_workflow_definition_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant'))),
  CONSTRAINT `CK_fn_workflow_definition_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'active',_utf8mb4'disabled',_utf8mb4'archived'))),
  CONSTRAINT `CK_fn_workflow_definition_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流定义表';
CREATE TABLE `fn_workflow_definition_draft` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DefinitionId` binary(16) NOT NULL COMMENT '流程定义标识',
  `DraftJson` longtext NOT NULL COMMENT '流程定义草稿(JSON)',
  `DraftRevision` bigint NOT NULL COMMENT '草稿修订号',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容哈希',
  `UpdatedById` binary(16) NOT NULL COMMENT '更新人标识',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_definition_draft_DefinitionId` (`DefinitionId`),
  CONSTRAINT `CK_fn_workflow_definition_draft_Revision` CHECK ((`DraftRevision` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流定义草稿表';
CREATE TABLE `fn_workflow_definition_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `DefinitionId` binary(16) NOT NULL COMMENT '流程定义标识',
  `FormVersionId` binary(16) NOT NULL COMMENT '固定绑定的表单版本标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `SchemaVersion` int NOT NULL COMMENT '结构版本',
  `CanonicalJson` longtext NOT NULL COMMENT '规范化流程定义(JSON)',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容哈希',
  `PublishedById` binary(16) NOT NULL COMMENT '发布人标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  `BusinessTitleTemplate` varchar(256) DEFAULT NULL,
  `PublicationTitleHash` binary(32) GENERATED ALWAYS AS (unhex(sha2(coalesce(`BusinessTitleTemplate`,_utf8mb4''),256))) STORED COMMENT '发布标题原文摘要',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_definition_version_Definition_Number` (`DefinitionId`,`VersionNumber`),
  UNIQUE KEY `UX_fn_workflow_definition_version_Publication` (`DefinitionId`,`ContentHash`,`FormVersionId`,`PublicationTitleHash`),
  KEY `FK_fn_workflow_definition_version_FormVersion` (`FormVersionId`),
  CONSTRAINT `CK_fn_workflow_definition_version_Number` CHECK ((`VersionNumber` > 0)),
  CONSTRAINT `CK_fn_workflow_definition_version_Schema` CHECK ((`SchemaVersion` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流定义发布版本表';
CREATE TABLE `fn_workflow_delay` (
  `Id` binary(16) NOT NULL COMMENT '复用延时激活步骤的UUID v7标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属Workflow实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '激活时的可信租户作用域',
  `NodeKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '发布版本中的延时节点键',
  `ContinuationNodeKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '等待结束后才解析的固定后继节点键',
  `InputJson` longtext NOT NULL COMMENT '本次激活不可变表单输入快照',
  `InputHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定输入的SHA256摘要',
  `InputFormRevision` bigint NOT NULL COMMENT '输入所属主表单或分支修订号',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '本次激活所属分叉汇合身份',
  `ParallelBranchKey` varchar(128) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '本次激活所属稳定分支键',
  `ModeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'relative墙钟时长或absolute绝对时间',
  `TimeZoneKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '配置原时区标识，绝对输入必须另带明确偏移',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '已解析的UTC唤醒时间',
  `RemainingMilliseconds` bigint DEFAULT NULL COMMENT '暂停时冻结的非负相对等待毫秒数',
  `PausedAtUtc` datetime(6) DEFAULT NULL COMMENT '相对等待最近暂停时间，绝对时间不平移',
  `StatusKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT 'waiting等待、fired已唤醒或cancelled已取消',
  `Revision` bigint NOT NULL COMMENT '唤醒与暂停恢复并发裁决修订号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '激活创建时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '唤醒或取消完成时间',
  `CalendarVersionId` binary(16) DEFAULT NULL COMMENT '本次工作时长等待固定的日历版本',
  `CalendarHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '本次工作日历快照摘要',
  `CalendarJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin COMMENT '本次激活固定的日历及原时区规则快照',
  PRIMARY KEY (`Id`),
  KEY `fk_fn_workflow_delay_instance` (`InstanceId`),
  KEY `ix_fn_workflow_delay_due` (`StatusKey`,`DueAtUtc`,`Id`),
  KEY `fk_fn_workflow_delay_calendar_version` (`CalendarVersionId`),
  CONSTRAINT `ck_fn_workflow_delay_calendar` CHECK ((((`ModeKey` = _ascii'working') and (`CalendarVersionId` is not null) and (`CalendarHash` is not null) and (char_length(`CalendarHash`) = 64) and (`CalendarJson` is not null) and json_valid(`CalendarJson`)) or ((`ModeKey` in (_ascii'relative',_ascii'absolute')) and (`CalendarVersionId` is null) and (`CalendarHash` is null) and (`CalendarJson` is null)))),
  CONSTRAINT `ck_fn_workflow_delay_pause` CHECK ((((`PausedAtUtc` is null) and (`RemainingMilliseconds` is null)) or ((`ModeKey` in (_ascii'relative',_ascii'working')) and (`PausedAtUtc` is not null) and (`RemainingMilliseconds` between 0 and 31622400000)))),
  CONSTRAINT `ck_fn_workflow_delay_state` CHECK (((`StatusKey` in (_ascii'waiting',_ascii'fired',_ascii'cancelled')) and (`ModeKey` in (_ascii'relative',_ascii'absolute',_ascii'working')) and (`Revision` > 0) and (`InputFormRevision` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流耐久延时激活事实，唤醒与后继续办原子收敛';
CREATE TABLE `fn_workflow_domain_audit` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `InstanceId` binary(16) DEFAULT NULL COMMENT '流程实例标识',
  `OperationKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作键',
  `ActorUserId` binary(16) DEFAULT NULL COMMENT '操作者用户标识；NULL 表示系统操作',
  `ResourceTypeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '资源类型键',
  `ResourceId` binary(16) NOT NULL COMMENT '资源标识',
  `OutcomeKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '操作结果键',
  `DetailJson` longtext COMMENT '审计详情(JSON)',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `FK_fn_workflow_domain_audit_Instance` (`InstanceId`),
  KEY `IX_fn_workflow_domain_audit_Resource` (`ResourceTypeKey`,`ResourceId`,`CreatedAtUtc`),
  `ActorRulePublic` TINYINT GENERATED ALWAYS AS ((`ActorUserId` is not null) or ((`OperationKey` in (_utf8mb4'assignee.handle',_utf8mb4'activity.execute')) and (`ResourceTypeKey` = _utf8mb4'step')) or ((`OperationKey` = _utf8mb4'instance.cancel') and (`ResourceTypeKey` = _utf8mb4'instance') and (json_extract(`DetailJson`,_utf8mb4'$.sourceKey') is not null) and (json_unquote(json_extract(`DetailJson`,_utf8mb4'$.sourceKey')) = _utf8mb4'parent_subprocess') and (json_extract(`DetailJson`,_utf8mb4'$.parentInstanceId') is not null) and (json_extract(`DetailJson`,_utf8mb4'$.parentStepId') is not null) and (json_type(json_extract(`DetailJson`,_utf8mb4'$.parentInstanceId')) = _utf8mb4'STRING') and (json_type(json_extract(`DetailJson`,_utf8mb4'$.parentStepId')) = _utf8mb4'STRING')) or ((`OperationKey` in (_utf8mb4'instance.start',_utf8mb4'instance.cancel')) and (`ResourceTypeKey` = _utf8mb4'instance') and (json_extract(`DetailJson`,_utf8mb4'$.sourceKey') is not null) and (((`OperationKey` = _utf8mb4'instance.start') and (json_unquote(json_extract(`DetailJson`,_utf8mb4'$.sourceKey')) = _utf8mb4'collaboration_relay')) or ((`OperationKey` = _utf8mb4'instance.cancel') and (json_unquote(json_extract(`DetailJson`,_utf8mb4'$.sourceKey')) = _utf8mb4'collaboration_cancel'))) and (json_extract(`DetailJson`,_utf8mb4'$.callId') is not null) and (json_extract(`DetailJson`,_utf8mb4'$.starterUserId') is not null) and (json_type(json_extract(`DetailJson`,_utf8mb4'$.callId')) = _utf8mb4'STRING') and (json_type(json_extract(`DetailJson`,_utf8mb4'$.starterUserId')) = _utf8mb4'STRING') and regexp_like(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.callId')),_utf8mb4'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$') and regexp_like(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.starterUserId')),_utf8mb4'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$'))) STORED,
  `ActorRuleWorker` TINYINT GENERATED ALWAYS AS (((`ResourceTypeKey` = _utf8mb4'recovery_task') and (`InstanceId` is not null) and (`OperationKey` in (_utf8mb4'recovery.expired_lease',_utf8mb4'recovery.stuck_instance',_utf8mb4'recovery.incomplete_step')) and (json_valid(`DetailJson`) = 1) and (json_extract(`DetailJson`,_utf8mb4'$.sourceKey') is not null) and (json_unquote(json_extract(`DetailJson`,_utf8mb4'$.sourceKey')) = _utf8mb4'recovery_worker') and (json_extract(`DetailJson`,_utf8mb4'$.taskId') is not null) and (json_type(json_extract(`DetailJson`,_utf8mb4'$.taskId')) = _utf8mb4'STRING') and (unhex(replace(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.taskId')),_utf8mb4'-',_utf8mb4'')) is not null) and (unhex(replace(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.taskId')),_utf8mb4'-',_utf8mb4'')) = `ResourceId`) and (json_extract(`DetailJson`,_utf8mb4'$.instanceId') is not null) and (json_type(json_extract(`DetailJson`,_utf8mb4'$.instanceId')) = _utf8mb4'STRING') and (unhex(replace(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.instanceId')),_utf8mb4'-',_utf8mb4'')) is not null) and (unhex(replace(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.instanceId')),_utf8mb4'-',_utf8mb4'')) = `InstanceId`) and (json_extract(`DetailJson`,_utf8mb4'$.kindKey') is not null) and (`OperationKey` = concat(_utf8mb4'recovery.',json_unquote(json_extract(`DetailJson`,_utf8mb4'$.kindKey')))) and (json_extract(`DetailJson`,_utf8mb4'$.leaseGeneration') is not null) and (char_length(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.leaseGeneration'))) <= 10) and regexp_like(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.leaseGeneration')),_utf8mb4'^[0-9]+$') and (cast(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.leaseGeneration')) as unsigned) between 1 and 2147483647) and (json_extract(`DetailJson`,_utf8mb4'$.attempt') is not null) and (char_length(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.attempt'))) <= 10) and regexp_like(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.attempt')),_utf8mb4'^[0-9]+$') and (cast(json_unquote(json_extract(`DetailJson`,_utf8mb4'$.attempt')) as unsigned) between 1 and 2147483647)) or ((`OperationKey` = _utf8mb4'vote.deadline') and (`ResourceTypeKey` = _utf8mb4'step') and (`InstanceId` is not null) and (json_valid(`DetailJson`) = 1) and (json_extract(`DetailJson`,_utf8mb4'$.sourceKey') is not null) and (json_type(json_extract(`DetailJson`,_utf8mb4'$.sourceKey')) = _utf8mb4'STRING') and (json_unquote(json_extract(`DetailJson`,_utf8mb4'$.sourceKey')) = _utf8mb4'server-deadline'))) STORED,
  CONSTRAINT `ck_fn_workflow_domain_audit_actor` CHECK (`ActorRulePublic` OR `ActorRuleWorker`),
  CONSTRAINT `CK_fn_workflow_domain_audit_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流领域审计表';
CREATE TABLE `fn_workflow_exec_budget` (
  `InstanceId` binary(16) NOT NULL COMMENT '复用应用端UUID v7实例身份',
  `Granted` int NOT NULL COMMENT '由父项预留或普通根默认分配的总额',
  `Reserved` int NOT NULL COMMENT '已预留给所有子项的总额；取消不自动返还',
  `Revision` bigint NOT NULL COMMENT '预算乐观并发修订',
  PRIMARY KEY (`InstanceId`),
  CONSTRAINT `ck_fn_workflow_exec_budget_state` CHECK (((`Granted` between 2 and 4096) and (`Reserved` between 0 and `Granted`) and (`Revision` > 0)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流根及子根的层级活动额度；子额度不重复分配';
CREATE TABLE `fn_workflow_execution_epoch` (
  `Id` binary(16) NOT NULL COMMENT '执行代次UUID v7；初始代次复用根UUID',
  `InstanceId` binary(16) NOT NULL COMMENT '实际根实例身份',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '根实例可信作用域',
  `ParentEpochId` binary(16) DEFAULT NULL COMMENT '外层真实代次；初始代次为空',
  `ParentInstanceId` binary(16) GENERATED ALWAYS AS (IF(`ParentEpochId` IS NULL,NULL,`InstanceId`)) STORED COMMENT '同实例父代次外键',
  `CauseStepId` binary(16) DEFAULT NULL COMMENT '产生新代次的实际因果步骤',
  `RegionKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '编译固定的执行区域键；初始为root',
  `IterationNumber` int NOT NULL COMMENT '区域内固化迭代序号；初始为零',
  `Depth` int NOT NULL COMMENT '有界嵌套深度；初始为零',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '活动或已关闭；暂停不关闭',
  `Revision` bigint NOT NULL COMMENT '乐观并发修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '代次创建UTC时间',
  `ClosedAtUtc` datetime(6) DEFAULT NULL COMMENT '代次关闭UTC时间；存量缺时间时为迁移观察时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_execution_epoch_instance` (`Id`,`InstanceId`),
  UNIQUE KEY `ux_fn_workflow_execution_epoch_iteration` (`ParentEpochId`,`RegionKey`,`IterationNumber`),
  UNIQUE KEY `ux_fn_workflow_execution_epoch_cause` (`CauseStepId`),
  KEY `ix_fn_workflow_execution_epoch_instance` (`InstanceId`,`TenantScopeKey`,`StatusKey`,`Id`),
  KEY `fk_fn_workflow_execution_epoch_parent` (`ParentEpochId`,`ParentInstanceId`),
  KEY `fk_fn_workflow_execution_epoch_cause` (`CauseStepId`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_execution_epoch_state` CHECK (((`Revision` > 0) and (((`StatusKey` = _utf8mb4'active') and (`ClosedAtUtc` is null)) or ((`StatusKey` = _utf8mb4'closed') and (`ClosedAtUtc` is not null))) and (((`Id` = `InstanceId`) and (`ParentEpochId` is null) and (`CauseStepId` is null) and (`RegionKey` = _utf8mb4'root') and (`IterationNumber` = 0) and (`Depth` = 0)) or ((`Id` <> `InstanceId`) and (`ParentEpochId` is not null) and (`CauseStepId` is not null) and (`IterationNumber` between 1 and 32) and (`Depth` between 1 and 8)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流真实执行代次与区域因果身份；租约不能替代代次';
CREATE TABLE `fn_workflow_execution_log` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) DEFAULT NULL COMMENT '流程步骤标识',
  `TransitionKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态迁移键',
  `FromStatusKey` varchar(24) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '迁移前状态键',
  `ToStatusKey` varchar(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '迁移后状态键',
  `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '幂等键',
  `Summary` varchar(1024) DEFAULT NULL COMMENT '执行摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CorrelationJson` varchar(2048) DEFAULT NULL COMMENT '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP',
  PRIMARY KEY (`Id`),
  KEY `FK_fn_workflow_execution_log_Step` (`StepId`),
  KEY `IX_fn_workflow_execution_log_Instance_Created` (`InstanceId`,`CreatedAtUtc`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流执行日志表';
CREATE TABLE `fn_workflow_file_read_reference` (
  `Id` binary(16) NOT NULL COMMENT '本地附件历史引用身份',
  `InstanceId` binary(16) NOT NULL COMMENT '本作用域真实实例',
  `CallId` binary(16) NOT NULL COMMENT '固定协作调用身份',
  `TenantScopeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '本地可信作用域',
  `CapabilityId` binary(16) NOT NULL COMMENT 'Files不透明能力，不是外租户FileId',
  `DirectionKey` varchar(8) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '原input或result方向',
  `CapabilityFieldKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '原始能力接收字段',
  `OriginalFileName` varchar(255) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '安全下载名快照',
  `ContentType` varchar(128) COLLATE utf8mb4_unicode_ci NOT NULL COMMENT '内容类型快照',
  `SizeBytes` bigint NOT NULL COMMENT '实际字节数快照',
  `ContentHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '固定内容摘要',
  `ExpiresAtUtc` datetime(6) NOT NULL COMMENT '读取期限UTC',
  PRIMARY KEY (`Id`),
  KEY `ix_fn_workflow_file_read_reference_instance` (`TenantScopeKey`,`InstanceId`,`CapabilityId`),
  KEY `fk_fn_workflow_file_read_reference_instance` (`InstanceId`),
  KEY `fk_fn_workflow_file_read_reference_call` (`CallId`),
  CONSTRAINT `ck_fn_workflow_file_read_reference_state` CHECK (((`SizeBytes` > 0) and (`DirectionKey` in (_utf8mb4'input',_utf8mb4'result'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='本作用域Workflow附件的不透明能力引用，无外租户原文件身份';
CREATE TABLE `fn_workflow_fork_context` (
  `ParallelJoinId` binary(16) NOT NULL COMMENT '分叉激活标识',
  `ParentParallelJoinId` binary(16) DEFAULT NULL COMMENT '父分叉激活标识',
  `ParentBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '父分支稳定键',
  PRIMARY KEY (`ParallelJoinId`),
  KEY `fk_fn_workflow_fork_context_parent` (`ParentParallelJoinId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流分叉激活所属执行范围';
CREATE TABLE `fn_workflow_form_definition` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `FormKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '表单稳定键',
  `DraftSchemaJson` longtext NOT NULL COMMENT '表单草稿结构(JSON)',
  `DraftRevision` bigint NOT NULL COMMENT '草稿修订号',
  `LatestPublishedVersionId` binary(16) DEFAULT NULL COMMENT '最新已发布版本标识',
  `CreatedById` binary(16) NOT NULL COMMENT '创建人标识',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) DEFAULT NULL COMMENT '更新时间(UTC)',
  `StatusKey` varchar(16) NOT NULL DEFAULT 'active',
  `Version` bigint NOT NULL DEFAULT '1',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_form_definition_Scope_FormKey` (`TenantScopeKey`,`FormKey`),
  CONSTRAINT `CK_fn_workflow_form_definition_Revision` CHECK ((`DraftRevision` > 0)),
  CONSTRAINT `CK_fn_workflow_form_definition_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant'))),
  CONSTRAINT `CK_fn_workflow_form_definition_StatusKey` CHECK ((`StatusKey` in (_utf8mb4'active',_utf8mb4'disabled',_utf8mb4'archived'))),
  CONSTRAINT `CK_fn_workflow_form_definition_Version` CHECK ((`Version` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流表单定义表';
CREATE TABLE `fn_workflow_form_design_asset` (
  `FormId` binary(16) NOT NULL COMMENT '表单定义标识',
  `TenantScopeKey` varchar(64) NOT NULL COMMENT '可信作用域键',
  `SourceCommit` varchar(40) NOT NULL COMMENT '固定上游源码提交',
  `FormatVersion` int NOT NULL COMMENT '原版 JSON 格式版本',
  `DesignerJson` longtext NOT NULL COMMENT '完整原版设计 JSON',
  `ContentHash` varchar(64) NOT NULL COMMENT '完整设计内容 SHA256',
  PRIMARY KEY (`FormId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流完整原版设计草稿资产';
CREATE TABLE `fn_workflow_form_design_snapshot` (
  `FormVersionId` binary(16) NOT NULL COMMENT '不可变表单版本标识',
  `SourceCommit` varchar(40) NOT NULL COMMENT '固定上游源码提交',
  `FormatVersion` int NOT NULL COMMENT '设计 JSON 格式版本',
  `DesignerJson` longtext NOT NULL COMMENT '完整不可变设计 JSON',
  `DesignHash` varchar(64) NOT NULL COMMENT '设计内容摘要',
  `RuntimeVersion` varchar(64) NOT NULL COMMENT '实际渲染产物 SHA256',
  `BindingJson` longtext NOT NULL COMMENT '发布时固化的组件绑定及运行目标',
  PRIMARY KEY (`FormVersionId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流不可变原版设计发布快照';
CREATE TABLE `fn_workflow_form_submission` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `FormVersionId` binary(16) NOT NULL COMMENT '表单版本标识',
  `SubmissionJson` longtext NOT NULL COMMENT '表单提交数据(JSON)',
  `DataClassificationSummary` varchar(512) NOT NULL COMMENT '数据分级摘要',
  `Revision` bigint NOT NULL COMMENT '修订号',
  `UpdatedById` binary(16) NOT NULL COMMENT '更新人标识',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_form_submission_Instance` (`InstanceId`),
  KEY `FK_fn_workflow_form_submission_FormVersion` (`FormVersionId`),
  CONSTRAINT `CK_fn_workflow_form_submission_Revision` CHECK ((`Revision` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流表单提交表';
CREATE TABLE `fn_workflow_form_submission_attachment` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `SubmissionId` binary(16) NOT NULL COMMENT '表单提交标识',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `FieldKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '字段键',
  `FileId` binary(16) NOT NULL COMMENT '附件文件标识',
  `TenantScopeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域键',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `ClaimReferenceId` binary(16) NOT NULL COMMENT 'Files 引用预留的明确归属身份',
  `OwnerResourceId` binary(16) DEFAULT NULL COMMENT '租户文件所属资源身份，Host 文件为空',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_form_submission_attachment_SubmissionFieldFile` (`SubmissionId`,`FieldKey`,`FileId`),
  KEY `FK_fn_workflow_form_submission_attachment_Instance` (`InstanceId`),
  KEY `IX_fn_workflow_form_submission_attachment_SubmissionId` (`SubmissionId`),
  KEY `IX_fn_workflow_form_submission_attachment_FileId` (`FileId`),
  KEY `ix_fn_workflow_form_submission_attachment_claim` (`ClaimReferenceId`,`FileId`,`TenantScopeKey`),
  KEY `ix_fn_workflow_form_submission_attachment_file_owner` (`FileId`,`TenantScopeKey`,`InstanceId`,`OwnerResourceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流表单提交附件投影表';
CREATE TABLE `fn_workflow_form_version` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `FormDefinitionId` binary(16) NOT NULL COMMENT '表单定义标识',
  `VersionNumber` int NOT NULL COMMENT '版本号',
  `SchemaVersion` int NOT NULL COMMENT '结构版本',
  `AdapterVersion` int NOT NULL COMMENT '表单适配器版本',
  `ComponentCatalogVersion` int NOT NULL COMMENT '组件目录版本',
  `FormSchemaJson` longtext NOT NULL COMMENT '表单结构(JSON)',
  `WebRenderSchemaJson` longtext NOT NULL COMMENT 'Web 渲染结构(JSON)',
  `ContentHash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '内容哈希',
  `PublishedById` binary(16) NOT NULL COMMENT '发布人标识',
  `PublishedAtUtc` datetime(6) NOT NULL COMMENT '发布时间(UTC)',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_form_version_Definition_Number` (`FormDefinitionId`,`VersionNumber`),
  UNIQUE KEY `UX_fn_workflow_form_version_Definition_Hash` (`FormDefinitionId`,`ContentHash`),
  CONSTRAINT `CK_fn_workflow_form_version_Number` CHECK ((`VersionNumber` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流表单发布版本表';
CREATE TABLE `fn_workflow_instance` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识；NULL 表示 Host 级',
  `ScopeKey` varchar(16) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `DefinitionVersionId` binary(16) NOT NULL COMMENT '流程定义版本标识',
  `FormVersionId` binary(16) DEFAULT NULL COMMENT '表单版本标识',
  `BusinessType` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务对象类型',
  `BusinessId` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '业务对象标识',
  `StatusKey` varchar(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态键',
  `Revision` bigint NOT NULL COMMENT '修订号',
  `StartedById` binary(16) NOT NULL COMMENT '发起人标识',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '开始时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `CancelledById` binary(16) DEFAULT NULL COMMENT '取消人标识',
  `CancelledAtUtc` datetime(6) DEFAULT NULL COMMENT '取消时间(UTC)',
  `CancellationReason` varchar(512) DEFAULT NULL COMMENT '取消原因',
  `LeaseOwnerKey` varchar(128) DEFAULT NULL COMMENT '执行租约持有者键',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间(UTC)',
  `ActiveBusinessKey` varchar(258) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin GENERATED ALWAYS AS ((case when (`StatusKey` in (_ascii'active',_ascii'suspended')) then concat(`TenantScopeKey`,_utf8mb4'|',`BusinessType`,_utf8mb4'|',`BusinessId`) else NULL end)) STORED COMMENT '占用中的实例业务唯一键',
  `BusinessTitle` varchar(256) DEFAULT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_instance_version` (`Id`,`DefinitionVersionId`),
  UNIQUE KEY `UX_fn_workflow_instance_ActiveBusinessKey` (`ActiveBusinessKey`),
  KEY `FK_fn_workflow_instance_DefinitionVersion` (`DefinitionVersionId`),
  KEY `FK_fn_workflow_instance_FormVersion` (`FormVersionId`),
  KEY `IX_fn_workflow_instance_Scope_Status` (`TenantScopeKey`,`StatusKey`,`StartedAtUtc`),
  KEY `IX_fn_workflow_instance_Scope_StartedBy` (`TenantScopeKey`,`StartedById`,`StartedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_workflow_instance_Revision` CHECK ((`Revision` > 0)),
  CONSTRAINT `CK_fn_workflow_instance_ScopeKey` CHECK ((`ScopeKey` in (_ascii'host',_ascii'tenant'))),
  CONSTRAINT `CK_fn_workflow_instance_Status` CHECK ((`StatusKey` in (_ascii'active',_ascii'completed',_ascii'rejected',_ascii'cancelled',_ascii'suspended')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流实例表';
CREATE TABLE `fn_workflow_manual_reminder` (
  `Id` binary(16) NOT NULL COMMENT '催办请求及实际动作标识',
  `InstanceId` binary(16) NOT NULL COMMENT '可信流程实例标识',
  `StepId` binary(16) NOT NULL COMMENT '实际活动步骤标识，交接不能重置催办预算',
  `RequestedByUserId` binary(16) NOT NULL COMMENT '实际发起催办的流程发起人',
  `InstanceRevision` bigint NOT NULL COMMENT '受理时的实例修订号，知会不推进流程',
  `StepRevision` bigint NOT NULL COMMENT '受理时的实际步骤修订号',
  `ManualSequence` int NOT NULL COMMENT '同一步骤从一开始的独立人工催办序号',
  `RecipientCount` int NOT NULL COMMENT '本次真实活动待办收件人数',
  `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '实例内固定请求身份',
  `RequestHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '规范请求的SHA256摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '服务端UTC受理时间，不修改自动SLA计数',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_manual_reminder_request` (`InstanceId`,`IdempotencyKey`),
  UNIQUE KEY `uq_fn_workflow_manual_reminder_sequence` (`StepId`,`ManualSequence`),
  KEY `ix_fn_workflow_manual_reminder_step_time` (`InstanceId`,`StepId`,`CreatedAtUtc`),
  CONSTRAINT `ck_fn_workflow_manual_reminder_bounds` CHECK (((`InstanceRevision` >= 1) and (`StepRevision` >= 1) and (`ManualSequence` between 1 and 20) and (`RecipientCount` between 1 and 20))),
  CONSTRAINT `ck_fn_workflow_manual_reminder_request` CHECK (((char_length(trim(`IdempotencyKey`)) between 1 and 128) and (char_length(`RequestHash`) = 64)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流手动催办请求与首次回执；独立于自动SLA提醒预算';
CREATE TABLE `fn_workflow_parallel_branch_arrival` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `ParallelJoinId` binary(16) NOT NULL COMMENT '所属汇合状态标识',
  `BranchKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '稳定分支键',
  `ArrivedAtUtc` datetime(6) NOT NULL COMMENT '到达汇合时间(UTC)',
  `SourceStepId` binary(16) DEFAULT NULL COMMENT '该次分支到达的真实来源步骤；旧记录缺少证明时为空',
  `InstanceId` binary(16) NOT NULL COMMENT '从真实分叉回填的根实例身份',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UQ_fn_workflow_parallel_branch_arrival_Join_Branch` (`ParallelJoinId`,`BranchKey`),
  KEY `fk_fn_workflow_parallel_branch_arrival_source` (`SourceStepId`,`InstanceId`),
  KEY `fk_fn_workflow_parallel_branch_arrival_root_join` (`ParallelJoinId`,`InstanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流并行分支到达事实表';
CREATE TABLE `fn_workflow_parallel_join` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `ForkNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '分叉节点键',
  `JoinNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '汇合节点键',
  `GatewayTypeKey` varchar(16) NOT NULL DEFAULT 'parallel' COMMENT '网关类型键：parallel 或 inclusive',
  `RequiredBranchCount` int NOT NULL COMMENT '需要到达汇合的分支总数',
  `ArrivedBranchCount` int NOT NULL COMMENT '已到达汇合的分支数',
  `StatusKey` varchar(16) NOT NULL COMMENT '汇合状态键',
  `Revision` bigint NOT NULL COMMENT '乐观并发修订号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '汇合完成时间(UTC)',
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '真实分叉执行代次；Id即该次ForkActivationId，旧到达不得跨代次',
  `ForkStepId` binary(16) DEFAULT NULL COMMENT '该次实际分叉步骤；旧记录缺少证明时为空',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_parallel_join_instance` (`Id`,`InstanceId`),
  KEY `IX_fn_workflow_parallel_join_Instance_Status` (`InstanceId`,`StatusKey`),
  KEY `fk_fn_workflow_parallel_join_epoch` (`ExecutionEpochId`,`InstanceId`),
  KEY `ix_fn_workflow_parallel_join_epoch` (`InstanceId`,`ExecutionEpochId`,`StatusKey`,`Id`),
  KEY `fk_fn_workflow_parallel_join_fork_step` (`ForkStepId`,`InstanceId`),
  CONSTRAINT `CK_fn_workflow_parallel_join_ArrivedBranchCount` CHECK (((`ArrivedBranchCount` >= 0) and (`ArrivedBranchCount` <= `RequiredBranchCount`))),
  CONSTRAINT `CK_fn_workflow_parallel_join_GatewayTypeKey` CHECK ((`GatewayTypeKey` in (_utf8mb4'parallel',_utf8mb4'inclusive'))),
  CONSTRAINT `CK_fn_workflow_parallel_join_RequiredBranchCount` CHECK (((`RequiredBranchCount` >= 1) and (`RequiredBranchCount` <= 8))),
  CONSTRAINT `CK_fn_workflow_parallel_join_Revision` CHECK ((`Revision` > 0)),
  CONSTRAINT `CK_fn_workflow_parallel_join_Status` CHECK ((`StatusKey` in (_utf8mb4'waiting',_utf8mb4'completed',_utf8mb4'cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流并行汇合状态表';
CREATE TABLE `fn_workflow_recovery_task` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `TenantId` binary(16) DEFAULT NULL COMMENT '租户标识',
  `ScopeKey` varchar(16) NOT NULL COMMENT '作用域键',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '租户作用域唯一键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) DEFAULT NULL COMMENT '流程步骤标识',
  `KindKey` varchar(32) NOT NULL COMMENT '恢复种类键',
  `StatusKey` varchar(24) NOT NULL COMMENT '恢复任务状态键',
  `AttemptCount` int NOT NULL COMMENT '已尝试次数',
  `Revision` bigint NOT NULL COMMENT '修订号',
  `LeaseOwnerKey` varchar(128) DEFAULT NULL COMMENT '执行租约持有者键',
  `LeaseExpiresAtUtc` datetime(6) DEFAULT NULL COMMENT '租约过期时间(UTC)',
  `LeaseGeneration` int NOT NULL COMMENT '租约世代',
  `NextAttemptAtUtc` datetime(6) DEFAULT NULL COMMENT '下次尝试时间(UTC)',
  `LastError` varchar(512) DEFAULT NULL COMMENT '最后错误摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建时间(UTC)',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新时间(UTC)',
  `OpenOccupancyKey` varchar(200) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin GENERATED ALWAYS AS ((case when (`StatusKey` in (_utf8mb4'pending',_utf8mb4'failed',_utf8mb4'dead_lettered')) then concat(`TenantScopeKey`,_utf8mb4'|',hex(`InstanceId`),_utf8mb4'|',`KindKey`,_utf8mb4'|',ifnull(hex(`StepId`),_utf8mb4'NONE')) else NULL end)) STORED COMMENT '未关闭恢复任务占用键',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_recovery_task_OpenOccupancy` (`OpenOccupancyKey`),
  KEY `FK_fn_workflow_recovery_task_Instance` (`InstanceId`),
  KEY `FK_fn_workflow_recovery_task_Step` (`StepId`),
  KEY `IX_fn_workflow_recovery_task_Claim` (`StatusKey`,`NextAttemptAtUtc`,`CreatedAtUtc`,`Id`),
  CONSTRAINT `CK_fn_workflow_recovery_task_Attempt` CHECK ((`AttemptCount` >= 0)),
  CONSTRAINT `CK_fn_workflow_recovery_task_Generation` CHECK ((`LeaseGeneration` >= 0)),
  CONSTRAINT `CK_fn_workflow_recovery_task_Kind` CHECK ((`KindKey` in (_utf8mb4'expired_lease',_utf8mb4'stuck_instance',_utf8mb4'incomplete_step'))),
  CONSTRAINT `CK_fn_workflow_recovery_task_Revision` CHECK ((`Revision` > 0)),
  CONSTRAINT `CK_fn_workflow_recovery_task_ScopeKey` CHECK ((`ScopeKey` in (_utf8mb4'host',_utf8mb4'tenant'))),
  CONSTRAINT `CK_fn_workflow_recovery_task_Status` CHECK ((`StatusKey` in (_utf8mb4'pending',_utf8mb4'succeeded',_utf8mb4'failed',_utf8mb4'dead_lettered',_utf8mb4'cancelled')))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流恢复任务表';
CREATE TABLE `fn_workflow_region_frame` (
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '区域实际执行代次UUID v7',
  `InstanceId` binary(16) NOT NULL COMMENT '区域所属真实根实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '从真实根绑定的可信作用域',
  `DefinitionVersionId` binary(16) NOT NULL COMMENT '与所属根相同的固定定义版本',
  `EntryNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '编译验证的区域唯一入口节点引用',
  `ExitNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '编译验证的区域唯一出口节点引用',
  `ParentForkActivationId` binary(16) DEFAULT NULL COMMENT '区域外层真实分叉激活；根区域为空',
  `ParentBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '外层分叉固化的实际分支键',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '区域帧创建UTC时间',
  PRIMARY KEY (`ExecutionEpochId`),
  KEY `fk_fn_workflow_region_frame_epoch` (`ExecutionEpochId`,`InstanceId`),
  KEY `fk_fn_workflow_region_frame_version` (`InstanceId`,`DefinitionVersionId`),
  KEY `fk_fn_workflow_region_frame_fork` (`ParentForkActivationId`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_region_frame_state` CHECK (((char_length(`EntryNodeKey`) > 0) and (char_length(`ExitNodeKey`) > 0) and (`EntryNodeKey` <> `ExitNodeKey`) and (((`ParentForkActivationId` is null) and (`ParentBranchKey` is null)) or ((`ParentForkActivationId` is not null) and (`ParentBranchKey` is not null) and (char_length(`ParentBranchKey`) > 0)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流区域代次固定边界及真实外层分支身份';
CREATE TABLE `fn_workflow_return_round` (
  `Id` binary(16) NOT NULL COMMENT '退回轮次与新子代次UUID v7',
  `InstanceId` binary(16) NOT NULL COMMENT '所属真实根实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '根实例可信作用域',
  `DefinitionVersionId` binary(16) NOT NULL COMMENT '根固定定义版本',
  `ParentEpochId` binary(16) NOT NULL COMMENT '退回进入前的实际外层代次',
  `EntrySourceEpochId` binary(16) NOT NULL COMMENT '原退回操作来源的真实代次；可随旧fork关闭，与存活父代次分离',
  `SourceStepId` binary(16) NOT NULL COMMENT '原已退回来源步骤',
  `TargetStepId` binary(16) NOT NULL COMMENT '原已完成目标及其不可变人员快照',
  `EntryNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定重入入口节点引用',
  `ExitNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定本轮唯一正常出口',
  `NextNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '正常出口后的真实后继引用',
  `RegionNodesJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '有界结构区域固定节点集合',
  `RegionHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '结构区域节点集合SHA256摘要',
  `TargetSnapshotHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '原目标人员及分组快照SHA256摘要',
  `SourceParallelJoinId` binary(16) DEFAULT NULL COMMENT '原已退回来源步骤的真实分叉身份',
  `SourceParallelBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '原已退回来源步骤的真实分支键',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '本轮真实外层分叉身份',
  `ParallelBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '本轮真实外层分支键',
  `EntryWorkId` binary(16) NOT NULL COMMENT '进入新代次的唯一工作身份',
  `InputHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '原进入工作固定输入SHA256摘要',
  `InputFormRevision` bigint NOT NULL COMMENT '原进入工作固定输入修订',
  `ExitWorkId` binary(16) DEFAULT NULL COMMENT '退出到外层代次的唯一工作身份',
  `ExitSourceEpochId` binary(16) DEFAULT NULL COMMENT '真实完成出口来源代次；级联退出保留原子代次',
  `ExitStepId` binary(16) DEFAULT NULL COMMENT '本轮真实完成出口步骤',
  `ExitInputHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '退出工作固定输入SHA256摘要',
  `ExitInputFormRevision` bigint DEFAULT NULL COMMENT '退出工作固定输入修订',
  `Revision` bigint NOT NULL COMMENT '轮次唯一退出CAS修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '进入本轮UTC时间',
  `ExitedAtUtc` datetime(6) DEFAULT NULL COMMENT '本轮正常退出UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_return_round_instance` (`Id`,`InstanceId`),
  UNIQUE KEY `ux_fn_workflow_return_round_entry_work` (`EntryWorkId`),
  UNIQUE KEY `ux_fn_workflow_return_round_exit_work` (`ExitWorkId`),
  KEY `fk_fn_workflow_return_round_entry_epoch` (`EntrySourceEpochId`,`InstanceId`),
  KEY `fk_fn_workflow_return_round_parent_epoch` (`ParentEpochId`,`InstanceId`),
  KEY `fk_fn_workflow_return_round_source` (`SourceStepId`,`InstanceId`),
  KEY `fk_fn_workflow_return_round_target` (`TargetStepId`,`InstanceId`),
  KEY `fk_fn_workflow_return_round_exit` (`ExitStepId`,`InstanceId`),
  KEY `fk_fn_workflow_return_round_version` (`InstanceId`,`DefinitionVersionId`),
  KEY `fk_fn_workflow_return_round_fork` (`ParallelJoinId`,`InstanceId`),
  KEY `fk_fn_workflow_return_round_source_fork` (`SourceParallelJoinId`,`InstanceId`),
  KEY `fk_fn_workflow_return_round_exit_epoch` (`ExitSourceEpochId`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_return_round_state` CHECK (((((`SourceParallelJoinId` is null) and (`SourceParallelBranchKey` is null)) or ((`SourceParallelJoinId` is not null) and (`SourceParallelBranchKey` is not null))) and (`Revision` in (1,2)) and (`InputFormRevision` > 0) and (`EntryNodeKey` <> `ExitNodeKey`) and (((`ParallelJoinId` is null) and (`ParallelBranchKey` is null)) or ((`ParallelJoinId` is not null) and (`ParallelBranchKey` is not null))) and (((`Revision` = 1) and (`ExitWorkId` is null) and (`ExitStepId` is null) and (`ExitSourceEpochId` is null) and (`ExitInputHash` is null) and (`ExitInputFormRevision` is null) and (`ExitedAtUtc` is null)) or ((`Revision` = 2) and (`ExitWorkId` is not null) and (`ExitStepId` is not null) and (`ExitSourceEpochId` is not null) and (`ExitInputHash` is not null) and (`ExitInputFormRevision` > 0) and (`ExitedAtUtc` is not null) and (`ExitWorkId` <> `EntryWorkId`)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流退回新代次及不可变目标、区域和唯一入出工作收据';
CREATE TABLE `fn_workflow_route_decision` (
  `Id` binary(16) NOT NULL COMMENT '真实路由步骤及决策UUID v7身份',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实际根实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '根实例可信作用域',
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '实际来源执行代次',
  `DefinitionVersionId` binary(16) NOT NULL COMMENT '原根固定发布版本',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '发布路由节点引用',
  `InputJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '原分支或主表单固定输入',
  `InputHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定输入SHA256摘要',
  `InputFormRevision` bigint NOT NULL COMMENT '原输入修订',
  `PolicyHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定发布路由策略SHA256摘要',
  `StatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'decision_unknown或ready或applied或cancelled',
  `SelectedTargetKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '已发布目标机器键；正常后继为空',
  `NextNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '固定实际后继节点引用',
  `TargetEpochId` binary(16) DEFAULT NULL COMMENT '应用决策后实际后继代次',
  `NextWorkId` binary(16) DEFAULT NULL COMMENT '应用事务预留的唯一后继Work身份',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '来源真实分叉身份',
  `ParallelBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '来源真实分支键',
  `TargetParallelJoinId` binary(16) DEFAULT NULL COMMENT '后继恢复的真实分叉身份',
  `TargetParallelBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '后继真实分支键',
  `Revision` bigint NOT NULL COMMENT '决策乐观并发修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '原路由激活UTC时间',
  `AppliedAtUtc` datetime(6) DEFAULT NULL COMMENT '决策与后继同事务应用UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_route_decision_instance` (`Id`,`InstanceId`),
  UNIQUE KEY `ux_fn_workflow_route_decision_work` (`NextWorkId`),
  KEY `fk_fn_workflow_route_decision_source_epoch` (`ExecutionEpochId`,`InstanceId`),
  KEY `fk_fn_workflow_route_decision_target_epoch` (`TargetEpochId`,`InstanceId`),
  KEY `fk_fn_workflow_route_decision_version` (`InstanceId`,`DefinitionVersionId`),
  KEY `fk_fn_workflow_route_decision_source_fork` (`ParallelJoinId`,`InstanceId`),
  KEY `fk_fn_workflow_route_decision_target_fork` (`TargetParallelJoinId`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_route_decision_state` CHECK (((`Revision` > 0) and (`InputFormRevision` > 0) and (`StatusKey` in (_utf8mb4'decision_unknown',_utf8mb4'ready',_utf8mb4'applied',_utf8mb4'cancelled')) and (((`ParallelJoinId` is null) and (`ParallelBranchKey` is null)) or ((`ParallelJoinId` is not null) and (`ParallelBranchKey` is not null))) and (((`TargetParallelJoinId` is null) and (`TargetParallelBranchKey` is null)) or ((`TargetParallelJoinId` is not null) and (`TargetParallelBranchKey` is not null))) and ((`StatusKey` <> _utf8mb4'decision_unknown') or ((`SelectedTargetKey` is null) and (`NextNodeKey` is null) and (`TargetEpochId` is null) and (`NextWorkId` is null) and (`AppliedAtUtc` is null))) and ((`StatusKey` not in (_utf8mb4'ready',_utf8mb4'applied')) or ((`NextNodeKey` is not null) and (`NextWorkId` is not null))) and ((`StatusKey` <> _utf8mb4'applied') or ((`TargetEpochId` is not null) and (`AppliedAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流耐久路由固定输入、选择与唯一后继工作身份';
CREATE TABLE `fn_workflow_route_resolution` (
  `Id` binary(16) NOT NULL COMMENT '修复收据UUID v7身份',
  `RouteId` binary(16) NOT NULL COMMENT '原真实路由决策身份',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实际根实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '根实例可信作用域',
  `ActorUserId` binary(16) NOT NULL COMMENT '实际授权修复操作者；不跨模块外键',
  `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '操作者修复幂等键',
  `RequestHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '目标及原因固定请求摘要',
  `Reason` varchar(512) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '实际修复理由',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '首次修复UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_route_resolution_receipt` (`RouteId`,`ActorUserId`,`IdempotencyKey`),
  KEY `fk_fn_workflow_route_resolution_route` (`RouteId`,`InstanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流不确定路由的精确授权修复幂等收据';
CREATE TABLE `fn_workflow_sla` (
  `Id` binary(16) NOT NULL COMMENT '真实步骤标识；复用应用端UUID v7激活身份',
  `InstanceId` binary(16) NOT NULL COMMENT '所属Workflow实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '来自可信父实例的作用域键',
  `ActionKey` varchar(24) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '发布固定的系统处置；不代表个人审批票',
  `PauseModeKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'elapsed继续计时或freeze冻结剩余时间',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '该次活动绝对截止UTC微秒时间',
  `RemainingMilliseconds` bigint DEFAULT NULL COMMENT '显式冻结时向上取整的剩余墙钟毫秒',
  `PausedAtUtc` datetime(6) DEFAULT NULL COMMENT '显式冻结时间；继续计时模式为空',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'waiting待处理、fired已处置、cancelled已失效',
  `Revision` bigint NOT NULL COMMENT '截止事实乐观锁修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '活动截止创建UTC时间',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '处置或失效确认UTC时间',
  PRIMARY KEY (`Id`),
  KEY `ix_fn_workflow_sla_due` (`StatusKey`,`DueAtUtc`,`Id`),
  KEY `ix_fn_workflow_sla_instance` (`InstanceId`,`StatusKey`),
  CONSTRAINT `ck_fn_workflow_sla_pause` CHECK ((((`PausedAtUtc` is null) and (`RemainingMilliseconds` is null)) or ((`PauseModeKey` = _utf8mb4'freeze') and (`PausedAtUtc` is not null) and (`RemainingMilliseconds` is not null) and (`RemainingMilliseconds` >= 0) and (`RemainingMilliseconds` <= 31536000000)))),
  CONSTRAINT `ck_fn_workflow_sla_state` CHECK (((`StatusKey` in (_utf8mb4'waiting',_utf8mb4'fired',_utf8mb4'cancelled')) and (`Revision` > 0) and (`ActionKey` in (_utf8mb4'suspend',_utf8mb4'auto_reject',_utf8mb4'auto_pass')) and (`PauseModeKey` in (_utf8mb4'elapsed',_utf8mb4'freeze')) and (((`StatusKey` = _utf8mb4'waiting') and (`CompletedAtUtc` is null)) or ((`StatusKey` <> _utf8mb4'waiting') and (`CompletedAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='Workflow活动截止及系统处置事实';
CREATE TABLE `fn_workflow_start_receipt` (
  `InstanceId` binary(16) NOT NULL COMMENT '实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户作用域',
  `ActorUserId` binary(16) NOT NULL COMMENT '发起人标识',
  `IdempotencyKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '启动幂等键',
  `RequestHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '启动请求摘要',
  `ResponseJson` longtext NOT NULL COMMENT '不可变启动响应',
  PRIMARY KEY (`InstanceId`),
  UNIQUE KEY `uq_fn_workflow_start_receipt_request` (`TenantScopeKey`,`ActorUserId`,`IdempotencyKey`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流不可变启动回执';
CREATE TABLE `fn_workflow_starter_selection` (
  `Id` binary(16) NOT NULL COMMENT '实例标识，同时作为一对一选择快照主键',
  `SelectionsJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '有界选择键与保序成员数组；不包含租户或发起人声明',
  `SelectionsHash` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '规范化选择快照的SHA256摘要',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '随实例首次启动原子保存的UTC时间',
  PRIMARY KEY (`Id`),
  CONSTRAINT `ck_fn_workflow_starter_selection_hash` CHECK ((char_length(`SelectionsHash`) = 64)),
  CONSTRAINT `ck_fn_workflow_starter_selection_json` CHECK ((json_valid(`SelectionsJson`) and (json_type(`SelectionsJson`) = _utf8mb4'OBJECT') and (length(`SelectionsJson`) <= 65536)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='实例启动时固定的发起人自选快照；不授予永久办理资格';
CREATE TABLE `fn_workflow_step` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '流程节点键',
  `NodeTypeKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '流程节点类型键',
  `StatusKey` varchar(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态键',
  `AssignedUserId` binary(16) DEFAULT NULL COMMENT '当前处理人标识',
  `DueAtUtc` datetime(6) DEFAULT NULL COMMENT '处理截止时间(UTC)',
  `AttemptCount` int NOT NULL DEFAULT '0' COMMENT '尝试次数',
  `Revision` bigint NOT NULL COMMENT '修订号',
  `StartedAtUtc` datetime(6) NOT NULL COMMENT '开始时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `ExecutionSequence` bigint DEFAULT NULL COMMENT '实例内单调执行序号',
  `ApprovalModeKey` varchar(16) DEFAULT NULL COMMENT '审批模式键',
  `RequiredApprovalCount` int DEFAULT NULL COMMENT '法定同意票数',
  `ApprovalSlotCount` int DEFAULT NULL COMMENT '审批席位总数',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '并行汇合状态标识；非并行步骤为空',
  `ParallelBranchKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '并行分支键；非并行步骤为空',
  `AssigneeSnapshotJson` longtext COMMENT '本次激活的来源配置、实际成员及解析依据',
  `AssigneeSnapshotHash` char(64) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '冻结选人依据 JSON 的 SHA256 摘要',
  `ApprovalGroupCount` int DEFAULT NULL COMMENT '本次实际审批组数；旧步骤为空',
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '真实执行代次；续办沿来源传递，重入不能复用旧同名活动',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_step_instance` (`Id`,`InstanceId`),
  UNIQUE KEY `ux_fn_workflow_step_epoch` (`Id`,`ExecutionEpochId`),
  KEY `IX_fn_workflow_step_Instance_Status` (`InstanceId`,`StatusKey`),
  KEY `IX_fn_workflow_step_Instance_ExecutionSequence` (`InstanceId`,`ExecutionSequence`,`StatusKey`),
  KEY `IX_fn_workflow_step_ParallelJoin` (`ParallelJoinId`),
  KEY `ix_fn_workflow_step_epoch` (`InstanceId`,`ExecutionEpochId`,`Id`),
  KEY `fk_fn_workflow_step_epoch` (`ExecutionEpochId`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_step_approval_groups_306` CHECK ((((`ApprovalGroupCount` is null) and ((`ApprovalModeKey` is null) or (`ApprovalModeKey` <> _utf8mb4'group'))) or ((`ApprovalGroupCount` is not null) and (`ApprovalModeKey` is not null) and (`ApprovalModeKey` = _utf8mb4'group') and (`ApprovalGroupCount` between 2 and 8) and (`RequiredApprovalCount` is not null) and (`RequiredApprovalCount` between 1 and `ApprovalGroupCount`) and (`ApprovalSlotCount` is not null) and (`ApprovalSlotCount` between 0 and 20)))),
  CONSTRAINT `CK_fn_workflow_step_AssigneeSnapshot` CHECK ((((`AssigneeSnapshotJson` is null) and (`AssigneeSnapshotHash` is null)) or ((`AssigneeSnapshotJson` is not null) and (`AssigneeSnapshotHash` is not null) and (json_valid(`AssigneeSnapshotJson`) = 1)))),
  CONSTRAINT `CK_fn_workflow_step_Attempts` CHECK ((`AttemptCount` >= 0)),
  CONSTRAINT `CK_fn_workflow_step_Revision` CHECK ((`Revision` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流步骤表';
CREATE TABLE `fn_workflow_step_cause` (
  `Id` binary(16) NOT NULL COMMENT '因果边UUID v7身份',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实际根实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '根实例可信作用域',
  `StepId` binary(16) NOT NULL COMMENT '本次新建实际步骤',
  `ParentStepId` binary(16) NOT NULL COMMENT '明确因果父步骤；不得按时间推断',
  `KindKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '顺序分叉汇合区域或退回因果类型',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '因果事实创建UTC时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_step_cause_edge` (`StepId`,`ParentStepId`),
  KEY `fk_fn_workflow_step_cause_child` (`StepId`,`InstanceId`),
  KEY `fk_fn_workflow_step_cause_parent` (`ParentStepId`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_step_cause_kind` CHECK (((`StepId` <> `ParentStepId`) and (`KindKey` in (_utf8mb4'sequence',_utf8mb4'fork',_utf8mb4'join',_utf8mb4'region',_utf8mb4'return'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流不可变实际步骤因果事实';
CREATE TABLE `fn_workflow_subprocess_call` (
  `Id` binary(16) NOT NULL COMMENT '复用真实父步骤的应用端UUID v7标识',
  `InstanceId` binary(16) NOT NULL COMMENT '拥有该活动的父实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信父实例作用域',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定父节点键',
  `ContinuationNodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '该次调用的后继节点',
  `ChildDefinitionVersionId` binary(16) NOT NULL COMMENT '固定子定义版本',
  `ChildFormVersionId` binary(16) NOT NULL COMMENT '固定子表单版本',
  `DefinitionHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '子定义内容摘要',
  `FormHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '子表单内容摘要',
  `PolicyJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '固定父节点策略及服务端子版本绑定',
  `ParentInputJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '父活动原始输入；只向子实例传输显式映射字段',
  `InputFormRevision` bigint NOT NULL COMMENT '父输入表单或分支修订',
  `ParallelJoinId` binary(16) DEFAULT NULL COMMENT '原并行分叉身份',
  `ParallelBranchKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '原并行分支键',
  `Depth` int NOT NULL COMMENT '当前子根在整组实例中的深度',
  `ChildActivityBudget` int NOT NULL COMMENT '从父额度固定预留的子活动总额',
  `StatusKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '请求、运行、结果等待、完成、故障或取消状态',
  `CancellationRequested` tinyint(1) NOT NULL COMMENT '父活动取消意图',
  `ErrorCode` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '不包含业务快照的稳定故障码',
  `Revision` bigint NOT NULL COMMENT '乐观并发修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建UTC微秒时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新UTC微秒时间',
  `ExecutionEpochId` binary(16) NOT NULL COMMENT '真实父活动代次；同名节点只有同代次才能复用调用',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_subprocess_call_epoch_node` (`InstanceId`,`ExecutionEpochId`,`NodeKey`),
  KEY `ix_fn_workflow_subprocess_call_pending` (`StatusKey`,`UpdatedAtUtc`,`Id`),
  KEY `fk_fn_workflow_subprocess_call_version` (`ChildDefinitionVersionId`),
  KEY `fk_fn_workflow_subprocess_call_form` (`ChildFormVersionId`),
  KEY `fk_fn_workflow_subprocess_call_epoch` (`Id`,`ExecutionEpochId`),
  CONSTRAINT `ck_fn_workflow_subprocess_call_parentinputjson` CHECK (((`ParentInputJson` is null) or (json_valid(`ParentInputJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_subprocess_call_policyjson` CHECK (((`PolicyJson` is null) or (json_valid(`PolicyJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_subprocess_call_state` CHECK (((`InputFormRevision` > 0) and (`Depth` between 1 and 8) and (`ChildActivityBudget` between 2 and 4096) and (`Revision` > 0) and (`StatusKey` in (_utf8mb4'requested',_utf8mb4'running',_utf8mb4'result_ready',_utf8mb4'applied',_utf8mb4'faulted',_utf8mb4'cancelled')) and (((`ParallelJoinId` is null) and (`ParallelBranchKey` is null)) or ((`ParallelJoinId` is not null) and (`ParallelBranchKey` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流固定子版本的真实父活动等待及预算预留';
CREATE TABLE `fn_workflow_subprocess_choice` (
  `CallId` binary(16) NOT NULL COMMENT '归属集合的真实调用身份',
  `ItemId` binary(16) NOT NULL COMMENT '已成功并被固化选择的真实项身份',
  `InstanceId` binary(16) NOT NULL COMMENT '实际父实例身份',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '父实例可信作用域',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '首次固化选择UTC时间',
  PRIMARY KEY (`CallId`,`ItemId`),
  UNIQUE KEY `ux_fn_workflow_subprocess_choice_item` (`ItemId`),
  KEY `fk_fn_workflow_subprocess_choice_instance` (`InstanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流首次达标固化的成功子项；迟到结果不得追加';
CREATE TABLE `fn_workflow_subprocess_item` (
  `Id` binary(16) NOT NULL COMMENT '应用端UUID v7子项身份',
  `CallId` binary(16) NOT NULL COMMENT '真实父步骤调用',
  `InstanceId` binary(16) NOT NULL COMMENT '拥有该项的父实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信父子同作用域',
  `ItemKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定子项机器键',
  `SequenceNo` int NOT NULL COMMENT '稳定子项顺序',
  `StarterUserId` binary(16) NOT NULL COMMENT '激活时固定并验证的子发起人',
  `InputJson` longtext COLLATE utf8mb4_bin NOT NULL COMMENT '已授权且已校验的最小子输入',
  `InputHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定子输入摘要',
  `ChildInstanceId` binary(16) DEFAULT NULL COMMENT '与子根创建同事务保存的关联',
  `StatusKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '待启动、运行、成功、拒绝、取消或未知状态',
  `ResultJson` longtext COLLATE utf8mb4_bin COMMENT '只包含已授权映射的固定子结果',
  `ResultHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '固定子结果摘要',
  `ChildRevision` bigint DEFAULT NULL COMMENT '确认子结果时的真实根修订',
  `Revision` bigint NOT NULL COMMENT '项乐观并发修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '创建UTC微秒时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '更新UTC微秒时间',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `ux_fn_workflow_subprocess_item_sequence` (`CallId`,`SequenceNo`),
  UNIQUE KEY `ux_fn_workflow_subprocess_item_key` (`CallId`,`ItemKey`),
  UNIQUE KEY `ux_fn_workflow_subprocess_item_child` (`ChildInstanceId`),
  KEY `fk_fn_workflow_subprocess_item_instance` (`InstanceId`),
  CONSTRAINT `ck_fn_workflow_subprocess_item_inputjson` CHECK (((`InputJson` is null) or (json_valid(`InputJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_subprocess_item_resultjson` CHECK (((`ResultJson` is null) or (json_valid(`ResultJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_subprocess_item_state` CHECK (((`SequenceNo` between 1 and 32) and (`Revision` > 0) and (`StatusKey` in (_utf8mb4'pending',_utf8mb4'running',_utf8mb4'succeeded',_utf8mb4'rejected',_utf8mb4'cancelled',_utf8mb4'unknown')) and ((`StatusKey` <> _utf8mb4'pending') or (`ChildInstanceId` is null)) and ((`StatusKey` not in (_utf8mb4'running',_utf8mb4'succeeded',_utf8mb4'rejected')) or (`ChildInstanceId` is not null)) and (((`ResultJson` is null) and (`ResultHash` is null)) or ((`ResultJson` is not null) and (`ResultHash` is not null))) and ((`ChildRevision` is null) or (`ChildRevision` > 0))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流真实子项输入、原子根关联及不可变结果';
CREATE TABLE `fn_workflow_subprocess_ref` (
  `ParentVersionId` binary(16) NOT NULL COMMENT '拥有子调用的固定父版本',
  `ChildVersionId` binary(16) NOT NULL COMMENT '被父版本固定引用的子版本',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '双方定义共有的可信作用域',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '父版本发布时刻；统一UTC微秒精度',
  PRIMARY KEY (`ParentVersionId`,`ChildVersionId`),
  KEY `ix_fn_workflow_subprocess_ref_child` (`ChildVersionId`,`TenantScopeKey`,`ParentVersionId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流已发布父子版本依赖；固定子版本删除由同模块外键保护';
CREATE TABLE `fn_workflow_subprocess_set` (
  `CallId` binary(16) NOT NULL COMMENT '复用真实父调用的UUID v7身份',
  `InstanceId` binary(16) NOT NULL COMMENT '拥有调用的父实例',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '父实例可信作用域',
  `ModeKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT 'serial依次或parallel并行',
  `SourceKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '已发布的闭合项来源类型',
  `MaximumCount` int NOT NULL COMMENT '固定最大项数及预留额度上限',
  `RequiredPercentage` int NOT NULL COMMENT '固定成功百分比；不能使用变化分母',
  `ItemCount` int DEFAULT NULL COMMENT '实际固化项数；准备完成前为空',
  `RequiredSuccesses` int DEFAULT NULL COMMENT '按固化项数向上取整的成功门槛',
  `SourceJson` longtext COLLATE utf8mb4_bin COMMENT '一次固化的来源项及角色成员依据',
  `SourceHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '完整来源快照SHA256摘要',
  `SelectionHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '按ItemKey排序的固化成功项身份摘要',
  `OutputJson` longtext COLLATE utf8mb4_bin COMMENT '只归约固化成功集合的显式父字段补丁',
  `OutputHash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '合并输出SHA256摘要',
  `StatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '准备、运行、收尾、结果停车及终态',
  `Revision` bigint NOT NULL COMMENT '父锁内集合状态CAS修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '父调用激活UTC时间',
  `UpdatedAtUtc` datetime(6) NOT NULL COMMENT '最近集合更新UTC时间',
  PRIMARY KEY (`CallId`),
  KEY `ix_fn_workflow_subprocess_set_instance` (`InstanceId`,`TenantScopeKey`,`StatusKey`),
  CONSTRAINT `ck_fn_workflow_subprocess_set_count` CHECK ((((`ItemCount` is null) and (`RequiredSuccesses` is null)) or ((`ItemCount` is not null) and (`RequiredSuccesses` is not null) and (`ItemCount` between 0 and `MaximumCount`) and (`RequiredSuccesses` = floor((((`ItemCount` * `RequiredPercentage`) + 99) / 100)))))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_output` CHECK ((((`OutputJson` is null) and (`OutputHash` is null)) or ((`OutputJson` is not null) and (`OutputHash` is not null)))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_outputjson` CHECK (((`OutputJson` is null) or (json_valid(`OutputJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_ready` CHECK (((`StatusKey` not in (_utf8mb4'running',_utf8mb4'closing',_utf8mb4'result_ready',_utf8mb4'applied')) or ((`ItemCount` is not null) and (`SourceJson` is not null) and (`SourceHash` is not null)))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_result` CHECK (((`StatusKey` not in (_utf8mb4'result_ready',_utf8mb4'applied')) or ((`OutputJson` is not null) and (`OutputHash` is not null)))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_selected` CHECK (((`StatusKey` not in (_utf8mb4'closing',_utf8mb4'result_ready',_utf8mb4'applied')) or (`SelectionHash` is not null))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_source` CHECK ((((`SourceJson` is null) and (`SourceHash` is null)) or ((`SourceJson` is not null) and (`SourceHash` is not null)))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_sourcejson` CHECK (((`SourceJson` is null) or (json_valid(`SourceJson`) = 1))),
  CONSTRAINT `ck_fn_workflow_subprocess_set_state` CHECK (((`ModeKey` in (_utf8mb4'serial',_utf8mb4'parallel')) and (`SourceKey` in (_utf8mb4'fixed_count',_utf8mb4'number_field',_utf8mb4'collection_field',_utf8mb4'role_members')) and (`MaximumCount` between 1 and 32) and (`RequiredPercentage` between 1 and 100) and (`Revision` >= 1) and (`StatusKey` in (_utf8mb4'preparing',_utf8mb4'running',_utf8mb4'closing',_utf8mb4'result_ready',_utf8mb4'applied',_utf8mb4'faulted',_utf8mb4'cancelled'))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流多实例来源快照、完成门槛及固化结果集合';
CREATE TABLE `fn_workflow_subprocess_timeout` (
  `CallId` binary(16) NOT NULL COMMENT '实际父调用UUID v7身份',
  `InstanceId` binary(16) NOT NULL COMMENT '父实例身份',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '父实例可信作用域',
  `DueAtUtc` datetime(6) NOT NULL COMMENT '固定或恢复后的截止UTC时间',
  `PauseModeKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '暂停时freeze冻结或elapsed流逝',
  `RemainingMilliseconds` bigint DEFAULT NULL COMMENT '冻结剩余毫秒',
  `PausedAtUtc` datetime(6) DEFAULT NULL COMMENT '冻结UTC时间',
  `StatusKey` varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '等待清理就绪及关闭状态',
  `Revision` bigint NOT NULL COMMENT '乐观并发修订',
  PRIMARY KEY (`CallId`),
  KEY `fk_fn_workflow_subprocess_timeout_instance` (`InstanceId`),
  CONSTRAINT `ck_fn_workflow_subprocess_timeout_state` CHECK (((`Revision` > 0) and (`PauseModeKey` in (_utf8mb4'freeze',_utf8mb4'elapsed')) and (`StatusKey` in (_utf8mb4'waiting',_utf8mb4'closing',_utf8mb4'ready',_utf8mb4'applied',_utf8mb4'cancelled')) and (((`RemainingMilliseconds` is null) and (`PausedAtUtc` is null)) or ((`PauseModeKey` = _utf8mb4'freeze') and (`RemainingMilliseconds` is not null) and (`RemainingMilliseconds` between 0 and 31536000000) and (`PausedAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流子流程截止、冻结剩余时长及清理收敛状态';
CREATE TABLE `fn_workflow_task` (
  `Id` binary(16) NOT NULL COMMENT '办理步骤标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实例标识',
  `CompletionModeKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定办理完成规则',
  `MemberCount` int NOT NULL COMMENT '实际固定办理人数',
  `RequiredCompletionCount` int NOT NULL COMMENT '所需提交完成人数',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '办理活动状态',
  `Revision` bigint NOT NULL COMMENT '乐观锁修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '激活时间UTC',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '收敛时间UTC',
  PRIMARY KEY (`Id`),
  KEY `ix_fn_workflow_task_instance_status` (`InstanceId`,`StatusKey`),
  CONSTRAINT `ck_fn_workflow_task_state` CHECK (((`MemberCount` between 1 and 20) and (`RequiredCompletionCount` between 1 and `MemberCount`) and (`Revision` > 0) and (`CompletionModeKey` in (_utf8mb4'all',_utf8mb4'any',_utf8mb4'sequential')) and (((`CompletionModeKey` = _utf8mb4'any') and (`RequiredCompletionCount` = 1)) or ((`CompletionModeKey` in (_utf8mb4'all',_utf8mb4'sequential')) and (`RequiredCompletionCount` = `MemberCount`))) and (((`StatusKey` = _utf8mb4'active') and (`CompletedAtUtc` is null)) or ((`StatusKey` in (_utf8mb4'completed',_utf8mb4'cancelled')) and (`CompletedAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流办理活动事实';
CREATE TABLE `fn_workflow_task_member` (
  `Id` binary(16) NOT NULL COMMENT '办理成员标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实例标识',
  `TaskId` binary(16) NOT NULL COMMENT '所属办理活动标识',
  `TodoId` binary(16) DEFAULT NULL COMMENT '实际激活待办标识',
  `AssigneeUserId` binary(16) NOT NULL COMMENT '固定办理人标识',
  `SequenceNo` int NOT NULL COMMENT '固定办理顺序',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '办理成员状态',
  `Revision` bigint NOT NULL COMMENT '成员乐观锁修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '成员冻结时间UTC',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成或取消时间UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_task_member_assignee` (`TaskId`,`AssigneeUserId`),
  UNIQUE KEY `uq_fn_workflow_task_member_sequence` (`TaskId`,`SequenceNo`),
  UNIQUE KEY `uq_fn_workflow_task_member_todo` (`TodoId`),
  KEY `fk_fn_workflow_task_member_instance` (`InstanceId`),
  KEY `ix_fn_workflow_task_member_status` (`TaskId`,`StatusKey`,`SequenceNo`),
  CONSTRAINT `ck_fn_workflow_task_member_state` CHECK (((`SequenceNo` between 1 and 20) and (`Revision` > 0) and (((`StatusKey` = _utf8mb4'pending') and (`CompletedAtUtc` is null)) or ((`StatusKey` = _utf8mb4'completed') and (`TodoId` is not null) and (`CompletedAtUtc` is not null)) or ((`StatusKey` = _utf8mb4'cancelled') and (`CompletedAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流办理成员及不可变待办绑定';
CREATE TABLE `fn_workflow_todo` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) NOT NULL COMMENT '流程步骤标识',
  `AssigneeUserId` binary(16) NOT NULL COMMENT '待办处理人标识',
  `StatusKey` varchar(24) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '状态键',
  `Revision` bigint NOT NULL COMMENT '修订号',
  `ArrivedAtUtc` datetime(6) NOT NULL COMMENT '待办到达时间(UTC)',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '完成时间(UTC)',
  `ResultActionKey` varchar(32) CHARACTER SET ascii COLLATE ascii_bin DEFAULT NULL COMMENT '处理结果动作键',
  `DueAtUtc` datetime(6) DEFAULT NULL COMMENT '待办逾期时间(UTC)',
  `NextReminderAtUtc` datetime(6) DEFAULT NULL COMMENT '下一催办时间(UTC)',
  `EscalateAtUtc` datetime(6) DEFAULT NULL COMMENT '升级通知时间(UTC)',
  `MaxReminderCount` int NOT NULL DEFAULT '0' COMMENT '最大催办次数',
  `ReminderIntervalMinutes` int NOT NULL DEFAULT '0' COMMENT '催办间隔分钟数',
  `ReminderCount` int NOT NULL DEFAULT '0' COMMENT '已发送催办次数',
  `EscalationRecipientUserId` binary(16) DEFAULT NULL COMMENT '固定升级通知接收人标识',
  `LastReminderAtUtc` datetime(6) DEFAULT NULL COMMENT '最后催办时间(UTC)',
  `EscalatedAtUtc` datetime(6) DEFAULT NULL COMMENT '已升级时间(UTC)',
  `NextTimeoutSignalAtUtc` datetime(6) DEFAULT NULL COMMENT '下一超时信号时间(UTC)',
  `ActiveAssigneeUserId` binary(16) GENERATED ALWAYS AS ((case when (`StatusKey` = _ascii'active') then `AssigneeUserId` else NULL end)) STORED COMMENT '仅活动待办占用的办理人标识，历史待办为空',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UX_fn_workflow_todo_Active_Assignee` (`StepId`,`ActiveAssigneeUserId`),
  KEY `FK_fn_workflow_todo_Instance` (`InstanceId`),
  KEY `IX_fn_workflow_todo_Assignee_Status` (`AssigneeUserId`,`StatusKey`,`ArrivedAtUtc`),
  KEY `IX_fn_workflow_todo_TimeoutScan` (`StatusKey`,`NextTimeoutSignalAtUtc`,`Id`),
  KEY `IX_fn_workflow_todo_Assignee_Completed` (`AssigneeUserId`,`StatusKey`,`CompletedAtUtc` DESC,`Id`),
  CONSTRAINT `CK_fn_workflow_todo_ReminderCounts` CHECK (((`MaxReminderCount` >= 0) and (`ReminderCount` >= 0) and (`ReminderCount` <= `MaxReminderCount`))),
  CONSTRAINT `CK_fn_workflow_todo_Revision` CHECK ((`Revision` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流待办表';
CREATE TABLE `fn_workflow_todo_transfer` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键',
  `InstanceId` binary(16) NOT NULL COMMENT '流程实例标识',
  `StepId` binary(16) NOT NULL COMMENT '固定审批步骤标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户作用域键',
  `SlotId` binary(16) DEFAULT NULL COMMENT '原审批席位标识',
  `OriginTodoId` binary(16) NOT NULL COMMENT '转办链起始待办标识',
  `FromTodoId` binary(16) NOT NULL COMMENT '关闭的原待办标识',
  `ToTodoId` binary(16) NOT NULL COMMENT '新激活待办标识',
  `OriginalAssigneeUserId` binary(16) NOT NULL COMMENT '链起始办理人快照',
  `FromAssigneeUserId` binary(16) NOT NULL COMMENT '交出待办的办理人',
  `ToAssigneeUserId` binary(16) NOT NULL COMMENT '接收待办的办理人',
  `ActorUserId` binary(16) NOT NULL COMMENT '实际执行转办的用户',
  `Depth` int NOT NULL COMMENT '有界转办链深度',
  `AuthorizationKey` varchar(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL COMMENT '执行时的精确授权依据',
  `FormRevision` bigint NOT NULL COMMENT '新激活实际输入修订号',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '转办事实创建时间UTC',
  `TaskMemberId` binary(16) DEFAULT NULL COMMENT '独立办理成员交接身份；审批转办为空',
  `VoteBallotId` binary(16) DEFAULT NULL COMMENT '独立投票票据交接身份；非投票为空',
  `ClaimAttemptId` binary(16) DEFAULT NULL COMMENT '绑定本次实际领取事实，不能同时绑定其他人工成员',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_todo_transfer_from` (`FromTodoId`),
  UNIQUE KEY `uq_fn_workflow_todo_transfer_to` (`ToTodoId`),
  UNIQUE KEY `uq_fn_workflow_todo_transfer_origin_depth` (`OriginTodoId`,`Depth`),
  KEY `fk_fn_workflow_todo_transfer_instance` (`InstanceId`),
  KEY `fk_fn_workflow_todo_transfer_step` (`StepId`),
  KEY `fk_fn_workflow_todo_transfer_slot` (`SlotId`),
  KEY `ix_fn_workflow_todo_transfer_task_member` (`TaskMemberId`),
  KEY `ix_fn_workflow_todo_transfer_ballot` (`VoteBallotId`),
  KEY `ix_fn_workflow_todo_transfer_claim_attempt` (`ClaimAttemptId`),
  CONSTRAINT `ck_fn_workflow_todo_transfer_authority` CHECK (((`Depth` between 1 and 32) and (`FormRevision` > 0) and (`FromTodoId` <> `ToTodoId`) and (`FromAssigneeUserId` <> `ToAssigneeUserId`) and ((`AuthorizationKey` = _ascii'workflow.instances.recover') or ((`AuthorizationKey` in (_ascii'workflow.todos.transfer',_ascii'workflow.todos.delegate')) and (`ActorUserId` = `FromAssigneeUserId`)) or ((`AuthorizationKey` = _ascii'workflow.todos.recall_delegation') and (`ActorUserId` = `ToAssigneeUserId`))))),
  CONSTRAINT `ck_fn_workflow_todo_transfer_claim_member` CHECK ((((((case when (`SlotId` is null) then 0 else 1 end) + (case when (`TaskMemberId` is null) then 0 else 1 end)) + (case when (`VoteBallotId` is null) then 0 else 1 end)) + (case when (`ClaimAttemptId` is null) then 0 else 1 end)) <= 1))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流本人转办交接事实';
CREATE TABLE `fn_workflow_todo_view` (
  `Id` binary(16) NOT NULL COMMENT '逻辑主键，复用待办标识',
  `InstanceId` binary(16) NOT NULL COMMENT '工作流实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户作用域键',
  `InputJson` longtext NOT NULL COMMENT '本次人工激活的固定完整输入',
  `InputRevision` bigint NOT NULL COMMENT '人工激活时的表单修订',
  `OutputJson` longtext COMMENT '本人办理成功时的固定完整输出',
  `OutputRevision` bigint DEFAULT NULL COMMENT '本人办理成功时的表单修订',
  PRIMARY KEY (`Id`),
  KEY `fk_fn_workflow_todo_view_instance` (`InstanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='工作流本人活动输入输出视图';
CREATE TABLE `fn_workflow_vote` (
  `Id` binary(16) NOT NULL COMMENT '所属投票步骤标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实例标识',
  `FormBindingId` binary(16) NOT NULL COMMENT '已发布独立表单绑定标识',
  `MemberCount` int NOT NULL COMMENT '实际固定候选人数',
  `ParticipationPercentage` int NOT NULL COMMENT '固定参与率百分比',
  `ApprovalPercentage` int NOT NULL COMMENT '固定有效票通过率百分比',
  `AllowAbstain` tinyint(1) NOT NULL COMMENT '是否允许弃权',
  `ClosesAtUtc` datetime(6) DEFAULT NULL COMMENT '可信绝对截止时间UTC',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '活动及结果状态',
  `Revision` bigint NOT NULL COMMENT '乐观锁修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '激活时间UTC',
  `CompletedAtUtc` datetime(6) DEFAULT NULL COMMENT '结果或取消时间UTC',
  `FinalYesCount` int DEFAULT NULL COMMENT '最终赞成人数',
  `FinalNoCount` int DEFAULT NULL COMMENT '最终反对人数',
  `FinalAbstainCount` int DEFAULT NULL COMMENT '最终弃权人数',
  `FinalUnsubmittedCount` int DEFAULT NULL COMMENT '最终未提交人数',
  PRIMARY KEY (`Id`),
  KEY `fk_fn_workflow_vote_form_binding` (`FormBindingId`),
  KEY `ix_fn_workflow_vote_instance_status` (`InstanceId`,`StatusKey`),
  KEY `ix_fn_workflow_vote_deadline` (`StatusKey`,`ClosesAtUtc`,`InstanceId`),
  CONSTRAINT `ck_fn_workflow_vote_policy` CHECK (((`MemberCount` between 1 and 20) and (`ParticipationPercentage` between 1 and 100) and (`ApprovalPercentage` between 1 and 100) and (`Revision` > 0) and (`AllowAbstain` in (0,1)))),
  CONSTRAINT `ck_fn_workflow_vote_state` CHECK ((((`StatusKey` = _utf8mb4'active') and (`CompletedAtUtc` is null) and (`FinalYesCount` is null) and (`FinalNoCount` is null) and (`FinalAbstainCount` is null) and (`FinalUnsubmittedCount` is null)) or ((`StatusKey` in (_utf8mb4'approved',_utf8mb4'rejected',_utf8mb4'suspended',_utf8mb4'cancelled')) and (`CompletedAtUtc` is not null) and (`FinalYesCount` is not null) and (`FinalNoCount` is not null) and (`FinalAbstainCount` is not null) and (`FinalUnsubmittedCount` is not null) and (`FinalYesCount` >= 0) and (`FinalNoCount` >= 0) and (`FinalAbstainCount` >= 0) and (`FinalUnsubmittedCount` >= 0) and ((((`FinalYesCount` + `FinalNoCount`) + `FinalAbstainCount`) + `FinalUnsubmittedCount`) = `MemberCount`))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流投票活动及固定分母与最终结果事实';
CREATE TABLE `fn_workflow_vote_attachment` (
  `Id` binary(16) NOT NULL COMMENT '附件引用及Files认领身份',
  `BallotId` binary(16) NOT NULL COMMENT '所属个人票据标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实例标识',
  `TenantScopeKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '可信租户作用域',
  `FieldKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '独立表单字段键',
  `FileId` binary(16) NOT NULL COMMENT 'Files不透明文件标识',
  `OwnerResourceId` binary(16) DEFAULT NULL COMMENT '租户文件资源所有者',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '引用写入时间UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_vote_attachment_field` (`BallotId`,`FieldKey`,`FileId`),
  KEY `fk_fn_workflow_vote_attachment_instance` (`InstanceId`),
  KEY `ix_fn_workflow_vote_attachment_file` (`TenantScopeKey`,`FileId`,`InstanceId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流个人票据保留的字段附件引用事实';
CREATE TABLE `fn_workflow_vote_ballot` (
  `Id` binary(16) NOT NULL COMMENT '个人票据标识',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实例标识',
  `VoteId` binary(16) NOT NULL COMMENT '所属投票活动标识',
  `TodoId` binary(16) NOT NULL COMMENT '当前实际个人待办标识',
  `OriginalAssigneeUserId` binary(16) NOT NULL COMMENT '激活时固定的原候选身份',
  `AssigneeUserId` binary(16) NOT NULL COMMENT '当前受信投票人身份',
  `StatusKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '个人投票状态',
  `ChoiceKey` varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin DEFAULT NULL COMMENT '赞成反对或弃权',
  `InputJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '个人表单固定初始输入',
  `SubmissionJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '个人表单提交内容',
  `Revision` bigint NOT NULL COMMENT '个人表单乐观修订',
  `CreatedAtUtc` datetime(6) NOT NULL COMMENT '个人票据创建时间UTC',
  `SubmittedAtUtc` datetime(6) DEFAULT NULL COMMENT '实际提交时间UTC',
  `CancelledAtUtc` datetime(6) DEFAULT NULL COMMENT '未提交票据取消时间UTC',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_vote_ballot_member` (`VoteId`,`AssigneeUserId`),
  UNIQUE KEY `uq_fn_workflow_vote_ballot_todo` (`TodoId`),
  KEY `ix_fn_workflow_vote_ballot_state` (`InstanceId`,`VoteId`,`StatusKey`),
  CONSTRAINT `ck_fn_workflow_vote_ballot_json` CHECK ((json_valid(`InputJson`) and json_valid(`SubmissionJson`))),
  CONSTRAINT `ck_fn_workflow_vote_ballot_state` CHECK (((`Revision` > 0) and (((`StatusKey` = _utf8mb4'pending') and (`ChoiceKey` is null) and (`SubmittedAtUtc` is null) and (`CancelledAtUtc` is null)) or ((`StatusKey` = _utf8mb4'submitted') and (`ChoiceKey` is not null) and (`ChoiceKey` in (_utf8mb4'yes',_utf8mb4'no',_utf8mb4'abstain')) and (`SubmittedAtUtc` is not null) and (`CancelledAtUtc` is null)) or ((`StatusKey` = _utf8mb4'cancelled') and (`ChoiceKey` is null) and (`SubmittedAtUtc` is null) and (`CancelledAtUtc` is not null)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流候选个人投票与独立不可变提交事实';
CREATE TABLE `fn_workflow_vote_form` (
  `Id` binary(16) NOT NULL COMMENT '表单绑定标识',
  `DefinitionVersionId` binary(16) NOT NULL COMMENT '所属不可变流程版本',
  `NodeKey` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定投票节点键',
  `BallotFormVersionId` binary(16) NOT NULL COMMENT '独立投票表单版本',
  `FormSchemaHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '固定表单架构摘要',
  PRIMARY KEY (`Id`),
  UNIQUE KEY `uq_fn_workflow_vote_form_node` (`DefinitionVersionId`,`NodeKey`),
  KEY `ix_fn_workflow_vote_form_version` (`BallotFormVersionId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流发布版本固定的独立投票表单绑定';
CREATE TABLE `fn_workflow_vote_view` (
  `Id` binary(16) NOT NULL COMMENT '个人待办标识',
  `BallotId` binary(16) NOT NULL COMMENT '所属固定个人票据',
  `InstanceId` binary(16) NOT NULL COMMENT '所属实例标识',
  `InputJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL COMMENT '该次投票待办的个人初始输入',
  `InputRevision` bigint NOT NULL COMMENT '个人输入修订',
  `OutputJson` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_bin COMMENT '本人最终提交内容',
  `OutputRevision` bigint DEFAULT NULL COMMENT '本人最终提交修订',
  PRIMARY KEY (`Id`),
  KEY `fk_fn_workflow_vote_view_ballot` (`BallotId`),
  KEY `ix_fn_workflow_vote_view_ballot` (`InstanceId`,`BallotId`),
  CONSTRAINT `ck_fn_workflow_vote_view_json` CHECK ((json_valid(`InputJson`) and ((`OutputJson` is null) or json_valid(`OutputJson`)))),
  CONSTRAINT `ck_fn_workflow_vote_view_state` CHECK (((`InputRevision` > 0) and (((`OutputJson` is null) and (`OutputRevision` is null)) or ((`OutputJson` is not null) and (`OutputRevision` is not null) and (`OutputRevision` > `InputRevision`)))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_bin COMMENT='工作流每次投票待办保留的个人表单输入输出';
ALTER TABLE `fn_ai_index_grant` ADD CONSTRAINT `FK_fn_ai_index_grant_KnowledgeBaseId` FOREIGN KEY (`KnowledgeBaseId`) REFERENCES `fn_ai_knowledge_base` (`Id`);
ALTER TABLE `fn_ai_index_grant` ADD CONSTRAINT `FK_fn_ai_index_grant_ModelConfigId` FOREIGN KEY (`ModelConfigId`) REFERENCES `fn_ai_model_config` (`Id`);
ALTER TABLE `fn_ai_index_grant_item` ADD CONSTRAINT `FK_fn_ai_index_grant_item_GrantId` FOREIGN KEY (`GrantId`) REFERENCES `fn_ai_index_grant` (`Id`);
ALTER TABLE `fn_ai_index_grant_item` ADD CONSTRAINT `FK_fn_ai_index_grant_item_TaskId` FOREIGN KEY (`TaskId`) REFERENCES `fn_ai_knowledge_index_task` (`Id`);
ALTER TABLE `fn_ai_knowledge_active_generation` ADD CONSTRAINT `FK_fn_ai_knowledge_active_generation_DocumentId` FOREIGN KEY (`DocumentId`) REFERENCES `fn_ai_knowledge_document` (`Id`);
ALTER TABLE `fn_ai_knowledge_active_generation` ADD CONSTRAINT `FK_fn_ai_knowledge_active_generation_IndexTaskId` FOREIGN KEY (`IndexTaskId`) REFERENCES `fn_ai_knowledge_index_task` (`Id`);
ALTER TABLE `fn_ai_knowledge_active_generation` ADD CONSTRAINT `FK_fn_ai_knowledge_active_generation_VersionId` FOREIGN KEY (`VersionId`) REFERENCES `fn_ai_knowledge_version` (`Id`);
ALTER TABLE `fn_ai_knowledge_answer_feedback` ADD CONSTRAINT `FK_fn_ai_knowledge_answer_feedback_MessageId` FOREIGN KEY (`MessageId`) REFERENCES `fn_ai_chat_message` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_ai_knowledge_answer_review` ADD CONSTRAINT `FK_fn_ai_knowledge_answer_review_FeedbackId` FOREIGN KEY (`FeedbackId`) REFERENCES `fn_ai_knowledge_answer_feedback` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_ai_knowledge_document` ADD CONSTRAINT `FK_fn_ai_knowledge_document_KnowledgeBase` FOREIGN KEY (`KnowledgeBaseId`) REFERENCES `fn_ai_knowledge_base` (`Id`);
ALTER TABLE `fn_ai_knowledge_document_manifest` ADD CONSTRAINT `FK_fn_ai_knowledge_document_manifest_Id` FOREIGN KEY (`Id`) REFERENCES `fn_ai_knowledge_index_task` (`Id`);
ALTER TABLE `fn_ai_knowledge_document_member` ADD CONSTRAINT `FK_fn_ai_knowledge_document_member_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_ai_knowledge_document` (`Id`);
ALTER TABLE `fn_ai_knowledge_document_org` ADD CONSTRAINT `FK_fn_ai_knowledge_document_org_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_ai_knowledge_document` (`Id`);
ALTER TABLE `fn_ai_knowledge_document_role` ADD CONSTRAINT `FK_fn_ai_knowledge_document_role_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_ai_knowledge_document` (`Id`);
ALTER TABLE `fn_ai_knowledge_import` ADD CONSTRAINT `FK_fn_ai_knowledge_import_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_ai_knowledge_document` (`Id`);
ALTER TABLE `fn_ai_knowledge_index_batch` ADD CONSTRAINT `FK_fn_ai_knowledge_index_batch_IndexTaskId` FOREIGN KEY (`IndexTaskId`) REFERENCES `fn_ai_knowledge_index_task` (`Id`);
ALTER TABLE `fn_ai_knowledge_index_session` ADD CONSTRAINT `FK_fn_ai_knowledge_index_session_IndexTaskId` FOREIGN KEY (`IndexTaskId`) REFERENCES `fn_ai_knowledge_index_task` (`Id`);
ALTER TABLE `fn_ai_knowledge_index_task` ADD CONSTRAINT `FK_fn_ai_knowledge_index_task_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_ai_knowledge_document` (`Id`);
ALTER TABLE `fn_ai_knowledge_index_task` ADD CONSTRAINT `FK_fn_ai_knowledge_index_task_Version` FOREIGN KEY (`VersionId`) REFERENCES `fn_ai_knowledge_version` (`Id`);
ALTER TABLE `fn_ai_knowledge_index_vector` ADD CONSTRAINT `FK_fn_ai_knowledge_index_vector_Id` FOREIGN KEY (`Id`) REFERENCES `fn_ai_knowledge_index_batch` (`Id`);
ALTER TABLE `fn_ai_knowledge_member` ADD CONSTRAINT `FK_fn_ai_knowledge_member_KnowledgeBase` FOREIGN KEY (`KnowledgeBaseId`) REFERENCES `fn_ai_knowledge_base` (`Id`);
ALTER TABLE `fn_ai_knowledge_org` ADD CONSTRAINT `FK_fn_ai_knowledge_org_KnowledgeBase` FOREIGN KEY (`KnowledgeBaseId`) REFERENCES `fn_ai_knowledge_base` (`Id`);
ALTER TABLE `fn_ai_knowledge_role` ADD CONSTRAINT `FK_fn_ai_knowledge_role_KnowledgeBase` FOREIGN KEY (`KnowledgeBaseId`) REFERENCES `fn_ai_knowledge_base` (`Id`);
ALTER TABLE `fn_ai_knowledge_text_manifest` ADD CONSTRAINT `FK_fn_ai_knowledge_text_manifest_Id` FOREIGN KEY (`Id`) REFERENCES `fn_ai_knowledge_index_task` (`Id`);
ALTER TABLE `fn_ai_knowledge_version` ADD CONSTRAINT `FK_fn_ai_knowledge_version_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_ai_knowledge_document` (`Id`);
ALTER TABLE `fn_ai_prompt` ADD CONSTRAINT `FK_fn_ai_prompt_ScopeKey_Id_ActiveVersionId` FOREIGN KEY (`ScopeKey`, `Id`, `ActiveVersionId`) REFERENCES `fn_ai_prompt_version` (`ScopeKey`, `PromptId`, `Id`);
ALTER TABLE `fn_ai_prompt_version` ADD CONSTRAINT `FK_fn_ai_prompt_version_ScopeKey_PromptId` FOREIGN KEY (`ScopeKey`, `PromptId`) REFERENCES `fn_ai_prompt` (`ScopeKey`, `Id`);
ALTER TABLE `fn_dataapproval_cmd_receipt` ADD CONSTRAINT `fk_fn_dataapproval_cmd_receipt_request` FOREIGN KEY (`RequestId`) REFERENCES `fn_dataapproval_request` (`Id`);
ALTER TABLE `fn_document_access_log` ADD CONSTRAINT `FK_fn_document_access_log_Item` FOREIGN KEY (`DocumentItemId`) REFERENCES `fn_document_item` (`Id`);
ALTER TABLE `fn_document_item` ADD CONSTRAINT `FK_fn_document_item_Category` FOREIGN KEY (`CategoryId`) REFERENCES `fn_document_category` (`Id`);
ALTER TABLE `fn_document_permission` ADD CONSTRAINT `FK_fn_document_permission_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_document_item` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_document_preview_task` ADD CONSTRAINT `FK_fn_document_preview_task_Item` FOREIGN KEY (`DocumentItemId`) REFERENCES `fn_document_item` (`Id`);
ALTER TABLE `fn_document_share` ADD CONSTRAINT `FK_fn_document_share_Document` FOREIGN KEY (`DocumentId`) REFERENCES `fn_document_item` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_document_tag_assignment` ADD CONSTRAINT `FK_fn_document_tag_assignment_Item` FOREIGN KEY (`DocumentItemId`) REFERENCES `fn_document_item` (`Id`);
ALTER TABLE `fn_document_tag_assignment` ADD CONSTRAINT `FK_fn_document_tag_assignment_Tag` FOREIGN KEY (`TagId`) REFERENCES `fn_document_tag` (`Id`);
ALTER TABLE `fn_document_version` ADD CONSTRAINT `FK_fn_document_version_Item` FOREIGN KEY (`DocumentItemId`) REFERENCES `fn_document_item` (`Id`);
ALTER TABLE `fn_files_file_reference_claim` ADD CONSTRAINT `FK_fn_files_file_reference_claim_File` FOREIGN KEY (`FileId`) REFERENCES `fn_files_file` (`Id`);
ALTER TABLE `fn_identity_navigation` ADD CONSTRAINT `FK_fn_identity_navigation_Parent` FOREIGN KEY (`ParentId`) REFERENCES `fn_identity_navigation` (`Id`);
ALTER TABLE `fn_identity_oauth_user_link` ADD CONSTRAINT `FK_fn_identity_oauth_user_link_User` FOREIGN KEY (`UserId`) REFERENCES `fn_identity_user` (`Id`);
ALTER TABLE `fn_identity_oidc_application_session` ADD CONSTRAINT `FK_fn_identity_oidc_application_session_Application` FOREIGN KEY (`OidcApplicationId`) REFERENCES `fn_identity_oidc_application` (`Id`);
ALTER TABLE `fn_identity_oidc_application_session` ADD CONSTRAINT `FK_fn_identity_oidc_application_session_Center` FOREIGN KEY (`CenterSessionId`) REFERENCES `fn_identity_oidc_center_session` (`Id`);
ALTER TABLE `fn_identity_oidc_authorization` ADD CONSTRAINT `FK_fn_identity_oidc_authorization_Application` FOREIGN KEY (`ApplicationId`) REFERENCES `fn_identity_oidc_application` (`Id`);
ALTER TABLE `fn_identity_oidc_token` ADD CONSTRAINT `FK_fn_identity_oidc_token_Application` FOREIGN KEY (`ApplicationId`) REFERENCES `fn_identity_oidc_application` (`Id`);
ALTER TABLE `fn_identity_oidc_token` ADD CONSTRAINT `FK_fn_identity_oidc_token_Authorization` FOREIGN KEY (`AuthorizationId`) REFERENCES `fn_identity_oidc_authorization` (`Id`);
ALTER TABLE `fn_identity_open_access_client` ADD CONSTRAINT `FK_fn_identity_open_access_client_ApiKey` FOREIGN KEY (`ApiKeyId`) REFERENCES `fn_identity_api_key` (`Id`);
ALTER TABLE `fn_identity_refresh_session` ADD CONSTRAINT `FK_fn_identity_refresh_session_User` FOREIGN KEY (`UserId`) REFERENCES `fn_identity_user` (`Id`);
ALTER TABLE `fn_identity_registration_invitation` ADD CONSTRAINT `FK_fn_identity_registration_invitation_RegistrationWay` FOREIGN KEY (`RegistrationWayId`) REFERENCES `fn_identity_user_registration_way` (`Id`);
ALTER TABLE `fn_identity_role_data_scope_unit` ADD CONSTRAINT `FK_fn_identity_role_data_scope_unit_Role` FOREIGN KEY (`RoleId`) REFERENCES `fn_identity_role` (`Id`);
ALTER TABLE `fn_identity_role_field_grant` ADD CONSTRAINT `FK_fn_identity_role_field_grant_Role` FOREIGN KEY (`RoleId`) REFERENCES `fn_identity_role` (`Id`);
ALTER TABLE `fn_identity_role_permission` ADD CONSTRAINT `FK_fn_identity_role_permission_Role` FOREIGN KEY (`RoleId`) REFERENCES `fn_identity_role` (`Id`);
ALTER TABLE `fn_identity_user_mfa_recovery_code` ADD CONSTRAINT `FK_fn_identity_user_mfa_recovery_code_UserId` FOREIGN KEY (`UserId`) REFERENCES `fn_identity_user` (`Id`);
ALTER TABLE `fn_identity_user_profile` ADD CONSTRAINT `FK_fn_identity_user_profile_User` FOREIGN KEY (`UserId`) REFERENCES `fn_identity_user` (`Id`);
ALTER TABLE `fn_identity_user_registration_way` ADD CONSTRAINT `FK_fn_identity_user_registration_way_Role` FOREIGN KEY (`RoleId`) REFERENCES `fn_identity_role` (`Id`);
ALTER TABLE `fn_identity_user_role` ADD CONSTRAINT `FK_fn_identity_user_role_Role` FOREIGN KEY (`RoleId`) REFERENCES `fn_identity_role` (`Id`);
ALTER TABLE `fn_identity_user_role` ADD CONSTRAINT `FK_fn_identity_user_role_User` FOREIGN KEY (`UserId`) REFERENCES `fn_identity_user` (`Id`);
ALTER TABLE `fn_identity_user_totp` ADD CONSTRAINT `FK_fn_identity_user_totp_UserId` FOREIGN KEY (`UserId`) REFERENCES `fn_identity_user` (`Id`);
ALTER TABLE `fn_jobs_schedule` ADD CONSTRAINT `FK_fn_jobs_schedule_Definition` FOREIGN KEY (`JobDefinitionId`) REFERENCES `fn_jobs_definition` (`Id`);
ALTER TABLE `fn_mqtt_message` ADD CONSTRAINT `FK_fn_mqtt_message_Client` FOREIGN KEY (`ClientId`) REFERENCES `fn_mqtt_client` (`Id`);
ALTER TABLE `fn_notifications_announcement_read_receipt` ADD CONSTRAINT `FK_fn_notifications_announcement_read_receipt_Announcement` FOREIGN KEY (`AnnouncementId`) REFERENCES `fn_notifications_announcement` (`Id`);
ALTER TABLE `fn_notifications_announcement_target_organization` ADD CONSTRAINT `FK_fn_notif_ann_target_org_Announcement` FOREIGN KEY (`AnnouncementId`) REFERENCES `fn_notifications_announcement` (`Id`);
ALTER TABLE `fn_notifications_announcement_target_user` ADD CONSTRAINT `FK_fn_notifications_announcement_target_user_Announcement` FOREIGN KEY (`AnnouncementId`) REFERENCES `fn_notifications_announcement` (`Id`);
ALTER TABLE `fn_notifications_binding_version` ADD CONSTRAINT `FK_fn_notifications_binding_version_Binding` FOREIGN KEY (`BindingId`) REFERENCES `fn_notifications_binding` (`Id`);
ALTER TABLE `fn_notifications_delivery` ADD CONSTRAINT `FK_fn_notifications_delivery_BindingVersion` FOREIGN KEY (`BindingVersionId`) REFERENCES `fn_notifications_binding_version` (`Id`);
ALTER TABLE `fn_notifications_delivery` ADD CONSTRAINT `FK_fn_notifications_delivery_Intent` FOREIGN KEY (`IntentId`) REFERENCES `fn_notifications_intent` (`Id`);
ALTER TABLE `fn_notifications_delivery` ADD CONSTRAINT `FK_fn_notifications_delivery_ProfileVersion` FOREIGN KEY (`ProviderProfileVersionId`) REFERENCES `fn_notifications_provider_profile_version` (`Id`);
ALTER TABLE `fn_notifications_delivery` ADD CONSTRAINT `FK_fn_notifications_delivery_Recipient` FOREIGN KEY (`RecipientId`) REFERENCES `fn_notifications_recipient` (`Id`);
ALTER TABLE `fn_notifications_delivery_attempt` ADD CONSTRAINT `FK_fn_notifications_attempt_Delivery` FOREIGN KEY (`DeliveryId`) REFERENCES `fn_notifications_delivery` (`Id`);
ALTER TABLE `fn_notifications_domain_audit` ADD CONSTRAINT `FK_fn_notifications_domain_audit_Intent` FOREIGN KEY (`IntentId`) REFERENCES `fn_notifications_intent` (`Id`);
ALTER TABLE `fn_notifications_inbox_message` ADD CONSTRAINT `FK_fn_notifications_inbox_message_Intent` FOREIGN KEY (`IntentId`) REFERENCES `fn_notifications_intent` (`Id`);
ALTER TABLE `fn_notifications_intent` ADD CONSTRAINT `FK_fn_notifications_intent_BindingVersion` FOREIGN KEY (`BindingVersionId`) REFERENCES `fn_notifications_binding_version` (`Id`);
ALTER TABLE `fn_notifications_intent` ADD CONSTRAINT `FK_fn_notifications_intent_TemplateVersion` FOREIGN KEY (`TemplateVersionId`) REFERENCES `fn_notifications_template_version` (`Id`);
ALTER TABLE `fn_notifications_intent_attachment` ADD CONSTRAINT `FK_fn_notifications_intent_attachment_Intent` FOREIGN KEY (`IntentId`) REFERENCES `fn_notifications_intent` (`Id`);
ALTER TABLE `fn_notifications_provider_profile_version` ADD CONSTRAINT `FK_fn_notifications_profile_version_Profile` FOREIGN KEY (`ProfileId`) REFERENCES `fn_notifications_provider_profile` (`Id`);
ALTER TABLE `fn_notifications_quota_counter` ADD CONSTRAINT `FK_fn_notifications_quota_counter_Policy` FOREIGN KEY (`PolicyId`) REFERENCES `fn_notifications_quota_policy` (`Id`);
ALTER TABLE `fn_notifications_quota_reservation` ADD CONSTRAINT `FK_fn_notifications_quota_reservation_Delivery` FOREIGN KEY (`DeliveryId`) REFERENCES `fn_notifications_delivery` (`Id`);
ALTER TABLE `fn_notifications_quota_reservation` ADD CONSTRAINT `FK_fn_notifications_quota_reservation_Policy` FOREIGN KEY (`PolicyId`) REFERENCES `fn_notifications_quota_policy` (`Id`);
ALTER TABLE `fn_notifications_receipt` ADD CONSTRAINT `FK_fn_notifications_receipt_Delivery` FOREIGN KEY (`DeliveryId`) REFERENCES `fn_notifications_delivery` (`Id`);
ALTER TABLE `fn_notifications_recipient` ADD CONSTRAINT `FK_fn_notifications_recipient_Intent` FOREIGN KEY (`IntentId`) REFERENCES `fn_notifications_intent` (`Id`);
ALTER TABLE `fn_notifications_recipient_endpoint` ADD CONSTRAINT `FK_fn_notifications_endpoint_ProfileVersion` FOREIGN KEY (`ProviderProfileVersionId`) REFERENCES `fn_notifications_provider_profile_version` (`Id`);
ALTER TABLE `fn_notifications_recipient_endpoint_challenge` ADD CONSTRAINT `FK_fn_notifications_endpoint_challenge_Endpoint` FOREIGN KEY (`RecipientEndpointId`) REFERENCES `fn_notifications_recipient_endpoint` (`Id`);
ALTER TABLE `fn_notifications_template_version` ADD CONSTRAINT `FK_fn_notifications_template_version_Template` FOREIGN KEY (`TemplateId`) REFERENCES `fn_notifications_template` (`Id`);
ALTER TABLE `fn_organization_position` ADD CONSTRAINT `FK_fn_organization_position_PositionLevel` FOREIGN KEY (`PositionLevelId`) REFERENCES `fn_organization_position_level` (`Id`);
ALTER TABLE `fn_organization_position` ADD CONSTRAINT `FK_fn_organization_position_Unit` FOREIGN KEY (`UnitId`) REFERENCES `fn_organization_unit` (`Id`);
ALTER TABLE `fn_organization_reporting_line` ADD CONSTRAINT `fk_fn_organization_reporting_line_guard` FOREIGN KEY (`TenantId`) REFERENCES `fn_organization_reporting_guard` (`TenantId`);
ALTER TABLE `fn_organization_unit` ADD CONSTRAINT `FK_fn_organization_unit_Parent` FOREIGN KEY (`ParentId`) REFERENCES `fn_organization_unit` (`Id`);
ALTER TABLE `fn_organization_unit_leadership` ADD CONSTRAINT `fk_fn_organization_unit_leadership_unit` FOREIGN KEY (`Id`) REFERENCES `fn_organization_unit` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_organization_user_position` ADD CONSTRAINT `FK_fn_organization_user_position_Position` FOREIGN KEY (`PositionId`) REFERENCES `fn_organization_position` (`Id`);
ALTER TABLE `fn_organization_user_unit` ADD CONSTRAINT `FK_fn_organization_user_unit_Unit` FOREIGN KEY (`UnitId`) REFERENCES `fn_organization_unit` (`Id`);
ALTER TABLE `fn_platform_backup_run` ADD CONSTRAINT `FK_fn_platform_backup_run_Task` FOREIGN KEY (`TaskId`) REFERENCES `fn_platform_backup_task` (`Id`);
ALTER TABLE `fn_platform_release_note_read` ADD CONSTRAINT `FK_fn_platform_release_note_read_ReleaseNote` FOREIGN KEY (`ReleaseNoteId`) REFERENCES `fn_platform_release_note` (`Id`);
ALTER TABLE `fn_regions_administrative_region` ADD CONSTRAINT `FK_fn_regions_administrative_region_Parent` FOREIGN KEY (`ParentId`) REFERENCES `fn_regions_administrative_region` (`Id`);
ALTER TABLE `fn_seed_run_item` ADD CONSTRAINT `FK_fn_seed_run_item_Run` FOREIGN KEY (`RunId`) REFERENCES `fn_seed_run` (`Id`);
ALTER TABLE `fn_serialnumbers_allocation` ADD CONSTRAINT `FK_fn_serialnumbers_allocation_Rule` FOREIGN KEY (`RuleId`) REFERENCES `fn_serialnumbers_rule` (`Id`);
ALTER TABLE `fn_serialnumbers_approval_cmd` ADD CONSTRAINT `fk_fn_serialnumbers_approval_cmd_rule` FOREIGN KEY (`RuleId`) REFERENCES `fn_serialnumbers_rule` (`Id`);
ALTER TABLE `fn_serialnumbers_counter` ADD CONSTRAINT `FK_fn_serialnumbers_counter_Rule` FOREIGN KEY (`RuleId`) REFERENCES `fn_serialnumbers_rule` (`Id`);
ALTER TABLE `fn_settings_dict_item` ADD CONSTRAINT `FK_fn_settings_dict_item_Type` FOREIGN KEY (`DictTypeId`) REFERENCES `fn_settings_dict_type` (`Id`);
ALTER TABLE `fn_tenancy_tenant` ADD CONSTRAINT `FK_fn_tenancy_tenant_Package` FOREIGN KEY (`TenantPackageId`) REFERENCES `fn_tenancy_tenant_package` (`Id`);
ALTER TABLE `fn_workflow_action_evidence` ADD CONSTRAINT `fk_fn_workflow_action_evidence_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_action_evidence` ADD CONSTRAINT `fk_fn_workflow_action_evidence_step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_action_evidence` ADD CONSTRAINT `fk_fn_workflow_action_evidence_todo` FOREIGN KEY (`TodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_action_record` ADD CONSTRAINT `FK_fn_workflow_action_record_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_action_record` ADD CONSTRAINT `FK_fn_workflow_action_record_Step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_action_record` ADD CONSTRAINT `FK_fn_workflow_action_record_Todo` FOREIGN KEY (`TodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_activation_binding` ADD CONSTRAINT `fk_fn_workflow_activation_binding_epoch` FOREIGN KEY (`ExecutionEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_activation_binding` ADD CONSTRAINT `fk_fn_workflow_activation_binding_source` FOREIGN KEY (`StepId`, `SourceEpochId`) REFERENCES `fn_workflow_step` (`Id`, `ExecutionEpochId`);
ALTER TABLE `fn_workflow_activation_binding` ADD CONSTRAINT `fk_fn_workflow_activation_binding_step` FOREIGN KEY (`StepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_activity_result` ADD CONSTRAINT `fk_fn_workflow_activity_result_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_activity_result` ADD CONSTRAINT `fk_fn_workflow_activity_result_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_activity_work` ADD CONSTRAINT `fk_fn_workflow_activity_work_epoch` FOREIGN KEY (`ExecutionEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_activity_work` ADD CONSTRAINT `fk_fn_workflow_activity_work_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_activity_work` ADD CONSTRAINT `fk_fn_workflow_activity_work_resume_barrier` FOREIGN KEY (`ResumeBarrierId`) REFERENCES `fn_workflow_async_barrier` (`Id`);
ALTER TABLE `fn_workflow_activity_work` ADD CONSTRAINT `fk_fn_workflow_activity_work_return` FOREIGN KEY (`ReturnRoundId`, `InstanceId`) REFERENCES `fn_workflow_return_round` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_activity_work` ADD CONSTRAINT `fk_fn_workflow_activity_work_route` FOREIGN KEY (`RouteDecisionId`, `InstanceId`) REFERENCES `fn_workflow_route_decision` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_activity_work` ADD CONSTRAINT `fk_fn_workflow_activity_work_source` FOREIGN KEY (`SourceStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_approval_group` ADD CONSTRAINT `fk_fn_workflow_approval_group_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_approval_group` ADD CONSTRAINT `fk_fn_workflow_approval_group_step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_approval_slot` ADD CONSTRAINT `fk_fn_workflow_approval_slot_group` FOREIGN KEY (`GroupId`) REFERENCES `fn_workflow_approval_group` (`Id`);
ALTER TABLE `fn_workflow_approval_slot` ADD CONSTRAINT `FK_fn_workflow_approval_slot_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_approval_slot` ADD CONSTRAINT `FK_fn_workflow_approval_slot_Step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_approval_slot` ADD CONSTRAINT `FK_fn_workflow_approval_slot_Todo` FOREIGN KEY (`TodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_async_barrier` ADD CONSTRAINT `fk_fn_workflow_async_barrier_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_async_barrier` ADD CONSTRAINT `fk_fn_workflow_async_barrier_resume_work` FOREIGN KEY (`ResumeWorkId`) REFERENCES `fn_workflow_activity_work` (`Id`);
ALTER TABLE `fn_workflow_async_barrier` ADD CONSTRAINT `fk_fn_workflow_async_barrier_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_branch_merge` ADD CONSTRAINT `fk_fn_workflow_branch_merge_join` FOREIGN KEY (`ParallelJoinId`) REFERENCES `fn_workflow_parallel_join` (`Id`);
ALTER TABLE `fn_workflow_branch_state` ADD CONSTRAINT `fk_fn_workflow_branch_state_join` FOREIGN KEY (`ParallelJoinId`) REFERENCES `fn_workflow_parallel_join` (`Id`);
ALTER TABLE `fn_workflow_business_cmd` ADD CONSTRAINT `fk_fn_workflow_business_cmd_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_business_cmd` ADD CONSTRAINT `fk_fn_workflow_business_cmd_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_calendar` ADD CONSTRAINT `fk_fn_workflow_calendar_latest` FOREIGN KEY (`Id`, `LatestVersionNumber`) REFERENCES `fn_workflow_calendar_version` (`CalendarId`, `VersionNumber`);
ALTER TABLE `fn_workflow_calendar_version` ADD CONSTRAINT `fk_fn_workflow_calendar_version_calendar` FOREIGN KEY (`CalendarId`) REFERENCES `fn_workflow_calendar` (`Id`);
ALTER TABLE `fn_workflow_cc` ADD CONSTRAINT `FK_fn_workflow_cc_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_cc` ADD CONSTRAINT `FK_fn_workflow_cc_Step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_claim` ADD CONSTRAINT `fk_fn_workflow_claim_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_claim` ADD CONSTRAINT `fk_fn_workflow_claim_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_claim` ADD CONSTRAINT `fk_fn_workflow_claim_todo` FOREIGN KEY (`CurrentTodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_claim_attempt` ADD CONSTRAINT `fk_fn_workflow_claim_attempt_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_claim_attempt` ADD CONSTRAINT `fk_fn_workflow_claim_attempt_pool` FOREIGN KEY (`PoolId`) REFERENCES `fn_workflow_claim` (`Id`);
ALTER TABLE `fn_workflow_claim_attempt` ADD CONSTRAINT `fk_fn_workflow_claim_attempt_todo` FOREIGN KEY (`TodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_claim_candidate` ADD CONSTRAINT `fk_fn_workflow_claim_candidate_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_claim_candidate` ADD CONSTRAINT `fk_fn_workflow_claim_candidate_pool` FOREIGN KEY (`PoolId`) REFERENCES `fn_workflow_claim` (`Id`);
ALTER TABLE `fn_workflow_collaboration_admission` ADD CONSTRAINT `fk_fn_workflow_collaboration_admission_grant` FOREIGN KEY (`GrantId`) REFERENCES `fn_workflow_collaboration_grant` (`Id`);
ALTER TABLE `fn_workflow_collaboration_call` ADD CONSTRAINT `fk_fn_workflow_collaboration_call_epoch` FOREIGN KEY (`Id`, `ExecutionEpochId`) REFERENCES `fn_workflow_step` (`Id`, `ExecutionEpochId`);
ALTER TABLE `fn_workflow_collaboration_call` ADD CONSTRAINT `fk_fn_workflow_collaboration_call_grant` FOREIGN KEY (`GrantId`, `TenantScopeKey`) REFERENCES `fn_workflow_collaboration_grant` (`Id`, `SourceTenantScopeKey`);
ALTER TABLE `fn_workflow_collaboration_call` ADD CONSTRAINT `fk_fn_workflow_collaboration_call_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_collaboration_call` ADD CONSTRAINT `fk_fn_workflow_collaboration_call_step` FOREIGN KEY (`Id`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_collaboration_control` ADD CONSTRAINT `fk_fn_workflow_collaboration_control_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_collaboration_admission` (`Id`);
ALTER TABLE `fn_workflow_collaboration_delivery` ADD CONSTRAINT `fk_fn_workflow_collaboration_delivery_call` FOREIGN KEY (`CallId`, `TenantScopeKey`) REFERENCES `fn_workflow_collaboration_call` (`Id`, `TenantScopeKey`);
ALTER TABLE `fn_workflow_collaboration_grant` ADD CONSTRAINT `fk_fn_workflow_collaboration_grant_definition` FOREIGN KEY (`SourceDefinitionId`) REFERENCES `fn_workflow_definition` (`Id`);
ALTER TABLE `fn_workflow_collaboration_grant` ADD CONSTRAINT `fk_fn_workflow_collaboration_grant_form` FOREIGN KEY (`SourceFormVersionId`) REFERENCES `fn_workflow_form_version` (`Id`);
ALTER TABLE `fn_workflow_collaboration_grant` ADD CONSTRAINT `fk_fn_workflow_collaboration_grant_target` FOREIGN KEY (`TargetDefinitionVersionId`) REFERENCES `fn_workflow_definition_version` (`Id`);
ALTER TABLE `fn_workflow_collaboration_grant_action` ADD CONSTRAINT `fk_fn_workflow_collaboration_grant_action_grant` FOREIGN KEY (`GrantId`) REFERENCES `fn_workflow_collaboration_grant` (`Id`);
ALTER TABLE `fn_workflow_collaboration_origin` ADD CONSTRAINT `fk_fn_workflow_collaboration_origin_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_collaboration_admission` (`Id`);
ALTER TABLE `fn_workflow_collaboration_origin` ADD CONSTRAINT `fk_fn_workflow_collaboration_origin_instance` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_collaboration_origin` ADD CONSTRAINT `fk_fn_workflow_collaboration_origin_root` FOREIGN KEY (`RootInstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_connector_attempt` ADD CONSTRAINT `fk_fn_workflow_connector_attempt_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_connector_call` (`Id`);
ALTER TABLE `fn_workflow_connector_call` ADD CONSTRAINT `fk_fn_workflow_connector_call_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_connector_call` ADD CONSTRAINT `fk_fn_workflow_connector_call_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_connector_resolution` ADD CONSTRAINT `fk_fn_workflow_connector_resolution_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_connector_call` (`Id`);
ALTER TABLE `fn_workflow_connector_resolution` ADD CONSTRAINT `fk_fn_workflow_connector_resolution_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_countersign_chain` ADD CONSTRAINT `FK_fn_workflow_countersign_chain_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_countersign_chain` ADD CONSTRAINT `FK_fn_workflow_countersign_chain_OriginTodo` FOREIGN KEY (`OriginTodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_countersign_chain` ADD CONSTRAINT `FK_fn_workflow_countersign_chain_Step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_countersign_item` ADD CONSTRAINT `FK_fn_workflow_countersign_item_Chain` FOREIGN KEY (`ChainId`) REFERENCES `fn_workflow_countersign_chain` (`Id`);
ALTER TABLE `fn_workflow_countersign_item` ADD CONSTRAINT `FK_fn_workflow_countersign_item_Todo` FOREIGN KEY (`TodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_definition_draft` ADD CONSTRAINT `FK_fn_workflow_definition_draft_Definition` FOREIGN KEY (`DefinitionId`) REFERENCES `fn_workflow_definition` (`Id`);
ALTER TABLE `fn_workflow_definition_version` ADD CONSTRAINT `FK_fn_workflow_definition_version_Definition` FOREIGN KEY (`DefinitionId`) REFERENCES `fn_workflow_definition` (`Id`);
ALTER TABLE `fn_workflow_definition_version` ADD CONSTRAINT `FK_fn_workflow_definition_version_FormVersion` FOREIGN KEY (`FormVersionId`) REFERENCES `fn_workflow_form_version` (`Id`);
ALTER TABLE `fn_workflow_delay` ADD CONSTRAINT `fk_fn_workflow_delay_calendar_version` FOREIGN KEY (`CalendarVersionId`) REFERENCES `fn_workflow_calendar_version` (`Id`);
ALTER TABLE `fn_workflow_delay` ADD CONSTRAINT `fk_fn_workflow_delay_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_delay` ADD CONSTRAINT `fk_fn_workflow_delay_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_domain_audit` ADD CONSTRAINT `FK_fn_workflow_domain_audit_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_exec_budget` ADD CONSTRAINT `fk_fn_workflow_exec_budget_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_execution_epoch` ADD CONSTRAINT `fk_fn_workflow_execution_epoch_cause` FOREIGN KEY (`CauseStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_execution_epoch` ADD CONSTRAINT `fk_fn_workflow_execution_epoch_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_execution_epoch` ADD CONSTRAINT `fk_fn_workflow_execution_epoch_parent` FOREIGN KEY (`ParentEpochId`, `ParentInstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_execution_log` ADD CONSTRAINT `FK_fn_workflow_execution_log_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_execution_log` ADD CONSTRAINT `FK_fn_workflow_execution_log_Step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_file_read_reference` ADD CONSTRAINT `fk_fn_workflow_file_read_reference_attachment` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_form_submission_attachment` (`Id`);
ALTER TABLE `fn_workflow_file_read_reference` ADD CONSTRAINT `fk_fn_workflow_file_read_reference_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_collaboration_admission` (`Id`);
ALTER TABLE `fn_workflow_file_read_reference` ADD CONSTRAINT `fk_fn_workflow_file_read_reference_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_fork_context` ADD CONSTRAINT `fk_fn_workflow_fork_context_join` FOREIGN KEY (`ParallelJoinId`) REFERENCES `fn_workflow_parallel_join` (`Id`);
ALTER TABLE `fn_workflow_fork_context` ADD CONSTRAINT `fk_fn_workflow_fork_context_parent` FOREIGN KEY (`ParentParallelJoinId`) REFERENCES `fn_workflow_parallel_join` (`Id`);
ALTER TABLE `fn_workflow_form_design_asset` ADD CONSTRAINT `fk_fn_workflow_form_design_asset_owner` FOREIGN KEY (`FormId`) REFERENCES `fn_workflow_form_definition` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_workflow_form_design_snapshot` ADD CONSTRAINT `fk_fn_workflow_form_design_snapshot_owner` FOREIGN KEY (`FormVersionId`) REFERENCES `fn_workflow_form_version` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_workflow_form_submission` ADD CONSTRAINT `FK_fn_workflow_form_submission_FormVersion` FOREIGN KEY (`FormVersionId`) REFERENCES `fn_workflow_form_version` (`Id`);
ALTER TABLE `fn_workflow_form_submission` ADD CONSTRAINT `FK_fn_workflow_form_submission_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_form_submission_attachment` ADD CONSTRAINT `FK_fn_workflow_form_submission_attachment_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_form_submission_attachment` ADD CONSTRAINT `FK_fn_workflow_form_submission_attachment_Submission` FOREIGN KEY (`SubmissionId`) REFERENCES `fn_workflow_form_submission` (`Id`);
ALTER TABLE `fn_workflow_form_version` ADD CONSTRAINT `FK_fn_workflow_form_version_Definition` FOREIGN KEY (`FormDefinitionId`) REFERENCES `fn_workflow_form_definition` (`Id`);
ALTER TABLE `fn_workflow_instance` ADD CONSTRAINT `FK_fn_workflow_instance_DefinitionVersion` FOREIGN KEY (`DefinitionVersionId`) REFERENCES `fn_workflow_definition_version` (`Id`);
ALTER TABLE `fn_workflow_instance` ADD CONSTRAINT `FK_fn_workflow_instance_FormVersion` FOREIGN KEY (`FormVersionId`) REFERENCES `fn_workflow_form_version` (`Id`);
ALTER TABLE `fn_workflow_manual_reminder` ADD CONSTRAINT `fk_fn_workflow_manual_reminder_action` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_action_record` (`Id`);
ALTER TABLE `fn_workflow_manual_reminder` ADD CONSTRAINT `fk_fn_workflow_manual_reminder_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_manual_reminder` ADD CONSTRAINT `fk_fn_workflow_manual_reminder_step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_parallel_branch_arrival` ADD CONSTRAINT `FK_fn_workflow_parallel_branch_arrival_Join` FOREIGN KEY (`ParallelJoinId`) REFERENCES `fn_workflow_parallel_join` (`Id`);
ALTER TABLE `fn_workflow_parallel_branch_arrival` ADD CONSTRAINT `fk_fn_workflow_parallel_branch_arrival_root_join` FOREIGN KEY (`ParallelJoinId`, `InstanceId`) REFERENCES `fn_workflow_parallel_join` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_parallel_branch_arrival` ADD CONSTRAINT `fk_fn_workflow_parallel_branch_arrival_source` FOREIGN KEY (`SourceStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_parallel_join` ADD CONSTRAINT `fk_fn_workflow_parallel_join_epoch` FOREIGN KEY (`ExecutionEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_parallel_join` ADD CONSTRAINT `fk_fn_workflow_parallel_join_fork_step` FOREIGN KEY (`ForkStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_parallel_join` ADD CONSTRAINT `FK_fn_workflow_parallel_join_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_recovery_task` ADD CONSTRAINT `FK_fn_workflow_recovery_task_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_recovery_task` ADD CONSTRAINT `FK_fn_workflow_recovery_task_Step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_region_frame` ADD CONSTRAINT `fk_fn_workflow_region_frame_epoch` FOREIGN KEY (`ExecutionEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_region_frame` ADD CONSTRAINT `fk_fn_workflow_region_frame_fork` FOREIGN KEY (`ParentForkActivationId`, `InstanceId`) REFERENCES `fn_workflow_parallel_join` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_region_frame` ADD CONSTRAINT `fk_fn_workflow_region_frame_version` FOREIGN KEY (`InstanceId`, `DefinitionVersionId`) REFERENCES `fn_workflow_instance` (`Id`, `DefinitionVersionId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_entry_epoch` FOREIGN KEY (`EntrySourceEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_epoch` FOREIGN KEY (`Id`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_exit` FOREIGN KEY (`ExitStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_exit_epoch` FOREIGN KEY (`ExitSourceEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_fork` FOREIGN KEY (`ParallelJoinId`, `InstanceId`) REFERENCES `fn_workflow_parallel_join` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_parent_epoch` FOREIGN KEY (`ParentEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_source` FOREIGN KEY (`SourceStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_source_fork` FOREIGN KEY (`SourceParallelJoinId`, `InstanceId`) REFERENCES `fn_workflow_parallel_join` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_target` FOREIGN KEY (`TargetStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_return_round` ADD CONSTRAINT `fk_fn_workflow_return_round_version` FOREIGN KEY (`InstanceId`, `DefinitionVersionId`) REFERENCES `fn_workflow_instance` (`Id`, `DefinitionVersionId`);
ALTER TABLE `fn_workflow_route_decision` ADD CONSTRAINT `fk_fn_workflow_route_decision_source_epoch` FOREIGN KEY (`ExecutionEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_route_decision` ADD CONSTRAINT `fk_fn_workflow_route_decision_source_fork` FOREIGN KEY (`ParallelJoinId`, `InstanceId`) REFERENCES `fn_workflow_parallel_join` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_route_decision` ADD CONSTRAINT `fk_fn_workflow_route_decision_step` FOREIGN KEY (`Id`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_route_decision` ADD CONSTRAINT `fk_fn_workflow_route_decision_target_epoch` FOREIGN KEY (`TargetEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_route_decision` ADD CONSTRAINT `fk_fn_workflow_route_decision_target_fork` FOREIGN KEY (`TargetParallelJoinId`, `InstanceId`) REFERENCES `fn_workflow_parallel_join` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_route_decision` ADD CONSTRAINT `fk_fn_workflow_route_decision_version` FOREIGN KEY (`InstanceId`, `DefinitionVersionId`) REFERENCES `fn_workflow_instance` (`Id`, `DefinitionVersionId`);
ALTER TABLE `fn_workflow_route_resolution` ADD CONSTRAINT `fk_fn_workflow_route_resolution_route` FOREIGN KEY (`RouteId`, `InstanceId`) REFERENCES `fn_workflow_route_decision` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_sla` ADD CONSTRAINT `fk_fn_workflow_sla_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_sla` ADD CONSTRAINT `fk_fn_workflow_sla_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_start_receipt` ADD CONSTRAINT `fk_fn_workflow_start_receipt_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_starter_selection` ADD CONSTRAINT `fk_fn_workflow_starter_selection_instance` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_step` ADD CONSTRAINT `fk_fn_workflow_step_epoch` FOREIGN KEY (`ExecutionEpochId`, `InstanceId`) REFERENCES `fn_workflow_execution_epoch` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_step` ADD CONSTRAINT `FK_fn_workflow_step_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_step_cause` ADD CONSTRAINT `fk_fn_workflow_step_cause_child` FOREIGN KEY (`StepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_step_cause` ADD CONSTRAINT `fk_fn_workflow_step_cause_parent` FOREIGN KEY (`ParentStepId`, `InstanceId`) REFERENCES `fn_workflow_step` (`Id`, `InstanceId`);
ALTER TABLE `fn_workflow_subprocess_call` ADD CONSTRAINT `fk_fn_workflow_subprocess_call_epoch` FOREIGN KEY (`Id`, `ExecutionEpochId`) REFERENCES `fn_workflow_step` (`Id`, `ExecutionEpochId`);
ALTER TABLE `fn_workflow_subprocess_call` ADD CONSTRAINT `fk_fn_workflow_subprocess_call_form` FOREIGN KEY (`ChildFormVersionId`) REFERENCES `fn_workflow_form_version` (`Id`);
ALTER TABLE `fn_workflow_subprocess_call` ADD CONSTRAINT `fk_fn_workflow_subprocess_call_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_subprocess_call` ADD CONSTRAINT `fk_fn_workflow_subprocess_call_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_subprocess_call` ADD CONSTRAINT `fk_fn_workflow_subprocess_call_version` FOREIGN KEY (`ChildDefinitionVersionId`) REFERENCES `fn_workflow_definition_version` (`Id`);
ALTER TABLE `fn_workflow_subprocess_choice` ADD CONSTRAINT `fk_fn_workflow_subprocess_choice_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_subprocess_choice` ADD CONSTRAINT `fk_fn_workflow_subprocess_choice_item` FOREIGN KEY (`ItemId`) REFERENCES `fn_workflow_subprocess_item` (`Id`);
ALTER TABLE `fn_workflow_subprocess_choice` ADD CONSTRAINT `fk_fn_workflow_subprocess_choice_set` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_subprocess_set` (`CallId`);
ALTER TABLE `fn_workflow_subprocess_item` ADD CONSTRAINT `fk_fn_workflow_subprocess_item_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_subprocess_call` (`Id`);
ALTER TABLE `fn_workflow_subprocess_item` ADD CONSTRAINT `fk_fn_workflow_subprocess_item_child` FOREIGN KEY (`ChildInstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_subprocess_item` ADD CONSTRAINT `fk_fn_workflow_subprocess_item_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_subprocess_ref` ADD CONSTRAINT `fk_fn_workflow_subprocess_ref_child` FOREIGN KEY (`ChildVersionId`) REFERENCES `fn_workflow_definition_version` (`Id`);
ALTER TABLE `fn_workflow_subprocess_ref` ADD CONSTRAINT `fk_fn_workflow_subprocess_ref_parent` FOREIGN KEY (`ParentVersionId`) REFERENCES `fn_workflow_definition_version` (`Id`);
ALTER TABLE `fn_workflow_subprocess_set` ADD CONSTRAINT `fk_fn_workflow_subprocess_set_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_subprocess_call` (`Id`);
ALTER TABLE `fn_workflow_subprocess_set` ADD CONSTRAINT `fk_fn_workflow_subprocess_set_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_subprocess_timeout` ADD CONSTRAINT `fk_fn_workflow_subprocess_timeout_call` FOREIGN KEY (`CallId`) REFERENCES `fn_workflow_subprocess_call` (`Id`);
ALTER TABLE `fn_workflow_subprocess_timeout` ADD CONSTRAINT `fk_fn_workflow_subprocess_timeout_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_task` ADD CONSTRAINT `fk_fn_workflow_task_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_task` ADD CONSTRAINT `fk_fn_workflow_task_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_task_member` ADD CONSTRAINT `fk_fn_workflow_task_member_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_task_member` ADD CONSTRAINT `fk_fn_workflow_task_member_task` FOREIGN KEY (`TaskId`) REFERENCES `fn_workflow_task` (`Id`);
ALTER TABLE `fn_workflow_task_member` ADD CONSTRAINT `fk_fn_workflow_task_member_todo` FOREIGN KEY (`TodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_todo` ADD CONSTRAINT `FK_fn_workflow_todo_Instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_todo` ADD CONSTRAINT `FK_fn_workflow_todo_Step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_ballot` FOREIGN KEY (`VoteBallotId`) REFERENCES `fn_workflow_vote_ballot` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_claim_attempt` FOREIGN KEY (`ClaimAttemptId`) REFERENCES `fn_workflow_claim_attempt` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_from` FOREIGN KEY (`FromTodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_origin` FOREIGN KEY (`OriginTodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_slot` FOREIGN KEY (`SlotId`) REFERENCES `fn_workflow_approval_slot` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_step` FOREIGN KEY (`StepId`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_task_member` FOREIGN KEY (`TaskMemberId`) REFERENCES `fn_workflow_task_member` (`Id`);
ALTER TABLE `fn_workflow_todo_transfer` ADD CONSTRAINT `fk_fn_workflow_todo_transfer_to` FOREIGN KEY (`ToTodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_todo_view` ADD CONSTRAINT `fk_fn_workflow_todo_view_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_todo_view` ADD CONSTRAINT `fk_fn_workflow_todo_view_todo` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_vote` ADD CONSTRAINT `fk_fn_workflow_vote_form_binding` FOREIGN KEY (`FormBindingId`) REFERENCES `fn_workflow_vote_form` (`Id`);
ALTER TABLE `fn_workflow_vote` ADD CONSTRAINT `fk_fn_workflow_vote_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_vote` ADD CONSTRAINT `fk_fn_workflow_vote_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_step` (`Id`);
ALTER TABLE `fn_workflow_vote_attachment` ADD CONSTRAINT `fk_fn_workflow_vote_attachment_ballot` FOREIGN KEY (`BallotId`) REFERENCES `fn_workflow_vote_ballot` (`Id`);
ALTER TABLE `fn_workflow_vote_attachment` ADD CONSTRAINT `fk_fn_workflow_vote_attachment_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_vote_ballot` ADD CONSTRAINT `fk_fn_workflow_vote_ballot_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_vote_ballot` ADD CONSTRAINT `fk_fn_workflow_vote_ballot_todo` FOREIGN KEY (`TodoId`) REFERENCES `fn_workflow_todo` (`Id`);
ALTER TABLE `fn_workflow_vote_ballot` ADD CONSTRAINT `fk_fn_workflow_vote_ballot_vote` FOREIGN KEY (`VoteId`) REFERENCES `fn_workflow_vote` (`Id`);
ALTER TABLE `fn_workflow_vote_form` ADD CONSTRAINT `fk_fn_workflow_vote_form_ballot_form_version` FOREIGN KEY (`BallotFormVersionId`) REFERENCES `fn_workflow_form_version` (`Id`);
ALTER TABLE `fn_workflow_vote_form` ADD CONSTRAINT `fk_fn_workflow_vote_form_definition_version` FOREIGN KEY (`DefinitionVersionId`) REFERENCES `fn_workflow_definition_version` (`Id`) ON DELETE CASCADE;
ALTER TABLE `fn_workflow_vote_view` ADD CONSTRAINT `fk_fn_workflow_vote_view_ballot` FOREIGN KEY (`BallotId`) REFERENCES `fn_workflow_vote_ballot` (`Id`);
ALTER TABLE `fn_workflow_vote_view` ADD CONSTRAINT `fk_fn_workflow_vote_view_instance` FOREIGN KEY (`InstanceId`) REFERENCES `fn_workflow_instance` (`Id`);
ALTER TABLE `fn_workflow_vote_view` ADD CONSTRAINT `fk_fn_workflow_vote_view_step` FOREIGN KEY (`Id`) REFERENCES `fn_workflow_todo` (`Id`);
CREATE TRIGGER TR_fn_workflow_definition_version_Immutable BEFORE UPDATE ON fn_workflow_definition_version FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Published workflow definition versions are immutable.';
CREATE TRIGGER TR_fn_workflow_form_version_Immutable BEFORE UPDATE ON fn_workflow_form_version FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Published workflow form versions are immutable.';
CREATE TRIGGER TR_fn_notifications_template_version_Immutable BEFORE UPDATE ON fn_notifications_template_version FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Published notification template versions are immutable.';
CREATE TRIGGER TR_fn_notifications_profile_version_Immutable BEFORE UPDATE ON fn_notifications_provider_profile_version FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Published notification provider profile versions are immutable.';
CREATE TRIGGER TR_fn_notifications_binding_version_Immutable BEFORE UPDATE ON fn_notifications_binding_version FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Published notification binding versions are immutable.';
INSERT INTO fn_cryptography_key (Id, KeyKey, DisplayName, Description, Algorithm, Purpose, PublicKeyHex, PublicKeyFingerprint, Status, SortOrder, CreatedAtUtc, UpdatedAtUtc) VALUES (UNHEX('01956000000170008000000000000002'),'host-integration-signing','Host 集成载荷签名密钥','用于受控 SM2 签名/验签首个场景的 Host 级示例密钥；私钥仅通过部署配置注入。','sm2','integration-payload-signature','a17ff2e8117499f878cb5b81390a1f9c11384a32545463f577c674a3e233fd9b216dc58485160d62648e505b8e77d1bca31c79dfd7609caf28666d1b0454d90e','6dc3bfe99bbafa5ddafa8a4c47536c2e42d9ccc5548d417d221f2d3f952737e2','active',10,UTC_TIMESTAMP(6),NULL);
INSERT INTO fn_document_category_guard (Id, Version) VALUES (UNHEX('019A1900000070008000000000000001'),1);
INSERT INTO fn_document_taxonomy_write_guard (Id, TenantId) VALUES (UNHEX('01A12EF8D3607D8991F67E58DDBFCD73'),NULL);
INSERT INTO fn_document_taxonomy_write_guard (Id, TenantId) VALUES (UNHEX('01A12EF8D36C78D9B24B93AA39BE0747'),NULL);
INSERT INTO fn_identity_registration_policy (Id, IsPublicRegistrationEnabled, RegistrationMode, UpdatedAtUtc, Version) VALUES (UNHEX('00000000000040008000000000000001'),0,1,UTC_TIMESTAMP(6),1);
INSERT INTO fn_messaging_cdc_heartbeat (Id, UpdatedAtUtc) VALUES (UNHEX('01941F297C0070008000000000000001'),UTC_TIMESTAMP(6));
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.organization.unit.changed',1,'organization.unit-changed.v1',0,0,UNHEX('01989ABCDEF070008000000000000001'),UTC_TIMESTAMP(6),NULL,NULL,'Initial legacy ownership baseline',NULL,NULL,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.cancelled',1,'workflow.collaboration.cancelled.v1',0,0,UNHEX('01989ABCDEF070008000000000000001'),UTC_TIMESTAMP(6),NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.completed',1,'workflow.collaboration.completed.v1',0,0,UNHEX('01989ABCDEF070008000000000000001'),UTC_TIMESTAMP(6),NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.created',1,'workflow.collaboration.created.v1',0,0,UNHEX('01989ABCDEF070008000000000000001'),UTC_TIMESTAMP(6),NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.requested',1,'workflow.collaboration.requested.v1',0,0,UNHEX('01989ABCDEF070008000000000000001'),UTC_TIMESTAMP(6),NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,NULL,NULL,NULL);
INSERT INTO fn_mqtt_client (Id, ClientKey, DisplayName, Description, TenantId, IsEnabled, SortOrder, CreatedAtUtc, UpdatedAtUtc) VALUES (UNHEX('01956000000170008000000000000001'),'host-control-plane','Host 控制面客户端','用于受控发布场景验证的 Host 级 MQTT 客户端登记项。',NULL,1,10,UTC_TIMESTAMP(6),NULL);
INSERT INTO fn_ocr_provider_config (Id, ProviderKey, Name, BaseUrl, ApiKeyProtected, IsEnabled, LastTestedAtUtc, LastTestStatusKey, LastTestMessage, CreatedAtUtc, UpdatedAtUtc, Version) VALUES (UNHEX('018FCD80000070008000000000000080'),'paddle_ocr_id_card','PaddleOCR 身份证识别','http://localhost:8080',NULL,0,NULL,NULL,NULL,UTC_TIMESTAMP(6),NULL,1);
INSERT INTO fn_pre_v1_naming_contract_state (Id, SchemaMode, DestructiveDdlApprovalId, UpdatedAtUtc) VALUES (1,'Contracted','initial-baseline',UTC_TIMESTAMP(6));
INSERT INTO fn_tenancy_lifecycle_guard (Id, Version) VALUES (UNHEX('019A490651A070008000000000000001'),1);
INSERT INTO fn_tenancy_settings (Id, EntitlementEnforcementPhase, UpdatedAtUtc, Version) VALUES (UNHEX('00000000000040008000000000000010'),'Compatibility',UTC_TIMESTAMP(6),1);
INSERT INTO fn_uuid_contract_state (Id, SchemaMode, DestructiveDdlApprovalId, UpdatedAtUtc) VALUES (1,'Binary16','initial-baseline',UTC_TIMESTAMP(6));
INSERT INTO fn_document_item_write_guard (Id, TenantId) VALUES (UNHEX('01A12EB30272733D910A117839AE8C66'),NULL);
CREATE PROCEDURE fn_messaging_lock_producer(IN p_MessageType VARCHAR(128), IN p_SchemaVersion INT)
SQL SECURITY DEFINER
SELECT CASE WHEN RollbackState = 1 THEN -1 ELSE CurrentOwner END
FROM fn_messaging_stream_ownership
WHERE MessageType = p_MessageType COLLATE utf8mb4_0900_ai_ci AND SchemaVersion = p_SchemaVersion
FOR UPDATE;
