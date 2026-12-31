import { expect, test } from '@playwright/test';
import {
  findSeedAdminUserViaApi,
  loginAsHostAdmin,
  loginAsHostViewer,
  markAllInboxMessagesReadViaApi,
  sendHostInboxMessageViaApi,
  trackUiAccessToken
} from './support/real-stack-auth.mjs';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

test('离线期间遗漏的站内信在 SignalR 重连后补拉恢复', async ({
  page,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const recipient = await findSeedAdminUserViaApi(request, clientKind);
  await markAllInboxMessagesReadViaApi(request, clientKind);

  const getAccessToken = trackUiAccessToken(page);

  try {
    const recoverySocketControl = await loginAndWaitForNotificationsConnection(page);
    await expectUnreadCount(page, clientKind, 0);
    const accessToken = getAccessToken();

    await page.context().setOffline(true);
    await recoverySocketControl.disconnectFromServer();

    const suffix = clientKind === 'layui' ? 'l' : 'v';
    const title = `重连修复-${Date.now().toString(36)}-${suffix}`;
    await sendHostInboxMessageViaApi(
      request,
      clientKind,
      recipient.id,
      {
        title,
        content: '真实 Worker 必须在恢复端离线期间消费 Outbox。',
        accessToken
      }
    );

    await page.context().setOffline(false);
    // 不刷新页面也不发送第二条消息；重连回调必须补拉数据库当前未读数。
    await expectUnreadCount(page, clientKind, 1, 30_000);

    if (clientKind === 'vue' && process.env.FULLNET_E2E_SKIP_BOOTSTRAP !== '1') {
      const button = page.locator('.art-header__notice-btn');
      const panel = page.locator('.art-notification-panel');
      await button.click();
      await expect(panel.getByText(title, { exact: true })).toBeVisible();
      const marked = page.waitForResponse(response => response.request().method() === 'POST'
        && new URL(response.url()).pathname.endsWith('/notifications/my-inbox-messages/read-all'));
      await panel.getByRole('button', { name: '全部已读' }).click();
      expect((await marked).status()).toBe(200);
      await expectUnreadCount(page, clientKind, 0);
      await expect(panel.locator('.art-notification-panel__scroll')).toHaveAttribute('aria-busy', 'false');
      await expect(panel.getByText(title, { exact: true })).toHaveCount(0);
      await panel.getByRole('button', { name: '查看全部' }).click();
      await expect(panel).toHaveCount(0);
      const row = page.locator('.inbox-messages-view .el-table__row').filter({ hasText: title });
      await expect(row).toContainText('已读');
      await expect(row.getByTestId('inbox-messages-mark-read')).toHaveCount(0);
    }
  } finally {
    await page.context().setOffline(false);
  }
});

test('受限账号不会为顶部通知面板请求站内信未读数', async ({ page }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '只验证 Vue 后台');
  const queries = [];
  page.on('request', req => {
    if (new URL(req.url()).pathname.startsWith('/api/v1/notifications/my-inbox-messages')) queries.push(req.method());
  });
  await loginAsHostViewer(page);
  await expect(page.getByRole('navigation', { name: '主导航' }).getByRole('link', { name: /工作台/ })).toBeVisible();
  const button = page.locator('.art-header__notice-btn');
  if (await button.count()) {
    await button.click();
    await expect(page.locator('.art-notification-panel')).toBeVisible();
    await expect(page.locator('.art-notification-panel__tabs').getByText(/未读消息/)).toHaveCount(0);
  }
  expect(queries).toEqual([]);
});

async function loginAndWaitForNotificationsConnection(page) {
  let activeServerRoute;
  let resolveConnected;
  const connected = new Promise(resolve => {
    resolveConnected = resolve;
  });
  await page.routeWebSocket(
    url => url.pathname === '/hubs/notifications',
    pageRoute => {
      const serverRoute = pageRoute.connectToServer();
      activeServerRoute = serverRoute;
      serverRoute.onMessage(message => {
        pageRoute.send(message);
        resolveConnected?.();
        resolveConnected = undefined;
      });
    }
  );
  await loginAsHostAdmin(page);
  await connected;
  return {
    async disconnectFromServer() {
      if (!activeServerRoute) {
        throw new Error('Notifications SignalR server route 尚未建立');
      }

      await activeServerRoute.close({
        code: 1012,
        reason: 'e2e reconnect exercise'
      });
    }
  };
}

async function expectUnreadCount(page, clientKind, count, timeout = 15_000) {
  const button = clientKind === 'layui'
    ? page.locator('[data-shell-notifications-open]')
    : page.locator('.art-header__notice-btn');
  const expected = count === 0 ? '通知' : `通知 (${count})`;
  await expect(button).toHaveAttribute('aria-label', expected, { timeout });
}
