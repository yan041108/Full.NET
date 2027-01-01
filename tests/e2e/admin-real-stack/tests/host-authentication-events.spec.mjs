import { expect, test } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import {
  adminOrigin,
  clickMainNavLink,
  loginAccessTokenWithPassword,
  loginAsHostAdmin,
  loginAsHostUser,
  loginHostAdminAccessToken,
  provisionLimitedHostUserViaApi
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

test('Host 管理员可在真实页面查看认证事件和详情', async ({ page, request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const token = await loginHostAdminAccessToken(request, clientKind);
  const response = await request.get(
    `${apiBaseUrl}/api/v1/identity/authentication-events?pageSize=20&eventType=login`,
    { headers: { Authorization: `Bearer ${token}`, Origin: adminOrigin(clientKind) } }
  );
  expect(response.ok()).toBeTruthy();
  const events = await response.json();
  expect(events.items.some(item => item.eventType === 'login' && item.succeeded)).toBeTruthy();

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /认证事件日志/);
  const view = page.locator('.authentication-events-view');
  await expect(view.getByRole('heading', { name: '认证事件日志' })).toBeVisible();
  await expect(view.getByRole('alert')).toHaveCount(0);
  await expect(view.locator('.el-table__row').first()).toBeVisible();
  await view.getByRole('button', { name: '查看详情' }).first().click();
  await expect(page.getByRole('dialog')).toBeVisible();
});

test('新筛选结果不会被较慢的旧查询覆盖', async ({ page }) => {
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /认证事件日志/);
  const view = page.locator('.authentication-events-view');
  await expect(view.locator('.el-table__row').first()).toBeVisible();

  let signalOldRequest;
  let releaseOldResponse;
  const oldRequest = new Promise(resolve => { signalOldRequest = resolve; });
  const release = new Promise(resolve => { releaseOldResponse = resolve; });
  await page.route('**/api/v1/identity/authentication-events?*', async route => {
    const eventType = new URL(route.request().url()).searchParams.get('eventType');
    if (eventType !== 'login') {
      await route.continue();
      return;
    }
    const response = await route.fetch();
    signalOldRequest();
    await release;
    await route.fulfill({ response });
  });

  const eventTypeInput = view.getByPlaceholder('login / logout / refresh');
  await eventTypeInput.fill('login');
  await view.getByRole('button', { name: '查询' }).click();
  await oldRequest;
  await eventTypeInput.fill('event-that-does-not-exist');
  const latestResponse = page.waitForResponse(response =>
    new URL(response.url()).searchParams.get('eventType') === 'event-that-does-not-exist'
    && response.ok());
  await view.getByRole('button', { name: '查询' }).click();
  await latestResponse;
  await expect(view.locator('.el-table__row')).toHaveCount(0);

  const oldBrowserResponse = page.waitForResponse(response =>
    new URL(response.url()).searchParams.get('eventType') === 'login');
  releaseOldResponse();
  await oldBrowserResponse;
  await page.waitForTimeout(150);
  await expect(view.locator('.el-table__row')).toHaveCount(0);
  await expect(view.getByRole('alert')).toHaveCount(0);
});

test('认证事件读取角色不能导出，授权导出成功后写入认证事件', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  const { clientKind } = testInfo.project.metadata;
  const suffix = randomUUID().slice(0, 8);
  const reader = await provisionLimitedHostUserViaApi(request, clientKind, {
    roleCode: `e2e-auth-event-read-${suffix}`,
    username: `e2e-auth-event-read-${suffix}`,
    permissionCodes: ['identity.navigation.read', 'platform.dashboard.read', 'identity.authentication_events.read']
  });
  const path = '/api/v1/identity/authentication-events';
  const headersFor = token => ({ Authorization: `Bearer ${token}`, Origin: adminOrigin(clientKind) });
  const readerToken = await loginAccessTokenWithPassword(request, clientKind, reader.username, reader.password);
  const list = await request.get(`${apiBaseUrl}${path}?userId=${reader.userId}`, { headers: headersFor(readerToken) });
  expect(list.status()).toBe(200);
  expect((await list.json()).items).toContainEqual(expect.objectContaining({ eventType: 'login', userId: reader.userId }));

  const now = Date.now();
  const range = new URLSearchParams({
    fromUtc: new Date(now - 60_000).toISOString(),
    toUtc: new Date(now + 60_000).toISOString()
  });
  const denied = await request.get(`${apiBaseUrl}${path}/exports?${range}`, { headers: headersFor(readerToken) });
  expect(denied.status()).toBe(403);
  expect((await denied.json()).code).toBe('authorization.permission_denied');

  await loginAsHostUser(page, reader.username, reader.password);
  await clickMainNavLink(page, /认证事件日志/);
  const view = page.locator('.authentication-events-view');
  await expect(view.locator('.el-table__row').first()).toBeVisible();
  const exportButton = view.getByRole('button', { name: '导出 CSV', exact: true });
  await expect(exportButton).toHaveCount(0);

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /认证事件日志/);
  const startedAt = new Date().toISOString();
  const responsePromise = page.waitForResponse(response => new URL(response.url()).pathname === `${path}/exports`);
  const downloadPromise = page.waitForEvent('download');
  await exportButton.click();
  const response = await responsePromise;
  expect(response.status()).toBe(200);
  const csv = await response.text();
  expect(csv).toMatch(/^\uFEFF?Id,OccurredAtUtc,EventType,/u);
  expect(csv).toContain(reader.userId);
  expect((await downloadPromise).suggestedFilename()).toMatch(/^authentication-events-\d{4}-\d{2}-\d{2}\.csv$/u);

  const adminToken = await loginHostAdminAccessToken(request, clientKind);
  const query = new URLSearchParams({ eventType: 'authentication_events.export', fromUtc: startedAt });
  const audit = await request.get(`${apiBaseUrl}${path}?${query}`, { headers: headersFor(adminToken) });
  expect(audit.status()).toBe(200);
  expect((await audit.json()).items).toContainEqual(expect.objectContaining({
    eventType: 'authentication_events.export', resultCode: 'identity.authentication_events_exported', succeeded: true
  }));
});
