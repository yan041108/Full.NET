<script setup lang="ts">
import { computed, ref } from 'vue';
import { ElButton, ElDialog } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import { useAdminI18n } from '../i18n/adminI18n';
import { connectorRouteKeys, maySkipConnectorOutput, designerActivities, designerRouteTargets, isDesignerRecord, requiredDesignerPredecessors } from './workflow-designer-graph';
import type { WorkflowVue3Node } from './workflow-vue3-adapter';
import type { WorkflowConnectorConfiguration } from './workflow-connector';
import WorkflowConnectorEditor from './WorkflowConnectorEditor.vue';

const props = defineProps<{
  root: WorkflowVue3Node; gateway: WorkflowVue3Node; fields: readonly WorkflowFormField[]; disabled: boolean;
}>();
const emit = defineEmits<{ apply: [key: string, config?: WorkflowConnectorConfiguration] }>();
const { t } = useAdminI18n();
const open = ref(false);
const switches = computed(() => props.fields.filter(item => item.fieldTypeKey === 'switch').map(item => item.fieldKey));
const graph = computed(() => [...designerActivities(props.root)]);
// 路由或子流程超时直接进入网关会绕过新插入的调用，不能把旧表单值展示成远程结果。
const bypass = computed(() => !props.gateway.id || graph.value.some(node =>
  connectorRouteKeys(node).includes(props.gateway.id!) ||
  designerRouteTargets(node).some(target => target.nodeKey === props.gateway.id) ||
  (isDesignerRecord(node.childTimeoutPolicy) && node.childTimeoutPolicy.actionKey === 'route' &&
    node.childTimeoutPolicy.nextNodeKey === props.gateway.id)));
const existing = computed(() => {
  if (bypass.value) return [];
  const producer = requiredDesignerPredecessors(props.root, props.gateway.id!, [6])
    .find(node => node.childNode?.id === props.gateway.id);
  const policy = producer?.connectorPolicy;
  if (!isDesignerRecord(policy) || maySkipConnectorOutput(policy) || !isDesignerRecord(policy.outputFields)) return [];
  return Object.keys(policy.outputFields).filter(key => switches.value.includes(key));
});
function save(config: WorkflowConnectorConfiguration): void {
  const keys = Object.keys(config.connectorPolicy.outputFields);
  if (props.disabled || bypass.value || keys.length !== 1 || !switches.value.includes(keys[0]!)) return;
  open.value = false;
  emit('apply', keys[0]!, config);
}
</script>

<template>
  <section class="gateway-connector" data-testid="gateway-connector">
    <h3>{{ t('workflowDesigner.connector.decision') }}</h3>
    <p v-if="bypass">{{ t('workflowDesigner.connector.bypass') }}</p>
    <p v-else-if="!switches.length">{{ t('workflowDesigner.connector.needSwitch') }}</p>
    <template v-else>
      <p>{{ t('workflowDesigner.connector.decisionHelp') }}</p>
      <ElButton v-for="key in existing" :key="key" :disabled="disabled" :data-testid="'reuse-result-' + key"
        @click="emit('apply', key)">{{ t('workflowDesigner.connector.useResult', { key }) }}</ElButton>
      <ElButton :disabled="disabled" data-testid="insert-decision" @click="open = true">
        {{ t('workflowDesigner.connector.insertDecision') }}
      </ElButton>
    </template>
    <ElDialog v-model="open" append-to-body destroy-on-close width="min(720px, 94vw)" :title="t('workflowDesigner.connector.decision')">
      <p>{{ t('workflowDesigner.connector.decisionHelp') }}</p>
      <WorkflowConnectorEditor v-if="open" decision-only :fields="fields" :disabled="disabled || bypass" @save="save" @cancel="open = false" />
    </ElDialog>
  </section>
</template>

<style scoped>
.gateway-connector { margin-block: .75rem; border-top: 1px solid var(--el-border-color); padding-top: .75rem; }
.gateway-connector h3 { margin: 0; }
.gateway-connector p { color: var(--el-text-color-regular); line-height: 1.6; }
.gateway-connector .el-button { margin: .25rem .5rem .25rem 0; }
</style>
