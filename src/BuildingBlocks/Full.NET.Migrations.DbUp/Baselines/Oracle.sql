-- 完整部署初始结构，按表、索引、外键、注释、初始化数据的顺序执行。
CREATE TABLE fn_ai_agent_approval (
    Id RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    TenantId RAW(16),
    RunId RAW(16) NOT NULL,
    OperationId RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    ToolName VARCHAR2(128 CHAR) NOT NULL,
    ToolVersion NUMBER(10) NOT NULL,
    ArgumentsHash VARCHAR2(64 CHAR) NOT NULL,
    ArgumentsProtected CLOB NOT NULL,
    PolicyVersion NUMBER(10) NOT NULL,
    PresentationJson CLOB NOT NULL,
    RequestedBy RAW(16) NOT NULL,
    ApproverId RAW(16),
    DecisionKey VARCHAR2(16 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    ConsumedAtUtc TIMESTAMP(6),
    Version NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_agent_approval PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_agent_approval_Operation UNIQUE (OperationId),
    CONSTRAINT CK_fn_ai_agent_approval_DecisionKey CHECK ((DecisionKey in ('pending','approved','denied')))
);
CREATE TABLE fn_ai_agent_checkpoint (
    Id RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    Sequence NUMBER(19) NOT NULL,
    FormatVersion NUMBER(10) NOT NULL,
    FrameworkVersion VARCHAR2(16 CHAR) NOT NULL,
    DefinitionVersion NUMBER(10) NOT NULL,
    PayloadProtected CLOB NOT NULL,
    Checksum VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_agent_checkpoint PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_agent_checkpoint_Sequence UNIQUE (RunId, Sequence)
);
CREATE TABLE fn_ai_agent_delegation (
    Id RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    TenantId RAW(16),
    GrantorUserId RAW(16) NOT NULL,
    GranteeUserId RAW(16) NOT NULL,
    ToolName VARCHAR2(128 CHAR),
    PermissionCode VARCHAR2(128 CHAR),
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    RevokedAtUtc TIMESTAMP(6),
    Version NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_agent_delegation PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_agent_event (
    Id RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    Sequence NUMBER(19) NOT NULL,
    EventType VARCHAR2(64 CHAR) NOT NULL,
    PayloadVersion NUMBER(10) NOT NULL,
    Payload CLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_agent_event PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_agent_event_Sequence UNIQUE (RunId, Sequence)
);
CREATE TABLE fn_ai_agent_run (
    Id RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    TenantId RAW(16),
    ActorUserId RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    ClientRequestId RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    DefinitionKey VARCHAR2(64 CHAR) NOT NULL,
    DefinitionVersion NUMBER(10) NOT NULL,
    AuthorizationBindingId RAW(16) NOT NULL,
    SecurityStamp VARCHAR2(64 CHAR) NOT NULL,
    ActorScope VARCHAR2(64 CHAR) NOT NULL,
    EffectiveScope VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    BudgetJson CLOB NOT NULL,
    DeadlineAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(19) NOT NULL,
    LeaseOwner VARCHAR2(128 CHAR),
    LeaseEpoch NUMBER(19) NOT NULL,
    LeaseExpiresAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    SessionKind VARCHAR2(32 CHAR) DEFAULT 'refresh' NOT NULL,
    TraceParent VARCHAR2(55 CHAR),
    CONSTRAINT PK_fn_ai_agent_run PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_agent_run_Client UNIQUE (ScopeKey, ActorUserId, ClientRequestId),
    CONSTRAINT CK_fn_ai_agent_run_StatusKey CHECK ((StatusKey in ('queued','running','completed','awaiting_approval','authorization_required','retry_scheduled','reconciliation_required','failed','cancelled','expired')))
);
CREATE TABLE fn_ai_agent_step (
    Id RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    StepKey VARCHAR2(64 CHAR) NOT NULL,
    Attempt NUMBER(10) NOT NULL,
    OperationId RAW(16) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    ModelConfigVersion NUMBER(10),
    ToolVersion NUMBER(10),
    PriceVersionId RAW(16),
    InputTokens NUMBER(19),
    OutputTokens NUMBER(19),
    Cost decimal(20,8),
    Currency VARCHAR2(3 CHAR),
    TraceId VARCHAR2(32 CHAR),
    ArgumentDigest VARCHAR2(64 CHAR),
    ErrorCode VARCHAR2(64 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_agent_step PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_agent_step_Attempt UNIQUE (RunId, StepKey, Attempt),
    CONSTRAINT UX_fn_ai_agent_step_Operation UNIQUE (OperationId),
    CONSTRAINT CK_fn_ai_agent_step_StatusKey CHECK ((StatusKey in ('started','committed','failed')))
);
CREATE TABLE fn_ai_agent_tool_call (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ActorUserId RAW(16) NOT NULL,
    ToolName VARCHAR2(128 CHAR) NOT NULL,
    PermissionCode VARCHAR2(128 CHAR) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    DurationMs NUMBER(10),
    InputSummary VARCHAR2(512 CHAR) NOT NULL,
    OutputSummary VARCHAR2(512 CHAR),
    ErrorCode VARCHAR2(64 CHAR),
    TraceId VARCHAR2(64 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    RunId RAW(16),
    StepId RAW(16),
    ArgumentsHash VARCHAR2(64 CHAR),
    ApprovalId RAW(16),
    ReceiptId RAW(16),
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_ai_agent_tool_call PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_agent_tool_call_StatusKey CHECK ((StatusKey in ('started','succeeded','failed','denied','cancelled')))
);
CREATE TABLE fn_ai_agent_worker_instance (
    InstanceId RAW(16) NOT NULL,
    WorkerRole VARCHAR2(32 CHAR) NOT NULL,
    RuntimeVersion VARCHAR2(16 CHAR) NOT NULL,
    HostProfile VARCHAR2(128 CHAR) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    LastHeartbeatAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_agent_worker_instance PRIMARY KEY (InstanceId)
);
CREATE TABLE fn_ai_budget_scope (
    Id RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    CONSTRAINT PK_fn_ai_budget_scope PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_budget_scope_ScopeKey UNIQUE (ScopeKey)
);
CREATE TABLE fn_ai_chat_message (
    Id RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    RoleKey VARCHAR2(16 CHAR) NOT NULL,
    Content CLOB NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    PromptTokens NUMBER(10),
    CompletionTokens NUMBER(10),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    IsKnowledgeAnswer NUMBER(3) DEFAULT '0' NOT NULL,
    KnowledgeLineage CLOB,
    CONSTRAINT PK_fn_ai_chat_message PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_chat_message_KnowledgeLineage CHECK ((((IsKnowledgeAnswer = 0) and (KnowledgeLineage is null)) or ((IsKnowledgeAnswer = 1) and ((KnowledgeLineage is null) or (length(KnowledgeLineage) between 1 and 16384))))),
    CONSTRAINT CK_fn_ai_chat_message_RoleKey CHECK ((RoleKey in ('user','assistant','system'))),
    CONSTRAINT CK_fn_ai_chat_message_StatusKey CHECK ((StatusKey in ('streaming','completed','cancelled','failed')))
);
CREATE TABLE fn_ai_chat_session (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    OwnerUserId RAW(16) NOT NULL,
    ModelConfigId RAW(16) NOT NULL,
    ModelName VARCHAR2(128 CHAR) NOT NULL,
    Title VARCHAR2(256 CHAR) NOT NULL,
    MessageCount NUMBER(10) DEFAULT '0' NOT NULL,
    LastMessageAtUtc TIMESTAMP(6),
    IsGenerating NUMBER(3) DEFAULT '0' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    GenerationId RAW(16),
    GenerationExpiresAtUtc TIMESTAMP(6),
    GenerationCancellationRequested NUMBER(3) DEFAULT '0' NOT NULL,
    CONSTRAINT PK_fn_ai_chat_session PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_index_grant (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    KnowledgeBaseId RAW(16) NOT NULL,
    OwnerUserId RAW(16) NOT NULL,
    ClientRequestId RAW(16) NOT NULL,
    KnowledgeBaseVersion NUMBER(10) NOT NULL,
    ModelConfigId RAW(16) NOT NULL,
    ModelConfigVersion NUMBER(10) NOT NULL,
    SessionJson CLOB NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    DocumentLimit NUMBER(10) NOT NULL,
    AdmittedDocuments NUMBER(10) NOT NULL,
    InputTokenLimitPerDocument NUMBER(19) NOT NULL,
    IsRevoked NUMBER(3) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_index_grant PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_index_grant_KnowledgeBaseId_OwnerUserId_Clie_608e47954 UNIQUE (KnowledgeBaseId, OwnerUserId, ClientRequestId),
    CONSTRAINT CK_fn_ai_index_grant_State CHECK (((KnowledgeBaseVersion >= 1) and (ModelConfigVersion >= 1) and (DocumentLimit between 1 and 64) and (AdmittedDocuments >= 0) and (AdmittedDocuments <= DocumentLimit) and (InputTokenLimitPerDocument between 1 and 1000000) and (Version >= 1) and (IsRevoked in (0,1)) and (length(SessionJson) between 1 and 4096)))
);
CREATE TABLE fn_ai_index_grant_item (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    GrantId RAW(16) NOT NULL,
    TaskId RAW(16) NOT NULL,
    LastBatchOrdinal NUMBER(10) NOT NULL,
    ReservedInputTokens NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_ai_index_grant_item PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_index_grant_item_TaskId UNIQUE (TaskId),
    CONSTRAINT CK_fn_ai_index_grant_item_State CHECK (((LastBatchOrdinal between -(1) and 4095) and (ReservedInputTokens between 0 and 1000000)))
);
CREATE TABLE fn_ai_knowledge_active_generation (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    IndexTaskId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    PlanHash VARCHAR2(64 CHAR) NOT NULL,
    ManifestHash VARCHAR2(64 CHAR) NOT NULL,
    ReceiptHash VARCHAR2(64 CHAR) NOT NULL,
    ReceiptJson CLOB NOT NULL,
    LeaseToken RAW(16) NOT NULL,
    ActivatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_active_generation PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_active_generation_DocumentId UNIQUE (DocumentId),
    CONSTRAINT UQ_fn_ai_knowledge_active_generation_IndexTaskId UNIQUE (IndexTaskId),
    CONSTRAINT CK_fn_ai_knowledge_active_generation_Receipt CHECK ((((ReceiptJson IS JSON)) and (length(ReceiptJson) between 2 and 1048576)))
);
CREATE TABLE fn_ai_knowledge_answer_feedback (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    SessionId RAW(16) NOT NULL,
    MessageId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    RatingKey VARCHAR2(16 CHAR),
    ReasonKey VARCHAR2(32 CHAR),
    CitationIdsJson VARCHAR2(512 CHAR) NOT NULL,
    LineageHash VARCHAR2(64 CHAR),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_answer_feedback PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_answer_feedback_MessageId UNIQUE (MessageId),
    CONSTRAINT CK_fn_ai_knowledge_answer_feedback_State CHECK (((Version >= 1) and ((CitationIdsJson IS JSON)) and (upper(json_value(CitationIdsJson,'$.type()')) = 'ARRAY') and (((StatusKey = 'pending_review') and (length(StatusKey) = 14) and (RatingKey is not null) and (ReasonKey is not null) and (LineageHash is not null) and (length(LineageHash) = 64) and (not(regexp_like(LineageHash,'[^0-9a-f]'))) and (((RatingKey = 'helpful') and (length(RatingKey) = 7) and (ReasonKey in ('accurate','useful'))) or ((RatingKey = 'unhelpful') and (length(RatingKey) = 9) and (ReasonKey in ('incomplete','unsupported','outdated','other')))) and (length(ReasonKey) = (case ReasonKey when 'accurate' then 8 when 'useful' then 6 when 'incomplete' then 10 when 'unsupported' then 11 when 'outdated' then 8 when 'other' then 5 else 0 end))) or ((StatusKey = 'withdrawn') and (length(StatusKey) = 9) and (RatingKey is null) and (ReasonKey is null) and (LineageHash is null) and (CitationIdsJson = '[]') and (length(CitationIdsJson) = 2)))))
);
CREATE TABLE fn_ai_knowledge_answer_observation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    KnowledgeBaseIdsJson CLOB NOT NULL,
    Refused NUMBER(3) NOT NULL,
    DurationMs decimal(20,3),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_answer_observation PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_answer_observation_Bounds CHECK (((DurationMs is null) or (DurationMs between 0 and 86400000)))
);
CREATE TABLE fn_ai_knowledge_answer_review (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    FeedbackId RAW(16) NOT NULL,
    FeedbackVersion NUMBER(10) NOT NULL,
    LineageHash VARCHAR2(64 CHAR) NOT NULL,
    ReviewerUserId RAW(16) NOT NULL,
    DecisionKey VARCHAR2(16 CHAR) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_answer_review PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_answer_review_FeedbackId UNIQUE (FeedbackId),
    CONSTRAINT CK_fn_ai_knowledge_answer_review_State CHECK (((Version >= 1) and (FeedbackVersion >= 1) and (DecisionKey in ('approved','rejected')) and (length(DecisionKey) = 8) and (length(LineageHash) = 64) and (not(regexp_like(LineageHash,'[^0-9a-f]')))))
);
CREATE TABLE fn_ai_knowledge_base (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    OwnerUserId RAW(16) NOT NULL,
    Name VARCHAR2(200 CHAR) NOT NULL,
    Description VARCHAR2(2000 CHAR),
    IsEnabled NUMBER(3) NOT NULL,
    DataClassification VARCHAR2(32 CHAR) NOT NULL,
    EmbeddingModelConfigId RAW(16),
    EmbeddingModelVersion NUMBER(10),
    GenerationModelConfigId RAW(16),
    GenerationModelVersion NUMBER(10),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_base PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_base_Classification CHECK ((DataClassification in ('public','internal','restricted'))),
    CONSTRAINT CK_fn_ai_knowledge_base_EmbeddingApproval CHECK ((((EmbeddingModelConfigId is null) and (EmbeddingModelVersion is null)) or ((EmbeddingModelConfigId is not null) and (EmbeddingModelVersion is not null) and (EmbeddingModelVersion > 0)))),
    CONSTRAINT CK_fn_ai_knowledge_base_GenerationApproval CHECK ((((GenerationModelConfigId is null) and (GenerationModelVersion is null)) or ((GenerationModelConfigId is not null) and (GenerationModelVersion is not null) and (GenerationModelVersion > 0)))),
    CONSTRAINT CK_fn_ai_knowledge_base_Version CHECK ((Version > 0))
);
CREATE TABLE fn_ai_knowledge_correction_head (
    Id RAW(16) NOT NULL,
    SourceId RAW(16) NOT NULL,
    RevisionId RAW(16),
    Version NUMBER(10) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_correction_head PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_correction_head_Bounds CHECK ((Version >= 0))
);
CREATE TABLE fn_ai_knowledge_correction_preparation (
    Id RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    DocumentVersion NUMBER(10) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    SessionKind VARCHAR2(32 CHAR) NOT NULL,
    SecurityStamp VARCHAR2(128 CHAR) NOT NULL,
    ActorScope VARCHAR2(64 CHAR) NOT NULL,
    EffectiveScope VARCHAR2(64 CHAR) NOT NULL,
    StateKey VARCHAR2(16 CHAR) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    LeaseToken RAW(16),
    LeaseExpiresAtUtc TIMESTAMP(6),
    ParserRuntimeId VARCHAR2(128 CHAR),
    SourceId RAW(16),
    FailureCode VARCHAR2(96 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_correction_preparation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_correction_preparation_VersionId_RequestKey UNIQUE (VersionId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_correction_preparation_Bounds CHECK (((DocumentVersion > 0) and (AttemptCount between 0 and 3) and (StateKey in ('queued','running','completed','failed','cancelled')) and (((StateKey = 'running') and (LeaseToken is not null) and (LeaseExpiresAtUtc is not null) and (ParserRuntimeId is not null) and (AttemptCount > 0)) or ((StateKey <> 'running') and (LeaseToken is null) and (LeaseExpiresAtUtc is null))) and (((StateKey = 'completed') and (SourceId is not null) and (ParserRuntimeId is not null) and (AttemptCount > 0)) or ((StateKey <> 'completed') and (SourceId is null))) and (((StateKey in ('failed','cancelled')) and (FailureCode is not null)) or ((StateKey not in ('failed','cancelled')) and (FailureCode is null)))))
);
CREATE TABLE fn_ai_knowledge_correction_revision (
    Id RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    SourceId RAW(16) NOT NULL,
    ParentId RAW(16),
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    Payload BLOB NOT NULL,
    PayloadHash VARCHAR2(64 CHAR) NOT NULL,
    ReasonText VARCHAR2(1000 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    DocumentVersion NUMBER(10) NOT NULL,
    HeadVersion NUMBER(10) NOT NULL,
    CleanupState NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_correction_revision PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_correction_revision_VersionId_HeadVersion UNIQUE (VersionId, HeadVersion),
    CONSTRAINT UX_fn_ai_knowledge_correction_revision_VersionId_RequestKey UNIQUE (VersionId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_correction_revision_Bounds CHECK (((length(Payload) <= 12582912) and (CleanupState in (0,1,2)) and (DocumentVersion > 0) and (HeadVersion > 0)))
);
CREATE TABLE fn_ai_knowledge_correction_source (
    Id RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    FileHash VARCHAR2(64 CHAR) NOT NULL,
    ParserRuntimeId VARCHAR2(128 CHAR) NOT NULL,
    SourceHash VARCHAR2(64 CHAR) NOT NULL,
    OriginalPayload BLOB NOT NULL,
    InitialPayload BLOB NOT NULL,
    InitialPayloadHash VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CleanupState NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_correction_source PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_correction_source_VersionId_RequestKey UNIQUE (VersionId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_correction_source_Bounds CHECK (((length(OriginalPayload) <= 16777216) and (length(InitialPayload) <= 12582912) and (CleanupState in (0,1,2))))
);
CREATE TABLE fn_ai_knowledge_directory (
    Id RAW(16) NOT NULL,
    FolderId RAW(16),
    TagsJson CLOB NOT NULL,
    ResponsibleUserId RAW(16),
    LastRequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_directory PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_knowledge_document (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    Title VARCHAR2(200 CHAR) NOT NULL,
    Description VARCHAR2(2000 CHAR),
    IsDeleted NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_document PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_document_IsDeleted CHECK ((IsDeleted in (0,1))),
    CONSTRAINT CK_fn_ai_knowledge_document_Version CHECK ((Version > 0))
);
CREATE TABLE fn_ai_knowledge_document_manifest (
    Id RAW(16) NOT NULL,
    FormatKey VARCHAR2(32 CHAR) NOT NULL,
    PayloadHash VARCHAR2(64 CHAR) NOT NULL,
    Payload BLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_document_manifest PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_document_manifest_Corrections CHECK ((((FormatKey = 'knowledge-document-manifest-v1') and (length(FormatKey) = 30) and (length(Payload) between 8 and 16777215)) or ((FormatKey = 'knowledge-docx-manifest-v1') and (length(FormatKey) = 26) and (length(Payload) between 8 and 8388608)) or ((FormatKey = 'knowledge-correction-manifest-v1') and (length(FormatKey) = 32) and (length(Payload) between 8 and 16777215))))
);
CREATE TABLE fn_ai_knowledge_document_member (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_document_member PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_document_member_DocUser UNIQUE (DocumentId, UserId)
);
CREATE TABLE fn_ai_knowledge_document_org (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    OrganizationUnitId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_document_org PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_document_org_DocUnit UNIQUE (DocumentId, OrganizationUnitId)
);
CREATE TABLE fn_ai_knowledge_document_role (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    RoleId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_document_role PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_document_role_DocRole UNIQUE (DocumentId, RoleId)
);
CREATE TABLE fn_ai_knowledge_evaluation_approval (
    Id RAW(16) NOT NULL,
    SetId RAW(16) NOT NULL,
    RevisionId RAW(16) NOT NULL,
    ReviewerUserId RAW(16) NOT NULL,
    DecisionKey VARCHAR2(16 CHAR) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_approval PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_approval_SetId_RequestKey UNIQUE (SetId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_approval_Bounds CHECK ((DecisionKey in ('approved','withdrawn')))
);
CREATE TABLE fn_ai_knowledge_evaluation_case (
    Id RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    SampleId RAW(16) NOT NULL,
    Sequence NUMBER(10) NOT NULL,
    Version NUMBER(10) NOT NULL,
    StateKey VARCHAR2(16 CHAR) NOT NULL,
    ReasonCode VARCHAR2(128 CHAR),
    ExecutionToken RAW(16),
    CloseRequestKey RAW(16),
    CloseRequestHash VARCHAR2(64 CHAR),
    RequestKey RAW(16),
    RequestHash VARCHAR2(64 CHAR),
    ResultJson CLOB,
    ResultHash VARCHAR2(64 CHAR),
    DurationMs decimal(20,3),
    StartedAtUtc TIMESTAMP(6),
    FinishedAtUtc TIMESTAMP(6),
    ReviewId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_case PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_case_RunId_SampleId UNIQUE (RunId, SampleId),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_case_RunId_Sequence UNIQUE (RunId, Sequence),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_case_Bounds CHECK (((Sequence >= 0) and (Sequence < 8) and (Version > 0) and (StateKey in ('not_run','running','succeeded','failed','unknown','skipped')) and ((DurationMs is null) or (DurationMs between 0 and 86400000))))
);
CREATE TABLE fn_ai_knowledge_evaluation_case_review (
    Id RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    CaseId RAW(16) NOT NULL,
    ResultHash VARCHAR2(64 CHAR) NOT NULL,
    ReviewerUserId RAW(16) NOT NULL,
    BaselineSupports NUMBER(3) NOT NULL,
    CandidateSupports NUMBER(3) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_case_review PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_case_review_CaseId_RequestKey UNIQUE (CaseId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_case_review_Bounds CHECK ((1 = 1))
);
CREATE TABLE fn_ai_knowledge_evaluation_operation (
    Id RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    CaseId RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    TenantId RAW(16),
    StageKey VARCHAR2(48 CHAR) NOT NULL,
    ModelConfigId RAW(16) NOT NULL,
    ModelConfigVersion NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_operation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_operation_CaseId_StageKey UNIQUE (CaseId, StageKey),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_operation_Bounds CHECK ((ModelConfigVersion > 0))
);
CREATE TABLE fn_ai_knowledge_evaluation_revision (
    Id RAW(16) NOT NULL,
    SetId RAW(16) NOT NULL,
    RevisionNo NUMBER(10) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ContentJson CLOB NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    SourceJson CLOB NOT NULL,
    SourceHash VARCHAR2(64 CHAR) NOT NULL,
    EditorUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    RestoredFromRevisionId RAW(16),
    CONSTRAINT PK_fn_ai_knowledge_evaluation_revision PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_revision_SetId_RequestKey UNIQUE (SetId, RequestKey),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_revision_SetId_RevisionNo UNIQUE (SetId, RevisionNo),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_revision_Bounds CHECK ((RevisionNo > 0))
);
CREATE TABLE fn_ai_knowledge_evaluation_run (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    TenantId RAW(16),
    StrategyId RAW(16) NOT NULL,
    StrategyRevisionId RAW(16) NOT NULL,
    CreatedById RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    PlanJson CLOB NOT NULL,
    PlanHash VARCHAR2(64 CHAR) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_run PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_run_KnowledgeBaseId_RequestKey UNIQUE (KnowledgeBaseId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_run_Bounds CHECK ((Version > 0))
);
CREATE TABLE fn_ai_knowledge_evaluation_set (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    TenantId RAW(16),
    CreatedById RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    CreateHash VARCHAR2(64 CHAR) NOT NULL,
    HeadRevisionId RAW(16) NOT NULL,
    HeadRevisionNo NUMBER(10) NOT NULL,
    Version NUMBER(10) NOT NULL,
    FootprintJson CLOB NOT NULL,
    FootprintHash VARCHAR2(64 CHAR) NOT NULL,
    ApprovalId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_set PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_set_KnowledgeBaseId_RequestKey UNIQUE (KnowledgeBaseId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_set_Bounds CHECK (((HeadRevisionNo > 0) and (Version > 0)))
);
CREATE TABLE fn_ai_knowledge_evaluation_strategy (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    TenantId RAW(16),
    CreatedById RAW(16) NOT NULL,
    Name VARCHAR2(160 CHAR) NOT NULL,
    HeadRevisionId RAW(16) NOT NULL,
    HeadRevisionNo NUMBER(10) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_strategy PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_strategy_Bounds CHECK (((HeadRevisionNo > 0) and (Version > 0)))
);
CREATE TABLE fn_ai_knowledge_evaluation_strategy_revision (
    Id RAW(16) NOT NULL,
    StrategyId RAW(16) NOT NULL,
    RevisionNo NUMBER(10) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    DefinitionJson CLOB NOT NULL,
    DefinitionHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_evaluation_strategy_revision PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_strategy_revision_Strat_76f3a97e6 UNIQUE (StrategyId, RevisionNo),
    CONSTRAINT UX_fn_ai_knowledge_evaluation_strategy_revision_Strat_4f668af03 UNIQUE (StrategyId, RequestKey),
    CONSTRAINT CK_fn_ai_knowledge_evaluation_strategy_revision_Bounds CHECK ((RevisionNo > 0))
);
CREATE TABLE fn_ai_knowledge_faq (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    ReservedDocumentId RAW(16) NOT NULL,
    TenantId RAW(16),
    CreatedById RAW(16) NOT NULL,
    CreateRequestKey RAW(16) NOT NULL,
    CreateHash VARCHAR2(64 CHAR) NOT NULL,
    OriginKey VARCHAR2(32 CHAR) NOT NULL,
    Basis VARCHAR2(1024 CHAR),
    SourceJson CLOB NOT NULL,
    SourceHash VARCHAR2(64 CHAR) NOT NULL,
    HeadRevisionId RAW(16) NOT NULL,
    HeadVersion NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    PublicationId RAW(16),
    CONSTRAINT PK_fn_ai_knowledge_faq PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_faq_KnowledgeBaseId_CreateRequestKey UNIQUE (KnowledgeBaseId, CreateRequestKey),
    CONSTRAINT UX_fn_ai_knowledge_faq_ReservedDocumentId UNIQUE (ReservedDocumentId),
    CONSTRAINT CK_fn_ai_knowledge_faq_Bounds CHECK (((HeadVersion > 0) and (((OriginKey = 'independent') and (Basis is not null)) or ((OriginKey in ('document_derived','faq_derived','feedback_derived')) and (Basis is null)))))
);
CREATE TABLE fn_ai_knowledge_faq_query (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    FaqId RAW(16) NOT NULL,
    QueryHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_faq_query PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_faq_query_KnowledgeBaseId_QueryHash UNIQUE (KnowledgeBaseId, QueryHash)
);
CREATE TABLE fn_ai_knowledge_faq_release (
    Id RAW(16) NOT NULL,
    FaqId RAW(16) NOT NULL,
    RevisionId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    SourceHash VARCHAR2(64 CHAR) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_faq_release PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_knowledge_faq_revision (
    Id RAW(16) NOT NULL,
    FaqId RAW(16) NOT NULL,
    RevisionNo NUMBER(10) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ContentJson CLOB NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    RestoredFromRevisionId RAW(16),
    CONSTRAINT PK_fn_ai_knowledge_faq_revision PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_faq_revision_FaqId_RequestKey UNIQUE (FaqId, RequestKey),
    CONSTRAINT UX_fn_ai_knowledge_faq_revision_FaqId_RevisionNo UNIQUE (FaqId, RevisionNo),
    CONSTRAINT CK_fn_ai_knowledge_faq_revision_Bounds CHECK ((RevisionNo > 0))
);
CREATE TABLE fn_ai_knowledge_faq_source (
    Id RAW(16) NOT NULL,
    FaqId RAW(16) NOT NULL,
    RevisionId RAW(16) NOT NULL,
    RevisionHash VARCHAR2(64 CHAR) NOT NULL,
    SourceHash VARCHAR2(64 CHAR) NOT NULL,
    DataClassification VARCHAR2(32 CHAR) NOT NULL,
    KnowledgeBaseVersion NUMBER(10) NOT NULL,
    ModelConfigId RAW(16) NOT NULL,
    ModelConfigVersion NUMBER(10) NOT NULL,
    ModelFingerprint VARCHAR2(64 CHAR) NOT NULL,
    BodyText CLOB NOT NULL,
    BodyHash VARCHAR2(64 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_faq_source PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_faq_source_FaqId_RequestKey UNIQUE (FaqId, RequestKey),
    CONSTRAINT UX_fn_ai_knowledge_faq_source_RevisionId UNIQUE (RevisionId),
    CONSTRAINT CK_fn_ai_knowledge_faq_source_Bounds CHECK (((SizeBytes between 1 and 131072) and (length(BodyText) <= 131072) and (KnowledgeBaseVersion > 0) and (ModelConfigVersion > 0) and (DataClassification in ('public','internal','restricted'))))
);
CREATE TABLE fn_ai_knowledge_folder (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    ParentId RAW(16),
    Name VARCHAR2(200 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_folder PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_knowledge_generation (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    PlanHash VARCHAR2(64 CHAR) NOT NULL,
    ManifestHash VARCHAR2(64 CHAR) NOT NULL,
    ReceiptHash VARCHAR2(64 CHAR) NOT NULL,
    ReceiptJson CLOB NOT NULL,
    LeaseToken RAW(16) NOT NULL,
    ActivatedAtUtc TIMESTAMP(6) NOT NULL,
    CleanupState NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_generation PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_knowledge_import (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    ExpectedDocumentVersion NUMBER(10) NOT NULL,
    OriginalFileName VARCHAR2(255 CHAR) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    FileId RAW(16),
    StateKey VARCHAR2(32 CHAR) NOT NULL,
    FailureCode VARCHAR2(160 CHAR),
    LeaseToken RAW(16),
    LeaseExpiresAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    ParsingPolicyKey VARCHAR2(64 CHAR) DEFAULT 'default' NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_import PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_import_DocRequest UNIQUE (DocumentId, RequestKey),
    CONSTRAINT UQ_fn_ai_knowledge_import_Version UNIQUE (VersionId),
    CONSTRAINT CK_fn_ai_knowledge_import_Lease CHECK ((((LeaseToken is null) and (LeaseExpiresAtUtc is null)) or ((LeaseToken is not null) and (LeaseExpiresAtUtc is not null)))),
    CONSTRAINT CK_fn_ai_knowledge_import_Size CHECK (((SizeBytes > 0) and (SizeBytes <= 8388608))),
    CONSTRAINT CK_fn_ai_knowledge_import_State CHECK ((StateKey in ('awaiting_upload','file_uploaded','pending_confirmation','completed','cleanup_pending','failed'))),
    CONSTRAINT CK_fn_ai_knowledge_import_Version CHECK ((ExpectedDocumentVersion > 0))
);
CREATE TABLE fn_ai_knowledge_index_batch (
    Id RAW(16) NOT NULL,
    IndexTaskId RAW(16) NOT NULL,
    BatchOrdinal NUMBER(10) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    InputCount NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_index_batch PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_index_batch_IndexTaskId_BatchOrdinal UNIQUE (IndexTaskId, BatchOrdinal),
    CONSTRAINT CK_fn_ai_knowledge_index_batch_Bounds CHECK (((BatchOrdinal >= 0) and (BatchOrdinal <= 4095) and (InputCount >= 1) and (InputCount <= 16)))
);
CREATE TABLE fn_ai_knowledge_index_change (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_index_change PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_index_change_Document UNIQUE (DocumentId),
    CONSTRAINT CK_fn_ai_knowledge_index_change_Version CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_ai_knowledge_index_session (
    Id RAW(16) NOT NULL,
    IndexTaskId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    TenantId RAW(16),
    SessionId RAW(16) NOT NULL,
    SessionKind VARCHAR2(32 CHAR) NOT NULL,
    SecurityStamp VARCHAR2(128 CHAR) NOT NULL,
    ActorScope VARCHAR2(64 CHAR) NOT NULL,
    EffectiveScope VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_index_session PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_index_session_IndexTaskId UNIQUE (IndexTaskId),
    CONSTRAINT CK_fn_ai_knowledge_index_session_SessionKind CHECK ((SessionKind in ('refresh','oidc-application')))
);
CREATE TABLE fn_ai_knowledge_index_task (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    DocumentVersion NUMBER(10) NOT NULL,
    KnowledgeBaseVersion NUMBER(10) NOT NULL,
    ModelConfigId RAW(16) NOT NULL,
    ModelConfigVersion NUMBER(10) NOT NULL,
    StateKey VARCHAR2(32 CHAR) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    FailureCode VARCHAR2(160 CHAR),
    LeaseToken RAW(16),
    LeaseExpiresAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Generation NUMBER(10) DEFAULT '0' NOT NULL,
    RebuildRequestId RAW(16),
    RebuildPreviousTaskId RAW(16),
    CorrectionSourceId RAW(16),
    CorrectionRevisionId RAW(16),
    CorrectionHeadVersion NUMBER(10),
    CorrectionSourceHash VARCHAR2(64 CHAR),
    CorrectionPayloadHash VARCHAR2(64 CHAR),
    CONSTRAINT PK_fn_ai_knowledge_index_task PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_index_task_SourceGeneration UNIQUE (VersionId, DocumentVersion, KnowledgeBaseVersion, Generation),
    CONSTRAINT UX_fn_ai_knowledge_index_task_RebuildRequest UNIQUE (DocumentId, RebuildRequestId),
    CONSTRAINT CK_fn_ai_knowledge_index_task_Attempt CHECK (((AttemptCount >= 0) and (AttemptCount <= 3))),
    CONSTRAINT CK_fn_ai_knowledge_index_task_Correction CHECK ((((CorrectionSourceId is null) and (CorrectionRevisionId is null) and (CorrectionHeadVersion is null) and (CorrectionSourceHash is null) and (CorrectionPayloadHash is null)) or ((CorrectionSourceId is not null) and (CorrectionRevisionId is not null) and (CorrectionHeadVersion is not null) and (CorrectionHeadVersion > 0) and (CorrectionSourceHash is not null) and (CorrectionPayloadHash is not null) and (length(CorrectionSourceHash) = 64) and (length(CorrectionPayloadHash) = 64)))),
    CONSTRAINT CK_fn_ai_knowledge_index_task_Generation CHECK ((((Generation = 0) and (RebuildRequestId is null) and (RebuildPreviousTaskId is null)) or ((Generation > 0) and (RebuildRequestId is not null) and (RebuildPreviousTaskId is not null) and (RebuildPreviousTaskId <> Id)))),
    CONSTRAINT CK_fn_ai_knowledge_index_task_Lease CHECK ((((StateKey = 'running') and (LeaseToken is not null) and (LeaseExpiresAtUtc is not null)) or ((StateKey <> 'running') and (LeaseToken is null) and (LeaseExpiresAtUtc is null)))),
    CONSTRAINT CK_fn_ai_knowledge_index_task_Lifecycle CHECK ((StateKey in ('queued','running','failed','cancelled','completed'))),
    CONSTRAINT CK_fn_ai_knowledge_index_task_Versions CHECK (((DocumentVersion > 0) and (KnowledgeBaseVersion > 0) and (ModelConfigVersion > 0)))
);
CREATE TABLE fn_ai_knowledge_index_vector (
    Id RAW(16) NOT NULL,
    ProviderKey VARCHAR2(32 CHAR) NOT NULL,
    ModelId VARCHAR2(256 CHAR) NOT NULL,
    Dimensions NUMBER(10) NOT NULL,
    FormatKey VARCHAR2(64 CHAR) NOT NULL,
    DistanceKey VARCHAR2(16 CHAR) NOT NULL,
    PayloadHash VARCHAR2(64 CHAR) NOT NULL,
    Payload BLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_index_vector PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_index_vector_CorrectionFormats CHECK (((Dimensions in (1536,3072)) and (DistanceKey = 'cosine') and (length(DistanceKey) = 6) and (length(Payload) between 8 and 524288) and (((FormatKey = 'knowledge-vector-batch-v1') and (length(FormatKey) = 25)) or ((FormatKey = 'knowledge-pdf-vector-batch-v1') and (length(FormatKey) = 29)) or ((FormatKey = 'knowledge-docx-vector-batch-v1') and (length(FormatKey) = 30)) or ((FormatKey = 'knowledge-document-vector-batch-v1') and (length(FormatKey) = 34)) or ((FormatKey = 'knowledge-correction-vector-v1') and (length(FormatKey) = 30)))))
);
CREATE TABLE fn_ai_knowledge_member (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_member PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_member_BaseUser UNIQUE (KnowledgeBaseId, UserId)
);
CREATE TABLE fn_ai_knowledge_org (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    OrganizationUnitId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_org PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_org_BaseUnit UNIQUE (KnowledgeBaseId, OrganizationUnitId)
);
CREATE TABLE fn_ai_knowledge_publication (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    GenerationId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    SessionKind VARCHAR2(32 CHAR) NOT NULL,
    SecurityStamp VARCHAR2(128 CHAR) NOT NULL,
    ActorScope VARCHAR2(32 CHAR) NOT NULL,
    EffectiveScope VARCHAR2(160 CHAR) NOT NULL,
    SnapshotJson CLOB NOT NULL,
    SnapshotHash VARCHAR2(64 CHAR) NOT NULL,
    StateKey VARCHAR2(32 CHAR) NOT NULL,
    EffectiveFromUtc TIMESTAMP(6) NOT NULL,
    EffectiveToUtc TIMESTAMP(6) NOT NULL,
    ExpectedHeadVersion NUMBER(10) NOT NULL,
    DocumentVersion NUMBER(10) NOT NULL,
    KnowledgeBaseVersion NUMBER(10) NOT NULL,
    ReviewerUserId RAW(16),
    ReviewedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_publication PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_knowledge_publication_DocumentId_RequestKey UNIQUE (DocumentId, RequestKey)
);
CREATE TABLE fn_ai_knowledge_publication_event (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    PublicationId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    SessionId RAW(16) NOT NULL,
    ActionKey VARCHAR2(32 CHAR) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_publication_event PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_knowledge_publication_head (
    Id RAW(16) NOT NULL,
    PublicationId RAW(16),
    Version NUMBER(10) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_publication_head PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_knowledge_read_lease (
    Id RAW(16) NOT NULL,
    GenerationId RAW(16) NOT NULL,
    TenantId RAW(16),
    ActorUserId RAW(16) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_read_lease PRIMARY KEY (Id)
);
CREATE TABLE fn_ai_knowledge_role (
    Id RAW(16) NOT NULL,
    KnowledgeBaseId RAW(16) NOT NULL,
    RoleId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_role PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_role_BaseRole UNIQUE (KnowledgeBaseId, RoleId)
);
CREATE TABLE fn_ai_knowledge_text_manifest (
    Id RAW(16) NOT NULL,
    FormatKey VARCHAR2(32 CHAR) NOT NULL,
    PayloadHash VARCHAR2(64 CHAR) NOT NULL,
    Payload BLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_knowledge_text_manifest PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_knowledge_text_manifest_Formats CHECK (((((FormatKey = 'knowledge-text-manifest-v1') and (length(FormatKey) = 26)) or ((FormatKey = 'knowledge-pdf-manifest-v1') and (length(FormatKey) = 25))) and (length(Payload) between 8 and 131072)))
);
CREATE TABLE fn_ai_knowledge_version (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    FileId RAW(16),
    VersionNumber NUMBER(10) NOT NULL,
    OriginalFileName VARCHAR2(255 CHAR) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NOT NULL,
    UploadedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ParsingPolicyKey VARCHAR2(64 CHAR) DEFAULT 'default' NOT NULL,
    FaqRevisionId RAW(16),
    CONSTRAINT PK_fn_ai_knowledge_version PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_ai_knowledge_version_DocNumber UNIQUE (DocumentId, VersionNumber),
    CONSTRAINT CK_fn_ai_knowledge_version_Number CHECK ((VersionNumber > 0)),
    CONSTRAINT CK_fn_ai_knowledge_version_Size CHECK (((SizeBytes > 0) and (SizeBytes <= 8388608))),
    CONSTRAINT CK_fn_ai_knowledge_version_SourceKind CHECK ((((FileId is not null) and (FaqRevisionId is null)) or ((FileId is null) and (FaqRevisionId is not null))))
);
CREATE TABLE fn_ai_mcp_remote_connection (
    Id RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    TenantId RAW(16),
    ConnectionKey VARCHAR2(64 CHAR) NOT NULL,
    DisplayName VARCHAR2(128 CHAR) NOT NULL,
    EndpointUrl VARCHAR2(512 CHAR) NOT NULL,
    ServiceTokenProtected CLOB NOT NULL,
    OAuthScopesJson CLOB,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_mcp_remote_connection PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_mcp_remote_connection_Key UNIQUE (ScopeKey, ConnectionKey)
);
CREATE TABLE fn_ai_mcp_remote_tool_approval (
    Id RAW(16) NOT NULL,
    ConnectionId RAW(16) NOT NULL,
    LocalToolName VARCHAR2(160 CHAR) NOT NULL,
    RemoteToolName VARCHAR2(128 CHAR) NOT NULL,
    ToolVersion NUMBER(10) NOT NULL,
    InputSchemaJson CLOB NOT NULL,
    InputSchemaHash VARCHAR2(64 CHAR) NOT NULL,
    SideEffectKey VARCHAR2(16 CHAR) NOT NULL,
    PermissionCode VARCHAR2(128 CHAR) NOT NULL,
    ApprovalStatusKey VARCHAR2(32 CHAR) NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_mcp_remote_tool_approval PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_mcp_remote_tool_approval_Local UNIQUE (ConnectionId, LocalToolName),
    CONSTRAINT CK_fn_ai_mcp_remote_tool_approval_ApprovalStatusKey CHECK ((ApprovalStatusKey in ('approved','disabled_drift','pending'))),
    CONSTRAINT CK_fn_ai_mcp_remote_tool_approval_SideEffectKey CHECK ((SideEffectKey in ('none','read')))
);
CREATE TABLE fn_ai_model_config (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    Name VARCHAR2(128 CHAR) NOT NULL,
    ProviderKey VARCHAR2(32 CHAR) NOT NULL,
    EndpointBaseUrl VARCHAR2(512 CHAR) NOT NULL,
    ModelId VARCHAR2(128 CHAR) NOT NULL,
    ApiKeyProtected CLOB,
    OrganizationId VARCHAR2(128 CHAR),
    IsDefault NUMBER(3) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    LastTestedAtUtc TIMESTAMP(6),
    LastTestStatusKey VARCHAR2(16 CHAR),
    LastTestMessage VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_ai_model_config PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_model_config_LastTestStatusKey CHECK (((LastTestStatusKey is null) or (LastTestStatusKey in ('succeeded','failed')))),
    CONSTRAINT CK_fn_ai_model_config_ProviderKey CHECK ((ProviderKey in ('openai_compatible','ollama')))
);
CREATE TABLE fn_ai_model_price (
    Id RAW(16) NOT NULL,
    ModelConfigId RAW(16) NOT NULL,
    ProviderKey VARCHAR2(32 CHAR) NOT NULL,
    ModelId VARCHAR2(256 CHAR) NOT NULL,
    Currency VARCHAR2(3 CHAR) NOT NULL,
    InputPerMillion decimal(20,8) NOT NULL,
    OutputPerMillion decimal(20,8) NOT NULL,
    CachedInputPerMillion decimal(20,8) NOT NULL,
    ValidFromUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_model_price PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_model_price_Rates CHECK (((InputPerMillion between 0 and 1000000) and (OutputPerMillion between 0 and 1000000) and (CachedInputPerMillion between 0 and InputPerMillion)))
);
CREATE TABLE fn_ai_operation_budget (
    Id RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    RunId RAW(16),
    ModelConfigId RAW(16) NOT NULL,
    ProviderKey VARCHAR2(32 CHAR) NOT NULL,
    ModelId VARCHAR2(256 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    QuotaMonthKey VARCHAR2(7 CHAR) NOT NULL,
    ReservedTokens NUMBER(19) NOT NULL,
    ReservedCost decimal(20,8),
    Currency VARCHAR2(3 CHAR),
    PriceVersionId RAW(16),
    InputPerMillion decimal(20,8),
    OutputPerMillion decimal(20,8),
    CachedInputPerMillion decimal(20,8),
    ChargedTokens NUMBER(19) NOT NULL,
    ChargedCost decimal(20,8),
    InputTokens NUMBER(19),
    OutputTokens NUMBER(19),
    CachedInputTokens NUMBER(19),
    UsageStatus VARCHAR2(16 CHAR) NOT NULL,
    Outcome VARCHAR2(16 CHAR) NOT NULL,
    LegacyTracked NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    SettledAtUtc TIMESTAMP(6),
    TraceId VARCHAR2(32 CHAR),
    CONSTRAINT PK_fn_ai_operation_budget PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_operation_budget_Tokens CHECK (((ReservedTokens > 0) and (ChargedTokens >= 0) and ((InputTokens is null) or (InputTokens >= 0)) and ((OutputTokens is null) or (OutputTokens >= 0)) and ((CachedInputTokens is null) or ((CachedInputTokens >= 0) and (CachedInputTokens <= InputTokens))))),
    CONSTRAINT CK_fn_ai_operation_budget_Usage CHECK (((UsageStatus in ('reserved','unknown','known')) and (Outcome in ('pending','succeeded','failed','cancelled'))))
);
CREATE TABLE fn_ai_prompt (
    Id RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    TenantId RAW(16),
    OwnerUserId RAW(16) NOT NULL,
    ClientRequestId RAW(16) NOT NULL,
    CreateHash VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Revision NUMBER(10) NOT NULL,
    LastVersion NUMBER(10) NOT NULL,
    ActiveVersionId RAW(16),
    Epoch NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_prompt PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_prompt_ScopeKey_Id UNIQUE (ScopeKey, Id),
    CONSTRAINT UX_fn_ai_prompt_ScopeKey_OwnerUserId_ClientRequestId UNIQUE (ScopeKey, OwnerUserId, ClientRequestId),
    CONSTRAINT CK_fn_ai_prompt_State CHECK (((Revision >= 1) and (LastVersion >= 1) and (Revision >= LastVersion) and (Epoch >= 0) and (((TenantId is null) and (ScopeKey = 'host') and (length(ScopeKey) = 4)) or ((TenantId is not null) and (ScopeKey = lower(RAWTOHEX(TenantId))) and (length(ScopeKey) = 32))) and (length(CreateHash) = 64) and (not(regexp_like(CreateHash,'[^0-9a-f]')))))
);
CREATE TABLE fn_ai_prompt_version (
    Id RAW(16) NOT NULL,
    PromptId RAW(16) NOT NULL,
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    TenantId RAW(16),
    Version NUMBER(10) NOT NULL,
    FormatVersion NUMBER(10) NOT NULL,
    BodyJson CLOB NOT NULL,
    ModelConfigVersion NUMBER(10) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    ModelId VARCHAR2(256 CHAR) NOT NULL,
    BodyHash VARCHAR2(64 CHAR) NOT NULL,
    WasPublished NUMBER(3) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_prompt_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_prompt_version_PromptId_Version UNIQUE (PromptId, Version),
    CONSTRAINT UX_fn_ai_prompt_version_ScopeKey_PromptId_Id UNIQUE (ScopeKey, PromptId, Id),
    CONSTRAINT CK_fn_ai_prompt_version_State CHECK (((Version >= 1) and (FormatVersion = 1) and (ModelConfigVersion >= 1) and (((TenantId is null) and (ScopeKey = 'host') and (length(ScopeKey) = 4)) or ((TenantId is not null) and (ScopeKey = lower(RAWTOHEX(TenantId))) and (length(ScopeKey) = 32))) and (length(BodyHash) = 64) and (not(regexp_like(BodyHash,'[^0-9a-f]'))) and ((BodyJson IS JSON)) and (WasPublished in (0,1))))
);
CREATE TABLE fn_ai_quota_reservation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    QuotaMonthKey VARCHAR2(7 CHAR) NOT NULL,
    ReservedTokens NUMBER(19) NOT NULL,
    IsSettled NUMBER(3) NOT NULL,
    ActualTokens NUMBER(19),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    SettledAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_ai_quota_reservation PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ai_quota_reservation_Tokens CHECK (((ReservedTokens > 0) and ((ActualTokens is null) or (ActualTokens >= 0))))
);
CREATE TABLE fn_ai_schedule_completion_intent (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    OwnerUserId RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    OperationId RAW(16) NOT NULL,
    RequestJson CLOB NOT NULL,
    ScheduleId RAW(16) NOT NULL,
    ExpectedVersion NUMBER(10) NOT NULL,
    RequestDigest VARCHAR2(64 CHAR) NOT NULL,
    Outcome VARCHAR2(16 CHAR) NOT NULL,
    ReceiptJson CLOB,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_ai_schedule_completion_intent PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_schedule_completion_intent_Operation UNIQUE (ScopeKey, OperationId),
    CONSTRAINT UX_fn_ai_schedule_completion_intent_Target UNIQUE (ScopeKey, ScheduleId, ExpectedVersion),
    CONSTRAINT CK_fn_ai_schedule_completion_intent_Bounds CHECK (((Version > 0) and (ExpectedVersion > 0) and (ExpectedVersion < 2147483647) and (((Outcome in ('accepted','unknown')) and (ReceiptJson is null)) or ((Outcome in ('completed','rejected')) and (ReceiptJson is not null)))))
);
CREATE TABLE fn_ai_tenant_quota (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    MonthlyTokenLimit NUMBER(19),
    MonthlyRequestLimit NUMBER(19),
    UsedTokensThisMonth NUMBER(19) DEFAULT '0' NOT NULL,
    UsedRequestsThisMonth NUMBER(19) DEFAULT '0' NOT NULL,
    QuotaMonthKey VARCHAR2(7 CHAR) NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_ai_tenant_quota PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ai_tenant_quota_TenantId UNIQUE (TenantId),
    CONSTRAINT CK_fn_ai_tenant_quota_MonthlyRequestLimit CHECK (((MonthlyRequestLimit is null) or (MonthlyRequestLimit >= 0))),
    CONSTRAINT CK_fn_ai_tenant_quota_MonthlyTokenLimit CHECK (((MonthlyTokenLimit is null) or (MonthlyTokenLimit >= 0))),
    CONSTRAINT CK_fn_ai_tenant_quota_UsedRequestsThisMonth CHECK ((UsedRequestsThisMonth >= 0)),
    CONSTRAINT CK_fn_ai_tenant_quota_UsedTokensThisMonth CHECK ((UsedTokensThisMonth >= 0))
);
CREATE TABLE fn_auditing_access_log (
    Id RAW(16) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    HttpMethod VARCHAR2(16 CHAR) NOT NULL,
    RequestPath VARCHAR2(512 CHAR) NOT NULL,
    StatusCode NUMBER(10) NOT NULL,
    DurationMs NUMBER(10) NOT NULL,
    UserId RAW(16),
    TenantId RAW(16),
    TraceId VARCHAR2(64 CHAR),
    ClientIpFingerprint VARCHAR2(64 CHAR),
    IsAuthenticated NUMBER(3) DEFAULT '0' NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_auditing_access_log PRIMARY KEY (Id)
);
CREATE TABLE fn_auditing_details_cleanup_state (
    Id RAW(16) NOT NULL,
    StateKey NUMBER(3) NOT NULL,
    LastSuccessfulCleanupAtUtc TIMESTAMP(6) NOT NULL,
    OldestExpiredAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_auditing_details_cleanup_state PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_auditing_details_cleanup_state_StateKey UNIQUE (StateKey)
);
CREATE TABLE fn_auditing_exception_log (
    Id RAW(16) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    ExceptionType VARCHAR2(256 CHAR) NOT NULL,
    Message VARCHAR2(1024 CHAR) NOT NULL,
    StackTrace VARCHAR2(4000 CHAR),
    HttpMethod VARCHAR2(16 CHAR),
    RequestPath VARCHAR2(512 CHAR),
    UserId RAW(16),
    TenantId RAW(16),
    TraceId VARCHAR2(64 CHAR),
    ClientIpFingerprint VARCHAR2(64 CHAR),
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_auditing_exception_log PRIMARY KEY (Id)
);
CREATE TABLE fn_auditing_operation_log (
    Id RAW(16) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    ActionKey VARCHAR2(256 CHAR) NOT NULL,
    HttpMethod VARCHAR2(16 CHAR) NOT NULL,
    RequestPath VARCHAR2(512 CHAR) NOT NULL,
    StatusCode NUMBER(10) NOT NULL,
    DurationMs NUMBER(10) NOT NULL,
    Succeeded NUMBER(3) NOT NULL,
    UserId RAW(16),
    TenantId RAW(16),
    TraceId VARCHAR2(64 CHAR),
    ClientIpFingerprint VARCHAR2(64 CHAR),
    PermissionCode VARCHAR2(128 CHAR),
    ContextJson CLOB,
    DetailsExpiresAtUtc TIMESTAMP(6),
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_auditing_operation_log PRIMARY KEY (Id)
);
CREATE TABLE fn_auditing_outbound_call (
    Id RAW(16) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    OperationKey VARCHAR2(128 CHAR) NOT NULL,
    DestinationHostCategory VARCHAR2(64 CHAR) NOT NULL,
    StatusCode NUMBER(10) NOT NULL,
    Succeeded NUMBER(3) DEFAULT '0' NOT NULL,
    DurationMs NUMBER(10) NOT NULL,
    RetryCount NUMBER(10) DEFAULT '0' NOT NULL,
    TraceId VARCHAR2(64 CHAR),
    SafeErrorCode VARCHAR2(128 CHAR),
    TenantId RAW(16),
    UserId RAW(16),
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_auditing_outbound_call PRIMARY KEY (Id),
    CONSTRAINT CK_fn_auditing_outbound_call_DurationMs CHECK ((DurationMs >= 0)),
    CONSTRAINT CK_fn_auditing_outbound_call_RetryCount CHECK ((RetryCount >= 0)),
    CONSTRAINT CK_fn_auditing_outbound_call_StatusCode CHECK ((StatusCode between 0 and 999))
);
CREATE TABLE fn_calendar_personal_schedule (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    OwnerUserId RAW(16) NOT NULL,
    Content VARCHAR2(256 CHAR) NOT NULL,
    StartAtUtc TIMESTAMP(6) NOT NULL,
    EndAtUtc TIMESTAMP(6) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_calendar_personal_schedule PRIMARY KEY (Id),
    CONSTRAINT CK_fn_calendar_personal_schedule_TimeRange CHECK ((EndAtUtc >= StartAtUtc))
);
CREATE TABLE fn_calendar_schedule_completion (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(32 CHAR) NOT NULL,
    OwnerUserId RAW(16) NOT NULL,
    RunId RAW(16) NOT NULL,
    OperationId RAW(16) NOT NULL,
    ScheduleId RAW(16) NOT NULL,
    ExpectedVersion NUMBER(10) NOT NULL,
    RequestDigest VARCHAR2(64 CHAR) NOT NULL,
    Outcome VARCHAR2(16 CHAR) NOT NULL,
    Reason VARCHAR2(48 CHAR),
    ActualVersion NUMBER(10),
    CompletedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_calendar_schedule_completion PRIMARY KEY (Id),
    CONSTRAINT UX_fn_calendar_schedule_completion_Operation UNIQUE (ScopeKey, OperationId),
    CONSTRAINT CK_fn_calendar_schedule_completion_Bounds CHECK (((ExpectedVersion > 0) and (ExpectedVersion < 2147483647) and (((Outcome = 'completed') and (Reason is null) and (ActualVersion is not null) and (ActualVersion = (ExpectedVersion + 1)) and (CompletedAtUtc is not null)) or ((Outcome = 'rejected') and (Reason is not null) and (Reason in ('authorization_unavailable','intent_expired','target_changed')) and (ActualVersion is null) and (CompletedAtUtc is null)))))
);
CREATE TABLE fn_codegeneration_run (
    Id RAW(16) NOT NULL,
    TemplateId RAW(16),
    TemplateVersion NUMBER(19),
    SourceApplyRunId RAW(16),
    SucceededRollbackSourceApplyRunId RAW(16) GENERATED ALWAYS AS ((case when ((OperationKind = 'rollback') and (Status = 'succeeded')) then SourceApplyRunId else NULL end)) VIRTUAL,
    OperationKind VARCHAR2(32 CHAR) NOT NULL,
    Status VARCHAR2(16 CHAR) NOT NULL,
    ModuleKey VARCHAR2(64 CHAR),
    EntityKey VARCHAR2(64 CHAR),
    SchemaSha256 VARCHAR2(64 CHAR),
    ArtifactCount NUMBER(10) NOT NULL,
    ManifestSha256 VARCHAR2(64 CHAR),
    ErrorCode VARCHAR2(128 CHAR),
    RequestedByUserId RAW(16) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    FinishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_codegeneration_run PRIMARY KEY (Id),
    CONSTRAINT UX_fn_codegeneration_run_SucceededRollbackSourceApplyRunId UNIQUE (SucceededRollbackSourceApplyRunId),
    CONSTRAINT CK_fn_codegeneration_run_ApplyTemplate CHECK ((((OperationKind in ('preview','apply')) and (SourceApplyRunId is null) and ((OperationKind = 'apply') or (Status <> 'running'))) or ((OperationKind = 'rollback') and (SourceApplyRunId is not null) and (TemplateId is null) and (TemplateVersion is null)))),
    CONSTRAINT CK_fn_codegeneration_run_Operation CHECK ((OperationKind in ('preview','apply','rollback'))),
    CONSTRAINT CK_fn_codegeneration_run_Outcome CHECK (((((Status in ('running','succeeded')) or ((OperationKind = 'apply') and (Status = 'failed'))) and (ModuleKey is not null) and (EntityKey is not null) and (SchemaSha256 is not null) and regexp_like(SchemaSha256,'^[0-9a-f]{64}$') and (((OperationKind in ('preview','apply')) and (ArtifactCount > 0)) or ((OperationKind = 'rollback') and (ArtifactCount >= 0))) and (ManifestSha256 is not null) and regexp_like(ManifestSha256,'^[0-9a-f]{64}$') and (((Status <> 'failed') and (ErrorCode is null)) or ((Status = 'failed') and (ErrorCode is not null) and (length(ErrorCode) > 0)))) or ((Status = 'failed') and (ModuleKey is null) and (EntityKey is null) and (SchemaSha256 is null) and (ArtifactCount = 0) and (ManifestSha256 is null) and (ErrorCode is not null) and (length(ErrorCode) > 0)))),
    CONSTRAINT CK_fn_codegeneration_run_Status CHECK ((Status in ('running','succeeded','failed'))),
    CONSTRAINT CK_fn_codegeneration_run_Template CHECK ((((TemplateId is null) and (TemplateVersion is null)) or ((TemplateId is not null) and (TemplateVersion is not null) and (TemplateVersion > 0)))),
    CONSTRAINT CK_fn_codegeneration_run_Time CHECK ((FinishedAtUtc >= StartedAtUtc))
);
CREATE TABLE fn_codegeneration_run_archive (
    Id RAW(16) NOT NULL,
    SchemaJson CLOB NOT NULL,
    SchemaSha256 VARCHAR2(64 CHAR) NOT NULL,
    GeneratorVersion VARCHAR2(64 CHAR) NOT NULL,
    ManifestSha256 VARCHAR2(64 CHAR) NOT NULL,
    ZipSha256 VARCHAR2(64 CHAR) NOT NULL,
    FileName VARCHAR2(256 CHAR) NOT NULL,
    ByteLength NUMBER(19) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_codegeneration_run_archive PRIMARY KEY (Id)
);
CREATE TABLE fn_codegeneration_template (
    Id RAW(16) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    SchemaJson CLOB NOT NULL CHECK (SchemaJson IS JSON),
    SchemaSha256 VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    UpdatedByUserId RAW(16),
    DeletedAtUtc TIMESTAMP(6),
    DeletedByUserId RAW(16),
    IsDeleted NUMBER(3) DEFAULT '0' NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_codegeneration_template PRIMARY KEY (Id),
    CONSTRAINT CK_fn_codegeneration_template_DeleteAudit CHECK ((((IsDeleted = 0) and (DeletedAtUtc is null) and (DeletedByUserId is null)) or ((IsDeleted = 1) and (DeletedAtUtc is not null) and (DeletedByUserId is not null)))),
    CONSTRAINT CK_fn_codegeneration_template_SchemaSha256 CHECK (((length(SchemaSha256) = 64) and regexp_like(SchemaSha256,'^[0-9a-f]{64}$'))),
    CONSTRAINT CK_fn_codegeneration_template_Version CHECK ((Version > 0))
);
CREATE TABLE fn_cryptography_key (
    Id RAW(16) NOT NULL,
    KeyKey VARCHAR2(64 CHAR) NOT NULL,
    DisplayName VARCHAR2(200 CHAR) NOT NULL,
    Description VARCHAR2(1000 CHAR),
    Algorithm VARCHAR2(16 CHAR) NOT NULL,
    Purpose VARCHAR2(64 CHAR) NOT NULL,
    PublicKeyHex VARCHAR2(128 CHAR) NOT NULL,
    PublicKeyFingerprint VARCHAR2(64 CHAR) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    SortOrder NUMBER(10) DEFAULT '0' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_cryptography_key PRIMARY KEY (Id),
    CONSTRAINT UX_fn_cryptography_key_KeyKey UNIQUE (KeyKey),
    CONSTRAINT CK_fn_cryptography_key_Status CHECK ((Status in ('active','retired')))
);
CREATE TABLE fn_dataapproval_cmd_receipt (
    Id RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    CallId RAW(16) NOT NULL,
    PhaseKey VARCHAR2(64 CHAR) NOT NULL,
    Generation NUMBER(10) NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    OutcomeKey VARCHAR2(64 CHAR) NOT NULL,
    ResultJson CLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_dataapproval_cmd_receipt PRIMARY KEY (Id),
    CONSTRAINT ux_fn_dataapproval_cmd_receipt_call UNIQUE (CallId, PhaseKey, Generation, TenantScopeKey),
    CONSTRAINT ck_fn_dataapproval_cmd_receipt_resultjson CHECK (((ResultJson is null) or ((ResultJson IS JSON)))),
    CONSTRAINT ck_fn_dataapproval_cmd_receipt_state CHECK (((Generation between 1 and 1000) and (PhaseKey in ('execute','compensate')) and (OutcomeKey in ('applied','cancelled','compensated','declined','unknown'))))
);
CREATE TABLE fn_dataapproval_request (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ScenarioKey VARCHAR2(128 CHAR) NOT NULL,
    TargetEntityId RAW(16) NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    BeforeSnapshotJson CLOB,
    AfterSnapshotJson CLOB NOT NULL,
    WorkflowInstanceId RAW(16),
    WorkflowRevision NUMBER(19),
    WorkflowDefinitionVersionId RAW(16) NOT NULL,
    SubmittedByUserId RAW(16) NOT NULL,
    SubmittedAtUtc TIMESTAMP(6) NOT NULL,
    ResolvedAtUtc TIMESTAMP(6),
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    RecoveryStatusKey VARCHAR2(32 CHAR) DEFAULT 'none' NOT NULL,
    LastFailureCode VARCHAR2(128 CHAR),
    LastFailureMessage VARCHAR2(512 CHAR),
    LastRecoveryAttemptAtUtc TIMESTAMP(6),
    RecoveryAttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    ApplicationStatusKey VARCHAR2(32 CHAR) DEFAULT 'none' NOT NULL,
    LastApplicationFailureCode VARCHAR2(128 CHAR),
    LastApplicationFailureMessage VARCHAR2(512 CHAR),
    LastApplicationAttemptAtUtc TIMESTAMP(6),
    ApplicationAttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    CONSTRAINT PK_fn_dataapproval_request PRIMARY KEY (Id),
    CONSTRAINT UX_fn_dataapproval_request_Idempotency UNIQUE (TenantScopeKey, IdempotencyKey),
    CONSTRAINT CK_fn_dataapproval_request_ApplicationStatusKey CHECK ((ApplicationStatusKey in ('none','pending_apply','applied','failed_retryable','failed_terminal'))),
    CONSTRAINT CK_fn_dataapproval_request_RecoveryStatusKey CHECK ((RecoveryStatusKey in ('none','pending_link','failed_retryable','failed_terminal'))),
    CONSTRAINT CK_fn_dataapproval_request_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_dataapproval_request_StatusKey CHECK ((StatusKey in ('pending','in_review','approved','rejected','cancelled'))),
    CONSTRAINT CK_fn_dataapproval_request_Version CHECK ((Version > 0))
);
CREATE TABLE fn_dataapproval_scenario (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ScenarioKey VARCHAR2(128 CHAR) NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '0' NOT NULL,
    WorkflowDefinitionKey VARCHAR2(128 CHAR),
    WorkflowDefinitionVersionId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_dataapproval_scenario PRIMARY KEY (Id),
    CONSTRAINT UX_fn_dataapproval_scenario_ScenarioKey UNIQUE (TenantScopeKey, ScenarioKey),
    CONSTRAINT CK_fn_dataapproval_scenario_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_dataapproval_scenario_Version CHECK ((Version > 0))
);
CREATE TABLE fn_document_access_log (
    Id RAW(16) NOT NULL,
    DocumentItemId RAW(16) NOT NULL,
    DocumentTitle VARCHAR2(256 CHAR) NOT NULL,
    AccessTypeKey VARCHAR2(32 CHAR) NOT NULL,
    SourceKey VARCHAR2(32 CHAR) NOT NULL,
    ActorUserId RAW(16),
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    ClientIpFingerprint VARCHAR2(64 CHAR),
    CorrelationJson VARCHAR2(2048 CHAR),
    OperationKey VARCHAR2(192 CHAR),
    CONSTRAINT PK_fn_document_access_log PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_access_log_OperationKey UNIQUE (OperationKey),
    CONSTRAINT CK_fn_document_access_log_AccessTypeKey CHECK ((AccessTypeKey in ('download','preview','share_access'))),
    CONSTRAINT CK_fn_document_access_log_SourceKey CHECK ((SourceKey in ('authenticated','share')))
);
CREATE TABLE fn_document_category (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ParentId RAW(16),
    Name VARCHAR2(128 CHAR) NOT NULL,
    SortOrder NUMBER(10) DEFAULT '0' NOT NULL,
    IsDeleted NUMBER(3) DEFAULT '0' NOT NULL,
    DeletedAtUtc TIMESTAMP(6),
    DeletedByUserId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    Code VARCHAR2(64 CHAR),
    Icon VARCHAR2(128 CHAR),
    Color VARCHAR2(16 CHAR),
    Description VARCHAR2(500 CHAR),
    CONSTRAINT PK_fn_document_category PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_category_Scope_Parent_Name UNIQUE (TenantId, ParentId, Name),
    CONSTRAINT CK_fn_document_category_DeleteAudit CHECK ((((IsDeleted = 0) and (DeletedAtUtc is null) and (DeletedByUserId is null)) or ((IsDeleted = 1) and (DeletedAtUtc is not null) and (DeletedByUserId is not null))))
);
CREATE TABLE fn_document_category_guard (
    Id RAW(16) NOT NULL,
    Version NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_document_category_guard PRIMARY KEY (Id)
);
CREATE TABLE fn_document_deletion_fact (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    RetainUntilUtc TIMESTAMP(6) NOT NULL,
    ReasonKey VARCHAR2(32 CHAR) NOT NULL,
    VersionCount NUMBER(19) NOT NULL,
    PreviewTaskCount NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_document_deletion_fact PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_deletion_fact_DocumentId UNIQUE (DocumentId)
);
CREATE TABLE fn_document_item (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    CategoryId RAW(16),
    CurrentVersionId RAW(16),
    Title VARCHAR2(256 CHAR) NOT NULL,
    Description VARCHAR2(2000 CHAR),
    IsDeleted NUMBER(3) DEFAULT '0' NOT NULL,
    DeletedAtUtc TIMESTAMP(6),
    DeletedByUserId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    UpdatedByUserId RAW(16),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    DocumentNo VARCHAR2(64 CHAR),
    DocumentType NUMBER(10) DEFAULT '99' NOT NULL,
    SizeKb NUMBER(19) DEFAULT '0' NOT NULL,
    Thumbnail VARCHAR2(512 CHAR),
    Status NUMBER(10) DEFAULT '2' NOT NULL,
    LastAccessTime TIMESTAMP(6),
    AccessCount NUMBER(10) DEFAULT '0' NOT NULL,
    Sort NUMBER(10) DEFAULT '0' NOT NULL,
    VisibilityMode VARCHAR2(16 CHAR) DEFAULT 'host' NOT NULL,
    AccessRevision NUMBER(19) DEFAULT '1' NOT NULL,
    LastVersionNumber NUMBER(10) DEFAULT '0' NOT NULL,
    IsPurging NUMBER(3) DEFAULT '0' NOT NULL,
    CONSTRAINT PK_fn_document_item PRIMARY KEY (Id),
    CONSTRAINT CK_fn_document_item_DeleteAudit CHECK ((((IsDeleted = 0) and (DeletedAtUtc is null) and (DeletedByUserId is null)) or ((IsDeleted = 1) and (DeletedAtUtc is not null) and (DeletedByUserId is not null))))
);
CREATE TABLE fn_document_permission (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    DocumentId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    Actions NUMBER(10) DEFAULT '0' NOT NULL,
    CONSTRAINT PK_fn_document_permission PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_permission_HostSubject UNIQUE (DocumentId, UserId),
    CONSTRAINT UX_fn_document_permission_Scope_Document_User UNIQUE (TenantId, DocumentId, UserId)
);
CREATE TABLE fn_document_permission_audit (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    PreviousMode VARCHAR2(16 CHAR) NOT NULL,
    NewMode VARCHAR2(16 CHAR) NOT NULL,
    BeforeActionsJson CLOB NOT NULL,
    AfterActionsJson CLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_document_permission_audit PRIMARY KEY (Id)
);
CREATE TABLE fn_document_preview_attempt (
    Id RAW(16) NOT NULL,
    TaskId RAW(16) NOT NULL,
    ClaimVersion NUMBER(19) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    ErrorCode VARCHAR2(128 CHAR),
    CONSTRAINT PK_fn_document_preview_attempt PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_preview_attempt_TaskId UNIQUE (TaskId, ClaimVersion)
);
CREATE TABLE fn_document_preview_reference (
    Id RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    TaskId RAW(16) NOT NULL,
    FileId RAW(16) NOT NULL,
    Purpose VARCHAR2(16 CHAR) NOT NULL,
    StateKey VARCHAR2(24 CHAR) NOT NULL,
    ReleaseAfterUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_document_preview_reference PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_preview_reference_TaskId UNIQUE (TaskId, Purpose)
);
CREATE TABLE fn_document_preview_task (
    Id RAW(16) NOT NULL,
    DocumentItemId RAW(16) NOT NULL,
    VersionId RAW(16),
    DocumentTitle VARCHAR2(256 CHAR) NOT NULL,
    SourceFileId RAW(16) NOT NULL,
    SourceFileName VARCHAR2(260 CHAR),
    SourceMimeType VARCHAR2(128 CHAR),
    OutputFileId RAW(16),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    ErrorCode VARCHAR2(128 CHAR),
    RequestedByUserId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    StartedAtUtc TIMESTAMP(6),
    CompletedAtUtc TIMESTAMP(6),
    Version NUMBER(19) NOT NULL,
    SourceReferenceId RAW(16),
    OutputReferenceId RAW(16),
    OutputOwnerId RAW(16),
    AttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    NextAttemptAtUtc TIMESTAMP(6),
    LeaseExpiresAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_document_preview_task PRIMARY KEY (Id),
    CONSTRAINT CK_fn_document_preview_task_StatusKey CHECK ((StatusKey in ('preparing','pending','processing','succeeded','failed','cancelled')))
);
CREATE TABLE fn_document_share (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    DocumentId RAW(16) NOT NULL,
    ShareCode VARCHAR2(64 CHAR) NOT NULL,
    PasswordHash VARCHAR2(1024 CHAR),
    ExpireTime TIMESTAMP(6) NOT NULL,
    MaxAccessCount NUMBER(10),
    AccessCount NUMBER(10) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    PolicyRevision NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_document_share PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_share_Scope_Code UNIQUE (TenantId, ShareCode)
);
CREATE TABLE fn_document_share_session (
    Id RAW(16) NOT NULL,
    ShareId RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    AccessRevision NUMBER(19) NOT NULL,
    PolicyRevision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_document_share_session PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_share_session_ShareId_RequestKey UNIQUE (ShareId, RequestKey)
);
CREATE TABLE fn_document_tag (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    Name VARCHAR2(64 CHAR) NOT NULL,
    IsDeleted NUMBER(3) DEFAULT '0' NOT NULL,
    DeletedAtUtc TIMESTAMP(6),
    DeletedByUserId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    Color VARCHAR2(16 CHAR),
    UseCount NUMBER(10) DEFAULT '0' NOT NULL,
    Code VARCHAR2(64 CHAR),
    Icon VARCHAR2(128 CHAR),
    Description VARCHAR2(500 CHAR),
    IsHot NUMBER(3) DEFAULT '0' NOT NULL,
    IsRecommended NUMBER(3) DEFAULT '0' NOT NULL,
    CONSTRAINT PK_fn_document_tag PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_tag_Scope_Name UNIQUE (TenantId, Name),
    CONSTRAINT CK_fn_document_tag_DeleteAudit CHECK ((((IsDeleted = 0) and (DeletedAtUtc is null) and (DeletedByUserId is null)) or ((IsDeleted = 1) and (DeletedAtUtc is not null) and (DeletedByUserId is not null))))
);
CREATE TABLE fn_document_tag_assignment (
    DocumentItemId RAW(16) NOT NULL,
    TagId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_document_tag_assignment PRIMARY KEY (DocumentItemId, TagId)
);
CREATE TABLE fn_document_taxonomy_write_guard (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    CONSTRAINT PK_fn_document_taxonomy_write_guard PRIMARY KEY (Id),
    CONSTRAINT CK_fn_document_taxonomy_write_guard_HostScope CHECK ((TenantId is null))
);
CREATE TABLE fn_document_version (
    Id RAW(16) NOT NULL,
    DocumentItemId RAW(16) NOT NULL,
    FileId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    ContentHash VARCHAR2(64 CHAR),
    SizeBytes NUMBER(19) NOT NULL,
    UploadedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ChangeDescription VARCHAR2(500 CHAR),
    FileName VARCHAR2(260 CHAR),
    MimeType VARCHAR2(128 CHAR),
    Extension VARCHAR2(32 CHAR),
    CONSTRAINT PK_fn_document_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_version_Item_Number UNIQUE (DocumentItemId, VersionNumber),
    CONSTRAINT CK_fn_document_version_ContentHash CHECK (((ContentHash is null) or ((length(ContentHash) = 64) and regexp_like(ContentHash,'^[0-9a-f]{64}$')))),
    CONSTRAINT CK_fn_document_version_Number CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_document_version_deletion_audit (
    Id RAW(16) NOT NULL,
    DocumentItemId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    FileId RAW(16) NOT NULL,
    ContentHash VARCHAR2(64 CHAR),
    SizeBytes NUMBER(19) NOT NULL,
    UploadedByUserId RAW(16) NOT NULL,
    VersionCreatedAtUtc TIMESTAMP(6) NOT NULL,
    DeletedAtUtc TIMESTAMP(6) NOT NULL,
    DeletedByUserId RAW(16),
    DeletedBySourceKey VARCHAR2(32 CHAR) NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_document_version_deletion_audit PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_version_deletion_audit_VersionId UNIQUE (VersionId),
    CONSTRAINT CK_fn_document_version_deletion_audit_Number CHECK ((VersionNumber > 0)),
    CONSTRAINT CK_fn_document_version_deletion_audit_SourceKey CHECK ((DeletedBySourceKey in ('manual','retention')))
);
CREATE TABLE fn_document_version_operation (
    Id RAW(16) NOT NULL,
    RequestKey RAW(16) NOT NULL,
    DocumentId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    VersionId RAW(16) NOT NULL,
    FileId RAW(16) NOT NULL,
    ChangeDescription VARCHAR2(2000 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_document_version_operation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_version_operation_Request UNIQUE (DocumentId, ActorUserId, RequestKey)
);
CREATE TABLE fn_document_version_retention_setting (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    MinimumRetainedVersionsPerItem NUMBER(10) NOT NULL,
    MaximumRetainedHistoryVersions NUMBER(10) NOT NULL,
    PollSeconds NUMBER(10) NOT NULL,
    BatchSize NUMBER(10) NOT NULL,
    Version NUMBER(19) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_document_version_retention_setting PRIMARY KEY (Id),
    CONSTRAINT UX_fn_document_version_retention_setting_Host UNIQUE (TenantId)
);
CREATE TABLE fn_files_file (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    OriginalFileName VARCHAR2(260 CHAR) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    StorageKey VARCHAR2(512 CHAR) NOT NULL,
    ContentHash VARCHAR2(64 CHAR),
    StorageState VARCHAR2(16 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    DeletedAtUtc TIMESTAMP(6),
    FolderId RAW(16),
    Revision NUMBER(19) DEFAULT '0' NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    UpdatedByUserId RAW(16),
    UploadOperationKey VARCHAR2(128 CHAR),
    CONSTRAINT PK_fn_files_file PRIMARY KEY (Id),
    CONSTRAINT UX_fn_files_file_ProviderKey_StorageKey UNIQUE (ProviderKey, StorageKey),
    CONSTRAINT UX_fn_files_file_UploadOperationKey UNIQUE (UploadOperationKey),
    CONSTRAINT CK_fn_files_file_StorageState CHECK ((StorageState in ('pending','publishing','ready')))
);
CREATE TABLE fn_files_file_reference_claim (
    Id RAW(16) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    FileId RAW(16) NOT NULL,
    ConsumerModule VARCHAR2(64 CHAR) NOT NULL,
    ConsumerReferenceId RAW(16) NOT NULL,
    State VARCHAR2(16 CHAR) NOT NULL,
    ContentHash VARCHAR2(128 CHAR),
    SizeBytes NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    ConfirmedAtUtc TIMESTAMP(6),
    ReleasedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_files_file_reference_claim PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_files_file_reference_claim_IdempotencyKey UNIQUE (IdempotencyKey)
);
CREATE TABLE fn_files_folder (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ParentId RAW(16),
    Name VARCHAR2(128 CHAR) NOT NULL,
    DisplayOrder NUMBER(10) DEFAULT '0' NOT NULL,
    Revision NUMBER(19) DEFAULT '0' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    UpdatedByUserId RAW(16),
    DeletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_files_folder PRIMARY KEY (Id),
    CONSTRAINT UX_fn_files_folder_ParentId_Name UNIQUE (ParentId, Name)
);
CREATE TABLE fn_files_read_capability (
    Id RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    IssuerTenantId RAW(16),
    IssuerScopeKey VARCHAR2(64 CHAR) NOT NULL,
    RecipientTenantId RAW(16),
    RecipientScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DirectionKey VARCHAR2(8 CHAR) NOT NULL,
    FieldKey VARCHAR2(64 CHAR) NOT NULL,
    SourceFileId RAW(16) NOT NULL,
    OwnerReferenceId RAW(16) NOT NULL,
    OriginalFileName VARCHAR2(255 CHAR) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    RevokedAtUtc TIMESTAMP(6),
    Revision NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_files_read_capability PRIMARY KEY (Id),
    CONSTRAINT ux_fn_files_read_capability_key UNIQUE (CallId, IssuerScopeKey, DirectionKey, FieldKey, SourceFileId),
    CONSTRAINT ck_fn_files_read_capability_state CHECK (((Revision > 0) and (SizeBytes > 0) and (IssuerScopeKey <> RecipientScopeKey) and (DirectionKey in ('input','result')) and (StatusKey in ('active','revoked')) and (ExpiresAtUtc > CreatedAtUtc) and (((StatusKey = 'active') and (RevokedAtUtc is null)) or ((StatusKey = 'revoked') and (RevokedAtUtc is not null))) and (((IssuerTenantId is null) and (IssuerScopeKey = 'host')) or ((IssuerTenantId is not null) and (IssuerScopeKey <> 'host'))) and (((RecipientTenantId is null) and (RecipientScopeKey = 'host')) or ((RecipientTenantId is not null) and (RecipientScopeKey <> 'host')))))
);
CREATE TABLE fn_files_tenant_resource_file (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OwnerModuleKey VARCHAR2(64 CHAR) NOT NULL,
    ResourceId RAW(16) NOT NULL,
    OriginalFileName VARCHAR2(255 CHAR) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    StorageKey VARCHAR2(256 CHAR) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_files_tenant_resource_file PRIMARY KEY (Id),
    CONSTRAINT CK_fn_files_tenant_resource_file_StatusKey CHECK ((StatusKey in ('pending','ready','released')))
);
CREATE TABLE fn_goview_project (
    Id RAW(16) NOT NULL,
    ProjectKey VARCHAR2(128 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    CanvasJson CLOB NOT NULL,
    LatestPublishedVersionNumber NUMBER(10) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_goview_project PRIMARY KEY (Id),
    CONSTRAINT UX_fn_goview_project_ProjectKey UNIQUE (ProjectKey),
    CONSTRAINT CK_fn_goview_project_LatestPublishedVersionNumber CHECK ((LatestPublishedVersionNumber >= 0))
);
CREATE TABLE fn_goview_project_version (
    Id RAW(16) NOT NULL,
    ProjectId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    CanvasJson CLOB NOT NULL,
    ChangeNote VARCHAR2(512 CHAR),
    PublishedByUserId RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_goview_project_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_goview_project_version_ProjectId_VersionNumber UNIQUE (ProjectId, VersionNumber),
    CONSTRAINT CK_fn_goview_project_version_VersionNumber CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_identity_account_challenge (
    ChallengeId RAW(16) NOT NULL,
    Purpose NUMBER(3) NOT NULL,
    NormalizedEmail VARCHAR2(320 CHAR) NOT NULL,
    CredentialHash VARCHAR2(64 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    ConsumedAtUtc TIMESTAMP(6),
    AttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    MaxAttempts NUMBER(10) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    DeliveryStateKey VARCHAR2(16 CHAR),
    DeliveryCompletedAtUtc TIMESTAMP(6),
    DeliveryReconciledAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_identity_account_challenge PRIMARY KEY (ChallengeId),
    CONSTRAINT CK_fn_identity_account_challenge_CredentialHash CHECK ((length(CredentialHash) = 64)),
    CONSTRAINT CK_fn_identity_account_challenge_MaxAttempts CHECK ((MaxAttempts between 1 and 20))
);
CREATE TABLE fn_identity_api_key (
    Id RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    DisplayName VARCHAR2(128 CHAR) NOT NULL,
    KeyPrefix VARCHAR2(16 CHAR) NOT NULL,
    KeyHash VARCHAR2(64 CHAR) NOT NULL,
    PermissionsJson VARCHAR2(4000 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6),
    IsActive NUMBER(3) NOT NULL,
    LastUsedAtUtc TIMESTAMP(6),
    DisabledAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_api_key PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_api_key_KeyHash UNIQUE (KeyHash)
);
CREATE TABLE fn_identity_auth_audit (
    UsernameFingerprint VARCHAR2(64 CHAR) NOT NULL,
    EventType VARCHAR2(64 CHAR) NOT NULL,
    ResultCode VARCHAR2(128 CHAR) NOT NULL,
    Succeeded NUMBER(3) NOT NULL,
    IpAddress VARCHAR2(64 CHAR),
    UserAgent VARCHAR2(512 CHAR),
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    Id RAW(16) NOT NULL,
    UserId RAW(16),
    SessionId RAW(16),
    ContextTenantId RAW(16),
    ActorUserId RAW(16),
    TraceId VARCHAR2(64 CHAR),
    AuthenticationMethod VARCHAR2(40 CHAR),
    ClientId VARCHAR2(128 CHAR),
    CenterSessionId RAW(16),
    ApplicationSessionId RAW(16),
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_identity_auth_audit PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_browser_session (
    Id RAW(16) NOT NULL,
    HandleHash VARCHAR2(64 CHAR) NOT NULL,
    Ciphertext CLOB NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(19) NOT NULL,
    RefreshLeaseId RAW(16),
    RefreshLeaseUntilUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_identity_browser_session PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_identity_browser_session_handle UNIQUE (HandleHash)
);
CREATE TABLE fn_identity_ldap_connection (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    Name VARCHAR2(128 CHAR) NOT NULL,
    Host VARCHAR2(256 CHAR) NOT NULL,
    Port NUMBER(10) DEFAULT '389' NOT NULL,
    UseTls NUMBER(3) DEFAULT '0' NOT NULL,
    BaseDn VARCHAR2(512 CHAR) NOT NULL,
    BindDn VARCHAR2(512 CHAR) NOT NULL,
    BindPasswordProtected CLOB NOT NULL,
    UserSearchFilter VARCHAR2(256 CHAR) DEFAULT '(sAMAccountName={0})' NOT NULL,
    UserAccountAttribute VARCHAR2(128 CHAR) DEFAULT 'sAMAccountName' NOT NULL,
    EmployeeIdAttribute VARCHAR2(128 CHAR),
    DepartmentCodeAttribute VARCHAR2(128 CHAR),
    SyncSearchBaseDn VARCHAR2(512 CHAR) NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_ldap_connection PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_member_seat_operation (
    Id RAW(16) NOT NULL,
    RequestKey VARCHAR2(128 CHAR) NOT NULL,
    TenantId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    MemberId RAW(16) NOT NULL,
    InvitationId RAW(16),
    PreviousRole VARCHAR2(32 CHAR),
    PreviousStatus VARCHAR2(32 CHAR),
    MemberVersion NUMBER(10) NOT NULL,
    InvitationVersion NUMBER(10),
    Phase VARCHAR2(32 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR),
    ErrorCode VARCHAR2(128 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    DueAtUtc TIMESTAMP(6) NOT NULL,
    LeaseId RAW(16),
    LeaseUntilUtc TIMESTAMP(6),
    Version NUMBER(10) NOT NULL,
    Attempt NUMBER(10) NOT NULL,
    RegistrationWayId RAW(16),
    CONSTRAINT PK_fn_identity_member_seat_operation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_member_seat_operation_TenantId_RequestKey UNIQUE (TenantId, RequestKey)
);
CREATE TABLE fn_identity_navigation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ParentId RAW(16),
    RouteName VARCHAR2(64 CHAR) NOT NULL,
    Path VARCHAR2(256 CHAR) NOT NULL,
    ComponentKey VARCHAR2(64 CHAR) NOT NULL,
    Title VARCHAR2(128 CHAR) NOT NULL,
    Caption VARCHAR2(256 CHAR) NOT NULL,
    Icon VARCHAR2(64 CHAR) NOT NULL,
    DisplayOrder NUMBER(10) NOT NULL,
    RequiredPermission VARCHAR2(160 CHAR) NOT NULL,
    IsSystem NUMBER(3) DEFAULT '0' NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    MenuType VARCHAR2(16 CHAR) DEFAULT 'menu' NOT NULL,
    Redirect VARCHAR2(256 CHAR),
    LinkUrl VARCHAR2(512 CHAR),
    IsHidden NUMBER(3) DEFAULT '0' NOT NULL,
    IsKeepAlive NUMBER(3) DEFAULT '0' NOT NULL,
    IsAffix NUMBER(3) DEFAULT '0' NOT NULL,
    IsEmbedded NUMBER(3) DEFAULT '0' NOT NULL,
    Remark VARCHAR2(500 CHAR),
    CONSTRAINT PK_fn_identity_navigation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_navigation_Scope_RouteName UNIQUE (ScopeKey, RouteName)
);
CREATE TABLE fn_identity_oauth_authorization_state (
    Id RAW(16) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    CodeVerifier VARCHAR2(128 CHAR) NOT NULL,
    Nonce VARCHAR2(128 CHAR) NOT NULL,
    "MODE" VARCHAR2(16 CHAR) NOT NULL,
    UserId RAW(16),
    ReturnUrl VARCHAR2(2048 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oauth_authorization_state PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_oauth_provider (
    Id RAW(16) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    DisplayName VARCHAR2(128 CHAR) NOT NULL,
    Authority VARCHAR2(512 CHAR) NOT NULL,
    ClientId VARCHAR2(256 CHAR) NOT NULL,
    ClientSecretProtected CLOB NOT NULL,
    Scopes VARCHAR2(512 CHAR) DEFAULT 'openid profile email' NOT NULL,
    RedirectPath VARCHAR2(256 CHAR) DEFAULT '/api/v1/identity/oauth/callback' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_oauth_provider PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_oauth_provider_ProviderKey UNIQUE (ProviderKey)
);
CREATE TABLE fn_identity_oauth_user_link (
    Id RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    Subject VARCHAR2(256 CHAR) NOT NULL,
    Email VARCHAR2(256 CHAR),
    EmailVerified NUMBER(3) DEFAULT '0' NOT NULL,
    DisplayName VARCHAR2(256 CHAR),
    LinkedAtUtc TIMESTAMP(6) NOT NULL,
    LastUsedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_oauth_user_link PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_oauth_user_link_ProviderKey_Subject UNIQUE (ProviderKey, Subject),
    CONSTRAINT UX_fn_identity_oauth_user_link_UserId_ProviderKey UNIQUE (UserId, ProviderKey)
);
CREATE TABLE fn_identity_oidc_application (
    Id RAW(16) NOT NULL,
    ClientId VARCHAR2(256 CHAR) NOT NULL,
    ClientSecret CLOB,
    ConsentType VARCHAR2(64 CHAR),
    DisplayName VARCHAR2(256 CHAR),
    DisplayNamesJson CLOB,
    PermissionsJson CLOB,
    PostLogoutRedirectUrisJson CLOB,
    PropertiesJson CLOB,
    RedirectUrisJson CLOB,
    RequirementsJson CLOB,
    ApplicationType VARCHAR2(64 CHAR),
    JsonWebKeySetJson CLOB,
    SettingsJson CLOB,
    ClientType VARCHAR2(64 CHAR),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_application PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_oidc_application_ClientId UNIQUE (ClientId)
);
CREATE TABLE fn_identity_oidc_application_session (
    Id RAW(16) NOT NULL,
    CenterSessionId RAW(16) NOT NULL,
    OidcApplicationId RAW(16) NOT NULL,
    ClientId VARCHAR2(256 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    ActorScope VARCHAR2(64 CHAR) NOT NULL,
    EffectiveScope VARCHAR2(128 CHAR) NOT NULL,
    ActiveTenantId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    RevokedAtUtc TIMESTAMP(6),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_application_session PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_oidc_authorization (
    Id RAW(16) NOT NULL,
    ApplicationId RAW(16),
    CreationDateUtc TIMESTAMP(6),
    PropertiesJson CLOB,
    ScopesJson CLOB,
    Status VARCHAR2(64 CHAR),
    Subject VARCHAR2(512 CHAR),
    Type VARCHAR2(128 CHAR),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_authorization PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_oidc_center_session (
    Id RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    SecurityStamp VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    RevokedAtUtc TIMESTAMP(6),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_center_session PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_oidc_logout_delivery (
    Id RAW(16) NOT NULL,
    CenterSessionId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    ClientId VARCHAR2(256 CHAR) NOT NULL,
    TargetUri VARCHAR2(2048 CHAR) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    NextAttemptAtUtc TIMESTAMP(6) NOT NULL,
    LeaseId RAW(16),
    LeaseUntilUtc TIMESTAMP(6),
    LastErrorCode VARCHAR2(64 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    DeliveredAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_identity_oidc_logout_delivery PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_identity_oidc_logout_delivery_session_client UNIQUE (CenterSessionId, ClientId)
);
CREATE TABLE fn_identity_oidc_scope (
    Id RAW(16) NOT NULL,
    Name VARCHAR2(256 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    DescriptionsJson CLOB,
    DisplayName VARCHAR2(256 CHAR),
    DisplayNamesJson CLOB,
    PropertiesJson CLOB,
    ResourcesJson CLOB,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_scope PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_oidc_scope_Name UNIQUE (Name)
);
CREATE TABLE fn_identity_oidc_signing_key (
    Id RAW(16) NOT NULL,
    KeyId VARCHAR2(128 CHAR) NOT NULL,
    PublicKeyHash VARCHAR2(64 CHAR) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    LastActivatedAtUtc TIMESTAMP(6),
    RetireAfterUtc TIMESTAMP(6),
    IsRetired NUMBER(3) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_signing_key PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_identity_oidc_signing_key_KeyId UNIQUE (KeyId)
);
CREATE TABLE fn_identity_oidc_signing_node (
    Id RAW(16) NOT NULL,
    RoleKey VARCHAR2(16 CHAR) NOT NULL,
    SigningManifest VARCHAR2(64 CHAR) NOT NULL,
    EncryptionFingerprint VARCHAR2(64 CHAR) NOT NULL,
    PrivateKeysJson CLOB NOT NULL,
    PolicyVersion NUMBER(10) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_signing_node PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_oidc_signing_policy (
    Id RAW(16) NOT NULL,
    PolicyKey VARCHAR2(32 CHAR) NOT NULL,
    ActiveKeyId VARCHAR2(128 CHAR) NOT NULL,
    Version NUMBER(10) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_signing_policy PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_identity_oidc_signing_policy_key UNIQUE (PolicyKey)
);
CREATE TABLE fn_identity_oidc_token (
    Id RAW(16) NOT NULL,
    ApplicationId RAW(16),
    AuthorizationId RAW(16),
    CreationDateUtc TIMESTAMP(6),
    ExpirationDateUtc TIMESTAMP(6),
    Payload CLOB,
    PropertiesJson CLOB,
    RedemptionDateUtc TIMESTAMP(6),
    ReferenceId VARCHAR2(256 CHAR),
    Status VARCHAR2(64 CHAR),
    Subject VARCHAR2(512 CHAR),
    Type VARCHAR2(256 CHAR),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_oidc_token PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_oidc_token_ReferenceId UNIQUE (ReferenceId)
);
CREATE TABLE fn_identity_open_access_client (
    Id RAW(16) NOT NULL,
    ApiKeyId RAW(16) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    Remark VARCHAR2(256 CHAR),
    CreatedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    DailyRequestQuota NUMBER(10),
    CONSTRAINT PK_fn_identity_open_access_client PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_open_access_client_ApiKeyId UNIQUE (ApiKeyId)
);
CREATE TABLE fn_identity_organization_unit_projection (
    TenantId RAW(16) NOT NULL,
    UnitId RAW(16) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    IsActive NUMBER(3) NOT NULL,
    SourceVersion NUMBER(19) NOT NULL,
    SourceUpdatedAtUtc TIMESTAMP(6) NOT NULL,
    ProjectedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_organization_unit_projection PRIMARY KEY (TenantId, UnitId)
);
CREATE TABLE fn_identity_organization_user_unit_projection (
    TenantId RAW(16) NOT NULL,
    AssignmentId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    UnitId RAW(16) NOT NULL,
    IsActive NUMBER(3) NOT NULL,
    SourceVersion NUMBER(19) NOT NULL,
    SourceUpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_organization_user_unit_projection PRIMARY KEY (TenantId, AssignmentId)
);
CREATE TABLE fn_identity_refresh_session (
    ClientId VARCHAR2(64 CHAR) NOT NULL,
    TokenHash VARCHAR2(64 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    ConsumedAtUtc TIMESTAMP(6),
    RevokedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    Id RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    FamilyId RAW(16) NOT NULL,
    ReplacedById RAW(16),
    ActiveTenantId RAW(16),
    CONSTRAINT PK_fn_identity_refresh_session PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_refresh_session_TokenHash UNIQUE (TokenHash)
);
CREATE TABLE fn_identity_registration_invitation (
    InvitationId RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    NormalizedEmail VARCHAR2(320 CHAR) NOT NULL,
    CredentialHash VARCHAR2(64 CHAR) NOT NULL,
    RegistrationWayId RAW(16) NOT NULL,
    Status NUMBER(3) DEFAULT '0' NOT NULL,
    BoundUserId RAW(16),
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    ConsumedAtUtc TIMESTAMP(6),
    RevokedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_registration_invitation PRIMARY KEY (InvitationId),
    CONSTRAINT CK_fn_identity_registration_invitation_CredentialHash CHECK ((length(CredentialHash) = 64))
);
CREATE TABLE fn_identity_registration_policy (
    Id RAW(16) NOT NULL,
    IsPublicRegistrationEnabled NUMBER(3) DEFAULT '0' NOT NULL,
    RegistrationMode NUMBER(3) DEFAULT '1' NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_registration_policy PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_role (
    ScopeKey VARCHAR2(64 CHAR) NOT NULL,
    Code VARCHAR2(160 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    IsSystem NUMBER(3) NOT NULL,
    IsActive NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    IsSuperAdministrator NUMBER(3) DEFAULT '0' NOT NULL,
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    DataScopeKind VARCHAR2(64 CHAR) DEFAULT 'identity.data_scope.all' NOT NULL,
    CONSTRAINT PK_fn_identity_role PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_role_Scope_Code UNIQUE (ScopeKey, Code),
    CONSTRAINT CK_fn_identity_role_SuperAdministratorScope CHECK (((IsSuperAdministrator = 0) or ((IsSystem = 1) and (TenantId is null) and (ScopeKey = 'host'))))
);
CREATE TABLE fn_identity_role_data_scope_unit (
    RoleId RAW(16) NOT NULL,
    UnitId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_identity_role_data_scope_unit PRIMARY KEY (RoleId, UnitId)
);
CREATE TABLE fn_identity_role_field_grant (
    Id RAW(16) NOT NULL,
    RoleId RAW(16) NOT NULL,
    ResourceKey VARCHAR2(160 CHAR) NOT NULL,
    FieldKey VARCHAR2(160 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedById RAW(16) NOT NULL,
    CONSTRAINT PK_fn_identity_role_field_grant PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_role_field_grant_RoleResourceField UNIQUE (RoleId, ResourceKey, FieldKey),
    CONSTRAINT CK_fn_identity_role_field_grant_FieldKey CHECK ((length(FieldKey) between 1 and 160)),
    CONSTRAINT CK_fn_identity_role_field_grant_ResourceKey CHECK ((length(ResourceKey) between 3 and 160))
);
CREATE TABLE fn_identity_role_permission (
    PermissionCode VARCHAR2(160 CHAR) NOT NULL,
    RoleId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_identity_role_permission PRIMARY KEY (RoleId, PermissionCode)
);
CREATE TABLE fn_identity_signature_nonce (
    Id RAW(16) NOT NULL,
    AccessKeyId VARCHAR2(16 CHAR) NOT NULL,
    NonceDigest VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_identity_signature_nonce PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_signature_nonce_AccessKeyNonce UNIQUE (AccessKeyId, NonceDigest),
    CONSTRAINT CK_fn_identity_signature_nonce_AccessKeyId CHECK ((length(AccessKeyId) between 4 and 16)),
    CONSTRAINT CK_fn_identity_signature_nonce_NonceDigest CHECK ((length(NonceDigest) = 64))
);
CREATE TABLE fn_identity_tenant_invitation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    TargetEmail VARCHAR2(320 CHAR) NOT NULL,
    TargetUserId RAW(16),
    InvitedByUserId RAW(16) NOT NULL,
    MemberRole VARCHAR2(32 CHAR) NOT NULL,
    TokenHash VARCHAR2(128 CHAR) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_tenant_invitation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_tenant_invitation_TokenHash UNIQUE (TokenHash)
);
CREATE TABLE fn_identity_tenant_member (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    MemberRole VARCHAR2(32 CHAR) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_tenant_member PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_tenant_member_TenantUser UNIQUE (TenantId, UserId)
);
CREATE TABLE fn_identity_tenant_owner_transfer (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OperationId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    SourceMemberId RAW(16),
    SourceUserId RAW(16),
    SourcePreviousVersion NUMBER(10),
    SourceVersion NUMBER(10),
    TargetMemberId RAW(16) NOT NULL,
    TargetUserId RAW(16) NOT NULL,
    TargetPreviousVersion NUMBER(10) NOT NULL,
    TargetVersion NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    RequestDigest VARCHAR2(64 CHAR) NOT NULL,
    CONSTRAINT PK_fn_identity_tenant_owner_transfer PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_tenant_owner_transfer_TenantOperation UNIQUE (TenantId, OperationId)
);
CREATE TABLE fn_identity_user (
    ScopeKey VARCHAR2(64 CHAR) NOT NULL,
    Username VARCHAR2(128 CHAR) NOT NULL,
    NormalizedUsername VARCHAR2(128 CHAR) NOT NULL,
    DisplayName VARCHAR2(128 CHAR) NOT NULL,
    PasswordHash VARCHAR2(1024 CHAR) NOT NULL,
    IsActive NUMBER(3) NOT NULL,
    FailedLoginCount NUMBER(10) DEFAULT '0' NOT NULL,
    LockoutEndUtc TIMESTAMP(6),
    SecurityStamp VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    PreferredLocale VARCHAR2(35 CHAR) DEFAULT 'zh-CN' NOT NULL,
    ProfileVersion NUMBER(10) DEFAULT '1' NOT NULL,
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    AccountType VARCHAR2(32 CHAR) DEFAULT 'normal_user' NOT NULL,
    MustChangePassword NUMBER(3) DEFAULT '0' NOT NULL,
    PasswordChangedAtUtc TIMESTAMP(6),
    RetiredAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_identity_user PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_user_Scope_Username UNIQUE (ScopeKey, NormalizedUsername)
);
CREATE TABLE fn_identity_user_mfa_recovery_code (
    Id RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    CodeHash RAW(32) NOT NULL,
    ConsumedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_user_mfa_recovery_code PRIMARY KEY (Id)
);
CREATE TABLE fn_identity_user_profile (
    UserId RAW(16) NOT NULL,
    Nickname VARCHAR2(128 CHAR),
    PhoneNumber VARCHAR2(32 CHAR),
    Email VARCHAR2(256 CHAR),
    EmployeeNumber VARCHAR2(64 CHAR),
    Gender VARCHAR2(16 CHAR),
    JoinDateUtc DATE,
    SortOrder NUMBER(10) DEFAULT '100' NOT NULL,
    IdCardType VARCHAR2(32 CHAR),
    IdCardNumber VARCHAR2(64 CHAR),
    BirthDate DATE,
    Ethnicity VARCHAR2(64 CHAR),
    Address VARCHAR2(512 CHAR),
    GraduatedSchool VARCHAR2(256 CHAR),
    EducationLevel VARCHAR2(64 CHAR),
    PoliticalStatus VARCHAR2(64 CHAR),
    OfficePhone VARCHAR2(32 CHAR),
    EmergencyContact VARCHAR2(128 CHAR),
    EmergencyContactRelation VARCHAR2(32 CHAR),
    EmergencyContactPhone VARCHAR2(32 CHAR),
    EmergencyContactAddress VARCHAR2(512 CHAR),
    Remark VARCHAR2(512 CHAR),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    AvatarFileId RAW(16),
    SignatureFileId RAW(16),
    AvatarClaimKey VARCHAR2(200 CHAR),
    SignatureClaimKey VARCHAR2(200 CHAR),
    CONSTRAINT PK_fn_identity_user_profile PRIMARY KEY (UserId),
    CONSTRAINT UX_fn_identity_user_profile_Email UNIQUE (Email),
    CONSTRAINT UX_fn_identity_user_profile_EmployeeNumber UNIQUE (EmployeeNumber),
    CONSTRAINT UX_fn_identity_user_profile_IdCardType_IdCardNumber UNIQUE (IdCardType, IdCardNumber),
    CONSTRAINT UX_fn_identity_user_profile_PhoneNumber UNIQUE (PhoneNumber)
);
CREATE TABLE fn_identity_user_registration_way (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Code VARCHAR2(64 CHAR) NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    RoleId RAW(16) NOT NULL,
    OrganizationUnitId RAW(16) NOT NULL,
    PositionId RAW(16),
    SortOrder NUMBER(10) DEFAULT '0' NOT NULL,
    Remark VARCHAR2(256 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_identity_user_registration_way PRIMARY KEY (Id),
    CONSTRAINT UX_fn_identity_user_registration_way_TenantId_Code UNIQUE (TenantId, Code),
    CONSTRAINT UX_fn_identity_user_registration_way_TenantId_Name UNIQUE (TenantId, Name)
);
CREATE TABLE fn_identity_user_role (
    UserId RAW(16) NOT NULL,
    RoleId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_identity_user_role PRIMARY KEY (UserId, RoleId)
);
CREATE TABLE fn_identity_user_totp (
    UserId RAW(16) NOT NULL,
    SecretProtected VARCHAR2(512 CHAR) NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '0' NOT NULL,
    ConfirmedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    LastAcceptedCounter NUMBER(19),
    CONSTRAINT PK_fn_identity_user_totp PRIMARY KEY (UserId)
);
CREATE TABLE fn_import_export_profile (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OwnerUserId RAW(16) NOT NULL,
    SchemaKey VARCHAR2(128 CHAR) NOT NULL,
    WorksheetKey VARCHAR2(128 CHAR) NOT NULL,
    Name VARCHAR2(64 CHAR) NOT NULL,
    HeaderFingerprint VARCHAR2(64 CHAR) NOT NULL,
    ConfigurationJson CLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_import_export_profile PRIMARY KEY (Id),
    CONSTRAINT CK_fn_import_export_profile_Config CHECK (((ConfigurationJson IS JSON) and (length(ConfigurationJson) <= 16384))),
    CONSTRAINT CK_fn_import_export_profile_Version CHECK ((Version > 0))
);
CREATE TABLE fn_import_export_profile_scope (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_import_export_profile_scope PRIMARY KEY (Id),
    CONSTRAINT UX_fn_import_export_profile_scope_Tenant_User UNIQUE (TenantId, UserId)
);
CREATE TABLE fn_import_export_task (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    SchemaKey VARCHAR2(128 CHAR) NOT NULL,
    SchemaDisplayName VARCHAR2(128 CHAR) NOT NULL,
    WorksheetKey VARCHAR2(64 CHAR) NOT NULL,
    SourceFileId RAW(16) NOT NULL,
    SourceFileName VARCHAR2(260 CHAR),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    TotalRows NUMBER(10) NOT NULL,
    ValidRowCount NUMBER(10) NOT NULL,
    InvalidRowCount NUMBER(10) NOT NULL,
    PreviewRowsJson CLOB,
    ErrorCode VARCHAR2(128 CHAR),
    RequestedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    PreviewCompletedAtUtc TIMESTAMP(6),
    Version NUMBER(19) NOT NULL,
    ProcessedRowCount NUMBER(10) DEFAULT '0' NOT NULL,
    SucceededRowCount NUMBER(10) DEFAULT '0' NOT NULL,
    ExecutionFailedRowCount NUMBER(10) DEFAULT '0' NOT NULL,
    NextLineNumber NUMBER(10) DEFAULT '0' NOT NULL,
    ExecutionRowsJson CLOB,
    ErrorReceiptFileId RAW(16),
    ExecutionStartedAtUtc TIMESTAMP(6),
    ExecutionCompletedAtUtc TIMESTAMP(6),
    LeaseId RAW(16),
    LeaseExpiresAtUtc TIMESTAMP(6),
    ColumnMappingJson CLOB,
    ActorSessionBindingJson CLOB,
    SourceExpiresAtUtc TIMESTAMP(6) DEFAULT (CURRENT_TIMESTAMP + INTERVAL '7' DAY) NOT NULL,
    SourceReleaseStartedAtUtc TIMESTAMP(6),
    SourceReleasedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_import_export_task PRIMARY KEY (Id),
    CONSTRAINT CK_fn_import_export_task_ActorSessionBindingJson CHECK (((ActorSessionBindingJson is null) or ((ActorSessionBindingJson IS JSON) and (length(ActorSessionBindingJson) <= 4096)))),
    CONSTRAINT CK_fn_import_export_task_ColumnMappingJson CHECK (((ColumnMappingJson is null) or ((ColumnMappingJson IS JSON) and (length(ColumnMappingJson) <= 16896)))),
    CONSTRAINT CK_fn_import_export_task_StatusKey CHECK ((StatusKey in ('uploaded','preview_succeeded','preview_failed','queued','executing','execution_succeeded','execution_partial','execution_failed','canceled')))
);
CREATE TABLE fn_jobs_definition (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    JobKey VARCHAR2(64 CHAR) NOT NULL,
    DisplayName VARCHAR2(200 CHAR) NOT NULL,
    Description VARCHAR2(500 CHAR),
    IsEnabled NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedByUserId RAW(16),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    GroupName VARCHAR2(64 CHAR),
    AllowConcurrentExecutions NUMBER(3) DEFAULT '0' NOT NULL,
    HandlerKind VARCHAR2(32 CHAR) DEFAULT 'ping' NOT NULL,
    ArgsJson CLOB,
    CONSTRAINT PK_fn_jobs_definition PRIMARY KEY (Id),
    CONSTRAINT UX_fn_jobs_definition_JobKey UNIQUE (JobKey)
);
CREATE TABLE fn_jobs_execution (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    JobDefinitionId RAW(16) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    TriggerKind VARCHAR2(32 CHAR) NOT NULL,
    ErrorMessage VARCHAR2(2000 CHAR),
    StartedAtUtc TIMESTAMP(6),
    FinishedAtUtc TIMESTAMP(6),
    LeaseId RAW(16),
    LeaseExpiresAtUtc TIMESTAMP(6),
    AttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    NextAttemptAtUtc TIMESTAMP(6),
    JobScheduleId RAW(16),
    ScheduledForUtc TIMESTAMP(6),
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_jobs_execution PRIMARY KEY (Id)
);
CREATE TABLE fn_jobs_schedule (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    JobDefinitionId RAW(16) NOT NULL,
    TriggerKind VARCHAR2(32 CHAR) NOT NULL,
    CronExpression VARCHAR2(128 CHAR),
    TimeZoneId VARCHAR2(128 CHAR) NOT NULL,
    OneTimeAtUtc TIMESTAMP(6),
    MisfirePolicy VARCHAR2(32 CHAR) NOT NULL,
    IsEnabled NUMBER(3) NOT NULL,
    NextExecutionAtUtc TIMESTAMP(6),
    LastExecutionAtUtc TIMESTAMP(6),
    CompletedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    UpdatedByUserId RAW(16),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    NumberOfRuns NUMBER(19) DEFAULT '0' NOT NULL,
    NumberOfErrors NUMBER(19) DEFAULT '0' NOT NULL,
    StartTime TIMESTAMP(6),
    EndTime TIMESTAMP(6),
    Args VARCHAR2(500 CHAR),
    CONSTRAINT PK_fn_jobs_schedule PRIMARY KEY (Id),
    CONSTRAINT CK_fn_jobs_schedule_MisfirePolicy CHECK ((MisfirePolicy in ('skip','fire_once'))),
    CONSTRAINT CK_fn_jobs_schedule_TriggerKind CHECK ((TriggerKind in ('one_time','cron'))),
    CONSTRAINT CK_fn_jobs_schedule_TriggerShape CHECK ((((TriggerKind = 'one_time') and (CronExpression is null) and (OneTimeAtUtc is not null) and (MisfirePolicy = 'fire_once')) or ((TriggerKind = 'cron') and (CronExpression is not null) and (OneTimeAtUtc is null))))
);
CREATE TABLE fn_jobs_worker_instance (
    InstanceId RAW(16) NOT NULL,
    TenantId RAW(16),
    HostProfile VARCHAR2(128 CHAR) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    LastHeartbeatAtUtc TIMESTAMP(6) NOT NULL,
    WorkerVersion VARCHAR2(64 CHAR),
    CONSTRAINT PK_fn_jobs_worker_instance PRIMARY KEY (InstanceId)
);
CREATE TABLE fn_k3cloud_connection_config (
    Id RAW(16) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    BaseUrl VARCHAR2(512 CHAR) NOT NULL,
    AcctId VARCHAR2(64 CHAR) NOT NULL,
    Username VARCHAR2(64 CHAR) NOT NULL,
    PasswordProtected CLOB NOT NULL,
    Lcid NUMBER(10) DEFAULT '2052' NOT NULL,
    IsDefault NUMBER(3) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    LastTestedAtUtc TIMESTAMP(6),
    LastTestStatusKey VARCHAR2(32 CHAR),
    LastTestMessage VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_k3cloud_connection_config PRIMARY KEY (Id)
);
CREATE TABLE fn_k3cloud_document_sync (
    Id RAW(16) NOT NULL,
    ConnectionConfigId RAW(16) NOT NULL,
    DocumentTypeKey VARCHAR2(64 CHAR) NOT NULL,
    BusinessKey VARCHAR2(128 CHAR) NOT NULL,
    PayloadJson CLOB NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    LastStepKey VARCHAR2(16 CHAR),
    ExternalBillId VARCHAR2(64 CHAR),
    ExternalBillNo VARCHAR2(64 CHAR),
    LastErrorCode VARCHAR2(64 CHAR),
    LastErrorMessage VARCHAR2(512 CHAR),
    SubmittedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CreatedByUserId RAW(16) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_k3cloud_document_sync PRIMARY KEY (Id),
    CONSTRAINT UX_fn_k3cloud_document_sync_Connection_BusinessKey UNIQUE (ConnectionConfigId, DocumentTypeKey, BusinessKey),
    CONSTRAINT CK_fn_k3cloud_document_sync_StatusKey CHECK ((StatusKey in ('pending','save_succeeded','submitted','save_failed','submit_failed','provider_unknown')))
);
CREATE TABLE fn_messaging_cdc_heartbeat (
    Id RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_messaging_cdc_heartbeat PRIMARY KEY (Id),
    CONSTRAINT CK_fn_messaging_cdc_heartbeat_Id CHECK ((Id = HEXTORAW('01941f297c0070008000000000000001')))
);
CREATE TABLE fn_messaging_cutover_evidence (
    Id RAW(16) NOT NULL,
    EventType VARCHAR2(256 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    ResourceFingerprint VARCHAR2(64 CHAR) NOT NULL,
    SourceDigest VARCHAR2(64 CHAR) NOT NULL,
    ShadowPositionDigest VARCHAR2(64 CHAR) NOT NULL,
    SampleCount NUMBER(10) NOT NULL,
    VerifiedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    OperatorUserId RAW(16) NOT NULL,
    Reason VARCHAR2(512 CHAR) NOT NULL,
    CONSTRAINT PK_fn_messaging_cutover_evidence PRIMARY KEY (Id),
    CONSTRAINT CK_fn_messaging_cutover_evidence_SampleCount CHECK ((SampleCount between 1 and 10000))
);
CREATE TABLE fn_messaging_dead_letter (
    Id RAW(16) NOT NULL,
    ConsumerName VARCHAR2(200 CHAR) NOT NULL,
    DlqTopic VARCHAR2(249 CHAR) NOT NULL,
    DlqPartition NUMBER(10) NOT NULL,
    DlqOffset NUMBER(19) NOT NULL,
    SourceTopic VARCHAR2(249 CHAR) NOT NULL,
    SourcePartition NUMBER(10) NOT NULL,
    SourceOffset NUMBER(19) NOT NULL,
    MessageId RAW(16),
    MessageType VARCHAR2(256 CHAR),
    SchemaVersion NUMBER(10),
    TenantId RAW(16),
    Attempts NUMBER(10) NOT NULL,
    ErrorCode VARCHAR2(128 CHAR) NOT NULL,
    FirstFailedAtUtc TIMESTAMP(6) NOT NULL,
    LastFailedAtUtc TIMESTAMP(6) NOT NULL,
    CanReplay NUMBER(3) NOT NULL,
    ReplayedAtUtc TIMESTAMP(6),
    SnapshotJson CLOB NOT NULL,
    CONSTRAINT PK_fn_messaging_dead_letter PRIMARY KEY (Id),
    CONSTRAINT UX_fn_messaging_dead_letter_DlqTopic_DlqPartition_DlqOffset UNIQUE (DlqTopic, DlqPartition, DlqOffset),
    CONSTRAINT CK_fn_messaging_dead_letter_Attempts CHECK ((Attempts >= 0)),
    CONSTRAINT CK_fn_messaging_dead_letter_Position CHECK (((DlqPartition >= 0) and (DlqOffset >= 0) and (SourcePartition >= 0) and (SourceOffset >= 0)))
);
CREATE TABLE fn_messaging_domain_audit (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ActionKey VARCHAR2(128 CHAR) NOT NULL,
    EntityId RAW(16) NOT NULL,
    Outcome VARCHAR2(16 CHAR) NOT NULL,
    ActorUserId RAW(16),
    ActorDisplayName VARCHAR2(128 CHAR),
    TraceId VARCHAR2(64 CHAR),
    DiffSummaryJson CLOB,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_messaging_domain_audit PRIMARY KEY (Id),
    CONSTRAINT CK_fn_messaging_domain_audit_Outcome CHECK ((Outcome in ('requested','success','failure')))
);
CREATE TABLE fn_messaging_inbox_message (
    ConsumerName VARCHAR2(128 CHAR) NOT NULL,
    MessageId RAW(16) NOT NULL,
    MessageType VARCHAR2(256 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    TenantId RAW(16),
    PayloadHash RAW(32) NOT NULL,
    Status VARCHAR2(16 CHAR) NOT NULL,
    Attempts NUMBER(10) DEFAULT '0' NOT NULL,
    ReceivedAtUtc TIMESTAMP(6) NOT NULL,
    ProcessedAtUtc TIMESTAMP(6),
    LastErrorCode VARCHAR2(128 CHAR),
    LastError VARCHAR2(512 CHAR),
    CONSTRAINT PK_fn_messaging_inbox_message PRIMARY KEY (ConsumerName, MessageId),
    CONSTRAINT CK_fn_messaging_inbox_message_Attempts CHECK ((Attempts >= 0)),
    CONSTRAINT CK_fn_messaging_inbox_message_SchemaVersion CHECK ((SchemaVersion > 0)),
    CONSTRAINT CK_fn_messaging_inbox_message_Status CHECK ((Status in ('processing','processed','failed')))
);
CREATE TABLE fn_messaging_outbox_event (
    Id RAW(16) NOT NULL,
    MessageType VARCHAR2(256 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    TenantId RAW(16),
    PartitionKey VARCHAR2(256 CHAR) NOT NULL,
    CorrelationId VARCHAR2(128 CHAR),
    CausationId RAW(16),
    TraceParent VARCHAR2(128 CHAR),
    Producer VARCHAR2(128 CHAR) NOT NULL,
    Payload BLOB NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_messaging_outbox_event PRIMARY KEY (Id),
    CONSTRAINT CK_fn_messaging_outbox_event_SchemaVersion CHECK ((SchemaVersion > 0))
);
CREATE TABLE fn_messaging_replay_operation (
    Id RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    EventType VARCHAR2(256 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    TopicCode VARCHAR2(128 CHAR) NOT NULL,
    ConsumerName VARCHAR2(128 CHAR) NOT NULL,
    RequestJson CLOB NOT NULL,
    SnapshotJson CLOB,
    State VARCHAR2(32 CHAR) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    LeaseToken RAW(16),
    LeaseUntilUtc TIMESTAMP(6),
    InFlightPartition NUMBER(10),
    InFlightOffset NUMBER(19),
    ProcessedCount NUMBER(19) NOT NULL,
    AlreadyProcessedCount NUMBER(19) NOT NULL,
    RejectedCount NUMBER(19) NOT NULL,
    LastReasonCode VARCHAR2(128 CHAR),
    OperatorUserId RAW(16) NOT NULL,
    OperatorDisplayName VARCHAR2(128 CHAR) NOT NULL,
    Reason VARCHAR2(512 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_messaging_replay_operation PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_messaging_replay_operation_RequestId UNIQUE (RequestId),
    CONSTRAINT CK_fn_messaging_replay_operation_Counts CHECK (((AttemptCount >= 0) and (ProcessedCount >= 0) and (AlreadyProcessedCount >= 0) and (RejectedCount >= 0))),
    CONSTRAINT CK_fn_messaging_replay_operation_Intent CHECK ((((InFlightPartition is null) and (InFlightOffset is null)) or ((InFlightPartition >= 0) and (InFlightOffset >= 0)))),
    CONSTRAINT CK_fn_messaging_replay_operation_Json CHECK (((RequestJson IS JSON) and (length(RequestJson) <= 65536) and ((SnapshotJson is null) or ((SnapshotJson IS JSON) and (length(SnapshotJson) <= 65536))))),
    CONSTRAINT CK_fn_messaging_replay_operation_State CHECK ((State in ('prepared','running','partial','completed','cancel_requested','cancelled','result_unknown','blocked')))
);
CREATE TABLE fn_messaging_rollback_operation (
    Id RAW(16) NOT NULL,
    EventType VARCHAR2(256 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    Phase NUMBER(10) NOT NULL,
    ResourcesJson CLOB,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    HasPauseIntent NUMBER(3) DEFAULT '0' NOT NULL,
    OperatorUserId RAW(16),
    Reason VARCHAR2(512 CHAR),
    CONSTRAINT PK_fn_messaging_rollback_operation PRIMARY KEY (Id),
    CONSTRAINT CK_fn_messaging_rollback_operation_Phase CHECK ((Phase between 0 and 5)),
    CONSTRAINT CK_fn_messaging_rollback_operation_SchemaVersion CHECK ((SchemaVersion > 0))
);
CREATE TABLE fn_messaging_shadow_capture (
    Id RAW(16) NOT NULL,
    Generation RAW(16) NOT NULL,
    StartRequestId RAW(16) NOT NULL,
    MessageType VARCHAR2(256 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    State VARCHAR2(16 CHAR) NOT NULL,
    MaxEvents NUMBER(10) NOT NULL,
    MaxPayloadBytes NUMBER(19) NOT NULL,
    CapturedCount NUMBER(10) NOT NULL,
    CapturedBytes NUMBER(19) NOT NULL,
    MissingMetadataCount NUMBER(10) NOT NULL,
    LastReservedEventId RAW(16),
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    ClosedAtUtc TIMESTAMP(6),
    EndReason VARCHAR2(64 CHAR),
    OperatorUserId RAW(16) NOT NULL,
    OperatorDisplayName VARCHAR2(128 CHAR) NOT NULL,
    Reason VARCHAR2(512 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    StartExpectedGeneration RAW(16),
    CONSTRAINT PK_fn_messaging_shadow_capture PRIMARY KEY (Id),
    CONSTRAINT UX_fn_messaging_shadow_capture_Generation UNIQUE (Generation),
    CONSTRAINT UX_fn_messaging_shadow_capture_MessageType_SchemaVersion UNIQUE (MessageType, SchemaVersion),
    CONSTRAINT CK_fn_messaging_shadow_capture_Budget CHECK (((SchemaVersion > 0) and (MaxEvents between 1 and 10000) and (MaxPayloadBytes between 1 and 33554432) and (CapturedCount between 0 and MaxEvents) and (CapturedBytes between 0 and MaxPayloadBytes) and (MissingMetadataCount >= 0))),
    CONSTRAINT CK_fn_messaging_shadow_capture_State CHECK ((State in ('active','closed','blocked')))
);
CREATE TABLE fn_messaging_shadow_event (
    Id RAW(16) NOT NULL,
    CaptureGeneration RAW(16) NOT NULL,
    MessageType VARCHAR2(256 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    TenantId RAW(16),
    PartitionKey VARCHAR2(256 CHAR) NOT NULL,
    CorrelationId VARCHAR2(128 CHAR),
    CausationId RAW(16),
    TraceParent VARCHAR2(128 CHAR),
    Producer VARCHAR2(128 CHAR) NOT NULL,
    Payload BLOB NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_messaging_shadow_event PRIMARY KEY (Id),
    CONSTRAINT CK_fn_messaging_shadow_event_Version CHECK ((SchemaVersion > 0))
);
CREATE TABLE fn_messaging_stream_ownership (
    MessageType VARCHAR2(128 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    TopicCode VARCHAR2(128 CHAR) NOT NULL,
    CurrentOwner NUMBER(3) NOT NULL,
    PreviousOwner NUMBER(3) NOT NULL,
    CutoffEventId RAW(16) NOT NULL,
    CutoffOccurredAtUtc TIMESTAMP(6) NOT NULL,
    CdcSourcePositionJson CLOB,
    OperatorUserId RAW(16),
    Reason VARCHAR2(512 CHAR) NOT NULL,
    RollbackBoundaryEventId RAW(16),
    RollbackOccurredAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    RollbackState NUMBER(3) DEFAULT '0' NOT NULL,
    RollbackGeneration RAW(16),
    RollbackPreparedAtUtc TIMESTAMP(6),
    CdcKafkaBindingJson CLOB,
    CONSTRAINT PK_fn_messaging_stream_ownership PRIMARY KEY (MessageType, SchemaVersion),
    CONSTRAINT CK_fn_messaging_stream_ownership_CurrentOwner CHECK ((CurrentOwner between 0 and 2)),
    CONSTRAINT CK_fn_messaging_stream_ownership_PreviousOwner CHECK ((PreviousOwner between 0 and 2)),
    CONSTRAINT CK_fn_messaging_stream_ownership_RollbackState CHECK ((RollbackState between 0 and 1)),
    CONSTRAINT CK_fn_messaging_stream_ownership_SchemaVersion CHECK ((SchemaVersion between 1 and 65535))
);
CREATE TABLE fn_mqtt_client (
    Id RAW(16) NOT NULL,
    ClientKey VARCHAR2(64 CHAR) NOT NULL,
    DisplayName VARCHAR2(200 CHAR) NOT NULL,
    Description VARCHAR2(1000 CHAR),
    TenantId RAW(16),
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    SortOrder NUMBER(10) DEFAULT '0' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_mqtt_client PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mqtt_client_ClientKey UNIQUE (ClientKey)
);
CREATE TABLE fn_mqtt_message (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ClientId RAW(16),
    Topic VARCHAR2(256 CHAR) NOT NULL,
    PayloadSizeBytes NUMBER(10) NOT NULL,
    Qos NUMBER(10) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR),
    SummaryMessage VARCHAR2(2000 CHAR),
    PublishedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    PayloadDigest VARCHAR2(64 CHAR),
    ScopeTenantKey RAW(16) GENERATED ALWAYS AS (coalesce(TenantId,HEXTORAW('00000000000000000000000000000000'))) VIRTUAL,
    CONSTRAINT PK_fn_mqtt_message PRIMARY KEY (Id),
    CONSTRAINT UX_fn_mqtt_message_ScopeTenantKey_IdempotencyKey UNIQUE (ScopeTenantKey, IdempotencyKey),
    CONSTRAINT CK_fn_mqtt_message_Qos CHECK ((Qos between 0 and 2)),
    CONSTRAINT CK_fn_mqtt_message_Status CHECK ((Status in ('pending','published','failed')))
);
CREATE TABLE fn_notifications_announcement (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    Title VARCHAR2(200 CHAR) NOT NULL,
    Content VARCHAR2(4000 CHAR) NOT NULL,
    Kind VARCHAR2(32 CHAR) DEFAULT 'announcement' NOT NULL,
    AudienceKind VARCHAR2(32 CHAR) DEFAULT 'all' NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    PublishedAtUtc TIMESTAMP(6),
    PublishedByUserId RAW(16),
    RetractedAtUtc TIMESTAMP(6),
    RetractedByUserId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedByUserId RAW(16),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    ArchivedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_notifications_announcement PRIMARY KEY (Id)
);
CREATE TABLE fn_notifications_announcement_read_receipt (
    Id RAW(16) NOT NULL,
    AnnouncementId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    ReadAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_announcement_read_receipt PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_notifications_announcement_read_receipt_AnnouncementUser UNIQUE (AnnouncementId, UserId)
);
CREATE TABLE fn_notifications_announcement_target_organization (
    Id RAW(16) NOT NULL,
    AnnouncementId RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OrganizationUnitId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_notifications_announcement_target_organization PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_announcement_target_organization UNIQUE (AnnouncementId, TenantId, OrganizationUnitId)
);
CREATE TABLE fn_notifications_announcement_target_user (
    Id RAW(16) NOT NULL,
    AnnouncementId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_notifications_announcement_target_user PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_announcement_target_user UNIQUE (AnnouncementId, UserId)
);
CREATE TABLE fn_notifications_binding (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    BindingKey VARCHAR2(128 CHAR) NOT NULL,
    DraftDispatchModeKey VARCHAR2(16 CHAR) NOT NULL,
    DraftJson CLOB NOT NULL,
    DraftRevision NUMBER(19) NOT NULL,
    LatestPublishedVersionId RAW(16),
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_notifications_binding PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_binding_Scope_Key UNIQUE (TenantScopeKey, BindingKey),
    CONSTRAINT CK_fn_notifications_binding_Mode CHECK ((DraftDispatchModeKey in ('single','fan_out','failover','match'))),
    CONSTRAINT CK_fn_notifications_binding_Revision CHECK ((DraftRevision > 0)),
    CONSTRAINT CK_fn_notifications_binding_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_notifications_binding_Version CHECK ((Version > 0))
);
CREATE TABLE fn_notifications_binding_version (
    Id RAW(16) NOT NULL,
    BindingId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    ProducerKey VARCHAR2(128 CHAR) NOT NULL,
    SceneKey VARCHAR2(128 CHAR) NOT NULL,
    ChannelKey VARCHAR2(32 CHAR) NOT NULL,
    DispatchModeKey VARCHAR2(16 CHAR) NOT NULL,
    BindingTargetsJson CLOB NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    PublishedById RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_binding_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_binding_version_Hash UNIQUE (BindingId, ContentHash),
    CONSTRAINT UX_fn_notifications_binding_version_Number UNIQUE (BindingId, VersionNumber),
    CONSTRAINT CK_fn_notifications_binding_version_Mode CHECK ((DispatchModeKey in ('single','fan_out','failover','match'))),
    CONSTRAINT CK_fn_notifications_binding_version_Number CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_notifications_delivery (
    Id RAW(16) NOT NULL,
    IntentId RAW(16) NOT NULL,
    RecipientId RAW(16) NOT NULL,
    ChannelKey VARCHAR2(32 CHAR) NOT NULL,
    ProviderProfileVersionId RAW(16),
    BindingVersionId RAW(16),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    Revision NUMBER(19) DEFAULT '1' NOT NULL,
    LeaseOwnerKey VARCHAR2(128 CHAR),
    LeaseExpiresAtUtc TIMESTAMP(6),
    LeaseGeneration NUMBER(19) DEFAULT '1' NOT NULL,
    NextAttemptAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    ContentSnapshotJson CLOB,
    PreferenceVersion NUMBER(19),
    PolicyDecisionKey VARCHAR2(64 CHAR),
    SuppressionReasonCode VARCHAR2(128 CHAR),
    AttemptBudgetUsed NUMBER(19) DEFAULT '0' NOT NULL,
    DispatchLeaseGeneration NUMBER(19),
    CONSTRAINT PK_fn_notifications_delivery PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_delivery_Recipient_Channel_Profile UNIQUE (RecipientId, ChannelKey, ProviderProfileVersionId),
    CONSTRAINT CK_fn_notifications_delivery_LeaseGen CHECK ((LeaseGeneration > 0)),
    CONSTRAINT CK_fn_notifications_delivery_Revision CHECK ((Revision > 0)),
    CONSTRAINT CK_fn_notifications_delivery_Status CHECK ((StatusKey in ('persisted','accepted','sent','delivered','unknown','read','failed','suppressed','dead_lettered')))
);
CREATE TABLE fn_notifications_delivery_attempt (
    Id RAW(16) NOT NULL,
    DeliveryId RAW(16) NOT NULL,
    AttemptNumber NUMBER(10) NOT NULL,
    LeaseOwnerKey VARCHAR2(128 CHAR),
    LeaseGeneration NUMBER(19) NOT NULL,
    LeaseExpiresAtUtc TIMESTAMP(6),
    ResultCategoryKey VARCHAR2(32 CHAR),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    ProviderMessageId VARCHAR2(128 CHAR),
    ErrorCode VARCHAR2(128 CHAR),
    ReceiptDigest VARCHAR2(64 CHAR),
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    FinishedAtUtc TIMESTAMP(6),
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_notifications_delivery_attempt PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_attempt_Delivery_Number UNIQUE (DeliveryId, AttemptNumber),
    CONSTRAINT CK_fn_notifications_attempt_LeaseGen CHECK ((LeaseGeneration > 0)),
    CONSTRAINT CK_fn_notifications_attempt_Number CHECK ((AttemptNumber > 0))
);
CREATE TABLE fn_notifications_dingtalk_approval_sync (
    Id RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    WorkflowInstanceId RAW(16) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    DingTalkProcessInstanceId VARCHAR2(128 CHAR),
    ProcessCode VARCHAR2(128 CHAR) NOT NULL,
    OriginatorUserId VARCHAR2(64 CHAR) NOT NULL,
    DeptId NUMBER(19) NOT NULL,
    Title VARCHAR2(256 CHAR) NOT NULL,
    Summary VARCHAR2(2000 CHAR),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    ExternalStatusKey VARCHAR2(32 CHAR),
    ExternalResultKey VARCHAR2(32 CHAR),
    LastErrorCode VARCHAR2(64 CHAR),
    LastSyncedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CreatedByUserId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_notifications_dingtalk_approval_sync PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_dingtalk_approval_sync_Scope_Workflow UNIQUE (TenantScopeKey, WorkflowInstanceId),
    CONSTRAINT CK_fn_notifications_dingtalk_approval_sync_StatusKey CHECK ((StatusKey in ('pending_outbound','outbound_failed','running','completed','terminated')))
);
CREATE TABLE fn_notifications_domain_audit (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    IntentId RAW(16),
    OperationKey VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    ResourceTypeKey VARCHAR2(64 CHAR) NOT NULL,
    ResourceId RAW(16) NOT NULL,
    OutcomeKey VARCHAR2(32 CHAR) NOT NULL,
    DetailJson CLOB,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_notifications_domain_audit PRIMARY KEY (Id),
    CONSTRAINT CK_fn_notifications_domain_audit_ScopeKey CHECK ((ScopeKey in ('host','tenant')))
);
CREATE TABLE fn_notifications_inbox_message (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    RecipientUserId RAW(16) NOT NULL,
    Title VARCHAR2(200 CHAR) NOT NULL,
    Content VARCHAR2(4000 CHAR) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    ReadAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) DEFAULT 'host' NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) DEFAULT 'host' NOT NULL,
    IntentId RAW(16),
    ArchivedAtUtc TIMESTAMP(6),
    RevokedAtUtc TIMESTAMP(6),
    RevocationReason VARCHAR2(128 CHAR),
    DeepLinkJson VARCHAR2(512 CHAR),
    ProducerKey VARCHAR2(128 CHAR),
    SceneKey VARCHAR2(128 CHAR),
    CONSTRAINT PK_fn_notifications_inbox_message PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_inbox_Intent_Recipient UNIQUE (TenantScopeKey, IntentId, RecipientUserId),
    CONSTRAINT CK_fn_notifications_inbox_message_ScopeKey CHECK ((ScopeKey in ('host','tenant')))
);
CREATE TABLE fn_notifications_intent (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ProducerKey VARCHAR2(128 CHAR) NOT NULL,
    SceneKey VARCHAR2(128 CHAR) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    TemplateVersionId RAW(16) NOT NULL,
    BindingVersionId RAW(16),
    PolicyCategoryKey VARCHAR2(32 CHAR) NOT NULL,
    DispatchModeKey VARCHAR2(16 CHAR) NOT NULL,
    RouteSnapshotJson CLOB NOT NULL,
    ParameterSnapshotJson CLOB NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    Revision NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_notifications_intent PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_intent_Idempotency UNIQUE (TenantScopeKey, ProducerKey, IdempotencyKey),
    CONSTRAINT CK_fn_notifications_intent_Mode CHECK ((DispatchModeKey in ('single','fan_out','failover','match'))),
    CONSTRAINT CK_fn_notifications_intent_Policy CHECK ((PolicyCategoryKey in ('mandatory','transactional','informational','marketing'))),
    CONSTRAINT CK_fn_notifications_intent_Revision CHECK ((Revision > 0)),
    CONSTRAINT CK_fn_notifications_intent_ScopeKey CHECK ((ScopeKey in ('host','tenant')))
);
CREATE TABLE fn_notifications_intent_attachment (
    Id RAW(16) NOT NULL,
    IntentId RAW(16) NOT NULL,
    FileId RAW(16) NOT NULL,
    SortOrder NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_intent_attachment PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_intent_attachment_IntentFile UNIQUE (IntentId, FileId),
    CONSTRAINT CK_fn_notifications_intent_attachment_SortOrder CHECK ((SortOrder >= 0))
);
CREATE TABLE fn_notifications_preference (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    ChannelKey VARCHAR2(32 CHAR) NOT NULL,
    ChannelOptedOut NUMBER(3) DEFAULT '0' NOT NULL,
    MarketingConsentGranted NUMBER(3) DEFAULT '0' NOT NULL,
    QuietHoursJson CLOB,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_notifications_preference PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_preference_Scope_User_Channel UNIQUE (TenantScopeKey, UserId, ChannelKey),
    CONSTRAINT CK_fn_notifications_preference_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_notifications_preference_Version CHECK ((Version > 0))
);
CREATE TABLE fn_notifications_producer_scene (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ProducerKey VARCHAR2(128 CHAR) NOT NULL,
    SceneKey VARCHAR2(128 CHAR) NOT NULL,
    PolicyCategoryKey VARCHAR2(32 CHAR) NOT NULL,
    AllowedChannelKeysJson CLOB NOT NULL,
    EmergencyOverrideAllowed NUMBER(3) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_producer_scene PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_producer_scene_Scene UNIQUE (TenantScopeKey, ProducerKey, SceneKey),
    CONSTRAINT CK_fn_notifications_producer_scene_Policy CHECK ((PolicyCategoryKey in ('mandatory','transactional','informational','marketing'))),
    CONSTRAINT CK_fn_notifications_producer_scene_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_notifications_producer_scene_Version CHECK ((Version > 0))
);
CREATE TABLE fn_notifications_provider_profile (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ProfileKey VARCHAR2(128 CHAR) NOT NULL,
    ProviderTypeKey VARCHAR2(64 CHAR) NOT NULL,
    NonSecretConfigJson CLOB NOT NULL,
    SecretReference VARCHAR2(256 CHAR),
    IsEnabled NUMBER(3) DEFAULT '0' NOT NULL,
    DraftRevision NUMBER(19) NOT NULL,
    LatestPublishedVersionId RAW(16),
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_notifications_provider_profile PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_provider_profile_Scope_Key UNIQUE (TenantScopeKey, ProfileKey),
    CONSTRAINT CK_fn_notifications_provider_profile_Revision CHECK ((DraftRevision > 0)),
    CONSTRAINT CK_fn_notifications_provider_profile_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_notifications_provider_profile_Version CHECK ((Version > 0))
);
CREATE TABLE fn_notifications_provider_profile_version (
    Id RAW(16) NOT NULL,
    ProfileId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    ProviderTypeKey VARCHAR2(64 CHAR) NOT NULL,
    AdapterVersion VARCHAR2(32 CHAR) NOT NULL,
    NonSecretConfigJson CLOB NOT NULL,
    SecretReference VARCHAR2(256 CHAR),
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    PublishedById RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_provider_profile_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_profile_version_Hash UNIQUE (ProfileId, ContentHash),
    CONSTRAINT UX_fn_notifications_profile_version_Number UNIQUE (ProfileId, VersionNumber),
    CONSTRAINT CK_fn_notifications_profile_version_Number CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_notifications_quota_counter (
    Id RAW(16) NOT NULL,
    PolicyId RAW(16) NOT NULL,
    WindowStartUtc TIMESTAMP(6) NOT NULL,
    WindowSeconds NUMBER(10) NOT NULL,
    ReservedCount NUMBER(10) DEFAULT '0' NOT NULL,
    ConsumedCount NUMBER(10) DEFAULT '0' NOT NULL,
    ReleasedCount NUMBER(10) DEFAULT '0' NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_quota_counter PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_quota_counter_Window UNIQUE (PolicyId, WindowStartUtc),
    CONSTRAINT CK_fn_notifications_quota_counter_Counts CHECK (((ReservedCount >= 0) and (ConsumedCount >= 0) and (ReleasedCount >= 0)))
);
CREATE TABLE fn_notifications_quota_policy (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DimensionKey VARCHAR2(16 CHAR) NOT NULL,
    DimensionValue VARCHAR2(128 CHAR) NOT NULL,
    WindowSeconds NUMBER(10) NOT NULL,
    MaxCount NUMBER(10) NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_quota_policy PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_quota_policy_Scope UNIQUE (TenantScopeKey, DimensionKey, DimensionValue),
    CONSTRAINT CK_fn_notifications_quota_policy_Dimension CHECK ((DimensionKey in ('provider','tenant','producer','scene'))),
    CONSTRAINT CK_fn_notifications_quota_policy_MaxCount CHECK ((MaxCount > 0)),
    CONSTRAINT CK_fn_notifications_quota_policy_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_notifications_quota_policy_Version CHECK ((Version > 0)),
    CONSTRAINT CK_fn_notifications_quota_policy_Window CHECK ((WindowSeconds > 0))
);
CREATE TABLE fn_notifications_quota_reservation (
    Id RAW(16) NOT NULL,
    DeliveryId RAW(16) NOT NULL,
    PolicyId RAW(16) NOT NULL,
    DimensionKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    WindowStartUtc TIMESTAMP(6) NOT NULL,
    LeaseGeneration NUMBER(19) NOT NULL,
    StateKey VARCHAR2(32 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_quota_reservation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_quota_reservation_Attempt UNIQUE (DeliveryId, PolicyId, LeaseGeneration),
    CONSTRAINT CK_fn_notifications_quota_reservation_LeaseGen CHECK ((LeaseGeneration > 0)),
    CONSTRAINT CK_fn_notifications_quota_reservation_State CHECK ((StateKey in ('reserved','consumed','released','pending_reconciliation')))
);
CREATE TABLE fn_notifications_receipt (
    Id RAW(16) NOT NULL,
    ProviderTypeKey VARCHAR2(64 CHAR) NOT NULL,
    ProviderMessageId VARCHAR2(128 CHAR),
    ReceiptIdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    DeliveryId RAW(16),
    ExternalStatusKey VARCHAR2(64 CHAR) NOT NULL,
    MappedStatusKey VARCHAR2(32 CHAR) NOT NULL,
    PayloadDigest VARCHAR2(64 CHAR) NOT NULL,
    ReceivedAtUtc TIMESTAMP(6) NOT NULL,
    ProcessedAtUtc TIMESTAMP(6),
    ProcessStatusKey VARCHAR2(32 CHAR) NOT NULL,
    CONSTRAINT PK_fn_notifications_receipt PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_receipt_Idempotency UNIQUE (ProviderTypeKey, ReceiptIdempotencyKey),
    CONSTRAINT CK_fn_notifications_receipt_Mapped CHECK ((MappedStatusKey in ('persisted','accepted','sent','delivered','unknown','read','failed','suppressed','dead_lettered')))
);
CREATE TABLE fn_notifications_recipient (
    Id RAW(16) NOT NULL,
    IntentId RAW(16) NOT NULL,
    RecipientTypeKey VARCHAR2(32 CHAR) NOT NULL,
    RecipientKey VARCHAR2(128 CHAR) NOT NULL,
    UserId RAW(16),
    AddressDigest VARCHAR2(64 CHAR),
    ResolutionStatusKey VARCHAR2(32 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_recipient PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_recipient_Intent_Key UNIQUE (IntentId, RecipientTypeKey, RecipientKey),
    CONSTRAINT CK_fn_notifications_recipient_Status CHECK ((ResolutionStatusKey in ('pending','resolved','failed')))
);
CREATE TABLE fn_notifications_recipient_endpoint (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    ProviderProfileVersionId RAW(16) NOT NULL,
    EndpointKindKey VARCHAR2(32 CHAR) NOT NULL,
    ProtectedValue VARCHAR2(1024 CHAR) NOT NULL,
    MaskedValue VARCHAR2(128 CHAR) NOT NULL,
    VerificationStatusKey VARCHAR2(32 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_notifications_recipient_endpoint PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_endpoint_Scope_User_Profile_Kind UNIQUE (TenantScopeKey, UserId, ProviderProfileVersionId, EndpointKindKey),
    CONSTRAINT CK_fn_notifications_endpoint_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_notifications_endpoint_Verification CHECK ((VerificationStatusKey in ('pending','verified','failed')))
);
CREATE TABLE fn_notifications_recipient_endpoint_challenge (
    Id RAW(16) NOT NULL,
    RecipientEndpointId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    CodeHash VARCHAR2(64 CHAR) NOT NULL,
    AttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    MaxAttempts NUMBER(10) DEFAULT '5' NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    ConsumedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_recipient_endpoint_challenge PRIMARY KEY (Id)
);
CREATE TABLE fn_notifications_subscription_grant (
    Id RAW(16) NOT NULL,
    BindingId RAW(16) NOT NULL,
    TemplateId VARCHAR2(128 CHAR) NOT NULL,
    AuthorizationId RAW(16) NOT NULL,
    ReportedStatusKey VARCHAR2(32 CHAR) NOT NULL,
    StateKey VARCHAR2(32 CHAR) NOT NULL,
    DeliveryId RAW(16),
    LeaseGeneration NUMBER(19),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_subscription_grant PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_subscription_grant_Authorization UNIQUE (BindingId, TemplateId, AuthorizationId)
);
CREATE TABLE fn_notifications_template (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    TemplateKey VARCHAR2(128 CHAR) NOT NULL,
    ChannelKey VARCHAR2(32 CHAR) NOT NULL,
    ContentCategoryKey VARCHAR2(32 CHAR) NOT NULL,
    DraftSubject VARCHAR2(256 CHAR) NOT NULL,
    DraftBodyJson CLOB NOT NULL,
    DraftParameterSchemaJson CLOB NOT NULL,
    DraftRevision NUMBER(19) NOT NULL,
    LatestPublishedVersionId RAW(16),
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    LocaleTag VARCHAR2(35 CHAR) DEFAULT 'zh-CN' NOT NULL,
    DefaultLocaleTag VARCHAR2(35 CHAR) DEFAULT 'zh-CN' NOT NULL,
    CONSTRAINT PK_fn_notifications_template PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_template_Scope_Key_Locale UNIQUE (TenantScopeKey, TemplateKey, LocaleTag),
    CONSTRAINT CK_fn_notifications_template_Category CHECK ((ContentCategoryKey in ('mandatory','transactional','informational','marketing'))),
    CONSTRAINT CK_fn_notifications_template_Revision CHECK ((DraftRevision > 0)),
    CONSTRAINT CK_fn_notifications_template_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_notifications_template_Version CHECK ((Version > 0))
);
CREATE TABLE fn_notifications_template_version (
    Id RAW(16) NOT NULL,
    TemplateId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    Subject VARCHAR2(256 CHAR) NOT NULL,
    BodyJson CLOB NOT NULL,
    ParameterSchemaJson CLOB NOT NULL,
    ContentClassificationKey VARCHAR2(32 CHAR) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    PublishedById RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    LocaleTag VARCHAR2(35 CHAR) DEFAULT 'zh-CN' NOT NULL,
    CONSTRAINT PK_fn_notifications_template_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_template_version_Hash UNIQUE (TemplateId, ContentHash),
    CONSTRAINT UX_fn_notifications_template_version_Number UNIQUE (TemplateId, VersionNumber),
    CONSTRAINT CK_fn_notifications_template_version_Number CHECK ((VersionNumber > 0)),
    CONSTRAINT CK_fn_notifications_template_version_Schema CHECK ((SchemaVersion > 0))
);
CREATE TABLE fn_notifications_wechat_miniprogram_binding (
    Id RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    AppId VARCHAR2(32 CHAR) NOT NULL,
    ProviderProfileVersionId RAW(16) NOT NULL,
    OpenIdProtected CLOB NOT NULL,
    OpenIdMask VARCHAR2(64 CHAR) NOT NULL,
    OpenIdSha256Hex VARCHAR2(64 CHAR) NOT NULL,
    UnionIdProtected CLOB,
    UnionIdMask VARCHAR2(64 CHAR),
    VerificationStatusKey VARCHAR2(32 CHAR) NOT NULL,
    RecipientEndpointId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_notifications_wechat_miniprogram_binding PRIMARY KEY (Id),
    CONSTRAINT UX_fn_notifications_wechat_miniprogram_binding_Scope_App_OpenId UNIQUE (TenantScopeKey, AppId, OpenIdSha256Hex),
    CONSTRAINT UX_fn_notifications_wechat_miniprogram_binding_Scope_User_App UNIQUE (TenantScopeKey, UserId, AppId),
    CONSTRAINT CK_fn_notifications_wechat_miniprogram_binding_StatusKey CHECK ((VerificationStatusKey in ('verified','revoked')))
);
CREATE TABLE fn_notifications_wechat_miniprogram_subscription (
    BindingId RAW(16) NOT NULL,
    TemplateId VARCHAR2(128 CHAR) NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    AuthorizedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_notifications_wechat_miniprogram_subscription PRIMARY KEY (BindingId, TemplateId),
    CONSTRAINT CK_fn_notifications_wechat_miniprogram_subscription_StatusKey CHECK ((StatusKey in ('accepted','rejected')))
);
CREATE TABLE fn_ocr_id_card_task (
    Id RAW(16) NOT NULL,
    SourceFileId RAW(16) NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    RecognizedName VARCHAR2(64 CHAR),
    RecognizedIdNumber VARCHAR2(32 CHAR),
    RecognizedGender VARCHAR2(16 CHAR),
    RecognizedNation VARCHAR2(32 CHAR),
    RecognizedAddress VARCHAR2(256 CHAR),
    RecognizedBirthDate VARCHAR2(32 CHAR),
    ConfirmedName VARCHAR2(64 CHAR),
    ConfirmedIdNumber VARCHAR2(32 CHAR),
    ConfirmedGender VARCHAR2(16 CHAR),
    ConfirmedNation VARCHAR2(32 CHAR),
    ConfirmedAddress VARCHAR2(256 CHAR),
    ConfirmedBirthDate VARCHAR2(32 CHAR),
    RawResultJson CLOB,
    FailureMessage VARCHAR2(512 CHAR),
    RecognizedAtUtc TIMESTAMP(6),
    ConfirmedAtUtc TIMESTAMP(6),
    RejectedAtUtc TIMESTAMP(6),
    ConfirmedByUserId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CreatedByUserId RAW(16) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_ocr_id_card_task PRIMARY KEY (Id),
    CONSTRAINT CK_fn_ocr_id_card_task_StatusKey CHECK ((StatusKey in ('pending','recognized','failed','confirmed','rejected','provider_unknown')))
);
CREATE TABLE fn_ocr_provider_config (
    Id RAW(16) NOT NULL,
    ProviderKey VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    BaseUrl VARCHAR2(512 CHAR) NOT NULL,
    ApiKeyProtected CLOB,
    IsEnabled NUMBER(3) DEFAULT '0' NOT NULL,
    LastTestedAtUtc TIMESTAMP(6),
    LastTestStatusKey VARCHAR2(32 CHAR),
    LastTestMessage VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_ocr_provider_config PRIMARY KEY (Id),
    CONSTRAINT UX_fn_ocr_provider_config_ProviderKey UNIQUE (ProviderKey)
);
CREATE TABLE fn_organization_position (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    Code VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    UnitId RAW(16),
    PositionLevelId RAW(16),
    DisplayOrder NUMBER(10) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_organization_position PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_position_Tenant_Code UNIQUE (TenantId, Code)
);
CREATE TABLE fn_organization_position_import (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    TaskId RAW(16) NOT NULL,
    LineNumber NUMBER(10) NOT NULL,
    PayloadHash VARCHAR2(64 CHAR) NOT NULL,
    PositionId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_organization_position_import PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_position_import_Tenant_Task_Line UNIQUE (TenantId, TaskId, LineNumber)
);
CREATE TABLE fn_organization_position_level (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    Code VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    DisplayOrder NUMBER(10) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_organization_position_level PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_position_level_Tenant_Code UNIQUE (TenantId, Code)
);
CREATE TABLE fn_organization_registration_assignment (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    MemberId RAW(16) NOT NULL,
    MemberVersion NUMBER(10) NOT NULL,
    UserId RAW(16) NOT NULL,
    UnitId RAW(16) NOT NULL,
    PositionId RAW(16),
    Status VARCHAR2(16 CHAR) NOT NULL,
    ErrorCode VARCHAR2(160 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    DueAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_organization_registration_assignment PRIMARY KEY (Id),
    CONSTRAINT CK_fn_organization_registration_assignment_Status CHECK ((Status in ('Pending','Completed','Skipped'))),
    CONSTRAINT CK_fn_organization_registration_assignment_Version CHECK (((Version > 0) and (MemberVersion > 0)))
);
CREATE TABLE fn_organization_reporting_guard (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_organization_reporting_guard PRIMARY KEY (Id),
    CONSTRAINT ux_fn_organization_reporting_guard_tenant UNIQUE (TenantId)
);
CREATE TABLE fn_organization_reporting_line (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    EmployeeUserId RAW(16) NOT NULL,
    ManagerUserId RAW(16),
    Revision NUMBER(19) NOT NULL,
    UpdatedById RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_organization_reporting_line PRIMARY KEY (Id),
    CONSTRAINT ux_fn_organization_reporting_line_employee UNIQUE (TenantId, EmployeeUserId),
    CONSTRAINT ck_fn_organization_reporting_line_state CHECK (((Revision > 0) and (EmployeeUserId <> HEXTORAW('00000000000000000000000000000000')) and ((ManagerUserId is null) or ((ManagerUserId <> EmployeeUserId) and (ManagerUserId <> HEXTORAW('00000000000000000000000000000000'))))))
);
CREATE TABLE fn_organization_unit (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    ParentId RAW(16),
    Code VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    DisplayOrder NUMBER(10) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_organization_unit PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_unit_Tenant_Code UNIQUE (TenantId, Code)
);
CREATE TABLE fn_organization_unit_leadership (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    LeaderUserId RAW(16),
    Revision NUMBER(19) NOT NULL,
    UpdatedById RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_organization_unit_leadership PRIMARY KEY (Id),
    CONSTRAINT ck_fn_organization_unit_leadership_state CHECK (((Revision > 0) and ((LeaderUserId is null) or (LeaderUserId <> HEXTORAW('00000000000000000000000000000000')))))
);
CREATE TABLE fn_organization_user_position (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    PositionId RAW(16) NOT NULL,
    IsPrimary NUMBER(3) DEFAULT '0' NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_organization_user_position PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_user_position_Tenant_User_Position UNIQUE (TenantId, UserId, PositionId)
);
CREATE TABLE fn_organization_user_unit (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    UnitId RAW(16) NOT NULL,
    IsPrimary NUMBER(3) DEFAULT '0' NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    PublishedProjectionVersion NUMBER(10) DEFAULT '0' NOT NULL,
    CONSTRAINT PK_fn_organization_user_unit PRIMARY KEY (Id),
    CONSTRAINT UX_fn_organization_user_unit_Tenant_User_Unit UNIQUE (TenantId, UserId, UnitId)
);
CREATE TABLE fn_outbox_message (
    SchemaVersion NUMBER(10) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    TraceId VARCHAR2(32 CHAR),
    Payload BLOB NOT NULL,
    Attempts NUMBER(10) DEFAULT '0' NOT NULL,
    Error VARCHAR2(2000 CHAR),
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    LockId RAW(16),
    MessageType VARCHAR2(256 CHAR) NOT NULL,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    ProcessedAtUtc TIMESTAMP(6),
    NextAttemptAtUtc TIMESTAMP(6),
    LockedUntilUtc TIMESTAMP(6),
    DeadLetteredAtUtc TIMESTAMP(6),
    DeadLetterReasonCode VARCHAR2(128 CHAR),
    CONSTRAINT PK_fn_outbox_message PRIMARY KEY (Id)
);
CREATE TABLE fn_payment_merchant_config (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    Name VARCHAR2(128 CHAR) NOT NULL,
    ChannelKey VARCHAR2(32 CHAR) NOT NULL,
    AppId VARCHAR2(64 CHAR) NOT NULL,
    MerchantId VARCHAR2(32 CHAR) NOT NULL,
    CertificateSerialNo VARCHAR2(64 CHAR) NOT NULL,
    NotifyUrl VARCHAR2(512 CHAR) NOT NULL,
    ApiV3KeyProtected CLOB,
    PrivateKeyProtected CLOB,
    IsDefault NUMBER(3) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    ReturnUrl VARCHAR2(512 CHAR),
    CONSTRAINT PK_fn_payment_merchant_config PRIMARY KEY (Id),
    CONSTRAINT CK_fn_payment_merchant_config_ChannelKey CHECK ((ChannelKey in ('wechat_native','alipay_page')))
);
CREATE TABLE fn_payment_notify_receipt (
    Id RAW(16) NOT NULL,
    MerchantConfigId RAW(16) NOT NULL,
    ProviderNotifyId VARCHAR2(64 CHAR) NOT NULL,
    EventTypeKey VARCHAR2(64 CHAR) NOT NULL,
    OutTradeNo VARCHAR2(64 CHAR),
    ProcessStatusKey VARCHAR2(32 CHAR) NOT NULL,
    PayloadSummary VARCHAR2(512 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_payment_notify_receipt PRIMARY KEY (Id),
    CONSTRAINT UX_fn_payment_notify_receipt_MerchantConfigId_ProviderNotifyId UNIQUE (MerchantConfigId, ProviderNotifyId),
    CONSTRAINT CK_fn_payment_notify_receipt_ProcessStatusKey CHECK ((ProcessStatusKey in ('processed','ignored_duplicate','rejected')))
);
CREATE TABLE fn_payment_order (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    MerchantConfigId RAW(16) NOT NULL,
    ChannelKey VARCHAR2(32 CHAR) NOT NULL,
    OutTradeNo VARCHAR2(64 CHAR) NOT NULL,
    TradeStateKey VARCHAR2(32 CHAR) NOT NULL,
    AmountMinor NUMBER(19) NOT NULL,
    Currency VARCHAR2(8 CHAR) NOT NULL,
    Subject VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(256 CHAR),
    CodeUrl VARCHAR2(512 CHAR),
    ProviderTransactionId VARCHAR2(64 CHAR),
    FailMessage VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    PaidAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    IdempotencyKey RAW(16),
    RequestHash VARCHAR2(64 CHAR),
    CONSTRAINT PK_fn_payment_order PRIMARY KEY (Id),
    CONSTRAINT UX_fn_payment_order_OutTradeNo UNIQUE (OutTradeNo),
    CONSTRAINT UX_fn_payment_order_TenantId_IdempotencyKey UNIQUE (TenantId, IdempotencyKey),
    CONSTRAINT CK_fn_payment_order_AmountMinor CHECK ((AmountMinor > 0)),
    CONSTRAINT CK_fn_payment_order_ChannelKey CHECK ((ChannelKey in ('wechat_native','alipay_page'))),
    CONSTRAINT CK_fn_payment_order_TradeStateKey CHECK ((TradeStateKey in ('created','awaiting_payment','succeeded','closed','failed','refunding','refunded','provider_unknown')))
);
CREATE TABLE fn_payment_refund (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OrderId RAW(16) NOT NULL,
    MerchantConfigId RAW(16) NOT NULL,
    OutTradeNo VARCHAR2(64 CHAR) NOT NULL,
    OutRefundNo VARCHAR2(64 CHAR) NOT NULL,
    RefundStateKey VARCHAR2(32 CHAR) NOT NULL,
    AmountMinor NUMBER(19) NOT NULL,
    Currency VARCHAR2(8 CHAR) NOT NULL,
    Reason VARCHAR2(128 CHAR) NOT NULL,
    ProviderRefundId VARCHAR2(64 CHAR),
    FailMessage VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CompletedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_payment_refund PRIMARY KEY (Id),
    CONSTRAINT UX_fn_payment_refund_OutRefundNo UNIQUE (OutRefundNo),
    CONSTRAINT CK_fn_payment_refund_AmountMinor CHECK ((AmountMinor > 0)),
    CONSTRAINT CK_fn_payment_refund_RefundStateKey CHECK ((RefundStateKey in ('created','processing','succeeded','failed','closed','provider_unknown')))
);
CREATE TABLE fn_payment_subscription_fulfillment (
    Id RAW(16) NOT NULL,
    SubscriptionId RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    BeneficiaryTenantId RAW(16) NOT NULL,
    MerchantConfigId RAW(16) NOT NULL,
    AmountMinor NUMBER(19) NOT NULL,
    Currency VARCHAR2(3 CHAR) NOT NULL,
    EffectiveFromUtc TIMESTAMP(6) NOT NULL,
    EffectiveToUtc TIMESTAMP(6) NOT NULL,
    PaymentOrderId RAW(16),
    ProviderTransactionId VARCHAR2(128 CHAR),
    PaidAtUtc TIMESTAMP(6),
    LastRefundId RAW(16),
    RefundAmountMinor NUMBER(19) NOT NULL,
    Phase VARCHAR2(32 CHAR) NOT NULL,
    ErrorCode VARCHAR2(128 CHAR),
    DueAtUtc TIMESTAMP(6) NOT NULL,
    LeaseId RAW(16),
    LeaseUntilUtc TIMESTAMP(6),
    Attempt NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_payment_subscription_fulfillment PRIMARY KEY (Id)
);
CREATE TABLE fn_platform_backup_run (
    Id RAW(16) NOT NULL,
    TaskId RAW(16) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    ArtifactFileName VARCHAR2(260 CHAR),
    ArtifactSizeBytes NUMBER(19),
    ArtifactContentType VARCHAR2(128 CHAR),
    SummaryMessage VARCHAR2(2000 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_platform_backup_run PRIMARY KEY (Id),
    CONSTRAINT CK_fn_platform_backup_run_Status CHECK ((Status in ('pending','running','succeeded','failed')))
);
CREATE TABLE fn_platform_backup_task (
    Id RAW(16) NOT NULL,
    TaskKey VARCHAR2(64 CHAR) NOT NULL,
    DisplayName VARCHAR2(200 CHAR) NOT NULL,
    Description VARCHAR2(1000 CHAR),
    DatabaseProvider VARCHAR2(32 CHAR) NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    SortOrder NUMBER(10) DEFAULT '0' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_platform_backup_task PRIMARY KEY (Id),
    CONSTRAINT UX_fn_platform_backup_task_TaskKey UNIQUE (TaskKey),
    CONSTRAINT CK_fn_platform_backup_task_DatabaseProvider CHECK ((DatabaseProvider in ('sql_server','mysql','all')))
);
CREATE TABLE fn_platform_release_note (
    Id RAW(16) NOT NULL,
    VersionLabel VARCHAR2(64 CHAR) NOT NULL,
    VersionSortKey NUMBER(19) NOT NULL,
    Title VARCHAR2(200 CHAR) NOT NULL,
    Content CLOB NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    PublishedAtUtc TIMESTAMP(6),
    PublishedByUserId RAW(16),
    RetractedAtUtc TIMESTAMP(6),
    RetractedByUserId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedByUserId RAW(16),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_platform_release_note PRIMARY KEY (Id),
    CONSTRAINT UX_fn_platform_release_note_VersionLabel UNIQUE (VersionLabel)
);
CREATE TABLE fn_platform_release_note_read (
    Id RAW(16) NOT NULL,
    ReleaseNoteId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    ReadAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_platform_release_note_read PRIMARY KEY (Id),
    CONSTRAINT UX_fn_platform_release_note_read_User_ReleaseNote UNIQUE (UserId, ReleaseNoteId)
);
CREATE TABLE fn_pre_v1_naming_contract_state (
    Id NUMBER(3) NOT NULL,
    SchemaMode VARCHAR2(16 CHAR) NOT NULL,
    DestructiveDdlApprovalId VARCHAR2(64 CHAR) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_pre_v1_naming_contract_state PRIMARY KEY (Id),
    CONSTRAINT CK_fn_pre_v1_naming_contract_state_Id CHECK ((Id = 1)),
    CONSTRAINT CK_fn_pre_v1_naming_contract_state_SchemaMode CHECK ((SchemaMode in ('Contracting','Contracted')))
);
CREATE TABLE fn_printing_template (
    Id RAW(16) NOT NULL,
    TemplateKey VARCHAR2(128 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    FormSchemaKey VARCHAR2(128 CHAR) NOT NULL,
    LayoutHtml CLOB NOT NULL,
    LatestPublishedVersionNumber NUMBER(10) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(1) DEFAULT 1 NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_printing_template PRIMARY KEY (Id),
    CONSTRAINT UX_fn_printing_template_TemplateKey UNIQUE (TemplateKey),
    CONSTRAINT CK_fn_printing_template_LatestPublishedVersionNumber CHECK ((LatestPublishedVersionNumber >= 0))
);
CREATE TABLE fn_printing_template_tenant_grant (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    TemplateId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    GrantedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_printing_template_tenant_grant PRIMARY KEY (Id),
    CONSTRAINT UX_fn_printing_grant_Tenant_Template_Version UNIQUE (TenantId, TemplateId, VersionNumber)
);
CREATE TABLE fn_printing_template_version (
    Id RAW(16) NOT NULL,
    TemplateId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    LayoutHtml CLOB NOT NULL,
    ChangeNote VARCHAR2(512 CHAR),
    PublishedByUserId RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_printing_template_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_printing_template_version_TemplateId_VersionNumber UNIQUE (TemplateId, VersionNumber),
    CONSTRAINT CK_fn_printing_template_version_VersionNumber CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_regions_administrative_region (
    Id RAW(16) NOT NULL,
    ParentId RAW(16),
    Code VARCHAR2(12 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    ShortName VARCHAR2(64 CHAR),
    MergerName VARCHAR2(256 CHAR),
    ZipCode VARCHAR2(16 CHAR),
    CityCode VARCHAR2(16 CHAR),
    "LEVEL" NUMBER(10) NOT NULL,
    RegionType VARCHAR2(32 CHAR),
    PinYin VARCHAR2(128 CHAR),
    Longitude decimal(10,6),
    Latitude decimal(10,6),
    DisplayOrder NUMBER(10) NOT NULL,
    Remark VARCHAR2(256 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_regions_administrative_region PRIMARY KEY (Id),
    CONSTRAINT UX_fn_regions_administrative_region_Code UNIQUE (Code),
    CONSTRAINT CK_fn_regions_administrative_region_Level CHECK (("LEVEL" between 1 and 5))
);
CREATE TABLE fn_regions_dataset_manifest (
    Id RAW(16) NOT NULL,
    DatasetKey VARCHAR2(64 CHAR) NOT NULL,
    DatasetVersion VARCHAR2(64 CHAR) NOT NULL,
    SourceDigest VARCHAR2(128 CHAR) NOT NULL,
    RecordCount NUMBER(10) NOT NULL,
    AppliedAtUtc TIMESTAMP(6) NOT NULL,
    AppliedByUserId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_regions_dataset_manifest PRIMARY KEY (Id),
    CONSTRAINT UX_fn_regions_dataset_manifest_Key_Version UNIQUE (DatasetKey, DatasetVersion)
);
CREATE TABLE fn_reporting_data_source (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    Name VARCHAR2(128 CHAR) NOT NULL,
    ProviderKey VARCHAR2(32 CHAR) NOT NULL,
    ServerHost VARCHAR2(256 CHAR) NOT NULL,
    Port NUMBER(10) NOT NULL,
    DatabaseName VARCHAR2(128 CHAR) NOT NULL,
    Username VARCHAR2(128 CHAR) NOT NULL,
    PasswordProtected CLOB NOT NULL,
    TrustServerCertificate NUMBER(3) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    LastTestedAtUtc TIMESTAMP(6),
    LastTestStatusKey VARCHAR2(16 CHAR),
    LastTestMessage VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_reporting_data_source PRIMARY KEY (Id),
    CONSTRAINT CK_fn_reporting_data_source_LastTestStatusKey CHECK (((LastTestStatusKey is null) or (LastTestStatusKey in ('succeeded','failed')))),
    CONSTRAINT CK_fn_reporting_data_source_ProviderKey CHECK ((ProviderKey in ('sql_server','mysql')))
);
CREATE TABLE fn_reporting_definition (
    Id RAW(16) NOT NULL,
    GroupId RAW(16) NOT NULL,
    DataSourceId RAW(16) NOT NULL,
    DefinitionKey VARCHAR2(128 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    QueryPortKey VARCHAR2(128 CHAR) NOT NULL,
    ParameterSchemaJson CLOB NOT NULL,
    LayoutConfigJson CLOB NOT NULL,
    LatestPublishedVersionNumber NUMBER(10) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_reporting_definition PRIMARY KEY (Id),
    CONSTRAINT UX_fn_reporting_definition_DefinitionKey UNIQUE (DefinitionKey),
    CONSTRAINT CK_fn_reporting_definition_LatestPublishedVersionNumber CHECK ((LatestPublishedVersionNumber >= 0))
);
CREATE TABLE fn_reporting_definition_tenant_grant (
    Id RAW(16) NOT NULL,
    DefinitionId RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    IsEnabled NUMBER(1) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    UpdatedByUserId RAW(16),
    CONSTRAINT PK_fn_reporting_definition_tenant_grant PRIMARY KEY (Id),
    CONSTRAINT UX_fn_reporting_def_grant_Tenant_Definition UNIQUE (TenantId, DefinitionId)
);
CREATE TABLE fn_reporting_definition_version (
    Id RAW(16) NOT NULL,
    DefinitionId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    DataSourceId RAW(16) NOT NULL,
    QueryPortKey VARCHAR2(128 CHAR) NOT NULL,
    ParameterSchemaJson CLOB NOT NULL,
    LayoutConfigJson CLOB NOT NULL,
    ChangeNote VARCHAR2(512 CHAR),
    PublishedByUserId RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_reporting_definition_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_reporting_definition_version_DefinitionId_VersionNumber UNIQUE (DefinitionId, VersionNumber),
    CONSTRAINT CK_fn_reporting_definition_version_VersionNumber CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_reporting_definition_version_tenant_grant (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    DefinitionId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    GrantedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_reporting_definition_version_tenant_grant PRIMARY KEY (Id),
    CONSTRAINT UX_fn_reporting_grant_Tenant_Definition_Version UNIQUE (TenantId, DefinitionId, VersionNumber)
);
CREATE TABLE fn_reporting_export_task (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    DefinitionId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    DefinitionKey VARCHAR2(128 CHAR) NOT NULL,
    DefinitionName VARCHAR2(128 CHAR) NOT NULL,
    FormatKey VARCHAR2(32 CHAR) NOT NULL,
    ParametersJson CLOB NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    OutputFileId RAW(16),
    OutputFileName VARCHAR2(260 CHAR),
    RowCount NUMBER(10) DEFAULT '0' NOT NULL,
    ErrorCode VARCHAR2(128 CHAR),
    ErrorMessage VARCHAR2(1024 CHAR),
    RequestedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    LeaseId RAW(16),
    LeaseExpiresAtUtc TIMESTAMP(6),
    ActorPermissionCodesJson CLOB,
    ActorSessionBindingJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_reporting_export_task PRIMARY KEY (Id),
    CONSTRAINT CK_fn_reporting_export_task_FormatKey CHECK ((FormatKey = 'excel')),
    CONSTRAINT CK_fn_reporting_export_task_StatusKey CHECK ((StatusKey in ('queued','processing','succeeded','failed','canceled'))),
    CONSTRAINT CK_fn_reporting_export_task_VersionNumber CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_reporting_group (
    Id RAW(16) NOT NULL,
    ParentId RAW(16),
    Name VARCHAR2(128 CHAR) NOT NULL,
    SortOrder NUMBER(10) DEFAULT '0' NOT NULL,
    IsEnabled NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_reporting_group PRIMARY KEY (Id)
);
CREATE TABLE fn_seed_run (
    Profile VARCHAR2(16 CHAR) NOT NULL,
    EnvironmentName VARCHAR2(64 CHAR) NOT NULL,
    Status VARCHAR2(16 CHAR) NOT NULL,
    ApplicationVersion VARCHAR2(64 CHAR) NOT NULL,
    CorrelationId VARCHAR2(64 CHAR) NOT NULL,
    StartedAt TIMESTAMP(6) NOT NULL,
    CompletedAt TIMESTAMP(6),
    ErrorCode VARCHAR2(128 CHAR),
    Id RAW(16) NOT NULL,
    CONSTRAINT PK_fn_seed_run PRIMARY KEY (Id),
    CONSTRAINT CK_fn_seed_run_Status CHECK ((Status in ('Running','Succeeded','Failed','Cancelled')))
);
CREATE TABLE fn_seed_run_item (
    Contributor VARCHAR2(128 CHAR) NOT NULL,
    ContributorVersion NUMBER(10) NOT NULL,
    Status VARCHAR2(16 CHAR) NOT NULL,
    CreatedCount NUMBER(10) NOT NULL,
    UpdatedCount NUMBER(10) NOT NULL,
    SkippedCount NUMBER(10) NOT NULL,
    StartedAt TIMESTAMP(6) NOT NULL,
    CompletedAt TIMESTAMP(6),
    ErrorCode VARCHAR2(128 CHAR),
    RunId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_seed_run_item PRIMARY KEY (RunId, Contributor),
    CONSTRAINT CK_fn_seed_run_item_Counts CHECK (((CreatedCount >= 0) and (UpdatedCount >= 0) and (SkippedCount >= 0))),
    CONSTRAINT CK_fn_seed_run_item_Status CHECK ((Status in ('Running','Succeeded','Failed','Cancelled')))
);
CREATE TABLE fn_serialnumbers_allocation (
    Id RAW(16) NOT NULL,
    RuleId RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeTenantKey RAW(16) GENERATED ALWAYS AS (coalesce(TenantId,HEXTORAW('00000000000000000000000000000000'))) VIRTUAL,
    RuleKey VARCHAR2(128 CHAR) NOT NULL,
    ResetBucket VARCHAR2(8 CHAR) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    SequenceValue NUMBER(19) NOT NULL,
    SerialNumber VARCHAR2(128 CHAR) NOT NULL,
    AllocatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_serialnumbers_allocation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_serialnumbers_allocation_Idempotency UNIQUE (ScopeTenantKey, RuleId, IdempotencyKey),
    CONSTRAINT UX_fn_serialnumbers_allocation_Sequence UNIQUE (ScopeTenantKey, RuleId, ResetBucket, SequenceValue),
    CONSTRAINT CK_fn_serialnumbers_allocation_SequenceValue CHECK ((SequenceValue >= 1))
);
CREATE TABLE fn_serialnumbers_approval_cmd (
    Id RAW(16) NOT NULL,
    ApprovalRequestId RAW(16) NOT NULL,
    RuleId RAW(16) NOT NULL,
    RequestedByUserId RAW(16) NOT NULL,
    ScenarioKey VARCHAR2(64 CHAR) NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    BeforeSnapshotJson CLOB,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    AppliedVersion NUMBER(19),
    CompensatedVersion NUMBER(19),
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_serialnumbers_approval_cmd PRIMARY KEY (Id),
    CONSTRAINT ck_fn_serialnumbers_approval_cmd_snapshot CHECK (((BeforeSnapshotJson is null) or ((BeforeSnapshotJson IS JSON)))),
    CONSTRAINT ck_fn_serialnumbers_approval_cmd_state CHECK (((Revision > 0) and (ScenarioKey in ('serial_numbers.host_rule.update','serial_numbers.host_rule.disable')) and (((StatusKey = 'cancelled') and (BeforeSnapshotJson is null) and (AppliedVersion is null) and (CompensatedVersion is null)) or ((StatusKey = 'applied') and (BeforeSnapshotJson is not null) and (AppliedVersion is not null) and (AppliedVersion > 0) and (CompensatedVersion is null)) or ((StatusKey = 'compensated') and (BeforeSnapshotJson is not null) and (AppliedVersion is not null) and (AppliedVersion > 0) and (CompensatedVersion is not null) and (CompensatedVersion > AppliedVersion)))))
);
CREATE TABLE fn_serialnumbers_counter (
    Id RAW(16) NOT NULL,
    RuleId RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeTenantKey RAW(16) GENERATED ALWAYS AS (coalesce(TenantId,HEXTORAW('00000000000000000000000000000000'))) VIRTUAL,
    ResetBucket VARCHAR2(8 CHAR) NOT NULL,
    LastValue NUMBER(19) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_serialnumbers_counter PRIMARY KEY (Id),
    CONSTRAINT UX_fn_serialnumbers_counter_ScopeBucket UNIQUE (ScopeTenantKey, RuleId, ResetBucket),
    CONSTRAINT CK_fn_serialnumbers_counter_LastValue CHECK ((LastValue >= 1))
);
CREATE TABLE fn_serialnumbers_rule (
    Id RAW(16) NOT NULL,
    RuleKey VARCHAR2(128 CHAR) NOT NULL,
    DisplayName VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    Scope NUMBER(3) NOT NULL,
    ResetInterval NUMBER(3) NOT NULL,
    Pattern VARCHAR2(128 CHAR) NOT NULL,
    MinimumValue NUMBER(19) NOT NULL,
    MaximumValue NUMBER(19) NOT NULL,
    DisplayOrder NUMBER(10) NOT NULL,
    IsEnabled NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    UpdatedByUserId RAW(16),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_serialnumbers_rule PRIMARY KEY (Id),
    CONSTRAINT UX_fn_serialnumbers_rule_RuleKey UNIQUE (RuleKey),
    CONSTRAINT CK_fn_serialnumbers_rule_ResetInterval CHECK ((ResetInterval in (0,1,2,3))),
    CONSTRAINT CK_fn_serialnumbers_rule_Scope CHECK ((Scope in (0,1))),
    CONSTRAINT CK_fn_serialnumbers_rule_ValueRange CHECK (((MinimumValue >= 1) and (MaximumValue >= MinimumValue)))
);
CREATE TABLE fn_settings_config_entry (
    Id RAW(16) NOT NULL,
    ConfigKey VARCHAR2(128 CHAR) NOT NULL,
    DisplayName VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    ValueKind VARCHAR2(32 CHAR) NOT NULL,
    Value VARCHAR2(4000 CHAR) NOT NULL,
    DisplayOrder NUMBER(10) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    GroupName VARCHAR2(64 CHAR),
    CONSTRAINT PK_fn_settings_config_entry PRIMARY KEY (Id),
    CONSTRAINT UX_fn_settings_config_entry_ConfigKey UNIQUE (ConfigKey)
);
CREATE TABLE fn_settings_dict_item (
    Id RAW(16) NOT NULL,
    DictTypeId RAW(16) NOT NULL,
    Label VARCHAR2(128 CHAR) NOT NULL,
    Value VARCHAR2(128 CHAR) NOT NULL,
    Color VARCHAR2(32 CHAR),
    DisplayOrder NUMBER(10) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_settings_dict_item PRIMARY KEY (Id),
    CONSTRAINT UX_fn_settings_dict_item_Type_Value UNIQUE (DictTypeId, Value)
);
CREATE TABLE fn_settings_dict_type (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    Code VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    DisplayOrder NUMBER(10) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_settings_dict_type PRIMARY KEY (Id)
);
CREATE TABLE fn_settings_domain_audit (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ActionKey VARCHAR2(128 CHAR) NOT NULL,
    EntityId RAW(16) NOT NULL,
    Outcome VARCHAR2(16 CHAR) NOT NULL,
    ActorUserId RAW(16),
    ActorDisplayName VARCHAR2(128 CHAR),
    TraceId VARCHAR2(64 CHAR),
    DiffSummaryJson CLOB,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_settings_domain_audit PRIMARY KEY (Id),
    CONSTRAINT CK_fn_settings_domain_audit_Outcome CHECK ((Outcome in ('success','failure')))
);
CREATE TABLE fn_settings_query_scheme (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(40 CHAR) NOT NULL,
    GridKey VARCHAR2(128 CHAR) NOT NULL,
    OwnerUserId RAW(16) NOT NULL,
    Name VARCHAR2(64 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    ConfigurationJson CLOB NOT NULL,
    IsShared NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_settings_query_scheme PRIMARY KEY (Id),
    CONSTRAINT CK_fn_settings_query_scheme_Config CHECK ((length(ConfigurationJson) <= 16384)),
    CONSTRAINT CK_fn_settings_query_scheme_Scope CHECK ((((TenantId is null) and (ScopeKey = 'host')) or ((TenantId is not null) and (ScopeKey = concat('tenant:',lower(replace(RAWTOHEX(TenantId),'-',''))))))),
    CONSTRAINT CK_fn_settings_query_scheme_Shared CHECK (((IsShared = 0) or (TenantId is not null))),
    CONSTRAINT CK_fn_settings_query_scheme_Version CHECK ((Version > 0))
);
CREATE TABLE fn_settings_query_scheme_default (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(40 CHAR) NOT NULL,
    GridKey VARCHAR2(128 CHAR) NOT NULL,
    UserId RAW(16) NOT NULL,
    DefaultSchemeId RAW(16),
    Version NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_settings_query_scheme_default PRIMARY KEY (Id),
    CONSTRAINT UX_fn_settings_query_scheme_default_User_Scope_Grid UNIQUE (UserId, ScopeKey, GridKey),
    CONSTRAINT CK_fn_settings_query_scheme_default_Scope CHECK ((((TenantId is null) and (ScopeKey = 'host')) or ((TenantId is not null) and (ScopeKey = concat('tenant:',lower(replace(RAWTOHEX(TenantId),'-',''))))))),
    CONSTRAINT CK_fn_settings_query_scheme_default_Version CHECK ((Version >= 0))
);
CREATE TABLE fn_settings_user_grid_preference (
    Id RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    GridKey VARCHAR2(128 CHAR) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    ColumnsJson CLOB NOT NULL CHECK (ColumnsJson IS JSON),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_settings_user_grid_preference PRIMARY KEY (Id),
    CONSTRAINT UX_fn_settings_user_grid_preference_UserGrid UNIQUE (UserId, GridKey),
    CONSTRAINT CK_fn_settings_user_grid_preference_SchemaVersion CHECK ((SchemaVersion > 0))
);
CREATE TABLE fn_tenancy_domain_audit (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ActionKey VARCHAR2(128 CHAR) NOT NULL,
    EntityId RAW(16) NOT NULL,
    Outcome VARCHAR2(16 CHAR) NOT NULL,
    ActorUserId RAW(16),
    ActorDisplayName VARCHAR2(128 CHAR),
    TraceId VARCHAR2(64 CHAR),
    DiffSummaryJson CLOB,
    OccurredAtUtc TIMESTAMP(6) NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_tenancy_domain_audit PRIMARY KEY (Id),
    CONSTRAINT CK_fn_tenancy_domain_audit_Outcome CHECK ((Outcome in ('success','failure')))
);
CREATE TABLE fn_tenancy_entitlement_catalog (
    Id RAW(16) NOT NULL,
    Code VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    EntitlementType VARCHAR2(32 CHAR) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_tenancy_entitlement_catalog PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_entitlement_catalog_Code UNIQUE (Code)
);
CREATE TABLE fn_tenancy_invoice_entitlement (
    Id RAW(16) NOT NULL,
    InvoiceId RAW(16) NOT NULL,
    EntitlementId RAW(16) NOT NULL,
    EntitlementCode VARCHAR2(128 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_invoice_entitlement PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_invoice_entitlement_InvoiceId_EntitlementId UNIQUE (InvoiceId, EntitlementId)
);
CREATE TABLE fn_tenancy_lifecycle_guard (
    Id RAW(16) NOT NULL,
    Version NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_tenancy_lifecycle_guard PRIMARY KEY (Id)
);
CREATE TABLE fn_tenancy_offer_entitlement (
    Id RAW(16) NOT NULL,
    OfferId RAW(16) NOT NULL,
    EntitlementId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_tenancy_offer_entitlement PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_offer_entitlement_OfferId_EntitlementId UNIQUE (OfferId, EntitlementId)
);
CREATE TABLE fn_tenancy_package_offer (
    Id RAW(16) NOT NULL,
    PaymentTenantId RAW(16) NOT NULL,
    MerchantConfigId RAW(16) NOT NULL,
    AmountMinor NUMBER(19) NOT NULL,
    Currency VARCHAR2(3 CHAR) NOT NULL,
    SeatLimit NUMBER(19) NOT NULL,
    StorageLimit NUMBER(19) NOT NULL,
    DurationDays NUMBER(10) NOT NULL,
    IsActive NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_tenancy_package_offer PRIMARY KEY (Id)
);
CREATE TABLE fn_tenancy_quota_metric (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    MetricCode VARCHAR2(64 CHAR) NOT NULL,
    PeriodKey VARCHAR2(32 CHAR) NOT NULL,
    LimitValue NUMBER(19) NOT NULL,
    UsedValue NUMBER(19) DEFAULT '0' NOT NULL,
    ReservedValue NUMBER(19) DEFAULT '0' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    SourceSubscriptionId RAW(16),
    CONSTRAINT PK_fn_tenancy_quota_metric PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_quota_metric_TenantMetricPeriod UNIQUE (TenantId, MetricCode, PeriodKey)
);
CREATE TABLE fn_tenancy_quota_reservation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    MetricCode VARCHAR2(64 CHAR) NOT NULL,
    OperationId VARCHAR2(128 CHAR) NOT NULL,
    Amount NUMBER(19) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    MetricId RAW(16),
    CONSTRAINT PK_fn_tenancy_quota_reservation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_quota_reservation_Operation UNIQUE (TenantId, MetricCode, OperationId)
);
CREATE TABLE fn_tenancy_settings (
    Id RAW(16) NOT NULL,
    EntitlementEnforcementPhase VARCHAR2(32 CHAR) DEFAULT 'Compatibility' NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_tenancy_settings PRIMARY KEY (Id)
);
CREATE TABLE fn_tenancy_subscription_invoice (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    RequestId RAW(16) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    PackageId RAW(16) NOT NULL,
    PackageVersion NUMBER(10) NOT NULL,
    OfferVersion NUMBER(10) NOT NULL,
    PaymentTenantId RAW(16) NOT NULL,
    MerchantConfigId RAW(16) NOT NULL,
    PaymentOperationId RAW(16) NOT NULL,
    PaymentOrderId RAW(16),
    ProviderTransactionId VARCHAR2(128 CHAR),
    AmountMinor NUMBER(19) NOT NULL,
    Currency VARCHAR2(3 CHAR) NOT NULL,
    SeatLimit NUMBER(19) NOT NULL,
    StorageLimit NUMBER(19) NOT NULL,
    EffectiveFromUtc TIMESTAMP(6) NOT NULL,
    EffectiveToUtc TIMESTAMP(6) NOT NULL,
    Phase VARCHAR2(32 CHAR) NOT NULL,
    LastRefundId RAW(16),
    RefundAmountMinor NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) NOT NULL,
    Subject VARCHAR2(128 CHAR) NOT NULL,
    RenewalOfSubscriptionId RAW(16),
    RenewalSourceVersion NUMBER(10),
    CONSTRAINT PK_fn_tenancy_subscription_invoice PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_subscription_invoice_PaymentOperationId UNIQUE (PaymentOperationId),
    CONSTRAINT UX_fn_tenancy_subscription_invoice_TenantId_RequestId UNIQUE (TenantId, RequestId),
    CONSTRAINT ck_fn_tenancy_subscription_invoice_renewal_source CHECK ((((RenewalOfSubscriptionId is null) and (RenewalSourceVersion is null)) or ((RenewalOfSubscriptionId is not null) and (RenewalSourceVersion is not null) and (RenewalSourceVersion > 0))))
);
CREATE TABLE fn_tenancy_tenant (
    Id RAW(16) NOT NULL,
    Identifier VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Domain VARCHAR2(255 CHAR) NOT NULL,
    IsActive NUMBER(3) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    DefaultLocale VARCHAR2(35 CHAR) DEFAULT 'zh-CN' NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    TenantPackageId RAW(16),
    LogoFileId RAW(16),
    SystemTitle VARCHAR2(128 CHAR),
    ContactPhone VARCHAR2(32 CHAR),
    ContactEmail VARCHAR2(256 CHAR),
    ContactAddress VARCHAR2(512 CHAR),
    Copyright VARCHAR2(256 CHAR),
    LifecycleStatus VARCHAR2(32 CHAR) DEFAULT 'Active' NOT NULL,
    OwnerUserId RAW(16),
    ProvisioningStatus VARCHAR2(32 CHAR) DEFAULT 'Completed' NOT NULL,
    ProvisioningStep VARCHAR2(64 CHAR),
    LogoClaimKey VARCHAR2(200 CHAR),
    CONSTRAINT PK_fn_tenancy_tenant PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_tenant_Domain UNIQUE (Domain),
    CONSTRAINT UX_fn_tenancy_tenant_Identifier UNIQUE (Identifier)
);
CREATE TABLE fn_tenancy_tenant_entitlement_binding (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    EntitlementId RAW(16) NOT NULL,
    EffectiveFromUtc TIMESTAMP(6) NOT NULL,
    EffectiveToUtc TIMESTAMP(6),
    SourcePackageId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    SourceSubscriptionId RAW(16),
    CONSTRAINT PK_fn_tenancy_tenant_entitlement_binding PRIMARY KEY (Id)
);
CREATE TABLE fn_tenancy_tenant_package (
    Id RAW(16) NOT NULL,
    Code VARCHAR2(64 CHAR) NOT NULL,
    Name VARCHAR2(128 CHAR) NOT NULL,
    Description VARCHAR2(512 CHAR),
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_tenancy_tenant_package PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_tenant_package_Code UNIQUE (Code)
);
CREATE TABLE fn_tenancy_tenant_subscription (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    PackageId RAW(16),
    Status VARCHAR2(32 CHAR) NOT NULL,
    TrialEndsAtUtc TIMESTAMP(6),
    CurrentPeriodStartUtc TIMESTAMP(6) NOT NULL,
    CurrentPeriodEndUtc TIMESTAMP(6) NOT NULL,
    CancelledAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    ActiveSubscriptionKey VARCHAR2(8 CHAR) GENERATED ALWAYS AS ((case when (Status in ('Trial','Active')) then 'active' when (Status = 'PastDue') then 'pending' else NULL end)) VIRTUAL,
    CONSTRAINT PK_fn_tenancy_tenant_subscription PRIMARY KEY (Id),
    CONSTRAINT UX_fn_tenancy_tenant_subscription_TenantPeriodSlot UNIQUE (TenantId, ActiveSubscriptionKey)
);
CREATE TABLE fn_uuid_contract_state (
    Id NUMBER(3) NOT NULL,
    SchemaMode VARCHAR2(16 CHAR) NOT NULL,
    DestructiveDdlApprovalId VARCHAR2(64 CHAR) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_uuid_contract_state PRIMARY KEY (Id),
    CONSTRAINT CK_fn_uuid_contract_state_Id CHECK ((Id = 1)),
    CONSTRAINT CK_fn_uuid_contract_state_SchemaMode CHECK ((SchemaMode in ('Contracting','Binary16')))
);
CREATE TABLE fn_webhooks_delivery (
    Id RAW(16) NOT NULL,
    SubscriptionId RAW(16) NOT NULL,
    EventId RAW(16) NOT NULL,
    PayloadBody CLOB NOT NULL,
    PayloadDigest VARCHAR2(128 CHAR) NOT NULL,
    Status VARCHAR2(32 CHAR) NOT NULL,
    AttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    NextAttemptAtUtc TIMESTAMP(6),
    LastError VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_webhooks_delivery PRIMARY KEY (Id),
    CONSTRAINT UX_fn_webhooks_delivery_EventSubscription UNIQUE (SubscriptionId, EventId)
);
CREATE TABLE fn_webhooks_delivery_attempt (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    SubscriptionId RAW(16) NOT NULL,
    DeliveryId RAW(16) NOT NULL,
    ClaimVersion NUMBER(10) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    OutcomeKey VARCHAR2(16 CHAR) NOT NULL,
    HttpStatus NUMBER(10),
    ErrorCode VARCHAR2(128 CHAR),
    AppliedToDelivery NUMBER(3),
    CONSTRAINT PK_fn_webhooks_delivery_attempt PRIMARY KEY (Id),
    CONSTRAINT UX_fn_webhooks_delivery_attempt_DeliveryClaim UNIQUE (DeliveryId, ClaimVersion),
    CONSTRAINT CK_fn_webhooks_delivery_attempt_Outcome CHECK ((((OutcomeKey = 'started') and (CompletedAtUtc is null) and (AppliedToDelivery is null)) or ((OutcomeKey in ('delivered','failed')) and (CompletedAtUtc is not null) and (AppliedToDelivery is not null))))
);
CREATE TABLE fn_webhooks_delivery_recovery (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OperationId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    ActorSessionId RAW(16) NOT NULL,
    SubscriptionId RAW(16) NOT NULL,
    DeliveryId RAW(16) NOT NULL,
    EventId RAW(16) NOT NULL,
    PreviousVersion NUMBER(10) NOT NULL,
    Version NUMBER(10) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    PayloadSha256 VARCHAR2(64 CHAR) NOT NULL,
    ReceiverReceiptSha256 VARCHAR2(64 CHAR) NOT NULL,
    ConfirmedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_webhooks_delivery_recovery PRIMARY KEY (Id),
    CONSTRAINT UX_fn_webhooks_delivery_recovery_TenantOperation UNIQUE (TenantId, OperationId),
    CONSTRAINT CK_fn_webhooks_delivery_recovery_Version CHECK (((PreviousVersion >= 1) and (Version = (PreviousVersion + 1)) and (AttemptCount >= 0)))
);
CREATE TABLE fn_webhooks_delivery_replay (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OperationId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    ActorSessionId RAW(16) NOT NULL,
    SubscriptionId RAW(16) NOT NULL,
    DeliveryId RAW(16) NOT NULL,
    EventId RAW(16) NOT NULL,
    PreviousVersion NUMBER(10) NOT NULL,
    Version NUMBER(10) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    QueuedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_webhooks_delivery_replay PRIMARY KEY (Id),
    CONSTRAINT UX_fn_webhooks_delivery_replay_TenantOperation UNIQUE (TenantId, OperationId),
    CONSTRAINT CK_fn_webhooks_delivery_replay_Version CHECK (((PreviousVersion >= 1) and (Version = (PreviousVersion + 1)) and (AttemptCount >= 0)))
);
CREATE TABLE fn_webhooks_fanout_budget (
    TenantId RAW(16) NOT NULL,
    EventType VARCHAR2(128 CHAR) NOT NULL,
    UsedCount NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_webhooks_fanout_budget PRIMARY KEY (TenantId, EventType),
    CONSTRAINT ck_fn_webhooks_fanout_budget_used CHECK ((UsedCount >= 0))
);
CREATE TABLE fn_webhooks_key_rotation (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    OperationId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    ActorSessionId RAW(16) NOT NULL,
    SubscriptionId RAW(16) NOT NULL,
    PreviousKeyId RAW(16) NOT NULL,
    PreviousVersion NUMBER(10) NOT NULL,
    PreparedVersion NUMBER(10) NOT NULL,
    StateKey VARCHAR2(16 CHAR) NOT NULL,
    ProtectedSecret VARCHAR2(1024 CHAR),
    ProtectedFingerprint VARCHAR2(1024 CHAR) NOT NULL,
    PreparedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CompletedVersion NUMBER(10),
    CompletedByUserId RAW(16),
    CompletedBySessionId RAW(16),
    CONSTRAINT PK_fn_webhooks_key_rotation PRIMARY KEY (Id),
    CONSTRAINT UX_fn_webhooks_key_rotation_TenantOperation UNIQUE (TenantId, OperationId),
    CONSTRAINT CK_fn_webhooks_key_rotation_State CHECK (((PreviousVersion >= 1) and (PreparedVersion = (PreviousVersion + 1)) and (Id <> PreviousKeyId) and (((StateKey = 'prepared') and (ProtectedSecret is not null) and (CompletedAtUtc is null) and (CompletedVersion is null) and (CompletedByUserId is null) and (CompletedBySessionId is null)) or ((StateKey in ('activated','cancelled')) and (ProtectedSecret is null) and (CompletedAtUtc is not null) and (CompletedVersion > PreparedVersion) and (CompletedByUserId is not null) and (CompletedBySessionId is not null)))))
);
CREATE TABLE fn_webhooks_subscription (
    Id RAW(16) NOT NULL,
    TenantId RAW(16) NOT NULL,
    EventType VARCHAR2(128 CHAR) NOT NULL,
    TargetUrl VARCHAR2(2048 CHAR) NOT NULL,
    SigningSecretHash VARCHAR2(1024 CHAR) NOT NULL,
    IsActive NUMBER(3) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    Version NUMBER(10) DEFAULT '1' NOT NULL,
    SigningKeyId RAW(16) NOT NULL,
    PreparedRotationId RAW(16),
    CONSTRAINT PK_fn_webhooks_subscription PRIMARY KEY (Id),
    CONSTRAINT UX_fn_webhooks_subscription_SigningKeyId UNIQUE (SigningKeyId)
);
CREATE TABLE fn_workflow_action_evidence (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16) NOT NULL,
    TodoId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    OriginalAssigneeUserId RAW(16) NOT NULL,
    ActionKey VARCHAR2(32 CHAR) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    FormVersionId RAW(16) NOT NULL,
    FormRevision NUMBER(19) NOT NULL,
    SubmissionHash VARCHAR2(64 CHAR) NOT NULL,
    FileId RAW(16) NOT NULL,
    FileHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_action_evidence PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_action_evidence_request UNIQUE (InstanceId, IdempotencyKey)
);
CREATE TABLE fn_workflow_action_record (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16),
    TodoId RAW(16),
    ActionKey VARCHAR2(32 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    InstanceRevision NUMBER(19) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    CommentSummary VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ResultStatusKey VARCHAR2(16 CHAR),
    ResultTodoId RAW(16),
    CONSTRAINT PK_fn_workflow_action_record PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_action_record_Instance_Idempotency UNIQUE (InstanceId, IdempotencyKey)
);
CREATE TABLE fn_workflow_activation_binding (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ExecutionEpochId RAW(16) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    StepId RAW(16) NOT NULL,
    SourceEpochId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_activation_binding PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_activation_binding_node UNIQUE (ExecutionEpochId, NodeKey)
);
CREATE TABLE fn_workflow_activity_result (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    OutputFormRevision NUMBER(19) NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    OutputHash VARCHAR2(64 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    OutputJson CLOB NOT NULL,
    PatchJson CLOB NOT NULL,
    OutcomeKey VARCHAR2(16 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_activity_result PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_activity_result_outcome CHECK ((((OutcomeKey = 'applied') and (OutputFormRevision = (InputFormRevision + 1))) or ((OutcomeKey = 'skipped') and (OutputFormRevision = InputFormRevision))))
);
CREATE TABLE fn_workflow_activity_work (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    ExecutionSequence NUMBER(19) NOT NULL,
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(128 CHAR),
    DueAtUtc TIMESTAMP(6) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    LeaseGeneration NUMBER(19) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    LeaseOwnerKey VARCHAR2(64 CHAR),
    LeaseExpiresAtUtc TIMESTAMP(6),
    CompletedAtUtc TIMESTAMP(6),
    ResultStatusKey VARCHAR2(16 CHAR),
    ResultTodoId RAW(16),
    ResumeBarrierId RAW(16),
    ExecutionEpochId RAW(16) NOT NULL,
    CauseKindKey VARCHAR2(32 CHAR),
    SourceStepId RAW(16),
    RouteDecisionId RAW(16),
    ReturnRoundId RAW(16),
    CONSTRAINT PK_fn_workflow_activity_work PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_activity_work_cause_kind CHECK (((CauseKindKey is null) or (CauseKindKey in ('sequence','fork','join','region','return')))),
    CONSTRAINT ck_fn_workflow_activity_work_receipt CHECK (((((case when (ReturnRoundId is null) then 0 else 1 end) + (case when (RouteDecisionId is null) then 0 else 1 end)) + (case when (ResumeBarrierId is null) then 0 else 1 end)) <= 1))
);
CREATE TABLE fn_workflow_approval_group (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16) NOT NULL,
    GroupKey VARCHAR2(64 CHAR) NOT NULL,
    GroupName VARCHAR2(128 CHAR),
    SequenceNo NUMBER(10) NOT NULL,
    ModeKey VARCHAR2(16 CHAR) NOT NULL,
    RequiredApprovalCount NUMBER(10) NOT NULL,
    SlotCount NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_approval_group PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_approval_group_key UNIQUE (StepId, GroupKey),
    CONSTRAINT uq_fn_workflow_approval_group_sequence UNIQUE (StepId, SequenceNo),
    CONSTRAINT ck_fn_workflow_approval_group_state_306 CHECK (((SequenceNo between 1 and 8) and (Revision > 0) and (((ModeKey = 'system') and (SlotCount = 0) and (RequiredApprovalCount = 0) and (StatusKey = 'approved') and (CompletedAtUtc is not null)) or ((ModeKey in ('single','all','any','nOfM','percent','sequential')) and (SlotCount between 1 and 20) and (RequiredApprovalCount between 1 and SlotCount) and ((ModeKey <> 'single') or (SlotCount = 1)) and ((ModeKey not in ('all','sequential')) or (RequiredApprovalCount = SlotCount)) and ((ModeKey <> 'any') or (RequiredApprovalCount = 1)) and (((StatusKey = 'active') and (CompletedAtUtc is null)) or ((StatusKey in ('approved','rejected','cancelled')) and (CompletedAtUtc is not null)))))))
);
CREATE TABLE fn_workflow_approval_slot (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16) NOT NULL,
    TodoId RAW(16),
    AssigneeUserId RAW(16) NOT NULL,
    DecisionKey VARCHAR2(16 CHAR),
    Revision NUMBER(19) DEFAULT '1' NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    DecidedAtUtc TIMESTAMP(6),
    SequenceNo NUMBER(10),
    GroupId RAW(16),
    CONSTRAINT PK_fn_workflow_approval_slot PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_workflow_approval_slot_Step_Assignee UNIQUE (StepId, AssigneeUserId),
    CONSTRAINT UQ_fn_workflow_approval_slot_Todo UNIQUE (TodoId),
    CONSTRAINT UX_fn_workflow_approval_slot_Sequence UNIQUE (StepId, SequenceNo),
    CONSTRAINT CK_fn_workflow_approval_slot_Activation CHECK ((((SequenceNo is null) or (SequenceNo > 0)) and ((TodoId is not null) or ((SequenceNo is not null) and ((DecisionKey is null) or (DecisionKey = 'cancelled')))))),
    CONSTRAINT CK_fn_workflow_approval_slot_Decision CHECK (((DecisionKey is null) or (DecisionKey in ('approve','reject','cancelled')))),
    CONSTRAINT CK_fn_workflow_approval_slot_Revision CHECK ((Revision > 0))
);
CREATE TABLE fn_workflow_async_barrier (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    DependencyCallIdsJson CLOB NOT NULL,
    DependencyHash VARCHAR2(64 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(128 CHAR),
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    LeaseGeneration NUMBER(19) NOT NULL,
    LeaseOwnerKey VARCHAR2(64 CHAR),
    LeaseExpiresAtUtc TIMESTAMP(6),
    FailureCount NUMBER(10) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    ResumeWorkId RAW(16),
    OutputJson CLOB,
    OutputHash VARCHAR2(64 CHAR),
    OutputFormRevision NUMBER(19),
    DueAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    ErrorKey VARCHAR2(128 CHAR),
    CONSTRAINT PK_fn_workflow_async_barrier PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_async_barrier_lease CHECK ((((StatusKey = 'applying') and (LeaseOwnerKey is not null) and (LeaseExpiresAtUtc is not null)) or ((StatusKey <> 'applying') and (LeaseOwnerKey is null) and (LeaseExpiresAtUtc is null)))),
    CONSTRAINT ck_fn_workflow_async_barrier_release CHECK (((StatusKey <> 'released') or ((ResumeWorkId is not null) and (OutputJson is not null) and (OutputHash is not null) and (OutputFormRevision > 0) and (CompletedAtUtc is not null)))),
    CONSTRAINT ck_fn_workflow_async_barrier_state CHECK (((StatusKey in ('pending','applying','released','cancelled','failed')) and (LeaseGeneration >= 0) and (FailureCount between 0 and 8) and (Revision > 0) and (InputFormRevision > 0)))
);
CREATE TABLE fn_workflow_branch_merge (
    ParallelJoinId RAW(16) NOT NULL,
    FormRevision NUMBER(19) NOT NULL,
    OutputJson CLOB NOT NULL,
    MergedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_branch_merge PRIMARY KEY (ParallelJoinId)
);
CREATE TABLE fn_workflow_branch_state (
    ParallelJoinId RAW(16) NOT NULL,
    BranchKey VARCHAR2(128 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    OutputJson CLOB NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_workflow_branch_state PRIMARY KEY (ParallelJoinId, BranchKey)
);
CREATE TABLE fn_workflow_business_cmd (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    ContinuationNodeKey VARCHAR2(128 CHAR) NOT NULL,
    ActionKey VARCHAR2(64 CHAR) NOT NULL,
    ActionVersion NUMBER(10) NOT NULL,
    ActionHash VARCHAR2(64 CHAR) NOT NULL,
    BindingJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(64 CHAR) NOT NULL,
    CompensationRequested NUMBER(3) NOT NULL,
    Generation NUMBER(10) NOT NULL,
    OwnerInputHash VARCHAR2(64 CHAR),
    AppliedVersion NUMBER(19),
    CompensatedVersion NUMBER(19),
    ErrorCode VARCHAR2(128 CHAR),
    ResultJson CLOB,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_business_cmd PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_business_cmd_node UNIQUE (InstanceId, NodeKey),
    CONSTRAINT ck_fn_workflow_business_cmd_bindingjson CHECK (((BindingJson is null) or ((BindingJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_business_cmd_resultjson CHECK (((ResultJson is null) or ((ResultJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_business_cmd_state CHECK (((Revision > 0) and (ActionVersion between 1 and 65535) and (Generation between 1 and 1000) and (StatusKey in ('requested','result_ready','applied','compensating','cancelled','compensated','declined','faulted')) and ((AppliedVersion is null) or (AppliedVersion > 0)) and ((CompensatedVersion is null) or ((AppliedVersion is not null) and (CompensatedVersion > AppliedVersion))) and ((StatusKey not in ('applied','result_ready')) or ((OwnerInputHash is not null) and (AppliedVersion is not null))) and ((StatusKey <> 'cancelled') or ((AppliedVersion is null) and (CompensatedVersion is null))) and ((StatusKey <> 'compensated') or ((OwnerInputHash is not null) and (AppliedVersion is not null) and (CompensatedVersion is not null)))))
);
CREATE TABLE fn_workflow_calendar (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    CalendarKey VARCHAR2(128 CHAR) NOT NULL,
    DisplayName VARCHAR2(200 CHAR) NOT NULL,
    DraftJson CLOB NOT NULL,
    Revision NUMBER(19) NOT NULL,
    LatestVersionNumber NUMBER(10),
    CreatedById RAW(16) NOT NULL,
    UpdatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_calendar PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_calendar_scope_key UNIQUE (TenantScopeKey, CalendarKey),
    CONSTRAINT ck_fn_workflow_calendar_draft CHECK ((DraftJson IS JSON)),
    CONSTRAINT ck_fn_workflow_calendar_scope CHECK ((((TenantId is null) and (ScopeKey = 'host') and (TenantScopeKey = 'host')) or ((TenantId is not null) and (ScopeKey = 'tenant') and (TenantScopeKey like 'tenant:%')))),
    CONSTRAINT ck_fn_workflow_calendar_state CHECK (((Revision > 0) and ((LatestVersionNumber is null) or (LatestVersionNumber > 0))))
);
CREATE TABLE fn_workflow_calendar_version (
    Id RAW(16) NOT NULL,
    CalendarId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    CanonicalJson CLOB NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    TimeZoneKey VARCHAR2(128 CHAR) NOT NULL,
    PublishedById RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_calendar_version PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_calendar_version_number UNIQUE (CalendarId, VersionNumber),
    CONSTRAINT ck_fn_workflow_calendar_version_state CHECK (((VersionNumber > 0) and (length(ContentHash) = 64) and (CanonicalJson IS JSON)))
);
CREATE TABLE fn_workflow_cc (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16),
    RecipientUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ReadAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_cc PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_cc_Instance_Recipient UNIQUE (InstanceId, RecipientUserId)
);
CREATE TABLE fn_workflow_claim (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    ClaimCycle NUMBER(10) NOT NULL,
    AllowRelease NUMBER(3) NOT NULL,
    CurrentTodoId RAW(16),
    CurrentAssigneeUserId RAW(16),
    DueAtUtc TIMESTAMP(6),
    NextReminderAtUtc TIMESTAMP(6),
    EscalateAtUtc TIMESTAMP(6),
    MaxReminderCount NUMBER(10) NOT NULL,
    ReminderIntervalMinutes NUMBER(10) NOT NULL,
    ReminderCount NUMBER(10) NOT NULL,
    EscalationRecipientUserId RAW(16),
    EscalatedAtUtc TIMESTAMP(6),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_claim PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_claim_todo UNIQUE (CurrentTodoId),
    CONSTRAINT ck_fn_workflow_claim_policy CHECK (((Revision >= 1) and (ClaimCycle between 0 and 32) and (MaxReminderCount >= 0) and (ReminderCount between 0 and MaxReminderCount) and (ReminderIntervalMinutes >= 0) and ((MaxReminderCount = 0) or (ReminderIntervalMinutes >= 1)))),
    CONSTRAINT ck_fn_workflow_claim_state CHECK ((((StatusKey = 'available') and (ClaimCycle < 32) and (CurrentTodoId is null) and (CurrentAssigneeUserId is null) and (CompletedAtUtc is null)) or ((StatusKey = 'claimed') and (CurrentTodoId is not null) and (CurrentAssigneeUserId is not null) and (ClaimCycle >= 1) and (CompletedAtUtc is null)) or ((StatusKey = 'completed') and (ClaimCycle >= 1) and (CurrentTodoId is not null) and (CurrentAssigneeUserId is not null) and (CompletedAtUtc is not null)) or ((StatusKey = 'cancelled') and (CompletedAtUtc is not null) and (((CurrentTodoId is null) and (CurrentAssigneeUserId is null)) or ((CurrentTodoId is not null) and (CurrentAssigneeUserId is not null))))))
);
CREATE TABLE fn_workflow_claim_attempt (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    PoolId RAW(16) NOT NULL,
    TodoId RAW(16) NOT NULL,
    AssigneeUserId RAW(16) NOT NULL,
    OriginalAssigneeUserId RAW(16) NOT NULL,
    ClaimedByUserId RAW(16) NOT NULL,
    AuthorizationKey VARCHAR2(128 CHAR) NOT NULL,
    ClaimCycle NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_claim_attempt PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_claim_attempt_cycle UNIQUE (PoolId, ClaimCycle),
    CONSTRAINT uq_fn_workflow_claim_attempt_todo UNIQUE (TodoId),
    CONSTRAINT ck_fn_workflow_claim_attempt_policy CHECK (((Revision >= 1) and (ClaimCycle between 1 and 32) and ((AuthorizationKey = 'workflow.claim_pools.assign') or ((AuthorizationKey = 'workflow.claim_pools.claim') and (ClaimedByUserId = OriginalAssigneeUserId))))),
    CONSTRAINT ck_fn_workflow_claim_attempt_state CHECK ((((StatusKey = 'active') and (CompletedAtUtc is null)) or ((StatusKey in ('released','completed','cancelled')) and (CompletedAtUtc is not null))))
);
CREATE TABLE fn_workflow_claim_candidate (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    PoolId RAW(16) NOT NULL,
    UserId RAW(16) NOT NULL,
    SequenceNo NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_workflow_claim_candidate PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_claim_candidate_sequence UNIQUE (PoolId, SequenceNo),
    CONSTRAINT uq_fn_workflow_claim_candidate_user UNIQUE (PoolId, UserId),
    CONSTRAINT ck_fn_workflow_claim_candidate_sequence CHECK ((SequenceNo between 1 and 20))
);
CREATE TABLE fn_workflow_collaboration_admission (
    Id RAW(16) NOT NULL,
    SourceTenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    TargetTenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DeliveryId RAW(16) NOT NULL,
    GrantId RAW(16) NOT NULL,
    BindingJson CLOB NOT NULL,
    BindingHash VARCHAR2(64 CHAR) NOT NULL,
    ProjectionJson CLOB NOT NULL,
    ProjectionHash VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    TargetInstanceId RAW(16),
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_collaboration_admission PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_collaboration_admission_json CHECK ((((BindingJson IS JSON)) and ((ProjectionJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_collaboration_admission_state CHECK (((Revision > 0) and (SourceTenantScopeKey <> TargetTenantScopeKey) and (StatusKey in ('requested','created','active','cancel_requested','cancelled','completed')) and ((StatusKey not in ('created','active')) or (TargetInstanceId is not null))))
);
CREATE TABLE fn_workflow_collaboration_call (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    ExecutionEpochId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    ContinuationNodeKey VARCHAR2(128 CHAR) NOT NULL,
    GrantId RAW(16) NOT NULL,
    DeliveryId RAW(16) NOT NULL,
    BindingJson CLOB NOT NULL,
    BindingHash VARCHAR2(64 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    ProjectionJson CLOB NOT NULL,
    ProjectionHash VARCHAR2(64 CHAR) NOT NULL,
    ReservedActivities NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_collaboration_call PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_collaboration_call_delivery UNIQUE (DeliveryId),
    CONSTRAINT ux_fn_workflow_collaboration_call_epoch_node UNIQUE (InstanceId, ExecutionEpochId, NodeKey),
    CONSTRAINT ux_fn_workflow_collaboration_call_scope UNIQUE (Id, TenantScopeKey),
    CONSTRAINT ck_fn_workflow_collaboration_call_json CHECK (((BindingJson IS JSON) and (InputJson IS JSON) and (ProjectionJson IS JSON))),
    CONSTRAINT ck_fn_workflow_collaboration_call_state CHECK (((Revision > 0) and (InputFormRevision > 0) and (ReservedActivities between 2 and 4096) and (StatusKey in ('preparing','requested','accepted','result_ready','cancelling','cancelled','denied','completed'))))
);
CREATE TABLE fn_workflow_collaboration_control (
    Id RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    SourceTenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    TargetTenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    KindKey VARCHAR2(16 CHAR) NOT NULL,
    BodyJson CLOB NOT NULL,
    BodyHash VARCHAR2(64 CHAR) NOT NULL,
    EnvelopeMessageId RAW(16),
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ReceivedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_collaboration_control PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_collaboration_control_envelope UNIQUE (EnvelopeMessageId),
    CONSTRAINT ux_fn_workflow_collaboration_control_kind UNIQUE (CallId, KindKey),
    CONSTRAINT ck_fn_workflow_collaboration_control_json CHECK (((BodyJson IS JSON))),
    CONSTRAINT ck_fn_workflow_collaboration_control_state CHECK (((Revision > 0) and (SourceTenantScopeKey <> TargetTenantScopeKey) and (KindKey in ('created','completed','cancelled')) and (StatusKey in ('published','received','applied')) and (((StatusKey = 'published') and (EnvelopeMessageId is null) and (ReceivedAtUtc is null)) or ((StatusKey in ('received','applied')) and (EnvelopeMessageId is not null) and (ReceivedAtUtc is not null)))))
);
CREATE TABLE fn_workflow_collaboration_delivery (
    Id RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    EnvelopeMessageId RAW(16) NOT NULL,
    BindingHash VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    ReceivedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_collaboration_delivery PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_collaboration_delivery_message UNIQUE (TenantScopeKey, EnvelopeMessageId),
    CONSTRAINT ck_fn_workflow_collaboration_delivery_state CHECK (((Revision > 0) and (StatusKey in ('received','dispatching','dispatched','rejected'))))
);
CREATE TABLE fn_workflow_collaboration_grant (
    Id RAW(16) NOT NULL,
    SourceTenantId RAW(16),
    TargetTenantId RAW(16),
    SourceTenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    TargetTenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    SourceDefinitionId RAW(16) NOT NULL,
    SourceFormVersionId RAW(16) NOT NULL,
    TargetDefinitionVersionId RAW(16),
    SourceActorId RAW(16) NOT NULL,
    TargetActorId RAW(16),
    OfferJson CLOB NOT NULL,
    AcceptanceJson CLOB,
    PolicyHash VARCHAR2(64 CHAR),
    TargetSummaryJson CLOB,
    TargetSummaryHash VARCHAR2(64 CHAR),
    ProposalKey VARCHAR2(128 CHAR) NOT NULL,
    ProposalHash VARCHAR2(64 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    AcceptedAtUtc TIMESTAMP(6),
    RevokedAtUtc TIMESTAMP(6),
    RevokedById RAW(16),
    RevokedByScopeKey VARCHAR2(64 CHAR),
    RevocationReason VARCHAR2(512 CHAR),
    CONSTRAINT PK_fn_workflow_collaboration_grant PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_collaboration_grant_proposal UNIQUE (SourceTenantScopeKey, SourceActorId, ProposalKey),
    CONSTRAINT ux_fn_workflow_collaboration_grant_source_id UNIQUE (Id, SourceTenantScopeKey),
    CONSTRAINT ck_fn_workflow_collaboration_grant_expiry CHECK (((ExpiresAtUtc > CreatedAtUtc) and ((AcceptedAtUtc is null) or ((AcceptedAtUtc >= CreatedAtUtc) and (AcceptedAtUtc < ExpiresAtUtc))))),
    CONSTRAINT ck_fn_workflow_collaboration_grant_scope CHECK (((SourceTenantScopeKey <> TargetTenantScopeKey) and ((SourceTenantId is null) or (TargetTenantId is null) or (SourceTenantId <> TargetTenantId)) and (((SourceTenantId is null) and (SourceTenantScopeKey = 'host')) or ((SourceTenantId is not null) and (SourceTenantScopeKey like 'tenant:%'))) and (((TargetTenantId is null) and (TargetTenantScopeKey = 'host')) or ((TargetTenantId is not null) and (TargetTenantScopeKey like 'tenant:%'))))),
    CONSTRAINT ck_fn_workflow_collaboration_grant_state CHECK ((((StatusKey = 'proposed') and (Revision = 1) and (TargetActorId is null) and (TargetDefinitionVersionId is null) and (AcceptanceJson is null) and (PolicyHash is null) and (TargetSummaryJson is null) and (TargetSummaryHash is null) and (AcceptedAtUtc is null) and (RevokedAtUtc is null) and (RevokedById is null) and (RevokedByScopeKey is null) and (RevocationReason is null)) or ((StatusKey = 'active') and (Revision = 2) and (TargetActorId is not null) and (TargetDefinitionVersionId is not null) and (AcceptanceJson is not null) and (PolicyHash is not null) and (TargetSummaryJson is not null) and (TargetSummaryHash is not null) and (AcceptedAtUtc is not null) and (RevokedAtUtc is null) and (RevokedById is null) and (RevokedByScopeKey is null) and (RevocationReason is null)) or ((StatusKey = 'revoked') and (RevokedAtUtc is not null) and (RevokedById is not null) and (RevokedByScopeKey in (SourceTenantScopeKey,TargetTenantScopeKey)) and (RevocationReason is not null) and (((Revision = 2) and (TargetActorId is null) and (TargetDefinitionVersionId is null) and (AcceptanceJson is null) and (PolicyHash is null) and (TargetSummaryJson is null) and (TargetSummaryHash is null) and (AcceptedAtUtc is null)) or ((Revision = 3) and (TargetActorId is not null) and (TargetDefinitionVersionId is not null) and (AcceptanceJson is not null) and (PolicyHash is not null) and (TargetSummaryJson is not null) and (TargetSummaryHash is not null) and (AcceptedAtUtc is not null))))))
);
CREATE TABLE fn_workflow_collaboration_grant_action (
    Id RAW(16) NOT NULL,
    GrantId RAW(16) NOT NULL,
    ActorTenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    OperationKey VARCHAR2(24 CHAR) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ResponseJson CLOB NOT NULL,
    ResultRevision NUMBER(19) NOT NULL,
    ResultStatusKey VARCHAR2(24 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_collaboration_grant_action PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_collaboration_grant_action_key UNIQUE (GrantId, ActorTenantScopeKey, ActorUserId, IdempotencyKey),
    CONSTRAINT ck_fn_workflow_collaboration_grant_action_state CHECK (((OperationKey in ('propose','accept','revoke')) and (ResultRevision > 0) and (ResultStatusKey in ('proposed','active','revoked'))))
);
CREATE TABLE fn_workflow_collaboration_origin (
    Id RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    RootInstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    Depth NUMBER(10) NOT NULL,
    CONSTRAINT PK_fn_workflow_collaboration_origin PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_collaboration_origin_depth CHECK ((Depth between 1 and 8))
);
CREATE TABLE fn_workflow_connector_attempt (
    Id RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    LeaseGeneration NUMBER(19) NOT NULL,
    LeaseOwnerKey VARCHAR2(64 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    OutcomeKey VARCHAR2(24 CHAR),
    ResponseJson CLOB,
    ResponseHash VARCHAR2(64 CHAR),
    HttpStatusCode NUMBER(10),
    ErrorKey VARCHAR2(128 CHAR),
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_connector_attempt PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_connector_attempt_lease UNIQUE (CallId, LeaseGeneration),
    CONSTRAINT ck_fn_workflow_connector_attempt_state CHECK (((LeaseGeneration > 0) and (((StatusKey = 'inflight') and (OutcomeKey is null) and (CompletedAtUtc is null)) or ((StatusKey = 'received') and (OutcomeKey in ('succeeded','rejected','failed','retryable','outcome_unknown')) and (CompletedAtUtc is not null)))))
);
CREATE TABLE fn_workflow_connector_call (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    ContinuationNodeKey VARCHAR2(128 CHAR) NOT NULL,
    ConnectorKey VARCHAR2(64 CHAR) NOT NULL,
    ConnectorVersion NUMBER(10) NOT NULL,
    ConnectorHash VARCHAR2(64 CHAR) NOT NULL,
    ModeKey VARCHAR2(16 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    RequestJson CLOB NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(128 CHAR),
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    CurrentAttemptId RAW(16),
    SelectedAttemptId RAW(16),
    LeaseGeneration NUMBER(19) NOT NULL,
    LeaseOwnerKey VARCHAR2(64 CHAR),
    LeaseExpiresAtUtc TIMESTAMP(6),
    AttemptCount NUMBER(10) NOT NULL,
    ApplyAttemptCount NUMBER(10) NOT NULL,
    LastErrorKey VARCHAR2(128 CHAR),
    DueAtUtc TIMESTAMP(6) NOT NULL,
    CancelRequestedAtUtc TIMESTAMP(6),
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    AppliedFormRevision NUMBER(19),
    CONSTRAINT PK_fn_workflow_connector_call PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_connector_call_lease CHECK ((((StatusKey in ('dispatched','applying')) and (LeaseOwnerKey is not null) and (LeaseExpiresAtUtc is not null)) or ((StatusKey not in ('dispatched','applying')) and (LeaseOwnerKey is null) and (LeaseExpiresAtUtc is null)))),
    CONSTRAINT ck_fn_workflow_connector_call_state CHECK (((StatusKey in ('pending','dispatched','retryable','result_ready','applying','applied','outcome_unknown','failed','rejected','cancelled')) and (ModeKey in ('sync','async')) and (ConnectorVersion > 0) and (InputFormRevision > 0) and (LeaseGeneration >= 0) and (AttemptCount between 0 and 5) and (Revision > 0)))
);
CREATE TABLE fn_workflow_connector_resolution (
    Id RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    ActionKey VARCHAR2(32 CHAR) NOT NULL,
    AttemptId RAW(16),
    EvidenceReference VARCHAR2(256 CHAR),
    Reason VARCHAR2(512 CHAR) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ResponseJson CLOB NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_connector_resolution PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_connector_resolution_request UNIQUE (TenantScopeKey, CallId, ActorUserId, IdempotencyKey)
);
CREATE TABLE fn_workflow_countersign_chain (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16) NOT NULL,
    OriginTodoId RAW(16) NOT NULL,
    DirectionKey VARCHAR2(16 CHAR) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    CreatedByUserId RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ActiveOriginKey RAW(16) GENERATED ALWAYS AS ((case when (StatusKey = 'active') then OriginTodoId else NULL end)) VIRTUAL,
    CONSTRAINT PK_fn_workflow_countersign_chain PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_countersign_chain_ActiveOrigin UNIQUE (ActiveOriginKey),
    CONSTRAINT CK_fn_workflow_countersign_chain_Direction CHECK ((DirectionKey in ('before','after'))),
    CONSTRAINT CK_fn_workflow_countersign_chain_Status CHECK ((StatusKey in ('active','completed','cancelled')))
);
CREATE TABLE fn_workflow_countersign_item (
    Id RAW(16) NOT NULL,
    ChainId RAW(16) NOT NULL,
    SequenceNo NUMBER(10) NOT NULL,
    AssigneeUserId RAW(16) NOT NULL,
    TodoId RAW(16),
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    CONSTRAINT PK_fn_workflow_countersign_item PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_workflow_countersign_item_Chain_Sequence UNIQUE (ChainId, SequenceNo),
    CONSTRAINT UX_fn_workflow_countersign_item_Todo UNIQUE (TodoId),
    CONSTRAINT CK_fn_workflow_countersign_item_Sequence CHECK ((SequenceNo > 0)),
    CONSTRAINT CK_fn_workflow_countersign_item_Status CHECK ((StatusKey in ('pending','active','completed','cancelled')))
);
CREATE TABLE fn_workflow_definition (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DefinitionKey VARCHAR2(128 CHAR) NOT NULL,
    DraftId RAW(16),
    LatestPublishedVersionId RAW(16),
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    BusinessTitleTemplate VARCHAR2(256 CHAR),
    StatusKey VARCHAR2(16 CHAR) DEFAULT 'active' NOT NULL,
    CONSTRAINT PK_fn_workflow_definition PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_definition_Scope_DefinitionKey UNIQUE (TenantScopeKey, DefinitionKey),
    CONSTRAINT CK_fn_workflow_definition_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_workflow_definition_StatusKey CHECK ((StatusKey in ('active','disabled','archived'))),
    CONSTRAINT CK_fn_workflow_definition_Version CHECK ((Version > 0))
);
CREATE TABLE fn_workflow_definition_draft (
    Id RAW(16) NOT NULL,
    DefinitionId RAW(16) NOT NULL,
    DraftJson CLOB NOT NULL,
    DraftRevision NUMBER(19) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    UpdatedById RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_definition_draft PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_definition_draft_DefinitionId UNIQUE (DefinitionId),
    CONSTRAINT CK_fn_workflow_definition_draft_Revision CHECK ((DraftRevision > 0))
);
CREATE TABLE fn_workflow_definition_version (
    Id RAW(16) NOT NULL,
    DefinitionId RAW(16) NOT NULL,
    FormVersionId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    CanonicalJson CLOB NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    PublishedById RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    BusinessTitleTemplate VARCHAR2(256 CHAR),
    PublicationTitleHash RAW(32) GENERATED ALWAYS AS (STANDARD_HASH(BusinessTitleTemplate,'SHA256')) VIRTUAL,
    CONSTRAINT PK_fn_workflow_definition_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_definition_version_Definition_Number UNIQUE (DefinitionId, VersionNumber),
    CONSTRAINT UX_fn_workflow_definition_version_Publication UNIQUE (DefinitionId, ContentHash, FormVersionId, PublicationTitleHash),
    CONSTRAINT CK_fn_workflow_definition_version_Number CHECK ((VersionNumber > 0)),
    CONSTRAINT CK_fn_workflow_definition_version_Schema CHECK ((SchemaVersion > 0))
);
CREATE TABLE fn_workflow_delay (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    ContinuationNodeKey VARCHAR2(128 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(128 CHAR),
    ModeKey VARCHAR2(16 CHAR) NOT NULL,
    TimeZoneKey VARCHAR2(128 CHAR) NOT NULL,
    DueAtUtc TIMESTAMP(6) NOT NULL,
    RemainingMilliseconds NUMBER(19),
    PausedAtUtc TIMESTAMP(6),
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CalendarVersionId RAW(16),
    CalendarHash VARCHAR2(64 CHAR),
    CalendarJson CLOB,
    CONSTRAINT PK_fn_workflow_delay PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_delay_calendar CHECK ((((ModeKey = 'working') and (CalendarVersionId is not null) and (CalendarHash is not null) and (length(CalendarHash) = 64) and (CalendarJson is not null) and (CalendarJson IS JSON)) or ((ModeKey in ('relative','absolute')) and (CalendarVersionId is null) and (CalendarHash is null) and (CalendarJson is null)))),
    CONSTRAINT ck_fn_workflow_delay_pause CHECK ((((PausedAtUtc is null) and (RemainingMilliseconds is null)) or ((ModeKey in ('relative','working')) and (PausedAtUtc is not null) and (RemainingMilliseconds between 0 and 31622400000)))),
    CONSTRAINT ck_fn_workflow_delay_state CHECK (((StatusKey in ('waiting','fired','cancelled')) and (ModeKey in ('relative','absolute','working')) and (Revision > 0) and (InputFormRevision > 0)))
);
CREATE TABLE fn_workflow_domain_audit (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    InstanceId RAW(16),
    OperationKey VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16),
    ResourceTypeKey VARCHAR2(64 CHAR) NOT NULL,
    ResourceId RAW(16) NOT NULL,
    OutcomeKey VARCHAR2(32 CHAR) NOT NULL,
    DetailJson CLOB,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_workflow_domain_audit PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_domain_audit_actor CHECK (((ActorUserId is not null) or ((OperationKey in ('assignee.handle','activity.execute')) and (ResourceTypeKey = 'step')) or ((OperationKey = 'instance.cancel') and (ResourceTypeKey = 'instance') and (json_value(DetailJson,'$.sourceKey') is not null) and (json_value(DetailJson,'$.sourceKey') = 'parent_subprocess') and (json_value(DetailJson,'$.parentInstanceId') is not null) and (json_value(DetailJson,'$.parentStepId') is not null) and (upper(json_value(DetailJson,'$.parentInstanceId.type()')) = 'STRING') and (upper(json_value(DetailJson,'$.parentStepId.type()')) = 'STRING')) or ((OperationKey in ('instance.start','instance.cancel')) and (ResourceTypeKey = 'instance') and (json_value(DetailJson,'$.sourceKey') is not null) and (((OperationKey = 'instance.start') and (json_value(DetailJson,'$.sourceKey') = 'collaboration_relay')) or ((OperationKey = 'instance.cancel') and (json_value(DetailJson,'$.sourceKey') = 'collaboration_cancel'))) and (json_value(DetailJson,'$.callId') is not null) and (json_value(DetailJson,'$.starterUserId') is not null) and (upper(json_value(DetailJson,'$.callId.type()')) = 'STRING') and (upper(json_value(DetailJson,'$.starterUserId.type()')) = 'STRING') and regexp_like(json_value(DetailJson,'$.callId'),'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$') and regexp_like(json_value(DetailJson,'$.starterUserId'),'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$')) or ((ResourceTypeKey = 'recovery_task') and (InstanceId is not null) and (OperationKey in ('recovery.expired_lease','recovery.stuck_instance','recovery.incomplete_step')) and ((DetailJson IS JSON)) and (json_value(DetailJson,'$.sourceKey') is not null) and (json_value(DetailJson,'$.sourceKey') = 'recovery_worker') and (json_value(DetailJson,'$.taskId') is not null) and (upper(json_value(DetailJson,'$.taskId.type()')) = 'STRING') and (hextoraw(replace(json_value(DetailJson,'$.taskId'),'-','')) is not null) and (hextoraw(replace(json_value(DetailJson,'$.taskId'),'-','')) = ResourceId) and (json_value(DetailJson,'$.instanceId') is not null) and (upper(json_value(DetailJson,'$.instanceId.type()')) = 'STRING') and (hextoraw(replace(json_value(DetailJson,'$.instanceId'),'-','')) is not null) and (hextoraw(replace(json_value(DetailJson,'$.instanceId'),'-','')) = InstanceId) and (json_value(DetailJson,'$.kindKey') is not null) and (OperationKey = ('recovery.' || json_value(DetailJson,'$.kindKey'))) and (json_value(DetailJson,'$.leaseGeneration') is not null) and (length(json_value(DetailJson,'$.leaseGeneration')) <= 10) and regexp_like(json_value(DetailJson,'$.leaseGeneration'),'^[0-9]+$') and (cast(json_value(DetailJson,'$.leaseGeneration') as number) between 1 and 2147483647) and (json_value(DetailJson,'$.attempt') is not null) and (length(json_value(DetailJson,'$.attempt')) <= 10) and regexp_like(json_value(DetailJson,'$.attempt'),'^[0-9]+$') and (cast(json_value(DetailJson,'$.attempt') as number) between 1 and 2147483647)) or ((OperationKey = 'vote.deadline') and (ResourceTypeKey = 'step') and (InstanceId is not null) and ((DetailJson IS JSON)) and (json_value(DetailJson,'$.sourceKey') is not null) and (upper(json_value(DetailJson,'$.sourceKey.type()')) = 'STRING') and (json_value(DetailJson,'$.sourceKey') = 'server-deadline')))),
    CONSTRAINT CK_fn_workflow_domain_audit_ScopeKey CHECK ((ScopeKey in ('host','tenant')))
);
CREATE TABLE fn_workflow_exec_budget (
    InstanceId RAW(16) NOT NULL,
    Granted NUMBER(10) NOT NULL,
    Reserved NUMBER(10) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_workflow_exec_budget PRIMARY KEY (InstanceId),
    CONSTRAINT ck_fn_workflow_exec_budget_state CHECK (((Granted between 2 and 4096) and (Reserved between 0 and Granted) and (Revision > 0)))
);
CREATE TABLE fn_workflow_execution_epoch (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ParentEpochId RAW(16),
    CauseStepId RAW(16),
    RegionKey VARCHAR2(64 CHAR) NOT NULL,
    IterationNumber NUMBER(10) NOT NULL,
    Depth NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ClosedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_execution_epoch PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_execution_epoch_cause UNIQUE (CauseStepId),
    CONSTRAINT ux_fn_workflow_execution_epoch_instance UNIQUE (Id, InstanceId),
    CONSTRAINT ux_fn_workflow_execution_epoch_iteration UNIQUE (ParentEpochId, RegionKey, IterationNumber),
    CONSTRAINT ck_fn_workflow_execution_epoch_state CHECK (((Revision > 0) and (((StatusKey = 'active') and (ClosedAtUtc is null)) or ((StatusKey = 'closed') and (ClosedAtUtc is not null))) and (((Id = InstanceId) and (ParentEpochId is null) and (CauseStepId is null) and (RegionKey = 'root') and (IterationNumber = 0) and (Depth = 0)) or ((Id <> InstanceId) and (ParentEpochId is not null) and (CauseStepId is not null) and (IterationNumber between 1 and 32) and (Depth between 1 and 8)))))
);
CREATE TABLE fn_workflow_execution_log (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16),
    TransitionKey VARCHAR2(64 CHAR) NOT NULL,
    FromStatusKey VARCHAR2(24 CHAR),
    ToStatusKey VARCHAR2(24 CHAR) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR),
    Summary VARCHAR2(1024 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CorrelationJson VARCHAR2(2048 CHAR),
    CONSTRAINT PK_fn_workflow_execution_log PRIMARY KEY (Id)
);
CREATE TABLE fn_workflow_file_read_reference (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    CapabilityId RAW(16) NOT NULL,
    DirectionKey VARCHAR2(8 CHAR) NOT NULL,
    CapabilityFieldKey VARCHAR2(64 CHAR) NOT NULL,
    OriginalFileName VARCHAR2(255 CHAR) NOT NULL,
    ContentType VARCHAR2(128 CHAR) NOT NULL,
    SizeBytes NUMBER(19) NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    ExpiresAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_file_read_reference PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_file_read_reference_state CHECK (((SizeBytes > 0) and (DirectionKey in ('input','result'))))
);
CREATE TABLE fn_workflow_fork_context (
    ParallelJoinId RAW(16) NOT NULL,
    ParentParallelJoinId RAW(16),
    ParentBranchKey VARCHAR2(128 CHAR),
    CONSTRAINT PK_fn_workflow_fork_context PRIMARY KEY (ParallelJoinId)
);
CREATE TABLE fn_workflow_form_definition (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    FormKey VARCHAR2(128 CHAR) NOT NULL,
    DraftSchemaJson CLOB NOT NULL,
    DraftRevision NUMBER(19) NOT NULL,
    LatestPublishedVersionId RAW(16),
    CreatedById RAW(16) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6),
    StatusKey VARCHAR2(16 CHAR) DEFAULT 'active' NOT NULL,
    Version NUMBER(19) DEFAULT '1' NOT NULL,
    CONSTRAINT PK_fn_workflow_form_definition PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_form_definition_Scope_FormKey UNIQUE (TenantScopeKey, FormKey),
    CONSTRAINT CK_fn_workflow_form_definition_Revision CHECK ((DraftRevision > 0)),
    CONSTRAINT CK_fn_workflow_form_definition_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_workflow_form_definition_StatusKey CHECK ((StatusKey in ('active','disabled','archived'))),
    CONSTRAINT CK_fn_workflow_form_definition_Version CHECK ((Version > 0))
);
CREATE TABLE fn_workflow_form_design_asset (
    FormId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    SourceCommit VARCHAR2(40 CHAR) NOT NULL,
    FormatVersion NUMBER(10) NOT NULL,
    DesignerJson CLOB NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    CONSTRAINT PK_fn_workflow_form_design_asset PRIMARY KEY (FormId)
);
CREATE TABLE fn_workflow_form_design_snapshot (
    FormVersionId RAW(16) NOT NULL,
    SourceCommit VARCHAR2(40 CHAR) NOT NULL,
    FormatVersion NUMBER(10) NOT NULL,
    DesignerJson CLOB NOT NULL,
    DesignHash VARCHAR2(64 CHAR) NOT NULL,
    RuntimeVersion VARCHAR2(64 CHAR) NOT NULL,
    BindingJson CLOB NOT NULL,
    CONSTRAINT PK_fn_workflow_form_design_snapshot PRIMARY KEY (FormVersionId)
);
CREATE TABLE fn_workflow_form_submission (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    FormVersionId RAW(16) NOT NULL,
    SubmissionJson CLOB NOT NULL,
    DataClassificationSummary VARCHAR2(512 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    UpdatedById RAW(16) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_form_submission PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_form_submission_Instance UNIQUE (InstanceId),
    CONSTRAINT CK_fn_workflow_form_submission_Revision CHECK ((Revision > 0))
);
CREATE TABLE fn_workflow_form_submission_attachment (
    Id RAW(16) NOT NULL,
    SubmissionId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    FieldKey VARCHAR2(64 CHAR) NOT NULL,
    FileId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(128 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ClaimReferenceId RAW(16) NOT NULL,
    OwnerResourceId RAW(16),
    CONSTRAINT PK_fn_workflow_form_submission_attachment PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_form_submission_attachment_SubmissionFieldFile UNIQUE (SubmissionId, FieldKey, FileId)
);
CREATE TABLE fn_workflow_form_version (
    Id RAW(16) NOT NULL,
    FormDefinitionId RAW(16) NOT NULL,
    VersionNumber NUMBER(10) NOT NULL,
    SchemaVersion NUMBER(10) NOT NULL,
    AdapterVersion NUMBER(10) NOT NULL,
    ComponentCatalogVersion NUMBER(10) NOT NULL,
    FormSchemaJson CLOB NOT NULL,
    WebRenderSchemaJson CLOB NOT NULL,
    ContentHash VARCHAR2(64 CHAR) NOT NULL,
    PublishedById RAW(16) NOT NULL,
    PublishedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_form_version PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_form_version_Definition_Hash UNIQUE (FormDefinitionId, ContentHash),
    CONSTRAINT UX_fn_workflow_form_version_Definition_Number UNIQUE (FormDefinitionId, VersionNumber),
    CONSTRAINT CK_fn_workflow_form_version_Number CHECK ((VersionNumber > 0))
);
CREATE TABLE fn_workflow_instance (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DefinitionVersionId RAW(16) NOT NULL,
    FormVersionId RAW(16),
    BusinessType VARCHAR2(64 CHAR) NOT NULL,
    BusinessId VARCHAR2(128 CHAR) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    StartedById RAW(16) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CancelledById RAW(16),
    CancelledAtUtc TIMESTAMP(6),
    CancellationReason VARCHAR2(512 CHAR),
    LeaseOwnerKey VARCHAR2(128 CHAR),
    LeaseExpiresAtUtc TIMESTAMP(6),
    ActiveBusinessKey VARCHAR2(258 CHAR) GENERATED ALWAYS AS ((case when (StatusKey in ('active','suspended')) then (TenantScopeKey || '|' || BusinessType || '|' || BusinessId) else NULL end)) VIRTUAL,
    BusinessTitle VARCHAR2(256 CHAR),
    CONSTRAINT PK_fn_workflow_instance PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_instance_ActiveBusinessKey UNIQUE (ActiveBusinessKey),
    CONSTRAINT ux_fn_workflow_instance_version UNIQUE (Id, DefinitionVersionId),
    CONSTRAINT CK_fn_workflow_instance_Revision CHECK ((Revision > 0)),
    CONSTRAINT CK_fn_workflow_instance_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_workflow_instance_Status CHECK ((StatusKey in ('active','completed','rejected','cancelled','suspended')))
);
CREATE TABLE fn_workflow_manual_reminder (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16) NOT NULL,
    RequestedByUserId RAW(16) NOT NULL,
    InstanceRevision NUMBER(19) NOT NULL,
    StepRevision NUMBER(19) NOT NULL,
    ManualSequence NUMBER(10) NOT NULL,
    RecipientCount NUMBER(10) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_manual_reminder PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_manual_reminder_request UNIQUE (InstanceId, IdempotencyKey),
    CONSTRAINT uq_fn_workflow_manual_reminder_sequence UNIQUE (StepId, ManualSequence),
    CONSTRAINT ck_fn_workflow_manual_reminder_bounds CHECK (((InstanceRevision >= 1) and (StepRevision >= 1) and (ManualSequence between 1 and 20) and (RecipientCount between 1 and 20))),
    CONSTRAINT ck_fn_workflow_manual_reminder_request CHECK (((length(trim(IdempotencyKey)) between 1 and 128) and (length(RequestHash) = 64)))
);
CREATE TABLE fn_workflow_parallel_branch_arrival (
    Id RAW(16) NOT NULL,
    ParallelJoinId RAW(16) NOT NULL,
    BranchKey VARCHAR2(64 CHAR) NOT NULL,
    ArrivedAtUtc TIMESTAMP(6) NOT NULL,
    SourceStepId RAW(16),
    InstanceId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_workflow_parallel_branch_arrival PRIMARY KEY (Id),
    CONSTRAINT UQ_fn_workflow_parallel_branch_arrival_Join_Branch UNIQUE (ParallelJoinId, BranchKey)
);
CREATE TABLE fn_workflow_parallel_join (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    ForkNodeKey VARCHAR2(128 CHAR) NOT NULL,
    JoinNodeKey VARCHAR2(128 CHAR) NOT NULL,
    GatewayTypeKey VARCHAR2(16 CHAR) DEFAULT 'parallel' NOT NULL,
    RequiredBranchCount NUMBER(10) NOT NULL,
    ArrivedBranchCount NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    ExecutionEpochId RAW(16) NOT NULL,
    ForkStepId RAW(16),
    CONSTRAINT PK_fn_workflow_parallel_join PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_parallel_join_instance UNIQUE (Id, InstanceId),
    CONSTRAINT CK_fn_workflow_parallel_join_ArrivedBranchCount CHECK (((ArrivedBranchCount >= 0) and (ArrivedBranchCount <= RequiredBranchCount))),
    CONSTRAINT CK_fn_workflow_parallel_join_GatewayTypeKey CHECK ((GatewayTypeKey in ('parallel','inclusive'))),
    CONSTRAINT CK_fn_workflow_parallel_join_RequiredBranchCount CHECK (((RequiredBranchCount >= 1) and (RequiredBranchCount <= 8))),
    CONSTRAINT CK_fn_workflow_parallel_join_Revision CHECK ((Revision > 0)),
    CONSTRAINT CK_fn_workflow_parallel_join_Status CHECK ((StatusKey in ('waiting','completed','cancelled')))
);
CREATE TABLE fn_workflow_recovery_task (
    Id RAW(16) NOT NULL,
    TenantId RAW(16),
    ScopeKey VARCHAR2(16 CHAR) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16),
    KindKey VARCHAR2(32 CHAR) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    AttemptCount NUMBER(10) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    LeaseOwnerKey VARCHAR2(128 CHAR),
    LeaseExpiresAtUtc TIMESTAMP(6),
    LeaseGeneration NUMBER(10) NOT NULL,
    NextAttemptAtUtc TIMESTAMP(6),
    LastError VARCHAR2(512 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    OpenOccupancyKey VARCHAR2(200 CHAR) GENERATED ALWAYS AS ((case when (StatusKey in ('pending','failed','dead_lettered')) then (TenantScopeKey || '|' || RAWTOHEX(InstanceId) || '|' || KindKey || '|' || coalesce(RAWTOHEX(StepId),'NONE')) else NULL end)) VIRTUAL,
    CONSTRAINT PK_fn_workflow_recovery_task PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_recovery_task_OpenOccupancy UNIQUE (OpenOccupancyKey),
    CONSTRAINT CK_fn_workflow_recovery_task_Attempt CHECK ((AttemptCount >= 0)),
    CONSTRAINT CK_fn_workflow_recovery_task_Generation CHECK ((LeaseGeneration >= 0)),
    CONSTRAINT CK_fn_workflow_recovery_task_Kind CHECK ((KindKey in ('expired_lease','stuck_instance','incomplete_step'))),
    CONSTRAINT CK_fn_workflow_recovery_task_Revision CHECK ((Revision > 0)),
    CONSTRAINT CK_fn_workflow_recovery_task_ScopeKey CHECK ((ScopeKey in ('host','tenant'))),
    CONSTRAINT CK_fn_workflow_recovery_task_Status CHECK ((StatusKey in ('pending','succeeded','failed','dead_lettered','cancelled')))
);
CREATE TABLE fn_workflow_region_frame (
    ExecutionEpochId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DefinitionVersionId RAW(16) NOT NULL,
    EntryNodeKey VARCHAR2(128 CHAR) NOT NULL,
    ExitNodeKey VARCHAR2(128 CHAR) NOT NULL,
    ParentForkActivationId RAW(16),
    ParentBranchKey VARCHAR2(128 CHAR),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_region_frame PRIMARY KEY (ExecutionEpochId),
    CONSTRAINT ck_fn_workflow_region_frame_state CHECK (((length(EntryNodeKey) > 0) and (length(ExitNodeKey) > 0) and (EntryNodeKey <> ExitNodeKey) and (((ParentForkActivationId is null) and (ParentBranchKey is null)) or ((ParentForkActivationId is not null) and (ParentBranchKey is not null) and (length(ParentBranchKey) > 0)))))
);
CREATE TABLE fn_workflow_return_round (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DefinitionVersionId RAW(16) NOT NULL,
    ParentEpochId RAW(16) NOT NULL,
    EntrySourceEpochId RAW(16) NOT NULL,
    SourceStepId RAW(16) NOT NULL,
    TargetStepId RAW(16) NOT NULL,
    EntryNodeKey VARCHAR2(128 CHAR) NOT NULL,
    ExitNodeKey VARCHAR2(128 CHAR) NOT NULL,
    NextNodeKey VARCHAR2(128 CHAR) NOT NULL,
    RegionNodesJson CLOB NOT NULL,
    RegionHash VARCHAR2(64 CHAR) NOT NULL,
    TargetSnapshotHash VARCHAR2(64 CHAR) NOT NULL,
    SourceParallelJoinId RAW(16),
    SourceParallelBranchKey VARCHAR2(128 CHAR),
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(128 CHAR),
    EntryWorkId RAW(16) NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    ExitWorkId RAW(16),
    ExitSourceEpochId RAW(16),
    ExitStepId RAW(16),
    ExitInputHash VARCHAR2(64 CHAR),
    ExitInputFormRevision NUMBER(19),
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    ExitedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_return_round PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_return_round_entry_work UNIQUE (EntryWorkId),
    CONSTRAINT ux_fn_workflow_return_round_exit_work UNIQUE (ExitWorkId),
    CONSTRAINT ux_fn_workflow_return_round_instance UNIQUE (Id, InstanceId),
    CONSTRAINT ck_fn_workflow_return_round_state CHECK (((((SourceParallelJoinId is null) and (SourceParallelBranchKey is null)) or ((SourceParallelJoinId is not null) and (SourceParallelBranchKey is not null))) and (Revision in (1,2)) and (InputFormRevision > 0) and (EntryNodeKey <> ExitNodeKey) and (((ParallelJoinId is null) and (ParallelBranchKey is null)) or ((ParallelJoinId is not null) and (ParallelBranchKey is not null))) and (((Revision = 1) and (ExitWorkId is null) and (ExitStepId is null) and (ExitSourceEpochId is null) and (ExitInputHash is null) and (ExitInputFormRevision is null) and (ExitedAtUtc is null)) or ((Revision = 2) and (ExitWorkId is not null) and (ExitStepId is not null) and (ExitSourceEpochId is not null) and (ExitInputHash is not null) and (ExitInputFormRevision > 0) and (ExitedAtUtc is not null) and (ExitWorkId <> EntryWorkId)))))
);
CREATE TABLE fn_workflow_route_decision (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ExecutionEpochId RAW(16) NOT NULL,
    DefinitionVersionId RAW(16) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    PolicyHash VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    SelectedTargetKey VARCHAR2(64 CHAR),
    NextNodeKey VARCHAR2(128 CHAR),
    TargetEpochId RAW(16),
    NextWorkId RAW(16),
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(128 CHAR),
    TargetParallelJoinId RAW(16),
    TargetParallelBranchKey VARCHAR2(128 CHAR),
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    AppliedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_route_decision PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_route_decision_instance UNIQUE (Id, InstanceId),
    CONSTRAINT ux_fn_workflow_route_decision_work UNIQUE (NextWorkId),
    CONSTRAINT ck_fn_workflow_route_decision_state CHECK (((Revision > 0) and (InputFormRevision > 0) and (StatusKey in ('decision_unknown','ready','applied','cancelled')) and (((ParallelJoinId is null) and (ParallelBranchKey is null)) or ((ParallelJoinId is not null) and (ParallelBranchKey is not null))) and (((TargetParallelJoinId is null) and (TargetParallelBranchKey is null)) or ((TargetParallelJoinId is not null) and (TargetParallelBranchKey is not null))) and ((StatusKey <> 'decision_unknown') or ((SelectedTargetKey is null) and (NextNodeKey is null) and (TargetEpochId is null) and (NextWorkId is null) and (AppliedAtUtc is null))) and ((StatusKey not in ('ready','applied')) or ((NextNodeKey is not null) and (NextWorkId is not null))) and ((StatusKey <> 'applied') or ((TargetEpochId is not null) and (AppliedAtUtc is not null)))))
);
CREATE TABLE fn_workflow_route_resolution (
    Id RAW(16) NOT NULL,
    RouteId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    Reason VARCHAR2(512 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_route_resolution PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_route_resolution_receipt UNIQUE (RouteId, ActorUserId, IdempotencyKey)
);
CREATE TABLE fn_workflow_sla (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ActionKey VARCHAR2(24 CHAR) NOT NULL,
    PauseModeKey VARCHAR2(16 CHAR) NOT NULL,
    DueAtUtc TIMESTAMP(6) NOT NULL,
    RemainingMilliseconds NUMBER(19),
    PausedAtUtc TIMESTAMP(6),
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_sla PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_sla_pause CHECK ((((PausedAtUtc is null) and (RemainingMilliseconds is null)) or ((PauseModeKey = 'freeze') and (PausedAtUtc is not null) and (RemainingMilliseconds is not null) and (RemainingMilliseconds >= 0) and (RemainingMilliseconds <= 31536000000)))),
    CONSTRAINT ck_fn_workflow_sla_state CHECK (((StatusKey in ('waiting','fired','cancelled')) and (Revision > 0) and (ActionKey in ('suspend','auto_reject','auto_pass')) and (PauseModeKey in ('elapsed','freeze')) and (((StatusKey = 'waiting') and (CompletedAtUtc is null)) or ((StatusKey <> 'waiting') and (CompletedAtUtc is not null)))))
);
CREATE TABLE fn_workflow_start_receipt (
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    IdempotencyKey VARCHAR2(128 CHAR) NOT NULL,
    RequestHash VARCHAR2(64 CHAR) NOT NULL,
    ResponseJson CLOB NOT NULL,
    CONSTRAINT PK_fn_workflow_start_receipt PRIMARY KEY (InstanceId),
    CONSTRAINT uq_fn_workflow_start_receipt_request UNIQUE (TenantScopeKey, ActorUserId, IdempotencyKey)
);
CREATE TABLE fn_workflow_starter_selection (
    Id RAW(16) NOT NULL,
    SelectionsJson CLOB NOT NULL,
    SelectionsHash VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_starter_selection PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_starter_selection_hash CHECK ((length(SelectionsHash) = 64)),
    CONSTRAINT ck_fn_workflow_starter_selection_json CHECK (((SelectionsJson IS JSON) and (upper(json_value(SelectionsJson,'$.type()')) = 'OBJECT') and (length(SelectionsJson) <= 65536)))
);
CREATE TABLE fn_workflow_step (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    NodeTypeKey VARCHAR2(64 CHAR) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    AssignedUserId RAW(16),
    DueAtUtc TIMESTAMP(6),
    AttemptCount NUMBER(10) DEFAULT '0' NOT NULL,
    Revision NUMBER(19) NOT NULL,
    StartedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    ExecutionSequence NUMBER(19),
    ApprovalModeKey VARCHAR2(16 CHAR),
    RequiredApprovalCount NUMBER(10),
    ApprovalSlotCount NUMBER(10),
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(64 CHAR),
    AssigneeSnapshotJson CLOB,
    AssigneeSnapshotHash VARCHAR2(64 CHAR),
    ApprovalGroupCount NUMBER(10),
    ExecutionEpochId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_workflow_step PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_step_epoch UNIQUE (Id, ExecutionEpochId),
    CONSTRAINT ux_fn_workflow_step_instance UNIQUE (Id, InstanceId),
    CONSTRAINT ck_fn_workflow_step_approval_groups_306 CHECK ((((ApprovalGroupCount is null) and ((ApprovalModeKey is null) or (ApprovalModeKey <> 'group'))) or ((ApprovalGroupCount is not null) and (ApprovalModeKey is not null) and (ApprovalModeKey = 'group') and (ApprovalGroupCount between 2 and 8) and (RequiredApprovalCount is not null) and (RequiredApprovalCount between 1 and ApprovalGroupCount) and (ApprovalSlotCount is not null) and (ApprovalSlotCount between 0 and 20)))),
    CONSTRAINT CK_fn_workflow_step_AssigneeSnapshot CHECK ((((AssigneeSnapshotJson is null) and (AssigneeSnapshotHash is null)) or ((AssigneeSnapshotJson is not null) and (AssigneeSnapshotHash is not null) and ((AssigneeSnapshotJson IS JSON))))),
    CONSTRAINT CK_fn_workflow_step_Attempts CHECK ((AttemptCount >= 0)),
    CONSTRAINT CK_fn_workflow_step_Revision CHECK ((Revision > 0))
);
CREATE TABLE fn_workflow_step_cause (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    StepId RAW(16) NOT NULL,
    ParentStepId RAW(16) NOT NULL,
    KindKey VARCHAR2(32 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_step_cause PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_step_cause_edge UNIQUE (StepId, ParentStepId),
    CONSTRAINT ck_fn_workflow_step_cause_kind CHECK (((StepId <> ParentStepId) and (KindKey in ('sequence','fork','join','region','return'))))
);
CREATE TABLE fn_workflow_subprocess_call (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    ContinuationNodeKey VARCHAR2(128 CHAR) NOT NULL,
    ChildDefinitionVersionId RAW(16) NOT NULL,
    ChildFormVersionId RAW(16) NOT NULL,
    DefinitionHash VARCHAR2(64 CHAR) NOT NULL,
    FormHash VARCHAR2(64 CHAR) NOT NULL,
    PolicyJson CLOB NOT NULL,
    ParentInputJson CLOB NOT NULL,
    InputFormRevision NUMBER(19) NOT NULL,
    ParallelJoinId RAW(16),
    ParallelBranchKey VARCHAR2(128 CHAR),
    Depth NUMBER(10) NOT NULL,
    ChildActivityBudget NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(64 CHAR) NOT NULL,
    CancellationRequested NUMBER(3) NOT NULL,
    ErrorCode VARCHAR2(128 CHAR),
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    ExecutionEpochId RAW(16) NOT NULL,
    CONSTRAINT PK_fn_workflow_subprocess_call PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_subprocess_call_epoch_node UNIQUE (InstanceId, ExecutionEpochId, NodeKey),
    CONSTRAINT ck_fn_workflow_subprocess_call_parentinputjson CHECK (((ParentInputJson is null) or ((ParentInputJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_subprocess_call_policyjson CHECK (((PolicyJson is null) or ((PolicyJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_subprocess_call_state CHECK (((InputFormRevision > 0) and (Depth between 1 and 8) and (ChildActivityBudget between 2 and 4096) and (Revision > 0) and (StatusKey in ('requested','running','result_ready','applied','faulted','cancelled')) and (((ParallelJoinId is null) and (ParallelBranchKey is null)) or ((ParallelJoinId is not null) and (ParallelBranchKey is not null)))))
);
CREATE TABLE fn_workflow_subprocess_choice (
    CallId RAW(16) NOT NULL,
    ItemId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_subprocess_choice PRIMARY KEY (CallId, ItemId),
    CONSTRAINT ux_fn_workflow_subprocess_choice_item UNIQUE (ItemId)
);
CREATE TABLE fn_workflow_subprocess_item (
    Id RAW(16) NOT NULL,
    CallId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ItemKey VARCHAR2(64 CHAR) NOT NULL,
    SequenceNo NUMBER(10) NOT NULL,
    StarterUserId RAW(16) NOT NULL,
    InputJson CLOB NOT NULL,
    InputHash VARCHAR2(64 CHAR) NOT NULL,
    ChildInstanceId RAW(16),
    StatusKey VARCHAR2(64 CHAR) NOT NULL,
    ResultJson CLOB,
    ResultHash VARCHAR2(64 CHAR),
    ChildRevision NUMBER(19),
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_subprocess_item PRIMARY KEY (Id),
    CONSTRAINT ux_fn_workflow_subprocess_item_child UNIQUE (ChildInstanceId),
    CONSTRAINT ux_fn_workflow_subprocess_item_key UNIQUE (CallId, ItemKey),
    CONSTRAINT ux_fn_workflow_subprocess_item_sequence UNIQUE (CallId, SequenceNo),
    CONSTRAINT ck_fn_workflow_subprocess_item_inputjson CHECK (((InputJson is null) or ((InputJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_subprocess_item_resultjson CHECK (((ResultJson is null) or ((ResultJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_subprocess_item_state CHECK (((SequenceNo between 1 and 32) and (Revision > 0) and (StatusKey in ('pending','running','succeeded','rejected','cancelled','unknown')) and ((StatusKey <> 'pending') or (ChildInstanceId is null)) and ((StatusKey not in ('running','succeeded','rejected')) or (ChildInstanceId is not null)) and (((ResultJson is null) and (ResultHash is null)) or ((ResultJson is not null) and (ResultHash is not null))) and ((ChildRevision is null) or (ChildRevision > 0))))
);
CREATE TABLE fn_workflow_subprocess_ref (
    ParentVersionId RAW(16) NOT NULL,
    ChildVersionId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_subprocess_ref PRIMARY KEY (ParentVersionId, ChildVersionId)
);
CREATE TABLE fn_workflow_subprocess_set (
    CallId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    ModeKey VARCHAR2(32 CHAR) NOT NULL,
    SourceKey VARCHAR2(32 CHAR) NOT NULL,
    MaximumCount NUMBER(10) NOT NULL,
    RequiredPercentage NUMBER(10) NOT NULL,
    ItemCount NUMBER(10),
    RequiredSuccesses NUMBER(10),
    SourceJson CLOB,
    SourceHash VARCHAR2(64 CHAR),
    SelectionHash VARCHAR2(64 CHAR),
    OutputJson CLOB,
    OutputHash VARCHAR2(64 CHAR),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    UpdatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_subprocess_set PRIMARY KEY (CallId),
    CONSTRAINT ck_fn_workflow_subprocess_set_count CHECK ((((ItemCount is null) and (RequiredSuccesses is null)) or ((ItemCount is not null) and (RequiredSuccesses is not null) and (ItemCount between 0 and MaximumCount) and (RequiredSuccesses = floor((((ItemCount * RequiredPercentage) + 99) / 100)))))),
    CONSTRAINT ck_fn_workflow_subprocess_set_output CHECK ((((OutputJson is null) and (OutputHash is null)) or ((OutputJson is not null) and (OutputHash is not null)))),
    CONSTRAINT ck_fn_workflow_subprocess_set_outputjson CHECK (((OutputJson is null) or ((OutputJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_subprocess_set_ready CHECK (((StatusKey not in ('running','closing','result_ready','applied')) or ((ItemCount is not null) and (SourceJson is not null) and (SourceHash is not null)))),
    CONSTRAINT ck_fn_workflow_subprocess_set_result CHECK (((StatusKey not in ('result_ready','applied')) or ((OutputJson is not null) and (OutputHash is not null)))),
    CONSTRAINT ck_fn_workflow_subprocess_set_selected CHECK (((StatusKey not in ('closing','result_ready','applied')) or (SelectionHash is not null))),
    CONSTRAINT ck_fn_workflow_subprocess_set_source CHECK ((((SourceJson is null) and (SourceHash is null)) or ((SourceJson is not null) and (SourceHash is not null)))),
    CONSTRAINT ck_fn_workflow_subprocess_set_sourcejson CHECK (((SourceJson is null) or ((SourceJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_subprocess_set_state CHECK (((ModeKey in ('serial','parallel')) and (SourceKey in ('fixed_count','number_field','collection_field','role_members')) and (MaximumCount between 1 and 32) and (RequiredPercentage between 1 and 100) and (Revision >= 1) and (StatusKey in ('preparing','running','closing','result_ready','applied','faulted','cancelled'))))
);
CREATE TABLE fn_workflow_subprocess_timeout (
    CallId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    DueAtUtc TIMESTAMP(6) NOT NULL,
    PauseModeKey VARCHAR2(32 CHAR) NOT NULL,
    RemainingMilliseconds NUMBER(19),
    PausedAtUtc TIMESTAMP(6),
    StatusKey VARCHAR2(32 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CONSTRAINT PK_fn_workflow_subprocess_timeout PRIMARY KEY (CallId),
    CONSTRAINT ck_fn_workflow_subprocess_timeout_state CHECK (((Revision > 0) and (PauseModeKey in ('freeze','elapsed')) and (StatusKey in ('waiting','closing','ready','applied','cancelled')) and (((RemainingMilliseconds is null) and (PausedAtUtc is null)) or ((PauseModeKey = 'freeze') and (RemainingMilliseconds is not null) and (RemainingMilliseconds between 0 and 31536000000) and (PausedAtUtc is not null)))))
);
CREATE TABLE fn_workflow_task (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    CompletionModeKey VARCHAR2(16 CHAR) NOT NULL,
    MemberCount NUMBER(10) NOT NULL,
    RequiredCompletionCount NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_task PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_task_state CHECK (((MemberCount between 1 and 20) and (RequiredCompletionCount between 1 and MemberCount) and (Revision > 0) and (CompletionModeKey in ('all','any','sequential')) and (((CompletionModeKey = 'any') and (RequiredCompletionCount = 1)) or ((CompletionModeKey in ('all','sequential')) and (RequiredCompletionCount = MemberCount))) and (((StatusKey = 'active') and (CompletedAtUtc is null)) or ((StatusKey in ('completed','cancelled')) and (CompletedAtUtc is not null)))))
);
CREATE TABLE fn_workflow_task_member (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TaskId RAW(16) NOT NULL,
    TodoId RAW(16),
    AssigneeUserId RAW(16) NOT NULL,
    SequenceNo NUMBER(10) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_task_member PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_task_member_assignee UNIQUE (TaskId, AssigneeUserId),
    CONSTRAINT uq_fn_workflow_task_member_sequence UNIQUE (TaskId, SequenceNo),
    CONSTRAINT uq_fn_workflow_task_member_todo UNIQUE (TodoId),
    CONSTRAINT ck_fn_workflow_task_member_state CHECK (((SequenceNo between 1 and 20) and (Revision > 0) and (((StatusKey = 'pending') and (CompletedAtUtc is null)) or ((StatusKey = 'completed') and (TodoId is not null) and (CompletedAtUtc is not null)) or ((StatusKey = 'cancelled') and (CompletedAtUtc is not null)))))
);
CREATE TABLE fn_workflow_todo (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16) NOT NULL,
    AssigneeUserId RAW(16) NOT NULL,
    StatusKey VARCHAR2(24 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    ArrivedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    ResultActionKey VARCHAR2(32 CHAR),
    DueAtUtc TIMESTAMP(6),
    NextReminderAtUtc TIMESTAMP(6),
    EscalateAtUtc TIMESTAMP(6),
    MaxReminderCount NUMBER(10) DEFAULT '0' NOT NULL,
    ReminderIntervalMinutes NUMBER(10) DEFAULT '0' NOT NULL,
    ReminderCount NUMBER(10) DEFAULT '0' NOT NULL,
    EscalationRecipientUserId RAW(16),
    LastReminderAtUtc TIMESTAMP(6),
    EscalatedAtUtc TIMESTAMP(6),
    NextTimeoutSignalAtUtc TIMESTAMP(6),
    ActiveAssigneeUserId RAW(16) GENERATED ALWAYS AS ((case when (StatusKey = 'active') then AssigneeUserId else NULL end)) VIRTUAL,
    CONSTRAINT PK_fn_workflow_todo PRIMARY KEY (Id),
    CONSTRAINT UX_fn_workflow_todo_Active_Assignee UNIQUE (StepId, ActiveAssigneeUserId),
    CONSTRAINT CK_fn_workflow_todo_ReminderCounts CHECK (((MaxReminderCount >= 0) and (ReminderCount >= 0) and (ReminderCount <= MaxReminderCount))),
    CONSTRAINT CK_fn_workflow_todo_Revision CHECK ((Revision > 0))
);
CREATE TABLE fn_workflow_todo_transfer (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    StepId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    SlotId RAW(16),
    OriginTodoId RAW(16) NOT NULL,
    FromTodoId RAW(16) NOT NULL,
    ToTodoId RAW(16) NOT NULL,
    OriginalAssigneeUserId RAW(16) NOT NULL,
    FromAssigneeUserId RAW(16) NOT NULL,
    ToAssigneeUserId RAW(16) NOT NULL,
    ActorUserId RAW(16) NOT NULL,
    Depth NUMBER(10) NOT NULL,
    AuthorizationKey VARCHAR2(64 CHAR) NOT NULL,
    FormRevision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    TaskMemberId RAW(16),
    VoteBallotId RAW(16),
    ClaimAttemptId RAW(16),
    CONSTRAINT PK_fn_workflow_todo_transfer PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_todo_transfer_from UNIQUE (FromTodoId),
    CONSTRAINT uq_fn_workflow_todo_transfer_origin_depth UNIQUE (OriginTodoId, Depth),
    CONSTRAINT uq_fn_workflow_todo_transfer_to UNIQUE (ToTodoId),
    CONSTRAINT ck_fn_workflow_todo_transfer_authority CHECK (((Depth between 1 and 32) and (FormRevision > 0) and (FromTodoId <> ToTodoId) and (FromAssigneeUserId <> ToAssigneeUserId) and ((AuthorizationKey = 'workflow.instances.recover') or ((AuthorizationKey in ('workflow.todos.transfer','workflow.todos.delegate')) and (ActorUserId = FromAssigneeUserId)) or ((AuthorizationKey = 'workflow.todos.recall_delegation') and (ActorUserId = ToAssigneeUserId))))),
    CONSTRAINT ck_fn_workflow_todo_transfer_claim_member CHECK ((((((case when (SlotId is null) then 0 else 1 end) + (case when (TaskMemberId is null) then 0 else 1 end)) + (case when (VoteBallotId is null) then 0 else 1 end)) + (case when (ClaimAttemptId is null) then 0 else 1 end)) <= 1))
);
CREATE TABLE fn_workflow_todo_view (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    InputJson CLOB NOT NULL,
    InputRevision NUMBER(19) NOT NULL,
    OutputJson CLOB,
    OutputRevision NUMBER(19),
    CONSTRAINT PK_fn_workflow_todo_view PRIMARY KEY (Id)
);
CREATE TABLE fn_workflow_vote (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    FormBindingId RAW(16) NOT NULL,
    MemberCount NUMBER(10) NOT NULL,
    ParticipationPercentage NUMBER(10) NOT NULL,
    ApprovalPercentage NUMBER(10) NOT NULL,
    AllowAbstain NUMBER(3) NOT NULL,
    ClosesAtUtc TIMESTAMP(6),
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CompletedAtUtc TIMESTAMP(6),
    FinalYesCount NUMBER(10),
    FinalNoCount NUMBER(10),
    FinalAbstainCount NUMBER(10),
    FinalUnsubmittedCount NUMBER(10),
    CONSTRAINT PK_fn_workflow_vote PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_vote_policy CHECK (((MemberCount between 1 and 20) and (ParticipationPercentage between 1 and 100) and (ApprovalPercentage between 1 and 100) and (Revision > 0) and (AllowAbstain in (0,1)))),
    CONSTRAINT ck_fn_workflow_vote_state CHECK ((((StatusKey = 'active') and (CompletedAtUtc is null) and (FinalYesCount is null) and (FinalNoCount is null) and (FinalAbstainCount is null) and (FinalUnsubmittedCount is null)) or ((StatusKey in ('approved','rejected','suspended','cancelled')) and (CompletedAtUtc is not null) and (FinalYesCount is not null) and (FinalNoCount is not null) and (FinalAbstainCount is not null) and (FinalUnsubmittedCount is not null) and (FinalYesCount >= 0) and (FinalNoCount >= 0) and (FinalAbstainCount >= 0) and (FinalUnsubmittedCount >= 0) and ((((FinalYesCount + FinalNoCount) + FinalAbstainCount) + FinalUnsubmittedCount) = MemberCount))))
);
CREATE TABLE fn_workflow_vote_attachment (
    Id RAW(16) NOT NULL,
    BallotId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    TenantScopeKey VARCHAR2(64 CHAR) NOT NULL,
    FieldKey VARCHAR2(64 CHAR) NOT NULL,
    FileId RAW(16) NOT NULL,
    OwnerResourceId RAW(16),
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    CONSTRAINT PK_fn_workflow_vote_attachment PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_vote_attachment_field UNIQUE (BallotId, FieldKey, FileId)
);
CREATE TABLE fn_workflow_vote_ballot (
    Id RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    VoteId RAW(16) NOT NULL,
    TodoId RAW(16) NOT NULL,
    OriginalAssigneeUserId RAW(16) NOT NULL,
    AssigneeUserId RAW(16) NOT NULL,
    StatusKey VARCHAR2(16 CHAR) NOT NULL,
    ChoiceKey VARCHAR2(16 CHAR),
    InputJson CLOB NOT NULL,
    SubmissionJson CLOB NOT NULL,
    Revision NUMBER(19) NOT NULL,
    CreatedAtUtc TIMESTAMP(6) NOT NULL,
    SubmittedAtUtc TIMESTAMP(6),
    CancelledAtUtc TIMESTAMP(6),
    CONSTRAINT PK_fn_workflow_vote_ballot PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_vote_ballot_member UNIQUE (VoteId, AssigneeUserId),
    CONSTRAINT uq_fn_workflow_vote_ballot_todo UNIQUE (TodoId),
    CONSTRAINT ck_fn_workflow_vote_ballot_json CHECK (((InputJson IS JSON) and (SubmissionJson IS JSON))),
    CONSTRAINT ck_fn_workflow_vote_ballot_state CHECK (((Revision > 0) and (((StatusKey = 'pending') and (ChoiceKey is null) and (SubmittedAtUtc is null) and (CancelledAtUtc is null)) or ((StatusKey = 'submitted') and (ChoiceKey is not null) and (ChoiceKey in ('yes','no','abstain')) and (SubmittedAtUtc is not null) and (CancelledAtUtc is null)) or ((StatusKey = 'cancelled') and (ChoiceKey is null) and (SubmittedAtUtc is null) and (CancelledAtUtc is not null)))))
);
CREATE TABLE fn_workflow_vote_form (
    Id RAW(16) NOT NULL,
    DefinitionVersionId RAW(16) NOT NULL,
    NodeKey VARCHAR2(128 CHAR) NOT NULL,
    BallotFormVersionId RAW(16) NOT NULL,
    FormSchemaHash VARCHAR2(64 CHAR) NOT NULL,
    CONSTRAINT PK_fn_workflow_vote_form PRIMARY KEY (Id),
    CONSTRAINT uq_fn_workflow_vote_form_node UNIQUE (DefinitionVersionId, NodeKey)
);
CREATE TABLE fn_workflow_vote_view (
    Id RAW(16) NOT NULL,
    BallotId RAW(16) NOT NULL,
    InstanceId RAW(16) NOT NULL,
    InputJson CLOB NOT NULL,
    InputRevision NUMBER(19) NOT NULL,
    OutputJson CLOB,
    OutputRevision NUMBER(19),
    CONSTRAINT PK_fn_workflow_vote_view PRIMARY KEY (Id),
    CONSTRAINT ck_fn_workflow_vote_view_json CHECK (((InputJson IS JSON) and ((OutputJson is null) or (OutputJson IS JSON)))),
    CONSTRAINT ck_fn_workflow_vote_view_state CHECK (((InputRevision > 0) and (((OutputJson is null) and (OutputRevision is null)) or ((OutputJson is not null) and (OutputRevision is not null) and (OutputRevision > InputRevision)))))
);
CREATE INDEX IX_fn_ai_agent_approval_Run ON fn_ai_agent_approval (RunId, CreatedAtUtc);
CREATE INDEX IX_fn_ai_agent_checkpoint_CreatedAt ON fn_ai_agent_checkpoint (CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_agent_delegation_Grantee ON fn_ai_agent_delegation (GranteeUserId, ExpiresAtUtc);
CREATE INDEX IX_fn_ai_agent_event_CreatedAt ON fn_ai_agent_event (CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_agent_run_CreatedAt ON fn_ai_agent_run (CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_agent_step_CreatedAt ON fn_ai_agent_step (CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_agent_tool_call_CreatedAtUtc ON fn_ai_agent_tool_call (CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_ai_agent_tool_call_TenantId_CreatedAtUtc ON fn_ai_agent_tool_call (TenantId, CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_ai_agent_tool_call_ToolName_CreatedAtUtc ON fn_ai_agent_tool_call (ToolName, CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_ai_agent_worker_instance_Heartbeat ON fn_ai_agent_worker_instance (WorkerRole, RuntimeVersion, LastHeartbeatAtUtc);
CREATE INDEX IX_fn_ai_chat_message_SessionId_CreatedAtUtc ON fn_ai_chat_message (SessionId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_chat_session_OwnerUserId_UpdatedAtUtc ON fn_ai_chat_session (OwnerUserId, UpdatedAtUtc DESC, Id);
CREATE INDEX FK_fn_ai_index_grant_ModelConfigId ON fn_ai_index_grant (ModelConfigId);
CREATE INDEX IX_fn_ai_index_grant_IsRevoked_ExpiresAtUtc_Id ON fn_ai_index_grant (IsRevoked, ExpiresAtUtc, Id);
CREATE INDEX IX_fn_ai_index_grant_KnowledgeBaseId_OwnerUserId_Id ON fn_ai_index_grant (KnowledgeBaseId, OwnerUserId, Id);
CREATE INDEX IX_fn_ai_index_grant_item_GrantId ON fn_ai_index_grant_item (GrantId);
CREATE INDEX FK_fn_ai_knowledge_active_generation_VersionId ON fn_ai_knowledge_active_generation (VersionId);
CREATE INDEX IX_fn_ai_knowledge_base_OwnerScope ON fn_ai_knowledge_base (TenantId, OwnerUserId, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_ai_knowledge_correction_preparation_StateKey_Le_1c078b06a ON fn_ai_knowledge_correction_preparation (StateKey, LeaseExpiresAtUtc, CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_knowledge_correction_source_VersionId_CreatedAtUtc_Id ON fn_ai_knowledge_correction_source (VersionId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_knowledge_directory_FolderId ON fn_ai_knowledge_directory (FolderId);
CREATE INDEX IX_fn_ai_knowledge_document_BaseList ON fn_ai_knowledge_document (KnowledgeBaseId, IsDeleted, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_ai_knowledge_document_member_UserDoc ON fn_ai_knowledge_document_member (UserId, DocumentId);
CREATE INDEX IX_fn_ai_knowledge_document_org_UnitDoc ON fn_ai_knowledge_document_org (OrganizationUnitId, DocumentId);
CREATE INDEX IX_fn_ai_knowledge_document_role_RoleDoc ON fn_ai_knowledge_document_role (RoleId, DocumentId);
CREATE INDEX IX_fn_ai_knowledge_evaluation_run_KnowledgeBaseId_Id ON fn_ai_knowledge_evaluation_run (KnowledgeBaseId, Id);
CREATE INDEX IX_fn_ai_knowledge_evaluation_strategy_KnowledgeBaseId_Id ON fn_ai_knowledge_evaluation_strategy (KnowledgeBaseId, Id);
CREATE INDEX IX_fn_ai_knowledge_folder_KnowledgeBaseId_ParentId ON fn_ai_knowledge_folder (KnowledgeBaseId, ParentId);
CREATE INDEX IX_fn_ai_knowledge_generation_DocumentId_VersionId ON fn_ai_knowledge_generation (DocumentId, VersionId);
CREATE INDEX IX_fn_ai_knowledge_import_DocState ON fn_ai_knowledge_import (DocumentId, StateKey, CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_knowledge_index_task_StateTime ON fn_ai_knowledge_index_task (StateKey, LeaseExpiresAtUtc, CreatedAtUtc, Id);
CREATE INDEX IX_fn_ai_knowledge_member_UserBase ON fn_ai_knowledge_member (UserId, KnowledgeBaseId);
CREATE INDEX IX_fn_ai_knowledge_org_UnitBase ON fn_ai_knowledge_org (OrganizationUnitId, KnowledgeBaseId);
CREATE INDEX IX_fn_ai_knowledge_publication_DocumentId_CreatedAtUtc ON fn_ai_knowledge_publication (DocumentId, CreatedAtUtc);
CREATE INDEX IX_fn_ai_knowledge_read_lease_GenerationId_ExpiresAtUtc ON fn_ai_knowledge_read_lease (GenerationId, ExpiresAtUtc);
CREATE INDEX IX_fn_ai_knowledge_role_RoleBase ON fn_ai_knowledge_role (RoleId, KnowledgeBaseId);
CREATE INDEX IX_fn_ai_knowledge_version_DocList ON fn_ai_knowledge_version (DocumentId, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_ai_model_config_IsEnabled_Name ON fn_ai_model_config (IsEnabled, Name, Id);
CREATE INDEX IX_fn_ai_model_config_TenantId ON fn_ai_model_config (TenantId, Name, Id);
CREATE INDEX IX_fn_ai_model_price_ModelVersion ON fn_ai_model_price (ModelConfigId, ValidFromUtc, Id);
CREATE INDEX IX_fn_ai_operation_budget_Month ON fn_ai_operation_budget (ScopeKey, QuotaMonthKey);
CREATE INDEX IX_fn_ai_operation_budget_Run ON fn_ai_operation_budget (ScopeKey, RunId);
CREATE INDEX FK_fn_ai_prompt_ScopeKey_Id_ActiveVersionId ON fn_ai_prompt (ScopeKey, Id, ActiveVersionId);
CREATE INDEX IX_fn_ai_prompt_ScopeKey_CreatedAtUtc_Id ON fn_ai_prompt (ScopeKey, CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_auditing_access_log_OccurredAtUtc_Id ON fn_auditing_access_log (OccurredAtUtc, Id);
CREATE INDEX IX_fn_auditing_access_log_UserId_OccurredAtUtc ON fn_auditing_access_log (UserId, OccurredAtUtc);
CREATE INDEX IX_fn_auditing_exception_log_ExceptionType_OccurredAtUtc ON fn_auditing_exception_log (ExceptionType, OccurredAtUtc);
CREATE INDEX IX_fn_auditing_exception_log_OccurredAtUtc_Id ON fn_auditing_exception_log (OccurredAtUtc, Id);
CREATE INDEX IX_fn_auditing_operation_log_ActionKey_OccurredAtUtc ON fn_auditing_operation_log (ActionKey, OccurredAtUtc);
CREATE INDEX IX_fn_auditing_operation_log_DetailsExpiresAtUtc_Id ON fn_auditing_operation_log (DetailsExpiresAtUtc, Id);
CREATE INDEX IX_fn_auditing_operation_log_OccurredAtUtc_Id ON fn_auditing_operation_log (OccurredAtUtc, Id);
CREATE INDEX IX_fn_auditing_operation_log_UserId_OccurredAtUtc ON fn_auditing_operation_log (UserId, OccurredAtUtc);
CREATE INDEX IX_fn_auditing_outbound_call_OccurredAtUtc_Id ON fn_auditing_outbound_call (OccurredAtUtc, Id);
CREATE INDEX IX_fn_auditing_outbound_call_ProviderKey_OccurredAtUtc ON fn_auditing_outbound_call (ProviderKey, OccurredAtUtc);
CREATE INDEX IX_fn_calendar_personal_schedule_OwnerStartAtUtc ON fn_calendar_personal_schedule (OwnerUserId, StartAtUtc, Id);
CREATE INDEX IX_fn_codegeneration_run_SourceApplyRunId ON fn_codegeneration_run (SourceApplyRunId);
CREATE INDEX IX_fn_codegeneration_run_StatusStarted ON fn_codegeneration_run (Status, StartedAtUtc DESC, Id);
CREATE INDEX IX_fn_codegeneration_template_ActiveUpdatedCreated ON fn_codegeneration_template (IsDeleted, UpdatedAtUtc DESC, CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_cryptography_key_SortOrder ON fn_cryptography_key (SortOrder, KeyKey);
CREATE INDEX ix_fn_dataapproval_cmd_receipt_request ON fn_dataapproval_cmd_receipt (RequestId, InstanceId);
CREATE INDEX IX_fn_dataapproval_request_PendingApplication ON fn_dataapproval_request (StatusKey, ApplicationStatusKey, LastApplicationAttemptAtUtc, SubmittedAtUtc);
CREATE INDEX IX_fn_dataapproval_request_PendingRecovery ON fn_dataapproval_request (StatusKey, RecoveryStatusKey, LastRecoveryAttemptAtUtc, SubmittedAtUtc);
CREATE INDEX IX_fn_dataapproval_request_SubmittedAtUtc ON fn_dataapproval_request (TenantScopeKey, SubmittedAtUtc, Id);
CREATE INDEX IX_fn_document_access_log_DocumentItemId ON fn_document_access_log (DocumentItemId, OccurredAtUtc);
CREATE INDEX IX_fn_document_access_log_OccurredAtUtc_Id ON fn_document_access_log (OccurredAtUtc, Id);
CREATE INDEX IX_fn_document_deletion_fact_RetainUntilUtc ON fn_document_deletion_fact (RetainUntilUtc, Id);
CREATE INDEX FK_fn_document_item_Category ON fn_document_item (CategoryId);
CREATE INDEX IX_fn_document_item_HostList ON fn_document_item (TenantId, IsDeleted, UpdatedAtUtc, Id);
CREATE INDEX IX_fn_document_item_Recent_Search ON fn_document_item (TenantId, IsDeleted, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_document_preview_reference_FileId ON fn_document_preview_reference (FileId, StateKey);
CREATE INDEX IX_fn_document_preview_task_DocumentItemId ON fn_document_preview_task (DocumentItemId, CreatedAtUtc);
CREATE INDEX IX_fn_document_preview_task_StatusKey_CreatedAtUtc ON fn_document_preview_task (StatusKey, CreatedAtUtc, Id);
CREATE INDEX IX_fn_document_share_DocumentId ON fn_document_share (DocumentId);
CREATE INDEX IX_fn_document_share_session_ExpiresAtUtc ON fn_document_share_session (ExpiresAtUtc, Id);
CREATE INDEX FK_fn_document_tag_assignment_Tag ON fn_document_tag_assignment (TagId);
CREATE INDEX IX_fn_document_version_FileId ON fn_document_version (FileId);
CREATE INDEX IX_fn_document_version_deletion_audit_Item_DeletedAt ON fn_document_version_deletion_audit (DocumentItemId, DeletedAtUtc);
CREATE INDEX IX_fn_files_file_CreatedAtUtc ON fn_files_file (CreatedAtUtc, Id);
CREATE INDEX IX_fn_files_file_FolderId ON fn_files_file (FolderId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_files_file_reference_claim_FileId_State ON fn_files_file_reference_claim (FileId, State);
CREATE INDEX IX_fn_files_file_reference_claim_State_UpdatedAtUtc ON fn_files_file_reference_claim (State, UpdatedAtUtc, Id);
CREATE INDEX IX_fn_files_folder_ParentId ON fn_files_folder (ParentId, DisplayOrder, Name);
CREATE INDEX ix_fn_files_read_capability_expiry ON fn_files_read_capability (StatusKey, ExpiresAtUtc, Id);
CREATE INDEX ix_fn_files_read_capability_issuer ON fn_files_read_capability (CallId, IssuerScopeKey, StatusKey, Id);
CREATE INDEX IX_fn_identity_account_challenge_Purpose_NormalizedEm_750e44d74 ON fn_identity_account_challenge (Purpose, NormalizedEmail, CreatedAtUtc DESC, ChallengeId);
CREATE INDEX IX_fn_identity_api_key_UserCreatedAtUtc ON fn_identity_api_key (UserId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_identity_auth_audit_EventType_OccurredAt ON fn_identity_auth_audit (EventType, OccurredAtUtc DESC);
CREATE INDEX IX_fn_identity_auth_audit_OccurredAt ON fn_identity_auth_audit (OccurredAtUtc);
CREATE INDEX IX_fn_identity_auth_audit_User ON fn_identity_auth_audit (UserId, OccurredAtUtc);
CREATE INDEX IX_fn_identity_browser_session_expires ON fn_identity_browser_session (ExpiresAtUtc);
CREATE INDEX IX_fn_identity_ldap_connection_IsEnabled_Name ON fn_identity_ldap_connection (IsEnabled, Name, Id);
CREATE INDEX IX_fn_identity_member_seat_operation_Phase_DueAtUtc ON fn_identity_member_seat_operation (Phase, DueAtUtc);
CREATE INDEX IX_fn_identity_member_seat_operation_User_Created ON fn_identity_member_seat_operation (UserId, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_identity_navigation_Parent ON fn_identity_navigation (ParentId, DisplayOrder);
CREATE INDEX IX_fn_identity_oauth_authorization_state_ExpiresAtUtc ON fn_identity_oauth_authorization_state (ExpiresAtUtc, Id);
CREATE INDEX IX_fn_identity_oauth_provider_IsEnabled_DisplayName ON fn_identity_oauth_provider (IsEnabled, DisplayName, Id);
CREATE INDEX FK_fn_identity_oidc_application_session_Application ON fn_identity_oidc_application_session (OidcApplicationId);
CREATE INDEX IX_fn_identity_oidc_application_session_CenterSessionId ON fn_identity_oidc_application_session (CenterSessionId);
CREATE INDEX IX_fn_identity_oidc_application_session_UserId ON fn_identity_oidc_application_session (UserId);
CREATE INDEX IX_fn_identity_oidc_application_session_UserId_ClientId ON fn_identity_oidc_application_session (UserId, ClientId);
CREATE INDEX IX_fn_identity_oidc_authorization_ApplicationId ON fn_identity_oidc_authorization (ApplicationId);
CREATE INDEX IX_fn_identity_oidc_center_session_UserId ON fn_identity_oidc_center_session (UserId);
CREATE INDEX IX_fn_identity_oidc_logout_delivery_due ON fn_identity_oidc_logout_delivery (StatusKey, NextAttemptAtUtc, Id);
CREATE INDEX IX_fn_identity_oidc_signing_node_Expires ON fn_identity_oidc_signing_node (ExpiresAtUtc);
CREATE INDEX IX_fn_identity_oidc_token_ApplicationId ON fn_identity_oidc_token (ApplicationId);
CREATE INDEX IX_fn_identity_oidc_token_AuthorizationId ON fn_identity_oidc_token (AuthorizationId);
CREATE INDEX IX_fn_identity_open_access_client_Name ON fn_identity_open_access_client (Name, CreatedAtUtc, Id);
CREATE INDEX IX_fn_identity_organization_user_unit_projection_UnitUser ON fn_identity_organization_user_unit_projection (TenantId, UnitId, IsActive, UserId);
CREATE INDEX IX_fn_identity_refresh_session_Family ON fn_identity_refresh_session (FamilyId, RevokedAtUtc, ExpiresAtUtc);
CREATE INDEX IX_fn_identity_refresh_session_User ON fn_identity_refresh_session (UserId, RevokedAtUtc, ExpiresAtUtc);
CREATE INDEX FK_fn_identity_registration_invitation_RegistrationWay ON fn_identity_registration_invitation (RegistrationWayId);
CREATE INDEX IX_fn_identity_registration_invitation_TenantId_Norma_4b43a7f4c ON fn_identity_registration_invitation (TenantId, NormalizedEmail, Status, CreatedAtUtc DESC, InvitationId);
CREATE INDEX IX_fn_identity_role_Tenant ON fn_identity_role (TenantId, IsActive);
CREATE INDEX IX_fn_identity_role_field_grant_RoleId ON fn_identity_role_field_grant (RoleId);
CREATE INDEX IX_fn_identity_signature_nonce_ExpiresAtUtc_Id ON fn_identity_signature_nonce (ExpiresAtUtc, Id);
CREATE INDEX IX_fn_identity_tenant_invitation_TenantEmail ON fn_identity_tenant_invitation (TenantId, TargetEmail);
CREATE INDEX IX_fn_identity_tenant_member_TenantId ON fn_identity_tenant_member (TenantId);
CREATE INDEX IX_fn_identity_tenant_member_TenantId_MemberRole_Id ON fn_identity_tenant_member (TenantId, MemberRole, Id);
CREATE INDEX IX_fn_identity_tenant_member_UserId_MemberRole ON fn_identity_tenant_member (UserId, MemberRole);
CREATE INDEX IX_fn_identity_user_mfa_recovery_code_UserId ON fn_identity_user_mfa_recovery_code (UserId);
CREATE INDEX IX_fn_identity_user_profile_AvatarFileId ON fn_identity_user_profile (AvatarFileId);
CREATE INDEX IX_fn_identity_user_profile_SignatureFileId ON fn_identity_user_profile (SignatureFileId);
CREATE INDEX FK_fn_identity_user_registration_way_Role ON fn_identity_user_registration_way (RoleId);
CREATE INDEX IX_fn_identity_user_registration_way_TenantId_SortOrder ON fn_identity_user_registration_way (TenantId, SortOrder, Name, Id);
CREATE INDEX FK_fn_identity_user_role_Role ON fn_identity_user_role (RoleId);
CREATE INDEX IX_fn_import_export_profile_Owner_Source ON fn_import_export_profile (TenantId, OwnerUserId, SchemaKey, WorksheetKey, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_import_export_task_SchemaKey ON fn_import_export_task (TenantId, SchemaKey, CreatedAtUtc);
CREATE INDEX ix_fn_import_export_task_source_retention ON fn_import_export_task (SourceReleasedAtUtc, SourceExpiresAtUtc, Id, TenantId, StatusKey, SourceReleaseStartedAtUtc, LeaseExpiresAtUtc);
CREATE INDEX IX_fn_import_export_task_Tenant_User_Created ON fn_import_export_task (TenantId, RequestedByUserId, CreatedAtUtc DESC, Id DESC, StatusKey);
CREATE INDEX IX_fn_import_export_task_TenantId_CreatedAtUtc ON fn_import_export_task (TenantId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_import_export_task_TenantId_StatusKey_LeaseExpiresAtUtc ON fn_import_export_task (TenantId, StatusKey, LeaseExpiresAtUtc, CreatedAtUtc, Id);
CREATE INDEX IX_fn_jobs_execution_JobDefinitionCreatedAtUtc ON fn_jobs_execution (JobDefinitionId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_jobs_execution_JobScheduleCreatedAtUtc ON fn_jobs_execution (JobScheduleId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_jobs_execution_PendingNextAttemptLease ON fn_jobs_execution (Status, NextAttemptAtUtc, LeaseExpiresAtUtc, CreatedAtUtc);
CREATE INDEX IX_fn_jobs_schedule_Due ON fn_jobs_schedule (TenantId, IsEnabled, NextExecutionAtUtc, Id);
CREATE INDEX IX_fn_jobs_schedule_JobDefinitionId ON fn_jobs_schedule (JobDefinitionId);
CREATE INDEX IX_fn_k3cloud_document_sync_StatusKey ON fn_k3cloud_document_sync (StatusKey, CreatedAtUtc, Id);
CREATE INDEX IX_fn_messaging_cutover_evidence_VerifiedAtUtc_Id ON fn_messaging_cutover_evidence (VerifiedAtUtc, Id);
CREATE INDEX IX_fn_messaging_dead_letter_LastFailedAtUtc_Id ON fn_messaging_dead_letter (LastFailedAtUtc, Id);
CREATE INDEX IX_fn_messaging_domain_audit_OccurredAtUtc_Id ON fn_messaging_domain_audit (OccurredAtUtc, Id);
CREATE INDEX IX_fn_messaging_outbox_event_OccurredAtUtc_Id ON fn_messaging_outbox_event (OccurredAtUtc, Id);
CREATE INDEX IX_fn_messaging_replay_operation_CreatedAtUtc_Id ON fn_messaging_replay_operation (CreatedAtUtc, Id);
CREATE INDEX IX_fn_messaging_rollback_operation_CreatedAtUtc_Id ON fn_messaging_rollback_operation (CreatedAtUtc, Id);
CREATE INDEX IX_fn_messaging_shadow_event_CaptureGeneration_Id ON fn_messaging_shadow_event (CaptureGeneration, Id);
CREATE INDEX IX_fn_messaging_shadow_event_OccurredAtUtc_Id ON fn_messaging_shadow_event (OccurredAtUtc, Id);
CREATE INDEX IX_fn_mqtt_client_SortOrder ON fn_mqtt_client (SortOrder, ClientKey);
CREATE INDEX FK_fn_mqtt_message_Client ON fn_mqtt_message (ClientId);
CREATE INDEX IX_fn_mqtt_message_CreatedAtUtc ON fn_mqtt_message (CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_notifications_announcement_CreatedAtUtc ON fn_notifications_announcement (CreatedAtUtc, Id);
CREATE INDEX IX_fn_notif_ann_read_rcpt_Announcement_ReadAt ON fn_notifications_announcement_read_receipt (AnnouncementId, ReadAtUtc, UserId);
CREATE INDEX IX_fn_notifications_announcement_read_receipt_User_ReadAtUtc ON fn_notifications_announcement_read_receipt (UserId, ReadAtUtc, AnnouncementId);
CREATE INDEX FK_fn_notifications_delivery_BindingVersion ON fn_notifications_delivery (BindingVersionId);
CREATE INDEX FK_fn_notifications_delivery_Intent ON fn_notifications_delivery (IntentId);
CREATE INDEX FK_fn_notifications_delivery_ProfileVersion ON fn_notifications_delivery (ProviderProfileVersionId);
CREATE INDEX IX_fn_notifications_delivery_Created ON fn_notifications_delivery (CreatedAtUtc, Id);
CREATE INDEX IX_fn_notifications_delivery_Lease ON fn_notifications_delivery (StatusKey, NextAttemptAtUtc, LeaseExpiresAtUtc);
CREATE INDEX IX_fn_notifications_attempt_Started ON fn_notifications_delivery_attempt (StartedAtUtc, Id);
CREATE INDEX IX_fn_notifications_delivery_attempt_ProviderMessageId ON fn_notifications_delivery_attempt (ProviderMessageId, DeliveryId);
CREATE INDEX IX_fn_notifications_dingtalk_approval_sync_ProcessInstance ON fn_notifications_dingtalk_approval_sync (DingTalkProcessInstanceId);
CREATE INDEX IX_fn_notifications_dingtalk_approval_sync_StatusKey ON fn_notifications_dingtalk_approval_sync (StatusKey, UpdatedAtUtc, CreatedAtUtc);
CREATE INDEX FK_fn_notifications_domain_audit_Intent ON fn_notifications_domain_audit (IntentId);
CREATE INDEX IX_fn_notifications_domain_audit_Created ON fn_notifications_domain_audit (CreatedAtUtc, Id);
CREATE INDEX IX_fn_notifications_domain_audit_Resource ON fn_notifications_domain_audit (ResourceTypeKey, ResourceId, CreatedAtUtc);
CREATE INDEX FK_fn_notifications_inbox_message_Intent ON fn_notifications_inbox_message (IntentId);
CREATE INDEX IX_fn_notifications_inbox_message_RecipientCreatedAtUtc ON fn_notifications_inbox_message (RecipientUserId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_notifications_inbox_message_RecipientUnread ON fn_notifications_inbox_message (RecipientUserId, Status, Id);
CREATE INDEX IX_fn_notifications_inbox_Scope_Unread ON fn_notifications_inbox_message (TenantScopeKey, RecipientUserId, Status, Id);
CREATE INDEX FK_fn_notifications_intent_BindingVersion ON fn_notifications_intent (BindingVersionId);
CREATE INDEX FK_fn_notifications_intent_TemplateVersion ON fn_notifications_intent (TemplateVersionId);
CREATE INDEX IX_fn_notifications_intent_Created ON fn_notifications_intent (CreatedAtUtc, Id);
CREATE INDEX IX_fn_notifications_intent_attachment_FileId ON fn_notifications_intent_attachment (FileId);
CREATE INDEX IX_fn_notifications_intent_attachment_IntentId ON fn_notifications_intent_attachment (IntentId);
CREATE INDEX FK_fn_notifications_quota_reservation_Policy ON fn_notifications_quota_reservation (PolicyId);
CREATE INDEX FK_fn_notifications_receipt_Delivery ON fn_notifications_receipt (DeliveryId);
CREATE INDEX IX_fn_notifications_receipt_ProcessStatusKey ON fn_notifications_receipt (ProcessStatusKey, ReceivedAtUtc, Id);
CREATE INDEX IX_fn_notifications_receipt_Received ON fn_notifications_receipt (ReceivedAtUtc, Id);
CREATE INDEX FK_fn_notifications_endpoint_ProfileVersion ON fn_notifications_recipient_endpoint (ProviderProfileVersionId);
CREATE INDEX IX_fn_notifications_endpoint_challenge_Endpoint_Active ON fn_notifications_recipient_endpoint_challenge (RecipientEndpointId, ConsumedAtUtc, ExpiresAtUtc);
CREATE INDEX IX_fn_notifications_subscription_grant_DeliveryId ON fn_notifications_subscription_grant (DeliveryId, StateKey);
CREATE INDEX IX_fn_ocr_id_card_task_StatusKey ON fn_ocr_id_card_task (StatusKey, CreatedAtUtc DESC, Id DESC);
CREATE INDEX FK_fn_organization_position_PositionLevel ON fn_organization_position (PositionLevelId);
CREATE INDEX FK_fn_organization_position_Unit ON fn_organization_position (UnitId);
CREATE INDEX IX_fn_organization_position_Tenant_DisplayOrder ON fn_organization_position (TenantId, DisplayOrder, Code);
CREATE INDEX IX_fn_organization_position_Tenant_PositionLevel ON fn_organization_position (TenantId, PositionLevelId);
CREATE INDEX IX_fn_organization_position_Tenant_Unit ON fn_organization_position (TenantId, UnitId);
CREATE INDEX IX_fn_organization_position_level_Tenant_DisplayOrder ON fn_organization_position_level (TenantId, DisplayOrder, Code);
CREATE INDEX IX_fn_organization_registration_assignment_Due ON fn_organization_registration_assignment (Status, DueAtUtc, Id);
CREATE INDEX FK_fn_organization_unit_Parent ON fn_organization_unit (ParentId);
CREATE INDEX IX_fn_organization_unit_Tenant_Parent ON fn_organization_unit (TenantId, ParentId, DisplayOrder);
CREATE INDEX FK_fn_organization_user_position_Position ON fn_organization_user_position (PositionId);
CREATE INDEX IX_fn_organization_user_position_Tenant_Position ON fn_organization_user_position (TenantId, PositionId);
CREATE INDEX IX_fn_organization_user_position_Tenant_User ON fn_organization_user_position (TenantId, UserId, IsPrimary);
CREATE INDEX FK_fn_organization_user_unit_Unit ON fn_organization_user_unit (UnitId);
CREATE INDEX IX_fn_organization_user_unit_Tenant_Unit ON fn_organization_user_unit (TenantId, UnitId);
CREATE INDEX IX_fn_organization_user_unit_Tenant_User ON fn_organization_user_unit (TenantId, UserId, IsPrimary);
CREATE INDEX IX_fn_outbox_message_Pending ON fn_outbox_message (ProcessedAtUtc, NextAttemptAtUtc, LockedUntilUtc, OccurredAtUtc);
CREATE INDEX IX_fn_payment_merchant_config_IsEnabled_Name ON fn_payment_merchant_config (IsEnabled, Name, Id);
CREATE INDEX IX_fn_payment_merchant_config_TenantId_ChannelKey ON fn_payment_merchant_config (TenantId, ChannelKey, IsEnabled, Name, Id);
CREATE INDEX IX_fn_payment_order_TenantId_CreatedAtUtc ON fn_payment_order (TenantId, CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_payment_refund_TenantId_CreatedAtUtc ON fn_payment_refund (TenantId, CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_payment_subscription_fulfillment_Phase_DueAtUtc ON fn_payment_subscription_fulfillment (Phase, DueAtUtc);
CREATE INDEX IX_fn_payment_subscription_fulfillment_SubscriptionId ON fn_payment_subscription_fulfillment (SubscriptionId);
CREATE INDEX IX_fn_platform_backup_run_TaskId_StartedAtUtc ON fn_platform_backup_run (TaskId, StartedAtUtc DESC, Id);
CREATE INDEX IX_fn_platform_backup_task_SortOrder ON fn_platform_backup_task (SortOrder, TaskKey);
CREATE INDEX IX_fn_platform_release_note_VersionSortKey ON fn_platform_release_note (VersionSortKey DESC, Id);
CREATE INDEX FK_fn_platform_release_note_read_ReleaseNote ON fn_platform_release_note_read (ReleaseNoteId);
CREATE INDEX IX_fn_regions_administrative_region_ParentId ON fn_regions_administrative_region (ParentId, DisplayOrder, Code);
CREATE INDEX IX_fn_reporting_data_source_IsEnabled_Name ON fn_reporting_data_source (IsEnabled, Name, Id);
CREATE INDEX IX_fn_reporting_data_source_TenantId ON fn_reporting_data_source (TenantId, Name, Id);
CREATE INDEX IX_fn_reporting_definition_GroupId_Name ON fn_reporting_definition (GroupId, Name, Id);
CREATE INDEX IX_fn_reporting_def_grant_Definition ON fn_reporting_definition_tenant_grant (DefinitionId, TenantId);
CREATE INDEX IX_fn_reporting_export_task_DefinitionId ON fn_reporting_export_task (TenantId, DefinitionId, CreatedAtUtc DESC);
CREATE INDEX IX_fn_reporting_export_task_Tenant_User_Created ON fn_reporting_export_task (TenantId, RequestedByUserId, CreatedAtUtc DESC, Id DESC, StatusKey);
CREATE INDEX IX_fn_reporting_export_task_TenantId_CreatedAtUtc ON fn_reporting_export_task (TenantId, CreatedAtUtc DESC, Id);
CREATE INDEX IX_fn_reporting_export_task_TenantId_StatusKey_LeaseE_3950aa165 ON fn_reporting_export_task (TenantId, StatusKey, LeaseExpiresAtUtc, CreatedAtUtc, Id);
CREATE INDEX IX_fn_reporting_group_ParentId_SortOrder ON fn_reporting_group (ParentId, SortOrder, Name, Id);
CREATE INDEX IX_fn_seed_run_StartedAt ON fn_seed_run (StartedAt);
CREATE INDEX IX_fn_serialnumbers_allocation_RuleId ON fn_serialnumbers_allocation (RuleId);
CREATE INDEX ix_fn_serialnumbers_approval_cmd_rule ON fn_serialnumbers_approval_cmd (RuleId);
CREATE INDEX IX_fn_serialnumbers_counter_RuleId ON fn_serialnumbers_counter (RuleId);
CREATE UNIQUE INDEX UX_fn_settings_dict_type_Scope_Code ON fn_settings_dict_type (coalesce(TenantId,HEXTORAW('00000000000000000000000000000000')), Code);
CREATE INDEX IX_fn_settings_domain_audit_OccurredAtUtc_Id ON fn_settings_domain_audit (OccurredAtUtc, Id);
CREATE INDEX IX_fn_settings_domain_audit_TenantId_OccurredAtUtc_Id ON fn_settings_domain_audit (TenantId, OccurredAtUtc, Id);
CREATE INDEX ix_fn_settings_domain_audit_trace_time ON fn_settings_domain_audit (TraceId, OccurredAtUtc DESC);
CREATE INDEX IX_fn_settings_query_scheme_Owner_Created ON fn_settings_query_scheme (ScopeKey, GridKey, OwnerUserId, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_settings_query_scheme_Shared_Created ON fn_settings_query_scheme (ScopeKey, GridKey, IsShared, CreatedAtUtc DESC, Id DESC);
CREATE INDEX IX_fn_tenancy_domain_audit_OccurredAtUtc_Id ON fn_tenancy_domain_audit (OccurredAtUtc, Id);
CREATE INDEX IX_fn_tenancy_domain_audit_TenantId_OccurredAtUtc_Id ON fn_tenancy_domain_audit (TenantId, OccurredAtUtc, Id);
CREATE INDEX IX_fn_tenancy_subscription_invoice_TenantId_CreatedAtUtc ON fn_tenancy_subscription_invoice (TenantId, CreatedAtUtc);
CREATE INDEX FK_fn_tenancy_tenant_Package ON fn_tenancy_tenant (TenantPackageId);
CREATE INDEX IX_fn_tenancy_tenant_LogoFileId ON fn_tenancy_tenant (LogoFileId);
CREATE INDEX IX_fn_tenancy_tenant_entitlement_binding_Tenant ON fn_tenancy_tenant_entitlement_binding (TenantId, EntitlementId);
CREATE INDEX IX_fn_tenancy_tenant_subscription_TenantId ON fn_tenancy_tenant_subscription (TenantId);
CREATE INDEX IX_fn_webhooks_delivery_Pending ON fn_webhooks_delivery (Status, NextAttemptAtUtc, CreatedAtUtc);
CREATE INDEX IX_fn_webhooks_delivery_SubscriptionCreatedId ON fn_webhooks_delivery (SubscriptionId, CreatedAtUtc, Id);
CREATE INDEX IX_fn_webhooks_subscription_TenantEvent ON fn_webhooks_subscription (TenantId, EventType);
CREATE INDEX fk_fn_workflow_action_evidence_step ON fn_workflow_action_evidence (StepId);
CREATE INDEX fk_fn_workflow_action_evidence_todo ON fn_workflow_action_evidence (TodoId);
CREATE INDEX FK_fn_workflow_action_record_Step ON fn_workflow_action_record (StepId);
CREATE INDEX FK_fn_workflow_action_record_Todo ON fn_workflow_action_record (TodoId);
CREATE INDEX fk_fn_workflow_activation_binding_epoch ON fn_workflow_activation_binding (ExecutionEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_activation_binding_source ON fn_workflow_activation_binding (StepId, SourceEpochId);
CREATE INDEX fk_fn_workflow_activation_binding_step ON fn_workflow_activation_binding (StepId, InstanceId);
CREATE INDEX fk_fn_workflow_activity_result_instance ON fn_workflow_activity_result (InstanceId);
CREATE INDEX fk_fn_workflow_activity_work_epoch ON fn_workflow_activity_work (ExecutionEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_activity_work_resume_barrier ON fn_workflow_activity_work (ResumeBarrierId);
CREATE INDEX fk_fn_workflow_activity_work_return ON fn_workflow_activity_work (ReturnRoundId, InstanceId);
CREATE INDEX fk_fn_workflow_activity_work_route ON fn_workflow_activity_work (RouteDecisionId, InstanceId);
CREATE INDEX fk_fn_workflow_activity_work_source ON fn_workflow_activity_work (SourceStepId, InstanceId);
CREATE INDEX ix_fn_workflow_activity_work_due ON fn_workflow_activity_work (StatusKey, DueAtUtc, Id, InstanceId, LeaseExpiresAtUtc);
CREATE INDEX ix_fn_workflow_activity_work_epoch ON fn_workflow_activity_work (InstanceId, ExecutionEpochId, Id);
CREATE INDEX ix_fn_workflow_approval_group_instance_status ON fn_workflow_approval_group (InstanceId, StatusKey, StepId);
CREATE INDEX FK_fn_workflow_approval_slot_Instance ON fn_workflow_approval_slot (InstanceId);
CREATE INDEX ix_fn_workflow_approval_slot_group_decision ON fn_workflow_approval_slot (GroupId, DecisionKey, SequenceNo);
CREATE INDEX IX_fn_workflow_approval_slot_Step_Decision ON fn_workflow_approval_slot (StepId, DecisionKey, Id);
CREATE INDEX fk_fn_workflow_async_barrier_instance ON fn_workflow_async_barrier (InstanceId);
CREATE INDEX fk_fn_workflow_async_barrier_resume_work ON fn_workflow_async_barrier (ResumeWorkId);
CREATE INDEX ix_fn_workflow_async_barrier_due ON fn_workflow_async_barrier (StatusKey, DueAtUtc, Id);
CREATE INDEX ix_fn_workflow_async_barrier_instance ON fn_workflow_async_barrier (TenantScopeKey, InstanceId, CreatedAtUtc, Id);
CREATE INDEX ix_fn_workflow_business_cmd_compensation ON fn_workflow_business_cmd (CompensationRequested, UpdatedAtUtc, Id);
CREATE INDEX ix_fn_workflow_business_cmd_ready ON fn_workflow_business_cmd (StatusKey, UpdatedAtUtc, Id);
CREATE INDEX ix_fn_workflow_calendar_latest ON fn_workflow_calendar (Id, LatestVersionNumber);
CREATE INDEX ix_fn_workflow_calendar_scope_created ON fn_workflow_calendar (TenantScopeKey, CreatedAtUtc, Id);
CREATE INDEX FK_fn_workflow_cc_Step ON fn_workflow_cc (StepId);
CREATE INDEX ix_fn_workflow_claim_due ON fn_workflow_claim (StatusKey, DueAtUtc, Id);
CREATE INDEX ix_fn_workflow_claim_instance_status ON fn_workflow_claim (InstanceId, StatusKey);
CREATE INDEX ix_fn_workflow_claim_attempt_instance ON fn_workflow_claim_attempt (InstanceId, StatusKey);
CREATE INDEX fk_fn_workflow_claim_candidate_instance ON fn_workflow_claim_candidate (InstanceId);
CREATE INDEX ix_fn_workflow_claim_candidate_user_pool ON fn_workflow_claim_candidate (UserId, PoolId);
CREATE INDEX fk_fn_workflow_collaboration_admission_grant ON fn_workflow_collaboration_admission (GrantId);
CREATE INDEX ix_fn_workflow_collaboration_admission_pending ON fn_workflow_collaboration_admission (StatusKey, UpdatedAtUtc, Id);
CREATE INDEX fk_fn_workflow_collaboration_call_epoch ON fn_workflow_collaboration_call (Id, ExecutionEpochId);
CREATE INDEX fk_fn_workflow_collaboration_call_grant ON fn_workflow_collaboration_call (GrantId, TenantScopeKey);
CREATE INDEX fk_fn_workflow_collaboration_call_step ON fn_workflow_collaboration_call (Id, InstanceId);
CREATE INDEX ix_fn_workflow_collaboration_call_instance ON fn_workflow_collaboration_call (InstanceId, TenantScopeKey, StatusKey);
CREATE INDEX ix_fn_workflow_collaboration_call_preparing ON fn_workflow_collaboration_call (StatusKey, UpdatedAtUtc, Id);
CREATE INDEX ix_fn_workflow_collaboration_control_pending ON fn_workflow_collaboration_control (StatusKey, CreatedAtUtc, Id);
CREATE INDEX fk_fn_workflow_collaboration_delivery_call ON fn_workflow_collaboration_delivery (CallId, TenantScopeKey);
CREATE INDEX ix_fn_workflow_collaboration_delivery_pending ON fn_workflow_collaboration_delivery (StatusKey, ReceivedAtUtc, Id);
CREATE INDEX fk_fn_workflow_collaboration_grant_definition ON fn_workflow_collaboration_grant (SourceDefinitionId);
CREATE INDEX fk_fn_workflow_collaboration_grant_form ON fn_workflow_collaboration_grant (SourceFormVersionId);
CREATE INDEX fk_fn_workflow_collaboration_grant_target ON fn_workflow_collaboration_grant (TargetDefinitionVersionId);
CREATE INDEX ix_fn_workflow_collaboration_grant_source ON fn_workflow_collaboration_grant (SourceTenantScopeKey, SourceDefinitionId, CreatedAtUtc, Id);
CREATE INDEX ix_fn_workflow_collaboration_grant_target ON fn_workflow_collaboration_grant (TargetTenantScopeKey, StatusKey, CreatedAtUtc, Id);
CREATE INDEX ix_fn_workflow_collaboration_origin_call ON fn_workflow_collaboration_origin (CallId, TenantScopeKey);
CREATE INDEX ix_fn_workflow_collaboration_origin_root ON fn_workflow_collaboration_origin (RootInstanceId, TenantScopeKey);
CREATE INDEX fk_fn_workflow_connector_call_instance ON fn_workflow_connector_call (InstanceId);
CREATE INDEX ix_fn_workflow_connector_call_due ON fn_workflow_connector_call (StatusKey, DueAtUtc, Id);
CREATE INDEX ix_fn_workflow_connector_call_instance ON fn_workflow_connector_call (TenantScopeKey, InstanceId, CreatedAtUtc, Id);
CREATE INDEX fk_fn_workflow_connector_resolution_call ON fn_workflow_connector_resolution (CallId);
CREATE INDEX fk_fn_workflow_connector_resolution_instance ON fn_workflow_connector_resolution (InstanceId);
CREATE INDEX FK_fn_workflow_countersign_chain_Instance ON fn_workflow_countersign_chain (InstanceId);
CREATE INDEX FK_fn_workflow_countersign_chain_OriginTodo ON fn_workflow_countersign_chain (OriginTodoId);
CREATE INDEX FK_fn_workflow_countersign_chain_Step ON fn_workflow_countersign_chain (StepId);
CREATE INDEX IX_fn_workflow_countersign_item_Chain_Status ON fn_workflow_countersign_item (ChainId, StatusKey, SequenceNo);
CREATE INDEX FK_fn_workflow_definition_version_FormVersion ON fn_workflow_definition_version (FormVersionId);
CREATE INDEX fk_fn_workflow_delay_calendar_version ON fn_workflow_delay (CalendarVersionId);
CREATE INDEX fk_fn_workflow_delay_instance ON fn_workflow_delay (InstanceId);
CREATE INDEX ix_fn_workflow_delay_due ON fn_workflow_delay (StatusKey, DueAtUtc, Id);
CREATE INDEX FK_fn_workflow_domain_audit_Instance ON fn_workflow_domain_audit (InstanceId);
CREATE INDEX IX_fn_workflow_domain_audit_Resource ON fn_workflow_domain_audit (ResourceTypeKey, ResourceId, CreatedAtUtc);
CREATE INDEX fk_fn_workflow_execution_epoch_cause ON fn_workflow_execution_epoch (CauseStepId, InstanceId);
CREATE INDEX fk_fn_workflow_execution_epoch_parent ON fn_workflow_execution_epoch (ParentEpochId, InstanceId);
CREATE INDEX ix_fn_workflow_execution_epoch_instance ON fn_workflow_execution_epoch (InstanceId, TenantScopeKey, StatusKey, Id);
CREATE INDEX FK_fn_workflow_execution_log_Step ON fn_workflow_execution_log (StepId);
CREATE INDEX IX_fn_workflow_execution_log_Instance_Created ON fn_workflow_execution_log (InstanceId, CreatedAtUtc);
CREATE INDEX fk_fn_workflow_file_read_reference_call ON fn_workflow_file_read_reference (CallId);
CREATE INDEX fk_fn_workflow_file_read_reference_instance ON fn_workflow_file_read_reference (InstanceId);
CREATE INDEX ix_fn_workflow_file_read_reference_instance ON fn_workflow_file_read_reference (TenantScopeKey, InstanceId, CapabilityId);
CREATE INDEX fk_fn_workflow_fork_context_parent ON fn_workflow_fork_context (ParentParallelJoinId);
CREATE INDEX FK_fn_workflow_form_submission_FormVersion ON fn_workflow_form_submission (FormVersionId);
CREATE INDEX FK_fn_workflow_form_submission_attachment_Instance ON fn_workflow_form_submission_attachment (InstanceId);
CREATE INDEX ix_fn_workflow_form_submission_attachment_claim ON fn_workflow_form_submission_attachment (ClaimReferenceId, FileId, TenantScopeKey);
CREATE INDEX ix_fn_workflow_form_submission_attachment_file_owner ON fn_workflow_form_submission_attachment (FileId, TenantScopeKey, InstanceId, OwnerResourceId);
CREATE INDEX IX_fn_workflow_form_submission_attachment_FileId ON fn_workflow_form_submission_attachment (FileId);
CREATE INDEX IX_fn_workflow_form_submission_attachment_SubmissionId ON fn_workflow_form_submission_attachment (SubmissionId);
CREATE INDEX FK_fn_workflow_instance_DefinitionVersion ON fn_workflow_instance (DefinitionVersionId);
CREATE INDEX FK_fn_workflow_instance_FormVersion ON fn_workflow_instance (FormVersionId);
CREATE INDEX IX_fn_workflow_instance_Scope_StartedBy ON fn_workflow_instance (TenantScopeKey, StartedById, StartedAtUtc DESC, Id);
CREATE INDEX IX_fn_workflow_instance_Scope_Status ON fn_workflow_instance (TenantScopeKey, StatusKey, StartedAtUtc);
CREATE INDEX ix_fn_workflow_manual_reminder_step_time ON fn_workflow_manual_reminder (InstanceId, StepId, CreatedAtUtc);
CREATE INDEX fk_fn_workflow_parallel_branch_arrival_root_join ON fn_workflow_parallel_branch_arrival (ParallelJoinId, InstanceId);
CREATE INDEX fk_fn_workflow_parallel_branch_arrival_source ON fn_workflow_parallel_branch_arrival (SourceStepId, InstanceId);
CREATE INDEX fk_fn_workflow_parallel_join_epoch ON fn_workflow_parallel_join (ExecutionEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_parallel_join_fork_step ON fn_workflow_parallel_join (ForkStepId, InstanceId);
CREATE INDEX ix_fn_workflow_parallel_join_epoch ON fn_workflow_parallel_join (InstanceId, ExecutionEpochId, StatusKey, Id);
CREATE INDEX IX_fn_workflow_parallel_join_Instance_Status ON fn_workflow_parallel_join (InstanceId, StatusKey);
CREATE INDEX FK_fn_workflow_recovery_task_Instance ON fn_workflow_recovery_task (InstanceId);
CREATE INDEX FK_fn_workflow_recovery_task_Step ON fn_workflow_recovery_task (StepId);
CREATE INDEX IX_fn_workflow_recovery_task_Claim ON fn_workflow_recovery_task (StatusKey, NextAttemptAtUtc, CreatedAtUtc, Id);
CREATE INDEX fk_fn_workflow_region_frame_epoch ON fn_workflow_region_frame (ExecutionEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_region_frame_fork ON fn_workflow_region_frame (ParentForkActivationId, InstanceId);
CREATE INDEX fk_fn_workflow_region_frame_version ON fn_workflow_region_frame (InstanceId, DefinitionVersionId);
CREATE INDEX fk_fn_workflow_return_round_entry_epoch ON fn_workflow_return_round (EntrySourceEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_exit ON fn_workflow_return_round (ExitStepId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_exit_epoch ON fn_workflow_return_round (ExitSourceEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_fork ON fn_workflow_return_round (ParallelJoinId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_parent_epoch ON fn_workflow_return_round (ParentEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_source ON fn_workflow_return_round (SourceStepId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_source_fork ON fn_workflow_return_round (SourceParallelJoinId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_target ON fn_workflow_return_round (TargetStepId, InstanceId);
CREATE INDEX fk_fn_workflow_return_round_version ON fn_workflow_return_round (InstanceId, DefinitionVersionId);
CREATE INDEX fk_fn_workflow_route_decision_source_epoch ON fn_workflow_route_decision (ExecutionEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_route_decision_source_fork ON fn_workflow_route_decision (ParallelJoinId, InstanceId);
CREATE INDEX fk_fn_workflow_route_decision_target_epoch ON fn_workflow_route_decision (TargetEpochId, InstanceId);
CREATE INDEX fk_fn_workflow_route_decision_target_fork ON fn_workflow_route_decision (TargetParallelJoinId, InstanceId);
CREATE INDEX fk_fn_workflow_route_decision_version ON fn_workflow_route_decision (InstanceId, DefinitionVersionId);
CREATE INDEX fk_fn_workflow_route_resolution_route ON fn_workflow_route_resolution (RouteId, InstanceId);
CREATE INDEX ix_fn_workflow_sla_due ON fn_workflow_sla (StatusKey, DueAtUtc, Id);
CREATE INDEX ix_fn_workflow_sla_instance ON fn_workflow_sla (InstanceId, StatusKey);
CREATE INDEX fk_fn_workflow_step_epoch ON fn_workflow_step (ExecutionEpochId, InstanceId);
CREATE INDEX ix_fn_workflow_step_epoch ON fn_workflow_step (InstanceId, ExecutionEpochId, Id);
CREATE INDEX IX_fn_workflow_step_Instance_ExecutionSequence ON fn_workflow_step (InstanceId, ExecutionSequence, StatusKey);
CREATE INDEX IX_fn_workflow_step_Instance_Status ON fn_workflow_step (InstanceId, StatusKey);
CREATE INDEX IX_fn_workflow_step_ParallelJoin ON fn_workflow_step (ParallelJoinId);
CREATE INDEX fk_fn_workflow_step_cause_child ON fn_workflow_step_cause (StepId, InstanceId);
CREATE INDEX fk_fn_workflow_step_cause_parent ON fn_workflow_step_cause (ParentStepId, InstanceId);
CREATE INDEX fk_fn_workflow_subprocess_call_epoch ON fn_workflow_subprocess_call (Id, ExecutionEpochId);
CREATE INDEX fk_fn_workflow_subprocess_call_form ON fn_workflow_subprocess_call (ChildFormVersionId);
CREATE INDEX fk_fn_workflow_subprocess_call_version ON fn_workflow_subprocess_call (ChildDefinitionVersionId);
CREATE INDEX ix_fn_workflow_subprocess_call_pending ON fn_workflow_subprocess_call (StatusKey, UpdatedAtUtc, Id);
CREATE INDEX fk_fn_workflow_subprocess_choice_instance ON fn_workflow_subprocess_choice (InstanceId);
CREATE INDEX fk_fn_workflow_subprocess_item_instance ON fn_workflow_subprocess_item (InstanceId);
CREATE INDEX ix_fn_workflow_subprocess_ref_child ON fn_workflow_subprocess_ref (ChildVersionId, TenantScopeKey, ParentVersionId);
CREATE INDEX ix_fn_workflow_subprocess_set_instance ON fn_workflow_subprocess_set (InstanceId, TenantScopeKey, StatusKey);
CREATE INDEX fk_fn_workflow_subprocess_timeout_instance ON fn_workflow_subprocess_timeout (InstanceId);
CREATE INDEX ix_fn_workflow_task_instance_status ON fn_workflow_task (InstanceId, StatusKey);
CREATE INDEX fk_fn_workflow_task_member_instance ON fn_workflow_task_member (InstanceId);
CREATE INDEX ix_fn_workflow_task_member_status ON fn_workflow_task_member (TaskId, StatusKey, SequenceNo);
CREATE INDEX FK_fn_workflow_todo_Instance ON fn_workflow_todo (InstanceId);
CREATE INDEX IX_fn_workflow_todo_Assignee_Completed ON fn_workflow_todo (AssigneeUserId, StatusKey, CompletedAtUtc DESC, Id);
CREATE INDEX IX_fn_workflow_todo_Assignee_Status ON fn_workflow_todo (AssigneeUserId, StatusKey, ArrivedAtUtc);
CREATE INDEX IX_fn_workflow_todo_TimeoutScan ON fn_workflow_todo (StatusKey, NextTimeoutSignalAtUtc, Id);
CREATE INDEX fk_fn_workflow_todo_transfer_instance ON fn_workflow_todo_transfer (InstanceId);
CREATE INDEX fk_fn_workflow_todo_transfer_slot ON fn_workflow_todo_transfer (SlotId);
CREATE INDEX fk_fn_workflow_todo_transfer_step ON fn_workflow_todo_transfer (StepId);
CREATE INDEX ix_fn_workflow_todo_transfer_ballot ON fn_workflow_todo_transfer (VoteBallotId);
CREATE INDEX ix_fn_workflow_todo_transfer_claim_attempt ON fn_workflow_todo_transfer (ClaimAttemptId);
CREATE INDEX ix_fn_workflow_todo_transfer_task_member ON fn_workflow_todo_transfer (TaskMemberId);
CREATE INDEX fk_fn_workflow_todo_view_instance ON fn_workflow_todo_view (InstanceId);
CREATE INDEX fk_fn_workflow_vote_form_binding ON fn_workflow_vote (FormBindingId);
CREATE INDEX ix_fn_workflow_vote_deadline ON fn_workflow_vote (StatusKey, ClosesAtUtc, InstanceId);
CREATE INDEX ix_fn_workflow_vote_instance_status ON fn_workflow_vote (InstanceId, StatusKey);
CREATE INDEX fk_fn_workflow_vote_attachment_instance ON fn_workflow_vote_attachment (InstanceId);
CREATE INDEX ix_fn_workflow_vote_attachment_file ON fn_workflow_vote_attachment (TenantScopeKey, FileId, InstanceId);
CREATE INDEX ix_fn_workflow_vote_ballot_state ON fn_workflow_vote_ballot (InstanceId, VoteId, StatusKey);
CREATE INDEX ix_fn_workflow_vote_form_version ON fn_workflow_vote_form (BallotFormVersionId);
CREATE INDEX fk_fn_workflow_vote_view_ballot ON fn_workflow_vote_view (BallotId);
CREATE INDEX ix_fn_workflow_vote_view_ballot ON fn_workflow_vote_view (InstanceId, BallotId);
ALTER TABLE fn_ai_index_grant ADD CONSTRAINT FK_fn_ai_index_grant_KnowledgeBaseId FOREIGN KEY (KnowledgeBaseId) REFERENCES fn_ai_knowledge_base (Id);
ALTER TABLE fn_ai_index_grant ADD CONSTRAINT FK_fn_ai_index_grant_ModelConfigId FOREIGN KEY (ModelConfigId) REFERENCES fn_ai_model_config (Id);
ALTER TABLE fn_ai_index_grant_item ADD CONSTRAINT FK_fn_ai_index_grant_item_GrantId FOREIGN KEY (GrantId) REFERENCES fn_ai_index_grant (Id);
ALTER TABLE fn_ai_index_grant_item ADD CONSTRAINT FK_fn_ai_index_grant_item_TaskId FOREIGN KEY (TaskId) REFERENCES fn_ai_knowledge_index_task (Id);
ALTER TABLE fn_ai_knowledge_active_generation ADD CONSTRAINT FK_fn_ai_knowledge_active_generation_DocumentId FOREIGN KEY (DocumentId) REFERENCES fn_ai_knowledge_document (Id);
ALTER TABLE fn_ai_knowledge_active_generation ADD CONSTRAINT FK_fn_ai_knowledge_active_generation_IndexTaskId FOREIGN KEY (IndexTaskId) REFERENCES fn_ai_knowledge_index_task (Id);
ALTER TABLE fn_ai_knowledge_active_generation ADD CONSTRAINT FK_fn_ai_knowledge_active_generation_VersionId FOREIGN KEY (VersionId) REFERENCES fn_ai_knowledge_version (Id);
ALTER TABLE fn_ai_knowledge_answer_feedback ADD CONSTRAINT FK_fn_ai_knowledge_answer_feedback_MessageId FOREIGN KEY (MessageId) REFERENCES fn_ai_chat_message (Id) ON DELETE CASCADE;
ALTER TABLE fn_ai_knowledge_answer_review ADD CONSTRAINT FK_fn_ai_knowledge_answer_review_FeedbackId FOREIGN KEY (FeedbackId) REFERENCES fn_ai_knowledge_answer_feedback (Id) ON DELETE CASCADE;
ALTER TABLE fn_ai_knowledge_document ADD CONSTRAINT FK_fn_ai_knowledge_document_KnowledgeBase FOREIGN KEY (KnowledgeBaseId) REFERENCES fn_ai_knowledge_base (Id);
ALTER TABLE fn_ai_knowledge_document_manifest ADD CONSTRAINT FK_fn_ai_knowledge_document_manifest_Id FOREIGN KEY (Id) REFERENCES fn_ai_knowledge_index_task (Id);
ALTER TABLE fn_ai_knowledge_document_member ADD CONSTRAINT FK_fn_ai_knowledge_document_member_Document FOREIGN KEY (DocumentId) REFERENCES fn_ai_knowledge_document (Id);
ALTER TABLE fn_ai_knowledge_document_org ADD CONSTRAINT FK_fn_ai_knowledge_document_org_Document FOREIGN KEY (DocumentId) REFERENCES fn_ai_knowledge_document (Id);
ALTER TABLE fn_ai_knowledge_document_role ADD CONSTRAINT FK_fn_ai_knowledge_document_role_Document FOREIGN KEY (DocumentId) REFERENCES fn_ai_knowledge_document (Id);
ALTER TABLE fn_ai_knowledge_import ADD CONSTRAINT FK_fn_ai_knowledge_import_Document FOREIGN KEY (DocumentId) REFERENCES fn_ai_knowledge_document (Id);
ALTER TABLE fn_ai_knowledge_index_batch ADD CONSTRAINT FK_fn_ai_knowledge_index_batch_IndexTaskId FOREIGN KEY (IndexTaskId) REFERENCES fn_ai_knowledge_index_task (Id);
ALTER TABLE fn_ai_knowledge_index_session ADD CONSTRAINT FK_fn_ai_knowledge_index_session_IndexTaskId FOREIGN KEY (IndexTaskId) REFERENCES fn_ai_knowledge_index_task (Id);
ALTER TABLE fn_ai_knowledge_index_task ADD CONSTRAINT FK_fn_ai_knowledge_index_task_Document FOREIGN KEY (DocumentId) REFERENCES fn_ai_knowledge_document (Id);
ALTER TABLE fn_ai_knowledge_index_task ADD CONSTRAINT FK_fn_ai_knowledge_index_task_Version FOREIGN KEY (VersionId) REFERENCES fn_ai_knowledge_version (Id);
ALTER TABLE fn_ai_knowledge_index_vector ADD CONSTRAINT FK_fn_ai_knowledge_index_vector_Id FOREIGN KEY (Id) REFERENCES fn_ai_knowledge_index_batch (Id);
ALTER TABLE fn_ai_knowledge_member ADD CONSTRAINT FK_fn_ai_knowledge_member_KnowledgeBase FOREIGN KEY (KnowledgeBaseId) REFERENCES fn_ai_knowledge_base (Id);
ALTER TABLE fn_ai_knowledge_org ADD CONSTRAINT FK_fn_ai_knowledge_org_KnowledgeBase FOREIGN KEY (KnowledgeBaseId) REFERENCES fn_ai_knowledge_base (Id);
ALTER TABLE fn_ai_knowledge_role ADD CONSTRAINT FK_fn_ai_knowledge_role_KnowledgeBase FOREIGN KEY (KnowledgeBaseId) REFERENCES fn_ai_knowledge_base (Id);
ALTER TABLE fn_ai_knowledge_text_manifest ADD CONSTRAINT FK_fn_ai_knowledge_text_manifest_Id FOREIGN KEY (Id) REFERENCES fn_ai_knowledge_index_task (Id);
ALTER TABLE fn_ai_knowledge_version ADD CONSTRAINT FK_fn_ai_knowledge_version_Document FOREIGN KEY (DocumentId) REFERENCES fn_ai_knowledge_document (Id);
ALTER TABLE fn_ai_prompt ADD CONSTRAINT FK_fn_ai_prompt_ScopeKey_Id_ActiveVersionId FOREIGN KEY (ScopeKey, Id, ActiveVersionId) REFERENCES fn_ai_prompt_version (ScopeKey, PromptId, Id);
ALTER TABLE fn_ai_prompt_version ADD CONSTRAINT FK_fn_ai_prompt_version_ScopeKey_PromptId FOREIGN KEY (ScopeKey, PromptId) REFERENCES fn_ai_prompt (ScopeKey, Id);
ALTER TABLE fn_dataapproval_cmd_receipt ADD CONSTRAINT fk_fn_dataapproval_cmd_receipt_request FOREIGN KEY (RequestId) REFERENCES fn_dataapproval_request (Id);
ALTER TABLE fn_document_access_log ADD CONSTRAINT FK_fn_document_access_log_Item FOREIGN KEY (DocumentItemId) REFERENCES fn_document_item (Id);
ALTER TABLE fn_document_item ADD CONSTRAINT FK_fn_document_item_Category FOREIGN KEY (CategoryId) REFERENCES fn_document_category (Id);
ALTER TABLE fn_document_permission ADD CONSTRAINT FK_fn_document_permission_Document FOREIGN KEY (DocumentId) REFERENCES fn_document_item (Id) ON DELETE CASCADE;
ALTER TABLE fn_document_preview_task ADD CONSTRAINT FK_fn_document_preview_task_Item FOREIGN KEY (DocumentItemId) REFERENCES fn_document_item (Id);
ALTER TABLE fn_document_share ADD CONSTRAINT FK_fn_document_share_Document FOREIGN KEY (DocumentId) REFERENCES fn_document_item (Id) ON DELETE CASCADE;
ALTER TABLE fn_document_tag_assignment ADD CONSTRAINT FK_fn_document_tag_assignment_Item FOREIGN KEY (DocumentItemId) REFERENCES fn_document_item (Id);
ALTER TABLE fn_document_tag_assignment ADD CONSTRAINT FK_fn_document_tag_assignment_Tag FOREIGN KEY (TagId) REFERENCES fn_document_tag (Id);
ALTER TABLE fn_document_version ADD CONSTRAINT FK_fn_document_version_Item FOREIGN KEY (DocumentItemId) REFERENCES fn_document_item (Id);
ALTER TABLE fn_files_file_reference_claim ADD CONSTRAINT FK_fn_files_file_reference_claim_File FOREIGN KEY (FileId) REFERENCES fn_files_file (Id);
ALTER TABLE fn_identity_navigation ADD CONSTRAINT FK_fn_identity_navigation_Parent FOREIGN KEY (ParentId) REFERENCES fn_identity_navigation (Id);
ALTER TABLE fn_identity_oauth_user_link ADD CONSTRAINT FK_fn_identity_oauth_user_link_User FOREIGN KEY (UserId) REFERENCES fn_identity_user (Id);
ALTER TABLE fn_identity_oidc_application_session ADD CONSTRAINT FK_fn_identity_oidc_application_session_Application FOREIGN KEY (OidcApplicationId) REFERENCES fn_identity_oidc_application (Id);
ALTER TABLE fn_identity_oidc_application_session ADD CONSTRAINT FK_fn_identity_oidc_application_session_Center FOREIGN KEY (CenterSessionId) REFERENCES fn_identity_oidc_center_session (Id);
ALTER TABLE fn_identity_oidc_authorization ADD CONSTRAINT FK_fn_identity_oidc_authorization_Application FOREIGN KEY (ApplicationId) REFERENCES fn_identity_oidc_application (Id);
ALTER TABLE fn_identity_oidc_token ADD CONSTRAINT FK_fn_identity_oidc_token_Application FOREIGN KEY (ApplicationId) REFERENCES fn_identity_oidc_application (Id);
ALTER TABLE fn_identity_oidc_token ADD CONSTRAINT FK_fn_identity_oidc_token_Authorization FOREIGN KEY (AuthorizationId) REFERENCES fn_identity_oidc_authorization (Id);
ALTER TABLE fn_identity_open_access_client ADD CONSTRAINT FK_fn_identity_open_access_client_ApiKey FOREIGN KEY (ApiKeyId) REFERENCES fn_identity_api_key (Id);
ALTER TABLE fn_identity_refresh_session ADD CONSTRAINT FK_fn_identity_refresh_session_User FOREIGN KEY (UserId) REFERENCES fn_identity_user (Id);
ALTER TABLE fn_identity_registration_invitation ADD CONSTRAINT FK_fn_identity_registration_invitation_RegistrationWay FOREIGN KEY (RegistrationWayId) REFERENCES fn_identity_user_registration_way (Id);
ALTER TABLE fn_identity_role_data_scope_unit ADD CONSTRAINT FK_fn_identity_role_data_scope_unit_Role FOREIGN KEY (RoleId) REFERENCES fn_identity_role (Id);
ALTER TABLE fn_identity_role_field_grant ADD CONSTRAINT FK_fn_identity_role_field_grant_Role FOREIGN KEY (RoleId) REFERENCES fn_identity_role (Id);
ALTER TABLE fn_identity_role_permission ADD CONSTRAINT FK_fn_identity_role_permission_Role FOREIGN KEY (RoleId) REFERENCES fn_identity_role (Id);
ALTER TABLE fn_identity_user_mfa_recovery_code ADD CONSTRAINT FK_fn_identity_user_mfa_recovery_code_UserId FOREIGN KEY (UserId) REFERENCES fn_identity_user (Id);
ALTER TABLE fn_identity_user_profile ADD CONSTRAINT FK_fn_identity_user_profile_User FOREIGN KEY (UserId) REFERENCES fn_identity_user (Id);
ALTER TABLE fn_identity_user_registration_way ADD CONSTRAINT FK_fn_identity_user_registration_way_Role FOREIGN KEY (RoleId) REFERENCES fn_identity_role (Id);
ALTER TABLE fn_identity_user_role ADD CONSTRAINT FK_fn_identity_user_role_Role FOREIGN KEY (RoleId) REFERENCES fn_identity_role (Id);
ALTER TABLE fn_identity_user_role ADD CONSTRAINT FK_fn_identity_user_role_User FOREIGN KEY (UserId) REFERENCES fn_identity_user (Id);
ALTER TABLE fn_identity_user_totp ADD CONSTRAINT FK_fn_identity_user_totp_UserId FOREIGN KEY (UserId) REFERENCES fn_identity_user (Id);
ALTER TABLE fn_jobs_schedule ADD CONSTRAINT FK_fn_jobs_schedule_Definition FOREIGN KEY (JobDefinitionId) REFERENCES fn_jobs_definition (Id);
ALTER TABLE fn_mqtt_message ADD CONSTRAINT FK_fn_mqtt_message_Client FOREIGN KEY (ClientId) REFERENCES fn_mqtt_client (Id);
ALTER TABLE fn_notifications_announcement_read_receipt ADD CONSTRAINT FK_fn_notifications_announcement_read_receipt_Announcement FOREIGN KEY (AnnouncementId) REFERENCES fn_notifications_announcement (Id);
ALTER TABLE fn_notifications_announcement_target_organization ADD CONSTRAINT FK_fn_notif_ann_target_org_Announcement FOREIGN KEY (AnnouncementId) REFERENCES fn_notifications_announcement (Id);
ALTER TABLE fn_notifications_announcement_target_user ADD CONSTRAINT FK_fn_notifications_announcement_target_user_Announcement FOREIGN KEY (AnnouncementId) REFERENCES fn_notifications_announcement (Id);
ALTER TABLE fn_notifications_binding_version ADD CONSTRAINT FK_fn_notifications_binding_version_Binding FOREIGN KEY (BindingId) REFERENCES fn_notifications_binding (Id);
ALTER TABLE fn_notifications_delivery ADD CONSTRAINT FK_fn_notifications_delivery_BindingVersion FOREIGN KEY (BindingVersionId) REFERENCES fn_notifications_binding_version (Id);
ALTER TABLE fn_notifications_delivery ADD CONSTRAINT FK_fn_notifications_delivery_Intent FOREIGN KEY (IntentId) REFERENCES fn_notifications_intent (Id);
ALTER TABLE fn_notifications_delivery ADD CONSTRAINT FK_fn_notifications_delivery_ProfileVersion FOREIGN KEY (ProviderProfileVersionId) REFERENCES fn_notifications_provider_profile_version (Id);
ALTER TABLE fn_notifications_delivery ADD CONSTRAINT FK_fn_notifications_delivery_Recipient FOREIGN KEY (RecipientId) REFERENCES fn_notifications_recipient (Id);
ALTER TABLE fn_notifications_delivery_attempt ADD CONSTRAINT FK_fn_notifications_attempt_Delivery FOREIGN KEY (DeliveryId) REFERENCES fn_notifications_delivery (Id);
ALTER TABLE fn_notifications_domain_audit ADD CONSTRAINT FK_fn_notifications_domain_audit_Intent FOREIGN KEY (IntentId) REFERENCES fn_notifications_intent (Id);
ALTER TABLE fn_notifications_inbox_message ADD CONSTRAINT FK_fn_notifications_inbox_message_Intent FOREIGN KEY (IntentId) REFERENCES fn_notifications_intent (Id);
ALTER TABLE fn_notifications_intent ADD CONSTRAINT FK_fn_notifications_intent_BindingVersion FOREIGN KEY (BindingVersionId) REFERENCES fn_notifications_binding_version (Id);
ALTER TABLE fn_notifications_intent ADD CONSTRAINT FK_fn_notifications_intent_TemplateVersion FOREIGN KEY (TemplateVersionId) REFERENCES fn_notifications_template_version (Id);
ALTER TABLE fn_notifications_intent_attachment ADD CONSTRAINT FK_fn_notifications_intent_attachment_Intent FOREIGN KEY (IntentId) REFERENCES fn_notifications_intent (Id);
ALTER TABLE fn_notifications_provider_profile_version ADD CONSTRAINT FK_fn_notifications_profile_version_Profile FOREIGN KEY (ProfileId) REFERENCES fn_notifications_provider_profile (Id);
ALTER TABLE fn_notifications_quota_counter ADD CONSTRAINT FK_fn_notifications_quota_counter_Policy FOREIGN KEY (PolicyId) REFERENCES fn_notifications_quota_policy (Id);
ALTER TABLE fn_notifications_quota_reservation ADD CONSTRAINT FK_fn_notifications_quota_reservation_Delivery FOREIGN KEY (DeliveryId) REFERENCES fn_notifications_delivery (Id);
ALTER TABLE fn_notifications_quota_reservation ADD CONSTRAINT FK_fn_notifications_quota_reservation_Policy FOREIGN KEY (PolicyId) REFERENCES fn_notifications_quota_policy (Id);
ALTER TABLE fn_notifications_receipt ADD CONSTRAINT FK_fn_notifications_receipt_Delivery FOREIGN KEY (DeliveryId) REFERENCES fn_notifications_delivery (Id);
ALTER TABLE fn_notifications_recipient ADD CONSTRAINT FK_fn_notifications_recipient_Intent FOREIGN KEY (IntentId) REFERENCES fn_notifications_intent (Id);
ALTER TABLE fn_notifications_recipient_endpoint ADD CONSTRAINT FK_fn_notifications_endpoint_ProfileVersion FOREIGN KEY (ProviderProfileVersionId) REFERENCES fn_notifications_provider_profile_version (Id);
ALTER TABLE fn_notifications_recipient_endpoint_challenge ADD CONSTRAINT FK_fn_notifications_endpoint_challenge_Endpoint FOREIGN KEY (RecipientEndpointId) REFERENCES fn_notifications_recipient_endpoint (Id);
ALTER TABLE fn_notifications_template_version ADD CONSTRAINT FK_fn_notifications_template_version_Template FOREIGN KEY (TemplateId) REFERENCES fn_notifications_template (Id);
ALTER TABLE fn_organization_position ADD CONSTRAINT FK_fn_organization_position_PositionLevel FOREIGN KEY (PositionLevelId) REFERENCES fn_organization_position_level (Id);
ALTER TABLE fn_organization_position ADD CONSTRAINT FK_fn_organization_position_Unit FOREIGN KEY (UnitId) REFERENCES fn_organization_unit (Id);
ALTER TABLE fn_organization_reporting_line ADD CONSTRAINT fk_fn_organization_reporting_line_guard FOREIGN KEY (TenantId) REFERENCES fn_organization_reporting_guard (TenantId);
ALTER TABLE fn_organization_unit ADD CONSTRAINT FK_fn_organization_unit_Parent FOREIGN KEY (ParentId) REFERENCES fn_organization_unit (Id);
ALTER TABLE fn_organization_unit_leadership ADD CONSTRAINT fk_fn_organization_unit_leadership_unit FOREIGN KEY (Id) REFERENCES fn_organization_unit (Id) ON DELETE CASCADE;
ALTER TABLE fn_organization_user_position ADD CONSTRAINT FK_fn_organization_user_position_Position FOREIGN KEY (PositionId) REFERENCES fn_organization_position (Id);
ALTER TABLE fn_organization_user_unit ADD CONSTRAINT FK_fn_organization_user_unit_Unit FOREIGN KEY (UnitId) REFERENCES fn_organization_unit (Id);
ALTER TABLE fn_platform_backup_run ADD CONSTRAINT FK_fn_platform_backup_run_Task FOREIGN KEY (TaskId) REFERENCES fn_platform_backup_task (Id);
ALTER TABLE fn_platform_release_note_read ADD CONSTRAINT FK_fn_platform_release_note_read_ReleaseNote FOREIGN KEY (ReleaseNoteId) REFERENCES fn_platform_release_note (Id);
ALTER TABLE fn_regions_administrative_region ADD CONSTRAINT FK_fn_regions_administrative_region_Parent FOREIGN KEY (ParentId) REFERENCES fn_regions_administrative_region (Id);
ALTER TABLE fn_seed_run_item ADD CONSTRAINT FK_fn_seed_run_item_Run FOREIGN KEY (RunId) REFERENCES fn_seed_run (Id);
ALTER TABLE fn_serialnumbers_allocation ADD CONSTRAINT FK_fn_serialnumbers_allocation_Rule FOREIGN KEY (RuleId) REFERENCES fn_serialnumbers_rule (Id);
ALTER TABLE fn_serialnumbers_approval_cmd ADD CONSTRAINT fk_fn_serialnumbers_approval_cmd_rule FOREIGN KEY (RuleId) REFERENCES fn_serialnumbers_rule (Id);
ALTER TABLE fn_serialnumbers_counter ADD CONSTRAINT FK_fn_serialnumbers_counter_Rule FOREIGN KEY (RuleId) REFERENCES fn_serialnumbers_rule (Id);
ALTER TABLE fn_settings_dict_item ADD CONSTRAINT FK_fn_settings_dict_item_Type FOREIGN KEY (DictTypeId) REFERENCES fn_settings_dict_type (Id);
ALTER TABLE fn_tenancy_tenant ADD CONSTRAINT FK_fn_tenancy_tenant_Package FOREIGN KEY (TenantPackageId) REFERENCES fn_tenancy_tenant_package (Id);
ALTER TABLE fn_workflow_action_evidence ADD CONSTRAINT fk_fn_workflow_action_evidence_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_action_evidence ADD CONSTRAINT fk_fn_workflow_action_evidence_step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_action_evidence ADD CONSTRAINT fk_fn_workflow_action_evidence_todo FOREIGN KEY (TodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_action_record ADD CONSTRAINT FK_fn_workflow_action_record_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_action_record ADD CONSTRAINT FK_fn_workflow_action_record_Step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_action_record ADD CONSTRAINT FK_fn_workflow_action_record_Todo FOREIGN KEY (TodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_activation_binding ADD CONSTRAINT fk_fn_workflow_activation_binding_epoch FOREIGN KEY (ExecutionEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_activation_binding ADD CONSTRAINT fk_fn_workflow_activation_binding_source FOREIGN KEY (StepId, SourceEpochId) REFERENCES fn_workflow_step (Id, ExecutionEpochId);
ALTER TABLE fn_workflow_activation_binding ADD CONSTRAINT fk_fn_workflow_activation_binding_step FOREIGN KEY (StepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_activity_result ADD CONSTRAINT fk_fn_workflow_activity_result_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_activity_result ADD CONSTRAINT fk_fn_workflow_activity_result_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_activity_work ADD CONSTRAINT fk_fn_workflow_activity_work_epoch FOREIGN KEY (ExecutionEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_activity_work ADD CONSTRAINT fk_fn_workflow_activity_work_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_activity_work ADD CONSTRAINT fk_fn_workflow_activity_work_resume_barrier FOREIGN KEY (ResumeBarrierId) REFERENCES fn_workflow_async_barrier (Id);
ALTER TABLE fn_workflow_activity_work ADD CONSTRAINT fk_fn_workflow_activity_work_return FOREIGN KEY (ReturnRoundId, InstanceId) REFERENCES fn_workflow_return_round (Id, InstanceId);
ALTER TABLE fn_workflow_activity_work ADD CONSTRAINT fk_fn_workflow_activity_work_route FOREIGN KEY (RouteDecisionId, InstanceId) REFERENCES fn_workflow_route_decision (Id, InstanceId);
ALTER TABLE fn_workflow_activity_work ADD CONSTRAINT fk_fn_workflow_activity_work_source FOREIGN KEY (SourceStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_approval_group ADD CONSTRAINT fk_fn_workflow_approval_group_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_approval_group ADD CONSTRAINT fk_fn_workflow_approval_group_step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_approval_slot ADD CONSTRAINT fk_fn_workflow_approval_slot_group FOREIGN KEY (GroupId) REFERENCES fn_workflow_approval_group (Id);
ALTER TABLE fn_workflow_approval_slot ADD CONSTRAINT FK_fn_workflow_approval_slot_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_approval_slot ADD CONSTRAINT FK_fn_workflow_approval_slot_Step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_approval_slot ADD CONSTRAINT FK_fn_workflow_approval_slot_Todo FOREIGN KEY (TodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_async_barrier ADD CONSTRAINT fk_fn_workflow_async_barrier_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_async_barrier ADD CONSTRAINT fk_fn_workflow_async_barrier_resume_work FOREIGN KEY (ResumeWorkId) REFERENCES fn_workflow_activity_work (Id);
ALTER TABLE fn_workflow_async_barrier ADD CONSTRAINT fk_fn_workflow_async_barrier_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_branch_merge ADD CONSTRAINT fk_fn_workflow_branch_merge_join FOREIGN KEY (ParallelJoinId) REFERENCES fn_workflow_parallel_join (Id);
ALTER TABLE fn_workflow_branch_state ADD CONSTRAINT fk_fn_workflow_branch_state_join FOREIGN KEY (ParallelJoinId) REFERENCES fn_workflow_parallel_join (Id);
ALTER TABLE fn_workflow_business_cmd ADD CONSTRAINT fk_fn_workflow_business_cmd_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_business_cmd ADD CONSTRAINT fk_fn_workflow_business_cmd_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_calendar ADD CONSTRAINT fk_fn_workflow_calendar_latest FOREIGN KEY (Id, LatestVersionNumber) REFERENCES fn_workflow_calendar_version (CalendarId, VersionNumber);
ALTER TABLE fn_workflow_calendar_version ADD CONSTRAINT fk_fn_workflow_calendar_version_calendar FOREIGN KEY (CalendarId) REFERENCES fn_workflow_calendar (Id);
ALTER TABLE fn_workflow_cc ADD CONSTRAINT FK_fn_workflow_cc_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_cc ADD CONSTRAINT FK_fn_workflow_cc_Step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_claim ADD CONSTRAINT fk_fn_workflow_claim_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_claim ADD CONSTRAINT fk_fn_workflow_claim_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_claim ADD CONSTRAINT fk_fn_workflow_claim_todo FOREIGN KEY (CurrentTodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_claim_attempt ADD CONSTRAINT fk_fn_workflow_claim_attempt_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_claim_attempt ADD CONSTRAINT fk_fn_workflow_claim_attempt_pool FOREIGN KEY (PoolId) REFERENCES fn_workflow_claim (Id);
ALTER TABLE fn_workflow_claim_attempt ADD CONSTRAINT fk_fn_workflow_claim_attempt_todo FOREIGN KEY (TodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_claim_candidate ADD CONSTRAINT fk_fn_workflow_claim_candidate_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_claim_candidate ADD CONSTRAINT fk_fn_workflow_claim_candidate_pool FOREIGN KEY (PoolId) REFERENCES fn_workflow_claim (Id);
ALTER TABLE fn_workflow_collaboration_admission ADD CONSTRAINT fk_fn_workflow_collaboration_admission_grant FOREIGN KEY (GrantId) REFERENCES fn_workflow_collaboration_grant (Id);
ALTER TABLE fn_workflow_collaboration_call ADD CONSTRAINT fk_fn_workflow_collaboration_call_epoch FOREIGN KEY (Id, ExecutionEpochId) REFERENCES fn_workflow_step (Id, ExecutionEpochId);
ALTER TABLE fn_workflow_collaboration_call ADD CONSTRAINT fk_fn_workflow_collaboration_call_grant FOREIGN KEY (GrantId, TenantScopeKey) REFERENCES fn_workflow_collaboration_grant (Id, SourceTenantScopeKey);
ALTER TABLE fn_workflow_collaboration_call ADD CONSTRAINT fk_fn_workflow_collaboration_call_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_collaboration_call ADD CONSTRAINT fk_fn_workflow_collaboration_call_step FOREIGN KEY (Id, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_collaboration_control ADD CONSTRAINT fk_fn_workflow_collaboration_control_call FOREIGN KEY (CallId) REFERENCES fn_workflow_collaboration_admission (Id);
ALTER TABLE fn_workflow_collaboration_delivery ADD CONSTRAINT fk_fn_workflow_collaboration_delivery_call FOREIGN KEY (CallId, TenantScopeKey) REFERENCES fn_workflow_collaboration_call (Id, TenantScopeKey);
ALTER TABLE fn_workflow_collaboration_grant ADD CONSTRAINT fk_fn_workflow_collaboration_grant_definition FOREIGN KEY (SourceDefinitionId) REFERENCES fn_workflow_definition (Id);
ALTER TABLE fn_workflow_collaboration_grant ADD CONSTRAINT fk_fn_workflow_collaboration_grant_form FOREIGN KEY (SourceFormVersionId) REFERENCES fn_workflow_form_version (Id);
ALTER TABLE fn_workflow_collaboration_grant ADD CONSTRAINT fk_fn_workflow_collaboration_grant_target FOREIGN KEY (TargetDefinitionVersionId) REFERENCES fn_workflow_definition_version (Id);
ALTER TABLE fn_workflow_collaboration_grant_action ADD CONSTRAINT fk_fn_workflow_collaboration_grant_action_grant FOREIGN KEY (GrantId) REFERENCES fn_workflow_collaboration_grant (Id);
ALTER TABLE fn_workflow_collaboration_origin ADD CONSTRAINT fk_fn_workflow_collaboration_origin_call FOREIGN KEY (CallId) REFERENCES fn_workflow_collaboration_admission (Id);
ALTER TABLE fn_workflow_collaboration_origin ADD CONSTRAINT fk_fn_workflow_collaboration_origin_instance FOREIGN KEY (Id) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_collaboration_origin ADD CONSTRAINT fk_fn_workflow_collaboration_origin_root FOREIGN KEY (RootInstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_connector_attempt ADD CONSTRAINT fk_fn_workflow_connector_attempt_call FOREIGN KEY (CallId) REFERENCES fn_workflow_connector_call (Id);
ALTER TABLE fn_workflow_connector_call ADD CONSTRAINT fk_fn_workflow_connector_call_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_connector_call ADD CONSTRAINT fk_fn_workflow_connector_call_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_connector_resolution ADD CONSTRAINT fk_fn_workflow_connector_resolution_call FOREIGN KEY (CallId) REFERENCES fn_workflow_connector_call (Id);
ALTER TABLE fn_workflow_connector_resolution ADD CONSTRAINT fk_fn_workflow_connector_resolution_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_countersign_chain ADD CONSTRAINT FK_fn_workflow_countersign_chain_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_countersign_chain ADD CONSTRAINT FK_fn_workflow_countersign_chain_OriginTodo FOREIGN KEY (OriginTodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_countersign_chain ADD CONSTRAINT FK_fn_workflow_countersign_chain_Step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_countersign_item ADD CONSTRAINT FK_fn_workflow_countersign_item_Chain FOREIGN KEY (ChainId) REFERENCES fn_workflow_countersign_chain (Id);
ALTER TABLE fn_workflow_countersign_item ADD CONSTRAINT FK_fn_workflow_countersign_item_Todo FOREIGN KEY (TodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_definition_draft ADD CONSTRAINT FK_fn_workflow_definition_draft_Definition FOREIGN KEY (DefinitionId) REFERENCES fn_workflow_definition (Id);
ALTER TABLE fn_workflow_definition_version ADD CONSTRAINT FK_fn_workflow_definition_version_Definition FOREIGN KEY (DefinitionId) REFERENCES fn_workflow_definition (Id);
ALTER TABLE fn_workflow_definition_version ADD CONSTRAINT FK_fn_workflow_definition_version_FormVersion FOREIGN KEY (FormVersionId) REFERENCES fn_workflow_form_version (Id);
ALTER TABLE fn_workflow_delay ADD CONSTRAINT fk_fn_workflow_delay_calendar_version FOREIGN KEY (CalendarVersionId) REFERENCES fn_workflow_calendar_version (Id);
ALTER TABLE fn_workflow_delay ADD CONSTRAINT fk_fn_workflow_delay_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_delay ADD CONSTRAINT fk_fn_workflow_delay_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_domain_audit ADD CONSTRAINT FK_fn_workflow_domain_audit_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_exec_budget ADD CONSTRAINT fk_fn_workflow_exec_budget_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_execution_epoch ADD CONSTRAINT fk_fn_workflow_execution_epoch_cause FOREIGN KEY (CauseStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_execution_epoch ADD CONSTRAINT fk_fn_workflow_execution_epoch_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_execution_epoch ADD CONSTRAINT fk_fn_workflow_execution_epoch_parent FOREIGN KEY (ParentEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_execution_log ADD CONSTRAINT FK_fn_workflow_execution_log_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_execution_log ADD CONSTRAINT FK_fn_workflow_execution_log_Step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_file_read_reference ADD CONSTRAINT fk_fn_workflow_file_read_reference_attachment FOREIGN KEY (Id) REFERENCES fn_workflow_form_submission_attachment (Id);
ALTER TABLE fn_workflow_file_read_reference ADD CONSTRAINT fk_fn_workflow_file_read_reference_call FOREIGN KEY (CallId) REFERENCES fn_workflow_collaboration_admission (Id);
ALTER TABLE fn_workflow_file_read_reference ADD CONSTRAINT fk_fn_workflow_file_read_reference_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_fork_context ADD CONSTRAINT fk_fn_workflow_fork_context_join FOREIGN KEY (ParallelJoinId) REFERENCES fn_workflow_parallel_join (Id);
ALTER TABLE fn_workflow_fork_context ADD CONSTRAINT fk_fn_workflow_fork_context_parent FOREIGN KEY (ParentParallelJoinId) REFERENCES fn_workflow_parallel_join (Id);
ALTER TABLE fn_workflow_form_design_asset ADD CONSTRAINT fk_fn_workflow_form_design_asset_owner FOREIGN KEY (FormId) REFERENCES fn_workflow_form_definition (Id) ON DELETE CASCADE;
ALTER TABLE fn_workflow_form_design_snapshot ADD CONSTRAINT fk_fn_workflow_form_design_snapshot_owner FOREIGN KEY (FormVersionId) REFERENCES fn_workflow_form_version (Id) ON DELETE CASCADE;
ALTER TABLE fn_workflow_form_submission ADD CONSTRAINT FK_fn_workflow_form_submission_FormVersion FOREIGN KEY (FormVersionId) REFERENCES fn_workflow_form_version (Id);
ALTER TABLE fn_workflow_form_submission ADD CONSTRAINT FK_fn_workflow_form_submission_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_form_submission_attachment ADD CONSTRAINT FK_fn_workflow_form_submission_attachment_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_form_submission_attachment ADD CONSTRAINT FK_fn_workflow_form_submission_attachment_Submission FOREIGN KEY (SubmissionId) REFERENCES fn_workflow_form_submission (Id);
ALTER TABLE fn_workflow_form_version ADD CONSTRAINT FK_fn_workflow_form_version_Definition FOREIGN KEY (FormDefinitionId) REFERENCES fn_workflow_form_definition (Id);
ALTER TABLE fn_workflow_instance ADD CONSTRAINT FK_fn_workflow_instance_DefinitionVersion FOREIGN KEY (DefinitionVersionId) REFERENCES fn_workflow_definition_version (Id);
ALTER TABLE fn_workflow_instance ADD CONSTRAINT FK_fn_workflow_instance_FormVersion FOREIGN KEY (FormVersionId) REFERENCES fn_workflow_form_version (Id);
ALTER TABLE fn_workflow_manual_reminder ADD CONSTRAINT fk_fn_workflow_manual_reminder_action FOREIGN KEY (Id) REFERENCES fn_workflow_action_record (Id);
ALTER TABLE fn_workflow_manual_reminder ADD CONSTRAINT fk_fn_workflow_manual_reminder_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_manual_reminder ADD CONSTRAINT fk_fn_workflow_manual_reminder_step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_parallel_branch_arrival ADD CONSTRAINT FK_fn_workflow_parallel_branch_arrival_Join FOREIGN KEY (ParallelJoinId) REFERENCES fn_workflow_parallel_join (Id);
ALTER TABLE fn_workflow_parallel_branch_arrival ADD CONSTRAINT fk_fn_workflow_parallel_branch_arrival_root_join FOREIGN KEY (ParallelJoinId, InstanceId) REFERENCES fn_workflow_parallel_join (Id, InstanceId);
ALTER TABLE fn_workflow_parallel_branch_arrival ADD CONSTRAINT fk_fn_workflow_parallel_branch_arrival_source FOREIGN KEY (SourceStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_parallel_join ADD CONSTRAINT fk_fn_workflow_parallel_join_epoch FOREIGN KEY (ExecutionEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_parallel_join ADD CONSTRAINT fk_fn_workflow_parallel_join_fork_step FOREIGN KEY (ForkStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_parallel_join ADD CONSTRAINT FK_fn_workflow_parallel_join_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_recovery_task ADD CONSTRAINT FK_fn_workflow_recovery_task_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_recovery_task ADD CONSTRAINT FK_fn_workflow_recovery_task_Step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_region_frame ADD CONSTRAINT fk_fn_workflow_region_frame_epoch FOREIGN KEY (ExecutionEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_region_frame ADD CONSTRAINT fk_fn_workflow_region_frame_fork FOREIGN KEY (ParentForkActivationId, InstanceId) REFERENCES fn_workflow_parallel_join (Id, InstanceId);
ALTER TABLE fn_workflow_region_frame ADD CONSTRAINT fk_fn_workflow_region_frame_version FOREIGN KEY (InstanceId, DefinitionVersionId) REFERENCES fn_workflow_instance (Id, DefinitionVersionId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_entry_epoch FOREIGN KEY (EntrySourceEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_epoch FOREIGN KEY (Id, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_exit FOREIGN KEY (ExitStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_exit_epoch FOREIGN KEY (ExitSourceEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_fork FOREIGN KEY (ParallelJoinId, InstanceId) REFERENCES fn_workflow_parallel_join (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_parent_epoch FOREIGN KEY (ParentEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_source FOREIGN KEY (SourceStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_source_fork FOREIGN KEY (SourceParallelJoinId, InstanceId) REFERENCES fn_workflow_parallel_join (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_target FOREIGN KEY (TargetStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_return_round ADD CONSTRAINT fk_fn_workflow_return_round_version FOREIGN KEY (InstanceId, DefinitionVersionId) REFERENCES fn_workflow_instance (Id, DefinitionVersionId);
ALTER TABLE fn_workflow_route_decision ADD CONSTRAINT fk_fn_workflow_route_decision_source_epoch FOREIGN KEY (ExecutionEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_route_decision ADD CONSTRAINT fk_fn_workflow_route_decision_source_fork FOREIGN KEY (ParallelJoinId, InstanceId) REFERENCES fn_workflow_parallel_join (Id, InstanceId);
ALTER TABLE fn_workflow_route_decision ADD CONSTRAINT fk_fn_workflow_route_decision_step FOREIGN KEY (Id, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_route_decision ADD CONSTRAINT fk_fn_workflow_route_decision_target_epoch FOREIGN KEY (TargetEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_route_decision ADD CONSTRAINT fk_fn_workflow_route_decision_target_fork FOREIGN KEY (TargetParallelJoinId, InstanceId) REFERENCES fn_workflow_parallel_join (Id, InstanceId);
ALTER TABLE fn_workflow_route_decision ADD CONSTRAINT fk_fn_workflow_route_decision_version FOREIGN KEY (InstanceId, DefinitionVersionId) REFERENCES fn_workflow_instance (Id, DefinitionVersionId);
ALTER TABLE fn_workflow_route_resolution ADD CONSTRAINT fk_fn_workflow_route_resolution_route FOREIGN KEY (RouteId, InstanceId) REFERENCES fn_workflow_route_decision (Id, InstanceId);
ALTER TABLE fn_workflow_sla ADD CONSTRAINT fk_fn_workflow_sla_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_sla ADD CONSTRAINT fk_fn_workflow_sla_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_start_receipt ADD CONSTRAINT fk_fn_workflow_start_receipt_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_starter_selection ADD CONSTRAINT fk_fn_workflow_starter_selection_instance FOREIGN KEY (Id) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_step ADD CONSTRAINT fk_fn_workflow_step_epoch FOREIGN KEY (ExecutionEpochId, InstanceId) REFERENCES fn_workflow_execution_epoch (Id, InstanceId);
ALTER TABLE fn_workflow_step ADD CONSTRAINT FK_fn_workflow_step_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_step_cause ADD CONSTRAINT fk_fn_workflow_step_cause_child FOREIGN KEY (StepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_step_cause ADD CONSTRAINT fk_fn_workflow_step_cause_parent FOREIGN KEY (ParentStepId, InstanceId) REFERENCES fn_workflow_step (Id, InstanceId);
ALTER TABLE fn_workflow_subprocess_call ADD CONSTRAINT fk_fn_workflow_subprocess_call_epoch FOREIGN KEY (Id, ExecutionEpochId) REFERENCES fn_workflow_step (Id, ExecutionEpochId);
ALTER TABLE fn_workflow_subprocess_call ADD CONSTRAINT fk_fn_workflow_subprocess_call_form FOREIGN KEY (ChildFormVersionId) REFERENCES fn_workflow_form_version (Id);
ALTER TABLE fn_workflow_subprocess_call ADD CONSTRAINT fk_fn_workflow_subprocess_call_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_subprocess_call ADD CONSTRAINT fk_fn_workflow_subprocess_call_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_subprocess_call ADD CONSTRAINT fk_fn_workflow_subprocess_call_version FOREIGN KEY (ChildDefinitionVersionId) REFERENCES fn_workflow_definition_version (Id);
ALTER TABLE fn_workflow_subprocess_choice ADD CONSTRAINT fk_fn_workflow_subprocess_choice_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_subprocess_choice ADD CONSTRAINT fk_fn_workflow_subprocess_choice_item FOREIGN KEY (ItemId) REFERENCES fn_workflow_subprocess_item (Id);
ALTER TABLE fn_workflow_subprocess_choice ADD CONSTRAINT fk_fn_workflow_subprocess_choice_set FOREIGN KEY (CallId) REFERENCES fn_workflow_subprocess_set (CallId);
ALTER TABLE fn_workflow_subprocess_item ADD CONSTRAINT fk_fn_workflow_subprocess_item_call FOREIGN KEY (CallId) REFERENCES fn_workflow_subprocess_call (Id);
ALTER TABLE fn_workflow_subprocess_item ADD CONSTRAINT fk_fn_workflow_subprocess_item_child FOREIGN KEY (ChildInstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_subprocess_item ADD CONSTRAINT fk_fn_workflow_subprocess_item_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_subprocess_ref ADD CONSTRAINT fk_fn_workflow_subprocess_ref_child FOREIGN KEY (ChildVersionId) REFERENCES fn_workflow_definition_version (Id);
ALTER TABLE fn_workflow_subprocess_ref ADD CONSTRAINT fk_fn_workflow_subprocess_ref_parent FOREIGN KEY (ParentVersionId) REFERENCES fn_workflow_definition_version (Id);
ALTER TABLE fn_workflow_subprocess_set ADD CONSTRAINT fk_fn_workflow_subprocess_set_call FOREIGN KEY (CallId) REFERENCES fn_workflow_subprocess_call (Id);
ALTER TABLE fn_workflow_subprocess_set ADD CONSTRAINT fk_fn_workflow_subprocess_set_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_subprocess_timeout ADD CONSTRAINT fk_fn_workflow_subprocess_timeout_call FOREIGN KEY (CallId) REFERENCES fn_workflow_subprocess_call (Id);
ALTER TABLE fn_workflow_subprocess_timeout ADD CONSTRAINT fk_fn_workflow_subprocess_timeout_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_task ADD CONSTRAINT fk_fn_workflow_task_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_task ADD CONSTRAINT fk_fn_workflow_task_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_task_member ADD CONSTRAINT fk_fn_workflow_task_member_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_task_member ADD CONSTRAINT fk_fn_workflow_task_member_task FOREIGN KEY (TaskId) REFERENCES fn_workflow_task (Id);
ALTER TABLE fn_workflow_task_member ADD CONSTRAINT fk_fn_workflow_task_member_todo FOREIGN KEY (TodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_todo ADD CONSTRAINT FK_fn_workflow_todo_Instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_todo ADD CONSTRAINT FK_fn_workflow_todo_Step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_ballot FOREIGN KEY (VoteBallotId) REFERENCES fn_workflow_vote_ballot (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_claim_attempt FOREIGN KEY (ClaimAttemptId) REFERENCES fn_workflow_claim_attempt (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_from FOREIGN KEY (FromTodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_origin FOREIGN KEY (OriginTodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_slot FOREIGN KEY (SlotId) REFERENCES fn_workflow_approval_slot (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_step FOREIGN KEY (StepId) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_task_member FOREIGN KEY (TaskMemberId) REFERENCES fn_workflow_task_member (Id);
ALTER TABLE fn_workflow_todo_transfer ADD CONSTRAINT fk_fn_workflow_todo_transfer_to FOREIGN KEY (ToTodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_todo_view ADD CONSTRAINT fk_fn_workflow_todo_view_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_todo_view ADD CONSTRAINT fk_fn_workflow_todo_view_todo FOREIGN KEY (Id) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_vote ADD CONSTRAINT fk_fn_workflow_vote_form_binding FOREIGN KEY (FormBindingId) REFERENCES fn_workflow_vote_form (Id);
ALTER TABLE fn_workflow_vote ADD CONSTRAINT fk_fn_workflow_vote_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_vote ADD CONSTRAINT fk_fn_workflow_vote_step FOREIGN KEY (Id) REFERENCES fn_workflow_step (Id);
ALTER TABLE fn_workflow_vote_attachment ADD CONSTRAINT fk_fn_workflow_vote_attachment_ballot FOREIGN KEY (BallotId) REFERENCES fn_workflow_vote_ballot (Id);
ALTER TABLE fn_workflow_vote_attachment ADD CONSTRAINT fk_fn_workflow_vote_attachment_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_vote_ballot ADD CONSTRAINT fk_fn_workflow_vote_ballot_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_vote_ballot ADD CONSTRAINT fk_fn_workflow_vote_ballot_todo FOREIGN KEY (TodoId) REFERENCES fn_workflow_todo (Id);
ALTER TABLE fn_workflow_vote_ballot ADD CONSTRAINT fk_fn_workflow_vote_ballot_vote FOREIGN KEY (VoteId) REFERENCES fn_workflow_vote (Id);
ALTER TABLE fn_workflow_vote_form ADD CONSTRAINT fk_fn_workflow_vote_form_ballot_form_version FOREIGN KEY (BallotFormVersionId) REFERENCES fn_workflow_form_version (Id);
ALTER TABLE fn_workflow_vote_form ADD CONSTRAINT fk_fn_workflow_vote_form_definition_version FOREIGN KEY (DefinitionVersionId) REFERENCES fn_workflow_definition_version (Id) ON DELETE CASCADE;
ALTER TABLE fn_workflow_vote_view ADD CONSTRAINT fk_fn_workflow_vote_view_ballot FOREIGN KEY (BallotId) REFERENCES fn_workflow_vote_ballot (Id);
ALTER TABLE fn_workflow_vote_view ADD CONSTRAINT fk_fn_workflow_vote_view_instance FOREIGN KEY (InstanceId) REFERENCES fn_workflow_instance (Id);
ALTER TABLE fn_workflow_vote_view ADD CONSTRAINT fk_fn_workflow_vote_view_step FOREIGN KEY (Id) REFERENCES fn_workflow_todo (Id);
COMMENT ON COLUMN fn_ai_agent_approval.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_agent_approval.ScopeKey IS '可信范围';
COMMENT ON COLUMN fn_ai_agent_approval.TenantId IS '租户标识';
COMMENT ON COLUMN fn_ai_agent_approval.RunId IS '所属运行';
COMMENT ON COLUMN fn_ai_agent_approval.OperationId IS '工具操作幂等键';
COMMENT ON COLUMN fn_ai_agent_approval.SessionId IS '绑定会话';
COMMENT ON COLUMN fn_ai_agent_approval.ToolName IS '工具名';
COMMENT ON COLUMN fn_ai_agent_approval.ToolVersion IS '工具版本';
COMMENT ON COLUMN fn_ai_agent_approval.ArgumentsHash IS '参数摘要';
COMMENT ON COLUMN fn_ai_agent_approval.ArgumentsProtected IS '受保护参数 JSON';
COMMENT ON COLUMN fn_ai_agent_approval.PolicyVersion IS '策略版本';
COMMENT ON COLUMN fn_ai_agent_approval.PresentationJson IS '可读展示 JSON';
COMMENT ON COLUMN fn_ai_agent_approval.RequestedBy IS '发起人';
COMMENT ON COLUMN fn_ai_agent_approval.ApproverId IS '审批人';
COMMENT ON COLUMN fn_ai_agent_approval.DecisionKey IS '决策键';
COMMENT ON COLUMN fn_ai_agent_approval.ExpiresAtUtc IS '过期 UTC';
COMMENT ON COLUMN fn_ai_agent_approval.ConsumedAtUtc IS '消费 UTC';
COMMENT ON COLUMN fn_ai_agent_approval.Version IS '乐观版本';
COMMENT ON COLUMN fn_ai_agent_approval.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_ai_agent_approval.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_ai_agent_approval IS '人工智能 Agent 审批表';
COMMENT ON COLUMN fn_ai_agent_checkpoint.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_agent_checkpoint.RunId IS '所属运行';
COMMENT ON COLUMN fn_ai_agent_checkpoint.Sequence IS '检查点序号';
COMMENT ON COLUMN fn_ai_agent_checkpoint.FormatVersion IS '载荷格式版本';
COMMENT ON COLUMN fn_ai_agent_checkpoint.FrameworkVersion IS '框架版本';
COMMENT ON COLUMN fn_ai_agent_checkpoint.DefinitionVersion IS '定义版本';
COMMENT ON COLUMN fn_ai_agent_checkpoint.PayloadProtected IS '受保护检查点载荷';
COMMENT ON COLUMN fn_ai_agent_checkpoint.Checksum IS '载荷校验和';
COMMENT ON COLUMN fn_ai_agent_checkpoint.CreatedAtUtc IS '创建 UTC';
COMMENT ON TABLE fn_ai_agent_checkpoint IS '人工智能 Agent 检查点表';
COMMENT ON COLUMN fn_ai_agent_delegation.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_agent_delegation.ScopeKey IS '可信范围';
COMMENT ON COLUMN fn_ai_agent_delegation.TenantId IS '租户标识';
COMMENT ON COLUMN fn_ai_agent_delegation.GrantorUserId IS '委托人';
COMMENT ON COLUMN fn_ai_agent_delegation.GranteeUserId IS '被委托人';
COMMENT ON COLUMN fn_ai_agent_delegation.ToolName IS '限定工具';
COMMENT ON COLUMN fn_ai_agent_delegation.PermissionCode IS '限定权限';
COMMENT ON COLUMN fn_ai_agent_delegation.ExpiresAtUtc IS '过期 UTC';
COMMENT ON COLUMN fn_ai_agent_delegation.RevokedAtUtc IS '撤销 UTC';
COMMENT ON COLUMN fn_ai_agent_delegation.Version IS '乐观版本';
COMMENT ON COLUMN fn_ai_agent_delegation.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_ai_agent_delegation.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_ai_agent_delegation IS '人工智能 Agent 委托表';
COMMENT ON COLUMN fn_ai_agent_event.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_agent_event.RunId IS '所属运行';
COMMENT ON COLUMN fn_ai_agent_event.Sequence IS '事件序号';
COMMENT ON COLUMN fn_ai_agent_event.EventType IS '事件类型';
COMMENT ON COLUMN fn_ai_agent_event.PayloadVersion IS '载荷版本';
COMMENT ON COLUMN fn_ai_agent_event.Payload IS '受控事件载荷';
COMMENT ON COLUMN fn_ai_agent_event.CreatedAtUtc IS '创建 UTC';
COMMENT ON TABLE fn_ai_agent_event IS '人工智能 Agent 事件表';
COMMENT ON COLUMN fn_ai_agent_run.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_agent_run.ScopeKey IS '可信租户 UUID 或 host';
COMMENT ON COLUMN fn_ai_agent_run.TenantId IS '租户标识';
COMMENT ON COLUMN fn_ai_agent_run.ActorUserId IS '发起用户';
COMMENT ON COLUMN fn_ai_agent_run.SessionId IS '绑定会话';
COMMENT ON COLUMN fn_ai_agent_run.ClientRequestId IS '客户端幂等键';
COMMENT ON COLUMN fn_ai_agent_run.RequestHash IS '完整请求摘要';
COMMENT ON COLUMN fn_ai_agent_run.DefinitionKey IS 'Agent 定义键';
COMMENT ON COLUMN fn_ai_agent_run.DefinitionVersion IS 'Agent 定义版本';
COMMENT ON COLUMN fn_ai_agent_run.AuthorizationBindingId IS '授权绑定标识';
COMMENT ON COLUMN fn_ai_agent_run.SecurityStamp IS '冻结安全戳';
COMMENT ON COLUMN fn_ai_agent_run.ActorScope IS '冻结 Actor 作用域';
COMMENT ON COLUMN fn_ai_agent_run.EffectiveScope IS '冻结有效作用域';
COMMENT ON COLUMN fn_ai_agent_run.StatusKey IS '运行状态';
COMMENT ON COLUMN fn_ai_agent_run.BudgetJson IS '冻结预算 JSON';
COMMENT ON COLUMN fn_ai_agent_run.DeadlineAtUtc IS '运行截止 UTC';
COMMENT ON COLUMN fn_ai_agent_run.Version IS '乐观版本';
COMMENT ON COLUMN fn_ai_agent_run.LeaseOwner IS '租约持有者';
COMMENT ON COLUMN fn_ai_agent_run.LeaseEpoch IS '租约代次';
COMMENT ON COLUMN fn_ai_agent_run.LeaseExpiresAtUtc IS '租约到期 UTC';
COMMENT ON COLUMN fn_ai_agent_run.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_ai_agent_run.UpdatedAtUtc IS '更新 UTC';
COMMENT ON COLUMN fn_ai_agent_run.TraceParent IS '运行创建时的 W3C 上下文；仅作恢复追踪链接';
COMMENT ON TABLE fn_ai_agent_run IS '人工智能 Agent 持久运行表';
COMMENT ON COLUMN fn_ai_agent_step.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_agent_step.RunId IS '所属运行';
COMMENT ON COLUMN fn_ai_agent_step.StepKey IS '步骤键';
COMMENT ON COLUMN fn_ai_agent_step.Attempt IS '尝试序号';
COMMENT ON COLUMN fn_ai_agent_step.OperationId IS '操作幂等标识';
COMMENT ON COLUMN fn_ai_agent_step.StatusKey IS '步骤状态';
COMMENT ON COLUMN fn_ai_agent_step.ModelConfigVersion IS '模型配置版本';
COMMENT ON COLUMN fn_ai_agent_step.ToolVersion IS '工具版本';
COMMENT ON COLUMN fn_ai_agent_step.PriceVersionId IS '价格版本';
COMMENT ON COLUMN fn_ai_agent_step.InputTokens IS '输入 Token';
COMMENT ON COLUMN fn_ai_agent_step.OutputTokens IS '输出 Token';
COMMENT ON COLUMN fn_ai_agent_step.Cost IS '步骤费用';
COMMENT ON COLUMN fn_ai_agent_step.Currency IS '币种';
COMMENT ON COLUMN fn_ai_agent_step.TraceId IS '跟踪标识';
COMMENT ON COLUMN fn_ai_agent_step.ArgumentDigest IS '参数摘要';
COMMENT ON COLUMN fn_ai_agent_step.ErrorCode IS '错误码';
COMMENT ON COLUMN fn_ai_agent_step.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_ai_agent_step.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_ai_agent_step IS '人工智能 Agent 步骤表';
COMMENT ON COLUMN fn_ai_agent_tool_call.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_agent_tool_call.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_ai_agent_tool_call.ActorUserId IS '操作者用户标识';
COMMENT ON COLUMN fn_ai_agent_tool_call.ToolName IS '工具名称';
COMMENT ON COLUMN fn_ai_agent_tool_call.PermissionCode IS '权限码';
COMMENT ON COLUMN fn_ai_agent_tool_call.StatusKey IS '状态键';
COMMENT ON COLUMN fn_ai_agent_tool_call.DurationMs IS '耗时(毫秒)';
COMMENT ON COLUMN fn_ai_agent_tool_call.InputSummary IS '输入摘要';
COMMENT ON COLUMN fn_ai_agent_tool_call.OutputSummary IS '输出摘要';
COMMENT ON COLUMN fn_ai_agent_tool_call.ErrorCode IS '错误码';
COMMENT ON COLUMN fn_ai_agent_tool_call.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_ai_agent_tool_call.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ai_agent_tool_call.RunId IS '所属运行';
COMMENT ON COLUMN fn_ai_agent_tool_call.StepId IS '步骤标识';
COMMENT ON COLUMN fn_ai_agent_tool_call.ArgumentsHash IS '参数摘要';
COMMENT ON COLUMN fn_ai_agent_tool_call.ApprovalId IS '审批引用';
COMMENT ON COLUMN fn_ai_agent_tool_call.ReceiptId IS '业务回执引用';
COMMENT ON COLUMN fn_ai_agent_tool_call.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_ai_agent_tool_call IS '人工智能智能体工具调用表';
COMMENT ON COLUMN fn_ai_agent_worker_instance.InstanceId IS '实例标识';
COMMENT ON COLUMN fn_ai_agent_worker_instance.WorkerRole IS 'Worker 角色键';
COMMENT ON COLUMN fn_ai_agent_worker_instance.RuntimeVersion IS '运行时版本';
COMMENT ON COLUMN fn_ai_agent_worker_instance.HostProfile IS '宿主标识';
COMMENT ON COLUMN fn_ai_agent_worker_instance.StartedAtUtc IS '启动 UTC';
COMMENT ON COLUMN fn_ai_agent_worker_instance.LastHeartbeatAtUtc IS '最近心跳 UTC';
COMMENT ON TABLE fn_ai_agent_worker_instance IS '人工智能 Agent Worker 实例表';
COMMENT ON COLUMN fn_ai_budget_scope.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_budget_scope.ScopeKey IS '可信租户 UUID 或 host';
COMMENT ON TABLE fn_ai_budget_scope IS '人工智能预算作用域表';
COMMENT ON COLUMN fn_ai_chat_message.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_chat_message.SessionId IS '会话标识';
COMMENT ON COLUMN fn_ai_chat_message.RoleKey IS '角色键';
COMMENT ON COLUMN fn_ai_chat_message.Content IS '内容';
COMMENT ON COLUMN fn_ai_chat_message.StatusKey IS '状态键';
COMMENT ON COLUMN fn_ai_chat_message.PromptTokens IS '提示 Token 数';
COMMENT ON COLUMN fn_ai_chat_message.CompletionTokens IS '补全 Token 数';
COMMENT ON COLUMN fn_ai_chat_message.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ai_chat_message.IsKnowledgeAnswer IS '是否携带知识来源依赖';
COMMENT ON COLUMN fn_ai_chat_message.KnowledgeLineage IS '绑定答案消息及可信范围的版本化完整来源依赖';
COMMENT ON TABLE fn_ai_chat_message IS '人工智能对话消息表';
COMMENT ON COLUMN fn_ai_chat_session.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_chat_session.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_ai_chat_session.OwnerUserId IS '所有者用户标识';
COMMENT ON COLUMN fn_ai_chat_session.ModelConfigId IS '模型配置标识';
COMMENT ON COLUMN fn_ai_chat_session.ModelName IS '模型名称';
COMMENT ON COLUMN fn_ai_chat_session.Title IS '标题';
COMMENT ON COLUMN fn_ai_chat_session.MessageCount IS '消息数量';
COMMENT ON COLUMN fn_ai_chat_session.LastMessageAtUtc IS 'Last Message At(UTC)';
COMMENT ON COLUMN fn_ai_chat_session.IsGenerating IS '是否正在生成';
COMMENT ON COLUMN fn_ai_chat_session.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ai_chat_session.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_ai_chat_session.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_ai_chat_session.GenerationId IS '当前生成所有权标识';
COMMENT ON COLUMN fn_ai_chat_session.GenerationExpiresAtUtc IS '生成租约到期时间 UTC';
COMMENT ON COLUMN fn_ai_chat_session.GenerationCancellationRequested IS '跨实例取消请求标志';
COMMENT ON TABLE fn_ai_chat_session IS '人工智能对话会话表';
COMMENT ON COLUMN fn_ai_index_grant.Id IS '授权逻辑主键';
COMMENT ON COLUMN fn_ai_index_grant.TenantId IS '可信租户；宿主为空';
COMMENT ON COLUMN fn_ai_index_grant.KnowledgeBaseId IS '本模块知识库标识';
COMMENT ON COLUMN fn_ai_index_grant.OwnerUserId IS '原授权所有者标识';
COMMENT ON COLUMN fn_ai_index_grant.ClientRequestId IS '所有者在知识库内的幂等键';
COMMENT ON COLUMN fn_ai_index_grant.KnowledgeBaseVersion IS '冻结的知识库及模型批准修订';
COMMENT ON COLUMN fn_ai_index_grant.ModelConfigId IS '原批准向量模型配置';
COMMENT ON COLUMN fn_ai_index_grant.ModelConfigVersion IS '原批准模型配置修订';
COMMENT ON COLUMN fn_ai_index_grant.SessionJson IS '冻结原交互会话绑定；不包含访问令牌且不可替换';
COMMENT ON COLUMN fn_ai_index_grant.ExpiresAtUtc IS '原授权到期时间 UTC；不得隐式延长';
COMMENT ON COLUMN fn_ai_index_grant.DocumentLimit IS '最多准入任务数；失败及未知不返还';
COMMENT ON COLUMN fn_ai_index_grant.AdmittedDocuments IS '已消耗的任务准入次数';
COMMENT ON COLUMN fn_ai_index_grant.InputTokenLimitPerDocument IS '每任务累计输入预留上限；不是费用硬限';
COMMENT ON COLUMN fn_ai_index_grant.IsRevoked IS '是否已由原所有者明确撤销';
COMMENT ON COLUMN fn_ai_index_grant.Version IS '准入和撤销共享并发修订';
COMMENT ON COLUMN fn_ai_index_grant.CreatedAtUtc IS '授权创建时间 UTC';
COMMENT ON TABLE fn_ai_index_grant IS '所有者原会话的有界增量收费授权；默认关闭且不可接管';
COMMENT ON COLUMN fn_ai_index_grant_item.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_index_grant_item.TenantId IS '与原授权一致的可信租户；宿主为空';
COMMENT ON COLUMN fn_ai_index_grant_item.GrantId IS '原增量收费授权标识';
COMMENT ON COLUMN fn_ai_index_grant_item.TaskId IS '唯一原索引任务标识；禁止接管其他代次';
COMMENT ON COLUMN fn_ai_index_grant_item.LastBatchOrdinal IS '已顺序预留的最后批次序号；初始为负一';
COMMENT ON COLUMN fn_ai_index_grant_item.ReservedInputTokens IS '本任务已消耗的输入预留总量；不因未知或失败返还';
COMMENT ON TABLE fn_ai_index_grant_item IS '增量授权与原索引任务的不可替换绑定及累计输入预留';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.DocumentId IS '唯一所属文档标识';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.IndexTaskId IS '唯一已完成索引任务标识';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.VersionId IS '来源版本标识';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.PlanHash IS '完整文本计划 SHA256 摘要';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.ManifestHash IS '原始清单字节 SHA256 摘要';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.ReceiptHash IS '完整回执 JSON 字节 SHA256 摘要';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.ReceiptJson IS '无正文的完整有界批次回执';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.LeaseToken IS '原完成租约标识，仅用于内部重试';
COMMENT ON COLUMN fn_ai_knowledge_active_generation.ActivatedAtUtc IS '激活时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_active_generation IS '知识库文档当前完整活动代次及原完成回执';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.Id IS '反馈逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.TenantId IS '可信租户；宿主为空';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.SessionId IS '本人会话标识';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.MessageId IS '实际已完成知识答案标识';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.ActorUserId IS '提交用户标识';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.RatingKey IS '固定评价机器码';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.ReasonKey IS '固定原因机器码';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.CitationIdsJson IS '实际答案引用标识数组';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.LineageHash IS '完整答案依赖 SHA256 摘要';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.StatusKey IS '待审核或已撤回状态';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.Version IS '乐观并发版本';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_answer_feedback.UpdatedAtUtc IS '更新时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_answer_feedback IS '本人知识答案未审核反馈；撤回清空载荷，删除消息级联清理';
COMMENT ON COLUMN fn_ai_knowledge_answer_observation.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_answer_observation.TenantId IS '可信租户，Host为空';
COMMENT ON COLUMN fn_ai_knowledge_answer_observation.KnowledgeBaseIdsJson IS '服务器捕获的候选知识库身份，最多八项';
COMMENT ON COLUMN fn_ai_knowledge_answer_observation.Refused IS '实际受限回答协议的拒答标记';
COMMENT ON COLUMN fn_ai_knowledge_answer_observation.DurationMs IS '实际收费知识流水线毫秒，未观测为空';
COMMENT ON COLUMN fn_ai_knowledge_answer_observation.CreatedAtUtc IS '记录创建 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_answer_observation IS '实际知识回答结果分类及单调时钟观测，不保存问题或答案';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.Id IS '审核逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.TenantId IS '可信租户；宿主为空';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.FeedbackId IS '同模块反馈标识';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.FeedbackVersion IS '本次审核的反馈版本';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.LineageHash IS '本次审核的完整来源摘要';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.ReviewerUserId IS '独立评审者标识';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.DecisionKey IS '固定批准或拒绝机器码';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.Version IS '单调递增审核并发版本';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_answer_review.UpdatedAtUtc IS '更新时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_answer_review IS '独立反馈标签审核；绑定反馈版本与来源，删除反馈级联清理';
COMMENT ON COLUMN fn_ai_knowledge_base.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_base.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_ai_knowledge_base.OwnerUserId IS '知识库所有者标识';
COMMENT ON COLUMN fn_ai_knowledge_base.Name IS '知识库名称';
COMMENT ON COLUMN fn_ai_knowledge_base.Description IS '知识库描述';
COMMENT ON COLUMN fn_ai_knowledge_base.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_ai_knowledge_base.DataClassification IS '数据分类机器码';
COMMENT ON COLUMN fn_ai_knowledge_base.EmbeddingModelConfigId IS '获批向量模型配置标识';
COMMENT ON COLUMN fn_ai_knowledge_base.EmbeddingModelVersion IS '获批向量模型配置版本';
COMMENT ON COLUMN fn_ai_knowledge_base.GenerationModelConfigId IS '获批生成模型配置标识';
COMMENT ON COLUMN fn_ai_knowledge_base.GenerationModelVersion IS '获批生成模型配置版本';
COMMENT ON COLUMN fn_ai_knowledge_base.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ai_knowledge_base.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_ai_knowledge_base.Version IS '目录与审批乐观并发版本号';
COMMENT ON TABLE fn_ai_knowledge_base IS '私有知识库目录及模型处理审批';
COMMENT ON COLUMN fn_ai_knowledge_correction_head.Id IS '文件版本 UUID，作为独立修订头身份';
COMMENT ON COLUMN fn_ai_knowledge_correction_head.SourceId IS '当前工作台原解析快照';
COMMENT ON COLUMN fn_ai_knowledge_correction_head.RevisionId IS '当前人工修订，尚未修改时为空';
COMMENT ON COLUMN fn_ai_knowledge_correction_head.Version IS '独立 CAS 版本，首次解析后为零';
COMMENT ON COLUMN fn_ai_knowledge_correction_head.UpdatedAtUtc IS '修订头更新时间 UTC';
COMMENT ON TABLE fn_ai_knowledge_correction_head IS '每文件版本的人工修订头，不自动切换发布或重解析结果';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.Id IS '准备任务 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.VersionId IS '被冻结的原文件版本';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.DocumentVersion IS '入队时文档维护版本';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.RequestKey IS '客户端原请求重试身份';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.RequestHash IS '完整资源及原会话请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.ActorUserId IS '原交互操作者';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.SessionId IS '原交互会话，不接受接管';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.SessionKind IS '原交互会话类型';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.SecurityStamp IS '原会话安全戳，不进入公开响应';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.ActorScope IS '原会话声明范围';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.EffectiveScope IS '原会话有效范围';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.StateKey IS 'queued running completed failed cancelled';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.AttemptCount IS '领取次数，最多三次';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.LeaseToken IS '当前领取身份';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.LeaseExpiresAtUtc IS '租约到期时间 UTC';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.ParserRuntimeId IS '首次领取冻结的服务端解析运行时';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.SourceId IS '同一事务完成的原解析快照';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.FailureCode IS '受控失败机器码';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.CreatedAtUtc IS '入队时间 UTC';
COMMENT ON COLUMN fn_ai_knowledge_correction_preparation.UpdatedAtUtc IS '最近状态变化时间 UTC';
COMMENT ON TABLE fn_ai_knowledge_correction_preparation IS '本地校对来源准备队列，仅解析不收费不发布';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.Id IS '人工修订 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.VersionId IS '所属不可变文件版本';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.SourceId IS '固定原解析快照';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.ParentId IS '父修订，首次修订为空';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.RequestKey IS '原保存或恢复请求重试身份';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.RequestHash IS '原规范请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.Payload IS '规范修订线格式，最多十二 MiB';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.PayloadHash IS '完整修订载荷摘要';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.ReasonText IS '人工说明，仅授权维护者可读';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.ActorUserId IS '实际修改者，不接受客户端声明';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.CreatedAtUtc IS '修订创建时间 UTC';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.DocumentVersion IS '提交后的文档维护版本';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.HeadVersion IS '提交后的独立修订头版本';
COMMENT ON COLUMN fn_ai_knowledge_correction_revision.CleanupState IS '零可读一清理中二正文已清理';
COMMENT ON TABLE fn_ai_knowledge_correction_revision IS '不可变人工校对修订及审计，不直接代表已发布';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.Id IS '解析快照 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.VersionId IS '所属不可变文件版本';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.RequestKey IS '原解析请求重试身份';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.RequestHash IS '原规范解析请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.FileHash IS '原文件完整字节摘要';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.ParserRuntimeId IS '服务端冻结的解析运行时';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.SourceHash IS '完整解析及运行时共同指纹';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.OriginalPayload IS '完整原解析线格式，最多十六 MiB';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.InitialPayload IS '初始工作台分块线格式，最多十二 MiB';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.InitialPayloadHash IS '初始工作台分块载荷摘要';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.ActorUserId IS '原解析操作者，不作为授权缓存';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.CreatedAtUtc IS '解析快照创建时间 UTC';
COMMENT ON COLUMN fn_ai_knowledge_correction_source.CleanupState IS '零可读一清理中二正文已清理';
COMMENT ON TABLE fn_ai_knowledge_correction_source IS '不可变原解析及首次工作台分块快照，不授予来源权限';
COMMENT ON COLUMN fn_ai_knowledge_directory.Id IS '原文档 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_directory.FolderId IS '同库组织位置';
COMMENT ON COLUMN fn_ai_knowledge_directory.TagsJson IS '规范人工标签不授予权限';
COMMENT ON COLUMN fn_ai_knowledge_directory.ResponsibleUserId IS '当前同库负责人';
COMMENT ON COLUMN fn_ai_knowledge_directory.LastRequestKey IS '最近一次维护重试身份';
COMMENT ON COLUMN fn_ai_knowledge_directory.RequestHash IS '规范维护请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_directory.UpdatedAtUtc IS '维护时刻';
COMMENT ON COLUMN fn_ai_knowledge_directory.Version IS '独立组织版本';
COMMENT ON TABLE fn_ai_knowledge_directory IS '与索引版本独立的文档组织信息';
COMMENT ON COLUMN fn_ai_knowledge_document.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_document.KnowledgeBaseId IS '所属知识库标识';
COMMENT ON COLUMN fn_ai_knowledge_document.Title IS '受授权保护的文档标题';
COMMENT ON COLUMN fn_ai_knowledge_document.Description IS '受授权保护的文档描述';
COMMENT ON COLUMN fn_ai_knowledge_document.IsDeleted IS '权威删除状态';
COMMENT ON COLUMN fn_ai_knowledge_document.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_document.UpdatedAtUtc IS '更新时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_document.Version IS '文档元数据与授权并发版本';
COMMENT ON TABLE fn_ai_knowledge_document IS '知识库文档草稿及权威删除状态';
COMMENT ON COLUMN fn_ai_knowledge_document_manifest.Id IS '逻辑主键及所属索引任务标识';
COMMENT ON COLUMN fn_ai_knowledge_document_manifest.FormatKey IS '固定清单格式版本';
COMMENT ON COLUMN fn_ai_knowledge_document_manifest.PayloadHash IS '完整清单载荷 SHA256 摘要';
COMMENT ON COLUMN fn_ai_knowledge_document_manifest.Payload IS '包含完整解析策略、正文及原生来源坐标的有界计划';
COMMENT ON COLUMN fn_ai_knowledge_document_manifest.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_document_manifest IS '知识库索引任务不可替换的完整多格式解析计划';
COMMENT ON COLUMN fn_ai_knowledge_document_member.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_document_member.DocumentId IS '所属文档标识';
COMMENT ON COLUMN fn_ai_knowledge_document_member.UserId IS '获授权用户标识';
COMMENT ON COLUMN fn_ai_knowledge_document_member.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_document_member IS '知识库文档独立明确用户授权';
COMMENT ON COLUMN fn_ai_knowledge_document_org.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_document_org.DocumentId IS '所属文档标识';
COMMENT ON COLUMN fn_ai_knowledge_document_org.OrganizationUnitId IS '获授权机构标识';
COMMENT ON COLUMN fn_ai_knowledge_document_org.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_document_org IS '文档机构授予';
COMMENT ON COLUMN fn_ai_knowledge_document_role.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_document_role.DocumentId IS '所属文档标识';
COMMENT ON COLUMN fn_ai_knowledge_document_role.RoleId IS '获授权角色标识';
COMMENT ON COLUMN fn_ai_knowledge_document_role.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_document_role IS '文档角色授予';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.Id IS '审核 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.SetId IS '所属评估集';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.RevisionId IS '明确审核的不可变修订';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.ReviewerUserId IS '独立审核操作者';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.DecisionKey IS 'approved 或 withdrawn，不代表模型已执行';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.RequestKey IS '审核幂等请求 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.RequestHash IS '绑定原头与审核人的请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_approval.CreatedAtUtc IS '审核时间 UTC';
COMMENT ON TABLE fn_ai_knowledge_evaluation_approval IS '准确冻结修订的独立审核追加记录';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.RunId IS '所属实际运行';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.SampleId IS '原冻结集合样例';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.Sequence IS '从零开始的样例顺序';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.Version IS '并发版本';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.StateKey IS 'not_run/running/succeeded/failed/unknown/skipped';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.ReasonCode IS '安全机器原因码';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.ExecutionToken IS '本次领取令牌；终态不重新领取';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.CloseRequestKey IS '明确关闭未知的原请求身份';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.CloseRequestHash IS '明确关闭未知的原请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.RequestKey IS '原执行或跳过请求身份';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.RequestHash IS '原执行请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.ResultJson IS '实际输出的闭合协议';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.ResultHash IS '原实际输出摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.DurationMs IS '单调时钟实际测量，缺失为空';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.StartedAtUtc IS '实际领取时间';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.FinishedAtUtc IS '实际结束时间';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.ReviewId IS '当前追加人工判断';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case.CreatedAtUtc IS '记录创建 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_evaluation_case IS '实际样例状态与原结果，失败和跳过保留在分母';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.RunId IS '所属运行';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.CaseId IS '准确样例';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.ResultHash IS '被判断的实际输出摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.ReviewerUserId IS '人工判断者';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.BaselineSupports IS '基线证据是否支持人工参考答案';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.CandidateSupports IS '候选证据是否支持人工参考答案';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.RequestKey IS '原人工判断请求身份';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.RequestHash IS '人工确认与版本摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_case_review.CreatedAtUtc IS '记录创建 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_evaluation_case_review IS '准确实际结果的追加人工证据支持判断，不是模型评分';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.RunId IS '所属运行';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.CaseId IS '所属样例';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.KnowledgeBaseId IS '服务器捕获的所属知识库';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.TenantId IS '原可信租户，Host为空';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.StageKey IS '服务器闭合阶段标识';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.ModelConfigId IS '该阶段批准模型';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.ModelConfigVersion IS '该阶段准确模型版本';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_operation.CreatedAtUtc IS '记录创建 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_evaluation_operation IS '真实阶段原操作身份与运行及知识库显式归属，禁止按时间猜测';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.Id IS '修订 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.SetId IS '所属评估集';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.RevisionNo IS '从一开始的修订次序';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.RequestKey IS '本次追加的幂等请求 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.RequestHash IS '绑定原头和操作者的请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.ContentJson IS '人工脱敏正文及显式草稿或冻结状态';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.ContentHash IS '正文与该修订来源摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.SourceJson IS '该修订不可变累计来源和贡献者足迹';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.SourceHash IS '该修订来源摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.EditorUserId IS '该修订编辑者，不能批准自身正文';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.CreatedAtUtc IS '修订创建时间 UTC';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_revision.RestoredFromRevisionId IS '明确恢复的本评估集历史修订';
COMMENT ON TABLE fn_ai_knowledge_evaluation_revision IS '人工脱敏评估不可变修订，仅追加不覆盖';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.KnowledgeBaseId IS '所属知识库';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.TenantId IS '可信租户，Host为空';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.StrategyId IS '准确策略根';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.StrategyRevisionId IS '不可替换策略版本';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.CreatedById IS '运行原操作者';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.SessionId IS '执行必须复核的原交互会话';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.RequestKey IS '创建运行原请求身份';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.RequestHash IS '原运行创建摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.PlanJson IS '调用前冻结的全样例和全部阶段身份';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.PlanHash IS '原操作计划摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.Version IS '运行并发版本';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_run.CreatedAtUtc IS '记录创建 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_evaluation_run IS '绑定原会话和原操作计划的评估运行，不自动重派';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.Id IS '评估集 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.KnowledgeBaseId IS '所属知识库';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.TenantId IS '可信租户；NULL 表示 Host';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.CreatedById IS '原始创建者';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.RequestKey IS '创建幂等请求 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.CreateHash IS '创建请求与操作者完整摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.HeadRevisionId IS '当前不可变修订';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.HeadRevisionNo IS '当前修订序号';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.Version IS '根乐观并发版本，批准也递增';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.FootprintJson IS '累计完整来源与正文贡献者，禁止清空';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.FootprintHash IS '累计来源规范 JSON 摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.ApprovalId IS '当前修订最近独立审核记录';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_set.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON TABLE fn_ai_knowledge_evaluation_set IS '知识库评估集根，当前头与累计不可降级来源';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.KnowledgeBaseId IS '所属知识库';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.TenantId IS '可信租户，Host为空';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.CreatedById IS '策略原创建者';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.Name IS '人工命名';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.HeadRevisionId IS '当前不可变策略版本';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.HeadRevisionNo IS '当前策略版本序号';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.Version IS '根并发版本';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy.CreatedAtUtc IS '记录创建 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_evaluation_strategy IS '知识评估策略根；只追加不可变版本';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.StrategyId IS '所属策略根';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.RevisionNo IS '策略版本次序';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.RequestKey IS '原追加请求身份';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.RequestHash IS '绑定操作者和输入的请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.DefinitionJson IS '闭合策略和完整输入定义';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.DefinitionHash IS '规范定义摘要';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.CreatedById IS '本版创建者';
COMMENT ON COLUMN fn_ai_knowledge_evaluation_strategy_revision.CreatedAtUtc IS '记录创建 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_evaluation_strategy_revision IS '准确批准集合与完整来源的不可变策略版本';
COMMENT ON COLUMN fn_ai_knowledge_faq.Id IS 'FAQ UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq.KnowledgeBaseId IS '所属知识库';
COMMENT ON COLUMN fn_ai_knowledge_faq.ReservedDocumentId IS '预留文档 UUID v7，草稿阶段不物化文档';
COMMENT ON COLUMN fn_ai_knowledge_faq.TenantId IS '可信租户；NULL 表示 Host';
COMMENT ON COLUMN fn_ai_knowledge_faq.CreatedById IS '原始创建者';
COMMENT ON COLUMN fn_ai_knowledge_faq.CreateRequestKey IS '创建幂等请求 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq.CreateHash IS '创建请求完整摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq.OriginKey IS 'independent、document_derived、faq_derived 或 feedback_derived，来源不可修改';
COMMENT ON COLUMN fn_ai_knowledge_faq.Basis IS '独立编写依据，派生内容必须为空';
COMMENT ON COLUMN fn_ai_knowledge_faq.SourceJson IS '服务器冻结的完整文档来源协议';
COMMENT ON COLUMN fn_ai_knowledge_faq.SourceHash IS '不可变原始来源摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq.HeadRevisionId IS '当前草稿修订身份';
COMMENT ON COLUMN fn_ai_knowledge_faq.HeadVersion IS '草稿头乐观并发版本';
COMMENT ON COLUMN fn_ai_knowledge_faq.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON COLUMN fn_ai_knowledge_faq.PublicationId IS '当前发布身份；与正式发布头同事务推进';
COMMENT ON TABLE fn_ai_knowledge_faq IS '标准问答草稿根，不可变原始来源与预留文档身份';
COMMENT ON COLUMN fn_ai_knowledge_faq_query.Id IS '问法占用 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq_query.KnowledgeBaseId IS '所属知识库';
COMMENT ON COLUMN fn_ai_knowledge_faq_query.FaqId IS '拥有当前问法的 FAQ';
COMMENT ON COLUMN fn_ai_knowledge_faq_query.QueryHash IS '版本一规范化完整问法摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_query.CreatedAtUtc IS '占用创建时间 UTC';
COMMENT ON TABLE fn_ai_knowledge_faq_query IS '当前发布 FAQ 问法的库内唯一占用；撤销或替换在同一事务释放';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.Id IS '同一 AI 发布身份 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.FaqId IS '所属 FAQ';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.RevisionId IS '冻结审核修订';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.VersionId IS '冻结完整索引知识版本';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.SourceHash IS '完整原始来源摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.ContentHash IS '审核修订内容摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.RequestHash IS '发布申请完整请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_release.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON TABLE fn_ai_knowledge_faq_release IS 'FAQ 审核发布绑定与普通发布协议隔离，指针原子推进';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.Id IS '修订 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.FaqId IS '所属 FAQ';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.RevisionNo IS '从一开始的修订次序';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.RequestKey IS '本次修改幂等请求 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.RequestHash IS '绑定操作与原头的完整请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.ContentJson IS '冻结问题同义问法答案分类及有效期';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.ContentHash IS '绑定正文和原始来源的摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.CreatedAtUtc IS '修订创建时间 UTC';
COMMENT ON COLUMN fn_ai_knowledge_faq_revision.RestoredFromRevisionId IS '恢复时引用的本 FAQ 历史修订';
COMMENT ON TABLE fn_ai_knowledge_faq_revision IS '标准问答不可变草稿修订；仅追加不更新';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.Id IS '索引知识版本 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.FaqId IS '所属 FAQ';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.RevisionId IS '准确不可变 FAQ 修订';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.RevisionHash IS '修订正文及原始来源摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.SourceHash IS '不可变完整来源摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.DataClassification IS '当前来源交集最严格数据分类';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.KnowledgeBaseVersion IS '首次索引批准的知识库版本';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.ModelConfigId IS '首次索引批准的模型身份';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.ModelConfigVersion IS '首次索引批准的模型版本';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.ModelFingerprint IS '包含目的地和受保护凭据的完整模型摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.BodyText IS '服务器确定性生成的修订索引文本';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.BodyHash IS 'UTF-8 索引文本摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.SizeBytes IS '索引文本 UTF-8 字节数';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.RequestKey IS '索引准入幂等请求 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.RequestHash IS '冻结修订头和明确收费确认的请求摘要';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.ActorUserId IS '首次请求可信主体';
COMMENT ON COLUMN fn_ai_knowledge_faq_source.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON TABLE fn_ai_knowledge_faq_source IS 'FAQ 不可变修订的数据库索引来源，无文件或普通导入凭证';
COMMENT ON COLUMN fn_ai_knowledge_folder.Id IS '文件夹 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_folder.KnowledgeBaseId IS '原知识库';
COMMENT ON COLUMN fn_ai_knowledge_folder.ParentId IS '同库父文件夹';
COMMENT ON COLUMN fn_ai_knowledge_folder.Name IS '人工名称';
COMMENT ON COLUMN fn_ai_knowledge_folder.CreatedAtUtc IS '创建时刻';
COMMENT ON COLUMN fn_ai_knowledge_folder.UpdatedAtUtc IS '维护时刻';
COMMENT ON COLUMN fn_ai_knowledge_folder.Version IS '乐观并发版本';
COMMENT ON TABLE fn_ai_knowledge_folder IS '仅组织内容不继承授权的库内文件夹';
COMMENT ON COLUMN fn_ai_knowledge_generation.Id IS '原索引任务 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_generation.DocumentId IS '所属文档';
COMMENT ON COLUMN fn_ai_knowledge_generation.VersionId IS '不可变文件版本';
COMMENT ON COLUMN fn_ai_knowledge_generation.PlanHash IS '规划摘要';
COMMENT ON COLUMN fn_ai_knowledge_generation.ManifestHash IS '清单摘要';
COMMENT ON COLUMN fn_ai_knowledge_generation.ReceiptHash IS '完整回执摘要';
COMMENT ON COLUMN fn_ai_knowledge_generation.ReceiptJson IS '有界完整计量回执';
COMMENT ON COLUMN fn_ai_knowledge_generation.LeaseToken IS '原完成租约身份';
COMMENT ON COLUMN fn_ai_knowledge_generation.ActivatedAtUtc IS '完成时刻';
COMMENT ON COLUMN fn_ai_knowledge_generation.CleanupState IS '零可读一清理中二已清理';
COMMENT ON TABLE fn_ai_knowledge_generation IS '完整索引代次与清理状态';
COMMENT ON COLUMN fn_ai_knowledge_import.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_import.DocumentId IS '所属文档标识';
COMMENT ON COLUMN fn_ai_knowledge_import.VersionId IS '预先生成的版本标识';
COMMENT ON COLUMN fn_ai_knowledge_import.RequestKey IS '文档内稳定重试键';
COMMENT ON COLUMN fn_ai_knowledge_import.ExpectedDocumentVersion IS '请求预期文档并发版本';
COMMENT ON COLUMN fn_ai_knowledge_import.OriginalFileName IS '安全来源文件名';
COMMENT ON COLUMN fn_ai_knowledge_import.ContentType IS '经校验的内容类型';
COMMENT ON COLUMN fn_ai_knowledge_import.ContentHash IS '重试匹配内容摘要';
COMMENT ON COLUMN fn_ai_knowledge_import.SizeBytes IS '重试匹配实际字节数';
COMMENT ON COLUMN fn_ai_knowledge_import.ActorUserId IS '授权上传主体';
COMMENT ON COLUMN fn_ai_knowledge_import.FileId IS '已上传待绑定文件';
COMMENT ON COLUMN fn_ai_knowledge_import.StateKey IS '持久化导入阶段';
COMMENT ON COLUMN fn_ai_knowledge_import.FailureCode IS '稳定失败码';
COMMENT ON COLUMN fn_ai_knowledge_import.LeaseToken IS '有界执行租约令牌';
COMMENT ON COLUMN fn_ai_knowledge_import.LeaseExpiresAtUtc IS '租约过期时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_import.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_import.UpdatedAtUtc IS '更新时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_import.ParsingPolicyKey IS '导入时冻结的解析策略键，参与重试身份与索引计划摘要';
COMMENT ON TABLE fn_ai_knowledge_import IS '知识库持久化导入及文件补偿日志';
COMMENT ON COLUMN fn_ai_knowledge_index_batch.Id IS '逻辑主键及预算操作标识';
COMMENT ON COLUMN fn_ai_knowledge_index_batch.IndexTaskId IS '所属索引任务代次';
COMMENT ON COLUMN fn_ai_knowledge_index_batch.BatchOrdinal IS '任务内零起始批次号';
COMMENT ON COLUMN fn_ai_knowledge_index_batch.RequestHash IS '完整预算请求指纹';
COMMENT ON COLUMN fn_ai_knowledge_index_batch.InputCount IS '批次输入数量';
COMMENT ON COLUMN fn_ai_knowledge_index_batch.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_index_batch IS '知识库索引批次与稳定预算操作身份';
COMMENT ON COLUMN fn_ai_knowledge_index_change.Id IS '应用生成的 UUID v7 主键';
COMMENT ON COLUMN fn_ai_knowledge_index_change.DocumentId IS 'AI 文档标识；每个文档只保留最新来源意图';
COMMENT ON COLUMN fn_ai_knowledge_index_change.VersionId IS '最新已确认的不可变文件版本标识';
COMMENT ON COLUMN fn_ai_knowledge_index_change.VersionNumber IS '单调递增的文件版本序号；重复和乱序消费不得回退';
COMMENT ON COLUMN fn_ai_knowledge_index_change.CreatedAtUtc IS '首次创建增量意图的 UTC 时间';
COMMENT ON COLUMN fn_ai_knowledge_index_change.UpdatedAtUtc IS '最新来源意图更新的 UTC 时间';
COMMENT ON TABLE fn_ai_knowledge_index_change IS '最新确认来源的增量索引意图；执行仍需当前会话授权';
COMMENT ON COLUMN fn_ai_knowledge_index_session.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_index_session.IndexTaskId IS '所属索引任务代次';
COMMENT ON COLUMN fn_ai_knowledge_index_session.ActorUserId IS '冻结执行者标识';
COMMENT ON COLUMN fn_ai_knowledge_index_session.TenantId IS '可信租户标识';
COMMENT ON COLUMN fn_ai_knowledge_index_session.SessionId IS '原后台会话标识';
COMMENT ON COLUMN fn_ai_knowledge_index_session.SessionKind IS '后台会话种类';
COMMENT ON COLUMN fn_ai_knowledge_index_session.SecurityStamp IS '冻结安全戳';
COMMENT ON COLUMN fn_ai_knowledge_index_session.ActorScope IS '原会话执行者范围';
COMMENT ON COLUMN fn_ai_knowledge_index_session.EffectiveScope IS '原会话有效范围';
COMMENT ON COLUMN fn_ai_knowledge_index_session.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_index_session IS '知识库索引任务不可替换的会话绑定';
COMMENT ON COLUMN fn_ai_knowledge_index_task.Id IS '逻辑主键及索引任务代次';
COMMENT ON COLUMN fn_ai_knowledge_index_task.DocumentId IS '所属文档标识';
COMMENT ON COLUMN fn_ai_knowledge_index_task.VersionId IS '不可变来源文件版本标识';
COMMENT ON COLUMN fn_ai_knowledge_index_task.DocumentVersion IS '预期文档并发版本';
COMMENT ON COLUMN fn_ai_knowledge_index_task.KnowledgeBaseVersion IS '预期目录与授权版本';
COMMENT ON COLUMN fn_ai_knowledge_index_task.ModelConfigId IS '获批向量模型配置标识';
COMMENT ON COLUMN fn_ai_knowledge_index_task.ModelConfigVersion IS '获批精确模型配置版本';
COMMENT ON COLUMN fn_ai_knowledge_index_task.StateKey IS '持久化索引阶段';
COMMENT ON COLUMN fn_ai_knowledge_index_task.AttemptCount IS '当前人工重试周期内领取次数';
COMMENT ON COLUMN fn_ai_knowledge_index_task.FailureCode IS '稳定失败码';
COMMENT ON COLUMN fn_ai_knowledge_index_task.LeaseToken IS '当前执行者租约令牌';
COMMENT ON COLUMN fn_ai_knowledge_index_task.LeaseExpiresAtUtc IS '租约过期时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_index_task.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_index_task.UpdatedAtUtc IS '更新时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_index_task.Generation IS '同一来源快照内的单调重建代次；既有任务为零';
COMMENT ON COLUMN fn_ai_knowledge_index_task.RebuildRequestId IS '文档内幂等重建请求键；不是任务主键';
COMMENT ON COLUMN fn_ai_knowledge_index_task.RebuildPreviousTaskId IS '显式重建时预期的上一任务；保留原任务与费用历史';
COMMENT ON COLUMN fn_ai_knowledge_index_task.CorrectionSourceId IS '冻结的人工修订原解析 UUID，自动解析为空';
COMMENT ON COLUMN fn_ai_knowledge_index_task.CorrectionRevisionId IS '冻结的人工修订 UUID，自动解析为空';
COMMENT ON COLUMN fn_ai_knowledge_index_task.CorrectionHeadVersion IS '入队时冻结的人工修订头版本';
COMMENT ON COLUMN fn_ai_knowledge_index_task.CorrectionSourceHash IS '冻结的原解析及运行时共同指纹';
COMMENT ON COLUMN fn_ai_knowledge_index_task.CorrectionPayloadHash IS '冻结的规范人工修订载荷摘要';
COMMENT ON TABLE fn_ai_knowledge_index_task IS '知识库索引任务及有界执行租约';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.Id IS '逻辑主键及所属预算批次标识';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.ProviderKey IS '冻结模型提供程序键';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.ModelId IS '冻结模型标识';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.Dimensions IS '向量维度';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.FormatKey IS '固定向量格式版本';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.DistanceKey IS '固定余弦距离规则';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.PayloadHash IS '完整载荷 SHA256 摘要';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.Payload IS '由完整清单绑定的有界来源区间及小端向量载荷';
COMMENT ON COLUMN fn_ai_knowledge_index_vector.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_index_vector IS '知识库已结算文本及多格式向量批次派生数据';
COMMENT ON COLUMN fn_ai_knowledge_member.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_member.KnowledgeBaseId IS '所属知识库标识';
COMMENT ON COLUMN fn_ai_knowledge_member.UserId IS '获授权用户标识';
COMMENT ON COLUMN fn_ai_knowledge_member.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_member IS '知识库明确成员授权';
COMMENT ON COLUMN fn_ai_knowledge_org.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_org.KnowledgeBaseId IS '所属知识库标识';
COMMENT ON COLUMN fn_ai_knowledge_org.OrganizationUnitId IS '获授权机构标识';
COMMENT ON COLUMN fn_ai_knowledge_org.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_org IS '知识库机构授予';
COMMENT ON COLUMN fn_ai_knowledge_publication.Id IS '发布提案 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_publication.DocumentId IS '所属文档';
COMMENT ON COLUMN fn_ai_knowledge_publication.GenerationId IS '固定完整代次';
COMMENT ON COLUMN fn_ai_knowledge_publication.VersionId IS '固定文件版本';
COMMENT ON COLUMN fn_ai_knowledge_publication.RequestKey IS '原创建重试身份';
COMMENT ON COLUMN fn_ai_knowledge_publication.ActorUserId IS '原维护主体';
COMMENT ON COLUMN fn_ai_knowledge_publication.SessionId IS '原登录会话';
COMMENT ON COLUMN fn_ai_knowledge_publication.SessionKind IS '受信会话种类';
COMMENT ON COLUMN fn_ai_knowledge_publication.SecurityStamp IS '原安全戳';
COMMENT ON COLUMN fn_ai_knowledge_publication.ActorScope IS '原主体范围';
COMMENT ON COLUMN fn_ai_knowledge_publication.EffectiveScope IS '原生效范围';
COMMENT ON COLUMN fn_ai_knowledge_publication.SnapshotJson IS '冻结来源与发布策略';
COMMENT ON COLUMN fn_ai_knowledge_publication.SnapshotHash IS '冻结策略摘要';
COMMENT ON COLUMN fn_ai_knowledge_publication.StateKey IS '待审核批准拒绝已发布';
COMMENT ON COLUMN fn_ai_knowledge_publication.EffectiveFromUtc IS '生效起点';
COMMENT ON COLUMN fn_ai_knowledge_publication.EffectiveToUtc IS '失效终点';
COMMENT ON COLUMN fn_ai_knowledge_publication.ExpectedHeadVersion IS '审核绑定发布头版本';
COMMENT ON COLUMN fn_ai_knowledge_publication.DocumentVersion IS '审核绑定当前维护版本';
COMMENT ON COLUMN fn_ai_knowledge_publication.KnowledgeBaseVersion IS '审核绑定目录策略版本';
COMMENT ON COLUMN fn_ai_knowledge_publication.ReviewerUserId IS '独立审核主体';
COMMENT ON COLUMN fn_ai_knowledge_publication.ReviewedAtUtc IS '人工决定时刻';
COMMENT ON COLUMN fn_ai_knowledge_publication.CreatedAtUtc IS '创建时刻';
COMMENT ON COLUMN fn_ai_knowledge_publication.UpdatedAtUtc IS '最后推进时刻';
COMMENT ON COLUMN fn_ai_knowledge_publication.Version IS '审核并发版本';
COMMENT ON TABLE fn_ai_knowledge_publication IS '冻结发布审核提案与不可变内容证明';
COMMENT ON COLUMN fn_ai_knowledge_publication_event.Id IS '事件 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_publication_event.DocumentId IS '所属文档';
COMMENT ON COLUMN fn_ai_knowledge_publication_event.PublicationId IS '原发布身份';
COMMENT ON COLUMN fn_ai_knowledge_publication_event.ActorUserId IS '当前动作主体';
COMMENT ON COLUMN fn_ai_knowledge_publication_event.SessionId IS '原受信会话';
COMMENT ON COLUMN fn_ai_knowledge_publication_event.ActionKey IS '稳定动作码';
COMMENT ON COLUMN fn_ai_knowledge_publication_event.OccurredAtUtc IS '发生时刻';
COMMENT ON TABLE fn_ai_knowledge_publication_event IS '发布治理不可变动作审计';
COMMENT ON COLUMN fn_ai_knowledge_publication_head.Id IS '原文档 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_publication_head.PublicationId IS '当前发布提案下架为空';
COMMENT ON COLUMN fn_ai_knowledge_publication_head.Version IS '发布切换并发版本';
COMMENT ON COLUMN fn_ai_knowledge_publication_head.UpdatedAtUtc IS '切换时刻';
COMMENT ON TABLE fn_ai_knowledge_publication_head IS '永久发布头与原子并发版本';
COMMENT ON COLUMN fn_ai_knowledge_read_lease.Id IS '读取租约 UUID v7';
COMMENT ON COLUMN fn_ai_knowledge_read_lease.GenerationId IS '被保护完整代次';
COMMENT ON COLUMN fn_ai_knowledge_read_lease.TenantId IS '可信租户空为平台';
COMMENT ON COLUMN fn_ai_knowledge_read_lease.ActorUserId IS '已授权读取主体';
COMMENT ON COLUMN fn_ai_knowledge_read_lease.ExpiresAtUtc IS '不可延长的读取期限';
COMMENT ON COLUMN fn_ai_knowledge_read_lease.CreatedAtUtc IS '取得时刻';
COMMENT ON TABLE fn_ai_knowledge_read_lease IS '有界代次读取保护不缓存授权';
COMMENT ON COLUMN fn_ai_knowledge_role.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_role.KnowledgeBaseId IS '所属知识库标识';
COMMENT ON COLUMN fn_ai_knowledge_role.RoleId IS '获授权角色标识';
COMMENT ON COLUMN fn_ai_knowledge_role.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_role IS '知识库角色授予';
COMMENT ON COLUMN fn_ai_knowledge_text_manifest.Id IS '逻辑主键及所属索引任务标识';
COMMENT ON COLUMN fn_ai_knowledge_text_manifest.FormatKey IS '固定清单格式版本';
COMMENT ON COLUMN fn_ai_knowledge_text_manifest.PayloadHash IS '完整清单载荷 SHA256 摘要';
COMMENT ON COLUMN fn_ai_knowledge_text_manifest.Payload IS '不含正文的完整有界文本或PDF批次清单';
COMMENT ON COLUMN fn_ai_knowledge_text_manifest.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON TABLE fn_ai_knowledge_text_manifest IS '知识库索引任务不可替换的完整文本或PDF计划';
COMMENT ON COLUMN fn_ai_knowledge_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_knowledge_version.DocumentId IS '所属文档标识';
COMMENT ON COLUMN fn_ai_knowledge_version.FileId IS '真实 Files 引用；FAQ 数据库修订时为空';
COMMENT ON COLUMN fn_ai_knowledge_version.VersionNumber IS '文档内连续文件版本号';
COMMENT ON COLUMN fn_ai_knowledge_version.OriginalFileName IS '安全来源文件名';
COMMENT ON COLUMN fn_ai_knowledge_version.ContentType IS '经校验的内容类型';
COMMENT ON COLUMN fn_ai_knowledge_version.ContentHash IS '实际内容 SHA-256';
COMMENT ON COLUMN fn_ai_knowledge_version.SizeBytes IS '实际内容字节数';
COMMENT ON COLUMN fn_ai_knowledge_version.UploadedByUserId IS '上传主体标识';
COMMENT ON COLUMN fn_ai_knowledge_version.CreatedAtUtc IS '创建时间（UTC）';
COMMENT ON COLUMN fn_ai_knowledge_version.ParsingPolicyKey IS '导入时冻结的解析策略键，参与重试身份与索引计划摘要';
COMMENT ON COLUMN fn_ai_knowledge_version.FaqRevisionId IS 'FAQ 修订来源；与 FileId 二选一';
COMMENT ON TABLE fn_ai_knowledge_version IS '知识库不可变文件版本';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.ScopeKey IS '可信租户 UUID 或 host';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.TenantId IS '租户标识';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.ConnectionKey IS '连接键';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.EndpointUrl IS '远端端点';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.ServiceTokenProtected IS '受保护服务凭据';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.OAuthScopesJson IS 'OAuth 作用域 JSON';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.Version IS '乐观版本';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_ai_mcp_remote_connection.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_ai_mcp_remote_connection IS '人工智能 MCP 远端连接表';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.ConnectionId IS '所属连接';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.LocalToolName IS '本地工具名';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.RemoteToolName IS '远端工具名';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.ToolVersion IS '工具版本';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.InputSchemaJson IS '输入 Schema JSON';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.InputSchemaHash IS 'Schema 摘要';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.SideEffectKey IS '副作用键';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.PermissionCode IS '权限码';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.ApprovalStatusKey IS '批准状态';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.Version IS '乐观版本';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_ai_mcp_remote_tool_approval.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_ai_mcp_remote_tool_approval IS '人工智能 MCP 远端工具批准表';
COMMENT ON COLUMN fn_ai_model_config.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_model_config.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_ai_model_config.Name IS '名称';
COMMENT ON COLUMN fn_ai_model_config.ProviderKey IS '存储提供程序键';
COMMENT ON COLUMN fn_ai_model_config.EndpointBaseUrl IS '接口基础地址';
COMMENT ON COLUMN fn_ai_model_config.ModelId IS '模型标识';
COMMENT ON COLUMN fn_ai_model_config.ApiKeyProtected IS '受保护的 API 密钥';
COMMENT ON COLUMN fn_ai_model_config.OrganizationId IS '组织标识';
COMMENT ON COLUMN fn_ai_model_config.IsDefault IS '是否默认';
COMMENT ON COLUMN fn_ai_model_config.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_ai_model_config.LastTestedAtUtc IS 'Last Tested At(UTC)';
COMMENT ON COLUMN fn_ai_model_config.LastTestStatusKey IS '最近一次探测状态键';
COMMENT ON COLUMN fn_ai_model_config.LastTestMessage IS '最近一次探测消息';
COMMENT ON COLUMN fn_ai_model_config.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ai_model_config.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_ai_model_config.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_ai_model_config IS '人工智能模型配置表';
COMMENT ON COLUMN fn_ai_model_price.Id IS '价格版本标识';
COMMENT ON COLUMN fn_ai_model_price.ModelConfigId IS '所属模型配置';
COMMENT ON COLUMN fn_ai_model_price.ProviderKey IS '提供程序键';
COMMENT ON COLUMN fn_ai_model_price.ModelId IS '供应商模型名称';
COMMENT ON COLUMN fn_ai_model_price.Currency IS '价格币种';
COMMENT ON COLUMN fn_ai_model_price.InputPerMillion IS '每百万普通输入 Token 单价';
COMMENT ON COLUMN fn_ai_model_price.OutputPerMillion IS '每百万输出 Token 单价';
COMMENT ON COLUMN fn_ai_model_price.CachedInputPerMillion IS '每百万缓存输入 Token 单价';
COMMENT ON COLUMN fn_ai_model_price.ValidFromUtc IS '价格生效 UTC 时间';
COMMENT ON TABLE fn_ai_model_price IS '人工智能模型价格版本表';
COMMENT ON COLUMN fn_ai_operation_budget.Id IS '操作幂等标识';
COMMENT ON COLUMN fn_ai_operation_budget.ScopeKey IS '可信租户 UUID 或 host';
COMMENT ON COLUMN fn_ai_operation_budget.RunId IS '可空持久运行标识';
COMMENT ON COLUMN fn_ai_operation_budget.ModelConfigId IS '模型配置标识';
COMMENT ON COLUMN fn_ai_operation_budget.ProviderKey IS '调用时提供程序键';
COMMENT ON COLUMN fn_ai_operation_budget.ModelId IS '调用时模型名称';
COMMENT ON COLUMN fn_ai_operation_budget.RequestHash IS '完整请求绑定摘要';
COMMENT ON COLUMN fn_ai_operation_budget.QuotaMonthKey IS '原预留 UTC 月份';
COMMENT ON COLUMN fn_ai_operation_budget.ReservedTokens IS '保守预留 Token';
COMMENT ON COLUMN fn_ai_operation_budget.ReservedCost IS '预留费用且未知为空';
COMMENT ON COLUMN fn_ai_operation_budget.Currency IS '固化价格币种';
COMMENT ON COLUMN fn_ai_operation_budget.PriceVersionId IS '固化价格版本';
COMMENT ON COLUMN fn_ai_operation_budget.InputPerMillion IS '固化普通输入单价';
COMMENT ON COLUMN fn_ai_operation_budget.OutputPerMillion IS '固化输出单价';
COMMENT ON COLUMN fn_ai_operation_budget.CachedInputPerMillion IS '固化缓存输入单价';
COMMENT ON COLUMN fn_ai_operation_budget.ChargedTokens IS '当前保守或已知 Token';
COMMENT ON COLUMN fn_ai_operation_budget.ChargedCost IS '当前费用且未知为空';
COMMENT ON COLUMN fn_ai_operation_budget.InputTokens IS '已知普通及缓存输入 Token';
COMMENT ON COLUMN fn_ai_operation_budget.OutputTokens IS '已知输出 Token';
COMMENT ON COLUMN fn_ai_operation_budget.CachedInputTokens IS '已知缓存输入 Token';
COMMENT ON COLUMN fn_ai_operation_budget.UsageStatus IS 'reserved unknown known 计量状态';
COMMENT ON COLUMN fn_ai_operation_budget.Outcome IS '模型调用结果';
COMMENT ON COLUMN fn_ai_operation_budget.LegacyTracked IS '是否占用兼容租户配额';
COMMENT ON COLUMN fn_ai_operation_budget.CreatedAtUtc IS '预留创建 UTC 时间';
COMMENT ON COLUMN fn_ai_operation_budget.SettledAtUtc IS '最近回执 UTC 时间';
COMMENT ON COLUMN fn_ai_operation_budget.TraceId IS '受控跟踪标识';
COMMENT ON TABLE fn_ai_operation_budget IS '人工智能操作预算账本表';
COMMENT ON COLUMN fn_ai_prompt.Id IS '目录逻辑主键';
COMMENT ON COLUMN fn_ai_prompt.ScopeKey IS '可信宿主 host 或租户 UUID 规范串';
COMMENT ON COLUMN fn_ai_prompt.TenantId IS '可信租户；宿主为空';
COMMENT ON COLUMN fn_ai_prompt.OwnerUserId IS '目录创建者；不构成额外授权';
COMMENT ON COLUMN fn_ai_prompt.ClientRequestId IS '创建者在作用域内的幂等键';
COMMENT ON COLUMN fn_ai_prompt.CreateHash IS '首版请求的规范载荷摘要';
COMMENT ON COLUMN fn_ai_prompt.Name IS '目录显示名称';
COMMENT ON COLUMN fn_ai_prompt.Revision IS '目录并发修订号';
COMMENT ON COLUMN fn_ai_prompt.LastVersion IS '最后追加的不可变版本号';
COMMENT ON COLUMN fn_ai_prompt.ActiveVersionId IS '显式发布版本；停用或未发布时为空';
COMMENT ON COLUMN fn_ai_prompt.Epoch IS '停用撤销代次；重新发布不会恢复旧代次';
COMMENT ON COLUMN fn_ai_prompt.CreatedAtUtc IS '目录创建 UTC 时间';
COMMENT ON TABLE fn_ai_prompt IS '当前作用域的 Prompt 目录与发布指针；停用代次撤销旧运行';
COMMENT ON COLUMN fn_ai_prompt_version.Id IS '不可变版本逻辑主键';
COMMENT ON COLUMN fn_ai_prompt_version.PromptId IS '所属 AI 目录';
COMMENT ON COLUMN fn_ai_prompt_version.ScopeKey IS '与所属目录相同的可信作用域';
COMMENT ON COLUMN fn_ai_prompt_version.TenantId IS '可信租户；宿主为空';
COMMENT ON COLUMN fn_ai_prompt_version.Version IS '目录内不可变版本号';
COMMENT ON COLUMN fn_ai_prompt_version.FormatVersion IS '闭合纯文本策略协议版本';
COMMENT ON COLUMN fn_ai_prompt_version.BodyJson IS '源生成规范正文；固定文本 Schema、零工具及无检索';
COMMENT ON COLUMN fn_ai_prompt_version.ModelConfigVersion IS '草稿创建时绑定的模型配置修订号';
COMMENT ON COLUMN fn_ai_prompt_version.ProviderKey IS '绑定的提供程序稳定键';
COMMENT ON COLUMN fn_ai_prompt_version.ModelId IS '绑定的模型稳定标识';
COMMENT ON COLUMN fn_ai_prompt_version.BodyHash IS '完整规范正文和模型身份的 SHA256 摘要';
COMMENT ON COLUMN fn_ai_prompt_version.WasPublished IS '是否曾经显式发布；不因停用清除';
COMMENT ON COLUMN fn_ai_prompt_version.CreatedByUserId IS '版本创建者';
COMMENT ON COLUMN fn_ai_prompt_version.CreatedAtUtc IS '版本创建 UTC 时间';
COMMENT ON TABLE fn_ai_prompt_version IS '不可变纯文本 Prompt 正文与模型身份；首次发布标记不改写正文';
COMMENT ON COLUMN fn_ai_quota_reservation.Id IS '生成预留 UUID v7 标识';
COMMENT ON COLUMN fn_ai_quota_reservation.TenantId IS '配额所属租户';
COMMENT ON COLUMN fn_ai_quota_reservation.QuotaMonthKey IS '预留所属 UTC 月份';
COMMENT ON COLUMN fn_ai_quota_reservation.ReservedTokens IS '已占用的保守 Token 预算';
COMMENT ON COLUMN fn_ai_quota_reservation.IsSettled IS '是否已领取结算权';
COMMENT ON COLUMN fn_ai_quota_reservation.ActualTokens IS '完整提供程序计量，未知时为空';
COMMENT ON COLUMN fn_ai_quota_reservation.CreatedAtUtc IS '预留创建时间 UTC';
COMMENT ON COLUMN fn_ai_quota_reservation.SettledAtUtc IS '结算完成时间 UTC';
COMMENT ON TABLE fn_ai_quota_reservation IS '租户 AI 用量预留与一次性结算凭据';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.Id IS '应用端UUID v7';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.TenantId IS '可信租户，Host为空';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.ScopeKey IS '可信范围唯一键';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.OwnerUserId IS '原运行主体';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.RunId IS '真实静态运行身份';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.OperationId IS '原写节点稳定操作身份';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.RequestJson IS '服务器冻结原会话与准确批准参数，不公开返回';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.ScheduleId IS '不可变准确日程目标，原操作唯一占用';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.ExpectedVersion IS '原操作准确pending版本，未知不得换新操作';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.RequestDigest IS '不可变原请求摘要';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.Outcome IS 'accepted或unknown或接收方completed或rejected';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.ReceiptJson IS '准确Calendar原操作回执，尚未确认时为空';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.Version IS '意图结果乐观版本';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.CreatedAtUtc IS '意图提交UTC时间';
COMMENT ON COLUMN fn_ai_schedule_completion_intent.UpdatedAtUtc IS '结果核对UTC时间';
COMMENT ON TABLE fn_ai_schedule_completion_intent IS '独立批准消费与不可变发送意图，同AI Outbox原子提交';
COMMENT ON COLUMN fn_ai_tenant_quota.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ai_tenant_quota.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_ai_tenant_quota.MonthlyTokenLimit IS '每月 Token 上限';
COMMENT ON COLUMN fn_ai_tenant_quota.MonthlyRequestLimit IS '每月请求上限';
COMMENT ON COLUMN fn_ai_tenant_quota.UsedTokensThisMonth IS '本月已用 Token 数';
COMMENT ON COLUMN fn_ai_tenant_quota.UsedRequestsThisMonth IS '本月已用请求数';
COMMENT ON COLUMN fn_ai_tenant_quota.QuotaMonthKey IS '配额月份键';
COMMENT ON COLUMN fn_ai_tenant_quota.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_ai_tenant_quota.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ai_tenant_quota.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_ai_tenant_quota.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_ai_tenant_quota IS '人工智能租户配额表';
COMMENT ON COLUMN fn_auditing_access_log.Id IS '逻辑主键';
COMMENT ON COLUMN fn_auditing_access_log.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_auditing_access_log.HttpMethod IS 'HTTP 方法';
COMMENT ON COLUMN fn_auditing_access_log.RequestPath IS '请求路径';
COMMENT ON COLUMN fn_auditing_access_log.StatusCode IS 'HTTP 状态码';
COMMENT ON COLUMN fn_auditing_access_log.DurationMs IS '耗时(毫秒)';
COMMENT ON COLUMN fn_auditing_access_log.UserId IS '用户标识';
COMMENT ON COLUMN fn_auditing_access_log.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_auditing_access_log.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_auditing_access_log.ClientIpFingerprint IS '客户端 IP 指纹';
COMMENT ON COLUMN fn_auditing_access_log.IsAuthenticated IS '是否已认证';
COMMENT ON COLUMN fn_auditing_access_log.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_auditing_access_log IS '审计访问日志表';
COMMENT ON COLUMN fn_auditing_details_cleanup_state.Id IS '逻辑主键';
COMMENT ON COLUMN fn_auditing_details_cleanup_state.StateKey IS '唯一状态键；固定为1';
COMMENT ON COLUMN fn_auditing_details_cleanup_state.LastSuccessfulCleanupAtUtc IS '最近成功清理并检查积压的时间(UTC)';
COMMENT ON COLUMN fn_auditing_details_cleanup_state.OldestExpiredAtUtc IS '检查时最早未清理详情的到期时间(UTC)';
COMMENT ON TABLE fn_auditing_details_cleanup_state IS '操作详情清理共享检查点';
COMMENT ON COLUMN fn_auditing_exception_log.Id IS '逻辑主键';
COMMENT ON COLUMN fn_auditing_exception_log.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_auditing_exception_log.ExceptionType IS '异常类型';
COMMENT ON COLUMN fn_auditing_exception_log.Message IS '消息文本';
COMMENT ON COLUMN fn_auditing_exception_log.StackTrace IS '堆栈跟踪';
COMMENT ON COLUMN fn_auditing_exception_log.HttpMethod IS 'HTTP 方法';
COMMENT ON COLUMN fn_auditing_exception_log.RequestPath IS '请求路径';
COMMENT ON COLUMN fn_auditing_exception_log.UserId IS '用户标识';
COMMENT ON COLUMN fn_auditing_exception_log.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_auditing_exception_log.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_auditing_exception_log.ClientIpFingerprint IS '客户端 IP 指纹';
COMMENT ON COLUMN fn_auditing_exception_log.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_auditing_exception_log IS '审计异常日志表';
COMMENT ON COLUMN fn_auditing_operation_log.Id IS '逻辑主键';
COMMENT ON COLUMN fn_auditing_operation_log.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_auditing_operation_log.ActionKey IS '操作键';
COMMENT ON COLUMN fn_auditing_operation_log.HttpMethod IS 'HTTP 方法';
COMMENT ON COLUMN fn_auditing_operation_log.RequestPath IS '请求路径';
COMMENT ON COLUMN fn_auditing_operation_log.StatusCode IS 'HTTP 状态码';
COMMENT ON COLUMN fn_auditing_operation_log.DurationMs IS '耗时(毫秒)';
COMMENT ON COLUMN fn_auditing_operation_log.Succeeded IS '是否成功';
COMMENT ON COLUMN fn_auditing_operation_log.UserId IS '用户标识';
COMMENT ON COLUMN fn_auditing_operation_log.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_auditing_operation_log.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_auditing_operation_log.ClientIpFingerprint IS '客户端 IP 指纹';
COMMENT ON COLUMN fn_auditing_operation_log.PermissionCode IS '权限码';
COMMENT ON COLUMN fn_auditing_operation_log.ContextJson IS '版本化且受限的操作详情 JSON';
COMMENT ON COLUMN fn_auditing_operation_log.DetailsExpiresAtUtc IS '操作详情绝对到期时间(UTC)';
COMMENT ON COLUMN fn_auditing_operation_log.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_auditing_operation_log IS '审计操作日志表';
COMMENT ON COLUMN fn_auditing_outbound_call.Id IS '逻辑主键';
COMMENT ON COLUMN fn_auditing_outbound_call.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_auditing_outbound_call.ProviderKey IS '存储提供程序键';
COMMENT ON COLUMN fn_auditing_outbound_call.OperationKey IS '操作键';
COMMENT ON COLUMN fn_auditing_outbound_call.DestinationHostCategory IS '目标主机类别';
COMMENT ON COLUMN fn_auditing_outbound_call.StatusCode IS 'HTTP 状态码';
COMMENT ON COLUMN fn_auditing_outbound_call.Succeeded IS '是否成功';
COMMENT ON COLUMN fn_auditing_outbound_call.DurationMs IS '耗时(毫秒)';
COMMENT ON COLUMN fn_auditing_outbound_call.RetryCount IS '重试次数';
COMMENT ON COLUMN fn_auditing_outbound_call.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_auditing_outbound_call.SafeErrorCode IS '安全错误码';
COMMENT ON COLUMN fn_auditing_outbound_call.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_auditing_outbound_call.UserId IS '用户标识';
COMMENT ON COLUMN fn_auditing_outbound_call.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_auditing_outbound_call IS '审计出站调用表';
COMMENT ON COLUMN fn_calendar_personal_schedule.Id IS '逻辑主键';
COMMENT ON COLUMN fn_calendar_personal_schedule.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_calendar_personal_schedule.OwnerUserId IS '所属用户标识';
COMMENT ON COLUMN fn_calendar_personal_schedule.Content IS '日程内容';
COMMENT ON COLUMN fn_calendar_personal_schedule.StartAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_calendar_personal_schedule.EndAtUtc IS '结束时间(UTC)';
COMMENT ON COLUMN fn_calendar_personal_schedule.Status IS '状态';
COMMENT ON COLUMN fn_calendar_personal_schedule.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_calendar_personal_schedule.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_calendar_personal_schedule.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_calendar_personal_schedule.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_calendar_personal_schedule IS '用户个人日程表';
COMMENT ON COLUMN fn_calendar_schedule_completion.Id IS '应用端UUID v7';
COMMENT ON COLUMN fn_calendar_schedule_completion.TenantId IS '可信租户，Host为空';
COMMENT ON COLUMN fn_calendar_schedule_completion.ScopeKey IS '可信范围唯一键';
COMMENT ON COLUMN fn_calendar_schedule_completion.OwnerUserId IS '原操作本人主体';
COMMENT ON COLUMN fn_calendar_schedule_completion.RunId IS '真实AI运行身份';
COMMENT ON COLUMN fn_calendar_schedule_completion.OperationId IS '原写节点稳定操作身份';
COMMENT ON COLUMN fn_calendar_schedule_completion.ScheduleId IS '准确个人日程身份，无跨模块外键';
COMMENT ON COLUMN fn_calendar_schedule_completion.ExpectedVersion IS '原批准pending版本';
COMMENT ON COLUMN fn_calendar_schedule_completion.RequestDigest IS '不可更换原请求摘要';
COMMENT ON COLUMN fn_calendar_schedule_completion.Outcome IS 'completed或rejected实际事实';
COMMENT ON COLUMN fn_calendar_schedule_completion.Reason IS '安全拒绝原因';
COMMENT ON COLUMN fn_calendar_schedule_completion.ActualVersion IS '成功CAS后的准确版本，拒绝为空';
COMMENT ON COLUMN fn_calendar_schedule_completion.CompletedAtUtc IS '本操作实际完成UTC时间';
COMMENT ON COLUMN fn_calendar_schedule_completion.CreatedAtUtc IS '原操作回执提交UTC时间';
COMMENT ON TABLE fn_calendar_schedule_completion IS '本人日程原操作Inbox及准确接收方回执，不保存日程正文';
COMMENT ON COLUMN fn_codegeneration_run.Id IS '逻辑主键';
COMMENT ON COLUMN fn_codegeneration_run.TemplateId IS '模板标识';
COMMENT ON COLUMN fn_codegeneration_run.TemplateVersion IS '模板版本';
COMMENT ON COLUMN fn_codegeneration_run.SourceApplyRunId IS '来源应用运行标识';
COMMENT ON COLUMN fn_codegeneration_run.SucceededRollbackSourceApplyRunId IS '成功回滚来源应用运行标识';
COMMENT ON COLUMN fn_codegeneration_run.OperationKind IS '操作类型';
COMMENT ON COLUMN fn_codegeneration_run.Status IS '状态';
COMMENT ON COLUMN fn_codegeneration_run.ModuleKey IS '模块键';
COMMENT ON COLUMN fn_codegeneration_run.EntityKey IS '实体键';
COMMENT ON COLUMN fn_codegeneration_run.SchemaSha256 IS 'Schema SHA256';
COMMENT ON COLUMN fn_codegeneration_run.ArtifactCount IS '产物数量';
COMMENT ON COLUMN fn_codegeneration_run.ManifestSha256 IS '清单 SHA256';
COMMENT ON COLUMN fn_codegeneration_run.ErrorCode IS '错误码';
COMMENT ON COLUMN fn_codegeneration_run.RequestedByUserId IS '请求人用户标识';
COMMENT ON COLUMN fn_codegeneration_run.StartedAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_codegeneration_run.FinishedAtUtc IS '结束时间(UTC)';
COMMENT ON TABLE fn_codegeneration_run IS '代码生成运行表';
COMMENT ON COLUMN fn_codegeneration_run_archive.Id IS '与生成运行相同的应用 UUID v7';
COMMENT ON COLUMN fn_codegeneration_run_archive.SchemaJson IS '当次规范 Schema，包含冻结关系输入';
COMMENT ON COLUMN fn_codegeneration_run_archive.SchemaSha256 IS '规范 Schema 摘要';
COMMENT ON COLUMN fn_codegeneration_run_archive.GeneratorVersion IS '生成器版本';
COMMENT ON COLUMN fn_codegeneration_run_archive.ManifestSha256 IS '当次产物或完整工作区清单摘要';
COMMENT ON COLUMN fn_codegeneration_run_archive.ZipSha256 IS '保存的精确 zip 字节摘要';
COMMENT ON COLUMN fn_codegeneration_run_archive.FileName IS '鉴权下载的安全文件名';
COMMENT ON COLUMN fn_codegeneration_run_archive.ByteLength IS '原始 zip 字节数';
COMMENT ON COLUMN fn_codegeneration_run_archive.ExpiresAtUtc IS '冻结的到期时刻，到期只删除包';
COMMENT ON TABLE fn_codegeneration_run_archive IS '代码生成不可变下载包元数据及独立保留期限';
COMMENT ON COLUMN fn_codegeneration_template.Id IS '逻辑主键';
COMMENT ON COLUMN fn_codegeneration_template.Name IS '名称';
COMMENT ON COLUMN fn_codegeneration_template.Description IS '描述';
COMMENT ON COLUMN fn_codegeneration_template.SchemaSha256 IS 'Schema SHA256';
COMMENT ON COLUMN fn_codegeneration_template.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_codegeneration_template.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_codegeneration_template.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_codegeneration_template.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_codegeneration_template.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN fn_codegeneration_template.DeletedByUserId IS '删除人用户标识';
COMMENT ON COLUMN fn_codegeneration_template.IsDeleted IS '是否已软删除';
COMMENT ON COLUMN fn_codegeneration_template.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_codegeneration_template IS '代码生成模板表';
COMMENT ON COLUMN fn_cryptography_key.Id IS '逻辑主键';
COMMENT ON COLUMN fn_cryptography_key.KeyKey IS '密钥键';
COMMENT ON COLUMN fn_cryptography_key.DisplayName IS '展示名称';
COMMENT ON COLUMN fn_cryptography_key.Description IS '说明';
COMMENT ON COLUMN fn_cryptography_key.Algorithm IS '算法';
COMMENT ON COLUMN fn_cryptography_key.Purpose IS '用途';
COMMENT ON COLUMN fn_cryptography_key.PublicKeyHex IS '公钥十六进制';
COMMENT ON COLUMN fn_cryptography_key.PublicKeyFingerprint IS '公钥指纹';
COMMENT ON COLUMN fn_cryptography_key.Status IS '状态';
COMMENT ON COLUMN fn_cryptography_key.SortOrder IS '排序';
COMMENT ON COLUMN fn_cryptography_key.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_cryptography_key.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_cryptography_key IS '国密密钥目录表';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.Id IS '应用端UUID v7回执标识';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.RequestId IS '本模块拥有的审批请求';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.InstanceId IS '可信工作流根关联；无跨模块外键';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.TenantScopeKey IS '审批请求可信作用域';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.CallId IS '真实Workflow节点调用标识';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.PhaseKey IS 'execute执行或compensate补偿';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.Generation IS '固定协议请求代次';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.InputHash IS 'Workflow绑定输入摘要';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.OutcomeKey IS '实际所有者应用、取消、补偿或失败结果';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.ResultJson IS '最小回执；不含规则快照';
COMMENT ON COLUMN fn_dataapproval_cmd_receipt.CreatedAtUtc IS '本地回执及Outbox提交UTC时间';
COMMENT ON TABLE fn_dataapproval_cmd_receipt IS '审批节点所有者效果回执及结果Outbox提交凭据';
COMMENT ON COLUMN fn_dataapproval_request.Id IS '逻辑主键';
COMMENT ON COLUMN fn_dataapproval_request.TenantId IS '租户标识；Host 级为 NULL';
COMMENT ON COLUMN fn_dataapproval_request.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_dataapproval_request.TenantScopeKey IS '租户作用域键';
COMMENT ON COLUMN fn_dataapproval_request.ScenarioKey IS '场景键';
COMMENT ON COLUMN fn_dataapproval_request.TargetEntityId IS '目标实体标识';
COMMENT ON COLUMN fn_dataapproval_request.StatusKey IS '状态键';
COMMENT ON COLUMN fn_dataapproval_request.BeforeSnapshotJson IS '变更前快照 JSON';
COMMENT ON COLUMN fn_dataapproval_request.AfterSnapshotJson IS '变更后快照 JSON';
COMMENT ON COLUMN fn_dataapproval_request.WorkflowInstanceId IS '关联工作流实例标识';
COMMENT ON COLUMN fn_dataapproval_request.WorkflowRevision IS '关联工作流实例修订号';
COMMENT ON COLUMN fn_dataapproval_request.WorkflowDefinitionVersionId IS '工作流定义版本标识';
COMMENT ON COLUMN fn_dataapproval_request.SubmittedByUserId IS '提交人用户标识';
COMMENT ON COLUMN fn_dataapproval_request.SubmittedAtUtc IS '提交时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_request.ResolvedAtUtc IS '结案时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_request.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_dataapproval_request.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_request.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_request.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_dataapproval_request.RecoveryStatusKey IS '恢复状态键';
COMMENT ON COLUMN fn_dataapproval_request.LastFailureCode IS '最近失败稳定错误码';
COMMENT ON COLUMN fn_dataapproval_request.LastFailureMessage IS '最近失败说明';
COMMENT ON COLUMN fn_dataapproval_request.LastRecoveryAttemptAtUtc IS '最近恢复尝试时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_request.RecoveryAttemptCount IS '恢复尝试次数';
COMMENT ON COLUMN fn_dataapproval_request.ApplicationStatusKey IS '业务应用状态键';
COMMENT ON COLUMN fn_dataapproval_request.LastApplicationFailureCode IS '最近应用失败稳定错误码';
COMMENT ON COLUMN fn_dataapproval_request.LastApplicationFailureMessage IS '最近应用失败说明';
COMMENT ON COLUMN fn_dataapproval_request.LastApplicationAttemptAtUtc IS '最近应用尝试时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_request.ApplicationAttemptCount IS '应用尝试次数';
COMMENT ON TABLE fn_dataapproval_request IS '数据审批请求表';
COMMENT ON COLUMN fn_dataapproval_scenario.Id IS '逻辑主键';
COMMENT ON COLUMN fn_dataapproval_scenario.TenantId IS '租户标识；Host 级为 NULL';
COMMENT ON COLUMN fn_dataapproval_scenario.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_dataapproval_scenario.TenantScopeKey IS '租户作用域键';
COMMENT ON COLUMN fn_dataapproval_scenario.ScenarioKey IS '场景键';
COMMENT ON COLUMN fn_dataapproval_scenario.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_dataapproval_scenario.WorkflowDefinitionKey IS '工作流定义键';
COMMENT ON COLUMN fn_dataapproval_scenario.WorkflowDefinitionVersionId IS '绑定的已发布工作流定义版本';
COMMENT ON COLUMN fn_dataapproval_scenario.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_scenario.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_dataapproval_scenario.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_dataapproval_scenario IS '数据审批场景绑定表';
COMMENT ON COLUMN fn_document_access_log.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_access_log.DocumentItemId IS '文档项标识';
COMMENT ON COLUMN fn_document_access_log.DocumentTitle IS '文档标题';
COMMENT ON COLUMN fn_document_access_log.AccessTypeKey IS '访问类型键';
COMMENT ON COLUMN fn_document_access_log.SourceKey IS '来源键';
COMMENT ON COLUMN fn_document_access_log.ActorUserId IS '操作者用户标识';
COMMENT ON COLUMN fn_document_access_log.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_document_access_log.ClientIpFingerprint IS '客户端 IP 指纹';
COMMENT ON COLUMN fn_document_access_log.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON COLUMN fn_document_access_log.OperationKey IS '逻辑访问身份，重试与 Range 请求归并';
COMMENT ON TABLE fn_document_access_log IS '文档访问日志表';
COMMENT ON COLUMN fn_document_category.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_category.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_document_category.ParentId IS '父级标识';
COMMENT ON COLUMN fn_document_category.Name IS '名称';
COMMENT ON COLUMN fn_document_category.SortOrder IS '排序顺序';
COMMENT ON COLUMN fn_document_category.IsDeleted IS '是否已软删除';
COMMENT ON COLUMN fn_document_category.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN fn_document_category.DeletedByUserId IS '删除人用户标识';
COMMENT ON COLUMN fn_document_category.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_document_category.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_document_category.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_document_category.Code IS '编码';
COMMENT ON COLUMN fn_document_category.Icon IS '图标';
COMMENT ON COLUMN fn_document_category.Color IS '颜色';
COMMENT ON COLUMN fn_document_category.Description IS '描述';
COMMENT ON TABLE fn_document_category IS '文档分类表';
COMMENT ON COLUMN fn_document_category_guard.Id IS '预生成的 UUID v7 Host 闸门标识';
COMMENT ON COLUMN fn_document_category_guard.Version IS '取得锁时递增的闸门版本';
COMMENT ON TABLE fn_document_category_guard IS '文档分类树事务闸门表';
COMMENT ON COLUMN fn_document_deletion_fact.Id IS '应用 UUID v7 审计标识';
COMMENT ON COLUMN fn_document_deletion_fact.DocumentId IS '被删除资源标识';
COMMENT ON COLUMN fn_document_deletion_fact.ActorUserId IS '永久删除操作者';
COMMENT ON COLUMN fn_document_deletion_fact.OccurredAtUtc IS '开始永久删除时间';
COMMENT ON COLUMN fn_document_deletion_fact.RetainUntilUtc IS '最小事实保留截止时间';
COMMENT ON COLUMN fn_document_deletion_fact.ReasonKey IS '删除原因机器码';
COMMENT ON COLUMN fn_document_deletion_fact.VersionCount IS '开始删除时版本数量';
COMMENT ON COLUMN fn_document_deletion_fact.PreviewTaskCount IS '开始删除时预览任务数量';
COMMENT ON TABLE fn_document_deletion_fact IS '文档永久删除最小事实，独立于父文档保留';
COMMENT ON COLUMN fn_document_item.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_item.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_document_item.CategoryId IS '分类标识';
COMMENT ON COLUMN fn_document_item.CurrentVersionId IS '当前版本标识';
COMMENT ON COLUMN fn_document_item.Title IS '标题';
COMMENT ON COLUMN fn_document_item.Description IS '描述';
COMMENT ON COLUMN fn_document_item.IsDeleted IS '是否已软删除';
COMMENT ON COLUMN fn_document_item.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN fn_document_item.DeletedByUserId IS '删除人用户标识';
COMMENT ON COLUMN fn_document_item.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_document_item.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_document_item.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_document_item.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_document_item.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_document_item.DocumentNo IS '文档编号';
COMMENT ON COLUMN fn_document_item.DocumentType IS '文档类型';
COMMENT ON COLUMN fn_document_item.SizeKb IS '大小(KB)';
COMMENT ON COLUMN fn_document_item.Thumbnail IS '缩略图';
COMMENT ON COLUMN fn_document_item.Status IS '状态';
COMMENT ON COLUMN fn_document_item.LastAccessTime IS '最后访问时间';
COMMENT ON COLUMN fn_document_item.AccessCount IS '访问次数';
COMMENT ON COLUMN fn_document_item.Sort IS '排序';
COMMENT ON COLUMN fn_document_item.VisibilityMode IS '文档可见模式，host 或 restricted';
COMMENT ON COLUMN fn_document_item.AccessRevision IS '文档访问修订号，撤销历史分享会话';
COMMENT ON COLUMN fn_document_item.LastVersionNumber IS '已提交版本最大编号，删除后不回退';
COMMENT ON COLUMN fn_document_item.IsPurging IS '永久删除正在分批清理，禁止恢复';
COMMENT ON TABLE fn_document_item IS '文档条目表';
COMMENT ON COLUMN fn_document_permission.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_permission.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_document_permission.DocumentId IS '文档标识';
COMMENT ON COLUMN fn_document_permission.UserId IS '用户标识';
COMMENT ON COLUMN fn_document_permission.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_document_permission.Actions IS '用户动作位集合，读写删分享独立组合';
COMMENT ON TABLE fn_document_permission IS '文档权限表';
COMMENT ON COLUMN fn_document_permission_audit.Id IS '应用生成的治理审计标识';
COMMENT ON COLUMN fn_document_permission_audit.DocumentId IS '文档标识，不级联删除审计';
COMMENT ON COLUMN fn_document_permission_audit.ActorUserId IS '受信任治理操作者';
COMMENT ON COLUMN fn_document_permission_audit.PreviousMode IS '变更前可见模式';
COMMENT ON COLUMN fn_document_permission_audit.NewMode IS '变更后可见模式';
COMMENT ON COLUMN fn_document_permission_audit.BeforeActionsJson IS '变更前动作集合';
COMMENT ON COLUMN fn_document_permission_audit.AfterActionsJson IS '变更后动作集合';
COMMENT ON COLUMN fn_document_permission_audit.CreatedAtUtc IS '治理提交时间';
COMMENT ON TABLE fn_document_permission_audit IS '文档权限治理审计表';
COMMENT ON COLUMN fn_document_preview_attempt.Id IS '应用 UUID v7 尝试标识';
COMMENT ON COLUMN fn_document_preview_attempt.TaskId IS '预览任务标识';
COMMENT ON COLUMN fn_document_preview_attempt.ClaimVersion IS '领取版本，用于拒绝迟到执行者';
COMMENT ON COLUMN fn_document_preview_attempt.StartedAtUtc IS '本次领取时间';
COMMENT ON COLUMN fn_document_preview_attempt.CompletedAtUtc IS '本次结束时间';
COMMENT ON COLUMN fn_document_preview_attempt.ErrorCode IS '稳定终止原因';
COMMENT ON TABLE fn_document_preview_attempt IS '文档预览领取尝试事实';
COMMENT ON COLUMN fn_document_preview_reference.Id IS '不可复用的应用 UUID v7 引用标识';
COMMENT ON COLUMN fn_document_preview_reference.DocumentId IS '文档标识，无级联关系';
COMMENT ON COLUMN fn_document_preview_reference.TaskId IS '预览任务标识';
COMMENT ON COLUMN fn_document_preview_reference.FileId IS '源或预留输出文件标识';
COMMENT ON COLUMN fn_document_preview_reference.Purpose IS 'source 或 output';
COMMENT ON COLUMN fn_document_preview_reference.StateKey IS 'preparing claimed 或 released';
COMMENT ON COLUMN fn_document_preview_reference.ReleaseAfterUtc IS '有效租约保护截止时间';
COMMENT ON COLUMN fn_document_preview_reference.CreatedAtUtc IS '意图创建时间';
COMMENT ON TABLE fn_document_preview_reference IS '文档预览源及输出的独立引用意图';
COMMENT ON COLUMN fn_document_preview_task.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_preview_task.DocumentItemId IS '文档项标识';
COMMENT ON COLUMN fn_document_preview_task.VersionId IS '版本标识';
COMMENT ON COLUMN fn_document_preview_task.DocumentTitle IS '文档标题';
COMMENT ON COLUMN fn_document_preview_task.SourceFileId IS '源文件标识';
COMMENT ON COLUMN fn_document_preview_task.SourceFileName IS '源文件名';
COMMENT ON COLUMN fn_document_preview_task.SourceMimeType IS '源 MIME 类型';
COMMENT ON COLUMN fn_document_preview_task.OutputFileId IS '输出文件标识';
COMMENT ON COLUMN fn_document_preview_task.StatusKey IS '状态键';
COMMENT ON COLUMN fn_document_preview_task.ProviderKey IS '存储提供程序键';
COMMENT ON COLUMN fn_document_preview_task.ErrorCode IS '错误码';
COMMENT ON COLUMN fn_document_preview_task.RequestedByUserId IS '请求人用户标识，匿名预览为空';
COMMENT ON COLUMN fn_document_preview_task.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_document_preview_task.StartedAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_document_preview_task.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_document_preview_task.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_document_preview_task.SourceReferenceId IS '源文件独立引用意图';
COMMENT ON COLUMN fn_document_preview_task.OutputReferenceId IS '输出文件独立引用意图';
COMMENT ON COLUMN fn_document_preview_task.OutputOwnerId IS '固定的文档创建者';
COMMENT ON COLUMN fn_document_preview_task.AttemptCount IS '已领取次数，含崩溃重领';
COMMENT ON COLUMN fn_document_preview_task.NextAttemptAtUtc IS '失败退避后可领取时间';
COMMENT ON COLUMN fn_document_preview_task.LeaseExpiresAtUtc IS '领取时固定的租约截止，热配置不提前回收';
COMMENT ON TABLE fn_document_preview_task IS 'Host 文档 Office 预览转换任务表';
COMMENT ON COLUMN fn_document_share.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_share.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_document_share.DocumentId IS '文档标识';
COMMENT ON COLUMN fn_document_share.ShareCode IS '分享码';
COMMENT ON COLUMN fn_document_share.PasswordHash IS '密码哈希';
COMMENT ON COLUMN fn_document_share.ExpireTime IS '过期时间';
COMMENT ON COLUMN fn_document_share.MaxAccessCount IS '最大访问次数';
COMMENT ON COLUMN fn_document_share.AccessCount IS '访问次数';
COMMENT ON COLUMN fn_document_share.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_document_share.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_document_share.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_document_share.PolicyRevision IS '分享策略修订号，不随访问计数变化';
COMMENT ON TABLE fn_document_share IS '文档分享表';
COMMENT ON COLUMN fn_document_share_session.Id IS '应用生成的分享会话标识';
COMMENT ON COLUMN fn_document_share_session.ShareId IS '分享标识';
COMMENT ON COLUMN fn_document_share_session.DocumentId IS '文档标识';
COMMENT ON COLUMN fn_document_share_session.VersionId IS '固定文件版本标识';
COMMENT ON COLUMN fn_document_share_session.RequestKey IS '一次打开的请求幂等键';
COMMENT ON COLUMN fn_document_share_session.AccessRevision IS '文档授权修订';
COMMENT ON COLUMN fn_document_share_session.PolicyRevision IS '分享策略修订';
COMMENT ON COLUMN fn_document_share_session.CreatedAtUtc IS '首次扣次时间';
COMMENT ON COLUMN fn_document_share_session.ExpiresAtUtc IS '不可延长的会话到期时间';
COMMENT ON TABLE fn_document_share_session IS '文档分享访问会话表';
COMMENT ON COLUMN fn_document_tag.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_tag.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_document_tag.Name IS '名称';
COMMENT ON COLUMN fn_document_tag.IsDeleted IS '是否已软删除';
COMMENT ON COLUMN fn_document_tag.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN fn_document_tag.DeletedByUserId IS '删除人用户标识';
COMMENT ON COLUMN fn_document_tag.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_document_tag.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_document_tag.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_document_tag.Color IS '颜色';
COMMENT ON COLUMN fn_document_tag.UseCount IS '使用次数';
COMMENT ON COLUMN fn_document_tag.Code IS '编码';
COMMENT ON COLUMN fn_document_tag.Icon IS '图标';
COMMENT ON COLUMN fn_document_tag.Description IS '描述';
COMMENT ON TABLE fn_document_tag IS '文档标签表';
COMMENT ON COLUMN fn_document_tag_assignment.DocumentItemId IS '文档项标识';
COMMENT ON COLUMN fn_document_tag_assignment.TagId IS '标签标识';
COMMENT ON COLUMN fn_document_tag_assignment.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON TABLE fn_document_tag_assignment IS '文档标签关联表';
COMMENT ON COLUMN fn_document_taxonomy_write_guard.Id IS '应用生成的固定 UUID v7 技术行标识';
COMMENT ON COLUMN fn_document_taxonomy_write_guard.TenantId IS '仅 Host 技术行，固定为 NULL';
COMMENT ON TABLE fn_document_taxonomy_write_guard IS 'Host 分类与标签目录事务门禁';
COMMENT ON COLUMN fn_document_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_version.DocumentItemId IS '文档项标识';
COMMENT ON COLUMN fn_document_version.FileId IS '文件标识';
COMMENT ON COLUMN fn_document_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_document_version.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_document_version.SizeBytes IS '大小(字节)';
COMMENT ON COLUMN fn_document_version.UploadedByUserId IS '上传人用户标识';
COMMENT ON COLUMN fn_document_version.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_document_version.ChangeDescription IS '变更说明';
COMMENT ON COLUMN fn_document_version.FileName IS '文件名';
COMMENT ON COLUMN fn_document_version.MimeType IS 'MIME 类型';
COMMENT ON COLUMN fn_document_version.Extension IS '文件扩展名';
COMMENT ON TABLE fn_document_version IS '文档版本表';
COMMENT ON COLUMN fn_document_version_deletion_audit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_version_deletion_audit.DocumentItemId IS '文档项标识';
COMMENT ON COLUMN fn_document_version_deletion_audit.VersionId IS '版本标识';
COMMENT ON COLUMN fn_document_version_deletion_audit.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_document_version_deletion_audit.FileId IS '文件标识';
COMMENT ON COLUMN fn_document_version_deletion_audit.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_document_version_deletion_audit.SizeBytes IS '大小(字节)';
COMMENT ON COLUMN fn_document_version_deletion_audit.UploadedByUserId IS '上传人用户标识';
COMMENT ON COLUMN fn_document_version_deletion_audit.VersionCreatedAtUtc IS 'Version Created At(UTC)';
COMMENT ON COLUMN fn_document_version_deletion_audit.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN fn_document_version_deletion_audit.DeletedByUserId IS '删除人用户标识';
COMMENT ON COLUMN fn_document_version_deletion_audit.DeletedBySourceKey IS '删除来源键';
COMMENT ON COLUMN fn_document_version_deletion_audit.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_document_version_deletion_audit IS '文档历史版本删除审计表';
COMMENT ON COLUMN fn_document_version_operation.Id IS '应用生成的操作标识';
COMMENT ON COLUMN fn_document_version_operation.RequestKey IS '调用者提供的请求幂等键';
COMMENT ON COLUMN fn_document_version_operation.DocumentId IS '文档标识';
COMMENT ON COLUMN fn_document_version_operation.ActorUserId IS '受信调用者';
COMMENT ON COLUMN fn_document_version_operation.VersionId IS '已提交版本标识';
COMMENT ON COLUMN fn_document_version_operation.FileId IS '输入文件标识';
COMMENT ON COLUMN fn_document_version_operation.ChangeDescription IS '版本变更说明';
COMMENT ON COLUMN fn_document_version_operation.CreatedAtUtc IS '提交时间';
COMMENT ON TABLE fn_document_version_operation IS '文档版本幂等操作表';
COMMENT ON COLUMN fn_document_version_retention_setting.Id IS '逻辑主键';
COMMENT ON COLUMN fn_document_version_retention_setting.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_document_version_retention_setting.MinimumRetainedVersionsPerItem IS 'Minimum Retained Versions Per Item';
COMMENT ON COLUMN fn_document_version_retention_setting.MaximumRetainedHistoryVersions IS 'Maximum Retained History Versions';
COMMENT ON COLUMN fn_document_version_retention_setting.PollSeconds IS 'Poll Seconds';
COMMENT ON COLUMN fn_document_version_retention_setting.BatchSize IS 'Batch Size';
COMMENT ON COLUMN fn_document_version_retention_setting.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_document_version_retention_setting.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_document_version_retention_setting IS '文档version retention setting表';
COMMENT ON COLUMN fn_files_file.Id IS '逻辑主键';
COMMENT ON COLUMN fn_files_file.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_files_file.OriginalFileName IS '原始文件名';
COMMENT ON COLUMN fn_files_file.ContentType IS '内容类型';
COMMENT ON COLUMN fn_files_file.SizeBytes IS '大小(字节)';
COMMENT ON COLUMN fn_files_file.StorageKey IS '存储键';
COMMENT ON COLUMN fn_files_file.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_files_file.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_files_file.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_files_file.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON COLUMN fn_files_file.UploadOperationKey IS '受控上传操作幂等键，未知发布结果禁止盲目重传';
COMMENT ON TABLE fn_files_file IS '文件文件表';
COMMENT ON COLUMN fn_files_file_reference_claim.Id IS '逻辑主键';
COMMENT ON COLUMN fn_files_file_reference_claim.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_files_file_reference_claim.FileId IS '文件标识';
COMMENT ON COLUMN fn_files_file_reference_claim.ConsumerModule IS '消费方模块';
COMMENT ON COLUMN fn_files_file_reference_claim.ConsumerReferenceId IS '消费方引用标识';
COMMENT ON COLUMN fn_files_file_reference_claim.State IS '状态';
COMMENT ON COLUMN fn_files_file_reference_claim.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_files_file_reference_claim.SizeBytes IS '大小(字节)';
COMMENT ON COLUMN fn_files_file_reference_claim.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_files_file_reference_claim.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_files_file_reference_claim.ConfirmedAtUtc IS '确认时间(UTC)';
COMMENT ON COLUMN fn_files_file_reference_claim.ReleasedAtUtc IS '释放时间(UTC)';
COMMENT ON TABLE fn_files_file_reference_claim IS '文件文件引用声明表';
COMMENT ON COLUMN fn_files_folder.Id IS '逻辑主键';
COMMENT ON COLUMN fn_files_folder.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_files_folder.ParentId IS '父级标识';
COMMENT ON COLUMN fn_files_folder.Name IS '名称';
COMMENT ON COLUMN fn_files_folder.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_files_folder.Revision IS '修订号';
COMMENT ON COLUMN fn_files_folder.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_files_folder.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_files_folder.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_files_folder.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_files_folder.DeletedAtUtc IS '删除时间(UTC)';
COMMENT ON TABLE fn_files_folder IS '文件虚拟目录表';
COMMENT ON COLUMN fn_files_read_capability.Id IS '不透明读取能力UUID v7';
COMMENT ON COLUMN fn_files_read_capability.CallId IS '固定Workflow调用身份，无跨模块外键';
COMMENT ON COLUMN fn_files_read_capability.IssuerTenantId IS '签发租户，空表示Host';
COMMENT ON COLUMN fn_files_read_capability.IssuerScopeKey IS '可信签发作用域';
COMMENT ON COLUMN fn_files_read_capability.RecipientTenantId IS '接收租户，空表示Host';
COMMENT ON COLUMN fn_files_read_capability.RecipientScopeKey IS '固定可信接收作用域';
COMMENT ON COLUMN fn_files_read_capability.DirectionKey IS 'input或result协议方向';
COMMENT ON COLUMN fn_files_read_capability.FieldKey IS '最初接收方字段键';
COMMENT ON COLUMN fn_files_read_capability.SourceFileId IS 'Files内部原文件身份，不返回接收方';
COMMENT ON COLUMN fn_files_read_capability.OwnerReferenceId IS '本地活动引用或租户资源所有权身份';
COMMENT ON COLUMN fn_files_read_capability.OriginalFileName IS '安全下载名快照';
COMMENT ON COLUMN fn_files_read_capability.ContentType IS '内容类型快照';
COMMENT ON COLUMN fn_files_read_capability.SizeBytes IS '实际文件字节数快照';
COMMENT ON COLUMN fn_files_read_capability.ContentHash IS '固定小写SHA256内容摘要';
COMMENT ON COLUMN fn_files_read_capability.StatusKey IS 'active或revoked状态';
COMMENT ON COLUMN fn_files_read_capability.ExpiresAtUtc IS '不可延长的读取截止UTC';
COMMENT ON COLUMN fn_files_read_capability.CreatedAtUtc IS '能力首次签发UTC';
COMMENT ON COLUMN fn_files_read_capability.RevokedAtUtc IS '撤销或到期收敛UTC';
COMMENT ON COLUMN fn_files_read_capability.Revision IS '单调修订号';
COMMENT ON TABLE fn_files_read_capability IS 'Workflow关联的不透明文件读取能力，接收方不获得原文件身份';
COMMENT ON COLUMN fn_files_tenant_resource_file.Id IS '文件 UUID v7 标识';
COMMENT ON COLUMN fn_files_tenant_resource_file.TenantId IS '所属租户';
COMMENT ON COLUMN fn_files_tenant_resource_file.OwnerModuleKey IS '资源所属模块稳定键';
COMMENT ON COLUMN fn_files_tenant_resource_file.ResourceId IS '所属业务资源标识';
COMMENT ON COLUMN fn_files_tenant_resource_file.OriginalFileName IS '安全下载文件名';
COMMENT ON COLUMN fn_files_tenant_resource_file.ContentType IS '内容类型';
COMMENT ON COLUMN fn_files_tenant_resource_file.SizeBytes IS '实际文件字节数';
COMMENT ON COLUMN fn_files_tenant_resource_file.ContentHash IS '实际内容 SHA-256 摘要';
COMMENT ON COLUMN fn_files_tenant_resource_file.ProviderKey IS '存储提供程序稳定键';
COMMENT ON COLUMN fn_files_tenant_resource_file.StorageKey IS 'Files 生成的不可外传对象键';
COMMENT ON COLUMN fn_files_tenant_resource_file.StatusKey IS '上传发布及释放状态';
COMMENT ON COLUMN fn_files_tenant_resource_file.CreatedByUserId IS '已授权创建主体';
COMMENT ON COLUMN fn_files_tenant_resource_file.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON TABLE fn_files_tenant_resource_file IS '租户业务资源文件所有权与上传生命周期';
COMMENT ON COLUMN fn_goview_project.Id IS '逻辑主键';
COMMENT ON COLUMN fn_goview_project.ProjectKey IS '项目稳定键';
COMMENT ON COLUMN fn_goview_project.Name IS '名称';
COMMENT ON COLUMN fn_goview_project.CanvasJson IS 'Canvas(JSON)';
COMMENT ON COLUMN fn_goview_project.LatestPublishedVersionNumber IS '最新已发布版本号';
COMMENT ON COLUMN fn_goview_project.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_goview_project.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_goview_project.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_goview_project.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_goview_project IS 'GoView项目表';
COMMENT ON COLUMN fn_goview_project_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_goview_project_version.ProjectId IS '项目标识';
COMMENT ON COLUMN fn_goview_project_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_goview_project_version.CanvasJson IS 'Canvas(JSON)';
COMMENT ON COLUMN fn_goview_project_version.ChangeNote IS '变更说明';
COMMENT ON COLUMN fn_goview_project_version.PublishedByUserId IS '发布人用户标识';
COMMENT ON COLUMN fn_goview_project_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON TABLE fn_goview_project_version IS 'GoView项目版本表';
COMMENT ON COLUMN fn_identity_account_challenge.ChallengeId IS '逻辑主键';
COMMENT ON COLUMN fn_identity_account_challenge.Purpose IS '挑战用途';
COMMENT ON COLUMN fn_identity_account_challenge.NormalizedEmail IS '规范化邮箱';
COMMENT ON COLUMN fn_identity_account_challenge.CredentialHash IS '凭据摘要';
COMMENT ON COLUMN fn_identity_account_challenge.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON COLUMN fn_identity_account_challenge.ConsumedAtUtc IS '消费时间(UTC)';
COMMENT ON COLUMN fn_identity_account_challenge.AttemptCount IS '尝试次数';
COMMENT ON COLUMN fn_identity_account_challenge.MaxAttempts IS '最大尝试次数';
COMMENT ON COLUMN fn_identity_account_challenge.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_identity_account_challenge.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_account_challenge.DeliveryStateKey IS '投递结果机器码；空值仅表示迁移前旧挑战';
COMMENT ON COLUMN fn_identity_account_challenge.DeliveryCompletedAtUtc IS '投递结果持久化时间(UTC)';
COMMENT ON COLUMN fn_identity_account_challenge.DeliveryReconciledAtUtc IS '未确认投递撤销对账时间(UTC)';
COMMENT ON TABLE fn_identity_account_challenge IS '身份认证账号操作挑战表';
COMMENT ON COLUMN fn_identity_api_key.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_api_key.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_api_key.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_identity_api_key.KeyPrefix IS '密钥前缀';
COMMENT ON COLUMN fn_identity_api_key.KeyHash IS '密钥哈希';
COMMENT ON COLUMN fn_identity_api_key.PermissionsJson IS '权限集合(JSON)';
COMMENT ON COLUMN fn_identity_api_key.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON COLUMN fn_identity_api_key.IsActive IS '是否启用';
COMMENT ON COLUMN fn_identity_api_key.LastUsedAtUtc IS '最后使用时间(UTC)';
COMMENT ON COLUMN fn_identity_api_key.DisabledAtUtc IS '禁用时间(UTC)';
COMMENT ON COLUMN fn_identity_api_key.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_api_key.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_api_key.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_api_key IS '身份认证API 密钥表';
COMMENT ON COLUMN fn_identity_auth_audit.UsernameFingerprint IS '用户名指纹';
COMMENT ON COLUMN fn_identity_auth_audit.EventType IS '事件类型';
COMMENT ON COLUMN fn_identity_auth_audit.ResultCode IS '结果码';
COMMENT ON COLUMN fn_identity_auth_audit.Succeeded IS '是否成功';
COMMENT ON COLUMN fn_identity_auth_audit.IpAddress IS 'IP 地址';
COMMENT ON COLUMN fn_identity_auth_audit.UserAgent IS '用户代理';
COMMENT ON COLUMN fn_identity_auth_audit.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_identity_auth_audit.TraceId IS '请求追踪标识';
COMMENT ON COLUMN fn_identity_auth_audit.AuthenticationMethod IS '认证方式';
COMMENT ON COLUMN fn_identity_auth_audit.ClientId IS 'OIDC 客户端标识';
COMMENT ON COLUMN fn_identity_auth_audit.CenterSessionId IS '中心会话标识';
COMMENT ON COLUMN fn_identity_auth_audit.ApplicationSessionId IS '应用会话标识';
COMMENT ON COLUMN fn_identity_auth_audit.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_identity_auth_audit IS '身份认证审计事件';
COMMENT ON COLUMN fn_identity_browser_session.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_identity_browser_session.HandleHash IS '随机 Cookie 句柄的 SHA256 摘要';
COMMENT ON COLUMN fn_identity_browser_session.Ciphertext IS 'Data Protection 保护的令牌与防伪载荷';
COMMENT ON COLUMN fn_identity_browser_session.ExpiresAtUtc IS '浏览器会话绝对过期时间';
COMMENT ON COLUMN fn_identity_browser_session.Version IS '票据凭据版本';
COMMENT ON COLUMN fn_identity_browser_session.RefreshLeaseId IS '刷新或上下文变更租约标识';
COMMENT ON COLUMN fn_identity_browser_session.RefreshLeaseUntilUtc IS '租约过期时间，过期后必须重新登录';
COMMENT ON TABLE fn_identity_browser_session IS 'OIDC 浏览器服务端票据与刷新租约';
COMMENT ON COLUMN fn_identity_ldap_connection.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_ldap_connection.TenantId IS '所属租户标识；为空表示 Host 级配置';
COMMENT ON COLUMN fn_identity_ldap_connection.Name IS '显示名称';
COMMENT ON COLUMN fn_identity_ldap_connection.Host IS 'LDAP 主机名';
COMMENT ON COLUMN fn_identity_ldap_connection.Port IS 'LDAP 端口';
COMMENT ON COLUMN fn_identity_ldap_connection.UseTls IS '是否启用 TLS';
COMMENT ON COLUMN fn_identity_ldap_connection.BaseDn IS '目录根 DN';
COMMENT ON COLUMN fn_identity_ldap_connection.BindDn IS '服务账号绑定 DN';
COMMENT ON COLUMN fn_identity_ldap_connection.BindPasswordProtected IS '受保护的服务账号密码';
COMMENT ON COLUMN fn_identity_ldap_connection.UserSearchFilter IS '用户搜索过滤器模板';
COMMENT ON COLUMN fn_identity_ldap_connection.UserAccountAttribute IS '用户账号属性名';
COMMENT ON COLUMN fn_identity_ldap_connection.EmployeeIdAttribute IS '工号属性名';
COMMENT ON COLUMN fn_identity_ldap_connection.DepartmentCodeAttribute IS '部门编码属性名';
COMMENT ON COLUMN fn_identity_ldap_connection.SyncSearchBaseDn IS '同步预览允许的搜索根 DN';
COMMENT ON COLUMN fn_identity_ldap_connection.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_identity_ldap_connection.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_ldap_connection.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_ldap_connection.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_ldap_connection IS 'LDAP 目录连接配置表';
COMMENT ON COLUMN fn_identity_member_seat_operation.Id IS '工作项逻辑 UUID v7';
COMMENT ON COLUMN fn_identity_member_seat_operation.RequestKey IS '租户内稳定请求身份';
COMMENT ON COLUMN fn_identity_member_seat_operation.TenantId IS '可信目标租户标识';
COMMENT ON COLUMN fn_identity_member_seat_operation.UserId IS '待激活账号标识';
COMMENT ON COLUMN fn_identity_member_seat_operation.MemberId IS '本模块成员关系标识';
COMMENT ON COLUMN fn_identity_member_seat_operation.InvitationId IS '可空的原始邀请标识';
COMMENT ON COLUMN fn_identity_member_seat_operation.PreviousRole IS '激活失败时的原始成员角色';
COMMENT ON COLUMN fn_identity_member_seat_operation.PreviousStatus IS '激活失败时的原始成员状态';
COMMENT ON COLUMN fn_identity_member_seat_operation.MemberVersion IS '待激活成员的冻结并发版本';
COMMENT ON COLUMN fn_identity_member_seat_operation.InvitationVersion IS '接受邀请后的冻结并发版本';
COMMENT ON COLUMN fn_identity_member_seat_operation.Phase IS '席位恢复阶段';
COMMENT ON COLUMN fn_identity_member_seat_operation.RequestHash IS '不含密码的创建请求摘要';
COMMENT ON COLUMN fn_identity_member_seat_operation.ErrorCode IS '稳定失败机器码';
COMMENT ON COLUMN fn_identity_member_seat_operation.CreatedAtUtc IS '工作项创建时间 UTC';
COMMENT ON COLUMN fn_identity_member_seat_operation.DueAtUtc IS '下次恢复时间 UTC';
COMMENT ON COLUMN fn_identity_member_seat_operation.LeaseId IS '当前执行租约身份';
COMMENT ON COLUMN fn_identity_member_seat_operation.LeaseUntilUtc IS '当前执行租约截止 UTC';
COMMENT ON COLUMN fn_identity_member_seat_operation.Version IS '工作项乐观并发版本';
COMMENT ON COLUMN fn_identity_member_seat_operation.Attempt IS '已取消后的新业务尝试序号，不复用旧配额消费键';
COMMENT ON COLUMN fn_identity_member_seat_operation.RegistrationWayId IS '开放注册的来源方式；邀请与管理员开通为空';
COMMENT ON TABLE fn_identity_member_seat_operation IS '成员席位激活与取消的持久恢复工作项';
COMMENT ON COLUMN fn_identity_navigation.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_navigation.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_identity_navigation.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_identity_navigation.ParentId IS '父级标识';
COMMENT ON COLUMN fn_identity_navigation.RouteName IS '路由名称';
COMMENT ON COLUMN fn_identity_navigation.Path IS '路由路径';
COMMENT ON COLUMN fn_identity_navigation.ComponentKey IS '组件键';
COMMENT ON COLUMN fn_identity_navigation.Title IS '标题';
COMMENT ON COLUMN fn_identity_navigation.Caption IS '显示标题';
COMMENT ON COLUMN fn_identity_navigation.Icon IS '图标';
COMMENT ON COLUMN fn_identity_navigation.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_identity_navigation.RequiredPermission IS '所需权限码';
COMMENT ON COLUMN fn_identity_navigation.IsSystem IS '是否系统内置';
COMMENT ON COLUMN fn_identity_navigation.IsActive IS '是否启用';
COMMENT ON COLUMN fn_identity_navigation.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_navigation.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_navigation.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_navigation IS '身份认证导航菜单表';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.Id IS '状态标识（同时作为 OAuth state）';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.ProviderKey IS '提供程序机器码';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.CodeVerifier IS 'PKCE code_verifier';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.Nonce IS 'OIDC nonce';
COMMENT ON COLUMN fn_identity_oauth_authorization_state."MODE" IS 'login 或 bind';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.UserId IS 'bind 模式下的当前用户';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.ReturnUrl IS '完成后重定向地址';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_oauth_authorization_state.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON TABLE fn_identity_oauth_authorization_state IS 'OAuth/OIDC 授权状态临时表（多实例安全）';
COMMENT ON COLUMN fn_identity_oauth_provider.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oauth_provider.ProviderKey IS '稳定机器码';
COMMENT ON COLUMN fn_identity_oauth_provider.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_identity_oauth_provider.Authority IS 'OIDC Issuer URL';
COMMENT ON COLUMN fn_identity_oauth_provider.ClientId IS '客户端标识';
COMMENT ON COLUMN fn_identity_oauth_provider.ClientSecretProtected IS '受保护的客户端密钥';
COMMENT ON COLUMN fn_identity_oauth_provider.Scopes IS '授权范围';
COMMENT ON COLUMN fn_identity_oauth_provider.RedirectPath IS '回调路径';
COMMENT ON COLUMN fn_identity_oauth_provider.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_identity_oauth_provider.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_oauth_provider.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_oauth_provider.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_oauth_provider IS 'OAuth/OIDC 身份提供程序配置表';
COMMENT ON COLUMN fn_identity_oauth_user_link.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oauth_user_link.UserId IS '本地用户标识';
COMMENT ON COLUMN fn_identity_oauth_user_link.ProviderKey IS '提供程序机器码';
COMMENT ON COLUMN fn_identity_oauth_user_link.Subject IS '外部主体标识';
COMMENT ON COLUMN fn_identity_oauth_user_link.Email IS '外部邮箱（仅元数据）';
COMMENT ON COLUMN fn_identity_oauth_user_link.EmailVerified IS '邮箱是否已验证';
COMMENT ON COLUMN fn_identity_oauth_user_link.DisplayName IS '外部显示名称';
COMMENT ON COLUMN fn_identity_oauth_user_link.LinkedAtUtc IS '绑定时间(UTC)';
COMMENT ON COLUMN fn_identity_oauth_user_link.LastUsedAtUtc IS '最近使用时间(UTC)';
COMMENT ON COLUMN fn_identity_oauth_user_link.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_oauth_user_link IS 'OAuth/OIDC 外部身份与本地用户绑定表';
COMMENT ON COLUMN fn_identity_oidc_application.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oidc_application.ClientId IS '客户端标识';
COMMENT ON COLUMN fn_identity_oidc_application.ClientSecret IS '客户端密钥';
COMMENT ON COLUMN fn_identity_oidc_application.ConsentType IS '同意类型';
COMMENT ON COLUMN fn_identity_oidc_application.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_identity_oidc_application.DisplayNamesJson IS '本地化显示名称 JSON';
COMMENT ON COLUMN fn_identity_oidc_application.PermissionsJson IS '权限 JSON';
COMMENT ON COLUMN fn_identity_oidc_application.PostLogoutRedirectUrisJson IS '退出回调 JSON';
COMMENT ON COLUMN fn_identity_oidc_application.PropertiesJson IS '附加属性 JSON';
COMMENT ON COLUMN fn_identity_oidc_application.RedirectUrisJson IS '回调地址 JSON';
COMMENT ON COLUMN fn_identity_oidc_application.RequirementsJson IS '要求 JSON';
COMMENT ON COLUMN fn_identity_oidc_application.ApplicationType IS '应用类型';
COMMENT ON COLUMN fn_identity_oidc_application.JsonWebKeySetJson IS 'JWKS JSON';
COMMENT ON COLUMN fn_identity_oidc_application.SettingsJson IS '设置 JSON';
COMMENT ON COLUMN fn_identity_oidc_application.ClientType IS '客户端类型';
COMMENT ON COLUMN fn_identity_oidc_application.Version IS '乐观版本';
COMMENT ON COLUMN fn_identity_oidc_application.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_application.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_identity_oidc_application IS 'Identity OIDC 客户端应用表';
COMMENT ON COLUMN fn_identity_oidc_application_session.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oidc_application_session.CenterSessionId IS '中心会话标识';
COMMENT ON COLUMN fn_identity_oidc_application_session.OidcApplicationId IS 'OIDC 客户端应用标识';
COMMENT ON COLUMN fn_identity_oidc_application_session.ClientId IS 'OAuth client_id';
COMMENT ON COLUMN fn_identity_oidc_application_session.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_oidc_application_session.ActorScope IS '演员原始作用域';
COMMENT ON COLUMN fn_identity_oidc_application_session.EffectiveScope IS '当前有效作用域';
COMMENT ON COLUMN fn_identity_oidc_application_session.ActiveTenantId IS '活动租户标识';
COMMENT ON COLUMN fn_identity_oidc_application_session.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_application_session.ExpiresAtUtc IS '过期 UTC';
COMMENT ON COLUMN fn_identity_oidc_application_session.RevokedAtUtc IS '撤销 UTC';
COMMENT ON COLUMN fn_identity_oidc_application_session.Version IS '乐观版本';
COMMENT ON COLUMN fn_identity_oidc_application_session.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_identity_oidc_application_session IS 'Identity OIDC 应用会话表';
COMMENT ON COLUMN fn_identity_oidc_authorization.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oidc_authorization.ApplicationId IS '所属客户端';
COMMENT ON COLUMN fn_identity_oidc_authorization.CreationDateUtc IS '授权创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_authorization.PropertiesJson IS '附加属性 JSON';
COMMENT ON COLUMN fn_identity_oidc_authorization.ScopesJson IS '作用域 JSON';
COMMENT ON COLUMN fn_identity_oidc_authorization.Status IS '状态';
COMMENT ON COLUMN fn_identity_oidc_authorization.Subject IS '主体';
COMMENT ON COLUMN fn_identity_oidc_authorization.Type IS '授权类型';
COMMENT ON COLUMN fn_identity_oidc_authorization.Version IS '乐观版本';
COMMENT ON COLUMN fn_identity_oidc_authorization.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_authorization.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_identity_oidc_authorization IS 'Identity OIDC 授权表';
COMMENT ON COLUMN fn_identity_oidc_center_session.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oidc_center_session.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_oidc_center_session.SecurityStamp IS '创建时安全戳快照';
COMMENT ON COLUMN fn_identity_oidc_center_session.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_center_session.ExpiresAtUtc IS '过期 UTC';
COMMENT ON COLUMN fn_identity_oidc_center_session.RevokedAtUtc IS '撤销 UTC';
COMMENT ON COLUMN fn_identity_oidc_center_session.Version IS '乐观版本';
COMMENT ON COLUMN fn_identity_oidc_center_session.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_identity_oidc_center_session IS 'Identity OIDC 中心会话表';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.Id IS '应用端 UUID v7，亦为 logout_token 的稳定 jti';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.CenterSessionId IS '应撤销的中心浏览器会话 sid';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.UserId IS '会话所属用户 sub';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.ClientId IS '接收方 client_id 和令牌 audience';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.TargetUri IS '撤销事务冻结的部署许可 HTTPS 接收端';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.StatusKey IS 'pending delivered 或 failed';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.AttemptCount IS '本轮已领取投递次数';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.NextAttemptAtUtc IS '下次可重试时间';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.LeaseId IS 'Worker 本次投递租约标识';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.LeaseUntilUtc IS 'Worker 租约截止时间';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.LastErrorCode IS '不含令牌或异常详情的稳定失败码';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.CreatedAtUtc IS '首次投递意图时间';
COMMENT ON COLUMN fn_identity_oidc_logout_delivery.DeliveredAtUtc IS '确认送达时间';
COMMENT ON TABLE fn_identity_oidc_logout_delivery IS 'OIDC 标准退出通知投递状态';
COMMENT ON COLUMN fn_identity_oidc_scope.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oidc_scope.Name IS '作用域名称';
COMMENT ON COLUMN fn_identity_oidc_scope.Description IS '描述';
COMMENT ON COLUMN fn_identity_oidc_scope.DescriptionsJson IS '本地化描述 JSON';
COMMENT ON COLUMN fn_identity_oidc_scope.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_identity_oidc_scope.DisplayNamesJson IS '本地化显示名称 JSON';
COMMENT ON COLUMN fn_identity_oidc_scope.PropertiesJson IS '附加属性 JSON';
COMMENT ON COLUMN fn_identity_oidc_scope.ResourcesJson IS '资源 JSON';
COMMENT ON COLUMN fn_identity_oidc_scope.Version IS '乐观版本';
COMMENT ON COLUMN fn_identity_oidc_scope.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_scope.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_identity_oidc_scope IS 'Identity OIDC 作用域表';
COMMENT ON COLUMN fn_identity_oidc_signing_key.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_identity_oidc_signing_key.KeyId IS '不可重新绑定材料的 kid';
COMMENT ON COLUMN fn_identity_oidc_signing_key.PublicKeyHash IS '规范公钥 DER 的 SHA256';
COMMENT ON COLUMN fn_identity_oidc_signing_key.PublishedAtUtc IS '公钥登记时间 UTC';
COMMENT ON COLUMN fn_identity_oidc_signing_key.LastActivatedAtUtc IS '最近激活时间 UTC';
COMMENT ON COLUMN fn_identity_oidc_signing_key.RetireAfterUtc IS '所有合法协议令牌覆盖后的最早退役时间 UTC';
COMMENT ON COLUMN fn_identity_oidc_signing_key.IsRetired IS '已退役标志且不可重新激活';
COMMENT ON COLUMN fn_identity_oidc_signing_key.Version IS '治理行并发版本';
COMMENT ON TABLE fn_identity_oidc_signing_key IS 'OIDC 签名公钥指纹与受控生命周期';
COMMENT ON COLUMN fn_identity_oidc_signing_node.Id IS '进程独立 UUID v7，重启不得继承';
COMMENT ON COLUMN fn_identity_oidc_signing_node.RoleKey IS '签名角色 api 或 worker';
COMMENT ON COLUMN fn_identity_oidc_signing_node.SigningManifest IS '本节点全部公开签名材料摘要';
COMMENT ON COLUMN fn_identity_oidc_signing_node.EncryptionFingerprint IS '共享协议加密与令牌期限配置摘要';
COMMENT ON COLUMN fn_identity_oidc_signing_node.PrivateKeysJson IS '本节点持有私钥的 kid 列表，不含私钥';
COMMENT ON COLUMN fn_identity_oidc_signing_node.PolicyVersion IS '本节点已观察的持久化策略版本';
COMMENT ON COLUMN fn_identity_oidc_signing_node.ExpiresAtUtc IS '就绪租约到期时间 UTC';
COMMENT ON COLUMN fn_identity_oidc_signing_node.UpdatedAtUtc IS '最近就绪确认时间 UTC';
COMMENT ON TABLE fn_identity_oidc_signing_node IS 'OIDC 签名进程的短期就绪租约';
COMMENT ON COLUMN fn_identity_oidc_signing_policy.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_identity_oidc_signing_policy.PolicyKey IS '固定 default 策略标识';
COMMENT ON COLUMN fn_identity_oidc_signing_policy.ActiveKeyId IS '当前用于签发的密钥标识，不包含秘密';
COMMENT ON COLUMN fn_identity_oidc_signing_policy.Version IS '持久化策略版本';
COMMENT ON COLUMN fn_identity_oidc_signing_policy.UpdatedAtUtc IS '最近激活时间';
COMMENT ON TABLE fn_identity_oidc_signing_policy IS 'OIDC 集群活动签名策略';
COMMENT ON COLUMN fn_identity_oidc_token.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_oidc_token.ApplicationId IS '所属客户端';
COMMENT ON COLUMN fn_identity_oidc_token.AuthorizationId IS '所属授权';
COMMENT ON COLUMN fn_identity_oidc_token.CreationDateUtc IS '创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_token.ExpirationDateUtc IS '过期 UTC';
COMMENT ON COLUMN fn_identity_oidc_token.Payload IS '载荷';
COMMENT ON COLUMN fn_identity_oidc_token.PropertiesJson IS '附加属性 JSON';
COMMENT ON COLUMN fn_identity_oidc_token.RedemptionDateUtc IS '兑换 UTC';
COMMENT ON COLUMN fn_identity_oidc_token.ReferenceId IS '引用标识';
COMMENT ON COLUMN fn_identity_oidc_token.Status IS '状态';
COMMENT ON COLUMN fn_identity_oidc_token.Subject IS '主体';
COMMENT ON COLUMN fn_identity_oidc_token.Type IS '令牌类型';
COMMENT ON COLUMN fn_identity_oidc_token.Version IS '乐观版本';
COMMENT ON COLUMN fn_identity_oidc_token.CreatedAtUtc IS '创建 UTC';
COMMENT ON COLUMN fn_identity_oidc_token.UpdatedAtUtc IS '更新 UTC';
COMMENT ON TABLE fn_identity_oidc_token IS 'Identity OIDC 令牌表';
COMMENT ON COLUMN fn_identity_open_access_client.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_open_access_client.ApiKeyId IS '绑定的 API Key 标识';
COMMENT ON COLUMN fn_identity_open_access_client.Name IS '应用名称';
COMMENT ON COLUMN fn_identity_open_access_client.Description IS '应用描述';
COMMENT ON COLUMN fn_identity_open_access_client.Remark IS '管理员备注';
COMMENT ON COLUMN fn_identity_open_access_client.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_identity_open_access_client.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_open_access_client.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_open_access_client.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_open_access_client IS 'OpenAccess 接入方应用表';
COMMENT ON COLUMN fn_identity_organization_unit_projection.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_identity_organization_unit_projection.UnitId IS '机构单元标识';
COMMENT ON COLUMN fn_identity_organization_unit_projection.Name IS '名称';
COMMENT ON COLUMN fn_identity_organization_unit_projection.IsActive IS '是否启用';
COMMENT ON COLUMN fn_identity_organization_unit_projection.SourceVersion IS '源版本号';
COMMENT ON COLUMN fn_identity_organization_unit_projection.SourceUpdatedAtUtc IS '源更新时间(UTC)';
COMMENT ON COLUMN fn_identity_organization_unit_projection.ProjectedAtUtc IS '投影刷新时间(UTC)';
COMMENT ON TABLE fn_identity_organization_unit_projection IS '身份认证机构单元投影表';
COMMENT ON COLUMN fn_identity_organization_user_unit_projection.TenantId IS '租户标识';
COMMENT ON COLUMN fn_identity_organization_user_unit_projection.AssignmentId IS '源隶属标识';
COMMENT ON COLUMN fn_identity_organization_user_unit_projection.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_organization_user_unit_projection.UnitId IS '部门标识';
COMMENT ON COLUMN fn_identity_organization_user_unit_projection.IsActive IS '是否启用';
COMMENT ON COLUMN fn_identity_organization_user_unit_projection.SourceVersion IS '源版本';
COMMENT ON COLUMN fn_identity_organization_user_unit_projection.SourceUpdatedAtUtc IS '源更新时间 UTC';
COMMENT ON TABLE fn_identity_organization_user_unit_projection IS '身份模块机构隶属读投影';
COMMENT ON COLUMN fn_identity_refresh_session.ClientId IS '客户端标识';
COMMENT ON COLUMN fn_identity_refresh_session.TokenHash IS '令牌哈希';
COMMENT ON COLUMN fn_identity_refresh_session.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON COLUMN fn_identity_refresh_session.ConsumedAtUtc IS '消费时间(UTC)';
COMMENT ON COLUMN fn_identity_refresh_session.RevokedAtUtc IS '撤销时间(UTC)';
COMMENT ON COLUMN fn_identity_refresh_session.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_refresh_session.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_refresh_session IS '用户刷新令牌会话';
COMMENT ON COLUMN fn_identity_registration_invitation.InvitationId IS '逻辑主键';
COMMENT ON COLUMN fn_identity_registration_invitation.TenantId IS '目标租户标识';
COMMENT ON COLUMN fn_identity_registration_invitation.NormalizedEmail IS '规范化邮箱';
COMMENT ON COLUMN fn_identity_registration_invitation.CredentialHash IS '邀请凭据摘要';
COMMENT ON COLUMN fn_identity_registration_invitation.RegistrationWayId IS '注册方式标识';
COMMENT ON COLUMN fn_identity_registration_invitation.Status IS '邀请状态';
COMMENT ON COLUMN fn_identity_registration_invitation.BoundUserId IS '已绑定账号标识';
COMMENT ON COLUMN fn_identity_registration_invitation.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON COLUMN fn_identity_registration_invitation.ConsumedAtUtc IS '凭据消费时间(UTC)';
COMMENT ON COLUMN fn_identity_registration_invitation.RevokedAtUtc IS '撤销时间(UTC)';
COMMENT ON COLUMN fn_identity_registration_invitation.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_registration_invitation.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_registration_invitation IS '身份认证注册邀请表';
COMMENT ON COLUMN fn_identity_registration_policy.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_registration_policy.IsPublicRegistrationEnabled IS '是否允许公开注册入口';
COMMENT ON COLUMN fn_identity_registration_policy.RegistrationMode IS '注册模式：0=禁用，1=仅邀请，2=开放';
COMMENT ON COLUMN fn_identity_registration_policy.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_registration_policy.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_registration_policy IS '用户注册策略单例表';
COMMENT ON COLUMN fn_identity_role.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_identity_role.Code IS '编码';
COMMENT ON COLUMN fn_identity_role.Name IS '名称';
COMMENT ON COLUMN fn_identity_role.IsSystem IS '是否系统内置';
COMMENT ON COLUMN fn_identity_role.IsActive IS '是否启用';
COMMENT ON COLUMN fn_identity_role.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_role.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_role.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_role IS '身份认证角色表';
COMMENT ON COLUMN fn_identity_role_data_scope_unit.RoleId IS '角色标识';
COMMENT ON COLUMN fn_identity_role_data_scope_unit.UnitId IS '机构单元标识';
COMMENT ON TABLE fn_identity_role_data_scope_unit IS '身份认证角色数据范围机构表';
COMMENT ON COLUMN fn_identity_role_field_grant.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_role_field_grant.RoleId IS '角色标识';
COMMENT ON COLUMN fn_identity_role_field_grant.ResourceKey IS '资源键';
COMMENT ON COLUMN fn_identity_role_field_grant.FieldKey IS '字段键';
COMMENT ON COLUMN fn_identity_role_field_grant.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_role_field_grant.CreatedById IS '创建人标识';
COMMENT ON TABLE fn_identity_role_field_grant IS '身份认证角色字段授权表';
COMMENT ON COLUMN fn_identity_role_permission.PermissionCode IS '权限码';
COMMENT ON TABLE fn_identity_role_permission IS '身份认证角色权限表';
COMMENT ON COLUMN fn_identity_signature_nonce.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_signature_nonce.AccessKeyId IS '访问密钥标识';
COMMENT ON COLUMN fn_identity_signature_nonce.NonceDigest IS '随机数摘要';
COMMENT ON COLUMN fn_identity_signature_nonce.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_signature_nonce.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON TABLE fn_identity_signature_nonce IS '身份认证签名随机数表';
COMMENT ON COLUMN fn_identity_tenant_invitation.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_tenant_invitation.TenantId IS '租户标识';
COMMENT ON COLUMN fn_identity_tenant_invitation.TargetEmail IS '目标邮箱';
COMMENT ON COLUMN fn_identity_tenant_invitation.TargetUserId IS '目标用户标识';
COMMENT ON COLUMN fn_identity_tenant_invitation.InvitedByUserId IS '邀请人用户标识';
COMMENT ON COLUMN fn_identity_tenant_invitation.MemberRole IS '成员角色';
COMMENT ON COLUMN fn_identity_tenant_invitation.TokenHash IS '邀请凭据摘要';
COMMENT ON COLUMN fn_identity_tenant_invitation.Status IS '邀请状态';
COMMENT ON COLUMN fn_identity_tenant_invitation.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON COLUMN fn_identity_tenant_invitation.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_tenant_invitation.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_tenant_invitation.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_tenant_invitation IS '身份租户邀请表';
COMMENT ON COLUMN fn_identity_tenant_member.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_tenant_member.TenantId IS '租户标识';
COMMENT ON COLUMN fn_identity_tenant_member.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_tenant_member.MemberRole IS '成员角色';
COMMENT ON COLUMN fn_identity_tenant_member.Status IS '成员状态';
COMMENT ON COLUMN fn_identity_tenant_member.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_tenant_member.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_tenant_member.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_tenant_member IS '身份租户成员表';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.TenantId IS '所属企业标识';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.OperationId IS '调用方固定的交接操作标识';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.ActorUserId IS '实际交接操作者账号标识';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.SourceMemberId IS '交接前所有者成员标识，首次建立为空';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.SourceUserId IS '交接前所有者账号标识，首次建立为空';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.SourcePreviousVersion IS '交接前源成员版本';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.SourceVersion IS '交接后源成员版本';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.TargetMemberId IS '接收职责的成员标识';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.TargetUserId IS '接收职责的账号标识';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.TargetPreviousVersion IS '交接前目标成员版本';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.TargetVersion IS '交接后目标成员版本';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.CreatedAtUtc IS '交接事务提交事实时间(UTC)';
COMMENT ON COLUMN fn_identity_tenant_owner_transfer.RequestDigest IS '仅绑定非敏感目标与版本的请求摘要';
COMMENT ON TABLE fn_identity_tenant_owner_transfer IS '企业所有者交接不可变回执及领域审计，不保存密码或TOTP';
COMMENT ON COLUMN fn_identity_user.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_identity_user.Username IS '用户名';
COMMENT ON COLUMN fn_identity_user.NormalizedUsername IS '规范化用户名';
COMMENT ON COLUMN fn_identity_user.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_identity_user.PasswordHash IS '密码哈希';
COMMENT ON COLUMN fn_identity_user.IsActive IS '是否启用';
COMMENT ON COLUMN fn_identity_user.FailedLoginCount IS '登录失败次数';
COMMENT ON COLUMN fn_identity_user.LockoutEndUtc IS '锁定结束时间(UTC)';
COMMENT ON COLUMN fn_identity_user.SecurityStamp IS '安全戳';
COMMENT ON COLUMN fn_identity_user.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_user.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_user.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_identity_user.RetiredAtUtc IS 'Host 用户退役时间（UTC）；非空表示不可再启用';
COMMENT ON TABLE fn_identity_user IS '身份认证用户表';
COMMENT ON COLUMN fn_identity_user_mfa_recovery_code.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_user_mfa_recovery_code.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_user_mfa_recovery_code.CodeHash IS '恢复码哈希';
COMMENT ON COLUMN fn_identity_user_mfa_recovery_code.ConsumedAtUtc IS '消费时间(UTC)';
COMMENT ON COLUMN fn_identity_user_mfa_recovery_code.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_user_mfa_recovery_code.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_user_mfa_recovery_code IS '身份认证 MFA 恢复码表';
COMMENT ON COLUMN fn_identity_user_profile.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_user_profile.Nickname IS '昵称';
COMMENT ON COLUMN fn_identity_user_profile.Gender IS '性别';
COMMENT ON COLUMN fn_identity_user_profile.JoinDateUtc IS '入职时间(UTC)';
COMMENT ON COLUMN fn_identity_user_profile.SortOrder IS '排序顺序';
COMMENT ON COLUMN fn_identity_user_profile.BirthDate IS '出生日期';
COMMENT ON COLUMN fn_identity_user_profile.Ethnicity IS '民族';
COMMENT ON COLUMN fn_identity_user_profile.Address IS '地址';
COMMENT ON COLUMN fn_identity_user_profile.GraduatedSchool IS '毕业院校';
COMMENT ON COLUMN fn_identity_user_profile.EducationLevel IS '学历';
COMMENT ON COLUMN fn_identity_user_profile.PoliticalStatus IS '政治面貌';
COMMENT ON COLUMN fn_identity_user_profile.OfficePhone IS '办公电话';
COMMENT ON COLUMN fn_identity_user_profile.EmergencyContact IS '紧急联系人';
COMMENT ON COLUMN fn_identity_user_profile.EmergencyContactPhone IS '紧急联系人电话';
COMMENT ON COLUMN fn_identity_user_profile.EmergencyContactAddress IS '紧急联系人地址';
COMMENT ON COLUMN fn_identity_user_profile.Remark IS '备注';
COMMENT ON COLUMN fn_identity_user_profile.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_identity_user_profile.AvatarClaimKey IS '头像绑定代际引用键，空值兼容历史绑定';
COMMENT ON COLUMN fn_identity_user_profile.SignatureClaimKey IS '签名绑定代际引用键，空值兼容历史绑定';
COMMENT ON TABLE fn_identity_user_profile IS '身份认证用户资料表';
COMMENT ON COLUMN fn_identity_user_registration_way.Id IS '逻辑主键';
COMMENT ON COLUMN fn_identity_user_registration_way.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_identity_user_registration_way.Name IS '显示名称';
COMMENT ON COLUMN fn_identity_user_registration_way.Code IS '稳定机器码';
COMMENT ON COLUMN fn_identity_user_registration_way.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_identity_user_registration_way.RoleId IS '默认角色标识';
COMMENT ON COLUMN fn_identity_user_registration_way.OrganizationUnitId IS '默认机构单元标识';
COMMENT ON COLUMN fn_identity_user_registration_way.PositionId IS '默认职位标识';
COMMENT ON COLUMN fn_identity_user_registration_way.SortOrder IS '排序序号';
COMMENT ON COLUMN fn_identity_user_registration_way.Remark IS '管理员备注';
COMMENT ON COLUMN fn_identity_user_registration_way.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_user_registration_way.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_user_registration_way.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_identity_user_registration_way IS '租户用户注册方式表';
COMMENT ON TABLE fn_identity_user_role IS '身份认证用户角色表';
COMMENT ON COLUMN fn_identity_user_totp.UserId IS '用户标识';
COMMENT ON COLUMN fn_identity_user_totp.SecretProtected IS '受保护密钥';
COMMENT ON COLUMN fn_identity_user_totp.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_identity_user_totp.ConfirmedAtUtc IS '确认时间(UTC)';
COMMENT ON COLUMN fn_identity_user_totp.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_identity_user_totp.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_identity_user_totp.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_identity_user_totp.LastAcceptedCounter IS '最近接受的中心登录 TOTP 步长，阻止重放';
COMMENT ON TABLE fn_identity_user_totp IS '身份认证用户 TOTP表';
COMMENT ON COLUMN fn_import_export_profile.Id IS '应用端 UUID v7 逻辑主键';
COMMENT ON COLUMN fn_import_export_profile.TenantId IS '可信租户标识';
COMMENT ON COLUMN fn_import_export_profile.OwnerUserId IS '不可变本人配置所有者';
COMMENT ON COLUMN fn_import_export_profile.SchemaKey IS '静态导入来源键';
COMMENT ON COLUMN fn_import_export_profile.WorksheetKey IS '静态工作表键';
COMMENT ON COLUMN fn_import_export_profile.Name IS '本人定义的有界配置名称';
COMMENT ON COLUMN fn_import_export_profile.HeaderFingerprint IS '有序目标表头的 SHA256 指纹，不表示业务规则版本';
COMMENT ON COLUMN fn_import_export_profile.ConfigurationJson IS '规范化表头与字面列映射，不含业务行数据';
COMMENT ON COLUMN fn_import_export_profile.CreatedAtUtc IS '创建 UTC 时间';
COMMENT ON COLUMN fn_import_export_profile.UpdatedAtUtc IS '最后修改 UTC 时间';
COMMENT ON COLUMN fn_import_export_profile.Version IS '正整数并发版本';
COMMENT ON TABLE fn_import_export_profile IS '按可信租户用户与静态来源隔离的个人导入列映射配置';
COMMENT ON COLUMN fn_import_export_profile_scope.Id IS '应用端 UUID v7 逻辑主键';
COMMENT ON COLUMN fn_import_export_profile_scope.TenantId IS '可信租户标识';
COMMENT ON COLUMN fn_import_export_profile_scope.UserId IS '可信用户标识';
COMMENT ON COLUMN fn_import_export_profile_scope.CreatedAtUtc IS '作用域首次创建 UTC 时间';
COMMENT ON TABLE fn_import_export_profile_scope IS '个人导入配置写入互斥作用域，不参与业务模块事务';
COMMENT ON COLUMN fn_import_export_task.Id IS '逻辑主键';
COMMENT ON COLUMN fn_import_export_task.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_import_export_task.SchemaKey IS '结构键';
COMMENT ON COLUMN fn_import_export_task.SchemaDisplayName IS '结构显示名';
COMMENT ON COLUMN fn_import_export_task.WorksheetKey IS '工作表键';
COMMENT ON COLUMN fn_import_export_task.SourceFileId IS '源文件标识';
COMMENT ON COLUMN fn_import_export_task.SourceFileName IS '源文件名';
COMMENT ON COLUMN fn_import_export_task.StatusKey IS '状态键';
COMMENT ON COLUMN fn_import_export_task.TotalRows IS '总行数';
COMMENT ON COLUMN fn_import_export_task.ValidRowCount IS '有效行数';
COMMENT ON COLUMN fn_import_export_task.InvalidRowCount IS '无效行数';
COMMENT ON COLUMN fn_import_export_task.PreviewRowsJson IS 'Preview Rows(JSON)';
COMMENT ON COLUMN fn_import_export_task.ErrorCode IS '错误码';
COMMENT ON COLUMN fn_import_export_task.RequestedByUserId IS '请求人用户标识';
COMMENT ON COLUMN fn_import_export_task.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_import_export_task.PreviewCompletedAtUtc IS 'Preview Completed At(UTC)';
COMMENT ON COLUMN fn_import_export_task.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_import_export_task.LeaseId IS '当前执行租约标识';
COMMENT ON COLUMN fn_import_export_task.LeaseExpiresAtUtc IS '执行租约到期时间 UTC';
COMMENT ON COLUMN fn_import_export_task.ColumnMappingJson IS '创建时固化的有界列映射输入，后台不读取当前个人配置';
COMMENT ON COLUMN fn_import_export_task.ActorSessionBindingJson IS '本人显式排队操作绑定的会话，后台每阶段重新授权';
COMMENT ON COLUMN fn_import_export_task.SourceExpiresAtUtc IS '源工作簿固定保留截止时间，排队和执行中延后清理';
COMMENT ON COLUMN fn_import_export_task.SourceReleaseStartedAtUtc IS '源文件释放意图持久化时间，阻止重新排队';
COMMENT ON COLUMN fn_import_export_task.SourceReleasedAtUtc IS '源文件提供程序确认幂等释放完成的时间';
COMMENT ON TABLE fn_import_export_task IS 'ImportExport 静态 Schema 导入任务表';
COMMENT ON COLUMN fn_jobs_definition.Id IS '逻辑主键';
COMMENT ON COLUMN fn_jobs_definition.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_jobs_definition.JobKey IS '任务键';
COMMENT ON COLUMN fn_jobs_definition.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_jobs_definition.Description IS '描述';
COMMENT ON COLUMN fn_jobs_definition.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_jobs_definition.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_jobs_definition.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_jobs_definition.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_jobs_definition.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_jobs_definition.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_jobs_definition.GroupName IS '分组名称';
COMMENT ON COLUMN fn_jobs_definition.AllowConcurrentExecutions IS '是否允许同一作业重叠执行';
COMMENT ON COLUMN fn_jobs_definition.HandlerKind IS '内置执行器稳定机器码';
COMMENT ON COLUMN fn_jobs_definition.ArgsJson IS '执行参数 JSON；ping 必须为 NULL';
COMMENT ON TABLE fn_jobs_definition IS '后台任务定义表';
COMMENT ON COLUMN fn_jobs_execution.Id IS '逻辑主键';
COMMENT ON COLUMN fn_jobs_execution.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_jobs_execution.JobDefinitionId IS '任务定义标识';
COMMENT ON COLUMN fn_jobs_execution.Status IS '状态';
COMMENT ON COLUMN fn_jobs_execution.TriggerKind IS '触发类型';
COMMENT ON COLUMN fn_jobs_execution.ErrorMessage IS '错误消息';
COMMENT ON COLUMN fn_jobs_execution.StartedAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_jobs_execution.FinishedAtUtc IS '结束时间(UTC)';
COMMENT ON COLUMN fn_jobs_execution.LeaseId IS '租约标识';
COMMENT ON COLUMN fn_jobs_execution.LeaseExpiresAtUtc IS '租约过期时间(UTC)';
COMMENT ON COLUMN fn_jobs_execution.AttemptCount IS '尝试次数';
COMMENT ON COLUMN fn_jobs_execution.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_jobs_execution.NextAttemptAtUtc IS '下次重试时间(UTC)';
COMMENT ON COLUMN fn_jobs_execution.JobScheduleId IS '任务调度标识';
COMMENT ON COLUMN fn_jobs_execution.ScheduledForUtc IS '计划执行时间(UTC)';
COMMENT ON COLUMN fn_jobs_execution.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_jobs_execution IS '后台任务执行记录表';
COMMENT ON COLUMN fn_jobs_schedule.Id IS '逻辑主键';
COMMENT ON COLUMN fn_jobs_schedule.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_jobs_schedule.JobDefinitionId IS '任务定义标识';
COMMENT ON COLUMN fn_jobs_schedule.TriggerKind IS '触发类型';
COMMENT ON COLUMN fn_jobs_schedule.CronExpression IS 'Cron 表达式';
COMMENT ON COLUMN fn_jobs_schedule.TimeZoneId IS '时区标识';
COMMENT ON COLUMN fn_jobs_schedule.OneTimeAtUtc IS '一次性触发时间(UTC)';
COMMENT ON COLUMN fn_jobs_schedule.MisfirePolicy IS '错过触发策略';
COMMENT ON COLUMN fn_jobs_schedule.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_jobs_schedule.NextExecutionAtUtc IS '下次执行时间(UTC)';
COMMENT ON COLUMN fn_jobs_schedule.LastExecutionAtUtc IS '最后执行时间(UTC)';
COMMENT ON COLUMN fn_jobs_schedule.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_jobs_schedule.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_jobs_schedule.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_jobs_schedule.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_jobs_schedule.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_jobs_schedule.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_jobs_schedule.NumberOfRuns IS '运行次数';
COMMENT ON COLUMN fn_jobs_schedule.NumberOfErrors IS '错误次数';
COMMENT ON COLUMN fn_jobs_schedule.StartTime IS 'Start Time';
COMMENT ON COLUMN fn_jobs_schedule.EndTime IS '结束时间';
COMMENT ON COLUMN fn_jobs_schedule.Args IS '调度参数(JSON)';
COMMENT ON TABLE fn_jobs_schedule IS '后台任务调度表';
COMMENT ON COLUMN fn_jobs_worker_instance.InstanceId IS 'Worker 实例标识';
COMMENT ON COLUMN fn_jobs_worker_instance.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_jobs_worker_instance.HostProfile IS '主机标识';
COMMENT ON COLUMN fn_jobs_worker_instance.StartedAtUtc IS '启动时间(UTC)';
COMMENT ON COLUMN fn_jobs_worker_instance.LastHeartbeatAtUtc IS '最近心跳(UTC)';
COMMENT ON COLUMN fn_jobs_worker_instance.WorkerVersion IS 'Worker 版本';
COMMENT ON TABLE fn_jobs_worker_instance IS '后台任务 Worker 实例心跳表';
COMMENT ON COLUMN fn_k3cloud_connection_config.Id IS '逻辑主键';
COMMENT ON COLUMN fn_k3cloud_connection_config.Name IS '名称';
COMMENT ON COLUMN fn_k3cloud_connection_config.BaseUrl IS '基础地址';
COMMENT ON COLUMN fn_k3cloud_connection_config.AcctId IS '账套标识';
COMMENT ON COLUMN fn_k3cloud_connection_config.Username IS '用户名';
COMMENT ON COLUMN fn_k3cloud_connection_config.PasswordProtected IS '受保护的密码';
COMMENT ON COLUMN fn_k3cloud_connection_config.Lcid IS '区域语言标识';
COMMENT ON COLUMN fn_k3cloud_connection_config.IsDefault IS '是否默认';
COMMENT ON COLUMN fn_k3cloud_connection_config.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_k3cloud_connection_config.LastTestedAtUtc IS 'Last Tested At(UTC)';
COMMENT ON COLUMN fn_k3cloud_connection_config.LastTestStatusKey IS '最近一次探测状态键';
COMMENT ON COLUMN fn_k3cloud_connection_config.LastTestMessage IS '最近一次探测消息';
COMMENT ON COLUMN fn_k3cloud_connection_config.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_k3cloud_connection_config.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_k3cloud_connection_config.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_k3cloud_connection_config IS '金蝶云星空连接配置表';
COMMENT ON COLUMN fn_k3cloud_document_sync.Id IS '逻辑主键';
COMMENT ON COLUMN fn_k3cloud_document_sync.ConnectionConfigId IS '连接配置标识';
COMMENT ON COLUMN fn_k3cloud_document_sync.DocumentTypeKey IS '单据类型键';
COMMENT ON COLUMN fn_k3cloud_document_sync.BusinessKey IS '业务键';
COMMENT ON COLUMN fn_k3cloud_document_sync.PayloadJson IS 'Payload(JSON)';
COMMENT ON COLUMN fn_k3cloud_document_sync.StatusKey IS '状态键';
COMMENT ON COLUMN fn_k3cloud_document_sync.LastStepKey IS '最近步骤键';
COMMENT ON COLUMN fn_k3cloud_document_sync.ExternalBillId IS '外部单据标识';
COMMENT ON COLUMN fn_k3cloud_document_sync.ExternalBillNo IS '外部单据编号';
COMMENT ON COLUMN fn_k3cloud_document_sync.LastErrorCode IS '最后错误码';
COMMENT ON COLUMN fn_k3cloud_document_sync.LastErrorMessage IS '最近一次错误消息';
COMMENT ON COLUMN fn_k3cloud_document_sync.SubmittedAtUtc IS 'Submitted At(UTC)';
COMMENT ON COLUMN fn_k3cloud_document_sync.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_k3cloud_document_sync.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_k3cloud_document_sync.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_k3cloud_document_sync.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_k3cloud_document_sync IS '金蝶云星空单据同步表';
COMMENT ON COLUMN fn_messaging_cdc_heartbeat.Id IS '固定 UUID v7 心跳身份';
COMMENT ON COLUMN fn_messaging_cdc_heartbeat.UpdatedAtUtc IS '基础设施心跳更新时间';
COMMENT ON TABLE fn_messaging_cdc_heartbeat IS 'CDC 基础设施心跳，不承载业务事件';
COMMENT ON COLUMN fn_messaging_cutover_evidence.Id IS '应用生成的切流证明 UUID v7';
COMMENT ON COLUMN fn_messaging_cutover_evidence.EventType IS '证明所属事件流的稳定消息类型';
COMMENT ON COLUMN fn_messaging_cutover_evidence.SchemaVersion IS '事件流结构版本';
COMMENT ON COLUMN fn_messaging_cutover_evidence.ResourceFingerprint IS '环境配置与真实目标实例的 SHA256 摘要';
COMMENT ON COLUMN fn_messaging_cutover_evidence.SourceDigest IS '权威样本完整摘要';
COMMENT ON COLUMN fn_messaging_cutover_evidence.ShadowPositionDigest IS '完整影子扫描的固定起止位点摘要';
COMMENT ON COLUMN fn_messaging_cutover_evidence.SampleCount IS '已完整核对的样本数量';
COMMENT ON COLUMN fn_messaging_cutover_evidence.VerifiedAtUtc IS '验证成功的 UTC 时间';
COMMENT ON COLUMN fn_messaging_cutover_evidence.ExpiresAtUtc IS '证明失效的 UTC 时间';
COMMENT ON COLUMN fn_messaging_cutover_evidence.OperatorUserId IS '可信验证操作者标识';
COMMENT ON COLUMN fn_messaging_cutover_evidence.Reason IS '请求生成证明的不可变运维理由';
COMMENT ON TABLE fn_messaging_cutover_evidence IS '切流影子验证与真实目标链路的短期证明';
COMMENT ON COLUMN fn_messaging_dead_letter.Id IS '逻辑主键，由应用生成 UUID v7';
COMMENT ON COLUMN fn_messaging_dead_letter.ConsumerName IS '原始失败消费者名称';
COMMENT ON COLUMN fn_messaging_dead_letter.DlqTopic IS '真实死信 Topic';
COMMENT ON COLUMN fn_messaging_dead_letter.DlqPartition IS '死信分区编号';
COMMENT ON COLUMN fn_messaging_dead_letter.DlqOffset IS '死信分区中的唯一 Offset';
COMMENT ON COLUMN fn_messaging_dead_letter.SourceTopic IS '首次失败来源 Topic';
COMMENT ON COLUMN fn_messaging_dead_letter.SourcePartition IS '首次失败来源分区';
COMMENT ON COLUMN fn_messaging_dead_letter.SourceOffset IS '首次失败来源 Offset';
COMMENT ON COLUMN fn_messaging_dead_letter.MessageId IS '合法信封的消息标识，损坏消息可空';
COMMENT ON COLUMN fn_messaging_dead_letter.MessageType IS '合法信封的稳定消息类型';
COMMENT ON COLUMN fn_messaging_dead_letter.SchemaVersion IS '合法信封的结构版本';
COMMENT ON COLUMN fn_messaging_dead_letter.TenantId IS '原事务可信租户标识，损坏或宿主消息可空';
COMMENT ON COLUMN fn_messaging_dead_letter.Attempts IS '失败时累计重试次数';
COMMENT ON COLUMN fn_messaging_dead_letter.ErrorCode IS '稳定失败原因码，不保存异常正文';
COMMENT ON COLUMN fn_messaging_dead_letter.FirstFailedAtUtc IS '首次失败 UTC 时间';
COMMENT ON COLUMN fn_messaging_dead_letter.LastFailedAtUtc IS '最近失败 UTC 时间';
COMMENT ON COLUMN fn_messaging_dead_letter.CanReplay IS '信封与消费者可用于受控重放';
COMMENT ON COLUMN fn_messaging_dead_letter.ReplayedAtUtc IS '首次受控重放提交的 UTC 时间';
COMMENT ON COLUMN fn_messaging_dead_letter.SnapshotJson IS '仅供内部重放的不可变消息快照，禁止直接返回客户端';
COMMENT ON TABLE fn_messaging_dead_letter IS '消息死信运维投影与不可变恢复快照';
COMMENT ON COLUMN fn_messaging_domain_audit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_messaging_domain_audit.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_messaging_domain_audit.ActionKey IS '操作键';
COMMENT ON COLUMN fn_messaging_domain_audit.EntityId IS '实体标识';
COMMENT ON COLUMN fn_messaging_domain_audit.Outcome IS '结果';
COMMENT ON COLUMN fn_messaging_domain_audit.ActorUserId IS '操作者用户标识';
COMMENT ON COLUMN fn_messaging_domain_audit.ActorDisplayName IS '操作者显示名';
COMMENT ON COLUMN fn_messaging_domain_audit.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_messaging_domain_audit.DiffSummaryJson IS '差异摘要(JSON)';
COMMENT ON COLUMN fn_messaging_domain_audit.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_messaging_domain_audit.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_messaging_domain_audit IS '消息投递领域审计表';
COMMENT ON COLUMN fn_messaging_inbox_message.ConsumerName IS '消费者名称';
COMMENT ON COLUMN fn_messaging_inbox_message.MessageId IS '消息标识';
COMMENT ON COLUMN fn_messaging_inbox_message.MessageType IS '消息类型';
COMMENT ON COLUMN fn_messaging_inbox_message.SchemaVersion IS 'Schema 版本';
COMMENT ON COLUMN fn_messaging_inbox_message.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_messaging_inbox_message.PayloadHash IS '载荷哈希';
COMMENT ON COLUMN fn_messaging_inbox_message.Status IS '状态';
COMMENT ON COLUMN fn_messaging_inbox_message.Attempts IS '重试次数';
COMMENT ON COLUMN fn_messaging_inbox_message.ReceivedAtUtc IS '接收时间(UTC)';
COMMENT ON COLUMN fn_messaging_inbox_message.ProcessedAtUtc IS '处理完成时间(UTC)';
COMMENT ON COLUMN fn_messaging_inbox_message.LastErrorCode IS '最后错误码';
COMMENT ON COLUMN fn_messaging_inbox_message.LastError IS '最后错误';
COMMENT ON TABLE fn_messaging_inbox_message IS '消息收件箱，记录消费者幂等处理状态';
COMMENT ON COLUMN fn_messaging_outbox_event.Id IS '逻辑主键';
COMMENT ON COLUMN fn_messaging_outbox_event.MessageType IS '消息类型';
COMMENT ON COLUMN fn_messaging_outbox_event.SchemaVersion IS 'Schema 版本';
COMMENT ON COLUMN fn_messaging_outbox_event.ContentType IS '内容类型';
COMMENT ON COLUMN fn_messaging_outbox_event.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_messaging_outbox_event.PartitionKey IS '分区键';
COMMENT ON COLUMN fn_messaging_outbox_event.CorrelationId IS '关联标识';
COMMENT ON COLUMN fn_messaging_outbox_event.CausationId IS '因果关联标识';
COMMENT ON COLUMN fn_messaging_outbox_event.TraceParent IS '追踪父级';
COMMENT ON COLUMN fn_messaging_outbox_event.Producer IS '生产者标识';
COMMENT ON COLUMN fn_messaging_outbox_event.Payload IS '消息正文';
COMMENT ON COLUMN fn_messaging_outbox_event.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON TABLE fn_messaging_outbox_event IS '消息发件箱事件，供 CDC 中继投递';
COMMENT ON COLUMN fn_messaging_replay_operation.Id IS '应用生成的重放操作 UUID v7';
COMMENT ON COLUMN fn_messaging_replay_operation.RequestId IS '客户端创建重试键，不作为逻辑主键';
COMMENT ON COLUMN fn_messaging_replay_operation.EventType IS '权威目录中的事件类型';
COMMENT ON COLUMN fn_messaging_replay_operation.SchemaVersion IS '权威目录中的事件版本';
COMMENT ON COLUMN fn_messaging_replay_operation.TopicCode IS '目标 Topic 机器码';
COMMENT ON COLUMN fn_messaging_replay_operation.ConsumerName IS '原业务 Inbox 订阅名';
COMMENT ON COLUMN fn_messaging_replay_operation.RequestJson IS '不可变的规范化请求，不包含载荷或凭据';
COMMENT ON COLUMN fn_messaging_replay_operation.SnapshotJson IS '固定资源和分区窗口及未确认意图';
COMMENT ON COLUMN fn_messaging_replay_operation.State IS '操作稳定状态码';
COMMENT ON COLUMN fn_messaging_replay_operation.AttemptCount IS '已开始的执行代次数';
COMMENT ON COLUMN fn_messaging_replay_operation.LeaseToken IS '当前或最近执行代次标识';
COMMENT ON COLUMN fn_messaging_replay_operation.LeaseUntilUtc IS '执行租约失效的 UTC 时间';
COMMENT ON COLUMN fn_messaging_replay_operation.InFlightPartition IS '最近尚未确认消息的分区号';
COMMENT ON COLUMN fn_messaging_replay_operation.InFlightOffset IS '最近尚未确认消息的 Broker 位点';
COMMENT ON COLUMN fn_messaging_replay_operation.ProcessedCount IS '已持久确认的新业务提交数量';
COMMENT ON COLUMN fn_messaging_replay_operation.AlreadyProcessedCount IS '已持久确认的 Inbox 去重数量';
COMMENT ON COLUMN fn_messaging_replay_operation.RejectedCount IS '已确认拒绝的尝试次数';
COMMENT ON COLUMN fn_messaging_replay_operation.LastReasonCode IS '最近状态原因的稳定机器码';
COMMENT ON COLUMN fn_messaging_replay_operation.OperatorUserId IS '创建操作的可信用户标识';
COMMENT ON COLUMN fn_messaging_replay_operation.OperatorDisplayName IS '创建时的操作者显示名快照';
COMMENT ON COLUMN fn_messaging_replay_operation.Reason IS '创建操作时的不可变运维理由';
COMMENT ON COLUMN fn_messaging_replay_operation.CreatedAtUtc IS '操作创建的 UTC 时间';
COMMENT ON COLUMN fn_messaging_replay_operation.UpdatedAtUtc IS '最近持久进度的 UTC 时间';
COMMENT ON TABLE fn_messaging_replay_operation IS 'Host 范围重放操作与可恢复检查点';
COMMENT ON COLUMN fn_messaging_rollback_operation.Id IS '应用生成的回退代次 UUID v7';
COMMENT ON COLUMN fn_messaging_rollback_operation.EventType IS '操作所属事件流的稳定消息类型';
COMMENT ON COLUMN fn_messaging_rollback_operation.SchemaVersion IS '事件流结构版本，必须大于零';
COMMENT ON COLUMN fn_messaging_rollback_operation.Phase IS '持久回退状态，包含外部动作意图与最终结果';
COMMENT ON COLUMN fn_messaging_rollback_operation.ResourcesJson IS '暂停前冻结的控制资源快照，禁止向客户端返回';
COMMENT ON COLUMN fn_messaging_rollback_operation.CreatedAtUtc IS '操作创建的 UTC 时间';
COMMENT ON COLUMN fn_messaging_rollback_operation.UpdatedAtUtc IS '最近一次状态迁移的 UTC 时间';
COMMENT ON COLUMN fn_messaging_rollback_operation.HasPauseIntent IS '曾经持久化暂停意图，恢复时不可丢失';
COMMENT ON COLUMN fn_messaging_rollback_operation.OperatorUserId IS '建立回退操作的可信操作者标识';
COMMENT ON COLUMN fn_messaging_rollback_operation.Reason IS '建立回退操作的不可变运维理由';
COMMENT ON TABLE fn_messaging_rollback_operation IS '事件交付回退操作与控制面恢复日志';
COMMENT ON COLUMN fn_messaging_shadow_capture.Id IS '采集控制记录的应用端 UUID v7 主键';
COMMENT ON COLUMN fn_messaging_shadow_capture.Generation IS '当前采集代次，重新开始时生成新 UUID v7';
COMMENT ON COLUMN fn_messaging_shadow_capture.StartRequestId IS '开始采集的幂等请求键';
COMMENT ON COLUMN fn_messaging_shadow_capture.MessageType IS '已登记的试点事件类型';
COMMENT ON COLUMN fn_messaging_shadow_capture.SchemaVersion IS '已登记的事件版本';
COMMENT ON COLUMN fn_messaging_shadow_capture.State IS '采集状态 active、closed 或 blocked';
COMMENT ON COLUMN fn_messaging_shadow_capture.MaxEvents IS '当前代次固定的消息预算';
COMMENT ON COLUMN fn_messaging_shadow_capture.MaxPayloadBytes IS '当前代次固定的载荷字节预算';
COMMENT ON COLUMN fn_messaging_shadow_capture.CapturedCount IS '与影子记录同事务确认的采集数量';
COMMENT ON COLUMN fn_messaging_shadow_capture.CapturedBytes IS '已采集真实载荷字节总数';
COMMENT ON COLUMN fn_messaging_shadow_capture.MissingMetadataCount IS '采集窗口内缺少元数据的业务写入数量';
COMMENT ON COLUMN fn_messaging_shadow_capture.LastReservedEventId IS '当前事务最后预留的真实 Legacy 消息标识';
COMMENT ON COLUMN fn_messaging_shadow_capture.StartedAtUtc IS '当前代次开始时间';
COMMENT ON COLUMN fn_messaging_shadow_capture.ExpiresAtUtc IS '当前代次不可延长的截止时间';
COMMENT ON COLUMN fn_messaging_shadow_capture.ClosedAtUtc IS '实际关闭或阻断时间';
COMMENT ON COLUMN fn_messaging_shadow_capture.EndReason IS '关闭或阻断的稳定原因码';
COMMENT ON COLUMN fn_messaging_shadow_capture.OperatorUserId IS '由可信认证上下文取得的操作者';
COMMENT ON COLUMN fn_messaging_shadow_capture.OperatorDisplayName IS '操作者显示名快照';
COMMENT ON COLUMN fn_messaging_shadow_capture.Reason IS '开始本代采集的人工理由';
COMMENT ON COLUMN fn_messaging_shadow_capture.CreatedAtUtc IS '控制记录创建时间';
COMMENT ON COLUMN fn_messaging_shadow_capture.UpdatedAtUtc IS '控制记录最近更新时间';
COMMENT ON COLUMN fn_messaging_shadow_capture.StartExpectedGeneration IS '开始请求绑定的上一代，初次为空；用于完整幂等正文核对';
COMMENT ON TABLE fn_messaging_shadow_capture IS '按流唯一的受控影子采集会话';
COMMENT ON COLUMN fn_messaging_shadow_event.Id IS '原 Legacy 消息的 UUID v7，影子不另行生成身份';
COMMENT ON COLUMN fn_messaging_shadow_event.CaptureGeneration IS '来源采集代次，仅供隔离影子样本';
COMMENT ON COLUMN fn_messaging_shadow_event.MessageType IS '原始业务事件类型';
COMMENT ON COLUMN fn_messaging_shadow_event.SchemaVersion IS '原始业务事件版本';
COMMENT ON COLUMN fn_messaging_shadow_event.ContentType IS '原始序列化内容类型';
COMMENT ON COLUMN fn_messaging_shadow_event.TenantId IS '原业务可信租户上下文';
COMMENT ON COLUMN fn_messaging_shadow_event.PartitionKey IS '真实业务分区键，禁止临时伪造';
COMMENT ON COLUMN fn_messaging_shadow_event.CorrelationId IS '原业务关联标识';
COMMENT ON COLUMN fn_messaging_shadow_event.CausationId IS '原始因果消息标识';
COMMENT ON COLUMN fn_messaging_shadow_event.TraceParent IS '经格式校验的 W3C 链路上下文';
COMMENT ON COLUMN fn_messaging_shadow_event.Producer IS '真实业务生产者代码';
COMMENT ON COLUMN fn_messaging_shadow_event.Payload IS '原 Legacy 已序列化的同一份业务字节';
COMMENT ON COLUMN fn_messaging_shadow_event.OccurredAtUtc IS '原 Legacy 消息发生时间';
COMMENT ON TABLE fn_messaging_shadow_event IS '独立影子源；禁止作为正式业务发布源';
COMMENT ON COLUMN fn_messaging_stream_ownership.MessageType IS '消息类型';
COMMENT ON COLUMN fn_messaging_stream_ownership.SchemaVersion IS 'Schema 版本';
COMMENT ON COLUMN fn_messaging_stream_ownership.TopicCode IS '主题编码';
COMMENT ON COLUMN fn_messaging_stream_ownership.CurrentOwner IS '当前所有者';
COMMENT ON COLUMN fn_messaging_stream_ownership.PreviousOwner IS '上一任所有者';
COMMENT ON COLUMN fn_messaging_stream_ownership.CutoffEventId IS '截止事件标识';
COMMENT ON COLUMN fn_messaging_stream_ownership.CutoffOccurredAtUtc IS '截止事件发生时间(UTC)';
COMMENT ON COLUMN fn_messaging_stream_ownership.CdcSourcePositionJson IS 'CDC 源位置(JSON)';
COMMENT ON COLUMN fn_messaging_stream_ownership.OperatorUserId IS '操作人用户标识';
COMMENT ON COLUMN fn_messaging_stream_ownership.Reason IS '原因说明';
COMMENT ON COLUMN fn_messaging_stream_ownership.RollbackBoundaryEventId IS '回滚边界事件标识';
COMMENT ON COLUMN fn_messaging_stream_ownership.RollbackOccurredAtUtc IS '回滚发生时间(UTC)';
COMMENT ON COLUMN fn_messaging_stream_ownership.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_messaging_stream_ownership.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_messaging_stream_ownership.RollbackState IS '回滚状态';
COMMENT ON COLUMN fn_messaging_stream_ownership.RollbackGeneration IS '回滚代数';
COMMENT ON COLUMN fn_messaging_stream_ownership.RollbackPreparedAtUtc IS '回滚准备时间(UTC)';
COMMENT ON COLUMN fn_messaging_stream_ownership.CdcKafkaBindingJson IS '切流时冻结的 Kafka 资源身份与原窗口 JSON；缺失时禁止自动回退';
COMMENT ON TABLE fn_messaging_stream_ownership IS '消息流发布所有权与回滚边界';
COMMENT ON COLUMN fn_mqtt_client.Id IS '逻辑主键';
COMMENT ON COLUMN fn_mqtt_client.ClientKey IS '客户端键';
COMMENT ON COLUMN fn_mqtt_client.DisplayName IS '展示名称';
COMMENT ON COLUMN fn_mqtt_client.Description IS '说明';
COMMENT ON COLUMN fn_mqtt_client.TenantId IS '租户标识';
COMMENT ON COLUMN fn_mqtt_client.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_mqtt_client.SortOrder IS '排序';
COMMENT ON COLUMN fn_mqtt_client.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_mqtt_client.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_mqtt_client IS 'MQTT 客户端目录表';
COMMENT ON COLUMN fn_mqtt_message.Id IS '逻辑主键';
COMMENT ON COLUMN fn_mqtt_message.TenantId IS '租户标识';
COMMENT ON COLUMN fn_mqtt_message.ClientId IS '客户端标识';
COMMENT ON COLUMN fn_mqtt_message.Topic IS '主题';
COMMENT ON COLUMN fn_mqtt_message.PayloadSizeBytes IS '载荷大小(字节)';
COMMENT ON COLUMN fn_mqtt_message.Qos IS 'QoS';
COMMENT ON COLUMN fn_mqtt_message.Status IS '状态';
COMMENT ON COLUMN fn_mqtt_message.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_mqtt_message.SummaryMessage IS '摘要或错误';
COMMENT ON COLUMN fn_mqtt_message.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON COLUMN fn_mqtt_message.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_mqtt_message.CreatedByUserId IS '创建人';
COMMENT ON COLUMN fn_mqtt_message.PayloadDigest IS '原 UTF-8 正文 SHA-256 摘要；历史记录为空';
COMMENT ON COLUMN fn_mqtt_message.ScopeTenantKey IS '作用域租户键；Host 空租户使用全零哨兵以进入唯一索引';
COMMENT ON TABLE fn_mqtt_message IS 'MQTT 消息发布记录表';
COMMENT ON COLUMN fn_notifications_announcement.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_announcement.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_announcement.Title IS '标题';
COMMENT ON COLUMN fn_notifications_announcement.Content IS '内容';
COMMENT ON COLUMN fn_notifications_announcement.Status IS '状态';
COMMENT ON COLUMN fn_notifications_announcement.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON COLUMN fn_notifications_announcement.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_announcement.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_notifications_announcement.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_notifications_announcement.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_notifications_announcement.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_notifications_announcement.ArchivedAtUtc IS '公告移出日常管理列表的时间(UTC)；NULL 表示未归档';
COMMENT ON TABLE fn_notifications_announcement IS '通知公告表';
COMMENT ON COLUMN fn_notifications_announcement_read_receipt.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_announcement_read_receipt.AnnouncementId IS '公告标识';
COMMENT ON COLUMN fn_notifications_announcement_read_receipt.UserId IS '用户标识';
COMMENT ON COLUMN fn_notifications_announcement_read_receipt.ReadAtUtc IS '已读时间(UTC)';
COMMENT ON TABLE fn_notifications_announcement_read_receipt IS '通知公告已读回执表';
COMMENT ON COLUMN fn_notifications_announcement_target_organization.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_announcement_target_organization.AnnouncementId IS '公告标识';
COMMENT ON COLUMN fn_notifications_announcement_target_organization.TenantId IS '机构所属租户标识';
COMMENT ON COLUMN fn_notifications_announcement_target_organization.OrganizationUnitId IS '机构单元标识';
COMMENT ON TABLE fn_notifications_announcement_target_organization IS '公告机构受众表';
COMMENT ON COLUMN fn_notifications_announcement_target_user.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_announcement_target_user.AnnouncementId IS '公告标识';
COMMENT ON COLUMN fn_notifications_announcement_target_user.UserId IS '用户标识';
COMMENT ON TABLE fn_notifications_announcement_target_user IS '公告用户受众表';
COMMENT ON COLUMN fn_notifications_binding.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_binding.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_binding.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_binding.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_binding.BindingKey IS '场景绑定稳定键';
COMMENT ON COLUMN fn_notifications_binding.DraftDispatchModeKey IS '草稿路由模式键';
COMMENT ON COLUMN fn_notifications_binding.DraftJson IS '草稿(JSON)';
COMMENT ON COLUMN fn_notifications_binding.DraftRevision IS '草稿修订号';
COMMENT ON COLUMN fn_notifications_binding.LatestPublishedVersionId IS '最新已发布版本标识';
COMMENT ON COLUMN fn_notifications_binding.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_notifications_binding.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_binding.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_notifications_binding.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_notifications_binding IS '通知场景绑定表';
COMMENT ON COLUMN fn_notifications_binding_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_binding_version.BindingId IS '场景绑定标识';
COMMENT ON COLUMN fn_notifications_binding_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_notifications_binding_version.ProducerKey IS '业务生产者键';
COMMENT ON COLUMN fn_notifications_binding_version.SceneKey IS '业务场景键';
COMMENT ON COLUMN fn_notifications_binding_version.ChannelKey IS '渠道键';
COMMENT ON COLUMN fn_notifications_binding_version.DispatchModeKey IS '路由模式键';
COMMENT ON COLUMN fn_notifications_binding_version.BindingTargetsJson IS '绑定目标(JSON)';
COMMENT ON COLUMN fn_notifications_binding_version.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_notifications_binding_version.PublishedById IS '发布人标识';
COMMENT ON COLUMN fn_notifications_binding_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON TABLE fn_notifications_binding_version IS '通知场景绑定版本表';
COMMENT ON COLUMN fn_notifications_delivery.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_delivery.IntentId IS '通知意图标识';
COMMENT ON COLUMN fn_notifications_delivery.RecipientId IS '收件人标识';
COMMENT ON COLUMN fn_notifications_delivery.ChannelKey IS '渠道键';
COMMENT ON COLUMN fn_notifications_delivery.ProviderProfileVersionId IS '渠道配置版本标识';
COMMENT ON COLUMN fn_notifications_delivery.BindingVersionId IS '场景绑定版本标识';
COMMENT ON COLUMN fn_notifications_delivery.StatusKey IS '投递状态键';
COMMENT ON COLUMN fn_notifications_delivery.Revision IS '修订号';
COMMENT ON COLUMN fn_notifications_delivery.LeaseOwnerKey IS '租约持有者键';
COMMENT ON COLUMN fn_notifications_delivery.LeaseExpiresAtUtc IS '租约过期时间(UTC)';
COMMENT ON COLUMN fn_notifications_delivery.LeaseGeneration IS '租约世代';
COMMENT ON COLUMN fn_notifications_delivery.NextAttemptAtUtc IS '下次重试时间(UTC)';
COMMENT ON COLUMN fn_notifications_delivery.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_delivery.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_notifications_delivery.ContentSnapshotJson IS '按收件人冻结的内容快照(JSON)';
COMMENT ON COLUMN fn_notifications_delivery.PreferenceVersion IS '发送决策读取的偏好版本';
COMMENT ON COLUMN fn_notifications_delivery.PolicyDecisionKey IS '发送政策决策键';
COMMENT ON COLUMN fn_notifications_delivery.SuppressionReasonCode IS '抑制原因码';
COMMENT ON COLUMN fn_notifications_delivery.AttemptBudgetUsed IS '已消耗的自动尝试预算';
COMMENT ON COLUMN fn_notifications_delivery.DispatchLeaseGeneration IS '最近一次越过外发边界的租约世代，不证明厂商已调用成功';
COMMENT ON TABLE fn_notifications_delivery IS '通知渠道投递表';
COMMENT ON COLUMN fn_notifications_delivery_attempt.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_delivery_attempt.DeliveryId IS '投递标识';
COMMENT ON COLUMN fn_notifications_delivery_attempt.AttemptNumber IS '尝试序号';
COMMENT ON COLUMN fn_notifications_delivery_attempt.LeaseOwnerKey IS '租约持有者键';
COMMENT ON COLUMN fn_notifications_delivery_attempt.LeaseGeneration IS '租约世代';
COMMENT ON COLUMN fn_notifications_delivery_attempt.LeaseExpiresAtUtc IS '租约过期时间(UTC)';
COMMENT ON COLUMN fn_notifications_delivery_attempt.ResultCategoryKey IS '结果类别键';
COMMENT ON COLUMN fn_notifications_delivery_attempt.StatusKey IS '尝试状态键';
COMMENT ON COLUMN fn_notifications_delivery_attempt.ProviderMessageId IS '厂商消息标识';
COMMENT ON COLUMN fn_notifications_delivery_attempt.ErrorCode IS '错误码';
COMMENT ON COLUMN fn_notifications_delivery_attempt.ReceiptDigest IS '回执摘要';
COMMENT ON COLUMN fn_notifications_delivery_attempt.StartedAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_notifications_delivery_attempt.FinishedAtUtc IS '结束时间(UTC)';
COMMENT ON COLUMN fn_notifications_delivery_attempt.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_notifications_delivery_attempt IS '通知投递尝试表';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.TenantScopeKey IS '租户作用域键';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.WorkflowInstanceId IS '工作流实例标识';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.DingTalkProcessInstanceId IS '钉钉审批实例标识';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.ProcessCode IS '审批模板编码';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.OriginatorUserId IS '发起人 userId';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.DeptId IS '部门标识';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.Title IS '审批标题';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.Summary IS '审批摘要';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.StatusKey IS '镜像状态键';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.ExternalStatusKey IS '钉钉状态';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.ExternalResultKey IS '钉钉结果';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.LastErrorCode IS '最近错误码';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.LastSyncedAtUtc IS '最近同步时间(UTC)';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_notifications_dingtalk_approval_sync.CreatedByUserId IS '创建人';
COMMENT ON TABLE fn_notifications_dingtalk_approval_sync IS '钉钉审批镜像同步记录表';
COMMENT ON COLUMN fn_notifications_domain_audit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_domain_audit.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_domain_audit.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_domain_audit.IntentId IS '通知意图标识';
COMMENT ON COLUMN fn_notifications_domain_audit.OperationKey IS '操作键';
COMMENT ON COLUMN fn_notifications_domain_audit.ActorUserId IS '操作者用户标识';
COMMENT ON COLUMN fn_notifications_domain_audit.ResourceTypeKey IS '资源类型键';
COMMENT ON COLUMN fn_notifications_domain_audit.ResourceId IS '资源标识';
COMMENT ON COLUMN fn_notifications_domain_audit.OutcomeKey IS '操作结果键';
COMMENT ON COLUMN fn_notifications_domain_audit.DetailJson IS '审计详情(JSON)';
COMMENT ON COLUMN fn_notifications_domain_audit.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_domain_audit.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_notifications_domain_audit IS '通知领域审计表';
COMMENT ON COLUMN fn_notifications_inbox_message.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_inbox_message.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_inbox_message.RecipientUserId IS '接收人用户标识';
COMMENT ON COLUMN fn_notifications_inbox_message.Title IS '标题';
COMMENT ON COLUMN fn_notifications_inbox_message.Content IS '内容';
COMMENT ON COLUMN fn_notifications_inbox_message.Status IS '状态';
COMMENT ON COLUMN fn_notifications_inbox_message.ReadAtUtc IS '已读时间(UTC)';
COMMENT ON COLUMN fn_notifications_inbox_message.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_inbox_message.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_notifications_inbox_message.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_inbox_message.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_inbox_message.IntentId IS '通知意图标识';
COMMENT ON COLUMN fn_notifications_inbox_message.ArchivedAtUtc IS '个人归档时间（UTC），不改变已读状态';
COMMENT ON COLUMN fn_notifications_inbox_message.RevokedAtUtc IS '业务撤回时间（UTC），不承诺收回外发消息';
COMMENT ON COLUMN fn_notifications_inbox_message.RevocationReason IS '业务撤回的审计原因';
COMMENT ON COLUMN fn_notifications_inbox_message.DeepLinkJson IS '登录后受控资源引用，不构成访问授权';
COMMENT ON COLUMN fn_notifications_inbox_message.ProducerKey IS '生成通知的业务生产者稳定键';
COMMENT ON COLUMN fn_notifications_inbox_message.SceneKey IS '业务场景稳定键，用于收件箱筛选';
COMMENT ON TABLE fn_notifications_inbox_message IS '通知收件箱消息表';
COMMENT ON COLUMN fn_notifications_intent.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_intent.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_intent.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_intent.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_intent.ProducerKey IS '业务生产者键';
COMMENT ON COLUMN fn_notifications_intent.SceneKey IS '业务场景键';
COMMENT ON COLUMN fn_notifications_intent.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_notifications_intent.TemplateVersionId IS '模板版本标识';
COMMENT ON COLUMN fn_notifications_intent.BindingVersionId IS '场景绑定版本标识';
COMMENT ON COLUMN fn_notifications_intent.PolicyCategoryKey IS '政策类别键';
COMMENT ON COLUMN fn_notifications_intent.DispatchModeKey IS '路由模式键';
COMMENT ON COLUMN fn_notifications_intent.RouteSnapshotJson IS '路由快照(JSON)';
COMMENT ON COLUMN fn_notifications_intent.ParameterSnapshotJson IS '参数快照(JSON)';
COMMENT ON COLUMN fn_notifications_intent.StatusKey IS '意图状态键';
COMMENT ON COLUMN fn_notifications_intent.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_notifications_intent.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_intent.Revision IS '修订号';
COMMENT ON TABLE fn_notifications_intent IS '通知意图表';
COMMENT ON COLUMN fn_notifications_intent_attachment.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_intent_attachment.IntentId IS '通知意图标识';
COMMENT ON COLUMN fn_notifications_intent_attachment.FileId IS '附件文件标识';
COMMENT ON COLUMN fn_notifications_intent_attachment.SortOrder IS '排序序号';
COMMENT ON COLUMN fn_notifications_intent_attachment.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON TABLE fn_notifications_intent_attachment IS '通知意图邮件附件投影表';
COMMENT ON COLUMN fn_notifications_preference.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_preference.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_preference.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_preference.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_preference.UserId IS '用户标识';
COMMENT ON COLUMN fn_notifications_preference.ChannelKey IS '渠道键';
COMMENT ON COLUMN fn_notifications_preference.ChannelOptedOut IS '是否关闭该渠道';
COMMENT ON COLUMN fn_notifications_preference.MarketingConsentGranted IS '是否授予营销同意';
COMMENT ON COLUMN fn_notifications_preference.QuietHoursJson IS '静默时段(JSON)';
COMMENT ON COLUMN fn_notifications_preference.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_notifications_preference.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_notifications_preference IS '通知偏好表';
COMMENT ON COLUMN fn_notifications_producer_scene.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_producer_scene.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_producer_scene.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_producer_scene.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_producer_scene.ProducerKey IS '业务生产者键';
COMMENT ON COLUMN fn_notifications_producer_scene.SceneKey IS '业务场景键';
COMMENT ON COLUMN fn_notifications_producer_scene.PolicyCategoryKey IS '目录声明的政策类别键';
COMMENT ON COLUMN fn_notifications_producer_scene.AllowedChannelKeysJson IS '目录声明的合法渠道键(JSON)';
COMMENT ON COLUMN fn_notifications_producer_scene.EmergencyOverrideAllowed IS '是否允许在静默时段紧急覆盖';
COMMENT ON COLUMN fn_notifications_producer_scene.IsEnabled IS '目录项是否启用；停用后新意图失败关闭';
COMMENT ON COLUMN fn_notifications_producer_scene.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_notifications_producer_scene.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_notifications_producer_scene.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_producer_scene.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_notifications_producer_scene IS '通知业务生产者与场景受控目录表';
COMMENT ON COLUMN fn_notifications_provider_profile.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_provider_profile.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_provider_profile.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_provider_profile.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_provider_profile.ProfileKey IS '渠道配置稳定键';
COMMENT ON COLUMN fn_notifications_provider_profile.ProviderTypeKey IS '渠道类型键';
COMMENT ON COLUMN fn_notifications_provider_profile.NonSecretConfigJson IS '非密钥配置(JSON)';
COMMENT ON COLUMN fn_notifications_provider_profile.SecretReference IS '密钥引用';
COMMENT ON COLUMN fn_notifications_provider_profile.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_notifications_provider_profile.DraftRevision IS '草稿修订号';
COMMENT ON COLUMN fn_notifications_provider_profile.LatestPublishedVersionId IS '最新已发布版本标识';
COMMENT ON COLUMN fn_notifications_provider_profile.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_notifications_provider_profile.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_provider_profile.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_notifications_provider_profile.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_notifications_provider_profile IS '通知渠道配置表';
COMMENT ON COLUMN fn_notifications_provider_profile_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_provider_profile_version.ProfileId IS '渠道配置标识';
COMMENT ON COLUMN fn_notifications_provider_profile_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_notifications_provider_profile_version.ProviderTypeKey IS '渠道类型键';
COMMENT ON COLUMN fn_notifications_provider_profile_version.AdapterVersion IS '适配器版本';
COMMENT ON COLUMN fn_notifications_provider_profile_version.NonSecretConfigJson IS '非密钥配置(JSON)';
COMMENT ON COLUMN fn_notifications_provider_profile_version.SecretReference IS '密钥引用';
COMMENT ON COLUMN fn_notifications_provider_profile_version.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_notifications_provider_profile_version.PublishedById IS '发布人标识';
COMMENT ON COLUMN fn_notifications_provider_profile_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON TABLE fn_notifications_provider_profile_version IS '通知渠道配置版本表';
COMMENT ON COLUMN fn_notifications_quota_counter.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_quota_counter.PolicyId IS '配额政策标识';
COMMENT ON COLUMN fn_notifications_quota_counter.WindowStartUtc IS '窗口起点(UTC)';
COMMENT ON COLUMN fn_notifications_quota_counter.WindowSeconds IS '窗口长度（秒）';
COMMENT ON COLUMN fn_notifications_quota_counter.ReservedCount IS '累计预留次数；含已核销与暂挂对账';
COMMENT ON COLUMN fn_notifications_quota_counter.ConsumedCount IS '成功核销次数';
COMMENT ON COLUMN fn_notifications_quota_counter.ReleasedCount IS '确定未发送而释放的次数；释放后额度回到窗口';
COMMENT ON COLUMN fn_notifications_quota_counter.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_notifications_quota_counter IS '通知发送配额窗口计数器；在飞占用=ReservedCount-ReleasedCount';
COMMENT ON COLUMN fn_notifications_quota_policy.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_quota_policy.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_quota_policy.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_quota_policy.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_quota_policy.DimensionKey IS '配额维度键：provider/tenant/producer/scene';
COMMENT ON COLUMN fn_notifications_quota_policy.DimensionValue IS '配额维度取值；* 表示该维度全部取值';
COMMENT ON COLUMN fn_notifications_quota_policy.WindowSeconds IS '固定窗口长度（秒）；窗口起点按 Unix 时间对齐';
COMMENT ON COLUMN fn_notifications_quota_policy.MaxCount IS '单个窗口内允许的发送上限（不含已释放的确定未发送）';
COMMENT ON COLUMN fn_notifications_quota_policy.IsEnabled IS '政策是否启用；停用的政策不再参与配额解析';
COMMENT ON COLUMN fn_notifications_quota_policy.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_notifications_quota_policy.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_notifications_quota_policy.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_quota_policy.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_notifications_quota_policy IS '通知发送配额政策表；子租户精确声明优先于 host 通配声明';
COMMENT ON COLUMN fn_notifications_quota_reservation.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_quota_reservation.DeliveryId IS '投递标识';
COMMENT ON COLUMN fn_notifications_quota_reservation.PolicyId IS '配额政策标识';
COMMENT ON COLUMN fn_notifications_quota_reservation.DimensionKey IS '配额维度键';
COMMENT ON COLUMN fn_notifications_quota_reservation.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_quota_reservation.WindowStartUtc IS '预留所属窗口起点(UTC)';
COMMENT ON COLUMN fn_notifications_quota_reservation.LeaseGeneration IS '预留所属领取世代；同一次领取只占额一次';
COMMENT ON COLUMN fn_notifications_quota_reservation.StateKey IS '预留状态：reserved/consumed/released/pending_reconciliation';
COMMENT ON COLUMN fn_notifications_quota_reservation.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_quota_reservation.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_notifications_quota_reservation IS '通知发送配额预留台账；一次领取一批预留，按结果核销、释放或暂挂对账';
COMMENT ON COLUMN fn_notifications_receipt.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_receipt.ProviderTypeKey IS '渠道类型键';
COMMENT ON COLUMN fn_notifications_receipt.ProviderMessageId IS '厂商消息标识';
COMMENT ON COLUMN fn_notifications_receipt.ReceiptIdempotencyKey IS '回执幂等键';
COMMENT ON COLUMN fn_notifications_receipt.DeliveryId IS '投递标识';
COMMENT ON COLUMN fn_notifications_receipt.ExternalStatusKey IS '外部回执状态键';
COMMENT ON COLUMN fn_notifications_receipt.MappedStatusKey IS '映射后的投递状态键';
COMMENT ON COLUMN fn_notifications_receipt.PayloadDigest IS '载荷摘要';
COMMENT ON COLUMN fn_notifications_receipt.ReceivedAtUtc IS '接收时间(UTC)';
COMMENT ON COLUMN fn_notifications_receipt.ProcessedAtUtc IS '处理完成时间(UTC)';
COMMENT ON COLUMN fn_notifications_receipt.ProcessStatusKey IS '回执处理状态键';
COMMENT ON TABLE fn_notifications_receipt IS '通知投递回执表';
COMMENT ON COLUMN fn_notifications_recipient.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_recipient.IntentId IS '通知意图标识';
COMMENT ON COLUMN fn_notifications_recipient.RecipientTypeKey IS '收件人类型键';
COMMENT ON COLUMN fn_notifications_recipient.RecipientKey IS '收件人稳定键';
COMMENT ON COLUMN fn_notifications_recipient.UserId IS '用户标识';
COMMENT ON COLUMN fn_notifications_recipient.AddressDigest IS '地址摘要';
COMMENT ON COLUMN fn_notifications_recipient.ResolutionStatusKey IS '解析状态键';
COMMENT ON COLUMN fn_notifications_recipient.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON TABLE fn_notifications_recipient IS '通知收件人表';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.UserId IS '用户标识';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.ProviderProfileVersionId IS '渠道配置版本标识';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.EndpointKindKey IS '端点类型键';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.ProtectedValue IS '受保护的端点原值';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.MaskedValue IS '脱敏后的端点值';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.VerificationStatusKey IS '端点验证状态键';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_recipient_endpoint.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_notifications_recipient_endpoint IS '通知收件端点表';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.RecipientEndpointId IS '收件端点标识';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.UserId IS '用户标识';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.CodeHash IS '验证码哈希';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.AttemptCount IS '已尝试次数';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.MaxAttempts IS '最大尝试次数';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.ConsumedAtUtc IS '消费时间(UTC)';
COMMENT ON COLUMN fn_notifications_recipient_endpoint_challenge.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON TABLE fn_notifications_recipient_endpoint_challenge IS '收件端点验证码挑战表';
COMMENT ON COLUMN fn_notifications_subscription_grant.Id IS '应用生成的授权台账标识';
COMMENT ON COLUMN fn_notifications_subscription_grant.BindingId IS '用户与应用绑定标识';
COMMENT ON COLUMN fn_notifications_subscription_grant.TemplateId IS '微信订阅模板标识';
COMMENT ON COLUMN fn_notifications_subscription_grant.AuthorizationId IS '客户端订阅交互幂等标识，不代表厂商可信库存';
COMMENT ON COLUMN fn_notifications_subscription_grant.ReportedStatusKey IS '首次客户端上报的不可变接受或拒绝状态，用于拒绝冲突重放';
COMMENT ON COLUMN fn_notifications_subscription_grant.StateKey IS '本地授权可用、预留、核销或待对账状态';
COMMENT ON COLUMN fn_notifications_subscription_grant.DeliveryId IS '预留该授权的投递标识';
COMMENT ON COLUMN fn_notifications_subscription_grant.LeaseGeneration IS '预留投递租约世代';
COMMENT ON COLUMN fn_notifications_subscription_grant.CreatedAtUtc IS '本地授权事实登记时间（UTC）';
COMMENT ON TABLE fn_notifications_subscription_grant IS '一次性本地订阅同意台账，客户端记录不是厂商库存证明';
COMMENT ON COLUMN fn_notifications_template.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_template.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_notifications_template.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_notifications_template.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_notifications_template.TemplateKey IS '模板稳定键';
COMMENT ON COLUMN fn_notifications_template.ChannelKey IS '渠道键';
COMMENT ON COLUMN fn_notifications_template.ContentCategoryKey IS '内容政策类别键';
COMMENT ON COLUMN fn_notifications_template.DraftSubject IS '草稿主题';
COMMENT ON COLUMN fn_notifications_template.DraftBodyJson IS '草稿正文(JSON)';
COMMENT ON COLUMN fn_notifications_template.DraftParameterSchemaJson IS '草稿参数结构(JSON)';
COMMENT ON COLUMN fn_notifications_template.DraftRevision IS '草稿修订号';
COMMENT ON COLUMN fn_notifications_template.LatestPublishedVersionId IS '最新已发布版本标识';
COMMENT ON COLUMN fn_notifications_template.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_notifications_template.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_template.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_notifications_template.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_notifications_template IS '通知模板表';
COMMENT ON COLUMN fn_notifications_template_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_template_version.TemplateId IS '模板标识';
COMMENT ON COLUMN fn_notifications_template_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_notifications_template_version.SchemaVersion IS 'Schema 版本';
COMMENT ON COLUMN fn_notifications_template_version.Subject IS '主题';
COMMENT ON COLUMN fn_notifications_template_version.BodyJson IS 'Body(JSON)';
COMMENT ON COLUMN fn_notifications_template_version.ParameterSchemaJson IS '参数结构(JSON)';
COMMENT ON COLUMN fn_notifications_template_version.ContentClassificationKey IS '内容安全分级键';
COMMENT ON COLUMN fn_notifications_template_version.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_notifications_template_version.PublishedById IS '发布人标识';
COMMENT ON COLUMN fn_notifications_template_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON TABLE fn_notifications_template_version IS '通知模板版本表';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.Id IS '逻辑主键';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.TenantScopeKey IS '租户作用域键';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.UserId IS '平台用户标识';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.AppId IS '小程序 AppId';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.ProviderProfileVersionId IS '渠道配置版本';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.OpenIdProtected IS '受保护 OpenId';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.OpenIdMask IS 'OpenId 掩码';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.OpenIdSha256Hex IS 'OpenId 指纹';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.UnionIdProtected IS '受保护 UnionId';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.UnionIdMask IS 'UnionId 掩码';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.VerificationStatusKey IS '绑定状态';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.RecipientEndpointId IS '关联收件端点';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_binding.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_notifications_wechat_miniprogram_binding IS '微信小程序 OpenId 绑定表';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_subscription.BindingId IS '绑定标识';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_subscription.TemplateId IS '订阅模板标识';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_subscription.StatusKey IS '授权状态';
COMMENT ON COLUMN fn_notifications_wechat_miniprogram_subscription.AuthorizedAtUtc IS '授权时间(UTC)';
COMMENT ON TABLE fn_notifications_wechat_miniprogram_subscription IS '微信小程序订阅消息授权表';
COMMENT ON COLUMN fn_ocr_id_card_task.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ocr_id_card_task.SourceFileId IS '源文件标识';
COMMENT ON COLUMN fn_ocr_id_card_task.StatusKey IS '状态键';
COMMENT ON COLUMN fn_ocr_id_card_task.RecognizedName IS '识别出的姓名';
COMMENT ON COLUMN fn_ocr_id_card_task.RecognizedIdNumber IS '识别出的证件号';
COMMENT ON COLUMN fn_ocr_id_card_task.RecognizedGender IS '识别出的性别';
COMMENT ON COLUMN fn_ocr_id_card_task.RecognizedNation IS '识别出的民族';
COMMENT ON COLUMN fn_ocr_id_card_task.RecognizedAddress IS '识别出的地址';
COMMENT ON COLUMN fn_ocr_id_card_task.RecognizedBirthDate IS '识别出的出生日期';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedName IS '确认后的姓名';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedIdNumber IS '确认后的证件号';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedGender IS '确认后的性别';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedNation IS '确认后的民族';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedAddress IS '确认后的地址';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedBirthDate IS '确认后的出生日期';
COMMENT ON COLUMN fn_ocr_id_card_task.RawResultJson IS 'Raw Result(JSON)';
COMMENT ON COLUMN fn_ocr_id_card_task.FailureMessage IS '失败消息';
COMMENT ON COLUMN fn_ocr_id_card_task.RecognizedAtUtc IS 'Recognized At(UTC)';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedAtUtc IS '确认时间(UTC)';
COMMENT ON COLUMN fn_ocr_id_card_task.RejectedAtUtc IS 'Rejected At(UTC)';
COMMENT ON COLUMN fn_ocr_id_card_task.ConfirmedByUserId IS '确认人用户标识';
COMMENT ON COLUMN fn_ocr_id_card_task.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ocr_id_card_task.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_ocr_id_card_task.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_ocr_id_card_task.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_ocr_id_card_task IS 'OCR身份证识别任务表';
COMMENT ON COLUMN fn_ocr_provider_config.Id IS '逻辑主键';
COMMENT ON COLUMN fn_ocr_provider_config.ProviderKey IS '存储提供程序键';
COMMENT ON COLUMN fn_ocr_provider_config.Name IS '名称';
COMMENT ON COLUMN fn_ocr_provider_config.BaseUrl IS '基础地址';
COMMENT ON COLUMN fn_ocr_provider_config.ApiKeyProtected IS '受保护的 API 密钥';
COMMENT ON COLUMN fn_ocr_provider_config.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_ocr_provider_config.LastTestedAtUtc IS 'Last Tested At(UTC)';
COMMENT ON COLUMN fn_ocr_provider_config.LastTestStatusKey IS '最近一次探测状态键';
COMMENT ON COLUMN fn_ocr_provider_config.LastTestMessage IS '最近一次探测消息';
COMMENT ON COLUMN fn_ocr_provider_config.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_ocr_provider_config.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_ocr_provider_config.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_ocr_provider_config IS 'OCR提供程序配置表';
COMMENT ON COLUMN fn_organization_position.Id IS '逻辑主键';
COMMENT ON COLUMN fn_organization_position.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_organization_position.Code IS '编码';
COMMENT ON COLUMN fn_organization_position.Name IS '名称';
COMMENT ON COLUMN fn_organization_position.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_organization_position.IsActive IS '是否启用';
COMMENT ON COLUMN fn_organization_position.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_organization_position.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_organization_position.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_organization_position IS '组织机构岗位表';
COMMENT ON COLUMN fn_organization_position_import.Id IS '逻辑主键';
COMMENT ON COLUMN fn_organization_position_import.TenantId IS '所属租户标识';
COMMENT ON COLUMN fn_organization_position_import.TaskId IS '导入任务关联标识，不建立跨模块外键';
COMMENT ON COLUMN fn_organization_position_import.LineNumber IS '原始工作簿行号，从一开始';
COMMENT ON COLUMN fn_organization_position_import.PayloadHash IS '不可变导入行载荷 SHA256 摘要';
COMMENT ON COLUMN fn_organization_position_import.PositionId IS '已完成的岗位标识，占位与业务写入同事务';
COMMENT ON COLUMN fn_organization_position_import.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON TABLE fn_organization_position_import IS '岗位导入幂等回执';
COMMENT ON COLUMN fn_organization_position_level.Id IS '逻辑主键';
COMMENT ON COLUMN fn_organization_position_level.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_organization_position_level.Code IS '编码';
COMMENT ON COLUMN fn_organization_position_level.Name IS '名称';
COMMENT ON COLUMN fn_organization_position_level.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_organization_position_level.IsActive IS '是否启用';
COMMENT ON COLUMN fn_organization_position_level.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_organization_position_level.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_organization_position_level.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_organization_position_level IS '组织机构职级表';
COMMENT ON COLUMN fn_organization_registration_assignment.Id IS '注册分配意图的应用端 UUID v7';
COMMENT ON COLUMN fn_organization_registration_assignment.TenantId IS '可信租户标识';
COMMENT ON COLUMN fn_organization_registration_assignment.MemberId IS '来源成员关系标识';
COMMENT ON COLUMN fn_organization_registration_assignment.MemberVersion IS '激活后的成员版本';
COMMENT ON COLUMN fn_organization_registration_assignment.UserId IS '目标账号标识';
COMMENT ON COLUMN fn_organization_registration_assignment.UnitId IS '目标机构单元标识';
COMMENT ON COLUMN fn_organization_registration_assignment.PositionId IS '可选目标职位标识';
COMMENT ON COLUMN fn_organization_registration_assignment.Status IS 'Pending、Completed 或 Skipped';
COMMENT ON COLUMN fn_organization_registration_assignment.ErrorCode IS '最近一次稳定错误码';
COMMENT ON COLUMN fn_organization_registration_assignment.CreatedAtUtc IS '激活事实时间';
COMMENT ON COLUMN fn_organization_registration_assignment.DueAtUtc IS '下次处理时间';
COMMENT ON COLUMN fn_organization_registration_assignment.Version IS '本地并发版本';
COMMENT ON TABLE fn_organization_registration_assignment IS '注册方式组织分配的持久恢复意图';
COMMENT ON COLUMN fn_organization_reporting_guard.Id IS '应用端UUIDv7串行门闩标识';
COMMENT ON COLUMN fn_organization_reporting_guard.TenantId IS '可信租户标识；每个租户只有一个写门闩';
COMMENT ON TABLE fn_organization_reporting_guard IS '租户直属汇报图写入串行门闩；不保存身份资料';
COMMENT ON COLUMN fn_organization_reporting_line.Id IS '应用端UUIDv7汇报关系标识';
COMMENT ON COLUMN fn_organization_reporting_line.TenantId IS '认证上下文中的可信租户标识';
COMMENT ON COLUMN fn_organization_reporting_line.EmployeeUserId IS '当前租户的人员标识；身份由Identity验证';
COMMENT ON COLUMN fn_organization_reporting_line.ManagerUserId IS '明确直属上级标识；空值表示没有直属上级';
COMMENT ON COLUMN fn_organization_reporting_line.Revision IS '直属关系的乐观锁修订';
COMMENT ON COLUMN fn_organization_reporting_line.UpdatedById IS '认证上下文中的实际操作人';
COMMENT ON COLUMN fn_organization_reporting_line.UpdatedAtUtc IS '最近变更时间；统一UTC微秒精度';
COMMENT ON TABLE fn_organization_reporting_line IS '人员明确配置的直属汇报关系；不从部门或职级推定';
COMMENT ON COLUMN fn_organization_unit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_organization_unit.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_organization_unit.ParentId IS '父级标识';
COMMENT ON COLUMN fn_organization_unit.Code IS '编码';
COMMENT ON COLUMN fn_organization_unit.Name IS '名称';
COMMENT ON COLUMN fn_organization_unit.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_organization_unit.IsActive IS '是否启用';
COMMENT ON COLUMN fn_organization_unit.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_organization_unit.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_organization_unit.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_organization_unit IS '组织机构机构单元表';
COMMENT ON COLUMN fn_organization_unit_leadership.Id IS '复用机构逻辑主键的一对一配置标识';
COMMENT ON COLUMN fn_organization_unit_leadership.TenantId IS '由当前可信租户及所属机构确定的租户标识';
COMMENT ON COLUMN fn_organization_unit_leadership.LeaderUserId IS '明确配置的负责人；空值表示尚无负责人';
COMMENT ON COLUMN fn_organization_unit_leadership.Revision IS '负责人配置的乐观锁修订';
COMMENT ON COLUMN fn_organization_unit_leadership.UpdatedById IS '认证上下文中的实际配置人标识';
COMMENT ON COLUMN fn_organization_unit_leadership.UpdatedAtUtc IS '最近配置时间；统一UTC微秒精度';
COMMENT ON TABLE fn_organization_unit_leadership IS '机构明确授权的负责人配置；不从隶属成员推定';
COMMENT ON COLUMN fn_organization_user_position.Id IS '逻辑主键';
COMMENT ON COLUMN fn_organization_user_position.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_organization_user_position.UserId IS '用户标识';
COMMENT ON COLUMN fn_organization_user_position.PositionId IS '岗位标识';
COMMENT ON COLUMN fn_organization_user_position.IsPrimary IS '是否主关联';
COMMENT ON COLUMN fn_organization_user_position.IsActive IS '是否启用';
COMMENT ON COLUMN fn_organization_user_position.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_organization_user_position.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_organization_user_position.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_organization_user_position IS '组织机构用户岗位表';
COMMENT ON COLUMN fn_organization_user_unit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_organization_user_unit.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_organization_user_unit.UserId IS '用户标识';
COMMENT ON COLUMN fn_organization_user_unit.UnitId IS '机构单元标识';
COMMENT ON COLUMN fn_organization_user_unit.IsPrimary IS '是否主关联';
COMMENT ON COLUMN fn_organization_user_unit.IsActive IS '是否启用';
COMMENT ON COLUMN fn_organization_user_unit.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_organization_user_unit.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_organization_user_unit.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_organization_user_unit.PublishedProjectionVersion IS '已发布读投影源版本';
COMMENT ON TABLE fn_organization_user_unit IS '组织机构用户机构表';
COMMENT ON COLUMN fn_outbox_message.SchemaVersion IS 'Schema 版本';
COMMENT ON COLUMN fn_outbox_message.ContentType IS '内容类型';
COMMENT ON COLUMN fn_outbox_message.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_outbox_message.Payload IS '消息正文';
COMMENT ON COLUMN fn_outbox_message.Attempts IS '重试次数';
COMMENT ON COLUMN fn_outbox_message.Error IS '错误信息';
COMMENT ON TABLE fn_outbox_message IS '事务发件箱消息，承载待发布的集成事件';
COMMENT ON COLUMN fn_payment_merchant_config.Id IS '逻辑主键';
COMMENT ON COLUMN fn_payment_merchant_config.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_payment_merchant_config.Name IS '名称';
COMMENT ON COLUMN fn_payment_merchant_config.ChannelKey IS '渠道键';
COMMENT ON COLUMN fn_payment_merchant_config.AppId IS '应用标识';
COMMENT ON COLUMN fn_payment_merchant_config.MerchantId IS '商户标识';
COMMENT ON COLUMN fn_payment_merchant_config.CertificateSerialNo IS '证书序列号';
COMMENT ON COLUMN fn_payment_merchant_config.NotifyUrl IS '通知回调地址';
COMMENT ON COLUMN fn_payment_merchant_config.ApiV3KeyProtected IS '受保护的 API v3 密钥';
COMMENT ON COLUMN fn_payment_merchant_config.PrivateKeyProtected IS '受保护的私钥';
COMMENT ON COLUMN fn_payment_merchant_config.IsDefault IS '是否默认';
COMMENT ON COLUMN fn_payment_merchant_config.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_payment_merchant_config.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_payment_merchant_config.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_payment_merchant_config.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_payment_merchant_config IS '支付商户配置表';
COMMENT ON COLUMN fn_payment_notify_receipt.Id IS '逻辑主键';
COMMENT ON COLUMN fn_payment_notify_receipt.MerchantConfigId IS '商户配置标识';
COMMENT ON COLUMN fn_payment_notify_receipt.ProviderNotifyId IS '渠道通知标识';
COMMENT ON COLUMN fn_payment_notify_receipt.EventTypeKey IS '事件类型键';
COMMENT ON COLUMN fn_payment_notify_receipt.OutTradeNo IS '商户订单号';
COMMENT ON COLUMN fn_payment_notify_receipt.ProcessStatusKey IS '回执处理状态键';
COMMENT ON COLUMN fn_payment_notify_receipt.PayloadSummary IS '载荷摘要';
COMMENT ON COLUMN fn_payment_notify_receipt.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON TABLE fn_payment_notify_receipt IS '支付渠道回执表';
COMMENT ON COLUMN fn_payment_order.Id IS '逻辑主键';
COMMENT ON COLUMN fn_payment_order.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_payment_order.MerchantConfigId IS '商户配置标识';
COMMENT ON COLUMN fn_payment_order.ChannelKey IS '渠道键';
COMMENT ON COLUMN fn_payment_order.OutTradeNo IS '商户订单号';
COMMENT ON COLUMN fn_payment_order.TradeStateKey IS '交易状态键';
COMMENT ON COLUMN fn_payment_order.AmountMinor IS '金额(最小货币单位)';
COMMENT ON COLUMN fn_payment_order.Currency IS '币种';
COMMENT ON COLUMN fn_payment_order.Subject IS '主题';
COMMENT ON COLUMN fn_payment_order.Description IS '描述';
COMMENT ON COLUMN fn_payment_order.CodeUrl IS '付款码地址';
COMMENT ON COLUMN fn_payment_order.ProviderTransactionId IS '渠道交易标识';
COMMENT ON COLUMN fn_payment_order.FailMessage IS '失败消息';
COMMENT ON COLUMN fn_payment_order.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_payment_order.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_payment_order.PaidAtUtc IS 'Paid At(UTC)';
COMMENT ON COLUMN fn_payment_order.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_payment_order.IdempotencyKey IS '调用方固定的订单创建身份';
COMMENT ON COLUMN fn_payment_order.RequestHash IS '创建请求摘要';
COMMENT ON TABLE fn_payment_order IS '支付订单表';
COMMENT ON COLUMN fn_payment_refund.Id IS '逻辑主键';
COMMENT ON COLUMN fn_payment_refund.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_payment_refund.OrderId IS '订单标识';
COMMENT ON COLUMN fn_payment_refund.MerchantConfigId IS '商户配置标识';
COMMENT ON COLUMN fn_payment_refund.OutTradeNo IS '商户订单号';
COMMENT ON COLUMN fn_payment_refund.OutRefundNo IS '商户退款号';
COMMENT ON COLUMN fn_payment_refund.RefundStateKey IS '退款状态键';
COMMENT ON COLUMN fn_payment_refund.AmountMinor IS '金额(最小货币单位)';
COMMENT ON COLUMN fn_payment_refund.Currency IS '币种';
COMMENT ON COLUMN fn_payment_refund.Reason IS '原因说明';
COMMENT ON COLUMN fn_payment_refund.ProviderRefundId IS '渠道退款标识';
COMMENT ON COLUMN fn_payment_refund.FailMessage IS '失败消息';
COMMENT ON COLUMN fn_payment_refund.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_payment_refund.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_payment_refund.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_payment_refund.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_payment_refund IS '支付退款表';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.Id IS '支付创建幂等身份 UUID v7';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.SubscriptionId IS 'Tenancy 原始订阅';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.TenantId IS '支付收款租户';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.BeneficiaryTenantId IS '权益受益租户';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.MerchantConfigId IS '冻结收款商户';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.AmountMinor IS '冻结最小单位金额';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.Currency IS '冻结规范币种';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.EffectiveFromUtc IS '权益最早生效 UTC';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.EffectiveToUtc IS '权益最晚生效 UTC';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.PaymentOrderId IS '实际资金订单';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.ProviderTransactionId IS '已验证渠道交易标识';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.PaidAtUtc IS '已验证支付时间 UTC';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.LastRefundId IS '最近成功退款身份';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.RefundAmountMinor IS '最近已验证退款金额';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.Phase IS '创建付款履约退款或核对阶段';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.ErrorCode IS '最近稳定失败码';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.DueAtUtc IS '下次恢复时间 UTC';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.LeaseId IS '当前恢复租约身份';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.LeaseUntilUtc IS '当前租约到期 UTC';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.Attempt IS '连续恢复次数';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.UpdatedAtUtc IS '最近更新时间 UTC';
COMMENT ON COLUMN fn_payment_subscription_fulfillment.Version IS '工作项乐观并发版本';
COMMENT ON TABLE fn_payment_subscription_fulfillment IS 'Payments 自有订阅履约恢复与资金绑定';
COMMENT ON COLUMN fn_platform_backup_run.Id IS '逻辑主键';
COMMENT ON COLUMN fn_platform_backup_run.TaskId IS '任务标识';
COMMENT ON COLUMN fn_platform_backup_run.Status IS '运行状态';
COMMENT ON COLUMN fn_platform_backup_run.StartedAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_platform_backup_run.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_platform_backup_run.ArtifactFileName IS '产物文件名';
COMMENT ON COLUMN fn_platform_backup_run.ArtifactSizeBytes IS '产物大小(字节)';
COMMENT ON COLUMN fn_platform_backup_run.ArtifactContentType IS '产物内容类型';
COMMENT ON COLUMN fn_platform_backup_run.SummaryMessage IS '摘要或错误信息';
COMMENT ON COLUMN fn_platform_backup_run.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON TABLE fn_platform_backup_run IS '平台授权备份运行结果表';
COMMENT ON COLUMN fn_platform_backup_task.Id IS '逻辑主键';
COMMENT ON COLUMN fn_platform_backup_task.TaskKey IS '任务键';
COMMENT ON COLUMN fn_platform_backup_task.DisplayName IS '展示名称';
COMMENT ON COLUMN fn_platform_backup_task.Description IS '说明';
COMMENT ON COLUMN fn_platform_backup_task.DatabaseProvider IS '数据库提供程序';
COMMENT ON COLUMN fn_platform_backup_task.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_platform_backup_task.SortOrder IS '排序';
COMMENT ON COLUMN fn_platform_backup_task.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_platform_backup_task.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_platform_backup_task IS '平台授权备份任务目录表';
COMMENT ON COLUMN fn_platform_release_note.Id IS '逻辑主键';
COMMENT ON COLUMN fn_platform_release_note.VersionLabel IS '版本标签';
COMMENT ON COLUMN fn_platform_release_note.VersionSortKey IS '版本排序键';
COMMENT ON COLUMN fn_platform_release_note.Title IS '标题';
COMMENT ON COLUMN fn_platform_release_note.Content IS '正文内容';
COMMENT ON COLUMN fn_platform_release_note.Status IS '状态';
COMMENT ON COLUMN fn_platform_release_note.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON COLUMN fn_platform_release_note.PublishedByUserId IS '发布人用户标识';
COMMENT ON COLUMN fn_platform_release_note.RetractedAtUtc IS '撤回时间(UTC)';
COMMENT ON COLUMN fn_platform_release_note.RetractedByUserId IS '撤回人用户标识';
COMMENT ON COLUMN fn_platform_release_note.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_platform_release_note.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_platform_release_note.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_platform_release_note.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_platform_release_note.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_platform_release_note IS '平台更新日志表';
COMMENT ON COLUMN fn_platform_release_note_read.Id IS '逻辑主键';
COMMENT ON COLUMN fn_platform_release_note_read.ReleaseNoteId IS '更新日志标识';
COMMENT ON COLUMN fn_platform_release_note_read.UserId IS '用户标识';
COMMENT ON COLUMN fn_platform_release_note_read.ReadAtUtc IS '已读时间(UTC)';
COMMENT ON TABLE fn_platform_release_note_read IS '平台更新日志用户已读表';
COMMENT ON COLUMN fn_pre_v1_naming_contract_state.Id IS '逻辑主键';
COMMENT ON COLUMN fn_pre_v1_naming_contract_state.SchemaMode IS 'Schema 模式';
COMMENT ON COLUMN fn_pre_v1_naming_contract_state.DestructiveDdlApprovalId IS '破坏性 DDL 审批标识';
COMMENT ON COLUMN fn_pre_v1_naming_contract_state.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_pre_v1_naming_contract_state IS '1.0 前命名契约迁移状态';
COMMENT ON COLUMN fn_printing_template.Id IS '逻辑主键';
COMMENT ON COLUMN fn_printing_template.TemplateKey IS '模板稳定键';
COMMENT ON COLUMN fn_printing_template.Name IS '名称';
COMMENT ON COLUMN fn_printing_template.FormSchemaKey IS '表单结构键';
COMMENT ON COLUMN fn_printing_template.LayoutHtml IS '布局 HTML';
COMMENT ON COLUMN fn_printing_template.LatestPublishedVersionNumber IS '最新已发布版本号';
COMMENT ON COLUMN fn_printing_template.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_printing_template.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_printing_template.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_printing_template.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_printing_template IS '打印模板表';
COMMENT ON COLUMN fn_printing_template_tenant_grant.Id IS '逻辑主键';
COMMENT ON COLUMN fn_printing_template_tenant_grant.TenantId IS '获授租户标识，不建立跨模块外键';
COMMENT ON COLUMN fn_printing_template_tenant_grant.TemplateId IS '本模块打印模板定义标识';
COMMENT ON COLUMN fn_printing_template_tenant_grant.VersionNumber IS '明确获授的不可变发布版本';
COMMENT ON COLUMN fn_printing_template_tenant_grant.GrantedByUserId IS '授权操作人标识';
COMMENT ON COLUMN fn_printing_template_tenant_grant.CreatedAtUtc IS '授权时间(UTC)';
COMMENT ON TABLE fn_printing_template_tenant_grant IS '打印模板发布版本租户授权';
COMMENT ON COLUMN fn_printing_template_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_printing_template_version.TemplateId IS '模板标识';
COMMENT ON COLUMN fn_printing_template_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_printing_template_version.LayoutHtml IS '布局 HTML';
COMMENT ON COLUMN fn_printing_template_version.ChangeNote IS '变更说明';
COMMENT ON COLUMN fn_printing_template_version.PublishedByUserId IS '发布人用户标识';
COMMENT ON COLUMN fn_printing_template_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON TABLE fn_printing_template_version IS '打印模板版本表';
COMMENT ON COLUMN fn_regions_administrative_region.Id IS '逻辑主键';
COMMENT ON COLUMN fn_regions_administrative_region.ParentId IS '父级区域标识';
COMMENT ON COLUMN fn_regions_administrative_region.Code IS '稳定区域编码';
COMMENT ON COLUMN fn_regions_administrative_region.Name IS '名称';
COMMENT ON COLUMN fn_regions_administrative_region.ShortName IS '简称';
COMMENT ON COLUMN fn_regions_administrative_region.MergerName IS '合并全称路径';
COMMENT ON COLUMN fn_regions_administrative_region.ZipCode IS '邮政编码';
COMMENT ON COLUMN fn_regions_administrative_region.CityCode IS '城市编码';
COMMENT ON COLUMN fn_regions_administrative_region."LEVEL" IS '层级(1-5)';
COMMENT ON COLUMN fn_regions_administrative_region.RegionType IS '区域类型';
COMMENT ON COLUMN fn_regions_administrative_region.PinYin IS '拼音';
COMMENT ON COLUMN fn_regions_administrative_region.Longitude IS '经度';
COMMENT ON COLUMN fn_regions_administrative_region.Latitude IS '纬度';
COMMENT ON COLUMN fn_regions_administrative_region.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_regions_administrative_region.Remark IS '备注';
COMMENT ON COLUMN fn_regions_administrative_region.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_regions_administrative_region.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_regions_administrative_region.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_regions_administrative_region IS '行政区域表';
COMMENT ON COLUMN fn_regions_dataset_manifest.Id IS '逻辑主键';
COMMENT ON COLUMN fn_regions_dataset_manifest.DatasetKey IS '数据集键';
COMMENT ON COLUMN fn_regions_dataset_manifest.DatasetVersion IS '数据集版本';
COMMENT ON COLUMN fn_regions_dataset_manifest.SourceDigest IS '来源摘要';
COMMENT ON COLUMN fn_regions_dataset_manifest.RecordCount IS '记录数';
COMMENT ON COLUMN fn_regions_dataset_manifest.AppliedAtUtc IS '应用时间(UTC)';
COMMENT ON COLUMN fn_regions_dataset_manifest.AppliedByUserId IS '应用人用户标识';
COMMENT ON TABLE fn_regions_dataset_manifest IS '行政区域数据集应用清单表';
COMMENT ON COLUMN fn_reporting_data_source.Id IS '逻辑主键';
COMMENT ON COLUMN fn_reporting_data_source.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_reporting_data_source.Name IS '名称';
COMMENT ON COLUMN fn_reporting_data_source.ProviderKey IS '存储提供程序键';
COMMENT ON COLUMN fn_reporting_data_source.ServerHost IS '服务器主机';
COMMENT ON COLUMN fn_reporting_data_source.Port IS '端口';
COMMENT ON COLUMN fn_reporting_data_source.DatabaseName IS '数据库名';
COMMENT ON COLUMN fn_reporting_data_source.Username IS '用户名';
COMMENT ON COLUMN fn_reporting_data_source.PasswordProtected IS '受保护的密码';
COMMENT ON COLUMN fn_reporting_data_source.TrustServerCertificate IS '是否信任服务器证书';
COMMENT ON COLUMN fn_reporting_data_source.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_reporting_data_source.LastTestedAtUtc IS 'Last Tested At(UTC)';
COMMENT ON COLUMN fn_reporting_data_source.LastTestStatusKey IS '最近一次探测状态键';
COMMENT ON COLUMN fn_reporting_data_source.LastTestMessage IS '最近一次探测消息';
COMMENT ON COLUMN fn_reporting_data_source.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_reporting_data_source.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_reporting_data_source.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_reporting_data_source IS '报表数据源表';
COMMENT ON COLUMN fn_reporting_definition.Id IS '逻辑主键';
COMMENT ON COLUMN fn_reporting_definition.GroupId IS '分组标识';
COMMENT ON COLUMN fn_reporting_definition.DataSourceId IS '数据源标识';
COMMENT ON COLUMN fn_reporting_definition.DefinitionKey IS '定义稳定键';
COMMENT ON COLUMN fn_reporting_definition.Name IS '名称';
COMMENT ON COLUMN fn_reporting_definition.Description IS '描述';
COMMENT ON COLUMN fn_reporting_definition.QueryPortKey IS '查询端口键';
COMMENT ON COLUMN fn_reporting_definition.ParameterSchemaJson IS '参数结构(JSON)';
COMMENT ON COLUMN fn_reporting_definition.LayoutConfigJson IS 'Layout Config(JSON)';
COMMENT ON COLUMN fn_reporting_definition.LatestPublishedVersionNumber IS '最新已发布版本号';
COMMENT ON COLUMN fn_reporting_definition.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_reporting_definition.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_reporting_definition.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_reporting_definition.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_reporting_definition IS '报表定义表';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.DefinitionId IS '本模块定义身份';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.TenantId IS 'Host 明确授权的目标租户，无跨模块外键';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.IsEnabled IS '显式发布授权启用状态';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.Version IS '授权并发版本';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.CreatedAtUtc IS '创建 UTC 时间';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.CreatedByUserId IS '可信创建主体';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.UpdatedAtUtc IS '更新 UTC 时间';
COMMENT ON COLUMN fn_reporting_definition_tenant_grant.UpdatedByUserId IS '可信更新主体';
COMMENT ON TABLE fn_reporting_definition_tenant_grant IS '报表定义到租户的显式发布授权';
COMMENT ON COLUMN fn_reporting_definition_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_reporting_definition_version.DefinitionId IS '定义标识';
COMMENT ON COLUMN fn_reporting_definition_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_reporting_definition_version.DataSourceId IS '数据源标识';
COMMENT ON COLUMN fn_reporting_definition_version.QueryPortKey IS '查询端口键';
COMMENT ON COLUMN fn_reporting_definition_version.ParameterSchemaJson IS '参数结构(JSON)';
COMMENT ON COLUMN fn_reporting_definition_version.LayoutConfigJson IS 'Layout Config(JSON)';
COMMENT ON COLUMN fn_reporting_definition_version.ChangeNote IS '变更说明';
COMMENT ON COLUMN fn_reporting_definition_version.PublishedByUserId IS '发布人用户标识';
COMMENT ON COLUMN fn_reporting_definition_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON TABLE fn_reporting_definition_version IS '报表定义版本表';
COMMENT ON COLUMN fn_reporting_definition_version_tenant_grant.Id IS '逻辑主键';
COMMENT ON COLUMN fn_reporting_definition_version_tenant_grant.TenantId IS '获授租户标识，不建立跨模块外键';
COMMENT ON COLUMN fn_reporting_definition_version_tenant_grant.DefinitionId IS '本模块报表定义标识';
COMMENT ON COLUMN fn_reporting_definition_version_tenant_grant.VersionNumber IS '明确获授的不可变发布版本';
COMMENT ON COLUMN fn_reporting_definition_version_tenant_grant.GrantedByUserId IS '授权操作人标识';
COMMENT ON COLUMN fn_reporting_definition_version_tenant_grant.CreatedAtUtc IS '授权时间(UTC)';
COMMENT ON TABLE fn_reporting_definition_version_tenant_grant IS '报表发布版本租户授权';
COMMENT ON COLUMN fn_reporting_export_task.Id IS '逻辑主键';
COMMENT ON COLUMN fn_reporting_export_task.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_reporting_export_task.DefinitionId IS '定义标识';
COMMENT ON COLUMN fn_reporting_export_task.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_reporting_export_task.DefinitionKey IS '定义稳定键';
COMMENT ON COLUMN fn_reporting_export_task.DefinitionName IS '定义名称';
COMMENT ON COLUMN fn_reporting_export_task.FormatKey IS '格式键';
COMMENT ON COLUMN fn_reporting_export_task.ParametersJson IS 'Parameters(JSON)';
COMMENT ON COLUMN fn_reporting_export_task.StatusKey IS '状态键';
COMMENT ON COLUMN fn_reporting_export_task.OutputFileId IS '输出文件标识';
COMMENT ON COLUMN fn_reporting_export_task.OutputFileName IS '输出文件名';
COMMENT ON COLUMN fn_reporting_export_task.RowCount IS '行数';
COMMENT ON COLUMN fn_reporting_export_task.ErrorCode IS '错误码';
COMMENT ON COLUMN fn_reporting_export_task.ErrorMessage IS '错误消息';
COMMENT ON COLUMN fn_reporting_export_task.RequestedByUserId IS '请求人用户标识';
COMMENT ON COLUMN fn_reporting_export_task.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_reporting_export_task.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_reporting_export_task.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_reporting_export_task.LeaseId IS '当前执行租约标识';
COMMENT ON COLUMN fn_reporting_export_task.LeaseExpiresAtUtc IS '执行租约到期时间 UTC';
COMMENT ON COLUMN fn_reporting_export_task.ActorPermissionCodesJson IS '创建时主体权限码快照 JSON，供 Worker 崩溃恢复重建授权';
COMMENT ON COLUMN fn_reporting_export_task.ActorSessionBindingJson IS '私有原会话可信绑定；缺失时执行和下载失败关闭';
COMMENT ON TABLE fn_reporting_export_task IS '报表导出任务表';
COMMENT ON COLUMN fn_reporting_group.Id IS '逻辑主键';
COMMENT ON COLUMN fn_reporting_group.ParentId IS '父级标识';
COMMENT ON COLUMN fn_reporting_group.Name IS '名称';
COMMENT ON COLUMN fn_reporting_group.SortOrder IS '排序顺序';
COMMENT ON COLUMN fn_reporting_group.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_reporting_group.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_reporting_group.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_reporting_group.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_reporting_group IS '报表分组表';
COMMENT ON COLUMN fn_seed_run.Profile IS '种子配置档';
COMMENT ON COLUMN fn_seed_run.EnvironmentName IS '环境名称';
COMMENT ON COLUMN fn_seed_run.Status IS '状态';
COMMENT ON COLUMN fn_seed_run.ApplicationVersion IS '应用版本';
COMMENT ON COLUMN fn_seed_run.CorrelationId IS '关联标识';
COMMENT ON COLUMN fn_seed_run.StartedAt IS '开始时间';
COMMENT ON COLUMN fn_seed_run.CompletedAt IS '完成时间';
COMMENT ON COLUMN fn_seed_run.ErrorCode IS '错误码';
COMMENT ON TABLE fn_seed_run IS '种子数据执行运行记录';
COMMENT ON COLUMN fn_seed_run_item.Contributor IS '贡献者名称';
COMMENT ON COLUMN fn_seed_run_item.ContributorVersion IS '贡献者版本';
COMMENT ON COLUMN fn_seed_run_item.Status IS '状态';
COMMENT ON COLUMN fn_seed_run_item.CreatedCount IS '新建数量';
COMMENT ON COLUMN fn_seed_run_item.UpdatedCount IS '更新数量';
COMMENT ON COLUMN fn_seed_run_item.SkippedCount IS '跳过数量';
COMMENT ON COLUMN fn_seed_run_item.StartedAt IS '开始时间';
COMMENT ON COLUMN fn_seed_run_item.CompletedAt IS '完成时间';
COMMENT ON COLUMN fn_seed_run_item.ErrorCode IS '错误码';
COMMENT ON TABLE fn_seed_run_item IS '种子数据贡献者执行明细';
COMMENT ON COLUMN fn_serialnumbers_allocation.Id IS '逻辑主键';
COMMENT ON COLUMN fn_serialnumbers_allocation.RuleId IS '规则标识';
COMMENT ON COLUMN fn_serialnumbers_allocation.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_serialnumbers_allocation.ScopeTenantKey IS '作用域租户键';
COMMENT ON COLUMN fn_serialnumbers_allocation.RuleKey IS '规则键';
COMMENT ON COLUMN fn_serialnumbers_allocation.ResetBucket IS '重置桶';
COMMENT ON COLUMN fn_serialnumbers_allocation.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_serialnumbers_allocation.SequenceValue IS '序列值';
COMMENT ON COLUMN fn_serialnumbers_allocation.SerialNumber IS '序列号';
COMMENT ON COLUMN fn_serialnumbers_allocation.AllocatedAtUtc IS '分配时间(UTC)';
COMMENT ON TABLE fn_serialnumbers_allocation IS '序列号分配记录表';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.Id IS '应用端UUID v7命令身份；重投复用同一标识';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.ApprovalRequestId IS 'DataApproval请求关联快照；不建立跨模块外键';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.RuleId IS 'SerialNumbers拥有的目标规则标识';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.RequestedByUserId IS '原始审批授权主体；不代表个人再次执行审批';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.ScenarioKey IS '固定审批场景键';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.InputHash IS '规范化授权输入的SHA256摘要';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.BeforeSnapshotJson IS '本次命令应用前的所有者规则快照';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.StatusKey IS 'applied已应用、cancelled无效果取消、compensated已补偿';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.AppliedVersion IS '规则实际应用后的修订；无效果取消为空';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.CompensatedVersion IS '规则实际补偿后的修订；未补偿为空';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.Revision IS '凭据乐观并发修订';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.CreatedAtUtc IS '命令凭据创建UTC微秒时间';
COMMENT ON COLUMN fn_serialnumbers_approval_cmd.UpdatedAtUtc IS '凭据最近变更UTC微秒时间';
COMMENT ON TABLE fn_serialnumbers_approval_cmd IS '流水号审批命令的应用及精确补偿凭据';
COMMENT ON COLUMN fn_serialnumbers_counter.Id IS '逻辑主键';
COMMENT ON COLUMN fn_serialnumbers_counter.RuleId IS '规则标识';
COMMENT ON COLUMN fn_serialnumbers_counter.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_serialnumbers_counter.ScopeTenantKey IS '作用域租户键';
COMMENT ON COLUMN fn_serialnumbers_counter.ResetBucket IS '重置桶';
COMMENT ON COLUMN fn_serialnumbers_counter.LastValue IS '最后计数值';
COMMENT ON COLUMN fn_serialnumbers_counter.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_serialnumbers_counter IS '序列号计数器表';
COMMENT ON COLUMN fn_serialnumbers_rule.Id IS '逻辑主键';
COMMENT ON COLUMN fn_serialnumbers_rule.RuleKey IS '规则键';
COMMENT ON COLUMN fn_serialnumbers_rule.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_serialnumbers_rule.Description IS '描述';
COMMENT ON COLUMN fn_serialnumbers_rule.Scope IS '作用域';
COMMENT ON COLUMN fn_serialnumbers_rule.ResetInterval IS '重置周期';
COMMENT ON COLUMN fn_serialnumbers_rule.Pattern IS '编号模式';
COMMENT ON COLUMN fn_serialnumbers_rule.MinimumValue IS '最小值';
COMMENT ON COLUMN fn_serialnumbers_rule.MaximumValue IS '最大值';
COMMENT ON COLUMN fn_serialnumbers_rule.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_serialnumbers_rule.IsEnabled IS '是否启用';
COMMENT ON COLUMN fn_serialnumbers_rule.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_serialnumbers_rule.CreatedByUserId IS '创建人用户标识';
COMMENT ON COLUMN fn_serialnumbers_rule.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_serialnumbers_rule.UpdatedByUserId IS '更新人用户标识';
COMMENT ON COLUMN fn_serialnumbers_rule.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_serialnumbers_rule IS '序列号规则表';
COMMENT ON COLUMN fn_settings_config_entry.Id IS '逻辑主键';
COMMENT ON COLUMN fn_settings_config_entry.ConfigKey IS '配置键';
COMMENT ON COLUMN fn_settings_config_entry.DisplayName IS '显示名称';
COMMENT ON COLUMN fn_settings_config_entry.Description IS '描述';
COMMENT ON COLUMN fn_settings_config_entry.ValueKind IS '值类型';
COMMENT ON COLUMN fn_settings_config_entry.Value IS '值';
COMMENT ON COLUMN fn_settings_config_entry.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_settings_config_entry.IsActive IS '是否启用';
COMMENT ON COLUMN fn_settings_config_entry.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_settings_config_entry.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_settings_config_entry.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_settings_config_entry.GroupName IS '分组名称';
COMMENT ON TABLE fn_settings_config_entry IS '系统设置配置项表';
COMMENT ON COLUMN fn_settings_dict_item.Id IS '逻辑主键';
COMMENT ON COLUMN fn_settings_dict_item.DictTypeId IS 'Dict Type标识';
COMMENT ON COLUMN fn_settings_dict_item.Label IS '显示标签';
COMMENT ON COLUMN fn_settings_dict_item.Value IS '值';
COMMENT ON COLUMN fn_settings_dict_item.Color IS '颜色';
COMMENT ON COLUMN fn_settings_dict_item.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_settings_dict_item.IsActive IS '是否启用';
COMMENT ON COLUMN fn_settings_dict_item.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_settings_dict_item.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_settings_dict_item.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_settings_dict_item IS '系统设置字典项表';
COMMENT ON COLUMN fn_settings_dict_type.Id IS '逻辑主键';
COMMENT ON COLUMN fn_settings_dict_type.Code IS '编码';
COMMENT ON COLUMN fn_settings_dict_type.Name IS '名称';
COMMENT ON COLUMN fn_settings_dict_type.Description IS '描述';
COMMENT ON COLUMN fn_settings_dict_type.DisplayOrder IS '显示顺序';
COMMENT ON COLUMN fn_settings_dict_type.IsActive IS '是否启用';
COMMENT ON COLUMN fn_settings_dict_type.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_settings_dict_type.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_settings_dict_type.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_settings_dict_type IS '系统设置字典类型表';
COMMENT ON COLUMN fn_settings_domain_audit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_settings_domain_audit.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_settings_domain_audit.ActionKey IS '操作键';
COMMENT ON COLUMN fn_settings_domain_audit.EntityId IS '实体标识';
COMMENT ON COLUMN fn_settings_domain_audit.Outcome IS '结果';
COMMENT ON COLUMN fn_settings_domain_audit.ActorUserId IS '操作者用户标识';
COMMENT ON COLUMN fn_settings_domain_audit.ActorDisplayName IS '操作者显示名';
COMMENT ON COLUMN fn_settings_domain_audit.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_settings_domain_audit.DiffSummaryJson IS '差异摘要(JSON)';
COMMENT ON COLUMN fn_settings_domain_audit.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_settings_domain_audit.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_settings_domain_audit IS '系统设置领域审计表';
COMMENT ON COLUMN fn_settings_query_scheme.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_settings_query_scheme.TenantId IS '可信租户；Host上下文为空';
COMMENT ON COLUMN fn_settings_query_scheme.ScopeKey IS '可信作用域键；Host为host，租户为tenant加冒号及无连字符UUID';
COMMENT ON COLUMN fn_settings_query_scheme.GridKey IS '业务所有者发布的稳定Grid键';
COMMENT ON COLUMN fn_settings_query_scheme.OwnerUserId IS '不可变创建主体';
COMMENT ON COLUMN fn_settings_query_scheme.Name IS '创建者定义的有界方案名';
COMMENT ON COLUMN fn_settings_query_scheme.SchemaVersion IS '保存时的业务查询Schema版本';
COMMENT ON COLUMN fn_settings_query_scheme.ConfigurationJson IS '有界筛选排序和展示配置，不含查询结果';
COMMENT ON COLUMN fn_settings_query_scheme.IsShared IS '仅当前租户可共享；Host必须为否';
COMMENT ON COLUMN fn_settings_query_scheme.CreatedAtUtc IS '创建UTC时间';
COMMENT ON COLUMN fn_settings_query_scheme.UpdatedAtUtc IS '最后修改UTC时间';
COMMENT ON COLUMN fn_settings_query_scheme.Version IS '正整数并发版本';
COMMENT ON TABLE fn_settings_query_scheme IS '按可信用户和Host或租户上下文隔离的受控查询方案';
COMMENT ON COLUMN fn_settings_query_scheme_default.Id IS '应用端 UUID v7';
COMMENT ON COLUMN fn_settings_query_scheme_default.TenantId IS '可信租户；Host上下文为空';
COMMENT ON COLUMN fn_settings_query_scheme_default.ScopeKey IS '可信作用域键；Host为host，租户为tenant加冒号及无连字符UUID';
COMMENT ON COLUMN fn_settings_query_scheme_default.GridKey IS '业务所有者发布的稳定Grid键';
COMMENT ON COLUMN fn_settings_query_scheme_default.UserId IS '当前用户身份';
COMMENT ON COLUMN fn_settings_query_scheme_default.DefaultSchemeId IS '个人选择；撤销共享或删除后读取时重新核对可见性';
COMMENT ON COLUMN fn_settings_query_scheme_default.Version IS '默认选择自己的并发版本；未选择时可为零';
COMMENT ON COLUMN fn_settings_query_scheme_default.CreatedAtUtc IS '首次建立用户上下文记录的UTC时间';
COMMENT ON TABLE fn_settings_query_scheme_default IS '每用户上下文与Grid的查询方案默认及写入互斥记录';
COMMENT ON COLUMN fn_settings_user_grid_preference.Id IS '逻辑主键';
COMMENT ON COLUMN fn_settings_user_grid_preference.UserId IS '用户标识';
COMMENT ON COLUMN fn_settings_user_grid_preference.GridKey IS '表格键';
COMMENT ON COLUMN fn_settings_user_grid_preference.SchemaVersion IS 'Schema 版本';
COMMENT ON COLUMN fn_settings_user_grid_preference.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_settings_user_grid_preference.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_settings_user_grid_preference.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_settings_user_grid_preference IS '系统设置user grid preference表';
COMMENT ON COLUMN fn_tenancy_domain_audit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_domain_audit.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_tenancy_domain_audit.ActionKey IS '操作键';
COMMENT ON COLUMN fn_tenancy_domain_audit.EntityId IS '实体标识';
COMMENT ON COLUMN fn_tenancy_domain_audit.Outcome IS '结果';
COMMENT ON COLUMN fn_tenancy_domain_audit.ActorUserId IS '操作者用户标识';
COMMENT ON COLUMN fn_tenancy_domain_audit.ActorDisplayName IS '操作者显示名';
COMMENT ON COLUMN fn_tenancy_domain_audit.TraceId IS '追踪标识';
COMMENT ON COLUMN fn_tenancy_domain_audit.DiffSummaryJson IS '差异摘要(JSON)';
COMMENT ON COLUMN fn_tenancy_domain_audit.OccurredAtUtc IS '发生时间(UTC)';
COMMENT ON COLUMN fn_tenancy_domain_audit.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_tenancy_domain_audit IS '租户领域审计表';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.Code IS '权益编码';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.Name IS '权益名称';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.Description IS '描述';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.EntitlementType IS '权益类型';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.IsActive IS '是否启用';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_entitlement_catalog.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_tenancy_entitlement_catalog IS '租户权益目录表';
COMMENT ON COLUMN fn_tenancy_invoice_entitlement.Id IS '快照逻辑 UUID v7';
COMMENT ON COLUMN fn_tenancy_invoice_entitlement.InvoiceId IS '原始订阅报价';
COMMENT ON COLUMN fn_tenancy_invoice_entitlement.EntitlementId IS '冻结权益目录标识';
COMMENT ON COLUMN fn_tenancy_invoice_entitlement.EntitlementCode IS '冻结稳定功能码';
COMMENT ON COLUMN fn_tenancy_invoice_entitlement.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON TABLE fn_tenancy_invoice_entitlement IS '报价时冻结的功能权益快照';
COMMENT ON COLUMN fn_tenancy_lifecycle_guard.Id IS '固定的基础设施 UUID v7 标识';
COMMENT ON COLUMN fn_tenancy_lifecycle_guard.Version IS '领取事务锁时递增的修订';
COMMENT ON TABLE fn_tenancy_lifecycle_guard IS '租户停止操作的全局事务串行门闩';
COMMENT ON COLUMN fn_tenancy_offer_entitlement.Id IS '映射逻辑 UUID v7';
COMMENT ON COLUMN fn_tenancy_offer_entitlement.OfferId IS '报价所属套餐';
COMMENT ON COLUMN fn_tenancy_offer_entitlement.EntitlementId IS '受控权益目录标识';
COMMENT ON COLUMN fn_tenancy_offer_entitlement.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON TABLE fn_tenancy_offer_entitlement IS '报价允许授予的功能目录映射';
COMMENT ON COLUMN fn_tenancy_package_offer.Id IS '复用套餐逻辑主键';
COMMENT ON COLUMN fn_tenancy_package_offer.PaymentTenantId IS '拥有收款商户的租户';
COMMENT ON COLUMN fn_tenancy_package_offer.MerchantConfigId IS '冻结收款商户配置';
COMMENT ON COLUMN fn_tenancy_package_offer.AmountMinor IS '最小货币单位金额';
COMMENT ON COLUMN fn_tenancy_package_offer.Currency IS '规范大写币种';
COMMENT ON COLUMN fn_tenancy_package_offer.SeatLimit IS '席位限额';
COMMENT ON COLUMN fn_tenancy_package_offer.StorageLimit IS '存储字节限额';
COMMENT ON COLUMN fn_tenancy_package_offer.DurationDays IS '价格对应的有效天数';
COMMENT ON COLUMN fn_tenancy_package_offer.IsActive IS '是否允许创建新报价';
COMMENT ON COLUMN fn_tenancy_package_offer.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON COLUMN fn_tenancy_package_offer.UpdatedAtUtc IS '最近更新时间 UTC';
COMMENT ON COLUMN fn_tenancy_package_offer.Version IS '报价乐观并发版本';
COMMENT ON TABLE fn_tenancy_package_offer IS '可发布的套餐收款报价与限额';
COMMENT ON COLUMN fn_tenancy_quota_metric.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_quota_metric.TenantId IS '租户标识';
COMMENT ON COLUMN fn_tenancy_quota_metric.MetricCode IS '度量编码';
COMMENT ON COLUMN fn_tenancy_quota_metric.PeriodKey IS '周期键';
COMMENT ON COLUMN fn_tenancy_quota_metric.LimitValue IS '上限';
COMMENT ON COLUMN fn_tenancy_quota_metric.UsedValue IS '已用量';
COMMENT ON COLUMN fn_tenancy_quota_metric.ReservedValue IS '预留量';
COMMENT ON COLUMN fn_tenancy_quota_metric.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_tenancy_quota_metric.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_quota_metric.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_tenancy_quota_metric.SourceSubscriptionId IS '提供本限额的来源订阅；空值为独立人工配置';
COMMENT ON TABLE fn_tenancy_quota_metric IS '租户配额度量表';
COMMENT ON COLUMN fn_tenancy_quota_reservation.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_quota_reservation.TenantId IS '租户标识';
COMMENT ON COLUMN fn_tenancy_quota_reservation.MetricCode IS '度量编码';
COMMENT ON COLUMN fn_tenancy_quota_reservation.OperationId IS '幂等操作标识';
COMMENT ON COLUMN fn_tenancy_quota_reservation.Amount IS '预留数量';
COMMENT ON COLUMN fn_tenancy_quota_reservation.Status IS '预留状态';
COMMENT ON COLUMN fn_tenancy_quota_reservation.ExpiresAtUtc IS '过期时间(UTC)';
COMMENT ON COLUMN fn_tenancy_quota_reservation.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_tenancy_quota_reservation.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_quota_reservation.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_tenancy_quota_reservation.MetricId IS '实际配额记录标识；NULL 表示历史归属待对账';
COMMENT ON TABLE fn_tenancy_quota_reservation IS '租户配额预留表';
COMMENT ON COLUMN fn_tenancy_settings.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_settings.EntitlementEnforcementPhase IS '权益强制执行阶段';
COMMENT ON COLUMN fn_tenancy_settings.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_settings.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_tenancy_settings IS '租户运行时设置表';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.Id IS '复用订阅逻辑主键';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.TenantId IS '权益受益租户';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.RequestId IS '调用方固定创建身份';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.RequestHash IS '冻结购买输入摘要';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.PackageId IS '冻结套餐标识';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.PackageVersion IS '冻结套餐元数据版本';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.OfferVersion IS '冻结报价版本';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.PaymentTenantId IS '拥有收款商户的租户';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.MerchantConfigId IS '冻结收款商户';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.PaymentOperationId IS '原始支付创建幂等身份';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.PaymentOrderId IS '已验证的实际支付订单';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.ProviderTransactionId IS '已验证的渠道交易标识';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.AmountMinor IS '冻结最小单位金额';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.Currency IS '冻结规范币种';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.SeatLimit IS '冻结席位限额';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.StorageLimit IS '冻结存储限额';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.EffectiveFromUtc IS '权益生效时间 UTC';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.EffectiveToUtc IS '权益到期时间 UTC';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.Phase IS '待付款已履约退款或核对阶段';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.LastRefundId IS '最近已接收的成功退款身份';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.RefundAmountMinor IS '最近已验证退款金额';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.CreatedAtUtc IS '创建时间 UTC';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.UpdatedAtUtc IS '最近更新时间 UTC';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.Version IS '接收状态乐观并发版本';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.Subject IS '冻结商品名称';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.RenewalOfSubscriptionId IS '本次独立账单的原续期订阅';
COMMENT ON COLUMN fn_tenancy_subscription_invoice.RenewalSourceVersion IS '创建时核验的原订阅版本';
COMMENT ON TABLE fn_tenancy_subscription_invoice IS '订阅不可变报价及资金事实接收状态';
COMMENT ON COLUMN fn_tenancy_tenant.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_tenant.Identifier IS '唯一标识符';
COMMENT ON COLUMN fn_tenancy_tenant.Name IS '名称';
COMMENT ON COLUMN fn_tenancy_tenant.Domain IS '域名';
COMMENT ON COLUMN fn_tenancy_tenant.IsActive IS '是否启用';
COMMENT ON COLUMN fn_tenancy_tenant.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant.DefaultLocale IS '默认语言区域';
COMMENT ON COLUMN fn_tenancy_tenant.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_tenancy_tenant.LifecycleStatus IS '生命周期状态';
COMMENT ON COLUMN fn_tenancy_tenant.OwnerUserId IS '所有者用户标识';
COMMENT ON COLUMN fn_tenancy_tenant.ProvisioningStatus IS '开通状态';
COMMENT ON COLUMN fn_tenancy_tenant.ProvisioningStep IS '开通步骤';
COMMENT ON COLUMN fn_tenancy_tenant.LogoClaimKey IS '标志绑定代际引用键，空值兼容历史绑定';
COMMENT ON TABLE fn_tenancy_tenant IS '租户租户表';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.TenantId IS '租户标识';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.EntitlementId IS '权益标识';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.EffectiveFromUtc IS '生效时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.EffectiveToUtc IS '失效时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.SourcePackageId IS '来源套餐标识';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_tenancy_tenant_entitlement_binding.SourceSubscriptionId IS '自动授权的来源订阅；空值为独立人工授权';
COMMENT ON TABLE fn_tenancy_tenant_entitlement_binding IS '租户权益绑定表';
COMMENT ON COLUMN fn_tenancy_tenant_package.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_tenant_package.Code IS '编码';
COMMENT ON COLUMN fn_tenancy_tenant_package.Name IS '名称';
COMMENT ON COLUMN fn_tenancy_tenant_package.Description IS '描述';
COMMENT ON COLUMN fn_tenancy_tenant_package.IsActive IS '是否启用';
COMMENT ON COLUMN fn_tenancy_tenant_package.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_package.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_package.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_tenancy_tenant_package IS '租户租户套餐表';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.Id IS '逻辑主键';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.TenantId IS '租户标识';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.PackageId IS '套餐标识';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.Status IS '订阅状态';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.TrialEndsAtUtc IS '试用结束(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.CurrentPeriodStartUtc IS '当前周期开始(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.CurrentPeriodEndUtc IS '当前周期结束(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.CancelledAtUtc IS '取消时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_tenancy_tenant_subscription.ActiveSubscriptionKey IS '当前周期与待付款周期的唯一槽';
COMMENT ON TABLE fn_tenancy_tenant_subscription IS '租户订阅表';
COMMENT ON COLUMN fn_uuid_contract_state.Id IS '逻辑主键';
COMMENT ON COLUMN fn_uuid_contract_state.SchemaMode IS 'Schema 模式';
COMMENT ON COLUMN fn_uuid_contract_state.DestructiveDdlApprovalId IS '破坏性 DDL 审批标识';
COMMENT ON COLUMN fn_uuid_contract_state.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_uuid_contract_state IS 'UUID 二进制契约迁移状态';
COMMENT ON COLUMN fn_webhooks_delivery.Id IS '逻辑主键';
COMMENT ON COLUMN fn_webhooks_delivery.SubscriptionId IS '订阅标识';
COMMENT ON COLUMN fn_webhooks_delivery.EventId IS '事件标识';
COMMENT ON COLUMN fn_webhooks_delivery.PayloadBody IS '载荷正文';
COMMENT ON COLUMN fn_webhooks_delivery.PayloadDigest IS '载荷摘要';
COMMENT ON COLUMN fn_webhooks_delivery.Status IS '投递状态';
COMMENT ON COLUMN fn_webhooks_delivery.AttemptCount IS '尝试次数';
COMMENT ON COLUMN fn_webhooks_delivery.NextAttemptAtUtc IS '下次重试(UTC)';
COMMENT ON COLUMN fn_webhooks_delivery.LastError IS '最近错误';
COMMENT ON COLUMN fn_webhooks_delivery.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_webhooks_delivery.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_webhooks_delivery.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_webhooks_delivery IS 'Webhook 投递表';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.Id IS '应用端UUID v7尝试标识';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.TenantId IS '可信订阅所属企业';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.SubscriptionId IS '原订阅标识';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.DeliveryId IS '原投递标识';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.ClaimVersion IS '成功领取时的投递修订，作为本次执行隔离标识';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.StartedAtUtc IS '领取提交的开始时间，不代表HTTP已发送';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.CompletedAtUtc IS '首次确认结果的UTC时间，未确认时为空';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.OutcomeKey IS 'started、delivered或failed的首次完成状态';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.HttpStatus IS '已知HTTP应答状态，非HTTP故障为空';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.ErrorCode IS '安全失败分类，不存原始异常或正文';
COMMENT ON COLUMN fn_webhooks_delivery_attempt.AppliedToDelivery IS '该完成是否推进原租约版本的投递状态';
COMMENT ON TABLE fn_webhooks_delivery_attempt IS 'Webhook逐次尝试的开始及首次完成事实，完成后不可变';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.Id IS '应用端 UUID v7 回执主键';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.TenantId IS '可信租户标识';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.OperationId IS '固定操作标识';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.ActorUserId IS '提交确认的操作者';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.ActorSessionId IS '提交确认时的会话';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.SubscriptionId IS '原订阅标识';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.DeliveryId IS '原投递标识';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.EventId IS '原事件标识';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.PreviousVersion IS '对账前投递修订';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.Version IS '确认后投递修订';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.AttemptCount IS '发送方原实际尝试次数';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.PayloadSha256 IS '原 HTTP 请求体 SHA-256';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.ReceiverReceiptSha256 IS '权威接收方证据原始字节 SHA-256';
COMMENT ON COLUMN fn_webhooks_delivery_recovery.ConfirmedAtUtc IS '确认提交时间 UTC';
COMMENT ON TABLE fn_webhooks_delivery_recovery IS '接收方已提交投递的恢复确认和同事务审计';
COMMENT ON COLUMN fn_webhooks_delivery_replay.Id IS '应用端UUID v7回执主键';
COMMENT ON COLUMN fn_webhooks_delivery_replay.TenantId IS '可信企业标识';
COMMENT ON COLUMN fn_webhooks_delivery_replay.OperationId IS '客户端固定操作标识，重试不得替换';
COMMENT ON COLUMN fn_webhooks_delivery_replay.ActorUserId IS '实际操作者账号标识';
COMMENT ON COLUMN fn_webhooks_delivery_replay.ActorSessionId IS '提交时的原交互会话标识';
COMMENT ON COLUMN fn_webhooks_delivery_replay.SubscriptionId IS '原订阅标识';
COMMENT ON COLUMN fn_webhooks_delivery_replay.DeliveryId IS '原投递标识，不新建投递';
COMMENT ON COLUMN fn_webhooks_delivery_replay.EventId IS '保持不变的原业务事件身份';
COMMENT ON COLUMN fn_webhooks_delivery_replay.PreviousVersion IS '排队前终态失败投递修订';
COMMENT ON COLUMN fn_webhooks_delivery_replay.Version IS '排队成功后的投递修订';
COMMENT ON COLUMN fn_webhooks_delivery_replay.AttemptCount IS '排队时原已完成次数，不重置';
COMMENT ON COLUMN fn_webhooks_delivery_replay.QueuedAtUtc IS '排队事务的UTC时间';
COMMENT ON TABLE fn_webhooks_delivery_replay IS '手动重放的不可变排队回执及同事务领域审计';
COMMENT ON COLUMN fn_webhooks_fanout_budget.TenantId IS '租户标识';
COMMENT ON COLUMN fn_webhooks_fanout_budget.EventType IS '事件类型';
COMMENT ON COLUMN fn_webhooks_fanout_budget.UsedCount IS '已保留订阅数量';
COMMENT ON TABLE fn_webhooks_fanout_budget IS 'Webhook 事件流扇出容量';
COMMENT ON COLUMN fn_webhooks_key_rotation.Id IS '应用端UUID v7主键及新公开密钥身份';
COMMENT ON COLUMN fn_webhooks_key_rotation.TenantId IS '可信企业标识';
COMMENT ON COLUMN fn_webhooks_key_rotation.OperationId IS '固定准备操作，未知结果不得替换';
COMMENT ON COLUMN fn_webhooks_key_rotation.ActorUserId IS '准备操作者';
COMMENT ON COLUMN fn_webhooks_key_rotation.ActorSessionId IS '准备提交时交互会话';
COMMENT ON COLUMN fn_webhooks_key_rotation.SubscriptionId IS '原订阅标识';
COMMENT ON COLUMN fn_webhooks_key_rotation.PreviousKeyId IS '准备时原活动密钥身份';
COMMENT ON COLUMN fn_webhooks_key_rotation.PreviousVersion IS '准备前订阅修订';
COMMENT ON COLUMN fn_webhooks_key_rotation.PreparedVersion IS '准备提交后订阅修订';
COMMENT ON COLUMN fn_webhooks_key_rotation.StateKey IS 'prepared或activated或cancelled';
COMMENT ON COLUMN fn_webhooks_key_rotation.ProtectedSecret IS '准备期间的加密秘密；激活或取消后清除';
COMMENT ON COLUMN fn_webhooks_key_rotation.ProtectedFingerprint IS '隔离用途加密的原输入摘要，仅用于幂等核对';
COMMENT ON COLUMN fn_webhooks_key_rotation.PreparedAtUtc IS '准备提交UTC时间';
COMMENT ON COLUMN fn_webhooks_key_rotation.CompletedAtUtc IS '激活或取消提交UTC时间';
COMMENT ON COLUMN fn_webhooks_key_rotation.CompletedVersion IS '完成提交后的订阅修订';
COMMENT ON COLUMN fn_webhooks_key_rotation.CompletedByUserId IS '实际完成操作者';
COMMENT ON COLUMN fn_webhooks_key_rotation.CompletedBySessionId IS '完成提交时交互会话';
COMMENT ON TABLE fn_webhooks_key_rotation IS '签名密钥准备及明确激活取消的同事务审计；完成后清除准备秘密';
COMMENT ON COLUMN fn_webhooks_subscription.Id IS '逻辑主键';
COMMENT ON COLUMN fn_webhooks_subscription.TenantId IS '租户标识';
COMMENT ON COLUMN fn_webhooks_subscription.EventType IS '事件类型';
COMMENT ON COLUMN fn_webhooks_subscription.TargetUrl IS '回调 URL';
COMMENT ON COLUMN fn_webhooks_subscription.SigningSecretHash IS '受保护签名密钥';
COMMENT ON COLUMN fn_webhooks_subscription.IsActive IS '是否启用';
COMMENT ON COLUMN fn_webhooks_subscription.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_webhooks_subscription.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_webhooks_subscription.Version IS '乐观并发版本号';
COMMENT ON COLUMN fn_webhooks_subscription.SigningKeyId IS '当前签名密钥的公开标识；秘密仍受保护保存';
COMMENT ON COLUMN fn_webhooks_subscription.PreparedRotationId IS '当前唯一待处理轮换身份；完成后清空';
COMMENT ON TABLE fn_webhooks_subscription IS 'Webhook 订阅表';
COMMENT ON COLUMN fn_workflow_action_evidence.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_action_evidence.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_action_evidence.StepId IS '活动步骤标识';
COMMENT ON COLUMN fn_workflow_action_evidence.TodoId IS '实际办理待办标识';
COMMENT ON COLUMN fn_workflow_action_evidence.TenantScopeKey IS '可信租户作用域键';
COMMENT ON COLUMN fn_workflow_action_evidence.ActorUserId IS '实际执行人标识';
COMMENT ON COLUMN fn_workflow_action_evidence.OriginalAssigneeUserId IS '原办理人标识快照';
COMMENT ON COLUMN fn_workflow_action_evidence.ActionKey IS '稳定办理动作键';
COMMENT ON COLUMN fn_workflow_action_evidence.IdempotencyKey IS '动作幂等键';
COMMENT ON COLUMN fn_workflow_action_evidence.FormVersionId IS '固定表单版本标识';
COMMENT ON COLUMN fn_workflow_action_evidence.FormRevision IS '签署提交表单修订号';
COMMENT ON COLUMN fn_workflow_action_evidence.SubmissionHash IS '签署提交内容摘要';
COMMENT ON COLUMN fn_workflow_action_evidence.FileId IS '签名文件标识';
COMMENT ON COLUMN fn_workflow_action_evidence.FileHash IS '实际签名文件内容摘要';
COMMENT ON COLUMN fn_workflow_action_evidence.CreatedAtUtc IS '证据创建时间UTC';
COMMENT ON TABLE fn_workflow_action_evidence IS '工作流动作签名证据';
COMMENT ON COLUMN fn_workflow_action_record.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_action_record.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_action_record.StepId IS '流程步骤标识';
COMMENT ON COLUMN fn_workflow_action_record.TodoId IS '待办标识';
COMMENT ON COLUMN fn_workflow_action_record.ActionKey IS '操作键';
COMMENT ON COLUMN fn_workflow_action_record.ActorUserId IS '操作者用户标识';
COMMENT ON COLUMN fn_workflow_action_record.InstanceRevision IS '流程实例修订号';
COMMENT ON COLUMN fn_workflow_action_record.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_workflow_action_record.CommentSummary IS '动作意见摘要';
COMMENT ON COLUMN fn_workflow_action_record.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_action_record.ResultStatusKey IS '动作确定性结果状态键';
COMMENT ON COLUMN fn_workflow_action_record.ResultTodoId IS '动作确定性结果待办标识';
COMMENT ON TABLE fn_workflow_action_record IS '工作流动作记录表';
COMMENT ON COLUMN fn_workflow_activation_binding.Id IS '绑定UUID v7身份';
COMMENT ON COLUMN fn_workflow_activation_binding.InstanceId IS '实际根实例身份';
COMMENT ON COLUMN fn_workflow_activation_binding.TenantScopeKey IS '根实例可信作用域';
COMMENT ON COLUMN fn_workflow_activation_binding.ExecutionEpochId IS '消费此绑定的真实执行代次';
COMMENT ON COLUMN fn_workflow_activation_binding.NodeKey IS '固定定义节点引用';
COMMENT ON COLUMN fn_workflow_activation_binding.StepId IS '唯一有效的实际活动步骤';
COMMENT ON COLUMN fn_workflow_activation_binding.SourceEpochId IS '实际步骤原始执行代次；继承不得改写';
COMMENT ON COLUMN fn_workflow_activation_binding.CreatedAtUtc IS '绑定创建UTC时间';
COMMENT ON TABLE fn_workflow_activation_binding IS '工作流有效活动绑定；区域继承保留实际来源步骤身份';
COMMENT ON COLUMN fn_workflow_activity_result.Id IS '复用自动字段活动步骤的UUID v7标识';
COMMENT ON COLUMN fn_workflow_activity_result.InstanceId IS '所属Workflow实例标识';
COMMENT ON COLUMN fn_workflow_activity_result.TenantScopeKey IS '活动绑定的可信租户作用域';
COMMENT ON COLUMN fn_workflow_activity_result.InputFormRevision IS '固定输入主表单或分支修订号';
COMMENT ON COLUMN fn_workflow_activity_result.OutputFormRevision IS '接纳输出后的表单或分支修订号';
COMMENT ON COLUMN fn_workflow_activity_result.InputHash IS '固定输入的SHA256摘要';
COMMENT ON COLUMN fn_workflow_activity_result.OutputHash IS '接纳输出的SHA256摘要';
COMMENT ON COLUMN fn_workflow_activity_result.InputJson IS '本次活动不可变输入快照';
COMMENT ON COLUMN fn_workflow_activity_result.OutputJson IS '本次活动接纳的完整输出快照';
COMMENT ON COLUMN fn_workflow_activity_result.PatchJson IS '本次活动显式授权的字段补丁';
COMMENT ON COLUMN fn_workflow_activity_result.OutcomeKey IS 'applied已执行或skipped条件未命中';
COMMENT ON COLUMN fn_workflow_activity_result.CreatedAtUtc IS '本次活动结果接纳时间';
COMMENT ON TABLE fn_workflow_activity_result IS '工作流自动字段活动的不可变输入、输出与补丁事实';
COMMENT ON COLUMN fn_workflow_activity_work.Id IS '耐久工作标识';
COMMENT ON COLUMN fn_workflow_activity_work.InstanceId IS '实例标识';
COMMENT ON COLUMN fn_workflow_activity_work.TenantScopeKey IS '可信租户作用域';
COMMENT ON COLUMN fn_workflow_activity_work.NodeKey IS '续办节点键';
COMMENT ON COLUMN fn_workflow_activity_work.InputJson IS '固定执行输入';
COMMENT ON COLUMN fn_workflow_activity_work.InputHash IS '输入摘要';
COMMENT ON COLUMN fn_workflow_activity_work.InputFormRevision IS '输入表单修订号';
COMMENT ON COLUMN fn_workflow_activity_work.ExecutionSequence IS '排队时执行序号';
COMMENT ON COLUMN fn_workflow_activity_work.ParallelJoinId IS '所属分叉激活标识';
COMMENT ON COLUMN fn_workflow_activity_work.ParallelBranchKey IS '所属分支键';
COMMENT ON COLUMN fn_workflow_activity_work.DueAtUtc IS '最早续办时间';
COMMENT ON COLUMN fn_workflow_activity_work.StatusKey IS '工作状态';
COMMENT ON COLUMN fn_workflow_activity_work.LeaseGeneration IS '租约代次';
COMMENT ON COLUMN fn_workflow_activity_work.AttemptCount IS '领取次数';
COMMENT ON COLUMN fn_workflow_activity_work.LeaseOwnerKey IS '租约持有者';
COMMENT ON COLUMN fn_workflow_activity_work.LeaseExpiresAtUtc IS '租约截止时间';
COMMENT ON COLUMN fn_workflow_activity_work.CompletedAtUtc IS '工作结束时间';
COMMENT ON COLUMN fn_workflow_activity_work.ResultStatusKey IS '提交结果状态';
COMMENT ON COLUMN fn_workflow_activity_work.ResultTodoId IS '结果首待办标识';
COMMENT ON COLUMN fn_workflow_activity_work.ResumeBarrierId IS '服务器原屏障续办证明；普通工作项为空，不能由客户端提供';
COMMENT ON COLUMN fn_workflow_activity_work.ExecutionEpochId IS '真实执行代次；续办沿来源传递，重入不能复用旧同名活动';
COMMENT ON COLUMN fn_workflow_activity_work.CauseKindKey IS '显式推进因果类型；旧工作未知时为空，不按来源状态推断';
COMMENT ON COLUMN fn_workflow_activity_work.SourceStepId IS '续办输入的真实来源步骤；旧记录缺少证明时为空';
COMMENT ON COLUMN fn_workflow_activity_work.RouteDecisionId IS '实际路由应用收据；普通工作为空';
COMMENT ON COLUMN fn_workflow_activity_work.ReturnRoundId IS '原退回轮次入出收据；普通工作为空';
COMMENT ON TABLE fn_workflow_activity_work IS '工作流耐久续办活动';
COMMENT ON COLUMN fn_workflow_approval_group.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_approval_group.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_approval_group.StepId IS '所属分组审批步骤标识';
COMMENT ON COLUMN fn_workflow_approval_group.GroupKey IS '发布版本固定组键';
COMMENT ON COLUMN fn_workflow_approval_group.GroupName IS '发布版本固定组名';
COMMENT ON COLUMN fn_workflow_approval_group.SequenceNo IS '发布版本固定组顺序';
COMMENT ON COLUMN fn_workflow_approval_group.ModeKey IS '固定组内审批模式';
COMMENT ON COLUMN fn_workflow_approval_group.RequiredApprovalCount IS '固定组内同意门槛';
COMMENT ON COLUMN fn_workflow_approval_group.SlotCount IS '本次实际组内人数';
COMMENT ON COLUMN fn_workflow_approval_group.StatusKey IS '组内收敛状态';
COMMENT ON COLUMN fn_workflow_approval_group.Revision IS '组状态乐观锁修订';
COMMENT ON COLUMN fn_workflow_approval_group.CreatedAtUtc IS '组激活时间UTC';
COMMENT ON COLUMN fn_workflow_approval_group.CompletedAtUtc IS '组收敛时间UTC';
COMMENT ON TABLE fn_workflow_approval_group IS '工作流独立审批组事实';
COMMENT ON COLUMN fn_workflow_approval_slot.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_approval_slot.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_approval_slot.StepId IS '审批步骤标识';
COMMENT ON COLUMN fn_workflow_approval_slot.TodoId IS '一对一待办标识';
COMMENT ON COLUMN fn_workflow_approval_slot.AssigneeUserId IS '席位办理人标识';
COMMENT ON COLUMN fn_workflow_approval_slot.DecisionKey IS '审批决定机器键';
COMMENT ON COLUMN fn_workflow_approval_slot.Revision IS '席位修订号';
COMMENT ON COLUMN fn_workflow_approval_slot.CreatedAtUtc IS '席位创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_approval_slot.DecidedAtUtc IS '决定提交时间(UTC)';
COMMENT ON COLUMN fn_workflow_approval_slot.SequenceNo IS '本次激活固定的审批顺序；旧席位为空';
COMMENT ON COLUMN fn_workflow_approval_slot.GroupId IS '本次审批组标识；普通席位为空';
COMMENT ON TABLE fn_workflow_approval_slot IS '工作流多人审批席位表';
COMMENT ON COLUMN fn_workflow_async_barrier.Id IS '内部耐久等待步骤及屏障标识';
COMMENT ON COLUMN fn_workflow_async_barrier.InstanceId IS '所属原工作流实例';
COMMENT ON COLUMN fn_workflow_async_barrier.TenantScopeKey IS '可信Host或租户作用域';
COMMENT ON COLUMN fn_workflow_async_barrier.NodeKey IS '依赖结果的原消费者节点键';
COMMENT ON COLUMN fn_workflow_async_barrier.DependencyCallIdsJson IS '本次等待绑定的原异步激活标识集合';
COMMENT ON COLUMN fn_workflow_async_barrier.DependencyHash IS '固定依赖集合的SHA256摘要';
COMMENT ON COLUMN fn_workflow_async_barrier.InputJson IS '到达屏障时的原表单或分支快照';
COMMENT ON COLUMN fn_workflow_async_barrier.InputHash IS '原屏障输入的SHA256摘要';
COMMENT ON COLUMN fn_workflow_async_barrier.InputFormRevision IS '到达屏障时原主表单或分支修订';
COMMENT ON COLUMN fn_workflow_async_barrier.ParallelJoinId IS '原并行或包容分叉执行身份';
COMMENT ON COLUMN fn_workflow_async_barrier.ParallelBranchKey IS '原分叉中的稳定分支键';
COMMENT ON COLUMN fn_workflow_async_barrier.StatusKey IS '屏障的耐久闭合状态';
COMMENT ON COLUMN fn_workflow_async_barrier.LeaseGeneration IS '阻止旧Worker释放屏障的租约世代';
COMMENT ON COLUMN fn_workflow_async_barrier.LeaseOwnerKey IS '当前接纳Worker的唯一领取身份';
COMMENT ON COLUMN fn_workflow_async_barrier.LeaseExpiresAtUtc IS '当前接纳租约的UTC截止';
COMMENT ON COLUMN fn_workflow_async_barrier.FailureCount IS '连续准备或提交失败次数，正常等待不计失败';
COMMENT ON COLUMN fn_workflow_async_barrier.Revision IS '屏障乐观修订';
COMMENT ON COLUMN fn_workflow_async_barrier.ResumeWorkId IS '已释放屏障唯一允许续办的原工作项';
COMMENT ON COLUMN fn_workflow_async_barrier.OutputJson IS '释放时实际当前表单或分支输入';
COMMENT ON COLUMN fn_workflow_async_barrier.OutputHash IS '唯一续办工作项输入摘要';
COMMENT ON COLUMN fn_workflow_async_barrier.OutputFormRevision IS '唯一续办工作项绑定的实际表单或分支修订';
COMMENT ON COLUMN fn_workflow_async_barrier.DueAtUtc IS '下次有界等待或安全接纳的UTC时间';
COMMENT ON COLUMN fn_workflow_async_barrier.CreatedAtUtc IS '原屏障建立时间UTC';
COMMENT ON COLUMN fn_workflow_async_barrier.CompletedAtUtc IS '释放、取消或不可恢复失败时间UTC';
COMMENT ON COLUMN fn_workflow_async_barrier.ErrorKey IS '稳定错误码，不保存异常或原始载荷';
COMMENT ON TABLE fn_workflow_async_barrier IS '工作流异步结果消费者的耐久等待、租约与唯一续办回执';
COMMENT ON COLUMN fn_workflow_branch_merge.ParallelJoinId IS '所属分叉激活标识';
COMMENT ON COLUMN fn_workflow_branch_merge.FormRevision IS '合并后的表单修订号';
COMMENT ON COLUMN fn_workflow_branch_merge.OutputJson IS '固定合并结果';
COMMENT ON COLUMN fn_workflow_branch_merge.MergedAtUtc IS '合并时间';
COMMENT ON TABLE fn_workflow_branch_merge IS '工作流分支原子合并回执';
COMMENT ON COLUMN fn_workflow_branch_state.ParallelJoinId IS '所属分叉激活标识';
COMMENT ON COLUMN fn_workflow_branch_state.BranchKey IS '稳定分支键';
COMMENT ON COLUMN fn_workflow_branch_state.InputJson IS '共同冻结输入';
COMMENT ON COLUMN fn_workflow_branch_state.InputFormRevision IS '共同输入表单修订号';
COMMENT ON COLUMN fn_workflow_branch_state.OutputJson IS '分支局部输出补丁';
COMMENT ON COLUMN fn_workflow_branch_state.Revision IS '分支输出修订号';
COMMENT ON TABLE fn_workflow_branch_state IS '工作流分支输入与独立输出';
COMMENT ON COLUMN fn_workflow_business_cmd.Id IS '复用真实业务步骤的应用端UUID v7标识';
COMMENT ON COLUMN fn_workflow_business_cmd.InstanceId IS '本模块根实例标识';
COMMENT ON COLUMN fn_workflow_business_cmd.TenantScopeKey IS '可信实例租户作用域';
COMMENT ON COLUMN fn_workflow_business_cmd.NodeKey IS '发布资产中的业务节点键';
COMMENT ON COLUMN fn_workflow_business_cmd.ContinuationNodeKey IS '发布资产中的唯一结束节点';
COMMENT ON COLUMN fn_workflow_business_cmd.ActionKey IS '实际所有者静态注册的动作键';
COMMENT ON COLUMN fn_workflow_business_cmd.ActionVersion IS '固定动作版本';
COMMENT ON COLUMN fn_workflow_business_cmd.ActionHash IS '静态动作元数据SHA256摘要';
COMMENT ON COLUMN fn_workflow_business_cmd.BindingJson IS '固定根业务绑定；不含业务快照';
COMMENT ON COLUMN fn_workflow_business_cmd.InputHash IS '绑定的规范化协议摘要';
COMMENT ON COLUMN fn_workflow_business_cmd.StatusKey IS '请求、效果等待、已应用、取消、补偿或故障状态';
COMMENT ON COLUMN fn_workflow_business_cmd.CompensationRequested IS '根取消后固化的补偿意图';
COMMENT ON COLUMN fn_workflow_business_cmd.Generation IS '可靠执行与补偿投递代次';
COMMENT ON COLUMN fn_workflow_business_cmd.OwnerInputHash IS '所有者授权业务输入摘要';
COMMENT ON COLUMN fn_workflow_business_cmd.AppliedVersion IS '实际应用后的所有者版本';
COMMENT ON COLUMN fn_workflow_business_cmd.CompensatedVersion IS '实际补偿后的所有者版本';
COMMENT ON COLUMN fn_workflow_business_cmd.ErrorCode IS '受控机器错误码；不记录业务快照';
COMMENT ON COLUMN fn_workflow_business_cmd.ResultJson IS '实际所有者最小结果回执';
COMMENT ON COLUMN fn_workflow_business_cmd.Revision IS '本地乐观并发修订';
COMMENT ON COLUMN fn_workflow_business_cmd.CreatedAtUtc IS '创建UTC微秒时间';
COMMENT ON COLUMN fn_workflow_business_cmd.UpdatedAtUtc IS '更新UTC微秒时间';
COMMENT ON TABLE fn_workflow_business_cmd IS '工作流真实业务命令等待与精确补偿意图';
COMMENT ON COLUMN fn_workflow_calendar.Id IS '工作日历UUID v7标识';
COMMENT ON COLUMN fn_workflow_calendar.TenantId IS '可信租户标识，Host为空';
COMMENT ON COLUMN fn_workflow_calendar.ScopeKey IS '可信Host或Tenant作用域';
COMMENT ON COLUMN fn_workflow_calendar.TenantScopeKey IS '可信租户复合作用域键';
COMMENT ON COLUMN fn_workflow_calendar.CalendarKey IS '作用域内稳定日历键';
COMMENT ON COLUMN fn_workflow_calendar.DisplayName IS '日历显示名称';
COMMENT ON COLUMN fn_workflow_calendar.DraftJson IS '待发布工作日历闭合草稿';
COMMENT ON COLUMN fn_workflow_calendar.Revision IS '草稿及发布的乐观锁修订';
COMMENT ON COLUMN fn_workflow_calendar.LatestVersionNumber IS '最近发布版本号，未发布为空';
COMMENT ON COLUMN fn_workflow_calendar.CreatedById IS '实际创建者标识';
COMMENT ON COLUMN fn_workflow_calendar.UpdatedById IS '实际最近修改者标识';
COMMENT ON COLUMN fn_workflow_calendar.CreatedAtUtc IS '创建UTC微秒时间';
COMMENT ON COLUMN fn_workflow_calendar.UpdatedAtUtc IS '最近变更UTC微秒时间';
COMMENT ON TABLE fn_workflow_calendar IS 'Workflow作用域内工作日历草稿与发布头';
COMMENT ON COLUMN fn_workflow_calendar_version.Id IS '工作日历不可变版本UUID v7标识';
COMMENT ON COLUMN fn_workflow_calendar_version.CalendarId IS '所属Workflow日历标识';
COMMENT ON COLUMN fn_workflow_calendar_version.VersionNumber IS '所属日历内单调发布版本号';
COMMENT ON COLUMN fn_workflow_calendar_version.CanonicalJson IS '固定工作窗口、例外日及序列化时区规则';
COMMENT ON COLUMN fn_workflow_calendar_version.ContentHash IS '固定发布快照SHA256摘要';
COMMENT ON COLUMN fn_workflow_calendar_version.TimeZoneKey IS '发布时固定的时区标识';
COMMENT ON COLUMN fn_workflow_calendar_version.PublishedById IS '实际发布者标识';
COMMENT ON COLUMN fn_workflow_calendar_version.PublishedAtUtc IS '发布UTC微秒时间';
COMMENT ON TABLE fn_workflow_calendar_version IS 'Workflow不可变工作日历版本，包含固定时区规则';
COMMENT ON COLUMN fn_workflow_cc.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_cc.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_cc.StepId IS '流程步骤标识';
COMMENT ON COLUMN fn_workflow_cc.RecipientUserId IS '接收人用户标识';
COMMENT ON COLUMN fn_workflow_cc.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_cc.ReadAtUtc IS '已读时间(UTC)';
COMMENT ON TABLE fn_workflow_cc IS '工作流抄送记录表';
COMMENT ON COLUMN fn_workflow_claim.Id IS '活动步骤及候选池标识';
COMMENT ON COLUMN fn_workflow_claim.InstanceId IS '所属流程实例标识';
COMMENT ON COLUMN fn_workflow_claim.StatusKey IS '候选池状态：可领取、已领取、已完成或已取消';
COMMENT ON COLUMN fn_workflow_claim.Revision IS '候选池并发修订号';
COMMENT ON COLUMN fn_workflow_claim.ClaimCycle IS '实际领取代次，释放不能重置预算';
COMMENT ON COLUMN fn_workflow_claim.AllowRelease IS '发布策略是否允许本人释放';
COMMENT ON COLUMN fn_workflow_claim.CurrentTodoId IS '当前实际领取待办标识';
COMMENT ON COLUMN fn_workflow_claim.CurrentAssigneeUserId IS '当前真实持有人标识';
COMMENT ON COLUMN fn_workflow_claim.DueAtUtc IS '到达时确定且释放不重置的绝对截止时间';
COMMENT ON COLUMN fn_workflow_claim.NextReminderAtUtc IS '剩余提醒时间，未领取不发个人提醒';
COMMENT ON COLUMN fn_workflow_claim.EscalateAtUtc IS '绝对升级时间';
COMMENT ON COLUMN fn_workflow_claim.MaxReminderCount IS '最大提醒次数';
COMMENT ON COLUMN fn_workflow_claim.ReminderIntervalMinutes IS '提醒间隔分钟数';
COMMENT ON COLUMN fn_workflow_claim.ReminderCount IS '已经发送的提醒次数';
COMMENT ON COLUMN fn_workflow_claim.EscalationRecipientUserId IS '升级接收人标识';
COMMENT ON COLUMN fn_workflow_claim.EscalatedAtUtc IS '实际升级时间';
COMMENT ON COLUMN fn_workflow_claim.CreatedAtUtc IS '候选池到达时间';
COMMENT ON COLUMN fn_workflow_claim.CompletedAtUtc IS '候选池终结时间';
COMMENT ON TABLE fn_workflow_claim IS '工作流候选领取池；到达时没有个人待办';
COMMENT ON COLUMN fn_workflow_claim_attempt.Id IS '实际领取事实标识';
COMMENT ON COLUMN fn_workflow_claim_attempt.InstanceId IS '所属流程实例标识';
COMMENT ON COLUMN fn_workflow_claim_attempt.PoolId IS '所属候选池标识';
COMMENT ON COLUMN fn_workflow_claim_attempt.TodoId IS '当前实际待办标识';
COMMENT ON COLUMN fn_workflow_claim_attempt.AssigneeUserId IS '当前真实持有人标识';
COMMENT ON COLUMN fn_workflow_claim_attempt.OriginalAssigneeUserId IS '本次领取的原始持有人标识';
COMMENT ON COLUMN fn_workflow_claim_attempt.ClaimedByUserId IS '实际执行领取或指派的用户标识';
COMMENT ON COLUMN fn_workflow_claim_attempt.AuthorizationKey IS '本次领取或指派的精确授权依据';
COMMENT ON COLUMN fn_workflow_claim_attempt.ClaimCycle IS '本次领取代次';
COMMENT ON COLUMN fn_workflow_claim_attempt.StatusKey IS '领取事实状态：活动、释放、完成或取消';
COMMENT ON COLUMN fn_workflow_claim_attempt.Revision IS '领取事实并发修订号';
COMMENT ON COLUMN fn_workflow_claim_attempt.CreatedAtUtc IS '真实领取时间';
COMMENT ON COLUMN fn_workflow_claim_attempt.CompletedAtUtc IS '本次领取关闭时间';
COMMENT ON TABLE fn_workflow_claim_attempt IS '工作流每次真实领取历史；交接重绑同一领取事实';
COMMENT ON COLUMN fn_workflow_claim_candidate.Id IS '固定候选事实标识';
COMMENT ON COLUMN fn_workflow_claim_candidate.InstanceId IS '所属流程实例标识';
COMMENT ON COLUMN fn_workflow_claim_candidate.PoolId IS '所属候选池标识';
COMMENT ON COLUMN fn_workflow_claim_candidate.UserId IS '实际解析且去重的候选人标识';
COMMENT ON COLUMN fn_workflow_claim_candidate.SequenceNo IS '到达时稳定顺序';
COMMENT ON TABLE fn_workflow_claim_candidate IS '工作流到达时固定的候选人，不授予后来领取时的权限';
COMMENT ON COLUMN fn_workflow_collaboration_admission.Id IS '调用UUID v7';
COMMENT ON COLUMN fn_workflow_collaboration_admission.SourceTenantScopeKey IS '可信源作用域';
COMMENT ON COLUMN fn_workflow_collaboration_admission.TargetTenantScopeKey IS '获准目标作用域';
COMMENT ON COLUMN fn_workflow_collaboration_admission.DeliveryId IS '源逻辑投递身份';
COMMENT ON COLUMN fn_workflow_collaboration_admission.GrantId IS '双边共享授权';
COMMENT ON COLUMN fn_workflow_collaboration_admission.BindingJson IS '固定调用绑定，不含源私有正文';
COMMENT ON COLUMN fn_workflow_collaboration_admission.BindingHash IS '固定绑定SHA256';
COMMENT ON COLUMN fn_workflow_collaboration_admission.ProjectionJson IS '仅含获准字段的最小投影';
COMMENT ON COLUMN fn_workflow_collaboration_admission.ProjectionHash IS '投影SHA256';
COMMENT ON COLUMN fn_workflow_collaboration_admission.StatusKey IS '创建与关闭准入状态';
COMMENT ON COLUMN fn_workflow_collaboration_admission.TargetInstanceId IS '目标提交的独立实例身份';
COMMENT ON COLUMN fn_workflow_collaboration_admission.Revision IS '共享准入CAS修订';
COMMENT ON COLUMN fn_workflow_collaboration_admission.CreatedAtUtc IS '源提交时间';
COMMENT ON COLUMN fn_workflow_collaboration_admission.UpdatedAtUtc IS '最近推进时间';
COMMENT ON TABLE fn_workflow_collaboration_admission IS '工作流双方共享调用准入事实，仅协调创建与关闭';
COMMENT ON COLUMN fn_workflow_collaboration_call.Id IS '真实协作Step及调用UUID v7';
COMMENT ON COLUMN fn_workflow_collaboration_call.InstanceId IS '本地源实例';
COMMENT ON COLUMN fn_workflow_collaboration_call.ExecutionEpochId IS '实际源执行代次';
COMMENT ON COLUMN fn_workflow_collaboration_call.TenantScopeKey IS '可信源作用域';
COMMENT ON COLUMN fn_workflow_collaboration_call.NodeKey IS '固定源节点键';
COMMENT ON COLUMN fn_workflow_collaboration_call.ContinuationNodeKey IS '固定唯一后继';
COMMENT ON COLUMN fn_workflow_collaboration_call.GrantId IS '已接受的双边授权';
COMMENT ON COLUMN fn_workflow_collaboration_call.DeliveryId IS '独立逻辑请求投递UUID v7';
COMMENT ON COLUMN fn_workflow_collaboration_call.BindingJson IS '真实源活动及固定授权版本证明';
COMMENT ON COLUMN fn_workflow_collaboration_call.BindingHash IS '绑定证明SHA256';
COMMENT ON COLUMN fn_workflow_collaboration_call.InputJson IS '不可变源输入';
COMMENT ON COLUMN fn_workflow_collaboration_call.InputHash IS '原输入SHA256';
COMMENT ON COLUMN fn_workflow_collaboration_call.InputFormRevision IS '原输入修订';
COMMENT ON COLUMN fn_workflow_collaboration_call.ProjectionJson IS '仅含获准映射的固定投影';
COMMENT ON COLUMN fn_workflow_collaboration_call.ProjectionHash IS '固定投影SHA256';
COMMENT ON COLUMN fn_workflow_collaboration_call.ReservedActivities IS '从源全局预算预留的目标切片';
COMMENT ON COLUMN fn_workflow_collaboration_call.StatusKey IS '请求生命周期';
COMMENT ON COLUMN fn_workflow_collaboration_call.Revision IS '本地CAS修订';
COMMENT ON COLUMN fn_workflow_collaboration_call.CreatedAtUtc IS '源事务提交意图时间';
COMMENT ON COLUMN fn_workflow_collaboration_call.UpdatedAtUtc IS '本地状态推进时间';
COMMENT ON TABLE fn_workflow_collaboration_call IS '工作流源协作调用及固定输入证明';
COMMENT ON COLUMN fn_workflow_collaboration_control.Id IS '协议回执UUID v7';
COMMENT ON COLUMN fn_workflow_collaboration_control.CallId IS '唯一共享调用准入';
COMMENT ON COLUMN fn_workflow_collaboration_control.SourceTenantScopeKey IS '可信原源作用域';
COMMENT ON COLUMN fn_workflow_collaboration_control.TargetTenantScopeKey IS '可信目标发布作用域';
COMMENT ON COLUMN fn_workflow_collaboration_control.KindKey IS '创建、完成或关闭确认种类';
COMMENT ON COLUMN fn_workflow_collaboration_control.BodyJson IS '固定绑定及最小结果正文';
COMMENT ON COLUMN fn_workflow_collaboration_control.BodyHash IS '不可变正文SHA256';
COMMENT ON COLUMN fn_workflow_collaboration_control.EnvelopeMessageId IS '首次认证物理信封身份';
COMMENT ON COLUMN fn_workflow_collaboration_control.StatusKey IS '发布、收件或已接纳状态';
COMMENT ON COLUMN fn_workflow_collaboration_control.Revision IS '协议状态CAS修订';
COMMENT ON COLUMN fn_workflow_collaboration_control.CreatedAtUtc IS '唯一发布UTC时间';
COMMENT ON COLUMN fn_workflow_collaboration_control.ReceivedAtUtc IS '首次收件UTC时间';
COMMENT ON TABLE fn_workflow_collaboration_control IS '工作流创建结果取消的最小耐久协议事实';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.Id IS '逻辑请求投递身份';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.CallId IS '原本地源调用';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.TenantScopeKey IS '由可信消息信封确定的作用域';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.EnvelopeMessageId IS '首次接收的物理消息身份';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.BindingHash IS '已核对的持久绑定摘要';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.StatusKey IS '收件与Relay生命周期';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.Revision IS '本地收件CAS修订';
COMMENT ON COLUMN fn_workflow_collaboration_delivery.ReceivedAtUtc IS '首次收件时间';
COMMENT ON TABLE fn_workflow_collaboration_delivery IS '工作流源信封本地收件事实；目标Relay另建作用域';
COMMENT ON COLUMN fn_workflow_collaboration_grant.Id IS '双边协作授权UUID v7';
COMMENT ON COLUMN fn_workflow_collaboration_grant.SourceTenantId IS '源租户；Host为空';
COMMENT ON COLUMN fn_workflow_collaboration_grant.TargetTenantId IS '目标租户；Host为空';
COMMENT ON COLUMN fn_workflow_collaboration_grant.SourceTenantScopeKey IS '源方可信规范作用域';
COMMENT ON COLUMN fn_workflow_collaboration_grant.TargetTenantScopeKey IS '目标方可信规范作用域';
COMMENT ON COLUMN fn_workflow_collaboration_grant.SourceDefinitionId IS '源方同意的流程定义';
COMMENT ON COLUMN fn_workflow_collaboration_grant.SourceFormVersionId IS '源方同意的固定表单版本';
COMMENT ON COLUMN fn_workflow_collaboration_grant.TargetDefinitionVersionId IS '目标方接受时固定的已发布版本';
COMMENT ON COLUMN fn_workflow_collaboration_grant.SourceActorId IS '源方提出同意的真实操作人';
COMMENT ON COLUMN fn_workflow_collaboration_grant.TargetActorId IS '目标方接受同意的真实操作人';
COMMENT ON COLUMN fn_workflow_collaboration_grant.OfferJson IS '源方固定字段及执行额度政策';
COMMENT ON COLUMN fn_workflow_collaboration_grant.AcceptanceJson IS '目标方固定映射人员及版本政策';
COMMENT ON COLUMN fn_workflow_collaboration_grant.PolicyHash IS '绑定双方身份及完整政策的SHA256摘要';
COMMENT ON COLUMN fn_workflow_collaboration_grant.TargetSummaryJson IS '仅含获准投影的目标版本安全摘要';
COMMENT ON COLUMN fn_workflow_collaboration_grant.TargetSummaryHash IS '目标版本安全摘要的SHA256';
COMMENT ON COLUMN fn_workflow_collaboration_grant.ProposalKey IS '源操作人的提出幂等键';
COMMENT ON COLUMN fn_workflow_collaboration_grant.ProposalHash IS '源提出请求的规范摘要';
COMMENT ON COLUMN fn_workflow_collaboration_grant.Revision IS '不可变同意及撤销的CAS修订';
COMMENT ON COLUMN fn_workflow_collaboration_grant.StatusKey IS 'proposed或active或revoked';
COMMENT ON COLUMN fn_workflow_collaboration_grant.ExpiresAtUtc IS '授权绝对期限；微秒UTC';
COMMENT ON COLUMN fn_workflow_collaboration_grant.CreatedAtUtc IS '源提出时间';
COMMENT ON COLUMN fn_workflow_collaboration_grant.AcceptedAtUtc IS '目标接受时间';
COMMENT ON COLUMN fn_workflow_collaboration_grant.RevokedAtUtc IS '任一参与方撤销时间';
COMMENT ON COLUMN fn_workflow_collaboration_grant.RevokedById IS '实际撤销操作人';
COMMENT ON COLUMN fn_workflow_collaboration_grant.RevokedByScopeKey IS '实际撤销操作的可信参与方作用域';
COMMENT ON COLUMN fn_workflow_collaboration_grant.RevocationReason IS '撤销或拒绝的审计原因';
COMMENT ON TABLE fn_workflow_collaboration_grant IS '工作流双边共享授权控制面；业务执行各在自己租户事务内';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.Id IS '授权操作收据UUID v7';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.GrantId IS '所属双边授权';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.ActorTenantScopeKey IS '实际操作人的可信作用域';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.ActorUserId IS '实际操作人';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.OperationKey IS 'propose或accept或revoke';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.IdempotencyKey IS '本授权内操作人的请求幂等键';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.RequestHash IS '包含动作及修订的规范请求摘要';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.ResponseJson IS '首次成功响应原文；重放不读取后续状态';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.ResultRevision IS '首次成功响应修订';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.ResultStatusKey IS '首次成功响应状态';
COMMENT ON COLUMN fn_workflow_collaboration_grant_action.CreatedAtUtc IS '收据提交时间';
COMMENT ON TABLE fn_workflow_collaboration_grant_action IS '工作流授权同意撤销审计及稳定幂等响应';
COMMENT ON COLUMN fn_workflow_collaboration_origin.Id IS '本地实例UUID v7';
COMMENT ON COLUMN fn_workflow_collaboration_origin.CallId IS '共享调用准入身份';
COMMENT ON COLUMN fn_workflow_collaboration_origin.RootInstanceId IS '本地独立目标根';
COMMENT ON COLUMN fn_workflow_collaboration_origin.TenantScopeKey IS '可信目标作用域';
COMMENT ON COLUMN fn_workflow_collaboration_origin.Depth IS '实际全局调用深度';
COMMENT ON TABLE fn_workflow_collaboration_origin IS '工作流目标和后代的真实协作来源';
COMMENT ON COLUMN fn_workflow_connector_attempt.Id IS '本次HTTP尝试UUID v7标识';
COMMENT ON COLUMN fn_workflow_connector_attempt.CallId IS '本次尝试所属固定连接器激活';
COMMENT ON COLUMN fn_workflow_connector_attempt.TenantScopeKey IS '原激活可信租户作用域';
COMMENT ON COLUMN fn_workflow_connector_attempt.LeaseGeneration IS '发起HTTP时固定的租约世代';
COMMENT ON COLUMN fn_workflow_connector_attempt.LeaseOwnerKey IS '发起HTTP的固定Worker身份';
COMMENT ON COLUMN fn_workflow_connector_attempt.RequestHash IS '本次尝试固定请求摘要';
COMMENT ON COLUMN fn_workflow_connector_attempt.StatusKey IS 'inflight在途或received已收到结果';
COMMENT ON COLUMN fn_workflow_connector_attempt.OutcomeKey IS '确定成功、拒绝、失败、可重试或未知结果';
COMMENT ON COLUMN fn_workflow_connector_attempt.ResponseJson IS '有界原始响应，仅归本次尝试且不进入普通日志';
COMMENT ON COLUMN fn_workflow_connector_attempt.ResponseHash IS '有界响应的SHA256摘要';
COMMENT ON COLUMN fn_workflow_connector_attempt.HttpStatusCode IS '实际收到的HTTP状态码';
COMMENT ON COLUMN fn_workflow_connector_attempt.ErrorKey IS '无凭据和异常原文的稳定错误机器码';
COMMENT ON COLUMN fn_workflow_connector_attempt.StartedAtUtc IS '本次外部调用持久建立时间';
COMMENT ON COLUMN fn_workflow_connector_attempt.CompletedAtUtc IS '收到本次结果的时间，可能晚于租约或实例取消';
COMMENT ON TABLE fn_workflow_connector_attempt IS '工作流连接器每次外部调用的不可变请求与迟到响应事实';
COMMENT ON COLUMN fn_workflow_connector_call.Id IS '复用连接器步骤的UUID v7激活标识及稳定业务幂等键';
COMMENT ON COLUMN fn_workflow_connector_call.InstanceId IS '所属Workflow实例标识';
COMMENT ON COLUMN fn_workflow_connector_call.TenantScopeKey IS '激活时绑定的可信租户作用域';
COMMENT ON COLUMN fn_workflow_connector_call.NodeKey IS '不可变定义中的连接器节点键';
COMMENT ON COLUMN fn_workflow_connector_call.ContinuationNodeKey IS '结果接纳后才推进的固定后继节点键';
COMMENT ON COLUMN fn_workflow_connector_call.ConnectorKey IS '部署侧固定连接器键';
COMMENT ON COLUMN fn_workflow_connector_call.ConnectorVersion IS '激活绑定的连接器配置版本';
COMMENT ON COLUMN fn_workflow_connector_call.ConnectorHash IS '固定连接器完整配置的SHA256摘要';
COMMENT ON COLUMN fn_workflow_connector_call.ModeKey IS 'sync同步等待或async耐久分发';
COMMENT ON COLUMN fn_workflow_connector_call.InputJson IS '激活不可变表单输入快照';
COMMENT ON COLUMN fn_workflow_connector_call.InputHash IS '原表单输入的SHA256摘要';
COMMENT ON COLUMN fn_workflow_connector_call.InputFormRevision IS '固定输入所属主表单或分支修订号';
COMMENT ON COLUMN fn_workflow_connector_call.RequestJson IS '按发布映射形成的最小请求体，不含凭据';
COMMENT ON COLUMN fn_workflow_connector_call.RequestHash IS '固定业务请求体的SHA256摘要';
COMMENT ON COLUMN fn_workflow_connector_call.ParallelJoinId IS '激活所属分叉汇合身份';
COMMENT ON COLUMN fn_workflow_connector_call.ParallelBranchKey IS '激活所属稳定分支键';
COMMENT ON COLUMN fn_workflow_connector_call.StatusKey IS '分发、结果等待、接纳、拒绝、未知或取消状态';
COMMENT ON COLUMN fn_workflow_connector_call.CurrentAttemptId IS '当前HTTP尝试身份，读取时必须同时匹配本激活';
COMMENT ON COLUMN fn_workflow_connector_call.SelectedAttemptId IS '被接纳的固定响应尝试身份';
COMMENT ON COLUMN fn_workflow_connector_call.LeaseGeneration IS 'HTTP分发或结果接纳的租约世代';
COMMENT ON COLUMN fn_workflow_connector_call.LeaseOwnerKey IS '当前Worker租约所有者';
COMMENT ON COLUMN fn_workflow_connector_call.LeaseExpiresAtUtc IS '当前租约UTC截止时间';
COMMENT ON COLUMN fn_workflow_connector_call.AttemptCount IS '已持久建立的HTTP尝试次数';
COMMENT ON COLUMN fn_workflow_connector_call.ApplyAttemptCount IS '结果接纳准备的有界尝试次数';
COMMENT ON COLUMN fn_workflow_connector_call.LastErrorKey IS '激活当前稳定错误码，不含异常或凭据原文';
COMMENT ON COLUMN fn_workflow_connector_call.DueAtUtc IS '首次分发或退避后下一次可执行时间';
COMMENT ON COLUMN fn_workflow_connector_call.CancelRequestedAtUtc IS '取消请求时间，已在途副作用仍保留对账事实';
COMMENT ON COLUMN fn_workflow_connector_call.Revision IS '激活当前状态的并发裁决修订号';
COMMENT ON COLUMN fn_workflow_connector_call.CreatedAtUtc IS '连接器激活创建时间';
COMMENT ON COLUMN fn_workflow_connector_call.CompletedAtUtc IS '当前激活收敛时间';
COMMENT ON COLUMN fn_workflow_connector_call.AppliedFormRevision IS '结果接纳后的主表单或分支修订号';
COMMENT ON TABLE fn_workflow_connector_call IS '工作流受控连接器激活与当前分发接纳状态';
COMMENT ON COLUMN fn_workflow_connector_resolution.Id IS '对账操作UUID v7标识';
COMMENT ON COLUMN fn_workflow_connector_resolution.CallId IS '被对账的原连接器激活';
COMMENT ON COLUMN fn_workflow_connector_resolution.InstanceId IS '原激活所属实例';
COMMENT ON COLUMN fn_workflow_connector_resolution.TenantScopeKey IS '可信租户作用域';
COMMENT ON COLUMN fn_workflow_connector_resolution.ActorUserId IS '具有精确对账权限的真实操作人';
COMMENT ON COLUMN fn_workflow_connector_resolution.ActionKey IS '闭合对账动作键';
COMMENT ON COLUMN fn_workflow_connector_resolution.AttemptId IS '接纳的真实原尝试标识';
COMMENT ON COLUMN fn_workflow_connector_resolution.EvidenceReference IS '人工核对的凭据或工单引用';
COMMENT ON COLUMN fn_workflow_connector_resolution.Reason IS '操作人明确填写的对账理由';
COMMENT ON COLUMN fn_workflow_connector_resolution.IdempotencyKey IS '同活动同操作人的语义幂等键';
COMMENT ON COLUMN fn_workflow_connector_resolution.RequestHash IS '规范对账请求SHA256摘要';
COMMENT ON COLUMN fn_workflow_connector_resolution.ResponseJson IS '首次已提交对账响应快照';
COMMENT ON COLUMN fn_workflow_connector_resolution.CreatedAtUtc IS '首次对账提交时间';
COMMENT ON TABLE fn_workflow_connector_resolution IS '工作流连接器人工对账证据与不可变首次操作回执';
COMMENT ON COLUMN fn_workflow_countersign_chain.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_countersign_chain.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_countersign_chain.StepId IS '流程步骤标识';
COMMENT ON COLUMN fn_workflow_countersign_chain.OriginTodoId IS '发起加签的原待办标识';
COMMENT ON COLUMN fn_workflow_countersign_chain.DirectionKey IS '加签方向键';
COMMENT ON COLUMN fn_workflow_countersign_chain.StatusKey IS '加签链状态键';
COMMENT ON COLUMN fn_workflow_countersign_chain.CreatedByUserId IS '发起加签的用户标识';
COMMENT ON COLUMN fn_workflow_countersign_chain.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_countersign_chain.ActiveOriginKey IS '活动加签链占用键';
COMMENT ON TABLE fn_workflow_countersign_chain IS '工作流加签链表';
COMMENT ON COLUMN fn_workflow_countersign_item.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_countersign_item.ChainId IS '所属加签链标识';
COMMENT ON COLUMN fn_workflow_countersign_item.SequenceNo IS '加签顺序号';
COMMENT ON COLUMN fn_workflow_countersign_item.AssigneeUserId IS '加签办理人标识';
COMMENT ON COLUMN fn_workflow_countersign_item.TodoId IS '关联待办标识';
COMMENT ON COLUMN fn_workflow_countersign_item.StatusKey IS '加签项状态键';
COMMENT ON TABLE fn_workflow_countersign_item IS '工作流加签项表';
COMMENT ON COLUMN fn_workflow_definition.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_definition.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_workflow_definition.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_workflow_definition.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_workflow_definition.DefinitionKey IS '流程定义稳定键';
COMMENT ON COLUMN fn_workflow_definition.DraftId IS '当前草稿标识';
COMMENT ON COLUMN fn_workflow_definition.LatestPublishedVersionId IS '最新已发布版本标识';
COMMENT ON COLUMN fn_workflow_definition.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_workflow_definition.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_definition.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_workflow_definition.Version IS '乐观并发版本号';
COMMENT ON TABLE fn_workflow_definition IS '工作流定义表';
COMMENT ON COLUMN fn_workflow_definition_draft.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_definition_draft.DefinitionId IS '流程定义标识';
COMMENT ON COLUMN fn_workflow_definition_draft.DraftJson IS '流程定义草稿(JSON)';
COMMENT ON COLUMN fn_workflow_definition_draft.DraftRevision IS '草稿修订号';
COMMENT ON COLUMN fn_workflow_definition_draft.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_workflow_definition_draft.UpdatedById IS '更新人标识';
COMMENT ON COLUMN fn_workflow_definition_draft.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_workflow_definition_draft IS '工作流定义草稿表';
COMMENT ON COLUMN fn_workflow_definition_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_definition_version.DefinitionId IS '流程定义标识';
COMMENT ON COLUMN fn_workflow_definition_version.FormVersionId IS '固定绑定的表单版本标识';
COMMENT ON COLUMN fn_workflow_definition_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_workflow_definition_version.SchemaVersion IS '结构版本';
COMMENT ON COLUMN fn_workflow_definition_version.CanonicalJson IS '规范化流程定义(JSON)';
COMMENT ON COLUMN fn_workflow_definition_version.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_workflow_definition_version.PublishedById IS '发布人标识';
COMMENT ON COLUMN fn_workflow_definition_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON COLUMN fn_workflow_definition_version.PublicationTitleHash IS '发布标题原文摘要';
COMMENT ON TABLE fn_workflow_definition_version IS '工作流定义发布版本表';
COMMENT ON COLUMN fn_workflow_delay.Id IS '复用延时激活步骤的UUID v7标识';
COMMENT ON COLUMN fn_workflow_delay.InstanceId IS '所属Workflow实例标识';
COMMENT ON COLUMN fn_workflow_delay.TenantScopeKey IS '激活时的可信租户作用域';
COMMENT ON COLUMN fn_workflow_delay.NodeKey IS '发布版本中的延时节点键';
COMMENT ON COLUMN fn_workflow_delay.ContinuationNodeKey IS '等待结束后才解析的固定后继节点键';
COMMENT ON COLUMN fn_workflow_delay.InputJson IS '本次激活不可变表单输入快照';
COMMENT ON COLUMN fn_workflow_delay.InputHash IS '固定输入的SHA256摘要';
COMMENT ON COLUMN fn_workflow_delay.InputFormRevision IS '输入所属主表单或分支修订号';
COMMENT ON COLUMN fn_workflow_delay.ParallelJoinId IS '本次激活所属分叉汇合身份';
COMMENT ON COLUMN fn_workflow_delay.ParallelBranchKey IS '本次激活所属稳定分支键';
COMMENT ON COLUMN fn_workflow_delay.ModeKey IS 'relative墙钟时长或absolute绝对时间';
COMMENT ON COLUMN fn_workflow_delay.TimeZoneKey IS '配置原时区标识，绝对输入必须另带明确偏移';
COMMENT ON COLUMN fn_workflow_delay.DueAtUtc IS '已解析的UTC唤醒时间';
COMMENT ON COLUMN fn_workflow_delay.RemainingMilliseconds IS '暂停时冻结的非负相对等待毫秒数';
COMMENT ON COLUMN fn_workflow_delay.PausedAtUtc IS '相对等待最近暂停时间，绝对时间不平移';
COMMENT ON COLUMN fn_workflow_delay.StatusKey IS 'waiting等待、fired已唤醒或cancelled已取消';
COMMENT ON COLUMN fn_workflow_delay.Revision IS '唤醒与暂停恢复并发裁决修订号';
COMMENT ON COLUMN fn_workflow_delay.CreatedAtUtc IS '激活创建时间';
COMMENT ON COLUMN fn_workflow_delay.CompletedAtUtc IS '唤醒或取消完成时间';
COMMENT ON COLUMN fn_workflow_delay.CalendarVersionId IS '本次工作时长等待固定的日历版本';
COMMENT ON COLUMN fn_workflow_delay.CalendarHash IS '本次工作日历快照摘要';
COMMENT ON COLUMN fn_workflow_delay.CalendarJson IS '本次激活固定的日历及原时区规则快照';
COMMENT ON TABLE fn_workflow_delay IS '工作流耐久延时激活事实，唤醒与后继续办原子收敛';
COMMENT ON COLUMN fn_workflow_domain_audit.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_domain_audit.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_workflow_domain_audit.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_workflow_domain_audit.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_domain_audit.OperationKey IS '操作键';
COMMENT ON COLUMN fn_workflow_domain_audit.ActorUserId IS '操作者用户标识；NULL 表示系统操作';
COMMENT ON COLUMN fn_workflow_domain_audit.ResourceTypeKey IS '资源类型键';
COMMENT ON COLUMN fn_workflow_domain_audit.ResourceId IS '资源标识';
COMMENT ON COLUMN fn_workflow_domain_audit.OutcomeKey IS '操作结果键';
COMMENT ON COLUMN fn_workflow_domain_audit.DetailJson IS '审计详情(JSON)';
COMMENT ON COLUMN fn_workflow_domain_audit.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_domain_audit.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_workflow_domain_audit IS '工作流领域审计表';
COMMENT ON COLUMN fn_workflow_exec_budget.InstanceId IS '复用应用端UUID v7实例身份';
COMMENT ON COLUMN fn_workflow_exec_budget.Granted IS '由父项预留或普通根默认分配的总额';
COMMENT ON COLUMN fn_workflow_exec_budget.Reserved IS '已预留给所有子项的总额；取消不自动返还';
COMMENT ON COLUMN fn_workflow_exec_budget.Revision IS '预算乐观并发修订';
COMMENT ON TABLE fn_workflow_exec_budget IS '工作流根及子根的层级活动额度；子额度不重复分配';
COMMENT ON COLUMN fn_workflow_execution_epoch.Id IS '执行代次UUID v7；初始代次复用根UUID';
COMMENT ON COLUMN fn_workflow_execution_epoch.InstanceId IS '实际根实例身份';
COMMENT ON COLUMN fn_workflow_execution_epoch.TenantScopeKey IS '根实例可信作用域';
COMMENT ON COLUMN fn_workflow_execution_epoch.ParentEpochId IS '外层真实代次；初始代次为空';
COMMENT ON COLUMN fn_workflow_execution_epoch.CauseStepId IS '产生新代次的实际因果步骤';
COMMENT ON COLUMN fn_workflow_execution_epoch.RegionKey IS '编译固定的执行区域键；初始为root';
COMMENT ON COLUMN fn_workflow_execution_epoch.IterationNumber IS '区域内固化迭代序号；初始为零';
COMMENT ON COLUMN fn_workflow_execution_epoch.Depth IS '有界嵌套深度；初始为零';
COMMENT ON COLUMN fn_workflow_execution_epoch.StatusKey IS '活动或已关闭；暂停不关闭';
COMMENT ON COLUMN fn_workflow_execution_epoch.Revision IS '乐观并发修订';
COMMENT ON COLUMN fn_workflow_execution_epoch.CreatedAtUtc IS '代次创建UTC时间';
COMMENT ON COLUMN fn_workflow_execution_epoch.ClosedAtUtc IS '代次关闭UTC时间；存量缺时间时为迁移观察时间';
COMMENT ON TABLE fn_workflow_execution_epoch IS '工作流真实执行代次与区域因果身份；租约不能替代代次';
COMMENT ON COLUMN fn_workflow_execution_log.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_execution_log.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_execution_log.StepId IS '流程步骤标识';
COMMENT ON COLUMN fn_workflow_execution_log.TransitionKey IS '状态迁移键';
COMMENT ON COLUMN fn_workflow_execution_log.FromStatusKey IS '迁移前状态键';
COMMENT ON COLUMN fn_workflow_execution_log.ToStatusKey IS '迁移后状态键';
COMMENT ON COLUMN fn_workflow_execution_log.IdempotencyKey IS '幂等键';
COMMENT ON COLUMN fn_workflow_execution_log.Summary IS '执行摘要';
COMMENT ON COLUMN fn_workflow_execution_log.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_execution_log.CorrelationJson IS '事件产生时的关联快照；历史缺失为空，不含凭据或原始IP';
COMMENT ON TABLE fn_workflow_execution_log IS '工作流执行日志表';
COMMENT ON COLUMN fn_workflow_file_read_reference.Id IS '本地附件历史引用身份';
COMMENT ON COLUMN fn_workflow_file_read_reference.InstanceId IS '本作用域真实实例';
COMMENT ON COLUMN fn_workflow_file_read_reference.CallId IS '固定协作调用身份';
COMMENT ON COLUMN fn_workflow_file_read_reference.TenantScopeKey IS '本地可信作用域';
COMMENT ON COLUMN fn_workflow_file_read_reference.CapabilityId IS 'Files不透明能力，不是外租户FileId';
COMMENT ON COLUMN fn_workflow_file_read_reference.DirectionKey IS '原input或result方向';
COMMENT ON COLUMN fn_workflow_file_read_reference.CapabilityFieldKey IS '原始能力接收字段';
COMMENT ON COLUMN fn_workflow_file_read_reference.OriginalFileName IS '安全下载名快照';
COMMENT ON COLUMN fn_workflow_file_read_reference.ContentType IS '内容类型快照';
COMMENT ON COLUMN fn_workflow_file_read_reference.SizeBytes IS '实际字节数快照';
COMMENT ON COLUMN fn_workflow_file_read_reference.ContentHash IS '固定内容摘要';
COMMENT ON COLUMN fn_workflow_file_read_reference.ExpiresAtUtc IS '读取期限UTC';
COMMENT ON TABLE fn_workflow_file_read_reference IS '本作用域Workflow附件的不透明能力引用，无外租户原文件身份';
COMMENT ON COLUMN fn_workflow_fork_context.ParallelJoinId IS '分叉激活标识';
COMMENT ON COLUMN fn_workflow_fork_context.ParentParallelJoinId IS '父分叉激活标识';
COMMENT ON COLUMN fn_workflow_fork_context.ParentBranchKey IS '父分支稳定键';
COMMENT ON TABLE fn_workflow_fork_context IS '工作流分叉激活所属执行范围';
COMMENT ON COLUMN fn_workflow_form_definition.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_form_definition.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_workflow_form_definition.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_workflow_form_definition.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_workflow_form_definition.FormKey IS '表单稳定键';
COMMENT ON COLUMN fn_workflow_form_definition.DraftSchemaJson IS '表单草稿结构(JSON)';
COMMENT ON COLUMN fn_workflow_form_definition.DraftRevision IS '草稿修订号';
COMMENT ON COLUMN fn_workflow_form_definition.LatestPublishedVersionId IS '最新已发布版本标识';
COMMENT ON COLUMN fn_workflow_form_definition.CreatedById IS '创建人标识';
COMMENT ON COLUMN fn_workflow_form_definition.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_form_definition.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_workflow_form_definition IS '工作流表单定义表';
COMMENT ON COLUMN fn_workflow_form_design_asset.FormId IS '表单定义标识';
COMMENT ON COLUMN fn_workflow_form_design_asset.TenantScopeKey IS '可信作用域键';
COMMENT ON COLUMN fn_workflow_form_design_asset.SourceCommit IS '固定上游源码提交';
COMMENT ON COLUMN fn_workflow_form_design_asset.FormatVersion IS '原版 JSON 格式版本';
COMMENT ON COLUMN fn_workflow_form_design_asset.DesignerJson IS '完整原版设计 JSON';
COMMENT ON COLUMN fn_workflow_form_design_asset.ContentHash IS '完整设计内容 SHA256';
COMMENT ON TABLE fn_workflow_form_design_asset IS '工作流完整原版设计草稿资产';
COMMENT ON COLUMN fn_workflow_form_design_snapshot.FormVersionId IS '不可变表单版本标识';
COMMENT ON COLUMN fn_workflow_form_design_snapshot.SourceCommit IS '固定上游源码提交';
COMMENT ON COLUMN fn_workflow_form_design_snapshot.FormatVersion IS '设计 JSON 格式版本';
COMMENT ON COLUMN fn_workflow_form_design_snapshot.DesignerJson IS '完整不可变设计 JSON';
COMMENT ON COLUMN fn_workflow_form_design_snapshot.DesignHash IS '设计内容摘要';
COMMENT ON COLUMN fn_workflow_form_design_snapshot.RuntimeVersion IS '实际渲染产物 SHA256';
COMMENT ON COLUMN fn_workflow_form_design_snapshot.BindingJson IS '发布时固化的组件绑定及运行目标';
COMMENT ON TABLE fn_workflow_form_design_snapshot IS '工作流不可变原版设计发布快照';
COMMENT ON COLUMN fn_workflow_form_submission.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_form_submission.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_form_submission.FormVersionId IS '表单版本标识';
COMMENT ON COLUMN fn_workflow_form_submission.SubmissionJson IS '表单提交数据(JSON)';
COMMENT ON COLUMN fn_workflow_form_submission.DataClassificationSummary IS '数据分级摘要';
COMMENT ON COLUMN fn_workflow_form_submission.Revision IS '修订号';
COMMENT ON COLUMN fn_workflow_form_submission.UpdatedById IS '更新人标识';
COMMENT ON COLUMN fn_workflow_form_submission.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON TABLE fn_workflow_form_submission IS '工作流表单提交表';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.SubmissionId IS '表单提交标识';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.FieldKey IS '字段键';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.FileId IS '附件文件标识';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.TenantScopeKey IS '租户作用域键';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.ClaimReferenceId IS 'Files 引用预留的明确归属身份';
COMMENT ON COLUMN fn_workflow_form_submission_attachment.OwnerResourceId IS '租户文件所属资源身份，Host 文件为空';
COMMENT ON TABLE fn_workflow_form_submission_attachment IS '工作流表单提交附件投影表';
COMMENT ON COLUMN fn_workflow_form_version.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_form_version.FormDefinitionId IS '表单定义标识';
COMMENT ON COLUMN fn_workflow_form_version.VersionNumber IS '版本号';
COMMENT ON COLUMN fn_workflow_form_version.SchemaVersion IS '结构版本';
COMMENT ON COLUMN fn_workflow_form_version.AdapterVersion IS '表单适配器版本';
COMMENT ON COLUMN fn_workflow_form_version.ComponentCatalogVersion IS '组件目录版本';
COMMENT ON COLUMN fn_workflow_form_version.FormSchemaJson IS '表单结构(JSON)';
COMMENT ON COLUMN fn_workflow_form_version.WebRenderSchemaJson IS 'Web 渲染结构(JSON)';
COMMENT ON COLUMN fn_workflow_form_version.ContentHash IS '内容哈希';
COMMENT ON COLUMN fn_workflow_form_version.PublishedById IS '发布人标识';
COMMENT ON COLUMN fn_workflow_form_version.PublishedAtUtc IS '发布时间(UTC)';
COMMENT ON TABLE fn_workflow_form_version IS '工作流表单发布版本表';
COMMENT ON COLUMN fn_workflow_instance.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_instance.TenantId IS '租户标识；NULL 表示 Host 级';
COMMENT ON COLUMN fn_workflow_instance.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_workflow_instance.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_workflow_instance.DefinitionVersionId IS '流程定义版本标识';
COMMENT ON COLUMN fn_workflow_instance.FormVersionId IS '表单版本标识';
COMMENT ON COLUMN fn_workflow_instance.BusinessType IS '业务对象类型';
COMMENT ON COLUMN fn_workflow_instance.BusinessId IS '业务对象标识';
COMMENT ON COLUMN fn_workflow_instance.StatusKey IS '状态键';
COMMENT ON COLUMN fn_workflow_instance.Revision IS '修订号';
COMMENT ON COLUMN fn_workflow_instance.StartedById IS '发起人标识';
COMMENT ON COLUMN fn_workflow_instance.StartedAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_workflow_instance.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_workflow_instance.CancelledById IS '取消人标识';
COMMENT ON COLUMN fn_workflow_instance.CancelledAtUtc IS '取消时间(UTC)';
COMMENT ON COLUMN fn_workflow_instance.CancellationReason IS '取消原因';
COMMENT ON COLUMN fn_workflow_instance.LeaseOwnerKey IS '执行租约持有者键';
COMMENT ON COLUMN fn_workflow_instance.LeaseExpiresAtUtc IS '租约过期时间(UTC)';
COMMENT ON COLUMN fn_workflow_instance.ActiveBusinessKey IS '占用中的实例业务唯一键';
COMMENT ON TABLE fn_workflow_instance IS '工作流实例表';
COMMENT ON COLUMN fn_workflow_manual_reminder.Id IS '催办请求及实际动作标识';
COMMENT ON COLUMN fn_workflow_manual_reminder.InstanceId IS '可信流程实例标识';
COMMENT ON COLUMN fn_workflow_manual_reminder.StepId IS '实际活动步骤标识，交接不能重置催办预算';
COMMENT ON COLUMN fn_workflow_manual_reminder.RequestedByUserId IS '实际发起催办的流程发起人';
COMMENT ON COLUMN fn_workflow_manual_reminder.InstanceRevision IS '受理时的实例修订号，知会不推进流程';
COMMENT ON COLUMN fn_workflow_manual_reminder.StepRevision IS '受理时的实际步骤修订号';
COMMENT ON COLUMN fn_workflow_manual_reminder.ManualSequence IS '同一步骤从一开始的独立人工催办序号';
COMMENT ON COLUMN fn_workflow_manual_reminder.RecipientCount IS '本次真实活动待办收件人数';
COMMENT ON COLUMN fn_workflow_manual_reminder.IdempotencyKey IS '实例内固定请求身份';
COMMENT ON COLUMN fn_workflow_manual_reminder.RequestHash IS '规范请求的SHA256摘要';
COMMENT ON COLUMN fn_workflow_manual_reminder.CreatedAtUtc IS '服务端UTC受理时间，不修改自动SLA计数';
COMMENT ON TABLE fn_workflow_manual_reminder IS '工作流手动催办请求与首次回执；独立于自动SLA提醒预算';
COMMENT ON COLUMN fn_workflow_parallel_branch_arrival.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_parallel_branch_arrival.ParallelJoinId IS '所属汇合状态标识';
COMMENT ON COLUMN fn_workflow_parallel_branch_arrival.BranchKey IS '稳定分支键';
COMMENT ON COLUMN fn_workflow_parallel_branch_arrival.ArrivedAtUtc IS '到达汇合时间(UTC)';
COMMENT ON COLUMN fn_workflow_parallel_branch_arrival.SourceStepId IS '该次分支到达的真实来源步骤；旧记录缺少证明时为空';
COMMENT ON COLUMN fn_workflow_parallel_branch_arrival.InstanceId IS '从真实分叉回填的根实例身份';
COMMENT ON TABLE fn_workflow_parallel_branch_arrival IS '工作流并行分支到达事实表';
COMMENT ON COLUMN fn_workflow_parallel_join.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_parallel_join.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_parallel_join.ForkNodeKey IS '分叉节点键';
COMMENT ON COLUMN fn_workflow_parallel_join.JoinNodeKey IS '汇合节点键';
COMMENT ON COLUMN fn_workflow_parallel_join.GatewayTypeKey IS '网关类型键：parallel 或 inclusive';
COMMENT ON COLUMN fn_workflow_parallel_join.RequiredBranchCount IS '需要到达汇合的分支总数';
COMMENT ON COLUMN fn_workflow_parallel_join.ArrivedBranchCount IS '已到达汇合的分支数';
COMMENT ON COLUMN fn_workflow_parallel_join.StatusKey IS '汇合状态键';
COMMENT ON COLUMN fn_workflow_parallel_join.Revision IS '乐观并发修订号';
COMMENT ON COLUMN fn_workflow_parallel_join.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_parallel_join.CompletedAtUtc IS '汇合完成时间(UTC)';
COMMENT ON COLUMN fn_workflow_parallel_join.ExecutionEpochId IS '真实分叉执行代次；Id即该次ForkActivationId，旧到达不得跨代次';
COMMENT ON COLUMN fn_workflow_parallel_join.ForkStepId IS '该次实际分叉步骤；旧记录缺少证明时为空';
COMMENT ON TABLE fn_workflow_parallel_join IS '工作流并行汇合状态表';
COMMENT ON COLUMN fn_workflow_recovery_task.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_recovery_task.TenantId IS '租户标识';
COMMENT ON COLUMN fn_workflow_recovery_task.ScopeKey IS '作用域键';
COMMENT ON COLUMN fn_workflow_recovery_task.TenantScopeKey IS '租户作用域唯一键';
COMMENT ON COLUMN fn_workflow_recovery_task.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_recovery_task.StepId IS '流程步骤标识';
COMMENT ON COLUMN fn_workflow_recovery_task.KindKey IS '恢复种类键';
COMMENT ON COLUMN fn_workflow_recovery_task.StatusKey IS '恢复任务状态键';
COMMENT ON COLUMN fn_workflow_recovery_task.AttemptCount IS '已尝试次数';
COMMENT ON COLUMN fn_workflow_recovery_task.Revision IS '修订号';
COMMENT ON COLUMN fn_workflow_recovery_task.LeaseOwnerKey IS '执行租约持有者键';
COMMENT ON COLUMN fn_workflow_recovery_task.LeaseExpiresAtUtc IS '租约过期时间(UTC)';
COMMENT ON COLUMN fn_workflow_recovery_task.LeaseGeneration IS '租约世代';
COMMENT ON COLUMN fn_workflow_recovery_task.NextAttemptAtUtc IS '下次尝试时间(UTC)';
COMMENT ON COLUMN fn_workflow_recovery_task.LastError IS '最后错误摘要';
COMMENT ON COLUMN fn_workflow_recovery_task.CreatedAtUtc IS '创建时间(UTC)';
COMMENT ON COLUMN fn_workflow_recovery_task.UpdatedAtUtc IS '更新时间(UTC)';
COMMENT ON COLUMN fn_workflow_recovery_task.OpenOccupancyKey IS '未关闭恢复任务占用键';
COMMENT ON TABLE fn_workflow_recovery_task IS '工作流恢复任务表';
COMMENT ON COLUMN fn_workflow_region_frame.ExecutionEpochId IS '区域实际执行代次UUID v7';
COMMENT ON COLUMN fn_workflow_region_frame.InstanceId IS '区域所属真实根实例';
COMMENT ON COLUMN fn_workflow_region_frame.TenantScopeKey IS '从真实根绑定的可信作用域';
COMMENT ON COLUMN fn_workflow_region_frame.DefinitionVersionId IS '与所属根相同的固定定义版本';
COMMENT ON COLUMN fn_workflow_region_frame.EntryNodeKey IS '编译验证的区域唯一入口节点引用';
COMMENT ON COLUMN fn_workflow_region_frame.ExitNodeKey IS '编译验证的区域唯一出口节点引用';
COMMENT ON COLUMN fn_workflow_region_frame.ParentForkActivationId IS '区域外层真实分叉激活；根区域为空';
COMMENT ON COLUMN fn_workflow_region_frame.ParentBranchKey IS '外层分叉固化的实际分支键';
COMMENT ON COLUMN fn_workflow_region_frame.CreatedAtUtc IS '区域帧创建UTC时间';
COMMENT ON TABLE fn_workflow_region_frame IS '工作流区域代次固定边界及真实外层分支身份';
COMMENT ON COLUMN fn_workflow_return_round.Id IS '退回轮次与新子代次UUID v7';
COMMENT ON COLUMN fn_workflow_return_round.InstanceId IS '所属真实根实例';
COMMENT ON COLUMN fn_workflow_return_round.TenantScopeKey IS '根实例可信作用域';
COMMENT ON COLUMN fn_workflow_return_round.DefinitionVersionId IS '根固定定义版本';
COMMENT ON COLUMN fn_workflow_return_round.ParentEpochId IS '退回进入前的实际外层代次';
COMMENT ON COLUMN fn_workflow_return_round.EntrySourceEpochId IS '原退回操作来源的真实代次；可随旧fork关闭，与存活父代次分离';
COMMENT ON COLUMN fn_workflow_return_round.SourceStepId IS '原已退回来源步骤';
COMMENT ON COLUMN fn_workflow_return_round.TargetStepId IS '原已完成目标及其不可变人员快照';
COMMENT ON COLUMN fn_workflow_return_round.EntryNodeKey IS '固定重入入口节点引用';
COMMENT ON COLUMN fn_workflow_return_round.ExitNodeKey IS '固定本轮唯一正常出口';
COMMENT ON COLUMN fn_workflow_return_round.NextNodeKey IS '正常出口后的真实后继引用';
COMMENT ON COLUMN fn_workflow_return_round.RegionNodesJson IS '有界结构区域固定节点集合';
COMMENT ON COLUMN fn_workflow_return_round.RegionHash IS '结构区域节点集合SHA256摘要';
COMMENT ON COLUMN fn_workflow_return_round.TargetSnapshotHash IS '原目标人员及分组快照SHA256摘要';
COMMENT ON COLUMN fn_workflow_return_round.SourceParallelJoinId IS '原已退回来源步骤的真实分叉身份';
COMMENT ON COLUMN fn_workflow_return_round.SourceParallelBranchKey IS '原已退回来源步骤的真实分支键';
COMMENT ON COLUMN fn_workflow_return_round.ParallelJoinId IS '本轮真实外层分叉身份';
COMMENT ON COLUMN fn_workflow_return_round.ParallelBranchKey IS '本轮真实外层分支键';
COMMENT ON COLUMN fn_workflow_return_round.EntryWorkId IS '进入新代次的唯一工作身份';
COMMENT ON COLUMN fn_workflow_return_round.InputHash IS '原进入工作固定输入SHA256摘要';
COMMENT ON COLUMN fn_workflow_return_round.InputFormRevision IS '原进入工作固定输入修订';
COMMENT ON COLUMN fn_workflow_return_round.ExitWorkId IS '退出到外层代次的唯一工作身份';
COMMENT ON COLUMN fn_workflow_return_round.ExitSourceEpochId IS '真实完成出口来源代次；级联退出保留原子代次';
COMMENT ON COLUMN fn_workflow_return_round.ExitStepId IS '本轮真实完成出口步骤';
COMMENT ON COLUMN fn_workflow_return_round.ExitInputHash IS '退出工作固定输入SHA256摘要';
COMMENT ON COLUMN fn_workflow_return_round.ExitInputFormRevision IS '退出工作固定输入修订';
COMMENT ON COLUMN fn_workflow_return_round.Revision IS '轮次唯一退出CAS修订';
COMMENT ON COLUMN fn_workflow_return_round.CreatedAtUtc IS '进入本轮UTC时间';
COMMENT ON COLUMN fn_workflow_return_round.ExitedAtUtc IS '本轮正常退出UTC时间';
COMMENT ON TABLE fn_workflow_return_round IS '工作流退回新代次及不可变目标、区域和唯一入出工作收据';
COMMENT ON COLUMN fn_workflow_route_decision.Id IS '真实路由步骤及决策UUID v7身份';
COMMENT ON COLUMN fn_workflow_route_decision.InstanceId IS '所属实际根实例';
COMMENT ON COLUMN fn_workflow_route_decision.TenantScopeKey IS '根实例可信作用域';
COMMENT ON COLUMN fn_workflow_route_decision.ExecutionEpochId IS '实际来源执行代次';
COMMENT ON COLUMN fn_workflow_route_decision.DefinitionVersionId IS '原根固定发布版本';
COMMENT ON COLUMN fn_workflow_route_decision.NodeKey IS '发布路由节点引用';
COMMENT ON COLUMN fn_workflow_route_decision.InputJson IS '原分支或主表单固定输入';
COMMENT ON COLUMN fn_workflow_route_decision.InputHash IS '固定输入SHA256摘要';
COMMENT ON COLUMN fn_workflow_route_decision.InputFormRevision IS '原输入修订';
COMMENT ON COLUMN fn_workflow_route_decision.PolicyHash IS '固定发布路由策略SHA256摘要';
COMMENT ON COLUMN fn_workflow_route_decision.StatusKey IS 'decision_unknown或ready或applied或cancelled';
COMMENT ON COLUMN fn_workflow_route_decision.SelectedTargetKey IS '已发布目标机器键；正常后继为空';
COMMENT ON COLUMN fn_workflow_route_decision.NextNodeKey IS '固定实际后继节点引用';
COMMENT ON COLUMN fn_workflow_route_decision.TargetEpochId IS '应用决策后实际后继代次';
COMMENT ON COLUMN fn_workflow_route_decision.NextWorkId IS '应用事务预留的唯一后继Work身份';
COMMENT ON COLUMN fn_workflow_route_decision.ParallelJoinId IS '来源真实分叉身份';
COMMENT ON COLUMN fn_workflow_route_decision.ParallelBranchKey IS '来源真实分支键';
COMMENT ON COLUMN fn_workflow_route_decision.TargetParallelJoinId IS '后继恢复的真实分叉身份';
COMMENT ON COLUMN fn_workflow_route_decision.TargetParallelBranchKey IS '后继真实分支键';
COMMENT ON COLUMN fn_workflow_route_decision.Revision IS '决策乐观并发修订';
COMMENT ON COLUMN fn_workflow_route_decision.CreatedAtUtc IS '原路由激活UTC时间';
COMMENT ON COLUMN fn_workflow_route_decision.AppliedAtUtc IS '决策与后继同事务应用UTC时间';
COMMENT ON TABLE fn_workflow_route_decision IS '工作流耐久路由固定输入、选择与唯一后继工作身份';
COMMENT ON COLUMN fn_workflow_route_resolution.Id IS '修复收据UUID v7身份';
COMMENT ON COLUMN fn_workflow_route_resolution.RouteId IS '原真实路由决策身份';
COMMENT ON COLUMN fn_workflow_route_resolution.InstanceId IS '所属实际根实例';
COMMENT ON COLUMN fn_workflow_route_resolution.TenantScopeKey IS '根实例可信作用域';
COMMENT ON COLUMN fn_workflow_route_resolution.ActorUserId IS '实际授权修复操作者；不跨模块外键';
COMMENT ON COLUMN fn_workflow_route_resolution.IdempotencyKey IS '操作者修复幂等键';
COMMENT ON COLUMN fn_workflow_route_resolution.RequestHash IS '目标及原因固定请求摘要';
COMMENT ON COLUMN fn_workflow_route_resolution.Reason IS '实际修复理由';
COMMENT ON COLUMN fn_workflow_route_resolution.CreatedAtUtc IS '首次修复UTC时间';
COMMENT ON TABLE fn_workflow_route_resolution IS '工作流不确定路由的精确授权修复幂等收据';
COMMENT ON COLUMN fn_workflow_sla.Id IS '真实步骤标识；复用应用端UUID v7激活身份';
COMMENT ON COLUMN fn_workflow_sla.InstanceId IS '所属Workflow实例标识';
COMMENT ON COLUMN fn_workflow_sla.TenantScopeKey IS '来自可信父实例的作用域键';
COMMENT ON COLUMN fn_workflow_sla.ActionKey IS '发布固定的系统处置；不代表个人审批票';
COMMENT ON COLUMN fn_workflow_sla.PauseModeKey IS 'elapsed继续计时或freeze冻结剩余时间';
COMMENT ON COLUMN fn_workflow_sla.DueAtUtc IS '该次活动绝对截止UTC微秒时间';
COMMENT ON COLUMN fn_workflow_sla.RemainingMilliseconds IS '显式冻结时向上取整的剩余墙钟毫秒';
COMMENT ON COLUMN fn_workflow_sla.PausedAtUtc IS '显式冻结时间；继续计时模式为空';
COMMENT ON COLUMN fn_workflow_sla.StatusKey IS 'waiting待处理、fired已处置、cancelled已失效';
COMMENT ON COLUMN fn_workflow_sla.Revision IS '截止事实乐观锁修订';
COMMENT ON COLUMN fn_workflow_sla.CreatedAtUtc IS '活动截止创建UTC时间';
COMMENT ON COLUMN fn_workflow_sla.CompletedAtUtc IS '处置或失效确认UTC时间';
COMMENT ON TABLE fn_workflow_sla IS 'Workflow活动截止及系统处置事实';
COMMENT ON COLUMN fn_workflow_start_receipt.InstanceId IS '实例标识';
COMMENT ON COLUMN fn_workflow_start_receipt.TenantScopeKey IS '可信租户作用域';
COMMENT ON COLUMN fn_workflow_start_receipt.ActorUserId IS '发起人标识';
COMMENT ON COLUMN fn_workflow_start_receipt.IdempotencyKey IS '启动幂等键';
COMMENT ON COLUMN fn_workflow_start_receipt.RequestHash IS '启动请求摘要';
COMMENT ON COLUMN fn_workflow_start_receipt.ResponseJson IS '不可变启动响应';
COMMENT ON TABLE fn_workflow_start_receipt IS '工作流不可变启动回执';
COMMENT ON COLUMN fn_workflow_starter_selection.Id IS '实例标识，同时作为一对一选择快照主键';
COMMENT ON COLUMN fn_workflow_starter_selection.SelectionsJson IS '有界选择键与保序成员数组；不包含租户或发起人声明';
COMMENT ON COLUMN fn_workflow_starter_selection.SelectionsHash IS '规范化选择快照的SHA256摘要';
COMMENT ON COLUMN fn_workflow_starter_selection.CreatedAtUtc IS '随实例首次启动原子保存的UTC时间';
COMMENT ON TABLE fn_workflow_starter_selection IS '实例启动时固定的发起人自选快照；不授予永久办理资格';
COMMENT ON COLUMN fn_workflow_step.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_step.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_step.NodeKey IS '流程节点键';
COMMENT ON COLUMN fn_workflow_step.NodeTypeKey IS '流程节点类型键';
COMMENT ON COLUMN fn_workflow_step.StatusKey IS '状态键';
COMMENT ON COLUMN fn_workflow_step.AssignedUserId IS '当前处理人标识';
COMMENT ON COLUMN fn_workflow_step.DueAtUtc IS '处理截止时间(UTC)';
COMMENT ON COLUMN fn_workflow_step.AttemptCount IS '尝试次数';
COMMENT ON COLUMN fn_workflow_step.Revision IS '修订号';
COMMENT ON COLUMN fn_workflow_step.StartedAtUtc IS '开始时间(UTC)';
COMMENT ON COLUMN fn_workflow_step.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_workflow_step.ExecutionSequence IS '实例内单调执行序号';
COMMENT ON COLUMN fn_workflow_step.ApprovalModeKey IS '审批模式键';
COMMENT ON COLUMN fn_workflow_step.RequiredApprovalCount IS '法定同意票数';
COMMENT ON COLUMN fn_workflow_step.ApprovalSlotCount IS '审批席位总数';
COMMENT ON COLUMN fn_workflow_step.ParallelJoinId IS '并行汇合状态标识；非并行步骤为空';
COMMENT ON COLUMN fn_workflow_step.ParallelBranchKey IS '并行分支键；非并行步骤为空';
COMMENT ON COLUMN fn_workflow_step.AssigneeSnapshotJson IS '本次激活的来源配置、实际成员及解析依据';
COMMENT ON COLUMN fn_workflow_step.AssigneeSnapshotHash IS '冻结选人依据 JSON 的 SHA256 摘要';
COMMENT ON COLUMN fn_workflow_step.ApprovalGroupCount IS '本次实际审批组数；旧步骤为空';
COMMENT ON COLUMN fn_workflow_step.ExecutionEpochId IS '真实执行代次；续办沿来源传递，重入不能复用旧同名活动';
COMMENT ON TABLE fn_workflow_step IS '工作流步骤表';
COMMENT ON COLUMN fn_workflow_step_cause.Id IS '因果边UUID v7身份';
COMMENT ON COLUMN fn_workflow_step_cause.InstanceId IS '所属实际根实例';
COMMENT ON COLUMN fn_workflow_step_cause.TenantScopeKey IS '根实例可信作用域';
COMMENT ON COLUMN fn_workflow_step_cause.StepId IS '本次新建实际步骤';
COMMENT ON COLUMN fn_workflow_step_cause.ParentStepId IS '明确因果父步骤；不得按时间推断';
COMMENT ON COLUMN fn_workflow_step_cause.KindKey IS '顺序分叉汇合区域或退回因果类型';
COMMENT ON COLUMN fn_workflow_step_cause.CreatedAtUtc IS '因果事实创建UTC时间';
COMMENT ON TABLE fn_workflow_step_cause IS '工作流不可变实际步骤因果事实';
COMMENT ON COLUMN fn_workflow_subprocess_call.Id IS '复用真实父步骤的应用端UUID v7标识';
COMMENT ON COLUMN fn_workflow_subprocess_call.InstanceId IS '拥有该活动的父实例';
COMMENT ON COLUMN fn_workflow_subprocess_call.TenantScopeKey IS '可信父实例作用域';
COMMENT ON COLUMN fn_workflow_subprocess_call.NodeKey IS '固定父节点键';
COMMENT ON COLUMN fn_workflow_subprocess_call.ContinuationNodeKey IS '该次调用的后继节点';
COMMENT ON COLUMN fn_workflow_subprocess_call.ChildDefinitionVersionId IS '固定子定义版本';
COMMENT ON COLUMN fn_workflow_subprocess_call.ChildFormVersionId IS '固定子表单版本';
COMMENT ON COLUMN fn_workflow_subprocess_call.DefinitionHash IS '子定义内容摘要';
COMMENT ON COLUMN fn_workflow_subprocess_call.FormHash IS '子表单内容摘要';
COMMENT ON COLUMN fn_workflow_subprocess_call.PolicyJson IS '固定父节点策略及服务端子版本绑定';
COMMENT ON COLUMN fn_workflow_subprocess_call.ParentInputJson IS '父活动原始输入；只向子实例传输显式映射字段';
COMMENT ON COLUMN fn_workflow_subprocess_call.InputFormRevision IS '父输入表单或分支修订';
COMMENT ON COLUMN fn_workflow_subprocess_call.ParallelJoinId IS '原并行分叉身份';
COMMENT ON COLUMN fn_workflow_subprocess_call.ParallelBranchKey IS '原并行分支键';
COMMENT ON COLUMN fn_workflow_subprocess_call.Depth IS '当前子根在整组实例中的深度';
COMMENT ON COLUMN fn_workflow_subprocess_call.ChildActivityBudget IS '从父额度固定预留的子活动总额';
COMMENT ON COLUMN fn_workflow_subprocess_call.StatusKey IS '请求、运行、结果等待、完成、故障或取消状态';
COMMENT ON COLUMN fn_workflow_subprocess_call.CancellationRequested IS '父活动取消意图';
COMMENT ON COLUMN fn_workflow_subprocess_call.ErrorCode IS '不包含业务快照的稳定故障码';
COMMENT ON COLUMN fn_workflow_subprocess_call.Revision IS '乐观并发修订';
COMMENT ON COLUMN fn_workflow_subprocess_call.CreatedAtUtc IS '创建UTC微秒时间';
COMMENT ON COLUMN fn_workflow_subprocess_call.UpdatedAtUtc IS '更新UTC微秒时间';
COMMENT ON COLUMN fn_workflow_subprocess_call.ExecutionEpochId IS '真实父活动代次；同名节点只有同代次才能复用调用';
COMMENT ON TABLE fn_workflow_subprocess_call IS '工作流固定子版本的真实父活动等待及预算预留';
COMMENT ON COLUMN fn_workflow_subprocess_choice.CallId IS '归属集合的真实调用身份';
COMMENT ON COLUMN fn_workflow_subprocess_choice.ItemId IS '已成功并被固化选择的真实项身份';
COMMENT ON COLUMN fn_workflow_subprocess_choice.InstanceId IS '实际父实例身份';
COMMENT ON COLUMN fn_workflow_subprocess_choice.TenantScopeKey IS '父实例可信作用域';
COMMENT ON COLUMN fn_workflow_subprocess_choice.CreatedAtUtc IS '首次固化选择UTC时间';
COMMENT ON TABLE fn_workflow_subprocess_choice IS '工作流首次达标固化的成功子项；迟到结果不得追加';
COMMENT ON COLUMN fn_workflow_subprocess_item.Id IS '应用端UUID v7子项身份';
COMMENT ON COLUMN fn_workflow_subprocess_item.CallId IS '真实父步骤调用';
COMMENT ON COLUMN fn_workflow_subprocess_item.InstanceId IS '拥有该项的父实例';
COMMENT ON COLUMN fn_workflow_subprocess_item.TenantScopeKey IS '可信父子同作用域';
COMMENT ON COLUMN fn_workflow_subprocess_item.ItemKey IS '固定子项机器键';
COMMENT ON COLUMN fn_workflow_subprocess_item.SequenceNo IS '稳定子项顺序';
COMMENT ON COLUMN fn_workflow_subprocess_item.StarterUserId IS '激活时固定并验证的子发起人';
COMMENT ON COLUMN fn_workflow_subprocess_item.InputJson IS '已授权且已校验的最小子输入';
COMMENT ON COLUMN fn_workflow_subprocess_item.InputHash IS '固定子输入摘要';
COMMENT ON COLUMN fn_workflow_subprocess_item.ChildInstanceId IS '与子根创建同事务保存的关联';
COMMENT ON COLUMN fn_workflow_subprocess_item.StatusKey IS '待启动、运行、成功、拒绝、取消或未知状态';
COMMENT ON COLUMN fn_workflow_subprocess_item.ResultJson IS '只包含已授权映射的固定子结果';
COMMENT ON COLUMN fn_workflow_subprocess_item.ResultHash IS '固定子结果摘要';
COMMENT ON COLUMN fn_workflow_subprocess_item.ChildRevision IS '确认子结果时的真实根修订';
COMMENT ON COLUMN fn_workflow_subprocess_item.Revision IS '项乐观并发修订';
COMMENT ON COLUMN fn_workflow_subprocess_item.CreatedAtUtc IS '创建UTC微秒时间';
COMMENT ON COLUMN fn_workflow_subprocess_item.UpdatedAtUtc IS '更新UTC微秒时间';
COMMENT ON TABLE fn_workflow_subprocess_item IS '工作流真实子项输入、原子根关联及不可变结果';
COMMENT ON COLUMN fn_workflow_subprocess_ref.ParentVersionId IS '拥有子调用的固定父版本';
COMMENT ON COLUMN fn_workflow_subprocess_ref.ChildVersionId IS '被父版本固定引用的子版本';
COMMENT ON COLUMN fn_workflow_subprocess_ref.TenantScopeKey IS '双方定义共有的可信作用域';
COMMENT ON COLUMN fn_workflow_subprocess_ref.CreatedAtUtc IS '父版本发布时刻；统一UTC微秒精度';
COMMENT ON TABLE fn_workflow_subprocess_ref IS '工作流已发布父子版本依赖；固定子版本删除由同模块外键保护';
COMMENT ON COLUMN fn_workflow_subprocess_set.CallId IS '复用真实父调用的UUID v7身份';
COMMENT ON COLUMN fn_workflow_subprocess_set.InstanceId IS '拥有调用的父实例';
COMMENT ON COLUMN fn_workflow_subprocess_set.TenantScopeKey IS '父实例可信作用域';
COMMENT ON COLUMN fn_workflow_subprocess_set.ModeKey IS 'serial依次或parallel并行';
COMMENT ON COLUMN fn_workflow_subprocess_set.SourceKey IS '已发布的闭合项来源类型';
COMMENT ON COLUMN fn_workflow_subprocess_set.MaximumCount IS '固定最大项数及预留额度上限';
COMMENT ON COLUMN fn_workflow_subprocess_set.RequiredPercentage IS '固定成功百分比；不能使用变化分母';
COMMENT ON COLUMN fn_workflow_subprocess_set.ItemCount IS '实际固化项数；准备完成前为空';
COMMENT ON COLUMN fn_workflow_subprocess_set.RequiredSuccesses IS '按固化项数向上取整的成功门槛';
COMMENT ON COLUMN fn_workflow_subprocess_set.SourceJson IS '一次固化的来源项及角色成员依据';
COMMENT ON COLUMN fn_workflow_subprocess_set.SourceHash IS '完整来源快照SHA256摘要';
COMMENT ON COLUMN fn_workflow_subprocess_set.SelectionHash IS '按ItemKey排序的固化成功项身份摘要';
COMMENT ON COLUMN fn_workflow_subprocess_set.OutputJson IS '只归约固化成功集合的显式父字段补丁';
COMMENT ON COLUMN fn_workflow_subprocess_set.OutputHash IS '合并输出SHA256摘要';
COMMENT ON COLUMN fn_workflow_subprocess_set.StatusKey IS '准备、运行、收尾、结果停车及终态';
COMMENT ON COLUMN fn_workflow_subprocess_set.Revision IS '父锁内集合状态CAS修订';
COMMENT ON COLUMN fn_workflow_subprocess_set.CreatedAtUtc IS '父调用激活UTC时间';
COMMENT ON COLUMN fn_workflow_subprocess_set.UpdatedAtUtc IS '最近集合更新UTC时间';
COMMENT ON TABLE fn_workflow_subprocess_set IS '工作流多实例来源快照、完成门槛及固化结果集合';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.CallId IS '实际父调用UUID v7身份';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.InstanceId IS '父实例身份';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.TenantScopeKey IS '父实例可信作用域';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.DueAtUtc IS '固定或恢复后的截止UTC时间';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.PauseModeKey IS '暂停时freeze冻结或elapsed流逝';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.RemainingMilliseconds IS '冻结剩余毫秒';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.PausedAtUtc IS '冻结UTC时间';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.StatusKey IS '等待清理就绪及关闭状态';
COMMENT ON COLUMN fn_workflow_subprocess_timeout.Revision IS '乐观并发修订';
COMMENT ON TABLE fn_workflow_subprocess_timeout IS '工作流子流程截止、冻结剩余时长及清理收敛状态';
COMMENT ON COLUMN fn_workflow_task.Id IS '办理步骤标识';
COMMENT ON COLUMN fn_workflow_task.InstanceId IS '所属实例标识';
COMMENT ON COLUMN fn_workflow_task.CompletionModeKey IS '固定办理完成规则';
COMMENT ON COLUMN fn_workflow_task.MemberCount IS '实际固定办理人数';
COMMENT ON COLUMN fn_workflow_task.RequiredCompletionCount IS '所需提交完成人数';
COMMENT ON COLUMN fn_workflow_task.StatusKey IS '办理活动状态';
COMMENT ON COLUMN fn_workflow_task.Revision IS '乐观锁修订';
COMMENT ON COLUMN fn_workflow_task.CreatedAtUtc IS '激活时间UTC';
COMMENT ON COLUMN fn_workflow_task.CompletedAtUtc IS '收敛时间UTC';
COMMENT ON TABLE fn_workflow_task IS '工作流办理活动事实';
COMMENT ON COLUMN fn_workflow_task_member.Id IS '办理成员标识';
COMMENT ON COLUMN fn_workflow_task_member.InstanceId IS '所属实例标识';
COMMENT ON COLUMN fn_workflow_task_member.TaskId IS '所属办理活动标识';
COMMENT ON COLUMN fn_workflow_task_member.TodoId IS '实际激活待办标识';
COMMENT ON COLUMN fn_workflow_task_member.AssigneeUserId IS '固定办理人标识';
COMMENT ON COLUMN fn_workflow_task_member.SequenceNo IS '固定办理顺序';
COMMENT ON COLUMN fn_workflow_task_member.StatusKey IS '办理成员状态';
COMMENT ON COLUMN fn_workflow_task_member.Revision IS '成员乐观锁修订';
COMMENT ON COLUMN fn_workflow_task_member.CreatedAtUtc IS '成员冻结时间UTC';
COMMENT ON COLUMN fn_workflow_task_member.CompletedAtUtc IS '完成或取消时间UTC';
COMMENT ON TABLE fn_workflow_task_member IS '工作流办理成员及不可变待办绑定';
COMMENT ON COLUMN fn_workflow_todo.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_todo.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_todo.StepId IS '流程步骤标识';
COMMENT ON COLUMN fn_workflow_todo.AssigneeUserId IS '待办处理人标识';
COMMENT ON COLUMN fn_workflow_todo.StatusKey IS '状态键';
COMMENT ON COLUMN fn_workflow_todo.Revision IS '修订号';
COMMENT ON COLUMN fn_workflow_todo.ArrivedAtUtc IS '待办到达时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.CompletedAtUtc IS '完成时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.ResultActionKey IS '处理结果动作键';
COMMENT ON COLUMN fn_workflow_todo.DueAtUtc IS '待办逾期时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.NextReminderAtUtc IS '下一催办时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.EscalateAtUtc IS '升级通知时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.MaxReminderCount IS '最大催办次数';
COMMENT ON COLUMN fn_workflow_todo.ReminderIntervalMinutes IS '催办间隔分钟数';
COMMENT ON COLUMN fn_workflow_todo.ReminderCount IS '已发送催办次数';
COMMENT ON COLUMN fn_workflow_todo.EscalationRecipientUserId IS '固定升级通知接收人标识';
COMMENT ON COLUMN fn_workflow_todo.LastReminderAtUtc IS '最后催办时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.EscalatedAtUtc IS '已升级时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.NextTimeoutSignalAtUtc IS '下一超时信号时间(UTC)';
COMMENT ON COLUMN fn_workflow_todo.ActiveAssigneeUserId IS '仅活动待办占用的办理人标识，历史待办为空';
COMMENT ON TABLE fn_workflow_todo IS '工作流待办表';
COMMENT ON COLUMN fn_workflow_todo_transfer.Id IS '逻辑主键';
COMMENT ON COLUMN fn_workflow_todo_transfer.InstanceId IS '流程实例标识';
COMMENT ON COLUMN fn_workflow_todo_transfer.StepId IS '固定审批步骤标识';
COMMENT ON COLUMN fn_workflow_todo_transfer.TenantScopeKey IS '可信租户作用域键';
COMMENT ON COLUMN fn_workflow_todo_transfer.SlotId IS '原审批席位标识';
COMMENT ON COLUMN fn_workflow_todo_transfer.OriginTodoId IS '转办链起始待办标识';
COMMENT ON COLUMN fn_workflow_todo_transfer.FromTodoId IS '关闭的原待办标识';
COMMENT ON COLUMN fn_workflow_todo_transfer.ToTodoId IS '新激活待办标识';
COMMENT ON COLUMN fn_workflow_todo_transfer.OriginalAssigneeUserId IS '链起始办理人快照';
COMMENT ON COLUMN fn_workflow_todo_transfer.FromAssigneeUserId IS '交出待办的办理人';
COMMENT ON COLUMN fn_workflow_todo_transfer.ToAssigneeUserId IS '接收待办的办理人';
COMMENT ON COLUMN fn_workflow_todo_transfer.ActorUserId IS '实际执行转办的用户';
COMMENT ON COLUMN fn_workflow_todo_transfer.Depth IS '有界转办链深度';
COMMENT ON COLUMN fn_workflow_todo_transfer.AuthorizationKey IS '执行时的精确授权依据';
COMMENT ON COLUMN fn_workflow_todo_transfer.FormRevision IS '新激活实际输入修订号';
COMMENT ON COLUMN fn_workflow_todo_transfer.CreatedAtUtc IS '转办事实创建时间UTC';
COMMENT ON COLUMN fn_workflow_todo_transfer.TaskMemberId IS '独立办理成员交接身份；审批转办为空';
COMMENT ON COLUMN fn_workflow_todo_transfer.VoteBallotId IS '独立投票票据交接身份；非投票为空';
COMMENT ON COLUMN fn_workflow_todo_transfer.ClaimAttemptId IS '绑定本次实际领取事实，不能同时绑定其他人工成员';
COMMENT ON TABLE fn_workflow_todo_transfer IS '工作流本人转办交接事实';
COMMENT ON COLUMN fn_workflow_todo_view.Id IS '逻辑主键，复用待办标识';
COMMENT ON COLUMN fn_workflow_todo_view.InstanceId IS '工作流实例标识';
COMMENT ON COLUMN fn_workflow_todo_view.TenantScopeKey IS '可信租户作用域键';
COMMENT ON COLUMN fn_workflow_todo_view.InputJson IS '本次人工激活的固定完整输入';
COMMENT ON COLUMN fn_workflow_todo_view.InputRevision IS '人工激活时的表单修订';
COMMENT ON COLUMN fn_workflow_todo_view.OutputJson IS '本人办理成功时的固定完整输出';
COMMENT ON COLUMN fn_workflow_todo_view.OutputRevision IS '本人办理成功时的表单修订';
COMMENT ON TABLE fn_workflow_todo_view IS '工作流本人活动输入输出视图';
COMMENT ON COLUMN fn_workflow_vote.Id IS '所属投票步骤标识';
COMMENT ON COLUMN fn_workflow_vote.InstanceId IS '所属实例标识';
COMMENT ON COLUMN fn_workflow_vote.FormBindingId IS '已发布独立表单绑定标识';
COMMENT ON COLUMN fn_workflow_vote.MemberCount IS '实际固定候选人数';
COMMENT ON COLUMN fn_workflow_vote.ParticipationPercentage IS '固定参与率百分比';
COMMENT ON COLUMN fn_workflow_vote.ApprovalPercentage IS '固定有效票通过率百分比';
COMMENT ON COLUMN fn_workflow_vote.AllowAbstain IS '是否允许弃权';
COMMENT ON COLUMN fn_workflow_vote.ClosesAtUtc IS '可信绝对截止时间UTC';
COMMENT ON COLUMN fn_workflow_vote.StatusKey IS '活动及结果状态';
COMMENT ON COLUMN fn_workflow_vote.Revision IS '乐观锁修订';
COMMENT ON COLUMN fn_workflow_vote.CreatedAtUtc IS '激活时间UTC';
COMMENT ON COLUMN fn_workflow_vote.CompletedAtUtc IS '结果或取消时间UTC';
COMMENT ON COLUMN fn_workflow_vote.FinalYesCount IS '最终赞成人数';
COMMENT ON COLUMN fn_workflow_vote.FinalNoCount IS '最终反对人数';
COMMENT ON COLUMN fn_workflow_vote.FinalAbstainCount IS '最终弃权人数';
COMMENT ON COLUMN fn_workflow_vote.FinalUnsubmittedCount IS '最终未提交人数';
COMMENT ON TABLE fn_workflow_vote IS '工作流投票活动及固定分母与最终结果事实';
COMMENT ON COLUMN fn_workflow_vote_attachment.Id IS '附件引用及Files认领身份';
COMMENT ON COLUMN fn_workflow_vote_attachment.BallotId IS '所属个人票据标识';
COMMENT ON COLUMN fn_workflow_vote_attachment.InstanceId IS '所属实例标识';
COMMENT ON COLUMN fn_workflow_vote_attachment.TenantScopeKey IS '可信租户作用域';
COMMENT ON COLUMN fn_workflow_vote_attachment.FieldKey IS '独立表单字段键';
COMMENT ON COLUMN fn_workflow_vote_attachment.FileId IS 'Files不透明文件标识';
COMMENT ON COLUMN fn_workflow_vote_attachment.OwnerResourceId IS '租户文件资源所有者';
COMMENT ON COLUMN fn_workflow_vote_attachment.CreatedAtUtc IS '引用写入时间UTC';
COMMENT ON TABLE fn_workflow_vote_attachment IS '工作流个人票据保留的字段附件引用事实';
COMMENT ON COLUMN fn_workflow_vote_ballot.Id IS '个人票据标识';
COMMENT ON COLUMN fn_workflow_vote_ballot.InstanceId IS '所属实例标识';
COMMENT ON COLUMN fn_workflow_vote_ballot.VoteId IS '所属投票活动标识';
COMMENT ON COLUMN fn_workflow_vote_ballot.TodoId IS '当前实际个人待办标识';
COMMENT ON COLUMN fn_workflow_vote_ballot.OriginalAssigneeUserId IS '激活时固定的原候选身份';
COMMENT ON COLUMN fn_workflow_vote_ballot.AssigneeUserId IS '当前受信投票人身份';
COMMENT ON COLUMN fn_workflow_vote_ballot.StatusKey IS '个人投票状态';
COMMENT ON COLUMN fn_workflow_vote_ballot.ChoiceKey IS '赞成反对或弃权';
COMMENT ON COLUMN fn_workflow_vote_ballot.InputJson IS '个人表单固定初始输入';
COMMENT ON COLUMN fn_workflow_vote_ballot.SubmissionJson IS '个人表单提交内容';
COMMENT ON COLUMN fn_workflow_vote_ballot.Revision IS '个人表单乐观修订';
COMMENT ON COLUMN fn_workflow_vote_ballot.CreatedAtUtc IS '个人票据创建时间UTC';
COMMENT ON COLUMN fn_workflow_vote_ballot.SubmittedAtUtc IS '实际提交时间UTC';
COMMENT ON COLUMN fn_workflow_vote_ballot.CancelledAtUtc IS '未提交票据取消时间UTC';
COMMENT ON TABLE fn_workflow_vote_ballot IS '工作流候选个人投票与独立不可变提交事实';
COMMENT ON COLUMN fn_workflow_vote_form.Id IS '表单绑定标识';
COMMENT ON COLUMN fn_workflow_vote_form.DefinitionVersionId IS '所属不可变流程版本';
COMMENT ON COLUMN fn_workflow_vote_form.NodeKey IS '固定投票节点键';
COMMENT ON COLUMN fn_workflow_vote_form.BallotFormVersionId IS '独立投票表单版本';
COMMENT ON COLUMN fn_workflow_vote_form.FormSchemaHash IS '固定表单架构摘要';
COMMENT ON TABLE fn_workflow_vote_form IS '工作流发布版本固定的独立投票表单绑定';
COMMENT ON COLUMN fn_workflow_vote_view.Id IS '个人待办标识';
COMMENT ON COLUMN fn_workflow_vote_view.BallotId IS '所属固定个人票据';
COMMENT ON COLUMN fn_workflow_vote_view.InstanceId IS '所属实例标识';
COMMENT ON COLUMN fn_workflow_vote_view.InputJson IS '该次投票待办的个人初始输入';
COMMENT ON COLUMN fn_workflow_vote_view.InputRevision IS '个人输入修订';
COMMENT ON COLUMN fn_workflow_vote_view.OutputJson IS '本人最终提交内容';
COMMENT ON COLUMN fn_workflow_vote_view.OutputRevision IS '本人最终提交修订';
COMMENT ON TABLE fn_workflow_vote_view IS '工作流每次投票待办保留的个人表单输入输出';
INSERT INTO fn_cryptography_key (Id, KeyKey, DisplayName, Description, Algorithm, Purpose, PublicKeyHex, PublicKeyFingerprint, Status, SortOrder, CreatedAtUtc, UpdatedAtUtc) VALUES (HEXTORAW('01956000000170008000000000000002'),'host-integration-signing','Host 集成载荷签名密钥','用于受控 SM2 签名/验签首个场景的 Host 级示例密钥；私钥仅通过部署配置注入。','sm2','integration-payload-signature','a17ff2e8117499f878cb5b81390a1f9c11384a32545463f577c674a3e233fd9b216dc58485160d62648e505b8e77d1bca31c79dfd7609caf28666d1b0454d90e','6dc3bfe99bbafa5ddafa8a4c47536c2e42d9ccc5548d417d221f2d3f952737e2','active',10,CURRENT_TIMESTAMP,NULL);
INSERT INTO fn_document_category_guard (Id, Version) VALUES (HEXTORAW('019A1900000070008000000000000001'),1);
INSERT INTO fn_document_taxonomy_write_guard (Id, TenantId) VALUES (HEXTORAW('01A12EF8D3607D8991F67E58DDBFCD73'),NULL);
INSERT INTO fn_document_taxonomy_write_guard (Id, TenantId) VALUES (HEXTORAW('01A12EF8D36C78D9B24B93AA39BE0747'),NULL);
INSERT INTO fn_identity_registration_policy (Id, IsPublicRegistrationEnabled, RegistrationMode, UpdatedAtUtc, Version) VALUES (HEXTORAW('00000000000040008000000000000001'),0,1,CURRENT_TIMESTAMP,1);
INSERT INTO fn_messaging_cdc_heartbeat (Id, UpdatedAtUtc) VALUES (HEXTORAW('01941F297C0070008000000000000001'),CURRENT_TIMESTAMP);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.organization.unit.changed',1,'organization.unit-changed.v1',0,0,HEXTORAW('01989ABCDEF070008000000000000001'),CURRENT_TIMESTAMP,NULL,NULL,'Initial legacy ownership baseline',NULL,NULL,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.cancelled',1,'workflow.collaboration.cancelled.v1',0,0,HEXTORAW('01989ABCDEF070008000000000000001'),CURRENT_TIMESTAMP,NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.completed',1,'workflow.collaboration.completed.v1',0,0,HEXTORAW('01989ABCDEF070008000000000000001'),CURRENT_TIMESTAMP,NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.created',1,'workflow.collaboration.created.v1',0,0,HEXTORAW('01989ABCDEF070008000000000000001'),CURRENT_TIMESTAMP,NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,0,NULL,NULL,NULL);
INSERT INTO fn_messaging_stream_ownership (MessageType, SchemaVersion, TopicCode, CurrentOwner, PreviousOwner, CutoffEventId, CutoffOccurredAtUtc, CdcSourcePositionJson, OperatorUserId, Reason, RollbackBoundaryEventId, RollbackOccurredAtUtc, CreatedAtUtc, UpdatedAtUtc, RollbackState, RollbackGeneration, RollbackPreparedAtUtc, CdcKafkaBindingJson) VALUES ('fullnet.workflow.collaboration.requested',1,'workflow.collaboration.requested.v1',0,0,HEXTORAW('01989ABCDEF070008000000000000001'),CURRENT_TIMESTAMP,NULL,NULL,'Workflow collaboration Legacy baseline',NULL,NULL,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,0,NULL,NULL,NULL);
INSERT INTO fn_mqtt_client (Id, ClientKey, DisplayName, Description, TenantId, IsEnabled, SortOrder, CreatedAtUtc, UpdatedAtUtc) VALUES (HEXTORAW('01956000000170008000000000000001'),'host-control-plane','Host 控制面客户端','用于受控发布场景验证的 Host 级 MQTT 客户端登记项。',NULL,1,10,CURRENT_TIMESTAMP,NULL);
INSERT INTO fn_ocr_provider_config (Id, ProviderKey, Name, BaseUrl, ApiKeyProtected, IsEnabled, LastTestedAtUtc, LastTestStatusKey, LastTestMessage, CreatedAtUtc, UpdatedAtUtc, Version) VALUES (HEXTORAW('018FCD80000070008000000000000080'),'paddle_ocr_id_card','PaddleOCR 身份证识别','http://localhost:8080',NULL,0,NULL,NULL,NULL,CURRENT_TIMESTAMP,NULL,1);
INSERT INTO fn_pre_v1_naming_contract_state (Id, SchemaMode, DestructiveDdlApprovalId, UpdatedAtUtc) VALUES (1,'Contracted','initial-baseline',CURRENT_TIMESTAMP);
INSERT INTO fn_tenancy_lifecycle_guard (Id, Version) VALUES (HEXTORAW('019A490651A070008000000000000001'),1);
INSERT INTO fn_tenancy_settings (Id, EntitlementEnforcementPhase, UpdatedAtUtc, Version) VALUES (HEXTORAW('00000000000040008000000000000010'),'Compatibility',CURRENT_TIMESTAMP,1);
INSERT INTO fn_uuid_contract_state (Id, SchemaMode, DestructiveDdlApprovalId, UpdatedAtUtc) VALUES (1,'Binary16','initial-baseline',CURRENT_TIMESTAMP);
