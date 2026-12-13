<script setup lang="ts">
import { computed, ref, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElCheckbox,
  ElInput,
  ElOption,
  ElPagination,
  ElSelect,
  ElTag
} from 'element-plus';
import type {
  FullNetProblemDetails,
  HostJobSchedule,
  HostJobScheduleDefinitionOption
} from '@fullnet/client-contracts';
import type { MessageKey } from '@fullnet/admin-i18n';
import {
  isFullNetProblemDetails,
  JOB_MISFIRE_POLICIES,
  JOB_TRIGGER_KINDS
} from '@fullnet/client-contracts';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import { useHostManagement } from '../composables/useHostManagement';
import PermissionGate from '../components/PermissionGate.vue';
import {
  batchPauseHostJobSchedules,
  batchResumeHostJobSchedules,
  type ListHostJobSchedulesParams,
  createHostJobSchedule,
  deleteHostJobSchedule,
  listHostJobScheduleDefinitionOptions,
  listHostJobSchedules,
  pauseHostJobSchedule,
  previewHostJobScheduleCron,
  resumeHostJobSchedule,
  updateHostJobSchedule
} from '../api/host-job-schedules';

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
const definitionsLoading = ref(false);
const definitionsUnavailable = ref(false);
const schedules = ref<HostJobSchedule[]>([]);
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const filterSearch = ref('');
const filterEnabled = ref<'all' | 'enabled' | 'paused'>('all');
const filterTriggerKind = ref('');
let appliedFilters: Pick<ListHostJobSchedulesParams, 'search' | 'isEnabled' | 'triggerKind'> = {};
const jobDefinitionId = ref('');
const triggerKind = ref<string>(JOB_TRIGGER_KINDS.cron);
const cronExpression = ref('0 9 * * *');
const timeZoneId = ref('UTC');
const oneTimeAtUtc = ref('');
const startTime = ref('');
const endTime = ref('');
const args = ref('');
const misfirePolicy = ref<string>(JOB_MISFIRE_POLICIES.skip);
const cronPreviewUtc = ref<string>();
const cronPreviewDescription = ref<string>();
const cronPreviewOccurrences = ref<string[]>([]);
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
const editingId = computed(() => editing.value?.id);
const editConflict = ref(false);
const canCreate = computed(() => session.can('jobs.schedules.create'));
const canUpdate = computed(() => session.can('jobs.schedules.update'));
const canPause = computed(() => session.can('jobs.schedules.pause'));
const canResume = computed(() => session.can('jobs.schedules.resume'));
const canDelete = computed(() => session.can('jobs.schedules.delete'));
const showBatchActions = computed(() => canPause.value || canResume.value);
const selectedSchedules = ref<HostJobSchedule[]>([]);
const hasSelectedSchedules = computed(() => selectedSchedules.value.length > 0);
const showForm = computed(() =>
  editingId.value ? canUpdate.value : canCreate.value
);
const isCron = computed(() => triggerKind.value === JOB_TRIGGER_KINDS.cron);
// 一次性触发器仅允许补跑一次。切回 Cron 时保留原来的策略选择。
const activeMisfirePolicy = computed({
  get: () => isCron.value ? misfirePolicy.value : JOB_MISFIRE_POLICIES.fireOnce,
  set: (value: string) => { if (isCron.value) misfirePolicy.value = value; }
});
const misfirePolicyLabel = computed(() => ({
  [JOB_MISFIRE_POLICIES.skip]: t('hostJobSchedules.misfireSkip'),
  [JOB_MISFIRE_POLICIES.fireOnce]: t('hostJobSchedules.misfireFireOnce')
}));

const { canRead, changing, begin, beginList, change, confirmation, confirmChange } = useHostManagement(
  'jobs.schedules.read', resetView, reload, error => {
    problem.value = toProblem(error);
    if (editing.value && problem.value.code === 'jobs.schedule_concurrency_conflict') editConflict.value = true;
  }
);
const busy = computed(() => loading.value || changing.value || !!confirmation.value);
let listRequest: ReturnType<typeof begin>;
let definitionsRequest: ReturnType<typeof begin>;
let previewRequest: ReturnType<typeof begin>;

