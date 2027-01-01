<script setup lang="ts">
import { computed, ref } from 'vue';
import { ElButton, ElDialog, ElTag } from 'element-plus';
import { isFullNetProblemDetails, type HostJobExecution } from '@fullnet/client-contracts';
import { useAdminI18n } from '../i18n/adminI18n';
import { cancelHostJobExecution, getHostJobExecution } from '../api/host-jobs';
import { matchesCancellation, needsCancellationCheck, type CancellationReceipt, type CancellationResult } from './jobCancellation';

const props = defineProps<{
  rows: readonly HostJobExecution[];
  signal: AbortSignal;
  labels: readonly string[];
  receipt?: CancellationReceipt;
}>();
const emit = defineEmits<{
  close: [];
  completed: [receipt: CancellationReceipt];
  checked: [receipt: CancellationReceipt];
  detail: [row: HostJobExecution];
}>();
const { t, locale } = useAdminI18n();
const phase = ref<'confirm' | 'saving' | 'done'>(props.receipt ? 'done' : 'confirm');
const stop = ref(false);
const results = ref<CancellationResult[]>(props.receipt?.results.slice() ?? []);
const completedAt = ref(props.receipt?.completedAt ?? 0);
const checking = ref(false);
const interrupted = ref(false);
const remaining = computed(() => results.value.filter(needsCancellationCheck).length);
const format = computed(() => new Intl.DateTimeFormat(locale.value, { dateStyle: 'short', timeStyle: 'medium' }));
const running = computed(() => props.rows.filter(row => row.status === 'running').length);
const counts = computed(() => {
  const totals = { cancelled: 0, cancelling: 0, failed: 0, unknown: 0, skipped: 0 };
  for (const item of results.value) totals[item.outcome]++;
  return totals;
});

async function submit() {
  if (phase.value !== 'confirm' || props.signal.aborted) return;
  phase.value = 'saving';
  // 同一页串行处理，当前请求发出后不承诺撤回。只继续处理明确的单项冲突或记录消失。
  for (const row of props.rows) {
    if (props.signal.aborted) return;
    if (stop.value) break;
    try {
      const response = await cancelHostJobExecution(row.id, props.signal);
      if (props.signal.aborted) return;
      if (!matchesCancellation(row, response) ||
        (response.status !== 'cancelled' && response.status !== 'cancelling')) {
        results.value.push({ outcome: 'unknown' });
        break;
      }
      results.value.push({ outcome: response.status });
    } catch (error) {
      if (props.signal.aborted) return;
      // 网关故障和断线可能发生在写入完成后。仅显示稳定错误码，不渲染响应正文。
      const problem = isFullNetProblemDetails(error) ? error : undefined;
      const itemError = (problem?.status === 409 && problem.code === 'jobs.execution_not_cancellable')
        || (problem?.status === 404 && problem.code === 'jobs.execution_not_found');
      const rejected = itemError || (problem && [400, 401, 403, 422, 429].includes(problem.status));
      const code = problem && /^[a-z][a-z0-9_.]{0,99}$/i.test(problem.code) ? problem.code : undefined;
      results.value.push({ outcome: rejected ? 'failed' : 'unknown', code });
      if (!itemError) break;
    }
  }
  while (results.value.length < props.rows.length) results.value.push({ outcome: 'skipped' });
  completedAt.value = Date.now();
  phase.value = 'done';
  emit('completed', snapshot());
}

function snapshot(): CancellationReceipt {
  return { completedAt: completedAt.value, results: results.value.slice() };
}

// 只读复核未决项。逐条保留结果，关闭窗口会中断后续查询，重新打开无需再提交取消。
async function checkResults() {
  if (phase.value !== 'done' || checking.value || props.signal.aborted) return;
  checking.value = true;
  interrupted.value = false;
  try {
    for (const [index, row] of props.rows.entries()) {
      const item = results.value[index];
      if (!needsCancellationCheck(item)) continue;
      if (props.signal.aborted) return;
      let status: NonNullable<CancellationResult['check']>['status'];
      try {
        const run = await getHostJobExecution(row.id, props.signal);
        status = matchesCancellation(row, run) ? run.status : 'unavailable';
      } catch (error) {
        status = isFullNetProblemDetails(error) && error.status === 404 && error.code === 'jobs.execution_not_found'
          ? 'missing' : 'unavailable';
      }
      if (props.signal.aborted) return;
      results.value[index] = { ...item, check: { status, at: Date.now() } };
      emit('checked', snapshot());
      if (status === 'unavailable') {
        interrupted.value = true;
        break;
      }
    }
  } finally {
    checking.value = false;
  }
}

