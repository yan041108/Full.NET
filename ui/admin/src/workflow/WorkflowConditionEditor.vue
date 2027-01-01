<script setup lang="ts">
import { isTenantSessionContext } from '../auth/tenant-session-context';
import { computed, ref } from 'vue';
import { useAdminI18n } from '../i18n/adminI18n';
import { ElButton, ElInput, ElOption, ElSelect } from 'element-plus';
import type { WorkflowFormField } from '@fullnet/client-contracts';
import WorkflowTitleCondition from './WorkflowTitleCondition.vue';
import WorkflowPositionLevelCondition from './WorkflowPositionLevelCondition.vue';
import { useSessionStore } from '../auth/session';
import WorkflowCcRecipientPolicyEditor from './WorkflowCcRecipientPolicyEditor.vue';
import { readInitiatorScope } from './workflow-vue3-adapter';
import { groupWorkflowConditions, workflowRange, type WorkflowConditionConfig } from './workflow-conditions';

const { t } = useAdminI18n();
const props = withDefaults(defineProps<{ modelValue: WorkflowConditionConfig; fields: readonly WorkflowFormField[]; allowInitiator?: boolean; depth?: number }>(), { depth: 0 });
const emit = defineEmits<{ 'update:modelValue': [value: WorkflowConditionConfig] }>();
const session = props.allowInitiator ? useSessionStore() : undefined;
const canEditTitle = computed(() => session && !session.switching && isTenantSessionContext(session.currentUser));
const canPickLevels = computed(() => session && isTenantSessionContext(session.currentUser) && session.can('organization.position_levels.read'));
const group = computed(() => props.modelValue.operator === 'and' || props.modelValue.operator === 'or');
const field = computed(() => props.fields.find(item => item.fieldKey === props.modelValue.fieldKey));
const orderedFields = computed(() => props.fields.filter(item => ['integer', 'money', 'decimal', 'date', 'time', 'datetime'].includes(item.fieldTypeKey)));
const expanded = ref(false);
const expression = ref('');
const invalidExpression = ref(false);
function applyExpression(): void {
  try {
    const grouped = groupWorkflowConditions(expression.value, props.modelValue.conditions ?? [], props.depth, props.allowInitiator ? readInitiatorScope : undefined);
    expanded.value = false;
    emit('update:modelValue', grouped);
    resetExpression();
  } catch { invalidExpression.value = true; }
}
function resetExpression(): void {
  expression.value = '';
  invalidExpression.value = false;
}
const range = computed(() => expanded.value ? undefined : workflowRange(props.modelValue));
function createRange(fieldKey: string): void {
  expanded.value = false;
  const bound = (operator: string) => ({ fieldKey, operator });
  const previous = props.modelValue;
  const retain = previous.fieldKey === fieldKey;
  emit('update:modelValue', { operator: 'and', conditions: [
    retain && ['greaterThan', 'greaterThanOrEqual'].includes(previous.operator) ? previous : bound('greaterThanOrEqual'),
    retain && ['lessThan', 'lessThanOrEqual'].includes(previous.operator) ? previous : bound('lessThanOrEqual')
  ] });
}
function integerValue(value: string): number | string | undefined {
  if (!value) return undefined;
  // 保留输入中的负号，防止空串变成 0，或大整数被静默舍入。
  return /^-?(?:0|[1-9]\d*)$/u.test(value) && Number.isSafeInteger(Number(value)) ? Number(value) : value;
}
function updateBound(index: number, value: string): void {
  const bound = props.modelValue.conditions![index]!;
  const type = props.fields.find(item => item.fieldKey === bound.fieldKey)?.fieldTypeKey;
  setChild(index, { ...bound, value: type === 'integer' ? integerValue(value) : value || undefined });
}
const multiple = computed(() => ['in', 'notIn', 'containsAny', 'containsAll'].includes(props.modelValue.operator));
const empty = computed(() => ['isEmpty', 'isNotEmpty'].includes(props.modelValue.operator));
const options = computed(() => {
  const values = field.value?.constraints?.options;
  return Array.isArray(values) ? values.filter((item): item is string => typeof item === 'string') : [];
});
const operators = computed(() => field.value?.fieldTypeKey === 'checkbox'
  ? [['containsAny', t('workflowDesigner.conditions.containsAny')], ['containsAll', t('workflowDesigner.conditions.containsAll')], ['isEmpty', t('workflowDesigner.conditions.isEmpty')], ['isNotEmpty', t('workflowDesigner.conditions.isNotEmpty')]]
  : [['equals', t('workflowDesigner.conditions.equals')], ['notEquals', t('workflowDesigner.conditions.notEquals')], ['in', t('workflowDesigner.conditions.in')], ['notIn', t('workflowDesigner.conditions.notIn')],
      ...(['integer', 'money', 'decimal', 'date', 'time', 'datetime'].includes(field.value?.fieldTypeKey ?? '')
        ? [['greaterThan', t('workflowDesigner.conditions.greaterThan')], ['greaterThanOrEqual', t('workflowDesigner.conditions.greaterThanOrEqual')], ['lessThan', t('workflowDesigner.conditions.lessThan')], ['lessThanOrEqual', t('workflowDesigner.conditions.lessThanOrEqual')]] : []),
      ['isEmpty', t('workflowDesigner.conditions.isEmpty')], ['isNotEmpty', t('workflowDesigner.conditions.isNotEmpty')]]);
