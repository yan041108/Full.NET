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

test('短期访问令牌在真实浏览器多标签 SignalR 连接中自动续签并守住注销与切租户边界', async ({
  page,
  context,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const refreshes = [];
  context.on('response', response => {
    const url = new URL(response.url());
    if (url.pathname === '/api/v1/auth/refresh' && response.request().method() === 'POST') {
      refreshes.push(response.status());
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
  expect(refreshes.every(status => status === 200)).toBe(true);

  await sendHostInboxMessageViaApi(request, clientKind, recipient.id, {
    title: `自动续期多标签-${Date.now().toString(36)}`,
    content: '真实浏览器在令牌续签后仍应保持通知连接。'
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
