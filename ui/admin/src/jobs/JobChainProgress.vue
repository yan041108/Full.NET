<script setup lang="ts">
import type { HostJobChainStep } from '@fullnet/client-contracts';
import { useAdminI18n } from '../i18n/adminI18n';

defineProps<{
  steps: HostJobChainStep[];
  selected: number;
  busy: boolean;
  nameFor: (id: string) => string;
}>();
const emit = defineEmits<{ select: [position: number] }>();
const { t } = useAdminI18n();
</script>

<template>
  <ol class="chain-steps" :aria-label="t('hostJobs.chainProgress')" data-testid="job-chain-progress">
    <li v-for="(step, index) in steps" :key="step.jobDefinitionId" :data-status="step.status">
      <button type="button" :aria-current="selected === index + 1 ? 'step' : undefined"
        :disabled="busy || !step.executionId || selected === index + 1"
        :data-testid="'job-chain-step-' + (index + 1)" @click="emit('select', index + 1)">
        <span class="step-index">{{ index + 1 }}</span>
        <span class="step-name" :title="nameFor(step.jobDefinitionId)" translate="no">{{ nameFor(step.jobDefinitionId) }}</span>
        <span class="step-attempts">{{ step.attemptCount == null ? '' : t('hostJobs.chainAttempts', { count: step.attemptCount }) }}</span>
        <span class="step-status">{{ t(`hostJobExecutions.status.${step.status}`) }}</span>
      </button>
    </li>
  </ol>
</template>

<style scoped>
.chain-steps {
  flex: 1 1 100%;
  min-width: 0;
  list-style: none;
  padding: 4px;
  margin: 4px 0 0;
  border: 1px solid var(--el-border-color-lighter);
  border-radius: 8px;
}
li { --step-color: var(--el-text-color-secondary); }
li[data-status="succeeded"] { --step-color: var(--el-color-success); }
li[data-status="failed"] { --step-color: var(--el-color-danger); }
li[data-status="running"], li[data-status="pending"] { --step-color: var(--el-color-primary); }
li[data-status="cancelling"], li[data-status="cancelled"] { --step-color: var(--el-color-warning); }
button {
  display: grid;
  width: 100%;
  grid-template-columns: 24px minmax(0, 1fr) auto auto;
  gap: 8px;
  align-items: center;
  padding: 8px;
  font: inherit;
  font-size: 13px;
  text-align: start;
  color: var(--el-text-color-regular);
  background: transparent;
  border: 1px solid transparent;
  border-radius: 6px;
}
button:enabled { cursor: pointer; }
button:enabled:hover { background: var(--el-fill-color-light); }
button[aria-current="step"] { border-color: var(--el-color-primary-light-5); background: var(--el-color-primary-light-9); }
.step-index { border: 1px solid currentColor; border-radius: 50%; text-align: center; line-height: 22px; color: var(--step-color); }
.step-name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.step-status { color: var(--step-color); }
.step-attempts { font-size: 12px; color: var(--el-text-color-secondary); }
@media (max-width: 500px) {
  button { grid-template-columns: 24px minmax(0, 1fr) auto; }
  .step-attempts { display: none; }
}
</style>