const newLeaf = (): WorkflowConditionConfig => ({ fieldKey: props.fields[0]?.fieldKey ?? '', operator: 'isNotEmpty' });
function setMode(mode: string): void {
  resetExpression();
  if (mode === 'professionalTitle' && canEditTitle.value) {
    expanded.value = false;
    emit('update:modelValue', { operator: 'equals', initiatorTitle: { titles: [], boundary: '' } });
    return;
  }
  if (mode === 'positionLevel' && canPickLevels.value) {
    expanded.value = false;
    emit('update:modelValue', { operator: 'equals', initiatorLevel: { levelIds: [], boundaryId: '' } });
    return;
  }
  if (mode === 'initiator' && props.allowInitiator) {
    expanded.value = false;
    emit('update:modelValue', { operator: 'in', initiatorScope: { sources: [{ resolverKindKey: 'specified_users', userIds: [] }] } });
    return;
  }
  if (mode === 'range') {
    if (workflowRange(props.modelValue)) { expanded.value = false; return; }
    const selected = orderedFields.value.find(item => item.fieldKey === props.modelValue.fieldKey) ?? orderedFields.value[0];
    if (selected) createRange(selected.fieldKey);
    return;
  }
  expanded.value = mode === 'and';
  emit('update:modelValue', mode === 'leaf' ? newLeaf() : { operator: mode, conditions: props.modelValue.conditions ?? [props.modelValue, newLeaf()] });
}
function setField(key: string): void {
  emit('update:modelValue', { fieldKey: key, operator: 'isNotEmpty' });
}
function setOperator(operator: string): void {
  emit('update:modelValue', { fieldKey: props.modelValue.fieldKey, operator,
    ...(['isEmpty', 'isNotEmpty'].includes(operator) ? {} : { value: ['in', 'notIn', 'containsAny', 'containsAll'].includes(operator) ? [] : field.value?.fieldTypeKey === 'switch' ? false : '' }) });
}
function setValue(value: unknown): void {
  const convert = (item: unknown): unknown => field.value?.fieldTypeKey === 'integer' ? integerValue(String(item))
    : field.value?.fieldTypeKey === 'switch' ? item === true || item === 'true' : String(item);
  emit('update:modelValue', { ...props.modelValue, value: Array.isArray(value) ? value.map(convert) : convert(value) });
}
function setChild(index: number, value?: WorkflowConditionConfig): void {
  const children = [...(props.modelValue.conditions ?? [])];
  if (value === undefined) { resetExpression(); children.splice(index, 1); } else children[index] = value;
  emit('update:modelValue', { operator: props.modelValue.operator, conditions: children });
}
function addChild(): void {
  resetExpression();
  emit('update:modelValue', { operator: props.modelValue.operator, conditions: [...(props.modelValue.conditions ?? []), newLeaf()] });
}
</script>

