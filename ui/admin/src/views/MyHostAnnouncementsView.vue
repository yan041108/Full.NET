<script setup lang="ts">
import { computed, shallowRef, toRaw, ref, watch } from 'vue';
import {
  ElButton,
  ElCard,
  ElDrawer,
  ElPagination,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import type {
  FullNetProblemDetails,
  ReceivedHostAnnouncementDetail,
  ReceivedHostAnnouncementListItem
} from '@fullnet/client-contracts';
import { isFullNetProblemDetails } from '@fullnet/client-contracts';
import ArtSearchBar, { type ArtSearchBarItem } from '../framework/art-design/components/ArtSearchBar.vue';
import ArtTableHeader from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import { useAnnouncementScope } from '../composables/useAnnouncementScope';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import PermissionGate from '../components/PermissionGate.vue';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  getMyHostAnnouncement,
  getMyHostAnnouncementUnreadCount,
  listMyHostAnnouncements,
  markAllMyHostAnnouncementsRead,
  markMyHostAnnouncementRead
} from '../api/my-host-announcements';
import { useNotificationsRealtime } from '../notifications/realtime';

defineOptions({ name: 'MyHostAnnouncementsView' });

interface AppliedFilters {
  title: string;
  status: '' | 'read' | 'unread';
}

const session = useSessionStore();
const { t, locale } = useAdminI18n();
const pagedItems = shallowRef<ReceivedHostAnnouncementListItem[]>([]);
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const unreadCount = ref(0);
const loading = ref(false);
const changing = ref(false);
const detailLoading = ref(false);
const problem = ref<FullNetProblemDetails>();
const searchForm = ref<Record<string, string | undefined>>({});
const appliedFilters = ref<AppliedFilters>({ title: '', status: '' });
const drawerOpen = ref(false);
const selectedDetail = ref<ReceivedHostAnnouncementDetail | null>(null);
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

const { canRead, begin, cancel } = useAnnouncementScope('notifications.announcements.received.read', resetView, load);
const busy = computed(() => loading.value || changing.value);
const canMarkRead = computed(() => session.can('notifications.announcements.received.mark_read'));
const canMarkAllRead = computed(() => session.can('notifications.announcements.received.mark_all_read'));

const searchItems = computed<ArtSearchBarItem[]>(() => [
  {
    key: 'title',
    label: t('myHostAnnouncements.fieldTitle'),
    placeholder: t('myHostAnnouncements.searchTitlePlaceholder')
  },
  {
    key: 'status',
    label: t('myHostAnnouncements.status'),
    type: 'select',
    placeholder: t('myHostAnnouncements.searchStatusPlaceholder'),
    options: [
      { label: t('myHostAnnouncements.statusUnread'), value: 'unread' },
      { label: t('myHostAnnouncements.statusRead'), value: 'read' }
    ]
  }
]);

watch(notificationsRealtime.announcementRevision, () => {
  if (!changing.value) void load();
});

