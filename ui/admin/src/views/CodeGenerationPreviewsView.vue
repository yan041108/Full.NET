<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue';
import { useRoute } from 'vue-router';
import { ElButton, ElCard, ElInput, ElMessageBox, ElSwitch, ElTag } from 'element-plus';
import 'element-plus/theme-chalk/el-switch.css';
import {
  isCodeGenerationPreviewRequest,
  isCodeGenerationRunApplyPlanResponse,
  isCodeGenerationRunApplyRequest,
  isFullNetProblemDetails,
  isPendingCodeGenerationRollbackApply,
  buildCodeGenerationRollbackApplyRunIds,
  type CodeGenerationIntegrationTarget,
  type CodeGenerationPreviewArtifact,
  type CodeGenerationPreviewRequest,
  type CodeGenerationPreviewResponse,
  type CodeGenerationRunResponse,
  type CodeGenerationRunApplyPlanResponse,
  type CodeGenerationRunApplyRequest,
  type CodeGenerationWorkspaceStateResponse,
  type CodeGenerationRunPublicationResponse,
  type CodeGenerationPublicationStatus,
  type CodeGenerationTemplateResponse,
  type FullNetProblemDetails
} from '@fullnet/client-contracts';
import { useHostOperationScope } from '../composables/useHostOperationScope';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { codegenMutationPolicyText } from '../i18n/codegen-mutation-policy';
import PermissionGate from '../components/PermissionGate.vue';
import {
  applyTrackedCodeGeneration,
  prepareTrackedCodeGenerationApply,
  getCodeGenerationWorkspaceState,
  recoverCodeGenerationWorkspace,
  downloadCodeGenerationArtifacts,
  executeTrackedCodeGenerationRollback,
  listCodeGenerationRuns,
  previewTrackedCodeGeneration,
  retryCodeGenerationPublication
} from '../api/code-generation-runs';
import {
  getCodeGenerationTemplate,
  listCodeGenerationTemplates
} from '../api/code-generation-templates';
import { syncCodeGenerationCatalogColumns } from '../api/code-generation-catalog';
import type { CodeGenerationCatalogColumnSyncResponse } from '@fullnet/client-contracts';

const session = useSessionStore();
const route = useRoute();
const { t, locale } = useAdminI18n();
const mutationText = (key: Parameters<typeof codegenMutationPolicyText>[1]) => codegenMutationPolicyText(locale.value, key);
const initialSchema = JSON.stringify({
  ownerKey: 'acme',
  moduleKey: 'catalog',
  entityKey: 'product',
  databaseTableName: 'acme_catalog_product',
  rootNamespace: 'Acme.Modules.Catalog',
  clrTypeName: 'Product',
  apiResourceName: 'products',
  permissionResourceName: 'products',
  dataScope: 'TenantRequired',
  entityCapabilities: { deleteMode: 'hard.delete', hasCreatedAudit: true, hasUpdatedAudit: false,
    hasDeletedAudit: false, hasVersion: true, ownershipMode: 'none', hasMutationPolicy: false },
  scene: 'single',
  relationships: [],
  columns: [
    { databaseName: 'CreatedAtUtc', clrPropertyName: 'CreatedAtUtc', jsonPropertyName: 'createdAtUtc',
      scalarType: 'DateTimeUtc', isNullable: false, maxLength: null, numericPrecision: null, numericScale: null },
    { databaseName: 'CreatedById', clrPropertyName: 'CreatedById', jsonPropertyName: 'createdById',
      scalarType: 'Uuid', isNullable: false, maxLength: null, numericPrecision: null, numericScale: null },
    {
      databaseName: 'Id',
      clrPropertyName: 'Id',
      jsonPropertyName: 'id',
      scalarType: 'Uuid',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null
    },
    {
      databaseName: 'TenantId',
      clrPropertyName: 'TenantId',
      jsonPropertyName: 'tenantId',
      scalarType: 'Uuid',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null
    },
    {
      databaseName: 'Name',
      clrPropertyName: 'Name',
      jsonPropertyName: 'displayName',
      scalarType: 'String',
      isNullable: false,
      maxLength: 200,
      numericPrecision: null,
      numericScale: null
    },
    {
      databaseName: 'IsActive',
      clrPropertyName: 'IsActive',
      jsonPropertyName: 'isActive',
      scalarType: 'Boolean',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null
    },
    {
      databaseName: 'Version',
      clrPropertyName: 'Version',
      jsonPropertyName: 'version',
      scalarType: 'Int64',
      isNullable: false,
      maxLength: null,
      numericPrecision: null,
      numericScale: null
    }
  ]
}, null, 2);
const schemaText = ref(initialSchema);
const editableSchema = computed(() => {
  try {
    const value: unknown = JSON.parse(schemaText.value);
    return isCodeGenerationPreviewRequest(value) ? value : undefined;
  } catch { return undefined; }
});
const canSetMutationPolicy = computed(() => editableSchema.value?.entityCapabilities?.hasVersion === true);
const mutationPolicyEnabled = computed(() => editableSchema.value?.entityCapabilities?.hasMutationPolicy === true);

/** 只改显式能力标志并撤销旧预览确认，不替用户猜测删除、审计或所有权语义。 */
function setMutationPolicy(value: string | number | boolean): void {
  const schema = editableSchema.value;
  if (typeof value !== 'boolean' || !schema?.entityCapabilities || !canSetMutationPolicy.value) return;
  schemaText.value = JSON.stringify({ ...schema, entityCapabilities: { ...schema.entityCapabilities, hasMutationPolicy: value } }, null, 2);
  invalidateReviewedPreview();
}
const preview = ref<CodeGenerationPreviewResponse>();
const selectedPath = ref('');
const loading = ref(false);
const problem = ref<FullNetProblemDetails>();
const templates = ref<CodeGenerationTemplateResponse[]>([]);
const selectedTemplate = ref<CodeGenerationTemplateResponse>();
const templateLoading = ref(false);
const runs = ref<CodeGenerationRunResponse[]>([]);
const runLoading = ref(false);
const applying = ref(false);
const reviewedPlan = ref<CodeGenerationRunApplyPlanResponse>();
const pendingApply = ref<CodeGenerationRunApplyRequest>();
const applyAttempted = ref(false);
const rollingBackId = ref<string>();
const publishingId = ref<string>();
const lastPublication = ref<CodeGenerationRunPublicationResponse>();
const workspaceState = ref<CodeGenerationWorkspaceStateResponse>();
const workspaceProblem = ref<FullNetProblemDetails>();
const checkingWorkspace = ref(false);
const workspaceBlocked = computed(() => checkingWorkspace.value || !!workspaceProblem.value
  || !!workspaceState.value?.pendingOperationId || (canReadRuns.value && !workspaceState.value));
// 已发出的请求允许在原工作区推进版本后重放，同一账号切换到另一个工作区时必须保留原请求。
const retryWorkspaceChanged = computed(() => applyAttempted.value && !!reviewedPlan.value && !!workspaceState.value
  && reviewedPlan.value.workspaceId !== workspaceState.value.workspaceId);
