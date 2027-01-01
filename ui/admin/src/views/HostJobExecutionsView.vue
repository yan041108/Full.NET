<script setup lang="ts">
import 'element-plus/theme-chalk/el-date-picker-panel.css';
import 'element-plus/theme-chalk/el-time-picker.css';
import { computed, h, inject, onMounted, reactive, ref, shallowRef, watch } from 'vue';
import { routerKey } from 'vue-router';
import {
  ElInput,
  ElButton,
  ElCard,
  ElCheckbox,
  ElDatePicker,
  ElDrawer,
  ElMessageBox,
  ElOption,
  ElPagination,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import type { MessageKey } from '@fullnet/admin-i18n';
import type { FullNetProblemDetails, HostJobDefinition, HostJobExecution, HostJobExecutionListQuery, HostJobSchedule } from '@fullnet/client-contracts';
import { isFullNetProblemDetails, isHostJobExecutionCancellable } from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  clearHostJobExecutions,
  cancelHostJobExecution,
  getHostJobExecution,
  listHostJobDefinitions,
  listHostJobExecutions,
  restartHostJobExecution
} from '../api/host-jobs';
import { jobReferenceId } from '../jobs/useHostJobTarget';
import { listHostJobSchedules } from '../api/host-job-schedules';

import JobRefreshControl from '../jobs/JobRefreshControl.vue';
import JobBatchCancelDialog from '../jobs/JobBatchCancelDialog.vue';
import JobBatchRestartDialog from '../jobs/JobBatchRestartDialog.vue';
import { matchesCancellation, type CancellationReceipt } from '../jobs/jobCancellation';
import JobChainProgress from '../jobs/JobChainProgress.vue';
import {
  isBatchRestartCandidate, isDispatchFailure, jobRestartPlan, matchesRestartPlan,
  matchesRestartResult, maxBatchRestart, restartSourceId, type BatchRestartResult
} from '../jobs/jobRestart';
import { useHostOperationScope } from '../composables/useHostOperationScope';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import { showSuccess, showProblem, showWarning } from '../feedback/fullNetMessage';

const props = defineProps<{
  definition?: HostJobDefinition;
  schedule?: HostJobSchedule;
  initialExecution?: HostJobExecution;
  failureWindow?: { fromUtc: string; toUtc: string };
  queueFilter?: 'pending' | 'retry_due';
  embedded?: boolean;
}>();
defineOptions({ name: 'HostJobExecutionsView' });

const session = useSessionStore();
const router = inject(routerKey, null);
const standalone = computed(() => !props.embedded && !props.definition && !props.schedule && !props.failureWindow && !props.queueFilter);
const lookupInput = ref('');
const lookupError = ref<MessageKey>();
const copyFallback = ref('');
const routeExecution = computed(() => {
  const route = router?.currentRoute.value;
  return standalone.value && route?.name === 'host-job-executions' ? route.query.executionId : undefined;
});
const { t, locale } = useAdminI18n();
const definitions = ref<HostJobDefinition[]>([]);
const schedules = ref<HostJobSchedule[]>([]);
const executions = ref<HostJobExecution[]>([]);
// 色块与表格逐条对应，分页总数不能作为本页成功率的分母。
const pageSummary = computed(() => ({
  count: executions.value.length,
  succeeded: executions.value.filter(row => row.status === 'succeeded').length,
  failed: executions.value.filter(row => row.status === 'failed').length,
  retrying: executions.value.filter(row => row.status === 'pending' && row.nextAttemptAtUtc).length
}));
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const loading = ref(false);
const problem = ref<FullNetProblemDetails>();
const filterDefinitionId = ref('');
const filterScheduleId = ref('');
const filterStatus = ref('');
const filterRange = ref<[Date, Date] | null>(null);
const applied = ref<HostJobExecutionListQuery>({});
const fixedFilter = computed(() => !!props.failureWindow || !!props.queueFilter);
const failedOnly = computed(() => applied.value.status === 'failed');
const detailError = ref(false);
const detailOpen = ref(false);
const detailLoading = ref(false);
const detail = ref<HostJobExecution | null>(null);
const cancellingId = ref('');
const restarting = ref(false);
// 同一条链从任意步打开都复用本页回执。null 表示请求结果不明确，不能盲目重发。
const restarts = reactive(new Map<string, HostJobExecution | null>());
const restartKey = computed(() => detail.value?.chainRootId ?? detail.value?.id ?? '');
const restartResult = computed(() => restarts.get(restartKey.value));
const restartPlan = computed(() => detail.value && session.can('jobs.definitions.trigger')
  ? jobRestartPlan(detail.value) : undefined);
const trackingId = ref('');

const activeDetail = computed(() => {
  const row = detail.value;
  return row && (row.chainSteps ?? [row]).some(step => ['pending', 'running', 'cancelling'].includes(step.status));
});
const canCancel = computed(() => session.can('jobs.executions.cancel'));
const canRestart = computed(() => session.can('jobs.definitions.trigger'));
const canClear = computed(() => session.can('jobs.executions.clear'));
const canListDefinitions = computed(() => !props.definition && !props.schedule && session.can('jobs.definitions.read'));
const canListSchedules = computed(() => !props.schedule && session.can('jobs.schedules.read'));
const clearing = ref(false);
const { tableMainRef, tableHeight, syncTableLayout } = useArtPagedTableInCard(loading);
const { canRead, begin } = useHostOperationScope(session, 'jobs.executions.read', resetView, reload);
const marked = ref<string[]>([]);
const eligible = computed(() => executions.value.filter(canSelectExecution));
const selectedCancellations = computed(() => eligible.value.filter(row =>
  marked.value.includes(row.id) && canShowCancelAction(row)));
const selectedRestarts = computed(() => {
  const byChain = new Map<string, HostJobExecution>();
  if (canRestart.value) {
    for (const row of eligible.value) {
      if (!marked.value.includes(row.id) || !isBatchRestartCandidate(row)) continue;
      const key = row.chainRootId ?? row.id;
      if (!byChain.has(key)) byChain.set(key, row);
    }
  }
  return [...byChain.values()];
});
interface CancellationBatch {
  rows: HostJobExecution[];
  labels: string[];
  receipt?: CancellationReceipt;
}
const batch = shallowRef<CancellationBatch & { request: NonNullable<ReturnType<typeof begin>> }>();
// 只在当前页面、当前授权代次内保留最近一次批次，避免执行离开待处理列表后失去查询入口。
const lastBatch = shallowRef<CancellationBatch>();
interface RestartBatch {
  rows: HostJobExecution[];
  labels: string[];
  receipt?: BatchRestartResult[];
}
const restartBatch = shallowRef<RestartBatch & { request: NonNullable<ReturnType<typeof begin>> }>();
const lastRestartBatch = shallowRef<RestartBatch>();
const selectionBusy = computed(() => loading.value || clearing.value || !!cancellingId.value ||
  !!batch.value || !!restartBatch.value || detailOpen.value);
let listRequest: ReturnType<typeof begin>;
let detailRequest: ReturnType<typeof begin>;
const catalogPageSize = 100;
const catalogs = reactive({
  definitions: { page: 0, total: 0, loading: false },
  schedules: { page: 0, total: 0, loading: false }
});
let scheduleRequest: ReturnType<typeof begin>;

