<script setup lang="ts">
import 'element-plus/theme-chalk/el-switch.css';
import 'element-plus/theme-chalk/el-input-number.css';
import { computed, reactive, ref, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElCheckbox,
  ElDrawer,
  ElIcon,
  ElInputNumber,
  ElSwitch,
  ElForm,
  ElFormItem,
  ElInput,
  ElOption,
  ElPagination,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import { Plus, CopyDocument, Calendar, Timer, VideoPlay, VideoPause, SwitchButton, Monitor, Clock, Connection } from '@element-plus/icons-vue';
import type { FormInstance } from 'element-plus';
import type {
  FullNetProblemDetails,
  HostJobDefinition,
  HostJobExecution,
  HostJobGroup
} from '@fullnet/client-contracts';
import {
  isFullNetProblemDetails,
  JOB_HANDLER_KINDS,
  type HttpJobArgs
} from '@fullnet/client-contracts';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import ArtSearchBar, { type ArtSearchBarItem } from '../framework/art-design/components/ArtSearchBar.vue';
import ArtTableActionButton from '../framework/art-design/components/ArtTableActionButton.vue';
import ArtTableActionGroup from '../framework/art-design/components/ArtTableActionGroup.vue';
import ArtTableHeader, { type ArtTableColumnOption } from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtServerPagination } from '../framework/art-design/composables/useArtCrudTableLayout';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import { ART_TABLE_ACTION_COLUMN_WIDTH } from '../framework/art-design/components/artTableActions';
import { useHostJobTarget } from '../jobs/useHostJobTarget';
import JobTargetBar from '../jobs/JobTargetBar.vue';
import { useHostManagement } from '../composables/useHostManagement';
import { showProblem, showWarning } from '../feedback/fullNetMessage';
import HostJobSchedulesView from './HostJobSchedulesView.vue';
import HostJobExecutionsView from './HostJobExecutionsView.vue';
import HostJobHealthView from './HostJobHealthView.vue';
import { runDefinitionBatch, type DefinitionBatchProgress, type DefinitionBatchReport } from '../jobs/jobDefinitionBatch';
import JobChainDialog from '../jobs/JobChainDialog.vue';
import PermissionGate from '../components/PermissionGate.vue';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  createHostJobDefinition,
  deleteHostJobDefinition,
  disableHostJobDefinition,
  enableHostJobDefinition,
  getHostJobDefinition,
  listHostJobDefinitions,
  listHostJobGroups,
  triggerHostJobDefinition,
  triggerHostJobChain,
  updateHostJobDefinition
} from '../api/host-jobs';

defineOptions({ name: 'HostJobsView' });

type ColumnKey = 'description' | 'createdAt' | 'groupName';

interface AppliedFilters {
  jobKey: string;
  displayName: string;
  status: '' | 'enabled' | 'disabled';
  groupName: string;
}

const session = useSessionStore();
const { t, locale } = useAdminI18n();

// 主列表数据
const allDefinitions = ref<HostJobDefinition[]>([]);
const jobGroups = ref<HostJobGroup[]>([]);
const loading = ref(false);
const problem = ref<FullNetProblemDetails>();

// 搜索与列可见性
const searchForm = ref<Record<string, string | undefined>>({});
const appliedFilters = ref<AppliedFilters>({ jobKey: '', displayName: '', status: '', groupName: '' });
const columnVisibility = ref<Record<ColumnKey, boolean>>({
  description: true,
  createdAt: false,
  groupName: true
});

// 编辑器状态
const editorOpen = ref(false);
const editorMode = ref<'create' | 'copy' | 'edit'>('create');
const editingDefinition = ref<HostJobDefinition | null>(null);
const editorFormRef = ref<FormInstance>();
// 中文注释：显式声明 editorForm.jobKey 为 string，避免因直接赋值 JOBS_WELL_KNOWN_KEYS.ping 被收窄为字面量 'jobs.ping'
// 导致 openEdit 中 item.jobKey（string）无法赋值
const editorForm = reactive<{
  jobKey: string;
  handlerKind: string;
  displayName: string;
  description: string;
  groupName: string;
  allowConcurrentExecutions: boolean;
  maxConcurrentExecutions?: number;
  httpUrl: string;
  httpMethod: string;
  timeout?: number;
  retryCount: number | 'inherit';
  retryDelaySeconds?: number;
  executionTimeoutSeconds?: number;
  codes: string;
  httpHeaders: Array<{ name: string; value: string }>;
  secretHeaders: Array<{ name: string; configKey: string }>;
}>({
  jobKey: '',
  handlerKind: JOB_HANDLER_KINDS.ping,
  displayName: '',
  description: '',
  groupName: '',
  allowConcurrentExecutions: false,
  httpUrl: '',
  httpMethod: 'GET',
  retryCount: 'inherit',
  codes: '',
  httpHeaders: [],
  secretHeaders: []
});
const canRetry = computed(() => editorForm.handlerKind !== JOB_HANDLER_KINDS.http ||
  ['GET', 'HEAD'].includes(editorForm.httpMethod.toUpperCase()));
const hasCustomRetries = computed(() => canRetry.value && typeof editorForm.retryCount === 'number' && editorForm.retryCount > 0);

function loadPolicy(item?: HostJobDefinition): void {
  editorForm.retryCount = item?.retryCount ?? 'inherit';
  editorForm.retryDelaySeconds = item?.retryDelaySeconds ?? undefined;
  editorForm.executionTimeoutSeconds = item?.executionTimeoutSeconds ?? undefined;
}

function retryLabel(count?: number | null): string {
  if (count == null) return t('hostJobs.workerDefault');
  return count === 0 ? t('hostJobs.retryDisabled') : t('hostJobs.retryTimes', { count });
}

const fieldErrors = reactive({
  displayName: ''
});

// 只挂载当前抽屉，避免为每个任务预取计划和执行历史。
type Panel = 'schedules' | 'records' | 'health';
const panel = ref<Panel>();
const selected = ref<HostJobDefinition>();
const planAfterCreate = ref(false);
const startWithCreate = ref(false);
const expandedIds = ref<string[]>([]);
const lastTrigger = ref<{ job: HostJobDefinition; result: HostJobExecution }>();
const chainOpen = ref(false);
const initialExecution = ref<HostJobExecution>();
const panelTitle = computed(() => {
  const title = panel.value === 'health' ? t('hostJobHealth.title')
    : panel.value === 'schedules' ? t('hostJobSchedules.title') : t('hostJobs.executionsTitle');
  return selected.value ? title + ' · ' + selected.value.displayName : title;
});
const enabledCount = computed(() => allDefinitions.value.filter(job => job.isEnabled).length);

// 每次只展开一项，避免一页任务同时轮询或一次性拉取全部关联计划。
function updateExpansion(row: HostJobDefinition, rows: HostJobDefinition[] | boolean): void {
  const expanded = Array.isArray(rows) ? rows.some(item => item.id === row.id) : rows;
  expandedIds.value = expanded ? [row.id] : [];
}