function resetView(): void {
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
  filterEnabled.value = 'all';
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
    if (!editing.value && !options.some(option => option.id === jobDefinitionId.value)) {
      jobDefinitionId.value = options[0]?.id ?? '';
    }
  } catch {
    if (!request.current()) return;
    definitionsUnavailable.value = true;
    definitionOptions.value = [];
    if (!editing.value) jobDefinitionId.value = '';
  } finally {
    if (request.current()) definitionsLoading.value = false;
    request.finish();
  }
}

function reload(): Promise<void> {
  void loadDefinitions();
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
    const result = await listHostJobSchedules({
      page: page.value, pageSize: pageSize.value, ...appliedFilters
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
    problem.value = toProblem(error, 'hostJobSchedules.loadFailed');
  } finally {
    if (request.current()) loading.value = false;
    request.finish();
  }
}

// 翻页、写入和冲突读回只使用已提交的筛选条件，保留输入中的草稿。
function applyFilters(): void {
  if (busy.value) return;
  appliedFilters = {
    search: filterSearch.value.trim() || undefined,
    isEnabled: filterEnabled.value === 'all' ? undefined : filterEnabled.value === 'enabled',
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
  previewRequest?.cancel();
  previewRequest = undefined;
  cronPreviewLoading.value = false;
  cronPreviewUtc.value = undefined;
  cronPreviewDescription.value = undefined;
  cronPreviewOccurrences.value = [];
}

// 预览接口只接受创建权限。编辑权限本身不能授权预览。
watch([cronExpression, timeZoneId, triggerKind, showForm], async () => {
  clearPreview();
  const expression = cronExpression.value.trim();
  const zone = timeZoneId.value.trim();
  if (!showForm.value || !isCron.value || !expression || !zone) return;
  const request = begin('jobs.schedules.create');
  if (!request) return;
  previewRequest = request;
  cronPreviewLoading.value = true;
  try {
    const preview = await previewHostJobScheduleCron(expression, zone, request.signal);
    if (!request.current()) return;
    cronPreviewUtc.value = preview.nextExecutionAtUtc;
    cronPreviewDescription.value = preview.humanDescription;
    cronPreviewOccurrences.value = preview.nextOccurrencesUtc;
  } catch {
    // 未完成的表达式可能暂时无效，不保留旧预览。
  } finally {
    if (request.current()) cronPreviewLoading.value = false;
    request.finish();
  }
});

function formatCronDescription(description: string): string {
  return cronDescriptionKeys.has(description as MessageKey)
    ? t(description as MessageKey)
    : description;
}

/** 日期控件仅承载 UTC 数字，不通过浏览器本地时区或 Cron 时区二次换算。 */
function utcInput(value: string | null | undefined): string {
  if (!value) return '';
  const instant = new Date(value);
  return Number.isFinite(instant.getTime()) ? instant.toISOString().slice(0, 19) : '';
}

function utcPayload(input: string, original?: string | null): string | null {
  if (!input) return null;
  // 控件可能省略零秒或补上零毫秒。未改动时间时保留服务端原始小数秒精度。
  const seconds = input.length === 16 ? input + ':00' : input.replace(/\.0+$/, '');
  return original && seconds === utcInput(original) ? original : seconds + 'Z';
}

function startEdit(item: HostJobSchedule): void {
  if (busy.value || !canUpdate.value || editing.value) return;
  // 编辑版本与表单一起固定，翻页和刷新均不能替换提交版本。
  editing.value = { ...item };
  problem.value = undefined;
  jobDefinitionId.value = item.jobDefinitionId;
  triggerKind.value = item.triggerKind;
  cronExpression.value = item.cronExpression ?? '';
  timeZoneId.value = item.timeZoneId;
  oneTimeAtUtc.value = utcInput(item.oneTimeAtUtc);
  startTime.value = utcInput(item.startTime);
  endTime.value = utcInput(item.endTime);
  args.value = item.args ?? '';
  misfirePolicy.value = item.misfirePolicy;
}

function cancelEdit(): void {
  editing.value = undefined;
  editConflict.value = false;
  jobDefinitionId.value = definitionOptions.value[0]?.id ?? '';
  problem.value = undefined;
  triggerKind.value = JOB_TRIGGER_KINDS.cron;
  cronExpression.value = '0 9 * * *';
  timeZoneId.value = 'UTC';
  oneTimeAtUtc.value = '';
  startTime.value = '';
  endTime.value = '';
  args.value = '';
  misfirePolicy.value = JOB_MISFIRE_POLICIES.skip;
  clearPreview();
}

function submitSchedule(): void {
  const item = editing.value;
  if (busy.value || editConflict.value || (!item && (definitionsLoading.value || !jobDefinitionId.value))) return;
  const once = isCron.value ? null : utcPayload(oneTimeAtUtc.value, item?.oneTimeAtUtc);
  const start = utcPayload(startTime.value, item?.startTime);
  const end = utcPayload(endTime.value, item?.endTime);
  if (!isCron.value && !once) {
    problem.value = { status: 400, code: 'client.schedule_time_required', title: t('hostJobSchedules.timeRequired') };
    return;
  }
  // 两个未编辑的时间可能仅小数秒不同，保留原值交由服务端按完整精度验证。
  if (start && end && (start !== item?.startTime || end !== item?.endTime) && Date.parse(start) >= Date.parse(end)) {
    problem.value = { status: 400, code: 'client.schedule_window_invalid', title: t('hostJobSchedules.windowInvalid') };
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
      const fields = [triggerKind.value, timeZoneId.value.trim(), activeMisfirePolicy.value] as const;
      const timing = [
        isCron.value ? cronExpression.value.trim() : null,
        once, start, end,
        args.value.trim() || null
      ] as const;
      if (item) {
        await updateHostJobSchedule(item.id, ...fields, item.version, ...timing, signal);
        return t('hostJobSchedules.updateSuccess');
      }
      await createHostJobSchedule(jobDefinitionId.value, ...fields, ...timing, signal);
      return t('hostJobSchedules.createSuccess');
    },
    success: cancelEdit
  });
}

