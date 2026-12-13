<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue';
import { Bell, ChatDotRound, Close, Message, Tickets } from '@element-plus/icons-vue';
import { ElButton } from 'element-plus';
import { useRouter } from 'vue-router';
import { listInboxMessages, markAllInboxMessagesRead } from '../../../api/inbox-messages';
import { listMyHostAnnouncements, markAllMyHostAnnouncementsRead } from '../../../api/my-host-announcements';
import { listMyWorkflowTodos } from '../../../api/workflow-todos';
import { useSessionStore } from '../../../auth/session';
import { useAuthorizedViewScope } from '../../../composables/useAuthorizedViewScope';
import { showProblem, showSuccess } from '../../../feedback/fullNetMessage';
import { useAdminI18n } from '../../../i18n/adminI18n';
import { notificationPermissions, notificationTabs, type NotificationTab } from '../../../notifications/access';
import { useNotificationsRealtime } from '../../../notifications/realtime';

defineOptions({ name: 'ArtNotificationPanel' });

const props = defineProps<{
  title: string;
  markReadLabel: string;
  viewAllLabel: string;
  emptyLabel: string;
  tabNoticeLabel: string;
  tabMessageLabel: string;
  tabPendingLabel: string;
}>();

const emit = defineEmits<{ dismiss: []; close: [] }>();
const session = useSessionStore();
const router = useRouter();
const { t, locale } = useAdminI18n();
const realtime = useNotificationsRealtime();
const tabs = computed(() => notificationTabs(session));
const labels = computed(() => ({ inbox: props.tabMessageLabel, notices: props.tabNoticeLabel, todos: props.tabPendingLabel }));
const icons = { inbox: ChatDotRound, notices: Bell, todos: Tickets };
const routes = { inbox: 'inbox-messages', notices: 'my-host-announcements', todos: 'workflow-todos' };
const active = ref<NotificationTab>(tabs.value[0] ?? 'inbox');
const panel = ref<HTMLElement>();
const loading = ref(false);
const changing = ref(false);
const failed = ref(false);
const total = ref(0);
const rows = shallowRef<Array<{ id: string; title: string; time: string }>>([]);
const markPermission = computed(() => {
  if (!tabs.value.includes(active.value) || active.value === 'todos') return;
  const permission = active.value === 'inbox'
    ? 'notifications.inbox.mark_all_read' : 'notifications.announcements.received.mark_all_read';
  return session.can(permission) ? permission : undefined;
});

const scope = useAuthorizedViewScope(session, reset, load);
let query: ReturnType<typeof scope.begin>;
let queued = false;
// 重试按钮会随加载状态卸载，焦点落到文档时 Escape 仍应关闭当前面板。
function dismissOnEscape(event: KeyboardEvent): void {
  if (event.key === 'Escape' && !event.defaultPrevented) {
    event.preventDefault();
    emit('dismiss');
  }
}
onMounted(() => {
  panel.value?.focus();
  document.addEventListener('keydown', dismissOnEscape);
});
onBeforeUnmount(() => document.removeEventListener('keydown', dismissOnEscape));
watch(() => session.switching, () => scope.invalidate(), { flush: 'sync' });
watch(realtime.inboxRevision, () => { if (active.value === 'inbox') refresh(); });
watch(realtime.announcementRevision, () => { if (active.value === 'notices') refresh(); });

function reset(): void {
  query?.cancel();
  query = undefined;
  queued = loading.value = changing.value = failed.value = false;
  rows.value = [];
  total.value = 0;
}

function select(tab: NotificationTab): void {
  if (tab === active.value || changing.value || !tabs.value.includes(tab)) return;
  reset();
  active.value = tab;
  void load();
}

function refresh(): void {
  if (loading.value || changing.value) queued = true;
  else void load();
}

