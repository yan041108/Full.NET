<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElCheckbox,
  ElDrawer,
  ElForm,
  ElFormItem,
  ElInput,
  ElInputNumber,
  ElOption,
  ElPagination,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import type {
  FullNetProblemDetails,
  HostJobDefinition,
  HostJobSchedule,
  HostJobSchedulePolicy,
  HostJobScheduleDefinitionOption
} from '@fullnet/client-contracts';
import type { MessageKey } from '@fullnet/admin-i18n';
import {
  isFullNetProblemDetails,
  isJobExcludedDate,
  MAX_JOB_EXCLUDED_DATES,
  JOB_MISFIRE_POLICIES,
  JOB_TRIGGER_KINDS
} from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import { useHostJobTarget } from '../jobs/useHostJobTarget';
import JobTargetBar from '../jobs/JobTargetBar.vue';
import { useHostManagement } from '../composables/useHostManagement';
import PermissionGate from '../components/PermissionGate.vue';
import {
  batchPauseHostJobSchedules,
  batchResumeHostJobSchedules,
  type ListHostJobSchedulesParams,
  createHostJobSchedule,
  deleteHostJobSchedule,
  listHostJobScheduleDefinitionOptions,
  getHostJobSchedule,
  listHostJobSchedules,
  pauseHostJobSchedule,
  previewHostJobScheduleCron,
  resetHostJobScheduleCounters,
  triggerHostJobSchedule,
  resumeHostJobSchedule,
  updateHostJobSchedule
} from '../api/host-job-schedules';

import { ArrowDown, ArrowUp, Promotion, CopyDocument, Timer, Plus, Refresh, RefreshLeft, VideoPlay, VideoPause, Delete, EditPen } from '@element-plus/icons-vue';
import ArtTableActionGroup from '../framework/art-design/components/ArtTableActionGroup.vue';
import { cronLengthLimit } from '../jobs/cronBuilder';
import JobCronBuilder from '../jobs/JobCronBuilder.vue';
import JobScheduleTimeInput from '../jobs/JobScheduleTimeInput.vue';
import { scheduleClock, useScheduleTimes } from '../jobs/scheduleTime';
import HostJobExecutionsView from './HostJobExecutionsView.vue';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';

const props = defineProps<{ definition?: HostJobDefinition; embedded?: boolean; startWithCreate?: boolean; inline?: boolean }>();
const IANA_TIME_ZONES = [
  'UTC',
  'America/New_York',
  'America/Chicago',
  'America/Denver',
  'America/Los_Angeles',
  'Europe/London',
  'Europe/Paris',
  'Asia/Shanghai',
  'Asia/Tokyo',
  'Australia/Sydney'
] as const;

const session = useSessionStore();
const { t, locale } = useAdminI18n();
const definitionOptions = ref<HostJobScheduleDefinitionOption[]>([]);
const successorIds = ref<string[]>([]);
const configuringChain = ref(false);
const availableSuccessors = computed(() => definitionOptions.value.filter(option =>
  option.id !== jobDefinitionId.value && !successorIds.value.includes(option.id)));
const chainChanged = computed(() => {
  const previous = editing.value?.successorIds ?? [];
  return previous.length !== successorIds.value.length || previous.some((id, index) => id !== successorIds.value[index]);
});

function successorName(id: string): string {
  const item = definitionOptions.value.find(option => option.id === id);
  return item ? item.displayName + ' · ' + item.jobKey : id;
}

function configureChain(): void {
  if (!canCreate.value || changing.value) return;
  configuringChain.value = true;
  // 从定义抽屉新建、或只调整计划时间时，无需提前请求整个可调度任务目录。
  if (!definitionOptions.value.length && !definitionsLoading.value) void loadDefinitions();
}

function appendSuccessor(id: string): void {
  if (successorIds.value.length < 9 && availableSuccessors.value.some(item => item.id === id)) {
    successorIds.value.push(id);
  }
}

function moveSuccessor(index: number, delta: number): void {
  const [id] = successorIds.value.splice(index, 1);
  if (id) successorIds.value.splice(index + delta, 0, id);
}
const definitionsLoading = ref(false);
const definitionsUnavailable = ref(false);
const schedules = ref<HostJobSchedule[]>([]);
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const filterSearch = ref('');
const filterState = ref<'all' | NonNullable<ListHostJobSchedulesParams['state']>>('all');
const filterTriggerKind = ref('');
let appliedFilters: Pick<ListHostJobSchedulesParams, 'search' | 'state' | 'triggerKind'> = {};
const jobDefinitionId = ref('');
const triggerKind = ref<string>(JOB_TRIGGER_KINDS.cron);
const cronExpression = ref('0 9 * * *');
const cronDraft = ref<string>();
const generating = computed(() => cronDraft.value !== undefined);
const previewExpression = computed(() => cronDraft.value ?? cronExpression.value.trim());
const cronTooLong = computed(() => !generating.value && cronExpression.value.trim().length > cronLengthLimit);
const { timeZoneId, local, planClock, once: oneTime, start: startTime, end: endTime,
  invalid: invalidTime, switchClock, reset: resetTimes } = useScheduleTimes();
const inputZone = computed(() => local.value ? timeZoneId.value : 'UTC');
const alternateTime = computed(() => ({
  alternateZone: local.value ? 'UTC' : timeZoneId.value,
  alternateClock: timeZoneId.value === 'UTC' ? undefined : local.value ? scheduleClock('UTC') : planClock.value
}));
const description = ref('');
const args = ref('');
const policy = ref<HostJobSchedulePolicy>({});
const excludedDateInput = ref('');
const excludedDates = computed(() => policy.value.excludedDates ?? []);
const calendarQuery = computed(() => excludedDates.value.join(','));
const canAddExcludedDate = computed(() => isJobExcludedDate(excludedDateInput.value) &&
  excludedDates.value.length < MAX_JOB_EXCLUDED_DATES && !excludedDates.value.includes(excludedDateInput.value));

function addExcludedDate() {
  if (!canAddExcludedDate.value || changing.value) return;
  policy.value.excludedDates = [...excludedDates.value, excludedDateInput.value].sort();
  excludedDateInput.value = '';
}

function removeExcludedDate(date: string) {
  if (changing.value) return;
  policy.value.excludedDates = excludedDates.value.filter(value => value !== date);
}
const canOverrideArgs = computed(() => session.can('jobs.definitions.update'));
const pingSelected = computed(() => (props.definition?.handlerKind
  ?? definitionOptions.value.find(option => option.id === jobDefinitionId.value)?.handlerKind) === 'ping');
const misfirePolicy = ref<string>(JOB_MISFIRE_POLICIES.skip);
const cronPreviewUtc = ref<string>();
const cronPreviewDescription = ref<string>();
const cronPreviewOccurrences = ref<string[]>([]);
const previewFailed = ref(false);
const cronPreviewLoading = ref(false);
const cronMacroPresets = ['@hourly', '@daily', '@weekly', '@monthly', '@yearly'] as const;
const cronDescriptionKeys = new Set<MessageKey>([
  'jobs.cron.macro.hourly',
  'jobs.cron.macro.daily',
  'jobs.cron.macro.weekly',
  'jobs.cron.macro.monthly',
  'jobs.cron.macro.yearly'
]);
const loading = ref(false);
const problem = ref<FullNetProblemDetails>();
const editing = ref<HostJobSchedule>();
const copySource = ref<HostJobSchedule>();
const startPaused = ref(false);
const timeSource = computed(() => editing.value ?? copySource.value);
const previewCount = computed(() => Math.min(5, policy.value.maxRuns == null
  ? 5 : policy.value.maxRuns - (editing.value?.numberOfRuns ?? 0)));
const editingId = computed(() => editing.value?.id);
const editConflict = ref(false);
const history = ref<HostJobSchedule>();
const canTrigger = computed(() => session.can('jobs.definitions.trigger'));
const submittedRun = ref<{ id: string; name: string }>();
const triggerRequests = new Map<string, string>();
const canReadExecutions = computed(() => session.can('jobs.executions.read'));
const canCreate = computed(() => session.can('jobs.schedules.create'));
const canUpdate = computed(() => session.can('jobs.schedules.update'));
const canPause = computed(() => session.can('jobs.schedules.pause'));
const canResume = computed(() => session.can('jobs.schedules.resume'));
const canReset = computed(() => session.can('jobs.schedules.reset'));
const canDelete = computed(() => session.can('jobs.schedules.delete'));
const showBatchActions = computed(() => targetId.value === undefined && (canPause.value || canResume.value));
const selectedSchedules = ref<HostJobSchedule[]>([]);
const selectable = computed(() => schedules.value.filter(item =>
  !item.completedAtUtc && (item.isEnabled ? canPause.value : canResume.value && !totalFailureLimitReached(item))
));
interface BatchFailure {
  id: string;
  definition: string;
  expression: string;
  version: number;
  code: string;
}
const batchReport = ref<{ pause: boolean; failures: BatchFailure[] }>();
const showReport = ref(false);