function openPanel(kind: Panel, job?: HostJobDefinition, execution?: HostJobExecution): void {
  startWithCreate.value = false;
  initialExecution.value = execution;
  // 抽屉和展开行不同时编辑同一组计划，关闭后重新展开会重新取版本。
  if (kind === 'schedules') expandedIds.value = [];
  selected.value = job;
  panel.value = kind;
}

const canCreate = computed(() => session.can('jobs.definitions.create'));
const canUpdate = computed(() => session.can('jobs.definitions.update'));
const canDisable = computed(() => session.can('jobs.definitions.disable'));
const canEnable = computed(() => session.can('jobs.definitions.enable'));
const canDelete = computed(() => session.can('jobs.definitions.delete'));
const canTrigger = computed(() => session.can('jobs.definitions.trigger'));
const marked = ref<string[]>([]);
const batchReport = ref<DefinitionBatchReport>();
const batchProgress = ref<DefinitionBatchProgress>();
const batchAvailable = computed(() => targetId.value === undefined && (canEnable.value || canDisable.value));
const eligible = computed(() => allDefinitions.value.filter(job => job.isEnabled ? canDisable.value : canEnable.value));
const markedRows = computed(() => eligible.value.filter(job => marked.value.includes(job.id)));
const toEnable = computed(() => markedRows.value.filter(job => !job.isEnabled));
const toDisable = computed(() => markedRows.value.filter(job => job.isEnabled));
// 报告保留确认时的标识，不保留 HTTP 参数。当前状态仅来自最近一次成功读回的本页数据。
const batchIssues = computed(() => {
  const current = new Map(loading.value ? [] : allDefinitions.value.map(row => [row.id, row] as const));
  return batchReport.value?.issues.map(issue => {
    const row = current.get(issue.id);
    return { issue, row: row?.jobKey === issue.jobKey && row.version >= issue.version ? row : undefined };
  }) ?? [];
});
const reselectable = computed(() => {
  const report = batchReport.value;
  if (!report || !batchAvailable.value || changing.value || loading.value ||
    !(report.enabled ? canEnable.value : canDisable.value)) return [];
  return batchIssues.value.flatMap(({ row }) => row && row.isEnabled !== report.enabled ? [row.id] : []);
});

function reselectIssues(): void {
  if (reselectable.value.length) marked.value = [...reselectable.value];
}

// 不确定是否已提交的请求保留原标识。明确收到成功回执后再次点击才表示新的执行意图。
const submissions = new Map<string, string>();
const canReadExecutions = computed(() => session.can('jobs.executions.read'));
const canReadSchedules = computed(() => session.can('jobs.schedules.read'));
const canCreateSchedule = computed(() => canReadSchedules.value && session.can('jobs.schedules.create'));
const canReadHealth = computed(() => session.can('jobs.health.read'));
const { canRead, invalidate, beginList, changing, change, confirmation, confirmChange } = useHostManagement(
  'jobs.definitions.read', resetView, load, error => showProblem(error, t('hostJobs.operationFailed'))
);
const { targetId, clearTarget } = useHostJobTarget(
  'definitionId', canRead, invalidate, load
);
let listRequest: ReturnType<typeof beginList>;

function resetView(): void {
  submissions.clear();
  marked.value = [];
  batchReport.value = undefined;
  batchProgress.value = undefined;
  chainOpen.value = false;
  panel.value = undefined;
  selected.value = undefined;
  lastTrigger.value = undefined;
  initialExecution.value = undefined;
  expandedIds.value = [];
  editorOpen.value = false;
  resetEditor();
  allDefinitions.value = [];
  jobGroups.value = [];
  problem.value = undefined;
  loading.value = false;
  searchForm.value = {};
  appliedFilters.value = { jobKey: '', displayName: '', status: '', groupName: '' };
  total.value = 0;
}

const {
  tableMainRef,
  tableHeight,
  tableSize,
  tableZebra,
  tableBorder,
  tableHeaderBackground,
  tableHeaderCellStyle,
  syncTableLayout
} = useArtPagedTableInCard(loading);

watch(lastTrigger, () => { void syncTableLayout(); });

const { page, pageSize, total, pagedItems: pagedDefinitions, resetPage } = useArtServerPagination(allDefinitions, load);

// 表格列
const tableColumns = computed<ArtTableColumnOption[]>({
  get: () => [
    { key: 'groupName', label: t('hostJobs.columnGroupName'), visible: columnVisibility.value.groupName },
    { key: 'description', label: t('hostJobs.columnDescription'), visible: columnVisibility.value.description },
    { key: 'createdAt', label: t('hostJobs.columnCreatedAt'), visible: columnVisibility.value.createdAt }
  ],
  set: columns => {
    for (const column of columns) {
      if (column.key in columnVisibility.value) {
        columnVisibility.value[column.key as ColumnKey] = column.visible !== false;
      }
    }
  }
});

// 搜索项
const searchItems = computed<ArtSearchBarItem[]>(() => [
  {
    key: 'displayName',
    label: t('hostJobs.columnDisplayName'),
    placeholder: t('hostJobs.searchDisplayNamePlaceholder')
  },
  {
    key: 'jobKey',
    label: t('hostJobs.columnJobKey'),
    placeholder: t('hostJobs.searchJobKeyPlaceholder')
  },
  {
    key: 'groupName',
    label: t('hostJobs.columnGroupName'),
    type: 'select',
    placeholder: t('hostJobs.searchGroupNamePlaceholder'),
    options: jobGroups.value.map(g => ({ label: g.groupName, value: g.groupName }))
  },
  {
    key: 'status',
    label: t('hostJobs.columnStatus'),
    type: 'select',
    placeholder: t('hostJobs.searchStatusPlaceholder'),
    options: [
      { label: t('hostJobs.statusEnabled'), value: 'enabled' },
      { label: t('hostJobs.statusDisabled'), value: 'disabled' }
    ]
  }
]);

function isColumnVisible(key: ColumnKey): boolean {
  return columnVisibility.value[key];
}

function formatDateTime(value: string | null | undefined): string {
  if (!value) {
    return '—';
  }
  return new Intl.DateTimeFormat(locale.value, {
    dateStyle: 'short',
    timeStyle: 'short'
  }).format(new Date(value));
}

function clearFieldErrors(): void {
  fieldErrors.displayName = '';
}

function resetHttpFields(): void {
  editorForm.timeout = undefined;
  editorForm.codes = '';
  editorForm.httpUrl = '';
  editorForm.httpMethod = 'GET';
  editorForm.httpHeaders = [];
  editorForm.secretHeaders = [];
}

function addHttpHeader(): void {
  editorForm.httpHeaders.push({ name: '', value: '' });
}

function removeHttpHeader(index: number): void {
  editorForm.httpHeaders.splice(index, 1);
}

function addSecretHeader(): void {
  editorForm.secretHeaders.push({ name: '', configKey: '' });
}

function removeSecretHeader(index: number): void {
  editorForm.secretHeaders.splice(index, 1);
}