// 手动执行后只能按本次返回的执行 ID 跟踪；最新一行可能是其他操作员同时发起的任务。
onMounted(() => {
  if (props.initialExecution && props.initialExecution.jobDefinitionId === props.definition?.id) {
    void openDetail(props.initialExecution);
  }
});
// 同一路由切换执行 ID 不会重建页面。嵌入的计划、任务和失败窗口不消费全局查询参数。
watch(routeExecution, (id, previous) => {
  if (!canRead.value) return;
  if (id !== undefined) locateExecution(id);
  else if (previous !== undefined) {
    lookupError.value = undefined;
    lookupInput.value = '';
    detailOpen.value = false;
  }
});
watch(detailOpen, open => {
  if (!open) {
    detailRequest?.cancel();
    detailLoading.value = false;
    detail.value = null;
  }
});

function resetView(): void {
  lookupInput.value = '';
  lookupError.value = undefined;
  copyFallback.value = '';
  for (const catalog of Object.values(catalogs)) {
    catalog.page = catalog.total = 0;
    catalog.loading = false;
  }
  definitions.value = [];
  schedules.value = [];
  executions.value = [];
  marked.value = [];
  batch.value = undefined;
  lastBatch.value = undefined;
  restartBatch.value = undefined;
  lastRestartBatch.value = undefined;
  detail.value = null;
  detailOpen.value = detailLoading.value = loading.value = clearing.value = false;
  cancellingId.value = '';
  restarting.value = false;
  trackingId.value = '';
  restarts.clear();
  total.value = 0;
  problem.value = undefined;
  resetFilters(false);
}

const statusOptions = [
  'pending',
  'queued',
  'retry_waiting',
  'retry_due',
  'running',
  'cancelling',
  'cancelled',
  'succeeded',
  'failed'
] as const;

// 目录仅用于筛选和名称展示，缺少权限或目录失败不阻断执行记录。
function reload(): void {
  void loadExecutions();
  if (routeExecution.value !== undefined) locateExecution(routeExecution.value);
  if (canListDefinitions.value) void loadOptions('definitions');
  if (canListSchedules.value) void loadOptions('schedules');
}

// 由用户按需加载下一页，不在首次打开历史时遍历所有任务和计划。
async function loadOptions(kind: keyof typeof catalogs): Promise<void> {
  const catalog = catalogs[kind];
  if (catalog.loading) return;
  const request = begin(kind === 'definitions' ? 'jobs.definitions.read' : 'jobs.schedules.read');
  if (!request) return;
  catalog.loading = true;
  const next = catalog.page + 1;
  try {
    if (kind === 'definitions') {
      const result = await listHostJobDefinitions(next, catalogPageSize, request.signal);
      if (!request.current()) return;
      definitions.value = mergePage(definitions.value, result.items);
      catalog.total = result.total;
    } else {
      scheduleRequest = request;
      const result = await listHostJobSchedules({
        page: next, pageSize: catalogPageSize, jobDefinitionId: props.definition?.id ?? (filterDefinitionId.value || undefined)
      }, request.signal);
      if (!request.current()) return;
      schedules.value = mergePage(schedules.value, result.items);
      catalog.total = result.total;
    }
    catalog.page = next;
  } catch (error) {
    if (request.current()) showProblem(error, t('hostJobExecutions.loadFailed'));
  } finally {
    if (request.current()) catalog.loading = false;
    request.finish();
  }
}

function mergePage<T extends { id: string }>(current: T[], more: T[]): T[] {
  return [...new Map([...current, ...more].map(item => [item.id, item])).values()];
}

function search(): void {
  // 日期选择器返回本地 Date，交给 toISOString 转换，不能直接把本地时间标为 UTC。
  applied.value = {
    jobDefinitionId: filterDefinitionId.value || undefined,
    jobScheduleId: filterScheduleId.value || undefined,
    status: filterStatus.value || undefined,
    fromUtc: filterRange.value?.[0]?.toISOString(),
    toUtc: filterRange.value?.[1]?.toISOString()
  };
  page.value = 1;
  void loadExecutions();
}

function toggleFailures(): void {
  filterStatus.value = failedOnly.value ? '' : 'failed';
  search();
}