// 只从刷新后的可操作行重新选择。提交时的版本号仅供对照，不能用于重试。
const reportRows = computed(() => {
  const report = batchReport.value;
  if (!report) return [];
  const currentPage = new Map(schedules.value.map(item => [item.id, item]));
  return report.failures.map(failure => {
    const current = currentPage.get(failure.id);
    const reached = current && !current.completedAtUtc && current.isEnabled !== report.pause;
    const retry = current && !reached && !current.completedAtUtc &&
      failure.code === 'jobs.schedule_concurrency_conflict' && selectable.value.includes(current)
      ? current : undefined;
    return { ...failure, current, reached, retry };
  });
});
const retryable = computed(() => reportRows.value.flatMap(row => row.retry ? [row.retry] : []));

function selectFailed(): void {
  if (busy.value || !retryable.value.length) return;
  selectedSchedules.value = [...retryable.value];
  showReport.value = false;
}

function failureReason(code: string): string {
  switch (code) {
    case 'jobs.schedule_concurrency_conflict': return t('hostJobSchedules.changed');
    case 'jobs.schedule_not_found': return t('hostJobSchedules.removed');
    case 'jobs.schedule_validation_failed': return t('hostJobSchedules.checkSchedule');
    case 'jobs.definition_disabled': return t('hostJobs.noSchedule');
    default: return t('hostJobSchedules.operationFailed');
  }
}

function totalFailureLimitReached(item: HostJobSchedule): boolean {
  return !item.isEnabled && !item.completedAtUtc && item.policy?.maxTotalFailures != null &&
    item.numberOfErrors >= item.policy.maxTotalFailures;
}

function consecutiveFailureLimitReached(item: HostJobSchedule): boolean {
  return !item.isEnabled && !item.completedAtUtc && item.policy?.maxConsecutiveFailures != null &&
    (item.failureStreak ?? 0) >= item.policy.maxConsecutiveFailures;
}

const creating = ref(false);
const showForm = computed(() => editingId.value ? canUpdate.value : creating.value && canCreate.value);
const { tableMainRef, tableHeight, syncTableLayout } = useArtPagedTableInCard(loading);
watch(showForm, visible => { if (!visible) void syncTableLayout(); });

function startCreate(): void {
  if (busy.value || !canCreate.value || props.definition?.isEnabled === false) return;
  cancelEdit();
  creating.value = true;
  if (!props.definition) void loadDefinitions();
}
const isCron = computed(() => triggerKind.value === JOB_TRIGGER_KINDS.cron);
// 限次补跑沿用 fire_once 的存储值，只有周期计划才发送次数覆盖。
const catchUpMode = 'catch_up';
const activeMisfirePolicy = computed({
  get: () => isCron.value ? misfirePolicy.value : JOB_MISFIRE_POLICIES.fireOnce,
  set: (value: string) => {
    if (!isCron.value) return;
    misfirePolicy.value = value;
    if (value === catchUpMode) policy.value.maxCatchUpRuns ??= 3;
  }
});
const misfirePolicyLabel = computed(() => ({
  [catchUpMode]: t('hostJobSchedules.misfireCatchUp'),
  [JOB_MISFIRE_POLICIES.skip]: t('hostJobSchedules.misfireSkip'),
  [JOB_MISFIRE_POLICIES.fireOnce]: t('hostJobSchedules.misfireFireOnce')
}));

const { canRead, invalidate, changing, begin, beginList, change, confirmation, confirmChange } = useHostManagement(
  'jobs.schedules.read', resetView, reload, error => {
    problem.value = toProblem(error);
    if (editing.value && problem.value.code === 'jobs.schedule_concurrency_conflict') editConflict.value = true;
  }
);
// 从已创建的任务进入时直接绑定服务端返回的 ID，不能用目录第一项替代。
onMounted(() => {
  if (props.startWithCreate && props.definition?.isEnabled && canRead.value && canCreate.value) {
    jobDefinitionId.value = props.definition.id;
    creating.value = true;
  }
});
const busy = computed(() => loading.value || changing.value || !!confirmation.value);
const { targetId, clearTarget } = useHostJobTarget(
  'scheduleId', canRead, invalidate, load, !!(props.definition || props.embedded || props.inline)
);
let listRequest: ReturnType<typeof begin>;
let definitionsRequest: ReturnType<typeof begin>;
let previewRequest: ReturnType<typeof begin>;

function resetView(): void {
  triggerRequests.clear();
  submittedRun.value = undefined;
  batchReport.value = undefined;
  showReport.value = false;
  history.value = undefined;
  loading.value = false;
  problem.value = undefined;
  schedules.value = [];
  selectedSchedules.value = [];
  definitionOptions.value = [];
  definitionsLoading.value = definitionsUnavailable.value = false;
  appliedFilters = {};
  page.value = 1;
  total.value = 0;
  filterSearch.value = '';
  filterState.value = 'all';
  filterTriggerKind.value = '';
  cancelEdit();
}

// 创建所需的定义目录独立于计划列表。目录慢或不可用时，已有计划仍可按权限维护。
async function loadDefinitions(): Promise<void> {
  const request = begin('jobs.schedules.create');
  if (!request) return;
  definitionsRequest?.cancel();
  definitionsRequest = request;
  definitionsLoading.value = true;
  definitionsUnavailable.value = false;
  try {
    const options = await listHostJobScheduleDefinitionOptions(request.signal);
    if (!request.current()) return;
    definitionOptions.value = options;
    if (!props.definition && !editing.value && !copySource.value && !options.some(option => option.id === jobDefinitionId.value)) {
      jobDefinitionId.value = options[0]?.id ?? '';
    }
  } catch {
    if (!request.current()) return;
    definitionsUnavailable.value = true;
    definitionOptions.value = [];
    if (!props.definition && !editing.value && !copySource.value) jobDefinitionId.value = '';
  } finally {
    if (request.current()) definitionsLoading.value = false;
    request.finish();
  }
}

function reload(): Promise<void> {
  return load();
}

