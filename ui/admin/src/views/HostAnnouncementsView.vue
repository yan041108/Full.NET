<script setup lang="ts">
import { computed, shallowRef, toRaw, reactive, ref, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElDialog,
  ElForm,
  ElFormItem,
  ElInput,
  ElMessageBox,
  ElPagination,
  ElTable,
  ElTableColumn,
  ElTag,
  ElSelect,
  ElOption,
  ElTreeSelect
} from 'element-plus';
import { Plus } from '@element-plus/icons-vue';
import type { FormInstance } from 'element-plus';
import type {
  FullNetProblemDetails,
  HostAnnouncement,
  HostAnnouncementReadReceipt,
  HostAnnouncementReadStats,
  HostAnnouncementTargetOrganization,
  HostUser,
  AnnouncementAudienceKind,
  AnnouncementKind
} from '@fullnet/client-contracts';
import { isFullNetProblemDetails } from '@fullnet/client-contracts';
import ArtFormDialog from '../framework/art-design/components/ArtFormDialog.vue';
import ArtSearchBar, { type ArtSearchBarItem } from '../framework/art-design/components/ArtSearchBar.vue';
import ArtTableActionButton from '../framework/art-design/components/ArtTableActionButton.vue';
import ArtTableActionGroup from '../framework/art-design/components/ArtTableActionGroup.vue';
import ArtTableHeader, { type ArtTableColumnOption } from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import { useAnnouncementScope } from '../composables/useAnnouncementScope';
import { useAnnouncementAudience } from '../composables/useAnnouncementAudience';
import { showProblem, showSuccess, showWarning } from '../feedback/fullNetMessage';
import PermissionGate from '../components/PermissionGate.vue';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  changeHostAnnouncementArchiveState,
  createHostAnnouncement,
  getHostAnnouncementReadStats,
  listHostAnnouncementReadReceipts,
  listHostAnnouncements,
  publishHostAnnouncement,
  retractHostAnnouncement,
  updateHostAnnouncement
} from '../api/host-announcements';
import { useNotificationsRealtime } from '../notifications/realtime';

defineOptions({ name: 'HostAnnouncementsView' });

type EditorMode = 'create' | 'edit';
type AnnouncementTableColumnKey = 'status' | 'content' | 'createdAt' | 'publishedAt';

interface AppliedFilters {
  title: string;
  status: '' | 'draft' | 'published' | 'retracted';
  kind: '' | AnnouncementKind;
  audienceKind: '' | AnnouncementAudienceKind;
}

const session = useSessionStore();
const { t, locale } = useAdminI18n();
const pagedItems = shallowRef<HostAnnouncement[]>([]);
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const archivedOnly = ref(false);
const loading = ref(false);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const searchForm = ref<Record<string, string | undefined>>({});
const appliedFilters = ref<AppliedFilters>({ title: '', status: '', kind: '', audienceKind: '' });
const editorOpen = ref(false);
const editorMode = ref<EditorMode>('create');
const editingItem = shallowRef<HostAnnouncement | null>(null);
const editorFormRef = ref<FormInstance>();
const editorForm = reactive({
  title: '',
  content: '',
  kind: 'announcement' as AnnouncementKind,
  audienceKind: 'all' as AnnouncementAudienceKind,
  targetUserIds: [] as string[],
  targetOrganizations: [] as HostAnnouncementTargetOrganization[]
});
const fieldErrors = reactive({ title: '', content: '', targetAudience: '' });
const scope = useAnnouncementScope('notifications.announcements.read', resetView, load);
const { canRead } = scope;
const {
  canChooseUsers, canChooseOrganizations, editorOrgTenantId, editorOrgUnitIds,
  hostUserOptions, orgTenants, orgUnitTreeOptions, hostUsersLoading, orgTenantsLoading, orgUnitsLoading,
  nextUserPage, nextTenantPage, nextUnitPage, loadUsers, loadTenants, loadUnits
} = useAnnouncementAudience(scope, editorOpen, editorForm);
const busy = computed(() => loading.value || changing.value);
const editorStale = ref(false);
const columnVisibility = ref<Record<AnnouncementTableColumnKey, boolean>>({
  status: true,
  content: true,
  createdAt: true,
  publishedAt: true
});
const notificationsRealtime = useNotificationsRealtime();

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

const tableColumns = computed<ArtTableColumnOption[]>({
  get: () => [
    { key: 'status', label: t('users.status'), visible: columnVisibility.value.status },
    { key: 'content', label: t('hostAnnouncements.fieldContent'), visible: columnVisibility.value.content },
    {
      key: 'createdAt',
      label: t('hostAnnouncements.createdAt'),
      visible: columnVisibility.value.createdAt
    },
    {
      key: 'publishedAt',
      label: t('hostAnnouncements.publishedAt'),
      visible: columnVisibility.value.publishedAt
    }
  ],
  set: columns => {
    for (const column of columns) {
      if (column.key in columnVisibility.value) {
        columnVisibility.value[column.key as AnnouncementTableColumnKey] = column.visible !== false;
      }
    }
  }
});

