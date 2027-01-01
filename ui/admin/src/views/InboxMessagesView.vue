<script setup lang="ts">
import { computed, ref, shallowRef, toRaw, watch } from 'vue';
import { useRouter } from 'vue-router';
import NotificationWorkbench from '../components/NotificationWorkbench.vue';
import { EditPen, Message, Promotion } from '@element-plus/icons-vue';
import {
  ElBadge,
  ElButton,
  ElCard,
  ElDrawer,
  ElIcon,
  ElInput,
  ElForm,
  ElFormItem,
  ElMessageBox,
  ElOption,
  ElPagination,
  ElSelect,
  ElTable,
  ElTableColumn,
  ElTag
} from 'element-plus';
import type {
  FullNetProblemDetails,
  HostUser,
  InboxMessage,
  SentInboxMessage
} from '@fullnet/client-contracts';
import { isFullNetProblemDetails, isGuid } from '@fullnet/client-contracts';
import ArtSearchBar, { type ArtSearchBarItem } from '../framework/art-design/components/ArtSearchBar.vue';
import ArtTableHeader from '../framework/art-design/components/ArtTableHeader.vue';
import { useArtPagedTableInCard } from '../framework/art-design/composables/useArtPagedTableInCard';
import { useAuthorizedViewScope } from '../composables/useAuthorizedViewScope';
import { showProblem, showSuccess } from '../feedback/fullNetMessage';
import PermissionGate from '../components/PermissionGate.vue';
import { useSessionStore } from '../auth/session';
import { useAdminI18n } from '../i18n/adminI18n';
import {
  getInboxUnreadCount,
  listSentInboxMessages,
  markAllInboxMessagesRead,
  markInboxMessageRead,
  sendHostInboxMessage,
  sendTenantInboxMessage,
  archiveInboxMessages
} from '../api/inbox-messages';
import { listInboxMessagesCursor } from '../api/inbox-message-cursor';
import { listHostUsers } from '../api/users';
import { listTenantMembers } from '../api/tenant-members';
import { notificationUser } from '../notifications/access';
import { useNotificationsRealtime } from '../notifications/realtime';

defineOptions({ name: 'InboxMessagesView' });

type InboxPane = 'inbox' | 'compose' | 'sent';

type InboxDetailRecord =
  | { mode: 'inbox'; message: InboxMessage }
  | { mode: 'sent'; message: SentInboxMessage };

interface AppliedFilters {
  title: string;
  status: '' | 'read' | 'unread';
  fromUtc: string;
  toUtc: string;
}

const containsWindowMs = 31 * 24 * 60 * 60 * 1000;
function defaultContainsWindow(): { fromUtc: string; toUtc: string } {
  const toUtc = new Date();
  return { fromUtc: new Date(toUtc.getTime() - containsWindowMs).toISOString(), toUtc: toUtc.toISOString() };
}

const session = useSessionStore();
const router = useRouter();
const selectedMessages = ref<InboxMessage[]>([]);
const archived = ref(false);
const sceneFilter = ref('');
const { t } = useAdminI18n();
const pagedItems = shallowRef<InboxMessage[]>([]);
const sentItems = shallowRef<SentInboxMessage[]>([]);
const page = ref(1);
const pageSize = ref(20);
const total = ref(0);
const positions = shallowRef<Array<string | undefined>>([undefined]);

// 回执通过校验后再提交页码，失败时原来的内容、边界和行号保持一致。
let requestedInboxPage = 1;
function resetInboxPosition(): void {
  requestedInboxPage = 1;
  selectedMessages.value = [];
  pagedItems.value = [];
  page.value = 1;
  positions.value = [undefined];
}

function turnInboxPage(target: number, size: number): void {
  if (loading.value || changing.value) return;
  if (size !== pageSize.value) {
    pageSize.value = size;
    resetInboxPosition();
  } else if (target >= 1 && target <= positions.value.length) {
    requestedInboxPage = target;
  } else return;
  void load();
}
const unreadCount = ref(0);
const recipientUserIds = ref<string[]>([]);
const title = ref('');
const content = ref('');
type RecipientOption = Pick<HostUser, 'id' | 'username' | 'displayName'>;
const hostUserOptions = ref<RecipientOption[]>([]);
const hostUsersLoading = ref(false);
const nextRecipientPage = ref<number | null>(1);
const loading = ref(false);
const changing = ref(false);
const problem = ref<FullNetProblemDetails>();
const searchForm = ref<Record<string, string | undefined>>({});
const appliedFilters = ref<AppliedFilters>({ title: '', status: '', fromUtc: '', toUtc: '' });
const detailOpen = ref(false);
const detailRecord = shallowRef<InboxDetailRecord | null>(null);
const detailTitle = computed(() => detailRecord.value?.message.title ?? t('inboxMessages.detailTitle'));
const canRead = computed(() => !!notificationUser(session) && session.can('notifications.inbox.read'));
const canSend = computed(() => canRead.value && session.can('notifications.inbox.send'));
const canChooseRecipients = computed(() => canSend.value && session.can(
  session.currentUser?.tenantId ? 'identity.tenant_members.read' : 'identity.users.read'
));
const uncertainId = ref('');
const notificationsRealtime = useNotificationsRealtime();
const activePane = ref<InboxPane>('inbox');
const showInboxPane = computed(() => activePane.value === 'inbox');
const showSentPane = computed(() => canSend.value && activePane.value === 'sent');
const showComposePane = computed(() => canSend.value && activePane.value === 'compose');
const hostUserLabelById = computed(() => {
  const labels = new Map<string, string>();
  for (const user of hostUserOptions.value) {
    labels.set(user.id, hostUserLabel(user));
  }
  return labels;
});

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

