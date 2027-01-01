<script setup lang="ts">
import { computed, ref } from 'vue';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';
import type { WorkflowConnectorConfiguration } from './workflow-connector';
import WorkflowConnectorEditor from './WorkflowConnectorEditor.vue';
import { useSessionStore } from '../auth/session';
import WorkflowListenerRouteCheck from './WorkflowListenerRouteCheck.vue';
import { listenerAction, listenerChannels } from './workflow-activity-listeners';
import { ElButton, ElCheckbox, ElDialog, ElInput, ElOption, ElSelect } from 'element-plus';
import { useAdminI18n } from '../i18n/adminI18n';
import type { WorkflowActivityListener } from './workflow-activity-listeners';
const props = defineProps<{ modelValue: WorkflowActivityListener[]; disabled: boolean; copyNode?: boolean; allowSync?: boolean; ownerAccess?: Readonly<Record<string, string>>; fields?: readonly WorkflowFormField[]; routeStart?: WorkflowVue3Node | null; endKey?: string }>();
const emit = defineEmits<{ 'update:modelValue': [value: WorkflowActivityListener[]] }>();
const { t } = useAdminI18n();
const session = useSessionStore();
const tenant = computed(() => !session.switching && !!session.currentUser?.tenantId && session.currentUser.scope !== 'host');
function update(index: number, patch: Partial<WorkflowActivityListener>) {
  if (!props.disabled) emit('update:modelValue', props.modelValue.map((row, position) => position === index ? { ...row, ...patch } : { ...row }));
}
const editing = ref<number>();
function nextKey() {
  let sequence = 1;
  while (props.modelValue.some(row => row.listenerKey === `listener${sequence}`)) sequence++;
  return `listener${sequence}`;
}
function saveListener(connector: WorkflowConnectorConfiguration) {
  const index = editing.value;
  if (!props.allowSync || props.disabled || index === undefined) return;
  if (index === -1 && props.modelValue.length < 8) {
    emit('update:modelValue', [...props.modelValue, {
      listenerKey: nextKey(), eventKey: 'continued', actionKey: 'connector.sync', actionVersion: 1, connector
    }]);
  } else if (props.modelValue[index]?.actionKey === 'connector.sync') update(index, { connector });
  editing.value = undefined;
}
function add() {
  if (props.disabled || props.modelValue.length >= 8) return;
  emit('update:modelValue', [...props.modelValue, { listenerKey: nextKey(), eventKey: 'completed', actionKey: 'notify.initiator', actionVersion: 1 }]);
}
function remove(index: number) { if (!props.disabled) emit('update:modelValue', props.modelValue.filter((_, position) => position !== index)); }
</script>

<template>
  <section data-testid="workflow-activity-listeners">
    <h3>{{ t('workflowDesigner.listeners.title') }}</h3><p>{{ t(copyNode ? 'workflowDesigner.listeners.ccHelp' : 'workflowDesigner.listeners.help') }}</p>
    <div v-for="(row, index) in modelValue" :key="index" class="workflow-listener-row">
      <el-input :model-value="row.listenerKey" :aria-label="t('workflowDesigner.listeners.key')" :disabled="disabled" :maxlength="64" @update:model-value="update(index, { listenerKey: String($event) })" />
      <template v-if="row.actionKey === 'connector.sync'">
        <strong translate="no">{{ row.connector?.connectorPolicy?.connectorKey }}@{{ row.connector?.connectorPolicy?.connectorVersion }}</strong>
        <el-button :disabled="disabled || !allowSync" data-testid="workflow-listener-sync-edit" @click="editing = index">
          {{ t('workflowDesigner.listeners.syncEdit') }}
        </el-button>
      </template>
      <template v-else>
      <el-select data-testid="workflow-listener-phase" :model-value="row.eventKey" :aria-label="t('workflowDesigner.listeners.event')" :disabled="disabled" @update:model-value="update(index, { eventKey: $event })">
        <el-option value="created" :label="t('workflowDesigner.listeners.created')" />
        <el-option value="assigned" :label="t('workflowDesigner.listeners.assigned')" />
        <el-option value="completed" :label="t('workflowDesigner.listeners.completed')" />
        <el-option v-if="!copyNode" value="rejected" :label="t('workflowDesigner.listeners.rejected')" />
      </el-select>
      <label>{{ t('workflowDesigner.listeners.channel') }}
        <el-select data-testid="workflow-listener-action" :model-value="row.actionKey" :disabled="disabled" @update:model-value="update(index, { actionKey: $event })">
          <el-option v-if="tenant || row.actionKey === 'webhook.activity'" value="webhook.activity"
            :disabled="!tenant" :label="t('workflowDesigner.listeners.webhook')" />
          <el-option v-for="channel in listenerChannels" :key="channel" :value="listenerAction(channel)" :label="t(`workflowDesigner.listeners.${channel}`)" />
        </el-select>
      </label>
      </template>
      <div class="workflow-listener-actions">
        <el-checkbox data-testid="workflow-listener-enabled" :model-value="row.enabled !== false" :disabled="disabled"
          @update:model-value="update(index, { enabled: $event === true })">{{ t('workflowDesigner.listeners.enabled') }}</el-checkbox>
        <el-button :disabled="disabled" @click="remove(index)">{{ t('workflowDesigner.listeners.remove') }}</el-button>
      </div>
      <div v-if="row.actionKey === 'webhook.activity'" class="webhook-info" data-testid="workflow-listener-webhook">
        <p>{{ t(tenant ? 'workflowDesigner.listeners.webhookHelp' : 'workflowDesigner.listeners.tenantRequired') }}</p>
        <code translate="no">fullnet.workflow.activity.{{ row.eventKey }}.{{ row.listenerKey }}</code>
      </div>
      <WorkflowListenerRouteCheck v-else-if="row.actionKey !== 'notify.initiator' && row.actionKey !== 'connector.sync'" :listener="row" :disabled="disabled" />
    </div>
    <el-button data-testid="workflow-listener-add" :disabled="disabled || modelValue.length >= 8" @click="add">{{ t('workflowDesigner.listeners.add') }}</el-button>
    <template v-if="allowSync">
      <el-button data-testid="workflow-listener-sync-add" :disabled="disabled || modelValue.length >= 8" @click="editing = -1">
        {{ t('workflowDesigner.listeners.syncAdd') }}
      </el-button>
      <p>{{ t('workflowDesigner.listeners.syncHelp') }}</p>
      <ElDialog :model-value="editing !== undefined" append-to-body destroy-on-close width="min(720px, 94vw)"
        :title="t('workflowDesigner.listeners.syncDialog')" @update:model-value="!$event && (editing = undefined)">
        <WorkflowConnectorEditor v-if="editing !== undefined" :model-value="modelValue[editing]?.connector"
          :fields="fields ?? []" :owner-access="ownerAccess" :disabled="disabled" :route-start="routeStart" :end-key="endKey"
          @save="saveListener" @cancel="editing = undefined" />
      </ElDialog>
    </template>
  </section>
</template>

<style scoped>
.webhook-info { grid-column: 1 / -1; overflow-wrap: anywhere; }
.webhook-info code { user-select: all; }
.workflow-listener-actions { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: .25rem; }
.workflow-listener-row { display: grid; grid-template-columns: minmax(8rem, 1fr) minmax(8rem, 1fr); gap: .5rem; margin-block: .75rem; align-items: center; }
@media (max-width: 480px) { .workflow-listener-row { grid-template-columns: 1fr; } }
</style>
