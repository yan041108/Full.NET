<script setup lang="ts">
import AiKnowledgeCitationPosition from '../components/AiKnowledgeCitationPosition.vue';
import AiKnowledgeAnswerFeedback from '../components/AiKnowledgeAnswerFeedback.vue';
import AiFeedbackReviewPanel from '../components/AiFeedbackReviewPanel.vue';
import { computed, defineAsyncComponent, ref, watch } from 'vue';
import { ElAlert, ElButton, ElCard, ElEmpty, ElInput, ElMessageBox, ElOption, ElSelect, ElSwitch } from 'element-plus';
import { Plus, VideoPause } from '@element-plus/icons-vue';
import type { AiChatMessage, AiChatSession, AiChatSessionListItem, AiKnowledgeCitation, AiPersonalScheduleCitation, AiModelConfigListItem, FullNetProblemDetails } from '@fullnet/client-contracts';
import { isFullNetProblemDetails } from '@fullnet/client-contracts';
import PermissionGate from '../components/PermissionGate.vue';
import AiKnowledgeBaseMultiSelect from '../components/AiKnowledgeBaseMultiSelect.vue';
import AiKnowledgeSourceDialog from '../components/AiKnowledgeSourceDialog.vue';
import { personalScheduleAssistantText } from '../i18n/personal-schedule-assistant';
const AiPersonalScheduleSourceDialog = defineAsyncComponent(() => import('../components/AiPersonalScheduleSourceDialog.vue'));
import { canReadAiChat } from '../auth/ai-chat-access';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import { showError, showProblem, showWarning } from '../feedback/fullNetMessage';
import { listAiModelConfigs } from '../api/ai-model-configs';
import { askAiKnowledge, cancelAiChatGeneration, createAiChatSession, deleteAiChatSession, getAiChatSession, listAiChatSessions, streamAiChatMessage, updateAiChatSession } from '../api/ai-chat';
defineOptions({ name: 'AiChatView' });
const { t, locale } = useAdminI18n(); const session = useSessionStore();
const sessions = ref<AiChatSessionListItem[]>([]); const models = ref<AiModelConfigListItem[]>([]);
const selectedSessionId = ref(''); const activeSession = ref<AiChatSession>(); const draft = ref(''); const selectedModelId = ref('');
const loading = ref(false); const sending = ref(false); const cancelling = ref(false); const problem = ref<FullNetProblemDetails>();
const knowledgeMode = ref(false); const knowledgeBaseIds = ref<string[]>([]); const embeddingModelId = ref('');
const refusedIds = ref(new Set<string>()); const citationBases = new Map<string, string[]>();
const sourceOpen = ref(false); const sourceCitation = ref<AiKnowledgeCitation>(); const sourceBaseId = ref<string>();
const sourceCandidateBaseIds = ref<string[]>();
const scheduleCitation = ref<AiPersonalScheduleCitation>();
let refreshTimer: ReturnType<typeof setTimeout> | undefined;
let confirming = false;
let epoch = 0; let readEpoch = 0; let streamController: AbortController | undefined;
const pageSize = 50;
const nextPage = ref<number>();
const readable = computed(() => canReadAiChat(session));
const hostChat = computed(() => readable.value && session.currentUser?.tenantId === null);
const canCreate = computed(() => hostChat.value && session.can('ai.chat.sessions.create') && session.can('ai.models.read'));
const canCompose = computed(() => hostChat.value && session.can('ai.chat.messages.send'));
const draftBySession = new Map<string, string>();
const viewScope = useAuthorizedViewScope(session, reset, resume);

function resume(): void {
  if (!readable.value) return;
  void loadModels();
  void loadSessions();
}

function owns(item: Pick<AiChatSession, 'ownerUserId' | 'tenantId'>): boolean {
  const user = session.currentUser;
  return !!user && item.ownerUserId === user.id && item.tenantId === user.tenantId;
}

/** 读取和写入回执都必须对应当前本人会话，不能把其他对话的消息拼入当前历史。 */
function checkSession(result: AiChatSession, id: string): void {
  if (result.id !== id || !owns(result) || result.messages.some(item => item.sessionId !== id)
    || new Set(result.messages.map(item => item.id)).size !== result.messages.length
    || (result.hasOlderMessages !== undefined && typeof result.hasOlderMessages !== 'boolean')
    || (result.hasOlderMessages && !result.messages.length)) {
    throw new Error('client.invalid_ai_chat_session');
  }
}

