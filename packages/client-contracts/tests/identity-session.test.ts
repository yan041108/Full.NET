import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createHttpClient } from '../src/http';
import { createAdminNavigationCatalog } from '../src/navigation-catalog';
import { createIdentitySession } from '../src/identity-session';
import { createSessionRefreshCoordinator } from '../src/session-refresh-coordinator';
import type { SessionRefreshCoordinator, SessionRefreshCoordinatorMessage } from '../src/session-refresh-coordinator';

const localeStorageKey = 'fullnet.admin.locale';
const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';

beforeEach(() => { vi.stubGlobal('document', { cookie: 'fullnet-csrf=test-session-csrf' }); });

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe('headless 身份会话', () => {
  it.each(['', 'fullnet-csrf=%'])('缺少可用 CSRF Cookie 时匿名恢复不发请求', async cookie => {
    vi.stubGlobal('document', { cookie });
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    const session = createTestSession();
    try {
      expect(await session.restore()).toBe(false);
      expect(session.snapshot().state).toBe('anonymous');
      expect(fetchMock).not.toHaveBeenCalled();
    } finally {
      session.dispose();
    }
  });

  it('租户令牌失效后 Cookie 刷新省略 Bearer，重试业务请求使用新令牌', async () => {
    vi.stubGlobal('document', { cookie: 'fullnet-csrf=session-csrf' });
    let businessCalls = 0;
    const fetchMock = vi.fn(async (path: string, init: RequestInit) => {
      const headers = new Headers(init.headers);
      if (path === '/api/v1/auth/refresh') {
        expect(headers.get('authorization')).toBeNull();
        expect(headers.get('X-CSRF-Token')).toBe('session-csrf');
        expect(init.credentials).toBe('include');
        return jsonResponse(tokenResponse('tenant-new'));
      }
      if (path === '/protected') {
        expect(headers.get('authorization')).toBe(`Bearer ${businessCalls++ === 0 ? 'tenant-old' : 'tenant-new'}`);
        return businessCalls === 1 ? new Response(null, { status: 401 }) : jsonResponse({ ok: true });
      }
      return jsonResponse(path === '/api/v1/me' ? { ...currentUser(tenantId), scope: 'tenant' }
        : path === '/api/v1/navigation' ? navigation() : tenants());
    });
    vi.stubGlobal('fetch', fetchMock);
    const http = createHttpClient();
    const session = createIdentitySession({ http, i18n: { getLocale: () => 'zh-CN', setLocale: () => {} }, isSupportedNavigationTree: () => true });
    try {
      await session.completeOidcAuthorization(tokenResponse('tenant-old'));
      expect(await http.request('/protected')).toEqual({ ok: true });
      expect(session.readAccessToken()).toBe('tenant-new');
      expect(businessCalls).toBe(2);
    } finally { session.dispose(); }
  });

  it('登录和登出显式选择 Cookie 会话协议，不依赖本地令牌恰好为空', async () => {
    const http = createHttpClient();
    const spy = vi.spyOn(http, 'request');
    vi.stubGlobal('fetch', vi.fn(async (path: string) => path === '/api/v1/auth/logout'
      ? new Response(null, { status: 204 })
      : jsonResponse(path === '/api/v1/auth/login' ? tokenResponse('access')
        : path === '/api/v1/me' ? currentUser() : path === '/api/v1/navigation' ? navigation() : tenants())));
    const session = createIdentitySession({ http, i18n: { getLocale: () => 'zh-CN', setLocale: () => {} }, isSupportedNavigationTree: () => true });
    try {
      await session.login('admin', 'Password!123'); await session.logout();
      for (const path of ['/api/v1/auth/login', '/api/v1/auth/logout']) {
        const call = spy.mock.calls.find(args => args[0] === path);
        expect(call?.[3]?.skipAuthentication).toBe(true);
      }
    } finally { session.dispose(); }
  });

  it('恢复通知的同步重入共用任务，失败后可重新恢复', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(jsonResponse(tokenResponse('retry-access'))).mockResolvedValueOnce(jsonResponse(currentUser()))
      .mockResolvedValueOnce(jsonResponse(navigation())).mockResolvedValueOnce(jsonResponse(tenants()));
    vi.stubGlobal('fetch', fetchMock); const session = createTestSession(); const reentries: Promise<boolean>[] = [];
    session.subscribe(snapshot => { if (snapshot.state === 'initializing') reentries.push(session.restore()); });
    expect(await session.restore()).toBe(false); expect(await Promise.all(reentries)).toEqual([false, false]);
    expect(await session.restore()).toBe(true); expect(session.readAccessToken()).toBe('retry-access');
    expect(fetchMock.mock.calls.filter(call => call[0] === '/api/v1/auth/refresh')).toHaveLength(2); session.dispose();
  });

  it('旧恢复仍在网络中时，新代次可以独立恢复且不被旧结果覆盖', async () => {
    let finishOld!: (value: Response) => void;
    const fetchMock = vi.fn().mockImplementationOnce(() => new Promise<Response>(resolve => { finishOld = resolve; }))
      .mockResolvedValueOnce(jsonResponse(tokenResponse('new-access'))).mockResolvedValueOnce(jsonResponse(currentUser()))
      .mockResolvedValueOnce(jsonResponse(navigation())).mockResolvedValueOnce(jsonResponse(tenants()));
    vi.stubGlobal('fetch', fetchMock); const session = createTestSession(); const old = session.restore();
    await vi.waitFor(() => expect(finishOld).toBeTypeOf('function')); session.invalidateLocalSession();
    expect(await session.restore()).toBe(true); finishOld(jsonResponse(tokenResponse('old-access')));
    expect(await old).toBe(false); expect(session.readAccessToken()).toBe('new-access'); expect(session.snapshot().state).toBe('authenticated'); session.dispose();
  });
  it('同一代次的并发恢复只刷新一次并共用完整快照', async () => {
    let finish!: (value: Response) => void;
    const fetchMock = vi.fn().mockImplementationOnce(() => new Promise<Response>(resolve => { finish = resolve; }))
      .mockResolvedValueOnce(jsonResponse(currentUser())).mockResolvedValueOnce(jsonResponse(navigation())).mockResolvedValueOnce(jsonResponse(tenants()));
    vi.stubGlobal('fetch', fetchMock); const session = createTestSession();
    const first = session.restore(); const second = session.restore();
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalled()); finish(jsonResponse(tokenResponse('restored-access')));
    expect(await Promise.all([first, second])).toEqual([true, true]);
    expect(fetchMock.mock.calls.filter(call => call[0] === '/api/v1/auth/refresh')).toHaveLength(1);
    expect(fetchMock.mock.calls.filter(call => call[0] === '/api/v1/me')).toHaveLength(1); session.dispose();
  });

  it('等待刷新锁的旧任务在注销后不再外发刷新', async () => {
    let release!: () => void;
    const coordinator: SessionRefreshCoordinator = {
      tabId: 'queued', runExclusive: async operation => { await new Promise<void>(resolve => { release = resolve; }); return operation(); },
      notifySessionCleared: () => {}, subscribe: () => () => {}, dispose: () => {}
    };
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse(tokenResponse('late-access'))); vi.stubGlobal('fetch', fetchMock);
    const session = createIdentitySession({ http: createHttpClient(), i18n: { getLocale: () => 'zh-CN', setLocale: () => {} }, isSupportedNavigationTree: () => true, sessionRefreshCoordinator: coordinator });
    const pending = session.restore(); await vi.waitFor(() => expect(release).toBeTypeOf('function'));
    session.invalidateLocalSession(); release(); expect(await pending).toBe(false); expect(fetchMock).not.toHaveBeenCalled();
    expect(session.snapshot().state).toBe('anonymous'); session.dispose();
  });

  it('同一 Cookie 代次的标签接收新凭据，且不会再次轮换', async () => {
    const pendingMessages: Array<() => void> = []; let broadcasts = 0;
    const channels = new Set<TestChannel>();
    class TestChannel {
      onmessage?: (event: { data: unknown }) => void;
      constructor() { channels.add(this); }
      postMessage(data: unknown) {
        broadcasts++;
        for (const peer of channels) if (peer !== this) pendingMessages.push(() => peer.onmessage?.({ data }));
      }
      close() { channels.delete(this); }
    }
    vi.stubGlobal('BroadcastChannel', TestChannel); vi.stubGlobal('navigator', { locks: { request: async (_name: string, callback: () => unknown) => callback() } });
    const fetchMock = vi.fn(async (path: string) => jsonResponse(path === '/api/v1/me' ? currentUser()
      : path === '/api/v1/navigation' ? navigation() : path === '/api/v1/tenancy/available' ? tenants() : tokenResponse('refreshed')));
    vi.stubGlobal('fetch', fetchMock);
    const leader = createSessionRefreshCoordinator({ tabId: 'leader' }); const follower = createSessionRefreshCoordinator({ tabId: 'follower' });
    const session = createIdentitySession({ http: createHttpClient(), i18n: { getLocale: () => 'zh-CN', setLocale: () => {} }, isSupportedNavigationTree: () => true, sessionRefreshCoordinator: follower });
    try {
      await session.login('admin', 'Password!123');
      document.cookie = 'fullnet-csrf=new-csrf';
      leader.notifyPasswordSessionRotated?.('other-csrf', 'new-csrf', tokenResponse('unrelated'));
      pendingMessages.shift()?.();
      expect(session.readAccessToken()).toBe('refreshed');
      leader.notifyPasswordSessionRotated?.('test-session-csrf', 'new-csrf', tokenResponse('replacement'));
      pendingMessages.shift()?.(); await vi.waitFor(() => expect(session.snapshot().state).toBe('authenticated'));
      expect(fetchMock.mock.calls.filter(call => call[0] === '/api/v1/auth/refresh')).toHaveLength(0);
      expect(session.readAccessToken()).toBe('replacement');
      expect(broadcasts).toBe(2); expect(pendingMessages).toHaveLength(0);
    } finally { session.dispose(); leader.dispose(); follower.dispose(); }
  });

  it('BFF 会话恢复保留其他标签的连接状态，跨标签注销仍清理会话', async () => {
    vi.stubGlobal('document', { cookie: '' });
    let receiveMessage!: (message: SessionRefreshCoordinatorMessage) => void;
    const completionOptions: Array<{ broadcastCompletion?: boolean } | undefined> = [];
    const coordinator: SessionRefreshCoordinator = {
      tabId: 'follower',
      runExclusive: (operation, options) => {
        completionOptions.push(options);
        return operation();
      },
      notifySessionCleared: () => {},
      subscribe: listener => { receiveMessage = listener; return () => {}; },
      dispose: () => {}
    };
    const restore = vi.fn(async () => true);
    vi.stubGlobal('fetch', vi.fn(async (path: string) => jsonResponse(path === '/api/v1/me' ? currentUser()
      : path === '/api/v1/navigation' ? navigation() : tenants())));
    const session = createIdentitySession({
      http: createHttpClient(),
      i18n: { getLocale: () => 'zh-CN', setLocale: () => {} },
      isSupportedNavigationTree: () => true,
      sessionRefreshCoordinator: coordinator,
      browserSession: {
        restore,
        getCsrfToken: () => 'browser-csrf',
        switchTenant: async () => {},
        changePassword: async () => {},
        logout: async () => {},
        clear: () => {}
      }
    });
    try {
      expect(await session.restore()).toBe(true);
      expect(completionOptions).toEqual([{ broadcastCompletion: false }]);
      receiveMessage({ type: 'refresh-complete', success: true, sourceId: 'leader' });
      expect(session.snapshot().state).toBe('authenticated');
      expect(restore).toHaveBeenCalledTimes(1);
      receiveMessage({ type: 'session-cleared', sourceId: 'leader' });
      expect(session.snapshot().state).toBe('anonymous');
    } finally {
      session.dispose();
    }
  });

  it('恢复尚未确认时精确权限门失败关闭', async () => {
    const fetchMock = createLoginFetch(); vi.stubGlobal('fetch', fetchMock); const session = createTestSession(); await session.login('admin', 'Password!123');
    let finish!: (value: Response) => void; fetchMock.mockImplementationOnce(() => new Promise<Response>(resolve => { finish = resolve; }));
    const pending = session.restore(); await vi.waitFor(() => expect(finish).toBeTypeOf('function'));
    expect(session.can('tenancy.tenants.read')).toBe(false);
    session.invalidateLocalSession(); finish(jsonResponse(tokenResponse('late-access'))); await pending; session.dispose();
  });
  it.each(['login', 'oidc'] as const)('取消 %s 后迟到快照不能建立会话', async flow => {
    let finish!: (value: Response) => void;
    const fetchMock = vi.fn().mockImplementation(() => new Promise<Response>(resolve => { finish = resolve; }));
    if (flow === 'login') fetchMock.mockResolvedValueOnce(jsonResponse(tokenResponse('pending-access')));
    vi.stubGlobal('fetch', fetchMock);
    const session = createTestSession(); const controller = new AbortController();
    const pending = flow === 'login'
      ? session.login('admin', 'Password!123', controller.signal)
      : session.completeOidcAuthorization(tokenResponse('pending-access'), controller.signal);
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(flow === 'login' ? 2 : 1));
    controller.abort(); finish(jsonResponse({ ...currentUser(), passwordChangeRequired: true })); await pending;
    expect(session.snapshot().state).toBe('anonymous'); expect(session.readAccessToken()).toBeUndefined(); session.dispose();
  });

  it('导航尚未通过守卫时不提前暴露用户权限或切换语言', async () => {
    let finish!: (value: Response) => void;
    const fetchMock = vi.fn().mockResolvedValueOnce(jsonResponse(tokenResponse('access-token')))
      .mockResolvedValueOnce(jsonResponse(currentUser(null, 'en-US')))
      .mockImplementationOnce(() => new Promise<Response>(resolve => { finish = resolve; }))
      .mockResolvedValueOnce(jsonResponse(tenants()));
    vi.stubGlobal('fetch', fetchMock); const storage = createMemoryStorage(); const session = createTestSession(storage);
    const pending = session.login('admin', 'Password!123');
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(3));
    expect(session.snapshot().currentUser).toBeUndefined(); expect(session.can('tenancy.tenants.read')).toBe(false);
    expect(storage.getItem(localeStorageKey)).not.toBe('en-US');
    finish(jsonResponse(navigation())); await pending; expect(session.snapshot().state).toBe('authenticated'); session.dispose();
  });

  it('成功通知触发页面取消不能撤销已确认会话', async () => {
    vi.stubGlobal('fetch', createLoginFetch()); const session = createTestSession(); const controller = new AbortController();
    session.subscribe(snapshot => { if (snapshot.state === 'authenticated') controller.abort(); });
    await session.login('admin', 'Password!123', controller.signal);
    expect(session.snapshot().state).toBe('authenticated'); expect(session.readAccessToken()).toBe('access-token'); session.dispose();
  });

  it('快照返回与认证提交之间取消仍保持匿名', async () => {
    const controller = new AbortController();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValueOnce(jsonResponse({ ...currentUser(), passwordChangeRequired: true })));
    const session = createIdentitySession({ http: createHttpClient(), i18n: { getLocale: () => 'zh-CN', setLocale: () => { queueMicrotask(() => controller.abort()); } }, isSupportedNavigationTree: () => true });
    await session.completeOidcAuthorization(tokenResponse('pending-access'), controller.signal);
    expect(session.snapshot().state).toBe('anonymous'); expect(session.readAccessToken()).toBeUndefined(); session.dispose();
  });

  it.each(['restore', 'switch'] as const)('%s 快照提交前注销不能重建假认证', async flow => {
    const fetchMock = createLoginFetch(); vi.stubGlobal('fetch', fetchMock); let invalidate = false;
    const session = createIdentitySession({ http: createHttpClient(), i18n: { getLocale: () => 'zh-CN', setLocale: () => { if (invalidate) queueMicrotask(() => session.invalidateLocalSession()); } }, isSupportedNavigationTree: () => true });
    await session.login('admin', 'Password!123'); invalidate = true;
    fetchMock.mockResolvedValueOnce(jsonResponse({ ...tokenResponse('refreshed-access'), context: { tenantId: null, identifier: 'host', scope: 'host', name: 'Full.NET Host' } }))
      .mockResolvedValueOnce(jsonResponse({ ...currentUser(), passwordChangeRequired: true }));
    if (flow === 'restore') expect(await session.restore()).toBe(false); else await session.switchTenant(null);
    expect(session.snapshot().state).toBe('anonymous'); expect(session.readAccessToken()).toBeUndefined(); session.dispose();
  });

  it('旧认证取消不能清理后来建立的会话', async () => {
    let finish!: (value: Response) => void;
    const fetchMock = vi.fn().mockImplementationOnce(() => new Promise<Response>(resolve => { finish = resolve; }));
    vi.stubGlobal('fetch', fetchMock); const session = createTestSession(); const controller = new AbortController();
    const old = session.login('old', 'Password!123', controller.signal);
    fetchMock.mockResolvedValueOnce(jsonResponse(tokenResponse('new-access'))).mockResolvedValueOnce(jsonResponse(currentUser()))
      .mockResolvedValueOnce(jsonResponse(navigation())).mockResolvedValueOnce(jsonResponse(tenants()));
    await session.login('new', 'Password!123'); controller.abort(); finish(jsonResponse(tokenResponse('old-access'))); await old;
    expect(session.snapshot().state).toBe('authenticated'); expect(session.readAccessToken()).toBe('new-access'); session.dispose();
  });

  it('登录后仅在内存保存令牌并按顺序加载授权快照', async () => {
    const fetchMock = createLoginFetch();
    vi.stubGlobal('fetch', fetchMock);
    const storage = createMemoryStorage();
    const session = createTestSession(storage);

    await session.login('admin', 'FullNet!2026Secure');

    expect(session.snapshot().state).toBe('authenticated');
    expect(session.readAccessToken()).toBe('access-token');
    expect(session.snapshot().navigation).toHaveLength(2);
    expect(session.snapshot().availableTenants).toHaveLength(1);
    expect(fetchMock.mock.calls.map(call => call[0])).toEqual([
      '/api/v1/auth/login',
      '/api/v1/me',
      '/api/v1/navigation',
      '/api/v1/tenancy/available'
    ]);
    expect(storage.getItem(localeStorageKey)).toBe('zh-CN');
    session.dispose();
    expect(session.readAccessToken()).toBeUndefined();
  });


  it('OIDC 授权码兑换令牌后可建立认证会话', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(jsonResponse(currentUser()))
      .mockResolvedValueOnce(jsonResponse(navigation()))
      .mockResolvedValueOnce(jsonResponse(tenants()));
    vi.stubGlobal('fetch', fetchMock);
    const session = createTestSession();

    await session.completeOidcAuthorization(tokenResponse('oidc-access-token'));

    expect(session.snapshot().state).toBe('authenticated');
    expect(session.readAccessToken()).toBe('oidc-access-token');
    expect(fetchMock.mock.calls.map(call => call[0])).toEqual([
      '/api/v1/me',
      '/api/v1/navigation',
      '/api/v1/tenancy/available'
    ]);
    session.dispose();
  });

  it('外部刷新路径可在 restore 时重建认证会话', async () => {
    vi.stubGlobal('document', { cookie: '' });
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(jsonResponse(currentUser()))
      .mockResolvedValueOnce(jsonResponse(navigation()))
      .mockResolvedValueOnce(jsonResponse(tenants()));
    vi.stubGlobal('fetch', fetchMock);
    const session = createIdentitySession({
      http: createHttpClient(),
      i18n: {
        getLocale: () => 'zh-CN',
        setLocale: () => undefined
      },
      isSupportedNavigationTree: createAdminNavigationCatalog().isSupportedNavigationTree,
      externalRefreshAccessToken: async () => tokenResponse('refreshed-oidc-token')
    });

    const restored = await session.restore();

    expect(restored).toBe(true);
    expect(session.snapshot().state).toBe('authenticated');
    expect(session.readAccessToken()).toBe('refreshed-oidc-token');
    expect(fetchMock.mock.calls.map(call => call[0])).toEqual([
      '/api/v1/me',
      '/api/v1/navigation',
      '/api/v1/tenancy/available'
    ]);
    session.dispose();
  });

  it('confirms an applied password change only after loading the rotated session', async () => {
    const fetchMock = createLoginFetch(); vi.stubGlobal('fetch', fetchMock); const session = createTestSession(); await session.login('admin', 'FullNet!2026Secure');
    fetchMock.mockResolvedValueOnce(jsonResponse(tokenResponse('rotated-token'))).mockResolvedValueOnce(jsonResponse({ ...currentUser(), sessionId: tenantId })).mockResolvedValueOnce(jsonResponse(navigation())).mockResolvedValueOnce(jsonResponse(tenants()));
    expect(await session.changePassword('Current!Password123', 'Changed!Password123')).toBe(true);
    expect(session.snapshot().currentUser?.sessionId).toBe(tenantId); session.dispose();
  });
  it('does not confirm a password result arriving after session disposal', async () => {
    const fetchMock = createLoginFetch(); vi.stubGlobal('fetch', fetchMock); const session = createTestSession(); await session.login('admin', 'FullNet!2026Secure');
    let resolve!: (value: Response) => void; const pending = new Promise<Response>(r => { resolve = r; }); fetchMock.mockReturnValueOnce(pending);
    const change = session.changePassword('Current!Password123', 'Changed!Password123'); session.dispose(); resolve(jsonResponse(tokenResponse('old-token')));
    expect(await change).toBe(false); expect(session.readAccessToken()).toBeUndefined();
  });
  it('does not confirm a password change when its authenticated context cannot reload', async () => {
    const fetchMock = createLoginFetch(); vi.stubGlobal('fetch', fetchMock); const session = createTestSession(); await session.login('admin', 'FullNet!2026Secure');
    fetchMock.mockResolvedValueOnce(jsonResponse(tokenResponse('rotated-token'))).mockResolvedValueOnce(jsonResponse({ invalid: true }));
    expect(await session.changePassword('Current!Password123', 'Changed!Password123')).toBe(false); expect(session.snapshot().state).toBe('anonymous'); session.dispose();
  });
  it('权限判断精确匹配完整编码', async () => {
    vi.stubGlobal('fetch', createLoginFetch());
    const session = createTestSession();
    await session.login('admin', 'FullNet!2026Secure');

    expect(session.can('tenancy.tenants.switch')).toBe(true);
    expect(session.can('Tenancy.Tenants.Switch')).toBe(false);
    session.dispose();
  });
});

