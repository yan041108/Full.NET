import { test, expect } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';
import { observePageExperience, recordPageExperience } from './support/page-observations.mjs';

for (const width of [1440, 390]) {
  test('登录启动资源中断后由用户恢复 ' + width, async ({ page }, testInfo) => {
    await page.setViewportSize({ width, height: 844 });
    await observePageExperience(page);
    await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
    await page.route('**/api/v1/**', route => route.fulfill({ status: 404 }));
    await page.route('**/api/v1/auth/refresh', route => route.fulfill({ status: 401, json: { status: 401, code: 'identity.refresh_missing' } }));
    await page.route('**/api/v1/identity/oauth/providers', route => route.fulfill({ json: [] }));
    // 只中断第一次登录视图加载，恢复时须重新请求，不能自行无限刷新。
    let loads = 0;
    await page.route(/\/LoginView\.vue(?:\?t=\d+)?$/, route => ++loads === 1 ? route.abort('failed') : route.continue());
    await page.goto('/#/login');
    const recovery = page.getByRole('dialog', { name: '页面加载失败' });
    await expect(recovery).toBeVisible();
    await expect(recovery).not.toContainText(/LoginView|localhost|127\.0\.0\.1|imported module/);
    expect(loads).toBe(1);
    await recovery.getByRole('button', { name: '刷新并打开' }).click();
    await expect(page.locator('input[name="password"]')).toBeVisible();
    await expect(recovery).toHaveCount(0);
    expect(loads).toBe(2);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await recordPageExperience(page, testInfo, width, 'login-reload');
  });
}

test('工作台组件中断后通过内联入口恢复', async ({ page }, testInfo) => {
  await page.setViewportSize({ width: 1440, height: 844 });
  await observePageExperience(page);
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  const id = '01936c8a-7b3e-7c5d-9f2a-1b2c3d4e5f60';
  await page.route('**/api/v1/**', route => route.fulfill({ status: 404 }));
  await mockAuthenticatedRefresh(page, route => route.fulfill({ json: {
    accessToken: 'fixture-access', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z'
  } }));
  await page.route('**/api/v1/me', route => route.fulfill({ json: {
    id, username: 'fixture', displayName: 'Fixture', tenantId: null, actorScope: 'host', scope: 'host',
    isSuperAdministrator: false, passwordChangeRequired: false, permissions: ['platform.dashboard.read'],
    sessionId: id, preferredLocale: 'zh-CN', profileVersion: 1
  } }));
  await page.route('**/api/v1/navigation', route => route.fulfill({ json: [{
    id: 'overview', parentId: null, routeName: 'overview', path: '/', componentKey: 'overview',
    title: 'Overview', caption: '', icon: 'dashboard', order: 10, requiredPermission: 'platform.dashboard.read', children: []
  }] }));
  await page.route('**/api/v1/platform/host-dashboard-summary', route => route.fulfill({ json: {
    activeTenantCount: 1, onlineSessionCount: 1, todayRequestCount: 1, todayErrorRate: 0,
    recentActivities: [], accessTrafficTrend: null, businessEntries: []
  } }));
  let loads = 0;
  await page.route(/\/ArtAdminShell\.vue(?:\?t=\d+)?$/, route => ++loads === 1 ? route.abort('failed') : route.continue());
  await page.goto('/#/');
  const recovery = page.locator('main.session-recovery');
  await expect(recovery.getByRole('alert')).toBeVisible();
  await expect(recovery).not.toContainText(/ArtAdminShell|localhost|127\.0\.0\.1|imported module/);
  expect(loads).toBe(1);
  await recovery.getByRole('button').click();
  await expect(page.locator('.art-admin-shell')).toBeVisible();
  await expect(recovery).toHaveCount(0);
  expect(loads).toBe(2);
  await recordPageExperience(page, testInfo, 1440, 'shell-reload');
});