<template>
  <fieldset class="condition-editor" :aria-label="t('workflowDesigner.conditions.layer', { level: depth + 1 })">
    <legend>{{ t(group ? 'workflowDesigner.conditions.group' : 'workflowDesigner.conditions.leaf') }}</legend>
    <el-select :model-value="modelValue.initiatorTitle ? 'professionalTitle' : modelValue.initiatorLevel ? 'positionLevel' : modelValue.initiatorScope ? 'initiator' : range ? 'range' : group ? modelValue.operator : 'leaf'" :aria-label="t('workflowDesigner.conditions.relation')" @update:model-value="setMode">
      <el-option :label="t('workflowDesigner.conditions.comparison')" value="leaf" />
      <el-option v-if="allowInitiator" :label="t('workflowDesigner.conditions.initiator')" value="initiator" />
      <el-option v-if="canEditTitle || modelValue.initiatorTitle" :label="t('workflowDesigner.conditions.title')" value="professionalTitle" :disabled="!canEditTitle" />
      <el-option v-if="canPickLevels || modelValue.initiatorLevel" :label="t('workflowDesigner.conditions.level')" value="positionLevel" :disabled="!canPickLevels" />
      <el-option :label="t('workflowDesigner.conditions.range')" value="range" :disabled="depth >= 7 || !orderedFields.length || group && !workflowRange(modelValue)" />
      <el-option :label="t('workflowDesigner.conditions.and')" value="and" :disabled="depth >= 7" />
      <el-option :label="t('workflowDesigner.conditions.or')" value="or" :disabled="depth >= 7" />
    </el-select>
    <template v-if="allowInitiator && modelValue.initiatorTitle">
      <WorkflowTitleCondition v-if="canEditTitle" :rule="modelValue.initiatorTitle" :operator="modelValue.operator"
        @update="emit('update:modelValue', $event)" />
    </template>
    <template v-else-if="allowInitiator && modelValue.initiatorLevel">
      <WorkflowPositionLevelCondition v-if="canPickLevels" :rule="modelValue.initiatorLevel" :operator="modelValue.operator"
        @update="emit('update:modelValue', $event)" />
      <p v-else>{{ t('workflowDesigner.conditions.levelDenied') }}</p>
    </template>
    <template v-else-if="allowInitiator && modelValue.initiatorScope">
      <el-select :model-value="modelValue.operator" :aria-label="t('workflowDesigner.conditions.operator')"
        @update:model-value="emit('update:modelValue', { ...modelValue, operator: $event })">
        <el-option value="in" :label="t('workflowDesigner.conditions.member')" />
        <el-option value="notIn" :label="t('workflowDesigner.conditions.nonMember')" />
      </el-select>
      <WorkflowCcRecipientPolicyEditor start-access condition-scope :fields="fields" :previous-nodes="[]" :disabled="false"
        :model-value="modelValue.initiatorScope" @save="emit('update:modelValue', { ...modelValue, initiatorScope: $event })" />
    </template>
    <template v-else-if="range">
      <el-select :model-value="range.fieldKey" :aria-label="t('workflowDesigner.conditions.field')" @update:model-value="createRange">
        <el-option v-for="item in orderedFields" :key="item.fieldKey" :value="item.fieldKey" :label="item.fieldKey" />
      </el-select>
      <div v-for="(bound, index) in [range.lower, range.upper]" :key="index" class="condition-bound">
        <el-select :model-value="bound.operator" :aria-label="t('workflowDesigner.conditions.operator')" @update:model-value="setChild(index, { ...bound, operator: $event })">
          <el-option :value="index ? 'lessThan' : 'greaterThan'" :label="t(index ? 'workflowDesigner.conditions.lessThan' : 'workflowDesigner.conditions.greaterThan')" />
          <el-option :value="index ? 'lessThanOrEqual' : 'greaterThanOrEqual'" :label="t(index ? 'workflowDesigner.conditions.lessThanOrEqual' : 'workflowDesigner.conditions.greaterThanOrEqual')" />
        </el-select>
        <el-input :model-value="String(bound.value ?? '')" :data-testid="index ? 'range-upper' : 'range-lower'"
          :aria-label="t(index ? 'workflowDesigner.conditions.upper' : 'workflowDesigner.conditions.lower')" @update:model-value="updateBound(index, $event)" />
      </div>
    </template>
    <template v-else-if="group">
      <div v-for="(child, index) in modelValue.conditions" :key="index" class="condition-child">
        <strong>{{ t('workflowDesigner.conditions.number', { index: index + 1 }) }}</strong>
        <WorkflowConditionEditor :allow-initiator="allowInitiator" :model-value="child" :fields="fields" :depth="depth + 1" @update:model-value="setChild(index, $event)" />
        <el-button :disabled="(modelValue.conditions?.length ?? 0) <= 2" :aria-label="t('workflowDesigner.conditions.deleteItem', { index: index + 1 })" @click="setChild(index)">{{ t('workflowDesigner.conditions.remove') }}</el-button>
      </div>
      <el-button :disabled="(modelValue.conditions?.length ?? 0) >= 16" @click="addChild">{{ t('workflowDesigner.conditions.add') }}</el-button>
      <details>
        <summary>{{ t('workflowDesigner.conditions.expression') }}</summary>
        <p>{{ t('workflowDesigner.conditions.expressionHelp') }}</p>
        <el-input v-model="expression" data-testid="workflow-condition-expression" :maxlength="256" placeholder="1 and (2 or 3)"
          :aria-label="t('workflowDesigner.conditions.expression')" @update:model-value="invalidExpression = false" />
        <p v-if="invalidExpression" role="alert">{{ t('workflowDesigner.conditions.expressionError') }}</p>
        <el-button data-testid="workflow-condition-apply" :disabled="!expression.trim()" @click="applyExpression">{{ t('workflowDesigner.conditions.apply') }}</el-button>
      </details>
    </template>
    <template v-else>
      <el-select :model-value="modelValue.fieldKey" :aria-label="t('workflowDesigner.conditions.field')" :placeholder="t('workflowDesigner.conditions.selectField')" @update:model-value="setField">
        <el-option v-for="item in fields" :key="item.fieldKey" :value="item.fieldKey" :label="item.fieldKey" />
      </el-select>
      <el-select :model-value="modelValue.operator" :aria-label="t('workflowDesigner.conditions.operator')" @update:model-value="setOperator">
        <el-option v-for="item in operators" :key="item[0]" :value="item[0]!" :label="item[1]" />
      </el-select>
      <el-select v-if="!empty && multiple" :model-value="Array.isArray(modelValue.value) ? modelValue.value.map(String) : []" :aria-label="t('workflowDesigner.conditions.values')" multiple filterable allow-create default-first-option :multiple-limit="32" @update:model-value="setValue">
        <el-option v-for="option in options" :key="option" :value="option" :label="option" />
      </el-select>
      <el-select v-else-if="!empty && field?.fieldTypeKey === 'switch'" :model-value="modelValue.value === true" :aria-label="t('workflowDesigner.conditions.value')" @update:model-value="setValue">
        <el-option :label="t('workflowDesigner.conditions.yes')" :value="true" /><el-option :label="t('workflowDesigner.conditions.no')" :value="false" />
      </el-select>
      <el-input v-else-if="!empty" :model-value="String(modelValue.value ?? '')" :aria-label="t('workflowDesigner.conditions.value')" @update:model-value="setValue" />
    </template>
  </fieldset>
</template>

<style scoped>
.condition-editor { min-width: 0; display: grid; gap: 12px; margin: 0; padding: 12px; border: 1px solid var(--el-border-color); border-left: 3px solid var(--el-color-primary); border-radius: 6px; }
.condition-editor legend { padding: 0 6px; color: var(--el-text-color-secondary); font-size: 12px; }
.condition-bound { display: grid; grid-template-columns: minmax(112px, 2fr) 3fr; gap: 8px; }
.condition-child { display: grid; gap: 8px; padding-left: 8px; }
.condition-child > .el-button { justify-self: end; }
@media (max-width: 600px) { .condition-child { padding-left: 0; } .condition-editor { padding: 8px; } }
</style>