const recoveringWorkspace = ref(false);
const workspaceRecovered = ref(false);
const workspacePhaseLabels = {
  idle: 'codeGeneration.workspacePhase.idle', prepared: 'codeGeneration.workspacePhase.prepared',
  committing: 'codeGeneration.workspacePhase.committing', locally_applied: 'codeGeneration.workspacePhase.locally_applied',
  recovery_required: 'codeGeneration.workspacePhase.recovery_required', recovered: 'codeGeneration.workspacePhase.recovered',
  completed: 'codeGeneration.workspacePhase.completed'
} as const;
const publicationLabels = {
  disabled: 'codeGeneration.publication.disabled',
  local_only: 'codeGeneration.publication.local_only',
  pending: 'codeGeneration.publication.pending',
  published: 'codeGeneration.publication.published',
  unavailable: 'codeGeneration.publication.unavailable'
} as const;
const publicationLabel = (status: CodeGenerationPublicationStatus): string => t(publicationLabels[status]);
const reviewedPreview = ref<{
  runId: string;
  artifactCount: number;
}>();
const integrationEnabled = ref(false);
const emptyTarget = (): CodeGenerationIntegrationTarget => ({
  moduleName: '',
  moduleProjectPath: '',
  moduleEntryPointPath: '',
  compositionProjectPath: '',
  compositionCatalogPath: '',
  vueRouterPath: '',
  authorizationContributorPath: '',
  clientRoute: {
    routePath: '',
    vueRouteName: '',
    vueComponentPath: ''
  }
});
const integrationTarget = ref(emptyTarget());
const canReadTemplates = computed(
  () => session.can('codegen.templates.read')
);
const canReadRuns = computed(() => session.can('codegen.runs.read'));
const canExecuteRuns = computed(() => session.can('codegen.runs.execute'));
const canApplyRuns = computed(() => session.can('codegen.runs.apply'));
const canRollbackRuns = computed(() => session.can('codegen.runs.rollback'));
const canDownloadRuns = computed(() => session.can('codegen.runs.download'));
const canReadCatalog = computed(() => session.can('codegen.catalog.read'));
const catalogSyncLoading = ref(false);
const catalogSyncPreview = ref<CodeGenerationCatalogColumnSyncResponse>();

const selectedArtifact = computed<CodeGenerationPreviewArtifact | undefined>(
  () => preview.value?.artifacts.find(
    artifact => artifact.path === selectedPath.value
  )
);

const downloadingRunId = ref<string>();
const writing = computed(() => applying.value || recoveringWorkspace.value || !!rollingBackId.value || !!publishingId.value);
const scope = useHostOperationScope(session, 'codegen.previews.read', resetView, resumeView);
const { canRead: canAccess } = scope;
type RequestScope = ReturnType<typeof scope.begin>;
let previewRequest: RequestScope;
let planRequest: RequestScope;
let syncRequest: RequestScope;
let templateRequest: RequestScope;
let historyRequest: RequestScope;
let schemaRevision = 0;

function begin(permission: string): RequestScope {
  return canAccess.value ? scope.begin(permission) : undefined;
}

function resetView(): void {
  // 清理内存中的旧会话数据，不删除原账号等待核对的幂等请求。
  schemaRevision++;
  previewRequest = planRequest = syncRequest = templateRequest = historyRequest = undefined;
  templates.value = [];
  selectedTemplate.value = undefined;
  schemaText.value = initialSchema;
  preview.value = undefined;
  selectedPath.value = '';
  catalogSyncPreview.value = undefined;
  reviewedPreview.value = undefined;
  reviewedPlan.value = undefined;
  pendingApply.value = undefined;
  applyAttempted.value = false;
  runs.value = [];
  workspaceState.value = undefined;
  workspaceProblem.value = undefined;
  workspaceRecovered.value = false;
  lastPublication.value = undefined;
  problem.value = undefined;
  rollingBackId.value = publishingId.value = downloadingRunId.value = undefined;
  loading.value = templateLoading.value = runLoading.value = catalogSyncLoading.value = false;
  applying.value = checkingWorkspace.value = recoveringWorkspace.value = false;
  integrationEnabled.value = false;
  integrationTarget.value = emptyTarget();
}

function resumeView(): void {
  if (!canAccess.value) return;
  restoreApplyReview();
  const revision = schemaRevision;
  void loadTemplates().then(() => {
    if (revision === schemaRevision) void loadTemplateFromQuery();
  });
  void loadRuns();
}

watch(() => route.query.templateId, () => { void loadTemplateFromQuery(); });
watch([integrationEnabled, integrationTarget], invalidatePlan, { deep: true, flush: 'sync' });

async function loadRuns(): Promise<void> {
  const request = begin('codegen.runs.read');
  if (!request) return;
  historyRequest?.cancel();
  historyRequest = request;
  runLoading.value = true;
  // 历史列表失败也要独立核对工作区，不能以空状态推断允许写入。
  const workspace = loadWorkspaceState();
  try {
    const page = await listCodeGenerationRuns(undefined, request.signal);
    if (request.current()) runs.value = page.items;
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_run_list_failed');
  } finally {
    if (request.current()) runLoading.value = false;
    request.finish();
  }
  await workspace;
}

async function loadWorkspaceState(): Promise<void> {
  if ((!canApplyRuns.value && !canRollbackRuns.value) || checkingWorkspace.value) return;
  const request = begin('codegen.runs.read');
  if (!request) return;
  checkingWorkspace.value = true;
  try {
    const state = await getCodeGenerationWorkspaceState(request.signal);
    if (!request.current()) return;
    if (state.pendingOperationId || state.workspaceId !== workspaceState.value?.workspaceId) workspaceRecovered.value = false;
    workspaceState.value = state;
    workspaceProblem.value = undefined;
    const plan = reviewedPlan.value;
    if (plan && !applyAttempted.value && !matchesWorkspace(plan)) {
      clearApplyReview();
      problem.value = readProblem(undefined, 'client.codegen_plan_mismatch');
    }
  } catch (error: unknown) {
    if (!request.current()) return;
    workspaceState.value = undefined;
    workspaceRecovered.value = false;
    workspaceProblem.value = readProblem(error, 'client.codegen_workspace_state_failed');
  } finally {
    if (request.current()) checkingWorkspace.value = false;
    request.finish();
  }
}

async function recoverWorkspace(): Promise<void> {
  const original = workspaceState.value;
  const operationId = original?.pendingOperationId;
  if (writing.value || checkingWorkspace.value || !canRollbackRuns.value || !operationId
    || workspaceState.value?.pendingClient !== 'host') return;
  const request = begin('codegen.runs.apply');
  if (!request) return;
  recoveringWorkspace.value = true;
  try {
    await ElMessageBox.confirm(t('codeGeneration.workspaceRecoverConfirm', { id: operationId }), t('codeGeneration.workspaceRecover'), {
      type: 'warning', confirmButtonText: t('codeGeneration.workspaceRecover'), cancelButtonText: t('status.back')
    });
    if (!request.current() || checkingWorkspace.value || !canRollbackRuns.value || workspaceState.value !== original
      || operationId !== workspaceState.value?.pendingOperationId || workspaceState.value.pendingClient !== 'host') return;
    const state = await recoverCodeGenerationWorkspace({ operationId }, request.signal);
    if (!request.current()) return;
    if (state.workspaceId !== original.workspaceId || state.revision < original.revision || state.pendingOperationId) {
      workspaceRecovered.value = false;
      problem.value = readProblem(undefined, 'client.codegen_receipt_mismatch');
      await loadWorkspaceState();
      return;
    }
    workspaceState.value = state;
    workspaceRecovered.value = true;
    await loadRuns();
  } catch (error: unknown) {
    if (request.current() && error !== 'cancel' && error !== 'close') {
      problem.value = readProblem(error, 'client.codegen_workspace_recovery_failed');
    }
  } finally {
    if (request.current()) recoveringWorkspace.value = false;
    request.finish();
  }
}

