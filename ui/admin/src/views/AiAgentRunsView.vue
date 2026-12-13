<script setup lang="ts">
import { computed, onActivated, onBeforeUnmount, onDeactivated, ref, shallowRef, watch } from 'vue';
import { useRoute } from 'vue-router';
import 'element-plus/theme-chalk/el-alert.css';
import 'element-plus/theme-chalk/el-descriptions.css';
import 'element-plus/theme-chalk/el-descriptions-item.css';
import { showSuccess, showWarning } from '../feedback/fullNetMessage';
import {
  ElAlert,
  ElButton,
  ElCard,
  ElDescriptions,
  ElDescriptionsItem,
  ElInput,
  ElOption,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import type { AgUiRunProgressState, AiAgentRunResponse, CreateAiAgentRunRequest, FullNetProblemDetails } from '@fullnet/client-contracts';
import { isFullNetProblemDetails, isGuid } from '@fullnet/client-contracts';
import PermissionGate from '../components/PermissionGate.vue';
import AiPromptPanel from '../components/AiPromptPanel.vue';
import AiAgentReconciliationPanel from '../components/AiAgentReconciliationPanel.vue';
import AiWorkflowTargetPicker from '../components/AiWorkflowTargetPicker.vue';
import AiWorkflowApprovalPanel from '../components/AiWorkflowApprovalPanel.vue';
import AiPersonalScheduleCompletionReceiptPanel from '../components/AiPersonalScheduleCompletionReceiptPanel.vue';
import { aiWorkflowText } from '../i18n/ai-workflow';
import type { AiPromptVersionResponse } from '@fullnet/client-contracts';
import { isEffectiveSessionContext, isTenantSessionContext } from '../auth/tenant-session-context';
import { useSessionStore } from '../auth/session';
import { promptText } from '../i18n/prompts';
import { useAdminI18n } from '../i18n/adminI18n';
import { listAiModelConfigs } from '../api/ai-model-configs';
import {
  cancelAiAgentRun,
  createAiAgentRun,
  getAiAgentRun,
  parseAgUiStateSnapshot,
  resumeAiAgentRun,
  streamAiAgentRunEvents,
  type AgUiStreamEvent
} from '../api/ai-agent-runs';

defineOptions({ name: 'AiAgentRunsView' });

const { t, locale } = useAdminI18n();
const workflowText = (key: Parameters<typeof aiWorkflowText>[1]) => aiWorkflowText(locale.value, key);
const session = useSessionStore();
const route = useRoute();
const pageActive = ref(true);
const canRead = computed(() => pageActive.value && route.name === 'ai-agent-runs' && !session.switching
  && session.currentUser?.passwordChangeRequired === false && isEffectiveSessionContext(session.currentUser)
  && session.can('ai.agent_runs.read'));
const promptVersion = ref<AiPromptVersionResponse>();
function selectPrompt(version: AiPromptVersionResponse | undefined) {
  promptVersion.value = version;
  if (version) { createModelId.value = version.body.modelConfigId; createDefinitionKey.value = version.definitionKey ?? 'fullnet-single-text-v1';
    if (version.definitionKey === 'fullnet-chat-rename-workflow-v1' || version.definitionKey === 'fullnet-chat-review-workflow-v1') createPrompt.value = ''; }
}
const runIdInput = ref('');
const activeRun = ref<AiAgentRunResponse>();
const progress = ref<AgUiRunProgressState>();
const events = ref<AgUiStreamEvent[]>([]);
const loading = ref(false);
const streaming = ref(false);
const problem = ref<FullNetProblemDetails>();
const streamController = ref<AbortController>();
const createModelId = ref('');
const createPrompt = ref('');
const createDefinitionKey = ref('fullnet-single-text-v1');
const createTargetId = ref('');
const creatingWorkflow = computed(() => ['fullnet-chat-rename-workflow-v1', 'fullnet-chat-review-workflow-v1'].includes(createDefinitionKey.value));
let pendingCreate: { fingerprint: string; body: CreateAiAgentRunRequest } | undefined;
const pendingAction = shallowRef<{ runId: string; kind: 'cancel' | 'resume' }>();
let contextEpoch = 0;
let loadEpoch = 0;
let contextController = new AbortController();
let detailController: AbortController | undefined;
let linkOnActivation: string | undefined;
const current = (epoch: number) => epoch === contextEpoch && canRead.value && !contextController.signal.aborted;

function clearRun() {
  ++loadEpoch;
  detailController?.abort(); detailController = undefined;
  stopStream();
  activeRun.value = undefined; progress.value = undefined; events.value = [];
  runIdInput.value = ''; problem.value = undefined; loading.value = false;
}

// 会话、租户及页面变化同时取消表单请求和事件流，不用新身份重放旧任务链接。
function resetContext() {
  ++contextEpoch; contextController.abort(); contextController = new AbortController();
  clearRun(); pendingCreate = undefined; pendingAction.value = undefined; linkOnActivation = undefined;
  selectPrompt(undefined); createPrompt.value = ''; createModelId.value = ''; createTargetId.value = '';
  createDefinitionKey.value = 'fullnet-single-text-v1';
}
watch(() => [session.state, session.currentUser, session.currentContextName, session.switching], () => {
  resetContext();
  void loadModels();
}, { deep: true, flush: 'sync' });

const definitionOptions = [
  { value: 'fullnet-single-text-v1', label: 'fullnet-single-text-v1' },
  { value: 'fullnet-readonly-tool-loop-v1', label: 'fullnet-readonly-tool-loop-v1' },
  { value: 'fullnet-chat-rename-workflow-v1', label: 'linear' },
  { value: 'fullnet-chat-review-workflow-v1', label: 'parallel' }
];

const canResume = computed(() => activeRun.value?.statusKey === 'awaiting_approval');
const canCancel = computed(() =>
  activeRun.value?.statusKey === 'queued' || activeRun.value?.statusKey === 'running');

function toProblem(error: unknown, fallbackKey: Parameters<typeof t>[0]): FullNetProblemDetails {
  if (isFullNetProblemDetails(error)) {
    return error;
  }
  return { code: 'client.request_failed', title: t(fallbackKey), status: 500, type: 'about:blank' };
}

function stopStream(): void {
  streamController.value?.abort();
  streamController.value = undefined;
  streaming.value = false;
}

function validRunId(id: unknown): id is string {
  return isGuid(id) && id !== '00000000-0000-0000-0000-000000000000';
}

// 流接入、流中途和补读均可能失去访问资格。暂时的网络故障不等同于撤权。
function clearIfInaccessible(error: unknown): boolean {
  if (!isFullNetProblemDetails(error) || ![401, 403, 404].includes(error.status)) return false;
  clearRun(); pendingAction.value = undefined;
  problem.value = error;
  return true;
}

function editRunId(value: string) {
  // 输入框指向另一运行时，原运行的操作按钮和事件流必须一起失效。
  if ((detailController || activeRun.value) && value.trim().toLowerCase() !== runIdInput.value.trim().toLowerCase()) clearRun();
  runIdInput.value = value;
}

async function loadRun(runId?: string): Promise<void> {
  if (!canRead.value) return;
  const targetId = (runId ?? runIdInput.value).trim();
  clearRun();
  runIdInput.value = targetId;
  if (!validRunId(targetId)) {
    showWarning(t('aiAgentRuns.invalidId'));
    return;
  }

  const epoch = contextEpoch, request = loadEpoch;
  const controller = new AbortController();
  detailController = controller;
  loading.value = true;
  try {
    const result = await getAiAgentRun(targetId, controller.signal);
    if (!current(epoch) || request !== loadEpoch) return;
    if (result.id.toLowerCase() !== targetId.toLowerCase()) throw new Error('client.invalid_ai_agent_run_response');
    activeRun.value = result;
    runIdInput.value = result.id;
    await startEventStream(result.id);
  } catch (error: unknown) {
    if (!current(epoch) || request !== loadEpoch || clearIfInaccessible(error)) return;
    problem.value = toProblem(error, 'aiAgentRuns.loadFailed');
  } finally {
    if (detailController === controller) detailController = undefined;
    if (current(epoch) && request === loadEpoch) loading.value = false;
  }
}

// AG-UI 起止帧直接携带运行 ID，持久事件包在 value 中，快照则以定义键标识来源。
function matchesRunEvent(event: AgUiStreamEvent, run: AiAgentRunResponse): boolean {
  const payload = event.payload;
  if (!payload || typeof payload !== 'object') return false;
  if (event.eventType === 'STATE_SNAPSHOT') {
    const snapshot = 'snapshot' in payload && payload.snapshot;
    return !!snapshot && typeof snapshot === 'object' && 'definitionKey' in snapshot && snapshot.definitionKey === run.definitionKey;
  }
  const data = event.eventType === 'CUSTOM' && 'value' in payload ? payload.value : payload;
  if (data && typeof data === 'object' && 'runId' in data) {
    return typeof data.runId === 'string' && data.runId.toLowerCase() === run.id.toLowerCase();
  }
  return event.eventType !== 'RUN_STARTED' && event.eventType !== 'RUN_FINISHED';
}

async function startEventStream(runId: string): Promise<void> {
  stopStream();
  streaming.value = true;
  const controller = new AbortController();
  const epoch = contextEpoch;
  streamController.value = controller;
  try {
    await streamAiAgentRunEvents(runId, {
      onEvent: event => {
        if (!current(epoch) || controller.signal.aborted) return;
        if (event.eventType === 'RUN_ERROR' && typeof event.payload === 'object' && event.payload !== null
          && (event.payload as Record<string, unknown>).code === 'authorization.permission_denied') {
          // 流已建立后仍可能撤权；清除已显示的私有运行，不能靠静默刷新失败继续保留旧内容。
          clearIfInaccessible({ code: 'authorization.permission_denied', status: 403, title: t('aiAgentRuns.streamFailed') });
          return;
        }
        if (!activeRun.value || !matchesRunEvent(event, activeRun.value)) {
          clearRun();
          problem.value = { code: 'client.invalid_ai_agent_run_stream_event', status: 500, title: t('aiAgentRuns.streamFailed') };
          return;
        }
        events.value.push(event);
        if (event.eventType === 'STATE_SNAPSHOT') {
          progress.value = parseAgUiStateSnapshot(event.payload) ?? progress.value;
        }
      },
      onError: message => {
        if (!current(epoch) || controller.signal.aborted) return;
        problem.value = { code: 'client.stream_failed', title: message, status: 500, type: 'about:blank' };
      }
    }, controller.signal);
    if (current(epoch) && !controller.signal.aborted) await refreshRunQuietly(runId, controller.signal);
  } catch (error: unknown) {
    if (current(epoch) && !controller.signal.aborted && !clearIfInaccessible(error)) {
      problem.value = toProblem(error, 'aiAgentRuns.streamFailed');
    }
  } finally {
    if (streamController.value === controller) { streaming.value = false; streamController.value = undefined; }
  }
}

async function refreshRunQuietly(runId: string, signal: AbortSignal): Promise<void> {
  const epoch = contextEpoch; const request = loadEpoch;
  try {
    const result = await getAiAgentRun(runId, signal);
    if (!current(epoch) || signal.aborted || request !== loadEpoch) return;
    const previous = activeRun.value;
    if (previous && result.id.toLowerCase() === runId.toLowerCase() && result.definitionKey === previous.definitionKey
      && result.definitionVersion === previous.definitionVersion && result.createdAtUtc === previous.createdAtUtc
      && (result.updatedAtUtc === previous.updatedAtUtc || Date.parse(result.updatedAtUtc) >= Date.parse(previous.updatedAtUtc))) activeRun.value = result;
  } catch (error) {
    if (current(epoch) && !signal.aborted && request === loadEpoch) clearIfInaccessible(error);
  }
}

async function handleCreate(): Promise<void> {
  if (!canRead.value || loading.value || !session.can('ai.agent_runs.create')) return;
  const epoch = contextEpoch, selection = loadEpoch;
  if (!createModelId.value || (creatingWorkflow.value ? !createTargetId.value : !createPrompt.value.trim())) {
    showWarning(t('aiAgentRuns.createValidation'));
    return;
  }

  loading.value = true;
  problem.value = undefined;
  try {
    const draft: Omit<CreateAiAgentRunRequest, 'clientRequestId'> = {
      definitionKey: createDefinitionKey.value,
      modelConfigId: createModelId.value,
      prompt: creatingWorkflow.value ? '' : createPrompt.value.trim(),
      inputTokenLimit: Math.min(4096, promptVersion.value?.body.inputTokenLimit ?? 4096),
      outputTokenLimit: Math.min(4096, promptVersion.value?.body.outputTokenLimit ?? 4096),
      ...(promptVersion.value ? { promptVersionId: promptVersion.value.id } : {}),
      ...(creatingWorkflow.value ? { targetChatSessionId: createTargetId.value } : {})
    };
    // 同一上下文中结果不明的相同载荷沿用原幂等身份；修改载荷或已知接受后才创建新身份。
    const fingerprint = JSON.stringify(draft);
    if (pendingCreate?.fingerprint !== fingerprint) pendingCreate = { fingerprint, body: { clientRequestId: crypto.randomUUID(), ...draft } };
    const attempt = pendingCreate;
    const created = await createAiAgentRun(attempt.body, contextController.signal);
    if (!current(epoch)) return;
    if (pendingCreate === attempt) pendingCreate = undefined;
    if (selection !== loadEpoch) return;
    const refresh = loadRun(created.runId), refreshedSelection = loadEpoch;
    await refresh;
    if (!current(epoch) || refreshedSelection !== loadEpoch) return;
    showSuccess(t('aiAgentRuns.createSucceeded'));
  } catch (error: unknown) {
    if (current(epoch) && selection === loadEpoch) problem.value = toProblem(error, 'aiAgentRuns.createFailed');
  } finally {
    if (current(epoch) && selection === loadEpoch) loading.value = false;
  }
}

async function handleAction(kind: 'cancel' | 'resume'): Promise<void> {
  if (!canRead.value || !activeRun.value || pendingAction.value || !session.can(`ai.agent_runs.${kind}`)
    || !(kind === 'cancel' ? canCancel.value : canResume.value)) return;
  const epoch = contextEpoch; const selection = loadEpoch; const runId = activeRun.value.id;
  const operation = { runId, kind }; pendingAction.value = operation; problem.value = undefined;
  // 操作属于派发时的运行和读取代次；切换后旧成功或错误都不能接管当前页面。
  const selected = () => current(epoch) && selection === loadEpoch && activeRun.value?.id === runId;
  try {
    const accepted = await (kind === 'cancel' ? cancelAiAgentRun : resumeAiAgentRun)(runId, contextController.signal);
    if (!selected()) return;
    if (accepted !== true) throw new Error('client.ai_agent_run_operation_rejected');
    const refresh = loadRun(runId); const refreshedSelection = loadEpoch;
    // POST 已获明确回执，读取已清除旧运行；长事件流不能继续占用操作派发锁。
    if (pendingAction.value === operation) pendingAction.value = undefined;
    await refresh;
    if (current(epoch) && refreshedSelection === loadEpoch && activeRun.value?.id === runId)
      showSuccess(t(kind === 'cancel' ? 'aiAgentRuns.cancelSucceeded' : 'aiAgentRuns.resumeSucceeded'));
  } catch (error: unknown) {
    if (selected()) problem.value = toProblem(error, kind === 'cancel' ? 'aiAgentRuns.cancelFailed' : 'aiAgentRuns.resumeFailed');
  } finally {
    // 上下文切换可以开启新操作；旧请求的收尾不能解锁新操作。
    if (pendingAction.value === operation) pendingAction.value = undefined;
  }
}
function handleCancel(): Promise<void> { return handleAction('cancel'); }
function handleResume(): Promise<void> { return handleAction('resume'); }

function leavePage() {
  pageActive.value = false;
  resetContext();
}
onBeforeUnmount(leavePage);
onDeactivated(leavePage);
onActivated(() => {
  if (pageActive.value) return;
  pageActive.value = true;
  void loadModels();
  // 路由先于缓存组件激活，只消费停用期间的新导航，不回放旧链接。
  const id = linkOnActivation;
  linkOnActivation = undefined;
  if (id && route.query.taskId === id && isTenantSessionContext(session.currentUser)) void loadRun(id);
});

// 只有显式导航才能选择另一条运行，移除或替换链接时立即丢弃旧详情。
watch([() => route.name, () => route.query.taskId], ([name, id], previous) => {
  if (name !== 'ai-agent-runs') { resetContext(); return; }
  if (previous.length) clearRun();
  linkOnActivation = undefined;
  if (!isTenantSessionContext(session.currentUser) || !validRunId(id)) return;
  if (!pageActive.value) linkOnActivation = id;
  else void loadRun(id);
}, { immediate: true, flush: 'sync' });

async function loadModels() {
  if (!canRead.value || !session.can('ai.agent_runs.create') || !session.can('ai.model_configs.read')) return;
  const epoch = contextEpoch;
  try {
    const result = await listAiModelConfigs({ page: 1, pageSize: 100, isEnabled: true }, contextController.signal);
    if (current(epoch) && !promptVersion.value) createModelId.value = result.items.find(item => item.isDefault)?.id ?? result.items[0]?.id ?? '';
  } catch { /* 模型列表失败不覆盖已选版本。 */ }
}
void loadModels();
</script>

<template>
  <section v-if="canRead" class="ai-agent-runs-view art-page-stack" :aria-busy="loading || streaming || !!pendingAction">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('aiAgentRuns.title') }}</h1>

    <ElAlert
      v-if="problem"
      type="error"
      :title="problem.title ?? problem.code"
      show-icon
      :closable="false"
      class="art-page-alert"
    />

    <ElCard shadow="never">
      <div class="ai-agent-runs-toolbar">
        <ElInput
          :model-value="runIdInput" @update:model-value="editRunId"
          :aria-label="t('aiAgentRuns.runIdPlaceholder')"
          :placeholder="t('aiAgentRuns.runIdPlaceholder')"
          data-testid="ai-agent-runs-id"
        />
        <ElButton type="primary" :loading="loading" data-testid="ai-agent-runs-load" @click="loadRun()">
          {{ t('aiAgentRuns.loadRun') }}
        </ElButton>
        <PermissionGate code="ai.agent_runs.cancel">
          <ElButton
            v-if="canCancel"
            type="warning"
            data-testid="ai-agent-runs-cancel"
            :disabled="!!pendingAction"
            :loading="pendingAction?.runId === activeRun?.id && pendingAction?.kind === 'cancel'"
            @click="handleCancel"
          >
            {{ t('aiAgentRuns.cancelRun') }}
          </ElButton>
        </PermissionGate>
        <PermissionGate code="ai.agent_runs.resume">
          <ElButton
            v-if="canResume"
            type="success"
            data-testid="ai-agent-runs-resume"
            :disabled="!!pendingAction"
            :loading="pendingAction?.runId === activeRun?.id && pendingAction?.kind === 'resume'"
            @click="handleResume"
          >
            {{ t('aiAgentRuns.resumeRun') }}
          </ElButton>
        </PermissionGate>
      </div>
    </ElCard>

    <AiPromptPanel :model-id="createModelId" @select="selectPrompt" />
    <AiWorkflowApprovalPanel :run-id="activeRun?.statusKey === 'awaiting_approval' && activeRun.definitionKey !== 'fullnet-personal-schedule-complete-v1' ? activeRun.id : undefined" />
    <AiPersonalScheduleCompletionReceiptPanel v-if="activeRun?.definitionKey === 'fullnet-personal-schedule-complete-v1'" :run-id="activeRun.id" />
    <AiAgentReconciliationPanel v-if="activeRun?.statusKey === 'reconciliation_required'" :key="activeRun.id"
      :run-id="activeRun.id" @reconciled="loadRun(activeRun.id)" />

    <PermissionGate code="ai.agent_runs.create">
      <ElCard shadow="never" class="ai-agent-runs-create-card">
        <template #header>{{ t('aiAgentRuns.createTitle') }}</template>
        <div class="ai-agent-runs-create-form">
          <ElButton v-if="promptVersion" data-testid="prompt-clear-binding" @click="selectPrompt(undefined)">{{ promptText(locale, 'clear') }} · v{{ promptVersion.version }}</ElButton>
          <ElSelect v-model="createDefinitionKey" :aria-label="t('aiAgentRuns.fieldDefinition')" :disabled="!!promptVersion" :placeholder="t('aiAgentRuns.fieldDefinition')">
            <ElOption
              v-for="option in definitionOptions"
              :key="option.value"
              :label="option.label === 'linear' || option.label === 'parallel' ? workflowText(option.label) : option.label"
              :value="option.value"
            />
          </ElSelect>
          <ElInput v-model="createModelId" data-testid="ai-agent-runs-create-model" :disabled="!!promptVersion" :placeholder="t('aiAgentRuns.fieldModelId')" />
          <AiWorkflowTargetPicker v-if="creatingWorkflow" v-model="createTargetId" :disabled="loading" />
          <ElInput
            v-model="createPrompt"
            :disabled="creatingWorkflow"
            data-testid="ai-agent-runs-create-prompt"
            type="textarea"
            :rows="3"
            :placeholder="t('aiAgentRuns.fieldPrompt')"
          />
          <ElButton type="primary" data-testid="ai-agent-runs-create" :loading="loading" @click="handleCreate">
            {{ t('aiAgentRuns.createRun') }}
          </ElButton>
        </div>
      </ElCard>
    </PermissionGate>

    <ElCard v-if="activeRun" shadow="never" data-testid="ai-agent-run-summary">
      <template #header>{{ t('aiAgentRuns.runSummary') }}</template>
      <ElDescriptions :column="1" border class="run-summary">
        <ElDescriptionsItem :label="t('aiAgentRuns.fieldRunId')"><code translate="no">{{ activeRun.id }}</code></ElDescriptionsItem>
        <ElDescriptionsItem :label="t('aiAgentRuns.fieldStatus')">
          <ElTag disable-transitions>{{ activeRun.statusKey }}</ElTag>
        </ElDescriptionsItem>
        <ElDescriptionsItem :label="t('aiAgentRuns.fieldDefinition')">{{ activeRun.definitionKey }}</ElDescriptionsItem>
        <ElDescriptionsItem :label="t('aiAgentRuns.fieldDeadline')">{{ activeRun.deadlineAtUtc }}</ElDescriptionsItem>
        <ElDescriptionsItem :label="t('aiAgentRuns.fieldUpdatedAt')">{{ activeRun.updatedAtUtc }}</ElDescriptionsItem>
        <ElDescriptionsItem v-if="progress?.budget" :label="t('aiAgentRuns.fieldTokens')">
          {{ progress.budget?.inputTokens ?? 'unknown' }} / {{ progress.budget?.outputTokens ?? 'unknown' }}
        </ElDescriptionsItem>
        <ElDescriptionsItem v-if="progress?.budget?.usageStatus" :label="t('aiAgentRuns.fieldUsageStatus')">
          {{ progress.budget?.usageStatus }} ({{ progress.budget?.outcome ?? 'unknown' }})
        </ElDescriptionsItem>
      </ElDescriptions>
    </ElCard>

    <ElCard v-if="progress?.steps?.length" shadow="never">
      <template #header>{{ t('aiAgentRuns.stepsTitle') }}</template>
      <ElTable :data="progress?.steps ?? []" size="small">
        <ElTableColumn prop="stepKey" :label="t('aiAgentRuns.fieldStepKey')" min-width="160" />
        <ElTableColumn prop="statusKey" :label="t('aiAgentRuns.fieldStatus')" width="120" />
        <ElTableColumn prop="inputTokens" :label="t('aiAgentRuns.fieldInputTokens')" width="120" />
        <ElTableColumn prop="outputTokens" :label="t('aiAgentRuns.fieldOutputTokens')" width="120" />
        <ElTableColumn prop="errorCode" :label="t('aiAgentRuns.fieldErrorCode')" min-width="160" />
      </ElTable>
    </ElCard>

    <ElCard shadow="never" class="ai-agent-runs-events-card">
      <template #header>{{ t('aiAgentRuns.eventsTitle') }}</template>
      <ElTable :data="events" size="small" max-height="320">
        <ElTableColumn prop="eventType" :label="t('aiAgentRuns.fieldEventType')" width="180" />
        <ElTableColumn :label="t('aiAgentRuns.fieldEventPayload')" min-width="320">
          <template #default="{ row }">
            <code class="ai-agent-runs-event-payload">{{ JSON.stringify(row.payload) }}</code>
          </template>
        </ElTableColumn>
      </ElTable>
    </ElCard>
  </section>
</template>

<style scoped>
.ai-agent-runs-view > :deep(.el-card) {
  flex-shrink: 0;
  min-width: 0;
  margin-bottom: 16px;
}

.ai-agent-runs-toolbar {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  align-items: center;
}

.ai-agent-runs-toolbar > :deep(.el-input) {
  flex: 1 1 350px;
  min-width: 0;
}

.ai-agent-runs-view > .art-page-alert {
  flex-shrink: 0;
  margin-bottom: 16px;
}

.art-page-alert :deep(.el-alert__title) {
  color: var(--el-text-color-primary);
}

.run-summary :deep(.el-descriptions__label) {
  width: 124px;
}

.run-summary :deep(.el-descriptions__content) {
  overflow-wrap: anywhere;
}

.run-summary :deep(.el-tag) {
  max-width: 100%;
  height: auto;
  min-height: 24px;
  white-space: normal;
}

@media (max-width: 540px) {
  .run-summary :deep(.el-descriptions__cell) {
    display: block;
    width: 100%;
  }
}

.ai-agent-runs-create-form {
  display: grid;
  gap: 12px;
}

.ai-agent-runs-event-payload {
  display: block;
  white-space: pre-wrap;
  word-break: break-word;
}
</style>
