// 此文件由 OpenAPI 快照确定性生成，禁止手工修改。
// 内容：OpenAPI 数据模型。

export interface AcceptWorkflowCollaborationGrantRequest {
  readonly acceptance: JsonElement;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
}

export interface AccessHostDocumentShareRequest {
  readonly accessTypeKey?: null | string;
  readonly password?: null | string;
  readonly previewGrant?: null | string;
  readonly requestKey?: string;
}

export interface AccessLogCursorPageResponse {
  readonly hasMore: boolean;
  readonly items: Array<AccessLogResponse>;
  readonly nextCursor: null | string;
}

export interface AccessLogResponse {
  readonly clientIpFingerprint: null | string;
  readonly durationMs: number;
  readonly httpMethod: string;
  readonly id: string;
  readonly isAuthenticated: boolean;
  readonly occurredAtUtc: string;
  readonly requestPath: string;
  readonly statusCode: number;
  readonly tenantId: null | string;
  readonly traceId: null | string;
  readonly userId: null | string;
}

export interface ActWorkflowTodoRequest {
  readonly comment: null | string;
  readonly expectedFormRevision: number;
  readonly expectedRevision: number;
  readonly fieldPatch: JsonElement;
  readonly idempotencyKey: string;
  readonly signatureFileId?: null | string;
}

export interface AddHostDocumentVersionRequest {
  readonly changeDescription: null | string;
  readonly fileId: string;
  readonly requestKey: string;
}

export interface AdministrativeRegionChildResponse {
  readonly code: string;
  readonly displayOrder: number;
  readonly hasChildren: boolean;
  readonly id: string;
  readonly level: number;
  readonly name: string;
  readonly parentId: null | string;
}

export interface AdministrativeRegionDatasetManifestResponse {
  readonly appliedAtUtc: string;
  readonly appliedByUserId: string;
  readonly datasetKey: string;
  readonly datasetVersion: string;
  readonly id: string;
  readonly recordCount: number;
  readonly sourceDigest: string;
}

export interface AdministrativeRegionResponse {
  readonly cityCode: null | string;
  readonly code: string;
  readonly createdAtUtc: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly latitude: null | number | string;
  readonly level: number;
  readonly longitude: null | number | string;
  readonly mergerName: null | string;
  readonly name: string;
  readonly parentId: null | string;
  readonly pinYin: null | string;
  readonly regionType: null | string;
  readonly remark: null | string;
  readonly shortName: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
  readonly zipCode: null | string;
}

export interface AdministrativeRegionTreeNodeResponse {
  readonly children: Array<AdministrativeRegionTreeNodeResponse>;
  readonly code: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly level: number;
  readonly name: string;
  readonly parentId: null | string;
}

export interface AdmitAiFeedbackEvaluationRequest {
  readonly candidateToken: string;
  readonly confirmManualRedaction: boolean;
}

export interface AiAgentApprovalResponse {
  readonly actionSummary: string;
  readonly argumentsHash: string;
  readonly changeSummary: string;
  readonly consumedAtUtc: null | string;
  readonly costCeiling: null | number | string;
  readonly createdAtUtc: string;
  readonly currency: null | string;
  readonly decisionKey: string;
  readonly expiresAtUtc: string;
  readonly id: string;
  readonly operationId: string;
  readonly runId: string;
  readonly scopeSummary: string;
  readonly targetSummary: string;
  readonly toolName: string;
  readonly toolVersion: number;
  readonly version: number;
}

export interface AiAgentDelegationResponse {
  readonly createdAtUtc: string;
  readonly expiresAtUtc: string;
  readonly granteeUserId: string;
  readonly grantorUserId: string;
  readonly id: string;
  readonly permissionCode: null | string;
  readonly revokedAtUtc: null | string;
  readonly toolName: null | string;
  readonly version: number;
}

export interface AiAgentReconciliationResponse {
  readonly cachedInputTokens: null | number;
  readonly canReconcile: boolean;
  readonly inputTokens: null | number;
  readonly outputTokens: null | number;
  readonly quotaMonthKey: string;
  readonly reservedTokens: number;
  readonly runId: string;
  readonly statusKey: string;
  readonly usageStatus: string;
  readonly version: number;
}

export interface AiAgentRunResponse {
  readonly createdAtUtc: string;
  readonly deadlineAtUtc: string;
  readonly definitionKey: string;
  readonly definitionVersion: number;
  readonly id: string;
  readonly statusKey: string;
  readonly updatedAtUtc: string;
}

export interface AiAgentToolCallListItem {
  readonly actorUserId: string;
  readonly approvalId: null | string;
  readonly argumentsHash: null | string;
  readonly createdAtUtc: string;
  readonly durationMs: null | number;
  readonly errorCode: null | string;
  readonly id: string;
  readonly inputSummary: string;
  readonly outputSummary: null | string;
  readonly permissionCode: string;
  readonly runId: null | string;
  readonly statusKey: string;
  readonly tenantId: null | string;
  readonly toolName: string;
  readonly traceId: null | string;
}

export interface AiAgentToolCatalogItem {
  readonly description: string;
  readonly displayName: string;
  readonly inputSchemaJson: string;
  readonly isEnabled: boolean;
  readonly mcpExposureKey: string;
  readonly outputSchemaJson: string;
  readonly permissionCode: string;
  readonly sideEffectKey: string;
  readonly toolName: string;
}

export interface AiAgentWorkflowProposalResponse {
  readonly argumentsJson: string;
  readonly currentTitle: string;
  readonly operationId: string;
  readonly proposedTitle: string;
  readonly runId: string;
  readonly targetChatSessionId: string;
  readonly targetVersion: number;
  readonly toolName: string;
  readonly toolVersion: number;
}

export interface AiChatMessageResponse {
  readonly citations?: Array<AiKnowledgeCitationResponse>;
  readonly completionTokens: null | number;
  readonly content: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isKnowledgeAnswer?: boolean;
  readonly knowledgeUnavailableCode?: null | string;
  readonly personalScheduleCitations?: Array<AiPersonalScheduleCitationResponse>;
  readonly promptTokens: null | number;
  readonly roleKey: string;
  readonly sessionId: string;
  readonly statusKey: string;
}