function resetView(): void {
  closeDetail();
  page.value = 1;
  pageSize.value = 20;
  pagedItems.value = [];
  unreadCount.value = total.value = 0;
  loading.value = changing.value = false;
  problem.value = undefined;
  searchForm.value = {};
  appliedFilters.value = { title: '', status: '' };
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

function kindLabel(kind: ReceivedHostAnnouncementListItem['kind']): string {
  return kind === 'notice'
    ? t('myHostAnnouncements.kindNotice')
    : t('myHostAnnouncements.kindAnnouncement');
}

function readStatusLabel(isRead: boolean): string {
  return isRead
    ? t('myHostAnnouncements.statusRead')
    : t('myHostAnnouncements.statusUnread');
}

function resolveIsReadFilter(status: AppliedFilters['status']): boolean | undefined {
  if (status === 'read') {
    return true;
  }
  if (status === 'unread') {
    return false;
  }
  return undefined;
}

async function load(afterRead = false): Promise<void> {
  if (changing.value && !afterRead) return;
  const request = begin('list');
  if (!request) return;
  if (!afterRead) closeDetail();
  loading.value = true;
  problem.value = undefined;
  try {
    const filters = appliedFilters.value;
    const [result, unread] = await Promise.all([
      listMyHostAnnouncements({
        page: page.value, pageSize: pageSize.value,
        title: filters.title, isRead: resolveIsReadFilter(filters.status)
      }, request.signal),
      getMyHostAnnouncementUnreadCount(request.signal)
    ]);
    if (!request.current()) return;
    if (result.page !== page.value || result.pageSize !== pageSize.value) throw new Error();
    if (!result.items.length && page.value > 1 && result.total <= (page.value - 1) * pageSize.value) {
      page.value = Math.max(1, Math.ceil(result.total / pageSize.value));
      return load(afterRead);
    }
    pagedItems.value = result.items;
    total.value = result.total;
    unreadCount.value = unread.unreadCount;
  } catch (error) {
    if (!request.current()) return;
    pagedItems.value = [];
    total.value = unreadCount.value = 0;
    problem.value = isFullNetProblemDetails(error) ? error
      : { status: 500, code: 'client.my_host_announcement_failed', title: t('myHostAnnouncements.loadFailed') };
  } finally {
    if (request.current()) {
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

function handleSearch(params: Record<string, string | undefined>): void {
  if (changing.value) return;
  appliedFilters.value = {
    title: params.title ?? '',
    status: (params.status as AppliedFilters['status']) ?? ''
  };
  page.value = 1;
  void load();
}

function resetSearch(): void {
  if (changing.value) return;
  appliedFilters.value = { title: '', status: '' };
  page.value = 1;
  void load();
}

function matchesItem(item: ReceivedHostAnnouncementListItem, detail: ReceivedHostAnnouncementDetail): boolean {
  return detail.id === item.id && detail.publishedAtUtc === item.publishedAtUtc
    && detail.title === item.title && detail.kind === item.kind && detail.audienceKind === item.audienceKind;
}

async function openDetail(row: ReceivedHostAnnouncementListItem): Promise<void> {
  const item = toRaw(row);
  if (busy.value || !pagedItems.value.includes(item)) return;
  const request = begin('detail');
  if (!request) return;
  selectedDetail.value = null;
  drawerOpen.value = detailLoading.value = true;
  try {
    const detail = await getMyHostAnnouncement(item.id, request.signal);
    if (!request.current() || !drawerOpen.value) return;
    if (!matchesItem(item, detail)) throw new Error();
    selectedDetail.value = detail;
    detailLoading.value = false;
    // 只对仍由本人打开的公告自动标记。写入失败时保留已核对的正文，允许手动重试。
    if (!detail.isRead && canMarkRead.value) await markRead(detail);
    else if (!item.isRead && detail.isRead) await load(true);
  } catch (error) {
    if (!request.current()) return;
    closeDetail();
    showProblem(error, t('myHostAnnouncements.operationFailed'));
  } finally {
    if (request.current()) detailLoading.value = false;
    request.finish();
  }
}

function closeDetail(): void {
  cancel('detail');
  drawerOpen.value = detailLoading.value = false;
  selectedDetail.value = null;
}

async function markRead(row: ReceivedHostAnnouncementListItem): Promise<void> {
  const item = toRaw(row);
  if (busy.value || detailLoading.value || item.isRead || !canMarkRead.value) return;
  const fromDrawer = drawerOpen.value && item === toRaw(selectedDetail.value);
  if (!fromDrawer && !pagedItems.value.includes(item)) return;
  const request = begin('write', 'notifications.announcements.received.mark_read');
  if (!request) return;
  changing.value = true;
  try {
    const detail = await markMyHostAnnouncementRead(item.id, request.signal);
    if (!request.current()) return;
    if (!matchesItem(item, detail) || !detail.isRead || !detail.readAtUtc) throw new Error();
    if (drawerOpen.value && selectedDetail.value?.id === item.id) selectedDetail.value = detail;
    if (!fromDrawer) showSuccess(t('myHostAnnouncements.markReadSuccess'));
    await load(true);
  } catch (error) {
    if (request.current()) showProblem(error, t('myHostAnnouncements.operationFailed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

async function markAllRead(): Promise<void> {
  if (busy.value || detailLoading.value || !unreadCount.value || !canMarkAllRead.value) return;
  const request = begin('write', 'notifications.announcements.received.mark_all_read');
  if (!request) return;
  changing.value = true;
  try {
    await markAllMyHostAnnouncementsRead(request.signal);
    if (!request.current()) return;
    closeDetail();
    showSuccess(t('myHostAnnouncements.markAllReadSuccess'));
    await load(true);
  } catch (error) {
    if (request.current()) showProblem(error, t('myHostAnnouncements.operationFailed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}
</script>

<template>
  <section class="my-host-announcements-view art-page-stack art-full-height" :aria-busy="loading">
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('myHostAnnouncements.title') }}</h1>
    <p class="art-page-description">{{ t('myHostAnnouncements.description') }}</p>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
    </div>

    <ArtSearchBar
      v-if="canRead"
      v-model="searchForm"
      :items="searchItems"
      :default-visible-count="2"
      :search-label="t('myHostAnnouncements.query')"
      :reset-label="t('myHostAnnouncements.reset')"
      @search="handleSearch"
      @reset="resetSearch"
    />

    <el-card v-if="canRead" class="art-table-card" shadow="never">
      <div ref="tableMainRef" class="art-crud-table-main">
        <ArtTableHeader
          v-model:table-size="tableSize"
          v-model:zebra="tableZebra"
          v-model:border="tableBorder"
          v-model:header-background="tableHeaderBackground"
          :loading="loading"
          full-class="art-crud-table-main"
          layout="refresh,size,fullscreen,settings"
          @refresh="load()"
        >
          <template #left>
            <h2 data-testid="my-host-announcements-list-title">{{ t('myHostAnnouncements.listTitle') }}</h2>
            <PermissionGate code="notifications.announcements.received.mark_all_read">
              <el-button
                plain
                data-testid="my-host-announcements-mark-all-read"
                :disabled="busy || detailLoading || unreadCount === 0"
                @click="markAllRead"
              >
                {{ t('myHostAnnouncements.markAllRead') }} ({{ unreadCount }})
              </el-button>
            </PermissionGate>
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
            highlight-current-row
            @row-click="(row: ReceivedHostAnnouncementListItem) => openDetail(row)"
          >
            <el-table-column :label="t('users.columnIndex')" width="72" align="center">
              <template #default="{ $index }">{{ rowIndex($index) }}</template>
            </el-table-column>

            <el-table-column :label="t('myHostAnnouncements.fieldTitle')" min-width="180">
              <template #default="{ row }">
                <button
                  type="button"
                  :disabled="busy"
                  class="my-host-announcements-title-link"
                  data-testid="my-host-announcements-open-detail"
                  translate="no"
                  @click.stop="openDetail(row as ReceivedHostAnnouncementListItem)"
                >
                  {{ row.title }}
                </button>
              </template>
            </el-table-column>

            <el-table-column :label="t('myHostAnnouncements.fieldKind')" width="100" align="center">
              <template #default="{ row }">{{ kindLabel(row.kind) }}</template>
            </el-table-column>

            <el-table-column :label="t('myHostAnnouncements.status')" width="100" align="center">
              <template #default="{ row }">
                <el-tag :type="row.isRead ? 'info' : 'warning'">
                  {{ readStatusLabel(row.isRead) }}
                </el-tag>
              </template>
            </el-table-column>

            <el-table-column :label="t('myHostAnnouncements.publishedAt')" min-width="180">
              <template #default="{ row }">
                <span translate="no">{{ formatDateTime(row.publishedAtUtc) }}</span>
              </template>
            </el-table-column>

            <el-table-column :label="t('users.columnActions')" width="120" fixed="right" align="center">
              <template #default="{ row }">
                <PermissionGate v-if="!row.isRead" code="notifications.announcements.received.mark_read">
                  <el-button
                    plain
                    size="small"
                    data-testid="my-host-announcements-mark-read"
                    :disabled="busy || detailLoading"
                    @click.stop="markRead(row as ReceivedHostAnnouncementListItem)"
                  >
                    {{ t('myHostAnnouncements.markRead') }}
                  </el-button>
                </PermissionGate>
              </template>
            </el-table-column>

            <template #empty><span v-if="!loading && !problem">{{ t('myHostAnnouncements.emptyList') }}</span></template>
          </el-table>

          <div class="art-table__pagination center custom-pagination">
            <el-pagination
              v-model:current-page="page"
              class="art-table-pagination"
              :disabled="changing"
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

    <el-drawer
      v-if="canRead"
      :model-value="drawerOpen"
      :title="selectedDetail?.title ?? t('myHostAnnouncements.detailTitle')"
      size="min(680px, 94vw)"
      data-testid="my-host-announcements-detail-drawer"
      @close="closeDetail"
    >
      <div v-loading="detailLoading">
        <template v-if="selectedDetail">
          <div class="my-host-announcements-detail__meta">
            <el-tag size="small">{{ kindLabel(selectedDetail.kind) }}</el-tag>
            <el-tag size="small" :type="selectedDetail.isRead ? 'info' : 'warning'">
              {{ readStatusLabel(selectedDetail.isRead) }}
            </el-tag>
            <span>
              {{ t('myHostAnnouncements.publishedAt') }}:
              {{ formatDateTime(selectedDetail.publishedAtUtc) }}
            </span>
            <span v-if="selectedDetail.readAtUtc">
              {{ t('myHostAnnouncements.readAt') }}:
              {{ formatDateTime(selectedDetail.readAtUtc) }}
            </span>
          </div>
          <PermissionGate code="notifications.announcements.received.mark_read">
            <el-button
              v-if="!selectedDetail.isRead"
              type="primary"
              plain
              class="my-host-announcements-detail__mark-read"
              data-testid="my-host-announcements-detail-mark-read"
              :loading="changing"
              @click="markRead(selectedDetail)"
            >
              {{ t('myHostAnnouncements.markRead') }}
            </el-button>
          </PermissionGate>
          <pre class="my-host-announcements-detail__content" translate="no">{{ selectedDetail.content }}</pre>
        </template>
      </div>
    </el-drawer>
  </section>
</template>

<style scoped>
.my-host-announcements-view :deep(.art-table-card) {
  flex: 1;
  display: flex;
  flex-direction: column;
  min-height: 0;
}

.my-host-announcements-view :deep(.art-table-card .el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
}

.my-host-announcements-title-link {
  padding: 0;
  border: 0;
  background: transparent;
  color: var(--art-theme-color);
  cursor: pointer;
  text-align: left;
}

.my-host-announcements-title-link:hover {
  text-decoration: underline;
}

.my-host-announcements-detail__meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-bottom: 12px;
  color: var(--el-text-color-secondary);
  font-size: 12px;
}

.my-host-announcements-detail__mark-read {
  margin-bottom: 12px;
}

.my-host-announcements-detail__content {
  margin: 0;
  white-space: pre-wrap;
  word-break: break-word;
  font-family: inherit;
  line-height: 1.6;
}
</style>