const searchItems = computed<ArtSearchBarItem[]>(() => [
  {
    key: 'title',
    label: t('hostAnnouncements.fieldTitle'),
    placeholder: t('hostAnnouncements.searchTitlePlaceholder')
  },
  {
    key: 'status',
    label: t('users.status'),
    type: 'select',
    placeholder: t('hostAnnouncements.searchStatusPlaceholder'),
    options: [
      { label: t('hostAnnouncements.statusDraft'), value: 'draft' },
      { label: t('hostAnnouncements.statusPublished'), value: 'published' },
      { label: t('hostAnnouncements.statusRetracted'), value: 'retracted' }
    ]
  },
  {
    key: 'kind',
    label: t('hostAnnouncements.fieldKind'),
    type: 'select',
    options: [
      { label: t('hostAnnouncements.kindNotice'), value: 'notice' },
      { label: t('hostAnnouncements.kindAnnouncement'), value: 'announcement' }
    ]
  },
  {
    key: 'audienceKind',
    label: t('hostAnnouncements.fieldAudience'),
    type: 'select',
    options: [
      { label: t('hostAnnouncements.audienceAll'), value: 'all' },
      { label: t('hostAnnouncements.audienceUsers'), value: 'users' },
      { label: t('hostAnnouncements.audienceOrganizations'), value: 'organizations' }
    ]
  }
]);

const canCreate = computed(() => session.can('notifications.announcements.create'));
const canUpdate = computed(() => session.can('notifications.announcements.update'));
const canPublish = computed(() => session.can('notifications.announcements.publish'));
const canRetract = computed(() => session.can('notifications.announcements.retract'));
const canArchive = computed(() => session.can('notifications.announcements.archive'));
const canRestore = computed(() => session.can('notifications.announcements.restore'));
const canReadStats = computed(() => session.can('notifications.announcements.read_stats'));
const readStatsOpen = ref(false);
const readStatsLoading = ref(false);
const readStatsItem = ref<HostAnnouncement | null>(null);
const readStats = ref<HostAnnouncementReadStats | null>(null);
const readReceipts = ref<HostAnnouncementReadReceipt[]>([]);
const readReceiptPage = ref(1);
const readReceiptPageSize = ref(20);
const readReceiptTotal = ref(0);

watch(notificationsRealtime.announcementRevision, () => {
  if (!changing.value) void load();
});

watch(() => editorForm.audienceKind, () => { fieldErrors.targetAudience = ''; });
watch(editorOrgUnitIds, () => { fieldErrors.targetAudience = ''; });

function resetView(): void {
  editorOpen.value = false;
  editingItem.value = null;
  editorStale.value = false;
  editorForm.title = editorForm.content = '';
  editorForm.audienceKind = 'all';
  resetEditorTargets();
  clearFieldErrors();
  closeReadStats();
  pagedItems.value = [];
  page.value = 1;
  pageSize.value = 20;
  total.value = 0;
  archivedOnly.value = loading.value = changing.value = false;
  problem.value = undefined;
  searchForm.value = {};
  appliedFilters.value = { title: '', status: '', kind: '', audienceKind: '' };
}

function isColumnVisible(key: AnnouncementTableColumnKey): boolean {
  return columnVisibility.value[key];
}