function buildHttpArgs(): HttpJobArgs | null {
  if (editorForm.handlerKind !== JOB_HANDLER_KINDS.http) {
    return null;
  }
  const headers = Object.fromEntries(
    editorForm.httpHeaders
      .filter(row => row.name.trim() && row.value.trim())
      .map(row => [row.name.trim(), row.value.trim()])
  );
  const secretHeaders = Object.fromEntries(
    editorForm.secretHeaders
      .filter(row => row.name.trim() && row.configKey.trim())
      .map(row => [row.name.trim(), { configKey: row.configKey.trim().toLowerCase() }])
  );
  return {
    url: editorForm.httpUrl.trim(),
    method: editorForm.httpMethod,
    timeoutSeconds: editorForm.timeout ?? null,
    successStatusCodes: editorForm.codes.trim() ? editorForm.codes.split(',').map(Number) : null,
    headers: Object.keys(headers).length > 0 ? headers : null,
    secretHeaders: Object.keys(secretHeaders).length > 0 ? secretHeaders : null
  };
}

function loadHttpArgs(args: HttpJobArgs | null | undefined, copy: boolean): void {
  resetHttpFields();
  if (!args) {
    return;
  }
  editorForm.timeout = args.timeoutSeconds ?? undefined;
  editorForm.codes = args.successStatusCodes?.join(', ') ?? '';
  editorForm.httpMethod = args.method ?? 'GET';
  if (copy) return;
  editorForm.httpUrl = args.url ?? '';
  editorForm.httpHeaders = Object.entries(args.headers ?? {}).map(([name, value]) => ({
    name,
    value
  }));
  editorForm.secretHeaders = Object.entries(args.secretHeaders ?? {}).map(([name, ref]) => ({
    name,
    configKey: ref.configKey
  }));
}

function validateDisplayName(): string {
  const name = editorForm.displayName.trim();
  if (!name) {
    return t('configEntries.displayNameRequired');
  }
  return '';
}

function validateEditor(): boolean {
  fieldErrors.displayName = validateDisplayName();
  const http = editorForm.handlerKind === JOB_HANDLER_KINDS.http;
  if (!editorForm.jobKey.trim() || fieldErrors.displayName || (http && !editorForm.httpUrl.trim())) {
    showWarning(t('hostJobs.missingFields'));
    return false;
  }
  const validSeconds = (n?: number) => n == null || (Number.isInteger(n) && n >= 1 && n <= 86400);
  if (!validSeconds(editorForm.executionTimeoutSeconds) || (hasCustomRetries.value && !validSeconds(editorForm.retryDelaySeconds))) {
    showWarning(t('hostJobs.policyRange'));
    return false;
  }
  const limit = editorForm.maxConcurrentExecutions;
  if (editorForm.allowConcurrentExecutions && limit != null && (!Number.isInteger(limit) || limit < 2 || limit > 64)) {
    showWarning(t('hostJobs.concurrentRange'));
    return false;
  }
  if (!http) return true;
  const codes = editorForm.codes.trim();
  if (codes && (codes.split(',').length > 16 || codes.split(',').some(code => !/^[1-5][0-9]{2}$/.test(code.trim())))) {
    showWarning(t('hostJobs.invalidCodes'));
    return false;
  }
  // HTTP 头名不区分大小写，禁止普通值与密钥引用互相覆盖或静默丢弃。
  const names = new Set<string>();
  for (const header of [...editorForm.httpHeaders, ...editorForm.secretHeaders]) {
    const name = header.name.trim().toLowerCase();
    const value = ('value' in header ? header.value : header.configKey).trim();
    if (!name && !value) continue;
    if (!name || !value || names.has(name)) {
      showWarning(t('hostJobs.invalidHeaders'));
      return false;
    }
    names.add(name);
  }
  return true;
}