function switchConversation(id: string): void {
  if (refreshTimer) clearTimeout(refreshTimer);
  if (selectedSessionId.value && draft.value) draftBySession.set(selectedSessionId.value, draft.value);
  draft.value = draftBySession.get(id) ?? '';
  draftBySession.delete(id);
  activeSession.value = undefined;
  selectedSessionId.value = id;
  sourceOpen.value = false;
  sourceCitation.value = undefined;
  scheduleCitation.value = undefined;
  knowledgeBaseIds.value = [];
}

const canAsk = computed(() => hostChat.value && !session.switching && ['ai.chat.messages.send', 'ai.knowledge_bases.read', 'ai.knowledge_documents.read', 'ai.knowledge_documents.source_read', 'ai.knowledge_documents.index_read'].every(code => session.can(code)));
const embeddingModels = computed(() => models.value.filter(model => ['text-embedding-3-small', 'text-embedding-3-large'].includes(model.modelId)));
const visibleMessages = computed(() => activeSession.value?.messages ?? []);
const validKnowledgeBases = computed(() => knowledgeBaseIds.value.length >= 1 && knowledgeBaseIds.value.length <= 8
  && new Set(knowledgeBaseIds.value.map(id => id.toLowerCase())).size === knowledgeBaseIds.value.length
  && knowledgeBaseIds.value.every(id => /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(id) && id !== '00000000-0000-0000-0000-000000000000'));
const canSend = computed(() => hostChat.value && !!activeSession.value && draft.value.trim().length > 0 && draft.value.trim().length <= 4096
  && !session.switching && !loading.value && !sending.value && !activeSession.value.isGenerating && session.can('ai.chat.messages.send')
  && (!knowledgeMode.value || (canAsk.value && validKnowledgeBases.value && !!embeddingModelId.value)));
function toProblem(error: unknown, fallbackKey: Parameters<typeof t>[0]): FullNetProblemDetails {
  return isFullNetProblemDetails(error) ? error : { code: 'client.request_failed', title: t(fallbackKey), status: 500, type: 'about:blank' };
}
/** 只在服务端明确拒绝历史读取时清空整页，网络异常保留已读内容以便重试。 */
function historyDenied(error: unknown): boolean {
  if (!isFullNetProblemDetails(error) || (error.status !== 401 && error.status !== 403)) return false;
  viewScope.invalidate();
  problem.value = error;
  return true;
}

function forgetSession(id: string): void {
  draft.value = '';
  draftBySession.delete(id);
  switchConversation('');
  sessions.value = sessions.value.filter(item => item.id !== id);
}

async function loadSession(id: string, older = false) {
  const previous = activeSession.value;
  const first = older ? previous?.messages[0] : undefined;
  if (!readable.value || id !== selectedSessionId.value || (older && (!first || previous?.id !== id))) return;
  const request = viewScope.begin('ai.chat.sessions.read');
  if (!request) return;
  const current = ++readEpoch;
  try {
    const result = await getAiChatSession(id, request.signal, first ? { createdAtUtc: first.createdAtUtc, id: first.id } : undefined);
    if (!request.current() || current !== readEpoch || selectedSessionId.value !== id) return;
    checkSession(result, id);
    if (older && previous) {
      // 服务端按时间和编号游标返回前一段，重复或无进展的窗口不能覆盖已读内容。
      const existing = new Set(previous.messages.map(item => item.id));
      if (result.messages.some(item => existing.has(item.id))) throw new Error('client.invalid_ai_chat_cursor');
      activeSession.value = { ...previous, hasOlderMessages: result.hasOlderMessages,
        messages: [...result.messages, ...previous.messages] };
    } else {
      activeSession.value = result;
    }
    if (result.messages.some(message => message.knowledgeUnavailableCode)) {
      scheduleCitation.value = undefined;
      sourceOpen.value = false;
      sourceCitation.value = undefined;
    }
  } catch (error) {
    if (!request.current() || current !== readEpoch || selectedSessionId.value !== id || historyDenied(error)) return;
    if (isFullNetProblemDetails(error) && error.status === 404) {
      forgetSession(id);
      problem.value = error;
      return;
    }
    throw error;
  } finally {
    request.finish();
  }
}