const searchItems = computed<ArtSearchBarItem[]>(() => {
  const items: ArtSearchBarItem[] = [
    {
      key: 'title',
      label: t('inboxMessages.fieldTitle'),
      placeholder: t('inboxMessages.searchTitlePlaceholder')
    }
  ];
  if (activePane.value === 'inbox') {
    items.push({
      key: 'status',
      label: t('inboxMessages.status'),
      type: 'select',
      placeholder: t('inboxMessages.searchStatusPlaceholder'),
      options: [
        { label: t('inboxMessages.statusUnread'), value: 'unread' },
        { label: t('inboxMessages.statusRead'), value: 'read' }
      ]
    });
  }
  return items;
});

const readyToSend = computed(() => showComposePane.value && canChooseRecipients.value && !changing.value
  && !uncertainId.value && recipientUserIds.value.length > 0
  && recipientUserIds.value.every(id => hostUserLabelById.value.has(id))
  && !!title.value.trim() && !!content.value.trim());

const scope = useAuthorizedViewScope(session, resetView, load);
let listRequest: ReturnType<typeof scope.begin>;
let reloadRequested = false;
let lastReadReceipt: InboxMessage | undefined;
watch(() => session.switching, switching => {
  scope.invalidate();
  if (!switching) void load();
}, { flush: 'sync' });
watch(notificationsRealtime.inboxRevision, () => { void load(); });

function rowIndex(index: number): number {
  return (page.value - 1) * pageSize.value + index + 1;
}

function hostUserLabel(user: RecipientOption): string {
  return `${user.displayName} (${user.username})`;
}

function clearDetail(): void {
  lastReadReceipt = undefined;
  detailOpen.value = false;
  detailRecord.value = null;
}

function resetList(): void {
  listRequest?.cancel();
  listRequest = undefined;
  reloadRequested = false;
  loading.value = false;
  selectedMessages.value = [];
  pagedItems.value = [];
  sentItems.value = [];
  total.value = 0;
  clearDetail();
  resetInboxPosition();
  searchForm.value = {};
  appliedFilters.value = { title: '', status: '', fromUtc: '', toUtc: '' };
  sceneFilter.value = '';
  problem.value = undefined;
}

function switchPane(pane: InboxPane, showArchived = false): void {
  if (changing.value || !canRead.value || (pane !== 'inbox' && !canSend.value)) return;
  if (activePane.value === pane && archived.value === showArchived) return;
  resetList();
  activePane.value = pane;
  archived.value = showArchived;
  if (pane !== 'inbox') void ensureHostUserOptions();
  if (pane !== 'compose') void load();
}

function recipientLabel(recipientUserId: string): string {
  return hostUserLabelById.value.get(recipientUserId) ?? recipientUserId;
}

function currentRow(row: InboxMessage): boolean {
  return canRead.value && showInboxPane.value && pagedItems.value.includes(toRaw(row));
}

function openInboxDetail(row: InboxMessage): void {
  if (!currentRow(row)) return;
  detailRecord.value = { mode: 'inbox', message: toRaw(row) };
  detailOpen.value = true;
}

function openSentDetail(row: SentInboxMessage): void {
  if (!showSentPane.value || !sentItems.value.includes(toRaw(row))) return;
  detailRecord.value = { mode: 'sent', message: toRaw(row) };
  detailOpen.value = true;
}

function isTaskReminder(message: InboxMessage): boolean {
  return message.producerKey === 'workflow' && ['workflow.todo.reminder', 'workflow.todo.manual_reminder',
    'workflow.todo.escalation'].includes(message.sceneKey ?? '');
}

function resourcePermission(message: InboxMessage): string | undefined {
  // 催办与升级只携带原待办入口。收信本身不授予实例访问权，也不能替换为其他资源。
  if (isTaskReminder(message)) return message.deepLink?.resourceTypeKey === 'workflow_todo' ? 'workflow.todos.read' : undefined;
  if (message.deepLink?.resourceTypeKey === 'job_execution') {
    return session.currentUser?.scope === 'host' && session.currentUser.tenantId === null
      && message.producerKey === 'jobs' && message.sceneKey === 'jobs.execution_failed'
      ? 'jobs.executions.read' : undefined;
  }
  if (message.producerKey === 'workflow' && message.sceneKey === 'workflow.cc.assigned' && message.deepLink?.resourceTypeKey === 'workflow_instance')
    return 'workflow.cc.read';
  return message.deepLink?.resourceTypeKey === 'workflow_todo' ? 'workflow.todos.read' : 'workflow.instances.read';
}

function canOpenResource(message: InboxMessage): boolean {
  const permission = resourcePermission(message);
  return !!message.deepLink && !message.revokedAtUtc && currentRow(message) && !!permission && session.can(permission);
}

function openResource(message: InboxMessage): void {
  const link = message.deepLink;
  if (!link || !canOpenResource(message) || !detailOpen.value || detailRecord.value?.message !== message) return;
  const permission = resourcePermission(message);
  if (permission === 'jobs.executions.read') {
    void router.push({ name: 'host-job-executions', query: { executionId: link.resourceId } });
    return;
  }
  if (permission === 'workflow.cc.read') {
    void router.push({ name: 'workflow-cc', query: { instanceId: link.resourceId } });
    return;
  }
  const todo = link.resourceTypeKey === 'workflow_todo';
  void router.push({ name: todo ? 'workflow-todos' : 'workflow-instances', query: { resourceId: link.resourceId } });
}

