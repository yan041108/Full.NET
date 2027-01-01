<script setup lang="ts">
import { computed, nextTick, ref } from 'vue';
import { ElButton, ElCard, ElDrawer, ElTable, ElTableColumn, ElTag } from 'element-plus';
import type { FullNetProblemDetails, HostJobControl, HostJobHealth } from '@fullnet/client-contracts';
import { isFullNetProblemDetails } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import { changeHostJobControl, getHostJobHealth } from '../api/host-job-health';
import { listHostJobExecutions } from '../api/host-jobs';
import HostJobExecutionsView from './HostJobExecutionsView.vue';

import JobRefreshControl from '../jobs/JobRefreshControl.vue';
import { useHostOperationScope } from '../composables/useHostOperationScope';
import { useArtCrudTableLayout } from '../framework/art-design/composables/useArtCrudTableLayout';

defineProps<{ embedded?: boolean }>();
defineOptions({ name: 'HostJobHealthView' });

const session = useSessionStore();
const { t, locale } = useAdminI18n();
const health = ref<HostJobHealth | null>(null);
const loading = ref(false);
const changing = ref(false);
const pending = ref<HostJobControl>();
const canControl = computed(() => session.can('jobs.health.control'));
const modes = ['running', 'paused', 'stopped'] as const;
const updatedAt = ref<string>();
type FailureWindow = { fromUtc: string; toUtc: string };
const canReadExecutions = computed(() => session.can('jobs.executions.read'));
const failures = ref<{ range: FailureWindow; total: number }>();
type Inspection = { kind: 'failed'; range: FailureWindow } | { kind: 'pending' | 'retry_due' };
const inspection = ref<Inspection>();
const inspectionTitle = computed(() => t(inspection.value?.kind === 'pending' ? 'hostJobHealth.inspectPending'
  : inspection.value?.kind === 'retry_due' ? 'hostJobHealth.inspectDue' : 'hostJobHealth.inspectFailures'));
const failureUnavailable = ref(false);
const problem = ref<FullNetProblemDetails>();
const { tableMainRef, tableHeight, updateTableHeight } = useArtCrudTableLayout({ bottomOffset: 8 });
const { canRead, begin } = useHostOperationScope(session, 'jobs.health.read', () => {
  health.value = null;
  pending.value = undefined;
  changing.value = false;
  updatedAt.value = undefined;
  failures.value = inspection.value = undefined;
  failureUnavailable.value = false;
  loading.value = false;
  problem.value = undefined;
}, load);
const stale = computed(() => health.value?.workers.filter(item => item.isStale).length ?? 0);

function formatUtc(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'short',
    timeStyle: 'medium'
  }).format(new Date(value));
}

// 使用执行历史的独立权限。只取第一页的一条记录和服务端总数，禁止为统计遍历所有分页。
async function loadFailures(): Promise<void> {
  const request = begin('jobs.executions.read');
  if (!request) return;
  const now = Date.now();
  const range = { fromUtc: new Date(now - 86_400_000).toISOString(), toUtc: new Date(now).toISOString() };
  try {
    const result = await listHostJobExecutions({ ...range, status: 'failed', page: 1, pageSize: 1 }, request.signal);
    if (!request.current()) return;
    failures.value = { range, total: result.total };
    failureUnavailable.value = false;
  } catch {
    if (!request.current()) return;
    failures.value = undefined;
    failureUnavailable.value = true;
  } finally {
    request.finish();
  }
}

async function confirmMode(): Promise<void> {
  const next = pending.value;
  if (!next || loading.value || changing.value || !canRead.value) return;
  const request = begin('jobs.health.control');
  if (!request) return;
  changing.value = true;
  let failure: FullNetProblemDetails | undefined;
  try {
    await changeHostJobControl(next, request.signal);
  } catch (error) {
    failure = isFullNetProblemDetails(error) ? error
      : { status: 500, code: 'client.unexpected_error', title: t('hostJobHealth.changeFailed') };
  } finally {
    if (request.current()) {
      pending.value = undefined;
      changing.value = false;
      await load();
      if (failure && request.current()) problem.value = failure;
    }
    request.finish();
  }
}