async function loadOlderMessages() {
  const current = activeSession.value;
  if (!current?.hasOlderMessages || !current.messages.length || loading.value || sending.value || cancelling.value) return;
  const scope = epoch;
  loading.value = true;
  try { await loadSession(current.id, true); }
  catch (error) { if (scope === epoch) showProblem(error, t('aiChat.loadFailed')); }
  finally { if (scope === epoch) loading.value = false; }
}

async function loadSessions(more = false) {
  const page = more ? nextPage.value : 1;
  if (!readable.value || !page || (more && (loading.value || sending.value || cancelling.value))) return;
  const request = viewScope.begin('ai.chat.sessions.read');
  if (!request) return;
  loading.value = true;
  problem.value = undefined;
  try {
    const result = await listAiChatSessions({ page, pageSize }, request.signal);
    if (!request.current()) return;
    if (result.page !== page || result.pageSize !== pageSize || !Number.isSafeInteger(result.total)
      || result.total < result.items.length || result.items.length > pageSize || !result.items.every(owns)
      || new Set(result.items.map(item => item.id)).size !== result.items.length) {
      throw new Error('client.invalid_ai_chat_session_page');
    }
    // 同一会话的新消息可改变分页顺序，续载时按编号合并，保留正在查看的对话。
    const byId = new Map((more ? sessions.value : []).map(item => [item.id, item]));
    for (const item of result.items) byId.set(item.id, item);
    sessions.value = [...byId.values()];
    nextPage.value = result.items.length && page * pageSize < result.total ? page + 1 : undefined;
    if (!selectedSessionId.value && sessions.value[0]) {
      switchConversation(sessions.value[0].id);
      await loadSession(selectedSessionId.value);
    }
  } catch (error) {
    if (request.current() && !historyDenied(error)) problem.value = toProblem(error, 'aiChat.loadFailed');
  } finally {
    if (request.current()) loading.value = false;
    request.finish();
  }
}