async function load(): Promise<void> {
  const request = beginList();
  if (!request) return;
  listRequest?.cancel();
  listRequest = request;
  marked.value = [];
  loading.value = true;
  problem.value = undefined;
  try {
    if (targetId.value === '') return;
    const [definitions, groups] = await Promise.all([
      targetId.value
        ? getHostJobDefinition(targetId.value, request.signal).then(item => ({ items: [item], total: 1 }))
        : listHostJobDefinitions(page.value, pageSize.value, request.signal, appliedFilters.value),
      listHostJobGroups(request.signal).catch(() => [] as HostJobGroup[])
    ]);
    if (!request.current()) return;
    expandedIds.value = expandedIds.value.filter(id => definitions.items.some(job => job.id === id));
    allDefinitions.value = definitions.items;
    total.value = definitions.total;
    jobGroups.value = groups;
  } catch (error) {
    if (!request.current()) return;
    allDefinitions.value = [];
    total.value = 0;
    const failure = toProblem(error, 'hostJobs.loadFailed');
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

function handleSearch(params: Record<string, string | undefined>): void {
  appliedFilters.value = {
    jobKey: params.jobKey ?? '',
    displayName: params.displayName ?? '',
    status: (params.status as AppliedFilters['status']) ?? '',
    groupName: params.groupName ?? ''
  };
  resetPage();
}

function resetSearch(): void {
  appliedFilters.value = { jobKey: '', displayName: '', status: '', groupName: '' };
  resetPage();
}

function resetEditor(): void {
  planAfterCreate.value = false;
  editorMode.value = 'create';
  editingDefinition.value = null;
  editorForm.jobKey = '';
  editorForm.handlerKind = JOB_HANDLER_KINDS.ping;
  editorForm.displayName = '';
  editorForm.description = '';
  editorForm.groupName = '';
  editorForm.allowConcurrentExecutions = false;
  editorForm.maxConcurrentExecutions = undefined;
  loadPolicy();
  resetHttpFields();
  clearFieldErrors();
}

function openCreate(): void {
  resetEditor();
  editorOpen.value = true;
}

// 复制只初始化新建草稿，源任务可以已禁用。HTTP 地址及所有请求头都由操作者重新填写。
function openCopy(item: HostJobDefinition): void {
  if (!canRead.value || !canCreate.value || changing.value || loading.value || targetId.value !== undefined) return;
  resetEditor();
  editorMode.value = 'copy';
  fillDefinition(item);
  editorOpen.value = true;
}

// 打开编辑表单
function openEdit(item: HostJobDefinition): void {
  if (changing.value || !item.isEnabled) {
    return;
  }
  editorMode.value = 'edit';
  editingDefinition.value = item;
  editorForm.jobKey = item.jobKey;
  fillDefinition(item);
  clearFieldErrors();
  editorOpen.value = true;
}

function fillDefinition(item: HostJobDefinition): void {
  editorForm.handlerKind = item.handlerKind;
  editorForm.displayName = item.displayName;
  editorForm.description = item.description ?? '';
  editorForm.groupName = item.groupName ?? '';
  editorForm.allowConcurrentExecutions = item.allowConcurrentExecutions;
  editorForm.maxConcurrentExecutions = item.maxConcurrentExecutions ?? undefined;
  loadPolicy(item);
  loadHttpArgs(item.args, editorMode.value === 'copy');
}

function submitEditor(): void {
  if (!editorOpen.value || changing.value || !validateEditor()) return;
  const item = editingDefinition.value;
  const name = editorForm.displayName.trim();
  const group = editorForm.groupName.trim() || null;
  const description = editorForm.description.trim();
  const args = buildHttpArgs();
  // 必须显式清除旧覆盖值，切换为写请求时也不能把隐藏的重试配置带入提交。
  const policy = {
    ...(editorForm.allowConcurrentExecutions && editorForm.maxConcurrentExecutions != null
      ? { maxConcurrentExecutions: editorForm.maxConcurrentExecutions }
      : {}),
    retryCount: !canRetry.value ? 0 : editorForm.retryCount === 'inherit' ? null : editorForm.retryCount,
    retryDelaySeconds: hasCustomRetries.value ? editorForm.retryDelaySeconds ?? null : null,
    executionTimeoutSeconds: editorForm.executionTimeoutSeconds ?? null
  };
  const configure = !item && planAfterCreate.value && canCreateSchedule.value;
  let created: HostJobDefinition | undefined;
  change({
    permission: item ? 'jobs.definitions.update' : 'jobs.definitions.create',
    async write(signal) {
      if (item) {
        await updateHostJobDefinition(item.id, name, description || null, editorForm.handlerKind, args,
          item.version, group, editorForm.allowConcurrentExecutions, policy, signal);
        return t('hostJobs.updateSuccess');
      }
      created = await createHostJobDefinition(editorForm.jobKey.trim(), editorForm.handlerKind, name, args,
        description || undefined, group, editorForm.allowConcurrentExecutions, policy, signal);
      return t('hostJobs.createSuccess');
    },
    success: () => {
      editorOpen.value = false;
      // 两次独立提交。后续取消或保存计划失败时，任务已经创建，不再重发创建请求。
      if (configure && created && canCreateSchedule.value) {
        openPanel('schedules', created);
        startWithCreate.value = true;
      }
    }
  });
}

function toggleMark(id: string, checked: boolean): void {
  marked.value = marked.value.filter(value => value !== id);
  if (checked) marked.value.push(id);
}

function batchSummary({ success, failed, unknown, skipped }: DefinitionBatchReport): string {
  return t('hostJobs.batchResult', { success, failed, unknown, skipped });
}

function batchChange(enabled: boolean): void {
  const rows = (enabled ? toEnable.value : toDisable.value)
    .map(({ id, jobKey, displayName, version }) => ({ id, jobKey, displayName, version }));
  if (!rows.length || loading.value || !batchAvailable.value) return;
  const title = t(enabled ? 'hostJobs.enableSelected' : 'hostJobs.disableSelected', { count: rows.length });
  change({
    permission: enabled ? 'jobs.definitions.enable' : 'jobs.definitions.disable',
    confirm: { title, message: t('hostJobs.confirmBatch', {
      names: rows.map(row => row.displayName + ' (' + row.jobKey + ')').join('、')
    }) },
    async write(signal) {
      const progress = reactive({ total: rows.length, settled: 0, stop: false });
      batchProgress.value = progress;
      batchReport.value = undefined;
      try {
        const report = await runDefinitionBatch(rows, enabled, progress, signal);
        signal.throwIfAborted();
        if (!report.issues.length) return t('hostJobs.batchSuccess', { count: report.success });
        batchReport.value = report;
        return { type: 'warning', message: batchSummary(report) };
      } finally {
        if (batchProgress.value === progress) batchProgress.value = undefined;
      }
    }
  });
}

function setEnabled(item: HostJobDefinition, enabled: boolean): void {
  if (item.isEnabled === enabled) return;
  change({
    permission: enabled ? 'jobs.definitions.enable' : 'jobs.definitions.disable',
    confirm: {
      title: t(enabled ? 'hostJobs.enable' : 'hostJobs.disable'),
      message: t(enabled ? 'hostJobs.confirmEnable' : 'hostJobs.confirmDisable', { name: item.displayName })
    },
    async write(signal) {
      const update = enabled ? enableHostJobDefinition : disableHostJobDefinition;
      await update(item.id, item.version, signal);
      return t(enabled ? 'hostJobs.enableSuccess' : 'hostJobs.disableSuccess');
    }
  });
}

function removeDefinition(item: HostJobDefinition): void {
  if (item.isEnabled) return;
  change({
    permission: 'jobs.definitions.delete',
    confirm: {
      title: t('hostJobs.delete'),
      message: t('hostJobs.confirmDelete', { name: item.displayName })
    },
    async write(signal) {
      await deleteHostJobDefinition(item.id, item.version, signal);
      return t('hostJobs.deleteSuccess');
    }
  });
}

async function submitOnce(ids: string[], signal: AbortSignal): Promise<HostJobExecution> {
  const key = ids.join(',');
  const requestId = submissions.get(key) ?? crypto.randomUUID();
  submissions.set(key, requestId);
  const result = ids.length === 1
    ? await triggerHostJobDefinition(ids[0], signal, requestId)
    : await triggerHostJobChain(ids[0], ids.slice(1), signal, requestId);
  if (submissions.get(key) === requestId) submissions.delete(key);
  return result;
}

function submitChain(steps: HostJobDefinition[]): void {
  const [first, ...rest] = steps;
  if (!first || !rest.length || steps.length > 10 || !chainOpen.value) return;
  let result: HostJobExecution | undefined;
  change({
    permission: 'jobs.definitions.trigger',
    async write(signal) {
      result = await submitOnce(steps.map(step => step.id), signal);
      return t('hostJobs.chainQueued', { count: steps.length });
    },
    success() {
      chainOpen.value = false;
      if (canReadExecutions.value && result) lastTrigger.value = { job: first, result };
    }
  });
}

function trigger(item: HostJobDefinition): void {
  if (!item.isEnabled) return;
  let triggered: HostJobExecution | undefined;
  change({
    permission: 'jobs.definitions.trigger',
    async write(signal) {
      const execution = await submitOnce([item.id], signal);
      if (execution.jobDefinitionId === item.id) triggered = execution;
      const message = t('hostJobs.triggerSuccess') + ' · ' + t(`hostJobExecutions.status.${execution.status}`);
      if (execution.status === 'failed') return { type: 'error', message };
      return message;
    },
    success: () => {
      if (canReadExecutions.value && triggered) lastTrigger.value = { job: item, result: triggered };
    }
  });
}

function toProblem(
  error: unknown,
  fallbackKey: 'hostJobs.loadFailed' | 'hostJobs.operationFailed' = 'hostJobs.operationFailed'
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
  <section v-if="canRead" class="host-jobs-view art-page-stack art-full-height" :aria-busy="loading">
    <header class="jobs-summary">
      <h1 data-route-heading tabindex="-1">{{ t('hostJobs.title') }}</h1>
      <span>{{ t('hostJobs.matches') }} <b>{{ total }}</b></span>
      <span>{{ t('hostJobs.activeOnPage') }} <b class="enabled">{{ enabledCount }}</b></span>
      <span>{{ t('hostJobs.disabledOnPage') }} <b>{{ pagedDefinitions.length - enabledCount }}</b></span>
    </header>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <div v-if="batchProgress" class="run-result" role="status" data-testid="jobs-batch-progress">
      <span>{{ t('hostJobs.batchProgress', { done: batchProgress.settled, total: batchProgress.total }) }}</span>
      <span v-if="batchProgress.stop">{{ t('hostJobs.batchStopping') }}</span>
      <el-button v-else-if="batchProgress.settled + 1 < batchProgress.total" link type="warning"
        data-testid="jobs-batch-stop" @click="batchProgress.stop = true">{{ t('hostJobs.batchStop') }}</el-button>
    </div>
    <section v-if="batchReport" class="batch-failures" data-testid="jobs-batch-failures">
      <div class="batch-actions">
        <strong role="status">{{ t(batchReport.enabled ? 'hostJobs.enable' : 'hostJobs.disable') }} ·
          {{ batchSummary(batchReport) }}</strong>
        <el-button link :disabled="changing" @click="batchReport = undefined">{{ t('hostJobs.dismiss') }}</el-button>
      </div>
      <details>
        <summary>{{ t('hostJobs.batchDetails') }}</summary>
        <div class="batch-issues">
          <article v-for="{ issue, row } in batchIssues" :key="issue.id">
            <strong>{{ t(`hostJobs.batchOutcome.${issue.outcome}`) }}</strong>
            <span translate="no">{{ issue.displayName }} · {{ issue.jobKey }}<template v-if="issue.code"> · {{ issue.code }}</template></span>
            <code translate="no">{{ issue.id }} · v{{ issue.version }}</code>
            <span v-if="row">{{ t('hostJobs.batchCurrent', {
              status: t(row.isEnabled ? 'hostJobs.statusEnabled' : 'hostJobs.statusDisabled'), version: row.version
            }) }}</span>
            <span v-else-if="!loading">{{ t('hostJobs.batchUnavailable') }}</span>
          </article>
        </div>
        <div v-if="reselectable.length" class="batch-actions">
          <span>{{ t('hostJobs.batchReselectHint') }}</span>
          <el-button type="warning" plain size="small" data-testid="jobs-batch-reselect" @click="reselectIssues">
            {{ t('hostJobs.batchReselect', { count: reselectable.length }) }}
          </el-button>
        </div>
      </details>
    </section>
    <div v-if="lastTrigger && canReadExecutions" class="run-result" role="status">
      <span>{{ t('hostJobs.runResult') }} · <b translate="no">{{ lastTrigger.job.displayName }}</b></span>
      <code translate="no">{{ lastTrigger.result.id }}</code>
      <el-button type="primary" link data-testid="host-jobs-follow" @click="openPanel('records', lastTrigger.job, lastTrigger.result)">
        {{ t('hostJobs.follow') }}
      </el-button>
      <el-button link @click="lastTrigger = undefined">{{ t('hostJobs.dismiss') }}</el-button>
    </div>

    <JobTargetBar v-if="targetId !== undefined" :id="targetId" :busy="changing" @clear="clearTarget" />
    <ArtSearchBar v-else
      v-model="searchForm"
      :items="searchItems"
      :default-visible-count="3"
      :search-label="t('configEntries.query')"
      :reset-label="t('configEntries.reset')"
      :expand-label="t('configEntries.expand')"
      :collapse-label="t('configEntries.collapse')"
      @search="handleSearch"
      @reset="resetSearch"
    />

    <el-card class="art-table-card" shadow="never">
      <div ref="tableMainRef" class="art-crud-table-main">
        <ArtTableHeader
          v-model:columns="tableColumns"
          v-model:table-size="tableSize"
          v-model:zebra="tableZebra"
          v-model:border="tableBorder"
          v-model:header-background="tableHeaderBackground"
          :loading="loading"
          full-class="art-crud-table-main"
          layout="refresh,size,fullscreen,columns,settings"
          @refresh="load"
        >
          <template #left>
            <template v-if="batchAvailable && marked.length">
              <el-button v-if="canEnable && toEnable.length" :disabled="loading || changing" type="success" plain
                data-testid="jobs-enable-selected" @click="batchChange(true)">
                {{ t('hostJobs.enableSelected', { count: toEnable.length }) }}
              </el-button>
              <el-button v-if="canDisable && toDisable.length" :disabled="loading || changing" type="warning" plain
                data-testid="jobs-disable-selected" @click="batchChange(false)">
                {{ t('hostJobs.disableSelected', { count: toDisable.length }) }}
              </el-button>
            </template>
            <PermissionGate v-if="targetId === undefined" code="jobs.definitions.create">
              <el-button
                type="primary"
                :icon="Plus"
                data-testid="host-jobs-action-create"
                @click="openCreate"
              >
                {{ t('hostJobs.create') }}
              </el-button>
            </PermissionGate>
            <el-button v-if="canTrigger" :icon="Connection" :disabled="changing" data-testid="host-jobs-chain" @click="chainOpen = true">
              {{ t('hostJobs.chain') }}
            </el-button>
            <el-button v-if="canReadSchedules" :icon="Calendar" data-testid="host-jobs-schedules" @click="openPanel('schedules')">
              {{ t('hostJobSchedules.title') }}
            </el-button>
            <el-button v-if="canReadExecutions" :icon="Clock" @click="openPanel('records')">
              {{ t('hostJobExecutions.title') }}
            </el-button>
            <el-button v-if="canReadHealth" :icon="Monitor" data-testid="host-jobs-health" @click="openPanel('health')">
              {{ t('hostJobHealth.title') }}
            </el-button>
          </template>
        </ArtTableHeader>

        <div class="art-table" :class="{ 'is-empty': pagedDefinitions.length === 0 }">
          <el-table
            v-loading="loading"
            :data="pagedDefinitions"
            :expand-row-keys="expandedIds"
            @expand-change="updateExpansion"
            row-key="id"
            :height="tableHeight"
            :size="tableSize"
            :stripe="tableZebra"
            :border="tableBorder"
            :header-cell-style="tableHeaderCellStyle"
            class="art-crud-data-table"
            :class="{ 'art-table--header-bg': tableHeaderBackground }"
          >
            <!-- @vue-generic {HostJobDefinition} -->
            <el-table-column v-if="batchAvailable" width="42" align="center">
              <template #header>
                <el-checkbox :aria-label="t('hostJobs.selectAll')" data-testid="jobs-select-page"
                  :disabled="loading || changing || !eligible.length" :model-value="!!eligible.length && marked.length === eligible.length"
                  :indeterminate="marked.length > 0 && marked.length < eligible.length"
                  @change="value => marked = value ? eligible.map(job => job.id) : []" />
              </template>
              <template #default="{ row }">
                <el-checkbox v-if="row.isEnabled ? canDisable : canEnable"
                  :aria-label="row.displayName" :disabled="loading || changing" data-testid="jobs-mark"
                  :model-value="marked.includes(row.id)" @change="value => toggleMark(row.id, !!value)" />
              </template>
            </el-table-column>
            <!-- @vue-generic {HostJobDefinition} -->
            <el-table-column v-if="canReadSchedules" type="expand" width="38">
              <template #default="{ row }">
                <HostJobSchedulesView v-if="expandedIds.includes(row.id)" :key="row.id" :definition="row" embedded inline />
              </template>
            </el-table-column>
            <el-table-column :label="t('hostJobSchedules.fieldDefinition')" min-width="180" show-overflow-tooltip>
              <template #default="{ row }">
                <div class="job-identity">
                  <el-icon :class="{ http: row.handlerKind === 'http' }">
                    <Connection v-if="row.handlerKind === 'http'" /><Monitor v-else />
                  </el-icon>
                  <div><strong translate="no">{{ row.displayName }}</strong><code translate="no">{{ row.jobKey }}</code></div>
                </div>
              </template>
            </el-table-column>
            <!-- 状态 -->
            <el-table-column
              :label="t('hostJobs.columnStatus')"
              width="90"
              align="center"
              header-align="center"
            >
              <template #default="{ row }">
                <el-tag :type="row.isEnabled ? 'success' : 'info'" effect="light">
                  {{ t(row.isEnabled ? 'hostJobs.statusEnabled' : 'hostJobs.statusDisabled') }}
                </el-tag>
              </template>
            </el-table-column>

            <el-table-column :label="t('hostJobs.columnHandlerKind')" width="105" align="center">
              <template #default="{ row }">
                <el-tag size="small" effect="plain" translate="no">{{ row.args ? 'HTTP ' + row.args.method : row.handlerKind }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column :label="t('hostJobs.mode')" width="150" align="center">
              <template #default="{ row }">
                {{ row.maxConcurrentExecutions != null
                  ? t('hostJobs.concurrentLimitSummary', { count: row.maxConcurrentExecutions })
                  : t(row.allowConcurrentExecutions ? 'hostJobs.parallel' : 'hostJobs.serial') }}
                <small class="policy-summary">{{ retryLabel(row.args && !['GET', 'HEAD'].includes(row.args.method.toUpperCase()) ? 0 : row.retryCount) }}</small>
                <small v-if="row.executionTimeoutSeconds" class="policy-summary">{{ t('hostJobs.deadlineLabel', { seconds: row.executionTimeoutSeconds }) }}</small>
              </template>
            </el-table-column>

            <!-- 作业分组 -->
            <el-table-column
              v-if="isColumnVisible('groupName')"
              :label="t('hostJobs.columnGroupName')"
              min-width="105"
              align="left"
              header-align="center"
              show-overflow-tooltip
            >
              <template #default="{ row }">
                <el-tag v-if="row.groupName" type="info" effect="plain" translate="no">
                  {{ row.groupName }}
                </el-tag>
                <span v-else>—</span>
              </template>
            </el-table-column>

            <!-- 描述 -->
            <el-table-column
              v-if="isColumnVisible('description')"
              :label="t('hostJobs.columnDescription')"
              min-width="115"
              align="left"
              header-align="center"
              show-overflow-tooltip
            >
              <template #default="{ row }">
                <span translate="no">{{ row.description ?? '—' }}</span>
              </template>
            </el-table-column>

            <!-- 创建时间 -->
            <el-table-column
              v-if="isColumnVisible('createdAt')"
              :label="t('hostJobs.columnCreatedAt')"
              min-width="160"
              align="center"
              header-align="center"
              show-overflow-tooltip
            >
              <template #default="{ row }">
                <span translate="no">{{ formatDateTime(row.createdAtUtc) }}</span>
              </template>
            </el-table-column>

            <!-- @vue-generic {HostJobDefinition} -->
            <el-table-column
              v-if="(canCreate && targetId === undefined) || canReadSchedules || canReadExecutions || canUpdate || canTrigger || canDisable || canEnable || canDelete"
              :label="t('users.columnActions')"
              :width="ART_TABLE_ACTION_COLUMN_WIDTH"
              fixed="right"
              align="center"
            >
              <template #default="{ row }">
                <ArtTableActionGroup>
                  <el-button v-if="canReadSchedules" :icon="Calendar" text bg circle type="primary"
                    data-testid="host-jobs-action-schedules" :title="t('hostJobs.plans')" :aria-label="t('hostJobs.plans')"
                    @click="openPanel('schedules', row)" />
                  <el-button v-if="canReadExecutions" :icon="Timer" text bg circle type="primary"
                    data-testid="host-jobs-action-records" :title="t('hostJobs.viewRecords')" :aria-label="t('hostJobs.viewRecords')"
                    @click="openPanel('records', row)" />
                  <el-button v-if="canTrigger && row.isEnabled" :icon="VideoPlay" text bg circle type="success"
                    data-testid="host-jobs-action-trigger" :title="t('hostJobs.trigger')" :aria-label="t('hostJobs.trigger')"
                    :disabled="changing" @click="trigger(row)" />
                  <PermissionGate v-if="canUpdate && row.isEnabled" code="jobs.definitions.update">
                    <ArtTableActionButton
                      type="edit"
                      test-id="host-jobs-action-edit"
                      :title="t('hostJobs.edit')"
                      :disabled="changing"
                      @click="openEdit(row as HostJobDefinition)"
                    />
                  </PermissionGate>
                  <el-button v-if="row.isEnabled && canDisable" :icon="VideoPause" text bg circle type="warning"
                    data-testid="host-jobs-action-disable" :title="t('hostJobs.disable')" :aria-label="t('hostJobs.disable')"
                    :disabled="changing" @click="setEnabled(row, false)" />
                  <el-button v-if="!row.isEnabled && canEnable" :icon="SwitchButton" text bg circle type="success"
                    data-testid="host-jobs-action-enable" :title="t('hostJobs.enable')" :aria-label="t('hostJobs.enable')"
                    :disabled="changing" @click="setEnabled(row, true)" />
                  <el-button v-if="canCreate && targetId === undefined" :icon="CopyDocument" text bg circle type="primary"
                    data-testid="host-jobs-action-copy" :title="t('hostJobs.copy')" :aria-label="t('hostJobs.copy')"
                    :disabled="changing || loading" @click="openCopy(row)" />
                  <PermissionGate v-if="!row.isEnabled && canDelete" code="jobs.definitions.delete">
                    <ArtTableActionButton
                      type="delete"
                      test-id="host-jobs-action-delete"
                      :title="t('hostJobs.delete')"
                      :disabled="changing"
                      @click="removeDefinition(row)"
                    />
                  </PermissionGate>
                </ArtTableActionGroup>
              </template>
            </el-table-column>

            <template #empty>{{ t('hostJobs.emptyList') }}</template>
          </el-table>

        </div>
        <el-pagination v-if="targetId === undefined" v-model:current-page="page" v-model:page-size="pageSize" :total="total"
          class="art-table-pagination" background layout="total, sizes, prev, pager, next, jumper"
          :page-sizes="[10, 20, 50, 100]" />
      </div>
    </el-card>

    <!-- 编辑器弹窗 -->
    <ArtFormDialog
      v-model:open="editorOpen"
      :title="editorMode === 'copy' ? t('hostJobs.copy') : editorMode === 'create' ? t('hostJobs.createTitle') : t('hostJobs.editTitle')"
      :saving="changing"
      :confirm-label="t('users.confirm')"
      :cancel-label="t('users.cancel')"
      confirm-test-id="host-jobs-editor-submit"
      :show-confirm="editorMode !== 'edit' ? canCreate : canUpdate"
      width="min(880px, calc(100vw - 32px))"
      @confirm="submitEditor"
    >
      <el-form
        ref="editorFormRef"
        data-testid="host-jobs-editor-form"
        :model="editorForm"
        label-position="top"
        class="host-jobs-editor-form art-dialog-form-grid"
      >
        <p v-if="editorMode === 'copy'" class="host-jobs-field-hint art-dialog-form-grid__full" data-testid="host-jobs-copy-hint">
          {{ t('hostJobs.copyHint') }}
          <template v-if="editorForm.handlerKind === JOB_HANDLER_KINDS.http">{{ t('hostJobs.copyHttpHint') }}</template>
        </p>
        <!-- 任务键（创建时可输入） -->
        <el-form-item
          v-if="editorMode !== 'edit'" required
          :label="t('hostJobs.fieldJobKey')"
        >
          <el-input
            v-model="editorForm.jobKey"
            :placeholder="t('hostJobs.fieldJobKeyPlaceholder')"
            :disabled="changing"
          />
        </el-form-item>
        <el-form-item v-else :label="t('hostJobs.fieldJobKey')">
          <el-input v-model="editorForm.jobKey" disabled />
        </el-form-item>

        <el-form-item required :label="t('hostJobs.fieldHandlerKind')">
          <el-select v-model="editorForm.handlerKind" :disabled="changing" style="width: 100%">
            <el-option :label="t('hostJobs.handlerKindPing')" :value="JOB_HANDLER_KINDS.ping" />
            <el-option :label="t('hostJobs.handlerKindHttp')" :value="JOB_HANDLER_KINDS.http" />
          </el-select>
        </el-form-item>

        <template v-if="editorForm.handlerKind === JOB_HANDLER_KINDS.http">
          <el-form-item :label="t('hostJobs.fieldHttpUrl')" required>
            <el-input v-model="editorForm.httpUrl" :disabled="changing" />
          </el-form-item>
          <el-form-item :label="t('hostJobs.fieldHttpMethod')" required>
            <el-select v-model="editorForm.httpMethod" :disabled="changing" style="width: 100%">
              <el-option v-for="method in ['GET', 'HEAD', 'POST', 'PUT', 'PATCH', 'DELETE']" :key="method" :label="method" :value="method" />
            </el-select>
          </el-form-item>

          <el-form-item :label="t('hostJobs.timeout')">
            <ElInputNumber v-model="editorForm.timeout" :min="1" :max="120" :precision="0"
              :placeholder="t('hostJobs.timeoutHint')" :disabled="changing" controls-position="right" />
          </el-form-item>
          <el-form-item :label="t('hostJobs.codes')">
            <el-input v-model="editorForm.codes" placeholder="200, 201, 202, 204" :disabled="changing" />
          </el-form-item>
          <el-form-item :label="t('hostJobs.fieldHttpHeaders')" class="art-dialog-form-grid__full">
            <div class="host-jobs-header-editor">
              <div
                v-for="(row, index) in editorForm.httpHeaders"
                :key="`http-header-${index}`"
                class="host-jobs-header-row"
              >
                <el-input
                  v-model="row.name"
                  :placeholder="t('hostJobs.fieldHeaderName')"
                  :disabled="changing"
                />
                <el-input
                  v-model="row.value"
                  :placeholder="t('hostJobs.fieldHeaderValue')"
                  :disabled="changing"
                />
                <el-button :disabled="changing" @click="removeHttpHeader(index)">
                  {{ t('hostJobs.removeHeader') }}
                </el-button>
              </div>
              <el-button type="primary" plain :disabled="changing" @click="addHttpHeader">
                {{ t('hostJobs.addHeader') }}
              </el-button>
            </div>
          </el-form-item>

          <el-form-item :label="t('hostJobs.fieldSecretHeaders')" class="art-dialog-form-grid__full">
            <p class="host-jobs-field-hint">{{ t('hostJobs.fieldSecretHeadersHint') }}</p>
            <div class="host-jobs-header-editor">
              <div
                v-for="(row, index) in editorForm.secretHeaders"
                :key="`secret-header-${index}`"
                class="host-jobs-header-row"
              >
                <el-input
                  v-model="row.name"
                  :placeholder="t('hostJobs.fieldHeaderName')"
                  :disabled="changing"
                />
                <el-input
                  v-model="row.configKey"
                  :placeholder="t('hostJobs.fieldSecretConfigKey')"
                  :disabled="changing"
                />
                <el-button :disabled="changing" @click="removeSecretHeader(index)">
                  {{ t('hostJobs.removeHeader') }}
                </el-button>
              </div>
              <el-button type="primary" plain :disabled="changing" @click="addSecretHeader">
                {{ t('hostJobs.addSecretHeader') }}
              </el-button>
            </div>
          </el-form-item>
        </template>

        <!-- 显示名称 -->
        <el-form-item
          :label="t('hostJobs.fieldDisplayName')"
          prop="displayName"
          required
          :error="fieldErrors.displayName || undefined"
        >
          <el-input
            v-model="editorForm.displayName"
            :placeholder="t('hostJobs.fieldDisplayName')"
            :disabled="changing"
            @update:model-value="fieldErrors.displayName = validateDisplayName()"
          />
        </el-form-item>

        <!-- 描述 -->
        <el-form-item :label="t('hostJobs.fieldDescription')" class="art-dialog-form-grid__full">
          <el-input
            v-model="editorForm.description"
            :placeholder="t('hostJobs.fieldDescription')"
            type="textarea"
            :rows="3"
            :disabled="changing"
          />
        </el-form-item>

        <!-- 作业分组 -->
        <el-form-item :label="t('hostJobs.fieldGroupName')">
          <el-input
            v-model="editorForm.groupName"
            :placeholder="t('hostJobs.fieldGroupNamePlaceholder')"
            :disabled="changing"
            maxlength="64"
          />
        </el-form-item>

        <section class="art-dialog-form-grid__full execution-policy">
          <strong>{{ t('hostJobs.policy') }}</strong>
          <div class="policy-fields">
            <el-form-item :label="t('hostJobs.retryCount')">
              <el-select v-model="editorForm.retryCount" v-if="canRetry" data-testid="job-retry-count" :disabled="changing">
                <el-option value="inherit" :label="t('hostJobs.retryInherit')" />
                <el-option v-for="value in 10" :key="value" :value="value - 1" :label="retryLabel(value - 1)" />
              </el-select>
              <span v-else>{{ t('hostJobs.retryDisabled') }}</span>
            </el-form-item>
            <el-form-item :label="t('hostJobs.retryDelay')">
              <ElInputNumber v-if="hasCustomRetries" v-model="editorForm.retryDelaySeconds" :min="1" :max="86400"
                :precision="0" controls-position="right" :placeholder="t('hostJobs.workerDefault')"
                :disabled="changing" data-testid="job-retry-delay" />
              <span v-else>{{ canRetry && editorForm.retryCount === 'inherit' ? t('hostJobs.workerDefault') : '—' }}</span>
            </el-form-item>
            <el-form-item :label="t('hostJobs.executionTimeout')">
              <ElInputNumber v-model="editorForm.executionTimeoutSeconds" :min="1" :max="86400"
                :precision="0" controls-position="right" :placeholder="t('hostJobs.noLimit')"
                :disabled="changing" data-testid="job-execution-timeout" />
            </el-form-item>
          </div>
          <small>{{ t(canRetry ? 'hostJobs.retryHint' : 'hostJobs.unsafeRetry') }}</small>
          <small>{{ t('hostJobs.timeoutRule') }}</small>
        </section>

        <!-- 允许重叠执行：默认关闭，对标 Admin.NET Concurrent=false 更安全默认值 -->
        <el-form-item
          v-if="editorMode !== 'edit' ? canCreate : canUpdate"
          :label="t('hostJobs.fieldAllowConcurrentExecutions')"
        >
          <el-switch
            v-model="editorForm.allowConcurrentExecutions"
            :disabled="changing"
            data-testid="host-jobs-allow-concurrent"
          />
        </el-form-item>
        <el-form-item v-if="editorForm.allowConcurrentExecutions && (editorMode === 'edit' ? canUpdate : canCreate)"
          :label="t('hostJobs.fieldMaxConcurrentExecutions')">
          <ElInputNumber v-model="editorForm.maxConcurrentExecutions" :min="2" :max="64" :precision="0"
            :disabled="changing" data-testid="job-max-concurrent" />
          <small class="host-jobs-field-hint">{{ t('hostJobs.concurrentLimitHint') }}</small>
        </el-form-item>
        <el-form-item v-if="editorMode !== 'edit' && canCreateSchedule" class="art-dialog-form-grid__full">
          <ElCheckbox v-model="planAfterCreate" data-testid="host-jobs-plan-after-create" :disabled="changing">
            {{ t('hostJobs.planAfterCreate') }}
          </ElCheckbox>
          <small v-if="planAfterCreate" class="host-jobs-field-hint">{{ t('hostJobs.planSeparate') }}</small>
        </el-form-item>
      </el-form>
    </ArtFormDialog>

    <JobChainDialog v-if="chainOpen && canTrigger" :saving="changing" @cancel="chainOpen = false" @submit="submitChain" />
    <ArtFormDialog v-if="confirmation?.confirm" :open="true" :title="confirmation.confirm.title"
      :confirm-label="confirmation.confirm.title" :cancel-label="t('users.cancel')"
      @update:open="confirmation = undefined" @confirm="confirmChange">
      {{ confirmation.confirm.message }}
    </ArtFormDialog>
    <el-drawer :model-value="!!panel" :title="panelTitle" size="min(1160px, 100vw)" append-to-body
      destroy-on-close @update:model-value="panel = undefined">
      <HostJobSchedulesView v-if="panel === 'schedules' && canReadSchedules" :definition="selected" :start-with-create="startWithCreate" embedded />
      <HostJobExecutionsView v-if="panel === 'records' && canReadExecutions" :definition="selected" :initial-execution="initialExecution" embedded />
      <HostJobHealthView v-if="panel === 'health' && canReadHealth" embedded />
    </el-drawer>
  </section>
</template>

<style scoped>
.batch-failures {
  padding: 8px 14px;
  background: var(--el-color-warning-light-9);
  border-radius: 8px;
  font-size: 13px;
  overflow-wrap: anywhere;
}
.batch-actions { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 6px; }
.batch-failures summary { cursor: pointer; padding-block: 5px; }
.batch-issues { max-height: min(23vh, 200px); overflow: auto; margin-bottom: 6px; }
.batch-issues article { display: flex; flex-wrap: wrap; gap: 4px 12px; padding: 6px 0; border-top: 1px solid var(--el-border-color); }
.batch-issues code { color: var(--el-text-color-secondary); }
.host-jobs-editor-form {
  padding-top: 8px;
}

.host-jobs-header-editor {
  display: flex;
  flex-direction: column;
  gap: 8px;
  width: 100%;
}

.host-jobs-header-row {
  display: grid;
  grid-template-columns: 1fr 1fr auto;
  gap: 8px;
  align-items: center;
}

.host-jobs-field-hint {
  margin: 0 0 8px;
  color: var(--el-text-color-secondary);
  font-size: 12px;
  line-height: 1.4;
}

.run-result { display: flex; flex-wrap: wrap; gap: 8px 14px; align-items: center; margin-bottom: 10px; padding: 8px 14px; background: var(--el-color-primary-light-9); border-radius: 8px; font-size: 13px; overflow-wrap: anywhere; }
.run-result code { margin-right: auto; }
.execution-policy { display: grid; gap: 6px; min-width: 0; padding: 14px; background: var(--el-fill-color-light); border-radius: 8px; }
.policy-fields { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 186px), 1fr)); gap: 12px; }
.policy-fields :deep(.el-input-number) { width: 100%; }
.policy-summary, .execution-policy small { display: block; color: var(--el-text-color-secondary); line-height: 1.55; }
.jobs-summary { margin-bottom: 12px; }
.host-jobs-view :deep(.art-table-header) { flex-wrap: wrap; }
.host-jobs-view :deep(.art-table-header__left .el-button) { margin: 0; }
.jobs-summary, .job-identity { display: flex; align-items: center; gap: 12px; }
.jobs-summary { flex-wrap: wrap; gap: 8px 24px; font-size: 13px; color: var(--el-text-color-regular); }
.jobs-summary h1 { margin: 0 auto 0 0; font-size: 20px; color: var(--el-text-color-primary); }
.jobs-summary b { margin-left: 4px; font-size: 18px; font-variant-numeric: tabular-nums; }
.jobs-summary .enabled { color: var(--el-color-success); }
.job-identity .el-icon { flex: none; width: 32px; height: 32px; border-radius: 8px; color: var(--el-color-primary); background: var(--el-color-primary-light-9); }
.job-identity .http { background: var(--el-color-success-light-9); color: var(--el-color-success); }
.job-identity div { min-width: 0; }
.job-identity strong, .job-identity code { display: block; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.job-identity code { color: var(--el-text-color-secondary); font-size: 12px; }
.host-jobs-view :deep(.art-table-action-group .el-button) { margin: 0; }
@media (max-width: 680px) {
  .jobs-summary h1 { width: 100%; }
  .host-jobs-view :deep(.art-table-header__left) { width: 100%; }
  .host-jobs-view :deep(.art-table-pagination > :is(.el-pagination__sizes, .el-pagination__jump)) { display: none; }
  .host-jobs-view :deep(.el-table-fixed-column--right) { position: static !important; }
  .jobs-summary { gap: 6px 12px; }
}
</style>
