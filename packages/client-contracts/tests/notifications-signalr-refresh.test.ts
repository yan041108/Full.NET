import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const sdk = vi.hoisted(() => ({
  urlOptions: undefined as undefined | { accessTokenFactory: () => Promise<string> },
  refreshOptions: undefined as unknown,
  refreshFailure: undefined as undefined | (() => void),
  stop: vi.fn().mockResolvedValue(undefined)
}));

vi.mock('@microsoft/signalr', () => ({
  HubConnectionBuilder: class {
    withUrl(_url: string, options: typeof sdk.urlOptions) { sdk.urlOptions = options; return this; }
    withAuthenticationRefresh(options: unknown) { sdk.refreshOptions = options; return this; }
    build() {
      return {
        start: vi.fn().mockResolvedValue(undefined), stop: sdk.stop,
        on: vi.fn(), off: vi.fn(), onreconnected: vi.fn(), onclose: vi.fn(),
        onAuthenticationRefreshFailed: (callback: () => void) => { sdk.refreshFailure = callback; }
      };
    }
  },
  DefaultHttpClient: class {}, HttpError: class extends Error {}, HttpResponse: class {},
  NullLogger: { instance: {} }
}));

import { createNotificationsSignalRConnection } from '../src/notifications-signalr';

describe('SignalR 11 同身份续期', () => {
  beforeEach(() => { vi.useFakeTimers(); vi.setSystemTime(new Date('2026-11-24T00:00:00Z')); sdk.stop.mockClear(); });
  afterEach(() => vi.useRealTimers());

  it('接入 SDK 自动续期，并合并同时发生的令牌续签', async () => {
    let token = jwt(30);
    let complete!: (value: boolean) => void;
    const refresh = vi.fn(() => new Promise<boolean>(resolve => { complete = resolve; }));
    createNotificationsSignalRConnection({ hubPath: '/hubs/notifications', reconnectDelays: [],
      accessTokenFactory: () => token, refreshAccessToken: refresh });
    expect(sdk.refreshOptions).toEqual({ refreshBeforeExpirationInMilliseconds: 60_000 });
    const first = sdk.urlOptions!.accessTokenFactory();
    const second = sdk.urlOptions!.accessTokenFactory();
    expect(refresh).toHaveBeenCalledOnce();
    token = jwt(1_800);
    complete(true);
    expect(await first).toBe(token);
    expect(await second).toBe(token);
  });

  it('普通连接读取有效令牌时不触发额外续签', async () => {
    const refresh = vi.fn();
    const token = jwt(1_800);
    createNotificationsSignalRConnection({ hubPath: '/hubs/notifications', reconnectDelays: [],
      accessTokenFactory: () => token, refreshAccessToken: refresh });
    expect(await sdk.urlOptions!.accessTokenFactory()).toBe(token);
    expect(refresh).not.toHaveBeenCalled();
  });

  it('BFF 使用同源 Cookie，在服务端轮换窗口内续期且不读取浏览器令牌', async () => {
    const refreshAccessToken = vi.fn();
    createNotificationsSignalRConnection({ hubPath: '/hubs/notifications', reconnectDelays: [],
      accessTokenFactory: () => undefined, refreshAccessToken, headers: { 'X-CSRF-Token': 'fixture-csrf' } });
    expect(sdk.refreshOptions).toEqual({ refreshBeforeExpirationInMilliseconds: 20_000 });
    expect(await sdk.urlOptions!.accessTokenFactory()).toBe('');
    expect(refreshAccessToken).not.toHaveBeenCalled();
  });

  it('续签失败不返回旧令牌，SDK 拒绝续期后停止连接', async () => {
    createNotificationsSignalRConnection({ hubPath: '/hubs/notifications', reconnectDelays: [],
      accessTokenFactory: () => jwt(30), refreshAccessToken: async () => false });
    await expect(sdk.urlOptions!.accessTokenFactory()).rejects.toMatchObject({ status: 401 });
    sdk.refreshFailure!();
    expect(sdk.stop).toHaveBeenCalledOnce();
  });
});

function jwt(lifetime: number): string {
  return `header.${btoa(JSON.stringify({ exp: Date.now() / 1_000 + lifetime }))}.signature`;
}