async function load(): Promise<void> {
  const request = beginList();
  if (!request) return;
  listRequest?.cancel();
  listRequest = request;
  loading.value = true;
  problem.value = undefined;
  selectedSchedules.value = [];
  try {
    if (targetId.value === '') return;
    const result = targetId.value
      ? { items: [await getHostJobSchedule(targetId.value, request.signal)], page: 1, pageSize: pageSize.value, total: 1 }
      : await listHostJobSchedules({
          page: page.value, pageSize: pageSize.value, ...appliedFilters, jobDefinitionId: props.definition?.id
        }, request.signal);
    if (!request.current()) return;
    schedules.value = result.items;
    total.value = result.total;
    pageSize.value = result.pageSize;
    page.value = result.page;
    const latest = result.items.find(item => item.id === editingId.value);
    if (latest && latest.version !== editing.value?.version) editConflict.value = true;
    const lastPage = Math.max(1, Math.ceil(result.total / result.pageSize));
    if (page.value > lastPage) {
      page.value = lastPage;
      await load();
    }
  } catch (error: unknown) {
    if (!request.current()) return;
    schedules.value = [];
    total.value = 0;
    const failure = toProblem(error, 'hostJobSchedules.loadFailed');
    problem.value = targetId.value && failure.status === 404
      ? { ...failure, title: t('hostJobs.sourceUnavailable') } : failure;
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

// 翻页、写入和冲突读回只使用已提交的筛选条件，保留输入中的草稿。
function applyFilters(): void {
  if (busy.value) return;
  appliedFilters = {
    search: filterSearch.value.trim() || undefined,
    state: filterState.value === 'all' ? undefined : filterState.value,
    triggerKind: filterTriggerKind.value || undefined
  };
  onPageChange(1);
}

function onPageChange(nextPage: number): void {
  if (busy.value) return;
  page.value = nextPage;
  void load();
}

function clearPreview(): void {
  previewFailed.value = false;
  previewRequest?.cancel();
  previewRequest = undefined;
  cronPreviewLoading.value = false;
  cronPreviewUtc.value = undefined;
  cronPreviewDescription.value = undefined;
  cronPreviewOccurrences.value = [];
}

// 切换触发方式、退出表单时丢弃未应用的草稿，避免下次打开仍锁定输入框。
watch([isCron, showForm], ([cron, visible]) => {
  if (!cron || !visible) cronDraft.value = undefined;
  // 不让已隐藏的一次性输入阻止保存 Cron 计划。
  if (cron && oneTime.invalid) oneTime.reset();
});

// 预览接口只接受创建权限。编辑权限本身不能授权预览。
watch([previewExpression, timeZoneId, triggerKind, showForm, canRead, canCreate, () => startTime.utc, () => endTime.utc, invalidTime, previewCount, calendarQuery], async () => {
  clearPreview();
  const expression = previewExpression.value;
  const zone = timeZoneId.value.trim();
  if (!showForm.value || !isCron.value || !expression || cronTooLong.value || !zone) return;
  if (invalidTime.value || previewCount.value < 1) return;
  const request = begin('jobs.schedules.create');
  if (!request) return;
  previewRequest = request;
  cronPreviewLoading.value = true;
  try {
    const preview = await previewHostJobScheduleCron(expression, zone, request.signal, {
      startTime: startTime.utc ?? undefined,
      endTime: endTime.utc ?? undefined,
      occurrenceCount: previewCount.value,
      ...(calendarQuery.value && { excludedDates: calendarQuery.value })
    });
    if (!request.current()) return;
    cronPreviewUtc.value = preview.nextExecutionAtUtc;
    cronPreviewDescription.value = preview.humanDescription;
    cronPreviewOccurrences.value = preview.nextOccurrencesUtc;
  } catch {
    if (request.current()) previewFailed.value = true;
  } finally {
    if (request.current()) cronPreviewLoading.value = false;
    request.finish();
  }
});

// 服务器负责计算调度时刻。浏览器不认识 Windows 时区时仍明确展示 UTC。
const previewZone = computed(() => {
  if (!timeZoneId.value.trim() || timeZoneId.value === 'UTC') return undefined;
  try {
    return new Intl.DateTimeFormat(locale.value, {
      timeZone: timeZoneId.value.trim(), dateStyle: 'short', timeStyle: 'medium'
    });
  } catch {
    return undefined;
  }
});

function formatCronDescription(description: string): string {
  return cronDescriptionKeys.has(description as MessageKey)
    ? t(description as MessageKey)
    : description;
}

function startEdit(item: HostJobSchedule): void {
  if (busy.value || !canUpdate.value || item.completedAtUtc || editing.value) return;
  // 编辑版本与表单一起固定，翻页和刷新均不能替换提交版本。
  editing.value = { ...item };
  fillForm(item);
}

function canCopy(item: HostJobSchedule): boolean {
  return canCreate.value && props.definition?.isEnabled !== false && (!item.args || canOverrideArgs.value);
}

function copySchedule(item: HostJobSchedule): void {
  if (busy.value || showForm.value || !canCopy(item)) return;
  cancelEdit();
  // 复制仅预填新建表单，锁定首步定义，避免把参数带到另一个处理器。
  copySource.value = { ...item };
  creating.value = true;
  startPaused.value = true;
  fillForm(item);
  if (item.oneTimeAtUtc && Date.parse(item.oneTimeAtUtc) <= Date.now()) oneTime.reset();
  if (successorIds.value.length) configureChain();
}

function fillForm(item: HostJobSchedule): void {
  successorIds.value = [...(item.successorIds ?? [])];
  configuringChain.value = false;
  problem.value = undefined;
  jobDefinitionId.value = item.jobDefinitionId;
  triggerKind.value = item.triggerKind;
  cronExpression.value = item.cronExpression ?? '';
  resetTimes(item);
  description.value = item.description ?? '';
  args.value = item.args ?? '';
  policy.value = { ...item.policy };
  excludedDateInput.value = '';
  misfirePolicy.value = item.policy?.maxCatchUpRuns != null ? catchUpMode : item.misfirePolicy;
}

function cancelEdit(): void {
  editing.value = undefined;
  copySource.value = undefined;
  startPaused.value = false;
  successorIds.value = [];
  configuringChain.value = false;
  editConflict.value = false;
  creating.value = false;
  jobDefinitionId.value = props.definition?.id ?? definitionOptions.value[0]?.id ?? '';
  problem.value = undefined;
  triggerKind.value = JOB_TRIGGER_KINDS.cron;
  cronExpression.value = '0 9 * * *';
  resetTimes();
  description.value = '';
  args.value = '';
  policy.value = {};
  excludedDateInput.value = '';
  misfirePolicy.value = JOB_MISFIRE_POLICIES.skip;
  clearPreview();
}

function submitSchedule(): void {
  if (!showForm.value || invalidTime.value || (isCron.value && (generating.value || cronTooLong.value))) return;
  const item = editing.value;
  if (busy.value || editConflict.value || (!item && (definitionsLoading.value || !jobDefinitionId.value))) return;
  if (successorIds.value.includes(jobDefinitionId.value) || (chainChanged.value && !canCreate.value)) {
    problem.value = { status: 400, code: 'client.schedule_chain_invalid', title: t('hostJobSchedules.invalidChain') };
    return;
  }
  if (!timeZoneId.value.trim() || (isCron.value && !cronExpression.value.trim())) {
    problem.value = { status: 400, code: 'client.schedule_fields_required', title: t('hostJobs.missingFields') };
    return;
  }
  const original = timeSource.value;
  const once = isCron.value ? null : oneTime.utc;
  const start = startTime.utc;
  const end = endTime.utc;
  if (!isCron.value && !once) {
    problem.value = { status: 400, code: 'client.schedule_time_required', title: t('hostJobSchedules.timeRequired') };
    return;
  }
  // 两个未编辑的时间可能仅小数秒不同，保留原值交由服务端按完整精度验证。
  if (start && end && (start !== original?.startTime || end !== original?.endTime) && Date.parse(start) >= Date.parse(end)) {
    problem.value = { status: 400, code: 'client.schedule_window_invalid', title: t('hostJobSchedules.windowInvalid') };
    return;
  }
  if (isCron.value && policy.value.maxRuns != null && policy.value.maxRuns <= (item?.numberOfRuns ?? 0)) {
    problem.value = { status: 400, code: 'client.schedule_limit', title: t('hostJobSchedules.limitError') };
    return;
  }
  if (description.value.trim().length > 500 || description.value.includes('\0')) {
    problem.value = { status: 400, code: 'client.schedule_description_invalid', title: t('hostJobSchedules.descriptionInvalid') };
    return;
  }
  const failures = item?.numberOfErrors ?? 0;
  if (isCron.value && policy.value.maxTotalFailures != null && policy.value.maxTotalFailures <= failures) {
    problem.value = { status: 400, code: 'client.schedule_total_failures',
      title: t('hostJobSchedules.totalFailureError', { count: failures }) };
    return;
  }
  const catchUp = activeMisfirePolicy.value === catchUpMode;
  const limit = policy.value.maxCatchUpRuns;
  if (catchUp && (limit == null || !Number.isInteger(limit) || limit < 2 || limit > 10)) {
    problem.value = { status: 400, code: 'client.schedule_catch_up_invalid', title: t('hostJobSchedules.catchUpRange') };
    return;
  }
  const timeout = policy.value.executionTimeoutSeconds;
  if (timeout != null && (!Number.isInteger(timeout) || timeout < 1 || timeout > 86400)) {
    problem.value = { status: 400, code: 'client.schedule_timeout_invalid', title: t('hostJobs.policyRange') };
    return;
  }
  if (pingSelected.value && args.value.trim()) {
    problem.value = { status: 400, code: 'client.schedule_args_unsupported', title: t('hostJobSchedules.argsHelp') };
    return;
  }
  if (args.value.trim().length > 500) {
    problem.value = { status: 400, code: 'client.schedule_args_too_long', title: t('hostJobSchedules.argsHelp') };
    return;
  }
  problem.value = undefined;
  change({
    permission: item ? 'jobs.schedules.update' : 'jobs.schedules.create',
    async write(signal) {
      const overrides: HostJobSchedulePolicy = {
        maxCatchUpRuns: catchUp ? limit : undefined,
        excludedDates: isCron.value && excludedDates.value.length ? [...excludedDates.value] : undefined,
        maxRuns: isCron.value ? policy.value.maxRuns : undefined,
        maxTotalFailures: isCron.value ? policy.value.maxTotalFailures : undefined,
        maxConsecutiveFailures: isCron.value ? policy.value.maxConsecutiveFailures : undefined,
        runOnStart: isCron.value && !!policy.value.runOnStart,
        executionTimeoutSeconds: policy.value.executionTimeoutSeconds,
        retryCount: policy.value.retryCount,
        retryDelaySeconds: policy.value.retryCount === 0 ? undefined : policy.value.retryDelaySeconds
      };
      const fields = {
        triggerKind: triggerKind.value,
        timeZoneId: timeZoneId.value.trim(),
        misfirePolicy: catchUp ? JOB_MISFIRE_POLICIES.fireOnce : activeMisfirePolicy.value,
        cronExpression: isCron.value ? cronExpression.value.trim() : null,
        oneTimeAtUtc: once,
        startTime: start,
        endTime: end,
        description: description.value.trim() || null,
        args: args.value.trim() || null,
        successorIds: chainChanged.value ? [...successorIds.value] : undefined,
        policy: Object.values(overrides).some(value => value != null && value !== false) ? overrides : undefined
      };
      if (item) {
        await updateHostJobSchedule(item.id, { ...fields, version: item.version }, signal);
        return t('hostJobSchedules.updateSuccess');
      }
      await createHostJobSchedule({
        ...fields, jobDefinitionId: jobDefinitionId.value, startPaused: startPaused.value || undefined
      }, signal);
      return t('hostJobSchedules.createSuccess');
    },
    success: cancelEdit
  });
}

function toggleEnabled(item: HostJobSchedule): void {
  if (busy.value || editing.value || item.completedAtUtc || totalFailureLimitReached(item)) return;
  change({
    permission: item.isEnabled ? 'jobs.schedules.pause' : 'jobs.schedules.resume',
    async write(signal) {
      const update = item.isEnabled ? pauseHostJobSchedule : resumeHostJobSchedule;
      await update(item.id, item.version, signal);
      return t(item.isEnabled ? 'hostJobSchedules.pauseSuccess' : 'hostJobSchedules.resumeSuccess');
    }
  });
}

function isScheduleSelected(item: HostJobSchedule): boolean {
  return selectedSchedules.value.some(entry => entry.id === item.id);
}

function toggleScheduleSelection(item: HostJobSchedule, checked: boolean): void {
  if (checked) {
    if (!isScheduleSelected(item)) {
      selectedSchedules.value = [...selectedSchedules.value, item];
    }
    return;
  }
  selectedSchedules.value = selectedSchedules.value.filter(entry => entry.id !== item.id);
}

function batchChange(pause: boolean): void {
  if (busy.value || editing.value) return;
  // 混选时只发送需要改变状态的计划，保留选中时的版本以识别并发更新。
  const submitted = selectedSchedules.value.filter(item => !item.completedAtUtc && !totalFailureLimitReached(item) && item.isEnabled === pause);
  const items = submitted.map(item => ({ scheduleId: item.id, version: item.version }));
  let failures: BatchFailure[] = [];
  if (!items.length) return;
  change({
    permission: pause ? 'jobs.schedules.pause' : 'jobs.schedules.resume',
    async write(signal) {
      const update = pause ? batchPauseHostJobSchedules : batchResumeHostJobSchedules;
      const result = await update(items, signal);
      const summary = t(pause ? 'hostJobSchedules.batchPauseSummary' : 'hostJobSchedules.batchResumeSummary', {
        succeeded: result.succeededCount, total: result.results.length
      });
      const byId = new Map(submitted.map(item => [item.id.toLowerCase(), item]));
      failures = result.results.filter(entry => !entry.succeeded).map(entry => {
        // 接口已核对响应 ID 集合。只保留标识和错误码，不展示原始服务端消息或参数。
        const original = byId.get(entry.scheduleId.toLowerCase())!;
        return {
          id: original.id, version: original.version, definition: original.jobDefinitionDisplayName,
          expression: scheduleLabel(original), code: entry.errorCode!
        };
      });
      const failed = failures.length;
      if (!failed) return summary;
      return {
        type: result.succeededCount ? 'warning' : 'error',
        message: t('hostJobSchedules.batchFailures', { summary, failed })
      } as const;
    },
    success() {
      // 只有请求仍属于当前 Host 会话时才发布操作结果。
      showReport.value = false;
      batchReport.value = failures.length ? { pause, failures } : undefined;
    }
  });
}

function runSchedule(item: HostJobSchedule): void {
  if (!canTrigger.value || busy.value || showForm.value || !item.isEnabled || item.completedAtUtc) return;
  const key = item.id + '/' + item.version;
  const name = item.jobDefinitionDisplayName + ' · ' + scheduleLabel(item);
  change({
    permission: 'jobs.definitions.trigger',
    confirm: {
      title: t('hostJobSchedules.runNow'),
      message: t('hostJobSchedules.runConfirm', { name, steps: 1 + (item.successorIds?.length ?? 0) })
    },
    async write(signal) {
      // 断线时保留同一计划版本的请求标识，明确收到成功回执后才能发起下一次执行。
      const requestId = triggerRequests.get(key) ?? crypto.randomUUID();
      triggerRequests.set(key, requestId);
      submittedRun.value = undefined;
      const run = await triggerHostJobSchedule(item, requestId, signal);
      signal.throwIfAborted();
      triggerRequests.delete(key);
      submittedRun.value = { id: run.id, name };
      return t('hostJobSchedules.runQueued');
    }
  });
}

function canResetCounters(item: HostJobSchedule): boolean {
  return canReset.value && !item.isEnabled && item.triggerKind === JOB_TRIGGER_KINDS.cron &&
    (!!item.completedAtUtc || item.numberOfRuns > 0 || item.numberOfErrors > 0 || (item.failureStreak ?? 0) > 0);
}

function resetCounters(item: HostJobSchedule): void {
  if (busy.value || editing.value || !canResetCounters(item)) return;
  change({
    permission: 'jobs.schedules.reset',
    confirm: {
      title: t('hostJobSchedules.reset'),
      message: t('hostJobSchedules.confirmReset', {
        name: item.jobDefinitionDisplayName, id: item.id, expression: scheduleLabel(item),
        runs: item.numberOfRuns, errors: item.numberOfErrors, streak: item.failureStreak ?? 0
      })
    },
    async write(signal) {
      await resetHostJobScheduleCounters(item.id, item.version, signal);
      return t('hostJobSchedules.resetSuccess');
    }
  });
}

function deleteSchedule(item: HostJobSchedule): void {
  if (busy.value || editing.value) return;
  change({
    permission: 'jobs.schedules.delete',
    confirm: { title: t('hostJobSchedules.delete'), message: t('hostJobSchedules.confirmDelete', { name: item.jobDefinitionDisplayName, plan: scheduleLabel(item), id: item.id }) },
    async write(signal) {
      await deleteHostJobSchedule(item.id, item.version, signal);
      return t('hostJobSchedules.deleteSuccess');
    }
  });
}

function scheduleLabel(item: HostJobSchedule): string {
  return [item.description, scheduleExpression(item)].filter(Boolean).join(' · ');
}

function scheduleExpression(item: HostJobSchedule): string {
  return item.triggerKind === JOB_TRIGGER_KINDS.cron
    ? item.cronExpression ?? '—'
    : formatUtc(item.oneTimeAtUtc);
}

function formatUtc(value: string | null | undefined): string {
  if (!value || !Number.isFinite(Date.parse(value))) {
    return '—';
  }
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'short',
    timeStyle: 'medium',
    timeZone: 'UTC'
  }).format(new Date(value)) + ' UTC';
}