async function loadExecutions(): Promise<void> {
  const request = begin();
  if (!request) return;
  // 选择仅属于当前已加载页。手动筛选或翻页后不得套用到新数据。
  marked.value = [];
  listRequest?.cancel();
  listRequest = request;
  loading.value = true;
  problem.value = undefined;
  try {
    const result = await listHostJobExecutions({
      ...applied.value,
      // 看板队列实时重查，失败记录锁定原统计窗口。重置或刷新都不能解除入口范围。
      ...(props.queueFilter && { status: props.queueFilter }),
      ...(props.failureWindow && { ...props.failureWindow, status: 'failed' }),
      // 计划可能在不同时间包含不同的后继，按首步定义过滤会漏掉同一计划的后续执行。
      jobDefinitionId: props.definition?.id ?? applied.value.jobDefinitionId,
      jobScheduleId: props.schedule?.id ?? applied.value.jobScheduleId,
      page: page.value, pageSize: pageSize.value
    }, request.signal);
    if (!request.current()) return;
    const lastPage = Math.max(1, Math.ceil(result.total / pageSize.value));
    if (page.value > lastPage) {
      page.value = lastPage;
      await loadExecutions();
      return;
    }
    executions.value = result.items;
    total.value = result.total;
  } catch (error) {
    if (!request.current()) return;
    executions.value = [];
    total.value = 0;
    problem.value = toProblem(error, 'hostJobExecutions.loadFailed');
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

async function clearRecords(): Promise<void> {
  const id = props.definition?.id;
  if (!id || clearing.value) return;
  const request = begin('jobs.executions.clear');
  if (!request) return;
  clearing.value = true;
  try {
    await ElMessageBox.confirm(t('hostJobs.clearScope'), t('hostJobs.clearExecutions'), {
      type: 'warning', confirmButtonText: t('users.confirm'), cancelButtonText: t('users.cancel')
    });
    if (!request.current()) return;
    await clearHostJobExecutions(id, request.signal);
    if (!request.current()) return;
    showSuccess(t('hostJobs.clearExecutionsSuccess'));
    page.value = 1;
    await loadExecutions();
  } catch (error) {
    if (request.current() && error !== 'cancel' && error !== 'close') showProblem(error, t('hostJobExecutions.operationFailed'));
  } finally {
    if (request.current()) clearing.value = false;
    request.finish();
  }
}

function toggleSelection(id: string, selected: boolean) {
  if (selectionBusy.value || !eligible.value.some(row => row.id === id)) return;
  marked.value = marked.value.filter(value => value !== id);
  if (selected) marked.value.push(id);
}

function reviewCancellation() {
  if (selectionBusy.value || !canCancel.value) return;
  // 确认只对当前可取消的执行 ID 生效，刷新或列表顺序改变都不会扩大范围。
  const rows = selectedCancellations.value;
  if (!rows.length) return;
  const request = begin('jobs.executions.cancel');
  if (request) batch.value = { rows, labels: rows.map(runLabel), request };
}

function reviewRestarts() {
  const rows = selectedRestarts.value;
  if (selectionBusy.value || !rows.length || rows.length > maxBatchRestart) return;
  const request = begin('jobs.definitions.trigger');
  if (request) restartBatch.value = { rows, labels: rows.map(runLabel), request };
}

function reopenRestartBatch() {
  if (selectionBusy.value || !lastRestartBatch.value?.receipt) return;
  const request = begin('jobs.definitions.trigger');
  if (request) restartBatch.value = { ...lastRestartBatch.value, request };
}

function closeRestartBatch() {
  restartBatch.value?.request.cancel();
  restartBatch.value = undefined;
}

function restartBatchCompleted(receipt: BatchRestartResult[]) {
  const current = restartBatch.value;
  if (!current?.request.current()) return;
  lastRestartBatch.value = { rows: current.rows, labels: current.labels, receipt };
  for (const item of receipt) {
    const key = item.source.chainRootId ?? item.source.id;
    if (item.created) restarts.set(key, item.created);
    else if (item.outcome === 'unknown') restarts.set(key, null);
  }
  if (receipt.some(item => item.outcome === 'submitted' || item.outcome === 'unknown')) void loadExecutions();
}

function trackBatchRestart(row: HostJobExecution) {
  if (!restartBatch.value?.request.current()) return;
  closeRestartBatch();
  trackRestart(row);
}

function reopenBatch() {
  if (selectionBusy.value || !lastBatch.value?.receipt || !canCancel.value) return;
  const request = begin();
  if (request) batch.value = { ...lastBatch.value, request };
}

function closeBatch() {
  batch.value?.request.cancel();
  batch.value = undefined;
}

function dismissBatch() {
  const last = lastBatch.value;
  const changed = last?.receipt?.results.some((item, index) => {
    const status = item.check?.status;
    return status && status !== 'unavailable' && executions.value.some(row =>
      row.id === last.rows[index].id && row.status !== status);
  });
  closeBatch();
  // 已查到的终态可能令执行离开当前筛选。沿用原条件重新读取，不在本地拼接列表或总数。
  if (changed && !marked.value.length && !loading.value) void loadExecutions();
}

function rememberBatch(receipt: CancellationReceipt) {
  const current = batch.value;
  if (!current?.request.current()) return;
  lastBatch.value = { rows: current.rows, labels: current.labels, receipt };
}

function batchCompleted(receipt: CancellationReceipt) {
  rememberBatch(receipt);
  if (batch.value?.request.current()) void loadExecutions();
}

function inspectBatchItem(row: HostJobExecution) {
  if (!batch.value?.request.current()) return;
  closeBatch();
  void openDetail(row);
}

// 单条详情也能确认取消后的实际状态，返回批次时不丢失已经查到的终态。
function rememberExecution(row: HostJobExecution) {
  const previous = lastBatch.value;
  if (!previous?.receipt) return;
  const index = previous.rows.findIndex(item => matchesCancellation(item, row));
  if (index < 0) return;
  const results = previous.receipt.results.slice();
  results[index] = { ...results[index], check: { status: row.status, at: Date.now() } };
  lastBatch.value = { ...previous, receipt: { ...previous.receipt, results } };
}

async function cancelExecution(row: HostJobExecution): Promise<void> {
  if (batch.value || restartBatch.value || cancellingId.value || !isHostJobExecutionCancellable(row.status)) return;
  const request = begin('jobs.executions.cancel');
  if (!request) return;
  cancellingId.value = row.id;
  try {
    const updated = await cancelHostJobExecution(row.id, request.signal);
    if (!request.current()) return;
    if (detail.value?.chainRootId && detail.value.chainRootId === row.chainRootId) {
      // 取消响应不包含总览，按当前选中步骤重读整条链。
      await openDetail(detail.value, true);
    } else if (detail.value?.id === row.id) {
      detailRequest?.cancel();
      detailLoading.value = false;
      detail.value = updated;
    }
    showSuccess(t('hostJobExecutions.cancelRequested'));
    await loadExecutions();
  } catch (error) {
    if (request.current()) showProblem(error, t('hostJobExecutions.operationFailed'));
  } finally {
    if (request.current()) cancellingId.value = '';
    request.finish();
  }
}

function canShowCancelAction(row: HostJobExecution): boolean {
  return canCancel.value && isHostJobExecutionCancellable(row.status);
}

function canSelectExecution(row: HostJobExecution): boolean {
  return canShowCancelAction(row) || (canRestart.value && isBatchRestartCandidate(row));
}

async function restartExecution(): Promise<void> {
  const source = detail.value;
  const plan = restartPlan.value;
  const key = restartKey.value;
  if (!source || !plan || restarting.value || detailLoading.value || restarts.has(key)) return;
  const request = begin('jobs.definitions.trigger');
  if (!request) return;
  restarting.value = true;
  let submitted = false;
  try {
    await ElMessageBox.confirm(h('div', { class: 'job-restart-confirm' }, [
      h('p', t('hostJobExecutions.restartWarning')),
      h('ol', { start: plan.start, 'data-testid': 'job-restart-order' }, plan.ids.map(id =>
        h('li', { key: id, translate: 'no' }, [h('b', definitionName(id)), definitionName(id) === id ? null : h('small', id)])))
    ]), t('hostJobExecutions.restartTitle'), {
      type: 'warning', confirmButtonText: t('hostJobExecutions.restartConfirm', { count: plan.ids.length }),
      cancelButtonText: t('users.cancel'), closeOnClickModal: false
    });
    if (!request.current() || !detailOpen.value || detail.value !== source) return;
    const fresh = await getHostJobExecution(source.id, request.signal);
    if (!request.current() || !detailOpen.value || detail.value !== source) return;
    if (!matchesRestartPlan(source, fresh, plan)) {
      showWarning(t('hostJobExecutions.restartChanged'));
      return;
    }
    const sourceId = restartSourceId(fresh, plan);
    if (!sourceId) throw new Error('client.invalid_restart_source');
    submitted = true;
    const created = await restartHostJobExecution(sourceId, request.signal);
    if (!request.current()) return;
    if (!matchesRestartResult(fresh, plan, created)) {
      throw new Error('client.invalid_host_job_execution');
    }
    restarts.set(key, created);
    showSuccess(t('hostJobExecutions.restartSubmitted'));
    await loadExecutions();
  } catch (error) {
    if (!request.current() || error === 'cancel' || error === 'close') return;
    if (submitted && (!isFullNetProblemDetails(error) || error.status >= 500)) {
      restarts.set(key, null);
      showWarning(t('hostJobExecutions.restartUnknown'));
    } else {
      showProblem(error, t('hostJobExecutions.operationFailed'));
    }
  } finally {
    if (request.current()) restarting.value = false;
    request.finish();
  }
}

function trackRestart(row: HostJobExecution): void {
  trackingId.value = row.id;
  void openDetail(row);
}

function cancelActionLabel(status: HostJobExecution['status']): string {
  if (status === 'cancelling') {
    return t('hostJobExecutions.cancelInProgress');
  }
  return t('hostJobExecutions.cancelAction');
}

function openRow(row: HostJobExecution): void {
  void openDetail(row);
}

function locateExecution(value: unknown): void {
  if (!canRead.value || !standalone.value) return;
  const id = jobReferenceId(value);
  lookupInput.value = id || (typeof value === 'string' ? value : '');
  if (!id) {
    detailRequest?.cancel();
    detailOpen.value = false;
    lookupError.value = 'hostJobExecutions.invalidId';
    return;
  }
  void openDetail(id);
}

function closeDetail(): void {
  detailOpen.value = false;
  if (!router || routeExecution.value === undefined) return;
  const query = { ...router.currentRoute.value.query };
  delete query.executionId;
  void router.replace({ name: 'host-job-executions', query });
}

// 从已定位的配置页打开嵌入历史时，当前配置就在抽屉下方，避免重复导航到同一地址。
function canOpenSource(kind: 'definition' | 'schedule', id: string | null): boolean {
  if (!router || !id || !session.can(kind === 'definition' ? 'jobs.definitions.read' : 'jobs.schedules.read')) return false;
  const route = router.currentRoute.value;
  return kind === 'definition'
    ? route.name !== 'host-jobs' || jobReferenceId(route.query.definitionId) !== id
    : route.name !== 'host-job-schedules' || jobReferenceId(route.query.scheduleId) !== id;
}

async function copyReference(link: boolean): Promise<void> {
  const id = detail.value?.id;
  if (!id || !canRead.value || (link && !router)) return;
  // 仅构造固定的本地详情路由，不转发当前页面的查询参数或会话信息。
  const text = link && router
    ? new URL(router.resolve({ name: 'host-job-executions', query: { executionId: id } }).href,
      window.location.origin + window.location.pathname).href
    : id;
  copyFallback.value = '';
  try {
    await navigator.clipboard.writeText(text);
    if (canRead.value && detail.value?.id === id) showSuccess(t('hostJobExecutions.copied'));
  } catch {
    if (canRead.value && detail.value?.id === id) copyFallback.value = text;
  }
}

// 直接定位只信任服务端返回的同 ID 记录。从表格或链内跳转时还要核对原有链快照。
async function openDetail(source: HostJobExecution | string, refresh = false, position?: number): Promise<void> {
  const row = typeof source === 'string' ? undefined : source;
  const target = position == null ? null : row?.chainSteps?.[position - 1];
  const targetId = typeof source === 'string' ? source : position == null ? source.id : target?.executionId;
  if (!targetId) return;
  const request = begin();
  if (!request) return;
  detailRequest?.cancel();
  detailRequest = request;
  lookupError.value = undefined;
  if (!refresh) copyFallback.value = '';
  detailOpen.value = true;
  detailLoading.value = true;
  detailError.value = false;
  if (!refresh && !target) detail.value = null;
  try {
    const result = await getHostJobExecution(targetId, request.signal);
    if (!request.current()) return;
    const sameChain = !row || (row.chainRootId == null
      ? result.chainRootId == null
      : result.chainRootId === row.chainRootId && result.chainLength === row.chainLength
        && result.chainStep === (position ?? row.chainStep)
        && result.jobScheduleId === row.jobScheduleId && result.scheduledForUtc === row.scheduledForUtc
        && !!result.chainSteps && (!row.chainSteps || row.chainSteps.every((step, index) =>
          result.chainSteps?.[index]?.jobDefinitionId === step.jobDefinitionId &&
          (!step.executionId || !result.chainSteps[index]?.executionId || result.chainSteps[index].executionId === step.executionId))));
    if (result.id !== targetId || (row && result.jobDefinitionId !== (target?.jobDefinitionId ?? row.jobDefinitionId)) || !sameChain) {
      throw new Error('client.invalid_host_job_execution');
    }
    detail.value = result;
    rememberExecution(result);
    if (result.restartExecutionId && !restarts.get(restartKey.value) && restartPlan.value) {
      try {
        const receipt = await getHostJobExecution(result.restartExecutionId, request.signal);
        if (!request.current()) return;
        if (receipt.id === result.restartExecutionId && receipt.triggerKind === 'manual' &&
            receipt.jobDefinitionId === restartPlan.value?.ids[0]) restarts.set(restartKey.value, receipt);
      } catch (error) {
        // 新执行可能已被清理，仍允许查阅原始记录和尝试明细。
        if (!request.current()) return;
        showProblem(error, t('hostJobs.refreshError'));
      }
    }
    if (result.chainSteps && (props.definition || props.schedule) && !catalogs.definitions.page && session.can('jobs.definitions.read')) {
      void loadOptions('definitions');
    }
    // 终态可能令记录离开当前状态筛选，重新按已应用条件取数。
    if ((row && !target && row.status !== result.status) || row?.chainSteps?.some((step, i) =>
      step.status !== result.chainSteps?.[i]?.status)) await loadExecutions();
  } catch (error) {
    if (!request.current()) return;
    if (refresh || target) {
      detailError.value = true;
      showProblem(error, t('hostJobs.refreshError'));
    } else if (!row) {
      lookupError.value = isFullNetProblemDetails(error) && error.status === 404
        ? 'hostJobExecutions.notFound' : 'hostJobExecutions.lookupFailed';
      detailOpen.value = false;
    } else {
      problem.value = toProblem(error);
      detailOpen.value = false;
    }
  } finally {
    if (request.current()) detailLoading.value = false;
    request.finish();
  }
}

function resetFilters(reloadList = true): void {
  const reloadSchedules = reloadList && !!filterDefinitionId.value;
  filterDefinitionId.value = '';
  filterScheduleId.value = '';
  filterStatus.value = '';
  filterRange.value = null;
  page.value = 1;
  applied.value = {};
  if (reloadSchedules) onDefinitionFilterChange();
  if (reloadList) void loadExecutions();
}

function onDefinitionFilterChange(): void {
  // 切换任务时上一目录的迟到响应不能混入新的计划选项。
  scheduleRequest?.cancel();
  filterScheduleId.value = '';
  schedules.value = [];
  catalogs.schedules.page = catalogs.schedules.total = 0;
  catalogs.schedules.loading = false;
  if (canListSchedules.value) void loadOptions('schedules');
}

function scheduleLabel(schedule: HostJobSchedule): string {
  const trigger = schedule.cronExpression ?? formatUtc(schedule.oneTimeAtUtc);
  return `${schedule.jobDefinitionDisplayName} · ${trigger}`;
}

function formatElapsed(
  startedAtUtc: string | null | undefined,
  finishedAtUtc: string | null | undefined
): string {
  if (!startedAtUtc || !finishedAtUtc) {
    return '—';
  }
  const elapsedMs = new Date(finishedAtUtc).getTime() - new Date(startedAtUtc).getTime();
  if (!Number.isFinite(elapsedMs) || elapsedMs < 0) {
    return '—';
  }
  if (elapsedMs < 1000) {
    return t('hostJobExecutions.elapsedMs', { value: elapsedMs });
  }
  return t('hostJobExecutions.elapsedSeconds', {
    value: (elapsedMs / 1000).toFixed(2)
  });
}

/** 仅展示稳定机器码形态的错误标识，避免把异常堆栈或上游响应原文暴露到管理端。 */
function formatExecutionError(
  status: HostJobExecution['status'],
  errorMessage: string | null | undefined
): string {
  if (status !== 'failed' || !errorMessage?.trim()) {
    return '—';
  }
  const trimmed = errorMessage.trim();
  if (/^[a-z][\w.-]{2,127}$/i.test(trimmed)) {
    return trimmed;
  }
  return t('hostJobExecutions.detailErrorUnavailable');
}

function statusTagType(status: HostJobExecution['status']): 'info' | 'warning' | 'success' | 'danger' {
  switch (status) {
    case 'pending':
      return 'info';
    case 'running':
    case 'cancelling':
      return 'warning';
    case 'succeeded':
      return 'success';
    case 'cancelled':
      return 'info';
    default:
      return 'danger';
  }
}

function statusLabel(status: HostJobExecution['status']): string {
  switch (status) {
    case 'pending':
      return t('hostJobExecutions.status.pending');
    case 'running':
      return t('hostJobExecutions.status.running');
    case 'cancelling':
      return t('hostJobExecutions.status.cancelling');
    case 'cancelled':
      return t('hostJobExecutions.status.cancelled');
    case 'succeeded':
      return t('hostJobExecutions.status.succeeded');
    case 'failed':
      return t('hostJobExecutions.status.failed');
  }
}

function formatUtc(value: string | null | undefined): string {
  if (!value || !Number.isFinite(Date.parse(value))) {
    return '—';
  }
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'short',
    timeStyle: 'medium'
  }).format(new Date(value));
}

