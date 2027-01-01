<script setup lang="ts">
import { computed, onBeforeUnmount, onDeactivated, ref, watch } from 'vue';
import { ElButton, ElDrawer } from 'element-plus';
import type { WorkflowPendingStart } from '@fullnet/client-contracts';
import { confirmPendingStart, listPendingStarts } from '../api/workflow-subprocess-starts';
import type { WorkflowAssigneeSelections } from '../api/workflow-starter-selections';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import WorkflowStarterSelectionPicker from './WorkflowStarterSelectionPicker.vue';

defineProps<{ disabled?: boolean }>();
const session = useSessionStore();
const { t } = useAdminI18n();
const allowed = computed(() => !session.switching && session.can('workflow.instances.start'));
const visible = ref(false);
const busy = ref(false);
const failed = ref(false);
const success = ref(false);
const page = ref(1);
const hasMore = ref(false);
const rows = ref<WorkflowPendingStart[]>([]);
const selected = ref<WorkflowPendingStart>();
const selections = ref<WorkflowAssigneeSelections>({});
const ready = ref(false);
let controller: AbortController | undefined;

function choose(item?: WorkflowPendingStart): void {
  ready.value = false;
  selections.value = {};
  selected.value = item;
  success.value = false;
}

function reset(): void {
  controller?.abort();
  choose();
  rows.value = [];
  hasMore.value = false;
  page.value = 1;
  visible.value = busy.value = failed.value = false;
}

// 停用页面或切换身份后，旧请求即使返回也不能更新新会话的选项与回执。
watch(() => [session.currentUser, session.currentUser?.id, session.currentUser?.sessionId, session.currentUser?.tenantId,
  session.currentUser?.scope, session.currentUser?.profileVersion, allowed.value], reset, { flush: 'sync' });
onBeforeUnmount(reset);
onDeactivated(reset);

async function load(number: number, confirmed = false): Promise<void> {
  if (!allowed.value || busy.value) return;
  controller?.abort();
  controller = new AbortController();
  const { signal } = controller;
  choose();
  visible.value = busy.value = true;
  failed.value = hasMore.value = false;
  success.value = confirmed;
  rows.value = [];
  page.value = number;
  try {
    const result = await listPendingStarts(number, signal);
    if (signal.aborted) return;
    rows.value = result.items;
    hasMore.value = result.hasMore;
  } catch {
    if (!signal.aborted) failed.value = true;
  } finally {
    if (!signal.aborted) busy.value = false;
  }
}

async function confirm(): Promise<void> {
  if (!allowed.value || !selected.value || !ready.value || busy.value || failed.value) return;
  controller = new AbortController();
  const { signal } = controller;
  busy.value = true;
  try {
    await confirmPendingStart(selected.value, selections.value, signal);
  } catch {
    if (!signal.aborted) {
      failed.value = true;
      busy.value = false;
    }
    return;
  }
  if (signal.aborted) return;
  busy.value = false;
  await load(1, true);
}
</script>

<template>
  <ElButton v-if="allowed" data-testid="workflow-pending-starts" :disabled="disabled || visible" @click="load(1)">
    {{ t('workflowPendingStarts.title') }}
  </ElButton>
  <ElDrawer v-if="allowed && visible" :model-value="visible" append-to-body :title="t('workflowPendingStarts.title')"
    size="min(560px, 100%)" @update:model-value="reset">
    <p v-if="success" data-testid="workflow-pending-success" role="status">{{ t('workflowPendingStarts.success') }}</p>
    <p v-if="failed" role="alert">{{ t('workflowPendingStarts.failed') }}</p>
    <section v-if="selected && !failed" :aria-busy="busy">
      <h3>{{ selected.nodeName }}</h3>
      <p>{{ t('workflowPendingStarts.parent', { id: selected.parentInstanceId, sequence: selected.sequenceNo }) }}</p>
      <p>{{ t('workflowPendingStarts.help') }}</p>
      <WorkflowStarterSelectionPicker v-model="selections" :inert="busy"
        :source="{ kind: 'published', versionId: selected.definitionVersionId }" @ready="ready = $event" />
      <ElButton :disabled="busy" @click="choose()">{{ t('workflowPendingStarts.back') }}</ElButton>
      <ElButton type="primary" data-testid="workflow-pending-confirm" :loading="busy" :disabled="!ready || busy" @click="confirm">
        {{ t('workflowPendingStarts.confirm') }}
      </ElButton>
    </section>
    <section v-else :aria-busy="busy">
      <p v-if="!busy && !failed && !rows.length">{{ t('workflowPendingStarts.empty') }}</p>
      <template v-if="!failed">
        <article v-for="item in rows" :key="item.itemId" class="pending-item">
          <strong>{{ item.nodeName }}</strong>
          <p>{{ t('workflowPendingStarts.parent', { id: item.parentInstanceId, sequence: item.sequenceNo }) }}</p>
          <ElButton data-testid="workflow-pending-choose" :disabled="busy" @click="choose(item)">{{ t('workflowPendingStarts.choose') }}</ElButton>
        </article>
      </template>
      <ElButton :loading="busy" @click="load(page)">{{ t('workflowPendingStarts.refresh') }}</ElButton>
      <ElButton v-if="page > 1" :disabled="busy" @click="load(page - 1)">{{ t('workflowPendingStarts.previous') }}</ElButton>
      <ElButton v-if="hasMore && !failed" :disabled="busy" @click="load(page + 1)">{{ t('workflowPendingStarts.next') }}</ElButton>
    </section>
  </ElDrawer>
</template>

<style scoped>
.pending-item {
  overflow-wrap: anywhere;
  padding-block: 12px;
  margin-bottom: 12px;
  border-bottom: 1px solid var(--el-border-color);
}
</style>
