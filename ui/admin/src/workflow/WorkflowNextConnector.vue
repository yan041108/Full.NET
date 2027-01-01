<script setup lang="ts">
import { computed, ref } from 'vue';
import { ElButton, ElDialog } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import { useAdminI18n } from '../i18n/adminI18n';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';
import { configureNextConnector, type WorkflowConnectorConfiguration } from './workflow-connector';
import WorkflowConnectorEditor from './WorkflowConnectorEditor.vue';

const props = defineProps<{ child?: WorkflowVue3Node | null; endKey?: string; fields: readonly WorkflowFormField[]; disabled: boolean }>();
const emit = defineEmits<{ change: [node: WorkflowVue3Node] }>();
const { t } = useAdminI18n();
const open = ref(false);
const existing = computed(() => props.child?.type === 6 ? props.child : undefined);
const policy = computed(() => existing.value?.connectorPolicy as WorkflowConnectorConfiguration['connectorPolicy'] | undefined);

// 仅暂存到当前抽屉，取消父节点编辑时不改变画布。已经存在的直接同步后继原地编辑。
function apply(value: WorkflowConnectorConfiguration): void {
  if (props.disabled) return;
  emit('change', configureNextConnector(props.child, value, t('workflowDesigner.connector.followUp')));
  open.value = false;
}
</script>

<template>
  <section class="workflow-next-connector" data-testid="workflow-next-connector">
    <h3>{{ t('workflowDesigner.connector.followUp') }}</h3>
    <p>{{ t('workflowDesigner.connector.nextHelp') }}</p>
    <strong v-if="policy">{{ policy.connectorKey }}@{{ policy.connectorVersion }}</strong>
    <ElButton :disabled="disabled" data-testid="workflow-next-configure" @click="open = true">
      {{ t(existing ? 'workflowDesigner.connector.editNext' : 'workflowDesigner.connector.addNext') }}
    </ElButton>
    <ElDialog v-model="open" append-to-body destroy-on-close width="min(720px, 94vw)" :title="t('workflowDesigner.connector.followUp')">
      <WorkflowConnectorEditor v-if="open" :model-value="existing" :route-start="existing ? existing.childNode : child" :end-key="endKey" :fields="fields" :disabled="disabled" @save="apply" @cancel="open = false" />
    </ElDialog>
  </section>
</template>

<style scoped>
.workflow-next-connector { display: grid; gap: .5rem; justify-items: start; margin-block: 1rem; }
.workflow-next-connector :is(h3, p) { margin: 0; }
.workflow-next-connector p { color: var(--el-text-color-regular); line-height: 1.6; }
</style>