function definitionName(id: string): string {
  if (props.definition?.id === id) return props.definition.displayName;
  if (props.schedule?.jobDefinitionId === id) return props.schedule.jobDefinitionDisplayName;
  return definitions.value.find(item => item.id === id)?.displayName ?? id;
}

// 仅由服务端筛选结果判断重试是否到期，避免浏览器时钟偏差错误标记。
function listStatus(row: HostJobExecution): string {
  if (row.status !== 'pending') return statusLabel(row.status);
  if (!row.nextAttemptAtUtc) return t('hostJobExecutions.status.queued');
  const filter = props.queueFilter ?? applied.value.status;
  if (filter === 'retry_due' || filter === 'retry_waiting') return t(`hostJobExecutions.status.${filter}`);
  return t('hostJobExecutions.retryPending');
}

function runLabel(row: HostJobExecution): string {
  const name = definitionName(row.jobDefinitionId);
  const state = row.status === 'pending' && row.nextAttemptAtUtc
    ? listStatus(row) + ' · ' + formatUtc(row.nextAttemptAtUtc) : listStatus(row);
  return [name, formatUtc(row.createdAtUtc), state, formatElapsed(row.startedAtUtc, row.finishedAtUtc)].join(' · ');
}

function toProblem(
  error: unknown,
  fallbackKey: 'hostJobExecutions.loadFailed' | 'hostJobExecutions.operationFailed' = 'hostJobExecutions.operationFailed'
): FullNetProblemDetails {
  if (isFullNetProblemDetails(error)) {
    return error;
  }
  return {
    type: 'about:blank',
    title: t(fallbackKey),
    status: 500,
    code: 'client.unexpected_error'
  };
}