function checkLabel(check: NonNullable<CancellationResult['check']>) {
  const status = check.status === 'missing' ? t('hostJobExecutions.batchMissing')
    : check.status === 'unavailable' ? t('hostJobExecutions.batchUnavailable')
    : t(`hostJobExecutions.status.${check.status}`);
  return t('hostJobExecutions.batchChecked', { status, time: format.value.format(check.at) });
}
</script>

<template>
  <ElDialog :model-value="true" append-to-body align-center width="min(580px, 94vw)"
    :title="phase === 'done' ? t('hostJobExecutions.batchReceipt', { time: format.format(completedAt) })
      : t('hostJobExecutions.batchTitle', { count: rows.length })"
    :show-close="phase !== 'saving'" :close-on-press-escape="phase !== 'saving'"
    :close-on-click-modal="false" @close="emit('close')">
    <section class="cancel-review" data-testid="job-batch-review">
      <p v-if="phase === 'confirm'">{{ t('hostJobExecutions.batchWarning', { pending: rows.length - running, running }) }}</p>
      <p v-else-if="phase === 'saving'" role="status">
        {{ t(stop ? 'hostJobExecutions.batchStopping' : 'hostJobExecutions.batchProgress', { done: results.length, total: rows.length }) }}
      </p>
      <template v-else>
        <strong role="status" data-testid="job-batch-result">{{ t('hostJobExecutions.batchSummary', counts) }}</strong>
        <div class="check-tools">
          <ElButton v-if="remaining || checking" type="primary" plain :loading="checking"
            data-testid="job-batch-check" @click="checkResults">
            {{ t('hostJobExecutions.batchCheck', { count: remaining }) }}
          </ElButton>
          <small>{{ t('hostJobExecutions.batchReadOnly') }}</small>
        </div>
        <p v-if="interrupted" role="alert">{{ t('hostJobExecutions.batchInterrupted') }}</p>
      </template>
      <ol>
        <li v-for="(row, index) in rows" :key="row.id" data-testid="job-batch-item">
          <span>{{ labels[index] }}</span>
          <div>{{ t('hostJobs.executionId') }} <code data-testid="job-batch-id" translate="no">{{ row.id }}</code></div>
          <div v-if="results[index]">
            <span>{{ t('hostJobExecutions.batchResponse') }}</span>
            <ElTag :type="results[index].outcome === 'cancelled' ? 'success' : results[index].outcome === 'failed' ? 'danger' : 'warning'">
              {{ t(`hostJobExecutions.batchOutcome.${results[index].outcome}`) }}
            </ElTag>
            <code v-if="results[index].code" translate="no">{{ results[index].code }}</code>
            <ElButton v-if="phase === 'done'" type="primary" link data-testid="job-batch-detail"
              @click="emit('detail', row)">{{ t('hostJobExecutions.detailTitle') }}</ElButton>
          </div>
          <small v-if="results[index]?.check" class="check-state" data-testid="job-batch-checked">
            {{ checkLabel(results[index].check!) }}
          </small>
        </li>
      </ol>
    </section>
    <template #footer>
      <ElButton v-if="phase === 'saving'" :disabled="stop" data-testid="job-batch-stop" @click="stop = true">
        {{ t('hostJobExecutions.batchStop') }}
      </ElButton>
      <ElButton v-else data-testid="job-batch-dismiss" @click="emit('close')">
        {{ t(phase === 'confirm' ? 'hostJobExecutions.batchBack' : 'hostJobs.dismiss') }}
      </ElButton>
      <ElButton v-if="phase === 'confirm'" type="danger" data-testid="job-batch-confirm" @click="submit">
        {{ t('hostJobExecutions.batchConfirm') }}
      </ElButton>
    </template>
  </ElDialog>
</template>

<style scoped>
.cancel-review { display: grid; gap: 12px; grid-template-columns: minmax(0, 1fr); line-height: 1.6; }
.cancel-review p { margin: 0; }
.cancel-review ol { max-height: 42vh; overflow: auto; margin: 0; padding-left: 24px; }
.cancel-review li { padding: 8px 0; border-top: 1px solid var(--el-border-color-lighter); overflow-wrap: anywhere; }
.cancel-review code { display: block; color: var(--el-text-color-secondary); }
.check-tools { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; }
.check-tools small { color: var(--el-text-color-secondary); }
.check-state { display: block; margin-top: 6px; font-variant-numeric: tabular-nums; }
.cancel-review li div { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-top: 4px; }
</style>
