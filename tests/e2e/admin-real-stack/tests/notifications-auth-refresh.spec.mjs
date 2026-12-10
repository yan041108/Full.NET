import { expect, test } from '@playwright/test';
import {
  enterDevelopmentTenant,
  expectVisibleCurrentContext,
  findSeedAdminUserViaApi,
  loginAsHostAdmin,
  markAllInboxMessagesReadViaApi,
  sendHostInboxMessageViaApi
} from './support/real-stack-auth.mjs';

test.describe.configure({ timeout: 180_000 });

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

test('密码登录轮换凭据后以新 SignalR 连接继续接收通知', { tag: '@password-reconnect' }, async ({ page, request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const recipient = await findSeedAdminUserViaApi(request, clientKind);
  await markAllInboxMessagesReadViaApi(request, clientKind);

  const login = page.waitForResponse(response => response.request().method() === 'POST' && response.ok()
    && new URL(response.url()).pathname === '/api/v1/auth/login');
  const originalSocket = waitForNotificationsSocket(page);
  await loginAsHostAdmin(page);
  const { accessToken: originalToken } = await (await login).json();
  const original = await originalSocket;
  await expectUnreadCount(page, clientKind, 0);

  const refreshed = page.waitForResponse(response => response.request().method() === 'POST'
    && new URL(response.url()).pathname === '/api/v1/auth/refresh', { timeout: 95_000 });
  const replacement = waitForNotificationsSocket(page);
  const refreshResponse = await refreshed;
  expect(refreshResponse.status()).toBe(200);
  const { accessToken } = await refreshResponse.json();
  expect(typeof accessToken).toBe('string');
  const { sid: originalSid, exp: originalExpiry } = readTokenClaims(originalToken);
  const { sid: replacementSid } = readTokenClaims(accessToken);
  expect(Boolean(originalSid && replacementSid && originalSid !== replacementSid)).toBe(true);
  const next = await replacement;
  expect(next === original).toBe(false);
  await expect.poll(() => original.isClosed()).toBe(true);

  // 请求直接到权威 API，避免客户端的 401 自动刷新掩盖旧令牌的实际状态。
  expect(originalExpiry).toBeGreaterThan(Math.floor(Date.now() / 1_000));
  for (const [token, status] of [[originalToken, 401], [accessToken, 200]]) {
    const me = await request.get(new URL('/api/v1/me', page.url()).href, {
      headers: { Authorization: `Bearer ${token}` }
    });
    expect(me.status()).toBe(status);
  }

  await sendHostInboxMessageViaApi(request, clientKind, recipient.id, {
    title: `轮换后通知-${Date.now().toString(36)}`,
    content: '密码会话更换凭据后通过新连接接收通知。',
    // 同账号使用同一 ClientId 再次登录会撤销本用例刚刚轮换的会话。
    accessToken
  });
  await expectUnreadCount(page, clientKind, 1, 30_000);
  expect(next.isClosed()).toBe(false);

  await logoutFromShell(page);
  await expect(page.getByRole('heading', { name: '管理员登录' })).toBeVisible();
  await expect.poll(() => next.isClosed()).toBe(true);
});

test('短期访问令牌在真实浏览器多标签 SignalR 连接中自动续签并守住注销与切租户边界', { tag: '@legacy-multitab' }, async ({
  page,
  context,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const refreshes = [];
  context.on('response', response => {
    const url = new URL(response.url());
    if (url.pathname === '/api/v1/auth/refresh' && response.request().method() === 'POST') {
      refreshes.push(response);
    }
  });

  const recipient = await findSeedAdminUserViaApi(request, clientKind);
  await markAllInboxMessagesReadViaApi(request, clientKind);

  const firstSocket = waitForNotificationsSocket(page);
  await loginAsHostAdmin(page);
  await firstSocket;
  await expectVisibleCurrentContext(page, 'Full.NET Host');
  await expectUnreadCount(page, clientKind, 0);

  const second = await context.newPage();
  await second.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
  const secondSocket = waitForNotificationsSocket(second);
  await second.goto('/');
  await secondSocket;
  await expectVisibleCurrentContext(second, 'Full.NET Host');
  await expectUnreadCount(second, clientKind, 0);

  const refreshBaseline = refreshes.length;
  await expect.poll(() => refreshes.length, {
    timeout: 90_000,
    message: 'SignalR 应在访问令牌到期前触发共享会话刷新'
  }).toBeGreaterThan(refreshBaseline);
  const failedRefreshes = await Promise.all(refreshes.filter(response => response.status() !== 200).map(async response => {
    const problem = await response.json().catch(() => undefined);
    const code = typeof problem?.code === 'string' && /^[a-z_]+\.[a-z_]+$/.test(problem.code) ? problem.code : undefined;
    const headers = await response.request().allHeaders();
    const csrfCookies = (headers.cookie?.split(';') ?? [])
      .map(part => part.trim()).filter(part => part.startsWith('fullnet-csrf='));
    return {
      status: response.status(), code, initiator: response.frame().page() === page ? 'first' : 'second',
      hasCsrfHeader: Boolean(headers['x-csrf-token']), csrfCookieCount: csrfCookies.length,
      csrfMatches: csrfCookies.some(part => part.slice('fullnet-csrf='.length) === headers['x-csrf-token'])
    };
  }));
  expect(failedRefreshes).toEqual([]);

  const { accessToken } = await refreshes.at(-1).json();
  expect(typeof accessToken).toBe('string');
  await sendHostInboxMessageViaApi(request, clientKind, recipient.id, {
    title: `自动续期多标签-${Date.now().toString(36)}`,
    content: '真实浏览器在令牌续签后仍应保持通知连接。',
    accessToken
  });
  await expectUnreadCount(page, clientKind, 1, 30_000);
  await expectUnreadCount(second, clientKind, 1, 30_000);

  const tenantSocket = waitForNotificationsSocket(page);
  await enterDevelopmentTenant(page);
  await tenantSocket;
  await expectVisibleCurrentContext(page, 'Full.NET Local');
  await expectVisibleCurrentContext(second, 'Full.NET Host');

  await logoutFromShell(page);
  await expect(page.getByRole('heading', { name: '管理员登录' })).toBeVisible({ timeout: 15_000 });
  await expect(second.getByRole('heading', { name: '管理员登录' })).toBeVisible({ timeout: 15_000 });
});

function readTokenClaims(accessToken) {
  return JSON.parse(Buffer.from(accessToken.split('.')[1], 'base64url').toString('utf8'));
}

function waitForNotificationsSocket(page) {
  return new Promise(resolve => {
    page.on('websocket', socket => {
      const url = new URL(socket.url());
      if (url.pathname !== '/hubs/notifications') {
        return;
      }
      socket.on('framereceived', () => resolve(socket));
      socket.on('framesent', () => resolve(socket));
    });
  });
}

async function expectUnreadCount(page, clientKind, count, timeout = 15_000) {
  const button = clientKind === 'layui'
    ? page.locator('[data-shell-notifications-open]')
    : page.locator('.art-header__notice-btn');
  const expected = count === 0 ? '通知' : `通知 (${count})`;
  await expect(button).toHaveAttribute('aria-label', expected, { timeout });
}

async function logoutFromShell(page) {
  await page.locator('.art-user-menu__trigger').click();
  await page.locator('.art-user-menu__logout').click();
}