export interface AiChatSessionListItem {
  readonly createdAtUtc: string;
  readonly id: string;
  readonly lastMessageAtUtc: null | string;
  readonly messageCount: number;
  readonly modelConfigId: string;
  readonly modelName: string;
  readonly ownerUserId: string;
  readonly tenantId: null | string;
  readonly title: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface AiChatSessionResponse {
  readonly createdAtUtc: string;
  readonly hasOlderMessages?: boolean;
  readonly id: string;
  readonly isGenerating: boolean;
  readonly messages: Array<AiChatMessageResponse>;
  readonly modelConfigId: string;
  readonly modelName: string;
  readonly ownerUserId: string;
  readonly tenantId: null | string;
  readonly title: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface AiFeedbackEvaluationAdmission {
  readonly admittedAtUtc: string;
  readonly caseKey: string;
  readonly formatVersion: number;
  readonly sample: AiFeedbackEvaluationSample;
  readonly sampleHash: string;
}

export interface AiFeedbackEvaluationCandidate {
  readonly candidateToken: string;
  readonly expiresAtUtc: string;
  readonly sampleHash: string;
}

export interface AiFeedbackEvaluationSample {
  readonly evidence: string;
  readonly expectedAnswer: string;
  readonly languageTag: string;
  readonly question: string;
  readonly shouldRefuse: boolean;
}

export interface AiKnowledgeAnswerFeedbackExportCell {
  readonly citationCount: number;
  readonly feedbackCount: number;
  readonly ratingKey: string;
  readonly reasonKey: string;
}

export interface AiKnowledgeAnswerFeedbackExportResponse {
  readonly cells: Array<AiKnowledgeAnswerFeedbackExportCell>;
  readonly isPartial: boolean;
  readonly policyVersion: string;
}

export interface AiKnowledgeAnswerFeedbackResponse {
  readonly citationIds: Array<string>;
  readonly id: string;
  readonly messageId: string;
  readonly ratingKey: null | string;
  readonly reasonKey: null | string;
  readonly statusKey: string;
  readonly updatedAtUtc: string;
  readonly version: number;
}

export interface AiKnowledgeAnswerFeedbackReviewItem {
  readonly citationCount: number;
  readonly feedbackId: string;
  readonly feedbackVersion: number;
  readonly ratingKey: string;
  readonly reasonKey: string;
  readonly reviewStateKey: string;
  readonly reviewVersion: number;
}

export interface AiKnowledgeAnswerFeedbackReviewPage {
  readonly items: Array<AiKnowledgeAnswerFeedbackReviewItem>;
  readonly nextCursor: null | string;
}

export interface AiKnowledgeAnswerFeedbackStateResponse {
  readonly messageId: string;
  readonly statusKey: string;
  readonly version: number;
}

export interface AiKnowledgeBaseResponse {
  readonly createdAtUtc: string;
  readonly dataClassification: string;
  readonly description: null | string;
  readonly embeddingModelConfigId: null | string;
  readonly embeddingModelVersion: null | number;
  readonly generationModelConfigId: null | string;
  readonly generationModelVersion: null | number;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface AiKnowledgeCitationResponse {
  readonly correction?: null | AiKnowledgeCorrectionCitationResponse;
  readonly documentId: string;
  readonly docxLocation?: null | AiKnowledgeDocxLocationResponse;
  readonly faqSource?: null | AiKnowledgeFaqCitationResponse;
  readonly id: string;
  readonly length: null | number;
  readonly offset: null | number;
  readonly pageNumber: null | number;
  readonly sequence: number;
  readonly sourceLocation?: null | AiKnowledgeSourceLocationResponse;
  readonly versionId: string;
}

export interface AiKnowledgeCorrectionBlockResponse {
  readonly excluded: boolean;
  readonly id: string;
  readonly parts: Array<AiKnowledgeCorrectionPartResponse>;
  readonly separator: string;
}

export interface AiKnowledgeCorrectionCitationResponse {
  readonly revisionId: string;
  readonly spans: Array<AiKnowledgeCorrectionSpanResponse>;
  readonly textLength: number;
}

export interface AiKnowledgeCorrectionEditOperation {
  readonly blockId: string;
  readonly excluded: null | boolean;
  readonly kind: string;
  readonly offset: null | number;
  readonly partId: null | string;
  readonly text: null | string;
}

export interface AiKnowledgeCorrectionEditRequest {
  readonly expected: AiKnowledgeCorrectionHeadRequest;
  readonly operation: AiKnowledgeCorrectionEditOperation;
  readonly reason: string;
  readonly requestKey: string;
}

export interface AiKnowledgeCorrectionHeadRequest {
  readonly documentVersion: number;
  readonly headVersion: number;
  readonly payloadHash: string;
  readonly revisionId: null | string;
  readonly sourceHash: string;
  readonly sourceId: string;
}

export interface AiKnowledgeCorrectionPartResponse {
  readonly anchorId: null | string;
  readonly contentKind: string;
  readonly id: string;
  readonly originalText: null | string;
  readonly prefix: string;
  readonly sourceLength: null | number;
  readonly sourceLocation: null | AiKnowledgeSourceLocationResponse;
  readonly sourceOffset: null | number;
  readonly text: string;
}

export interface AiKnowledgeCorrectionPreparationResponse {
  readonly attemptCount: number;
  readonly createdAtUtc: string;
  readonly documentVersion: number;
  readonly failureCode: null | string;
  readonly id: string;
  readonly sourceId: null | string;
  readonly state: string;
  readonly updatedAtUtc: string;
  readonly versionId: string;
}

export interface AiKnowledgeCorrectionPrepareRequest {
  readonly documentVersion: number;
  readonly requestKey: string;
}

export interface AiKnowledgeCorrectionRestoreRequest {
  readonly expected: AiKnowledgeCorrectionHeadRequest;
  readonly reason: string;
  readonly requestKey: string;
  readonly targetRevisionId: null | string;
  readonly targetSourceId: string;
}

export interface AiKnowledgeCorrectionRevisionPageResponse {
  readonly items: Array<AiKnowledgeCorrectionRevisionResponse>;
  readonly nextHeadVersion: null | number;
}

export interface AiKnowledgeCorrectionRevisionResponse {
  readonly createdAtUtc: string;
  readonly documentVersion: number;
  readonly headVersion: number;
  readonly id: string;
  readonly parentId: null | string;
  readonly payloadHash: string;
  readonly reason: string;
  readonly sourceId: string;
  readonly versionId: string;
}

export interface AiKnowledgeCorrectionSpanResponse {
  readonly contentKind: string;
  readonly sourceLength: null | number;
  readonly sourceLocation: null | AiKnowledgeSourceLocationResponse;
  readonly sourceOffset: null | number;
  readonly textLength: number;
  readonly textOffset: number;
}

export interface AiKnowledgeCorrectionWorkspaceResponse {
  readonly block: AiKnowledgeCorrectionBlockResponse;
  readonly blockIndex: number;
  readonly contentType: string;
  readonly documentVersion: number;
  readonly headVersion: number;
  readonly isSourceView: boolean;
  readonly originalFileName: string;
  readonly parserRuntimeId: string;
  readonly payloadHash: string;
  readonly revisionId: null | string;
  readonly sourceHash: string;
  readonly sourceId: string;
  readonly totalBlocks: number;
  readonly versionId: string;
}

export interface AiKnowledgeDirectoryItemResult {
  readonly documentId: string;
  readonly errorCode: null | string;
  readonly requestKey: string;
  readonly succeeded: boolean;
  readonly version: null | number;
}

export interface AiKnowledgeDirectoryResponse {
  readonly candidateVersionId: null | string;
  readonly documentVersion: number;
  readonly folderId: null | string;
  readonly headVersion: number;
  readonly id: string;
  readonly pendingPublicationId: null | string;
  readonly publicationId: null | string;
  readonly publicationState: string;
  readonly responsibleUserId: null | string;
  readonly tags: Array<string>;
  readonly title: string;
  readonly version: number;
}

export interface AiKnowledgeDocumentMembersResponse {
  readonly documentId: string;
  readonly userIds: Array<string>;
  readonly version: number;
}

export interface AiKnowledgeDocumentResponse {
  readonly createdAtUtc: string;
  readonly description: null | string;
  readonly id: string;
  readonly knowledgeBaseId: string;
  readonly status: string;
  readonly title: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface AiKnowledgeDocxLocationResponse {
  readonly blockSequence: number;
  readonly cellNumber: null | number;
  readonly paragraphNumber: number;
  readonly rowNumber: null | number;
  readonly tableNumber: null | number;
}

export interface AiKnowledgeEvaluationCase {
  readonly id: string;
  readonly independentBasis: null | string;
  readonly sample: AiFeedbackEvaluationSample;
  readonly sourceKey: null | string;
}

export interface AiKnowledgeEvaluationCaseInput {
  readonly feedbackCandidateToken: null | string;
  readonly id: null | string;
  readonly independentBasis: null | string;
  readonly sample: AiFeedbackEvaluationSample;
}

export interface AiKnowledgeEvaluationCaseResult {
  readonly baseline: null | AiKnowledgeSearchComparisonRanking;
  readonly candidate: null | AiKnowledgeSearchComparisonRanking;
  readonly case: AiKnowledgeEvaluationCaseState;
  readonly effectiveQuery?: null | string;
  readonly financeState: string;
  readonly measurementProtocol: string;
  readonly operations: null | Array<AiKnowledgeEvaluationOperation>;
  readonly refinementRefused: null | boolean;
  readonly sample: AiFeedbackEvaluationSample;
}

export interface AiKnowledgeEvaluationCaseState {
  readonly baselineSupportsReference: null | boolean;
  readonly candidateSupportsReference: null | boolean;
  readonly durationMs: null | number | string;
  readonly finishedAtUtc: null | string;
  readonly id: string;
  readonly reasonCode: null | string;
  readonly sampleId: string;
  readonly sequence: number;
  readonly startedAtUtc: null | string;
  readonly state: string;
  readonly version: number;
}

export interface AiKnowledgeEvaluationEntry {
  readonly createdAtUtc: string;
  readonly id: string;
  readonly revisionId: string;
  readonly version: number;
}

export interface AiKnowledgeEvaluationEntryPage {
  readonly items: Array<AiKnowledgeEvaluationEntry>;
  readonly nextAfterId: null | string;
}

export interface AiKnowledgeEvaluationModel {
  readonly destinationHash: string;
  readonly id: string;
  readonly purpose: string;
  readonly version: number;
}

export interface AiKnowledgeEvaluationMutation {
  readonly deliveryState: string;
  readonly replayed: boolean;
  readonly savedRevisionId: string;
  readonly workspace: null | AiKnowledgeEvaluationWorkspace;
}

export interface AiKnowledgeEvaluationOperation {
  readonly currency: null | string;
  readonly id: string;
  readonly month: string;
  readonly priceVersionId: null | string;
  readonly recordedCost: null | string;
  readonly reservedCost: null | string;
  readonly stage: string;
  readonly state: string;
  readonly usageStatus: string;
}

export interface AiKnowledgeEvaluationPage {
  readonly items: Array<AiKnowledgeEvaluationWorkspace>;
  readonly nextAfterId: null | string;
}

export interface AiKnowledgeEvaluationPreparedFeedback {
  readonly expiresAtUtc: string;
  readonly persistenceToken: string;
  readonly sampleHash: string;
  readonly sourceHash: string;
}

export interface AiKnowledgeEvaluationRevision {
  readonly cases: Array<AiKnowledgeEvaluationCase>;
  readonly contentHash: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly name: string;
  readonly number: number;
  readonly restoredFromRevisionId: null | string;
  readonly sourceCount: number;
  readonly sourceHash: string;
  readonly state: string;
}

export interface AiKnowledgeEvaluationRun {
  readonly cases: Array<AiKnowledgeEvaluationCaseState>;
  readonly createdAtUtc: string;
  readonly failed: number;
  readonly id: string;
  readonly knowledgeBaseId: string;
  readonly meanDurationMs: null | number | string;
  readonly measured: number;
  readonly notRun: number;
  readonly p95DurationMs: null | number | string;
  readonly running: number;
  readonly setRevisionId: string;
  readonly skipped: number;
  readonly state: string;
  readonly strategyId: string;
  readonly strategyRevisionId: string;
  readonly succeeded: number;
  readonly total: number;
  readonly unknown: number;
  readonly version: number;
}

export interface AiKnowledgeEvaluationRunAdmission {
  readonly budgetPolicy: string;
  readonly caseCount: number;
  readonly digest: string;
  readonly maximumModelCalls: number;
  readonly measurementProtocol: string;
  readonly setRevisionId: string;
  readonly strategyId: string;
  readonly strategyRevisionId: string;
  readonly strategyVersion: number;
}

export interface AiKnowledgeEvaluationStrategy {
  readonly baseline: string;
  readonly candidate: string;
  readonly createdAtUtc: string;
  readonly definitionHash: string;
  readonly embeddingModel: AiKnowledgeEvaluationModel;
  readonly id: string;
  readonly knowledgeBaseId: string;
  readonly name: string;
  readonly processingModel: null | AiKnowledgeEvaluationModel;
  readonly protocol: string;
  readonly revisionId: string;
  readonly setApprovalId: string;
  readonly setContentHash: string;
  readonly setId: string;
  readonly setRevisionId: string;
  readonly setSourceHash: string;
  readonly setVersion: number;
  readonly sources: Array<AiKnowledgeSearchSource>;
  readonly version: number;
}

export interface AiKnowledgeEvaluationWorkspace {
  readonly approvalId: null | string;
  readonly approvalState: string;
  readonly canIndependentlyApprove: boolean;
  readonly id: string;
  readonly knowledgeBaseId: string;
  readonly revision: AiKnowledgeEvaluationRevision;
  readonly version: number;
}

export interface AiKnowledgeFaqCitationResponse {
  readonly embeddingModelConfigId: string;
  readonly embeddingModelVersion: number;
  readonly source: AiKnowledgeSearchSource;
}

export interface AiKnowledgeFaqContent {
  readonly aliases: Array<string>;
  readonly answer: string;
  readonly category: string;
  readonly expiresAtUtc: null | string;
  readonly question: string;
  readonly validFromUtc: null | string;
}

export interface AiKnowledgeFaqDocumentSelection {
  readonly embeddingModelConfigId: string;
  readonly embeddingModelVersion: number;
  readonly personalSchedules?: null | Array<AiPersonalScheduleSourceSelection>;
  readonly sources: Array<AiKnowledgeSearchSource>;
}

export interface AiKnowledgeFaqDraftMutation {
  readonly replayed: boolean;
  readonly savedRevisionId: string;
  readonly workspace: AiKnowledgeFaqDraftWorkspace;
}

export interface AiKnowledgeFaqDraftPage {
  readonly items: Array<AiKnowledgeFaqDraftWorkspace>;
  readonly nextAfterId: null | string;
}

export interface AiKnowledgeFaqDraftRevision {
  readonly content: AiKnowledgeFaqContent;
  readonly contentHash: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly number: number;
  readonly restoredFromRevisionId: null | string;
}

export interface AiKnowledgeFaqDraftRevisionPage {
  readonly items: Array<AiKnowledgeFaqDraftRevision>;
  readonly nextAfterId: null | string;
}

export interface AiKnowledgeFaqDraftWorkspace {
  readonly basis: null | string;
  readonly feedback?: null | AiKnowledgeFaqFeedbackSource;
  readonly graph?: null | AiKnowledgeFaqSourceGraph;
  readonly headVersion: number;
  readonly id: string;
  readonly knowledgeBaseId: string;
  readonly origin: string;
  readonly personalSchedules?: null | Array<AiPersonalScheduleSourceSelection>;
  readonly reservedDocumentId: string;
  readonly revision: AiKnowledgeFaqDraftRevision;
  readonly sourceHash: string;
  readonly sources: Array<AiKnowledgeSearchSource>;
  readonly state: string;
}

export interface AiKnowledgeFaqFeedbackDraftInput {
  readonly aliases: Array<string>;
  readonly category: string;
  readonly expiresAtUtc: null | string;
  readonly question: string;
  readonly validFromUtc: null | string;
}

export interface AiKnowledgeFaqFeedbackPreview {
  readonly answer: string;
  readonly digest: string;
  readonly feedback: AiKnowledgeFaqFeedbackSource;
  readonly graph: null | AiKnowledgeFaqSourceGraph;
  readonly personalSchedules?: null | Array<AiPersonalScheduleSourceSelection>;
  readonly sourceHash: string;
  readonly sources: Array<AiKnowledgeSearchSource>;
}

export interface AiKnowledgeFaqFeedbackSource {
  readonly answerHash: string;
  readonly feedbackId: string;
  readonly feedbackVersion: number;
  readonly lineageHash: string;
  readonly messageId: string;
  readonly reviewId: string;
  readonly reviewVersion: number;
}

export interface AiKnowledgeFaqImportItemResult {
  readonly faqId: null | string;
  readonly index: number;
  readonly savedRevisionId: null | string;
  readonly status: string;
}

export interface AiKnowledgeFaqImportReport {
  readonly digest: string;
  readonly items: Array<AiKnowledgeFaqImportItemResult>;
}

export interface AiKnowledgeFaqIndexAdmission {
  readonly faqId: string;
  readonly replayed: boolean;
  readonly revisionId: string;
  readonly state: string;
  readonly taskId: string;
  readonly versionId: string;
}

export interface AiKnowledgeFaqLifecycle {
  readonly documentId: string;
  readonly effectiveFromUtc: null | string;
  readonly effectiveToUtc: null | string;
  readonly faqId: string;
  readonly headVersion: number;
  readonly indexState: string;
  readonly pendingPublicationId: null | string;
  readonly publicationId: null | string;
  readonly publicationState: string;
  readonly publicationVersion: number;
  readonly publishedRevisionId: null | string;
  readonly revisionId: string;
  readonly taskId: null | string;
  readonly versionId: null | string;
}

export interface AiKnowledgeFaqPublication {
  readonly basis: null | string;
  readonly content: AiKnowledgeFaqContent;
  readonly current: boolean;
  readonly effectiveFromUtc: string;
  readonly effectiveToUtc: string;
  readonly expectedPublicationVersion: number;
  readonly faqId: string;
  readonly feedback?: null | AiKnowledgeFaqFeedbackSource;
  readonly generationId: string;
  readonly graph?: null | AiKnowledgeFaqSourceGraph;
  readonly id: string;
  readonly origin: string;
  readonly personalSchedules?: null | Array<AiPersonalScheduleSourceSelection>;
  readonly requestedByUserId: string;
  readonly reviewedByUserId: null | string;
  readonly revisionId: string;
  readonly snapshotHash: string;
  readonly sourceHash: string;
  readonly sources: Array<AiKnowledgeSearchSource>;
  readonly state: string;
  readonly version: number;
  readonly versionId: string;
}

export interface AiKnowledgeFaqPublishedContent {
  readonly basis: null | string;
  readonly content: AiKnowledgeFaqContent;
  readonly effectiveFromUtc: string;
  readonly effectiveToUtc: string;
  readonly faqId: string;
  readonly feedback?: null | AiKnowledgeFaqFeedbackSource;
  readonly graph?: null | AiKnowledgeFaqSourceGraph;
  readonly origin: string;
  readonly personalSchedules?: null | Array<AiPersonalScheduleSourceSelection>;
  readonly publicationId: string;
  readonly revisionId: string;
  readonly sourceHash: string;
  readonly sources: Array<AiKnowledgeSearchSource>;
}

export interface AiKnowledgeFaqSourceGraph {
  readonly nodes: Array<AiKnowledgeFaqSourceNode>;
  readonly roots: Array<string>;
}

export interface AiKnowledgeFaqSourceNode {
  readonly parentDocumentIds: Array<string>;
  readonly source: AiKnowledgeSearchSource;
}

export interface AiKnowledgeFaqTransferItem {
  readonly basis: null | string;
  readonly content: AiKnowledgeFaqContent;
  readonly contentHash: string;
  readonly faqId: string;
  readonly feedback?: null | AiKnowledgeFaqFeedbackSource;
  readonly graph?: null | AiKnowledgeFaqSourceGraph;
  readonly headVersion: number;
  readonly knowledgeBaseId: string;
  readonly origin: string;
  readonly personalSchedules?: null | Array<AiPersonalScheduleSourceSelection>;
  readonly revisionId: string;
  readonly sourceHash: string;
  readonly sources: Array<AiKnowledgeSearchSource>;
}

export interface AiKnowledgeFaqTransferPackage {
  readonly format: string;
  readonly items: Array<AiKnowledgeFaqTransferItem>;
}

export interface AiKnowledgeFinanceBucket {
  readonly attribution: string;
  readonly conservativeReservation: null | string;
  readonly currency: null | string;
  readonly knowledgeBaseId: null | string;
  readonly known: number;
  readonly missingCost: number;
  readonly month: string;
  readonly priceVersionId: null | string;
  readonly recordedCost: null | string;
  readonly requests: number;
  readonly reserved: number;
  readonly unknown: number;
}

export interface AiKnowledgeFinanceReport {
  readonly fromUtc: string;
  readonly items: Array<AiKnowledgeFinanceBucket>;
  readonly measurementState: string;
  readonly toUtc: string;
}

export interface AiKnowledgeFolderResponse {
  readonly id: string;
  readonly knowledgeBaseId: string;
  readonly name: string;
  readonly parentId: null | string;
  readonly version: number;
}

export interface AiKnowledgeGridLocationResponse {
  readonly column: number;
  readonly row: number;
  readonly sheetName: string;
  readonly sheetNumber: number;
}

export interface AiKnowledgeImageLocationResponse {
  readonly columnNumber: null | number;
  readonly confidence: number | string;
  readonly frameNumber: number;
  readonly height: number;
  readonly imageHeight: number;
  readonly imageWidth: number;
  readonly parent: null | AiKnowledgeSourceLocationResponse;
  readonly rowNumber: null | number;
  readonly tableNumber: null | number;
  readonly width: number;
  readonly x: number;
  readonly y: number;
}

export interface AiKnowledgeImportResponse {
  readonly createdAtUtc: string;
  readonly documentId: string;
  readonly failureCode: null | string;
  readonly id: string;
  readonly state: string;
  readonly updatedAtUtc: string;
  readonly versionId: string;
}

export interface AiKnowledgeIncrementalRecoveryRequest {
  readonly afterDocumentId?: null | string;
  readonly pageSize?: number;
}

export interface AiKnowledgeIncrementalRecoveryResponse {
  readonly nextDocumentId: null | string;
  readonly scanned: number;
  readonly updated: number;
}

export interface AiKnowledgeIndexChangeItem {
  readonly createdAtUtc: string;
  readonly documentId: string;
  readonly title: string;
  readonly updatedAtUtc: string;
  readonly versionId: string;
  readonly versionNumber: number;
}

export interface AiKnowledgeIndexChangePage {
  readonly items: Array<AiKnowledgeIndexChangeItem>;
  readonly nextDocumentId: null | string;
}

export interface AiKnowledgeIndexEnqueueResponse {
  readonly taskId: string;
  readonly versionId: string;
}

export interface AiKnowledgeIndexGrantResponse {
  readonly admittedDocuments: number;
  readonly documentLimit: number;
  readonly expiresAtUtc: string;
  readonly id: string;
  readonly inputTokenLimitPerDocument: number;
  readonly isRevoked: boolean;
  readonly knowledgeBaseId: string;
  readonly knowledgeBaseVersion: number;
  readonly version: number;
}

export interface AiKnowledgeIndexRebuildRequest {
  readonly clientRequestId: string;
  readonly confirmAdditionalCost: boolean;
  readonly expectedDocumentVersion: number;
  readonly expectedKnowledgeBaseVersion: number;
  readonly expectedTaskId: string;
}

export interface AiKnowledgeIndexReconciliationResponse {
  readonly documentVersion: number;
  readonly knowledgeBaseVersion: number;
  readonly reason: string;
  readonly recoveryAction: string;
  readonly state: string;
  readonly taskId: null | string;
  readonly versionId: string;
}

export interface AiKnowledgeIndexStatusResponse {
  readonly failureCode: null | string;
  readonly state: string;
  readonly taskId: null | string;
  readonly versionId: string;
}

export interface AiKnowledgeMembersResponse {
  readonly knowledgeBaseId: string;
  readonly userIds: Array<string>;
  readonly version: number;
}

export interface AiKnowledgeOperationItem {
  readonly attemptCount: number;
  readonly createdAtUtc: string;
  readonly documentId: string;
  readonly effectiveFromUtc: null | string;
  readonly effectiveToUtc: null | string;
  readonly failureCode: null | string;
  readonly faqId: null | string;
  readonly hasActiveGeneration: boolean;
  readonly knowledgeBaseId: string;
  readonly preparationState: string;
  readonly publicationId: null | string;
  readonly publicationState: string;
  readonly publicationVersionId: null | string;
  readonly reviewState: string;
  readonly sourceKind: string;
  readonly taskId: null | string;
  readonly taskState: string;
  readonly taskUpdatedAtUtc: null | string;
  readonly versionId: string;
  readonly versionNumber: number;
}

export interface AiKnowledgeOperationsPage {
  readonly fromUtc: string;
  readonly items: Array<AiKnowledgeOperationItem>;
  readonly nextAfterId: null | string;
  readonly toUtc: string;
  readonly view: string;
}

export interface AiKnowledgeOrganizationCandidateResponse {
  readonly code: string;
  readonly id: string;
  readonly name: string;
}

export interface AiKnowledgeOrganizationGrantsResponse {
  readonly organizationUnitIds: Array<string>;
  readonly resourceId: string;
  readonly version: number;
}

export interface AiKnowledgePublicationHeadResponse {
  readonly documentId: string;
  readonly publicationId: null | string;
  readonly version: number;
}

export interface AiKnowledgePublicationResponse {
  readonly actorUserId: string;
  readonly createdAtUtc: string;
  readonly documentId: string;
  readonly effectiveFromUtc: string;
  readonly effectiveToUtc: string;
  readonly expectedHeadVersion: number;
  readonly generationId: string;
  readonly id: string;
  readonly policyVersion: number;
  readonly reviewedAtUtc: null | string;
  readonly reviewerUserId: null | string;
  readonly snapshotHash: string;
  readonly stateKey: string;
  readonly version: number;
  readonly versionId: string;
}

export interface AiKnowledgeQualityObservation {
  readonly currentNegativeFeedback: number;
  readonly firstRecordedAtUtc: null | string;
  readonly fromUtc: string;
  readonly historicalCoverage: string;
  readonly knowledgeBaseId: string;
  readonly meanPipelineMs: null | number | string;
  readonly measured: number;
  readonly measurementProtocol: string;
  readonly recordedAnswers: number;
  readonly refused: number;
  readonly toUtc: string;
}

export interface AiKnowledgeRoleCandidateResponse {
  readonly code: string;
  readonly id: string;
  readonly name: string;
}

export interface AiKnowledgeRoleGrantsResponse {
  readonly resourceId: string;
  readonly roleIds: Array<string>;
  readonly version: number;
}

export interface AiKnowledgeSearchAnswerScope {
  readonly documentIds: Array<string>;
  readonly embeddingModelVersion: number;
  readonly sources: Array<AiKnowledgeSearchSource>;
}

export interface AiKnowledgeSearchComparisonRanking {
  readonly hasMore: boolean;
  readonly hits: Array<AiKnowledgeSearchHit>;
  readonly scoreKind: string;
  readonly strategy: string;
}

export interface AiKnowledgeSearchComparisonResponse {
  readonly diagnostics: null | AiKnowledgeSearchDiagnostics;
  readonly keyword: AiKnowledgeSearchComparisonRanking;
  readonly query: string;
  readonly sources: Array<AiKnowledgeSearchSource>;
  readonly strategy: string;
  readonly usage: AiKnowledgeSearchComparisonUsage;
  readonly vector: AiKnowledgeSearchComparisonRanking;
}

export interface AiKnowledgeSearchComparisonUsage {
  readonly operationId: string;
  readonly status: string;
}

export interface AiKnowledgeSearchContextBlock {
  readonly correction: null | AiKnowledgeCorrectionCitationResponse;
  readonly docxLocation: null | AiKnowledgeDocxLocationResponse;
  readonly length: null | number;
  readonly offset: null | number;
  readonly pageNumber: null | number;
  readonly sequence: number;
  readonly sourceLocation: null | AiKnowledgeSourceLocationResponse;
  readonly text: string;
}

export interface AiKnowledgeSearchContextResponse {
  readonly anchorSequence: number;
  readonly blocks: Array<AiKnowledgeSearchContextBlock>;
  readonly documentMetadataVersion: number;
  readonly documentTitle: string;
  readonly hasNextBlocks: boolean;
  readonly hasPreviousBlocks: boolean;
  readonly radius: number;
  readonly source: AiKnowledgeSearchSource;
  readonly strategy: string;
}

export interface AiKnowledgeSearchDiagnostics {
  readonly candidateCount: number;
  readonly scoreKind: string;
  readonly sourceCount: number;
}

export interface AiKnowledgeSearchHit {
  readonly correction: null | AiKnowledgeCorrectionCitationResponse;
  readonly documentMetadataVersion: number;
  readonly documentTitle: string;
  readonly docxLocation: null | AiKnowledgeDocxLocationResponse;
  readonly length: null | number;
  readonly offset: null | number;
  readonly pageNumber: null | number;
  readonly score: number | string;
  readonly sequence: number;
  readonly source: AiKnowledgeSearchSource;
  readonly sourceLocation: null | AiKnowledgeSourceLocationResponse;
  readonly text: string;
}

export interface AiKnowledgeSearchRefinementOperation {
  readonly operationId: string;
  readonly stage: string;
  readonly status: string;
}

export interface AiKnowledgeSearchRefinementResponse {
  readonly diagnostics: null | AiKnowledgeSearchDiagnostics;
  readonly effectiveQuery: string;
  readonly mode: string;
  readonly operations: Array<AiKnowledgeSearchRefinementOperation>;
  readonly originalKeyword: AiKnowledgeSearchComparisonRanking;
  readonly originalVector: AiKnowledgeSearchComparisonRanking;
  readonly processingModelConfigId: string;
  readonly processingModelVersion: number;
  readonly query: string;
  readonly refusedStage: null | string;
  readonly rerankCandidateCount: null | number;
  readonly reranked: null | AiKnowledgeSearchComparisonRanking;
  readonly rewrittenKeyword: null | AiKnowledgeSearchComparisonRanking;
  readonly rewrittenVector: null | AiKnowledgeSearchComparisonRanking;
  readonly sources: Array<AiKnowledgeSearchSource>;
  readonly strategy: string;
}

export interface AiKnowledgeSearchRelation {
  readonly childLocation: AiKnowledgeSourceLocationResponse;
  readonly childSequence: number;
  readonly parentLocation: AiKnowledgeSourceLocationResponse;
  readonly parentSequence: null | number;
}

export interface AiKnowledgeSearchRelationsResponse {
  readonly anchorSequence: number;
  readonly blocks: Array<AiKnowledgeSearchContextBlock>;
  readonly documentMetadataVersion: number;
  readonly documentTitle: string;
  readonly relations: Array<AiKnowledgeSearchRelation>;
  readonly relationState: string;
  readonly source: AiKnowledgeSearchSource;
  readonly strategy: string;
}

export interface AiKnowledgeSearchResponse {
  readonly diagnostics: null | AiKnowledgeSearchDiagnostics;
  readonly hits: Array<AiKnowledgeSearchHit>;
  readonly sources: Array<AiKnowledgeSearchSource>;
  readonly strategy: string;
  readonly totalMatches: number;
}

export interface AiKnowledgeSearchSource {
  readonly documentId: string;
  readonly documentVersion: number;
  readonly faqId?: null | string;
  readonly faqRevisionId?: null | string;
  readonly generationId: string;
  readonly knowledgeBaseId: string;
  readonly knowledgeBaseVersion: number;
  readonly manifestHash: string;
  readonly publicationId: string;
  readonly sourceKind?: string;
  readonly versionId: string;
}

export interface AiKnowledgeSlideLocationResponse {
  readonly columnNumber: null | number;
  readonly columnSpan: number;
  readonly rowNumber: null | number;
  readonly rowSpan: number;
  readonly shapeNumber: number;
  readonly slideNumber: number;
}

export interface AiKnowledgeSourceLocationResponse {
  readonly blockSequence: number;
  readonly cellNumber: null | number;
  readonly grid: null | AiKnowledgeGridLocationResponse;
  readonly htmlPath: null | string;
  readonly image: null | AiKnowledgeImageLocationResponse;
  readonly kind: string;
  readonly pageNumber: null | number;
  readonly paragraphNumber: null | number;
  readonly rowNumber: null | number;
  readonly slide: null | AiKnowledgeSlideLocationResponse;
  readonly tableNumber: null | number;
}

export interface AiKnowledgeVersionResponse {
  readonly contentHash: string;
  readonly contentType: string;
  readonly createdAtUtc: string;
  readonly documentId: string;
  readonly id: string;
  readonly originalFileName: string;
  readonly parsingPolicyKey?: string;
  readonly processingStatus: string;
  readonly sizeBytes: number;
  readonly versionNumber: number;
}

export interface AiMcpRemoteConnectionListItem {
  readonly connectionKey: string;
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly hasServiceToken: boolean;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly maskedEndpointUrl: string;
  readonly updatedAtUtc: string;
  readonly version: number;
}

export interface AiMcpRemoteConnectionResponse {
  readonly connectionKey: string;
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly endpointUrl: string;
  readonly hasServiceToken: boolean;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly oAuthScopesJson: null | string;
  readonly updatedAtUtc: string;
  readonly version: number;
}

export interface AiMcpRemoteDiscoveredToolItem {
  readonly approvalStatusKey: null | string;
  readonly inputSchemaJson: string;
  readonly isApproved: boolean;
  readonly remoteToolName: string;
}

export interface AiMcpRemoteToolApprovalItem {
  readonly approvalStatusKey: string;
  readonly id: string;
  readonly localToolName: string;
  readonly permissionCode: string;
  readonly remoteToolName: string;
  readonly sideEffectKey: string;
  readonly toolVersion: number;
  readonly version: number;
}

export interface AiModelConfigListItem {
  readonly createdAtUtc: string;
  readonly hasApiKey: boolean;
  readonly id: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly lastTestedAtUtc: null | string;
  readonly lastTestMessage: null | string;
  readonly lastTestStatusKey: null | string;
  readonly maskedEndpointBaseUrl: string;
  readonly modelId: string;
  readonly name: string;
  readonly providerKey: string;
  readonly tenantId: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface AiModelConfigResponse {
  readonly createdAtUtc: string;
  readonly endpointBaseUrl: string;
  readonly hasApiKey: boolean;
  readonly id: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly lastTestedAtUtc: null | string;
  readonly lastTestMessage: null | string;
  readonly lastTestStatusKey: null | string;
  readonly modelId: string;
  readonly name: string;
  readonly organizationId: null | string;
  readonly providerKey: string;
  readonly tenantId: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface AiPersonalScheduleCitationResponse {
  readonly id: string;
  readonly kind: string;
  readonly projectionHash: string;
  readonly purpose: string;
  readonly scheduleId: string;
  readonly version: number;
}

export interface AiPersonalScheduleCompletionProposal {
  readonly argumentsJson: string;
  readonly expectedVersion: number;
  readonly operationId: string;
  readonly runId: string;
  readonly scheduleId: string;
  readonly toolName: string;
  readonly toolVersion: number;
}

export interface AiPersonalScheduleCompletionStatus {
  readonly actualVersion: null | number;
  readonly completedAtUtc: null | string;
  readonly expectedVersion: number;
  readonly operationId: string;
  readonly reason: null | string;
  readonly runId: string;
  readonly scheduleId: string;
  readonly state: string;
}

export interface AiPersonalScheduleCompletionTarget {
  readonly id: string;
  readonly version: number;
}

export interface AiPersonalScheduleSource {
  readonly content: string;
  readonly endAtUtc: string;
  readonly id: string;
  readonly kind: string;
  readonly projectionHash: string;
  readonly purpose: string;
  readonly startAtUtc: string;
  readonly status: string;
  readonly version: number;
}

export interface AiPersonalScheduleSourcePreview {
  readonly classification: string;
  readonly sources: Array<AiPersonalScheduleSource>;
}

export interface AiPersonalScheduleSourceSelection {
  readonly id: string;
  readonly projectionHash: string;
  readonly version: number;
}

export interface AiPromptBody {
  readonly execution?: null | AiPromptExecutionBinding;
  readonly inputTokenLimit: number;
  readonly languageTag: string;
  readonly modelConfigId: string;
  readonly outputTokenLimit: number;
  readonly template: string;
}

export interface AiPromptExecutionBinding {
  readonly allowedToolNames: Array<string>;
  readonly definitionDigest: string;
  readonly definitionKey: string;
  readonly definitionVersion: number;
  readonly inputSchemaKey: string;
  readonly outputSchemaKey: string;
  readonly policyVersion: number;
  readonly retrievalStrategyKey: string;
}

export interface AiPromptResponse {
  readonly activeVersionId: null | string;
  readonly epoch: number;
  readonly id: string;
  readonly lastVersion: number;
  readonly name: string;
  readonly revision: number;
}

export interface AiPromptVersionResponse {
  readonly allowedToolNames?: Array<string>;
  readonly body: AiPromptBody;
  readonly bodyHash: string;
  readonly createdAtUtc: string;
  readonly definitionKey?: string;
  readonly definitionVersion?: number;
  readonly id: string;
  readonly inputSchemaKey?: string;
  readonly modelConfigVersion: number;
  readonly modelId: string;
  readonly outputSchemaKey?: string;
  readonly policyVersion?: number;
  readonly promptId: string;
  readonly providerKey: string;
  readonly retrievalStrategyKey?: string;
  readonly version: number;
  readonly wasPublished: boolean;
}

export interface AiTenantQuotaListItem {
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly monthlyRequestLimit: null | number;
  readonly monthlyTokenLimit: null | number;
  readonly quotaMonthKey: string;
  readonly tenantId: string;
  readonly updatedAtUtc: null | string;
  readonly usedRequestsThisMonth: number;
  readonly usedTokensThisMonth: number;
  readonly version: number;
}

export interface AiTenantQuotaResponse {
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly monthlyRequestLimit: null | number;
  readonly monthlyTokenLimit: null | number;
  readonly quotaMonthKey: string;
  readonly tenantId: string;
  readonly updatedAtUtc: null | string;
  readonly usedRequestsThisMonth: number;
  readonly usedTokensThisMonth: number;
  readonly version: number;
}

export interface AppendAiPromptVersionRequest {
  readonly body: AiPromptBody;
  readonly revision: number;
}

export interface ApproveAiMcpRemoteToolRequest {
  readonly permissionCode: string;
  readonly remoteToolName: string;
  readonly sideEffectKey: string;
}

export interface ArchiveInboxMessagesRequest {
  readonly messageIds: Array<string>;
}

export interface AskAiKnowledgeRequest {
  readonly embeddingModelConfigId: string;
  readonly knowledgeBaseIds: Array<string>;
  readonly personalSchedules?: null | Array<AiPersonalScheduleSourceSelection>;
  readonly question: string;
  readonly searchScope?: null | AiKnowledgeSearchAnswerScope;
}

export interface AskAiKnowledgeResponse {
  readonly message: AiChatMessageResponse;
  readonly refused: boolean;
}

export interface AssignHostTenantPackageRequest {
  readonly tenantPackageId: null | string;
  readonly version: number;
}

export interface AssignOrganizationPositionLevelRequest {
  readonly positionLevelId: null | string;
  readonly version: number;
}

export interface AssignOrganizationPositionUnitRequest {
  readonly unitId: null | string;
  readonly version: number;
}

export interface AssignWorkflowPoolRequest {
  readonly assigneeUserId: string;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
}

export interface AuthenticationEventCursorPage {
  readonly items: Array<AuthenticationEventResponse>;
  readonly nextCursor: null | string;
}

export interface AuthenticationEventResponse {
  readonly actorUserId: null | string;
  readonly applicationSessionId: null | string;
  readonly authenticationMethod: null | string;
  readonly centerSessionId: null | string;
  readonly clientId: null | string;
  readonly contextTenantId: null | string;
  readonly eventType: string;
  readonly id: string;
  readonly occurredAtUtc: string;
  readonly resultCode: string;
  readonly sessionId: null | string;
  readonly succeeded: boolean;
  readonly traceId: null | string;
  readonly userId: null | string;
}

export interface AuthorizationTreeActionResponse {
  readonly id: string;
  readonly name: string;
  readonly order: number;
  readonly permissionCode: string;
}

export interface AuthorizationTreeModuleResponse {
  readonly id: string;
  readonly order: number;
  readonly pages: Array<AuthorizationTreePageResponse>;
  readonly title: string;
}

export interface AuthorizationTreePageResponse {
  readonly actions: Array<AuthorizationTreeActionResponse>;
  readonly children: Array<AuthorizationTreePageResponse>;
  readonly id: string;
  readonly order: number;
  readonly permissionCode: string;
  readonly title: string;
}

export interface BatchChangeHostJobScheduleStateItem {
  readonly scheduleId: string;
  readonly version: number;
}

export interface BatchChangeHostJobScheduleStateRequest {
  readonly items: Array<BatchChangeHostJobScheduleStateItem>;
}

export interface BatchChangeHostJobScheduleStateResponse {
  readonly results: Array<BatchChangeHostJobScheduleStateResultItem>;
  readonly succeededCount: number;
}

export interface BatchChangeHostJobScheduleStateResultItem {
  readonly errorCode: null | string;
  readonly message: null | string;
  readonly schedule: null | HostJobScheduleResponse;
  readonly scheduleId: string;
  readonly succeeded: boolean;
}

export interface BatchCreateHostDocumentShareItem {
  readonly documentId: string;
  readonly errorCode: null | string;
  readonly message: null | string;
  readonly share: null | HostDocumentShareResponse;
  readonly succeeded: boolean;
}

export interface BatchCreateHostDocumentSharesRequest {
  readonly documentIds: Array<string>;
  readonly maxAccessCount?: null | number;
  readonly password?: null | string;
  readonly requestKey: string;
  readonly validDays: number;
}

export interface BatchCreateHostDocumentSharesResponse {
  readonly results: Array<BatchCreateHostDocumentShareItem>;
  readonly succeededCount: number;
}

export interface BatchDeleteConfigEntriesRequest {
  readonly ids: Array<string>;
}

export interface BatchDeleteHostFileItem {
  readonly errorCode: null | string;
  readonly fileId: string;
  readonly message: null | string;
  readonly succeeded: boolean;
}

export interface BatchDeleteHostFilesRequest {
  readonly fileIds: Array<string>;
}

export interface BatchDeleteHostFilesResponse {
  readonly results: Array<BatchDeleteHostFileItem>;
  readonly succeededCount: number;
}

export interface BatchHostUserIdsRequest {
  readonly userIds: Array<string>;
}

export interface BatchHostUserStatusItem {
  readonly errorCode: null | string;
  readonly message: null | string;
  readonly succeeded: boolean;
  readonly userId: string;
}

export interface BatchHostUserStatusResponse {
  readonly results: Array<BatchHostUserStatusItem>;
  readonly succeededCount: number;
}

export interface BatchUpdateConfigValuesRequest {
  readonly updates: Array<ConfigValueUpdate>;
}

export interface BatchUploadHostFileItem {
  readonly errorCode: null | string;
  readonly file: null | HostFileResponse;
  readonly message: null | string;
  readonly originalFileName: string;
  readonly succeeded: boolean;
}

export interface BatchUploadHostFilesResponse {
  readonly results: Array<BatchUploadHostFileItem>;
  readonly succeededCount: number;
}

export interface BeginTotpEnrollmentResponse {
  readonly otpAuthUri: string;
  readonly sharedSecretBase32: string;
}

export interface CacheInvalidationOperationSummary {
  readonly displayName: string;
  readonly operationKey: string;
  readonly parameters: Array<CacheInvalidationParameterSummary>;
}

export interface CacheInvalidationParameterSummary {
  readonly name: string;
  readonly required: boolean;
  readonly valueType: string;
}

export interface CacheInvalidationRequest {
  readonly operationKey: string;
  readonly parameters: null | Readonly<Record<string, unknown>>;
  readonly scope: null | string;
}

export interface CacheInvalidationResult {
  readonly entryName: string;
  readonly invalidatedTargets: Array<string>;
  readonly operationKey: string;
  readonly scope: string;
}

export interface CachePolicySummary {
  readonly accessKind: string;
  readonly canInvalidate: boolean;
  readonly consistencyClass: string;
  readonly entryName: string;
  readonly failSafeEnabled: boolean;
  readonly failSafeMaxDurationSeconds: null | number | string;
  readonly invalidationOperations: Array<CacheInvalidationOperationSummary>;
  readonly jitterSeconds: null | number | string;
  readonly l1DurationSeconds: null | number;
  readonly l2DurationSeconds: null | number;
  readonly maxSerializedBytes: null | number;
  readonly negativeDurationSeconds: null | number | string;
  readonly ownerModule: string;
  readonly requiresDirectInvalidation: boolean;
  readonly requiresVersionRecheck: boolean;
  readonly runtimeStatus: string;
  readonly snapshotAgeSeconds: null | number | string;
  readonly snapshotMaxAgeSeconds: null | number | string;
}

export interface CancelDataApprovalRequestBody {
  readonly idempotencyKey: string;
}

export interface CancelDocumentPreviewTaskRequest {
  readonly version: number;
}

export interface CancelEnterpriseRequestReportRequest {
  readonly version: string;
}

export interface CancelImportExportTaskRequest {
  readonly version: number;
}

export interface CancelReportingExportTaskRequest {
  readonly version: number;
}

export interface CancelWorkflowInstanceRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: null | string;
}

export interface CancelWorkflowTodoCountersignRequest {
  readonly comment: null | string;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
}

export interface CaptureAiKnowledgeEvaluationStrategy {
  readonly baseline: string;
  readonly candidate: string;
  readonly documentIds: Array<string>;
  readonly embeddingModelConfigId: string;
  readonly embeddingModelVersion: number;
  readonly expectedSources: Array<AiKnowledgeSearchSource>;
  readonly expectedVersion: number;
  readonly name: string;
  readonly processingModelConfigId: null | string;
  readonly processingModelVersion: null | number;
  readonly requestKey: string;
  readonly setApprovalId: string;
  readonly setId: string;
  readonly setRevisionId: string;
  readonly setVersion: number;
}

export interface ChangeDeliveryOwnerRequest {
  readonly eventType: string;
  readonly reason: string;
  readonly schemaVersion: number;
  readonly targetOwner: EventDeliveryOwner;
}

export interface ChangeHostAnnouncementArchiveRequest {
  readonly version: number;
}

export interface ChangeHostDocumentStatusRequest {
  readonly version: number;
}

export interface ChangeHostJobControlRequest {
  readonly dispatchMode: string;
  readonly version: number;
}

export interface ChangeHostJobScheduleStateRequest {
  readonly version: number;
}

export interface ChangeKafkaReplayOperationRequest {
  readonly reason: string;
}

export interface ChangePasswordRequest {
  readonly currentPassword: string;
  readonly newPassword: string;
}

export interface ChangePersonalScheduleRequest {
  readonly version: number;
}

export interface ChangeSerialNumberRuleStatusRequest {
  readonly version: number;
}

export interface ClaimWorkflowPoolRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
}

export interface CloseShadowCaptureRequest {
  readonly reason: string;
}

export interface CloseTenantRequest {
  readonly version: number;
}

export interface CodeGenerationApplyPlanFileResponse {
  readonly afterSha256: null | string;
  readonly beforeSha256: null | string;
  readonly kind: string;
  readonly relativePath: string;
}

export interface CodeGenerationCatalogColumnListResponse {
  readonly columns: Array<CodeGenerationPreviewColumnRequest>;
  readonly skippedColumnNames: Array<string>;
  readonly tableName: string;
}

export interface CodeGenerationCatalogColumnSyncRequest {
  readonly columns: Array<CodeGenerationPreviewColumnRequest>;
  readonly tableName: string;
}

export interface CodeGenerationCatalogColumnSyncResponse {
  readonly addedColumnNames: Array<string>;
  readonly columns: Array<CodeGenerationPreviewColumnRequest>;
  readonly removedColumnNames: Array<string>;
  readonly skippedColumnNames: Array<string>;
  readonly tableName: string;
}

export interface CodeGenerationCatalogMetadataColumnResponse {
  readonly columnName: string;
  readonly columnType: string;
  readonly dataType: string;
  readonly isNullable: boolean;
  readonly maxLength: null | number;
  readonly numericPrecision: null | number;
  readonly numericScale: null | number;
  readonly ordinalPosition: number;
}

export interface CodeGenerationCatalogMetadataResponse {
  readonly columns: Array<CodeGenerationCatalogMetadataColumnResponse>;
  readonly objectKind: string;
  readonly objectName: string;
}

export interface CodeGenerationCatalogMigrationDraftRequest {
  readonly tableName: string;
}

export interface CodeGenerationCatalogMigrationDraftResponse {
  readonly mySqlDraft: string;
  readonly oracleDraft: string;
  readonly postgreSqlDraft: string;
  readonly sqlServerDraft: string;
  readonly tableName: string;
  readonly warnings: Array<string>;
}

export interface CodeGenerationCatalogObjectResponse {
  readonly objectKind: string;
  readonly objectName: string;
}

export interface CodeGenerationCatalogTableResponse {
  readonly tableName: string;
}

export interface CodeGenerationClientRouteTargetRequest {
  readonly layuiControllerExport?: null | string;
  readonly layuiControllerPath?: null | string;
  readonly routePath: string;
  readonly vueComponentPath: string;
  readonly vueRouteName: string;
}

export interface CodeGenerationEntityCapabilitiesRequest {
  readonly deleteMode: string;
  readonly hasCreatedAudit: boolean;
  readonly hasDeletedAudit: boolean;
  readonly hasMutationPolicy?: boolean;
  readonly hasUpdatedAudit: boolean;
  readonly hasVersion: boolean;
  readonly ownershipMode: string;
}

export interface CodeGenerationIntegrationTargetRequest {
  readonly authorizationContributorPath?: null | string;
  readonly clientRoute?: null | CodeGenerationClientRouteTargetRequest;
  readonly compositionCatalogPath: string;
  readonly compositionProjectPath: string;
  readonly layuiRouterPath?: null | string;
  readonly moduleEntryPointPath: string;
  readonly moduleName: string;
  readonly moduleProjectPath: string;
  readonly vueRouterPath: string;
}

export interface CodeGenerationPreviewArtifactResponse {
  readonly content: string;
  readonly kind: string;
  readonly path: string;
  readonly sha256: string;
}

export interface CodeGenerationPreviewColumnRequest {
  readonly clrPropertyName: string;
  readonly databaseName: string;
  readonly isNullable: boolean;
  readonly jsonPropertyName: string;
  readonly maxLength: null | number;
  readonly numericPrecision: null | number;
  readonly numericScale: null | number;
  readonly scalarType: string;
  readonly ui?: null | CodeGenerationPreviewColumnUiRequest;
}

export interface CodeGenerationPreviewColumnUiRequest {
  readonly controlKind: string;
  readonly includeInCreate: boolean;
  readonly includeInImportExport: boolean;
  readonly includeInUpdate: boolean;
  readonly queryable: boolean;
  readonly queryKind: string;
  readonly required: boolean;
  readonly showInList: boolean;
  readonly sortable: boolean;
  readonly unique: boolean;
}

export interface CodeGenerationPreviewRequest {
  readonly apiResourceName: string;
  readonly clrTypeName: string;
  readonly columns: Array<CodeGenerationPreviewColumnRequest>;
  readonly databaseTableName: string;
  readonly dataScope: string;
  readonly entityCapabilities?: null | CodeGenerationEntityCapabilitiesRequest;
  readonly entityKey: string;
  readonly hasVersion?: null | boolean;
  readonly moduleKey: string;
  readonly ownerKey: string;
  readonly permissionResourceName: string;
  readonly relationships?: null | Array<CodeGenerationRelationshipRequest>;
  readonly rootNamespace: string;
  readonly scene?: null | string;
}

export interface CodeGenerationPreviewResponse {
  readonly artifacts: Array<CodeGenerationPreviewArtifactResponse>;
  readonly createPermission?: null | string;
  readonly databaseTableName: string;
  readonly disablePermission?: null | string;
  readonly readPermission: string;
  readonly updatePermission?: null | string;
  readonly writePermission: string;
}

export interface CodeGenerationRelationshipRequest {
  readonly cascadeDelete?: null | boolean;
  readonly compositeKeyColumnNames?: null | Array<string>;
  readonly dependentColumnName: string;
  readonly dependentDataScope: string;
  readonly dependentEntityKey: string;
  readonly dependentSchema?: null | CodeGenerationPreviewRequest;
  readonly principalColumnName: string;
  readonly principalDataScope: string;
  readonly principalEntityKey: string;
  readonly principalSchema?: null | CodeGenerationPreviewRequest;
}

export interface CodeGenerationRunApplyPlanRequest {
  readonly integrationTarget?: null | CodeGenerationIntegrationTargetRequest;
  readonly previewRunId: string;
}

export interface CodeGenerationRunApplyPlanResponse {
  readonly expiresAtUtc: string;
  readonly files: Array<CodeGenerationApplyPlanFileResponse>;
  readonly generatorVersion: string;
  readonly planId: string;
  readonly planSha256: string;
  readonly previewRunId: string;
  readonly workspaceId: string;
  readonly workspaceRevision: number;
}

export interface CodeGenerationRunApplyRequest {
  readonly idempotencyKey: string;
  readonly planId: string;
  readonly planSha256: string;
}

export interface CodeGenerationRunApplyResponse {
  readonly artifactCount: number;
  readonly changedArtifactCount: number;
  readonly commitSha?: null | string;
  readonly manifestSha256: string;
  readonly previewRunId: string;
  readonly publicationStatus?: string;
  readonly runId: string;
}

export interface CodeGenerationRunPreviewRequest {
  readonly schema: null | CodeGenerationPreviewRequest;
  readonly templateId: null | string;
  readonly templateVersion: null | number;
}

export interface CodeGenerationRunPreviewResponse {
  readonly preview: CodeGenerationPreviewResponse;
  readonly runId: string;
}

export interface CodeGenerationRunPublicationResponse {
  readonly commitSha: null | string;
  readonly publicationStatus: string;
  readonly runId: string;
}

export interface CodeGenerationRunResponse {
  readonly artifactCount: number;
  readonly commitSha?: null | string;
  readonly entityKey: null | string;
  readonly errorCode: null | string;
  readonly finishedAtUtc: string;
  readonly id: string;
  readonly manifestSha256: null | string;
  readonly moduleKey: null | string;
  readonly operationKind: string;
  readonly publicationStatus?: string;
  readonly requestedByUserId: string;
  readonly schemaSha256: null | string;
  readonly sourceApplyRunId: null | string;
  readonly startedAtUtc: string;
  readonly status: string;
  readonly templateId: null | string;
  readonly templateVersion: null | number;
}

export interface CodeGenerationRunRollbackChainRequest {
  readonly applyRunIds: Array<string>;
}

export interface CodeGenerationRunRollbackChainResponse {
  readonly rollbacks: Array<CodeGenerationRunRollbackResponse>;
}

export interface CodeGenerationRunRollbackRequest {
  readonly applyRunId: string;
}

export interface CodeGenerationRunRollbackResponse {
  readonly applyRunId: string;
  readonly artifactCount: number;
  readonly changedArtifactCount: number;
  readonly commitSha?: null | string;
  readonly manifestSha256: string;
  readonly publicationStatus?: string;
  readonly runId: string;
}

export interface CodeGenerationTemplateResponse {
  readonly createdAtUtc: string;
  readonly createdByUserId: string;
  readonly description: null | string;
  readonly id: string;
  readonly name: string;
  readonly schema: CodeGenerationPreviewRequest;
  readonly schemaSha256: string;
  readonly updatedAtUtc: null | string;
  readonly updatedByUserId: null | string;
  readonly version: number;
}

export interface CodeGenerationWorkspaceRecoveryRequest {
  readonly operationId: string;
}

export interface CodeGenerationWorkspaceStateResponse {
  readonly lastOperationId: null | string;
  readonly pendingClient: null | string;
  readonly pendingKind: null | string;
  readonly pendingOperationId: null | string;
  readonly phase: string;
  readonly revision: number;
  readonly tipOperationId: null | string;
  readonly workspaceId: string;
}

export interface CompareAiKnowledgeSearchRequest {
  readonly embeddingModelConfigId: string;
  readonly includeDiagnostics: boolean;
  readonly knowledgeBaseIds: Array<string>;
  readonly limit: number;
  readonly query: string;
  readonly searchScope: AiKnowledgeSearchAnswerScope;
}

export interface ConfigEntryResponse {
  readonly configKey: string;
  readonly createdAtUtc: string;
  readonly description: null | string;
  readonly displayName: string;
  readonly displayOrder: number;
  readonly groupName: null | string;
  readonly hasValue: boolean;
  readonly id: string;
  readonly isActive: boolean;
  readonly updatedAtUtc: null | string;
  readonly value: string;
  readonly valueKind: "string" | "boolean" | "integer" | "decimal" | "json" | "secret";
  readonly version: number;
}

export interface ConfigValueUpdate {
  readonly configKey: string;
  readonly value: string;
}

export interface ConfirmOcrIdCardTaskRequest {
  readonly address: null | string;
  readonly birthDate: null | string;
  readonly gender: null | string;
  readonly idNumber: string;
  readonly name: string;
  readonly nation: null | string;
  readonly version: number;
}

export interface ConfirmTotpEnrollmentRequest {
  readonly totpCode: string;
}

export interface ConfirmWorkflowSubprocessRequest {
  readonly assigneeSelections?: null | Readonly<Record<string, unknown>>;
  readonly callId: string;
  readonly definitionVersionId: string;
  readonly expectedRevision: number;
  readonly parentInstanceId: string;
}

export interface ContinueTenantRegistrationRequest {
  readonly version: number;
}

export interface CopyAiKnowledgeEvaluationSet {
  readonly expectedRevisionId: string;
  readonly expectedVersion: number;
  readonly requestKey: string;
}

export interface CopyAiKnowledgeFaqDraft {
  readonly expectedHeadVersion: number;
  readonly expectedRevisionId: string;
  readonly requestKey: string;
}

export interface CopyHostRoleRequest {
  readonly code: string;
  readonly name: string;
}

export interface CountersignWorkflowTodoRequest {
  readonly assigneeUserIds: Array<string>;
  readonly comment: null | string;
  readonly directionKey: string;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
}

export interface CreateAdministrativeRegionRequest {
  readonly cityCode: null | string;
  readonly code: string;
  readonly displayOrder: number;
  readonly latitude: null | number | string;
  readonly level: number;
  readonly longitude: null | number | string;
  readonly mergerName: null | string;
  readonly name: string;
  readonly parentId: null | string;
  readonly pinYin: null | string;
  readonly regionType: null | string;
  readonly remark: null | string;
  readonly shortName: null | string;
  readonly zipCode: null | string;
}

export interface CreateAiAgentApprovalRequest {
  readonly argumentsJson: string;
  readonly operationId: string;
  readonly runId: string;
  readonly toolName: string;
  readonly toolVersion: number;
}

export interface CreateAiAgentApprovalResponse {
  readonly approvalId: string;
}

export interface CreateAiAgentDelegationRequest {
  readonly expiresAtUtc: string;
  readonly granteeUserId: string;
  readonly permissionCode: null | string;
  readonly toolName: null | string;
}

export interface CreateAiAgentDelegationResponse {
  readonly delegationId: string;
}

export interface CreateAiAgentRunRequest {
  readonly clientRequestId: string;
  readonly definitionKey: string;
  readonly inputTokenLimit: number;
  readonly modelConfigId: string;
  readonly outputTokenLimit: number;
  readonly personalScheduleTarget?: null | AiPersonalScheduleCompletionTarget;
  readonly prompt: string;
  readonly promptVersionId?: null | string;
  readonly targetChatSessionId?: null | string;
}

export interface CreateAiAgentRunResponse {
  readonly runId: string;
}

export interface CreateAiChatSessionRequest {
  readonly modelConfigId: string;
  readonly title: null | string;
}

export interface CreateAiKnowledgeBaseRequest {
  readonly description: null | string;
  readonly name: string;
}

export interface CreateAiKnowledgeDocumentRequest {
  readonly description: null | string;
  readonly title: string;
}

export interface CreateAiKnowledgeEvaluationRun {
  readonly admissionDigest: string;
  readonly confirmPaidModelCalls: boolean;
  readonly requestKey: string;
  readonly strategyRevisionId: string;
}

export interface CreateAiKnowledgeFaqDerivedDraft {
  readonly content: AiKnowledgeFaqContent;
  readonly requestKey: string;
  readonly selection: AiKnowledgeFaqDocumentSelection;
}

export interface CreateAiKnowledgeFaqDocumentDraft {
  readonly content: AiKnowledgeFaqContent;
  readonly requestKey: string;
  readonly selection: AiKnowledgeFaqDocumentSelection;
}

export interface CreateAiKnowledgeFaqFeedbackDraft {
  readonly content: AiKnowledgeFaqFeedbackDraftInput;
  readonly digest: string;
  readonly feedbackId: string;
  readonly requestKey: string;
}

export interface CreateAiKnowledgeFaqIndependentDraft {
  readonly basis: string;
  readonly content: AiKnowledgeFaqContent;
  readonly requestKey: string;
}

export interface CreateAiKnowledgeIndexGrantRequest {
  readonly clientRequestId: string;
  readonly confirmPaidDispatch: boolean;
  readonly documentLimit: number;
  readonly expiresAtUtc: string;
  readonly inputTokenLimitPerDocument: number;
  readonly knowledgeBaseVersion: number;
}

export interface CreateAiMcpRemoteConnectionRequest {
  readonly connectionKey: string;
  readonly displayName: string;
  readonly endpointUrl: string;
  readonly oAuthScopesJson: null | string;
  readonly serviceToken: string;
}

export interface CreateAiModelConfigRequest {
  readonly apiKey: null | string;
  readonly endpointBaseUrl: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly modelId: string;
  readonly name: string;
  readonly organizationId: null | string;
  readonly providerKey: string;
  readonly tenantId: null | string;
}

export interface CreateAiPromptRequest {
  readonly body: AiPromptBody;
  readonly clientRequestId: string;
  readonly name: string;
}

export interface CreateCodeGenerationTemplateRequest {
  readonly description: null | string;
  readonly name: string;
  readonly schema: CodeGenerationPreviewRequest;
}

export interface CreateConfigEntryRequest {
  readonly configKey: string;
  readonly description: null | string;
  readonly displayName: string;
  readonly displayOrder: number;
  readonly groupName: null | string;
  readonly value: string;
  readonly valueKind: "string" | "boolean" | "integer" | "decimal" | "json" | "secret";
}

export interface CreateDataApprovalRequestBody {
  readonly idempotencyKey: string;
  readonly proposedChangeJson: string;
  readonly scenarioKey: string;
  readonly targetEntityId: string;
}

export interface CreateDictItemRequest {
  readonly color: null | string;
  readonly displayOrder: number;
  readonly label: string;
  readonly value: string;
}

export interface CreateDictTypeRequest {
  readonly code: string;
  readonly description: null | string;
  readonly displayOrder: number;
  readonly name: string;
}

export interface CreateEnterpriseRequestReportRequest {
  readonly idempotencyKey: string;
  readonly requestVersion: string;
}

export interface CreateEnterpriseRequestRequest {
  readonly applicantUserId: string;
  readonly requestNumber: string;
  readonly status: string;
  readonly title: string;
  readonly totalAmount: string;
}

export interface CreateGoViewProjectRequest {
  readonly canvasJson: null | string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly projectKey: string;
}

export interface CreateHostAnnouncementRequest {
  readonly audienceKind?: null | string;
  readonly content: string;
  readonly kind?: null | string;
  readonly targetOrganizations?: null | Array<HostAnnouncementTargetOrganization>;
  readonly targetUserIds?: null | Array<string>;
  readonly title: string;
}

export interface CreateHostApiKeyRequest {
  readonly displayName: string;
  readonly expiresAtUtc: null | string;
  readonly permissions: Array<string>;
  readonly userId: string;
}

export interface CreateHostApiKeyResponse {
  readonly key: HostApiKeyResponse;
  readonly secret: string;
}

export interface CreateHostDocumentCategoryRequest {
  readonly code: null | string;
  readonly color: null | string;
  readonly description: null | string;
  readonly icon: null | string;
  readonly name: string;
  readonly parentId: null | string;
  readonly sortOrder: number;
}

export interface CreateHostDocumentItemRequest {
  readonly categoryId: null | string;
  readonly description: null | string;
  readonly documentType: HostDocumentType;
  readonly sort: number;
  readonly status: HostDocumentStatus;
  readonly tagIds: null | Array<string>;
  readonly thumbnail: null | string;
  readonly title: string;
}

export interface CreateHostDocumentPreviewTaskRequest {
  readonly documentItemId: string;
  readonly versionId: null | string;
}

export interface CreateHostDocumentShareRequest {
  readonly documentId: string;
  readonly maxAccessCount?: null | number;
  readonly password?: null | string;
  readonly requestKey: string;
  readonly validDays: number;
}

export interface CreateHostDocumentTagRequest {
  readonly code: null | string;
  readonly color: null | string;
  readonly description: null | string;
  readonly icon: null | string;
  readonly isHot?: boolean;
  readonly isRecommended?: boolean;
  readonly name: string;
}

export interface CreateHostFolderRequest {
  readonly displayOrder?: number;
  readonly name: string;
  readonly parentId: null | string;
}

export interface CreateHostJobDefinitionRequest {
  readonly allowConcurrentExecutions?: boolean;
  readonly args: null | HttpJobArgs;
  readonly description: null | string;
  readonly displayName: string;
  readonly executionTimeoutSeconds?: null | number;
  readonly groupName: null | string;
  readonly handlerKind: string;
  readonly jobKey: string;
  readonly maxConcurrentExecutions?: null | number;
  readonly retryCount?: null | number;
  readonly retryDelaySeconds?: null | number;
}

export interface CreateHostJobScheduleRequest {
  readonly args: null | string;
  readonly cronExpression: null | string;
  readonly description?: null | string;
  readonly endTime: null | string;
  readonly jobDefinitionId: string;
  readonly misfirePolicy: string;
  readonly oneTimeAtUtc: null | string;
  readonly policy?: null | JobSchedulePolicy;
  readonly startPaused?: boolean;
  readonly startTime: null | string;
  readonly successorIds?: null | Array<string>;
  readonly timeZoneId: string;
  readonly triggerKind: string;
}

export interface CreateHostMenuRequest {
  readonly caption: string;
  readonly componentKey: string;
  readonly displayOrder: number;
  readonly icon: string;
  readonly isAffix?: boolean;
  readonly isEmbedded?: boolean;
  readonly isHidden?: boolean;
  readonly isKeepAlive?: boolean;
  readonly linkUrl?: null | string;
  readonly menuType?: string;
  readonly parentId: null | string;
  readonly path: string;
  readonly redirect?: null | string;
  readonly remark?: null | string;
  readonly requiredPermission: string;
  readonly routeName: string;
  readonly title: string;
}

export interface CreateHostReleaseNoteRequest {
  readonly content: string;
  readonly title: string;
  readonly versionLabel: string;
}

export interface CreateHostRoleRequest {
  readonly code: string;
  readonly name: string;
}

export interface CreateHostTenantPackageRequest {
  readonly code: string;
  readonly description: null | string;
  readonly name: string;
  readonly requestId?: null | string;
}

export interface CreateHostUserRequest {
  readonly accountType?: null | string;
  readonly displayName: string;
  readonly password: string;
  readonly profile?: null | HostUserProfileWriteRequest;
  readonly username: string;
}

export interface CreateK3CloudConnectionConfigRequest {
  readonly acctId: string;
  readonly baseUrl: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly lcid: number;
  readonly name: string;
  readonly password: string;
  readonly username: string;
}

export interface CreateK3CloudDocumentSyncRequest {
  readonly businessKey: string;
  readonly connectionConfigId: string;
  readonly documentTypeKey: string;
  readonly payloadJson: string;
}

export interface CreateKafkaReplayOperationRequest {
  readonly fromOffset: null | string;
  readonly fromTimestampUtc: null | string;
  readonly maxMessages: number;
  readonly partitions: Array<number>;
  readonly reason: string;
  readonly replayConsumerName: string;
  readonly requestId: string;
  readonly toOffset: null | string;
  readonly topicCode: string;
  readonly toTimestampUtc: null | string;
}

export interface CreateMyRecipientEndpointRequest {
  readonly endpointKindKey: string;
  readonly providerProfileVersionId: string;
  readonly rawValue: string;
}

export interface CreateNotificationBindingRequest {
  readonly bindingKey: string;
  readonly channelKey: string;
  readonly dispatchModeKey: string;
  readonly producerKey: string;
  readonly sceneKey: string;
  readonly targets: Array<NotificationBindingTargetInput>;
}

export interface CreateNotificationProducerSceneRequest {
  readonly allowedChannelKeys: Array<string>;
  readonly emergencyOverrideAllowed: boolean;
  readonly policyCategoryKey: string;
  readonly producerKey: string;
  readonly sceneKey: string;
}

export interface CreateNotificationProviderProfileRequest {
  readonly nonSecretConfig: JsonElement;
  readonly profileKey: string;
  readonly providerTypeKey: string;
  readonly secretReference: null | string;
}

export interface CreateNotificationQuotaPolicyRequest {
  readonly dimensionKey: string;
  readonly dimensionValue: string;
  readonly maxCount: number;
  readonly windowSeconds: number;
}

export interface CreateNotificationTemplateRequest {
  readonly channelKey: string;
  readonly contentCategoryKey: string;
  readonly defaultLocaleTag?: null | string;
  readonly draftBody: NotificationTemplateBody;
  readonly draftSubject: string;
  readonly localeTag?: null | string;
  readonly parameterSchema: NotificationTemplateParameterSchema;
  readonly templateKey: string;
}

export interface CreateOcrIdCardTaskRequest {
  readonly sourceFileId: string;
}

export interface CreateOrganizationPositionLevelRequest {
  readonly code: string;
  readonly displayOrder: number;
  readonly name: string;
}

export interface CreateOrganizationPositionRequest {
  readonly code: string;
  readonly displayOrder: number;
  readonly name: string;
}

export interface CreateOrganizationUnitRequest {
  readonly code: string;
  readonly displayOrder: number;
  readonly name: string;
  readonly parentId: null | string;
}

export interface CreateOrganizationUserPositionRequest {
  readonly isPrimary: boolean;
  readonly personnelTags?: null | Array<string>;
  readonly positionId: string;
  readonly professionalTitle?: null | string;
  readonly userId: string;
}

export interface CreateOrganizationUserUnitRequest {
  readonly isPrimary: boolean;
  readonly unitId: string;
  readonly userId: string;
}

export interface CreatePaidTenantSubscriptionRequest {
  readonly effectiveFromUtc: string;
  readonly idempotencyKey: string;
  readonly offerVersion: number;
  readonly packageId: string;
  readonly renewalOfSubscriptionId?: null | string;
  readonly renewalSourceVersion?: null | number;
}

export interface CreatePaidTenantSubscriptionResponse {
  readonly amountMinor: string;
  readonly currency: string;
  readonly effectiveFromUtc: string;
  readonly effectiveToUtc: string;
  readonly merchantConfigId: string;
  readonly offerVersion: number;
  readonly packageId: string;
  readonly paymentOperationId: string;
  readonly paymentTenantId: string;
  readonly renewalOfSubscriptionId?: null | string;
  readonly renewalSourceVersion?: null | number;
  readonly subject: string;
  readonly subscriptionId: string;
  readonly tenantId: string;
}

export interface CreatePaymentMerchantConfigRequest {
  readonly apiV3Key: null | string;
  readonly appId: string;
  readonly certificateSerialNo: string;
  readonly channelKey: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly merchantId: string;
  readonly name: string;
  readonly notifyUrl: string;
  readonly privateKeyPem: null | string;
  readonly returnUrl: string;
  readonly tenantId: null | string;
}

export interface CreatePaymentOrderRequest {
  readonly amountMinor: string;
  readonly channelKey: null | string;
  readonly currency: string;
  readonly description: null | string;
  readonly idempotencyKey: string;
  readonly merchantConfigId: null | string;
  readonly subject: string;
  readonly tenantId: string;
}

export interface CreatePaymentRefundRequest {
  readonly amountMinor: null | string;
  readonly reason: string;
}

export interface CreatePersonalScheduleRequest {
  readonly content: string;
  readonly endAtUtc: string;
  readonly startAtUtc: string;
}

export interface CreatePrintingTemplateRequest {
  readonly formSchemaKey: string;
  readonly isEnabled: boolean;
  readonly layoutHtml: string;
  readonly name: string;
  readonly templateKey: string;
}

export interface CreateReportingDataSourceRequest {
  readonly databaseName: string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly password: string;
  readonly port: number;
  readonly providerKey: string;
  readonly serverHost: string;
  readonly tenantId: null | string;
  readonly trustServerCertificate: boolean;
  readonly username: string;
}

export interface CreateReportingDefinitionRequest {
  readonly dataSourceId: string;
  readonly definitionKey: string;
  readonly description: null | string;
  readonly groupId: string;
  readonly isEnabled: boolean;
  readonly layoutConfigJson: null | string;
  readonly name: string;
  readonly parameterSchema: Array<ReportingParameterSchemaEntry>;
  readonly queryPortKey: string;
}

export interface CreateReportingExportTaskRequest {
  readonly definitionId: string;
  readonly formatKey: string;
  readonly parameters: Array<ReportingExecutionParameterValue>;
  readonly versionNumber: null | number;
}

export interface CreateReportingGroupRequest {
  readonly isEnabled: boolean;
  readonly name: string;
  readonly parentId: null | string;
  readonly sortOrder: number;
}

export interface CreateSerialNumberRuleRequest {
  readonly description: null | string;
  readonly displayName: string;
  readonly displayOrder: number;
  readonly isEnabled: boolean;
  readonly maximumValue: number;
  readonly minimumValue: number;
  readonly pattern: string;
  readonly resetInterval: SerialNumberResetInterval;
  readonly ruleKey: string;
  readonly scope: SerialNumberRuleScope;
}

export interface CreateWorkflowDefinitionRequest {
  readonly businessTitleTemplate?: null | string;
  readonly definitionKey: string;
  readonly draft: WorkflowDefinitionDraft;
}

export interface CreateWorkflowFormRequest {
  readonly designerJson?: unknown;
  readonly draft: WorkflowFormSchema;
  readonly formKey: string;
}

export interface CreateWorkflowWorkCalendarRequest {
  readonly calendarKey: string;
  readonly displayName: string;
  readonly draft: WorkflowWorkCalendarDraft;
}

export interface CurrentUserResponse {
  readonly actorScope: string;
  readonly displayName: string;
  readonly id: string;
  readonly isSuperAdministrator: boolean;
  readonly passwordChangeRequired: boolean;
  readonly permissions: Array<string>;
  readonly preferredLocale: string;
  readonly profileVersion: number;
  readonly scope: string;
  readonly sessionId: string;
  readonly tenantId: null | string;
  readonly username: string;
}

export interface CursorPageOfAiAgentRunResponse {
  readonly hasMore: boolean;
  readonly items: Array<AiAgentRunResponse>;
  readonly nextCursor: null | string;
}

export interface CursorPageOfImportExportTaskResponse {
  readonly hasMore: boolean;
  readonly items: Array<ImportExportTaskResponse>;
  readonly nextCursor: null | string;
}

export interface CursorPageOfInboxMessageResponse {
  readonly hasMore: boolean;
  readonly items: Array<InboxMessageResponse>;
  readonly nextCursor: null | string;
}

export interface CursorPageOfQuerySchemeSummary {
  readonly hasMore: boolean;
  readonly items: Array<QuerySchemeSummary>;
  readonly nextCursor: null | string;
}

export interface CursorPageOfReportingExportTaskResponse {
  readonly hasMore: boolean;
  readonly items: Array<ReportingExportTaskResponse>;
  readonly nextCursor: null | string;
}

export interface CutoverEvidenceResponse {
  readonly eventType: string;
  readonly expiresAtUtc: string;
  readonly id: string;
  readonly sampleCount: number;
  readonly schemaVersion: number;
  readonly verifiedAtUtc: string;
}

export interface DataApprovalRequestResponse {
  readonly afterSnapshotJson: string;
  readonly applicationAttemptCount: number;
  readonly applicationStatusKey: string;
  readonly beforeSnapshotJson: null | string;
  readonly id: string;
  readonly lastApplicationAttemptAtUtc: null | string;
  readonly lastApplicationFailureCode: null | string;
  readonly lastApplicationFailureMessage: null | string;
  readonly lastFailureCode: null | string;
  readonly lastFailureMessage: null | string;
  readonly lastRecoveryAttemptAtUtc: null | string;
  readonly recoveryAttemptCount: number;
  readonly recoveryStatusKey: string;
  readonly resolvedAtUtc: null | string;
  readonly scenarioKey: string;
  readonly statusKey: string;
  readonly submittedAtUtc: string;
  readonly submittedByUserId: string;
  readonly targetEntityId: string;
  readonly version: number;
  readonly workflowDefinitionVersionId: string;
  readonly workflowInstanceId: null | string;
  readonly workflowRevision: null | number;
}

export interface DataApprovalScenarioResponse {
  readonly isEnabled: boolean;
  readonly isRegistered: boolean;
  readonly scenarioKey: string;
  readonly scopeKey: string;
  readonly version: null | number;
  readonly workflowDefinitionKey: null | string;
  readonly workflowDefinitionVersionId: null | string;
}

export interface DeactivateAiPromptRequest {
  readonly revision: number;
}

export interface DecideAiAgentApprovalRequest {
  readonly approve: boolean;
  readonly expectedVersion: number;
}

export interface DefaultQuerySchemeResponse {
  readonly isUnavailable: boolean;
  readonly scheme: null | QuerySchemeDetail;
  readonly version: number;
}

export interface DelegateWorkflowTodoRequest {
  readonly assigneeUserId: string;
  readonly comment: null | string;
  readonly expectedFormRevision: number;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly signatureFileId?: null | string;
}

export interface DeleteAdministrativeRegionRequest {
  readonly version: number;
}

export interface DeleteAiKnowledgeDocumentRequest {
  readonly version: number;
}

export interface DeleteAiKnowledgeFolder {
  readonly version: number;
}

export interface DeleteCodeGenerationTemplateRequest {
  readonly version: number;
}

export interface DeleteConfigEntryRequest {
  readonly version: number;
}

export interface DeleteDictItemRequest {
  readonly version: number;
}

export interface DeleteDictTypeRequest {
  readonly version: number;
}

export interface DeleteEnterpriseRequestAttachmentRequest {
  readonly attachmentVersion: string;
  readonly requestVersion: string;
}

export interface DeleteEnterpriseRequestRequest {
  readonly version: string;
}

export interface DeleteHostDocumentCategoryRequest {
  readonly version: number;
}

export interface DeleteHostDocumentItemRequest {
  readonly version: number;
}

export interface DeleteHostDocumentTagRequest {
  readonly version: number;
}

export interface DeleteHostDocumentVersionRequest {
  readonly version: number;
}

export interface DeleteHostFolderRequest {
  readonly expectedRevision: number;
}

export interface DeleteHostJobDefinitionRequest {
  readonly version: number;
}

export interface DeleteHostReleaseNoteRequest {
  readonly version: number;
}

export interface DeleteImportProfileRequest {
  readonly version: number;
}

export interface DeleteQuerySchemeRequest {
  readonly version: number;
}

export interface DeliveryCutoverResponse {
  readonly currentOwner: EventDeliveryOwner;
  readonly cutoffEventId: string;
  readonly cutoffOccurredAtUtc: string;
  readonly eventType: string;
  readonly ownershipPersisted: boolean;
  readonly schemaVersion: number;
  readonly targetOwner: EventDeliveryOwner;
}

export interface DeliveryRollbackResponse {
  readonly currentOwner: EventDeliveryOwner;
  readonly eventType: string;
  readonly ownershipPersisted: boolean;
  readonly rollbackBoundaryEventId: string;
  readonly rollbackOccurredAtUtc: string;
  readonly schemaVersion: number;
  readonly targetOwner: EventDeliveryOwner;
}

export interface DeliveryStatusResponse {
  readonly backlog: null | OutboxBacklogSummaryResponse;
  readonly controlAdapterConfigured: boolean;
  readonly cutoverEnabled: boolean;
  readonly hasMoreStreams: boolean;
  readonly observationState: string;
  readonly replayEnabled: boolean;
  readonly replayExecutionTimeoutSeconds: number;
  readonly replayMaximumSynchronousMessages: number;
  readonly shadowCapturePolicy: ShadowCapturePolicyResponse;
  readonly streams: Array<EventStreamStatusResponse>;
  readonly targetRuntimeState: string;
  readonly unattributedKafkaDeadLetters: null | number;
}

export interface DiagnosticPolicyResponse {
  readonly activeRules: Array<DiagnosticPolicyRuleResponse>;
  readonly configEntryVersion: number;
  readonly isDefault: boolean;
  readonly loadedAtUtc: string;
  readonly pressureState: string;
  readonly version: number;
}

export interface DiagnosticPolicyRuleRequest {
  readonly bestEffortCapacityOverride: null | number;
  readonly expiresAtUtc: string;
  readonly maxRequestPayloadBytesOverride: null | number;
  readonly maxResponsePayloadBytesOverride: null | number;
  readonly scopeKind: string;
  readonly scopeValue: string;
  readonly successSampleRateOverride: null | number | string;
}

export interface DiagnosticPolicyRuleResponse {
  readonly bestEffortCapacityOverride: null | number;
  readonly expiresAtUtc: string;
  readonly maxRequestPayloadBytesOverride: null | number;
  readonly maxResponsePayloadBytesOverride: null | number;
  readonly scopeKind: string;
  readonly scopeValue: string;
  readonly successSampleRateOverride: null | number | string;
}

export interface DictItemResponse {
  readonly color: null | string;
  readonly createdAtUtc: string;
  readonly dictTypeId: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly isActive: boolean;
  readonly label: string;
  readonly updatedAtUtc: null | string;
  readonly value: string;
  readonly version: number;
}

export interface DictTypeResponse {
  readonly code: string;
  readonly createdAtUtc: string;
  readonly description: null | string;
  readonly displayOrder: number;
  readonly id: string;
  readonly isActive: boolean;
  readonly name: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface DisableHostJobDefinitionRequest {
  readonly version: number;
}

export interface DocumentPreviewCapabilities {
  readonly allowedMimeTypes: Array<string>;
  readonly enabled: boolean;
  readonly maxAttempts: number;
  readonly maxInputBytes: number;
  readonly providerKey: string;
}

export interface EnableHostJobDefinitionRequest {
  readonly version: number;
}

export type EnterpriseRequestApprovalDeliveryState = "not_submitted" | "queued" | "started" | "finalized" | "recovery_required";

export interface EnterpriseRequestApprovalProgressResponse {
  readonly completedAtUtc: null | string;
  readonly deliveryState: EnterpriseRequestApprovalDeliveryState;
  readonly finalNotification?: null | NotificationIntentDeliverySnapshot;
  readonly requestId: string;
  readonly requestStatus: string;
  readonly requestVersion: number;
  readonly startedAtUtc: null | string;
  readonly submittedAtUtc: null | string;
  readonly submittedVersion: null | number;
  readonly workflowDefinitionVersionId: null | string;
  readonly workflowInstanceId: null | string;
}

export interface EnterpriseRequestAttachmentResponse {
  readonly contentType: string;
  readonly createdAtUtc: string;
  readonly fileName: string;
  readonly id: string;
  readonly phase: string;
  readonly requestId: string;
  readonly sizeBytes: string;
  readonly version: string;
}

export interface EnterpriseRequestPrintResponse {
  readonly generatedAtUtc: string;
  readonly html: string;
  readonly includesAmounts: boolean;
  readonly requestId: string;
  readonly requestVersion: string;
}

export interface EnterpriseRequestReportResponse {
  readonly attempt: number;
  readonly createdAtUtc: string;
  readonly errorCode: null | string;
  readonly expiresAtUtc: string;
  readonly id: string;
  readonly includesAmounts: boolean;
  readonly phase: string;
  readonly requestId: string;
  readonly version: string;
}

export interface EnterpriseRequestResponse {
  readonly applicantUserId: string;
  readonly createdAtUtc: string;
  readonly createdById: string;
  readonly deletedAtUtc: null | string;
  readonly deletedById: null | string;
  readonly id: string;
  readonly isDeleted: boolean;
  readonly organizationUnitId: string;
  readonly requestNumber: string;
  readonly status: string;
  readonly tenantId: string;
  readonly title: string;
  readonly totalAmount: string;
  readonly updatedAtUtc: null | string;
  readonly updatedById: null | string;
  readonly version: string;
}

export interface EnterpriseRequestSearchHit {
  readonly id: string;
  readonly number: string;
  readonly title: string;
}

export interface EnterpriseRequestSearchPage {
  readonly hasMore: boolean;
  readonly isTruncated: boolean;
  readonly items: Array<EnterpriseRequestSearchHit>;
  readonly page: number;
  readonly windowDays: number;
}

export interface EnumCatalogDetail {
  readonly description: null | string;
  readonly displayName: string;
  readonly key: string;
  readonly members: Array<EnumCatalogMember>;
}

export interface EnumCatalogDictGenerationItemPreview {
  readonly action: string;
  readonly displayOrder: number;
  readonly existingLabel: null | string;
  readonly proposedLabel: string;
  readonly value: string;
}

export interface EnumCatalogDictGenerationPreview {
  readonly catalogKey: string;
  readonly dictTypeCode: string;
  readonly dictTypeExists: boolean;
  readonly dictTypeName: string;
  readonly items: Array<EnumCatalogDictGenerationItemPreview>;
  readonly unmanagedItems: Array<EnumCatalogDictGenerationUnmanagedItem>;
  readonly willCreateDictType: boolean;
}

export interface EnumCatalogDictGenerationResult {
  readonly catalogKey: string;
  readonly dictTypeCode: string;
  readonly dictTypeCreated: boolean;
  readonly dictTypeId: null | string;
  readonly items: Array<EnumCatalogDictGenerationItemPreview>;
  readonly itemsConflicted: number;
  readonly itemsCreated: number;
  readonly itemsInvalid: number;
  readonly itemsSkipped: number;
}

export interface EnumCatalogDictGenerationUnmanagedItem {
  readonly isActive: boolean;
  readonly label: string;
  readonly value: string;
}

export interface EnumCatalogMember {
  readonly code: string;
  readonly displayOrder: number;
  readonly label: string;
}

export interface EnumCatalogSummary {
  readonly description: null | string;
  readonly displayName: string;
  readonly key: string;
  readonly memberCount: number;
}

export type EventDeliveryOwner = number;

export type EventDeliveryRollbackPhase = number;

export interface EventStreamStatusResponse {
  readonly blockingReasons: Array<string>;
  readonly consumerNames: Array<string>;
  readonly cutoverReadiness: string;
  readonly deliveryOwner: null | EventDeliveryOwner;
  readonly eventType: string;
  readonly isRegistered: boolean;
  readonly kafkaProjectedDeadLetterCount: null | number;
  readonly legacyBacklog: null | OutboxBacklogSummaryResponse;
  readonly observationState: string;
  readonly oldestKafkaDeadLetterAtUtc: null | string;
  readonly retainedEventCount: null | number;
  readonly rollbackGeneration: null | string;
  readonly schemaVersion: number;
  readonly topicCode: null | string;
}

export interface ExceptionLogResponse {
  readonly clientIpFingerprint: null | string;
  readonly exceptionType: string;
  readonly httpMethod: null | string;
  readonly id: string;
  readonly message: string;
  readonly occurredAtUtc: string;
  readonly requestPath: null | string;
  readonly stackTrace: null | string;
  readonly tenantId: null | string;
  readonly traceId: null | string;
  readonly userId: null | string;
}

export interface ExecuteAiKnowledgeEvaluationCase {
  readonly expectedVersion: number;
  readonly requestKey: string;
}

export interface ExecuteReportingDefinitionRequest {
  readonly parameters: Array<ReportingExecutionParameterValue>;
  readonly versionNumber: null | number;
}

export interface ExportAiKnowledgeFaqs {
  readonly faqIds: Array<string>;
}

export type FieldProjectionDefaultVisibility = number;

export interface FieldProjectionFieldDefinition {
  readonly assignable: boolean;
  readonly defaultVisibility: FieldProjectionDefaultVisibility;
  readonly displayName: string;
  readonly fieldKey: string;
  readonly sensitivity: FieldProjectionSensitivity;
}

export interface FieldProjectionResourceDefinition {
  readonly displayName: string;
  readonly fields: Array<FieldProjectionFieldDefinition>;
  readonly resourceKey: string;
}

export type FieldProjectionSensitivity = number;

export interface GoViewProjectPreviewResponse {
  readonly canvasJson: string;
  readonly generatedAtUtc: string;
  readonly projectId: string;
  readonly projectKey: string;
  readonly projectName: string;
  readonly versionNumber: number;
}

export interface GoViewProjectResponse {
  readonly canvasJson: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly latestPublishedVersionNumber: number;
  readonly name: string;
  readonly projectKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface GoViewProjectSummaryResponse {
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly latestPublishedVersionNumber: number;
  readonly name: string;
  readonly projectKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface GoViewProjectVersionResponse {
  readonly canvasJson: string;
  readonly changeNote: null | string;
  readonly id: string;
  readonly projectId: string;
  readonly publishedAtUtc: string;
  readonly publishedByUserId: string;
  readonly versionNumber: number;
}

export interface GoViewProjectVersionSummaryResponse {
  readonly changeNote: null | string;
  readonly id: string;
  readonly projectId: string;
  readonly publishedAtUtc: string;
  readonly publishedByUserId: string;
  readonly versionNumber: number;
}

export interface GrantSuperAdministratorRequest {
  readonly currentPassword: string;
  readonly totpCode?: null | string;
  readonly username: string;
}

export interface GridColumnPreference {
  readonly columnKey: string;
  readonly fixed: null | string;
  readonly order: number;
  readonly visible: boolean;
  readonly width: null | number;
}

export interface HostAnnouncementReadReceiptResponse {
  readonly displayName: null | string;
  readonly readAtUtc: string;
  readonly userId: string;
  readonly username: null | string;
}

export interface HostAnnouncementReadStatsResponse {
  readonly eligibleRecipientCount: number;
  readonly readCount: number;
  readonly unreadCount: number;
}

export interface HostAnnouncementResponse {
  readonly archivedAtUtc?: null | string;
  readonly audienceKind: string;
  readonly content: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly kind: string;
  readonly publishedAtUtc: null | string;
  readonly publishedByUserId: null | string;
  readonly retractedAtUtc: null | string;
  readonly retractedByUserId: null | string;
  readonly status: string;
  readonly targetOrganizations: Array<HostAnnouncementTargetOrganization>;
  readonly targetUserIds: Array<string>;
  readonly title: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface HostAnnouncementTargetOrganization {
  readonly organizationUnitId: string;
  readonly tenantId: string;
}

export interface HostAnnouncementUnreadCountResponse {
  readonly unreadCount: number;
}

export interface HostApiKeyResponse {
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly expiresAtUtc: null | string;
  readonly id: string;
  readonly isActive: boolean;
  readonly keyPrefix: string;
  readonly lastUsedAtUtc: null | string;
  readonly permissions: Array<string>;
  readonly userId: string;
  readonly username: string;
}

export interface HostDashboardActivityResponse {
  readonly actionKey: string;
  readonly httpMethod: string;
  readonly occurredAtUtc: string;
  readonly requestPath: string;
  readonly succeeded: boolean;
}

export interface HostDashboardBusinessEntryResponse {
  readonly count: number;
  readonly entryKey: string;
  readonly requiredPermission: string;
  readonly routePath: string;
}

export interface HostDashboardSummaryResponse {
  readonly accessTrafficTrend: null | HostDashboardTrafficTrendResponse;
  readonly activeTenantCount: null | number;
  readonly businessEntries: Array<HostDashboardBusinessEntryResponse>;
  readonly onlineSessionCount: null | number;
  readonly recentActivities: null | Array<HostDashboardActivityResponse>;
  readonly todayErrorRate: null | number | string;
  readonly todayRequestCount: null | number;
}

export interface HostDashboardTrafficTrendBucketResponse {
  readonly bucketStartUtc: string;
  readonly errorCount: number;
  readonly eventCount: number;
}

export interface HostDashboardTrafficTrendResponse {
  readonly buckets: Array<HostDashboardTrafficTrendBucketResponse>;
  readonly bucketSizeMinutes: number;
  readonly fromUtc: string;
  readonly toUtc: string;
}

export interface HostDocumentAccessLogResponse {
  readonly accessTypeKey: string;
  readonly actorUserId: null | string;
  readonly clientIpFingerprint: null | string;
  readonly documentItemId: string;
  readonly documentTitle: string;
  readonly id: string;
  readonly occurredAtUtc: string;
  readonly sourceKey: string;
}

export interface HostDocumentCategoryResponse {
  readonly code: null | string;
  readonly color: null | string;
  readonly createdAtUtc: string;
  readonly description: null | string;
  readonly icon: null | string;
  readonly id: string;
  readonly name: string;
  readonly parentId: null | string;
  readonly sortOrder: number;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface HostDocumentItemResponse {
  readonly accessCount: number;
  readonly appliedVersionId?: null | string;
  readonly categoryColor: null | string;
  readonly categoryId: null | string;
  readonly categoryName: null | string;
  readonly createdAtUtc: string;
  readonly createdByUserId: string;
  readonly currentVersion: null | HostDocumentVersionResponse;
  readonly deletedAtUtc: null | string;
  readonly deletedByUserId: null | string;
  readonly description: null | string;
  readonly documentNo: string;
  readonly documentType: HostDocumentType;
  readonly id: string;
  readonly lastAccessTime: null | string;
  readonly mimeType?: null | string;
  readonly sizeKb: number;
  readonly sort: number;
  readonly status: HostDocumentStatus;
  readonly tags: Array<HostDocumentTagAssignmentResponse>;
  readonly thumbnail: null | string;
  readonly title: string;
  readonly updatedAtUtc: null | string;
  readonly updatedByUserId: null | string;
  readonly version: number;
  readonly visibilityMode?: string;
}

export interface HostDocumentPermissionContext {
  readonly documentId: string;
  readonly documentNo: string;
  readonly title: string;
  readonly version: number;
  readonly visibilityMode: string;
}

export interface HostDocumentPermissionEntry {
  readonly actions: Array<string>;
  readonly userId: string;
}

export interface HostDocumentPermissionResponse {
  readonly actions: Array<string>;
  readonly createdAtUtc: string;
  readonly documentId: string;
  readonly id: string;
  readonly userId: string;
}

export interface HostDocumentPermissionSnapshotResponse {
  readonly documentId: string;
  readonly permissions: Array<HostDocumentPermissionResponse>;
  readonly version: number;
  readonly visibilityMode: string;
}

export interface HostDocumentPreviewTaskResponse {
  readonly attemptCount?: number;
  readonly completedAtUtc: null | string;
  readonly createdAtUtc: string;
  readonly documentItemId: string;
  readonly documentTitle: string;
  readonly errorCode: null | string;
  readonly id: string;
  readonly nextAttemptAtUtc?: null | string;
  readonly outputAvailabilityKey?: null | string;
  readonly outputFileId: null | string;
  readonly previewGrant?: null | string;
  readonly previewPollUntilUtc?: null | string;
  readonly providerKey: string;
  readonly requestedByUserId: null | string;
  readonly sourceFileId: string;
  readonly startedAtUtc: null | string;
  readonly statusKey: string;
  readonly version: number;
  readonly versionId: null | string;
}

export interface HostDocumentSearchHit {
  readonly id: string;
  readonly number: null | string;
  readonly title: string;
}

export interface HostDocumentSearchPage {
  readonly hasMore: boolean;
  readonly isTruncated: boolean;
  readonly items: Array<HostDocumentSearchHit>;
  readonly page: number;
  readonly windowDays: number;
}

export interface HostDocumentShareAccessResponse {
  readonly accessCountRemaining: number;
  readonly documentId: string;
  readonly fileName: null | string;
  readonly fileSizeBytes: number;
  readonly hasPassword: boolean;
  readonly mimeType: null | string;
  readonly previewGrant?: null | string;
  readonly shareCode: string;
  readonly shareId: string;
  readonly title: string;
}

export interface HostDocumentShareResponse {
  readonly accessCount: number;
  readonly createdAtUtc: string;
  readonly documentId: string;
  readonly expireTime: string;
  readonly hasPassword: boolean;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly maxAccessCount: null | number;
  readonly shareCode: string;
  readonly version: number;
}

export interface HostDocumentStatisticsCategoryItem {
  readonly categoryId: null | string;
  readonly categoryName: null | string;
  readonly count: number;
}

export interface HostDocumentStatisticsResponse {
  readonly byCategory: Array<HostDocumentStatisticsCategoryItem>;
  readonly byType: Array<HostDocumentStatisticsTypeItem>;
  readonly recycleBinCount: number;
  readonly shareCount: number;
  readonly summary: HostDocumentStatisticsSummaryResponse;
  readonly todayAccessCount: number;
  readonly todayCreatedCount: number;
  readonly todayDownloadCount: number;
  readonly todayPreviewCount?: number;
  readonly todayShareAccessCount?: number;
}

export interface HostDocumentStatisticsSummaryResponse {
  readonly historySizeBytes?: number;
  readonly totalItems: number;
  readonly totalSizeBytes?: number;
  readonly totalSizeInfo: string;
  readonly totalSizeKb: number;
  readonly totalVersions: number;
}

export interface HostDocumentStatisticsTypeItem {
  readonly count: number;
  readonly extension: null | string;
  readonly totalSizeBytes?: number;
  readonly totalSizeKb: number;
}

export type HostDocumentStatus = number;

export interface HostDocumentTagAssignmentResponse {
  readonly tagId: string;
  readonly tagName: string;
}

export interface HostDocumentTagResponse {
  readonly code: null | string;
  readonly color: null | string;
  readonly createdAtUtc: string;
  readonly description: null | string;
  readonly icon: null | string;
  readonly id: string;
  readonly isHot: boolean;
  readonly isRecommended: boolean;
  readonly name: string;
  readonly updatedAtUtc: null | string;
  readonly useCount: number;
  readonly version: number;
}

export type HostDocumentType = number;

export interface HostDocumentVersionResponse {
  readonly changeDescription: null | string;
  readonly contentHash: null | string;
  readonly createdAtUtc: string;
  readonly fileId: string;
  readonly id: string;
  readonly sizeBytes: number;
  readonly uploadedByUserId: string;
  readonly versionNumber: number;
}

export interface HostDocumentVersionRetentionSettingsResponse {
  readonly batchSize: number;
  readonly maximumRetainedHistoryVersions: number;
  readonly minimumRetainedVersionsPerItem: number;
  readonly pollSeconds: number;
  readonly version: number;
}

export interface HostFileReferenceClaimResponse {
  readonly confirmedAtUtc: null | string;
  readonly consumerModule: string;
  readonly consumerReferenceId: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly idempotencyKey: string;
  readonly releasedAtUtc: null | string;
  readonly state: string;
  readonly updatedAtUtc: string;
}

export interface HostFileResponse {
  readonly contentHash: null | string;
  readonly contentType: string;
  readonly createdAtUtc: string;
  readonly createdByUserId: string;
  readonly folderId: null | string;
  readonly id: string;
  readonly originalFileName: string;
  readonly revision: number;
  readonly sizeBytes: number;
  readonly updatedAtUtc: null | string;
  readonly updatedByUserId: null | string;
}

export interface HostFolderResponse {
  readonly createdAtUtc: string;
  readonly createdByUserId: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly name: string;
  readonly parentId: null | string;
  readonly revision: number;
  readonly updatedAtUtc: null | string;
  readonly updatedByUserId: null | string;
}

export interface HostFolderTreeNode {
  readonly displayOrder: number;
  readonly hasChildren: boolean;
  readonly id: string;
  readonly name: string;
  readonly parentId: null | string;
  readonly revision: number;
}

export interface HostJobChainStepResponse {
  readonly attemptCount: null | number;
  readonly executionId: null | string;
  readonly jobDefinitionId: string;
  readonly status: string;
}

export interface HostJobControlResponse {
  readonly dispatchMode: string;
  readonly version: number;
}

export interface HostJobDefinitionResponse {
  readonly allowConcurrentExecutions: boolean;
  readonly args: null | HttpJobArgs;
  readonly createdAtUtc: string;
  readonly description: null | string;
  readonly displayName: string;
  readonly executionTimeoutSeconds?: null | number;
  readonly groupName: null | string;
  readonly handlerKind: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly jobKey: string;
  readonly maxConcurrentExecutions?: null | number;
  readonly retryCount?: null | number;
  readonly retryDelaySeconds?: null | number;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface HostJobExecutionResponse {
  readonly attemptCount: number;
  readonly attempts?: null | Array<JobAttemptResponse>;
  readonly chainLength?: null | number;
  readonly chainRootId?: null | string;
  readonly chainStep?: null | number;
  readonly chainSteps?: null | Array<HostJobChainStepResponse>;
  readonly createdAtUtc: string;
  readonly errorMessage: null | string;
  readonly finishedAtUtc: null | string;
  readonly id: string;
  readonly jobDefinitionId: string;
  readonly jobScheduleId: null | string;
  readonly nextAttemptAtUtc: null | string;
  readonly nextExecutionId?: null | string;
  readonly previousExecutionId?: null | string;
  readonly restartExecutionId?: null | string;
  readonly scheduledForUtc: null | string;
  readonly startedAtUtc: null | string;
  readonly status: string;
  readonly triggerKind: string;
}

export interface HostJobGroupResponse {
  readonly groupName: string;
}

export interface HostJobHealthBacklogSnapshot {
  readonly dueRetryCount: number;
  readonly oldestClaimableCreatedAtUtc: null | string;
  readonly oldestDueRetryAtUtc: null | string;
  readonly pendingCount: number;
}

export interface HostJobHealthResponse {
  readonly backlog: HostJobHealthBacklogSnapshot;
  readonly control?: null | HostJobControlResponse;
  readonly registeredHandlers: Array<string>;
  readonly workers: Array<HostJobWorkerInstanceResponse>;
}

export interface HostJobScheduleCronPreviewResponse {
  readonly humanDescription: string;
  readonly nextExecutionAtUtc: string;
  readonly nextOccurrencesUtc: Array<string>;
}

export interface HostJobScheduleDefinitionOptionResponse {
  readonly displayName: string;
  readonly handlerKind: string;
  readonly id: string;
  readonly jobKey: string;
}

export interface HostJobScheduleResponse {
  readonly args: null | string;
  readonly completedAtUtc: null | string;
  readonly createdAtUtc: string;
  readonly cronExpression: null | string;
  readonly description?: null | string;
  readonly endTime: null | string;
  readonly failureStreak?: number;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly jobDefinitionDisplayName: string;
  readonly jobDefinitionId: string;
  readonly jobDefinitionJobKey: string;
  readonly lastExecutionAtUtc: null | string;
  readonly misfirePolicy: string;
  readonly nextExecutionAtUtc: null | string;
  readonly numberOfErrors: number;
  readonly numberOfRuns: number;
  readonly oneTimeAtUtc: null | string;
  readonly policy?: null | JobSchedulePolicy;
  readonly startTime: null | string;
  readonly successorIds?: null | Array<string>;
  readonly timeZoneId: string;
  readonly triggerKind: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface HostJobWorkerInstanceResponse {
  readonly hostProfile: string;
  readonly instanceId: string;
  readonly isStale: boolean;
  readonly lastHeartbeatAtUtc: string;
  readonly startedAtUtc: string;
  readonly workerVersion: null | string;
}

export interface HostMenuPermissionOptionResponse {
  readonly actionId?: null | string;
  readonly actionKey?: null | string;
  readonly code: string;
  readonly displayName: string;
  readonly displayNameKey: string;
  readonly kind: string;
  readonly moduleKey: string;
  readonly moduleTitle: string;
  readonly pageId: string;
  readonly pageTitle: string;
}

export interface HostMenuResponse {
  readonly caption: string;
  readonly componentKey: string;
  readonly createdAtUtc: string;
  readonly displayOrder: number;
  readonly icon: string;
  readonly id: string;
  readonly isActive: boolean;
  readonly isAffix: boolean;
  readonly isEmbedded: boolean;
  readonly isHidden: boolean;
  readonly isKeepAlive: boolean;
  readonly isSystem: boolean;
  readonly linkUrl: null | string;
  readonly menuType: string;
  readonly parentId: null | string;
  readonly path: string;
  readonly redirect: null | string;
  readonly remark: null | string;
  readonly requiredPermission: string;
  readonly routeName: string;
  readonly title: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface HostNavigationCatalogSyncResponse {
  readonly created: number;
  readonly reparented: number;
  readonly skipped: number;
}

export interface HostOnlineSessionResponse {
  readonly activeTenantId: null | string;
  readonly clientId: string;
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly expiresAtUtc: string;
  readonly id: string;
  readonly userId: string;
  readonly username: string;
}

export interface HostReleaseNoteResponse {
  readonly content: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly publishedAtUtc: null | string;
  readonly publishedByUserId: null | string;
  readonly retractedAtUtc: null | string;
  readonly retractedByUserId: null | string;
  readonly status: string;
  readonly title: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
  readonly versionLabel: string;
  readonly versionSortKey: number;
}

export interface HostRoleDataScopeResponse {
  readonly dataScopeKind: string;
  readonly roleId: string;
  readonly unitIds: Array<string>;
  readonly version: number;
}

export interface HostRoleFieldGrantsResponse {
  readonly fieldKeys: Array<string>;
  readonly resourceKey: string;
  readonly roleId: string;
  readonly version: number;
}

export interface HostRoleMemberResponse {
  readonly displayName: string;
  readonly isActive: boolean;
  readonly userId: string;
  readonly username: string;
}

export interface HostRoleMembersAssignmentResponse {
  readonly roleId: string;
  readonly userIds: Array<string>;
  readonly version: number;
}

export interface HostRoleMembersPageResponse {
  readonly items: Array<HostRoleMemberResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly roleId: string;
  readonly total: number;
  readonly version: number;
}

export interface HostRoleResponse {
  readonly code: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isActive: boolean;
  readonly isSuperAdministrator: boolean;
  readonly isSystem: boolean;
  readonly name: string;
  readonly permissionCodes: Array<string>;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface HostTenantAdministratorsPageResponse {
  readonly items: Array<HostTenantMemberResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly tenantId: string;
  readonly total: number;
}

export interface HostTenantMemberResponse {
  readonly accountType: string;
  readonly displayName: string;
  readonly isActive: boolean;
  readonly userId: string;
  readonly username: string;
}

export interface HostTenantMembersPageResponse {
  readonly items: Array<HostTenantMemberResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly tenantId: string;
  readonly total: number;
}

export interface HostUserManagementOrganizationReferenceResponse {
  readonly positions: Array<OrganizationPositionResponse>;
  readonly positionsTotal?: number;
  readonly units: Array<OrganizationUnitResponse>;
  readonly unitsTotal?: number;
  readonly userPositions: Array<OrganizationUserPositionResponse>;
  readonly userUnits: Array<OrganizationUserUnitResponse>;
}

export interface HostUserProfileResponse {
  readonly address: null | string;
  readonly birthDate: null | string;
  readonly educationLevel: null | string;
  readonly email: null | string;
  readonly emergencyContact: null | string;
  readonly emergencyContactAddress: null | string;
  readonly emergencyContactPhone: null | string;
  readonly emergencyContactRelation: null | string;
  readonly employeeNumber: null | string;
  readonly ethnicity: null | string;
  readonly gender: null | string;
  readonly graduatedSchool: null | string;
  readonly idCardNumber: null | string;
  readonly idCardType: null | string;
  readonly joinDateUtc: null | string;
  readonly nickname: null | string;
  readonly officePhone: null | string;
  readonly phoneNumber: null | string;
  readonly politicalStatus: null | string;
  readonly remark: null | string;
  readonly sortOrder: null | number;
  readonly version: number;
}

export interface HostUserProfileWriteRequest {
  readonly address: null | string;
  readonly birthDate: null | string;
  readonly educationLevel: null | string;
  readonly email: null | string;
  readonly emergencyContact: null | string;
  readonly emergencyContactAddress: null | string;
  readonly emergencyContactPhone: null | string;
  readonly emergencyContactRelation: null | string;
  readonly employeeNumber: null | string;
  readonly ethnicity: null | string;
  readonly fieldKeys: null | Array<string>;
  readonly gender: null | string;
  readonly graduatedSchool: null | string;
  readonly idCardNumber: null | string;
  readonly idCardType: null | string;
  readonly joinDateUtc: null | string;
  readonly nickname: null | string;
  readonly officePhone: null | string;
  readonly phoneNumber: null | string;
  readonly politicalStatus: null | string;
  readonly remark: null | string;
  readonly sortOrder: null | number;
  readonly version: null | number;
}

export interface HostUserProjectedFieldsResponse {
  readonly effectiveFieldKeys: Array<string>;
  readonly failedLoginCount: null | number;
  readonly lockoutEndUtc: null | string;
  readonly preferredLocale: null | string;
}

export interface HostUserResponse {
  readonly accountType: string;
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly id: string;
  readonly isActive: boolean;
  readonly profile?: null | HostUserProfileResponse;
  readonly projectedFields?: null | HostUserProjectedFieldsResponse;
  readonly retiredAtUtc?: null | string;
  readonly updatedAtUtc: null | string;
  readonly username: string;
  readonly version: number;
}

export interface HostUserRolesResponse {
  readonly roleIds: Array<string>;
  readonly userId: string;
  readonly version: number;
}

export interface HttpJobArgs {
  readonly headers?: null | Readonly<Record<string, unknown>>;
  readonly method: string;
  readonly secretHeaders?: null | Readonly<Record<string, unknown>>;
  readonly successStatusCodes?: null | Array<number>;
  readonly timeoutSeconds?: null | number;
  readonly url: string;
}

export interface HttpJobSecretHeaderRef {
  readonly configKey: string;
}

export type IdentitySessionLoginPolicy = number;

export interface IdentitySessionPolicyResponse {
  readonly loginPolicy: IdentitySessionLoginPolicy;
}

export type IFormFile = Blob;

export type IFormFileCollection = Array<IFormFile>;

export interface ImportAdministrativeRegionAddedSummary {
  readonly code: string;
  readonly level: number;
  readonly name: string;
}

export interface ImportAdministrativeRegionItem {
  readonly cityCode: null | string;
  readonly code: string;
  readonly displayOrder: null | number;
  readonly latitude: null | number | string;
  readonly level: number;
  readonly longitude: null | number | string;
  readonly mergerName: null | string;
  readonly name: string;
  readonly parentCode: null | string;
  readonly pinYin: null | string;
  readonly regionType: null | string;
  readonly shortName: null | string;
  readonly zipCode: null | string;
}

export interface ImportAdministrativeRegionRemovedSummary {
  readonly code: string;
  readonly name: string;
}

export interface ImportAdministrativeRegionsApplyRequest {
  readonly dataset: ImportAdministrativeRegionsRequest;
  readonly previewToken: string;
}

export interface ImportAdministrativeRegionsApplyResponse {
  readonly addedCount: number;
  readonly manifest: AdministrativeRegionDatasetManifestResponse;
  readonly removedCount: number;
  readonly skippedCount: number;
  readonly updatedCount: number;
}

export interface ImportAdministrativeRegionsPreviewResponse {
  readonly added: Array<ImportAdministrativeRegionAddedSummary>;
  readonly previewToken: string;
  readonly removed: Array<ImportAdministrativeRegionRemovedSummary>;
  readonly skippedCount: number;
  readonly updated: Array<ImportAdministrativeRegionUpdatedSummary>;
}

export interface ImportAdministrativeRegionsRequest {
  readonly datasetKey: string;
  readonly datasetVersion: string;
  readonly items: Array<ImportAdministrativeRegionItem>;
  readonly mergeMode: string;
  readonly sourceDigest: string;
}

export interface ImportAdministrativeRegionUpdatedSummary {
  readonly changedFields: Array<string>;
  readonly code: string;
  readonly name: string;
}

export interface ImportAiKnowledgeFaqs {
  readonly expectedDigest: string;
  readonly package: AiKnowledgeFaqTransferPackage;
  readonly requestKeys: Array<string>;
}

export interface ImportColumnMapping {
  readonly sourceHeader: string;
  readonly targetColumn: string;
}

export interface ImportColumnMappingRequest {
  readonly columns: Array<ImportColumnMapping>;
  readonly headerColumns: Array<string>;
}

export interface ImportExportSourceRetentionResponse {
  readonly expiresAtUtc: string;
  readonly releasedAtUtc: null | string;
  readonly stateKey: string;
}

export interface ImportExportTaskDetailResponse {
  readonly columnMappings?: null | Array<ImportColumnMapping>;
  readonly createdAtUtc: string;
  readonly errorCode: null | string;
  readonly executionCompletedAtUtc: null | string;
  readonly executionFailedRowCount: number;
  readonly executionStartedAtUtc: null | string;
  readonly hasErrorReceipt: boolean;
  readonly id: string;
  readonly invalidRowCount: number;
  readonly nextLineNumber: number;
  readonly previewCompletedAtUtc: null | string;
  readonly previewRows: Array<StaticImportRowPreviewResult>;
  readonly processedRowCount: number;
  readonly requestedByUserId: string;
  readonly schemaDisplayName: string;
  readonly schemaKey: string;
  readonly sourceFileId: string;
  readonly sourceFileName: null | string;
  readonly sourceRetention: ImportExportSourceRetentionResponse;
  readonly statusKey: string;
  readonly succeededRowCount: number;
  readonly tenantId: string;
  readonly totalRows: number;
  readonly validRowCount: number;
  readonly version: number;
  readonly worksheetKey: string;
}

export interface ImportExportTaskResponse {
  readonly createdAtUtc: string;
  readonly errorCode: null | string;
  readonly executionCompletedAtUtc: null | string;
  readonly executionFailedRowCount: number;
  readonly executionStartedAtUtc: null | string;
  readonly hasErrorReceipt: boolean;
  readonly id: string;
  readonly invalidRowCount: number;
  readonly nextLineNumber: number;
  readonly previewCompletedAtUtc: null | string;
  readonly processedRowCount: number;
  readonly requestedByUserId: string;
  readonly schemaDisplayName: string;
  readonly schemaKey: string;
  readonly sourceFileId: string;
  readonly sourceFileName: null | string;
  readonly sourceRetention: ImportExportSourceRetentionResponse;
  readonly statusKey: string;
  readonly succeededRowCount: number;
  readonly tenantId: string;
  readonly totalRows: number;
  readonly validRowCount: number;
  readonly version: number;
  readonly worksheetKey: string;
}

export interface ImportHostUserRowResult {
  readonly errorCode: null | string;
  readonly line: number;
  readonly message: null | string;
  readonly succeeded: boolean;
  readonly userId: null | string;
}

export interface ImportHostUsersRequest {
  readonly rows: Array<CreateHostUserRequest>;
}

export interface ImportHostUsersResponse {
  readonly results: Array<ImportHostUserRowResult>;
  readonly succeededCount: number;
}

export interface ImportOrganizationPositionRow {
  readonly code: string;
  readonly displayOrder: number;
  readonly name: string;
  readonly positionLevelCode: null | string;
  readonly unitCode: null | string;
}

export interface ImportOrganizationPositionRowResult {
  readonly errorCode: null | string;
  readonly line: number;
  readonly message: null | string;
  readonly positionId: null | string;
  readonly succeeded: boolean;
}

export interface ImportOrganizationPositionsRequest {
  readonly rows: Array<ImportOrganizationPositionRow>;
}

export interface ImportOrganizationPositionsResponse {
  readonly results: Array<ImportOrganizationPositionRowResult>;
  readonly succeededCount: number;
}

export interface ImportProfileDetail {
  readonly configuration: null | ImportColumnMappingRequest;
  readonly summary: ImportProfileSummary;
}

export interface ImportProfileSummary {
  readonly createdAtUtc: string;
  readonly headerFingerprint: string;
  readonly id: string;
  readonly isCompatible: boolean;
  readonly name: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface InboxMessageResponse {
  readonly archivedAtUtc?: null | string;
  readonly content: string;
  readonly createdAtUtc: string;
  readonly createdByUserId: null | string;
  readonly deepLink?: null | NotificationDeepLink;
  readonly id: string;
  readonly producerKey?: null | string;
  readonly readAtUtc: null | string;
  readonly revocationReason?: null | string;
  readonly revokedAtUtc?: null | string;
  readonly sceneKey?: null | string;
  readonly status: string;
  readonly title: string;
}

export interface InboxUnreadCountResponse {
  readonly unreadCount: number;
}

export interface IndexAiKnowledgeFaqRevision {
  readonly confirmCost: boolean;
  readonly expectedHeadVersion: number;
  readonly expectedRevisionId: string;
  readonly requestKey: string;
}

export interface InitializeTenantIdentityRequest {
  readonly admin?: null | TenantInitialAccount;
  readonly currentPassword?: null | string;
  readonly member?: null | TenantInitialAccount;
  readonly owner?: null | TenantInitialAccount;
  readonly totpCode?: null | string;
}

export interface JobAttemptResponse {
  readonly errorCode: null | string;
  readonly finishedAtUtc: string;
  readonly nextAttemptAtUtc: null | string;
  readonly number: number;
  readonly startedAtUtc: string;
  readonly status: string;
}

export interface JobSchedulePolicy {
  readonly excludedDates?: null | Array<string>;
  readonly executionTimeoutSeconds?: null | number;
  readonly maxCatchUpRuns?: null | number;
  readonly maxConsecutiveFailures?: null | number;
  readonly maxRuns?: null | number;
  readonly maxTotalFailures?: null | number;
  readonly retryCount?: null | number;
  readonly retryDelaySeconds?: null | number;
  readonly runOnStart?: boolean;
}

export type JsonElement = unknown;

export interface K3CloudConnectionConfigResponse {
  readonly acctId: string;
  readonly baseUrl: string;
  readonly createdAtUtc: string;
  readonly hasPassword: boolean;
  readonly id: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly lastTestedAtUtc: null | string;
  readonly lastTestMessage: null | string;
  readonly lastTestStatusKey: null | string;
  readonly lcid: number;
  readonly name: string;
  readonly updatedAtUtc: null | string;
  readonly username: string;
  readonly version: number;
}

export interface K3CloudDocumentSyncResponse {
  readonly businessKey: string;
  readonly connectionConfigId: string;
  readonly createdAtUtc: string;
  readonly createdByUserId: string;
  readonly documentTypeKey: string;
  readonly externalBillId: null | string;
  readonly externalBillNo: null | string;
  readonly id: string;
  readonly lastErrorCode: null | string;
  readonly lastErrorMessage: null | string;
  readonly lastStepKey: null | string;
  readonly statusKey: string;
  readonly submittedAtUtc: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface KafkaRangeReplayRequest {
  readonly fromOffset: null | number;
  readonly fromTimestampUtc: null | string;
  readonly maxMessages: number;
  readonly partitions: Array<number>;
  readonly reason: string;
  readonly replayConsumerName: string;
  readonly requestId: string;
  readonly toOffset: null | number;
  readonly topicCode: string;
  readonly toTimestampUtc: null | string;
}

export interface KafkaRangeReplayResponse {
  readonly alreadyProcessedMessages: number;
  readonly limitReached: boolean;
  readonly operationId: string;
  readonly processedMessages: number;
  readonly rejectedMessages: number;
  readonly scannedMessages: number;
  readonly state: string;
}

export interface KafkaReplayOperationResponse {
  readonly alreadyProcessedMessages: number;
  readonly attemptCount: number;
  readonly confirmedMessages: number;
  readonly createdAtUtc: string;
  readonly eventType: string;
  readonly hasUnconfirmedMessage: boolean;
  readonly lastReasonCode: null | string;
  readonly maxMessages: number;
  readonly operationId: string;
  readonly partitions: Array<KafkaReplayPartitionResponse>;
  readonly processedMessages: number;
  readonly rejectedAttempts: number;
  readonly replayConsumerName: string;
  readonly schemaVersion: number;
  readonly state: string;
  readonly topicCode: string;
  readonly updatedAtUtc: string;
}

export interface KafkaReplayPartitionResponse {
  readonly endOffsetExclusive: string;
  readonly nextOffset: string;
  readonly partition: number;
  readonly startOffset: string;
}

export interface LocalePreferenceResponse {
  readonly preferredLocale: string;
  readonly profileVersion: number;
}

export interface LogCorrelationSnapshot {
  readonly applicationSessionId?: null | string;
  readonly centerSessionId?: null | string;
  readonly clientIpFingerprint?: null | string;
  readonly parentSpanId?: null | string;
  readonly requestId?: null | string;
  readonly sessionId?: null | string;
  readonly spanId?: null | string;
  readonly tenantId?: null | string;
  readonly traceId?: null | string;
  readonly userId?: null | string;
}

export interface LogFileList {
  readonly isTruncated: boolean;
  readonly items: Array<LogFileSummary>;
  readonly scannedEntries: number;
}

export interface LogFileSummary {
  readonly fileName: string;
  readonly id: string;
  readonly lastModifiedUtc: string;
  readonly sizeBytes: number;
}

export interface LogFileTail {
  readonly bytesRead: number;
  readonly content: string;
  readonly fileName: string;
  readonly id: string;
  readonly isTruncated: boolean;
}

export interface LoginRequest {
  readonly password: string;
  readonly username: string;
}

export interface LogTimelineCoverage {
  readonly source: string;
  readonly status: string;
}

export interface LogTimelineEntry {
  readonly correlation: LogCorrelationSnapshot;
  readonly id: string;
  readonly occurredAtUtc: string;
  readonly source: string;
  readonly summary: string;
}

export interface LogTimelineResponse {
  readonly entries: Array<LogTimelineEntry>;
  readonly fromUtc: string;
  readonly partial: boolean;
  readonly sources: Array<LogTimelineCoverage>;
  readonly toUtc: string;
}

export interface ModuleCatalogEntryResponse {
  readonly dependencies: Array<string>;
  readonly displayName: string;
  readonly healthCapability: string;
  readonly hostProfiles: Array<string>;
  readonly moduleKey: string;
  readonly sourceClassification: string;
  readonly version: string;
}

export interface ModuleSelectionAnalysisResponse {
  readonly deploymentNotice: string;
  readonly enabledModuleKeys: Array<string>;
  readonly issues: Array<ModuleSelectionIssueResponse>;
  readonly isValid: boolean;
  readonly modules: Array<ModuleSelectionModuleStateResponse>;
  readonly officialModuleKeys: Array<string>;
  readonly preset: null | string;
  readonly sourceKind: string;
}

export interface ModuleSelectionIssueResponse {
  readonly code: string;
  readonly message: string;
  readonly moduleKey: null | string;
  readonly relatedModuleKey: null | string;
}

export interface ModuleSelectionModuleStateResponse {
  readonly dependencies: Array<string>;
  readonly isEnabled: boolean;
  readonly missingDependencies: Array<string>;
  readonly moduleKey: string;
}

export interface ModuleSelectionValidateRequest {
  readonly enabled: null | Array<string>;
  readonly preset: null | string;
}

export interface MyReleaseNoteResponse {
  readonly content: string;
  readonly id: string;
  readonly isRead: boolean;
  readonly publishedAtUtc: string;
  readonly readAtUtc: null | string;
  readonly title: string;
  readonly versionLabel: string;
  readonly versionSortKey: number;
}

export interface NotificationBindingResponse {
  readonly bindingKey: string;
  readonly createdAtUtc: string;
  readonly draftDispatchModeKey: string;
  readonly draftJson: string;
  readonly draftRevision: number;
  readonly id: string;
  readonly latestBindingTargetsJson: null | string;
  readonly latestChannelKey: null | string;
  readonly latestDispatchModeKey: null | string;
  readonly latestProducerKey: null | string;
  readonly latestPublishedVersionId: null | string;
  readonly latestPublishedVersionNumber: null | number;
  readonly latestSceneKey: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface NotificationBindingTargetConditionInput {
  readonly expectedValue?: null | string;
  readonly operatorKey: string;
  readonly parameterName: string;
}

export interface NotificationBindingTargetInput {
  readonly condition?: null | NotificationBindingTargetConditionInput;
  readonly order: number;
  readonly profileKey: string;
}

export interface NotificationDeepLink {
  readonly resourceId: string;
  readonly resourceTypeKey: string;
}

export interface NotificationDeliveryAttemptResponse {
  readonly attemptNumber: number;
  readonly errorCode: null | string;
  readonly finishedAtUtc: null | string;
  readonly id: string;
  readonly providerMessageId: null | string;
  readonly resultCategoryKey: null | string;
  readonly startedAtUtc: string;
  readonly statusKey: string;
}

export interface NotificationDeliveryReceiptResponse {
  readonly externalStatusKey: string;
  readonly id: string;
  readonly mappedStatusKey: string;
  readonly processedAtUtc: null | string;
  readonly processStatusKey: string;
  readonly providerMessageId: null | string;
  readonly providerTypeKey: string;
  readonly receivedAtUtc: string;
}

export interface NotificationDeliveryResponse {
  readonly attempts: Array<NotificationDeliveryAttemptResponse>;
  readonly bindingVersionId: null | string;
  readonly channelKey: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly intentId: string;
  readonly nextAttemptAtUtc: null | string;
  readonly policyDecisionKey?: null | string;
  readonly preferenceVersion?: null | number;
  readonly providerProfileVersionId: null | string;
  readonly receipts: Array<NotificationDeliveryReceiptResponse>;
  readonly recipientId: string;
  readonly revision: number;
  readonly statusKey: string;
  readonly suppressionReasonCode?: null | string;
  readonly updatedAtUtc: null | string;
}

export interface NotificationDeliverySummaryResponse {
  readonly channelKey: string;
  readonly count: number;
  readonly oldestCreatedAtUtc: string;
  readonly providerTypeKey: string;
  readonly receiptModeKey: string;
  readonly statusKey: string;
}

export interface NotificationIntentDeliverySnapshot {
  readonly acceptedAtUtc: string;
  readonly deadLetteredDeliveryCount: number;
  readonly deliveredDeliveryCount?: number;
  readonly failedDeliveryCount: number;
  readonly intentId: string;
  readonly nextAttemptAtUtc: null | string;
  readonly otherDeliveryCount: number;
  readonly pendingDeliveryCount: number;
  readonly persistedDeliveryCount?: number;
  readonly readDeliveryCount?: number;
  readonly sentDeliveryCount: number;
  readonly suppressedDeliveryCount?: number;
  readonly totalDeliveryCount: number;
  readonly unknownDeliveryCount: number;
}

export interface NotificationPreferenceResponse {
  readonly channelKey: string;
  readonly channelOptedOut: boolean;
  readonly id: string;
  readonly marketingConsentGranted: boolean;
  readonly quietHoursJson: null | string;
  readonly updatedAtUtc: string;
  readonly userId: string;
  readonly version: number;
}

export interface NotificationProducerSceneResponse {
  readonly allowedChannelKeys: Array<string>;
  readonly createdAtUtc: string;
  readonly emergencyOverrideAllowed: boolean;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly policyCategoryKey: string;
  readonly producerKey: string;
  readonly sceneKey: string;
  readonly updatedAtUtc: string;
  readonly version: number;
}

export interface NotificationProviderConfigField {
  readonly name: string;
  readonly required: boolean;
  readonly typeKey: string;
}

export interface NotificationProviderProfileResponse {
  readonly createdAtUtc: string;
  readonly draftRevision: number;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly latestAdapterVersion: null | string;
  readonly latestPublishedVersionId: null | string;
  readonly latestPublishedVersionNumber: null | number;
  readonly nonSecretConfigJson: string;
  readonly profileKey: string;
  readonly providerTypeKey: string;
  readonly secretStatus: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface NotificationProviderTypeDescriptor {
  readonly adapterVersion: string;
  readonly nonSecretFields: Array<NotificationProviderConfigField>;
  readonly providerTypeKey: string;
  readonly receiptModeKey: string;
  readonly secretFieldKeys: Array<string>;
  readonly supportedChannelKeys: Array<string>;
  readonly supportsNativeAot: boolean;
}

export interface NotificationQuotaOutstandingResponse {
  readonly count: number;
  readonly dimensionKey: string;
  readonly stateKey: string;
}

export interface NotificationQuotaPolicyResponse {
  readonly createdAtUtc: string;
  readonly dimensionKey: string;
  readonly dimensionValue: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly maxCount: number;
  readonly updatedAtUtc: string;
  readonly version: number;
  readonly windowSeconds: number;
}

export interface NotificationRegistrationProfileResponse {
  readonly id: string;
  readonly latestPublishedVersionId: string;
  readonly profileKey: string;
  readonly providerTypeKey: string;
}

export interface NotificationRevocationResponse {
  readonly crossedSendBoundary: number;
  readonly revokedInboxMessages: number;
  readonly stoppedDeliveries: number;
}

export interface NotificationTemplateBody {
  readonly text: string;
}

export interface NotificationTemplateParameterDefinition {
  readonly maxLength: null | number;
  readonly name: string;
  readonly required: boolean;
  readonly typeKey: string;
}

export interface NotificationTemplateParameterSchema {
  readonly parameters: Array<NotificationTemplateParameterDefinition>;
  readonly schemaVersion: number;
}

export interface NotificationTemplateResponse {
  readonly channelKey: string;
  readonly contentCategoryKey: string;
  readonly createdAtUtc: string;
  readonly defaultLocaleTag: string;
  readonly draftBodyJson: string;
  readonly draftParameterSchemaJson: string;
  readonly draftRevision: number;
  readonly draftSubject: string;
  readonly id: string;
  readonly latestContentClassificationKey: null | string;
  readonly latestContentHash: null | string;
  readonly latestPublishedVersionId: null | string;
  readonly latestPublishedVersionNumber: null | number;
  readonly localeTag: string;
  readonly missingLocaleTags: Array<string>;
  readonly publishedLocaleTags: Array<string>;
  readonly templateKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface OcrIdCardTaskResponse {
  readonly confirmedAddress: null | string;
  readonly confirmedAtUtc: null | string;
  readonly confirmedBirthDate: null | string;
  readonly confirmedGender: null | string;
  readonly confirmedIdNumber: null | string;
  readonly confirmedName: null | string;
  readonly confirmedNation: null | string;
  readonly createdAtUtc: string;
  readonly createdByUserId: string;
  readonly failureMessage: null | string;
  readonly id: string;
  readonly recognizedAddress: null | string;
  readonly recognizedAtUtc: null | string;
  readonly recognizedBirthDate: null | string;
  readonly recognizedGender: null | string;
  readonly recognizedIdNumber: null | string;
  readonly recognizedName: null | string;
  readonly recognizedNation: null | string;
  readonly rejectedAtUtc: null | string;
  readonly sourceFileId: string;
  readonly statusKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface OcrProviderConfigResponse {
  readonly baseUrl: string;
  readonly createdAtUtc: string;
  readonly hasApiKey: boolean;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly lastTestedAtUtc: null | string;
  readonly lastTestMessage: null | string;
  readonly lastTestStatusKey: null | string;
  readonly name: string;
  readonly providerKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface OperationalDeadLetterResponse {
  readonly attempts: number;
  readonly canReplay: boolean;
  readonly consumerName: null | string;
  readonly dlqOffset: null | string;
  readonly dlqPartition: null | number;
  readonly dlqTopic: null | string;
  readonly errorCode: null | string;
  readonly firstFailedAtUtc: string;
  readonly id: string;
  readonly lastFailedAtUtc: string;
  readonly messageId: null | string;
  readonly messageType: null | string;
  readonly replayedAtUtc: null | string;
  readonly schemaVersion: null | number;
  readonly source: string;
  readonly sourceOffset: null | string;
  readonly sourcePartition: null | number;
  readonly sourceTopic: null | string;
  readonly tenantId: null | string;
}

export interface OperationLogDetailsContextV1 {
  readonly clientIp: null | string;
  readonly clientPort: null | number;
  readonly requestCaptureState?: null | string;
  readonly requestSummary?: null | OperationLogExportRequestSummaryV1;
  readonly responseCaptureState?: null | string;
  readonly responseSummary?: null | OperationLogExportResponseSummaryV1;
  readonly schemaVersion: number;
  readonly serverIp: null | string;
  readonly serverPort: null | number;
}

export interface OperationLogDetailsResponse {
  readonly context: OperationLogDetailsContextV1;
  readonly detailsExpiresAtUtc: string;
  readonly id: string;
}

export interface OperationLogExportRequestSummaryV1 {
  readonly fromUtc: string;
  readonly statusCode: null | number;
  readonly succeeded: null | boolean;
  readonly toUtc: string;
}

export interface OperationLogExportResponseSummaryV1 {
  readonly includesSensitiveFields: boolean;
  readonly rowCount: number;
  readonly truncated: boolean;
}

export interface OperationLogResponse {
  readonly actionKey: string;
  readonly clientIpFingerprint: null | string;
  readonly durationMs: number;
  readonly httpMethod: string;
  readonly id: string;
  readonly occurredAtUtc: string;
  readonly permissionCode: null | string;
  readonly requestPath: string;
  readonly statusCode: number;
  readonly succeeded: boolean;
  readonly tenantId: null | string;
  readonly traceId: null | string;
  readonly userId: null | string;
}

export interface OrganizationAssignableUserResponse {
  readonly displayName: string;
  readonly id: string;
  readonly username: string;
}

export interface OrganizationPositionLevelResponse {
  readonly code: string;
  readonly createdAtUtc: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly isActive: boolean;
  readonly name: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface OrganizationPositionResponse {
  readonly code: string;
  readonly createdAtUtc: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly isActive: boolean;
  readonly name: string;
  readonly positionLevelCode: null | string;
  readonly positionLevelId: null | string;
  readonly positionLevelName: null | string;
  readonly unitCode: null | string;
  readonly unitId: null | string;
  readonly unitName: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface OrganizationReportingCandidate {
  readonly displayName: string;
  readonly id: string;
  readonly username: string;
}

export interface OrganizationReportingLineResponse {
  readonly employeeUserId: string;
  readonly managerDisplayName: null | string;
  readonly managerUserId: null | string;
  readonly revision: number;
  readonly updatedAtUtc: null | string;
  readonly updatedById: null | string;
}

export interface OrganizationUnitLeaderCandidateResponse {
  readonly displayName: string;
  readonly id: string;
  readonly username: string;
}

export interface OrganizationUnitLeadershipResponse {
  readonly isUnitActive: boolean;
  readonly leaderDisplayName?: null | string;
  readonly leaderUserId: null | string;
  readonly revision: number;
  readonly unitId: string;
  readonly unitVersion: number;
  readonly updatedAtUtc: null | string;
  readonly updatedById: null | string;
}

export interface OrganizationUnitResponse {
  readonly code: string;
  readonly createdAtUtc: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly isActive: boolean;
  readonly name: string;
  readonly parentId: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface OrganizationUserPositionResponse {
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly id: string;
  readonly isActive: boolean;
  readonly isPrimary: boolean;
  readonly personnelTags?: null | Array<string>;
  readonly positionCode: string;
  readonly positionId: string;
  readonly positionName: string;
  readonly professionalTitle?: null | string;
  readonly updatedAtUtc: null | string;
  readonly userId: string;
  readonly username: string;
  readonly version: number;
}

export interface OrganizationUserUnitResponse {
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly id: string;
  readonly isActive: boolean;
  readonly isPrimary: boolean;
  readonly unitCode: string;
  readonly unitId: string;
  readonly unitName: string;
  readonly updatedAtUtc: null | string;
  readonly userId: string;
  readonly username: string;
  readonly version: number;
}

export interface OutboundCallLogResponse {
  readonly destinationHostCategory: string;
  readonly durationMs: number;
  readonly id: string;
  readonly occurredAtUtc: string;
  readonly operationKey: string;
  readonly providerKey: string;
  readonly retryCount: number;
  readonly safeErrorCode: null | string;
  readonly statusCode: number;
  readonly succeeded: boolean;
  readonly tenantId: null | string;
  readonly traceId: null | string;
  readonly userId: null | string;
}

export interface OutboxBacklogSummaryResponse {
  readonly activeLeaseCount: number;
  readonly deadLetterCount: number;
  readonly dueRetryCount: number;
  readonly oldestDeadLetteredAtUtc: null | string;
  readonly oldestOccurredAtUtc: null | string;
  readonly pendingCount: number;
}

export interface PagedResultOfAccessLogResponse {
  readonly items: Array<AccessLogResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAdministrativeRegionResponse {
  readonly items: Array<AdministrativeRegionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiAgentToolCallListItem {
  readonly items: Array<AiAgentToolCallListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiChatSessionListItem {
  readonly items: Array<AiChatSessionListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiKnowledgeBaseResponse {
  readonly items: Array<AiKnowledgeBaseResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiKnowledgeDirectoryResponse {
  readonly items: Array<AiKnowledgeDirectoryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiKnowledgeDocumentResponse {
  readonly items: Array<AiKnowledgeDocumentResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiKnowledgeOrganizationCandidateResponse {
  readonly items: Array<AiKnowledgeOrganizationCandidateResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiKnowledgeRoleCandidateResponse {
  readonly items: Array<AiKnowledgeRoleCandidateResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiKnowledgeVersionResponse {
  readonly items: Array<AiKnowledgeVersionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiModelConfigListItem {
  readonly items: Array<AiModelConfigListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiPromptResponse {
  readonly items: Array<AiPromptResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiPromptVersionResponse {
  readonly items: Array<AiPromptVersionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfAiTenantQuotaListItem {
  readonly items: Array<AiTenantQuotaListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfCodeGenerationRunResponse {
  readonly items: Array<CodeGenerationRunResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfCodeGenerationTemplateResponse {
  readonly items: Array<CodeGenerationTemplateResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfConfigEntryResponse {
  readonly items: Array<ConfigEntryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfDataApprovalRequestResponse {
  readonly items: Array<DataApprovalRequestResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfDictItemResponse {
  readonly items: Array<DictItemResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfDictTypeResponse {
  readonly items: Array<DictTypeResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfEnterpriseRequestAttachmentResponse {
  readonly items: Array<EnterpriseRequestAttachmentResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfEnterpriseRequestReportResponse {
  readonly items: Array<EnterpriseRequestReportResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfEnterpriseRequestResponse {
  readonly items: Array<EnterpriseRequestResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfExceptionLogResponse {
  readonly items: Array<ExceptionLogResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfGoViewProjectSummaryResponse {
  readonly items: Array<GoViewProjectSummaryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfGoViewProjectVersionSummaryResponse {
  readonly items: Array<GoViewProjectVersionSummaryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfGuid {
  readonly items: Array<string>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostAnnouncementReadReceiptResponse {
  readonly items: Array<HostAnnouncementReadReceiptResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostAnnouncementResponse {
  readonly items: Array<HostAnnouncementResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostApiKeyResponse {
  readonly items: Array<HostApiKeyResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostDocumentAccessLogResponse {
  readonly items: Array<HostDocumentAccessLogResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostDocumentItemResponse {
  readonly items: Array<HostDocumentItemResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostDocumentPreviewTaskResponse {
  readonly items: Array<HostDocumentPreviewTaskResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostDocumentShareResponse {
  readonly items: Array<HostDocumentShareResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostDocumentVersionResponse {
  readonly items: Array<HostDocumentVersionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostFileReferenceClaimResponse {
  readonly items: Array<HostFileReferenceClaimResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostFileResponse {
  readonly items: Array<HostFileResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostJobDefinitionResponse {
  readonly items: Array<HostJobDefinitionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostJobExecutionResponse {
  readonly items: Array<HostJobExecutionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostJobScheduleResponse {
  readonly items: Array<HostJobScheduleResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostMenuResponse {
  readonly items: Array<HostMenuResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostOnlineSessionResponse {
  readonly items: Array<HostOnlineSessionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostReleaseNoteResponse {
  readonly items: Array<HostReleaseNoteResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostRoleResponse {
  readonly items: Array<HostRoleResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfHostUserResponse {
  readonly items: Array<HostUserResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfImportExportTaskResponse {
  readonly items: Array<ImportExportTaskResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfInboxMessageResponse {
  readonly items: Array<InboxMessageResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfK3CloudDocumentSyncResponse {
  readonly items: Array<K3CloudDocumentSyncResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfKafkaReplayOperationResponse {
  readonly items: Array<KafkaReplayOperationResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfMyReleaseNoteResponse {
  readonly items: Array<MyReleaseNoteResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfNotificationBindingResponse {
  readonly items: Array<NotificationBindingResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfNotificationDeliveryResponse {
  readonly items: Array<NotificationDeliveryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfNotificationProducerSceneResponse {
  readonly items: Array<NotificationProducerSceneResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfNotificationProviderProfileResponse {
  readonly items: Array<NotificationProviderProfileResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfNotificationQuotaPolicyResponse {
  readonly items: Array<NotificationQuotaPolicyResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfNotificationRegistrationProfileResponse {
  readonly items: Array<NotificationRegistrationProfileResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfNotificationTemplateResponse {
  readonly items: Array<NotificationTemplateResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOcrIdCardTaskResponse {
  readonly items: Array<OcrIdCardTaskResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOperationalDeadLetterResponse {
  readonly items: Array<OperationalDeadLetterResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOperationLogResponse {
  readonly items: Array<OperationLogResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationAssignableUserResponse {
  readonly items: Array<OrganizationAssignableUserResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationPositionLevelResponse {
  readonly items: Array<OrganizationPositionLevelResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationPositionResponse {
  readonly items: Array<OrganizationPositionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationReportingCandidate {
  readonly items: Array<OrganizationReportingCandidate>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationUnitLeaderCandidateResponse {
  readonly items: Array<OrganizationUnitLeaderCandidateResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationUnitResponse {
  readonly items: Array<OrganizationUnitResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationUserPositionResponse {
  readonly items: Array<OrganizationUserPositionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOrganizationUserUnitResponse {
  readonly items: Array<OrganizationUserUnitResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfOutboundCallLogResponse {
  readonly items: Array<OutboundCallLogResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfPaymentMerchantConfigListItem {
  readonly items: Array<PaymentMerchantConfigListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfPaymentOrderListItem {
  readonly items: Array<PaymentOrderListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfPaymentRefundListItem {
  readonly items: Array<PaymentRefundListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfPersonalScheduleResponse {
  readonly items: Array<PersonalScheduleResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfPrintingTemplateSummaryResponse {
  readonly items: Array<PrintingTemplateSummaryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfPrintingTemplateVersionSummaryResponse {
  readonly items: Array<PrintingTemplateVersionSummaryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfReceivedHostAnnouncementListItemResponse {
  readonly items: Array<ReceivedHostAnnouncementListItemResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfReportingDataSourceListItem {
  readonly items: Array<ReportingDataSourceListItem>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfReportingDefinitionSummaryResponse {
  readonly items: Array<ReportingDefinitionSummaryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfReportingDefinitionTenantGrantResponse {
  readonly items: Array<ReportingDefinitionTenantGrantResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfReportingDefinitionVersionSummaryResponse {
  readonly items: Array<ReportingDefinitionVersionSummaryResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfReportingExportTaskResponse {
  readonly items: Array<ReportingExportTaskResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfReportingPublishedDefinitionResponse {
  readonly items: Array<ReportingPublishedDefinitionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfSerialNumberRuleResponse {
  readonly items: Array<SerialNumberRuleResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfTenantPackageSummary {
  readonly items: Array<TenantPackageSummary>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfTenantSubscriptionResponse {
  readonly items: Array<TenantSubscriptionResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfTenantSummary {
  readonly items: Array<TenantSummary>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfWorkflowInstanceListItemResponse {
  readonly items: Array<WorkflowInstanceListItemResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfWorkflowRecoveryTaskResponse {
  readonly items: Array<WorkflowRecoveryTaskResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PagedResultOfWorkflowTodoListItemResponse {
  readonly items: Array<WorkflowTodoListItemResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface PauseWorkflowInstanceRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: null | string;
}

export interface PaymentMerchantConfigListItem {
  readonly channelKey: string;
  readonly createdAtUtc: string;
  readonly hasApiV3Key: boolean;
  readonly hasPrivateKey: boolean;
  readonly id: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly maskedAppId: string;
  readonly maskedCertificateSerialNo: string;
  readonly maskedMerchantId: string;
  readonly maskedNotifyUrl: string;
  readonly maskedReturnUrl: string;
  readonly name: string;
  readonly tenantId: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PaymentMerchantConfigResponse {
  readonly appId: string;
  readonly certificateSerialNo: string;
  readonly channelKey: string;
  readonly createdAtUtc: string;
  readonly hasApiV3Key: boolean;
  readonly hasPrivateKey: boolean;
  readonly id: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly merchantId: string;
  readonly name: string;
  readonly notifyUrl: string;
  readonly returnUrl: string;
  readonly tenantId: null | string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PaymentOrderCreationLookupResponse {
  readonly idempotencyKey: string;
  readonly order: PaymentOrderResponse;
  readonly readAtUtc: string;
}

export interface PaymentOrderListItem {
  readonly amountMinor: string;
  readonly channelKey: string;
  readonly codeUrl: null | string;
  readonly createdAtUtc: string;
  readonly currency: string;
  readonly description: null | string;
  readonly failMessage: null | string;
  readonly id: string;
  readonly merchantConfigId: string;
  readonly outTradeNo: string;
  readonly paidAtUtc: null | string;
  readonly providerTransactionId: null | string;
  readonly subject: string;
  readonly tenantId: string;
  readonly tradeStateKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PaymentOrderResponse {
  readonly amountMinor: string;
  readonly channelKey: string;
  readonly codeUrl: null | string;
  readonly createdAtUtc: string;
  readonly currency: string;
  readonly description: null | string;
  readonly failMessage: null | string;
  readonly id: string;
  readonly merchantConfigId: string;
  readonly outTradeNo: string;
  readonly paidAtUtc: null | string;
  readonly providerTransactionId: null | string;
  readonly subject: string;
  readonly tenantId: string;
  readonly tradeStateKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PaymentRefundListItem {
  readonly amountMinor: string;
  readonly completedAtUtc: null | string;
  readonly createdAtUtc: string;
  readonly currency: string;
  readonly failMessage: null | string;
  readonly id: string;
  readonly orderId: string;
  readonly outRefundNo: string;
  readonly outTradeNo: string;
  readonly providerRefundId: null | string;
  readonly reason: string;
  readonly refundStateKey: string;
  readonly tenantId: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PaymentRefundResponse {
  readonly amountMinor: string;
  readonly completedAtUtc: null | string;
  readonly createdAtUtc: string;
  readonly currency: string;
  readonly failMessage: null | string;
  readonly id: string;
  readonly merchantConfigId: string;
  readonly orderId: string;
  readonly outRefundNo: string;
  readonly outTradeNo: string;
  readonly providerRefundId: null | string;
  readonly reason: string;
  readonly refundStateKey: string;
  readonly tenantId: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PersonalScheduleResponse {
  readonly completedAtUtc: null | string;
  readonly content: string;
  readonly createdAtUtc: string;
  readonly endAtUtc: string;
  readonly id: string;
  readonly startAtUtc: string;
  readonly status: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PrepareAiFeedbackEvaluationRequest {
  readonly feedbackVersion: number;
  readonly reviewVersion: number;
  readonly sample: AiFeedbackEvaluationSample;
}

export interface PrepareAiKnowledgeEvaluationFeedback {
  readonly candidateToken: string;
}

export interface PreviewAiKnowledgeFaqFeedback {
  readonly feedbackId: string;
}

export interface PreviewAiKnowledgeFaqImport {
  readonly package: AiKnowledgeFaqTransferPackage;
}

export interface PreviewAiPersonalScheduleSources {
  readonly scheduleIds: Array<string>;
}

export interface PreviewGoViewProjectRequest {
  readonly versionNumber: null | number;
}

export interface PreviewPrintingTemplateRequest {
  readonly recordId?: null | string;
  readonly versionNumber: null | number;
}

export interface PreviewSerialNumberRequest {
  readonly atUtc: string;
  readonly pattern: string;
  readonly resetInterval?: SerialNumberResetInterval;
  readonly scope: SerialNumberRuleScope;
  readonly sequenceValue: number;
  readonly tenantIdentifier: null | string;
}

export interface PreviewWorkflowAssigneeRequest {
  readonly additionalUserIds?: null | Array<string>;
  readonly assigneePolicy: JsonElement;
  readonly initiatorUserId: null | string;
}

export interface PrintingFormFieldDefinition {
  readonly displayName: string;
  readonly fieldKey: string;
}

export interface PrintingFormSchemaDefinition {
  readonly description: string;
  readonly displayName: string;
  readonly fields: Array<PrintingFormFieldDefinition>;
  readonly formSchemaKey: string;
  readonly requiresRecordId?: boolean;
}

export interface PrintingPublishedTemplateResponse {
  readonly formSchemaKey: string;
  readonly requiresRecordId?: boolean;
  readonly templateId: string;
  readonly templateKey: string;
  readonly templateName: string;
  readonly versionNumber: number;
}

export interface PrintingTemplatePreviewResponse {
  readonly boundFields: Readonly<Record<string, unknown>>;
  readonly formSchemaKey: string;
  readonly generatedAtUtc: string;
  readonly html: string;
  readonly templateId: string;
  readonly templateKey: string;
  readonly templateName: string;
  readonly versionNumber: number;
}

export interface PrintingTemplateResponse {
  readonly createdAtUtc: string;
  readonly formSchemaKey: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly latestPublishedVersionNumber: number;
  readonly layoutHtml: string;
  readonly name: string;
  readonly templateKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PrintingTemplateSummaryResponse {
  readonly createdAtUtc: string;
  readonly formSchemaKey: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly latestPublishedVersionNumber: number;
  readonly name: string;
  readonly templateKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface PrintingTemplateVersionResponse {
  readonly changeNote: null | string;
  readonly id: string;
  readonly layoutHtml: string;
  readonly publishedAtUtc: string;
  readonly publishedByUserId: string;
  readonly templateId: string;
  readonly versionNumber: number;
}

export interface PrintingTemplateVersionSummaryResponse {
  readonly changeNote: null | string;
  readonly id: string;
  readonly publishedAtUtc: string;
  readonly publishedByUserId: string;
  readonly templateId: string;
  readonly versionNumber: number;
}

export interface ProblemDetails {
  readonly detail?: null | string;
  readonly instance?: null | string;
  readonly status?: null | number;
  readonly title?: null | string;
  readonly type?: null | string;
}

export interface ProposeWorkflowCollaborationGrantRequest {
  readonly idempotencyKey: string;
  readonly offer: JsonElement;
  readonly targetScopeKey: string;
  readonly targetTenantId: null | string;
}

export interface ProvisionTenantRequest {
  readonly domain: string;
  readonly identifier: string;
  readonly name: string;
  readonly tenantPackageId?: null | string;
}

export interface PublishAiKnowledgePublication {
  readonly snapshotHash: string;
  readonly version: number;
}

export interface PublishGoViewProjectRequest {
  readonly changeNote: null | string;
  readonly version: number;
}

export interface PublishHostAnnouncementRequest {
  readonly version: number;
}

export interface PublishHostReleaseNoteRequest {
  readonly version: number;
}

export interface PublishNotificationBindingRequest {
  readonly version: number;
}

export interface PublishNotificationProviderProfileRequest {
  readonly version: number;
}

export interface PublishNotificationTemplateRequest {
  readonly contentClassificationKey: string;
  readonly version: number;
}

export interface PublishPrintingTemplateRequest {
  readonly changeNote: null | string;
  readonly version: number;
}

export interface PublishReportingDefinitionRequest {
  readonly changeNote: null | string;
  readonly version: number;
}

export interface PublishWorkflowDefinitionRequest {
  readonly expectedRevision: number;
  readonly formVersionId: string;
}

export interface PublishWorkflowFormRequest {
  readonly expectedBindingRevision?: null | number;
  readonly expectedRevision: number;
  readonly rendererHash?: null | string;
  readonly targets?: null | Array<string>;
}

export interface PublishWorkflowWorkCalendarRequest {
  readonly expectedRevision: number;
}

export interface QuerySchemeConfiguration {
  readonly columns: Array<GridColumnPreference>;
  readonly descending: boolean;
  readonly filters: Array<QuerySchemeFilter>;
  readonly sortBy: string;
}

export interface QuerySchemeDefinition {
  readonly columnKeys: Array<string>;
  readonly filters: Array<QuerySchemeFilterDefinition>;
  readonly gridKey: string;
  readonly readPermission: string;
  readonly schemaVersion: number;
  readonly sortKeys: Array<string>;
  readonly supportsHost: boolean;
  readonly supportsTenant: boolean;
}

export interface QuerySchemeDetail {
  readonly configuration: null | QuerySchemeConfiguration;
  readonly summary: QuerySchemeSummary;
}

export interface QuerySchemeFilter {
  readonly fieldKey: string;
  readonly operatorKey: string;
  readonly value: string;
}

export interface QuerySchemeFilterDefinition {
  readonly fieldKey: string;
  readonly maxLength: number;
}

export interface QuerySchemeSummary {
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isCompatible: boolean;
  readonly isShared: boolean;
  readonly name: string;
  readonly ownerUserId: string;
  readonly schemaVersion: number;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface ReactivateTenantRequest {
  readonly version: number;
}

export interface ReadAiKnowledgeSearchContextRequest {
  readonly anchorSequence: number;
  readonly embeddingModelConfigId: string;
  readonly embeddingModelVersion: number;
  readonly radius: number;
  readonly source: AiKnowledgeSearchSource;
}

export interface ReadAiKnowledgeSearchRelationsRequest {
  readonly anchorSequence: number;
  readonly embeddingModelConfigId: string;
  readonly embeddingModelVersion: number;
  readonly source: AiKnowledgeSearchSource;
}

export interface ReassignWorkflowInstanceRequest {
  readonly assigneeUserId: string;
  readonly expectedRevision: number;
  readonly expectedTodoRevision: number;
  readonly idempotencyKey: string;
  readonly reason: null | string;
  readonly todoId: string;
}

export interface RecallWorkflowTodoDelegationRequest {
  readonly comment: null | string;
  readonly expectedFormRevision: number;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
}

export interface ReceivedHostAnnouncementDetailResponse {
  readonly audienceKind: string;
  readonly content: string;
  readonly id: string;
  readonly isRead: boolean;
  readonly kind: string;
  readonly publishedAtUtc: string;
  readonly publishedByUserId: null | string;
  readonly readAtUtc: null | string;
  readonly title: string;
}

export interface ReceivedHostAnnouncementListItemResponse {
  readonly audienceKind: string;
  readonly id: string;
  readonly isRead: boolean;
  readonly kind: string;
  readonly publishedAtUtc: string;
  readonly readAtUtc: null | string;
  readonly title: string;
}

export interface RecipientEndpointResponse {
  readonly createdAtUtc: string;
  readonly endpointKindKey: string;
  readonly id: string;
  readonly maskedValue: string;
  readonly providerProfileVersionId: string;
  readonly userId: string;
  readonly verificationStatusKey: string;
}

export interface ReconcileAiAgentRunRequest {
  readonly cachedInputTokens?: null | number;
  readonly clientRequestId: string;
  readonly evidenceDigest: string;
  readonly expectedVersion: number;
  readonly inputTokens?: null | number;
  readonly outputTokens?: null | number;
}

export interface ReconcileNotificationDeliveryRequest {
  readonly evidenceReference: string;
  readonly outcomeKey: string;
  readonly revision: number;
}

export interface ReconcileTenantQuotaUsageBaselineRequest {
  readonly afterTenantId?: null | string;
  readonly dryRun?: boolean;
  readonly metricCode?: null | string;
  readonly pageSize?: number;
}

export interface ReconcileTenantQuotaUsageBaselineResponse {
  readonly appliedCount: number;
  readonly candidateCount: number;
  readonly dryRun: boolean;
  readonly isComplete?: boolean;
  readonly nextAfterTenantId?: null | string;
  readonly tenantIds: Array<string>;
}

export interface ReconcileWorkflowConnectorRequest {
  readonly actionKey: string;
  readonly attemptId: null | string;
  readonly evidenceReference: null | string;
  readonly expectedInstanceRevision: number;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: string;
}

export interface ReconcileWorkflowRecoveryTaskRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: null | string;
}

export interface ReconcileWorkflowRouteRequest {
  readonly expectedInstanceRevision: number;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: string;
  readonly selectedTargetKey: null | string;
}

export interface RecoverDeadLetterRequest {
  readonly reason: string;
}

export interface RecoverDeadLetterResponse {
  readonly id: string;
  readonly outcome: string;
}

export interface RecoverRollbackRequest {
  readonly reason: string;
}

export interface RecoverWorkflowInstanceRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: string;
}

export interface RefineAiKnowledgeSearchRequest {
  readonly embeddingModelConfigId: string;
  readonly includeDiagnostics: boolean;
  readonly knowledgeBaseIds: Array<string>;
  readonly limit: number;
  readonly mode: string;
  readonly processingModelConfigId: string;
  readonly processingModelVersion: number;
  readonly query: string;
  readonly searchScope: AiKnowledgeSearchAnswerScope;
}

export interface ReleaseWorkflowTodoRequest {
  readonly comment?: null | string;
  readonly expectedFormRevision: number;
  readonly expectedPoolRevision: number;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly signatureFileId?: null | string;
}

export interface RepairEnterpriseRequestApprovalRequest {
  readonly expectedVersion: number;
  readonly reason: string;
  readonly workflowInstanceId: string;
}

export interface ReplaceHostRoleFieldGrantsRequest {
  readonly fieldKeys: Array<string>;
  readonly resourceKey: string;
  readonly version: number;
}

export interface ReplaceHostRoleMembersRequest {
  readonly candidateUserIds?: null | Array<string>;
  readonly userIds: Array<string>;
  readonly version: number;
}

export interface ReplaceHostRolePermissionsRequest {
  readonly permissionCodes: Array<string>;
  readonly version: number;
}

export interface ReplaceHostUserRolesRequest {
  readonly roleIds: Array<string>;
  readonly version: number;
}

export interface ReportingDataSourceListItem {
  readonly createdAtUtc: string;
  readonly hasPassword: boolean;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly lastTestedAtUtc: null | string;
  readonly lastTestMessage: null | string;
  readonly lastTestStatusKey: null | string;
  readonly maskedDatabaseName: string;
  readonly maskedServerEndpoint: string;
  readonly maskedUsername: string;
  readonly name: string;
  readonly providerKey: string;
  readonly tenantId: null | string;
  readonly trustServerCertificate: boolean;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface ReportingDataSourceResponse {
  readonly createdAtUtc: string;
  readonly databaseName: string;
  readonly hasPassword: boolean;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly lastTestedAtUtc: null | string;
  readonly lastTestMessage: null | string;
  readonly lastTestStatusKey: null | string;
  readonly name: string;
  readonly port: number;
  readonly providerKey: string;
  readonly serverHost: string;
  readonly tenantId: null | string;
  readonly trustServerCertificate: boolean;
  readonly updatedAtUtc: null | string;
  readonly username: string;
  readonly version: number;
}

export interface ReportingDefinitionResponse {
  readonly createdAtUtc: string;
  readonly dataSourceId: string;
  readonly definitionKey: string;
  readonly description: null | string;
  readonly groupId: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly latestPublishedVersionNumber: number;
  readonly layoutConfigJson: string;
  readonly name: string;
  readonly parameterSchema: Array<ReportingParameterSchemaEntry>;
  readonly queryPortKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface ReportingDefinitionSummaryResponse {
  readonly createdAtUtc: string;
  readonly dataSourceId: string;
  readonly definitionKey: string;
  readonly description: null | string;
  readonly groupId: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly latestPublishedVersionNumber: number;
  readonly name: string;
  readonly queryPortKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface ReportingDefinitionTenantGrantResponse {
  readonly createdAtUtc: string;
  readonly definitionId: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly tenantId: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface ReportingDefinitionVersionResponse {
  readonly changeNote: null | string;
  readonly dataSourceId: string;
  readonly definitionId: string;
  readonly id: string;
  readonly layoutConfigJson: string;
  readonly parameterSchema: Array<ReportingParameterSchemaEntry>;
  readonly publishedAtUtc: string;
  readonly publishedByUserId: string;
  readonly queryPortKey: string;
  readonly versionNumber: number;
}

export interface ReportingDefinitionVersionSummaryResponse {
  readonly changeNote: null | string;
  readonly dataSourceId: string;
  readonly definitionId: string;
  readonly id: string;
  readonly publishedAtUtc: string;
  readonly publishedByUserId: string;
  readonly queryPortKey: string;
  readonly versionNumber: number;
}

export interface ReportingExecutionColumnDefinition {
  readonly columnKey: string;
  readonly displayName: string;
}

export interface ReportingExecutionPageResponse {
  readonly columns: Array<ReportingExecutionColumnDefinition>;
  readonly commandTimeoutSeconds: number;
  readonly definitionId: string;
  readonly definitionKey: string;
  readonly definitionName: string;
  readonly executedAtUtc: string;
  readonly hasMore: boolean;
  readonly page: number;
  readonly pageSize: number;
  readonly queryPortKey: string;
  readonly rows: Array<ReportingExecutionRow>;
  readonly totalRows: null | number;
  readonly versionNumber: number;
}

export interface ReportingExecutionParameterValue {
  readonly parameterKey: string;
  readonly value: null | string;
}

export interface ReportingExecutionRow {
  readonly values: Readonly<Record<string, unknown>>;
}

export interface ReportingExportTaskDetailResponse {
  readonly completedAtUtc: null | string;
  readonly createdAtUtc: string;
  readonly definitionId: string;
  readonly definitionKey: string;
  readonly definitionName: string;
  readonly errorCode: null | string;
  readonly errorMessage: null | string;
  readonly formatKey: string;
  readonly id: string;
  readonly outputAvailabilityKey?: null | string;
  readonly outputFileId: null | string;
  readonly outputFileName: null | string;
  readonly parameters: Array<ReportingExecutionParameterValue>;
  readonly requestedByUserId: string;
  readonly rowCount: number;
  readonly statusKey: string;
  readonly version: number;
  readonly versionNumber: number;
}

export interface ReportingExportTaskResponse {
  readonly completedAtUtc: null | string;
  readonly createdAtUtc: string;
  readonly definitionId: string;
  readonly definitionKey: string;
  readonly definitionName: string;
  readonly errorCode: null | string;
  readonly errorMessage: null | string;
  readonly formatKey: string;
  readonly id: string;
  readonly outputFileName: null | string;
  readonly requestedByUserId: string;
  readonly rowCount: number;
  readonly statusKey: string;
  readonly versionNumber: number;
}

export interface ReportingGroupResponse {
  readonly createdAtUtc: string;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly parentId: null | string;
  readonly sortOrder: number;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface ReportingParameterSchemaEntry {
  readonly dataTypeKey: string;
  readonly defaultValue: null | string;
  readonly displayName: string;
  readonly isRequired: boolean;
  readonly parameterKey: string;
}

export interface ReportingPublishedDefinitionResponse {
  readonly definitionKey: string;
  readonly id: string;
  readonly name: string;
  readonly parameterSchema: Array<ReportingParameterSchemaEntry>;
  readonly versionNumber: number;
}

export interface ReportingPublishedVersionResponse {
  readonly definitionId: string;
  readonly definitionKey: string;
  readonly layoutConfigJson: string;
  readonly name: string;
  readonly parameterSchema: Array<ReportingParameterSchemaEntry>;
  readonly queryPortKey: string;
  readonly versionNumber: number;
}

export interface ReportingQueryPortDefinition {
  readonly description: string;
  readonly displayName: string;
  readonly parameters: Array<ReportingQueryPortParameterDefinition>;
  readonly queryPortKey: string;
  readonly supportedProviderKeys: Array<string>;
}

export interface ReportingQueryPortParameterDefinition {
  readonly dataTypeKey: string;
  readonly defaultValue: null | string;
  readonly displayName: string;
  readonly isRequired: boolean;
  readonly maximum: null | number;
  readonly minimum: null | number;
  readonly parameterKey: string;
}

export interface RequestAiKnowledgeFaqPublication {
  readonly effectiveFromUtc: string;
  readonly effectiveToUtc: string;
  readonly expectedHeadVersion: number;
  readonly expectedPublicationVersion: number;
  readonly expectedRevisionId: string;
  readonly requestKey: string;
  readonly versionId: string;
}

export interface RequestAiKnowledgePublication {
  readonly effectiveFromUtc: string;
  readonly effectiveToUtc: string;
  readonly expectedHeadVersion: number;
  readonly requestKey: string;
  readonly versionId: string;
}

export interface RequestWorkflowManualReminder {
  readonly expectedInstanceRevision: number;
  readonly expectedStepRevision: number;
  readonly idempotencyKey: string;
  readonly stepId: string;
}

export interface ResetHostUserPasswordRequest {
  readonly password: string;
}

export interface RestoreAiKnowledgeEvaluationSet {
  readonly expectedRevisionId: string;
  readonly expectedVersion: number;
  readonly requestKey: string;
  readonly revisionId: string;
}

export interface RestoreAiKnowledgeFaqDraft {
  readonly expectedHeadVersion: number;
  readonly expectedRevisionId: string;
  readonly requestKey: string;
  readonly revisionId: string;
}

export interface RestoreDiagnosticPolicyRequest {
  readonly configEntryVersion: number;
}

export interface RestoreHostDocumentItemRequest {
  readonly version: number;
}

export interface ResumeWorkflowInstanceRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: null | string;
}

export interface RetractHostReleaseNoteRequest {
  readonly version: number;
}

export interface RetryDataApprovalRequestBody {
  readonly version: number;
}

export interface RetryNotificationDeliveryRequest {
  readonly reason: string;
  readonly revision: number;
}

export interface RetryWorkflowRecoveryTaskRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: string;
}

export interface ReturnWorkflowTodoRequest {
  readonly comment: string;
  readonly expectedFormRevision: number;
  readonly expectedRevision: number;
  readonly fieldPatch: JsonElement;
  readonly idempotencyKey: string;
  readonly signatureFileId?: null | string;
  readonly targetStepId: string;
}

export interface RevealHostUserProfileFieldsRequest {
  readonly fieldKeys: Array<string>;
}

export interface RevealHostUserProfileFieldsResponse {
  readonly values: Readonly<Record<string, unknown>>;
}

export interface ReviewAiKnowledgeAnswerFeedbackRequest {
  readonly decisionKey: string;
  readonly feedbackVersion: number;
  readonly reviewVersion: number;
}

export interface ReviewAiKnowledgeEvaluationResult {
  readonly baselineSupportsReference: boolean;
  readonly candidateSupportsReference: boolean;
  readonly confirmHumanReview: boolean;
  readonly expectedVersion: number;
  readonly requestKey: string;
}

export interface ReviewAiKnowledgeEvaluationSet {
  readonly confirmIndependentRedactionReview: boolean;
  readonly decision: string;
  readonly expectedRevisionId: string;
  readonly expectedVersion: number;
  readonly requestKey: string;
}

export interface ReviewAiKnowledgePublication {
  readonly approve: boolean;
  readonly snapshotHash: string;
  readonly version: number;
}

export interface RevokeAiAgentDelegationRequest {
  readonly expectedVersion: number;
}

export interface RevokeAiKnowledgeIndexGrantRequest {
  readonly version: number;
}

export interface RevokeAllHostUserSessionsResponse {
  readonly displayName: string;
  readonly revokedSessionCount: number;
  readonly userId: string;
  readonly username: string;
}

export interface RevokeNotificationIntentRequest {
  readonly reason: string;
  readonly revision: number;
}

export interface RevokeSuperAdministratorRequest {
  readonly currentPassword: string;
  readonly totpCode?: null | string;
}

export interface RevokeWorkflowCollaborationGrantRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason: string;
}

export interface RollbackHostDocumentVersionRequest {
  readonly version: number;
}

export interface RollbackOperationResponse {
  readonly createdAtUtc: string;
  readonly eventType: string;
  readonly generation: string;
  readonly phase: EventDeliveryRollbackPhase;
  readonly schemaVersion: number;
  readonly updatedAtUtc: string;
}

export interface SaveAiKnowledgeEvaluationSet {
  readonly cases: Array<AiKnowledgeEvaluationCaseInput>;
  readonly confirmManualRedaction: boolean;
  readonly expectedRevisionId: null | string;
  readonly expectedVersion: number;
  readonly freeze: boolean;
  readonly name: string;
  readonly requestKey: string;
}

export interface SaveAiKnowledgeFaqDraft {
  readonly content: AiKnowledgeFaqContent;
  readonly expectedHeadVersion: number;
  readonly expectedRevisionId: string;
  readonly requestKey: string;
}

export interface SaveAiKnowledgeFolder {
  readonly name: string;
  readonly parentId: null | string;
  readonly version: number;
}

export interface SaveImportProfileRequest {
  readonly configuration: ImportColumnMappingRequest;
  readonly name: string;
  readonly version: number;
}

export interface SaveQuerySchemeRequest {
  readonly configuration: QuerySchemeConfiguration;
  readonly name: string;
  readonly schemaVersion: number;
  readonly version: number;
}

export interface SaveWorkflowDesignerAssetRequest {
  readonly designerJson: JsonElement;
  readonly expectedRevision: number;
  readonly formatVersion: number;
  readonly sourceCommit: string;
}

export interface SearchAiKnowledgeRequest {
  readonly documentIds: Array<string>;
  readonly embeddingModelConfigId: string;
  readonly embeddingModelVersion: number;
  readonly expectedSources: null | Array<AiKnowledgeSearchSource>;
  readonly includeDiagnostics: boolean;
  readonly knowledgeBaseIds: Array<string>;
  readonly limit: number;
  readonly query: string;
}

export interface SelectAiPromptVersionRequest {
  readonly revision: number;
  readonly versionId: string;
}

export interface SelfServiceProfileResponse {
  readonly accountType: string;
  readonly avatarFileId: null | string;
  readonly displayName: string;
  readonly profile: null | HostUserProfileResponse;
  readonly readableFieldKeys: Array<string>;
  readonly signatureFileId: null | string;
  readonly userId: string;
  readonly username: string;
  readonly userVersion: number;
  readonly writableFieldKeys: Array<string>;
}

export interface SelfTenantRegistrationResponse {
  readonly canContinue: boolean;
  readonly createdAtUtc: string;
  readonly errorCode: null | string;
  readonly id: string;
  readonly phase: string;
  readonly registrationWayName: null | string;
  readonly tenantId: string;
  readonly version: number;
}

export interface SendHostInboxMessageRequest {
  readonly content: string;
  readonly recipientUserId: string;
  readonly title: string;
}

export interface SendRecipientEndpointVerificationResponse {
  readonly expiresAtUtc: string;
  readonly resendAvailableAtUtc: string;
}

export interface SerialNumberPreviewResponse {
  readonly resetBucket: string;
  readonly sequenceValue: number;
  readonly value: string;
}

export type SerialNumberResetInterval = number;

export interface SerialNumberRuleResponse {
  readonly createdAtUtc: string;
  readonly createdByUserId: string;
  readonly description: null | string;
  readonly displayName: string;
  readonly displayOrder: number;
  readonly id: string;
  readonly isEnabled: boolean;
  readonly maximumValue: number;
  readonly minimumValue: number;
  readonly pattern: string;
  readonly resetInterval: SerialNumberResetInterval;
  readonly ruleKey: string;
  readonly scope: SerialNumberRuleScope;
  readonly updatedAtUtc: null | string;
  readonly updatedByUserId: null | string;
  readonly version: number;
}

export type SerialNumberRuleScope = number;

export interface SerialRuleDisableApprovalPreviewResponse {
  readonly afterSnapshotJson: string;
  readonly beforeSnapshotJson: string;
  readonly displayName: string;
  readonly ruleId: string;
  readonly ruleKey: string;
  readonly version: number;
}

export interface SerialRuleDisableApprovalSubmissionResponse {
  readonly afterSnapshotJson: string;
  readonly beforeSnapshotJson: null | string;
  readonly requestId: string;
  readonly requestVersion: number;
  readonly statusKey: string;
  readonly workflowDefinitionVersionId: string;
}

export interface SerialRuleFieldChange {
  readonly afterValue: null | string;
  readonly beforeValue: null | string;
  readonly changed: boolean;
  readonly fieldKey: string;
}

export interface SerialRuleUpdateApprovalPreviewResponse {
  readonly afterSnapshotJson: string;
  readonly beforeSnapshotJson: string;
  readonly changes: Array<SerialRuleFieldChange>;
  readonly displayName: string;
  readonly ruleId: string;
  readonly ruleKey: string;
}

export interface SerialRuleUpdateApprovalSubmissionResponse {
  readonly afterSnapshotJson: string;
  readonly beforeSnapshotJson: null | string;
  readonly changes: Array<SerialRuleFieldChange>;
  readonly requestId: string;
  readonly requestVersion: number;
  readonly statusKey: string;
  readonly workflowDefinitionVersionId: string;
}

export interface ServerInstanceCatalogEntry {
  readonly displayName: string;
  readonly hostRole: string;
  readonly instanceKey: string;
  readonly isCurrent: boolean;
  readonly runtimeQueryability: string;
}

export interface ServerRuntimeMetric {
  readonly availability: string;
  readonly doubleValue: null | number | string;
  readonly key: string;
  readonly label: string;
  readonly longValue: null | number;
  readonly unavailableReason: null | string;
  readonly unit: null | string;
}

export interface ServerRuntimeSnapshot {
  readonly applicationVersion: string;
  readonly capturedAtUtc: string;
  readonly displayName: string;
  readonly frameworkDescription: string;
  readonly hostRole: string;
  readonly instanceKey: string;
  readonly machineName: string;
  readonly metrics: Array<ServerRuntimeMetric>;
  readonly operatingSystemDescription: string;
  readonly processArchitecture: string;
  readonly processId: number;
  readonly processStartedAtUtc: string;
  readonly uptimeSeconds: number;
}

export interface SetAiKnowledgeAnswerFeedbackRequest {
  readonly citationIds: Array<string>;
  readonly ratingKey: string;
  readonly reasonKey: string;
  readonly version: number;
}

export interface SetAiKnowledgeDirectoryBatch {
  readonly items: Array<SetAiKnowledgeDirectoryItem>;
}

export interface SetAiKnowledgeDirectoryItem {
  readonly documentId: string;
  readonly folderId: null | string;
  readonly requestKey: string;
  readonly responsibleUserId: null | string;
  readonly tags: Array<string>;
  readonly version: number;
}

export interface SetAiKnowledgeDocumentMembersRequest {
  readonly userIds: Array<string>;
  readonly version: number;
}

export interface SetAiKnowledgeMembersRequest {
  readonly userIds: Array<string>;
  readonly version: number;
}

export interface SetAiKnowledgeOrganizationGrantsRequest {
  readonly organizationUnitIds: Array<string>;
  readonly version: number;
}

export interface SetAiKnowledgeRoleGrantsRequest {
  readonly roleIds: Array<string>;
  readonly version: number;
}

export interface SetDefaultQuerySchemeRequest {
  readonly schemeId: null | string;
  readonly version: number;
}

export interface SetHostDocumentPermissionsRequest {
  readonly documentId: string;
  readonly permissions: Array<HostDocumentPermissionEntry>;
  readonly version: number;
  readonly visibilityMode: string;
}

export interface SetNotificationProducerSceneEnabledRequest {
  readonly isEnabled: boolean;
  readonly version: number;
}

export interface SetNotificationProviderProfileEnabledRequest {
  readonly version: number;
}

export interface SetNotificationQuotaPolicyEnabledRequest {
  readonly isEnabled: boolean;
  readonly version: number;
}

export interface SetOrganizationReportingLineRequest {
  readonly expectedRevision: number;
  readonly managerUserId: null | string;
}

export interface SetOrganizationUnitLeadershipRequest {
  readonly expectedRevision: number;
  readonly expectedUnitVersion: number;
  readonly leaderUserId: null | string;
}

export interface SetPersonalScheduleStatusRequest {
  readonly status: string;
  readonly version: number;
}

export interface SetReportingDefinitionTenantGrantRequest {
  readonly expectedVersion: number;
  readonly isEnabled: boolean;
}

export interface SetWorkflowDefinitionStatusRequest {
  readonly expectedVersion: number;
  readonly statusKey: string;
}

export interface SetWorkflowFormStatusRequest {
  readonly expectedVersion: number;
  readonly statusKey: string;
}

export interface ShadowCapturePolicyResponse {
  readonly enabled: boolean;
  readonly eventType: null | string;
  readonly maximumEvents: null | number;
  readonly maximumPayloadBytes: null | number;
  readonly maximumWindowSeconds: null | number;
  readonly schemaVersion: null | number;
}

export interface ShadowCaptureResponse {
  readonly capturedBytes: number;
  readonly capturedCount: number;
  readonly closedAtUtc: null | string;
  readonly endReason: null | string;
  readonly eventType: string;
  readonly expiresAtUtc: string;
  readonly generation: string;
  readonly maxEvents: number;
  readonly maxPayloadBytes: number;
  readonly missingMetadataCount: number;
  readonly schemaVersion: number;
  readonly startedAtUtc: string;
  readonly state: string;
}

export interface ShareQuerySchemeRequest {
  readonly isShared: boolean;
  readonly version: number;
}

export interface SimulateWorkflowDefinitionRequest {
  readonly assigneeSelections?: null | Readonly<Record<string, unknown>>;
  readonly expectedRevision: number;
  readonly formVersionId: string;
  readonly values: JsonElement;
}

export interface StartShadowCaptureRequest {
  readonly eventType: string;
  readonly expectedGeneration: null | string;
  readonly maxEvents: number;
  readonly reason: string;
  readonly requestId: string;
  readonly schemaVersion: number;
  readonly windowSeconds: number;
}

export interface StartWorkflowInstanceRequest {
  readonly assigneeSelections?: null | Readonly<Record<string, unknown>>;
  readonly businessId: string;
  readonly businessTitle?: null | string;
  readonly businessType: string;
  readonly definitionVersionId: string;
  readonly idempotencyKey: string;
  readonly initialValues: JsonElement;
}

export interface StaticImportRowPreviewResult {
  readonly errorCode: null | string;
  readonly isValid: boolean;
  readonly lineNumber: number;
  readonly message: null | string;
}

export interface StaticImportSchemaDefinition {
  readonly displayName: string;
  readonly requiredPermission: string;
  readonly schemaKey: string;
  readonly scopeKey: string;
  readonly worksheets: Array<StaticImportWorksheetDefinition>;
}

export interface StaticImportWorksheetDefinition {
  readonly displayName: string;
  readonly headerColumns: Array<string>;
  readonly worksheetKey: string;
}

export type Stream = Blob;

export interface StreamAiChatMessageRequest {
  readonly content: string;
}

export interface SubmitSerialRuleDisableApprovalRequest {
  readonly idempotencyKey: string;
  readonly statusChange: ChangeSerialNumberRuleStatusRequest;
}

export interface SubmitSerialRuleUpdateApprovalRequest {
  readonly idempotencyKey: string;
  readonly update: UpdateSerialNumberRuleRequest;
}

export interface SubscriptionCheckoutResponse {
  readonly errorCode: null | string;
  readonly fulfillmentStateKey: string;
  readonly order: PaymentOrderResponse;
  readonly subscriptionId: string;
}

export interface SubscriptionFulfillmentStatusResponse {
  readonly attempt: number;
  readonly beneficiaryTenantId: string;
  readonly effectiveFromUtc: string;
  readonly errorCode: null | string;
  readonly nextAttemptAtUtc: null | string;
  readonly paymentOrderId: null | string;
  readonly readAtUtc: string;
  readonly stateKey: string;
  readonly subscriptionId: string;
  readonly updatedAtUtc: string;
}

export interface SuperAdministratorAuditResponse {
  readonly actorUserId: null | string;
  readonly eventType: string;
  readonly id: string;
  readonly occurredAtUtc: string;
  readonly resultCode: string;
  readonly succeeded: boolean;
  readonly targetUserId: string;
}

export interface SuperAdministratorChangeResponse {
  readonly changed: boolean;
  readonly targetUserId: string;
}

export interface SuperAdministratorResponse {
  readonly displayName: string;
  readonly isActive: boolean;
  readonly userId: string;
  readonly username: string;
}

export interface SuspendTenantRequest {
  readonly version: number;
}

export interface TenantBrandingResponse {
  readonly contactAddress: null | string;
  readonly contactEmail: null | string;
  readonly contactPhone: null | string;
  readonly copyright: null | string;
  readonly logoFileId: null | string;
  readonly systemTitle: null | string;
  readonly tenantId: string;
  readonly version: number;
}

export interface TenantEntitlementCatalogResponse {
  readonly code: string;
  readonly description: null | string;
  readonly entitlementType: string;
  readonly id: string;
  readonly isActive: boolean;
  readonly name: string;
  readonly version: number;
}

export interface TenantInitialAccount {
  readonly email?: null | string;
  readonly username: string;
}

export interface TenantInitialMember {
  readonly memberRole: string;
  readonly setPasswordByEmail: boolean;
  readonly status: string;
  readonly userId: string;
  readonly username: string;
}

export interface TenantPackageOfferResponse {
  readonly amountMinor: string;
  readonly currency: string;
  readonly durationDays: number;
  readonly entitlementIds: Array<string>;
  readonly isActive: boolean;
  readonly merchantConfigId: string;
  readonly packageId: string;
  readonly paymentTenantId: string;
  readonly seatLimit: string;
  readonly storageLimit: string;
  readonly version: number;
}

export interface TenantPackageSummary {
  readonly assignedTenantCount?: number;
  readonly code: string;
  readonly description: null | string;
  readonly id: string;
  readonly isActive: boolean;
  readonly name: string;
  readonly version: number;
}

export interface TenantQuotaUsageDiagnosticResponse {
  readonly authoritativeUsedValue: null | string;
  readonly bookUsedValue: null | string;
  readonly metricCode: string;
  readonly metricId: null | string;
  readonly observedDifference: null | string;
  readonly readAtUtc: string;
  readonly reservedValue: null | string;
  readonly state: string;
  readonly tenantId: string;
  readonly tenantIsActive: boolean;
}

export interface TenantQuotaUsageItemResponse {
  readonly id: string;
  readonly limitValue: string;
  readonly metricCode: string;
  readonly periodKey: string;
  readonly reservedValue: string;
  readonly usedValue: string;
}

export interface TenantQuotaUsageSummaryResponse {
  readonly metrics: Array<TenantQuotaUsageItemResponse>;
  readonly readAtUtc: string;
  readonly tenantId: string;
  readonly tenantIsActive: boolean;
}

export interface TenantRuntimeBrandingResponse {
  readonly contactAddress: null | string;
  readonly contactEmail: null | string;
  readonly contactPhone: null | string;
  readonly copyright: null | string;
  readonly hasLogo: boolean;
  readonly systemTitle: null | string;
}

export interface TenantSubscriptionInvoiceResponse {
  readonly amountMinor: string;
  readonly currency: string;
  readonly effectiveFromUtc: string;
  readonly effectiveToUtc: string;
  readonly offerVersion: number;
  readonly packageId: string;
  readonly paymentOrderId: null | string;
  readonly phase: string;
  readonly readAtUtc: string;
  readonly renewalOfSubscriptionId: null | string;
  readonly renewalSourceVersion: null | number;
  readonly seatLimit: string;
  readonly storageLimit: string;
  readonly subject: string;
  readonly subscriptionId: string;
  readonly tenantId: string;
}

export interface TenantSubscriptionRenewalPreviewResponse {
  readonly effectiveFromUtc: string;
  readonly offer: TenantPackageOfferResponse;
  readonly readAtUtc: string;
  readonly sourcePackageId: string;
  readonly sourceSubscriptionId: string;
  readonly sourceVersion: number;
  readonly tenantId: string;
}

export interface TenantSubscriptionResponse {
  readonly cancelledAtUtc: null | string;
  readonly currentPeriodEndUtc: string;
  readonly currentPeriodStartUtc: string;
  readonly id: string;
  readonly packageId: null | string;
  readonly status: string;
  readonly tenantId: string;
  readonly trialEndsAtUtc: null | string;
  readonly version: number;
}

export interface TenantSummary {
  readonly defaultLocale?: string;
  readonly domain: string;
  readonly id: string;
  readonly identifier: string;
  readonly isActive: boolean;
  readonly lifecycleStatus?: string;
  readonly name: string;
  readonly ownerUserId?: null | string;
  readonly provisioningStatus?: string;
  readonly provisioningStep?: null | string;
  readonly tenantPackageCode?: null | string;
  readonly tenantPackageId?: null | string;
  readonly tenantPackageName?: null | string;
  readonly version: number;
}

export interface TestAiModelConfigResult {
  readonly message: string;
  readonly succeeded: boolean;
}

export interface TestAiModelEmbeddingRequest {
  readonly batchInputs: null | Array<string>;
  readonly input: null | string;
}

export interface TestAiModelEmbeddingResult {
  readonly dimensions: number;
  readonly inputCount: number;
  readonly inputTokens: null | number;
  readonly message: string;
  readonly succeeded: boolean;
}

export interface TestK3CloudConnectionConfigResult {
  readonly message: string;
  readonly succeeded: boolean;
}

export interface TestOcrProviderConfigResult {
  readonly message: string;
  readonly succeeded: boolean;
}

export interface TestReportingDataSourceResult {
  readonly message: string;
  readonly succeeded: boolean;
}

export interface TokenResponse {
  readonly accessToken: string;
  readonly expiresAtUtc: string;
  readonly tokenType: string;
}

export interface TotpEnrollmentStatusResponse {
  readonly isEnabled: boolean;
  readonly isEnrolled: boolean;
}

export interface TransferWorkflowTodoRequest {
  readonly assigneeUserId: string;
  readonly comment: null | string;
  readonly expectedFormRevision: number;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly signatureFileId?: null | string;
}

export interface TriggerHostJobChainRequest {
  readonly successorIds: Array<string>;
}

export interface UpdateAdministrativeRegionRequest {
  readonly cityCode: null | string;
  readonly displayOrder: number;
  readonly latitude: null | number | string;
  readonly level: number;
  readonly longitude: null | number | string;
  readonly mergerName: null | string;
  readonly name: string;
  readonly parentId: null | string;
  readonly pinYin: null | string;
  readonly regionType: null | string;
  readonly remark: null | string;
  readonly shortName: null | string;
  readonly version: number;
  readonly zipCode: null | string;
}

export interface UpdateAiChatSessionRequest {
  readonly title: string;
  readonly version: number;
}

export interface UpdateAiKnowledgeBaseRequest {
  readonly description: null | string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly version: number;
}

export interface UpdateAiKnowledgeDocumentRequest {
  readonly description: null | string;
  readonly title: string;
  readonly version: number;
}

export interface UpdateAiKnowledgePolicyRequest {
  readonly dataClassification: string;
  readonly embeddingModelConfigId: null | string;
  readonly embeddingModelVersion: null | number;
  readonly generationModelConfigId: null | string;
  readonly generationModelVersion: null | number;
  readonly version: number;
}

export interface UpdateAiMcpRemoteConnectionRequest {
  readonly clearServiceToken: boolean;
  readonly displayName: string;
  readonly endpointUrl: string;
  readonly isEnabled: boolean;
  readonly oAuthScopesJson: null | string;
  readonly serviceToken: null | string;
  readonly version: number;
}

export interface UpdateAiModelConfigRequest {
  readonly apiKey: null | string;
  readonly clearApiKey: boolean;
  readonly endpointBaseUrl: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly modelId: string;
  readonly name: string;
  readonly organizationId: null | string;
  readonly providerKey: string;
  readonly version: number;
}

export interface UpdateAiTenantQuotaRequest {
  readonly isEnabled: boolean;
  readonly monthlyRequestLimit: null | number;
  readonly monthlyTokenLimit: null | number;
  readonly version: number;
}

export interface UpdateCodeGenerationTemplateRequest {
  readonly description: null | string;
  readonly name: string;
  readonly schema: CodeGenerationPreviewRequest;
  readonly version: number;
}

export interface UpdateConfigEntryRequest {
  readonly description: null | string;
  readonly displayName: string;
  readonly displayOrder: number;
  readonly groupName: null | string;
  readonly value: string;
  readonly version: number;
}

export interface UpdateDataApprovalScenarioBindingBody {
  readonly isEnabled: boolean;
  readonly version: null | number;
  readonly workflowDefinitionVersionId: null | string;
}

export interface UpdateDiagnosticPolicyRequest {
  readonly configEntryVersion: number;
  readonly pressureState: string;
  readonly rules: Array<DiagnosticPolicyRuleRequest>;
}

export interface UpdateDictItemRequest {
  readonly color: null | string;
  readonly displayOrder: number;
  readonly label: string;
  readonly version: number;
}

export interface UpdateDictTypeRequest {
  readonly description: null | string;
  readonly displayOrder: number;
  readonly name: string;
  readonly version: number;
}

export interface UpdateEnterpriseRequestRequest {
  readonly applicantUserId: string;
  readonly requestNumber: string;
  readonly status: string;
  readonly title: string;
  readonly totalAmount: string;
  readonly version: string;
}

export interface UpdateGoViewProjectRequest {
  readonly canvasJson: string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly version: number;
}

export interface UpdateHostAnnouncementRequest {
  readonly audienceKind?: null | string;
  readonly content: string;
  readonly kind?: null | string;
  readonly targetOrganizations?: null | Array<HostAnnouncementTargetOrganization>;
  readonly targetUserIds?: null | Array<string>;
  readonly title: string;
  readonly version: number;
}

export interface UpdateHostDocumentCategoryRequest {
  readonly code: null | string;
  readonly color: null | string;
  readonly description: null | string;
  readonly icon: null | string;
  readonly name: string;
  readonly parentId: null | string;
  readonly sortOrder: number;
  readonly version: number;
}

export interface UpdateHostDocumentItemRequest {
  readonly categoryId: null | string;
  readonly description: null | string;
  readonly sort: number;
  readonly tagIds: Array<string>;
  readonly thumbnail: null | string;
  readonly title: string;
  readonly version: number;
}

export interface UpdateHostDocumentShareStatusRequest {
  readonly isEnabled: boolean;
  readonly version: number;
}

export interface UpdateHostDocumentTagRequest {
  readonly code: null | string;
  readonly color: null | string;
  readonly description: null | string;
  readonly icon: null | string;
  readonly isHot?: boolean;
  readonly isRecommended?: boolean;
  readonly name: string;
  readonly version: number;
}

export interface UpdateHostDocumentVersionRetentionRequest {
  readonly batchSize: number;
  readonly maximumRetainedHistoryVersions: number;
  readonly minimumRetainedVersionsPerItem: number;
  readonly pollSeconds: number;
  readonly version?: number;
}

export interface UpdateHostFileMetadataRequest {
  readonly expectedRevision: number;
  readonly folderId: null | string;
  readonly originalFileName: string;
}

export interface UpdateHostFolderRequest {
  readonly displayOrder: number;
  readonly expectedRevision: number;
  readonly name: string;
}

export interface UpdateHostJobDefinitionRequest {
  readonly allowConcurrentExecutions: boolean;
  readonly args: null | HttpJobArgs;
  readonly description: null | string;
  readonly displayName: string;
  readonly executionTimeoutSeconds?: null | number;
  readonly groupName: null | string;
  readonly handlerKind: string;
  readonly maxConcurrentExecutions?: null | number;
  readonly retryCount?: null | number;
  readonly retryDelaySeconds?: null | number;
  readonly version: number;
}

export interface UpdateHostJobScheduleRequest {
  readonly args: null | string;
  readonly cronExpression: null | string;
  readonly description?: null | string;
  readonly endTime: null | string;
  readonly misfirePolicy: string;
  readonly oneTimeAtUtc: null | string;
  readonly policy?: null | JobSchedulePolicy;
  readonly startTime: null | string;
  readonly successorIds?: null | Array<string>;
  readonly timeZoneId: string;
  readonly triggerKind: string;
  readonly version: number;
}

export interface UpdateHostMenuRequest {
  readonly caption: string;
  readonly componentKey: string;
  readonly displayOrder: number;
  readonly icon: string;
  readonly isAffix?: boolean;
  readonly isEmbedded?: boolean;
  readonly isHidden?: boolean;
  readonly isKeepAlive?: boolean;
  readonly linkUrl?: null | string;
  readonly menuType?: string;
  readonly parentId: null | string;
  readonly path: string;
  readonly redirect?: null | string;
  readonly remark?: null | string;
  readonly requiredPermission: string;
  readonly title: string;
  readonly version: number;
}

export interface UpdateHostReleaseNoteRequest {
  readonly content: string;
  readonly title: string;
  readonly version: number;
  readonly versionLabel: string;
}

export interface UpdateHostRoleDataScopeRequest {
  readonly dataScopeKind: string;
  readonly tenantId?: null | string;
  readonly unitIds: null | Array<string>;
  readonly version: number;
}

export interface UpdateHostRoleRequest {
  readonly name: string;
  readonly version: number;
}

export interface UpdateHostTenantPackageRequest {
  readonly description: null | string;
  readonly name: string;
  readonly requestId?: null | string;
  readonly version: number;
}

export interface UpdateHostTenantRequest {
  readonly name: string;
  readonly version: number;
}

export interface UpdateHostUserRequest {
  readonly accountType?: null | string;
  readonly displayName: string;
  readonly profile?: null | HostUserProfileWriteRequest;
  readonly version: number;
}

export interface UpdateK3CloudConnectionConfigRequest {
  readonly acctId: string;
  readonly baseUrl: string;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly lcid: number;
  readonly name: string;
  readonly password: null | string;
  readonly username: string;
  readonly version: number;
}

export interface UpdateLocaleRequest {
  readonly locale: string;
  readonly profileVersion: number;
}

export interface UpdateMyNotificationPreferenceRequest {
  readonly channelKey: string;
  readonly channelOptedOut: boolean;
  readonly marketingConsentGranted: boolean;
  readonly quietHoursJson: null | string;
}

export interface UpdateNotificationBindingRequest {
  readonly channelKey: string;
  readonly dispatchModeKey: string;
  readonly producerKey: string;
  readonly sceneKey: string;
  readonly targets: Array<NotificationBindingTargetInput>;
  readonly version: number;
}

export interface UpdateNotificationProducerSceneRequest {
  readonly allowedChannelKeys: Array<string>;
  readonly emergencyOverrideAllowed: boolean;
  readonly policyCategoryKey: string;
  readonly version: number;
}

export interface UpdateNotificationProviderProfileRequest {
  readonly nonSecretConfig: JsonElement;
  readonly secretReference: null | string;
  readonly version: number;
}

export interface UpdateNotificationQuotaPolicyRequest {
  readonly maxCount: number;
  readonly version: number;
  readonly windowSeconds: number;
}

export interface UpdateNotificationTemplateRequest {
  readonly draftBody: NotificationTemplateBody;
  readonly draftSubject: string;
  readonly parameterSchema: NotificationTemplateParameterSchema;
  readonly version: number;
}

export interface UpdateOcrProviderConfigRequest {
  readonly apiKey: null | string;
  readonly baseUrl: string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly version: number;
}

export interface UpdateOrganizationPositionLevelRequest {
  readonly displayOrder: number;
  readonly name: string;
  readonly version: number;
}

export interface UpdateOrganizationPositionRequest {
  readonly displayOrder: number;
  readonly name: string;
  readonly version: number;
}

export interface UpdateOrganizationUnitRequest {
  readonly displayOrder: number;
  readonly name: string;
  readonly parentId: null | string;
  readonly version: number;
}

export interface UpdateOrganizationUserPositionRequest {
  readonly isPrimary: boolean;
  readonly personnelTags?: null | Array<string>;
  readonly professionalTitle?: null | string;
  readonly version: number;
}

export interface UpdateOrganizationUserUnitRequest {
  readonly isPrimary: boolean;
  readonly version: number;
}

export interface UpdatePaymentMerchantConfigRequest {
  readonly apiV3Key: null | string;
  readonly appId: string;
  readonly certificateSerialNo: string;
  readonly channelKey: string;
  readonly clearApiV3Key: boolean;
  readonly clearPrivateKey: boolean;
  readonly isDefault: boolean;
  readonly isEnabled: boolean;
  readonly merchantId: string;
  readonly name: string;
  readonly notifyUrl: string;
  readonly privateKeyPem: null | string;
  readonly returnUrl: string;
  readonly version: number;
}

export interface UpdatePersonalScheduleRequest {
  readonly content: string;
  readonly endAtUtc: string;
  readonly startAtUtc: string;
  readonly version: number;
}

export interface UpdatePrintingTemplateRequest {
  readonly isEnabled: boolean;
  readonly layoutHtml: string;
  readonly name: string;
  readonly version: number;
}

export interface UpdateReportingDataSourceRequest {
  readonly databaseName: string;
  readonly isEnabled: boolean;
  readonly name: string;
  readonly password: null | string;
  readonly port: number;
  readonly providerKey: string;
  readonly serverHost: string;
  readonly trustServerCertificate: boolean;
  readonly username: string;
  readonly version: number;
}

export interface UpdateReportingDefinitionRequest {
  readonly dataSourceId: string;
  readonly description: null | string;
  readonly groupId: string;
  readonly isEnabled: boolean;
  readonly layoutConfigJson: null | string;
  readonly name: string;
  readonly parameterSchema: Array<ReportingParameterSchemaEntry>;
  readonly queryPortKey: string;
  readonly version: number;
}

export interface UpdateReportingGroupRequest {
  readonly isEnabled: boolean;
  readonly name: string;
  readonly parentId: null | string;
  readonly sortOrder: number;
  readonly version: number;
}

export interface UpdateSelfServiceProfileRequest {
  readonly displayName: null | string;
  readonly profile: null | HostUserProfileWriteRequest;
  readonly userVersion: null | number;
}

export interface UpdateSerialNumberRuleRequest {
  readonly description: null | string;
  readonly displayName: string;
  readonly displayOrder: number;
  readonly isEnabled: boolean;
  readonly maximumValue: number;
  readonly minimumValue: number;
  readonly pattern: string;
  readonly resetInterval: SerialNumberResetInterval;
  readonly scope: SerialNumberRuleScope;
  readonly version: number;
}

export interface UpdateTenantBrandingRequest {
  readonly contactAddress: null | string;
  readonly contactEmail: null | string;
  readonly contactPhone: null | string;
  readonly copyright: null | string;
  readonly systemTitle: null | string;
  readonly version: number;
}

export interface UpdateWorkflowDefinitionDraftRequest {
  readonly businessTitleTemplate?: null | string;
  readonly draft: WorkflowDefinitionDraft;
  readonly expectedRevision: number;
}

export interface UpdateWorkflowFormDraftRequest {
  readonly draft: WorkflowFormSchema;
  readonly expectedRevision: number;
}

export interface UpdateWorkflowWorkCalendarRequest {
  readonly displayName: string;
  readonly draft: WorkflowWorkCalendarDraft;
  readonly expectedRevision: number;
}

export interface UpsertTenantPackageOfferRequest {
  readonly amountMinor: string;
  readonly currency: string;
  readonly durationDays: number;
  readonly entitlementIds: Array<string>;
  readonly isActive: boolean;
  readonly merchantConfigId: string;
  readonly paymentTenantId: string;
  readonly seatLimit: string;
  readonly storageLimit: string;
  readonly version: number;
}

export interface VerifyCutoverRequest {
  readonly eventType: string;
  readonly reason: string;
  readonly schemaVersion: number;
}

export interface VerifyRecipientEndpointCodeRequest {
  readonly code: string;
}

export interface VoteWorkflowTodoRequest {
  readonly choiceKey: string;
  readonly comment: null | string;
  readonly expectedBallotRevision: number;
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly signatureFileId?: null | string;
  readonly values: JsonElement;
}

export interface WithdrawAiKnowledgePublication {
  readonly expectedHeadVersion: number;
  readonly publicationId: string;
}

export interface WithdrawWorkflowInstanceRequest {
  readonly expectedRevision: number;
  readonly idempotencyKey: string;
  readonly reason?: null | string;
}

export interface WorkflowApprovalGroupProgressResponse {
  readonly approvalModeKey: string;
  readonly approvedCount: number;
  readonly cancelledCount: number;
  readonly groupKey: string;
  readonly groupName: null | string;
  readonly id: string;
  readonly isCurrentGroup: boolean;
  readonly memberCount: number;
  readonly pendingCount: number;
  readonly rejectedCount: number;
  readonly requiredApprovalCount: number;
  readonly sequenceNo: number;
  readonly statusKey: string;
}

export interface WorkflowAssigneePreviewResponse {
  readonly users: Array<WorkflowRecipientCandidateResponse>;
}

export interface WorkflowBusinessActionCatalogItemResponse {
  readonly actionHash: string;
  readonly actionKey: string;
  readonly actionVersion: number;
  readonly businessType: string;
  readonly ownerKey: string;
  readonly placementKey: string;
}

export interface WorkflowBusinessActionCatalogResponse {
  readonly items: Array<WorkflowBusinessActionCatalogItemResponse>;
}

export interface WorkflowCcDetailResponse {
  readonly fields: Array<WorkflowCcFieldResponse>;
  readonly id: string;
  readonly instanceId: string;
  readonly nodeKey: string;
  readonly stepId: null | string;
}

export interface WorkflowCcFieldResponse {
  readonly fieldKey: string;
  readonly fieldTypeKey: string;
  readonly value: null | JsonElement;
}

export interface WorkflowCcReadResponse {
  readonly id: string;
  readonly readAtUtc: string;
}

export interface WorkflowCcResponse {
  readonly businessId: string;
  readonly businessTitle: null | string;
  readonly businessType: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly instanceId: string;
  readonly nodeKey: string;
  readonly readAtUtc: null | string;
  readonly stepId: null | string;
}

export interface WorkflowClaimPoolPageResponse {
  readonly items: Array<WorkflowClaimPoolResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface WorkflowClaimPoolResponse {
  readonly businessId: string;
  readonly businessTitle: null | string;
  readonly businessType: string;
  readonly claimCycle: number;
  readonly createdAtUtc: string;
  readonly definitionKey: string;
  readonly dueAtUtc: null | string;
  readonly id: string;
  readonly instanceId: string;
  readonly nodeKey: string;
  readonly revision: number;
}

export interface WorkflowClaimProgressResponse {
  readonly allowRelease: boolean;
  readonly claimCycle: number;
  readonly poolRevision: number;
  readonly poolStatusKey: string;
}

export interface WorkflowCollaborationGrantResponse {
  readonly acceptance: null | JsonElement;
  readonly acceptedAtUtc: null | string;
  readonly createdAtUtc: string;
  readonly expiresAtUtc: string;
  readonly id: string;
  readonly offer: JsonElement;
  readonly policyHash: null | string;
  readonly revision: number;
  readonly revokedAtUtc: null | string;
  readonly revokedById: null | string;
  readonly revokedByScopeKey: null | string;
  readonly sourceActorId: string;
  readonly sourceTenantScopeKey: string;
  readonly statusKey: string;
  readonly targetActorId: null | string;
  readonly targetSummary: null | JsonElement;
  readonly targetTenantScopeKey: string;
}

export interface WorkflowConnectorAttemptResponse {
  readonly completedAtUtc: null | string;
  readonly errorKey: null | string;
  readonly httpStatusCode: null | number;
  readonly id: string;
  readonly leaseGeneration: number;
  readonly outcomeKey: null | string;
  readonly responseHash: null | string;
  readonly startedAtUtc: string;
  readonly statusKey: string;
}

export interface WorkflowConnectorCallPageResponse {
  readonly items: Array<WorkflowConnectorCallResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface WorkflowConnectorCallResponse {
  readonly appliedFormRevision: null | number;
  readonly applyAttemptCount: number;
  readonly attemptCount: number;
  readonly attempts: Array<WorkflowConnectorAttemptResponse>;
  readonly cancellationRequested: boolean;
  readonly completedAtUtc: null | string;
  readonly connectorKey: string;
  readonly connectorVersion: number;
  readonly createdAtUtc: string;
  readonly errorKey: null | string;
  readonly id: string;
  readonly inputFormRevision: number;
  readonly instanceId: string;
  readonly modeKey: string;
  readonly nodeKey: string;
  readonly requiresReconciliation: boolean;
  readonly revision: number;
  readonly statusKey: string;
}

export interface WorkflowConnectorCatalogItemResponse {
  readonly allowNewBindings: boolean;
  readonly connectorKey: string;
  readonly connectorVersion: number;
  readonly inputParameters: Array<WorkflowConnectorParameterResponse>;
  readonly maximumAttempts: number;
  readonly outputParameters: Array<WorkflowConnectorParameterResponse>;
  readonly supportsIdempotency: boolean;
  readonly timeoutSeconds: number;
}

export interface WorkflowConnectorCatalogResponse {
  readonly items: Array<WorkflowConnectorCatalogItemResponse>;
}

export interface WorkflowConnectorParameterResponse {
  readonly constraints: Readonly<Record<string, unknown>>;
  readonly fieldTypeKey: string;
  readonly parameterKey: string;
  readonly required: boolean;
}

export interface WorkflowConnectorResolutionResponse {
  readonly actionKey: string;
  readonly callId: string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly instanceId: string;
  readonly instanceRevision: number;
  readonly instanceStatusKey: string;
  readonly revision: number;
  readonly statusKey: string;
}

export interface WorkflowDefinitionDraft {
  readonly nodes: Array<WorkflowNodeDraft>;
  readonly schemaVersion: number;
  readonly workflowKindKey?: string;
}

export interface WorkflowDefinitionResponse {
  readonly businessTitleTemplate: null | string;
  readonly createdAtUtc: string;
  readonly definitionKey: string;
  readonly draft: WorkflowDefinitionDraft;
  readonly draftRevision: number;
  readonly id: string;
  readonly latestPublishedVersionId: null | string;
  readonly statusKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface WorkflowDefinitionVersionResponse {
  readonly businessTitleTemplate: null | string;
  readonly canonicalJson: string;
  readonly contentHash: string;
  readonly definitionId: string;
  readonly formVersionId: string;
  readonly id: string;
  readonly publishedAtUtc: string;
  readonly publishedById: string;
  readonly schemaVersion: number;
  readonly versionNumber: number;
}

export interface WorkflowDesignerAssetResponse {
  readonly contentHash: string;
  readonly designerJson: JsonElement;
  readonly draftRevision: number;
  readonly formatVersion: number;
  readonly formId: string;
  readonly sourceCommit: string;
}

export interface WorkflowExecutionLogResponse {
  readonly createdAtUtc: string;
  readonly fromStatusKey: null | string;
  readonly id: string;
  readonly instanceId: string;
  readonly stepId: null | string;
  readonly toStatusKey: string;
  readonly transitionKey: string;
}

export interface WorkflowFormAttachmentUploadResponse {
  readonly contentHash: null | string;
  readonly contentType: string;
  readonly fileId: string;
  readonly originalFileName: string;
  readonly sizeBytes: number;
}

export interface WorkflowFormComponentCatalogResponse {
  readonly adapterVersion: number;
  readonly catalogVersion: number;
  readonly components: Array<WorkflowFormComponentResponse>;
  readonly schemaVersion: number;
}

export interface WorkflowFormComponentResponse {
  readonly constraintKeys: Array<string>;
  readonly designable: boolean;
  readonly executable: boolean;
  readonly fieldTypeKey: string;
  readonly publishable: boolean;
}

export interface WorkflowFormField {
  readonly constraints: Readonly<Record<string, unknown>>;
  readonly fieldKey: string;
  readonly fieldTypeKey: string;
  readonly required: boolean;
}

export interface WorkflowFormResponse {
  readonly createdAtUtc: string;
  readonly draft: WorkflowFormSchema;
  readonly draftRevision: number;
  readonly formKey: string;
  readonly id: string;
  readonly latestPublishedVersionId: null | string;
  readonly statusKey: string;
  readonly updatedAtUtc: null | string;
  readonly version: number;
}

export interface WorkflowFormSchema {
  readonly adapterVersion: number;
  readonly schemaVersion: number;
  readonly sections: Array<WorkflowFormSection>;
}

export interface WorkflowFormSection {
  readonly fields: Array<WorkflowFormField>;
  readonly sectionKey: string;
}

export interface WorkflowFormVersionResponse {
  readonly adapterVersion: number;
  readonly componentCatalogVersion: number;
  readonly contentHash: string;
  readonly formDefinitionId: string;
  readonly formSchemaJson: string;
  readonly id: string;
  readonly publishedAtUtc: string;
  readonly publishedById: string;
  readonly schemaVersion: number;
  readonly versionNumber: number;
  readonly webRenderSchemaJson: string;
}

export interface WorkflowGatewayJoinBranchResponse {
  readonly arrivedAtUtc: null | string;
  readonly branchKey: string;
}

export interface WorkflowGatewayJoinResponse {
  readonly arrivedBranchCount: number;
  readonly branches: Array<WorkflowGatewayJoinBranchResponse>;
  readonly forkNodeKey: string;
  readonly gatewayTypeKey: string;
  readonly id: string;
  readonly joinNodeKey: string;
  readonly requiredBranchCount: number;
  readonly statusKey: string;
}

export interface WorkflowInstanceListItemResponse {
  readonly businessId: string;
  readonly businessTitle: null | string;
  readonly businessType: string;
  readonly completedAtUtc: null | string;
  readonly definitionKey: string;
  readonly definitionVersionId: string;
  readonly id: string;
  readonly startedAtUtc: string;
  readonly startedById: string;
  readonly statusKey: string;
}

export interface WorkflowInstanceResponse {
  readonly activeNodeKey?: null | string;
  readonly activeTodoId: null | string;
  readonly approvalModeKey?: null | string;
  readonly approvedCount?: null | number;
  readonly businessId: string;
  readonly businessTitle: null | string;
  readonly businessType: string;
  readonly definitionVersionId: string;
  readonly dueAtUtc?: null | string;
  readonly escalatedAtUtc?: null | string;
  readonly formVersionId: string;
  readonly gatewayJoins?: null | Array<WorkflowGatewayJoinResponse>;
  readonly id: string;
  readonly pendingCount?: null | number;
  readonly rejectedCount?: null | number;
  readonly reminderCount?: number;
  readonly requiredApprovalCount?: null | number;
  readonly revision: number;
  readonly startedAtUtc: string;
  readonly statusKey: string;
  readonly timeoutStatusKey?: string;
  readonly withdrawal?: null | WorkflowWithdrawalAvailabilityResponse;
}

export interface WorkflowManualReminderResponse {
  readonly acceptedAtUtc: string;
  readonly instanceRevision: number;
  readonly manualSequence: number;
  readonly recipientCount: number;
  readonly requestId: string;
  readonly stepId: string;
  readonly stepRevision: number;
}

export interface WorkflowManualReminderTargetResponse {
  readonly actionLabel?: null | string;
  readonly activeTodoCount: number;
  readonly canRemind: boolean;
  readonly lastRequestedAtUtc: null | string;
  readonly manualCount: number;
  readonly nodeKey: string;
  readonly nodeTypeKey: string;
  readonly stepId: string;
  readonly stepRevision: number;
}

export interface WorkflowManualReminderTargetsResponse {
  readonly instanceRevision: number;
  readonly items: Array<WorkflowManualReminderTargetResponse>;
}

export interface WorkflowNodeDraft {
  readonly awaitActivityNodeKeys?: null | Array<string>;
  readonly config: JsonElement;
  readonly nodeKey: string;
  readonly nodeSchemaVersion: number;
  readonly nodeTypeKey: string;
}

export interface WorkflowNodeTypeCatalogResponse {
  readonly catalogVersion: number;
  readonly definitionSchemaVersion: number;
  readonly nodeTypes: Array<WorkflowNodeTypeResponse>;
}

export interface WorkflowNodeTypeResponse {
  readonly configurationProperties?: Array<string>;
  readonly designable: boolean;
  readonly executable: boolean;
  readonly hasDefaultBranch?: null | boolean;
  readonly maximumBranches?: null | number;
  readonly minimumBranches?: null | number;
  readonly nodeSchemaVersion: number;
  readonly nodeTypeKey: string;
  readonly publishable: boolean;
  readonly supportsFieldPolicies: boolean;
}

export interface WorkflowOperationsBacklogResponse {
  readonly items: Array<WorkflowOperationsWorkResponse>;
  readonly observedAtUtc: string;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface WorkflowOperationsStepResponse {
  readonly definitionKey: string;
  readonly definitionVersionId: string;
  readonly dueAtUtc: null | string;
  readonly dwellSeconds: number;
  readonly id: string;
  readonly instanceId: string;
  readonly instanceStatusKey: string;
  readonly isOverdue: boolean;
  readonly nodeKey: string;
  readonly nodeTypeKey: string;
  readonly pausedAtUtc: null | string;
  readonly slaStatusKey: null | string;
  readonly startedAtUtc: string;
  readonly statusKey: string;
}

export interface WorkflowOperationsStepsResponse {
  readonly items: Array<WorkflowOperationsStepResponse>;
  readonly observedAtUtc: string;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface WorkflowOperationsWorkResponse {
  readonly attemptCount: number;
  readonly definitionKey: string;
  readonly definitionVersionId: string;
  readonly dueAtUtc: string;
  readonly id: string;
  readonly instanceId: string;
  readonly instanceStatusKey: string;
  readonly isReady: boolean;
  readonly leaseExpiresAtUtc: null | string;
  readonly nodeKey: string;
  readonly statusKey: string;
}

export interface WorkflowPendingStart {
  readonly callId: string;
  readonly createdAtUtc: string;
  readonly definitionVersionId: string;
  readonly itemId: string;
  readonly nodeKey: string;
  readonly nodeName: string;
  readonly parentInstanceId: string;
  readonly revision: number;
  readonly sequenceNo: number;
}

export interface WorkflowPendingStartPage {
  readonly hasMore: boolean;
  readonly items: Array<WorkflowPendingStart>;
  readonly page: number;
}

export interface WorkflowPositionCandidatePageResponse {
  readonly items: Array<WorkflowPositionCandidateResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface WorkflowPositionCandidateResponse {
  readonly code: string;
  readonly id: string;
  readonly name: string;
}

export interface WorkflowRecipientCandidatePageResponse {
  readonly items: Array<WorkflowRecipientCandidateResponse>;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
}

export interface WorkflowRecipientCandidateResponse {
  readonly displayName: string;
  readonly id: string;
  readonly username: string;
}

export interface WorkflowRecoveryTaskResponse {
  readonly attemptCount: number;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly instanceId: string;
  readonly kindKey: string;
  readonly lastError: null | string;
  readonly leaseExpiresAtUtc: null | string;
  readonly leaseGeneration: number;
  readonly leaseOwnerKey: null | string;
  readonly nextAttemptAtUtc: null | string;
  readonly revision: number;
  readonly statusKey: string;
  readonly stepId: null | string;
  readonly updatedAtUtc: string;
}

export interface WorkflowRouteDecisionResponse {
  readonly appliedAtUtc: null | string;
  readonly continuationWorkId: null | string;
  readonly createdAtUtc: string;
  readonly id: string;
  readonly instanceId: string;
  readonly instanceRevision: number;
  readonly instanceStatusKey: string;
  readonly nextNodeKey: null | string;
  readonly nodeKey: string;
  readonly normalNextNodeKey: string;
  readonly revision: number;
  readonly selectedTargetKey: null | string;
  readonly sourceExecutionEpochId: string;
  readonly statusKey: string;
  readonly targetExecutionEpochId: null | string;
  readonly targets: Array<WorkflowRouteTargetResponse>;
}

export interface WorkflowRouteResolutionResponse {
  readonly continuationWorkId: string;
  readonly executionEpochId: string;
  readonly nextNodeKey: string;
  readonly routeId: string;
}

export interface WorkflowRouteTargetResponse {
  readonly maximumIterations: number;
  readonly nodeKey: string;
  readonly reenters: boolean;
  readonly regionKey: string;
  readonly targetKey: string;
}

export interface WorkflowSignatureUploadResponse {
  readonly contentHash: null | string;
  readonly fileId: string;
  readonly sizeBytes: number;
}

export interface WorkflowSimulationResponse {
  readonly compiledContentHash: string;
  readonly definitionId: string;
  readonly draftContentHash: string;
  readonly draftRevision: number;
  readonly evaluatedAtUtc: string;
  readonly formContentHash: string;
  readonly formVersionId: string;
  readonly reachesEnd: boolean;
  readonly sampleContentHash: string;
  readonly trace: Array<WorkflowSimulationTraceResponse>;
}

export interface WorkflowSimulationSelectionsResponse {
  readonly definitionId: string;
  readonly draftRevision: number;
  readonly formVersionId: string;
  readonly items: Array<WorkflowStarterSelectionDescriptorResponse>;
}

export interface WorkflowSimulationTraceResponse {
  readonly branchKey: null | string;
  readonly errorCode: null | string;
  readonly fixedDefinitionVersionId: null | string;
  readonly memberCount: number;
  readonly nodeKey: string;
  readonly nodeTypeKey: string;
  readonly outcomeKey: string;
}

export interface WorkflowStarterSelectionDescriptorResponse {
  readonly maximumUsers: number;
  readonly modeKey: string;
  readonly nodeKey: string;
  readonly nodeName: string;
  readonly rangeKey: string;
  readonly selectionKey: string;
}

export interface WorkflowStarterSelectionsResponse {
  readonly definitionVersionId: string;
  readonly items: Array<WorkflowStarterSelectionDescriptorResponse>;
}

export interface WorkflowTaskProgressResponse {
  readonly cancelledCount: number;
  readonly completedCount: number;
  readonly completionModeKey: string;
  readonly memberCount: number;
  readonly pendingCount: number;
  readonly requiredCompletionCount: number;
}

export interface WorkflowTodoCountersignChainResponse {
  readonly chainId: string;
  readonly directionKey: string;
  readonly items: Array<WorkflowTodoCountersignItemResponse>;
  readonly statusKey: string;
}

export interface WorkflowTodoCountersignItemResponse {
  readonly assigneeUserId: string;
  readonly itemId: string;
  readonly sequenceNo: number;
  readonly statusKey: string;
  readonly todoId: null | string;
}

export interface WorkflowTodoDelegationResponse {
  readonly canRecall: boolean;
  readonly createdAtUtc: string;
  readonly formRevision: number;
  readonly originalAssigneeUserId: string;
  readonly originTodoId: string;
  readonly proxyRevision: number;
  readonly proxyTodoId: string;
  readonly proxyUserId: string;
  readonly statusKey: string;
}

export interface WorkflowTodoDelegationStateResponse {
  readonly delegation: null | WorkflowTodoDelegationResponse;
}

export interface WorkflowTodoDetailResponse {
  readonly actionLabels?: null | Readonly<Record<string, unknown>>;
  readonly activityKindKey?: string;
  readonly allowedActions?: Array<string>;
  readonly approvalGroups?: Array<WorkflowApprovalGroupProgressResponse>;
  readonly approvalModeKey: string;
  readonly approvedCount: number;
  readonly assigneeUserId: string;
  readonly attachmentNames?: null | Readonly<Record<string, unknown>>;
  readonly claimProgress?: null | WorkflowClaimProgressResponse;
  readonly commentRequired?: boolean;
  readonly fieldPolicies: Readonly<Record<string, unknown>>;
  readonly formSchema: JsonElement;
  readonly formVersionId: string;
  readonly id: string;
  readonly instanceId: string;
  readonly pendingCount: number;
  readonly rejectedCount: number;
  readonly requiredApprovalCount: number;
  readonly revision: number;
  readonly signRequired?: boolean;
  readonly statusKey: string;
  readonly stepId: string;
  readonly submission: JsonElement;
  readonly submissionRevision: number;
  readonly taskProgress?: null | WorkflowTaskProgressResponse;
  readonly voteForm?: null | WorkflowVoteFormResponse;
  readonly voteProgress?: null | WorkflowVoteProgressResponse;
}

export interface WorkflowTodoListItemResponse {
  readonly arrivedAtUtc: string;
  readonly businessId: string;
  readonly businessTitle: null | string;
  readonly businessType: string;
  readonly completedAtUtc: null | string;
  readonly definitionKey: string;
  readonly id: string;
  readonly instanceId: string;
  readonly instanceStatusKey: string;
  readonly nodeKey: string;
  readonly resultActionKey: null | string;
  readonly revision: number;
  readonly statusKey: string;
  readonly stepId: string;
}

export interface WorkflowTodoReturnTargetResponse {
  readonly assigneeUserId: null | string;
  readonly completedAtUtc: string;
  readonly nodeKey: string;
  readonly stepId: string;
}

export interface WorkflowTodoRuntimeResponse {
  readonly actionLabels?: null | Readonly<Record<string, unknown>>;
  readonly activityKindKey?: string;
  readonly allowedActions?: Array<string>;
  readonly approvalGroups?: Array<WorkflowApprovalGroupProgressResponse>;
  readonly approvalModeKey: string;
  readonly approvedCount: number;
  readonly assigneeUserId: string;
  readonly attachmentNames?: null | Readonly<Record<string, unknown>>;
  readonly claimProgress?: null | WorkflowClaimProgressResponse;
  readonly commentRequired?: boolean;
  readonly fieldPolicies: Readonly<Record<string, unknown>>;
  readonly formSchema: JsonElement;
  readonly formSchemaHash: string;
  readonly formVersionId: string;
  readonly id: string;
  readonly instanceId: string;
  readonly pendingCount: number;
  readonly rejectedCount: number;
  readonly requiredApprovalCount: number;
  readonly revision: number;
  readonly signRequired?: boolean;
  readonly statusKey: string;
  readonly stepId: string;
  readonly submission: JsonElement;
  readonly submissionRevision: number;
  readonly taskProgress?: null | WorkflowTaskProgressResponse;
  readonly voteForm?: null | WorkflowVoteFormResponse;
  readonly voteProgress?: null | WorkflowVoteProgressResponse;
  readonly webRenderJson?: null | JsonElement;
}

export interface WorkflowVoteFormResponse {
  readonly allowAbstain: boolean;
  readonly choiceKey: null | string;
  readonly fieldPolicies: Readonly<Record<string, unknown>>;
  readonly formSchema: JsonElement;
  readonly formSchemaHash: string;
  readonly formVersionId: string;
  readonly readOnly: boolean;
  readonly revision: number;
  readonly values: JsonElement;
  readonly webRenderJson: null | JsonElement;
}

export interface WorkflowVoteProgressResponse {
  readonly abstainCount: null | number;
  readonly cancelledCount: number;
  readonly closesAtUtc: null | string;
  readonly memberCount: number;
  readonly noCount: null | number;
  readonly pendingCount: number;
  readonly requiredParticipationCount: number;
  readonly statusKey: string;
  readonly submittedCount: number;
  readonly unsubmittedCount: null | number;
  readonly yesCount: null | number;
}

export interface WorkflowWithdrawalAvailabilityResponse {
  readonly canWithdraw: boolean;
  readonly modeKey: string;
}

export interface WorkflowWorkCalendarDraft {
  readonly exceptions?: null | Array<WorkflowWorkCalendarException>;
  readonly schemaVersion: number;
  readonly timeZoneKey: string;
  readonly weekdays: Array<WorkflowWorkCalendarWeekday>;
}

export interface WorkflowWorkCalendarException {
  readonly date: string;
  readonly ranges: Array<WorkflowWorkCalendarRange>;
}

export interface WorkflowWorkCalendarPageResponse {
  readonly items: Array<WorkflowWorkCalendarSummary>;
  readonly nextAfterId: null | string;
}

export interface WorkflowWorkCalendarRange {
  readonly end: string;
  readonly start: string;
}

export interface WorkflowWorkCalendarResponse {
  readonly calendarKey: string;
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly draft: WorkflowWorkCalendarDraft;
  readonly id: string;
  readonly latestVersionId: null | string;
  readonly latestVersionNumber: null | number;
  readonly revision: number;
  readonly updatedAtUtc: string;
}

export interface WorkflowWorkCalendarSummary {
  readonly calendarKey: string;
  readonly createdAtUtc: string;
  readonly displayName: string;
  readonly id: string;
  readonly latestVersionId: null | string;
  readonly latestVersionNumber: null | number;
  readonly revision: number;
  readonly timeZoneKey: null | string;
  readonly updatedAtUtc: string;
}

export interface WorkflowWorkCalendarVersionPageResponse {
  readonly items: Array<WorkflowWorkCalendarVersionSummary>;
  readonly nextBeforeVersionNumber: null | number;
}

export interface WorkflowWorkCalendarVersionResponse {
  readonly calendar: WorkflowWorkCalendarDraft;
  readonly calendarId: string;
  readonly contentHash: string;
  readonly id: string;
  readonly publishedAtUtc: string;
  readonly timeZoneKey: string;
  readonly versionNumber: number;
}

export interface WorkflowWorkCalendarVersionSummary {
  readonly calendarId: string;
  readonly contentHash: string;
  readonly id: string;
  readonly publishedAtUtc: string;
  readonly timeZoneKey: string;
  readonly versionNumber: number;
}

export interface WorkflowWorkCalendarWeekday {
  readonly dayOfWeek: number;
  readonly ranges: Array<WorkflowWorkCalendarRange>;
}