async function loadTemplates(): Promise<void> {
  if (templateLoading.value) return;
  const request = begin('codegen.templates.read');
  if (!request) return;
  templateLoading.value = true;
  problem.value = undefined;
  try {
    const page = await listCodeGenerationTemplates(1, 20, {}, request.signal);
    if (request.current()) templates.value = page.items;
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_template_list_failed');
  } finally {
    if (request.current()) templateLoading.value = false;
    request.finish();
  }
}

function loadTemplate(template: CodeGenerationTemplateResponse): void {
  if (!canAccess.value || !canReadTemplates.value) return;
  invalidateReviewedPreview();
  selectedTemplate.value = template;
  schemaText.value = JSON.stringify(template.schema, null, 2);
}

async function loadTemplateFromQuery(): Promise<void> {
  if (!canAccess.value || !canReadTemplates.value) return;
  templateRequest?.cancel();
  templateRequest = undefined;
  const raw = route.query.templateId;
  const templateId = Array.isArray(raw) ? raw[0] : raw;
  if (!templateId || typeof templateId !== 'string') {
    return;
  }

  const cached = templates.value.find(item => item.id === templateId);
  if (cached) {
    loadTemplate(cached);
    return;
  }

  const request = begin('codegen.templates.read');
  if (!request) return;
  invalidateReviewedPreview();
  templateRequest = request;
  problem.value = undefined;
  try {
    const template = await getCodeGenerationTemplate(templateId, request.signal);
    if (!request.current()) return;
    if (template.id !== templateId) throw new Error('client.codegen_template_mismatch');
    const index = templates.value.findIndex(item => item.id === template.id);
    if (index < 0) {
      templates.value = [template, ...templates.value];
    } else {
      templates.value.splice(index, 1, template);
    }
    templateRequest = undefined;
    loadTemplate(template);
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_template_list_failed');
  } finally {
    request.finish();
  }
}

function buildIntegrationTarget(): CodeGenerationIntegrationTarget | undefined {
  if (!integrationEnabled.value) {
    return undefined;
  }

  const target = integrationTarget.value;
  const clientRoute = target.clientRoute;
  return {
    moduleName: target.moduleName.trim(),
    moduleProjectPath: target.moduleProjectPath.trim(),
    moduleEntryPointPath: target.moduleEntryPointPath.trim(),
    compositionProjectPath: target.compositionProjectPath.trim(),
    compositionCatalogPath: target.compositionCatalogPath.trim(),
    vueRouterPath: target.vueRouterPath.trim(),
    authorizationContributorPath:
      target.authorizationContributorPath?.trim() || undefined,
    clientRoute: clientRoute
      ? {
          routePath: clientRoute.routePath.trim(),
          vueRouteName: clientRoute.vueRouteName.trim(),
          vueComponentPath: clientRoute.vueComponentPath.trim()
        }
      : undefined
  };
}

function readSchema(): CodeGenerationPreviewRequest | undefined {
  let input: unknown;
  try {
    input = JSON.parse(schemaText.value);
  } catch {
    problem.value = clientProblem('client.codegen_invalid_json');
    return undefined;
  }

  if (!isCodeGenerationPreviewRequest(input)) {
    problem.value = clientProblem('client.codegen_invalid_schema');
    return undefined;
  }

  return input;
}

async function generatePreview(): Promise<void> {
  if (loading.value || !canExecuteRuns.value) {
    return;
  }

  problem.value = undefined;
  const input = readSchema();
  if (!input) {
    return;
  }

  const request = begin('codegen.runs.execute');
  if (!request) return;
  invalidateReviewedPreview();
  previewRequest = request;
  loading.value = true;
  try {
    const selected = selectedTemplate.value;
    const source = selected
      && JSON.stringify(input) === JSON.stringify(selected.schema)
      ? {
          templateId: selected.id,
          templateVersion: selected.version
        }
      : { schema: input };
    const tracked = await previewTrackedCodeGeneration(source, request.signal);
    if (!request.current()) return;
    preview.value = tracked.preview;
    reviewedPreview.value = { runId: tracked.runId, artifactCount: tracked.preview.artifacts.length };
    selectedPath.value = preview.value.artifacts[0]?.path ?? '';
    await loadRuns();
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_preview_failed');
  } finally {
    if (request.current()) loading.value = false;
    request.finish();
  }
}

// 集成路径只影响规划，Schema 变化还会使已显示的产物、同步差异和下载目标失效。
function invalidatePlan(): void {
  if (planRequest) {
    planRequest.cancel();
    planRequest = undefined;
    applying.value = false;
  }
  if (!applyAttempted.value && reviewedPlan.value) clearApplyReview();
}

function invalidateReviewedPreview(): void {
  schemaRevision++;
  templateRequest?.cancel();
  previewRequest?.cancel();
  syncRequest?.cancel();
  templateRequest = previewRequest = syncRequest = undefined;
  loading.value = catalogSyncLoading.value = false;
  catalogSyncPreview.value = undefined;
  preview.value = undefined;
  selectedPath.value = '';
  reviewedPreview.value = undefined;
  invalidatePlan();
}

function applyStorageKey(): string {
  return `fullnet.codegen.reviewed-apply.${session.currentUser?.id ?? 'unknown'}`;
}

function saveApplyReview(): void {
  sessionStorage.setItem(applyStorageKey(), JSON.stringify({ plan: reviewedPlan.value, request: pendingApply.value, attempted: true }));
}

function restoreApplyReview(): void {
  if (!canApplyRuns.value) return;
  try {
    const saved: unknown = JSON.parse(sessionStorage.getItem(applyStorageKey()) ?? 'null');
    if (!saved || typeof saved !== 'object' || !('plan' in saved) || !('request' in saved) || !('attempted' in saved)
      || !isCodeGenerationRunApplyPlanResponse(saved.plan) || !isCodeGenerationRunApplyRequest(saved.request)
      || saved.attempted !== true || saved.request.planId !== saved.plan.planId || saved.request.planSha256 !== saved.plan.planSha256) return;
    reviewedPlan.value = saved.plan;
    pendingApply.value = saved.request;
    applyAttempted.value = saved.attempted;
  } catch { clearApplyReview(); }
}

function clearApplyReview(): void {
  reviewedPlan.value = undefined;
  pendingApply.value = undefined;
  applyAttempted.value = false;
  try { sessionStorage.removeItem(applyStorageKey()); } catch { /* 禁止存储时仍清除内存状态。 */ }
}

async function previewCatalogColumnSync(): Promise<void> {
  if (catalogSyncLoading.value || !canReadCatalog.value) {
    return;
  }

  problem.value = undefined;
  const input = readSchema();
  if (!input) {
    return;
  }

  const request = begin('codegen.catalog.read');
  if (!request) return;
  syncRequest = request;
  catalogSyncLoading.value = true;
  catalogSyncPreview.value = undefined;
  try {
    const result = await syncCodeGenerationCatalogColumns(input.databaseTableName, input.columns, request.signal);
    if (!request.current()) return;
    if (result.tableName !== input.databaseTableName) throw new Error('client.codegen_table_mismatch');
    catalogSyncPreview.value = result;
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_catalog_sync_failed');
  } finally {
    if (request.current()) catalogSyncLoading.value = false;
    request.finish();
  }
}