function triggerLabel(kind: string): string {
  if (kind === 'dependency') return t('hostJobs.chainTrigger');
  if (kind === 'manual') return t('hostJobs.manual');
  if (kind === 'one_time') return t('hostJobSchedules.triggerOneTime');
  return kind === 'cron' ? t('hostJobSchedules.triggerCron') : kind;
}
</script>

<template>
  <section v-if="canRead" class="host-job-executions-view art-page-stack art-full-height" :aria-busy="loading">
    <div v-if="!embedded" class="execution-heading">
      <h1 data-route-heading tabindex="-1">{{ t('hostJobExecutions.title') }}</h1>
      <form v-if="standalone" class="execution-lookup" @submit.prevent="locateExecution(lookupInput)">
        <ElInput v-model="lookupInput" clearable :maxlength="128" data-testid="job-lookup-id"
          :aria-label="t('hostJobs.executionId')" :placeholder="t('hostJobExecutions.pasteId')" @input="lookupError = undefined" />
        <ElButton native-type="submit" :disabled="!lookupInput.trim() || detailLoading"
          data-testid="job-lookup-open">{{ t('hostJobExecutions.openById') }}</ElButton>
      </form>
    </div>
    <div v-if="lookupError" role="alert" class="art-inline-alert" data-testid="job-lookup-error">{{ t(lookupError) }}</div>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <JobBatchCancelDialog v-if="batch && canCancel" :rows="batch.rows" :signal="batch.request.signal"
      :labels="batch.labels" :receipt="batch.receipt"
      @close="dismissBatch" @completed="batchCompleted" @checked="rememberBatch" @detail="inspectBatchItem" />
    <JobBatchRestartDialog v-if="restartBatch && canRestart" :rows="restartBatch.rows" :signal="restartBatch.request.signal"
      :labels="restartBatch.labels" :receipt="restartBatch.receipt" :definition-name="definitionName"
      @close="closeRestartBatch" @completed="restartBatchCompleted" @detail="trackBatchRestart" />

    <ElCard class="art-card history-filters" shadow="never">
      <div v-if="failureWindow" class="fixed-window" data-testid="job-failure-window">
        {{ t('hostJobExecutions.failureWindow', { from: formatUtc(failureWindow.fromUtc), to: formatUtc(failureWindow.toUtc) }) }}
      </div>
      <div v-else-if="queueFilter" class="fixed-queue" data-testid="job-queue-filter">
        {{ t(queueFilter === 'pending' ? 'hostJobExecutions.pendingScope' : 'hostJobExecutions.dueScope') }}
      </div>
      <div class="host-job-executions-filters art-form-grid">
        <label v-if="canListDefinitions">
          <span>{{ t('hostJobExecutions.filterDefinition') }}</span>
          <ElSelect
            v-model="filterDefinitionId"
            clearable
            filterable
            style="width: 100%"
            data-testid="host-job-executions-filter-definition"
            @change="onDefinitionFilterChange"
          >
            <ElOption
              v-for="item in definitions"
              :key="item.id"
              :label="item.displayName"
              :value="item.id"
            />
            <template v-if="catalogs.definitions.page * catalogPageSize < catalogs.definitions.total" #footer>
              <ElButton link type="primary" :loading="catalogs.definitions.loading"
                data-testid="load-more-definitions" @click.stop="loadOptions('definitions')">
                {{ t('hostJobs.moreOptions', { count: definitions.length, total: catalogs.definitions.total }) }}
              </ElButton>
            </template>
          </ElSelect>
        </label>
        <label v-if="canListSchedules">
          <span>{{ t('hostJobExecutions.filterSchedule') }}</span>
          <ElSelect
            v-model="filterScheduleId"
            clearable
            filterable
            style="width: 100%"
            data-testid="host-job-executions-filter-schedule"
          >
            <ElOption
              v-for="item in schedules"
              :key="item.id"
              :label="scheduleLabel(item)"
              :value="item.id"
            />
            <template v-if="catalogs.schedules.page * catalogPageSize < catalogs.schedules.total" #footer>
              <ElButton link type="primary" :loading="catalogs.schedules.loading"
                data-testid="load-more-schedules" @click.stop="loadOptions('schedules')">
                {{ t('hostJobs.moreOptions', { count: schedules.length, total: catalogs.schedules.total }) }}
              </ElButton>
            </template>
          </ElSelect>
        </label>
        <label v-if="!fixedFilter">
          <span>{{ t('hostJobExecutions.filterStatus') }}</span>
          <ElSelect v-model="filterStatus" clearable style="width: 100%" data-testid="job-execution-status-filter">
            <ElOption
              v-for="status in statusOptions"
              :key="status"
              :label="t(`hostJobExecutions.status.${status}`)"
              :value="status"
            />
          </ElSelect>
        </label>
        <label v-if="!fixedFilter" class="host-job-executions-range">
          <span>{{ t('hostJobExecutions.filterRange') }}</span>
          <ElDatePicker
            v-model="filterRange"
            type="datetimerange"
            :start-placeholder="t('hostJobExecutions.rangeFrom')"
            :end-placeholder="t('hostJobExecutions.rangeTo')"
            data-testid="host-job-executions-dates"
            style="width: 100%"
          />
        </label>
        <div class="host-job-executions-filter-actions">
          <ElButton type="primary" data-testid="host-job-executions-search" @click="search">
            {{ t('hostJobExecutions.search') }}
          </ElButton>
          <ElButton data-testid="host-job-executions-reset" @click="resetFilters()">{{ t('hostJobExecutions.reset') }}</ElButton>
          <ElButton v-if="definition && canClear" class="clear-records" type="danger" plain :loading="clearing" :disabled="loading || !total"
            data-testid="host-jobs-action-clear-executions" @click="clearRecords">{{ t('hostJobs.clearExecutions') }}</ElButton>
        </div>
      </div>
    </ElCard>

    <ElCard v-loading="loading" class="art-card art-table-card">
      <div class="history-overview">
        <span v-if="executions.length" data-testid="job-page-summary">{{ t('hostJobExecutions.pageSummary', pageSummary) }}</span>
        <ElButton v-if="!fixedFilter" size="small" :type="failedOnly ? 'danger' : 'default'"
          :aria-pressed="failedOnly" data-testid="job-filter-failures" @click="toggleFailures">
          {{ t(failedOnly ? 'hostJobExecutions.allStatuses' : 'hostJobExecutions.onlyFailures') }}
        </ElButton>
        <ElButton v-if="canCancel && lastBatch" link type="primary" :disabled="selectionBusy"
          data-testid="job-last-batch" @click="reopenBatch">{{ t('hostJobExecutions.lastBatch') }}</ElButton>
        <ElButton v-if="canRestart && lastRestartBatch" link type="primary" :disabled="selectionBusy"
          data-testid="job-last-restart-batch" @click="reopenRestartBatch">{{ t('hostJobExecutions.lastRestartBatch') }}</ElButton>
        <template v-if="marked.length">
          <ElButton v-if="selectedCancellations.length" type="danger" size="small" plain
            :disabled="selectionBusy" data-testid="job-cancel-selected"
            @click="reviewCancellation">{{ t('hostJobExecutions.batchTitle', { count: selectedCancellations.length }) }}</ElButton>
          <ElButton v-if="selectedRestarts.length" type="primary" size="small" plain data-testid="job-restart-selected"
            :disabled="selectionBusy || selectedRestarts.length > maxBatchRestart" @click="reviewRestarts">
            {{ t('hostJobExecutions.batchRestartTitle', { count: selectedRestarts.length }) }}
          </ElButton>
          <small v-if="selectedRestarts.length > maxBatchRestart">{{ t('hostJobExecutions.batchRestartLimit', { count: maxBatchRestart }) }}</small>
          <ElButton link size="small" :disabled="selectionBusy" data-testid="job-unselect" @click="marked = []">
            {{ t('hostJobExecutions.unselect') }}
          </ElButton>
          <small class="art-muted">{{ t('hostJobExecutions.refreshPaused') }}</small>
        </template>
        <JobRefreshControl v-show="!detailOpen && !marked.length" :busy="selectionBusy || !!marked.length"
          :failed="!!problem" @refresh="loadExecutions" />
      </div>
      <div v-if="executions.length" class="run-sequence" role="group" :aria-label="t('hostJobExecutions.sequence')">
        <button v-for="row in executions" :key="row.id" type="button" :data-status="row.status"
          :class="{ retry: row.status === 'pending' && row.nextAttemptAtUtc }" :title="runLabel(row)"
          :aria-label="runLabel(row)" :data-run-id="row.id" @click="openDetail(row)" />
      </div>
      <div ref="tableMainRef" class="art-crud-table-main">
        <ElTable :data="executions" :height="tableHeight" row-key="id" @row-click="openRow" :empty-text="t('hostJobs.emptyRecords')">
          <!-- @vue-generic {HostJobExecution} -->
          <ElTableColumn v-if="eligible.length" width="46" align="center" fixed="left">
            <template #header>
              <ElCheckbox :aria-label="t('hostJobExecutions.selectPage')" :title="t('hostJobExecutions.selectPage')"
                data-testid="job-select-cancellable" :disabled="selectionBusy"
                :model-value="marked.length === eligible.length" :indeterminate="!!marked.length && marked.length < eligible.length"
                @change="value => marked = value ? eligible.map(row => row.id) : []" />
            </template>
            <template #default="{ row }">
              <span v-if="canSelectExecution(row)" @click.stop>
                <ElCheckbox :aria-label="t('hostJobExecutions.selectRun', { id: row.id })"
                  :disabled="selectionBusy" :model-value="marked.includes(row.id)" data-testid="job-mark-run"
                  @change="value => toggleSelection(row.id, !!value)" />
              </span>
            </template>
          </ElTableColumn>
          <ElTableColumn v-if="!definition" :label="t('hostJobExecutions.filterDefinition')" min-width="165" show-overflow-tooltip>
            <template #default="{ row }">{{ definitionName(row.jobDefinitionId) }}</template>
          </ElTableColumn>
          <!-- @vue-generic {HostJobExecution} -->
          <ElTableColumn :label="t('hostJobExecutions.columnStatus')" width="114" align="center">
            <template #default="{ row }">
              <ElTag :type="statusTagType(row.status)" effect="light" :data-execution-id="row.id">
                {{ listStatus(row) }}
              </ElTag>
            </template>
          </ElTableColumn>
          <ElTableColumn :label="t('hostJobExecutions.columnTriggerKind')" min-width="95">
            <template #default="{ row }">
              {{ triggerLabel(row.triggerKind) }}
              <small v-if="row.chainStep"> · {{ row.chainStep }}/{{ row.chainLength }}</small>
            </template>
          </ElTableColumn>
          <ElTableColumn :label="t('hostJobExecutions.detailElapsed')" min-width="94">
            <template #default="{ row }">{{ formatElapsed(row.startedAtUtc, row.finishedAtUtc) }}</template>
          </ElTableColumn>
          <ElTableColumn :label="t('hostJobExecutions.columnStartedAt')" min-width="160">
            <template #default="{ row }">{{ formatUtc(row.startedAtUtc) }}</template>
          </ElTableColumn>
          <ElTableColumn :label="t('hostJobExecutions.columnAttemptCount')" prop="attemptCount" width="90" align="center" />
          <ElTableColumn :label="t('hostJobExecutions.detailNextRetry')" min-width="160">
            <template #default="{ row }">{{ formatUtc(row.nextAttemptAtUtc) }}</template>
          </ElTableColumn>
          <ElTableColumn :label="t('hostJobExecutions.columnCreatedAt')" min-width="160">
            <template #default="{ row }">{{ formatUtc(row.createdAtUtc) }}</template>
          </ElTableColumn>
          <!-- @vue-generic {HostJobExecution} -->
          <ElTableColumn
            fixed="right"
            :label="t('hostJobExecutions.columnActions')"
            :width="canCancel ? 145 : 98"
            align="center"
          >
            <template #default="{ row }">
              <ElButton link type="primary" data-testid="host-job-executions-detail" @click.stop="openDetail(row)">
                {{ t('hostJobExecutions.detailTitle') }}
              </ElButton>
              <ElButton
                v-if="canShowCancelAction(row)"
                link
                type="danger"
                :loading="cancellingId === row.id"
                data-testid="host-job-executions-cancel"
                @click.stop="cancelExecution(row)"
              >
                {{ cancelActionLabel(row.status) }}
              </ElButton>
            </template>
          </ElTableColumn>
        </ElTable>
        <ElPagination
          :current-page="page"
          :page-size="pageSize"
          :total="total"
          layout="total, prev, pager, next"
          class="art-table-pagination"
          @current-change="value => { page = value; loadExecutions(); }"
        />
      </div>
    </ElCard>

    <ElDrawer
      :model-value="detailOpen"
      @update:model-value="open => { if (!open) closeDetail() }"
      :title="t('hostJobExecutions.detailTitle')"
      size="min(560px, 100vw)"
      :append-to-body="true"
    >
      <div v-loading="detailLoading && !detail">
        <div v-if="detail" class="execution-links">
          <ElButton size="small" data-testid="job-copy-id" @click="copyReference(false)">{{ t('hostJobExecutions.copyId') }}</ElButton>
          <ElButton v-if="router" size="small" data-testid="job-copy-link" @click="copyReference(true)">{{ t('hostJobExecutions.copyLink') }}</ElButton>
          <ElButton v-if="router && canOpenSource('definition', detail.jobDefinitionId)" size="small" type="primary" plain
            data-testid="job-current-definition" :disabled="detailLoading"
            @click="router.push({ name: 'host-jobs', query: { definitionId: detail.jobDefinitionId } })">
            {{ t('hostJobExecutions.currentDefinition') }}
          </ElButton>
          <ElButton v-if="router && canOpenSource('schedule', detail.jobScheduleId)" size="small" type="primary" plain
            data-testid="job-current-schedule" :disabled="detailLoading"
            @click="router.push({ name: 'host-job-schedules', query: { scheduleId: detail.jobScheduleId } })">
            {{ t('hostJobExecutions.currentSchedule') }}
          </ElButton>
          <label v-if="copyFallback">{{ t('hostJobExecutions.manualCopy') }}
            <input readonly :value="copyFallback" data-testid="job-copy-fallback" @focus="($event.target as HTMLInputElement).select()" />
          </label>
        </div>
        <JobRefreshControl v-if="detailOpen && activeDetail && detail" :key="detail.chainRootId ?? detail.id"
          :auto="initialExecution?.id === restartKey || trackingId === restartKey" :busy="detailLoading || !!cancellingId"
          :failed="detailError" @refresh="openDetail(detail, true)" />
        <p v-if="detailError" role="alert">{{ t('hostJobs.refreshError') }}</p>
        <div v-if="detail?.chainRootId" class="chain-navigation" data-testid="job-chain-navigation">
          <strong>{{ t('hostJobs.chainPosition', { step: detail.chainStep!, count: detail.chainLength! }) }}</strong>
          <ElButton v-if="detail.chainSteps?.[detail.chainStep! - 2]?.executionId" :disabled="detailLoading" link type="primary"
            data-testid="job-chain-previous" @click="openDetail(detail, false, detail.chainStep! - 1)">{{ t('hostJobs.chainPrevious') }}</ElButton>
          <ElButton v-if="detail.chainSteps?.[detail.chainStep!]?.executionId" :disabled="detailLoading" link type="primary"
            data-testid="job-chain-next" @click="openDetail(detail, false, detail.chainStep! + 1)">{{ t('hostJobs.chainNext') }}</ElButton>
          <small v-if="detail.chainSteps?.some((step, index) => step.status === 'succeeded' && detail?.chainSteps?.[index + 1]?.status === 'skipped')">
            {{ t('hostJobs.chainBlocked') }}
          </small>
          <small v-else-if="detail.chainSteps?.some(step => step.status === 'failed' || step.status === 'cancelled')">{{ t('hostJobs.chainStopped') }}</small>
          <small v-else-if="detail.chainSteps?.at(-1)?.status === 'succeeded'" class="chain-complete">{{ t('hostJobs.chainDone') }}</small>
          <code translate="no">{{ detail.chainRootId }}</code>
          <JobChainProgress v-if="detail.chainSteps" :steps="detail.chainSteps" :selected="detail.chainStep!"
            :busy="detailLoading || !!cancellingId || restarting" :name-for="definitionName"
            @select="position => detail && openDetail(detail, false, position)" />
        </div>
        <p v-if="detail && isDispatchFailure(detail)" class="restart-hint">{{ t('hostJobExecutions.repairSchedule') }}</p>
        <section v-else-if="restartPlan" class="restart-actions">
          <template v-if="restartResult">
            <span>{{ t('hostJobExecutions.restartSubmitted') }}</span>
            <code translate="no">{{ restartResult.id }}</code>
            <ElButton type="primary" link data-testid="job-restart-view" :disabled="detailLoading"
              @click="trackRestart(restartResult)">{{ t('hostJobExecutions.viewRestart') }}</ElButton>
          </template>
          <span v-else-if="restartResult === null">{{ t('hostJobExecutions.restartUnknown') }}</span>
          <template v-else>
            <span>{{ t('hostJobExecutions.restartHint') }}</span>
            <ElButton type="primary" plain data-testid="job-restart" :loading="restarting"
              :disabled="detailLoading || !!cancellingId" @click="restartExecution">
              {{ detail?.chainRootId ? t('hostJobExecutions.restartFrom', { step: restartPlan.start }) : t('hostJobExecutions.restartTitle') }}
            </ElButton>
          </template>
        </section>
        <ol v-if="detail" class="run-timeline" data-testid="job-run-timeline" :aria-label="t('hostJobExecutions.timeline')">
          <li><span>{{ t('hostJobExecutions.created') }}</span><time :datetime="detail.createdAtUtc">{{ formatUtc(detail.createdAtUtc) }}</time></li>
          <li v-if="detail.startedAtUtc"><span>{{ t('hostJobExecutions.firstStarted') }}</span>
            <time :datetime="detail.startedAtUtc">{{ formatUtc(detail.startedAtUtc) }}</time></li>
          <li v-if="detail.status === 'pending' && detail.nextAttemptAtUtc" class="retry">
            <span>{{ t('hostJobExecutions.detailNextRetry') }}</span>
            <time :datetime="detail.nextAttemptAtUtc">{{ formatUtc(detail.nextAttemptAtUtc) }}</time>
          </li>
          <li v-if="detail.finishedAtUtc" :data-status="detail.status">
            <span>{{ statusLabel(detail.status) }}</span><time :datetime="detail.finishedAtUtc">{{ formatUtc(detail.finishedAtUtc) }}</time>
          </li>
        </ol>
        <details v-if="detail?.attempts?.length" :open="detail.attempts.length > 1" class="attempt-list" data-testid="job-attempts">
          <summary>{{ t('hostJobExecutions.attempts') }} · {{ detail.attempts.length }}</summary>
          <article v-for="attempt in detail.attempts" :key="attempt.number">
            <strong>#{{ attempt.number }} · {{ attempt.status === 'retry_scheduled' ? t('hostJobExecutions.rescheduled') : statusLabel(attempt.status) }}</strong>
            <span>{{ formatElapsed(attempt.startedAtUtc, attempt.finishedAtUtc) }}</span>
            <small>{{ formatUtc(attempt.startedAtUtc) }} → {{ formatUtc(attempt.finishedAtUtc) }}</small>
            <small v-if="attempt.nextAttemptAtUtc">{{ t('hostJobExecutions.waitRetry', { time: formatUtc(attempt.nextAttemptAtUtc) }) }}</small>
            <code v-if="attempt.errorCode" translate="no">{{ attempt.errorCode }}</code>
          </article>
        </details>
        <dl v-if="detail" class="host-job-executions-detail">
          <dt>{{ t('hostJobs.executionId') }}</dt><dd translate="no">{{ detail.id }}</dd>
          <dt>{{ t('hostJobs.definitionId') }}</dt><dd translate="no">{{ detail.jobDefinitionId }}</dd>
          <dt>{{ t('hostJobExecutions.detailStatus') }}</dt>
          <dd>{{ t(`hostJobExecutions.status.${detail.status}`) }}</dd>
          <dt>{{ t('hostJobExecutions.detailTriggerKind') }}</dt>
          <dd translate="no">{{ triggerLabel(detail.triggerKind) }}</dd>
          <dt>{{ t('hostJobExecutions.detailScheduleId') }}</dt>
          <dd translate="no">{{ detail.jobScheduleId ?? '—' }}</dd>
          <dt>{{ t('hostJobExecutions.detailScheduledFor') }}</dt>
          <dd>{{ formatUtc(detail.scheduledForUtc) }}</dd>
          <dt>{{ t(detail.attemptCount > 1 ? 'hostJobExecutions.totalElapsed' : 'hostJobExecutions.detailElapsed') }}</dt>
          <dd>{{ formatElapsed(detail.startedAtUtc, detail.finishedAtUtc) }}</dd>
          <dt>{{ t('hostJobExecutions.detailAttemptCount') }}</dt>
          <dd>{{ detail.attemptCount }}</dd>
          <dt>{{ t('hostJobExecutions.detailError') }}</dt>
          <dd>
            <span translate="no">{{ formatExecutionError(detail.status, detail.errorMessage) }}</span>
            <p v-if="detail.status === 'failed' && detail.errorMessage === 'jobs.http_write_replay_blocked'"
              data-testid="job-http-write-replay-blocked">{{ t('hostJobExecutions.httpWriteReplayBlocked') }}</p>
          </dd>
        </dl>
        <div v-if="detail && canShowCancelAction(detail)" class="host-job-executions-detail-actions">
          <ElButton
            type="danger"
            :loading="cancellingId === detail.id"
            data-testid="host-job-executions-detail-cancel"
            @click="cancelExecution(detail)"
          >
            {{ cancelActionLabel(detail.status) }}
          </ElButton>
        </div>
      </div>
    </ElDrawer>
  </section>