/** 只读取当前标签的前五条，徽标和全部已读均使用服务端完整范围。 */
async function load(): Promise<void> {
  const tab = active.value;
  if (!tabs.value.includes(tab) || loading.value || changing.value) return;
  const request = scope.begin(notificationPermissions[tab]);
  if (!request) return;
  query = request;
  loading.value = true;
  failed.value = queued = false;
  const page = { page: 1, pageSize: 5 };
  try {
    if (tab === 'inbox') {
      const result = await listInboxMessages({ ...page, status: 'unread' }, request.signal);
      if (!request.current()) return;
      rows.value = result.items.map(item => ({ id: item.id, title: item.title, time: item.createdAtUtc }));
      total.value = result.total;
    } else if (tab === 'notices') {
      const result = await listMyHostAnnouncements({ ...page, isRead: false }, request.signal);
      if (!request.current()) return;
      rows.value = result.items.map(item => ({ id: item.id, title: item.title, time: item.publishedAtUtc }));
      total.value = result.total;
    } else {
      const result = await listMyWorkflowTodos(page, request.signal);
      if (!request.current()) return;
      rows.value = result.items.map(item => ({ id: item.id, title: item.businessTitle || item.nodeKey, time: item.arrivedAtUtc }));
      total.value = result.total;
    }
  } catch {
    if (request.current()) {
      failed.value = true;
      rows.value = [];
      total.value = 0;
    }
  } finally {
    request.finish();
    if (request.current()) {
      query = undefined;
      loading.value = false;
      if (queued) void load();
    }
  }
}

async function markAll(): Promise<void> {
  const permission = markPermission.value;
  if (!permission || changing.value || loading.value || failed.value || total.value <= 0) return;
  const request = scope.begin(permission);
  if (!request) return;
  const inbox = active.value === 'inbox';
  changing.value = true;
  try {
    const result = await (inbox ? markAllInboxMessagesRead : markAllMyHostAnnouncementsRead)(request.signal);
    if (!request.current()) return;
    if (!Number.isSafeInteger(result.unreadCount) || result.unreadCount < 0) throw new Error('client.invalid_unread_count');
    if (inbox) {
      void realtime.refreshUnreadCount();
      realtime.inboxRevision.value++;
    } else {
      realtime.announcementRevision.value++;
    }
    showSuccess(t(inbox ? 'inboxMessages.markAllReadSuccess' : 'myHostAnnouncements.markAllReadSuccess'));
  } catch (error) {
    if (request.current()) showProblem(error, t(inbox ? 'inboxMessages.operationFailed' : 'myHostAnnouncements.operationFailed'));
  } finally {
    if (request.current()) {
      changing.value = false;
      if (queued) void load();
    }
    request.finish();
  }
}

function viewAll(): void {
  if (!tabs.value.includes(active.value) || changing.value) return;
  void router.push({ name: routes[active.value] });
  emit('close');
}

function formatTime(value: string): string {
  const date = new Date(value);
  return Number.isNaN(date.valueOf()) ? value : date.toLocaleString(locale.value);
}
</script>

<template>
  <div
    v-if="tabs.includes(active)"
    id="art-notification-panel"
    ref="panel"
    class="art-notification-panel art-card-sm"
    role="dialog"
    tabindex="-1"
    :aria-label="title"
    @click.stop
  >
    <div class="art-notification-panel__header">
      <span class="art-notification-panel__title">{{ title }}</span>
      <button v-if="markPermission" type="button" class="art-notification-panel__mark-read"
        :disabled="loading || changing || failed || total <= 0" @click="markAll">
        {{ markReadLabel }}
      </button>
      <button type="button" class="art-notification-panel__close" :aria-label="t('shell.tabMenu.close')" @click="emit('dismiss')">
        <Close aria-hidden="true" />
      </button>
    </div>
    <ul class="art-notification-panel__tabs">
      <li v-for="tab in tabs" :key="tab" :class="{ 'is-active': tab === active }">
        <button type="button" :aria-pressed="tab === active" :disabled="changing" @click="select(tab)">
          {{ labels[tab] }}<span v-if="active === tab && !loading && !failed"> ({{ total }})</span>
        </button>
      </li>
    </ul>
    <div class="art-notification-panel__body">
      <div class="art-notification-panel__scroll" :aria-busy="loading || changing">
        <p v-if="loading" class="art-notification-panel__empty" role="status">{{ t('common.loading') }}</p>
        <div v-else-if="failed" class="art-notification-panel__empty" role="alert">
          <p>{{ t('common.loadFailed') }}</p>
          <el-button text @click="load">{{ t('common.refresh') }}</el-button>
        </div>
        <ul v-else-if="rows.length" class="art-notification-panel__list">
          <li v-for="item in rows" :key="item.id" class="art-notification-panel__item">
            <span class="art-notification-panel__icon is-theme">
              <component :is="icons[active]" aria-hidden="true" />
            </span>
            <div>
              <h4 translate="no">{{ item.title }}</h4>
              <time :datetime="item.time">{{ formatTime(item.time) }}</time>
            </div>
          </li>
        </ul>
        <div v-else class="art-notification-panel__empty" role="status">
          <Message aria-hidden="true" />
          <p>{{ emptyLabel.replace('{name}', labels[active]) }}</p>
        </div>
      </div>
      <el-button class="art-notification-panel__view-all" :disabled="changing" @click="viewAll">
        {{ viewAllLabel }}
      </el-button>
    </div>
  </div>