function applyCatalogColumnSync(): void {
  const previewSync = catalogSyncPreview.value;
  if (!previewSync) {
    return;
  }

  const input = readSchema();
  if (!input) {
    return;
  }

  schemaText.value = JSON.stringify(
    {
      ...input,
      columns: previewSync.columns
    },
    null,
    2
  );
  catalogSyncPreview.value = undefined;
  invalidateReviewedPreview();
}

function hasCatalogSyncChanges(
  previewSync: CodeGenerationCatalogColumnSyncResponse
): boolean {
  return previewSync.addedColumnNames.length > 0
    || previewSync.removedColumnNames.length > 0
    || previewSync.skippedColumnNames.length > 0;
}

function matchesWorkspace(plan: CodeGenerationRunApplyPlanResponse): boolean {
  const state = workspaceState.value;
  return !state || (state.workspaceId === plan.workspaceId && state.revision === plan.workspaceRevision);
}

async function applyReviewedPreview(): Promise<void> {
  const reviewed = reviewedPreview.value;
  if (workspaceBlocked.value || writing.value || reviewedPlan.value || !reviewed) return;
  const request = begin('codegen.runs.apply');
  if (!request) return;
  planRequest = request;
  applying.value = true;
  problem.value = undefined;
  try {
    const plan = await prepareTrackedCodeGenerationApply({
      previewRunId: reviewed.runId, integrationTarget: buildIntegrationTarget()
    }, request.signal);
    if (!request.current() || reviewedPreview.value !== reviewed) return;
    if (plan.previewRunId !== reviewed.runId || !matchesWorkspace(plan) || workspaceBlocked.value) {
      problem.value = readProblem(undefined, 'client.codegen_plan_mismatch');
      await loadWorkspaceState();
      return;
    }
    pendingApply.value = { planId: plan.planId, planSha256: plan.planSha256, idempotencyKey: crypto.randomUUID() };
    reviewedPlan.value = plan;
    applyAttempted.value = false;
    await nextTick();
    if (request.current()) document.getElementById('codegen-reviewed-plan')?.scrollIntoView?.({ behavior: 'smooth', block: 'start' });
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_apply_plan_failed');
  } finally {
    if (request.current()) {
      applying.value = false;
      planRequest = undefined;
    }
    request.finish();
  }
}

async function confirmReviewedPlan(): Promise<void> {
  const plan = reviewedPlan.value;
  const input = pendingApply.value;
  if (workspaceBlocked.value || retryWorkspaceChanged.value || writing.value || !plan || !input) return;
  const request = begin('codegen.runs.apply');
  if (!request) return;
  applying.value = true;
  try {
    await ElMessageBox.confirm(
      t('codeGeneration.applyPlanConfirm', { count: plan.files.length }),
      t('codeGeneration.apply'),
      {
        type: 'warning',
        confirmButtonText: t('codeGeneration.apply'),
        cancelButtonText: t('status.back')
      }
    );
    if (!request.current() || workspaceBlocked.value || pendingApply.value !== input || reviewedPlan.value !== plan) return;
    // 确认框打开期间工作区可能已切换，按原有读取权限重新核对，不自动创建另一份计划。
    if (canReadRuns.value) await loadWorkspaceState();
    if (!request.current() || workspaceBlocked.value || retryWorkspaceChanged.value
      || pendingApply.value !== input || reviewedPlan.value !== plan) return;
    if (!applyAttempted.value && !matchesWorkspace(plan)) {
      clearApplyReview();
      problem.value = readProblem(undefined, 'client.codegen_plan_mismatch');
      return;
    }
    problem.value = undefined;
    try {
      saveApplyReview();
    } catch {
      // 首次执行前必须能保存重试凭据。失败时保留本次审查，不误报为服务端已收到请求。
      problem.value = readProblem(undefined, 'client.codegen_review_storage_failed');
      return;
    }
    applyAttempted.value = true;
    const result = await applyTrackedCodeGeneration(input, request.signal);
    if (!request.current()) return;
    if (result.previewRunId !== plan.previewRunId) {
      problem.value = readProblem(undefined, 'client.codegen_receipt_mismatch');
      return;
    }
    lastPublication.value = result;
    clearApplyReview();
    invalidateReviewedPreview();
    await loadRuns();
  } catch (error: unknown) {
    if (!request.current() || error === 'cancel' || error === 'close') return;
    problem.value = readProblem(error, 'client.codegen_apply_failed');
    if (['codegen.run.stale_apply_preview', 'codegen.run.invalid_apply_preview', 'codegen.run.apply_conflict'].includes(problem.value.code)) {
      clearApplyReview();
      await loadWorkspaceState();
    }
  } finally {
    if (request.current()) applying.value = false;
    request.finish();
  }
}

async function retryPublication(runId: string): Promise<void> {
  if (writing.value) return;
  const request = begin('codegen.runs.apply');
  if (!request) return;
  publishingId.value = runId;
  problem.value = undefined;
  try {
    const result = await retryCodeGenerationPublication(runId, request.signal);
    if (!request.current()) return;
    if (result.runId !== runId) {
      problem.value = readProblem(undefined, 'client.codegen_receipt_mismatch');
      return;
    }
    lastPublication.value = result;
    await loadRuns();
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_publication_failed');
  } finally {
    if (request.current()) publishingId.value = undefined;
    request.finish();
  }
}

async function downloadReviewedArtifacts(): Promise<void> {
  if (reviewedPreview.value) await downloadArtifacts(reviewedPreview.value.runId);
}
async function downloadArtifacts(runId: string): Promise<void> {
  if (downloadingRunId.value) return;
  const request = begin('codegen.runs.download');
  if (!request) return;
  downloadingRunId.value = runId;
  problem.value = undefined;
  try {
    const blob = await downloadCodeGenerationArtifacts(runId, request.signal);
    if (!request.current()) return;
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `codegen-${runId}.zip`;
    link.click();
    URL.revokeObjectURL(url);
  } catch (error: unknown) {
    if (request.current()) problem.value = readProblem(error, 'client.codegen_preview_failed');
  } finally {
    if (request.current()) downloadingRunId.value = undefined;
    request.finish();
  }
}

async function rollbackApply(run: CodeGenerationRunResponse): Promise<void> {
  if (!canRollbackRuns.value
    || workspaceBlocked.value
    || writing.value || runLoading.value
    || run.operationKind !== 'apply'
    || run.status !== 'succeeded') {
    return;
  }

  const request = begin('codegen.runs.rollback');
  if (!request) return;
  const history = runs.value;
  rollingBackId.value = run.id;
  try {
    const applyRunIds = buildCodeGenerationRollbackApplyRunIds(history, run.id);
    const confirmKey = applyRunIds.length > 1
      ? 'codeGeneration.rollbackChainConfirm'
      : 'codeGeneration.rollbackConfirm';
    const confirmParams: Readonly<Record<string, string | number>> = applyRunIds.length > 1
      ? {
          id: run.id,
          count: applyRunIds.length,
          newest: applyRunIds[0]
        }
      : { id: run.id };
    await ElMessageBox.confirm(
      t(confirmKey, confirmParams),
      t('codeGeneration.rollback'),
      {
        type: 'warning',
        confirmButtonText: t('codeGeneration.rollback'),
        cancelButtonText: t('status.back')
      }
    );
    // 对话框展示的是这次历史快照，不能确认后改用另一个回滚链。
    if (!request.current() || workspaceBlocked.value || runLoading.value || history !== runs.value) return;
    problem.value = undefined;
    await executeTrackedCodeGenerationRollback(history, run.id, request.signal);
    if (request.current()) await loadRuns();
  } catch (error: unknown) {
    if (request.current() && error !== 'cancel' && error !== 'close') {
      problem.value = readProblem(error, 'client.codegen_rollback_failed');
    }
  } finally {
    if (request.current()) rollingBackId.value = undefined;
    request.finish();
  }
}