async function loadModels() {
  if (!hostChat.value || !session.can('ai.models.read')) return;
  const request = viewScope.begin('ai.models.read');
  if (!request) return;
  try {
    const result = await listAiModelConfigs({ page: 1, pageSize: 100, isEnabled: true }, request.signal);
    if (!request.current()) return;
    models.value = result.items.filter(item => item.isEnabled);
    selectedModelId.value = models.value.find(item => item.isDefault)?.id ?? models.value[0]?.id ?? '';
    embeddingModelId.value = embeddingModels.value[0]?.id ?? '';
  } catch (error) {
    if (request.current()) showProblem(error, t('common.loadFailed'));
  } finally { request.finish(); }
}
async function createSession() {
  if (!canCreate.value || loading.value || sending.value || cancelling.value) return;
  if (!selectedModelId.value) { showWarning(t('aiChat.modelRequired')); return; }
  const scope = epoch; loading.value = true;
  try {
    const result = await createAiChatSession({ modelConfigId: selectedModelId.value }); if (scope !== epoch) return;
    checkSession(result, result.id);
    sessions.value = [{ ...result, messageCount: result.messages.length, lastMessageAtUtc: result.messages.at(-1)?.createdAtUtc ?? null }, ...sessions.value];
    switchConversation(result.id);
    activeSession.value = result;
  } catch (error) { if (scope === epoch) showProblem(error, t('aiChat.createFailed')); }
  finally { if (scope === epoch) loading.value = false; }
}
async function selectSession(id: string) {
  if (!readable.value || sending.value || loading.value || cancelling.value
    || !sessions.value.some(item => item.id === id) || activeSession.value?.id === id) return;
  const scope = epoch;
  switchConversation(id);
  loading.value = true;
  problem.value = undefined;
  try { await loadSession(id); }
  catch (error) { if (scope === epoch) showProblem(error, t('aiChat.loadFailed')); }
  finally { if (scope === epoch) loading.value = false; }
}
async function renameSession() {
  const original = activeSession.value; const scope = epoch;
  if (!hostChat.value || !original || sending.value || loading.value || cancelling.value || !session.can('ai.chat.sessions.update')) return;
  loading.value = true;
  try {
    confirming = true;
    const { value } = await ElMessageBox.prompt(t('aiChat.renamePrompt'), t('aiChat.renameTitle'), { inputValue: original.title });
    if (scope !== epoch) return;
    confirming = false;
    if (activeSession.value !== original || !hostChat.value || !session.can('ai.chat.sessions.update')) return;
    const result = await updateAiChatSession(original.id, { title: value.trim(), version: original.version });
    if (scope !== epoch) return;
    checkSession(result, original.id);
    activeSession.value = result;
    await loadSessions();
  } catch (error) { if (scope === epoch && error !== 'cancel' && error !== 'close') showProblem(error, t('common.saveFailed')); }
  finally { if (scope === epoch) { confirming = false; loading.value = false; } }
}
async function removeSession() {
  const original = activeSession.value; const scope = epoch;
  if (!hostChat.value || !original || sending.value || loading.value || cancelling.value || !session.can('ai.chat.sessions.delete')) return;
  loading.value = true;
  try {
    confirming = true;
    await ElMessageBox.confirm(t('aiChat.confirmDelete', { title: original.title }), { type: 'warning' });
    if (scope !== epoch) return;
    confirming = false;
    if (activeSession.value !== original || !hostChat.value || !session.can('ai.chat.sessions.delete')) return;
    const removed = await deleteAiChatSession(original.id);
    if (scope !== epoch) return;
    if (!removed) throw new Error('client.invalid_ai_chat_delete');
    forgetSession(original.id);
    await loadSessions();
  } catch (error) { if (scope === epoch && error !== 'cancel' && error !== 'close') showProblem(error, t('common.requestFailed')); }
  finally { if (scope === epoch) { confirming = false; loading.value = false; } }
}
function patchAssistant(id: string, content: string, statusKey: string) {
  if (activeSession.value) activeSession.value = { ...activeSession.value, isGenerating: statusKey === 'streaming',
    messages: activeSession.value.messages.map(item => item.id === id ? { ...item, content, statusKey } : item) };
}
async function sendMessage() {
  if (!activeSession.value || !canSend.value) return;
  const scope = epoch; const original = activeSession.value; const content = draft.value.trim(); const useKnowledge = knowledgeMode.value;
  const bases = [...knowledgeBaseIds.value]; const embedding = embeddingModelId.value;
  draft.value = ''; sending.value = true; const controller = new AbortController(); streamController = controller;
  const current = () => scope === epoch && streamController === controller && !controller.signal.aborted && activeSession.value?.id === original.id;
  const assistant: AiChatMessage = { id: crypto.randomUUID(), sessionId: original.id, roleKey: 'assistant', content: '', statusKey: 'streaming', promptTokens: null, completionTokens: null, createdAtUtc: new Date().toISOString() };
  activeSession.value = { ...original, isGenerating: true, messages: [...original.messages, { ...assistant, id: crypto.randomUUID(), roleKey: 'user', content, statusKey: 'completed' }, assistant] };
  try {
    if (useKnowledge) {
      const result = await askAiKnowledge(original.id, { knowledgeBaseIds: bases, embeddingModelConfigId: embedding, question: content }, controller.signal);
      if (!current()) return;
      if (result.message.sessionId !== original.id) throw new Error('client.invalid_ai_knowledge_answer');
      activeSession.value = { ...activeSession.value!, isGenerating: false, messages: activeSession.value!.messages.map(item => item.id === assistant.id ? result.message : item) };
      citationBases.set(result.message.id, [...bases]); if (result.refused) refusedIds.value.add(result.message.id);
    } else {
      await streamAiChatMessage(original.id, { content }, {
        onDelta: delta => { if (current()) { assistant.content += delta; patchAssistant(assistant.id, assistant.content, 'streaming'); } },
        onDone: () => { if (current()) patchAssistant(assistant.id, assistant.content, 'completed'); },
        onError: message => { if (current()) { patchAssistant(assistant.id, assistant.content, 'failed'); showError(message); } }
      }, controller.signal);
    }
    if (!current()) return; await loadSession(original.id); if (current()) await loadSessions();
  } catch (error) {
    if (!current()) return;
    patchAssistant(assistant.id, '', 'failed'); if (!draft.value) draft.value = content;
    showProblem(error, t('aiChat.sendFailed'));
  } finally { if (scope === epoch && streamController === controller) { sending.value = false; streamController = undefined; } }
}
function scheduleGenerationRefresh(id: string, scope: number, remaining = 20) {
  if (refreshTimer) clearTimeout(refreshTimer);
  if (remaining <= 0 || scope !== epoch || activeSession.value?.id !== id || !activeSession.value.isGenerating) return;
  refreshTimer = setTimeout(async () => {
    refreshTimer = undefined;
    if (scope !== epoch || selectedSessionId.value !== id || session.switching || !session.can('ai.chat.sessions.read')) return;
    try { await loadSession(id); if (scope === epoch) scheduleGenerationRefresh(id, scope, remaining - 1); }
    catch (error) { if (scope === epoch) problem.value = toProblem(error, 'aiChat.loadFailed'); }
  }, 1500);
}
async function refreshSession() {
  if (!activeSession.value || loading.value || sending.value || session.switching || !session.can('ai.chat.sessions.read')) return;
  const id = activeSession.value.id; const scope = epoch; loading.value = true;
  try { await loadSession(id); if (scope === epoch) scheduleGenerationRefresh(id, scope); }
  catch (error) { if (scope === epoch) showProblem(error, t('aiChat.loadFailed')); }
  finally { if (scope === epoch) loading.value = false; }
}
async function stopGeneration() {
  const original = activeSession.value; const scope = epoch; const controller = streamController;
  if (!hostChat.value || !original || cancelling.value || !session.can('ai.chat.messages.cancel')) return;
  cancelling.value = true;
  try {
    // 先取消服务器共享槽位，再终止浏览器等待；Abort 本身不代表计费任务已停止。
    await cancelAiChatGeneration(original.id); if (scope !== epoch) return;
    controller?.abort(); await loadSession(original.id); if (scope === epoch) scheduleGenerationRefresh(original.id, scope);
  } catch (error) {
    if (scope === epoch) {
      showProblem(error, t('common.requestFailed'));
      try { await loadSession(original.id); if (scope === epoch) scheduleGenerationRefresh(original.id, scope); }
      catch (refreshError) { if (scope === epoch) problem.value = toProblem(refreshError, 'aiChat.loadFailed'); }
    }
  }
  finally { if (scope === epoch) cancelling.value = false; }
}
function openCitation(message: AiChatMessage, citation: AiKnowledgeCitation) {
  if (message.knowledgeUnavailableCode || !['ai.knowledge_bases.read', 'ai.knowledge_documents.read', 'ai.knowledge_documents.source_read'].every(code => session.can(code))) return;
  const bases = citationBases.get(message.id);
  sourceCitation.value = citation; sourceBaseId.value = bases?.length === 1 ? bases[0] : undefined;
  sourceCandidateBaseIds.value = bases ? [...bases] : undefined; sourceOpen.value = true;
}
function faqSourceUnavailable(business = false) {
  if (!business && !sourceCitation.value?.faqSource) return;
  scheduleCitation.value = undefined;
  ++readEpoch; sourceOpen.value = false; sourceCitation.value = undefined;
  const current = activeSession.value;
  if (!current) return;
  // 展示引用只是依赖子集，无法据此判断哪些旧答案仍安全；先清空全部知识正文，再只读重核历史。
  activeSession.value = { ...current, messages: current.messages.map(message => message.isKnowledgeAnswer || message.citations?.length
    ? { ...message, content: '', citations: [], personalScheduleCitations: [], knowledgeUnavailableCode: 'ai.knowledge.answer_unavailable' } : message) };
  const scope = epoch;
  void loadSession(current.id).catch(error => {
    if (scope === epoch) problem.value = toProblem(error, 'aiChat.loadFailed');
  });
}
function reset() {
  if (refreshTimer) { clearTimeout(refreshTimer); refreshTimer = undefined; }
  ++epoch; ++readEpoch;
  if (confirming) { confirming = false; ElMessageBox.close(); }
  streamController?.abort(); streamController = undefined; sessions.value = []; models.value = [];
  activeSession.value = undefined; selectedSessionId.value = ''; draft.value = ''; knowledgeBaseIds.value = []; embeddingModelId.value = ''; selectedModelId.value = ''; sourceCandidateBaseIds.value = undefined;
  nextPage.value = undefined;
  draftBySession.clear();
  sourceBaseId.value = undefined;
  refusedIds.value.clear(); citationBases.clear(); sourceOpen.value = false; sourceCitation.value = undefined; problem.value = undefined;
  scheduleCitation.value = undefined;
  sending.value = false; loading.value = false; cancelling.value = false; knowledgeMode.value = false;
}
watch(() => session.switching || !!session.currentUser?.passwordChangeRequired, suspended => {
  viewScope.invalidate();
  if (!suspended) resume();
}, { flush: 'sync' });
</script>

