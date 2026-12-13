import { describe, expect, it, vi } from 'vitest';
import {
  NOTIFICATIONS_REALTIME_CODES,
  type IdentitySessionSnapshot,
  type NotificationsRealtimeOptions,
  type RealtimeMessage
} from '@fullnet/client-contracts';
import { createVueNotificationsRealtime } from './realtime';

describe('Vue Notifications 实时状态', () => {
  it('无权读取收件箱时不查询未读数，仍能接收公告和会话撤销', async () => {
    const session = createSession();
    const loadUnreadCount = vi.fn().mockResolvedValue({ unreadCount: 42 });
    const onSessionRevoked = vi.fn();
    let hub!: NotificationsRealtimeOptions;
    const state = createVueNotificationsRealtime({ session, loadUnreadCount, onSessionRevoked,
      realtimeFactory: options => {
        hub = options;
        return { whenSettled: async () => undefined, dispose: async () => undefined };
      }
    });
    const snapshot = authenticatedSnapshot();
    snapshot.currentUser!.permissions = ['notifications.announcements.received.read'];
    session.publish(snapshot);
    hub.onMessage({ code: NOTIFICATIONS_REALTIME_CODES.inboxMessageReceived });
    hub.onMessage({ code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged });
    hub.onMessage({ code: NOTIFICATIONS_REALTIME_CODES.announcementPublished });
    hub.onMessage({ code: NOTIFICATIONS_REALTIME_CODES.sessionRevoked, data: { sessionId: 'old' } });
    await hub.onReconnected?.();
    await state.whenSettled();
    expect(loadUnreadCount).not.toHaveBeenCalled();
    expect(state.inboxRevision.value).toBe(0);
    expect(state.announcementRevision.value).toBeGreaterThan(0);
    expect(onSessionRevoked).toHaveBeenCalledWith('old');
    await state.dispose();
  });

  it('切换时立即清空徽标，新身份不等待旧请求，失败不显示旧数', async () => {
    const session = createSession();
    const old = Promise.withResolvers<{ unreadCount: number }>();
    const loadUnreadCount = vi.fn().mockResolvedValueOnce({ unreadCount: 4 })
      .mockReturnValueOnce(old.promise).mockRejectedValueOnce(new Error('offline'));
    let hub!: NotificationsRealtimeOptions;
    const state = createVueNotificationsRealtime({ session, loadUnreadCount,
      realtimeFactory: options => {
        hub = options;
        return { whenSettled: async () => undefined, dispose: async () => undefined };
      }
    });
    session.publish(authenticatedSnapshot());
    await state.whenSettled();
    hub.onMessage({ code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged });
    session.publish({ ...authenticatedSnapshot(), switching: true });
    expect(state.unreadCount.value).toBe(0);
    expect(loadUnreadCount.mock.calls[1]![0].aborted).toBe(true);
    session.publish(authenticatedSnapshot('another-session'));
    await state.whenSettled();
    expect(loadUnreadCount).toHaveBeenCalledTimes(3);
    old.resolve({ unreadCount: 90 });
    await Promise.resolve();
    expect(state.unreadCount.value).toBe(0);
    await state.dispose();
  });

  it('语言等非身份变化不重复查询，撤权、强制改密和错误租户作用域清零', async () => {
    const session = createSession();
    const loadUnreadCount = vi.fn().mockResolvedValue({ unreadCount: 9 });
    const state = createVueNotificationsRealtime({
      session, loadUnreadCount,
      realtimeFactory: () => ({ whenSettled: async () => undefined, dispose: async () => undefined })
    });
    const snapshot = authenticatedSnapshot();
    const user = snapshot.currentUser!;
    session.publish(snapshot);
    await state.whenSettled();
    session.publish({ ...snapshot, savingLocale: true });
    expect(state.unreadCount.value).toBe(9);
    expect(loadUnreadCount).toHaveBeenCalledOnce();
    for (const invalid of [{ permissions: [] }, { passwordChangeRequired: true },
      { tenantId: '019bc2b1-2a40-7cc3-8992-a80de51bf294' }]) {
      const before = loadUnreadCount.mock.calls.length;
      session.publish({ ...snapshot, currentUser: { ...user, ...invalid } });
      await state.refreshUnreadCount();
      expect(state.unreadCount.value).toBe(0);
      expect(loadUnreadCount).toHaveBeenCalledTimes(before);
      session.publish(snapshot);
      await state.whenSettled();
      expect(state.unreadCount.value).toBe(9);
    }
    await state.dispose();
    expect(state.unreadCount.value).toBe(0);
  });

  it('慢请求期间将刷新风暴合并为一次后续刷新', async () => {
    const session = createSession();
    const first = Promise.withResolvers<{ unreadCount: number }>();
    const loadUnreadCount = vi.fn().mockReturnValueOnce(first.promise)
      .mockResolvedValue({ unreadCount: 8 });
    let onMessage: NotificationsRealtimeOptions['onMessage'] | undefined;
    const state = createVueNotificationsRealtime({
      session, loadUnreadCount,
      realtimeFactory: options => {
        onMessage = options.onMessage;
        return { whenSettled: async () => undefined, dispose: async () => undefined };
      }
    });
    session.publish(authenticatedSnapshot());
    await Promise.resolve();
    for (let i = 0; i < 1000; i++) {
      onMessage?.({ code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged });
    }
    first.resolve({ unreadCount: 1 });
    await state.whenSettled();
    expect(loadUnreadCount).toHaveBeenCalledTimes(2);
    expect(state.unreadCount.value).toBe(8);
    await state.dispose();
  });

  it('退出会话丢弃慢请求之后排队的刷新', async () => {
    const session = createSession();
    const first = Promise.withResolvers<{ unreadCount: number }>();
    const loadUnreadCount = vi.fn().mockReturnValueOnce(first.promise)
      .mockResolvedValue({ unreadCount: 8 });
    let onMessage: NotificationsRealtimeOptions['onMessage'] | undefined;
    const state = createVueNotificationsRealtime({
      session, loadUnreadCount,
      realtimeFactory: options => {
        onMessage = options.onMessage;
        return { whenSettled: async () => undefined, dispose: async () => undefined };
      }
    });
    session.publish(authenticatedSnapshot());
    await Promise.resolve();
    onMessage?.({ code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged });
    session.publish(anonymousSnapshot());
    first.resolve({ unreadCount: 99 });
    await state.whenSettled();
    expect(loadUnreadCount).toHaveBeenCalledOnce();
    expect(state.unreadCount.value).toBe(0);
    await state.dispose();
  });

  it('显式禁用时不连接 Hub 也不查询未读数', async () => {
    const session = createSession();
    const loadUnreadCount = vi.fn();
    const realtimeFactory = vi.fn();

    const state = createVueNotificationsRealtime({
      session,
      enabled: false,
      loadUnreadCount,
      realtimeFactory
    });

    await state.whenSettled();
    expect(realtimeFactory).not.toHaveBeenCalled();
    expect(session.subscribe).not.toHaveBeenCalled();
    expect(loadUnreadCount).not.toHaveBeenCalled();
    await state.dispose();
  });

  it('将管理端解析后的 API Hub 地址传给共享 SignalR 客户端', async () => {
    const session = createSession();
    const realtimeFactory = vi.fn(() => ({
      whenSettled: async () => undefined,
      dispose: async () => undefined
    }));
    const hubPath = 'http://localhost:5149/hubs/notifications';

    const state = createVueNotificationsRealtime({
      session,
      hubPath,
      realtimeFactory
    });

    expect(realtimeFactory).toHaveBeenCalledWith(expect.objectContaining({
      hubPath
    }));
    await state.dispose();
  });

  it('同步初始未读数并按稳定消息推进页面修订号', async () => {
    const session = createSession();
    const loadUnreadCount = vi.fn()
      .mockResolvedValueOnce({ unreadCount: 4 })
      .mockResolvedValueOnce({ unreadCount: 2 });
    let onMessage: ((message: RealtimeMessage) => void) | undefined;
    const disposeRealtime = vi.fn().mockResolvedValue(undefined);
    const state = createVueNotificationsRealtime({
      session,
      loadUnreadCount,
      realtimeFactory: (options: NotificationsRealtimeOptions) => {
        onMessage = options.onMessage;
        return {
          whenSettled: async () => undefined,
          dispose: disposeRealtime
        };
      }
    });

    session.publish(authenticatedSnapshot());
    await state.whenSettled();
    expect(loadUnreadCount).toHaveBeenCalledOnce();
    expect(state.unreadCount.value).toBe(4);

    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.inboxMessageReceived,
      data: { messageId: 'message-id' }
    });
    expect(state.inboxRevision.value).toBe(1);

    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged,
      data: { unreadCount: 2 }
    });
    await state.whenSettled();
    expect(state.unreadCount.value).toBe(2);
    expect(state.inboxRevision.value).toBe(2);

    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.announcementPublished,
      data: { announcementId: 'announcement-id' }
    });
    expect(state.announcementRevision.value).toBe(1);

    session.publish(anonymousSnapshot());
    await state.whenSettled();
    expect(state.unreadCount.value).toBe(0);

    await state.dispose();
    expect(session.unsubscribe).toHaveBeenCalledOnce();
    expect(disposeRealtime).toHaveBeenCalledOnce();
  });

  it('忽略无效未读数且旧会话查询不得覆盖新会话', async () => {
    const session = createSession();
    let resolveFirst: ((value: { unreadCount: number }) => void) | undefined;
    const loadUnreadCount = vi.fn()
      .mockReturnValueOnce(new Promise(resolve => {
        resolveFirst = resolve;
      }))
      .mockResolvedValueOnce({ unreadCount: 7 })
      .mockResolvedValueOnce({ unreadCount: 7 });
    let onMessage: ((message: RealtimeMessage) => void) | undefined;
    const state = createVueNotificationsRealtime({
      session,
      loadUnreadCount,
      realtimeFactory: options => {
        onMessage = options.onMessage;
        return {
          whenSettled: async () => undefined,
          dispose: async () => undefined
        };
      }
    });

    session.publish(authenticatedSnapshot('session-a'));
    session.publish(authenticatedSnapshot('session-b'));
    resolveFirst?.({ unreadCount: 99 });
    await state.whenSettled();
    expect(state.unreadCount.value).toBe(7);

    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged,
      data: { unreadCount: -1 }
    });
    await state.whenSettled();
    expect(state.unreadCount.value).toBe(7);
    await state.dispose();
  });

  it('租户上下文切换期间不使用旧作用域补拉未读数', async () => {
    const session = createSession();
    const loadUnreadCount = vi.fn().mockResolvedValue({ unreadCount: 2 });
    const state = createVueNotificationsRealtime({
      session,
      loadUnreadCount,
      realtimeFactory: () => ({
        whenSettled: async () => undefined,
        dispose: async () => undefined
      })
    });

    session.publish(authenticatedSnapshot());
    await state.whenSettled();
    expect(loadUnreadCount).toHaveBeenCalledOnce();

    session.publish({
      ...authenticatedSnapshot(),
      switching: true
    });
    await state.whenSettled();
    expect(loadUnreadCount).toHaveBeenCalledOnce();

    session.publish({
      ...authenticatedSnapshot(),
      currentUser: {
        ...authenticatedSnapshot().currentUser!,
        tenantId: '019bc2b1-2a40-7cc3-8992-a80de51bf294',
        scope: 'tenant:019bc2b12a407cc38992a80de51bf294'
      },
      currentContextName: 'Full.NET Local'
    });
    await state.whenSettled();
    expect(loadUnreadCount).toHaveBeenCalledTimes(2);
    await state.dispose();
  });

  it('SignalR 重连后补拉未读数并刷新当前收件箱', async () => {
    const session = createSession();
    const loadUnreadCount = vi.fn()
      .mockResolvedValueOnce({ unreadCount: 2 })
      .mockResolvedValueOnce({ unreadCount: 6 });
    let onReconnected: (() => void | Promise<void>) | undefined;
    const state = createVueNotificationsRealtime({
      session,
      loadUnreadCount,
      realtimeFactory: options => {
        onReconnected = (options as NotificationsRealtimeOptions & {
          onReconnected?: () => void | Promise<void>;
        }).onReconnected;
        return {
          whenSettled: async () => undefined,
          dispose: async () => undefined
        };
      }
    });

    session.publish(authenticatedSnapshot());
    await state.whenSettled();
    await onReconnected?.();
    await state.whenSettled();

    expect(loadUnreadCount).toHaveBeenCalledTimes(2);
    expect(state.unreadCount.value).toBe(6);
    expect(state.inboxRevision.value).toBe(1);
    await state.dispose();
  });

  it('会话撤销通知仅在包含有效 sessionId 时触发回调', async () => {
    const session = createSession();
    const onSessionRevoked = vi.fn();
    let onMessage: ((message: RealtimeMessage) => void) | undefined;
    const state = createVueNotificationsRealtime({
      session,
      onSessionRevoked,
      realtimeFactory: options => {
        onMessage = options.onMessage;
        return {
          whenSettled: async () => undefined,
          dispose: async () => undefined
        };
      }
    });

    session.publish(authenticatedSnapshot('session-a'));
    await state.whenSettled();

    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.sessionRevoked,
      data: { sessionId: 'session-a' }
    });
    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.sessionRevoked,
      data: { sessionId: 'session-b' }
    });
    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.sessionRevoked,
      data: {}
    });

    expect(onSessionRevoked).toHaveBeenCalledTimes(2);
    expect(onSessionRevoked).toHaveBeenNthCalledWith(1, 'session-a');
    expect(onSessionRevoked).toHaveBeenNthCalledWith(2, 'session-b');
    await state.dispose();
  });

  it('相同 sessionId 的重复撤销通知会多次触发回调', async () => {
    const session = createSession();
    const onSessionRevoked = vi.fn();
    let onMessage: ((message: RealtimeMessage) => void) | undefined;
    const state = createVueNotificationsRealtime({
      session,
      onSessionRevoked,
      realtimeFactory: options => {
        onMessage = options.onMessage;
        return {
          whenSettled: async () => undefined,
          dispose: async () => undefined
        };
      }
    });

    session.publish(authenticatedSnapshot('session-a'));
    await state.whenSettled();

    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.sessionRevoked,
      data: { sessionId: 'session-a' }
    });
    onMessage?.({
      code: NOTIFICATIONS_REALTIME_CODES.sessionRevoked,
      data: { sessionId: 'session-a' }
    });

    expect(onSessionRevoked).toHaveBeenCalledTimes(2);
    expect(onSessionRevoked).toHaveBeenNthCalledWith(1, 'session-a');
    expect(onSessionRevoked).toHaveBeenNthCalledWith(2, 'session-a');
    await state.dispose();
  });

  it('SignalR 重连后的补拉失败保持现有状态且不传播异常', async () => {
    const session = createSession();
    const loadUnreadCount = vi.fn()
      .mockResolvedValueOnce({ unreadCount: 3 })
      .mockRejectedValueOnce(new Error('offline'));
    let onReconnected: (() => void | Promise<void>) | undefined;
    const state = createVueNotificationsRealtime({
      session,
      loadUnreadCount,
      realtimeFactory: options => {
        onReconnected = (options as NotificationsRealtimeOptions & {
          onReconnected?: () => void | Promise<void>;
        }).onReconnected;
        return {
          whenSettled: async () => undefined,
          dispose: async () => undefined
        };
      }
    });

    session.publish(authenticatedSnapshot());
    await state.whenSettled();
    await expect(onReconnected?.()).resolves.toBeUndefined();
    await state.whenSettled();

    expect(state.unreadCount.value).toBe(3);
    expect(state.inboxRevision.value).toBe(0);
    await state.dispose();
  });
});