function selectArtifact(artifact: CodeGenerationPreviewArtifact): void {
  selectedPath.value = artifact.path;
}

function clientProblem(code: string): FullNetProblemDetails {
  return {
    status: 400,
    code,
    title: t('codeGeneration.invalidInput')
  };
}

function readProblem(
  error: unknown,
  fallbackCode: string
): FullNetProblemDetails {
  const problem = isFullNetProblemDetails(error) ? error : clientProblem(fallbackCode);
  const labels = {
    'codegen.run.apply_disabled': 'codeGeneration.workspaceDisabled',
    'codegen.run.apply_busy': 'codeGeneration.workspaceBusy',
    'codegen.run.recovery_required': 'codeGeneration.workspaceNeedsReview',
    'client.codegen_plan_mismatch': 'codeGeneration.planMismatch',
    'client.codegen_receipt_mismatch': 'codeGeneration.receiptMismatch',
    'client.codegen_workspace_state_failed': 'codeGeneration.workspaceCheckFailed',
    'client.codegen_review_storage_failed': 'codeGeneration.reviewStorageFailed',
    'codegen.run.archive_expired': 'codeGeneration.archiveExpired',
    'codegen.run.archive_unavailable': 'codeGeneration.archiveUnavailable',
    'codegen.run.archive_corrupt': 'codeGeneration.archiveCorrupt',
    'codegen.run.archive_capacity': 'codeGeneration.archiveCapacity',
    'codegen.run.archive_busy': 'codeGeneration.archiveBusy'
  } as const;
  const label = labels[problem.code as keyof typeof labels];
  return label ? { ...problem, title: t(label) } : problem;
}
</script>

