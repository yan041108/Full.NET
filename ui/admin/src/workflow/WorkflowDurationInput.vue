<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import { ElInputNumber, ElOption, ElSelect } from 'element-plus';
import { useAdminI18n } from '../i18n/adminI18n';

const props = defineProps<{ label: string; testId: string; disabled: boolean; maximum: number }>();
const minutes = defineModel<number>({ required: true });
const { t } = useAdminI18n();
const factors = { minute: 1, hour: 60, day: 1440 } as const;
const unit = ref<keyof typeof factors>('minute');
const amount = ref<number>();
const total = computed(() => Number.isSafeInteger(amount.value) && amount.value! > 0
  ? amount.value! * factors[unit.value] : 0);
const valid = computed(() => total.value > 0 && total.value <= props.maximum);

// 重开时选用能整除的最大单位。编辑时保留输入单位，越界时禁止提交，不截短用户输入。
watch(minutes, value => {
  if (value === total.value) return;
  unit.value = value % 1440 === 0 ? 'day' : value % 60 === 0 ? 'hour' : 'minute';
  amount.value = value / factors[unit.value];
}, { immediate: true });
watch(total, value => { minutes.value = value; });
</script>
<template>
  <div class="duration">
    <span>{{ label }}</span>
    <div class="controls">
      <ElInputNumber v-model="amount" :disabled="disabled" :aria-label="label" :data-testid="testId" />
      <ElSelect v-model="unit" :disabled="disabled" :aria-label="t('workflowDesigner.timeout.unit', { label })"
        :data-testid="testId + '-unit'">
        <ElOption v-for="(_, key) in factors" :key="key" :value="key" :label="t(`workflowDesigner.delay.${key}`)" />
      </ElSelect>
    </div>
    <span v-if="!valid" role="alert">{{ t('workflowDesigner.timeout.range', { max: maximum / factors[unit], unit: t(`workflowDesigner.delay.${unit}`) }) }}</span>
  </div>
</template>
<style scoped>
.duration { display: grid; gap: 8px; }
.controls { display: grid; grid-template-columns: minmax(0, 1fr) minmax(95px, 34%); gap: 8px; }
.controls .el-input-number { width: 100%; }
[role="alert"] { color: var(--el-color-danger); }
</style>