function createSession() {
  let listener: ((snapshot: IdentitySessionSnapshot) => void) | undefined;
  const session = {
    unsubscribe: vi.fn(),
    snapshot: () => anonymousSnapshot(),
    readAccessToken: () => 'access-token',
    subscribe: vi.fn((value: (snapshot: IdentitySessionSnapshot) => void) => {
      listener = value;
      value(anonymousSnapshot());
      return session.unsubscribe;
    }),
    publish(snapshot: IdentitySessionSnapshot) {
      listener?.(snapshot);
    }
  };
  return session;
}

function authenticatedSnapshot(sessionId = 'session-id'): IdentitySessionSnapshot {
  return {
    state: 'authenticated',
    currentUser: {
      id: 'user-id',
      username: 'admin',
      displayName: '系统管理员',
      tenantId: null,
      actorScope: 'host',
      scope: 'host',
      isSuperAdministrator: true,
      passwordChangeRequired: false,
      permissions: ['notifications.inbox.read', 'notifications.announcements.received.read'],
      sessionId,
      preferredLocale: 'zh-CN',
      profileVersion: 1
    },
    navigation: [],
    availableTenants: [],
    switching: false,
    savingLocale: false,
    currentContextName: 'Full.NET Host'
  };
}

function anonymousSnapshot(): IdentitySessionSnapshot {
  return {
    state: 'anonymous',
    navigation: [],
    availableTenants: [],
    switching: false,
    savingLocale: false,
    currentContextName: 'Full.NET Host'
  };
}