<template>
  <section
    v-if="canAccess"
    class="codegen-workbench art-page-stack"
    :aria-busy="loading"
  >
    <header class="art-page-header codegen-workbench__header">
      <div>
        <p class="art-eyebrow">{{ t('codeGeneration.eyebrow') }}</p>
        <h1 data-route-heading tabindex="-1">
          {{ t('codeGeneration.title') }}
        </h1>
        <p>{{ t('codeGeneration.description') }}</p>
      </div>
      <div class="codegen-workbench__safety">
        <span aria-hidden="true"></span>
        <strong>{{ t('codeGeneration.readOnly') }}</strong>
        <small>{{ t('codeGeneration.readOnlyHint') }}</small>
      </div>
    </header>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <div v-if="workspaceProblem" class="art-inline-alert" role="status" data-testid="codegen-workspace-status">
      <span>{{ workspaceProblem.title || t('codeGeneration.workspaceCheckFailed') }}</span>
      <ElButton :loading="checkingWorkspace" @click="loadWorkspaceState">{{ t('codeGeneration.workspaceRefresh') }}</ElButton>
    </div>
    <div v-if="workspaceState?.pendingOperationId" role="status" data-testid="codegen-workspace-recovery">
      <h2>{{ t('codeGeneration.workspacePending') }}</h2>
      <p>{{ t(workspacePhaseLabels[workspaceState.phase]) }} · <code translate="no">{{ workspaceState.pendingOperationId }}</code></p>
      <p v-if="workspaceState.pendingClient === 'cli'">{{ t('codeGeneration.workspaceCliRecovery') }}</p>
      <ElButton v-if="canApplyRuns && canRollbackRuns && workspaceState.pendingClient === 'host'" type="warning"
        data-testid="codegen-workspace-recover" :loading="recoveringWorkspace" @click="recoverWorkspace">{{ t('codeGeneration.workspaceRecover') }}</ElButton>
      <ElButton :disabled="recoveringWorkspace" @click="loadWorkspaceState">{{ t('codeGeneration.workspaceRefresh') }}</ElButton>
    </div>
    <p v-if="workspaceRecovered" role="status" data-testid="codegen-workspace-recovered">{{ t('codeGeneration.workspaceRecovered') }}</p>

    <ElCard
      v-if="canReadTemplates"
      shadow="never"
      class="codegen-workbench__templates"
      :aria-busy="templateLoading"
    >
      <template #header>
        <div class="codegen-workbench__card-heading">
          <div>
            <small>00</small>
            <h2>{{ t('codeGeneration.templatesTitle') }}</h2>
          </div>
          <ElButton
            plain
            :loading="templateLoading"
            @click="loadTemplates"
          >
            {{ t('codeGeneration.templatesRefresh') }}
          </ElButton>
        </div>
      </template>
      <nav :aria-label="t('codeGeneration.templatesTitle')">
        <p v-if="templates.length === 0" class="art-empty-state">
          {{ t('codeGeneration.templatesEmpty') }}
        </p>
        <button
          v-for="template in templates"
          :key="template.id"
          type="button"
          data-testid="codegen-template-load"
          :class="{ 'is-active': selectedTemplate?.id === template.id }"
          @click="loadTemplate(template)"
        >
          <strong>{{ template.name }}</strong>
          <small translate="no">
            v{{ template.version }} · {{ template.schemaSha256.slice(0, 12) }}
          </small>
        </button>
      </nav>
    </ElCard>

    <div class="codegen-workbench__grid">
      <ElCard shadow="never" class="codegen-workbench__schema">
        <template #header>
          <div class="codegen-workbench__card-heading">
            <div>
              <small>01</small>
              <h2>{{ t('codeGeneration.schemaTitle') }}</h2>
            </div>
            <ElTag effect="plain">JSON · ≤128</ElTag>
          </div>
        </template>
        <div class="codegen-workbench__mutation-policy">
          <ElSwitch :model-value="mutationPolicyEnabled" :disabled="!canSetMutationPolicy"
            :aria-label="mutationText('title')" data-testid="codegen-mutation-policy" @change="setMutationPolicy"
            @keydown.space.prevent="setMutationPolicy(!mutationPolicyEnabled)" />
          <strong>{{ mutationText('title') }}</strong>
          <p>{{ mutationText(canSetMutationPolicy ? 'hint' : 'disabled') }}</p>
        </div>
        <ElInput
          v-model="schemaText"
          data-testid="codegen-schema"
          type="textarea"
          :rows="25"
          resize="vertical"
          spellcheck="false"
          :aria-label="t('codeGeneration.schemaTitle')"
          @update:model-value="invalidateReviewedPreview"
        />
        <section
          v-if="canReadCatalog"
          class="codegen-workbench__catalog-sync"
          data-testid="codegen-catalog-sync"
        >
          <div class="codegen-workbench__catalog-sync-header">
            <div>
              <h3>{{ t('codeGeneration.catalogSyncTitle') }}</h3>
              <p class="art-muted">{{ t('codeGeneration.catalogSyncHint') }}</p>
            </div>
            <ElButton
              plain
              :loading="catalogSyncLoading"
              data-testid="codegen-catalog-sync-preview"
              @click="previewCatalogColumnSync"
            >
              {{ t('codeGeneration.catalogSyncPreview') }}
            </ElButton>
          </div>
          <div
            v-if="catalogSyncPreview"
            class="codegen-workbench__catalog-diff"
            data-testid="codegen-catalog-sync-diff"
          >
            <p v-if="!hasCatalogSyncChanges(catalogSyncPreview)">
              {{ t('codeGeneration.catalogSyncNoChanges') }}
            </p>
            <dl v-else class="codegen-workbench__catalog-diff-list">
              <div v-if="catalogSyncPreview.addedColumnNames.length">
                <dt>{{ t('codeGeneration.catalogSyncAdded') }}</dt>
                <dd translate="no">
                  {{ catalogSyncPreview.addedColumnNames.join(', ') }}
                </dd>
              </div>
              <div v-if="catalogSyncPreview.removedColumnNames.length">
                <dt>{{ t('codeGeneration.catalogSyncRemoved') }}</dt>
                <dd translate="no">
                  {{ catalogSyncPreview.removedColumnNames.join(', ') }}
                </dd>
              </div>
              <div v-if="catalogSyncPreview.skippedColumnNames.length">
                <dt>{{ t('codeGeneration.catalogSyncSkipped') }}</dt>
                <dd translate="no">
                  {{ catalogSyncPreview.skippedColumnNames.join(', ') }}
                </dd>
              </div>
            </dl>
            <ElButton
              type="primary"
              plain
              data-testid="codegen-catalog-sync-apply"
              @click="applyCatalogColumnSync"
            >
              {{ t('codeGeneration.catalogSyncApply') }}
            </ElButton>
          </div>
        </section>
        <div class="codegen-workbench__action">
          <span>{{ t('codeGeneration.explicitScopeHint') }}</span>
          <PermissionGate code="codegen.runs.execute">
            <ElButton
              type="primary"
              data-testid="codegen-preview"
              :loading="loading"
              :disabled="!canExecuteRuns"
              @click="generatePreview"
            >
              {{ t('codeGeneration.preview') }}
            </ElButton>
          </PermissionGate>
          <PermissionGate code="codegen.runs.apply">
            <ElButton
              type="danger"
              plain
              data-testid="codegen-apply"
              :loading="applying"
              :disabled="workspaceBlocked || !reviewedPreview || writing || !!reviewedPlan"
              @click="applyReviewedPreview"
            >
              {{ t('codeGeneration.reviewApplyPlan') }}
            </ElButton>
          </PermissionGate>
          <PermissionGate code="codegen.runs.download">
            <ElButton
              plain
              data-testid="codegen-download"
              :disabled="!reviewedPreview"
              @click="downloadReviewedArtifacts"
            >
              {{ t('codeGeneration.download') }}
            </ElButton>
          </PermissionGate>
        </div>
        <div v-if="lastPublication" role="status" data-testid="codegen-publication-status">
          {{ publicationLabel(lastPublication.publicationStatus) }}
          <code v-if="lastPublication.commitSha" translate="no">{{ lastPublication.commitSha.slice(0, 12) }}</code>
          <PermissionGate code="codegen.runs.apply">
            <ElButton v-if="lastPublication.publicationStatus === 'pending'" data-testid="codegen-retry-publication"
              :loading="publishingId === lastPublication.runId" :disabled="writing"
              @click="retryPublication(lastPublication.runId)">{{ t('codeGeneration.retryPublication') }}</ElButton>
          </PermissionGate>
        </div>
        <div
          v-if="canApplyRuns"
          class="codegen-workbench__integration"
          data-testid="codegen-integration-target"
        >
          <label>
            <ElSwitch
              v-model="integrationEnabled"
              data-testid="codegen-integration-enabled"
            />
            {{ t('codeGeneration.integrationTargetEnabled') }}
          </label>
          <div v-if="integrationEnabled" class="art-form-grid">
            <h3>{{ t('codeGeneration.integrationTargetTitle') }}</h3>
            <ElInput
              v-model="integrationTarget.moduleName"
              data-testid="codegen-integration-module-name"
              :placeholder="t('codeGeneration.integrationModuleName')"
            />
            <ElInput
              v-model="integrationTarget.moduleProjectPath"
              :placeholder="t('codeGeneration.integrationModuleProjectPath')"
            />
            <ElInput
              v-model="integrationTarget.moduleEntryPointPath"
              :placeholder="t('codeGeneration.integrationModuleEntryPointPath')"
            />
            <ElInput
              v-model="integrationTarget.compositionProjectPath"
              :placeholder="t('codeGeneration.integrationCompositionProjectPath')"
            />
            <ElInput
              v-model="integrationTarget.compositionCatalogPath"
              :placeholder="t('codeGeneration.integrationCompositionCatalogPath')"
            />
            <ElInput
              v-model="integrationTarget.vueRouterPath"
              :placeholder="t('codeGeneration.integrationVueRouterPath')"
            />
            <ElInput
              v-model="integrationTarget.authorizationContributorPath"
              :placeholder="t('codeGeneration.integrationAuthorizationContributorPath')"
            />
            <ElInput
              v-if="integrationTarget.clientRoute"
              v-model="integrationTarget.clientRoute.routePath"
              :placeholder="t('codeGeneration.integrationRoutePath')"
            />
            <ElInput
              v-if="integrationTarget.clientRoute"
              v-model="integrationTarget.clientRoute.vueRouteName"
              :placeholder="t('codeGeneration.integrationVueRouteName')"
            />
            <ElInput
              v-if="integrationTarget.clientRoute"
              v-model="integrationTarget.clientRoute.vueComponentPath"
              :placeholder="t('codeGeneration.integrationVueComponentPath')"
            />
          </div>
        </div>
      </ElCard>

      <ElCard shadow="never" class="codegen-workbench__output">
        <template #header>
          <div class="codegen-workbench__card-heading">
            <div>
              <small>02</small>
              <h2>{{ t('codeGeneration.artifactsTitle') }}</h2>
            </div>
            <span class="codegen-workbench__count">
              {{ preview?.artifacts.length ?? 0 }}
            </span>
          </div>
        </template>

        <div
          v-if="preview"
          class="codegen-workbench__contract"
          :aria-label="t('codeGeneration.artifactsTitle')"
        >
          <code translate="no">{{ preview.databaseTableName }}</code>
          <span translate="no">{{ preview.readPermission }}</span>
          <span translate="no">{{ preview.writePermission }}</span>
        </div>

        <p v-if="!preview" class="art-empty-state">
          {{ t('codeGeneration.emptyArtifacts') }}
        </p>
        <div v-else class="codegen-workbench__browser">
          <nav :aria-label="t('codeGeneration.artifactsTitle')">
            <button
              v-for="artifact in preview.artifacts"
              :key="artifact.path"
              type="button"
              :class="{ 'is-active': artifact.path === selectedPath }"
              @click="selectArtifact(artifact)"
            >
              <span>{{ artifact.kind }}</span>
              <strong translate="no">{{ artifact.path }}</strong>
              <small translate="no">{{ artifact.sha256.slice(0, 12) }}</small>
            </button>
          </nav>
          <article v-if="selectedArtifact">
            <header>
              <strong translate="no">{{ selectedArtifact.path }}</strong>
              <code translate="no">{{ selectedArtifact.sha256 }}</code>
            </header>
            <pre
              tabindex="0"
              data-testid="codegen-content"
              :aria-label="selectedArtifact.path"
            ><code translate="no">{{ selectedArtifact.content }}</code></pre>
          </article>
        </div>
      </ElCard>
    </div>

      <ElCard v-if="reviewedPlan" id="codegen-reviewed-plan" shadow="never" class="codegen-workbench__plan" data-testid="codegen-apply-plan">
        <template #header><h2>{{ t('codeGeneration.reviewApplyPlan') }}</h2></template>
        <p>{{ t('codeGeneration.applyPlanWorkspace') }} <code translate="no">{{ reviewedPlan.workspaceId }}</code> · {{ reviewedPlan.workspaceRevision }}</p>
        <p>{{ t('codeGeneration.applyPlanExpires') }} {{ reviewedPlan.expiresAtUtc }} · {{ reviewedPlan.generatorVersion }}</p>
        <code translate="no">{{ reviewedPlan.planSha256 }}</code>
        <div class="codegen-workbench__plan-files" tabindex="0" role="region" :aria-label="t('codeGeneration.reviewApplyPlan')">
          <table>
            <thead><tr><th>{{ t('codeGeneration.applyPlanPath') }}</th><th>{{ t('codeGeneration.applyPlanAction') }}</th><th>{{ t('codeGeneration.applyPlanBefore') }}</th><th>{{ t('codeGeneration.applyPlanAfter') }}</th></tr></thead>
            <tbody><tr v-for="file in reviewedPlan.files" :key="file.relativePath">
              <td><code translate="no">{{ file.relativePath }}</code></td><td>{{ t(`codeGeneration.applyPlanAction.${file.kind}`) }}</td>
              <td><code translate="no">{{ file.beforeSha256 ?? '—' }}</code></td><td><code translate="no">{{ file.afterSha256 ?? '—' }}</code></td>
            </tr></tbody>
          </table>
        </div>
        <PermissionGate code="codegen.runs.apply">
          <div v-if="retryWorkspaceChanged" role="status" data-testid="codegen-retry-workspace-changed">
            <span>{{ t('codeGeneration.retryWorkspaceChanged') }}</span>
            <ElButton :loading="checkingWorkspace" @click="loadWorkspaceState">{{ t('codeGeneration.workspaceRefresh') }}</ElButton>
          </div>
          <ElButton type="primary" data-testid="codegen-apply-plan-confirm" :disabled="writing || workspaceBlocked || retryWorkspaceChanged" @click="confirmReviewedPlan">
            {{ t(applyAttempted ? 'codeGeneration.retryReviewedApply' : 'codeGeneration.confirmReviewedApply') }}
          </ElButton>
          <ElButton v-if="!applyAttempted" :disabled="applying" @click="clearApplyReview">{{ t('status.back') }}</ElButton>
        </PermissionGate>
      </ElCard>

    <ElCard
      v-if="canReadRuns"
      shadow="never"
      data-testid="codegen-run-history"
      class="codegen-workbench__runs"
    >
      <template #header>
        <div class="codegen-workbench__card-heading">
          <div>
            <small>03</small>
            <h2>{{ t('codeGeneration.runHistoryTitle') }}</h2>
          </div>
          <span class="codegen-workbench__count">{{ runs.length }}</span>
        </div>
      </template>
      <p v-if="runs.length === 0" class="art-empty-state">
        {{ t('codeGeneration.runHistoryEmpty') }}
      </p>
      <div v-else class="codegen-workbench__run-list">
        <article v-for="run in runs" :key="run.id">
          <strong translate="no">
            {{ run.moduleKey ?? '—' }} / {{ run.entityKey ?? '—' }}
          </strong>
          <span translate="no">{{ run.status }} · {{ run.operationKind }}</span>
          <span v-if="run.operationKind !== 'preview'">{{ publicationLabel(run.publicationStatus) }}</span>
          <PermissionGate code="codegen.runs.apply">
            <ElButton v-if="run.status === 'succeeded' && run.publicationStatus === 'pending'" data-testid="codegen-retry-history-publication"
              :loading="publishingId === run.id" :disabled="writing"
              @click="retryPublication(run.id)">{{ t('codeGeneration.retryPublication') }}</ElButton>
          </PermissionGate>
          <code translate="no">{{ run.id }}</code>
          <small>
            {{ run.artifactCount }} · {{ run.startedAtUtc }}
          </small>
          <small translate="no">
            schema {{ run.schemaSha256?.slice(0, 12) ?? '—' }}
            · manifest {{ run.manifestSha256?.slice(0, 12) ?? '—' }}
          </small>
          <small translate="no">
            {{ run.requestedByUserId }} · {{ run.finishedAtUtc }}
          </small>
          <PermissionGate code="codegen.runs.download">
            <ElButton v-if="run.status === 'succeeded' && (run.operationKind === 'preview' || run.operationKind === 'apply')"
              size="small" plain data-testid="codegen-history-download" :disabled="!!downloadingRunId"
              :loading="downloadingRunId === run.id" @click="downloadArtifacts(run.id)">{{ t('codeGeneration.download') }}</ElButton>
          </PermissionGate>
          <PermissionGate code="codegen.runs.rollback">
            <ElButton
              v-if="canRollbackRuns
                && isPendingCodeGenerationRollbackApply(runs, run)"
              type="warning"
              plain
              size="small"
              data-testid="codegen-rollback"
              :loading="rollingBackId === run.id"
              :disabled="workspaceBlocked || writing || runLoading"
              @click="rollbackApply(run)"
            >
              {{ t('codeGeneration.rollback') }}
            </ElButton>
          </PermissionGate>
        </article>
      </div>
    </ElCard>
  </section>
