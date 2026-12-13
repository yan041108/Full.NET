import {
  inject,
  ref,
  type InjectionKey,
  type Ref
} from 'vue';
import {
  NOTIFICATIONS_REALTIME_CODES,
  createNotificationsRealtimeController,
  type NotificationsRealtimeController,
  type NotificationsRealtimeOptions,
  type NotificationsRealtimeSession,
  type RealtimeMessage
} from '@fullnet/client-contracts';
import type { InboxUnreadCount } from '@fullnet/client-contracts';
import { notificationPermissions, notificationUser } from './access';
import { getInboxUnreadCount } from '../api/inbox-messages';

/** Vue 端通知实时状态，只暴露 UI 真正需要的未读数与修订号。 */
export interface VueNotificationsRealtimeState {
  unreadCount: Ref<number>;
  inboxRevision: Ref<number>;
  announcementRevision: Ref<number>;
  refreshUnreadCount(): Promise<void>;
  whenSettled(): Promise<void>;
  dispose(): Promise<void>;
}

/** 创建实时通知状态所需依赖，可在测试中替换 HTTP 与实时控制器。 */
export interface VueNotificationsRealtimeOptions {
  session: NotificationsRealtimeSession;
  enabled?: boolean;
  hubPath?: string;
  loadUnreadCount?: (signal: AbortSignal) => Promise<InboxUnreadCount>;
  onSessionRevoked?: (sessionId: string) => void;
  realtimeFactory?: (
    options: NotificationsRealtimeOptions
  ) => NotificationsRealtimeController;
}

/** 注入键，供壳层和通知面板共享同一份实时状态。 */
export const notificationsRealtimeKey:
  InjectionKey<VueNotificationsRealtimeState> = Symbol('notifications-realtime');

/** 未提供 Provider 时的失败关闭回退状态。 */
const fallbackState: VueNotificationsRealtimeState = {
  unreadCount: ref(0),
  inboxRevision: ref(0),
  announcementRevision: ref(0),
  refreshUnreadCount: async () => undefined,
  whenSettled: async () => undefined,
  dispose: async () => undefined
};

/** 创建 Vue 端实时通知状态，UI 只消费修订号和未读数，不持有传输令牌。 */
export function createVueNotificationsRealtime(
  options: VueNotificationsRealtimeOptions
): VueNotificationsRealtimeState {
  if (options.enabled === false) {
    return {
      unreadCount: ref(0),
      inboxRevision: ref(0),
      announcementRevision: ref(0),
      refreshUnreadCount: async () => undefined,
      whenSettled: async () => undefined,
      dispose: async () => undefined
    };
  }

  const unreadCount = ref(0);
  const inboxRevision = ref(0);
  const announcementRevision = ref(0);
  let disposed = false;
  let canReceiveAnnouncements = false;
  let inboxKey: string | undefined;
  let active: AbortController | undefined;
  let queued = false;
  let refreshInbox = false;
  let loadTransition = Promise.resolve();

  /** 仅把实时消息转换为本地修订号或刷新提示，真正未读数仍以 HTTP 权威值为准。 */
  const onMessage = (message: RealtimeMessage): void => {
    if (disposed) return;
    if (message.code === NOTIFICATIONS_REALTIME_CODES.sessionRevoked) {
      const sessionId = readSessionId(message.data);
      if (sessionId !== undefined) {
        options.onSessionRevoked?.(sessionId);
      }
      return;
    }

    if (message.code === NOTIFICATIONS_REALTIME_CODES.announcementPublished) {
      if (canReceiveAnnouncements) announcementRevision.value++;
      return;
    }
    if (!inboxKey) return;
    if (message.code === NOTIFICATIONS_REALTIME_CODES.inboxMessageReceived) {
      inboxRevision.value++;
    } else if (message.code === NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged) {
      inboxRevision.value++;
      void refreshUnreadCount();
    }
  };

  const realtime = (options.realtimeFactory
    ?? createNotificationsRealtimeController)({
    session: options.session,
    onMessage,
    onReconnected: () => {
      if (canReceiveAnnouncements) announcementRevision.value++;
      return queueLoad(true);
    },
    hubPath: options.hubPath
  });
  const unsubscribeSession = options.session.subscribe(snapshot => {
    const user = notificationUser(snapshot);
    canReceiveAnnouncements = user?.tenantId === null && (user.permissions.includes(notificationPermissions.notices)
      || user.permissions.includes('notifications.announcements.read'));
    const key = user?.permissions.includes(notificationPermissions.inbox)
      ? JSON.stringify([user.id, user.sessionId, user.actorScope, user.scope, user.tenantId]) : undefined;
    if (key === inboxKey) return;
    inboxKey = key;
    resetUnreadCount();
    if (key) void refreshUnreadCount();
  });

  function resetUnreadCount(): void {
    active?.abort();
    active = undefined;
    queued = refreshInbox = false;
    unreadCount.value = 0;
    // 即使旧传输不响应取消，新会话也能立即查询和完成等待。
    loadTransition = Promise.resolve();
  }

  function refreshUnreadCount(): Promise<void> {
    return queueLoad(false);
  }

  /** 每个会话最多保留一个在途请求和一次后续刷新。实时载荷不直接决定徽标。 */
  function queueLoad(refreshPage: boolean): Promise<void> {
    if (disposed || !inboxKey) return Promise.resolve();
    queued = true;
    refreshInbox ||= refreshPage;
    if (!active) {
      active = new AbortController();
      loadTransition = drainLoads(active);
    }
    return loadTransition;
  }

  async function drainLoads(controller: AbortController): Promise<void> {
    const load = options.loadUnreadCount ?? getInboxUnreadCount;
    try {
      while (queued && !controller.signal.aborted) {
        queued = false;
        try {
          const response = await load(controller.signal);
          if (controller.signal.aborted) return;
          if (queued || !Number.isSafeInteger(response.unreadCount) || response.unreadCount < 0) continue;
          unreadCount.value = response.unreadCount;
          if (refreshInbox) inboxRevision.value++;
        } catch {
          // 同一会话短暂离线保留已核实的数字，跨会话时已清零。
        } finally {
          if (!controller.signal.aborted && !queued) refreshInbox = false;
        }
      }
    } finally {
      if (active === controller) active = undefined;
    }
  }

  return {
    refreshUnreadCount,
    unreadCount,
    inboxRevision,
    announcementRevision,
    async whenSettled(): Promise<void> {
      await Promise.all([loadTransition, realtime.whenSettled()]);
    },
    async dispose(): Promise<void> {
      if (disposed) {
        return;
      }

      disposed = true;
      resetUnreadCount();
      unsubscribeSession();
      await realtime.dispose();
      await loadTransition;
    }
  };
}

/** 读取当前注入的通知实时状态；缺失 Provider 时返回零值回退实现。 */
export function useNotificationsRealtime(): VueNotificationsRealtimeState {
  return inject(notificationsRealtimeKey, fallbackState);
}

function readSessionId(data: Record<string, unknown> | undefined): string | undefined {
  const value = data?.sessionId;
  return typeof value === 'string' && value.length > 0 ? value : undefined;
}