<template>
  <section class="ai-chat-view art-page-stack art-full-height" :aria-busy="loading || sending">
    <div v-if="readable" class="ai-chat-heading-row">
      <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t(hostChat ? 'aiChat.title' : 'aiChat.history') }}</h1>
      <AiFeedbackReviewPanel v-if="hostChat" />
      <PermissionGate code="ai.knowledge_bases.read"><router-link to="/ai/knowledge-bases">{{ t('knowledge.title') }}</router-link></PermissionGate>
      <PermissionGate code="ai.agent_runs.read">
        <router-link class="ai-chat-runs-link" to="/ai/agent-runs">{{ t('navigation.aiAgentRuns.title') }}</router-link>
      </PermissionGate>
    </div>

    <el-alert
      v-if="problem"
      type="error"
      :title="problem.title"
      :description="problem.detail"
      show-icon
      class="art-page-alert"
    />

    <div v-if="readable" class="ai-chat-layout">
      <el-card class="ai-chat-sidebar" shadow="never">
        <div v-if="canCreate" class="ai-chat-sidebar-actions">
          <el-select v-model="selectedModelId" :aria-label="t('aiChat.fieldModel')" :disabled="sending || loading" :placeholder="t('aiChat.fieldModel')" style="width: 100%">
            <el-option
              v-for="model in models"
              :key="model.id"
              :label="model.name"
              :value="model.id"
            />
          </el-select>
          <PermissionGate code="ai.chat.sessions.create">
            <el-button
              type="primary"
              :icon="Plus"
              data-testid="ai-chat-create"
              :disabled="sending || loading"
              @click="createSession"
            >
              {{ t('aiChat.newSession') }}
            </el-button>
          </PermissionGate>
        </div>
        <button
          v-for="item in sessions"
          :key="item.id"
          type="button"
          class="ai-chat-session-item"
          :disabled="sending || loading"
          :aria-pressed="item.id === selectedSessionId"
          :class="{ active: item.id === selectedSessionId }"
          @click="selectSession(item.id)"
        >
          <strong>{{ item.title }}</strong>
          <span>{{ item.modelName }}</span>
        </button>
        <el-button v-if="nextPage" class="ai-chat-more" data-testid="ai-chat-more" :disabled="loading || sending || cancelling"
          @click="loadSessions(true)">{{ t('aiChat.moreSessions') }}</el-button>
        <el-button v-if="problem && !sessions.length" :disabled="loading" @click="resume">{{ t('common.refresh') }}</el-button>
      </el-card>

      <el-card class="ai-chat-main art-full-height-card" shadow="never">
        <template v-if="activeSession">
          <header class="ai-chat-header">
            <div>
              <h2>{{ activeSession.title }}</h2>
              <p>{{ activeSession.modelName }}</p>
            </div>
            <div class="ai-chat-header-actions">
              <PermissionGate code="ai.chat.sessions.read"><el-button :disabled="sending || loading" data-testid="ai-chat-refresh" @click="refreshSession">{{ t('common.refresh') }}</el-button></PermissionGate>
              <PermissionGate v-if="hostChat" code="ai.chat.sessions.update">
                <el-button :disabled="sending || loading || cancelling" data-testid="ai-chat-rename" @click="renameSession">{{ t('aiChat.rename') }}</el-button>
              </PermissionGate>
              <PermissionGate v-if="hostChat" code="ai.chat.sessions.delete">
                <el-button type="danger" :disabled="sending || loading || cancelling" data-testid="ai-chat-delete" @click="removeSession">{{ t('aiChat.delete') }}</el-button>
              </PermissionGate>
              <PermissionGate v-if="hostChat" code="ai.chat.messages.cancel">
                <el-button
                  v-if="activeSession.isGenerating || sending"
                  :icon="VideoPause"
                  :loading="cancelling"
                  :disabled="cancelling"
                  data-testid="ai-chat-stop"
                  @click="stopGeneration"
                >
                  {{ t('aiChat.stop') }}
                </el-button>
              </PermissionGate>
            </div>
          </header>

          <div class="ai-chat-messages">
            <ElButton v-if="activeSession?.hasOlderMessages" data-testid="ai-chat-older" :disabled="loading || sending || cancelling" @click="loadOlderMessages">
              {{ t('common.loadOlder') }}
            </ElButton>
            <article
              v-for="message in visibleMessages"
              :key="message.id"
              class="ai-chat-message"
              :class="`role-${message.roleKey}`"
            >
              <header>{{ message.roleKey }}</header>
              <p v-if="message.knowledgeUnavailableCode" data-testid="knowledge-answer-unavailable">{{ t('knowledge.answerUnavailable') }}</p>
              <p v-else-if="refusedIds.has(message.id)" data-testid="knowledge-refused">{{ t('knowledge.refused') }}</p>
              <p v-else-if="message.roleKey === 'assistant' && message.statusKey === 'completed' && !message.content" data-testid="knowledge-no-answer">{{ t('knowledge.noAnswer') }}</p>
              <p v-else>{{ message.content || (message.statusKey === 'streaming' ? '...' : '') }}</p>
              <div v-if="!message.knowledgeUnavailableCode && message.citations?.length && session.can('ai.knowledge_bases.read') && session.can('ai.knowledge_documents.read') && session.can('ai.knowledge_documents.source_read')" class="ai-chat-citations">
                <el-button v-for="(citation, index) in message.citations" :key="citation.id" link type="primary" :disabled="!session.can('ai.knowledge_bases.read') || !session.can('ai.knowledge_documents.read') || !session.can('ai.knowledge_documents.source_read')" data-testid="knowledge-citation" @click="openCitation(message, citation)">{{ t('knowledge.citation', { number: index + 1 }) }} · <AiKnowledgeCitationPosition :citation="citation" /></el-button>
              </div>
              <AiKnowledgeAnswerFeedback v-if="hostChat && activeSession && message.isKnowledgeAnswer && message.statusKey === 'completed'" :session-id="activeSession.id" :message-id="message.id" :citations="message.citations ?? []" :unavailable="!!message.knowledgeUnavailableCode" :disabled="loading || sending" />
              <div v-if="!message.knowledgeUnavailableCode && session.can('calendar.personal_schedules.read') && session.can('calendar.personal_schedules.assistant_read')" class="ai-chat-citations">
                <ElButton v-for="citation in message.personalScheduleCitations ?? []" :key="citation.id" link type="primary" data-testid="knowledge-schedule-citation" @click="scheduleCitation = citation">
                  {{ personalScheduleAssistantText(locale, 'citation') }} · {{ citation.scheduleId }} · {{ citation.version }}
                </ElButton>
              </div>
            </article>
          </div>

          <div v-if="canAsk" class="ai-chat-knowledge">
            <el-switch v-model="knowledgeMode" :disabled="sending || loading" :active-text="t('knowledge.mode')" :aria-label="t('knowledge.mode')" data-testid="knowledge-mode" />
            <template v-if="knowledgeMode">
              <AiKnowledgeBaseMultiSelect v-model="knowledgeBaseIds" :disabled="sending || loading" />
              <el-select v-model="embeddingModelId" :disabled="sending || loading" :placeholder="t('knowledge.embedding')" :aria-label="t('knowledge.embedding')" data-testid="knowledge-embedding">
                <el-option v-for="model in embeddingModels" :key="model.id" :label="model.name" :value="model.id" />
              </el-select><p>{{ t('knowledge.askHint') }}</p>
            </template>
          </div>
          <footer v-if="canCompose" class="ai-chat-composer">
            <el-input
              v-model="draft"
              type="textarea"
              :rows="4"
              :maxlength="4096"
              :placeholder="t('aiChat.inputPlaceholder')"
              @keydown.ctrl.enter.prevent="sendMessage"
            />
            <PermissionGate code="ai.chat.messages.send">
              <el-button type="primary" :disabled="!canSend" @click="sendMessage">
                {{ t('aiChat.send') }}
              </el-button>
            </PermissionGate>
          </footer>
        </template>
        <el-empty v-else-if="!loading && !problem" :description="t(canCreate ? 'aiChat.emptyState' : hostChat ? 'aiChat.readOnlyEmpty' : 'aiChat.tenantEmpty')" />
      </el-card>
    </div>
    <AiKnowledgeSourceDialog v-if="sourceCitation" v-model:open="sourceOpen" :knowledge-base-id="sourceBaseId" :candidate-base-ids="sourceCandidateBaseIds" :document-id="sourceCitation.documentId" :version-id="sourceCitation.versionId" :citation="sourceCitation" @unavailable="faqSourceUnavailable" />
    <AiPersonalScheduleSourceDialog v-if="scheduleCitation" :schedule-id="scheduleCitation.scheduleId" :expected-version="scheduleCitation.version"
      :expected-hash="scheduleCitation.projectionHash" :allow-ask="false" @close="scheduleCitation = undefined" @invalidated="faqSourceUnavailable(true)" />
  </section>