function createTestSession(storage = createMemoryStorage()) {
  const http = createHttpClient();
  const catalog = createAdminNavigationCatalog();
  let locale: 'zh-CN' | 'en-US' = 'zh-CN';
  return createIdentitySession({
    http,
    i18n: {
      getLocale: () => locale,
      setLocale: (value) => {
        locale = value;
        storage.setItem(localeStorageKey, value);
      }
    },
    isSupportedNavigationTree: catalog.isSupportedNavigationTree
  });
}

function createLoginFetch() {
  return vi.fn()
    .mockResolvedValueOnce(jsonResponse(tokenResponse('access-token')))
    .mockResolvedValueOnce(jsonResponse(currentUser()))
    .mockResolvedValueOnce(jsonResponse(navigation()))
    .mockResolvedValueOnce(jsonResponse(tenants()));
}

function jsonResponse(body: unknown) {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' }
  });
}

function tokenResponse(accessToken: string) {
  return {
    accessToken,
    tokenType: 'Bearer' as const,
    expiresAtUtc: '2026-07-17T04:00:00Z'
  };
}

function currentUser(
  tenantIdValue: string | null = null,
  preferredLocale: 'zh-CN' | 'en-US' = 'zh-CN',
  profileVersion = 1
) {
  return {
    id: '01936c8a-7b3e-7c5d-9f2a-1b2c3d4e5f60',
    username: 'admin',
    displayName: '系统管理员',
    tenantId: tenantIdValue,
    actorScope: 'host',
    scope: 'host',
    isSuperAdministrator: true,
      passwordChangeRequired: false,
    permissions: ['tenancy.tenants.switch', 'tenancy.tenants.read'],
    sessionId: '01936c8a-7b3e-7c5d-9f2a-1b2c3d4e5f61',
    preferredLocale,
    profileVersion
  };
}

function navigation() {
  return [
    {
      id: 'overview',
      parentId: null,
      routeName: 'overview',
      path: '/',
      componentKey: 'overview',
      title: '工作台',
      caption: '平台运行概览',
      icon: 'dashboard',
      order: 10,
      requiredPermission: 'platform.dashboard.read',
      children: []
    },
    {
      id: 'tenant-context',
      parentId: null,
      routeName: 'tenant-context',
      path: '/tenant-context',
      componentKey: 'tenant-context',
      title: '租户上下文',
      caption: '进入租户或返回 Host',
      icon: 'building',
      order: 20,
      requiredPermission: 'tenancy.tenants.read',
      children: []
    }
  ];
}

function tenants() {
  return [{
    id: tenantId,
    identifier: 'acme',
    name: 'Acme Corporation',
    domain: 'acme.localhost'
  }];
}

function createMemoryStorage() {
  const values = new Map<string, string>();
  return {
    getItem(key: string) {
      return values.get(key) ?? null;
    },
    setItem(key: string, value: string) {
      values.set(key, value);
    }
  };
}
