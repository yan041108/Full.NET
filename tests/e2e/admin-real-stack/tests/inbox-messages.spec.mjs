import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  loginAccessToken,
  loginHostAdminAccessToken,
  loginAsHostAdmin,
  loginAsHostViewer,
  statusPath
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

test('个人归档通过真实 API 移出收件箱并保留未读事实，工作台组合公告与消息入口', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  const clientKind = testInfo.project.metadata.clientKind;
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = { Authorization: `Bearer ${token}`, Origin: adminOrigin(clientKind) };
  const me = await request.get(`${apiBaseUrl}/api/v1/me`, { headers });
  expect(me.ok()).toBeTruthy();
  const title = `archive-${Date.now()}`;
  const sent = await request.post(`${apiBaseUrl}/api/v1/notifications/host-inbox-messages`, {
    headers, data: { recipientUserId: (await me.json()).id, title, content: '归档不意味着已读或业务撤回。' }
  });
  expect(sent.status()).toBe(201);
  const message = await sent.json();
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /消息中心/);
  await expect(page.getByRole('heading', { name: '统一工作台', exact: true })).toBeVisible();
  const row = page.locator('.inbox-messages-view .el-table__row').filter({ hasText: title });
  await expect(row).toBeVisible();
  const archived = page.waitForResponse(response => response.request().method() === 'POST'
    && new URL(response.url()).pathname.endsWith(`/${message.id}/archive`));
  await row.getByTestId('inbox-messages-archive').click();
  expect((await archived).status()).toBe(200);
  await expect(row).toHaveCount(0);
  await page.getByRole('button', { name: '已归档', exact: true }).click();
  await expect(row).toBeVisible();
  await expect(row).toContainText('未读');
  await expect(row.getByTestId('inbox-messages-mark-read')).toHaveCount(0);
  await expect(page.getByTestId('inbox-messages-mark-all-read')).toHaveCount(0);
  await expect(page.getByTestId('inbox-messages-archive-batch')).toHaveCount(0);
});

test.beforeEach(async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 1000 });
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

test('隔离栈内管理员向自己发信，并核对已发送和收件详情', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  const clientKind = testInfo.project.metadata.clientKind;
  test.skip(clientKind !== 'vue' || process.env.FULLNET_E2E_SKIP_BOOTSTRAP === '1', '仅运行于本地 Vue 隔离栈');
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = { Authorization: `Bearer ${token}`, Origin: adminOrigin(clientKind) };
  const response = await request.get(`${apiBaseUrl}/api/v1/me`, { headers });
  expect(response.status()).toBe(200);
  const me = await response.json();
  const title = `local-inbox-${Date.now()}`;
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /消息中心/);
  await page.getByTestId('inbox-messages-nav-compose').click();
  await page.locator('.inbox-compose .el-select').click();
  await page.getByRole('option').filter({ hasText: `(${me.username})` }).click();
  await page.keyboard.press('Escape');
  await page.locator('.inbox-compose input[maxlength="200"]').fill(title);
  await page.locator('.inbox-compose textarea').fill('核对本地发送回执');
  await page.getByTestId('inbox-messages-send').click();
  const posted = page.waitForResponse(res => res.request().method() === 'POST'
    && new URL(res.url()).pathname.endsWith('/notifications/host-inbox-messages'));
  await page.locator('.el-message-box').getByRole('button', { name: '发送', exact: true }).click();
  const sent = await posted;
  expect(sent.status()).toBe(201);
  expect(sent.request().postDataJSON().recipientUserId).toBe(me.id);
  const row = page.locator('.inbox-messages-view .el-table__row').filter({ hasText: title });
  await expect(row).toBeVisible();
  await page.getByTestId('inbox-messages-nav-sent').click();
  await expect(page.getByTestId('inbox-messages-sent-list-title')).toBeVisible();
  await expect(row).toContainText(me.username);
  await page.getByTestId('inbox-messages-nav-inbox').click();
  await row.getByText(title, { exact: true }).click();
  const drawer = page.getByTestId('inbox-messages-detail-drawer');
  await expect(drawer).toContainText('核对本地发送回执');
  await drawer.getByTestId('inbox-messages-detail-mark-read').click();
  await expect(drawer.getByTestId('inbox-messages-detail-mark-read')).toHaveCount(0);
  await expect(drawer).toContainText('已读');
});

test('Host 管理员可从真实 API 加载站内信列表', async ({ page }, testInfo) => {
  test.skip(
    testInfo.project.metadata.clientKind === 'layui',
    '站内信动作权限切片仅验证 Vue 管理端'
  );

  await loginAsHostAdmin(page);

  await clickMainNavLink(page, /消息中心/);

  const inboxView = page.locator('.inbox-messages-view');
  await expect(
    inboxView.getByRole('heading', { name: '消息中心', exact: true })
  ).toBeVisible();
  await expect(inboxView.getByTestId('inbox-messages-list-title')).toContainText('收件箱');
});

test('受限 Host 账号访问站内信 API 被拒绝且导航裁剪', async ({
  page,
  request
}, testInfo) => {
  test.skip(
    testInfo.project.metadata.clientKind === 'layui',
    '站内信动作权限切片仅验证 Vue 管理端'
  );

  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const accessToken = await loginAccessToken(request, clientKind);

  const response = await request.get(
    `${apiBaseUrl}/api/v1/notifications/my-inbox-messages?page=1&pageSize=20`,
    {
      headers: {
        Authorization: `Bearer ${accessToken}`,
        Origin: origin
      }
    }
  );
  expect(response.status()).toBe(403);
  const problem = await response.json();
  expect(problem.code).toBe('authorization.permission_denied');

  await loginAsHostViewer(page);
  const navigation = page.getByRole('navigation', { name: '主导航' });
  await expect(navigation.getByRole('link', { name: /工作台/ })).toBeVisible();
  await expect(navigation.getByRole('link', { name: /消息中心/ })).toHaveCount(0);

  await page.goto(statusPath(clientKind, 'notifications/inbox-messages'));
  await expect(page.getByText('403', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: '没有访问权限' })).toBeVisible();
});
