<script setup lang="ts">
import { computed, ref } from 'vue';
import { ElButton, ElOption, ElSelect } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import { useAdminI18n } from '../i18n/adminI18n';
import { canShare, fieldModes, staleFieldKeys, type FieldAccess } from './workflow-field-defaults';

const props = defineProps<{ fields: readonly WorkflowFormField[]; disabled: boolean; cc?: boolean }>();
const local = defineModel<FieldAccess>({ required: true });
const defaults = defineModel<FieldAccess>('defaults', { required: true });
const { t } = useAdminI18n();
const global = ref(false);
const selected = computed(() => global.value ? defaults.value : local.value);
const modes = computed(() => props.cc ? fieldModes.slice(0, 2) : fieldModes);
const stale = computed(() => staleFieldKeys(props.fields, selected.value, !!props.cc));
const prefix = computed(() => props.cc ? 'workflow-cc-field-' : 'workflow-field-access-');

function effective(field: WorkflowFormField) {
  const key = field.fieldKey;
  if (props.cc && !canShare(field)) return 'hidden';
  if (!global.value && Object.hasOwn(local.value, key)) return local.value[key];
  if (Object.hasOwn(defaults.value, key)) return defaults.value[key];
  return props.cc ? 'hidden' : field.required ? 'required' : 'editable';
}

function replace(next: FieldAccess) {
  if (props.disabled) return;
  if (global.value) defaults.value = next;
  else local.value = next;
}
function clear(key: string) {
  const next = { ...selected.value };
  delete next[key];
  replace(next);
}
function set(field: WorkflowFormField, mode: string) {
  if (!modes.value.some(item => item === mode) || props.cc && !canShare(field)) return;
  replace({ ...selected.value, [field.fieldKey]: mode });
}
function batch(mode: string) {
  const next = { ...selected.value };
  for (const field of props.fields) {
    if (!props.cc || canShare(field)) next[field.fieldKey] = mode;
  }
  replace(next);
}
</script>

<template>
  <details class="field-access" :data-testid="cc ? 'workflow-cc-fields' : 'workflow-field-access'">
    <summary>{{ t('workflowDesigner.fields.title') }} ({{ fields.length }})</summary>
    <div class="scope">
      <ElButton :aria-pressed="!global" :type="!global ? 'primary' : 'default'" size="small"
        data-testid="field-scope-node" @click="global = false">{{ t('workflowDesigner.fields.node') }}</ElButton>
      <ElButton :aria-pressed="global" :type="global ? 'primary' : 'default'" size="small"
        data-testid="field-scope-global" @click="global = true">{{ t('workflowDesigner.fields.global') }}</ElButton>
    </div>
    <p>{{ t(global ? (cc ? 'workflowDesigner.fields.ccDefaults' : 'workflowDesigner.fields.humanDefaults') : 'workflowDesigner.fields.inheritance') }}</p>
    <p v-if="cc">{{ t('workflowDesigner.cc.fieldHelp') }}</p>
    <p v-if="!fields.length">{{ t('workflowDesigner.fields.empty') }}</p>
    <div class="batch">
      <ElButton v-if="fields.length" text type="primary" data-testid="field-batch-reset" :disabled="disabled"
        @click="batch(cc ? 'readOnly' : 'editable')">{{ t(cc ? 'workflowDesigner.fields.allReadOnly' : 'workflowDesigner.fields.allEditable') }}</ElButton>
      <ElButton v-if="fields.length" text data-testid="field-batch-hide" :disabled="disabled" @click="batch('hidden')">{{ t('workflowDesigner.fields.allHidden') }}</ElButton>
      <ElButton text data-testid="field-batch-inherit" :disabled="disabled || !Object.keys(selected).length"
        @click="replace({})">{{ t(global ? 'workflowDesigner.fields.restore' : 'workflowDesigner.fields.inheritAll') }}</ElButton>
    </div>
    <div v-for="field in fields" :key="field.fieldKey" class="field">
      <span>{{ field.fieldKey }}<small v-if="!global && !Object.hasOwn(local, field.fieldKey)">{{ t(Object.hasOwn(defaults, field.fieldKey) ? 'workflowDesigner.fields.global' : 'workflowDesigner.fields.formDefault') }}</small></span>
      <ElSelect :data-testid="prefix + field.fieldKey" :aria-label="field.fieldKey" :model-value="effective(field)"
        :disabled="disabled || cc && !canShare(field)" @update:model-value="set(field, $event)">
        <ElOption v-for="mode in modes" :key="mode" :value="mode" :label="t(`workflowDesigner.fields.${mode}`)" />
      </ElSelect>
      <ElButton v-if="Object.hasOwn(selected, field.fieldKey)" link type="primary" :disabled="disabled"
        :data-testid="'field-inherit-' + field.fieldKey" @click="clear(field.fieldKey)">{{ t(global ? 'workflowDesigner.fields.clear' : 'workflowDesigner.fields.inherit') }}</ElButton>
    </div>
    <p v-for="key in stale" :key="'missing-' + key" role="alert">
      {{ t(cc ? 'workflowDesigner.cc.staleField' : 'workflowDesigner.fields.stale', { key }) }}
      <ElButton :disabled="disabled" @click="clear(key)">{{ t('workflowDesigner.conditions.remove') }}</ElButton>
    </p>
  </details>
</template>

<style scoped>
.field-access { margin: 16px 0; }
summary { cursor: pointer; font-weight: 600; }
.scope, .batch { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 10px; }
.scope .el-button, .batch .el-button { margin: 0; }
p, small { display: block; color: var(--el-text-color-secondary); line-height: 1.5; }
.field { display: grid; grid-template-columns: minmax(0, 1fr) minmax(105px, 38%) auto; gap: 8px; align-items: center; margin: 8px 0; overflow-wrap: anywhere; }
</style>
