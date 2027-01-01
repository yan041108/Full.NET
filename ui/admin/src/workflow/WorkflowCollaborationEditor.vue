<script setup lang="ts">
import { computed, onBeforeUnmount, ref, shallowRef, watch } from 'vue';
import { ElButton, ElInput } from 'element-plus';
import { isWorkflowCollaborationId, type WorkflowCollaborationGrant } from '@fullnet/client-contracts';
import { getWorkflowCollaborationGrant } from '../api/workflow-collaboration-grants';
import { useAdminI18n } from '../i18n/adminI18n';
import { showProblem, showWarning } from '../feedback/fullNetMessage';
import { readWorkflowCollaboration, type WorkflowCollaborationConfiguration } from './workflow-collaboration-node';

const props = defineProps<{ modelValue?: unknown; definitionId?: string; formVersionId?: string; canRead: boolean; disabled: boolean }>();
const emit = defineEmits<{ save: [value: WorkflowCollaborationConfiguration]; cancel: [] }>();
const { t } = useAdminI18n();
const grantId = ref('');
const grant = shallowRef<WorkflowCollaborationGrant>();
const directions = ['inputFields', 'outputFields'] as const;
const loading = ref(false);
let epoch = 0; let controller: AbortController | undefined;
let expiryTimer: ReturnType<typeof setTimeout> | undefined;
let pinned: WorkflowCollaborationConfiguration['collaborationPolicy'] | undefined;
function clear(): void {
  epoch++;
  controller?.abort();
  controller = undefined;
  clearTimeout(expiryTimer);
  grant.value = undefined;
  loading.value = false;
}
// 抽屉可能长时间打开。长授权分段计时，避免超出浏览器定时器的整数上限。
function expirePreview(): void {
  if (!grant.value) return;
  const remaining = Date.parse(grant.value.expiresAtUtc) - Date.now();
  if (remaining <= 0) {
    clear();
    showWarning(t('workflowDesigner.collaboration.mismatch'));
    return;
  }
  expiryTimer = setTimeout(expirePreview, Math.min(remaining, 2_147_483_647));
}
function eligible(value: WorkflowCollaborationGrant): boolean {
  return value.statusKey === 'active' && value.revision === 2 && value.policyHash !== null && value.acceptance !== null &&
    value.offer.sourceDefinitionId === props.definitionId && value.offer.sourceFormVersionId === props.formVersionId && Date.parse(value.expiresAtUtc) > Date.now();
}
const canLookup = computed(() => props.canRead && !props.disabled && isWorkflowCollaborationId(props.definitionId) &&
  isWorkflowCollaborationId(props.formVersionId) && isWorkflowCollaborationId(grantId.value));
const ready = computed(() => canLookup.value && grant.value !== undefined && eligible(grant.value));
watch(() => [props.modelValue, props.definitionId, props.formVersionId, props.canRead, props.disabled], () => {
  clear();
  pinned = undefined;
  grantId.value = '';
  if (!props.canRead) return;
  try {
    pinned = readWorkflowCollaboration(props.modelValue).collaborationPolicy;
    grantId.value = pinned.grantId;
  } catch { /* 新节点可以尚未选择授权。 */ }
}, { immediate: true, flush: 'sync' });
onBeforeUnmount(clear);
async function load(expectedHash?: string): Promise<WorkflowCollaborationGrant | undefined> {
  clear(); if (!canLookup.value) return;
  const request = epoch; const current = new AbortController(); controller = current; loading.value = true;
  try {
    const value = await getWorkflowCollaborationGrant(grantId.value, current.signal);
    if (request !== epoch || current.signal.aborted) return;
    if (!eligible(value)) { showWarning(t('workflowDesigner.collaboration.mismatch')); return; }
    // 同一授权不能被静默换成另一份政策。新授权必须显式更换编号并先预览。
    if ((pinned?.grantId.toLowerCase() === value.id.toLowerCase() && pinned.policyHash !== value.policyHash) ||
      (expectedHash !== undefined && expectedHash !== value.policyHash)) {
      showWarning(t('workflowDesigner.collaboration.changed'));
      return;
    }
    grant.value = value;
    expirePreview();
    return value;
  } catch (error) {
    if (request === epoch && !current.signal.aborted) showProblem(error, t('workflowCollaboration.failed'));
  } finally { if (request === epoch) loading.value = false; }
}
async function save(): Promise<void> {
  // 保存前重新读取真实授权，不能从抽屉打开时的旧事实复用许可；服务端发布仍独立复核。
  if (!ready.value || !grant.value?.policyHash || loading.value) return;
  const value = await load(grant.value.policyHash);
  if (!value || value !== grant.value || !canLookup.value || !eligible(value)) return;
  emit('save', readWorkflowCollaboration({ collaborationPolicy: { schemaVersion: 1, grantId: value.id, grantRevision: 2, policyHash: value.policyHash } }));
}
</script>