</template>

<style scoped>
.ai-chat-knowledge { display: grid; gap: 12px; margin: 16px 0; }
.ai-chat-knowledge p { color: var(--el-text-color-secondary); margin: 0; font-size: 13px; }
.ai-chat-citations { display: flex; flex-wrap: wrap; gap: 8px; }
.ai-chat-citations :deep(.el-button) { height: auto; max-width: 100%; white-space: normal; text-align: left; }
.ai-chat-citations :deep(.el-button > span) { display: block; min-width: 0; }
.ai-chat-citations :deep(.el-button span) { white-space: normal; overflow-wrap: anywhere; }

.ai-chat-heading-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}

.ai-chat-runs-link {
  font-size: 14px;
  white-space: nowrap;
}

.ai-chat-layout {
  display: grid;
  grid-template-columns: 280px minmax(0, 1fr);
  gap: 16px;
  min-height: 70vh;
}

.ai-chat-sidebar :deep(.el-card__body) {
  max-height: 70vh;
  overflow-y: auto;
}

.ai-chat-more { width: 100%; }

.ai-chat-sidebar-actions {
  display: grid;
  gap: 12px;
  margin-bottom: 16px;
}

.ai-chat-session-item {
  display: grid;
  gap: 4px;
  width: 100%;
  margin-bottom: 8px;
  padding: 12px;
  border: 1px solid var(--el-border-color);
  border-radius: 8px;
  background: transparent;
  text-align: left;
  color: var(--el-text-color-primary);
  overflow-wrap: anywhere;
  cursor: pointer;
}

