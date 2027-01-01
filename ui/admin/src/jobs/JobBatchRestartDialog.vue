<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { ElButton, ElDialog } from 'element-plus';
import { isFullNetProblemDetails, type HostJobExecution } from '@fullnet/client-contracts';
import { useAdminI18n } from '../i18n/adminI18n';
import { getHostJobExecution, restartHostJobExecution } from '../api/host-jobs';
import {
  jobRestartPlan, matchesRestartPlan, matchesRestartResult, restartSourceId,
  type BatchRestartResult, type JobRestartPlan
} from './jobRestart';

const props = defineProps<{
  rows: readonly HostJobExecution[];
  labels: readonly string[];
  signal: AbortSignal;
  definitionName: (id: string) => string;
  receipt?: readonly BatchRestartResult[];
}>();
const emit = defineEmits<{
  close: [];
  completed: [result: BatchRestartResult[]];
  detail: [result: HostJobExecution];
}>();
const { t } = useAdminI18n();
interface ReviewRow {
  original: HostJobExecution;
  label: string;
  reviewed?: { source: HostJobExecution; plan: JobRestartPlan; sourceId: string };
}
const review = ref<ReviewRow[]>([]);
const results = ref<BatchRestartResult[]>(props.receipt?.slice() ?? []);
const phase = ref<'reviewing' | 'confirm' | 'submitting' | 'done'>(props.receipt ? 'done' : 'reviewing');
const stopped = ref(false);
const unavailable = ref(false);
const ready = computed(() => review.value.filter(row => row.reviewed).length);

function isItemRejection(error: unknown): boolean {
  return isFullNetProblemDetails(error) &&
    ((error.status === 404 && error.code === 'jobs.execution_not_found') ||
      (error.status === 409 && error.code === 'jobs.execution_not_restartable'));
}

onMounted(async () => {
  if (props.receipt) return;
  for (const [index, original] of props.rows.entries()) {
    if (props.signal.aborted) return;
    const row: ReviewRow = { original, label: props.labels[index] ?? original.id };
    try {
      const source = await getHostJobExecution(original.id, props.signal);
      if (props.signal.aborted) return;
      const plan = jobRestartPlan(source);
      if (plan && matchesRestartPlan(original, source, plan)) {
        const sourceId = restartSourceId(source, plan);
        if (sourceId) row.reviewed = { source, plan, sourceId };
      }
    } catch (error) {
      if (props.signal.aborted) return;
      if (!isItemRejection(error)) {
        unavailable.value = true;
        break;
      }
    }
    review.value.push(row);
  }
  phase.value = 'confirm';
});

async function submit() {
  if (phase.value !== 'confirm' || unavailable.value || !ready.value || props.signal.aborted) return;
  phase.value = 'submitting';
  for (const row of review.value) {
    if (props.signal.aborted) return;
    const result: BatchRestartResult = { source: row.original, label: row.label, outcome: 'skipped' };
    const candidate = row.reviewed;
    if (candidate && !stopped.value) {
      let submitted = false;
      try {
        const fresh = await getHostJobExecution(candidate.source.id, props.signal);
        if (props.signal.aborted) return;
        if (!stopped.value && matchesRestartPlan(candidate.source, fresh, candidate.plan) &&
            restartSourceId(fresh, candidate.plan) === candidate.sourceId) {
          // 服务端按原执行 ID 保留重跑关联，并发提交会返回同一条新执行。
          submitted = true;
          const created = await restartHostJobExecution(candidate.sourceId, props.signal);
          if (props.signal.aborted) return;
          if (!matchesRestartResult(fresh, candidate.plan, created)) throw new Error('client.invalid_host_job_execution');
          result.outcome = 'submitted';
          result.created = created;
        }
      } catch (error) {
        if (props.signal.aborted) return;
        const itemRejected = isItemRejection(error);
        const rejected = isFullNetProblemDetails(error) && [400, 401, 403, 409, 422, 429].includes(error.status);
        result.outcome = submitted && !itemRejected && !rejected ? 'unknown' : 'failed';
        if (!itemRejected) stopped.value = true;
      }
    }
    results.value.push(result);
  }
  phase.value = 'done';
  emit('completed', results.value.slice());
}
</script>

<template>
  <ElDialog :model-value="true" append-to-body align-center width="min(620px, 94vw)"
    :title="t(phase === 'done' ? 'hostJobExecutions.batchRestartReceipt' : 'hostJobExecutions.batchRestartTitle', { count: rows.length })"
    :show-close="phase !== 'submitting'" :close-on-press-escape="phase !== 'submitting'"
    :close-on-click-modal="false" @close="emit('close')">
    <section class="restart-review" data-testid="job-batch-restart-review">
      <p v-if="phase === 'reviewing'" role="status">{{ t('hostJobExecutions.batchRestartChecking') }}</p>
      <template v-else-if="phase === 'confirm'">
        <p v-if="unavailable" role="alert">{{ t('hostJobExecutions.batchRestartUnavailable') }}</p>
        <template v-else>
          <p>{{ t('hostJobExecutions.restartHint') }}</p>
          <ul>
            <li v-for="row in review" :key="row.original.id">
              <strong>{{ row.label }}</strong>
              <code translate="no">{{ row.original.id }}</code>
              <ol v-if="row.reviewed" :start="row.reviewed.plan.start">
                <li v-for="(id, index) in row.reviewed.plan.ids" :key="index">{{ definitionName(id) }}</li>
              </ol>
              <span v-else>{{ t('hostJobExecutions.batchRestartIneligible') }}</span>
            </li>
          </ul>
        </template>
      </template>
      <p v-else-if="phase === 'submitting'" role="status">
        {{ t(stopped ? 'hostJobExecutions.batchStopping' : 'hostJobExecutions.batchProgress', { done: results.length, total: rows.length }) }}
      </p>
      <template v-else>
        <p v-if="results.some(item => item.outcome === 'unknown')" role="alert">{{ t('hostJobExecutions.restartUnknown') }}</p>
        <ul data-testid="job-batch-restart-results">
          <li v-for="item in results" :key="item.source.id">
            <strong>{{ item.label }}</strong>
            <code translate="no">{{ item.source.id }}</code>
            <span>{{ t(`hostJobExecutions.batchRestartOutcome.${item.outcome}`) }}</span>
            <code v-if="item.created" translate="no">{{ item.created.id }}</code>
            <ElButton v-if="item.created" link type="primary" data-testid="job-batch-track-restart" @click="emit('detail', item.created)">
              {{ t('hostJobExecutions.batchRestartTrack') }}
            </ElButton>
          </li>
        </ul>
      </template>
    </section>
    <template #footer>
      <ElButton v-if="phase === 'submitting'" :disabled="stopped" @click="stopped = true">{{ t('hostJobExecutions.batchStop') }}</ElButton>
      <ElButton v-else @click="emit('close')">{{ t(phase === 'done' ? 'hostJobExecutions.batchBack' : 'users.cancel') }}</ElButton>
      <ElButton v-if="phase === 'confirm' && !unavailable && ready" type="primary" data-testid="job-batch-restart-confirm" @click="submit">
        {{ t('hostJobExecutions.batchRestartConfirm', { count: ready }) }}
      </ElButton>
    </template>
  </ElDialog>
</template>

<style scoped>
.restart-review ul { max-height: min(52vh, 440px); overflow-y: auto; padding: 0; list-style: none; }
.restart-review li { overflow-wrap: anywhere; }
.restart-review ul > li { padding: 8px; border-bottom: 1px solid var(--el-border-color-lighter); }
.restart-review code { display: block; color: var(--el-text-color-secondary); }
</style>