</template>

<style scoped>
.execution-heading, .execution-lookup, .execution-links { display: flex; align-items: center; gap: 8px; min-width: 0; }
.execution-heading { justify-content: space-between; flex-wrap: wrap; }
.execution-heading h1 { margin: 0; }
.execution-lookup { flex: 0 1 436px; max-width: 100%; }
.execution-links { margin-bottom: 12px; flex-wrap: wrap; }
.execution-links .el-button { margin-left: 0; }
.execution-links label { width: 100%; font-size: 13px; }
.execution-links input { width: 100%; min-height: 30px; box-sizing: border-box; color: inherit; background: var(--el-fill-color-light); border: 1px solid var(--el-border-color); }
.chain-navigation { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; margin-top: 12px; }
.chain-navigation small { color: var(--el-color-warning); }
.chain-navigation .chain-complete { color: var(--el-color-success); }
.chain-navigation code { flex-basis: 100%; overflow-wrap: anywhere; color: var(--el-text-color-secondary); }
.restart-actions, .restart-hint { margin: 14px 0 0; font-size: 13px; color: var(--el-text-color-regular); }
.restart-actions { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; padding: 12px; background: var(--el-fill-color-light); border-radius: 8px; }
.restart-actions code { overflow-wrap: anywhere; }
.restart-actions .el-button { margin-left: auto; }
:global(.job-restart-confirm ol) { max-height: 36vh; overflow-y: auto; padding-inline-start: 26px; margin: 10px 0 0; }
:global(.job-restart-confirm li) { overflow-wrap: anywhere; padding-block: 4px; }
:global(.job-restart-confirm small) { display: block; color: var(--el-text-color-secondary); }
.fixed-queue { margin-bottom: 12px; color: var(--el-text-color-regular); }
.fixed-window { margin-bottom: 12px; color: var(--el-color-danger); }
.history-overview { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 12px; font-size: 13px; }
.history-overview .job-refresh { margin-left: auto; }
.run-sequence { display: flex; gap: 3px; margin: 2px 0 6px; overflow-x: auto; }
.run-sequence button {
  flex: 1 0 14px; max-width: 64px; height: 28px; padding: 0; border: 0; cursor: pointer;
  background: transparent; color: var(--el-color-info);
}
.run-sequence button::before { content: ''; display: block; border-radius: 3px; background: currentColor; height: 12px; }
.run-sequence button:is(:hover, :focus-visible)::before { height: 20px; }
.run-timeline {
  list-style: none; margin: 16px 0; padding: 14px 18px; border-radius: 8px;
  background: var(--el-fill-color-light);
}
.run-timeline li { position: relative; display: flex; align-items: center; flex-wrap: wrap; gap: 4px 12px; padding-left: 20px; }
.run-timeline li + li { margin-top: 16px; }
.run-timeline li::before { content: ''; position: absolute; left: 0; width: 9px; height: 9px; border-radius: 50%; background: currentColor; }
.run-timeline li + li::after { content: ''; position: absolute; top: -16px; left: 4px; height: 16px; border-left: 1px solid var(--el-border-color); }
.run-timeline time { margin-left: auto; color: var(--el-text-color-regular); font-variant-numeric: tabular-nums; }
.run-sequence [data-status="succeeded"], .run-timeline [data-status="succeeded"] { color: var(--el-color-success); }
.run-sequence [data-status="failed"], .run-timeline [data-status="failed"] { color: var(--el-color-danger); }
.run-sequence [data-status="running"] { color: var(--el-color-primary); }
.run-sequence [data-status="cancelling"], .run-sequence .retry, .run-timeline .retry { color: var(--el-color-warning); }
.host-job-executions-filters {
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 155px), 1fr));
  align-items: end;
  margin-bottom: 0;
}