</template>

<style scoped>
.codegen-workbench__plan { grid-column: 1 / -1; min-width: 0; }
.codegen-workbench__plan-files { max-height: 22rem; overflow: auto; margin: 1rem 0; }
.codegen-workbench__plan-files th, .codegen-workbench__plan-files td { padding: 0.5rem; text-align: left; }
.codegen-workbench__plan-files table { min-width: 100%; width: max-content; }
.codegen-workbench__plan-files th, .codegen-workbench__plan-files code { white-space: nowrap; }
.codegen-workbench__plan-files:focus-visible { outline: 2px solid var(--el-color-primary); outline-offset: 2px; }
.codegen-workbench {
  --codegen-ink: #172027;
  --codegen-grid: rgb(23 32 39 / 7%);
}

.codegen-workbench__header {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 32px;
}

.codegen-workbench__safety {
  display: grid;
  min-width: 220px;
  grid-template-columns: 10px 1fr;
  gap: 3px 10px;
  padding: 14px 16px;
  border: 1px solid var(--fullnet-color-line);
  background: repeating-linear-gradient(
    135deg,
    transparent 0 8px,
    rgb(66 185 166 / 5%) 8px 9px
  );
}

.codegen-workbench__safety span {
  width: 9px;
  height: 9px;
  margin-top: 3px;
  border-radius: 50%;
  background: var(--fullnet-color-accent-bright);
  box-shadow: 0 0 0 5px rgb(66 185 166 / 12%);
}

.codegen-workbench__safety strong,
.codegen-workbench__safety small {
  grid-column: 2;
}

.codegen-workbench__safety small {
  color: var(--fullnet-color-ink-muted);
}

.codegen-workbench__template-grid {
  display: grid;
  grid-template-columns: minmax(220px, .7fr) minmax(320px, 1.3fr);
  gap: 16px;
}

.codegen-workbench__template-grid.is-write-only {
  grid-template-columns: minmax(320px, 1fr);
}

.codegen-workbench__template-grid nav {
  display: grid;
  max-height: 180px;
  overflow: auto;
}

