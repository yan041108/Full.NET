<script setup lang="ts">
import { computed } from 'vue';
import { ElInput, ElButton } from 'element-plus';
import { useAdminI18n } from '../i18n/adminI18n';
import type { ScheduleTimeField } from './scheduleTime';

const props = defineProps<{
  field: ScheduleTimeField;
  testId: string;
  disabled: boolean;
  alternateZone: string;
  alternateClock?: (ms: number) => string;
}>();
const { t } = useAdminI18n();
const alternate = computed(() => props.field.utc && props.alternateClock
  ? props.alternateClock(Date.parse(props.field.utc)).replace('T', ' ') + ' · ' + props.alternateZone : '');
</script>

<template>
  <ElInput :model-value="field.input" type="datetime-local" step="1" :disabled="disabled"
    :aria-invalid="field.invalid" :data-testid="testId" @update:model-value="field.change" />
  <small v-if="field.invalid && !field.options.length" class="time-warning" role="alert">
    {{ t('hostJobSchedules.missingTime') }}
  </small>
  <div v-if="field.options.length > 1" class="repeated-time" :data-testid="testId + '-options'">
    <small :class="{ 'time-warning': field.invalid }" role="status">{{ t('hostJobSchedules.repeatedTime') }}</small>
    <ElButton v-for="instant in field.options" :key="instant" plain size="small" :disabled="disabled"
      :aria-pressed="field.choice === instant" :type="field.choice === instant ? 'primary' : 'default'"
      @click="field.choice = instant">{{ instant.slice(0, 19).replace('T', ' ') }} UTC</ElButton>
  </div>
  <small v-else-if="alternate" class="art-muted" :data-testid="testId + '-alternate'" translate="no">{{ alternate }}</small>
</template>

<style scoped>
.time-warning { color: var(--el-color-danger); }
.repeated-time { display: flex; flex-wrap: wrap; gap: 6px; }
.repeated-time small { flex-basis: 100%; }
.repeated-time .el-button { margin: 0; }
small { overflow-wrap: anywhere; font-variant-numeric: tabular-nums; }
</style>