/* 日期控件的固有宽度不能覆盖同一行的操作按钮。 */
.host-job-executions-range {
  grid-template-columns: minmax(0, 1fr);
  grid-column: span 2;
}
.host-job-executions-range :deep(.el-date-editor) {
  min-width: 0;
  max-width: 100%;
}
/* 完整筛选栏在窄屏会换成多行，给表头、勾选行和分页留出空间，溢出时滚动整个历史页。 */
.host-job-executions-view { overflow-y: auto; }
.host-job-executions-view > .art-table-card { min-height: 400px; }
.execution-heading, .history-overview, .run-sequence { flex-shrink: 0; }
.history-filters { container-type: inline-size; flex-shrink: 0; }
@container (max-width: 400px) {
  .host-job-executions-range { grid-column: auto; }
}

.host-job-executions-filter-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 8px;
}

.host-job-executions-detail {
  display: grid;
  grid-template-columns: minmax(76px, 25%) minmax(0, 1fr);
  gap: 12px 16px;
}

.host-job-executions-filter-actions:has(.clear-records) { grid-column: span 2; }
.host-job-executions-filter-actions .el-button { margin: 0; }
@container (max-width: 400px) {
  .host-job-executions-filter-actions:has(.clear-records) { grid-column: auto; }
}
h1 { margin: 0 0 12px; font-size: 19px; }
.host-job-executions-detail dd { margin: 0; overflow-wrap: anywhere; }
.host-job-executions-detail dt {
  font-weight: 600;
}

.host-job-executions-detail-actions {
  margin-top: 16px;
}
.attempt-list summary { cursor: pointer; font-weight: 600; padding-block: 8px; }
.attempt-list article { display: grid; grid-template-columns: 1fr auto; gap: 6px; padding: 10px; border-bottom: 1px solid var(--el-border-color-lighter); }
.attempt-list small, .attempt-list code { grid-column: 1 / -1; color: var(--el-text-color-secondary); overflow-wrap: anywhere; }
</style>