.ai-chat-session-item.active {
  border-color: var(--el-color-primary);
  background: var(--el-color-primary-light-9);
}

.ai-chat-header,
.ai-chat-composer {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  align-items: flex-start;
}

.ai-chat-messages {
  display: grid;
  gap: 12px;
  min-height: 360px;
  max-height: 55vh;
  overflow: auto;
  margin: 16px 0;
}

.ai-chat-message {
  min-width: 0;
  overflow-wrap: anywhere;
  padding: 12px;
  border-radius: 8px;
  background: var(--el-fill-color-light);
}

.ai-chat-message.role-user {
  justify-self: end;
  max-width: 80%;
}

.ai-chat-message.role-assistant {
  justify-self: start;
  max-width: 90%;
}

/* 多来源人工引用需要在窄屏完整展开，侧栏不能占满主会话的可交互宽度。 */
@media (max-width: 900px) {
  .ai-chat-layout { grid-template-columns: minmax(0, 1fr); grid-template-rows: auto minmax(0, 1fr); }
  .ai-chat-sidebar :deep(.el-card__body) { max-height: 28vh; }
  .ai-chat-header, .ai-chat-heading-row { flex-wrap: wrap; overflow-wrap: anywhere; }
  .ai-chat-header-actions { display: flex; flex-wrap: wrap; gap: 6px; }
  .ai-chat-messages { min-height: 180px; max-height: 42vh; }
}
</style>