async function load(): Promise<void> {
  if (loading.value || changing.value || pending.value) return;
  const request = begin();
  if (!request) return;
  loading.value = true;
  problem.value = undefined;
  const failureQuery = loadFailures();
  try {
    const result = await getHostJobHealth(request.signal);
    if (request.current()) {
      health.value = result;
      updatedAt.value = new Date().toISOString();
    }
  } catch (error: unknown) {
    if (!request.current()) return;
    updatedAt.value = undefined;
    health.value = null;
    problem.value = isFullNetProblemDetails(error)
      ? error
      : {
          type: 'about:blank',
          title: t('hostJobHealth.loadFailed'),
          status: 500,
          code: 'client.unexpected_error'
        };
  } finally {
    await failureQuery;
    if (request.current()) {
      loading.value = false;
      void nextTick(updateTableHeight);
    }
    request.finish();
  }
}
</script>

<template>
  <section v-if="canRead" class="host-job-health-view art-page-stack art-full-height" :aria-busy="loading">
    <header>
      <h1 v-if="!embedded" data-route-heading tabindex="-1">{{ t('hostJobHealth.title') }}</h1>
      <span>{{ t('hostJobHealth.handlersTitle') }}</span>
      <ElTag v-for="handler in health?.registeredHandlers" :key="handler" effect="plain" translate="no">{{ handler }}</ElTag>
      <small v-if="updatedAt">{{ t('hostJobs.lastUpdate', { time: formatUtc(updatedAt) }) }}</small>
      <JobRefreshControl :busy="loading || changing || !!pending || !!inspection" :failed="!!problem || failureUnavailable" @refresh="load" />
    </header>

    <div v-if="health?.control" class="dispatch-control" data-testid="jobs-control">
      <strong>{{ t('hostJobHealth.dispatch') }}</strong>
      <ElTag :type="health.control.dispatchMode === 'running' ? 'success' : health.control.dispatchMode === 'paused' ? 'warning' : 'danger'">
        {{ t(`hostJobHealth.mode.${health.control.dispatchMode}`) }}
      </ElTag>
      <span class="mode-hint">{{ t(`hostJobHealth.hint.${health.control.dispatchMode}`) }}</span>
      <template v-if="canControl">
        <template v-for="mode in modes" :key="mode">
          <ElButton v-if="mode !== health.control.dispatchMode" :disabled="loading || changing || !!pending" plain
            :type="mode === 'stopped' ? 'danger' : mode === 'paused' ? 'warning' : 'primary'"
            :data-testid="'jobs-control-' + mode" @click="pending = { dispatchMode: mode, version: health.control.version }">
            {{ t(`hostJobHealth.action.${mode}`) }}
          </ElButton>
        </template>
      </template>
    </div>
    <ArtFormDialog v-if="pending && canControl" :open="true" :saving="changing"
      :title="t(`hostJobHealth.action.${pending.dispatchMode}`)" :confirm-label="t('users.confirm')" :cancel-label="t('users.cancel')"
      confirm-test-id="jobs-control-confirm" @confirm="confirmMode" @update:open="pending = undefined">
      {{ t(`hostJobHealth.hint.${pending.dispatchMode}`) }}
      {{ t('hostJobHealth.allWorkers') }}
    </ArtFormDialog>
    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <div v-if="health || (canReadExecutions && (failures || failureUnavailable))" class="metrics">
      <article v-if="canReadExecutions" data-testid="job-failure-monitor" :class="{ incident: failures?.total }">
        <span>{{ t('hostJobHealth.failuresDay') }}</span>
        <strong role="status" :class="{ alert: failures?.total }">{{ failures?.total ?? '—' }}</strong>
        <ElButton v-if="failures?.total" type="danger" link data-testid="job-inspect-failures"
          @click="inspection = { kind: 'failed', range: failures.range }">{{ t('hostJobHealth.inspectFailures') }}</ElButton>
        <small v-else>{{ t(failureUnavailable ? 'hostJobHealth.failureUnavailable' : 'hostJobHealth.failureScope') }}</small>
      </article>
      <template v-if="health">
        <article>
          <span>{{ t('hostJobs.online') }} / {{ t('hostJobs.offline') }}</span>
          <strong :class="{ alert: health.workers.length === stale }">{{ health.workers.length - stale }} / <b :class="{ alert: stale }">{{ stale }}</b></strong>
          <small>{{ t(health.workers.length === stale ? 'hostJobHealth.noOnline' : 'hostJobHealth.workersTitle') }}</small>
        </article>
        <article>
          <span>{{ t('hostJobs.pending') }}</span>
          <strong>{{ health.backlog.pendingCount }}</strong>
          <ElButton v-if="canReadExecutions && health.backlog.pendingCount" type="primary" link
            data-testid="job-inspect-pending" @click="inspection = { kind: 'pending' }">
            {{ t('hostJobHealth.inspectPending') }}
          </ElButton>
          <small>{{ t('hostJobs.oldestPending') }} · {{ formatUtc(health.backlog.oldestClaimableCreatedAtUtc) }}</small>
        </article>
        <article>
          <span>{{ t('hostJobs.dueRetries') }}</span>
          <strong :class="{ alert: health.backlog.dueRetryCount }">{{ health.backlog.dueRetryCount }}</strong>
          <ElButton v-if="canReadExecutions && health.backlog.dueRetryCount" type="warning" link
            data-testid="job-inspect-due" @click="inspection = { kind: 'retry_due' }">
            {{ t('hostJobHealth.inspectDue') }}
          </ElButton>
          <small>{{ t('hostJobs.oldestRetry') }} · {{ formatUtc(health.backlog.oldestDueRetryAtUtc) }}</small>
        </article>
      </template>
    </div>
    <ElCard v-loading="loading" class="art-table-card" shadow="never">
      <div ref="tableMainRef" class="art-crud-table-main">
        <ElTable :data="health?.workers ?? []" :height="tableHeight" row-key="instanceId" :empty-text="t('hostJobs.noWorkers')">
          <ElTableColumn :label="t('hostJobs.columnStatus')" width="108" align="center">
            <template #default="{ row }">
              <ElTag :type="row.isStale ? 'danger' : 'success'">{{ t(row.isStale ? 'hostJobs.offline' : 'hostJobs.online') }}</ElTag>
            </template>
          </ElTableColumn>
          <ElTableColumn prop="hostProfile" :label="t('hostJobHealth.columnHostProfile')" min-width="110" />
          <ElTableColumn prop="instanceId" :label="t('hostJobs.worker')" min-width="200" show-overflow-tooltip />
          <ElTableColumn :label="t('hostJobs.version')" min-width="105" show-overflow-tooltip>
            <template #default="{ row }">{{ row.workerVersion || '—' }}</template>
          </ElTableColumn>
          <ElTableColumn :label="t('hostJobs.started')" min-width="170">
            <template #default="{ row }">{{ formatUtc(row.startedAtUtc) }}</template>
          </ElTableColumn>
          <ElTableColumn :label="t('hostJobHealth.columnLastHeartbeat')" min-width="170">
            <template #default="{ row }">{{ formatUtc(row.lastHeartbeatAtUtc) }}</template>
          </ElTableColumn>
        </ElTable>
      </div>
    </ElCard>
    <ElDrawer v-if="canReadExecutions" :model-value="!!inspection" :title="inspectionTitle"
      size="min(1160px, 100vw)" append-to-body destroy-on-close @update:model-value="inspection = undefined">
      <HostJobExecutionsView v-if="inspection" :key="inspection.kind" embedded
        :failure-window="inspection.kind === 'failed' ? inspection.range : undefined"
        :queue-filter="inspection.kind === 'failed' ? undefined : inspection.kind" />
    </ElDrawer>
  </section>
</template>

<style scoped>
header { margin-bottom: 14px; display: flex; flex-wrap: wrap; gap: 10px; align-items: center; }
header small { color: var(--el-text-color-secondary); }
header .job-refresh { margin-left: auto; }
h1 { margin: 0 auto 0 0; font-size: 20px; }
.metrics { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 220px), 1fr)); gap: 14px; }
article { display: grid; gap: 6px; padding: 16px 20px; background: var(--el-bg-color); border: 1px solid var(--el-border-color-lighter); border-radius: 10px; }
article strong { font-size: 26px; font-variant-numeric: tabular-nums; }
article small { color: var(--el-text-color-secondary); }
.alert { color: var(--el-color-danger); }
.incident { background: var(--el-color-danger-light-9); border-color: var(--el-color-danger-light-5); }
article .el-button { justify-self: start; padding: 0; }
.dispatch-control { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 12px 16px; border-radius: 8px; background: var(--el-bg-color); }
.dispatch-control .mode-hint { flex: 1 1 260px; color: var(--el-text-color-regular); }
.dispatch-control .el-button { margin: 0; }
</style>
