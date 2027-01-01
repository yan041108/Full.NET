<script setup lang="ts">
import { computed, ref } from 'vue';
import { ElButton, ElCheckbox, ElInput, ElOption, ElSelect } from 'element-plus';
import { useAdminI18n } from '../i18n/adminI18n';
import { readTitleRule, type WorkflowConditionConfig, type WorkflowTitleRule } from './workflow-conditions';

const props = defineProps<{ rule: WorkflowTitleRule; operator: string }>();
const emit = defineEmits<{ update: [condition: WorkflowConditionConfig] }>();
const { t } = useAdminI18n();
const name = ref('');
const choices = ['equals', 'greaterThan', 'greaterThanOrEqual', 'lessThan', 'lessThanOrEqual', 'between'] as const;
const canAdd = computed(() => !!name.value.trim() && name.value.length <= 32 && !/\p{Cc}/u.test(name.value) &&
  props.rule.titles.length < 32 && !props.rule.titles.includes(name.value.trim()));
const valid = computed(() => {
  try { readTitleRule(props.operator, props.rule); return true; } catch { return false; }
});

function update(patch: Partial<WorkflowTitleRule>, operator = props.operator): void {
  const next = { ...props.rule, ...patch };
  const titles = next.titles;
  const boundary = titles.includes(next.boundary) ? next.boundary : '';
  const upper = next.upper && titles.includes(next.upper) ? next.upper : '';
  emit('update', { operator, initiatorTitle: { titles, boundary, ...(operator === 'between'
    ? { upper, includeLower: next.includeLower ?? true, includeUpper: next.includeUpper ?? true } : {}) } });
}
function add(): void {
  if (!canAdd.value) return;
  const title = name.value.trim();
  update({ titles: [...props.rule.titles, title], boundary: props.rule.boundary || title });
  name.value = '';
}
function move(index: number, offset: number): void {
  const titles = [...props.rule.titles];
  const [item] = titles.splice(index, 1);
  if (item && offset) titles.splice(index + offset, 0, item);
  update({ titles });
}
</script>

<template>
  <div class="title-editor" data-testid="workflow-title-condition">
    <p>{{ t('workflowDesigner.conditions.titleHelp') }}</p>
    <el-select :model-value="operator" :aria-label="t('workflowDesigner.conditions.operator')" @update:model-value="update({}, $event)">
      <el-option v-for="op in choices" :key="op" :value="op" :label="op === 'between' ? t('workflowDesigner.conditions.range') : t(`workflowDesigner.conditions.${op}`)" />
    </el-select>
    <div class="add-title">
      <el-input v-model="name" :maxlength="32" :aria-label="t('workflowDesigner.conditions.titleAdd')" @keydown.enter.prevent="add" />
      <el-button :disabled="!canAdd" @click="add">{{ t('workflowDesigner.conditions.titleAdd') }}</el-button>
    </div>
    <ol v-if="rule.titles.length">
      <li v-for="(title, index) in rule.titles" :key="title">
        <span>{{ index + 1 }}. {{ title }}</span>
        <el-button text :disabled="index === 0" @click="move(index, -1)">{{ t('workflowDesigner.conditions.levelDown') }}</el-button>
        <el-button text :disabled="index + 1 === rule.titles.length" @click="move(index, 1)">{{ t('workflowDesigner.conditions.levelUp') }}</el-button>
        <el-button text type="danger" @click="move(index, 0)">{{ t('workflowDesigner.conditions.remove') }}</el-button>
      </li>
    </ol>
    <template v-for="key in (operator === 'between' ? ['boundary', 'upper'] : ['boundary'])" :key="key">
      <label>
        <span>{{ t(operator !== 'between' ? 'workflowDesigner.conditions.titleBoundary' : key === 'boundary' ? 'workflowDesigner.conditions.lower' : 'workflowDesigner.conditions.upper') }}</span>
        <el-select :model-value="key === 'boundary' ? rule.boundary : rule.upper" @update:model-value="update({ [key]: $event })">
          <el-option v-for="id in rule.titles" :key="id" :value="id" :label="id" />
        </el-select>
      </label>
      <el-checkbox v-if="operator === 'between'" :model-value="key === 'boundary' ? rule.includeLower : rule.includeUpper"
        @update:model-value="update({ [key === 'boundary' ? 'includeLower' : 'includeUpper']: $event })">
        {{ t('workflowDesigner.conditions.titleInclusive') }}
      </el-checkbox>
    </template>
    <p v-if="!valid" role="alert">{{ t('workflowDesigner.conditions.titleInvalid') }}</p>
  </div>
</template>

<style scoped>
.title-editor { display: grid; gap: 8px; min-width: 0; }
.title-editor p, .title-editor ol { margin: 0; padding: 0; line-height: 1.6; }
.add-title, .title-editor li, .title-editor label { display: flex; gap: 6px; align-items: center; }
.title-editor label span { white-space: nowrap; }
.title-editor li span { flex: 1; overflow-wrap: anywhere; }
.title-editor li .el-button { margin: 0; padding: 3px; }
.title-editor [role=alert] { color: var(--el-color-danger); }
</style>
