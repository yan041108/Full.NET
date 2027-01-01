<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue';
import { ElButton, ElDrawer, ElInput, ElOption, ElSelect } from 'element-plus';
import { listWorkflowConnectors, type WorkflowConnectorCatalogItem } from '../api/workflow-connectors';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';

defineProps<{ disabled: boolean }>();
const { t } = useAdminI18n();
const session = useSessionStore();
const open = ref(false), loading = ref(false), failed = ref(false);
const entries = ref<readonly WorkflowConnectorCatalogItem[]>([]);
const search = ref(''), filter = ref<'all' | 'available' | 'retired'>('all');
const visible = computed(() => {
  const term = search.value.trim().toLowerCase();
  return entries.value.filter(entry => (filter.value === 'all' || entry.allowNewBindings === (filter.value === 'available'))
    && (!term || [entry.connectorKey + '@' + entry.connectorVersion, ...entry.inputParameters.map(p => p.parameterKey),
      ...entry.outputParameters.map(p => p.parameterKey)].some(text => text.toLowerCase().includes(term))));
});
let pending: AbortController | undefined;
function reset(): void {
  pending?.abort(); pending = undefined; entries.value = []; open.value = false;
  search.value = ''; filter.value = 'all'; loading.value = false; failed.value = false;
}
watch(() => [session.currentUser, session.switching, session.can('workflow.definitions.read')], reset, { flush: 'sync' });
onBeforeUnmount(reset);
async function load(): Promise<void> {
  if (session.switching || !session.can('workflow.definitions.read')) return;
  pending?.abort();
  const request = new AbortController();
  pending = request; open.value = true; loading.value = true; failed.value = false; entries.value = [];
  try {
    const response = await listWorkflowConnectors(request.signal);
    if (pending === request) entries.value = response.items;
  } catch {
    if (pending === request) failed.value = true;
  } finally {
    if (pending === request) { pending = undefined; loading.value = false; }
  }
}
</script>

<template>
  <ElButton data-testid="workflow-connector-directory" :disabled="disabled || loading" @click="load">{{ t('workflowDesigner.connector.directory') }}</ElButton>
  <ElDrawer :model-value="open" :title="t('workflowDesigner.connector.directory')" size="min(660px, 96vw)" destroy-on-close @close="reset">
    <p>{{ t('workflowDesigner.connector.directoryHelp') }}</p>
    <div class="catalog-filter">
      <ElInput v-model="search" clearable :placeholder="t('workflowDesigner.connector.search')" :aria-label="t('workflowDesigner.connector.search')" />
      <ElSelect v-model="filter" :aria-label="t('workflowDesigner.connector.version')">
        <ElOption v-for="state in (['all', 'available', 'retired'] as const)" :key="state" :value="state" :label="t(`workflowDesigner.connector.${state}`)" />
      </ElSelect>
      <ElButton :loading="loading" @click="load">{{ t('workflowDesigner.connector.refresh') }}</ElButton>
    </div>
    <p v-if="failed" role="alert">{{ t('workflowDesigner.connector.loadFailed') }}</p>
    <p v-else-if="!loading && !visible.length" role="status">{{ t(entries.length ? 'workflowDesigner.connector.noMatch' : 'workflowDesigner.connector.emptyCatalog') }}</p>
    <details v-for="entry in visible" :key="entry.connectorKey + '@' + entry.connectorVersion">
      <summary><code translate="no">{{ entry.connectorKey }} · v{{ entry.connectorVersion }}</code>
        <span>{{ t(entry.allowNewBindings ? 'workflowDesigner.connector.available' : 'workflowDesigner.connector.retired') }}</span>
      </summary>
      <p>{{ t(entry.supportsIdempotency ? 'workflowDesigner.connector.idempotent' : 'workflowDesigner.connector.nonIdempotent') }}</p>
      <p>{{ t('workflowDesigner.connector.limits', { seconds: entry.timeoutSeconds, attempts: entry.maximumAttempts }) }}</p>
      <template v-for="group in (['inputs', 'outputs'] as const)" :key="group">
        <h3>{{ t(`workflowDesigner.connector.${group}`) }}</h3>
        <ul>
          <li v-for="parameter in group === 'inputs' ? entry.inputParameters : entry.outputParameters" :key="parameter.parameterKey">
            <strong v-if="group === 'inputs' && parameter.parameterKey.startsWith('header.X-Workflow-')">{{ t('workflowDesigner.connector.header') }} · </strong>
            <code translate="no">{{ parameter.parameterKey }} · {{ parameter.fieldTypeKey }}</code>
            {{ t(parameter.required ? 'workflowDesigner.connector.required' : 'workflowDesigner.connector.optional') }}
          </li>
        </ul>
      </template>
    </details>
  </ElDrawer>
</template>
<style scoped>
.catalog-filter { display: grid; grid-template-columns: minmax(0, 1fr) 9rem auto; gap: 8px; margin: 1rem 0; }
details { padding: 1rem 0; border-bottom: 1px solid var(--el-border-color-lighter); overflow-wrap: anywhere; }
summary { cursor: pointer; font-weight: 600; }
summary span { margin-inline-start: 1rem; color: var(--el-text-color-secondary); font-weight: 400; }
h3 { font-size: 1rem; }
@media (max-width: 560px) { .catalog-filter { grid-template-columns: 1fr; } }
</style>