function clearDraft(): void {
  recipientUserIds.value = [];
  uncertainId.value = '';
  title.value = '';
  content.value = '';
}

function discardCompose(): void {
  if (changing.value || !showComposePane.value) return;
  clearDraft();
  switchPane('inbox');
}

function resolveDelivery(delivered: boolean): void {
  if (!showComposePane.value || !uncertainId.value || changing.value) return;
  if (delivered) recipientUserIds.value = recipientUserIds.value.filter(id => id !== uncertainId.value);
  uncertainId.value = '';
}

async function ensureHostUserOptions(loadMore = false): Promise<void> {
  const pageNumber = nextRecipientPage.value;
  const user = session.currentUser;
  if (!user || !canChooseRecipients.value || hostUsersLoading.value || !pageNumber || (!loadMore && pageNumber !== 1)) {
    return;
  }
  const request = scope.begin(user.tenantId ? 'identity.tenant_members.read' : 'identity.users.read');
  if (!request) return;
  hostUsersLoading.value = true;
  try {
    let options: RecipientOption[];
    let hasMore: boolean;
    if (user.tenantId) {
      const result = await listTenantMembers({ page: pageNumber, pageSize: 100, status: 'Active' }, request.signal);
      hasMore = result.page * result.pageSize < result.total;
      options = result.items.filter(member => member.tenantId === user.tenantId && member.status === 'Active')
        .map(member => ({ id: member.userId, username: member.username, displayName: member.displayName }));
    } else {
      const result = await listHostUsers(pageNumber, 200, request.signal);
      hasMore = result.page * result.pageSize < result.total;
      options = result.items.filter(item => item.isActive);
    }
    if (!request.current() || !canChooseRecipients.value) return;
    const unique = new Map(hostUserOptions.value.map(option => [option.id, option]));
    for (const option of options) if (isGuid(option.id)) unique.set(option.id, option);
    hostUserOptions.value = [...unique.values()];
    nextRecipientPage.value = hasMore ? pageNumber + 1 : null;
  } catch (error) {
    if (request.current()) showProblem(error, t('inboxMessages.loadFailed'));
  } finally {
    if (request.current()) hostUsersLoading.value = false;
    request.finish();
  }
}

function resetView(): void {
  resetList();
  clearDraft();
  changing.value = false;
  hostUsersLoading.value = false;
  nextRecipientPage.value = 1;
  hostUserOptions.value = [];
  archived.value = false;
  activePane.value = 'inbox';
  unreadCount.value = 0;
  pageSize.value = 20;
}

/** 同一轮只保留一次后续刷新，切换身份或文件夹无需等待旧请求结束。 */
async function load(): Promise<void> {
  if (!canRead.value || activePane.value === 'compose') return;
  if (listRequest) {
    reloadRequested = true;
    return;
  }
  const request = scope.begin('notifications.inbox.read');
  if (!request) return;
  listRequest = request;
  loading.value = true;
  try {
    do {
      reloadRequested = false;
      const query = {
        page: page.value,
        pageSize: pageSize.value,
        title: appliedFilters.value.title,
        fromUtc: appliedFilters.value.fromUtc,
        toUtc: appliedFilters.value.toUtc
      };
      try {
        const unread = await getInboxUnreadCount(request.signal);
        if (!request.current()) return;
        if (reloadRequested) continue;
        if (showSentPane.value) {
          const result = await listSentInboxMessages(query, request.signal);
          if (!request.current()) return;
          if (reloadRequested) continue;
          sentItems.value = result.items;
          total.value = result.total;
          const message = result.items.find(item => item.id === detailRecord.value?.message.id);
          if (message) detailRecord.value = { mode: 'sent', message };
          else clearDetail();
        } else {
          const target = requestedInboxPage;
          const result = await listInboxMessagesCursor({
            pageSize: query.pageSize, title: query.title, fromUtc: query.fromUtc, toUtc: query.toUtc,
            cursor: positions.value[target - 1], status: appliedFilters.value.status,
            archived: archived.value, sceneKey: sceneFilter.value
          }, request.signal);
          if (!request.current()) return;
          if (reloadRequested) continue;
          selectedMessages.value = [];
          page.value = target;
          pagedItems.value = result.items;
          // 回到前一页或实时刷新后重新生成后续边界，避免重用已失效的下游位置。
          const history = positions.value.slice(0, page.value);
          if (result.nextCursor) history.push(result.nextCursor);
          positions.value = history;
          const message = result.items.find(item => item.id === detailRecord.value?.message.id);
          if (message) detailRecord.value = { mode: 'inbox', message };
          else if (!lastReadReceipt || detailRecord.value?.message !== lastReadReceipt) clearDetail();
          lastReadReceipt = undefined;
        }
        problem.value = undefined;
        unreadCount.value = unread.unreadCount;
      } catch (error) {
        if (request.current() && !reloadRequested) {
          requestedInboxPage = page.value;
          problem.value = toProblem(error);
        }
      }
    } while (reloadRequested && request.current());
  } finally {
    if (request.current()) {
      listRequest = undefined;
      loading.value = false;
      void syncTableLayout();
    }
    request.finish();
  }
}

