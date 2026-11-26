import { afterEach, describe, expect, it, vi } from 'vitest';
import {
  NOTIFICATIONS_REALTIME_CODES,
  createNotificationsRealtimeController,
  isRealtimeMessage,
  type IdentitySessionSnapshot,
  type NotificationsHubConnection,
  type NotificationsHubConnectionOptions,
  type NotificationsRealtimeOptions
} from '../src/index';

describe('Notifications 实时客户端', () => {
  it.each(['logout', 'tenant', 'dispose'] as const)('续签期间发生 %s 时旧连接不能读取新身份', async action => {
    let complete!: (value: boolean) => void;
    const refresh = vi.fn(() => new Promise<boolean>(resolve => { complete = resolve; }));
    const session = { ...createSession(), refreshAccessToken: refresh };
    let captured!: NotificationsHubConnectionOptions;
    const controller = createNotificationsRealtimeController({
      session, onMessage: vi.fn(), connectionFactory: options => {
        captured = options;
        return createConnection();
      }
    });
    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    const oldOptions = captured;
    const pending = oldOptions.refreshAccessToken!();
    expect(refresh).toHaveBeenCalledOnce();
    if (action === 'dispose') await controller.dispose();
    else {
      session.publish(action === 'logout' ? anonymousSnapshot() : authenticatedSnapshot('tenant-id'));
      await controller.whenSettled();
    }
    complete(true);
    expect(await pending).toBe(false);
    expect(oldOptions.accessTokenFactory()).toBeUndefined();
    expect(await oldOptions.refreshAccessToken!()).toBe(false);
    expect(refresh).toHaveBeenCalledOnce();
    await controller.dispose();
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('只接受稳定机器码和结构化数据', () => {
    expect(isRealtimeMessage({
      code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged,
      data: { unreadCount: 2 }
    })).toBe(true);
    expect(isRealtimeMessage({ code: 'notifications.unknown' })).toBe(false);
    expect(isRealtimeMessage({ code: 42 })).toBe(false);
    expect(isRealtimeMessage({
      code: NOTIFICATIONS_REALTIME_CODES.inboxMessageReceived,
      data: []
    })).toBe(false);
  });

  it('强制改密时不建立 Notifications 连接', async () => {
    const session = createSession();
    const connection = createConnection();
    const controller = createNotificationsRealtimeController({
      session,
      onMessage: vi.fn(),
      connectionFactory: () => connection
    });

    const base = authenticatedSnapshot(null);
    session.publish({
      ...base,
      currentUser: {
        ...base.currentUser!,
        passwordChangeRequired: true,
        permissions: []
      }
    });
    await controller.whenSettled();
    expect(connection.start).not.toHaveBeenCalled();
    await controller.dispose();
  });

  it('认证后连接，切换上下文时重连，匿名后停止', async () => {
    const session = createSession();
    const first = createConnection();
    const second = createConnection();
    const connections = [first, second];
    const onMessage = vi.fn();
    const controller = createNotificationsRealtimeController({
      session,
      onMessage,
      connectionFactory: vi.fn(options => {
        const connection = connections.shift()!;
        connection.configure(options.accessTokenFactory);
        return connection;
      })
    });

    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    expect(first.start).toHaveBeenCalledOnce();
    expect(first.readAccessToken()).toBe('host-token');

    first.receive({
      code: NOTIFICATIONS_REALTIME_CODES.inboxUnreadCountChanged,
      data: { unreadCount: 3 }
    });
    first.receive({ code: 'notifications.unknown' });
    expect(onMessage).toHaveBeenCalledOnce();

    session.token = 'tenant-token';
    session.publish(authenticatedSnapshot('tenant-id'));
    await controller.whenSettled();
    expect(first.stop).toHaveBeenCalledOnce();
    expect(second.start).toHaveBeenCalledOnce();
    expect(second.readAccessToken()).toBe('tenant-token');

    session.publish(anonymousSnapshot());
    await controller.whenSettled();
    expect(second.stop).toHaveBeenCalledOnce();

    await controller.dispose();
    expect(session.unsubscribe).toHaveBeenCalledOnce();
  });

  it('连接失败不向身份会话传播未处理异常', async () => {
    const session = createSession();
    const connection = createConnection();
    connection.start.mockRejectedValueOnce(new Error('offline'));
    const controller = createNotificationsRealtimeController({
      session,
      onMessage: vi.fn(),
      connectionFactory: options => {
        connection.configure(options.accessTokenFactory);
        return connection;
      }
    });

    session.publish(authenticatedSnapshot(null));

    await expect(controller.whenSettled()).resolves.toBeUndefined();
    await controller.dispose();
  });

  it('传输加载期间退出认证不启动迟到连接', async () => {
    const session = createSession();
    const connection = createConnection();
    let finish!: (value: NotificationsHubConnection) => void;
    const loading = new Promise<NotificationsHubConnection>(resolve => { finish = resolve; });
    const factory = vi.fn(() => loading);
    const controller = createNotificationsRealtimeController({
      session, onMessage: vi.fn(), connectionFactory: factory
    });
    session.publish(authenticatedSnapshot(null));
    await Promise.resolve();
    await Promise.resolve();
    expect(factory).toHaveBeenCalledOnce();
    session.publish(anonymousSnapshot());
    finish(connection);
    await controller.whenSettled();
    expect(connection.start).not.toHaveBeenCalled();
    await controller.dispose();
  });

  it('传输加载期间切换租户只启动新上下文连接', async () => {
    const session = createSession();
    const oldConnection = createConnection();
    const nextConnection = createConnection();
    let finish!: (value: NotificationsHubConnection) => void;
    const factory = vi.fn().mockImplementationOnce(() =>
      new Promise<NotificationsHubConnection>(resolve => { finish = resolve; }))
      .mockResolvedValue(nextConnection);
    const controller = createNotificationsRealtimeController({
      session, onMessage: vi.fn(), connectionFactory: factory
    });
    session.publish(authenticatedSnapshot(null));
    await Promise.resolve();
    await Promise.resolve();
    expect(factory).toHaveBeenCalledOnce();
    session.publish(authenticatedSnapshot('tenant-id'));
    finish(oldConnection);
    await controller.whenSettled();
    expect(oldConnection.start).not.toHaveBeenCalled();
    expect(nextConnection.start).toHaveBeenCalledOnce();
    await controller.dispose();
  });

  it('传输加载失败后重新加载并恢复连接', async () => {
    vi.useFakeTimers();
    const session = createSession();
    const connection = createConnection();
    const factory = vi.fn().mockRejectedValueOnce(new Error('chunk unavailable'))
      .mockResolvedValue(connection);
    const controller = createNotificationsRealtimeController({
      session, onMessage: vi.fn(), connectionFactory: factory
    });
    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    expect(connection.start).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(0);
    await controller.whenSettled();
    expect(connection.start).toHaveBeenCalledOnce();
    await controller.dispose();
  });

  it('首次连接失败后按退避重新创建连接并恢复', async () => {
    vi.useFakeTimers();
    const session = createSession();
    const first = createConnection();
    const second = createConnection();
    first.start.mockRejectedValueOnce(new Error('offline'));
    const connections = [first, second];
    const connectionFactory = vi.fn(options => {
      const connection = connections.shift()!;
      connection.configure(options.accessTokenFactory);
      return connection;
    });
    const controller = createNotificationsRealtimeController({
      session,
      onMessage: vi.fn(),
      connectionFactory
    });

    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    expect(first.start).toHaveBeenCalledOnce();
    expect(connectionFactory).toHaveBeenCalledOnce();

    await vi.advanceTimersByTimeAsync(0);
    await controller.whenSettled();

    expect(second.start).toHaveBeenCalledOnce();
    expect(connectionFactory).toHaveBeenCalledTimes(2);
    await controller.dispose();
  });

  it('实际 SignalR 协商遵守 Retry-After，收到 401 后等待新的会话', async () => {
    vi.useFakeTimers();
    const session = createSession();
    const negotiate = vi.fn()
      .mockResolvedValueOnce(new Response(null, { status: 429, headers: { 'Retry-After': '12' } }))
      .mockResolvedValue(new Response(null, { status: 401 }));
    vi.stubGlobal('fetch', negotiate);
    const controller = createNotificationsRealtimeController({
      session,
      hubPath: 'https://notifications.example.test/hubs/notifications',
      onMessage: vi.fn()
    });
    const snapshot = authenticatedSnapshot(null);

    try {
      session.publish(snapshot);
      session.publish(snapshot);
      await controller.whenSettled();
      expect(negotiate).toHaveBeenCalledOnce();
      expect(negotiate).toHaveBeenCalledWith(
        'https://notifications.example.test/hubs/notifications/negotiate?negotiateVersion=1',
        expect.objectContaining({ method: 'POST', headers: expect.objectContaining({ Authorization: 'Bearer host-token' }) })
      );
      await vi.advanceTimersByTimeAsync(11_999);
      expect(negotiate).toHaveBeenCalledOnce();
      await vi.advanceTimersByTimeAsync(1);
      await controller.whenSettled();
      expect(negotiate).toHaveBeenCalledTimes(2);

      session.publish(snapshot);
      await vi.advanceTimersByTimeAsync(120_000);
      expect(negotiate).toHaveBeenCalledTimes(2);
      session.token = 'replacement-token';
      session.publish({ ...snapshot, currentUser: { ...snapshot.currentUser!, sessionId: 'replacement-session' } });
      await controller.whenSettled();
      expect(negotiate).toHaveBeenCalledTimes(3);
      expect(negotiate.mock.lastCall?.[1].headers.Authorization).toBe('Bearer replacement-token');
    } finally {
      await controller.dispose();
    }
  });

  it('自动重连成功后通知上层修复可能遗漏的业务状态', async () => {
    const session = createSession();
    const connection = createConnection();
    const onReconnected = vi.fn().mockResolvedValue(undefined);
    const options: NotificationsRealtimeOptions & {
      onReconnected: () => Promise<void>;
    } = {
      session,
      onMessage: vi.fn(),
      onReconnected,
      connectionFactory: factoryOptions => {
        connection.configure(factoryOptions.accessTokenFactory);
        return connection;
      }
    };
    const controller = createNotificationsRealtimeController(options);

    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    await connection.reconnect();

    expect(onReconnected).toHaveBeenCalledOnce();
    await controller.dispose();
  });

  it('自动重连耗尽并关闭后重新创建连接，显式销毁不再重试', async () => {
    vi.useFakeTimers();
    const session = createSession();
    const first = createConnection();
    const second = createConnection();
    const onReconnected = vi.fn();
    const connections = [first, second];
    const connectionFactory = vi.fn(options => {
      const connection = connections.shift()!;
      connection.configure(options.accessTokenFactory);
      return connection;
    });
    const controller = createNotificationsRealtimeController({
      session,
      onMessage: vi.fn(),
      onReconnected,
      connectionFactory
    });

    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    await first.close();
    await vi.advanceTimersByTimeAsync(0);
    await controller.whenSettled();

    expect(second.start).toHaveBeenCalledOnce();
    expect(connectionFactory).toHaveBeenCalledTimes(2);
    expect(onReconnected).toHaveBeenCalledOnce();

    await controller.dispose();
    await second.close();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(connectionFactory).toHaveBeenCalledTimes(2);
  });

  it('切换上下文会取消旧连接重试并立即连接新上下文', async () => {
    vi.useFakeTimers();
    const session = createSession();
    const failed = createConnection();
    const tenant = createConnection();
    failed.start.mockRejectedValueOnce(new Error('offline'));
    const connections = [failed, tenant];
    const connectionFactory = vi.fn(options => {
      const connection = connections.shift()!;
      connection.configure(options.accessTokenFactory);
      return connection;
    });
    const controller = createNotificationsRealtimeController({
      session,
      onMessage: vi.fn(),
      connectionFactory
    });

    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    expect(vi.getTimerCount()).toBe(1);
    session.token = 'tenant-token';
    session.publish(authenticatedSnapshot('tenant-id'));
    await controller.whenSettled();

    expect(tenant.start).toHaveBeenCalledOnce();
    expect(tenant.readAccessToken()).toBe('tenant-token');
    await vi.advanceTimersByTimeAsync(60_000);
    expect(connectionFactory).toHaveBeenCalledTimes(2);
    await controller.dispose();
  });

  it('匿名化或销毁后不再执行待处理的首次连接重试', async () => {
    vi.useFakeTimers();
    const session = createSession();
    const connection = createConnection();
    connection.start.mockRejectedValueOnce(new Error('offline'));
    const connectionFactory = vi.fn(() => connection);
    const controller = createNotificationsRealtimeController({
      session,
      onMessage: vi.fn(),
      connectionFactory
    });

    session.publish(authenticatedSnapshot(null));
    await controller.whenSettled();
    expect(vi.getTimerCount()).toBe(1);
    session.publish(anonymousSnapshot());
    await controller.whenSettled();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(connectionFactory).toHaveBeenCalledOnce();

    await controller.dispose();
    await vi.advanceTimersByTimeAsync(60_000);
    expect(connectionFactory).toHaveBeenCalledOnce();
  });
});

function createSession() {
  let listener: ((snapshot: IdentitySessionSnapshot) => void) | undefined;
  const session = {
    token: 'host-token',
    unsubscribe: vi.fn(),
    snapshot: () => anonymousSnapshot(),
    readAccessToken: () => session.token,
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

function createConnection() {
  let handler: ((message: unknown) => void) | undefined;
  let accessTokenFactory: (() => string | undefined) | undefined;
  let reconnectedHandler: (() => void | Promise<void>) | undefined;
  let closedHandler: (() => void | Promise<void>) | undefined;
  const connection: NotificationsHubConnection & {
    start: ReturnType<typeof vi.fn>;
    stop: ReturnType<typeof vi.fn>;
    receive(message: unknown): void;
    reconnect(): Promise<void>;
    close(): Promise<void>;
    readAccessToken(): string | undefined;
    configure(tokenFactory: () => string | undefined): void;
    onreconnected: ReturnType<typeof vi.fn>;
    onclose: ReturnType<typeof vi.fn>;
  } = {
    start: vi.fn().mockResolvedValue(undefined),
    stop: vi.fn().mockResolvedValue(undefined),
    on: vi.fn((_methodName, value) => {
      handler = value;
    }),
    off: vi.fn(() => {
      handler = undefined;
    }),
    onreconnected: vi.fn(value => {
      reconnectedHandler = value;
    }),
    onclose: vi.fn(value => {
      closedHandler = value;
    }),
    receive(message) {
      handler?.(message);
    },
    async reconnect() {
      await reconnectedHandler?.();
    },
    async close() {
      await closedHandler?.();
    },
    readAccessToken() {
      return accessTokenFactory?.();
    }
  };
  return Object.assign(connection, {
    configure(tokenFactory: () => string | undefined): void {
      accessTokenFactory = tokenFactory;
    }
  });
}

function authenticatedSnapshot(tenantId: string | null): IdentitySessionSnapshot {
  return {
    state: 'authenticated',
    currentUser: {
      id: 'user-id',
      username: 'admin',
      displayName: '系统管理员',
      tenantId,
      actorScope: 'host',
      scope: 'host',
      isSuperAdministrator: true,
      passwordChangeRequired: false,
      permissions: [],
      sessionId: 'session-id',
      preferredLocale: 'zh-CN',
      profileVersion: 1
    },
    navigation: [],
    availableTenants: [],
    switching: false,
    savingLocale: false,
    currentContextName: tenantId ?? 'Full.NET Host'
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
