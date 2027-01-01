import { expect, test } from '@playwright/test';

const userId = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf297';
const sessionId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
const programId = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
const token = { accessToken: 'host-test', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' };
const host = { id: userId, username: 'owner', displayName: '用户', tenantId: null, actorScope: 'host', scope: 'host',
  isSuperAdministrator: false, passwordChangeRequired: false, permissions: ['tenancy.tenants.read', 'tenancy.tenants.switch'],
  sessionId, preferredLocale: 'zh-CN', profileVersion: 1 };
const tenant = { id: tenantId, identifier: 'school', name: '星海学院', domain: 'school.example' };
const context = { tenantId, name: tenant.name, identifier: tenant.identifier, scope: 'tenant:' + tenantId.replaceAll('-', '') };

async function login(page, mode) {
  await page.setViewportSize({ width: 390, height: 844 });
  const calls = [];
  let lists = 0;
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const url = new URL(request.url());
    expect(url.host).toBe('127.0.0.1:5175');
    const path = url.pathname.slice('/api/v1'.length);
    const bearer = request.headers().authorization;
    const scoped = bearer === 'Bearer scoped-test';
    calls.push(path);
    if (path === '/auth/refresh') return route.fulfill({ status: 401, json: { status: 401 } });
    if (path === '/auth/logout') return route.fulfill({ status: 204 });
    if (path === '/auth/login') return route.fulfill({ json: token });
    if (path === '/me') return route.fulfill({ json: scoped ? {
      ...host, tenantId: mode === 'mismatch' ? userId : tenantId, scope: context.scope,
      permissions: ['points.wallets.read', 'growth.tasks.enter_product']
    } : host });
    if (path === '/tenancy/available') {
      expect(bearer).toBe('Bearer host-test');
      if (++lists === 1 && mode === 'retry') return route.fulfill({ status: 503, json: { status: 503 } });
      const otherTenants = mode === 'search' ? Array.from({ length: 6 }, (_, i) => ({
        id: tenantId.slice(0, -1) + i, identifier: 'branch-' + i, name: '分院' + i, domain: 'branch' + i + '.example'
      })) : [];
      return route.fulfill({ json: [...otherTenants, tenant] });
    }
    if (path === '/tenancy/context') {
      expect(bearer).toBe('Bearer host-test');
      expect(request.method()).toBe('PUT');
      expect(request.postDataJSON()).toEqual({ tenantId });
      return route.fulfill({ json: { ...token, accessToken: 'scoped-test', context } });
    }
    expect(scoped).toBe(true);
    if (path === '/points/me/accounts') return route.fulfill({ json: { programId, productCode: 'school',
      available: '789', frozen: '0', debt: '0', pending: '0', blocked: false, version: 1 } });
    if (path === '/points/me/entries' || path === '/points/me/batches') return route.fulfill({ json: [] });
    if (path === '/growth/me/tasks/login-entry') {
      expect(calls).toContain('/points/me/accounts');
      expect(calls).toContain('/points/me/batches');
      expect(calls).toContain('/points/me/entries');
      return route.fulfill({ json: { recorded: true } });
    }
    return route.fulfill({ status: 404, json: { status: 404 } });
  });
  await page.goto('/#/pages/identity/login');
  await page.getByRole('textbox').nth(0).fill('owner');
  await page.getByRole('textbox').nth(1).fill('test');
  await page.getByTestId('login-submit').click();
  if (mode === 'retry') {
    await expect(page.getByText('无法加载租户列表，请重试。')).toBeVisible();
    await page.getByText('重新加载', { exact: true }).click();
  }
  await expect(page.getByText('星海学院', { exact: true })).toBeVisible();
  expect(calls).not.toContain('/tenancy/context');
  expect(calls).not.toContain('/growth/me/tasks/login-entry');
  if (mode !== 'search') await page.getByTestId('enter-school').click();
  return calls;
}

test('目录失败重试，明确选择后重新加载本人并打开当前钱包，进入成功才登记', async ({ page }) => {
  const calls = await login(page, 'retry');
  await expect(page.getByText('789', { exact: true }).first()).toBeVisible();
  await expect.poll(() => calls.filter(x => x === '/growth/me/tasks/login-entry').length).toBe(1);
  expect(calls.filter(x => x === '/me')).toHaveLength(2);
  expect(calls.filter(x => x === '/tenancy/context')).toHaveLength(1);
});

test('切换后租户不匹配时终止导航，不读取钱包也不登记奖励', async ({ page }) => {
  const calls = await login(page, 'mismatch');
  await expect(page.getByText('未能确认租户身份，请重新登录。')).toBeVisible();
  expect(calls).not.toContain('/points/me/accounts');
  expect(calls).not.toContain('/growth/me/tasks/login-entry');
});

test('多租户按域名检索，退出时清空密码且不登记', async ({ page }) => {
  const calls = await login(page, 'search');
  const search = page.getByRole('textbox').first();
  await search.fill('missing');
  await expect(page.getByText('未找到匹配的租户。')).toBeVisible();
  await search.fill('SCHOOL.EXAMPLE');
  await expect(page.getByTestId('enter-school')).toBeVisible();
  await expect(page.getByTestId('enter-branch-0')).toHaveCount(0);
  await page.getByText('退出登录', { exact: true }).click();
  await expect(page.getByTestId('login-submit')).toHaveAttribute('disabled', 'true');
  await expect(page.getByRole('textbox').nth(1)).toHaveValue('');
  expect(calls).toContain('/auth/logout');
  expect(calls).not.toContain('/tenancy/context');
  expect(calls).not.toContain('/growth/me/tasks/login-entry');
});