function toggleEnabled(item: HostJobSchedule): void {
  if (busy.value || editing.value) return;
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
  if (busy.value || editing.value || !hasSelectedSchedules.value) return;
  const items = selectedSchedules.value.map(item => ({ scheduleId: item.id, version: item.version }));
  change({
    permission: pause ? 'jobs.schedules.pause' : 'jobs.schedules.resume',
    async write(signal) {
      const update = pause ? batchPauseHostJobSchedules : batchResumeHostJobSchedules;
      const result = await update(items, signal);
      const summary = t(pause ? 'hostJobSchedules.batchPauseSummary' : 'hostJobSchedules.batchResumeSummary', {
        succeeded: result.succeededCount, total: result.results.length
      });
      const failed = result.results.length - result.succeededCount;
      if (!failed) return summary;
      return {
        type: result.succeededCount ? 'warning' : 'error',
        message: t('hostJobSchedules.batchFailures', { summary, failed })
      } as const;
    }
  });
}

function deleteSchedule(item: HostJobSchedule): void {
  if (busy.value || editing.value) return;
  change({
    permission: 'jobs.schedules.delete',
    confirm: { title: t('hostJobSchedules.delete'), message: t('hostJobSchedules.confirmDelete') },
    async write(signal) {
      await deleteHostJobSchedule(item.id, item.version, signal);
      return t('hostJobSchedules.deleteSuccess');
    }
  });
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
  <section v-if="canRead" class="host-job-schedules-view art-page-stack art-full-height" :aria-busy="loading">
    <header class="art-page-header">
      <p class="art-eyebrow">{{ t('hostJobSchedules.eyebrow') }}</p>
      <h1>{{ t('hostJobSchedules.title') }}</h1>
      <p>{{ t('hostJobSchedules.description') }}</p>
    </header>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <ElCard v-if="showForm" class="art-card">
      <template #header>
        <h2>{{ editingId ? t('hostJobSchedules.editTitle') : t('hostJobSchedules.createTitle') }}</h2>
      </template>
      <p v-if="editConflict" class="art-inline-alert" role="alert">{{ t('management.editConflict') }}</p>
      <div v-if="!editingId && !definitionsLoading && !definitionOptions.length" class="art-inline-alert"
        data-testid="host-job-schedules-definitions-status" role="status">
        <span>{{ t(definitionsUnavailable ? 'hostJobSchedules.definitionsFailed' : 'hostJobSchedules.definitionsEmpty') }}</span>
        <ElButton :disabled="changing" @click="loadDefinitions">{{ t('common.refresh') }}</ElButton>
      </div>
      <form class="art-form-grid" @submit.prevent="submitSchedule">
        <label v-if="!editingId">
          <span>{{ t('hostJobSchedules.fieldDefinition') }}</span>
          <ElSelect
            v-model="jobDefinitionId"
            :loading="definitionsLoading"
            :disabled="changing || definitionsLoading || !definitionOptions.length"
            data-testid="host-job-schedules-definition"
          >
            <ElOption
              v-for="item in definitionOptions"
              :key="item.id"
              :label="`${item.displayName} · ${item.jobKey} · ${item.handlerKind}`"
              :value="item.id"
            />
          </ElSelect>
        </label>
        <label>
          <span>{{ t('hostJobSchedules.fieldTriggerKind') }}</span>
          <ElSelect v-model="triggerKind" :disabled="changing" data-testid="host-job-schedules-trigger-kind">
            <ElOption :label="t('hostJobSchedules.triggerCron')" :value="JOB_TRIGGER_KINDS.cron" />
            <ElOption :label="t('hostJobSchedules.triggerOneTime')" :value="JOB_TRIGGER_KINDS.oneTime" />
          </ElSelect>
        </label>
        <label v-if="isCron">
          <span>{{ t('hostJobSchedules.fieldCron') }}</span>
          <ElSelect
            :model-value="''"
            :placeholder="t('hostJobSchedules.cronMacroPlaceholder')"
            clearable
            style="width: 100%; margin-bottom: 8px"
            @change="value => { if (value) cronExpression = String(value); }"
          >
            <ElOption
              v-for="macro in cronMacroPresets"
              :key="macro"
              :label="macro"
              :value="macro"
            />
          </ElSelect>
          <ElInput v-model="cronExpression" :disabled="changing" data-testid="host-job-schedules-cron" />
          <small class="art-muted">{{ t('hostJobSchedules.cronHelp') }}</small>
          <small
            v-if="cronPreviewDescription"
            class="art-muted"
            translate="no"
          >
            {{ formatCronDescription(cronPreviewDescription) }}
          </small>
          <small
            v-if="cronPreviewUtc || cronPreviewLoading"
            class="art-muted"
            data-testid="host-job-schedules-cron-preview"
          >
            {{
              cronPreviewLoading
                ? t('hostJobSchedules.cronPreviewLoading')
                : t('hostJobSchedules.cronPreview', { instant: cronPreviewUtc ?? '' })
            }}
          </small>
          <ul v-if="cronPreviewOccurrences.length > 0" class="host-job-schedules-cron-occurrences">
            <li v-for="occurrence in cronPreviewOccurrences" :key="occurrence" translate="no">
              {{ formatUtc(occurrence) }}
            </li>
          </ul>
        </label>
        <label v-else>
          <span>{{ t('hostJobSchedules.fieldOneTimeAt') }}</span>
          <ElInput
            v-model="oneTimeAtUtc"
            type="datetime-local"
            step="1"
            :disabled="changing"
            data-testid="host-job-schedules-one-time"
          />
        </label>
        <label>
          <span>{{ t('hostJobSchedules.fieldTimeZone') }}</span>
          <ElSelect v-model="timeZoneId" :disabled="changing" data-testid="host-job-schedules-time-zone">
            <ElOption
              v-for="zone in IANA_TIME_ZONES"
              :key="zone"
              :label="zone"
              :value="zone"
            />
          </ElSelect>
        </label>
        <label>
          <span>{{ t('hostJobSchedules.fieldMisfirePolicy') }}</span>
          <ElSelect v-model="activeMisfirePolicy" :disabled="changing || !isCron" data-testid="host-job-schedules-misfire">
            <ElOption
              :label="misfirePolicyLabel[JOB_MISFIRE_POLICIES.skip]"
              :value="JOB_MISFIRE_POLICIES.skip"
            />
            <ElOption
              :label="misfirePolicyLabel[JOB_MISFIRE_POLICIES.fireOnce]"
              :value="JOB_MISFIRE_POLICIES.fireOnce"
            />
          </ElSelect>
        </label>
        <label>
          <span>{{ t('hostJobSchedules.fieldStartTime') }}</span>
          <ElInput
            v-model="startTime"
            type="datetime-local"
            step="1"
            :disabled="changing"
            data-testid="host-job-schedules-start-time"
          />
        </label>
        <label>
          <span>{{ t('hostJobSchedules.fieldEndTime') }}</span>
          <ElInput
            v-model="endTime"
            type="datetime-local"
            step="1"
            :disabled="changing"
            data-testid="host-job-schedules-end-time"
          />
        </label>
        <label>
          <span>{{ t('hostJobSchedules.fieldArgs') }}</span>
          <ElInput
            v-model="args"
            type="textarea"
            :rows="2"
            :placeholder="t('hostJobSchedules.argsHelp')"
            :disabled="changing"
            data-testid="host-job-schedules-args"
          />
          <small class="art-muted">{{ t('hostJobSchedules.argsHelp') }}</small>
        </label>
        <div class="art-form-actions">
          <ElButton v-if="editingId" :disabled="busy" @click="cancelEdit">{{ t('hostJobSchedules.cancel') }}</ElButton>
          <ElButton type="primary" native-type="submit" data-testid="host-job-schedules-submit"
            :disabled="busy || editConflict || (!editingId && (definitionsLoading || !jobDefinitionId))" :loading="changing">
            {{ editingId ? t('hostJobSchedules.save') : t('hostJobSchedules.create') }}
          </ElButton>
        </div>
      </form>
    </ElCard>

    <ElCard class="art-card">
      <template #header>
        <h2>{{ t('hostJobSchedules.listTitle') }}</h2>
      </template>
      <form class="art-form-grid art-filter-row" @submit.prevent="applyFilters">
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
            v-model="filterEnabled"
            :disabled="busy"
            data-testid="host-job-schedules-filter-status"
          >
            <ElOption :label="t('hostJobSchedules.filterStatusAll')" value="all" />
            <ElOption :label="t('hostJobSchedules.statusEnabled')" value="enabled" />
            <ElOption :label="t('hostJobSchedules.statusPaused')" value="paused" />
          </ElSelect>
        </label>
        <label>
          <span>{{ t('hostJobSchedules.filterTriggerKind') }}</span>
          <ElSelect
            v-model="filterTriggerKind"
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

      <div v-if="showBatchActions && schedules.length" class="host-job-schedules-batch-actions">
        <PermissionGate code="jobs.schedules.pause">
          <ElButton
            type="warning"
            :disabled="!hasSelectedSchedules || busy || !!editingId"
            data-testid="host-job-schedules-batch-pause"
            @click="batchChange(true)"
          >
            {{ t('hostJobSchedules.batchPause') }}
          </ElButton>
        </PermissionGate>
        <PermissionGate code="jobs.schedules.resume">
          <ElButton
            type="primary"
            :disabled="!hasSelectedSchedules || busy || !!editingId"
            data-testid="host-job-schedules-batch-resume"
            @click="batchChange(false)"
          >
            {{ t('hostJobSchedules.batchResume') }}
          </ElButton>
        </PermissionGate>
      </div>

      <p v-if="!schedules.length">{{ t('hostJobSchedules.emptyList') }}</p>
      <ul v-else class="art-list host-job-schedules-list">
        <li v-for="item in schedules" :key="item.id">
          <div class="host-job-schedules-row">
            <div class="host-job-schedules-row-header">
              <ElCheckbox
                v-if="showBatchActions"
                :model-value="isScheduleSelected(item)"
                :disabled="busy || !!editingId"
                data-testid="host-job-schedules-select" :aria-label="item.jobDefinitionDisplayName"
                @change="checked => toggleScheduleSelection(item, checked === true)"
              />
              <div>
              <strong data-testid="host-job-schedules-definition-label">
                {{ item.jobDefinitionDisplayName }}
              </strong>
              <span class="art-muted" translate="no">{{ item.jobDefinitionJobKey }}</span>
              <ElTag :type="item.isEnabled ? 'success' : 'info'">
                {{ item.isEnabled ? t('hostJobSchedules.statusEnabled') : t('hostJobSchedules.statusPaused') }}
              </ElTag>
              </div>
            </div>
            <dl class="host-job-schedules-meta">
              <div>
                <dt>{{ t('hostJobSchedules.columnTrigger') }}</dt>
                <dd>{{ item.triggerKind }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnExpression') }}</dt>
                <dd translate="no">{{ scheduleExpression(item) }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.fieldTimeZone') }}</dt>
                <dd translate="no">{{ item.timeZoneId }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.fieldMisfirePolicy') }}</dt>
                <dd>{{ misfirePolicyLabel[item.misfirePolicy as keyof typeof misfirePolicyLabel] ?? item.misfirePolicy }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnNextRun') }}</dt>
                <dd translate="no">{{ formatUtc(item.nextExecutionAtUtc) }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnLastRun') }}</dt>
                <dd translate="no">{{ formatUtc(item.lastExecutionAtUtc) }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnNumberOfRuns') }}</dt>
                <dd>{{ item.numberOfRuns }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnNumberOfErrors') }}</dt>
                <dd>
                  <ElTag v-if="item.numberOfErrors > 0" type="danger" effect="plain" size="small">
                    {{ item.numberOfErrors }}
                  </ElTag>
                  <span v-else>{{ item.numberOfErrors }}</span>
                </dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnStartTime') }}</dt>
                <dd translate="no">{{ formatUtc(item.startTime) }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnEndTime') }}</dt>
                <dd translate="no">{{ formatUtc(item.endTime) }}</dd>
              </div>
              <div>
                <dt>{{ t('hostJobSchedules.columnArgs') }}</dt>
                <dd>
                  <code v-if="item.args" class="host-job-schedules-args" translate="no">{{ item.args }}</code>
                  <span v-else>—</span>
                </dd>
              </div>
            </dl>
          </div>
          <div class="art-list-actions">
            <PermissionGate code="jobs.schedules.update">
              <ElButton size="small" :disabled="busy || !!editingId" data-testid="host-job-schedules-edit" @click="startEdit(item)">
                {{ t('hostJobSchedules.edit') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate v-if="item.isEnabled" code="jobs.schedules.pause">
              <ElButton size="small" :disabled="busy || !!editingId" type="warning" data-testid="host-job-schedules-pause" @click="toggleEnabled(item)">
                {{ t('hostJobSchedules.pause') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate v-else code="jobs.schedules.resume">
              <ElButton size="small" :disabled="busy || !!editingId" type="primary" data-testid="host-job-schedules-resume" @click="toggleEnabled(item)">
                {{ t('hostJobSchedules.resume') }}
              </ElButton>
            </PermissionGate>
            <PermissionGate v-if="canDelete" code="jobs.schedules.delete">
              <ElButton
                size="small"
                type="danger"
                plain
                :disabled="busy || !!editingId"
                data-testid="host-job-schedules-delete"
                @click="deleteSchedule(item)"
              >
                {{ t('hostJobSchedules.delete') }}
              </ElButton>
            </PermissionGate>
          </div>
        </li>
      </ul>

      <ElPagination
        v-if="total > pageSize"
        class="host-job-schedules-pagination"
        background
        layout="prev, pager, next, total"
        :disabled="busy"
        :current-page="page"
        :page-size="pageSize"
        :total="total"
        data-testid="host-job-schedules-pagination"
        @current-change="onPageChange"
      />
    </ElCard>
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
/* 编辑时会隐藏任务定义。每列按可用宽度等分，避免末列随日期框和策略选择器互换而反复伸缩。 */
.host-job-schedules-view .art-form-grid {
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 15rem), 1fr));
  align-items: start;
}

.host-job-schedules-view .art-form-grid > label {
  min-width: 0;
  grid-template-columns: minmax(0, 1fr);
}

.host-job-schedules-view .art-form-actions {
  align-self: end;
}

.host-job-schedules-list li {
  align-items: flex-start;
}

.host-job-schedules-row {
  display: grid;
  gap: 0.75rem;
}

.host-job-schedules-row-header {
  display: flex;
  align-items: flex-start;
  gap: 0.75rem;
}

.host-job-schedules-batch-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin-bottom: 1rem;
}

.host-job-schedules-meta {
  display: grid;
  gap: 0.5rem 1rem;
  grid-template-columns: repeat(auto-fit, minmax(10rem, 1fr));
  margin: 0;
}

.host-job-schedules-meta dt {
  font-size: 0.75rem;
  opacity: 0.7;
}

.host-job-schedules-meta dd {
  margin: 0;
}

.host-job-schedules-args {
  display: inline-block;
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: 0.75rem;
  word-break: break-all;
}

.host-job-schedules-pagination {
  margin-top: 1rem;
  justify-content: flex-end;
}
</style>