function handleSearch(params: Record<string, string | undefined>): void {
  const title = params.title ?? '';
  const window = title.trim() ? defaultContainsWindow() : { fromUtc: '', toUtc: '' };
  appliedFilters.value = {
    title,
    status: (params.status as AppliedFilters['status']) ?? '',
    ...window
  };
  resetInboxPosition();
  void load();
}

function resetSearch(): void {
  appliedFilters.value = { title: '', status: '', fromUtc: '', toUtc: '' };
  resetInboxPosition();
  void load();
}

async function send(): Promise<void> {
  const user = session.currentUser;
  if (!user || !readyToSend.value) return;
  const recipients = [...new Set(recipientUserIds.value)];
  const normalizedTitle = title.value.trim();
  const normalizedContent = content.value.trim();
  const request = scope.begin('notifications.inbox.send');
  if (!request) return;
  changing.value = true;
  try {
    try {
      await ElMessageBox.confirm(t('inboxMessages.confirmSend', { count: recipients.length }), t('inboxMessages.send'), {
        type: 'warning', confirmButtonText: t('inboxMessages.send'), cancelButtonText: t('users.cancel')
      });
    } catch {
      return;
    }

    const sendMessage = user.tenantId ? sendTenantInboxMessage : sendHostInboxMessage;
    const receipts = new Set<string>();
    for (const id of recipients) {
      if (!request.current() || !canChooseRecipients.value || !hostUserLabelById.value.has(id)) return;
      try {
        const receipt = await sendMessage(id, normalizedTitle, normalizedContent, request.signal);
        if (!request.current()) return;
        if (!isGuid(receipt.id) || receipts.has(receipt.id) || receipt.createdByUserId !== user.id
          || receipt.title !== normalizedTitle || receipt.content !== normalizedContent
          || receipt.status !== 'unread' || receipt.readAtUtc !== null) {
          throw new Error('client.invalid_inbox_receipt');
        }
        receipts.add(receipt.id);
        recipientUserIds.value = recipientUserIds.value.filter(value => value !== id);
      } catch (error) {
        if (!request.current()) return;
        // 断线可能发生在提交后，先让用户核对已发送记录，避免直接重发。
        if (isFullNetProblemDetails(error) && error.status >= 400 && error.status < 500 && error.status !== 408) {
          showProblem(error, t('inboxMessages.operationFailed'));
        } else {
          uncertainId.value = id;
          showProblem(error, t('inboxMessages.operationFailed'));
        }
        return;
      }
    }
    if (recipients.includes(user.id)) void notificationsRealtime.refreshUnreadCount();
    clearDraft();
    showSuccess(t('inboxMessages.sendSuccess'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
  switchPane('inbox');
}

async function changeInbox(permission: string, action: (signal: AbortSignal) => Promise<void>): Promise<void> {
  if (changing.value || loading.value || !canRead.value || !showInboxPane.value || archived.value) return;
  const request = scope.begin(permission);
  if (!request) return;
  changing.value = true;
  try {
    await action(request.signal);
    if (!request.current()) return;
    void notificationsRealtime.refreshUnreadCount();
    await load();
  } catch (error) {
    if (request.current()) showProblem(error, t('inboxMessages.operationFailed'));
  } finally {
    if (request.current()) changing.value = false;
    request.finish();
  }
}

async function archiveMessages(rows: InboxMessage[], batch: boolean): Promise<void> {
  if (!rows.length || rows.length > 100 || rows.some(row => !currentRow(row) || row.archivedAtUtc)) return;
  const ids = [...new Set(rows.map(row => row.id))];
  await changeInbox(batch ? 'notifications.inbox.archive_batch' : 'notifications.inbox.archive', async signal => {
    const result = await archiveInboxMessages(ids, batch, signal);
    if (signal.aborted) return;
    unreadCount.value = result.unreadCount;
    selectedMessages.value = [];
    pagedItems.value = pagedItems.value.filter(row => !ids.includes(row.id));
    clearDetail();
    if (!pagedItems.value.length && page.value > 1) page.value--;
    showSuccess(t('inboxMessages.archiveSuccess'));
  });
}

async function markRead(item: InboxMessage): Promise<void> {
  if (!currentRow(item) || item.status !== 'unread' || item.archivedAtUtc || item.revokedAtUtc) return;
  await changeInbox('notifications.inbox.mark_read', async signal => {
    const updated = await markInboxMessageRead(item.id, signal);
    if (signal.aborted) return;
    if (updated.id !== item.id || updated.status !== 'read' || !updated.readAtUtc || updated.revokedAtUtc || updated.archivedAtUtc) {
      throw new Error('client.invalid_inbox_read_receipt');
    }
    // 仅看未读时刷新会移除该行。已撤回或被新查询替换的详情不能被旧回执覆盖。
    if (detailOpen.value && detailRecord.value?.message === item) {
      lastReadReceipt = updated;
      detailRecord.value = { mode: 'inbox', message: updated };
    }
    showSuccess(t('inboxMessages.markReadSuccess'));
  });
}

async function markAllRead(): Promise<void> {
  if (unreadCount.value <= 0) return;
  await changeInbox('notifications.inbox.mark_all_read', async signal => {
    const result = await markAllInboxMessagesRead(signal);
    if (signal.aborted) return;
    unreadCount.value = result.unreadCount;
    showSuccess(t('inboxMessages.markAllReadSuccess'));
  });
}

function statusLabel(status: InboxMessage['status']): string {
  return status === 'read'
    ? t('inboxMessages.statusRead')
    : t('inboxMessages.statusUnread');
}

function toProblem(error: unknown): FullNetProblemDetails {
  return isFullNetProblemDetails(error)
    ? error
    : { status: 500, code: 'client.inbox_message_failed', title: t('inboxMessages.loadFailed') };
}
</script>

<template>
  <section class="inbox-messages-view art-page-stack art-full-height" :aria-busy="loading">
    <NotificationWorkbench v-if="canRead" />
    <h1 class="art-sr-heading" data-route-heading tabindex="-1">{{ t('inboxMessages.title') }}</h1>

    <div v-if="problem" class="art-inline-alert" role="alert">
      <strong translate="no">{{ problem.code }}</strong>
      <span>{{ problem.title }}</span>
      <code v-if="problem.traceId" translate="no">{{ problem.traceId }}</code>
    </div>

    <div v-if="canRead" class="inbox-mailbox">
      <aside class="inbox-mailbox__sidebar" :aria-label="t('inboxMessages.folders')">
        <PermissionGate code="notifications.inbox.send">
          <el-button
            type="primary"
            class="inbox-mailbox__compose-btn"
            data-testid="inbox-messages-nav-compose"
            :disabled="changing" @click="switchPane('compose')"
          >
            <el-icon><EditPen /></el-icon>
            {{ t('inboxMessages.navCompose') }}
          </el-button>
        </PermissionGate>

        <p class="inbox-mailbox__section-label">{{ t('inboxMessages.folders') }}</p>
        <nav class="inbox-mailbox__nav">
          <button
            type="button"
            class="inbox-mailbox__nav-item"
            :class="{ 'is-active': showInboxPane }"
            data-testid="inbox-messages-nav-inbox"
            :disabled="changing" @click="switchPane('inbox')"
          >
            <span class="inbox-mailbox__nav-item-main">
              <el-icon><Message /></el-icon>
              <span>{{ t('inboxMessages.navInbox') }}</span>
            </span>
            <el-badge
              v-if="unreadCount > 0"
              :value="unreadCount"
              :max="999"
              class="inbox-mailbox__badge"
            />
          </button>
          <PermissionGate code="notifications.inbox.send">
            <button
              type="button"
              class="inbox-mailbox__nav-item"
              :class="{ 'is-active': showSentPane }"
              data-testid="inbox-messages-nav-sent"
              :disabled="changing" @click="switchPane('sent')"
            >
              <span class="inbox-mailbox__nav-item-main">
                <el-icon><Promotion /></el-icon>
                <span>{{ t('inboxMessages.navSent') }}</span>
              </span>
            </button>
          </PermissionGate>
        </nav>
      </aside>

      <div class="inbox-mailbox__main">
        <div
          v-if="showComposePane"
          class="inbox-compose"
          aria-labelledby="send-inbox-message-title"
        >
          <header class="inbox-compose__header">
            <h2 id="send-inbox-message-title">{{ t('inboxMessages.navCompose') }}</h2>
            <div class="inbox-compose__header-actions">
              <el-button plain :disabled="changing" @click="discardCompose">
                {{ t('inboxMessages.discard') }}
              </el-button>
              <el-button
                type="primary"
                data-testid="inbox-messages-send"
                :loading="changing"
                :disabled="!readyToSend"
                @click="send"
              >
                {{ t('inboxMessages.send') }}
              </el-button>
            </div>
          </header>

          <el-form class="inbox-compose__form" label-position="top" @submit.prevent="send">
            <div v-if="uncertainId" role="alert" class="inbox-compose__notice">
              <p>{{ t('inboxMessages.checkDelivery', { recipient: recipientLabel(uncertainId) }) }}</p>
              <el-button data-testid="inbox-delivered" @click="resolveDelivery(true)">{{ t('inboxMessages.removeDelivered') }}</el-button>
              <el-button data-testid="inbox-pending" @click="resolveDelivery(false)">{{ t('inboxMessages.keepPending') }}</el-button>
            </div>
            <el-form-item class="inbox-compose__field" required :label="t('inboxMessages.recipientUsers')">
              <el-select
                v-model="recipientUserIds"
                :disabled="changing || !!uncertainId || !canChooseRecipients"
                multiple
                filterable
                collapse-tags
                collapse-tags-tooltip
                :loading="hostUsersLoading"
                :placeholder="t(canChooseRecipients ? 'inboxMessages.recipientUsersPlaceholder' : 'inboxMessages.directoryRequired')"
                data-testid="inbox-messages-recipient"
              >
                <el-option
                  v-for="user in hostUserOptions"
                  :key="user.id"
                  :label="hostUserLabel(user)"
                  :value="user.id"
                />
              </el-select>
            </el-form-item>
            <el-button
              v-if="canChooseRecipients && nextRecipientPage && !hostUsersLoading"
              text :disabled="changing" data-testid="inbox-messages-more-recipients"
              @click="ensureHostUserOptions(true)"
            >{{ t(nextRecipientPage === 1 ? 'inboxMessages.retryRecipients' : 'inboxMessages.moreRecipients') }}</el-button>
            <el-form-item class="inbox-compose__field" required :label="t('inboxMessages.fieldTitle')">
              <el-input v-model="title" :disabled="changing || !!uncertainId" maxlength="200" data-testid="inbox-messages-title" />
            </el-form-item>
            <el-form-item class="inbox-compose__field inbox-compose__field--grow" required :label="t('inboxMessages.fieldContent')">
              <el-input
                v-model="content"
                :disabled="changing || !!uncertainId"
                type="textarea"
                :rows="12"
                maxlength="4000"
                resize="none"
                data-testid="inbox-messages-content"
              />
            </el-form-item>
          </el-form>
        </div>

        <div v-if="showInboxPane" class="inbox-inbox-pane">
          <ArtSearchBar
            v-model="searchForm"
            class="inbox-inbox-pane__search"
            :items="searchItems"
            :default-visible-count="2"
            :search-label="t('inboxMessages.query')"
            :reset-label="t('inboxMessages.reset')"
            @search="handleSearch"
            @reset="resetSearch"
          />

          <el-card class="art-table-card" shadow="never">
            <div ref="tableMainRef" class="art-crud-table-main">
              <ArtTableHeader
                v-model:table-size="tableSize"
                v-model:zebra="tableZebra"
                v-model:border="tableBorder"
                v-model:header-background="tableHeaderBackground"
                :loading="loading"
                full-class="art-crud-table-main"
                layout="refresh,size,fullscreen,settings"
                @refresh="load"
              >
                <template #left>
                  <h2 data-testid="inbox-messages-list-title">
                    {{ t(archived ? 'inboxMessages.archived' : 'inboxMessages.navInbox') }}
                    <span v-if="!archived" class="inbox-inbox-pane__count">({{ unreadCount }})</span>
                  </h2>
                  <PermissionGate v-if="!archived" code="notifications.inbox.mark_all_read">
                    <el-button
                      plain
                      data-testid="inbox-messages-mark-all-read"
                      :disabled="changing || loading || unreadCount === 0"
                      @click="markAllRead"
                    >
                      {{ t('inboxMessages.markAllRead') }}
                    </el-button>
                  </PermissionGate>
                  <PermissionGate v-if="!archived" code="notifications.inbox.archive_batch">
                    <el-button data-testid="inbox-messages-archive-batch" :disabled="changing || loading || selectedMessages.length === 0" @click="archiveMessages(selectedMessages, true)">
                      {{ t('inboxMessages.archiveBatch') }}
                    </el-button>
                  </PermissionGate>
                  <el-button data-testid="inbox-toggle-archive" :disabled="changing" @click="switchPane('inbox', !archived)">{{ t(archived ? 'inboxMessages.navInbox' : 'inboxMessages.archived') }}</el-button>
                  <el-input v-model="sceneFilter" :placeholder="t('inboxMessages.sceneFilter')" clearable @change="resetInboxPosition(); load()" />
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
                  class="art-crud-data-table inbox-messages-data-table"
                  :class="{ 'art-table--header-bg': tableHeaderBackground }"
                  highlight-current-row
                  @row-click="openInboxDetail"
                  @selection-change="selectedMessages = $event"
                >
                  <el-table-column v-if="!archived && session.can('notifications.inbox.archive_batch')" type="selection" width="48" />
                  <el-table-column :label="t('users.columnIndex')" width="72" align="center">
                    <template #default="{ $index }">{{ rowIndex($index) }}</template>
                  </el-table-column>

                  <el-table-column :label="t('inboxMessages.fieldTitle')" min-width="180">
                    <template #default="{ row }">
                      <div translate="no">{{ row.title }}</div>
                    </template>
                  </el-table-column>

                  <el-table-column :label="t('inboxMessages.status')" width="100" align="center">
                    <template #default="{ row }">
                      <el-tag :type="row.status === 'unread' ? 'warning' : 'info'">
                        {{ statusLabel(row.status) }}
                      </el-tag>
                    </template>
                  </el-table-column>

                  <el-table-column
                    :label="t('inboxMessages.fieldContent')"
                    min-width="240"
                    show-overflow-tooltip
                    prop="content"
                  />

                  <el-table-column :label="t('inboxMessages.createdAt')" min-width="180" prop="createdAtUtc" />

                  <el-table-column :label="t('users.columnActions')" width="190" fixed="right" align="center">
                    <template #default="{ row }">
                      <PermissionGate v-if="!archived && !row.archivedAtUtc && row.status === 'unread' && !row.revokedAtUtc" code="notifications.inbox.mark_read">
                        <el-button
                          plain
                          size="small"
                          data-testid="inbox-messages-mark-read"
                          :disabled="changing"
                          @click.stop="markRead(row as InboxMessage)"
                        >
                          {{ t('inboxMessages.markRead') }}
                        </el-button>
                      </PermissionGate>
                      <PermissionGate v-if="!archived && !row.archivedAtUtc" code="notifications.inbox.archive">
                        <el-button data-testid="inbox-messages-archive" :disabled="changing" @click.stop="archiveMessages([row as InboxMessage], false)">{{ t('inboxMessages.archive') }}</el-button>
                      </PermissionGate>
                    </template>
                  </el-table-column>

                  <template #empty>{{ t('inboxMessages.emptyList') }}</template>
                </el-table>

                <div class="art-table__pagination center custom-pagination">
                  <el-pagination class="art-table-pagination"
                    :current-page="page" @update:current-page="turnInboxPage($event, pageSize)"
                    :page-size="pageSize" @update:page-size="turnInboxPage(1, $event)"
                    :page-count="positions.length"
                    :disabled="loading || changing"
                    background
                    layout="sizes, prev, next"
                    :page-sizes="[10, 20, 50, 100]"
                  />
                </div>
              </div>
            </div>
          </el-card>
        </div>

        <div v-if="showSentPane" class="inbox-inbox-pane">
          <ArtSearchBar
            v-model="searchForm"
            class="inbox-inbox-pane__search"
            :items="searchItems"
            :default-visible-count="1"
            :search-label="t('inboxMessages.query')"
            :reset-label="t('inboxMessages.reset')"
            @search="handleSearch"
            @reset="resetSearch"
          />

          <el-card class="art-table-card" shadow="never">
            <div ref="tableMainRef" class="art-crud-table-main">
              <ArtTableHeader
                v-model:table-size="tableSize"
                v-model:zebra="tableZebra"
                v-model:border="tableBorder"
                v-model:header-background="tableHeaderBackground"
                :loading="loading"
                full-class="art-crud-table-main"
                layout="refresh,size,fullscreen,settings"
                @refresh="load"
              >
                <template #left>
                  <h2 data-testid="inbox-messages-sent-list-title">
                    {{ t('inboxMessages.navSent') }}
                    <span class="inbox-inbox-pane__count">({{ total }})</span>
                  </h2>
                </template>
              </ArtTableHeader>

              <div class="art-table" :class="{ 'is-empty': sentItems.length === 0 }">
                <el-table
                  v-loading="loading"
                  :data="sentItems"
                  :height="tableHeight"
                  :size="tableSize"
                  :stripe="tableZebra"
                  :border="tableBorder"
                  :header-cell-style="tableHeaderCellStyle"
                  class="art-crud-data-table inbox-messages-data-table"
                  :class="{ 'art-table--header-bg': tableHeaderBackground }"
                  highlight-current-row
                  @row-click="openSentDetail"
                >
                  <el-table-column :label="t('users.columnIndex')" width="72" align="center">
                    <template #default="{ $index }">{{ rowIndex($index) }}</template>
                  </el-table-column>

                  <el-table-column :label="t('inboxMessages.fieldRecipient')" min-width="160">
                    <template #default="{ row }">
                      <span translate="no">{{ recipientLabel(row.recipientUserId) }}</span>
                    </template>
                  </el-table-column>

                  <el-table-column :label="t('inboxMessages.fieldTitle')" min-width="180">
                    <template #default="{ row }">
                      <div translate="no">{{ row.title }}</div>
                    </template>
                  </el-table-column>

                  <el-table-column :label="t('inboxMessages.status')" width="100" align="center">
                    <template #default="{ row }">
                      <el-tag :type="row.status === 'unread' ? 'warning' : 'info'">
                        {{ statusLabel(row.status) }}
                      </el-tag>
                    </template>
                  </el-table-column>

                  <el-table-column
                    :label="t('inboxMessages.fieldContent')"
                    min-width="240"
                    show-overflow-tooltip
                    prop="content"
                  />

                  <el-table-column :label="t('inboxMessages.sentAt')" min-width="180" prop="createdAtUtc" />

                  <template #empty>{{ t('inboxMessages.emptyList') }}</template>
                </el-table>

                <div class="art-table__pagination center custom-pagination">
                  <el-pagination class="art-table-pagination" @change="load()"
                    v-model:current-page="page"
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
        </div>
      </div>
    </div>

    <el-drawer
      v-model="detailOpen"
      :title="detailTitle"
      size="min(480px, 100vw)"
      data-testid="inbox-messages-detail-drawer"
    >
      <template v-if="detailRecord">
        <dl class="inbox-message-detail">
          <template v-if="detailRecord.mode === 'sent'">
            <div class="inbox-message-detail__row">
              <dt>{{ t('inboxMessages.fieldRecipient') }}</dt>
              <dd translate="no">{{ recipientLabel(detailRecord.message.recipientUserId) }}</dd>
            </div>
          </template>
          <div class="inbox-message-detail__row">
            <dt>{{ t('inboxMessages.status') }}</dt>
            <dd>
              <el-tag :type="detailRecord.message.status === 'unread' ? 'warning' : 'info'">
                {{ statusLabel(detailRecord.message.status) }}
              </el-tag>
            </dd>
          </div>
          <div class="inbox-message-detail__row">
            <dt>
              {{ detailRecord.mode === 'sent' ? t('inboxMessages.sentAt') : t('inboxMessages.createdAt') }}
            </dt>
            <dd translate="no">{{ detailRecord.message.createdAtUtc }}</dd>
          </div>
          <div
            v-if="detailRecord.message.readAtUtc"
            class="inbox-message-detail__row"
          >
            <dt>{{ t('inboxMessages.readAt') }}</dt>
            <dd translate="no">{{ detailRecord.message.readAtUtc }}</dd>
          </div>
          <div class="inbox-message-detail__row inbox-message-detail__row--content">
            <dt>{{ t('inboxMessages.fieldContent') }}</dt>
            <dd class="inbox-message-detail__content" translate="no">{{ detailRecord.message.content }}</dd>
          </div>
        </dl>
        <div v-if="detailRecord.mode === 'inbox'" class="inbox-message-detail__actions">
          <p v-if="detailRecord.message.revokedAtUtc">{{ t('inboxMessages.revoked') }}</p>
          <p v-else-if="isTaskReminder(detailRecord.message) && detailRecord.message.sceneKey === 'workflow.todo.escalation'">
            {{ t('inboxMessages.escalationNotice') }}
          </p>
          <el-button v-if="canOpenResource(detailRecord.message)" data-testid="inbox-open-resource"
            @click="openResource(detailRecord.message)">{{ t(isTaskReminder(detailRecord.message) ? 'inboxMessages.openTodo'
              : detailRecord.message.deepLink?.resourceTypeKey === 'job_execution' ? 'hostJobExecutions.openById' : 'inboxMessages.openResource') }}</el-button>
          <PermissionGate
            v-if="!archived && !detailRecord.message.archivedAtUtc && detailRecord.message.status === 'unread' && !detailRecord.message.revokedAtUtc"
            code="notifications.inbox.mark_read"
          >
            <el-button
              type="primary"
              data-testid="inbox-messages-detail-mark-read"
              :disabled="changing"
              @click="markRead(detailRecord.message)"
            >
              {{ t('inboxMessages.markRead') }}
            </el-button>
          </PermissionGate>
        </div>
      </template>
    </el-drawer>
  </section>
</template>

<style scoped>
.inbox-messages-view {
  min-height: 0;
}

.inbox-messages-view :deep(.inbox-messages-data-table .el-table__row) {
  cursor: pointer;
}

.inbox-message-detail {
  margin: 0;
}

.inbox-message-detail__row {
  display: grid;
  grid-template-columns: 96px 1fr;
  gap: 8px 16px;
  margin-bottom: 16px;
}

.inbox-message-detail__row dt {
  margin: 0;
  color: var(--el-text-color-secondary);
  font-size: 13px;
}

.inbox-message-detail__row dd {
  margin: 0;
  color: var(--el-text-color-primary);
  word-break: break-word;
}

.inbox-message-detail__content {
  white-space: pre-wrap;
  line-height: 1.6;
}

.inbox-message-detail__actions {
  margin-top: 8px;
}

.inbox-mailbox {
  display: flex;
  flex: 1;
  min-height: 0;
  overflow: hidden;
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base);
  background: var(--el-bg-color);
}

.inbox-mailbox__sidebar {
  flex: 0 0 220px;
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding: 16px 12px;
  border-right: 1px solid var(--el-border-color-lighter);
  background: var(--el-fill-color-blank);
}

.inbox-mailbox__compose-btn {
  width: 100%;
  justify-content: center;
  gap: 6px;
}

.inbox-mailbox__section-label {
  margin: 8px 0 0;
  padding: 0 8px;
  font-size: 12px;
  color: var(--el-text-color-secondary);
}

.inbox-mailbox__nav {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.inbox-mailbox__nav-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  width: 100%;
  margin: 0;
  padding: 10px 12px;
  border: none;
  border-radius: var(--el-border-radius-base);
  background: transparent;
  color: var(--el-text-color-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
  transition: background-color 0.15s ease;
}

.inbox-mailbox__nav-item:hover {
  background: var(--el-fill-color-light);
}

.inbox-mailbox__nav-item.is-active {
  background: var(--el-color-primary-light-9);
  color: var(--el-color-primary);
}

.inbox-mailbox__nav-item-main {
  display: inline-flex;
  align-items: center;
  gap: 8px;
}

.inbox-mailbox__badge :deep(.el-badge__content) {
  position: static;
  transform: none;
}

.inbox-mailbox__main {
  flex: 1;
  min-width: 0;
  min-height: 0;
  display: flex;
  flex-direction: column;
}

.inbox-inbox-pane,
.inbox-compose {
  flex: 1;
  min-height: 0;
  display: flex;
  flex-direction: column;
}

.inbox-inbox-pane__search {
  flex-shrink: 0;
  padding: 12px 16px 0;
}

.inbox-inbox-pane__count {
  font-weight: 400;
  color: var(--el-text-color-secondary);
}

.inbox-compose__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 16px 20px 12px;
  border-bottom: 1px solid var(--el-border-color-lighter);
}

.inbox-compose__header h2 {
  margin: 0;
  font-size: 18px;
  font-weight: 600;
}

.inbox-compose__header-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.inbox-compose__form {
  flex: 1;
  min-height: 0;
  display: flex;
  flex-direction: column;
  gap: 16px;
  padding: 16px 20px 20px;
  overflow: auto;
}

.inbox-compose__field {
  margin: 0;
}

.inbox-compose__notice {
  overflow-wrap: anywhere;
}

.inbox-compose__notice .el-button {
  margin: 4px;
}

.inbox-compose__field--grow {
  flex: 1;
  min-height: 200px;
}

.inbox-compose__field--grow :deep(.el-textarea),
.inbox-compose__field--grow :deep(textarea) {
  height: 100%;
  min-height: 200px;
}

.inbox-messages-view :deep(.inbox-inbox-pane .art-table-card) {
  flex: 1;
  display: flex;
  flex-direction: column;
  min-height: 0;
  margin: 12px 16px 16px;
  border: none;
}

.inbox-messages-view :deep(.inbox-inbox-pane .art-table-card .el-card__body) {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-height: 0;
  padding: 0;
}

@media (max-width: 760px) {
  .inbox-mailbox { flex-direction: column; overflow: auto; }
  .inbox-mailbox__sidebar, .inbox-mailbox__nav { flex-direction: row; flex-wrap: wrap; align-items: center; }
  .inbox-mailbox__sidebar { flex: none; padding: 8px; border-right: 0; }
  .inbox-mailbox__section-label { display: none; }
  .inbox-mailbox__compose-btn { width: auto; }
  .inbox-mailbox__main { min-height: 480px; }
  .inbox-compose__header { flex-wrap: wrap; padding: 8px; }
  .inbox-compose__form { padding: 12px; }
}
</style>