.codegen-workbench__template-grid nav button {
  display: grid;
  gap: 4px;
  padding: 10px 12px;
  border: 1px solid var(--fullnet-color-line);
  background: transparent;
  text-align: left;
  cursor: pointer;
}

.codegen-workbench__template-grid nav button.is-active {
  border-color: var(--fullnet-color-accent);
  background: var(--fullnet-color-canvas);
}

.codegen-workbench__template-grid nav small {
  color: var(--fullnet-color-ink-muted);
  font: 10px/1.3 ui-monospace, SFMono-Regular, Consolas, monospace;
}

.codegen-workbench__template-form {
  display: grid;
  gap: 10px;
}

.codegen-workbench__grid {
  display: grid;
  grid-template-columns: minmax(340px, .82fr) minmax(520px, 1.18fr);
  gap: 18px;
  min-height: 660px;
}

.codegen-workbench__run-list {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(260px, 1fr));
  gap: 10px;
}

.codegen-workbench__run-list article {
  display: grid;
  gap: 5px;
  padding: 12px;
  border: 1px solid var(--fullnet-color-line);
  background: var(--fullnet-color-canvas);
}

.codegen-workbench__run-list code,
.codegen-workbench__run-list small {
  overflow: hidden;
  color: var(--fullnet-color-ink-muted);
  font-size: 10px;
  text-overflow: ellipsis;
}

.codegen-workbench__schema,
.codegen-workbench__output {
  min-width: 0;
}

.codegen-workbench__card-heading,
.codegen-workbench__card-heading > div {
  display: flex;
  align-items: center;
  gap: 12px;
}

.codegen-workbench__card-heading {
  justify-content: space-between;
}

.codegen-workbench__card-heading small {
  color: var(--fullnet-color-accent);
  font-weight: 800;
  letter-spacing: .12em;
}

.codegen-workbench__card-heading h2 {
  margin: 0;
}

.codegen-workbench__schema :deep(textarea) {
  min-height: 520px !important;
  border: 0;
  background:
    linear-gradient(90deg, var(--codegen-grid) 1px, transparent 1px) 0 0 / 24px 24px,
    linear-gradient(var(--codegen-grid) 1px, transparent 1px) 0 0 / 24px 24px,
    #fbfcfa;
  color: var(--codegen-ink);
  font: 12px/1.65 ui-monospace, SFMono-Regular, Consolas, monospace;
  tab-size: 2;
}

.codegen-workbench__catalog-sync {
  display: grid;
  gap: 12px;
  margin-top: 16px;
  padding-top: 16px;
  border-top: 1px solid color-mix(in srgb, var(--codegen-ink) 12%, transparent);
}

.codegen-workbench__catalog-sync-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
}

.codegen-workbench__catalog-sync h3 {
  margin: 0 0 4px;
  font-size: 14px;
}

.codegen-workbench__catalog-diff {
  display: grid;
  gap: 10px;
  padding: 12px;
  border: 1px solid var(--fullnet-color-line);
  background: var(--fullnet-color-canvas);
}

.codegen-workbench__catalog-diff-list {
  display: grid;
  gap: 8px;
  margin: 0;
}

.codegen-workbench__catalog-diff-list dt {
  font-size: 12px;
  font-weight: 600;
}

.codegen-workbench__catalog-diff-list dd {
  margin: 0;
  font: 11px/1.5 ui-monospace, SFMono-Regular, Consolas, monospace;
}

.codegen-workbench__action {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 18px;
  margin-top: 16px;
  color: var(--fullnet-color-ink-muted);
  font-size: 12px;
}

.codegen-workbench__integration {
  display: grid;
  gap: 12px;
  margin-top: 16px;
  padding-top: 16px;
  border-top: 1px solid color-mix(in srgb, var(--codegen-ink) 12%, transparent);
}

.codegen-workbench__integration label {
  display: inline-flex;
  align-items: center;
  gap: 10px;
  color: var(--codegen-ink);
  font-size: 13px;
  font-weight: 600;
}

.codegen-workbench__count {
  display: grid;
  width: 32px;
  height: 32px;
  place-items: center;
  border-radius: 50%;
  background: var(--codegen-ink);
  color: white;
  font-weight: 800;
}

.codegen-workbench__mutation-policy {
  display: grid;
  grid-template-columns: auto minmax(0, 1fr);
  align-items: center;
  gap: 8px 12px;
  margin-bottom: 16px;
}

.codegen-workbench__mutation-policy p {
  grid-column: 1 / -1;
  margin: 0;
  color: var(--fullnet-color-ink-muted);
  overflow-wrap: anywhere;
}

.codegen-workbench__contract {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-bottom: 16px;
}

.codegen-workbench__contract > * {
  padding: 5px 8px;
  border: 1px solid var(--fullnet-color-line);
  background: var(--fullnet-color-canvas);
  font-size: 11px;
}

.codegen-workbench__browser {
  display: grid;
  grid-template-columns: minmax(190px, .38fr) minmax(0, 1fr);
  min-height: 520px;
  overflow: hidden;
  border: 1px solid var(--fullnet-color-line);
}

.codegen-workbench__browser nav {
  overflow: auto;
  border-right: 1px solid var(--fullnet-color-line);
  background: #f5f7f4;
}

.codegen-workbench__browser nav button {
  display: grid;
  width: 100%;
  gap: 5px;
  padding: 13px 14px;
  border: 0;
  border-bottom: 1px solid var(--fullnet-color-line);
  background: transparent;
  color: var(--codegen-ink);
  text-align: left;
  cursor: pointer;
}

.codegen-workbench__browser nav button:hover,
.codegen-workbench__browser nav button.is-active {
  background: white;
}

.codegen-workbench__browser nav button.is-active {
  box-shadow: inset 3px 0 var(--fullnet-color-accent);
}

.codegen-workbench__browser nav span,
.codegen-workbench__browser nav small {
  color: var(--fullnet-color-ink-muted);
  font: 9px/1.2 ui-monospace, SFMono-Regular, Consolas, monospace;
  letter-spacing: .06em;
}

.codegen-workbench__browser nav strong {
  overflow-wrap: anywhere;
  font: 600 11px/1.45 ui-monospace, SFMono-Regular, Consolas, monospace;
}

.codegen-workbench__browser article {
  min-width: 0;
  background: var(--codegen-ink);
  color: #dbe7e1;
}

.codegen-workbench__browser article > header {
  display: grid;
  gap: 5px;
  padding: 13px 16px;
  border-bottom: 1px solid rgb(255 255 255 / 10%);
}

.codegen-workbench__browser article > header code {
  overflow: hidden;
  color: #7f918d;
  font-size: 9px;
  text-overflow: ellipsis;
}

.codegen-workbench__browser pre {
  max-height: 500px;
  margin: 0;
  padding: 18px;
  overflow: auto;
  white-space: pre;
}

.codegen-workbench__browser pre code {
  font: 11px/1.65 ui-monospace, SFMono-Regular, Consolas, monospace;
}

@media (max-width: 1100px) {
  .codegen-workbench__grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 700px) {
  .codegen-workbench__header {
    align-items: stretch;
    flex-direction: column;
  }

  .codegen-workbench__browser {
    grid-template-columns: 1fr;
  }

  .codegen-workbench__template-grid {
    grid-template-columns: 1fr;
  }

  .codegen-workbench__browser nav {
    max-height: 240px;
    border-right: 0;
    border-bottom: 1px solid var(--fullnet-color-line);
  }
}
</style>
