<script setup lang="ts">
import { ElButton } from 'element-plus';
import { useAdminI18n } from '../i18n/adminI18n';

defineProps<{ id: string; schedule?: boolean; busy: boolean }>();
defineEmits<{ clear: [] }>();
const { t } = useAdminI18n();
</script>

<template>
  <div class="job-target" data-testid="job-target" role="status">
    <span v-if="id">{{ t(schedule ? 'hostJobs.focusSchedule' : 'hostJobs.focusDefinition') }}</span>
    <span v-else>{{ t('hostJobs.invalidSource') }}</span>
    <code v-if="id" translate="no">{{ id }}</code>
    <ElButton link type="primary" :disabled="busy" data-testid="job-target-clear" @click="$emit('clear')">
      {{ t(schedule ? 'hostJobs.allSchedules' : 'hostJobs.allDefinitions') }}
    </ElButton>
  </div>
</template>

<style scoped>
.job-target {
  display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; padding: 10px 14px;
  background: var(--el-color-primary-light-9); border-radius: 6px; color: var(--el-text-color-primary);
}
.job-target code { overflow-wrap: anywhere; }
.job-target button { margin-inline-start: auto; }
</style>