function toProblem(
  error: unknown,
  fallbackKey: 'hostJobSchedules.loadFailed' | 'hostJobSchedules.operationFailed' = 'hostJobSchedules.operationFailed'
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
</script>

<template>
  <section v-if="canRead" class="host-job-schedules-view art-page-stack art-full-height" :class="{ inline }" :aria-busy="loading">
    <h1 v-if="!embedded" data-route-heading tabindex="-1">{{ t('hostJobSchedules.title') }}</h1>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <div v-if="submittedRun && canReadExecutions" class="schedule-run" role="status" data-testid="schedule-run-result">
      <span translate="no">{{ submittedRun.name }}</span>
      <code translate="no">{{ submittedRun.id }}</code>
      <a :href="'#/jobs/host-executions?executionId=' + encodeURIComponent(submittedRun.id)">
        {{ t('hostJobExecutions.viewRestart') }}
      </a>
      <ElButton link @click="submittedRun = undefined">{{ t('hostJobs.dismiss') }}</ElButton>
    </div>

    <ElCard v-if="showForm" class="art-card schedule-editor" shadow="never">
      <template #header>
        <h2>{{ editingId ? t('hostJobSchedules.editTitle') : t(copySource ? 'hostJobSchedules.copy' : 'hostJobSchedules.createTitle') }}</h2>
        <span v-if="timeSource || definition" translate="no">{{ timeSource?.jobDefinitionDisplayName ?? definition?.displayName }} · {{ timeSource?.jobDefinitionJobKey ?? definition?.jobKey }}</span>
      </template>
      <p v-if="editConflict" class="art-inline-alert" role="alert">{{ t('management.editConflict') }}</p>
      <div v-if="!definition && !timeSource && !definitionsLoading && !definitionOptions.length" class="art-inline-alert"
        data-testid="host-job-schedules-definitions-status" role="status">
        <span>{{ t(definitionsUnavailable ? 'hostJobSchedules.definitionsFailed' : 'hostJobSchedules.definitionsEmpty') }}</span>
        <ElButton :disabled="changing" @click="loadDefinitions">{{ t('common.refresh') }}</ElButton>
      </div>
      <ElForm label-position="top" class="schedule-fields" :class="{ generating }" @submit.prevent="submitSchedule">
        <ElFormItem v-if="!definition && !timeSource" class="span-all" required :label="t('hostJobSchedules.fieldDefinition')">
          <ElSelect
            v-model="jobDefinitionId" filterable
            :loading="definitionsLoading"
            :disabled="changing || definitionsLoading || !definitionOptions.length"
            data-testid="host-job-schedules-definition"
          >
            <ElOption
              v-for="item in definitionOptions"
              :key="item.id"
              :label="`${item.displayName} · ${item.jobKey} · ${item.handlerKind}`"
              :value="item.id"
              :disabled="successorIds.includes(item.id)"
            />
          </ElSelect>
        </ElFormItem>
        <ElFormItem required :label="t('hostJobSchedules.fieldTriggerKind')">
          <ElSelect v-model="triggerKind" :disabled="changing" data-testid="host-job-schedules-trigger-kind">
            <ElOption :label="t('hostJobSchedules.triggerCron')" :value="JOB_TRIGGER_KINDS.cron" />
            <ElOption :label="t('hostJobSchedules.triggerOneTime')" :value="JOB_TRIGGER_KINDS.oneTime" />
          </ElSelect>
        </ElFormItem>
        <ElFormItem required :label="t('hostJobSchedules.fieldTimeZone')">
          <ElSelect :model-value="timeZoneId" filterable allow-create default-first-option
            :disabled="changing || invalidTime" data-testid="host-job-schedules-time-zone"
            @update:model-value="zone => switchClock(zone, local)">
            <ElOption
              v-for="zone in IANA_TIME_ZONES"
              :key="zone"
              :label="zone"
              :value="zone"
            />
          </ElSelect>
          <template v-if="timeZoneId && timeZoneId !== 'UTC'">
            <ElCheckbox v-if="planClock" :model-value="local" :disabled="changing || invalidTime"
              data-testid="host-job-schedules-local-time" @update:model-value="value => switchClock(timeZoneId, !!value)">
              {{ t('hostJobSchedules.usePlanTime') }}
            </ElCheckbox>
            <small class="art-muted">{{ t(!planClock ? 'hostJobSchedules.utcFallback' : invalidTime
              ? 'hostJobSchedules.fixTime' : 'hostJobSchedules.keepInstant') }}</small>
          </template>
        </ElFormItem>
        <ElFormItem v-if="isCron" class="cron-field span-all" required :label="t('hostJobSchedules.fieldCron')">
          <div class="cron-inputs">
            <ElSelect
              :model-value="''"
              :placeholder="t('hostJobSchedules.cronMacroPlaceholder')"
              :disabled="changing || generating"
              :aria-label="t('hostJobSchedules.cronMacroPlaceholder')"
              @change="value => { if (value) cronExpression = String(value); }"
            >
              <ElOption
                v-for="macro in cronMacroPresets"
                :key="macro"
                :label="formatCronDescription('jobs.cron.macro.' + macro.slice(1)) + ' · ' + macro"
                :value="macro"
              />
            </ElSelect>
            <ElInput :aria-label="t('hostJobSchedules.fieldCron')" v-model="cronExpression" :disabled="changing || generating" data-testid="host-job-schedules-cron" />
          </div>
          <small v-if="cronTooLong" role="alert">{{ t('hostJobs.cronTooLong') }}</small>
          <small v-else class="art-muted">{{ t('hostJobSchedules.cronHelp') }}</small>
          <JobCronBuilder :expression="cronExpression" :zone="timeZoneId" :disabled="changing"
            @draft="cronDraft = $event" @apply="cronExpression = $event" />
          <small
            v-if="cronPreviewDescription && cronPreviewDescription !== 'jobs.cron.custom'"
            class="art-muted"
            translate="no"
          >
            {{ formatCronDescription(cronPreviewDescription) }}
          </small>
          <div v-if="canCreate && previewExpression && !cronTooLong && !invalidTime" class="cron-preview" aria-live="polite"
            :data-testid="cronPreviewUtc ? 'host-job-schedules-cron-preview' : undefined">
            <strong>{{ generating ? t('hostJobs.draftPreview') : t('hostJobs.preview') }}</strong>
            <small>{{ t('hostJobs.previewRule') }}</small>
            <span v-if="previewCount < 1">{{ t('hostJobSchedules.limitError') }}</span>
            <span v-else-if="cronPreviewLoading">{{ t('hostJobSchedules.cronPreviewLoading') }}</span>
            <span v-else-if="previewFailed">{{ t('hostJobs.cronUnavailable') }}</span>
            <template v-else-if="cronPreviewUtc">
              <time v-for="instant in (cronPreviewOccurrences.length ? cronPreviewOccurrences : [cronPreviewUtc])"
                :key="instant" :datetime="instant" translate="no">
                <b v-if="previewZone">{{ previewZone.format(Date.parse(instant)) }} · {{ timeZoneId }}</b>
                {{ formatUtc(instant) }}
              </time>
            </template>
          </div>
        </ElFormItem>
        <ElFormItem v-else required :label="t('hostJobSchedules.fieldOneTimeAt', { zone: inputZone })">
          <JobScheduleTimeInput :field="oneTime" :disabled="changing" v-bind="alternateTime"
            test-id="host-job-schedules-one-time" />
        </ElFormItem>
        <ElFormItem :required="isCron" :label="t('hostJobSchedules.fieldMisfirePolicy')">
          <ElSelect v-model="activeMisfirePolicy" :disabled="changing || !isCron" data-testid="host-job-schedules-misfire">
            <ElOption
              :label="misfirePolicyLabel[JOB_MISFIRE_POLICIES.skip]"
              :value="JOB_MISFIRE_POLICIES.skip"
            />
            <ElOption
              :label="misfirePolicyLabel[JOB_MISFIRE_POLICIES.fireOnce]"
              :value="JOB_MISFIRE_POLICIES.fireOnce"
            />
            <ElOption v-if="isCron" :label="misfirePolicyLabel[catchUpMode]" :value="catchUpMode" />
          </ElSelect>
        </ElFormItem>
        <ElFormItem v-if="activeMisfirePolicy === catchUpMode" required :label="t('hostJobSchedules.maxCatchUpRuns')">
          <ElInputNumber v-model="policy.maxCatchUpRuns" :disabled="changing" :min="2" :max="10" :precision="0"
            data-testid="host-job-schedules-catch-up-limit" />
          <small>{{ t('hostJobSchedules.catchUpHint') }}</small>
        </ElFormItem>
        <ElFormItem :label="t('hostJobSchedules.fieldStartTime', { zone: inputZone })">
          <JobScheduleTimeInput :field="startTime" :disabled="changing" v-bind="alternateTime"
            test-id="host-job-schedules-start-time" />
        </ElFormItem>
        <ElFormItem :label="t('hostJobSchedules.fieldEndTime', { zone: inputZone })">
          <JobScheduleTimeInput :field="endTime" :disabled="changing" v-bind="alternateTime"
            test-id="host-job-schedules-end-time" />
        </ElFormItem>
        <ElFormItem v-if="isCron" class="span-all" :label="t('hostJobSchedules.excludedDates')">
          <div class="schedule-calendar">
            <div class="schedule-calendar-entry">
              <input v-model="excludedDateInput" type="date" :aria-label="t('hostJobSchedules.excludedDates')"
                :disabled="changing || excludedDates.length >= MAX_JOB_EXCLUDED_DATES" data-testid="job-excluded-date-input"
                @keydown.enter.prevent="addExcludedDate" />
              <ElButton :disabled="changing || !canAddExcludedDate" data-testid="job-excluded-date-add" @click="addExcludedDate">
                {{ t('hostJobSchedules.addExcludedDate') }}
              </ElButton>
            </div>
            <small>{{ t('hostJobSchedules.excludedDatesHint', { count: MAX_JOB_EXCLUDED_DATES }) }}</small>
            <div v-if="excludedDates.length" class="schedule-calendar-dates">
              <ElTag v-for="date in excludedDates" :key="date" :closable="!changing" @close="removeExcludedDate(date)"
                data-testid="job-excluded-date" translate="no">{{ date }}</ElTag>
            </div>
          </div>
        </ElFormItem>
        <section v-if="canCreate || successorIds.length" class="span-all schedule-chain">
          <div class="chain-heading">
            <strong>{{ t('hostJobSchedules.successors') }}</strong>
            <ElButton v-if="canCreate && !configuringChain" link type="primary" :disabled="changing || !jobDefinitionId"
              data-testid="schedule-chain-configure" @click="configureChain">{{ t('hostJobSchedules.configureChain') }}</ElButton>
          </div>
          <small>{{ t('hostJobSchedules.chainHint') }}</small>
          <template v-if="configuringChain && canCreate">
            <ElSelect :model-value="''" filterable :placeholder="t('hostJobs.chainChoose')" :aria-label="t('hostJobs.chainChoose')"
              data-testid="schedule-chain-add" :disabled="changing || successorIds.length >= 9" :loading="definitionsLoading"
              @change="appendSuccessor">
              <ElOption v-for="job in availableSuccessors" :key="job.id" :label="successorName(job.id)" :value="job.id" />
            </ElSelect>
            <ElButton v-if="definitionsUnavailable" link type="warning" @click="loadDefinitions">{{ t('hostJobs.refreshError') }}</ElButton>
          </template>
          <ol v-if="successorIds.length" start="2">
            <li v-for="(id, index) in successorIds" :key="id" data-testid="schedule-chain-step">
              <b>{{ index + 2 }}</b>
              <span translate="no">{{ successorName(id) }}</span>
              <template v-if="configuringChain && canCreate">
                <ElButton :icon="ArrowUp" :disabled="changing || !index" :aria-label="t('hostJobs.chainUp')" @click="moveSuccessor(index, -1)" />
                <ElButton :icon="ArrowDown" :disabled="changing || index === successorIds.length - 1" :aria-label="t('hostJobs.chainDown')" @click="moveSuccessor(index, 1)" />
                <ElButton :icon="Delete" :disabled="changing" :aria-label="t('hostJobs.chainRemove')" @click="successorIds.splice(index, 1)" />
              </template>
            </li>
          </ol>
          <small v-else-if="chainChanged">{{ t('hostJobSchedules.detachChain') }}</small>
        </section>
        <section class="span-all policy-editor">
          <template v-if="!editingId">
            <ElCheckbox v-model="startPaused" :disabled="changing" data-testid="schedule-start-paused">
              {{ t('hostJobSchedules.startPaused') }}
            </ElCheckbox>
            <small v-if="startPaused">{{ t('hostJobSchedules.pausedHint') }}</small>
          </template>
          <strong>{{ t('hostJobSchedules.policy') }}</strong>
          <div class="policy-grid">
            <template v-if="isCron">
              <ElFormItem :label="t('hostJobSchedules.maxRuns')">
                <ElInputNumber v-model="policy.maxRuns" :disabled="changing" :min="1" :max="2147483647" :precision="0"
                  :placeholder="t('hostJobSchedules.unlimited')" controls-position="right" data-testid="schedule-max-runs" />
              </ElFormItem>
              <ElFormItem :label="t('hostJobSchedules.maxFailures')">
                <ElInputNumber v-model="policy.maxConsecutiveFailures" :disabled="changing" :min="1" :max="2147483647" :precision="0"
                  :placeholder="t('hostJobSchedules.unlimited')" controls-position="right" data-testid="schedule-max-failures" />
              </ElFormItem>
              <ElFormItem :label="t('hostJobSchedules.maxTotalFailures')">
                <ElInputNumber v-model="policy.maxTotalFailures" :disabled="changing" :min="1" :max="2147483647" :precision="0"
                  :placeholder="t('hostJobSchedules.unlimited')" controls-position="right" data-testid="schedule-max-total-failures" />
              </ElFormItem>
            </template>
            <ElFormItem :label="t('hostJobs.executionTimeout')">
              <ElInputNumber v-model="policy.executionTimeoutSeconds" :disabled="changing" :min="1" :max="86400" :precision="0"
                :placeholder="t('hostJobSchedules.inherit')" controls-position="right" data-testid="schedule-timeout" />
            </ElFormItem>
            <ElFormItem :label="t('hostJobSchedules.retries')">
              <ElInputNumber v-model="policy.retryCount" :disabled="changing" :min="0" :max="9" :precision="0"
                :placeholder="t('hostJobSchedules.inherit')" controls-position="right" data-testid="schedule-retries" />
            </ElFormItem>
            <ElFormItem :label="t('hostJobSchedules.delay')">
              <ElInputNumber v-model="policy.retryDelaySeconds" :disabled="changing || policy.retryCount === 0"
                :min="1" :max="86400" :precision="0" :placeholder="t('hostJobSchedules.inherit')" controls-position="right"
                data-testid="schedule-retry-delay" />
            </ElFormItem>
          </div>
          <ElCheckbox v-if="isCron" v-model="policy.runOnStart" :disabled="changing" data-testid="schedule-on-start">
            {{ t('hostJobSchedules.runOnStart') }}
          </ElCheckbox>
          <small>{{ t('hostJobSchedules.policyHint') }}</small>
          <small v-if="isCron && policy.maxTotalFailures != null">{{ t('hostJobSchedules.totalFailureHint') }}</small>
          <small v-if="policy.executionTimeoutSeconds != null">{{ t('hostJobs.timeoutRule') }}</small>
          <small v-if="isCron && policy.runOnStart">{{ t('hostJobSchedules.startupHint') }}</small>
        </section>
        <ElFormItem class="span-all" :label="t('hostJobSchedules.fieldDescription')">
          <ElInput v-model="description" type="textarea" :rows="2" :maxlength="500" show-word-limit
            :disabled="changing" :placeholder="t('hostJobSchedules.descriptionHelp')" data-testid="schedule-description" />
        </ElFormItem>
        <ElFormItem class="span-all" :label="t('hostJobSchedules.fieldArgs')">
          <ElInput
            v-model="args"
            type="textarea"
            :rows="2"
            :disabled="changing || !canOverrideArgs || (pingSelected && !args)"
            data-testid="host-job-schedules-args"
          />
          <small class="art-muted">{{ t('hostJobSchedules.argsHelp') }}</small>
        </ElFormItem>
        <div class="art-form-actions span-all">
          <ElButton :disabled="busy" @click="cancelEdit">{{ t('hostJobSchedules.cancel') }}</ElButton>
          <ElButton type="primary" native-type="submit" data-testid="host-job-schedules-submit"
            :disabled="busy || editConflict || invalidTime || (isCron && (generating || cronTooLong)) || (!editingId && (definitionsLoading || !jobDefinitionId))" :loading="changing">
            {{ editingId ? t('hostJobSchedules.save') : t('hostJobSchedules.create') }}
          </ElButton>
        </div>
      </ElForm>
    </ElCard>

    <ElCard v-show="!showForm" class="art-table-card" shadow="never">
      <JobTargetBar v-if="targetId !== undefined" :id="targetId" schedule :busy="changing" @clear="clearTarget" />
      <form v-else-if="!definition" class="art-form-grid art-filter-row" @submit.prevent="applyFilters">
        <label>
          <span>{{ t('hostJobSchedules.filterSearch') }}</span>
          <ElInput
            v-model="filterSearch"
            :disabled="busy"
            data-testid="host-job-schedules-filter-search"
          />
        </label>
        <label>
          <span>{{ t('hostJobSchedules.filterStatus') }}</span>
          <ElSelect
            v-model="filterState"
            :disabled="busy"
            data-testid="host-job-schedules-filter-status"
          >
            <ElOption :label="t('hostJobSchedules.filterStatusAll')" value="all" />
            <ElOption :label="t('hostJobSchedules.statusEnabled')" value="enabled" />
            <ElOption :label="t('hostJobSchedules.statusPaused')" value="paused" />
            <ElOption :label="t('hostJobSchedules.limitReached')" value="failure_limit" />
            <ElOption :label="t('hostJobs.done')" value="completed" />
          </ElSelect>
        </label>
        <label>
          <span>{{ t('hostJobSchedules.filterTriggerKind') }}</span>
          <ElSelect
            v-model="filterTriggerKind" :empty-values="[null, undefined]"
            :disabled="busy"
            data-testid="host-job-schedules-filter-trigger"
          >
            <ElOption :label="t('hostJobSchedules.filterTriggerAll')" value="" />
            <ElOption :label="t('hostJobSchedules.triggerCron')" :value="JOB_TRIGGER_KINDS.cron" />
            <ElOption :label="t('hostJobSchedules.triggerOneTime')" :value="JOB_TRIGGER_KINDS.oneTime" />
          </ElSelect>
        </label>
        <div class="art-form-actions">
          <ElButton type="primary" native-type="submit" :disabled="busy" data-testid="host-job-schedules-apply-filters">
            {{ t('hostJobSchedules.applyFilters') }}
          </ElButton>
        </div>
      </form>

      <div class="schedule-toolbar">
        <ElButton v-if="targetId === undefined && canCreate && (!definition || definition.isEnabled)" :icon="Plus" type="primary"
          data-testid="host-job-schedules-create" :disabled="busy" @click="startCreate">{{ t('hostJobSchedules.createTitle') }}</ElButton>
        <span v-if="canCreate && definition && !definition.isEnabled">{{ t('hostJobs.noSchedule') }}</span>
        <template v-if="showBatchActions && schedules.length">
          <PermissionGate code="jobs.schedules.pause">
            <ElButton
              type="warning"
              :disabled="!selectedSchedules.some(item => item.isEnabled) || busy"
              data-testid="host-job-schedules-batch-pause"
              @click="batchChange(true)"
            >
              {{ t('hostJobSchedules.batchPause') }}
            </ElButton>
          </PermissionGate>
          <PermissionGate code="jobs.schedules.resume">
            <ElButton
              type="primary"
              :disabled="!selectedSchedules.some(item => !item.isEnabled) || busy"
              data-testid="host-job-schedules-batch-resume"
              @click="batchChange(false)"
            >
              {{ t('hostJobSchedules.batchResume') }}
            </ElButton>
          </PermissionGate>
        </template>
        <ElButton v-if="batchReport" type="warning" plain :disabled="busy" data-testid="schedule-batch-report"
          @click="showReport = true">
          {{ t('hostJobSchedules.failureDetails', { count: batchReport.failures.length }) }}
        </ElButton>
        <ElButton :icon="Refresh" circle :aria-label="t('common.refresh')" :title="t('common.refresh')" :disabled="busy" @click="load" />
      </div>
      <div ref="tableMainRef" class="art-crud-table-main">
        <ElTable v-loading="loading" class="host-job-schedules-list" :height="inline ? undefined : tableHeight" :max-height="inline ? 230 : undefined" :data="schedules"
          row-key="id" :empty-text="t('hostJobSchedules.emptyList')">
          <!-- @vue-generic {HostJobSchedule} -->
          <ElTableColumn v-if="showBatchActions" width="38" align="center">
            <template #header>
              <ElCheckbox :aria-label="t('hostJobs.selectAll')" :disabled="busy || !selectable.length"
                :model-value="!!selectable.length && selectedSchedules.length === selectable.length"
                :indeterminate="!!selectedSchedules.length && selectedSchedules.length < selectable.length"
                @change="checked => selectedSchedules = checked ? [...selectable] : []" />
            </template>
            <template #default="{ row }">
              <ElCheckbox v-if="selectable.includes(row)" :model-value="isScheduleSelected(row)" :disabled="busy"
                data-testid="host-job-schedules-select" :aria-label="row.jobDefinitionDisplayName"
                @change="checked => toggleScheduleSelection(row, checked === true)" />
            </template>
          </ElTableColumn>
          <ElTableColumn type="expand" width="36">
            <template #default="{ row }">
              <dl class="schedule-meta">
                <div v-if="row.description" class="schedule-description"><dt>{{ t('hostJobSchedules.fieldDescription') }}</dt><dd translate="no">{{ row.description }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.fieldMisfirePolicy') }}</dt>
                  <dd>{{ row.policy?.maxCatchUpRuns != null
                    ? t('hostJobSchedules.catchUpSummary', { count: row.policy.maxCatchUpRuns })
                    : misfirePolicyLabel[row.misfirePolicy as keyof typeof misfirePolicyLabel] }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.columnStartTime') }}</dt><dd>{{ formatUtc(row.startTime) }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.columnEndTime') }}</dt><dd>{{ formatUtc(row.endTime) }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.columnArgs') }}</dt><dd translate="no">{{ row.args || '—' }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.maxRuns') }}</dt><dd>{{ row.numberOfRuns }} / {{ row.policy?.maxRuns ?? '∞' }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.maxTotalFailures') }}</dt><dd>{{ row.numberOfErrors }} / {{ row.policy?.maxTotalFailures ?? '∞' }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.maxFailures') }}</dt><dd>{{ row.failureStreak ?? 0 }} / {{ row.policy?.maxConsecutiveFailures ?? '∞' }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.retries') }}</dt><dd>{{ row.policy?.retryCount ?? t('hostJobSchedules.inherit') }}</dd></div>
                <div><dt>{{ t('hostJobSchedules.delay') }}</dt><dd>{{ row.policy?.retryDelaySeconds ?? t('hostJobSchedules.inherit') }}</dd></div>
                <div><dt>{{ t('hostJobs.executionTimeout') }}</dt><dd>{{ row.policy?.executionTimeoutSeconds ?? t('hostJobSchedules.inherit') }}</dd></div>
                <div v-if="row.policy?.excludedDates?.length"><dt>{{ t('hostJobSchedules.excludedDates') }}</dt>
                  <dd translate="no">{{ row.policy.excludedDates.join(' · ') }}</dd>
                </div>
                <div v-if="row.policy?.runOnStart"><dt>{{ t('hostJobSchedules.runOnStart') }}</dt><dd>{{ t('hostJobSchedules.statusEnabled') }}</dd></div>
                <div v-if="row.successorIds?.length"><dt>{{ t('hostJobSchedules.successors') }}</dt>
                  <dd v-for="(id, index) in row.successorIds" :key="id" translate="no">{{ Number(index) + 2 }} · {{ successorName(id) }}</dd>
                </div>
              </dl>
            </template>
          </ElTableColumn>
          <ElTableColumn v-if="!definition" :label="t('hostJobSchedules.fieldDefinition')" min-width="140" show-overflow-tooltip>
            <template #default="{ row }">
              <strong data-testid="host-job-schedules-definition-label">{{ row.jobDefinitionDisplayName }}</strong>
              <code translate="no">{{ row.jobDefinitionJobKey }}</code>
            </template>
          </ElTableColumn>
          <!-- @vue-generic {HostJobSchedule} -->
          <ElTableColumn :label="t('hostJobSchedules.columnExpression')" min-width="148" show-overflow-tooltip>
            <template #default="{ row }">
              <span v-if="row.description" class="schedule-note" data-testid="schedule-description-text" translate="no">{{ row.description }}</span>
              <strong translate="no">{{ scheduleExpression(row) }}</strong>
              <small>{{ row.triggerKind === 'cron' ? t('hostJobSchedules.triggerCron') : t('hostJobSchedules.triggerOneTime') }} · {{ row.timeZoneId }}</small>
              <ElTag v-if="row.successorIds?.length" size="small" data-testid="schedule-chain-count">
                {{ t('hostJobSchedules.chainCount', { count: row.successorIds.length + 1 }) }}
              </ElTag>
            </template>
          </ElTableColumn>
          <!-- @vue-generic {HostJobSchedule} -->
          <ElTableColumn :label="t('hostJobSchedules.filterStatus')" width="124" align="center">
            <template #default="{ row }">
              <template v-if="totalFailureLimitReached(row)">
                <ElTag type="danger" data-testid="schedule-total-failure-limit">{{ t('hostJobSchedules.totalFailureReached') }}</ElTag>
                <small>{{ row.numberOfErrors }} / {{ row.policy?.maxTotalFailures }}</small>
              </template>
              <template v-else-if="consecutiveFailureLimitReached(row)">
                <ElTag type="danger" data-testid="schedule-failure-limit">{{ t('hostJobSchedules.limitReached') }}</ElTag>
                <small>{{ row.failureStreak }} / {{ row.policy?.maxConsecutiveFailures }}</small>
              </template>
              <ElTag v-else :type="row.completedAtUtc ? 'info' : row.isEnabled ? 'success' : 'warning'">
                {{ t(row.completedAtUtc ? 'hostJobs.done' : row.isEnabled ? 'hostJobSchedules.statusEnabled' : 'hostJobSchedules.statusPaused') }}
              </ElTag>
            </template>
          </ElTableColumn>
          <!-- @vue-generic {HostJobSchedule} -->
          <ElTableColumn min-width="194" :label="t('hostJobSchedules.columnNextRun')">
            <template #default="{ row }">
              <template v-if="row.isEnabled && !row.completedAtUtc">{{ formatUtc(row.nextExecutionAtUtc) }}</template>
              <template v-else-if="row.completedAtUtc">{{ formatUtc(row.completedAtUtc) }} · {{ t('hostJobs.done') }}</template>
              <template v-else-if="totalFailureLimitReached(row)">{{ t('hostJobSchedules.totalFailureAction') }}</template>
              <template v-else>{{ t('hostJobSchedules.awaitResume') }}</template>
              <small>{{ t('hostJobSchedules.columnLastRun') }} · {{ formatUtc(row.lastExecutionAtUtc) }}</small>
            </template>
          </ElTableColumn>
          <ElTableColumn width="116" align="center" :label="t('hostJobs.runsErrors')">
            <template #default="{ row }">
              {{ row.numberOfRuns }} / <b :class="{ errors: row.numberOfErrors }">{{ row.numberOfErrors }}</b>
            </template>
          </ElTableColumn>
          <!-- @vue-generic {HostJobSchedule} -->
          <ElTableColumn v-if="canCreate || canUpdate || showBatchActions || canReset || canDelete || canReadExecutions || canTrigger"
            :label="t('users.columnActions')" :width="(canReadExecutions ? 164 : 128) + (canCreate ? 36 : 0) + (canReset ? 36 : 0)" align="center" fixed="right">
            <template #default="{ row }">
              <ArtTableActionGroup>
                <ElButton v-if="canReadExecutions" :icon="Timer" text bg circle type="primary"
                  :aria-label="t('hostJobs.viewRecords')" :title="t('hostJobs.viewRecords')"
                  data-testid="host-job-schedules-records" @click="history = row" />
                <ElButton v-if="canTrigger && row.isEnabled && !row.completedAtUtc" :icon="Promotion" text bg circle type="primary"
                  :disabled="busy || showForm" :title="t('hostJobSchedules.runNow')" :aria-label="t('hostJobSchedules.runNow')"
                  data-testid="host-job-schedules-trigger" @click="runSchedule(row)" />
                <ElButton v-if="canUpdate && !row.completedAtUtc" :icon="EditPen" :disabled="busy" text bg circle type="primary"
                  :aria-label="t('hostJobSchedules.edit')" :title="t('hostJobSchedules.edit')" data-testid="host-job-schedules-edit" @click="startEdit(row)" />
                <ElButton v-if="!row.completedAtUtc && row.isEnabled && canPause" :icon="VideoPause" :disabled="busy" text bg circle type="warning"
                  :aria-label="t('hostJobSchedules.pause')" :title="t('hostJobSchedules.pause')" data-testid="host-job-schedules-pause" @click="toggleEnabled(row)" />
                <ElButton v-if="!row.completedAtUtc && !row.isEnabled && canResume && !totalFailureLimitReached(row)" :icon="VideoPlay" :disabled="busy" text bg circle type="success"
                  :aria-label="t('hostJobSchedules.resume')" :title="t('hostJobSchedules.resume')" data-testid="host-job-schedules-resume" @click="toggleEnabled(row)" />
                <ElButton v-if="canResetCounters(row)" :icon="RefreshLeft" :disabled="busy || !!editing" text bg circle type="warning"
                  :aria-label="t('hostJobSchedules.reset')" :title="t('hostJobSchedules.reset')"
                  data-testid="host-job-schedules-reset" @click="resetCounters(row)" />
                <ElButton v-if="canCopy(row)" :icon="CopyDocument" :disabled="busy || showForm" text bg circle type="primary"
                  :aria-label="t('hostJobSchedules.copy')" :title="t('hostJobSchedules.copy')" data-testid="host-job-schedules-copy" @click="copySchedule(row)" />
                <ElButton v-if="canDelete" :icon="Delete" :disabled="busy" text bg circle type="danger"
                  :aria-label="t('hostJobSchedules.delete')" :title="t('hostJobSchedules.delete')" data-testid="host-job-schedules-delete" @click="deleteSchedule(row)" />
              </ArtTableActionGroup>
            </template>
          </ElTableColumn>
        </ElTable>
        <ElPagination v-if="targetId === undefined && (!inline || total > pageSize)"
          class="art-table-pagination"
          background
          layout="prev, pager, next, total"
          :disabled="busy"
          :current-page="page"
          :page-size="pageSize"
          :total="total"
          data-testid="host-job-schedules-pagination"
          @current-change="onPageChange"
        />
      </div>
    </ElCard>
    <ElDrawer v-if="batchReport" v-model="showReport" append-to-body destroy-on-close size="min(520px, 100vw)"
      :title="t(batchReport.pause ? 'hostJobSchedules.batchPause' : 'hostJobSchedules.batchResume')">
      <section data-testid="schedule-batch-details" class="batch-report">
        <strong>{{ t('hostJobSchedules.failureDetails', { count: reportRows.length }) }}</strong>
        <p>{{ t('hostJobSchedules.reviewHint') }}</p>
        <article v-for="row in reportRows" :key="row.id" data-testid="schedule-failure-item">
          <strong translate="no">{{ row.definition }} · {{ row.expression }}</strong>
          <code translate="no">{{ row.id }} · v{{ row.version }}</code>
          <span>{{ failureReason(row.code) }}</span>
          <code translate="no">{{ row.code }}</code>
          <div v-if="row.current">
            <ElTag :type="row.reached ? 'success' : row.retry ? 'warning' : 'info'">
              {{ t(row.current.completedAtUtc ? 'hostJobs.done' : row.reached ? 'hostJobSchedules.alreadyChanged'
                : row.retry ? 'hostJobSchedules.readyToRetry' : 'hostJobSchedules.needsReview') }}
            </ElTag>
            <span translate="no"> v{{ row.current.version }} · {{ scheduleLabel(row.current) }}</span>
          </div>
          <span v-else>{{ t('hostJobSchedules.notOnPage') }}</span>
        </article>
      </section>
      <template #footer>
        <ElButton :disabled="busy" data-testid="schedule-report-dismiss" @click="showReport = false; batchReport = undefined">
          {{ t('hostJobSchedules.dismissReport') }}
        </ElButton>
        <ElButton v-if="retryable.length" :disabled="busy" type="primary" data-testid="schedule-reselect" @click="selectFailed">
          {{ t('hostJobSchedules.reselect', { count: retryable.length }) }}
        </ElButton>
      </template>
    </ElDrawer>
    <ElDrawer v-if="canReadExecutions" :model-value="!!history" size="min(1040px, 100vw)" append-to-body
      :title="history ? [t('hostJobs.viewRecords'), history.jobDefinitionDisplayName, scheduleLabel(history)].join(' · ') : ''"
      destroy-on-close @update:model-value="history = undefined">
      <HostJobExecutionsView v-if="history" embedded :schedule="history" />
    </ElDrawer>
    <ArtFormDialog
      v-if="confirmation?.confirm"
      :open="true"
      :title="confirmation.confirm.title"
      :confirm-label="confirmation.confirm.title"
      :cancel-label="t('users.cancel')"
      width="min(460px, calc(100vw - 32px))"
      @update:open="confirmation = undefined"
      @confirm="confirmChange"
    >
      {{ confirmation.confirm.message }}
    </ArtFormDialog>
  </section>
</template>

<style scoped>
.schedule-run { display: flex; flex-wrap: wrap; align-items: center; gap: 6px 12px; padding: 10px 14px;
  background: var(--el-color-primary-light-9); border-radius: 8px; overflow-wrap: anywhere; font-size: 13px; }
.schedule-run a { color: var(--el-color-primary); }
.schedule-note { display: block; overflow: hidden; white-space: nowrap; text-overflow: ellipsis; }
.schedule-meta .schedule-description { flex: 1 0 100%; min-width: 0; }
.schedule-description dd { white-space: pre-wrap; overflow-wrap: anywhere; }
.batch-report { overflow-wrap: anywhere; }
.batch-report article { display: grid; gap: 6px; padding: 16px 0; border-top: 1px solid var(--el-border-color-lighter); }
.batch-report code, .batch-report p { font-size: 13px; color: var(--el-text-color-secondary); }
.batch-report p { line-height: 1.65; }
.schedule-chain { display: grid; min-width: 0; gap: 8px; padding: 12px; border-radius: 8px; background: var(--el-fill-color-light); }
.schedule-chain small { color: var(--el-text-color-secondary); line-height: 1.5; }
.schedule-chain ol { margin: 0; padding: 0; }
.chain-heading, .schedule-chain li { display: flex; align-items: center; gap: 8px; }
.schedule-chain li + li { margin-top: 6px; }
.schedule-chain li span { flex: 1; overflow-wrap: anywhere; min-width: 0; }
.schedule-chain li b { color: var(--el-color-primary); }
.schedule-chain li .el-button { margin: 0; padding: 8px; }
.host-job-schedules-view { min-width: 0; }
.host-job-schedules-view.inline { height: auto; padding: 0 12px 12px; background: var(--el-fill-color-lighter); }
.inline .art-table-card { flex: none; }
.inline .schedule-editor { max-height: 420px; }
.inline .schedule-toolbar { margin-bottom: 6px; }
h1, h2 { margin: 0; font-size: 19px; }
.schedule-editor { overflow: auto; margin-top: 12px; }
.schedule-fields:not(.generating) .art-form-actions { position: sticky; bottom: 0; padding: 10px 0; background: var(--el-bg-color); z-index: 2; }
.host-job-schedules-list :deep(.cell) { padding-inline: 6px; }
.host-job-schedules-list :deep(.el-table__header th) { background: var(--el-fill-color-light); }
.schedule-fields, .art-filter-row { display: grid; gap: 16px; align-items: start; grid-template-columns: repeat(2, minmax(0, 1fr)); }
.schedule-fields { max-width: 920px; margin: 0 auto; }
.art-filter-row { grid-template-columns: 2fr 1fr 1fr auto; align-items: end; margin: 0 0 16px; }
.schedule-fields :deep(.el-form-item) { min-width: 0; margin: 0; }
.cron-field :deep(.el-form-item__content) { display: grid; gap: 6px; grid-template-columns: minmax(0, 1fr); line-height: 1.6; }
.art-filter-row > label { display: grid; gap: 6px; min-width: 0; grid-template-columns: minmax(0, 1fr); }
.span-all { grid-column: 1 / -1; }
.cron-inputs { display: grid; grid-template-columns: 1fr 2fr; gap: 8px; }
.cron-preview { display: flex; gap: 8px 18px; flex-wrap: wrap; padding: 12px; background: var(--el-fill-color-light); border-radius: 8px; font-size: 13px; }
.cron-preview time { display: grid; font-variant-numeric: tabular-nums; }
.schedule-toolbar { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 12px; }
.schedule-toolbar .el-button, .host-job-schedules-list :deep(.el-button) { margin: 0; }
.schedule-toolbar .is-circle { margin-left: auto; }
.schedule-meta { display: flex; flex-wrap: wrap; gap: 24px; margin: 0; padding: 10px 24px; }
.schedule-meta dd { margin: 4px 0; overflow-wrap: anywhere; }
.host-job-schedules-list :is(small, code), .schedule-meta dt { display: block; color: var(--el-text-color-secondary); font-size: 12px; }
.errors { color: var(--el-color-danger); }
@media (max-width: 760px) {
  .art-filter-row { grid-template-columns: 1fr 1fr; }
  .host-job-schedules-list :deep(.el-table-fixed-column--right) { position: static !important; }
  .schedule-fields, .cron-inputs { grid-template-columns: minmax(0, 1fr); }
}
.policy-editor { display: grid; gap: 8px; padding: 14px; border-radius: 8px; background: var(--el-fill-color-light); }
.policy-editor small { color: var(--el-text-color-secondary); line-height: 1.55; }
.policy-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 170px), 1fr)); gap: 12px; }
.policy-grid :deep(.el-form-item) { margin: 0; }
.policy-grid :deep(.el-input-number) { width: 100%; }
.schedule-calendar { display: grid; gap: 6px; width: 100%; min-width: 0; }
.schedule-calendar-entry, .schedule-calendar-dates { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.schedule-calendar-entry input {
  width: min(180px, 100%);
  min-height: 32px;
  padding-inline: 8px;
  border: 1px solid var(--el-border-color);
  border-radius: var(--el-border-radius-base);
  color: var(--el-text-color-regular);
  background: var(--el-fill-color-blank);
}
</style>