function rowIndex(index: number): number {
  return (page.value - 1) * pageSize.value + index + 1;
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

function statusLabel(status: HostAnnouncement['status']): string {
  if (status === 'published') {
    return t('hostAnnouncements.statusPublished');
  }
  if (status === 'retracted') {
    return t('hostAnnouncements.statusRetracted');
  }
  return t('hostAnnouncements.statusDraft');
}

function statusTagType(status: HostAnnouncement['status']): 'success' | 'info' | 'warning' {
  if (status === 'published') {
    return 'success';
  }
  if (status === 'retracted') {
    return 'warning';
  }
  return 'info';
}

function resetPage(): void {
  page.value = 1;
}

function clearFieldErrors(): void {
  fieldErrors.title = '';
  fieldErrors.content = '';
  fieldErrors.targetAudience = '';
}

function resetEditorTargets(): void {
  editorForm.targetUserIds = [];
  editorForm.targetOrganizations = [];
}

function hostUserLabel(user: HostUser): string {
  return `${user.displayName} (${user.username})`;
}

function formatAudienceSummary(item: HostAnnouncement): string {
  if (item.audienceKind === 'users') {
    return t('hostAnnouncements.audienceSummaryUsers', { count: item.targetUserIds.length });
  }
  if (item.audienceKind === 'organizations') {
    return t('hostAnnouncements.audienceSummaryOrganizations', {
      count: item.targetOrganizations.length
    });
  }
  return t('hostAnnouncements.audienceAll');
}

function buildAudiencePayload():
  | { targetUserIds: string[] }
  | { targetOrganizations: HostAnnouncementTargetOrganization[] }
  | Record<string, never> {
  if (editorForm.audienceKind === 'users') {
    return { targetUserIds: [...editorForm.targetUserIds] };
  }
  if (editorForm.audienceKind === 'organizations') {
    return { targetOrganizations: [...editorForm.targetOrganizations] };
  }
  return {};
}

function validateTargetAudience(): string {
  if (editorForm.audienceKind === 'users' && editorForm.targetUserIds.length === 0) {
    return t('hostAnnouncements.targetAudienceRequired');
  }
  if (editorForm.audienceKind === 'organizations' && editorForm.targetOrganizations.length === 0) {
    return t('hostAnnouncements.targetAudienceRequired');
  }
  return '';
}

function validateTitle(): string {
  const title = editorForm.title.trim();
  if (!title) {
    return t('hostAnnouncements.titleRequired');
  }
  if (title.length > 200) {
    return t('hostAnnouncements.titleInvalid');
  }
  return '';
}

function validateContent(): string {
  const content = editorForm.content.trim();
  if (!content) {
    return t('hostAnnouncements.contentRequired');
  }
  if (content.length > 4000) {
    return t('hostAnnouncements.contentInvalid');
  }
  return '';
}

function applyFieldErrors(): boolean {
  fieldErrors.title = validateTitle();
  fieldErrors.content = validateContent();
  fieldErrors.targetAudience = validateTargetAudience();
  return !fieldErrors.title && !fieldErrors.content && !fieldErrors.targetAudience;
}

async function load(afterWrite = false): Promise<void> {
  if (changing.value && !afterWrite) return;
  const request = scope.begin('list');
  if (!request) return;
  loading.value = true;
  problem.value = undefined;
  try {
    const response = await listHostAnnouncements({
      page: page.value, pageSize: pageSize.value, ...appliedFilters.value, archived: archivedOnly.value
    }, request.signal);
    if (!request.current()) return;
    if (response.page !== page.value || response.pageSize !== pageSize.value) throw new Error();
    pagedItems.value = response.items;
    total.value = response.total;
    const edit = editingItem.value;
    if (editorOpen.value && edit && !response.items.some(row => row.id === edit.id && row.version === edit.version)) {
      editorStale.value = true;
    }
    const stats = readStatsItem.value;
    if (stats && !response.items.some(row => row.id === stats.id && row.version === stats.version)) closeReadStats();
  } catch (error) {
    if (!request.current()) return;
    pagedItems.value = [];
    total.value = 0;
    if (editingItem.value) editorStale.value = true;
    closeReadStats();
    problem.value = isFullNetProblemDetails(error) ? error
      : { status: 500, code: 'client.host_announcement_failed', title: t('hostAnnouncements.loadFailed') };
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

function toggleArchiveList(): void {
  if (busy.value) return;
  archivedOnly.value = !archivedOnly.value;
  resetPage();
  pagedItems.value = [];
  total.value = 0;
  void load();
}

function handleSearch(params: Record<string, string | undefined>): void {
  if (changing.value) return;
  appliedFilters.value = {
    title: params.title ?? '',
    status: (params.status as AppliedFilters['status']) ?? '',
    kind: (params.kind as AppliedFilters['kind']) ?? '',
    audienceKind: (params.audienceKind as AppliedFilters['audienceKind']) ?? ''
  };
  resetPage();
  void load();
}

function resetSearch(): void {
  if (changing.value) return;
  appliedFilters.value = { title: '', status: '', kind: '', audienceKind: '' };
  resetPage();
  void load();
}

function openCreate(): void {
  if (busy.value || archivedOnly.value || !canRead.value || !canCreate.value) return;
  editorStale.value = false;
  editorMode.value = 'create';
  editingItem.value = null;
  editorForm.title = '';
  editorForm.content = '';
  editorForm.kind = 'announcement';
  editorForm.audienceKind = 'all';
  resetEditorTargets();
  clearFieldErrors();
  editorOpen.value = true;
}

function openEdit(row: HostAnnouncement): void {
  const item = toRaw(row);
  if (busy.value || !canUpdate.value || !pagedItems.value.includes(item)
    || item.status !== 'draft' || item.archivedAtUtc != null) return;
  editorStale.value = false;
  editorMode.value = 'edit';
  editingItem.value = item;
  editorForm.title = item.title;
  editorForm.content = item.content;
  editorForm.kind = item.kind;
  editorForm.audienceKind = item.audienceKind;
  editorForm.targetUserIds = [...item.targetUserIds];
  editorForm.targetOrganizations = item.targetOrganizations.map(target => ({ ...target }));
  clearFieldErrors();
  editorOpen.value = true;
}

function sameAudience(saved: HostAnnouncement): boolean {
  if (saved.audienceKind !== editorForm.audienceKind) return false;
  const key = (target: HostAnnouncementTargetOrganization) => target.tenantId + '/' + target.organizationUnitId;
  const actual = [...saved.targetUserIds, ...saved.targetOrganizations.map(key)].sort();
  const expected = [...editorForm.targetUserIds, ...editorForm.targetOrganizations.map(key)].sort();
  return actual.length === expected.length && actual.every((value, index) => value === expected[index]);
}

async function submitEditor(): Promise<void> {
  if (busy.value || editorStale.value || !editorOpen.value || archivedOnly.value) return;
  const item = editingItem.value;
  if (item && !pagedItems.value.some(row => row.id === item.id && row.version === item.version && row.status === 'draft')) return;
  editorForm.title = editorForm.title.trim();
  editorForm.content = editorForm.content.trim();
  if (!applyFieldErrors()) {
    showWarning(fieldErrors.title || fieldErrors.content || fieldErrors.targetAudience);
    return;
  }
  const request = scope.begin('write', item ? 'notifications.announcements.update' : 'notifications.announcements.create');
  if (!request) return;
  changing.value = true;
  const draft = {
    title: editorForm.title, content: editorForm.content, kind: editorForm.kind,
    audienceKind: editorForm.audienceKind, ...buildAudiencePayload()
  };
  try {
    const saved = item
      ? await updateHostAnnouncement(item.id, { ...draft, version: item.version }, request.signal)
      : await createHostAnnouncement(draft, request.signal);
    if (!request.current()) return;
    if ((item && saved.id !== item.id) || saved.version !== (item?.version ?? 0) + 1
      || saved.status !== 'draft' || saved.archivedAtUtc || saved.title !== draft.title
      || saved.content !== draft.content || saved.kind !== draft.kind || !sameAudience(saved)) {
      editorStale.value = true;
      showWarning(t('hostAnnouncements.receiptMismatch'));
      return;
    }
    editorOpen.value = false;
    showSuccess(t(item ? 'hostAnnouncements.updateSuccess' : 'hostAnnouncements.createSuccess'));
    await load(true);
  } catch (error) {
    if (!request.current()) return;
    if (item && isFullNetProblemDetails(error) && [404, 409].includes(error.status)) editorStale.value = true;
    showProblem(error, t('hostAnnouncements.operationFailed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

type RowAction = 'publish' | 'retract' | 'archive' | 'restore';

async function changeState(row: HostAnnouncement, action: RowAction): Promise<void> {
  const item = toRaw(row);
  const archiveAction = action === 'archive' || action === 'restore';
  if (busy.value || !pagedItems.value.includes(item) || !!item.archivedAtUtc !== (action === 'restore')
    || (archiveAction ? item.status === 'published' : item.status !== (action === 'publish' ? 'draft' : 'published'))) return;
  const request = scope.begin('write', 'notifications.announcements.' + action);
  if (!request) return;
  const label = archiveAction
    ? t(action === 'archive' ? 'hostDocumentItems.archive' : 'hostDocumentItems.restore')
    : t(action === 'publish' ? 'hostAnnouncements.publish' : 'hostAnnouncements.retract');
  changing.value = true;
  try {
    const confirmed = await ElMessageBox.confirm(
      archiveAction ? item.title : t(action === 'publish' ? 'hostAnnouncements.confirmPublish' : 'hostAnnouncements.confirmRetract',
        { title: item.title }),
      label, { type: 'warning', confirmButtonText: label, cancelButtonText: t('users.cancel') }
    ).then(() => true, () => false);
    if (!confirmed || !request.current() || !pagedItems.value.includes(item)) return;
    const saved = archiveAction
      ? await changeHostAnnouncementArchiveState(item.id, item.version, action === 'archive', request.signal)
      : await (action === 'publish' ? publishHostAnnouncement : retractHostAnnouncement)(item.id, item.version, request.signal);
    if (!request.current()) return;
    const expectedStatus = archiveAction ? item.status : action === 'publish' ? 'published' : 'retracted';
    if (saved.id !== item.id || saved.version !== item.version + 1 || saved.status !== expectedStatus
      || !!saved.archivedAtUtc !== (action === 'archive')) {
      showWarning(t('hostAnnouncements.receiptMismatch'));
    } else {
      showSuccess(t(archiveAction ? 'common.saved' : action === 'publish'
        ? 'hostAnnouncements.publishSuccess' : 'hostAnnouncements.retractSuccess'));
      if (archiveAction && pagedItems.value.length === 1 && page.value > 1) page.value--;
    }
    await load(true);
  } catch (error) {
    if (!request.current()) return;
    showProblem(error, t('hostAnnouncements.operationFailed'));
    if (isFullNetProblemDetails(error) && [404, 409].includes(error.status)) await load(true);
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

function canShowReadStats(status: HostAnnouncement['status']): boolean {
  return status === 'published' || status === 'retracted';
}

function receiptUserLabel(receipt: HostAnnouncementReadReceipt): string {
  if (receipt.displayName?.trim()) {
    return receipt.displayName;
  }
  if (receipt.username?.trim()) {
    return receipt.username;
  }
  return receipt.userId;
}

async function openReadStats(item: HostAnnouncement): Promise<void> {
  if (busy.value || !pagedItems.value.includes(toRaw(item)) || !canReadStats.value || !canShowReadStats(item.status)) {
    return;
  }
  closeReadStats();
  readStatsItem.value = item;
  readStatsOpen.value = true;
  readReceiptPage.value = 1;
  await loadReadStats();
}

async function loadReadStats(): Promise<void> {
  const item = readStatsItem.value;
  if (!readStatsOpen.value || !item) return;
  const request = scope.begin('stats', 'notifications.announcements.read_stats');
  if (!request) return;
  readStatsLoading.value = true;
  readReceipts.value = [];
  try {
    const [stats, receipts] = await Promise.all([
      getHostAnnouncementReadStats(item.id, request.signal),
      listHostAnnouncementReadReceipts(item.id, readReceiptPage.value, readReceiptPageSize.value, request.signal)
    ]);
    if (!request.current()) return;
    if (receipts.page !== readReceiptPage.value || receipts.pageSize !== readReceiptPageSize.value) throw new Error();
    readStats.value = stats;
    readReceipts.value = receipts.items;
    readReceiptTotal.value = receipts.total;
  } catch (error) {
    if (!request.current()) return;
    closeReadStats();
    showProblem(error, t('hostAnnouncements.readStatsLoadFailed'));
  } finally {
    if (request.current()) readStatsLoading.value = false;
    request.finish();
  }
}

function closeReadStats(): void {
  scope.cancel('stats');
  readStatsLoading.value = false;
  readStatsOpen.value = false;
  readStatsItem.value = null;
  readStats.value = null;
  readReceipts.value = [];
  readReceiptPage.value = 1;
  readReceiptTotal.value = 0;
}

async function handleReadReceiptPageChange(nextPage: number): Promise<void> {
  readReceiptPage.value = nextPage;
  await loadReadStats();
}

</script>

<template>
  <section class="host-announcements-view art-page-stack art-full-height" :aria-busy="loading">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('hostAnnouncements.title') }}</h1>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <ArtSearchBar
      v-if="canRead"
      v-model="searchForm"
      :items="searchItems"
      :default-visible-count="2"
      :search-label="t('hostAnnouncements.query')"
      :reset-label="t('hostAnnouncements.reset')"
      :expand-label="t('hostAnnouncements.expand')"
      :collapse-label="t('hostAnnouncements.collapse')"
      @search="handleSearch"
      @reset="resetSearch"
    />

    <el-card v-if="canRead" class="art-table-card" shadow="never">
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
          @refresh="load()"
        >
          <template #left>
            <PermissionGate v-if="!archivedOnly" code="notifications.announcements.create">
              <el-button
                type="primary"
                plain
                :icon="Plus"
                :disabled="busy"
                data-testid="host-announcements-action-create"
                @click="openCreate"
              >
                {{ t('hostAnnouncements.addAnnouncement') }}
              </el-button>
            </PermissionGate>
            <el-button
              data-testid="host-announcements-toggle-archive"
              :type="archivedOnly ? 'primary' : 'default'"
              :aria-pressed="archivedOnly"
              :disabled="loading || changing"
              @click="toggleArchiveList"
            >
              {{ t('inboxMessages.archived') }}
            </el-button>
          </template>
        </ArtTableHeader>

        <div class="art-table" :class="{ 'is-empty': pagedItems.length === 0 }">
          <el-table
            v-loading="loading"
            :data="pagedItems"
            :height="tableHeight"
            :size="tableSize"
            :stripe="tableZebra"
            :border="tableBorder"
            :header-cell-style="tableHeaderCellStyle"
            class="art-crud-data-table"
            :class="{ 'art-table--header-bg': tableHeaderBackground }"
          >
            <el-table-column :label="t('users.columnIndex')" width="72" align="center">
              <template #default="{ $index }">{{ rowIndex($index) }}</template>
            </el-table-column>

            <el-table-column :label="t('hostAnnouncements.fieldTitle')" min-width="200">
              <template #default="{ row }">
                <div class="art-crud-table-row">
                  <span class="art-crud-table-row__avatar">{{ row.title.slice(0, 2).toUpperCase() }}</span>
                  <div>
                    <div class="art-crud-table-row__name" translate="no">{{ row.title }}</div>
                  </div>
                </div>
              </template>
            </el-table-column>

            <el-table-column
              v-if="isColumnVisible('status')"
              :label="t('users.status')"
              width="100"
              align="center"
            >
              <template #default="{ row }">
                <el-tag :type="statusTagType(row.status)">
                  {{ statusLabel(row.status) }}
                </el-tag>
              </template>
            </el-table-column>

            <!-- Element Plus 将表格插槽行推断为 DefaultRow；这里按数据源契约单层收窄为公告。 -->
            <el-table-column :label="t('hostAnnouncements.fieldAudience')" min-width="120">
              <template #default="{ row }">{{ formatAudienceSummary(row as HostAnnouncement) }}</template>
            </el-table-column>

            <el-table-column
              v-if="isColumnVisible('content')"
              :label="t('hostAnnouncements.fieldContent')"
              min-width="240"
              show-overflow-tooltip
            >
              <template #default="{ row }">{{ row.content }}</template>
            </el-table-column>

            <el-table-column
              v-if="isColumnVisible('createdAt')"
              :label="t('hostAnnouncements.createdAt')"
              width="160"
              align="center"
            >
              <template #default="{ row }">
                <span translate="no">{{ formatDateTime(row.createdAtUtc) }}</span>
              </template>
            </el-table-column>

            <el-table-column
              v-if="isColumnVisible('publishedAt')"
              :label="t('hostAnnouncements.publishedAt')"
              width="160"
              align="center"
            >
              <template #default="{ row }">
                <span translate="no">{{ formatDateTime(row.publishedAtUtc) }}</span>
              </template>
            </el-table-column>

            <el-table-column
              :label="t('users.columnActions')"
              width="220"
              fixed="right"
              align="center"
            >
              <template #default="{ row }">
                <ArtTableActionGroup>
                  <PermissionGate v-if="row.status === 'draft' && !row.archivedAtUtc" code="notifications.announcements.update">
                    <ArtTableActionButton
                      type="edit"
                      test-id="host-announcements-edit"
                      :title="t('hostAnnouncements.edit')"
                      :disabled="busy"
                  @click="openEdit(row as HostAnnouncement)"
                    />
                  </PermissionGate>
                  <PermissionGate v-if="row.status === 'draft' && !row.archivedAtUtc" code="notifications.announcements.publish">
                    <ArtTableActionButton
                      type="view"
                      test-id="host-announcements-publish"
                      :title="t('hostAnnouncements.publish')"
                      :disabled="busy"
                  @click="changeState(row as HostAnnouncement, 'publish')"
                    />
                  </PermissionGate>
                  <PermissionGate v-if="row.status === 'published'" code="notifications.announcements.retract">
                    <ArtTableActionButton
                      type="delete"
                      test-id="host-announcements-retract"
                      :title="t('hostAnnouncements.retract')"
                      :disabled="busy"
                  @click="changeState(row as HostAnnouncement, 'retract')"
                    />
                  </PermissionGate>
                  <PermissionGate v-if="canShowReadStats(row.status)" code="notifications.announcements.read_stats">
                    <el-button
                      plain
                      size="small"
                      data-testid="host-announcements-read-stats"
                      :disabled="busy"
                      @click="openReadStats(row as HostAnnouncement)"
                    >
                      {{ t('hostAnnouncements.readStats') }}
                    </el-button>
                  </PermissionGate>
                  <PermissionGate v-if="row.status !== 'published' && !row.archivedAtUtc" code="notifications.announcements.archive">
                    <el-button plain size="small" data-testid="host-announcements-archive" :disabled="busy"
                      @click="changeState(row as HostAnnouncement, 'archive')">
                      {{ t('hostDocumentItems.archive') }}
                    </el-button>
                  </PermissionGate>
                  <PermissionGate v-if="row.archivedAtUtc" code="notifications.announcements.restore">
                    <el-button plain size="small" data-testid="host-announcements-restore" :disabled="busy"
                      @click="changeState(row as HostAnnouncement, 'restore')">
                      {{ t('hostDocumentItems.restore') }}
                    </el-button>
                  </PermissionGate>
                </ArtTableActionGroup>
              </template>
            </el-table-column>

            <template #empty><span v-if="!loading && !problem">{{ t('hostAnnouncements.emptyList') }}</span></template>
          </el-table>

          <div class="art-table__pagination center custom-pagination">
            <el-pagination
              v-model:current-page="page"
              class="art-table-pagination"
              :disabled="busy"
              @change="load()"
              v-model:page-size="pageSize"
              :total="total"
              background
              layout="total, sizes, prev, pager, next, jumper"
              :page-sizes="[10, 20, 50, 100]"
            />
          </div>
        </div>
      </div>
    </el-card>

    <ArtFormDialog
      v-if="canRead"
      v-model:open="editorOpen"
      :title="editorMode === 'create' ? t('hostAnnouncements.createDialogTitle') : t('hostAnnouncements.editDialogTitle')"
      :saving="changing"
      :confirm-disabled="busy || editorStale"
      :confirm-label="t('users.confirm')"
      :cancel-label="t('users.cancel')"
      confirm-test-id="host-announcements-editor-submit"
      :show-confirm="editorMode === 'create' ? canCreate : canUpdate"
      width="min(760px, calc(100vw - 32px))"
      @confirm="submitEditor"
    >
      <el-form
        ref="editorFormRef"
        data-testid="host-announcements-editor-form"
        :model="editorForm"
        :disabled="changing || editorStale"
        label-position="top"
        class="host-announcements-editor-form art-dialog-form-grid"
      >
        <el-form-item
          :label="t('hostAnnouncements.fieldTitle')"
          prop="title"
          required
          class="art-dialog-form-grid__full"
          :error="fieldErrors.title || undefined"
        >
          <el-input
            v-model="editorForm.title"
            maxlength="200"
            data-testid="host-announcements-title"
            @update:model-value="fieldErrors.title = validateTitle()"
          />
        </el-form-item>
        <el-form-item :label="t('hostAnnouncements.fieldKind')" prop="kind">
          <el-select v-model="editorForm.kind" data-testid="host-announcements-kind">
            <el-option :label="t('hostAnnouncements.kindNotice')" value="notice" />
            <el-option :label="t('hostAnnouncements.kindAnnouncement')" value="announcement" />
          </el-select>
        </el-form-item>
        <el-form-item :label="t('hostAnnouncements.fieldAudience')" prop="audienceKind">
          <el-select v-model="editorForm.audienceKind" data-testid="host-announcements-audience">
            <el-option :label="t('hostAnnouncements.audienceAll')" value="all" />
            <el-option :disabled="!canChooseUsers" :label="t('hostAnnouncements.audienceUsers')" value="users" />
            <el-option :disabled="!canChooseOrganizations" :label="t('hostAnnouncements.audienceOrganizations')" value="organizations" />
          </el-select>
        </el-form-item>
        <el-form-item
          v-if="editorForm.audienceKind === 'users'"
          :label="t('hostAnnouncements.fieldTargetUsers')"
          prop="targetUserIds"
          required
          :error="fieldErrors.targetAudience || undefined"
        >
          <el-select
            v-model="editorForm.targetUserIds"
            multiple
            filterable
            collapse-tags
            collapse-tags-tooltip
            :loading="hostUsersLoading"
            :disabled="changing || editorStale || !canChooseUsers"
            :placeholder="t('hostAnnouncements.targetUsersPlaceholder')"
            data-testid="host-announcements-target-users"
            style="width: 100%"
            @update:model-value="fieldErrors.targetAudience = ''"
          >
            <el-option
              v-for="user in hostUserOptions"
              :key="user.id"
              :label="hostUserLabel(user)"
              :value="user.id"
            />
          </el-select>
          <el-button v-if="nextUserPage" link :loading="hostUsersLoading" @click="loadUsers(nextUserPage)">
            {{ t('hostAnnouncements.loadMore') }}
          </el-button>
        </el-form-item>
        <template v-if="editorForm.audienceKind === 'organizations'">
          <el-form-item :label="t('hostAnnouncements.fieldTargetTenant')" prop="editorOrgTenantId">
            <el-select
              v-model="editorOrgTenantId"
              filterable
              :loading="orgTenantsLoading"
              :disabled="changing || editorStale || !canChooseOrganizations"
              :placeholder="t('hostAnnouncements.targetTenantPlaceholder')"
              data-testid="host-announcements-target-tenant"
              style="width: 100%"
            >
              <el-option
                v-for="tenant in orgTenants"
                :key="tenant.id"
                :label="tenant.name"
                :value="tenant.id"
              />
            </el-select>
            <el-button v-if="nextTenantPage" link :loading="orgTenantsLoading" @click="loadTenants(nextTenantPage)">
              {{ t('hostAnnouncements.loadMore') }}
            </el-button>
          </el-form-item>
          <el-form-item
            :label="t('hostAnnouncements.fieldTargetOrganizations')"
            prop="targetOrganizations"
            required
            :error="fieldErrors.targetAudience || undefined"
          >
            <el-tree-select
              v-model="editorOrgUnitIds"
              :data="orgUnitTreeOptions"
              multiple
              check-strictly
              filterable
              clearable
              collapse-tags
              collapse-tags-tooltip
              :loading="orgUnitsLoading"
              :disabled="changing || editorStale || !canChooseOrganizations || !editorOrgTenantId || orgUnitsLoading"
              :render-after-expand="false"
              :placeholder="t('hostAnnouncements.targetOrganizationsPlaceholder')"
              data-testid="host-announcements-target-organizations"
              style="width: 100%"
            />
            <el-button v-if="nextUnitPage" link :loading="orgUnitsLoading" @click="loadUnits(nextUnitPage)">
              {{ t('hostAnnouncements.loadMore') }}
            </el-button>
          </el-form-item>
        </template>
        <el-form-item
          :label="t('hostAnnouncements.fieldContent')"
          prop="content"
          required
          class="art-dialog-form-grid__full"
          :error="fieldErrors.content || undefined"
        >
          <el-input
            v-model="editorForm.content"
            type="textarea"
            :rows="4"
            maxlength="4000"
            data-testid="host-announcements-content"
            @update:model-value="fieldErrors.content = validateContent()"
          />
        </el-form-item>
        <p v-if="editorStale" class="art-dialog-form-grid__full" role="alert">{{ t('hostAnnouncements.stale') }}</p>
      </el-form>
    </ArtFormDialog>

    <el-dialog
      v-if="canReadStats && canRead"
      :model-value="readStatsOpen"
      :title="t('hostAnnouncements.readStatsTitle', { title: readStatsItem?.title ?? '' })"
      width="min(760px, 94vw)"
      data-testid="host-announcements-read-stats-dialog"
      @close="closeReadStats"
    >
      <div v-loading="readStatsLoading">
        <dl v-if="readStats" class="host-announcements-read-stats">
          <div>
            <dt>{{ t('hostAnnouncements.readStatsEligibleRecipients') }}</dt>
            <dd translate="no">{{ readStats.eligibleRecipientCount }}</dd>
          </div>
          <div>
            <dt>{{ t('hostAnnouncements.readStatsReadCount') }}</dt>
            <dd translate="no">{{ readStats.readCount }}</dd>
          </div>
          <div>
            <dt>{{ t('hostAnnouncements.readStatsUnreadCount') }}</dt>
            <dd translate="no">{{ readStats.unreadCount }}</dd>
          </div>
        </dl>

        <h3 class="host-announcements-read-stats__receipts-title">
          {{ t('hostAnnouncements.readStatsReceiptsTitle') }}
        </h3>
        <el-table :data="readReceipts" size="small" stripe>
          <el-table-column :label="t('hostAnnouncements.readStatsReceiptUser')" min-width="160">
            <template #default="{ row }">
              <span translate="no">{{ receiptUserLabel(row as HostAnnouncementReadReceipt) }}</span>
            </template>
          </el-table-column>
          <el-table-column :label="t('hostAnnouncements.readStatsReceiptUsername')" width="140">
            <template #default="{ row }">
              <span translate="no">{{ (row as HostAnnouncementReadReceipt).username ?? '—' }}</span>
            </template>
          </el-table-column>
          <el-table-column :label="t('hostAnnouncements.readStatsReceiptReadAt')" width="168">
            <template #default="{ row }">
              <span translate="no">{{ formatDateTime((row as HostAnnouncementReadReceipt).readAtUtc) }}</span>
            </template>
          </el-table-column>
          <template #empty>{{ t('hostAnnouncements.readStatsReceiptsEmpty') }}</template>
        </el-table>
        <el-pagination
          v-if="readReceiptTotal > 0"
          class="host-announcements-read-stats__pagination"
          background
          layout="total, prev, pager, next"
          :current-page="readReceiptPage"
          :page-size="readReceiptPageSize"
          :total="readReceiptTotal"
          @current-change="handleReadReceiptPageChange"
        />
      </div>
    </el-dialog>
  </section>
</template>

<style scoped>
.host-announcements-view :deep(.art-table-card) {
  flex: 1;
  display: flex;
  flex-direction: column;
  min-height: 0;
}

.host-announcements-view :deep(.art-table-card .el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
}

.host-announcements-editor-form {
  padding-top: 8px;
}

.host-announcements-read-stats {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 12px;
  margin: 0 0 16px;
}

.host-announcements-read-stats > div {
  padding: 12px;
  border-radius: 8px;
  background: var(--el-fill-color-light);
}

.host-announcements-read-stats dt {
  margin: 0 0 4px;
  color: var(--el-text-color-secondary);
  font-size: 12px;
}

.host-announcements-read-stats dd {
  margin: 0;
  font-size: 20px;
  font-weight: 600;
}

.host-announcements-read-stats__receipts-title {
  margin: 0 0 12px;
  font-size: 14px;
}

.host-announcements-read-stats__pagination {
  margin-top: 12px;
  justify-content: flex-end;
}

.art-sr-heading {
  position: absolute;
  width: 1px;
  height: 1px;
  padding: 0;
  margin: -1px;
  overflow: hidden;
  clip: rect(0, 0, 0, 0);
  white-space: nowrap;
  border: 0;
}
</style>