<template>
  <section class="workflow-collaboration-editor" data-testid="workflow-collaboration-editor">
    <p>{{ t('workflowDesigner.collaboration.help') }}</p>
    <p v-if="!canRead" role="status">{{ t('workflowDesigner.collaboration.permissionRequired') }}</p>
    <p v-else-if="!definitionId || !formVersionId" role="status">{{ t('workflowDesigner.collaboration.selectForm') }}</p>
    <label><span>{{ t('workflowCollaboration.lookup') }}</span>
      <ElInput v-model="grantId" :disabled="disabled || !canRead || loading" :maxlength="36" data-testid="workflow-collaboration-grant-id" @input="clear" />
    </label>
    <ElButton v-if="canRead" :disabled="!canLookup || loading" data-testid="workflow-collaboration-load" @click="load()">{{ t('workflowCollaboration.load') }}</ElButton>
    <dl v-if="grant?.acceptance" data-testid="workflow-collaboration-preview">
      <dt>{{ t('workflowCollaboration.target') }}</dt><dd>{{ grant.targetTenantScopeKey }}</dd>
      <dt>{{ t('workflowCollaboration.targetWorkflowKey') }}</dt><dd>{{ grant.targetSummary?.definitionKey }}</dd>
      <dt>{{ t('workflowDesigner.collaboration.version') }}</dt>
      <dd data-testid="workflow-collaboration-version" translate="no">{{ grant.acceptance.targetDefinitionVersionId }}</dd>
      <dt>{{ t('workflowCollaboration.maximum') }}</dt>
      <dd data-testid="workflow-collaboration-maximum">{{ grant.acceptance.maximumActivities }}</dd>
      <template v-for="direction in directions" :key="direction">
        <dt>{{ t(`workflowDesigner.collaboration.${direction}`) }}</dt>
        <dd :data-testid="'workflow-collaboration-' + direction">
          <ul v-if="Object.keys(grant.acceptance[direction]).length">
            <li v-for="(to, from) in grant.acceptance[direction]" :key="from" translate="no">
              <code>{{ from }}</code> → <code>{{ to }}</code>
            </li>
          </ul>
          <span v-else>{{ t('workflowDesigner.collaboration.empty') }}</span>
        </dd>
      </template>
      <dt>{{ t('workflowCollaboration.expires') }}</dt><dd>{{ grant.expiresAtUtc }}</dd>
    </dl>
    <div class="workflow-collaboration-editor__actions">
      <ElButton v-if="canRead" type="primary" :disabled="!ready || disabled || loading" data-testid="workflow-collaboration-save" @click="save">{{ t('workflowDesigner.collaboration.save') }}</ElButton>
      <ElButton data-testid="workflow-collaboration-cancel" :disabled="loading" @click="emit('cancel')">{{ t('workflowDesigner.collaboration.cancel') }}</ElButton>
    </div>
  </section>
</template>

<style scoped>
.workflow-collaboration-editor { display: grid; gap: 12px; padding: 0 20px; }
.workflow-collaboration-editor label { display: grid; gap: 6px; }
.workflow-collaboration-editor dl { display: grid; gap: 4px; min-width: 0; margin: 0; }
.workflow-collaboration-editor dt { color: var(--el-text-color-secondary); margin-top: 6px; }
.workflow-collaboration-editor ul { list-style: none; margin: 0; padding: 0; }
.workflow-collaboration-editor dd { margin: 0; overflow-wrap: anywhere; }
.workflow-collaboration-editor__actions { display: flex; gap: 8px; flex-wrap: wrap; }
</style>