</template>

<style scoped>
.art-notification-panel {
  position: absolute;
  top: calc(var(--art-header-height) + 6px);
  right: 20px;
  z-index: 80;
  width: 360px;
  max-width: calc(100vw - 24px);
  height: min(500px, calc(100dvh - var(--art-header-height) - 16px));
  overflow: hidden;
  border: 1px solid var(--art-card-border);
  border-radius: var(--art-custom-radius, 8px);
  background: var(--art-default-box-color);
  box-shadow: var(--art-shadow-soft);
}

.art-notification-panel__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 14px 14px 0;
}

.art-notification-panel__title {
  font-size: 16px;
  font-weight: 600;
}

.art-notification-panel__close,
.art-notification-panel__tabs button,
.art-notification-panel__mark-read {
  padding: 4px 6px;
  border: 0;
  border-radius: 4px;
  background: transparent;
  color: var(--art-gray-700);
  font-size: 12px;
  cursor: pointer;
}

.art-notification-panel__title { margin-right: auto; }
.art-notification-panel__close { display: flex; margin-left: 6px; }
.art-notification-panel__close svg { width: 16px; height: 16px; }
.art-notification-panel__tabs button { padding: 0; height: 100%; color: inherit; font-size: inherit; }
.art-notification-panel button:disabled { opacity: 0.55; cursor: not-allowed; }
.art-notification-panel__close:hover,
.art-notification-panel__mark-read:hover {
  background: var(--art-hover-color);
}

.art-notification-panel__tabs {
  display: flex;
  gap: 12px;
  margin: 0;
  padding: 0 14px;
  list-style: none;
  border-bottom: 1px solid var(--art-card-border);
}

.art-notification-panel__tabs li {
  min-height: 48px;
  color: var(--art-gray-700);
  font-size: 13px;
  line-height: 1.3;
  cursor: pointer;
  user-select: none;
}

.art-notification-panel__tabs li.is-active {
  color: var(--art-theme-color);
  border-bottom: 2px solid var(--art-theme-color);
}

.art-notification-panel__body {
  display: flex;
  flex-direction: column;
  height: calc(100% - 95px);
}

.art-notification-panel__scroll {
  flex: 1;
  overflow-y: auto;
  scrollbar-width: thin;
}

.art-notification-panel__list {
  margin: 0;
  padding: 0;
  list-style: none;
}

.art-notification-panel__item {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 14px;
  overflow-wrap: anywhere;
}

.art-notification-panel__item h4 {
  margin: 0;
  font-size: 14px;
  font-weight: 400;
  line-height: 1.4;
}

.art-notification-panel__item time {
  display: block;
  margin: 6px 0 0;
  color: var(--art-gray-500);
  font-size: 12px;
}

.art-notification-panel__icon {
  display: grid;
  flex-shrink: 0;
  width: 36px;
  height: 36px;
  place-items: center;
  border-radius: 8px;
}

.art-notification-panel__icon svg {
  width: 18px;
  height: 18px;
}

.art-notification-panel__icon.is-theme {
  background: rgb(64 158 255 / 12%);
  color: var(--art-theme-color);
}

.art-notification-panel__empty {
  padding: 80px 16px 24px;
  color: var(--art-gray-500);
  text-align: center;
}

.art-notification-panel__empty svg {
  width: 48px;
  height: 48px;
}

.art-notification-panel__empty p {
  margin: 14px 0 0;
  font-size: 12px;
}

.art-notification-panel__view-all {
  width: calc(100% - 28px);
  margin: 12px 14px 16px;
}

@media (max-width: 640px) {
  .art-notification-panel {
    top: calc(var(--art-header-height) + 2px);
    right: 0;
    width: 100%;
    max-width: 100%;
    height: min(80dvh, calc(100dvh - var(--art-header-height) - 12px));
    border-radius: 0;
  }
}
</style>
