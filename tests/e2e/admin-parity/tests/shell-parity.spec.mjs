import { expect, test } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';

const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf294';

for (const scenario of [
  { name: 'Host 订阅读取', tenant: null, read: true, destination: '/tenants' },
  { name: 'Host 缺少订阅读取', tenant: null, read: false, destination: '/403' },
  { name: '企业普通成员', tenant: tenantId, read: false, destination: '/403' }
]) {
  test(`旧订阅地址冷启动 ${scenario.name}`, async ({ page }, testInfo) => {
    test.skip(testInfo.project.metadata.clientKind !== 'vue');
    await mockAuthenticatedSession(page, { initialTenantId: scenario.tenant });
    await page.route('**/api/v1/me', route => {
      const user = currentUserResponse(scenario.tenant);
      return route.fulfill({ json: {
        ...user,
        isSuperAdministrator: false,
        actorScope: scenario.tenant ? 'tenant' : 'host',
        permissions: scenario.tenant
          ? ['identity.navigation.read']
          : ['identity.navigation.read', 'tenancy.tenants.read', 'tenancy.host_tenants.read',
            ...(scenario.read ? ['tenancy.tenant_subscriptions.read'] : [])]
      } });
    });
    await page.route('**/api/v1/tenancy/tenants?*', route =>
      route.fulfill({ json: { items: [], page: 1, pageSize: 20, total: 0 } }));
    await page.route('**/api/v1/tenancy/tenant-packages?*', route =>
      route.fulfill({ json: { items: [], page: 1, pageSize: 100, total: 0 } }));
    const subscriptionRequests = [];
    page.on('request', request => {
      if (/\/api\/v1\/tenancy\/tenants\/[^/]+\/subscriptions(?:\/|\?|$)/u.test(request.url())) {
        subscriptionRequests.push(request.method());
      }
    });

    await page.goto('/#/tenancy/tenant-subscriptions');
    await expect(page).toHaveURL(url => url.hash === `#${scenario.destination}`);
    if (scenario.read) await expect(page.getByRole('heading', { name: '租户管理', exact: true })).toBeVisible();
    expect(subscriptionRequests).toHaveLength(0);
  });
}

for (const width of [1440, 390]) {
  test(`工作台访问采集状态 ${width}`, async ({ page }, testInfo) => {
    await page.setViewportSize({ width, height: 844 });
    await mockAuthenticatedSession(page);
    let enabled = false;
    await page.route('**/api/v1/platform/host-dashboard-summary', route => route.fulfill({ json: {
      activeTenantCount: 3,
      onlineSessionCount: 1,
      todayRequestCount: enabled ? 0 : null,
      todayErrorRate: enabled ? 0 : null,
      recentActivities: [],
      accessTrafficTrend: enabled ? {
        fromUtc: '2026-11-09T00:00:00Z',
        toUtc: '2026-11-09T12:00:00Z',
        bucketSizeMinutes: 60,
        buckets: []
      } : null,
      businessEntries: []
    } }));

    await page.goto('/');
    const chart = page.getByTestId('traffic-chart');
    await expect(chart.getByRole('status')).toHaveText('访问流量统计暂不可用');
    await expect(page.getByText('今日请求', { exact: true })).toHaveCount(0);
    await expect(page.getByText('98.6', { exact: true })).toHaveCount(0);
    expect(await chart.evaluate(element => element.getBoundingClientRect().right)).toBeLessThanOrEqual(width);
    await page.screenshot({ path: testInfo.outputPath('overview-unavailable.png') });

    enabled = true;
    await page.reload();
    await expect(chart.getByRole('status')).toHaveText('暂无可视化数据');
    await expect(page.getByText('今日请求', { exact: true })).toBeVisible();
  });
}

// 浏览器只提交筛选与分页，跨模块关联和总数由服务端负责。
for (const entity of ['unit', 'position']) {
  for (const viewport of [{ width: 1440, height: 1000 }, { width: 390, height: 844 }]) {
    test(`隶属服务端分页搜索 ${entity} ${viewport.width}`, async ({ page }) => {
      await page.setViewportSize({ width: 1440, height: 1000 });
      await mockAuthenticatedSession(page, { initialTenantId: tenantId });
      const requests = [];
      const rows = Array.from({ length: 25 }, (_, index) => ({
        id: `019bc2b1-2a40-7cc3-8992-${String(index + 1).padStart(12, '0')}`,
        userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
        username: index === 24 ? 'late-user' : `page-user-${index + 1}`,
        displayName: index === 24 ? '后续页目标用户' : `分页用户${index + 1}`,
        [`${entity}Id`]: '019bc2b1-2a40-7cc3-8992-a80de51bfc03',
        [`${entity}Code`]: 'joined', [`${entity}Name`]: '分页目标',
        isPrimary: false, isActive: true, createdAtUtc: '2026-07-21T00:00:00Z', updatedAtUtc: null, version: 1
      }));
      await page.route('**/api/v1/organization/**', async route => {
        const url = new URL(route.request().url());
        if (url.pathname === `/api/v1/organization/user-${entity}s`) {
          const query = Object.fromEntries(url.searchParams);
          requests.push(query);
          const pageNumber = Number(query.page ?? 1);
          const size = Number(query.pageSize ?? 20);
          const filtered = query.userSearch ? rows.filter(row => row.username.includes(query.userSearch)) : rows;
          return route.fulfill({ json: { items: filtered.slice((pageNumber - 1) * size, pageNumber * size), page: pageNumber, pageSize: size, total: filtered.length } });
        }
        return route.fulfill({ json: { items: [], page: 1, pageSize: 100, total: 0 } });
      });
      await page.goto('/');
      await openNavigationLink(page, entity === 'unit' ? /用户机构隶属/ : /用户职位隶属/);
      await page.setViewportSize(viewport);
      const view = page.locator(entity === 'unit' ? '.org-user-units-view' : '.org-user-positions-view');
      await expect(view.getByText('page-user-1', { exact: true })).toBeVisible();
      await view.locator('.el-pagination .btn-next').click();
      await expect(view.getByText('late-user', { exact: true })).toBeVisible();
      expect(requests.at(-1).page).toBe('2');
      await view.locator('.art-search-bar input').first().fill('late-user');
      await view.getByRole('button', { name: '查询', exact: true }).click();
      await expect.poll(() => requests.at(-1).userSearch).toBe('late-user');
      expect(requests.at(-1).page).toBe('1');
      await expect(view.getByText('late-user', { exact: true })).toBeVisible();
      await expect(view.getByText('page-user-1', { exact: true })).toHaveCount(0);
      await view.getByRole('button', { name: '重置', exact: true }).click();
      await expect(view.getByText('page-user-1', { exact: true })).toBeVisible();
      expect(requests.at(-1).userSearch).toBeUndefined();
      await expect(view.locator('.art-table-pagination')).toBeVisible();
    });
  }
}

async function clickUserAction(page, row, clientKind, testId, buttonName) {
  if (clientKind !== 'vue') {
    await row.getByRole('button', { name: buttonName, exact: true }).click();
    return;
  }
  const inlineAction = row.getByTestId(testId);
  if (await inlineAction.count()) {
    await inlineAction.click();
    return;
  }
  const overflowAction = page.locator('[role="menu"]:visible').getByTestId(testId);
  if (!await overflowAction.isVisible()) {
    await row.getByTestId('art-table-action-more').click();
  }
  await overflowAction.click();
}

async function expectShellHostContextVisible(page, testInfo) {
  if (testInfo.project.name === 'vue-admin') {
    await page.getByRole('button', { name: '系统管理员' }).click();
    await expect(page.getByTestId('shell-tenant-select')).toBeVisible();
    await expect(page.getByTestId('shell-tenant-select')).toContainText('Full.NET Host');
    await page.keyboard.press('Escape');
    return;
  }

  await expect(page.getByText('Full.NET Host', { exact: true }).first()).toBeVisible();
}

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    if (window === window.top) localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

test('动态导航和可信租户范围在两套管理端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  await page.goto('/');

  await expect(page).toHaveTitle(/Full\.NET/);
  const navigation = page.getByRole('navigation', { name: '主导航' });
  await expect(navigation).toBeVisible();
  await expect(navigation.getByRole('link', { name: /工作台/ })).toBeVisible();
  await expect(navigation.getByRole('link', { name: /租户上下文/ })).toBeVisible();
  for (const name of [/用户管理/, /角色管理/, /菜单管理/, /超级管理员/]) {
    await revealNavigationLink(page, name);
    await expect(navigation.getByRole('link', { name })).toBeVisible();
  }
  await expect(page.getByRole('button', { name: '检查会话' })).toBeVisible();
  await expectShellHostContextVisible(page, testInfo);
  await expect(page.getByText('活跃租户', { exact: true })).toBeVisible();
  await expect(page.locator(`[data-client-kind="${clientKind}"]`)).toBeVisible();

  await navigation.getByRole('link', { name: /租户上下文/ }).click();
  await expect(page.getByRole('heading', { name: '租户上下文' })).toBeVisible();
  await expect(page.getByText('Acme Corporation', { exact: true }).first()).toBeVisible();
});

test('超级管理员列表、审计与密码重认证授予在两端保持一致', async ({ page }) => {
  await mockAuthenticatedSession(page);
  const grants = [];
  await page.route('**/api/v1/identity/me/mfa/totp**', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ isEnrolled: false, isEnabled: false })
  }));
  await page.route('**/api/v1/identity/super-administrators/audits?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify([{
      id: '019bc2b1-2a40-7cc3-8992-a80de51bfb01',
      targetUserId: '019bc2b1-2a40-7cc3-8992-a80de51bfb02',
      actorUserId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
      eventType: 'identity.super_administrator.granted',
      resultCode: 'identity.super_administrator.granted', succeeded: true,
      occurredAtUtc: '2026-07-18T00:00:00Z'
    }])
  }));
  await page.route('**/api/v1/identity/super-administrators', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify([{
      userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295', username: 'admin',
      displayName: '系统管理员', isActive: true
    }])
  }));
  await page.route('**/api/v1/identity/super-administrators/grant', async route => {
    grants.push(route.request().postDataJSON());
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ targetUserId: '019bc2b1-2a40-7cc3-8992-a80de51bfb02', changed: true })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /超级管理员/);
  await expect(page.getByRole('heading', { name: '超级管理员', exact: true })).toBeVisible();
  await expect(page.getByText('系统管理员', { exact: true }).first()).toBeVisible();
  await expect(page.getByText('identity.super_administrator.granted', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: '本账号 TOTP', exact: true })).toBeVisible();
  await page.getByTestId('super-admin-action-grant').click();
  const grantEditor = page.getByRole('dialog');
  await grantEditor.getByLabel('Host 账号', { exact: true }).fill('target-admin');
  await grantEditor.getByLabel('当前密码', { exact: true }).fill('FullNet!2026Secure');
  await grantEditor.locator('input[name="totpCode"]').fill('123456');
  await grantEditor.getByTestId('super-admin-grant-submit').click();
  await expect.poll(() => grants).toEqual([{
    username: 'target-admin',
    currentPassword: 'FullNet!2026Secure',
    totpCode: '123456'
  }]);
  await expect(grantEditor).not.toBeVisible();
  await page.getByTestId('super-admin-action-grant').click();
  await expect(page.getByRole('dialog').getByLabel('当前密码', { exact: true })).toHaveValue('');
});

test('用户列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const userId = '019bc2b1-2a40-7cc3-8992-a80de51bfa01';
  const roleId = '019bc2b1-2a40-7cc3-8992-a80de51bfa02';
  const state = { hasUser: false, disabled: false, roleIds: [] };
  const listBody = () => {
    if (!state.hasUser) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: userId,
        username: 'parity-user',
        displayName: '对等用户',
        accountType: 'normal_user',
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/identity/users?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/identity/users', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasUser = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: userId,
        username: 'parity-user',
        displayName: '对等用户',
        accountType: 'normal_user',
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/identity/users/${userId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: userId,
        username: 'parity-user',
        displayName: '对等用户',
        accountType: 'normal_user',
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });
  await page.route(`**/api/v1/identity/users/${userId}/enable`, async route => {
    operations.push({ type: 'enable' });
    state.disabled = false;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: userId,
        username: 'parity-user',
        displayName: '对等用户',
        accountType: 'normal_user',
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T02:00:00Z',
        version: 4
      })
    });
  });
  await page.route(`**/api/v1/identity/users/${userId}/reset-password`, async route => {
    operations.push({ type: 'reset-password', body: route.request().postDataJSON() });
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: userId,
        username: 'parity-user',
        displayName: '对等用户',
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 3
      })
    });
  });
  await page.route('**/api/v1/identity/roles?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: roleId,
        code: 'parity-role',
        name: '对等角色',
        isSystem: false,
        isActive: true,
        isSuperAdministrator: false,
        permissionCodes: [],
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    })
  }));
  await page.route(`**/api/v1/identity/users/${userId}/roles`, async route => {
    if (route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          userId,
          roleIds: state.roleIds,
          version: state.disabled ? 2 : 1
        })
      });
      return;
    }

    if (route.request().method() === 'PUT') {
      operations.push({ type: 'roles', body: route.request().postDataJSON() });
      state.roleIds = route.request().postDataJSON().roleIds ?? [];
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          userId,
          roleIds: state.roleIds,
          version: 2
        })
      });
      return;
    }

    await route.fallback();
  });
  await page.route('**/api/v1/settings/dict-types?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ items: [], page: 1, pageSize: 100, total: 0 })
  }));
  await page.route('**/api/v1/organization/host-user-management/reference?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ units: [], positions: [], userUnits: [], userPositions: [], unitsTotal: 0, positionsTotal: 0 })
  }));

  await page.goto('/');
  await openNavigationLink(page, /用户管理/);
  await expect(page.getByRole('heading', { name: '用户管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无 Host 用户', { exact: true })).toBeVisible();

  const usersView = routeView(page, clientKind, 'users', '.users-view');
  await usersView.getByTestId('users-action-create').click();
  const editor = page.getByRole('dialog');
  await editor.getByLabel('用户名', { exact: true }).fill('parity-user');
  await editor.getByLabel('姓名', { exact: true }).fill('对等用户');
  await editor.getByLabel('初始密码', { exact: true }).fill('FullNet!2026Secure');
  await editor.getByTestId('users-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([
    expect.objectContaining({
      type: 'create',
      body: expect.objectContaining({
        username: 'parity-user',
        displayName: '对等用户',
        password: 'FullNet!2026Secure'
      })
    })
  ]);
  await expect(page.getByText('对等用户', { exact: true }).first()).toBeVisible();

  const userRow = page.getByRole('row', { name: /parity-user/ });
  await userRow.getByRole('button', { name: '角色' }).click();
  if (clientKind === 'vue') {
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    await dialog.getByText('对等角色', { exact: true }).click();
    await dialog.locator('.el-transfer__buttons button').last().click();
    await dialog.getByTestId('users-editor-submit').click();
  } else {
    await page.locator('.layui-layer-content input[type="checkbox"]').first().check();
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'roles')).toBe(true);

  await clickUserAction(page, userRow, clientKind, 'users-action-reset-password', '重置密码');
  if (clientKind === 'vue') {
    const passwordBox = page.locator('.el-message-box').last();
    await expect(passwordBox.locator('input')).toBeVisible();
    await passwordBox.locator('input').fill('FullNet!2026Rotate');
    await passwordBox.locator('input').press('Enter');
    await expect(passwordBox).toBeHidden();
  } else {
    const passwordLayer = page.locator('.layui-layer').last();
    await expect(passwordLayer.locator('.layui-layer-input')).toBeVisible();
    await passwordLayer.locator('.layui-layer-input').fill('FullNet!2026Rotate');
    await passwordLayer.locator('.layui-layer-btn0').click({ force: true });
  }
  await expect.poll(() => operations.filter(operation => operation.type === 'reset-password')).toEqual([{
    type: 'reset-password',
    body: { password: 'FullNet!2026Rotate' }
  }]);

  await clickUserAction(page, userRow, clientKind, 'users-action-disable', '禁用');
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();

  await clickUserAction(page, userRow, clientKind, 'users-action-enable', '启用');
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '启用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'enable')).toBe(true);
  await expect(page.getByText('有效', { exact: true })).toBeVisible();
});

test('租户列表、开通与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf295';
  const state = { hasTenant: false, disabled: false };
  const listBody = () => {
    if (!state.hasTenant) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: tenantId,
        identifier: 'parity',
        name: '对等租户',
        domain: 'parity.localhost',
        isActive: !state.disabled,
        version: state.disabled ? 2 : 1,
        defaultLocale: 'zh-CN'
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/tenancy/tenants?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/tenancy/tenant-packages?page=1&pageSize=100', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ items: [], page: 1, pageSize: 100, total: 0 })
  }));
  await page.route('**/api/v1/tenancy/tenants', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasTenant = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: tenantId,
        identifier: 'parity',
        name: '对等租户',
        domain: 'parity.localhost',
        isActive: true,
        version: 1,
        defaultLocale: 'zh-CN'
      })
    });
  });
  await page.route(`**/api/v1/tenancy/tenants/${tenantId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: tenantId,
        identifier: 'parity',
        name: '对等租户',
        domain: 'parity.localhost',
        isActive: false,
        version: 2,
        defaultLocale: 'zh-CN'
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /租户管理/);
  await expect(page.getByRole('heading', { name: '租户管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无租户', { exact: true })).toBeVisible();

  const tenantsView = routeView(page, clientKind, 'tenants', '.tenants-view');
  await tenantsView.getByTestId('tenants-action-create').click();
  const tenantEditor = page.getByRole('dialog');
  await tenantEditor.getByLabel('租户标识', { exact: true }).fill('parity');
  await tenantEditor.getByLabel('显示名称', { exact: true }).fill('对等租户');
  await tenantEditor.getByLabel('访问域名', { exact: true }).fill('parity.localhost');
  await tenantEditor.getByTestId('tenants-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      identifier: 'parity',
      name: '对等租户',
      domain: 'parity.localhost'
    }
  }]);
  await expect(page.getByText('对等租户', { exact: true }).first()).toBeVisible();

  if (clientKind === 'vue') {
    await tenantsView.getByTestId('art-table-action-more').click();
    await page.getByTestId('tenants-action-disable').evaluate(button => button.click());
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.getByRole('button', { name: '禁用' }).first().click();
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('租户开通可选套餐在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
  const packageId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';

  await page.route('**/api/v1/tenancy/tenant-packages?page=1&pageSize=100', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: packageId,
        code: 'standard',
        name: '标准套餐',
        description: null,
        isActive: true,
        version: 1,
        assignedTenantCount: 0
      }],
      page: 1,
      pageSize: 100,
      total: 1
    })
  }));
  await page.route('**/api/v1/tenancy/tenants?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 })
  }));
  await page.route('**/api/v1/tenancy/tenants', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: tenantId,
        identifier: 'pkg-tenant',
        name: '套餐租户',
        domain: 'pkg-tenant.localhost',
        isActive: true,
        version: 1,
        defaultLocale: 'zh-CN',
        tenantPackageId: packageId,
        tenantPackageCode: 'standard',
        tenantPackageName: '标准套餐'
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /租户管理/);
  const tenantsView = routeView(page, clientKind, 'tenants', '.tenants-view');
  await tenantsView.getByTestId('tenants-action-create').click();
  const tenantEditor = page.getByRole('dialog');
  await tenantEditor.getByLabel('租户标识', { exact: true }).fill('pkg-tenant');
  await tenantEditor.getByLabel('显示名称', { exact: true }).fill('套餐租户');
  await tenantEditor.getByLabel('访问域名', { exact: true }).fill('pkg-tenant.localhost');
  await tenantEditor.locator('.el-select').click();
  await page.getByRole('option', { name: '标准套餐' }).click();
  await tenantEditor.getByTestId('tenants-editor-submit').click();
  await expect.poll(() => operations).toEqual([{
    type: 'create',
    body: {
      identifier: 'pkg-tenant',
      name: '套餐租户',
      domain: 'pkg-tenant.localhost',
      tenantPackageId: packageId
    }
  }]);
});

test('租户列表内分配套餐在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
  const packageId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
  const state = { assignedPackageId: null };
  const listBody = () => JSON.stringify({
    items: [{
      id: tenantId,
      identifier: 'assign-pkg',
      name: '分配套餐租户',
      domain: 'assign-pkg.localhost',
      isActive: true,
      version: state.assignedPackageId ? 2 : 1,
      defaultLocale: 'zh-CN',
      tenantPackageId: state.assignedPackageId,
      tenantPackageCode: state.assignedPackageId ? 'standard' : null,
      tenantPackageName: state.assignedPackageId ? '标准套餐' : null
    }],
    page: 1,
    pageSize: 20,
    total: 1
  });

  await page.route('**/api/v1/tenancy/tenants?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/tenancy/tenant-packages?page=1&pageSize=100', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: packageId,
        code: 'standard',
        name: '标准套餐',
        description: null,
        isActive: true,
        version: 1,
        assignedTenantCount: 0
      }],
      page: 1,
      pageSize: 100,
      total: 1
    })
  }));
  await page.route(`**/api/v1/tenancy/tenants/${tenantId}/package`, async route => {
    const body = route.request().postDataJSON();
    operations.push({ type: 'assign', body });
    state.assignedPackageId = body.tenantPackageId;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: tenantId,
        identifier: 'assign-pkg',
        name: '分配套餐租户',
        domain: 'assign-pkg.localhost',
        isActive: true,
        version: 2,
        defaultLocale: 'zh-CN',
        tenantPackageId: packageId,
        tenantPackageCode: 'standard',
        tenantPackageName: '标准套餐'
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /租户管理/);
  const tenantsView = routeView(page, clientKind, 'tenants', '.tenants-view');
  await expect(tenantsView.getByText('分配套餐租户', { exact: true })).toBeVisible();

  if (clientKind === 'vue') {
    await tenantsView.getByRole('row').filter({ hasText: '分配套餐租户' })
      .locator('.el-select').click();
    await page.getByRole('option', { name: '标准套餐' }).click();
  } else {
    await tenantsView.locator(`select[data-tenants-package="${tenantId}"]`).selectOption(packageId);
  }
  await expect.poll(() => operations).toEqual([{
    type: 'assign',
    body: { tenantPackageId: packageId, version: 1 }
  }]);
  await expect(tenantsView.getByRole('row').filter({ hasText: '标准套餐' })).toBeVisible();
});

test('套餐列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const packageId = '019bc2b1-2a40-7cc3-8992-a80de51bf297';
  const state = { hasPackage: false, disabled: false };
  const listBody = () => {
    if (!state.hasPackage) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: packageId,
        code: 'parity',
        name: '对等套餐',
        description: '说明',
        isActive: !state.disabled,
        version: state.disabled ? 2 : 1,
        assignedTenantCount: 0
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/tenancy/tenant-packages?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/tenancy/tenant-packages', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasPackage = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: packageId,
        code: 'parity',
        name: '对等套餐',
        description: '说明',
        isActive: true,
        version: 1,
        assignedTenantCount: 0
      })
    });
  });
  await page.route(`**/api/v1/tenancy/tenant-packages/${packageId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: packageId,
        code: 'parity',
        name: '对等套餐',
        description: '说明',
        isActive: false,
        version: 2,
        assignedTenantCount: 0
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /租户套餐/);
  await expect(page.getByRole('heading', { name: '租户套餐', exact: true })).toBeVisible();
  await expect(page.getByText('尚无套餐', { exact: true })).toBeVisible();

  const packagesView = routeView(page, clientKind, 'tenant-packages', '.tenant-packages-view');
  await packagesView.getByTestId('tenant-packages-action-create').click();
  const packageEditor = page.getByRole('dialog');
  await packageEditor.getByLabel('套餐编码', { exact: true }).fill('parity');
  await packageEditor.getByLabel('显示名称', { exact: true }).fill('对等套餐');
  await packageEditor.getByLabel('说明', { exact: true }).fill('说明');
  await packageEditor.getByTestId('tenant-packages-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      code: 'parity',
      name: '对等套餐',
      description: '说明'
    }
  }]);
  await expect(page.getByText('对等套餐', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('套餐仍被引用时禁用失败在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const packageId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';

  await page.route('**/api/v1/tenancy/tenant-packages?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: packageId,
        code: 'bound',
        name: '绑定套餐',
        description: null,
        isActive: true,
        version: 1,
        assignedTenantCount: 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    })
  }));
  await page.route(`**/api/v1/tenancy/tenant-packages/${packageId}/disable`, async route => {
    await route.fulfill({
      status: 422,
      contentType: 'application/problem+json',
      body: JSON.stringify({
        status: 422,
        code: 'tenancy.tenant_package.in_use',
        title: '仍有租户绑定该套餐，请先解除绑定后再禁用。'
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /租户套餐/);
  const packagesView = routeView(page, clientKind, 'tenant-packages', '.tenant-packages-view');
  const packageRow = packagesView.getByRole('row').filter({ hasText: '绑定套餐' });
  await expect(packageRow.getByRole('cell', { name: '1', exact: true }).last()).toBeVisible();

  await packagesView.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect(packagesView.getByText('tenancy.tenant_package.in_use', { exact: true }))
    .toBeVisible();
});

test('字典类型列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const dictTypeId = '019bc2b1-2a40-7cc3-8992-a80de51bf29a';
  const state = { hasDictType: false, disabled: false };
  const listBody = () => {
    if (!state.hasDictType) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: dictTypeId,
        code: 'parity_status',
        name: '对等状态',
        description: '说明',
        displayOrder: 10,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/settings/dict-types?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/settings/dict-types', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasDictType = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictTypeId,
        code: 'parity_status',
        name: '对等状态',
        description: '说明',
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/settings/dict-types/${dictTypeId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictTypeId,
        code: 'parity_status',
        name: '对等状态',
        description: '说明',
        displayOrder: 10,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /数据字典/);
  await expect(page.getByRole('heading', { name: '数据字典', exact: true })).toBeVisible();
  await expect(page.getByText('尚无字典类型', { exact: true })).toBeVisible();

  const dictTypesView = routeView(page, clientKind, 'dict-types', '.dict-types-view');
  await dictTypesView.getByTestId('dict-types-action-create').click();
  const dictTypeEditor = page.getByRole('dialog');
  await dictTypeEditor.getByLabel('字典编码', { exact: true }).fill('parity_status');
  await dictTypeEditor.getByLabel('显示名称', { exact: true }).fill('对等状态');
  await dictTypeEditor.getByLabel('说明', { exact: true }).fill('说明');
  await dictTypeEditor.getByLabel('显示顺序', { exact: true }).first().fill('10');
  await dictTypeEditor.getByTestId('dict-types-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      code: 'parity_status',
      name: '对等状态',
      description: '说明',
      displayOrder: 10
    }
  }]);
  await expect(page.getByText('对等状态', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('字典项列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const dictTypeId = '019bc2b1-2a40-7cc3-8992-a80de51bf29b';
  const dictItemId = '019bc2b1-2a40-7cc3-8992-a80de51bf29c';
  const state = { hasItem: false, disabled: false };
  const itemsBody = () => {
    if (!state.hasItem) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: dictItemId,
        dictTypeId,
        label: '对等项',
        value: 'parity_item',
        color: '#409eff',
        displayOrder: 5,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/settings/dict-types?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: dictTypeId,
        code: 'parity_enum',
        name: '对等枚举',
        description: null,
        displayOrder: 1,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    })
  }));
  await page.route(`**/api/v1/settings/dict-types/${dictTypeId}/items?*`, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: itemsBody()
  }));
  await page.route(`**/api/v1/settings/dict-types/${dictTypeId}/items`, async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasItem = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictItemId,
        dictTypeId,
        label: '对等项',
        value: 'parity_item',
        color: '#409eff',
        displayOrder: 5,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/settings/dict-items/${dictItemId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictItemId,
        dictTypeId,
        label: '对等项',
        value: 'parity_item',
        color: '#409eff',
        displayOrder: 5,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /数据字典/);
  await expect(page.getByRole('heading', { name: '数据字典', exact: true })).toBeVisible();
  await expect(page.getByText('对等枚举', { exact: true })).toBeVisible();

  const dictTypesView = routeView(page, clientKind, 'dict-types', '.dict-types-view');
  await dictTypesView.getByRole('button', { name: '字典项', exact: true }).click();
  const itemsPanel = dictTypesView.locator('.dict-types-view__pane').last();
  await expect(itemsPanel).toBeVisible();
  await expect(itemsPanel.getByText('该类型尚无字典项', { exact: true })).toBeVisible();

  await itemsPanel.getByTestId('dict-items-action-create').click();
  const itemEditor = page.getByRole('dialog');
  await itemEditor.getByLabel('显示文本', { exact: true }).fill('对等项');
  await itemEditor.getByLabel('机器值', { exact: true }).fill('parity_item');
  await itemEditor.getByLabel('颜色', { exact: true }).fill('#409eff');
  await itemEditor.getByLabel('显示顺序', { exact: true }).fill('5');
  await itemEditor.getByTestId('dict-items-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      label: '对等项',
      value: 'parity_item',
      color: '#409eff',
      displayOrder: 5
    }
  }]);
  await expect(itemsPanel.getByText('对等项', { exact: true }).first()).toBeVisible();
  await expect(itemsPanel.getByText('parity_item', { exact: true })).toBeVisible();

  await itemsPanel.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(itemsPanel.getByText('已禁用', { exact: true })).toBeVisible();
});

test('租户字典类型列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page, { initialTenantId: tenantId });
  const operations = [];
  const dictTypeId = '019bc2b1-2a40-7cc3-8992-a80de51bf29d';
  const state = { hasDictType: false, disabled: false };
  const listBody = () => {
    if (!state.hasDictType) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: dictTypeId,
        code: 'parity_tenant_status',
        name: '对等租户状态',
        description: '说明',
        displayOrder: 10,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/settings/tenant-dict-types?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/settings/tenant-dict-types', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasDictType = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictTypeId,
        code: 'parity_tenant_status',
        name: '对等租户状态',
        description: '说明',
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/settings/tenant-dict-types/${dictTypeId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictTypeId,
        code: 'parity_tenant_status',
        name: '对等租户状态',
        description: '说明',
        displayOrder: 10,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /租户数据字典/);
  await expect(page.getByRole('heading', { name: '数据字典', exact: true })).toBeVisible();
  await expect(page.getByText('尚无字典类型', { exact: true })).toBeVisible();

  const dictTypesView = routeView(
    page,
    clientKind,
    'tenant-dict-types',
    '.tenant-dict-types-view'
  );
  await dictTypesView.getByTestId('tenant-dict-types-action-create').click();
  const dictTypeEditor = page.getByRole('dialog');
  await dictTypeEditor.getByLabel('字典编码', { exact: true }).fill('parity_tenant_status');
  await dictTypeEditor.getByLabel('显示名称', { exact: true }).fill('对等租户状态');
  await dictTypeEditor.getByLabel('说明', { exact: true }).fill('说明');
  await dictTypeEditor.getByLabel('显示顺序', { exact: true }).first().fill('10');
  await dictTypeEditor.getByTestId('tenant-dict-types-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      code: 'parity_tenant_status',
      name: '对等租户状态',
      description: '说明',
      displayOrder: 10
    }
  }]);
  await expect(page.getByText('对等租户状态', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('租户字典项列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page, { initialTenantId: tenantId });
  const operations = [];
  const dictTypeId = '019bc2b1-2a40-7cc3-8992-a80de51bf29e';
  const dictItemId = '019bc2b1-2a40-7cc3-8992-a80de51bf29f';
  const state = { hasItem: false, disabled: false };
  const itemsBody = () => {
    if (!state.hasItem) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: dictItemId,
        dictTypeId,
        label: '对等租户项',
        value: 'parity_tenant_item',
        color: '#409eff',
        displayOrder: 5,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/settings/tenant-dict-types?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: dictTypeId,
        code: 'parity_tenant_enum',
        name: '对等租户枚举',
        description: null,
        displayOrder: 1,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    })
  }));
  await page.route(`**/api/v1/settings/tenant-dict-types/${dictTypeId}/items?*`, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: itemsBody()
  }));
  await page.route(`**/api/v1/settings/tenant-dict-types/${dictTypeId}/items`, async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasItem = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictItemId,
        dictTypeId,
        label: '对等租户项',
        value: 'parity_tenant_item',
        color: '#409eff',
        displayOrder: 5,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/settings/tenant-dict-items/${dictItemId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: dictItemId,
        dictTypeId,
        label: '对等租户项',
        value: 'parity_tenant_item',
        color: '#409eff',
        displayOrder: 5,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /租户数据字典/);
  await expect(page.getByRole('heading', { name: '数据字典', exact: true })).toBeVisible();
  await expect(page.getByText('对等租户枚举', { exact: true })).toBeVisible();

  const dictTypesView = routeView(
    page,
    clientKind,
    'tenant-dict-types',
    '.tenant-dict-types-view'
  );
  await dictTypesView.getByRole('button', { name: '字典项', exact: true }).click();
  const itemsPanel = dictTypesView.locator('.tenant-dict-types-view__pane').last();
  await expect(itemsPanel).toBeVisible();
  await expect(itemsPanel.getByText('该类型尚无字典项', { exact: true })).toBeVisible();

  await itemsPanel.getByTestId('dict-items-action-create').click();
  const itemEditor = page.getByRole('dialog');
  await itemEditor.getByLabel('显示文本', { exact: true }).fill('对等租户项');
  await itemEditor.getByLabel('机器值', { exact: true }).fill('parity_tenant_item');
  await itemEditor.getByLabel('颜色', { exact: true }).fill('#409eff');
  await itemEditor.getByLabel('显示顺序', { exact: true }).fill('5');
  await itemEditor.getByTestId('dict-items-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      label: '对等租户项',
      value: 'parity_tenant_item',
      color: '#409eff',
      displayOrder: 5
    }
  }]);
  await expect(itemsPanel.getByText('对等租户项', { exact: true }).first()).toBeVisible();
  await expect(itemsPanel.getByText('parity_tenant_item', { exact: true })).toBeVisible();

  await itemsPanel.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(itemsPanel.getByText('已禁用', { exact: true })).toBeVisible();
});

test('系统配置列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const configEntryId = '019bc2b1-2a40-7cc3-8992-a80de51bf29d';
  const state = { hasEntry: false, disabled: false };
  const listBody = () => {
    if (!state.hasEntry) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: configEntryId,
        configKey: 'parity.system.title',
        displayName: '对等标题',
        description: '说明',
        groupName: null,
        valueKind: 'string',
        value: 'Full.NET',
        hasValue: true,
        displayOrder: 10,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/settings/config-entries?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/settings/config-entries', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasEntry = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: configEntryId,
        configKey: 'parity.system.title',
        displayName: '对等标题',
        description: '说明',
        groupName: null,
        valueKind: 'string',
        value: 'Full.NET',
        hasValue: true,
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/settings/config-entries/${configEntryId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: configEntryId,
        configKey: 'parity.system.title',
        displayName: '对等标题',
        description: '说明',
        groupName: null,
        valueKind: 'string',
        value: 'Full.NET',
        hasValue: true,
        displayOrder: 10,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });
  await page.route('**/api/v1/settings/config-entries/groups*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: '[]'
  }));

  await page.goto('/');
  await openNavigationLink(page, /系统配置/);
  await expect(page.getByRole('heading', { name: '系统配置', exact: true })).toBeVisible();
  await expect(page.getByText('尚无系统配置项', { exact: true })).toBeVisible();

  const configEntriesView = routeView(page, clientKind, 'config-entries', '.config-entries-view');
  await configEntriesView.getByTestId('config-entries-action-create').click();
  const configEditor = page.getByRole('dialog');
  await configEditor.getByLabel('配置键', { exact: true }).fill('parity.system.title');
  await configEditor.getByLabel('配置名称', { exact: true }).fill('对等标题');
  await configEditor.getByLabel('备注', { exact: true }).fill('说明');
  await configEditor.getByLabel('属性值', { exact: true }).fill('Full.NET');
  await configEditor.getByLabel('显示顺序', { exact: true }).fill('10');
  await configEditor.getByTestId('config-entries-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      configKey: 'parity.system.title',
      displayName: '对等标题',
      description: '说明',
      groupName: null,
      valueKind: 'string',
      value: 'Full.NET',
      displayOrder: 10
    }
  }]);
  await expect(page.getByText('对等标题', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
});

test('枚举常量目录列表与详情在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);

  await page.route('**/api/v1/settings/enum-catalogs', route => {
    if (route.request().method() !== 'GET') {
      return route.fallback();
    }
    const url = route.request().url();
    if (url.includes('/settings/enum-catalogs/')
      && !url.endsWith('/settings/enum-catalogs')
      && !url.includes('/settings/enum-catalogs?')) {
      return route.fallback();
    }
    return route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify([{
        key: 'settings.config_value_kind',
        displayName: '配置值类型',
        description: '说明',
        memberCount: 2
      }])
    });
  });
  await page.route('**/api/v1/settings/enum-catalogs/settings.config_value_kind', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      key: 'settings.config_value_kind',
      displayName: '配置值类型',
      description: '说明',
      members: [
        { code: 'string', label: 'string', displayOrder: 0 },
        { code: 'boolean', label: 'boolean', displayOrder: 1 }
      ]
    })
  }));

  await page.goto('/');
  await openNavigationLink(page, /枚举常量/);
  await expect(page.getByRole('heading', { name: '枚举常量', exact: true })).toBeVisible();

  const enumCatalogsView = routeView(page, clientKind, 'enum-catalogs', '.enum-catalogs-view');
  await expect(enumCatalogsView.getByText('settings.config_value_kind', { exact: true })).toBeVisible();
  await enumCatalogsView.getByRole('button', { name: '查看', exact: true }).click();
  await expect(enumCatalogsView.getByRole('cell', { name: 'string', exact: true }).first())
    .toBeVisible();
  await expect(enumCatalogsView.getByRole('cell', { name: 'boolean', exact: true }).first())
    .toBeVisible();
});

test('访问日志列表在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);

  await page.route('**/api/v1/auditing/access-logs**', route => {
    if (route.request().method() !== 'GET') {
      return route.fallback();
    }
    // Vue/Layui 均走 cursor 端点；响应用 cursor 页契约而非旧分页字段。
    return route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        items: [{
          id: '01912345-6789-7abc-8def-0123456789ab',
          occurredAtUtc: '2026-07-25T08:00:00.000Z',
          httpMethod: 'GET',
          requestPath: '/api/v1/settings/enum-catalogs',
          statusCode: 200,
          durationMs: 12,
          userId: '01912345-6789-7abc-8def-0123456789ac',
          tenantId: null,
          traceId: 'trace-1',
          clientIpFingerprint: 'abc',
          isAuthenticated: true
        }],
        nextCursor: null,
        hasMore: false
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /访问日志/);
  await expect(page.getByRole('heading', { name: '访问日志', exact: true })).toBeVisible();

  const accessLogsView = routeView(page, clientKind, 'access-logs', '.access-logs-view');
  await expect(accessLogsView.getByText('/api/v1/settings/enum-catalogs')).toBeVisible();
  await expect(accessLogsView.getByText('已认证', { exact: true })).toBeVisible();
});

test('在线用户列表与强制下线在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const sessionId = '01912345-6789-7abc-8def-0123456789af';
  const userId = '01912345-6789-7abc-8def-0123456789ac';

  await page.route('**/api/v1/identity/online-sessions**', async route => {
    if (route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          items: [{
            id: sessionId,
            userId,
            username: 'parity-user',
            displayName: '对等用户',
            clientId: 'fullnet-admin',
            activeTenantId: null,
            createdAtUtc: '2026-07-26T00:00:00Z',
            expiresAtUtc: '2026-08-26T00:00:00Z'
          }],
          page: 1,
          pageSize: 20,
          total: 1
        })
      });
      return;
    }

    if (route.request().method() === 'POST'
      && route.request().url().includes(`/online-sessions/${sessionId}/revoke`)) {
      operations.push({ type: 'revoke' });
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          id: sessionId,
          userId,
          username: 'parity-user',
          displayName: '对等用户',
          clientId: 'fullnet-admin',
          activeTenantId: null,
          createdAtUtc: '2026-07-26T00:00:00Z',
          expiresAtUtc: '2026-08-26T00:00:00Z'
        })
      });
      return;
    }

    await route.fallback();
  });

  await page.goto('/');
  await openNavigationLink(page, /在线用户/);
  await expect(page.getByRole('heading', { name: '在线用户', exact: true })).toBeVisible();

  const onlineSessionsView = routeView(
    page,
    clientKind,
    'online-sessions',
    '.online-sessions-view'
  );
  await expect(onlineSessionsView.getByText('parity-user', { exact: true })).toBeVisible();

  await page.getByRole('button', { name: '强制下线' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '强制下线', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'revoke')).toBe(true);
});

test('API Key 创建、轮换、一次性明文与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const keyId = '01912345-6789-7abc-8def-0123456789b8';
  const rotatedKeyId = '01912345-6789-7abc-8def-0123456789b9';
  const userId = '01912345-6789-7abc-8def-0123456789ac';
  const state = { created: false, rotated: false, activeKeyId: keyId };
  const operations = [];
  const apiKey = (id, isActive, keyPrefix = 'fn_live_parity') => ({
    id,
    userId,
    username: 'parity-automation',
    displayName: '对等流水线',
    keyPrefix,
    permissions: ['platform.dashboard.read'],
    expiresAtUtc: null,
    isActive: isActive,
    lastUsedAtUtc: null,
    createdAtUtc: '2026-07-26T00:00:00Z'
  });
  const listItems = () => {
    if (!state.created) return [];
    if (!state.rotated) {
      return [apiKey(keyId, true)];
    }
    return [
      apiKey(keyId, false),
      apiKey(rotatedKeyId, state.activeKeyId === rotatedKeyId, 'fnk_rotated')
    ];
  };

  await page.route('**/api/v1/identity/api-keys**', async route => {
    const method = route.request().method();
    const url = route.request().url();
    if (method === 'GET') {
      const items = listItems();
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          items,
          page: 1,
          pageSize: 20,
          total: items.length
        })
      });
      return;
    }
    if (method === 'POST' && url.endsWith('/api/v1/identity/api-keys')) {
      operations.push({ type: 'create', body: route.request().postDataJSON() });
      state.created = true;
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify({ key: apiKey(keyId, true), secret: 'fn_live_once_only' })
      });
      return;
    }
    if (method === 'POST' && url.includes(`/${keyId}/rotate`)) {
      operations.push({ type: 'rotate' });
      state.rotated = true;
      state.activeKeyId = rotatedKeyId;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          key: apiKey(rotatedKeyId, true, 'fnk_rotated'),
          secret: 'fn_live_rotated_once'
        })
      });
      return;
    }
    if (method === 'POST' && url.includes(`/${rotatedKeyId}/disable`)) {
      operations.push({ type: 'disable' });
      state.activeKeyId = keyId;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(apiKey(rotatedKeyId, false, 'fnk_rotated'))
      });
      return;
    }
    await route.fallback();
  });

  await page.goto('/');
  await openNavigationLink(page, /API Key/i);
  await expect(page.getByRole('heading', { name: 'API Key', exact: true })).toBeVisible();

  const apiKeysView = routeView(page, clientKind, 'api-keys', '.api-keys-view');
  await apiKeysView.getByTestId('api-keys-action-create').click();
  const apiKeyEditor = page.getByRole('dialog');
  await apiKeyEditor.getByTestId('api-key-user-id').fill(userId);
  await apiKeyEditor.getByTestId('api-key-display-name').fill('对等流水线');
  await apiKeyEditor.getByTestId('api-key-permissions').fill(
    'platform.dashboard.read,\nplatform.dashboard.read'
  );
  await apiKeyEditor.getByTestId('api-keys-editor-submit').click();

  await expect(apiKeysView.getByText('fn_live_once_only', { exact: true })).toBeVisible();
  await expect.poll(() => operations.find(operation => operation.type === 'create')?.body)
    .toEqual({
      userId,
      displayName: '对等流水线',
      permissions: ['platform.dashboard.read'],
      expiresAtUtc: null
    });
  expect(await page.evaluate(secret => ({
    local: Object.values(localStorage).includes(secret),
    session: Object.values(sessionStorage).includes(secret)
  }), 'fn_live_once_only')).toEqual({ local: false, session: false });

  const rowByName = apiKeysView.getByRole('row').filter({ hasText: '对等流水线' });
  await rowByName.filter({ hasText: '有效' }).getByRole('button', { name: '轮换', exact: true }).click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '轮换', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect(apiKeysView.getByText('fn_live_rotated_once', { exact: true })).toBeVisible();
  await expect.poll(() => operations.some(operation => operation.type === 'rotate')).toBe(true);
  expect(await page.evaluate(secret => ({
    local: Object.values(localStorage).includes(secret),
    session: Object.values(sessionStorage).includes(secret)
  }), 'fn_live_rotated_once')).toEqual({ local: false, session: false });

  await rowByName.filter({ hasText: '有效' }).getByRole('button', { name: '禁用', exact: true }).click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(rowByName.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('Host 文件目录只在展开时加载下一层', async ({ page }) => {
  await mockAuthenticatedSession(page);
  const rootId = '01912345-6789-7abc-8def-0123456789c0';
  const childId = '01912345-6789-7abc-8def-0123456789c1';
  const calls = [];
  await page.route('**/api/v1/files/host-folders/tree**', async route => {
    const parent = new URL(route.request().url()).searchParams.get('parentId'); calls.push(parent);
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(parent === rootId
      ? [{ id: childId, parentId: rootId, name: 'Child folder', displayOrder: 0, revision: 0, hasChildren: false }]
      : [{ id: rootId, parentId: null, name: 'Root folder', displayOrder: 0, revision: 0, hasChildren: true }]) });
  });
  await page.route('**/api/v1/files/host-files**', route => route.fulfill({ status: 200, contentType: 'application/json',
    body: JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 }) }));
  await page.goto('/'); await openNavigationLink(page, /文件管理/);
  const tree = page.locator('.host-files-tree-card .el-tree');
  await expect(tree.getByText('Root folder', { exact: true })).toBeVisible();
  expect(calls).toEqual([null]);
  await expect(tree.getByText('Child folder', { exact: true })).toHaveCount(0);
  await tree.locator('.el-tree-node__content').filter({ hasText: 'Root folder' }).locator('.el-tree-node__expand-icon').click();
  await expect(tree.getByText('Child folder', { exact: true })).toBeVisible();
  expect(calls).toEqual([null, rootId]);
  await tree.getByText('Child folder', { exact: true }).click();
  await expect.poll(() => calls.length).toBe(2);
});

test('Host 文件列表与上传删除在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const fileId = '01912345-6789-7abc-8def-0123456789b0';
  const otherId = '01912345-6789-7abc-8def-0123456789b1';
  const state = { hasFile: false, hasSameNameFile: false };

  const hostFileBody = () => hostFileFixture({
    id: fileId,
    originalFileName: 'parity.txt'
  });

  const listBody = () => {
    const items = [];
    if (state.hasFile) items.push(hostFileBody());
    if (state.hasSameNameFile) items.push(hostFileFixture({ id: otherId, sizeBytes: 23 }));
    return JSON.stringify({ items, page: 1, pageSize: 20, total: items.length });
  };

  await page.route('**/api/v1/files/host-folders/tree', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify([])
  }));
  await page.route('**/api/v1/files/host-files**', async route => {
    if (route.request().method() === 'GET' && new URL(route.request().url()).pathname.endsWith(`/${fileId}/preview`)) {
      operations.push({ type: 'preview' });
      await route.fulfill({ status: 200, contentType: 'text/plain', body: 'parity-bytes' });
      return;
    }
    if (route.request().method() === 'GET' && new URL(route.request().url()).pathname.endsWith(`/${fileId}/content`)) {
      await route.fulfill({ status: 200, contentType: 'text/plain', body: 'parity-bytes' });
      return;
    }
    if (route.request().method() === 'GET'
      && route.request().url().includes('page=1')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: listBody()
      });
      return;
    }

    if (route.request().method() === 'POST'
      && !route.request().url().includes('/delete')) {
      operations.push({ type: 'upload' });
      state.hasFile = true;
      state.hasSameNameFile = clientKind === 'vue';
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify(hostFileBody())
      });
      return;
    }

    if (route.request().method() === 'POST'
      && route.request().url().includes(`/host-files/${fileId}/delete`)) {
      operations.push({ type: 'delete' });
      state.hasFile = false;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(hostFileBody())
      });
      return;
    }

    await route.fallback();
  });

  await page.goto('/');
  await openNavigationLink(page, /文件管理/);
  await expect(page.getByRole('heading', { name: '文件管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无文件', { exact: true })).toBeVisible();

  const hostFilesView = routeView(page, clientKind, 'host-files', '.host-files-view');
  await hostFilesView.locator('input[type="file"]').setInputFiles({
    name: 'parity.txt',
    mimeType: 'text/plain',
    buffer: Buffer.from('parity-bytes')
  });
  await hostFilesView.getByRole('button', { name: '上传文件' }).click();
  await expect.poll(() => operations.some(operation => operation.type === 'upload')).toBe(true);
  // 上传回执也显示文件名；目录行存在才证明上传后的列表已刷新。
  const fileDirectory = clientKind === 'vue'
    ? hostFilesView.locator('.art-crud-data-table')
    : hostFilesView;
  const matchingFiles = fileDirectory.getByText('parity.txt', { exact: true });
  const directoryRows = fileDirectory.getByRole('row').filter({ has: page.getByText('parity.txt', { exact: true }) });
  const newFileRow = directoryRows.first();

  if (clientKind === 'vue') {
    const receipt = hostFilesView.getByRole('region', { name: '文件上传回执' });
    await expect(receipt.getByText(fileId, { exact: true })).toBeVisible();
    await expect(receipt.getByText('在下方文件目录中操作已上传的文件。')).toBeVisible();
    await expect(matchingFiles).toHaveCount(2);
    await expect(newFileRow).not.toContainText(fileId);

    await newFileRow.getByRole('button', { name: '预览', exact: true }).click();
    const preview = page.getByRole('dialog', { name: 'parity.txt' });
    await expect(preview.getByTestId('host-files-preview-text')).toHaveText('parity-bytes');
    expect(operations.filter(operation => operation.type === 'preview')).toHaveLength(1);
    await preview.locator('.el-dialog__headerbtn').click();
    await expect(preview).toBeHidden();

    const downloading = page.waitForEvent('download');
    await newFileRow.getByTestId('host-files-download').click();
    const download = await downloading;
    expect(download.suggestedFilename()).toBe('parity.txt');
    const chunks = [];
    for await (const chunk of await download.createReadStream()) chunks.push(chunk);
    expect(Buffer.concat(chunks).toString()).toBe('parity-bytes');
    expect(page.context().pages().some(tab => tab.url().startsWith('blob:'))).toBe(false);
    await expect(matchingFiles).toHaveCount(2);
  }
  const more = clientKind === 'vue' ? newFileRow.getByTestId('art-table-action-more') : hostFilesView.getByTestId('art-table-action-more');
  await more.click();
  const deleteButton = page.getByTestId('host-files-delete').filter({ visible: true });
  await expect(deleteButton).toBeEnabled();
  await deleteButton.click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByTestId('host-files-confirm-accept').click();
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'delete')).toBe(true);
  if (clientKind === 'vue') {
    await expect(matchingFiles).toHaveCount(1);
    await expect(directoryRows).toContainText('23');
    await expect(directoryRows.getByTestId('art-table-action-more')).toBeEnabled();
  } else {
    await expect(page.getByText('尚无文件', { exact: true })).toBeVisible();
  }
});

test('Host 公告列表与创建发布在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const announcementId = '01912345-6789-7abc-8def-0123456789b1';
  const state = { hasItem: false, published: false, archivedAtUtc: null, version: 1 };

  const listBody = (archived = false) => {
    if (!state.hasItem || Boolean(state.archivedAtUtc) !== archived) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: announcementId,
        title: 'parity-announcement',
        content: 'parity-content',
        kind: 'announcement',
        audienceKind: 'all',
        status: state.published ? 'published' : 'draft',
        publishedAtUtc: state.published ? '2026-07-26T00:00:00Z' : null,
        publishedByUserId: state.published ? '01912345-6789-7abc-8def-0123456789ac' : null,
        retractedAtUtc: null,
        retractedByUserId: null,
        archivedAtUtc: state.archivedAtUtc,
        targetUserIds: [],
        targetOrganizations: [],
        createdAtUtc: '2026-07-26T00:00:00Z',
        updatedAtUtc: null,
        version: state.version
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/notifications/host-announcements**', async route => {
    if (route.request().method() === 'GET'
      && route.request().url().includes('page=1')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: listBody(new URL(route.request().url()).searchParams.get('archived') === 'true')
      });
      return;
    }

    const archiveAction = new URL(route.request().url()).pathname.match(/\/(archive|restore)$/)?.[1];
    if (route.request().method() === 'POST' && archiveAction) {
      operations.push({ type: archiveAction, version: route.request().postDataJSON().version });
      state.archivedAtUtc = archiveAction === 'archive' ? '2026-07-26T00:00:00Z' : null;
      state.version++;
      await route.fulfill({ status: 200, json: JSON.parse(listBody(Boolean(state.archivedAtUtc))).items[0] });
      return;
    }

    if (route.request().method() === 'POST'
      && !route.request().url().includes('/publish')) {
      operations.push({ type: 'create' });
      state.hasItem = true;
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify({
          id: announcementId,
          title: 'parity-announcement',
          content: 'parity-content',
          kind: 'announcement',
          audienceKind: 'all',
          status: 'draft',
          publishedAtUtc: null,
          publishedByUserId: null,
          retractedAtUtc: null,
          retractedByUserId: null,
          archivedAtUtc: null,
          targetUserIds: [],
          targetOrganizations: [],
          createdAtUtc: '2026-07-26T00:00:00Z',
          updatedAtUtc: null,
          version: 1
        })
      });
      return;
    }

    if (route.request().method() === 'POST'
      && route.request().url().includes(`/host-announcements/${announcementId}/publish`)) {
      operations.push({ type: 'publish' });
      state.published = true;
      state.version++;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          id: announcementId,
          title: 'parity-announcement',
          content: 'parity-content',
          kind: 'announcement',
          audienceKind: 'all',
          status: 'published',
          publishedAtUtc: '2026-07-26T00:00:00Z',
          publishedByUserId: '01912345-6789-7abc-8def-0123456789ac',
          retractedAtUtc: null,
          retractedByUserId: null,
          archivedAtUtc: null,
          targetUserIds: [],
          targetOrganizations: [],
          createdAtUtc: '2026-07-26T00:00:00Z',
          updatedAtUtc: '2026-07-26T00:00:00Z',
          version: state.version
        })
      });
      return;
    }

    await route.fallback();
  });

  await page.goto('/');
  await openNavigationLink(page, /公告管理/);
  await expect(page.getByRole('heading', { name: '公告管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无公告', { exact: true })).toBeVisible();

  const announcementsView = routeView(
    page,
    clientKind,
    'host-announcements',
    '.host-announcements-view'
  );
  await announcementsView.getByTestId('host-announcements-action-create').click();
  const announcementEditor = page.getByRole('dialog');
  await announcementEditor.getByLabel('标题', { exact: true }).fill('parity-announcement');
  await announcementEditor.getByLabel('正文', { exact: true }).fill('parity-content');
  await announcementEditor.getByTestId('host-announcements-editor-submit').click();
  await expect.poll(() => operations.some(operation => operation.type === 'create')).toBe(true);
  await expect(announcementsView.getByText('parity-announcement', { exact: true })).toBeVisible();

  if (clientKind === 'vue') {
    await announcementsView.getByTestId('host-announcements-archive').click();
    await page.getByRole('dialog').getByRole('button', { name: '归档', exact: true }).click();
    await expect(announcementsView.getByText('parity-announcement', { exact: true })).toHaveCount(0);
    await announcementsView.getByTestId('host-announcements-toggle-archive').click();
    await expect(announcementsView.getByText('parity-announcement', { exact: true })).toBeVisible();
    await expect(announcementsView.getByTestId('host-announcements-publish')).toHaveCount(0);
    await announcementsView.getByTestId('host-announcements-restore').click();
    await page.getByRole('dialog').getByRole('button', { name: '恢复', exact: true }).click();
    await expect(announcementsView.getByText('parity-announcement', { exact: true })).toHaveCount(0);
    await announcementsView.getByTestId('host-announcements-toggle-archive').click();
    await expect(announcementsView.getByText('parity-announcement', { exact: true })).toBeVisible();
    expect(operations.slice(1)).toEqual([{ type: 'archive', version: 1 }, { type: 'restore', version: 2 }]);
  }

  await announcementsView.getByRole('button', { name: '发布' }).click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '发布', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'publish')).toBe(true);
  await expect(announcementsView.getByText('已发布', { exact: true })).toBeVisible();
});

test('消息中心列表与发信在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const messageId = '01912345-6789-7abc-8def-0123456789b2';
  const recipientUserId = '01912345-6789-7abc-8def-0123456789ac';
  const state = { hasItem: false, unread: 0 };

  await page.route('**/api/v1/identity/users?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: recipientUserId,
        username: 'parity-recipient',
        displayName: '对等收件人',
        accountType: 'normal_user',
        isActive: true,
        createdAtUtc: '2026-07-26T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 200,
      total: 1
    })
  }));

  const listBody = () => JSON.stringify({
    items: state.hasItem
      ? [{
        id: messageId,
        title: 'parity-inbox',
        content: 'parity-inbox-content',
        status: state.unread > 0 ? 'unread' : 'read',
        readAtUtc: state.unread > 0 ? null : '2026-07-26T00:00:00Z',
        createdAtUtc: '2026-07-26T00:00:00Z',
        createdByUserId: '01912345-6789-7abc-8def-0123456789ac'
      }]
      : [],
    page: 1,
    pageSize: 20,
    total: state.hasItem ? 1 : 0
  });

  await page.route('**/api/v1/notifications/**', async route => {
    const url = route.request().url();
    if (route.request().method() === 'GET' && url.includes('/my-inbox-messages/unread-count')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ unreadCount: state.unread })
      });
      return;
    }

    if (route.request().method() === 'GET' && url.includes('/my-inbox-messages?page=1')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: listBody()
      });
      return;
    }

    if (route.request().method() === 'POST' && url.includes('/host-inbox-messages')) {
      operations.push({ type: 'send' });
      state.hasItem = true;
      state.unread = 1;
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify({
          id: messageId,
          title: 'parity-inbox',
          content: 'parity-inbox-content',
          status: 'unread',
          readAtUtc: null,
          createdAtUtc: '2026-07-26T00:00:00Z',
          createdByUserId: '01912345-6789-7abc-8def-0123456789ac'
        })
      });
      return;
    }

    if (route.request().method() === 'POST' && url.includes(`/my-inbox-messages/${messageId}/read`)) {
      operations.push({ type: 'read' });
      state.unread = 0;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          id: messageId,
          title: 'parity-inbox',
          content: 'parity-inbox-content',
          status: 'read',
          readAtUtc: '2026-07-26T00:00:00Z',
          createdAtUtc: '2026-07-26T00:00:00Z',
          createdByUserId: '01912345-6789-7abc-8def-0123456789ac'
        })
      });
      return;
    }

    await route.fallback();
  });

  await page.goto('/');
  await openNavigationLink(page, /消息中心/);
  await expect(page.getByRole('heading', { name: '消息中心', exact: true })).toBeVisible();
  await expect(page.getByText('暂无站内信', { exact: true })).toBeVisible();

  const inboxView = routeView(page, clientKind, 'inbox-messages', '.inbox-messages-view');
  if (clientKind === 'vue') {
    await inboxView.getByTestId('inbox-messages-nav-compose').click();
    await inboxView.locator('[data-testid="inbox-messages-recipient"] .el-select__wrapper').click();
    await page.getByRole('option', { name: /对等收件人/ }).click();
  } else {
    await inboxView.locator('input').nth(0).fill(recipientUserId);
  }
  await inboxView.locator('input').nth(1).fill('parity-inbox');
  await inboxView.locator('textarea').fill('parity-inbox-content');
  await inboxView.getByRole('button', { name: '发送' }).click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '发送', exact: true })
      .evaluate(button => button.click());
  }
  await expect.poll(() => operations.some(operation => operation.type === 'send')).toBe(true);
  await expect(inboxView.getByText('parity-inbox', { exact: true })).toBeVisible();

  await inboxView.getByRole('row').filter({ hasText: 'parity-inbox' })
    .getByTestId('inbox-messages-mark-read')
    .evaluate(button => button.click());
  await expect.poll(() => operations.some(operation => operation.type === 'read')).toBe(true);
  await expect(inboxView.getByText('已读', { exact: true })).toBeVisible();
});

test('任务调度列表在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const definitionId = '01912345-6789-7abc-8def-0123456789af';
  const operations = [];
  const state = { hasItem: false, triggered: false };

  const listBody = () => JSON.stringify({
    items: state.hasItem ? [{
      id: definitionId,
      jobKey: 'jobs.ping',
      displayName: 'parity-job',
      description: 'parity-description',
      groupName: null,
      handlerKind: 'ping',
      args: null,
      allowConcurrentExecutions: false,
      isEnabled: true,
      createdAtUtc: '2026-07-26T00:00:00Z',
      updatedAtUtc: null,
      version: 1
    }] : [],
    page: 1,
    pageSize: 20,
    total: state.hasItem ? 1 : 0
  });

  await page.route('**/api/v1/jobs/host-definitions**', async route => {
    if (route.request().method() === 'GET' && route.request().url().includes('/groups')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: '[]'
      });
      return;
    }

    if (route.request().method() === 'GET' && route.request().url().includes('page=1')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: listBody()
      });
      return;
    }

    if (route.request().method() === 'POST' && !route.request().url().includes('/trigger')) {
      operations.push({ type: 'create' });
      state.hasItem = true;
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify({
          id: definitionId,
          jobKey: 'jobs.ping',
          displayName: 'parity-job',
          description: 'parity-description',
          groupName: null,
          handlerKind: 'ping',
          args: null,
          allowConcurrentExecutions: false,
          isEnabled: true,
          createdAtUtc: '2026-07-26T00:00:00Z',
          updatedAtUtc: null,
          version: 1
        })
      });
      return;
    }

    if (route.request().method() === 'POST'
      && route.request().url().includes(`/host-definitions/${definitionId}/trigger`)) {
      operations.push({ type: 'trigger' });
      state.triggered = true;
      await route.fulfill({
        status: 201,
        contentType: 'application/json',
        body: JSON.stringify({
          id: '01912345-6789-7abc-8def-0123456789b0',
          jobDefinitionId: definitionId,
          status: 'succeeded',
          triggerKind: 'manual',
          errorMessage: null,
          startedAtUtc: '2026-07-26T00:00:01Z',
          finishedAtUtc: '2026-07-26T00:00:02Z',
          attemptCount: 1,
          createdAtUtc: '2026-07-26T00:00:00Z'
        })
      });
      return;
    }

    await route.fallback();
  });

  await page.goto('/');
  await openNavigationLink(page, /任务定义/);
  await expect(page.getByRole('heading', { name: '任务定义', exact: true })).toBeVisible();
  await expect(page.getByText('尚无任务定义', { exact: true })).toBeVisible();

  const jobsView = routeView(page, clientKind, 'host-jobs', '.host-jobs-view');
  await jobsView.getByTestId('host-jobs-action-create').click();
  const jobEditor = page.getByRole('dialog');
  await jobEditor.getByLabel('任务键', { exact: true }).fill('jobs.ping');
  await jobEditor.getByLabel('显示名称', { exact: true }).fill('parity-job');
  await jobEditor.getByTestId('host-jobs-editor-submit').click();
  await expect.poll(() => operations.some(operation => operation.type === 'create')).toBe(true);
  await expect(jobsView.getByText('parity-job', { exact: true })).toBeVisible();

  await jobsView.getByRole('button', { name: '立即执行' }).click();
  await expect.poll(() => operations.some(operation => operation.type === 'trigger')).toBe(true);
});

test('操作日志列表在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);

  await page.route('**/api/v1/auditing/operation-logs**', route => {
    if (route.request().method() !== 'GET') {
      return route.fallback();
    }
    return route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        items: [{
          id: '01912345-6789-7abc-8def-0123456789ad',
          occurredAtUtc: '2026-07-25T08:05:00.000Z',
          actionKey: 'POST /api/v1/settings/config-entries',
          httpMethod: 'POST',
          requestPath: '/api/v1/settings/config-entries',
          statusCode: 201,
          durationMs: 18,
          succeeded: true,
          userId: '01912345-6789-7abc-8def-0123456789ac',
          tenantId: null,
          traceId: 'trace-2',
          clientIpFingerprint: 'def',
          permissionCode: 'settings.config.create'
        }],
        page: 1,
        pageSize: 20,
        total: 1
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /操作日志/);
  await expect(page.getByRole('heading', { name: '操作日志', exact: true })).toBeVisible();

  const operationLogsView = routeView(page, clientKind, 'operation-logs', '.operation-logs-view');
  await expect(operationLogsView.getByText('POST /api/v1/settings/config-entries')).toBeVisible();
  await expect(operationLogsView.getByText('成功', { exact: true })).toBeVisible();
});

test('异常日志列表在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);

  await page.route('**/api/v1/auditing/exception-logs**', route => {
    if (route.request().method() !== 'GET') {
      return route.fallback();
    }
    return route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        items: [{
          id: '01912345-6789-7abc-8def-0123456789ae',
          occurredAtUtc: '2026-07-25T08:10:00.000Z',
          exceptionType: 'System.InvalidOperationException',
          message: 'Unhandled application exception.',
          stackTrace: null,
          httpMethod: 'POST',
          requestPath: '/api/v1/auditing/exception-probes',
          userId: '01912345-6789-7abc-8def-0123456789ac',
          tenantId: null,
          traceId: 'trace-3',
          clientIpFingerprint: 'ghi'
        }],
        page: 1,
        pageSize: 20,
        total: 1
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /异常日志/);
  await expect(page.getByRole('heading', { name: '异常日志', exact: true })).toBeVisible();

  const exceptionLogsView = routeView(page, clientKind, 'exception-logs', '.exception-logs-view');
  await expect(exceptionLogsView.getByText('System.InvalidOperationException')).toBeVisible();
  await expect(exceptionLogsView.getByText('Unhandled application exception.', { exact: false })).toBeVisible();
});

test('角色列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const roleId = '019bc2b1-2a40-7cc3-8992-a80de51bfc08';
  const state = { hasRole: false, disabled: false, dataScopeKind: 'identity.data_scope.all' };
  const listBody = () => {
    if (!state.hasRole) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: roleId,
        code: 'parity-role',
        name: '对等角色',
        isSystem: false,
        isActive: !state.disabled,
        isSuperAdministrator: false,
        permissionCodes: ['identity.users.read'],
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/identity/roles?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/identity/roles', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasRole = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: roleId,
        code: 'parity-role',
        name: '对等角色',
        isSystem: false,
        isActive: true,
        isSuperAdministrator: false,
        permissionCodes: [],
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/identity/roles/${roleId}/data-scope`, async route => {
    if (route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          roleId,
          dataScopeKind: state.dataScopeKind,
          unitIds: [],
          version: 1
        })
      });
      return;
    }

    if (route.request().method() === 'PUT') {
      operations.push({ type: 'data-scope', body: route.request().postDataJSON() });
      state.dataScopeKind = route.request().postDataJSON().dataScopeKind;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          roleId,
          dataScopeKind: state.dataScopeKind,
          unitIds: [],
          version: 2
        })
      });
      return;
    }

    await route.fallback();
  });
  await page.route(`**/api/v1/identity/roles/${roleId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: roleId,
        code: 'parity-role',
        name: '对等角色',
        isSystem: false,
        isActive: false,
        isSuperAdministrator: false,
        permissionCodes: ['identity.users.read'],
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /角色管理/);
  await expect(page.getByRole('heading', { name: '角色管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无 Host 角色', { exact: true })).toBeVisible();

  const rolesView = routeView(page, clientKind, 'roles', '.roles-view');
  await rolesView.getByTestId('roles-action-create').click();
  const roleEditor = page.getByRole('dialog');
  await roleEditor.getByLabel('角色编码', { exact: true }).fill('parity-role');
  await roleEditor.getByLabel('角色名称', { exact: true }).fill('对等角色');
  await roleEditor.getByTestId('roles-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      code: 'parity-role',
      name: '对等角色'
    }
  }]);
  await expect(page.getByText('对等角色', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '数据范围' }).first().click();
  if (clientKind === 'vue') {
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    await dialog.locator('.el-select').click();
    await page.locator('.el-select-dropdown__item').filter({ hasText: '本人' }).click();
    await dialog.getByRole('button', { name: '保存数据范围', exact: true }).click();
  } else {
    await page.locator('.layui-layer-content select').selectOption('identity.data_scope.self');
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'data-scope')).toBe(true);

  if (clientKind === 'vue') {
    await page.getByRole('button', { name: '更多操作' }).click();
  }
  await page.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('菜单列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page);
  const operations = [];
  const menuId = '019bc2b1-2a40-7cc3-8992-a80de51bfc09';
  const state = { hasMenu: false, disabled: false };
  const listBody = () => {
    if (!state.hasMenu) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: menuId,
        parentId: null,
        menuType: 'menu',
        routeName: 'parity-menu',
        path: '/',
        redirect: null,
        linkUrl: null,
        componentKey: 'overview',
        title: '对等菜单',
        caption: 'Parity menu',
        icon: 'grid',
        displayOrder: 50,
        requiredPermission: 'platform.dashboard.read',
        isSystem: false,
        isHidden: false,
        isKeepAlive: false,
        isAffix: false,
        isEmbedded: false,
        remark: null,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/identity/menus?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/identity/menus', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasMenu = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: menuId,
        parentId: null,
        menuType: 'menu',
        routeName: 'parity-menu',
        path: '/',
        redirect: null,
        linkUrl: null,
        componentKey: 'overview',
        title: '对等菜单',
        caption: '对等菜单',
        icon: 'grid',
        displayOrder: 50,
        requiredPermission: 'platform.dashboard.read',
        isSystem: false,
        isHidden: false,
        isKeepAlive: false,
        isAffix: false,
        isEmbedded: false,
        remark: null,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/identity/menus/${menuId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: menuId,
        parentId: null,
        menuType: 'menu',
        routeName: 'parity-menu',
        path: '/',
        redirect: null,
        linkUrl: null,
        componentKey: 'overview',
        title: '对等菜单',
        caption: '对等菜单',
        icon: 'grid',
        displayOrder: 50,
        requiredPermission: 'platform.dashboard.read',
        isSystem: false,
        isHidden: false,
        isKeepAlive: false,
        isAffix: false,
        isEmbedded: false,
        remark: null,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });
  await page.route('**/api/v1/identity/menus/all', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify(JSON.parse(listBody()).items)
  }));
  await page.route('**/api/v1/identity/menus/permission-options', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify([{
      code: 'platform.dashboard.read',
      moduleKey: 'platform',
      moduleTitle: '平台',
      pageId: 'dashboard',
      pageTitle: '工作台',
      kind: 'page',
      displayName: '查看工作台',
      displayNameKey: 'permissions.platform.dashboard.read',
      actionId: null,
      actionKey: null
    }])
  }));

  await page.goto('/');
  await openNavigationLink(page, /菜单管理/);
  await expect(page.getByRole('heading', { name: '菜单管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无 Host 菜单', { exact: true })).toBeVisible();

  const menusView = routeView(page, clientKind, 'menus', '.menus-view');
  await menusView.getByTestId('menus-action-create').click();
  const menuEditor = page.getByRole('dialog');
  await menuEditor.getByLabel('路由名', { exact: true }).fill('parity-menu');
  await menuEditor.getByLabel('显示标题', { exact: true }).fill('对等菜单');
  if (clientKind === 'vue') {
    await menuEditor.getByLabel('组件键', { exact: true }).press('ArrowDown');
    await page.getByRole('option', { name: 'overview', exact: true }).click();
  }
  await menuEditor.getByTestId('menus-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: expect.objectContaining({
      routeName: 'parity-menu',
      title: '对等菜单',
      componentKey: 'overview',
      path: '/'
    })
  }]);
  await expect(page.getByText('对等菜单', { exact: true }).first()).toBeVisible();

  const menuRow = menusView.getByRole('row').filter({ hasText: '对等菜单' });
  await menuRow.getByRole('switch').click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(menuRow.getByRole('switch')).not.toBeChecked();

  if (clientKind === 'vue') {
    await menusView.getByTestId('menus-action-create').click();
    await menuEditor.getByText('目录', { exact: true }).click();
    await menuEditor.getByLabel('路由名', { exact: true }).fill('parity-directory');
    await menuEditor.getByLabel('显示标题', { exact: true }).fill('对等目录');
    const path = menuEditor.getByLabel('路由路径', { exact: true });
    await menuEditor.getByTestId('menus-editor-submit').click();
    await expect(menuEditor.locator('#menus-directory-path-error')).toHaveText('请输入目录的路由路径。');
    await expect(path).toHaveAttribute('aria-describedby', 'menus-directory-path-error');
    expect(operations.filter(operation => operation.type === 'create')).toHaveLength(1);
    await path.fill('missing-slash');
    await expect(menuEditor.locator('#menus-directory-path-error')).toHaveText('路由路径必须以 / 开头，且不超过 256 个字符。');
    await path.fill('/parity-directory');
    await expect(menuEditor.locator('#menus-directory-path-error')).toHaveCount(0);
    await menuEditor.getByTestId('menus-editor-submit').click();
    await expect.poll(() => operations.filter(operation => operation.type === 'create').at(-1)?.body)
      .toEqual(expect.objectContaining({ routeName: 'parity-directory', menuType: 'directory', path: '/parity-directory' }));
  }
});

test('机构列表、创建与禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page, { initialTenantId: tenantId });
  const operations = [];
  const unitId = '019bc2b1-2a40-7cc3-8992-a80de51bfc03';
  const state = { hasUnit: false, disabled: false };
  const listBody = () => {
    if (!state.hasUnit) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: unitId,
        parentId: null,
        code: 'parity-unit',
        name: '对等机构',
        displayOrder: 10,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/organization/units?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/organization/units', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasUnit = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: unitId,
        parentId: null,
        code: 'parity-unit',
        name: '对等机构',
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/organization/units/${unitId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: unitId,
        parentId: null,
        code: 'parity-unit',
        name: '对等机构',
        displayOrder: 10,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /机构管理/);
  await expect(page.getByRole('heading', { name: '机构管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无租户机构', { exact: true })).toBeVisible();

  const orgUnitsView = routeView(page, clientKind, 'org-units', '.org-units-view');
  await orgUnitsView.getByTestId('org-units-action-create').click();
  const unitEditor = page.getByRole('dialog');
  await unitEditor.getByLabel('机构编码', { exact: true }).fill('parity-unit');
  await unitEditor.getByLabel('显示名称', { exact: true }).fill('对等机构');
  await unitEditor.getByTestId('org-units-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      parentId: null,
      code: 'parity-unit',
      name: '对等机构',
      displayOrder: 10
    }
  }]);
  await expect(page.getByText('对等机构', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('职位创建、机构与职级绑定及禁用在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page, { initialTenantId: tenantId });
  const operations = [];
  const positionId = '019bc2b1-2a40-7cc3-8992-a80de51bfc04';
  const unitId = '019bc2b1-2a40-7cc3-8992-a80de51bfc03';
  const positionLevelId = '019bc2b1-2a40-7cc3-8992-a80de51bfc05';
  const state = {
    hasPosition: false,
    disabled: false,
    unitId: null,
    positionLevelId: null,
    version: 1
  };
  const listBody = () => {
    if (!state.hasPosition) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: positionId,
        code: 'parity-pos',
        name: '对等职位',
        unitId: state.unitId,
        unitCode: state.unitId ? 'parity-unit' : null,
        unitName: state.unitId ? '对等机构' : null,
        positionLevelId: state.positionLevelId,
        positionLevelCode: state.positionLevelId ? 'senior' : null,
        positionLevelName: state.positionLevelId ? '高级' : null,
        displayOrder: 10,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-25T01:00:00Z' : null,
        version: state.version
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route('**/api/v1/organization/positions?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
    })
  );
  await page.route('**/api/v1/organization/units?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: unitId,
        parentId: null,
        code: 'parity-unit',
        name: '对等机构',
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 100,
      total: 1
    })
  }));
  await page.route(
    '**/api/v1/organization/position-levels?*',
    route => route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        items: [{
          id: positionLevelId,
          code: 'senior',
          name: '高级',
          displayOrder: 10,
          isActive: true,
          createdAtUtc: '2026-07-25T00:00:00Z',
          updatedAtUtc: null,
          version: 1
        }],
        page: 1,
        pageSize: 100,
        total: 1
      })
    })
  );
  await page.route('**/api/v1/organization/positions', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasPosition = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: positionId,
        code: 'parity-pos',
        name: '对等职位',
        unitId: null,
        unitCode: null,
        unitName: null,
        positionLevelId: null,
        positionLevelCode: null,
        positionLevelName: null,
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/organization/positions/${positionId}/unit`, async route => {
    const body = route.request().postDataJSON();
    operations.push({ type: 'assign-unit', body });
    state.unitId = body.unitId;
    state.version += 1;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: positionId,
        code: 'parity-pos',
        name: '对等职位',
        unitId: state.unitId,
        unitCode: state.unitId ? 'parity-unit' : null,
        unitName: state.unitId ? '对等机构' : null,
        positionLevelId: state.positionLevelId,
        positionLevelCode: state.positionLevelId ? 'senior' : null,
        positionLevelName: state.positionLevelId ? '高级' : null,
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: '2026-07-25T00:30:00Z',
        version: state.version
      })
    });
  });
  await page.route(
    `**/api/v1/organization/positions/${positionId}/position-level`,
    async route => {
      const body = route.request().postDataJSON();
      operations.push({ type: 'assign-position-level', body });
      state.positionLevelId = body.positionLevelId;
      state.version += 1;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          id: positionId,
          code: 'parity-pos',
          name: '对等职位',
          unitId: state.unitId,
          unitCode: state.unitId ? 'parity-unit' : null,
          unitName: state.unitId ? '对等机构' : null,
          positionLevelId: state.positionLevelId,
          positionLevelCode: state.positionLevelId ? 'senior' : null,
          positionLevelName: state.positionLevelId ? '高级' : null,
          displayOrder: 10,
          isActive: true,
          createdAtUtc: '2026-07-25T00:00:00Z',
          updatedAtUtc: '2026-07-25T00:45:00Z',
          version: state.version
        })
      });
    }
  );
  await page.route(`**/api/v1/organization/positions/${positionId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    state.version += 1;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: positionId,
        code: 'parity-pos',
        name: '对等职位',
        unitId: state.unitId,
        unitCode: state.unitId ? 'parity-unit' : null,
        unitName: state.unitId ? '对等机构' : null,
        positionLevelId: state.positionLevelId,
        positionLevelCode: state.positionLevelId ? 'senior' : null,
        positionLevelName: state.positionLevelId ? '高级' : null,
        displayOrder: 10,
        isActive: false,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: '2026-07-25T01:00:00Z',
        version: state.version
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /职位管理/);
  await expect(page.getByRole('heading', { name: '职位管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无租户职位', { exact: true })).toBeVisible();

  const orgPositionsView = routeView(page, clientKind, 'org-positions', '.org-positions-view');
  await orgPositionsView.getByTestId('org-positions-action-create').click();
  const positionEditor = page.getByRole('dialog');
  await positionEditor.getByLabel('职位编码', { exact: true }).fill('parity-pos');
  await positionEditor.getByLabel('显示名称', { exact: true }).fill('对等职位');
  await positionEditor.getByTestId('org-positions-editor-submit').click();
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      code: 'parity-pos',
      name: '对等职位',
      displayOrder: 10
    }
  }]);
  await expect(page.getByText('对等职位', { exact: true }).first()).toBeVisible();

  if (clientKind === 'vue') {
    const positionRow = orgPositionsView.getByRole('row').filter({ hasText: '对等职位' });
    await positionRow.locator('.el-select').first().click();
    await page.getByRole('option', { name: /对等机构/ }).click();
  } else {
    await orgPositionsView.getByLabel('所属机构', { exact: true }).selectOption(unitId);
  }
  await expect.poll(() => operations.some(operation => (
    operation.type === 'assign-unit'
      && operation.body.unitId === unitId
      && operation.body.version === 1
  ))).toBe(true);
  await expect(orgPositionsView.getByRole('row').filter({ hasText: '对等职位' }))
    .toContainText('对等机构');

  if (clientKind === 'vue') {
    const positionRow = orgPositionsView.getByRole('row').filter({ hasText: '对等职位' });
    await positionRow.locator('.el-select').nth(1).click();
    await page.getByRole('option', { name: /高级/ }).click();
  } else {
    await orgPositionsView.getByLabel('所属职级', { exact: true })
      .selectOption(positionLevelId);
  }
  await expect.poll(() => operations.some(operation => (
    operation.type === 'assign-position-level'
      && operation.body.positionLevelId === positionLevelId
      && operation.body.version === 2
  ))).toBe(true);
  await expect(orgPositionsView.getByRole('row').filter({ hasText: '对等职位' }))
    .toContainText('高级');

  await page.getByRole('button', { name: '禁用' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '禁用', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已禁用', { exact: true }).first()).toBeVisible();
});

test('职级列表与创建在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page, { initialTenantId: tenantId });
  const operations = [];
  let hasLevel = false;
  const level = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bfc05',
    code: 'senior',
    name: '高级',
    displayOrder: 10,
    isActive: true,
    createdAtUtc: '2026-07-29T00:00:00Z',
    updatedAtUtc: null,
    version: 1
  };

  await page.route(
    '**/api/v1/organization/position-levels?*',
    route => route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        items: hasLevel ? [level] : [],
        page: 1,
        pageSize: 20,
        total: hasLevel ? 1 : 0
      })
    })
  );
  await page.route('**/api/v1/organization/position-levels', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push(route.request().postDataJSON());
    hasLevel = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify(level)
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /职级管理/);
  await expect(page.getByRole('heading', { name: '职级管理', exact: true })).toBeVisible();
  await expect(page.getByText('尚无租户职级', { exact: true })).toBeVisible();

  const view = routeView(
    page,
    clientKind,
    'org-position-levels',
    '.org-position-levels-view'
  );
  await view.getByTestId('org-position-levels-action-create').click();
  const positionLevelEditor = page.getByRole('dialog');
  await positionLevelEditor.getByLabel('职级编码', { exact: true }).fill('senior');
  await positionLevelEditor.getByLabel('显示名称', { exact: true }).fill('高级');
  await positionLevelEditor.getByTestId('org-position-levels-editor-submit').click();
  await expect.poll(() => operations).toEqual([{
    code: 'senior',
    name: '高级',
    displayOrder: 10
  }]);
  await expect(page.getByText('高级', { exact: true }).first()).toBeVisible();
});

test('用户机构隶属列表、分配与取消在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page, { initialTenantId: tenantId });
  const operations = [];
  const assignmentId = '019bc2b1-2a40-7cc3-8992-a80de51bfc01';
  const state = { hasAssignment: false, disabled: false };
  const listBody = () => {
    if (!state.hasAssignment) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: assignmentId,
        userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
        username: 'admin',
        displayName: '系统管理员',
        unitId: '019bc2b1-2a40-7cc3-8992-a80de51bfc03',
        unitCode: 'parity-unit',
        unitName: '对等机构',
        isPrimary: false,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-21T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route(
    '**/api/v1/organization/user-units/assignable-users?page=*&pageSize=100',
    route => {
      const requestedPage = Number(
        new URL(route.request().url()).searchParams.get('page') ?? '1'
      );
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          items: requestedPage === 1
            ? [{
                id: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
                username: 'admin',
                displayName: '系统管理员',
                accountType: 'normal_user',
                isActive: true,
                createdAtUtc: '2026-07-21T00:00:00Z',
                updatedAtUtc: null,
                version: 1
              }]
            : [{
                id: '019bc2b1-2a40-7cc3-8992-a80de51bfc06',
                username: 'operator',
                displayName: '分页操作员',
                accountType: 'normal_user',
                isActive: true,
                createdAtUtc: '2026-07-21T00:00:00Z',
                updatedAtUtc: null,
                version: 1
              }],
          page: requestedPage,
          pageSize: 100,
          total: 101
        })
      });
    }
  );
  await page.route('**/api/v1/organization/units?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: '019bc2b1-2a40-7cc3-8992-a80de51bfc03',
        parentId: null,
        code: 'parity-unit',
        name: '对等机构',
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    })
  }));
  await page.route('**/api/v1/organization/user-units?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/organization/user-units', async route => {
    if (route.request().method() !== 'POST') {
      await route.fallback();
      return;
    }
    operations.push({ type: 'create', body: route.request().postDataJSON() });
    state.hasAssignment = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: assignmentId,
        userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
        username: 'admin',
        displayName: '系统管理员',
        unitId: '019bc2b1-2a40-7cc3-8992-a80de51bfc03',
        unitCode: 'parity-unit',
        unitName: '对等机构',
        isPrimary: false,
        isActive: true,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/organization/user-units/${assignmentId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: assignmentId,
        userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
        username: 'admin',
        displayName: '系统管理员',
        unitId: '019bc2b1-2a40-7cc3-8992-a80de51bfc03',
        unitCode: 'parity-unit',
        unitName: '对等机构',
        isPrimary: false,
        isActive: false,
        createdAtUtc: '2026-07-21T00:00:00Z',
        updatedAtUtc: '2026-07-21T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /用户机构隶属/);
  await expect(page.getByRole('heading', { name: '用户机构隶属', exact: true })).toBeVisible();
  await expect(page.getByText('尚无用户机构隶属', { exact: true })).toBeVisible();

  const orgUserUnitsView = routeView(
    page,
    clientKind,
    'org-user-units',
    '.org-user-units-view'
  );
  if (clientKind === 'vue') {
    await orgUserUnitsView.getByTestId('org-user-units-action-create').click();
    const assignmentEditor = page.getByRole('dialog');
    await assignmentEditor.getByTestId('org-user-units-load-more-users').click();
    await assignmentEditor.locator('.el-select').first().click();
    await expect(page.getByRole('option', { name: /分页操作员/ })).toBeVisible();
    await page.getByRole('option', { name: /系统管理员/ }).click();
    await assignmentEditor.locator('.el-select').nth(1).click();
    await page.getByRole('option', { name: /对等机构/ }).click();
  } else {
    await orgUserUnitsView.locator('[data-org-user-units-load-more-users]').click();
    await expect(
      orgUserUnitsView.locator('[data-org-user-units-user] option[value="019bc2b1-2a40-7cc3-8992-a80de51bfc06"]')
    ).toHaveText(/分页操作员/);
    await orgUserUnitsView.locator('[data-org-user-units-user]').selectOption('019bc2b1-2a40-7cc3-8992-a80de51bf295');
    await orgUserUnitsView.locator('[data-org-user-units-unit]').selectOption('019bc2b1-2a40-7cc3-8992-a80de51bfc03');
  }
  if (clientKind === 'vue') {
    await page.getByRole('dialog').getByTestId('org-user-units-editor-submit').click();
  } else {
    await orgUserUnitsView.getByRole('button', { name: '创建隶属' }).click();
  }
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
      unitId: '019bc2b1-2a40-7cc3-8992-a80de51bfc03',
      isPrimary: false
    }
  }]);
  await expect(page.getByText('系统管理员', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '取消隶属' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '取消隶属', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已取消', { exact: true }).first()).toBeVisible();
});

test('用户职位隶属列表、分配与取消在两端保持一致', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await mockAuthenticatedSession(page, { initialTenantId: tenantId });
  const operations = [];
  const assignmentId = '019bc2b1-2a40-7cc3-8992-a80de51bfc02';
  const state = { hasAssignment: false, disabled: false };
  const listBody = () => {
    if (!state.hasAssignment) {
      return JSON.stringify({ items: [], page: 1, pageSize: 20, total: 0 });
    }

    return JSON.stringify({
      items: [{
        id: assignmentId,
        userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
        username: 'admin',
        displayName: '系统管理员',
        positionId: '019bc2b1-2a40-7cc3-8992-a80de51bfc04',
        positionCode: 'parity-pos',
        positionName: '对等职位',
        isPrimary: false,
        isActive: !state.disabled,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: state.disabled ? '2026-07-25T01:00:00Z' : null,
        version: state.disabled ? 2 : 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    });
  };

  await page.route(
    '**/api/v1/organization/user-positions/assignable-users?page=*&pageSize=100',
    route => {
      const requestedPage = Number(
        new URL(route.request().url()).searchParams.get('page') ?? '1'
      );
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          items: requestedPage === 1
            ? [{
                id: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
                username: 'admin',
                displayName: '系统管理员',
                accountType: 'normal_user',
                isActive: true,
                createdAtUtc: '2026-07-25T00:00:00Z',
                updatedAtUtc: null,
                version: 1
              }]
            : [{
                id: '019bc2b1-2a40-7cc3-8992-a80de51bfc06',
                username: 'operator',
                displayName: '分页操作员',
                accountType: 'normal_user',
                isActive: true,
                createdAtUtc: '2026-07-25T00:00:00Z',
                updatedAtUtc: null,
                version: 1
              }],
          page: requestedPage,
          pageSize: 100,
          total: 101
        })
      });
    }
  );
  await page.route('**/api/v1/organization/positions?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      items: [{
        id: '019bc2b1-2a40-7cc3-8992-a80de51bfc04',
        code: 'parity-pos',
        name: '对等职位',
        unitId: null,
        unitCode: null,
        unitName: null,
        positionLevelId: null,
        positionLevelCode: null,
        positionLevelName: null,
        displayOrder: 10,
        isActive: true,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      }],
      page: 1,
      pageSize: 20,
      total: 1
    })
  }));
  await page.route('**/api/v1/organization/user-positions?*', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: listBody()
  }));
  await page.route('**/api/v1/organization/user-positions', async route => {
    if (route.request().method() !== 'POST') {
      await route.continue();
      return;
    }

    const body = JSON.parse(route.request().postData() ?? '{}');
    operations.push({ type: 'create', body });
    state.hasAssignment = true;
    await route.fulfill({
      status: 201,
      contentType: 'application/json',
      body: JSON.stringify({
        id: assignmentId,
        userId: body.userId,
        username: 'admin',
        displayName: '系统管理员',
        positionId: body.positionId,
        positionCode: 'parity-pos',
        positionName: '对等职位',
        isPrimary: body.isPrimary,
        isActive: true,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: null,
        version: 1
      })
    });
  });
  await page.route(`**/api/v1/organization/user-positions/${assignmentId}/disable`, async route => {
    operations.push({ type: 'disable' });
    state.disabled = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        id: assignmentId,
        userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
        username: 'admin',
        displayName: '系统管理员',
        positionId: '019bc2b1-2a40-7cc3-8992-a80de51bfc04',
        positionCode: 'parity-pos',
        positionName: '对等职位',
        isPrimary: false,
        isActive: false,
        createdAtUtc: '2026-07-25T00:00:00Z',
        updatedAtUtc: '2026-07-25T01:00:00Z',
        version: 2
      })
    });
  });

  await page.goto('/');
  await openNavigationLink(page, /用户职位隶属/);
  await expect(page.getByRole('heading', { name: '用户职位隶属', exact: true })).toBeVisible();
  await expect(page.getByText('尚无用户职位隶属', { exact: true })).toBeVisible();

  const orgUserPositionsView = routeView(
    page,
    clientKind,
    'org-user-positions',
    '.org-user-positions-view'
  );
  if (clientKind === 'vue') {
    await orgUserPositionsView.getByTestId('org-user-positions-action-create').click();
    const assignmentEditor = page.getByRole('dialog');
    await assignmentEditor.getByTestId('org-user-positions-load-more-users').click();
    await assignmentEditor.locator('.el-select').first().click();
    await expect(page.getByRole('option', { name: /分页操作员/ })).toBeVisible();
    await page.getByRole('option', { name: /系统管理员/ }).click();
    await assignmentEditor.locator('.el-select').nth(1).click();
    await page.getByRole('option', { name: /对等职位/ }).click();
  } else {
    await orgUserPositionsView.locator('[data-org-user-positions-load-more-users]').click();
    await expect(
      orgUserPositionsView.locator(
        '[data-org-user-positions-user] option[value="019bc2b1-2a40-7cc3-8992-a80de51bfc06"]'
      )
    ).toHaveText(/分页操作员/);
    await orgUserPositionsView.locator('[data-org-user-positions-user]').selectOption('019bc2b1-2a40-7cc3-8992-a80de51bf295');
    await orgUserPositionsView.locator('[data-org-user-positions-position]')
      .selectOption('019bc2b1-2a40-7cc3-8992-a80de51bfc04');
  }
  if (clientKind === 'vue') {
    await page.getByRole('dialog').getByTestId('org-user-positions-editor-submit').click();
  } else {
    await orgUserPositionsView.getByRole('button', { name: '创建隶属' }).click();
  }
  await expect.poll(() => operations.filter(operation => operation.type === 'create')).toEqual([{
    type: 'create',
    body: {
      userId: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
      positionId: '019bc2b1-2a40-7cc3-8992-a80de51bfc04',
      isPrimary: false
    }
  }]);
  await expect(page.getByText('系统管理员', { exact: true }).first()).toBeVisible();

  await page.getByRole('button', { name: '取消隶属' }).first().click();
  if (clientKind === 'vue') {
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.getByRole('dialog').getByRole('button', { name: '取消隶属', exact: true })
      .evaluate(button => button.click());
  } else {
    await page.locator('.layui-layer-btn0').click();
  }
  await expect.poll(() => operations.some(operation => operation.type === 'disable')).toBe(true);
  await expect(page.getByText('已取消', { exact: true }).first()).toBeVisible();
});

test('进入租户、刷新恢复并返回 Host 的闭环等价', async ({ page }) => {
  const state = await mockAuthenticatedSession(page, { mutableContext: true });
  await page.goto('/');
  await openNavigationLink(page, /租户上下文/);

  await clickEnterTenant(page);
  await expect.poll(() => state.tenantId).toBe(tenantId);
  await page.getByRole('button', { name: '系统管理员' }).click();
  await expect(page.getByTestId('shell-tenant-select')).toContainText('Acme Corporation');
  await page.keyboard.press('Escape');

  await page.reload();
  await page.getByRole('button', { name: '系统管理员' }).click();
  await expect(page.getByTestId('shell-tenant-select')).toContainText('Acme Corporation');
  await page.keyboard.press('Escape');
  await openNavigationLink(page, /租户上下文/);
  await page.getByTestId('return-host').evaluate(button => button.click());

  await expect.poll(() => state.tenantId).toBeNull();
  await expect(page.getByText('Full.NET Host', { exact: true }).first())
    .toBeVisible();
});

test('403 状态页在两套管理端保持相同关键语义', async ({ page }) => {
  await mockAuthenticatedSession(page);
  await page.goto('/#/403');

  await expect(page.getByText('403', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: '没有访问权限' })).toBeVisible();
});

test('ProblemDetails 错误码和 TraceId 在两套管理端一致呈现', async ({ page }) => {
  await mockAuthenticatedSession(page, { probeDenied: true });
  await page.goto('/');
  await page.getByTestId('load-current-user').click();

  await expect(page.getByTestId('error-code'))
    .toHaveText('authorization.permission_denied');
  await expect(page.getByTestId('trace-id')).toHaveText('trace-admin-parity');
});

test('未知组件键拒绝整个授权快照', async ({ page }) => {
  await mockAuthenticatedSession(page, { unknownComponent: true });
  await page.goto('/');

  await expect(page.getByRole('heading', { name: '管理员登录' })).toBeVisible();
  await expect(page.getByRole('navigation', { name: '主导航' })).toBeHidden();
});

test('刷新失败后可登录、进入动态控制台并安全退出', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  await page.route('**/api/v1/auth/refresh', route => route.fulfill({
    status: 401,
    contentType: 'application/problem+json',
    body: JSON.stringify({
      status: 401,
      code: 'identity.refresh_missing',
      title: '刷新会话不存在'
    })
  }));
  await page.route('**/api/v1/auth/login', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify(tokenResponse())
  }));
  await page.route('**/api/v1/auth/logout', route => route.fulfill({ status: 204 }));
  await page.route('**/api/v1/me', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify(currentUserResponse())
  }));
  await mockSnapshotEndpoints(page);

  const layoutRequests = [];
  page.on('request', request => {
    if (/(?:OverviewView|ArtAdminShell)(?:-|\.vue)/u.test(new URL(request.url()).pathname)) {
      layoutRequests.push(request.url());
    }
  });
  await page.goto('/');
  await expect(page.getByRole('heading', { name: '管理员登录' })).toBeVisible();
  expect(layoutRequests).toEqual([]);
  await page.getByLabel('账号', { exact: true }).fill('admin');
  await page.getByLabel('密码', { exact: true }).fill('FullNet!2026Secure');
  await page.getByRole('button', { name: '进入控制台' }).click();

  await expect(page.getByRole('navigation', { name: '主导航' })).toBeVisible();
  await expect(page.getByRole('link', { name: /租户上下文/ })).toBeVisible();
  await expect.poll(() => layoutRequests.some(url => url.includes('OverviewView'))).toBe(true);
  await expect.poll(() => layoutRequests.some(url => url.includes('ArtAdminShell'))).toBe(true);
  await testInfo.attach('authenticated-layout-request-waterfall', {
    body: JSON.stringify(layoutRequests, null, 2), contentType: 'application/json'
  });
  if (clientKind === 'vue') {
    await expect(page.getByRole('button', { name: '系统管理员' })).toBeVisible();
    await page.getByRole('button', { name: '系统管理员' }).click();
    await page.getByRole('button', { name: '退出登录' }).click();
  } else {
    await expect(page.locator('[data-current-user]')).toHaveText('系统管理员');
    await page.locator('[data-session-logout]').click();
  }
  await expect(page.getByRole('heading', { name: '管理员登录' })).toBeVisible();
});

test('工作流表单编辑器加载草稿后显示 VForm3 字段', async ({ page }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', 'VForm3 仅在 Vue 管理端交付');
  await mockAuthenticatedSession(page);
  const draft = {
    schemaVersion: 1,
    adapterVersion: 1,
    sections: [{
      sectionKey: 'main',
      fields: [{
        fieldKey: 'amount_e2e',
        fieldTypeKey: 'money',
        required: true,
        constraints: { scale: 2 }
      }]
    }]
  };
  const form = {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bfd01',
    formKey: 'purchase.request',
    draft,
    draftRevision: 2,
    latestPublishedVersionId: null,
    statusKey: 'active',
    version: 1,
    createdAtUtc: '2026-09-04T00:00:00Z',
    updatedAtUtc: null
  };
  let savedDraftRequest;
  const design = { widgetList: [{ id: 'amount_e2e', type: 'input', formItemFlag: true, options: { name: 'amount_e2e', label: '原始标题', required: true, placeholder: '保持配置' } }], formConfig: { jsonVersion: 3, labelWidth: 180 } };
  await page.route('**/api/v1/workflow/forms/019bc2b1-2a40-7cc3-8992-a80de51bfd01/design-asset', route => {
    if (route.request().method() === 'PUT') savedDraftRequest = route.request().postDataJSON();
    return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ formId: form.id, draftRevision: savedDraftRequest ? 3 : 2, sourceCommit: 'c67479e496bab56a93a3dff168a4f529d8293c67', formatVersion: 3, designerJson: savedDraftRequest?.designerJson ?? design, contentHash: 'a'.repeat(64) }) });
  });
  await page.route('**/api/v1/workflow/forms/019bc2b1-2a40-7cc3-8992-a80de51bfd01', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify(form)
  }));
  await page.route('**/api/v1/workflow/forms', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify([form])
  }));

  await page.goto('/');
  await openNavigationLink(page, /工作流表单/);
  const view = page.locator('.workflow-forms');
  await view.getByTestId('workflow-form-edit').click();
  const designer = view.getByTestId('vform3-workflow-designer');
  await expect(designer).toBeVisible();
  await expect(designer.frameLocator('iframe').getByText('原始标题', { exact: true }).first()).toBeVisible();
  await view.getByTestId('workflow-form-save').click();
  await expect.poll(() => savedDraftRequest).toBeTruthy();
  expect(savedDraftRequest.expectedRevision).toBe(2);
  expect(savedDraftRequest.designerJson.widgetList).toEqual(design.widgetList);
  expect(savedDraftRequest.designerJson.formConfig.labelWidth).toBe(180);
  await expect(view.getByRole('dialog').getByText('Revision 3', { exact: true })).toBeVisible();
});

test('VForm 3 待办抽屉：原版输入、必需意见与手写签名实际提交', async ({ page }) => {
  await mockAuthenticatedSession(page);
  const user = currentUserResponse(null); user.permissions.push('workflow.todos.read', 'workflow.todos.approve', 'workflow.todos.reject', 'workflow.todos.sign');
  await page.route('**/api/v1/me', route => route.fulfill({ json: user }));
  const navigation = navigationResponse(); navigation.push({ id: 'workflow-todos', parentId: null, routeName: 'workflow-todos', path: '/workflow/todos', componentKey: 'workflow-todos', title: '我的待办', caption: '办理', icon: 'list', order: 81, requiredPermission: 'workflow.todos.read', children: [] });
  await page.route('**/api/v1/navigation', route => route.fulfill({ json: navigation }));
  const id = '019bc2b1-2a40-7cc3-8992-a80de51bfd02';
  const { readFile } = await import('node:fs/promises');
  const release = JSON.parse(await readFile(new URL('../../../../contracts/workflow/vform3-runtime-release.json', import.meta.url), 'utf8'));
  const todo = { id, instanceId: id, stepId: id, statusKey: 'active', arrivedAtUtc: '2026-10-24T00:00:00Z', completedAtUtc: null,
    resultActionKey: null, revision: 1, businessTitle: '原版办理', businessType: 'vform', businessId: '1', instanceStatusKey: 'active', definitionKey: 'vform', nodeKey: 'approve' };
  const requests = [];
  const signatureUploads = [];
  await page.route(`**/api/v1/workflow/todos/${id}/signature-uploads?expectedRevision=1`, route => {
    signatureUploads.push(route.request().postDataBuffer());
    return route.fulfill({ json: { fileId: id, sizeBytes: 1024, contentHash: 'b'.repeat(64) } });
  });
  await page.route('**/api/v1/workflow/todos/mine?*', route => route.fulfill({ json: { items: requests.length ? [] : [todo], page: 1, pageSize: 20, total: requests.length ? 0 : 1 } }));
  await page.route(`**/api/v1/workflow/todos/${id}/runtime`, route => route.fulfill({ json: {
    ...todo, assigneeUserId: user.id, formVersionId: id, formSchemaHash: 'a'.repeat(64),
    allowedActions: ['approve'], signRequired: true, commentRequired: true,
    formSchema: { schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields: [{ fieldKey: 'title', fieldTypeKey: 'text', required: true, constraints: {} }] }] },
    submission: { title: '办理初值' }, fieldPolicies: { title: 'required' }, submissionRevision: 1, approvalModeKey: 'single', requiredApprovalCount: 1, approvedCount: 0, rejectedCount: 0, pendingCount: 1,
    webRenderJson: { widgetList: [{ id: 'title', type: 'input', formItemFlag: true, options: { name: 'title', label: '原样申请标题', required: true } }], formConfig: { jsonVersion: 3 },
      fullNetRuntime: { bindingVersion: 1, rendererHash: release.contentHash, bindings: [{ fieldKey: 'title', componentId: 'title', codec: 'string' }] } }
  } }));
  await page.route(`**/api/v1/workflow/todos/${id}/approve`, route => {
    requests.push(route.request().postDataJSON());
    return route.fulfill({ json: { id, definitionVersionId: id, formVersionId: id, businessTitle: '原版办理', businessType: 'vform', businessId: '1', statusKey: 'completed', revision: 2, activeTodoId: null, startedAtUtc: '2026-10-24T00:00:00Z' } });
  });
  await page.goto('/#/workflow/todos');
  const view = page.locator('.workflow-todos'); await view.getByTestId('workflow-todo-open').click();
  const input = view.frameLocator('iframe').getByRole('textbox', { name: '原样申请标题' });
  await expect(input).toHaveValue('办理初值'); await input.fill('原版实际点击'); await input.blur();
  await expect(view.getByTestId('workflow-todo-reject')).toHaveCount(0);
  await expect(view.getByTestId('workflow-todo-approve')).toBeDisabled();
  await view.getByTestId('workflow-todo-comment').fill('确认本次签署');
  await expect(view.getByTestId('workflow-todo-approve')).toBeDisabled();
  const canvas = view.getByLabel('签名画布'); await canvas.scrollIntoViewIfNeeded();
  const box = await canvas.boundingBox(); expect(box).toBeTruthy();
  await page.mouse.move(box.x + 25, box.y + 30); await page.mouse.down();
  await page.mouse.move(box.x + 120, box.y + 80, { steps: 12 }); await page.mouse.up();
  await view.getByRole('button', { name: '保存本次签名', exact: true }).click();
  await expect(view.getByText('签名已采集，将与本次办理一同提交。', { exact: true })).toBeVisible();
  expect(signatureUploads).toHaveLength(1);
  expect(signatureUploads[0].includes(Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]))).toBe(true);
  await view.getByTestId('workflow-todo-approve').click();
  await expect.poll(() => requests, { timeout: 5000 }).toHaveLength(1);
  expect(requests[0].fieldPatch).toEqual({ title: '原版实际点击' });
  expect(requests[0].expectedFormRevision).toBe(1);
  expect(requests[0].signatureFileId).toBe(id);
  expect(requests[0].comment).toBe('确认本次签署');
});

test('动态路由：真实设计器保存有界目标引用并回显', async ({ page }) => {
  await mockAuthenticatedSession(page);
  const user = currentUserResponse(); user.permissions.push('workflow.definitions.read', 'workflow.definitions.update', 'workflow.forms.read');
  await page.route('**/api/v1/me', route => route.fulfill({ json: user }));
  const navigation = navigationResponse(); navigation.push({ id: 'workflow-definitions', parentId: null, routeName: 'workflow-definitions', path: '/workflow/definitions', componentKey: 'workflow-definitions', title: '流程定义', caption: '工作流定义', icon: 'list', order: 81, requiredPermission: 'workflow.definitions.read', children: [] });
  await page.route('**/api/v1/navigation', route => route.fulfill({ json: navigation }));
  const id = '019bc2b1-2a40-7cc3-8992-a80de51bfe40'; const form = '019bc2b1-2a40-7cc3-8992-a80de51bfe41'; const now = '2026-10-27T00:00:00Z';
  const schema = { schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields: [{ fieldKey: 'amount', fieldTypeKey: 'integer', required: false, constraints: {} }] }] };
  const metadata = { draftRevision: 1, version: 1, statusKey: 'active', businessTitleTemplate: null, createdAtUtc: now, updatedAtUtc: null };
  const node = (nodeKey, nodeTypeKey, config) => ({ nodeKey, nodeTypeKey, nodeSchemaVersion: 1, config });
  let definition = { ...metadata, id, definitionKey: 'bounded-route', latestPublishedVersionId: null, draft: { schemaVersion: 1, workflowKindKey: 'automation', nodes: [
    node('start', 'start', { nextNodeKeys: ['review'] }), node('review', 'control.empty', { nodeName: '原有目标', nextNodeKeys: ['route'] }),
    node('route', 'control.route', { nodeName: '有界路由', nextNodeKeys: ['end'], routePolicy: { modeKey: 'rules', targets: [{ targetKey: 'retry', nodeKey: 'review', regionKey: 'review-round', maximumIterations: 3, condition: { fieldKey: 'amount', operator: 'greaterThan', value: 0 } }] } }), node('end', 'end', {})] } };
  await page.route('**/api/v1/workflow/forms', route => route.fulfill({ json: [{ ...metadata, id: form, formKey: 'route-form', latestPublishedVersionId: form, draft: schema }] }));
  await page.route(`**/api/v1/workflow/form-versions/${form}`, route => route.fulfill({ json: { id: form, formDefinitionId: form, versionNumber: 1, schemaVersion: 1, adapterVersion: 1, componentCatalogVersion: 1, formSchemaJson: JSON.stringify(schema), webRenderSchemaJson: '{}', contentHash: 'a'.repeat(64), publishedById: user.id, publishedAtUtc: now } }));
  await page.route('**/api/v1/workflow/definitions', route => route.fulfill({ json: [definition] }));
  await page.route(`**/api/v1/workflow/definitions/${id}`, route => route.fulfill({ json: definition }));
  const saved = [];
  await page.route(`**/api/v1/workflow/definitions/${id}/draft`, route => { const body = route.request().postDataJSON(); saved.push(body); definition = { ...definition, draftRevision: definition.draftRevision + 1, draft: body.draft }; return route.fulfill({ json: definition }); });
  await page.route('**/api/v1/workflow/definitions/node-type-catalog', route => route.fulfill({ json: { catalogVersion: 29, definitionSchemaVersion: 1, nodeTypes: ['start', 'control.empty', 'control.route', 'end'].map(nodeTypeKey => ({ nodeTypeKey, nodeSchemaVersion: 1, designable: true, publishable: true, executable: true, supportsFieldPolicies: false })) } }));
  await page.goto('/'); await openNavigationLink(page, /工作流定义/); await page.getByTestId('workflow-definition-edit').click();
  const designer = page.getByTestId('workflow-vue3-designer'); await designer.locator('.node-wrap-box').filter({ hasText: '有界路由' }).click();
  const drawer = page.getByRole('dialog', { name: '动态路由', exact: true });
  await expect(drawer.locator('.route-target')).toHaveCount(1);
  await drawer.locator('.el-input-number input').fill('2'); await drawer.locator('.el-input-number input').press('Tab');
  await drawer.getByTestId('workflow-save-route').click(); await page.getByTestId('workflow-definition-save').click();
  await expect.poll(() => saved.length).toBe(1);
  const route = saved[0].draft.nodes.find(node => node.nodeKey === 'route'); expect(route.config.routePolicy.targets[0]).toMatchObject({ nodeKey: 'review', maximumIterations: 2 });
  expect(saved[0].draft.nodes.filter(node => node.nodeKey === 'review')).toHaveLength(1);
  await page.getByTestId('workflow-definition-close-editor').click(); await page.getByTestId('workflow-definition-edit').click();
  await designer.locator('.node-wrap-box').filter({ hasText: '有界路由' }).click();
  await expect(drawer.locator('.el-input-number input')).toHaveValue('2'); await expect(drawer.locator('.route-target')).toHaveCount(1);
});

test('动态路由：执行轨迹进入精确授权恢复并显示唯一后继', async ({ page }) => {
  await mockAuthenticatedSession(page);
  const user = currentUserResponse(); user.permissions.push('workflow.instances.read', 'workflow.routes.read', 'workflow.routes.reconcile');
  await page.route('**/api/v1/me', route => route.fulfill({ json: user }));
  const navigation = navigationResponse(); navigation.push({ id: 'workflow-instances', parentId: null, routeName: 'workflow-instances', path: '/workflow/instances', componentKey: 'workflow-instances', title: '流程实例', caption: '工作流实例', icon: 'list', order: 82, requiredPermission: 'workflow.instances.read', children: [] });
  await page.route('**/api/v1/navigation', route => route.fulfill({ json: navigation }));
  const id = '019bc2b1-2a40-7cc3-8992-a80de51bfe50'; const routeId = '019bc2b1-2a40-7cc3-8992-a80de51bfe51'; const workId = '019bc2b1-2a40-7cc3-8992-a80de51bfe52'; const now = '2026-10-27T00:00:00Z';
  const requests = [];
  await page.route('**/api/v1/workflow/instances/mine?*', route => route.fulfill({ json: { items: [], page: 1, pageSize: 20, total: 0 } }));
  await page.route(`**/api/v1/workflow/instances/${id}`, route => route.fulfill({ json: { id, definitionVersionId: id, formVersionId: id, businessType: 'route.test', businessId: 'browser', businessTitle: '路由恢复', statusKey: requests.length ? 'active' : 'suspended', revision: requests.length ? 10 : 9, activeTodoId: null, startedAtUtc: now } }));
  await page.route(`**/api/v1/workflow/instances/${id}/execution-logs`, route => route.fulfill({ json: [{ id: routeId, instanceId: id, stepId: routeId, transitionKey: 'node.control.route.decision_unknown', fromStatusKey: 'active', toStatusKey: 'suspended', createdAtUtc: now }] }));
  await page.route(`**/api/v1/workflow/instances/${id}/routes/${routeId}`, route => route.fulfill({ json: { id: routeId, instanceId: id, nodeKey: 'route', statusKey: requests.length ? 'applied' : 'decision_unknown', revision: requests.length ? 4 : 1, instanceStatusKey: requests.length ? 'active' : 'suspended', instanceRevision: requests.length ? 10 : 9, sourceExecutionEpochId: id, targetExecutionEpochId: requests.length ? id : null, selectedTargetKey: null, nextNodeKey: requests.length ? 'end' : null, continuationWorkId: requests.length ? workId : null, normalNextNodeKey: 'end', targets: [{ targetKey: 'retry', nodeKey: 'review', regionKey: 'review-round', reenters: true, maximumIterations: 3 }], createdAtUtc: now, appliedAtUtc: requests.length ? now : null } }));
  await page.route(`**/api/v1/workflow/instances/${id}/routes/${routeId}/reconcile`, route => { requests.push(route.request().postDataJSON()); return route.fulfill({ json: { routeId, continuationWorkId: workId, executionEpochId: id, nextNodeKey: 'end' } }); });
  await page.goto('/#/workflow/instances'); const view = page.locator('.workflow-instances');
  await view.getByTestId('workflow-instance-id').fill(id); await view.getByTestId('workflow-instance-search').click();
  await view.getByRole('button', { name: '路由决策', exact: true }).click();
  const panel = view.locator('.route-panel'); await expect(panel.getByText('选择未知，需要人工恢复', { exact: false })).toBeVisible();
  await panel.getByRole('textbox', { name: '处理原因', exact: true }).fill('核对固定输入后采用正常出口');
  await panel.getByTestId('workflow-resolve-route').click(); await expect.poll(() => requests.length).toBe(1);
  expect(requests[0]).toMatchObject({ expectedInstanceRevision: 9, expectedRevision: 1, selectedTargetKey: null, reason: '核对固定输入后采用正常出口' });
  expect(Object.keys(requests[0]).sort()).toEqual(['expectedInstanceRevision', 'expectedRevision', 'idempotencyKey', 'reason', 'selectedTargetKey']);
  await expect(panel.getByText(workId, { exact: true })).toBeVisible();
});

test('子流程：真实设计器固定版本、字段映射、多实例、发起人和超时保存回显', async ({ page }) => {
  await mockAuthenticatedSession(page);
  const user = currentUserResponse(); user.permissions.push('workflow.definitions.read', 'workflow.definitions.update', 'workflow.definitions.publish', 'workflow.forms.read');
  await page.route('**/api/v1/me', route => route.fulfill({ json: user }));
  const navigation = navigationResponse(); navigation.push({ id: 'workflow-definitions', parentId: null, routeName: 'workflow-definitions', path: '/workflow/definitions', componentKey: 'workflow-definitions', title: '流程定义', caption: '工作流定义', icon: 'list', order: 81, requiredPermission: 'workflow.definitions.read', children: [] });
  await page.route('**/api/v1/navigation', route => route.fulfill({ json: navigation }));
  const parentId = '019bc2b1-2a40-7cc3-8992-a80de51bfd40'; const childId = '019bc2b1-2a40-7cc3-8992-a80de51bfd41';
  const versionId = '019bc2b1-2a40-7cc3-8992-a80de51bfd42'; const parentFormId = '019bc2b1-2a40-7cc3-8992-a80de51bfd43'; const childFormId = '019bc2b1-2a40-7cc3-8992-a80de51bfd44';
  const actorId = '019bc2b1-2a40-7cc3-8992-a80de51bfd45'; const now = '2026-10-26T00:00:00Z';
  await page.route('**/api/v1/workflow/definitions/recipient-candidates**', route => route.fulfill({ json: {
    items: [{ id: actorId, username: 'child-starter', displayName: '委托发起人' }], page: 1, pageSize: 50, total: 1
  } }));
  const node = (nodeKey, nodeTypeKey, config) => ({ nodeKey, nodeTypeKey, nodeSchemaVersion: 1, config });
  const schema = names => ({ schemaVersion: 1, adapterVersion: 1, sections: [{ sectionKey: 'main', fields: names.map(fieldKey => ({ fieldKey, fieldTypeKey: 'text', required: false, constraints: {} })) }] });
  const parentSchema = schema(['title', 'result']); const childSchema = schema(['subject', 'answer']);
  parentSchema.sections[0].fields.push({ fieldKey: 'starters', fieldTypeKey: 'checkbox', required: false, constraints: { options: [actorId] } });
  const detail = { maxRows: 4, columns: [{ columnKey: 'label', fieldTypeKey: 'text', required: true, constraints: {} }] };
  parentSchema.sections[0].fields.push({ fieldKey: 'documents', fieldTypeKey: 'attachment', required: false, constraints: { maxCount: 2, maxSizeBytes: 1024, allowedExtensions: ['png'] } }, { fieldKey: 'rows', fieldTypeKey: 'subtable', required: false, constraints: detail });
  childSchema.sections[0].fields.push({ fieldKey: 'evidence', fieldTypeKey: 'attachment', required: false, constraints: { maxCount: 2, maxSizeBytes: 1024, allowedExtensions: ['png'] } }, { fieldKey: 'childRows', fieldTypeKey: 'subtable', required: false, constraints: detail });
  const formVersion = (id, value) => ({ id, formDefinitionId: id, versionNumber: 1, schemaVersion: 1, adapterVersion: 1, componentCatalogVersion: 1, formSchemaJson: JSON.stringify(value), webRenderSchemaJson: JSON.stringify(value), contentHash: 'a'.repeat(64), publishedById: actorId, publishedAtUtc: now });
  const configuration = { subprocessPolicy: { definitionVersionId: versionId, inputFields: { subject: 'title' }, outputFields: { result: 'answer' } }, fieldPolicies: { title: 'readOnly', result: 'editable' } };
  const childDraft = { schemaVersion: 1, workflowKindKey: 'automation', nodes: [node('start', 'start', { nextNodeKeys: ['end'] }), node('end', 'end', {})] };
  const metadata = { draftRevision: 1, version: 1, statusKey: 'active', businessTitleTemplate: null, createdAtUtc: now, updatedAtUtc: null };
  let parent = { ...metadata, id: parentId, definitionKey: 'parent', latestPublishedVersionId: null, draft: { schemaVersion: 1, workflowKindKey: 'automation', nodes: [node('start', 'start', { nextNodeKeys: ['child'] }), node('child', 'process.subprocess', { nodeName: '固定子流程', nextNodeKeys: ['end'], ...configuration }), node('end', 'end', {})] } };
  const child = { ...metadata, id: childId, definitionKey: 'child', latestPublishedVersionId: versionId, draft: childDraft };
  const childVersion = { id: versionId, definitionId: childId, formVersionId: childFormId, versionNumber: 1, schemaVersion: 1, canonicalJson: JSON.stringify(childDraft), contentHash: 'b'.repeat(64), businessTitleTemplate: null, publishedById: actorId, publishedAtUtc: now };
  await page.route('**/api/v1/workflow/forms', route => route.fulfill({ json: [{ ...metadata, id: parentFormId, formKey: 'parent', latestPublishedVersionId: parentFormId, draft: parentSchema }] }));
  await page.route(`**/api/v1/workflow/form-versions/${parentFormId}`, route => route.fulfill({ json: formVersion(parentFormId, parentSchema) }));
  await page.route(`**/api/v1/workflow/form-versions/${childFormId}`, route => route.fulfill({ json: formVersion(childFormId, childSchema) }));
  await page.route('**/api/v1/workflow/definitions', route => route.fulfill({ json: [parent, child] }));
  await page.route(`**/api/v1/workflow/definitions/${parentId}`, route => route.fulfill({ json: parent }));
  await page.route(`**/api/v1/workflow/definitions/${childId}/versions`, route => route.fulfill({ json: [childVersion] }));
  await page.route(`**/api/v1/workflow/definition-versions/${versionId}`, route => route.fulfill({ json: childVersion }));
  const saved = [];
  await page.route(`**/api/v1/workflow/definitions/${parentId}/draft`, route => { const body = route.request().postDataJSON(); saved.push(body); parent = { ...parent, draftRevision: parent.draftRevision + 1, draft: body.draft }; return route.fulfill({ json: parent }); });
  await page.route('**/api/v1/workflow/definitions/node-type-catalog', route => route.fulfill({ json: { catalogVersion: 28, definitionSchemaVersion: 1, nodeTypes: ['start', 'process.subprocess', 'end'].map(nodeTypeKey => ({ nodeTypeKey, nodeSchemaVersion: 1, designable: true, publishable: true, executable: true, supportsFieldPolicies: nodeTypeKey === 'process.subprocess' })) } }));
  await page.goto('/'); await openNavigationLink(page, /工作流定义/); await page.getByTestId('workflow-definition-edit').first().click();
  const designer = page.getByTestId('workflow-vue3-designer'); await designer.locator('.node-wrap-box').filter({ hasText: '固定子流程' }).click();
  const drawer = page.getByRole('dialog', { name: '子流程', exact: true }); await expect(drawer.getByRole('combobox', { name: '固定发布版本', exact: true })).toBeVisible();
  await drawer.getByRole('combobox', { name: '回填父流程 result', exact: true }).press('ArrowDown'); await page.getByRole('option', { name: 'subject', exact: true }).click();
  await drawer.getByRole('combobox', { name: '传入子流程 evidence', exact: true }).press('ArrowDown'); await page.getByRole('option', { name: 'documents', exact: true }).click();
  await drawer.getByRole('combobox', { name: '回填父流程 rows', exact: true }).press('ArrowDown'); await page.getByRole('option', { name: 'childRows', exact: true }).click();
  await drawer.getByTestId('subprocess-multi-mode').click(); await page.getByRole('option', { name: '并行多实例', exact: true }).click();
  await drawer.getByTestId('subprocess-multi-count').locator('input').fill('3'); await drawer.getByTestId('subprocess-multi-count').locator('input').press('Tab');
  await drawer.getByTestId('subprocess-multi-percentage').locator('input').fill('67'); await drawer.getByTestId('subprocess-multi-percentage').locator('input').press('Tab');
  await drawer.getByRole('combobox', { name: 'rows 结果归约', exact: true }).press('ArrowDown'); await page.getByRole('option', { name: '按项顺序追加（受字段上限约束）', exact: true }).click();
  await drawer.getByTestId('subprocess-starter-source').click(); await page.getByRole('option', { name: '指定当前作用域用户', exact: true }).click();
  await drawer.getByRole('combobox', { name: '业务发起人', exact: true }).click(); await page.getByRole('option', { name: '委托发起人 (child-starter)', exact: true }).click();
  await drawer.getByTestId('subprocess-starter-result').click(); await page.getByRole('option', { name: 'starters', exact: true }).click();
  await drawer.getByTestId('subprocess-timeout-enabled').click();
  await drawer.getByTestId('subprocess-timeout-minutes').locator('input').fill('7'); await drawer.getByTestId('subprocess-timeout-minutes').locator('input').press('Tab');
  await drawer.getByRole('combobox', { name: '到期处置', exact: true }).press('ArrowDown'); await page.getByRole('option', { name: '跳转指定节点', exact: true }).click();
  await drawer.getByRole('combobox', { name: '超时后继节点', exact: true }).press('ArrowDown'); await page.getByRole('option', { name: 'end', exact: true }).click();
  await drawer.getByTestId('subprocess-save').click(); await page.getByTestId('workflow-definition-save').click(); await expect.poll(() => saved.length).toBe(1);
  expect(saved[0].draft.nodes.find(item => item.nodeKey === 'child').config.subprocessPolicy).toEqual({ ...configuration.subprocessPolicy, inputFields: { subject: 'title', evidence: 'documents' }, outputFields: { result: 'subject', rows: 'childRows' } });
  expect(saved[0].draft.nodes.find(item => item.nodeKey === 'child').config.multiInstancePolicy).toEqual({ modeKey: 'parallel', source: { kindKey: 'fixed_count', count: 3 }, requiredPercentage: 67, emptyModeKey: 'reject', outputReducers: { result: 'first', rows: 'append' } });
  expect(saved[0].draft.nodes.find(item => item.nodeKey === 'child').config.starterPolicy).toEqual({ source: { kindKey: 'specified_user', userId: actorId }, resultFieldKey: 'starters' });
  expect(saved[0].draft.nodes.find(item => item.nodeKey === 'child').config.childTimeoutPolicy).toEqual({ dueAfterMinutes: 7, pauseModeKey: 'freeze', actionKey: 'route', nextNodeKey: 'end' });
  await page.getByTestId('workflow-definition-close-editor').click(); await page.getByTestId('workflow-definition-edit').first().click(); await designer.locator('.node-wrap-box').filter({ hasText: '固定子流程' }).click();
  await expect(drawer.getByTestId('subprocess-output-result')).toContainText('subject');
  await expect(drawer.getByTestId('subprocess-output-rows')).toContainText('childRows');
  await expect(drawer.getByTestId('subprocess-multi-reducer-rows')).toContainText('按项顺序追加（受字段上限约束）');
  await expect(drawer.getByTestId('subprocess-multi-mode')).toContainText('并行多实例');
  await expect(drawer.getByTestId('subprocess-multi-count').locator('input')).toHaveValue('3');
  await expect(drawer.getByTestId('subprocess-multi-percentage').locator('input')).toHaveValue('67');
  await expect(drawer.getByTestId('subprocess-starter-source')).toContainText('指定当前作用域用户');
  await expect(drawer.locator('.starter-editor .el-select').filter({ has: page.getByRole('combobox', { name: '业务发起人', exact: true }) })).toContainText('委托发起人 (child-starter)');
  await expect(drawer.getByTestId('subprocess-starter-result')).toContainText('starters');
  await expect(drawer.getByRole('switch', { name: '子流程超时处置', exact: true })).toBeChecked();
  await expect(drawer.getByTestId('subprocess-timeout-minutes').locator('input')).toHaveValue('7');
  await expect(drawer.locator('.child-timeout .el-select').filter({ has: page.getByRole('combobox', { name: '超时后继节点', exact: true }) })).toContainText('end');
});

test('比例会签：真实设计器保存与重新打开保留百分比和成员', async ({ page }) => {
  await page.route('**/api/v1/workflow/definitions/position-candidates**', route => route.fulfill({ json: { items: [], page: 1, pageSize: 100, total: 0 } }));
  await mockAuthenticatedSession(page);
  const user = currentUserResponse();
  user.permissions.push('workflow.definitions.read', 'workflow.definitions.update');
  await page.route('**/api/v1/me', route => route.fulfill({ json: user }));
  const navigation = navigationResponse();
  navigation.push({ id: 'workflow-definitions', parentId: null, routeName: 'workflow-definitions',
    path: '/workflow/definitions', componentKey: 'workflow-definitions', title: '流程定义',
    caption: '工作流定义', icon: 'list', order: 81, requiredPermission: 'workflow.definitions.read', children: [] });
  await page.route('**/api/v1/navigation', route => route.fulfill({ json: navigation }));
  const members = ['019bc2b1-2a40-7cc3-8992-a80de51bfd21', '019bc2b1-2a40-7cc3-8992-a80de51bfd22', '019bc2b1-2a40-7cc3-8992-a80de51bfd23'];
  await page.route('**/api/v1/workflow/definitions/role-candidates**', route => route.fulfill({ json: {
    items: [], page: 1, pageSize: 100, total: 0
  } }));
  await page.route('**/api/v1/workflow/definitions/organization-unit-candidates**', route => route.fulfill({ json: {
    items: [], page: 1, pageSize: 100, total: 0
  } }));
  await page.route('**/api/v1/workflow/definitions/recipient-candidates**', route => route.fulfill({ json: {
    items: members.map((id, index) => ({ id, username: `member${index}`, displayName: `办理人${index + 1}` })),
    page: 1, pageSize: 100, total: 3
  } }));
  const node = (key, type, config) => ({ nodeKey: key, nodeTypeKey: type, nodeSchemaVersion: 1, config });
  let definition = { id: '019bc2b1-2a40-7cc3-8992-a80de51bfd24', definitionKey: 'approval.percentage',
    draftRevision: 1, version: 1, statusKey: 'active', latestPublishedVersionId: null, businessTitleTemplate: null,
    createdAtUtc: '2026-10-24T00:00:00Z', updatedAtUtc: null, draft: { schemaVersion: 1, nodes: [
      node('start', 'start', { nodeName: '发起人', nextNodeKeys: ['review'] }),
      node('review', 'human.approval', { nodeName: '比例会签', nextNodeKeys: ['end'],
        assigneePolicy: { sources: [{ resolverKindKey: 'specified_users', userIds: [members[0]] }, { resolverKindKey: 'initiator' }] },
        approvalPolicy: { modeKey: 'all', approverUserIds: members } }),
      node('end', 'end', { nextNodeKeys: [] })
    ] } };
  const saved = [];
  await page.route('**/api/v1/workflow/definitions', route => route.fulfill({ json: [definition] }));
  await page.route(`**/api/v1/workflow/definitions/${definition.id}`, route => route.fulfill({ json: definition }));
  await page.route(`**/api/v1/workflow/definitions/${definition.id}/draft`, route => {
    const body = route.request().postDataJSON(); saved.push(body);
    definition = { ...definition, draftRevision: definition.draftRevision + 1, draft: body.draft };
    return route.fulfill({ json: definition });
  });
  await page.route('**/api/v1/workflow/definitions/node-type-catalog', route => route.fulfill({ json: {
    catalogVersion: 3, definitionSchemaVersion: 1, nodeTypes: ['start', 'human.approval', 'end'].map(nodeTypeKey => ({
      nodeTypeKey, nodeSchemaVersion: 1, designable: true, publishable: true, executable: true,
      supportsFieldPolicies: nodeTypeKey === 'human.approval'
    }))
  } }));
  await page.goto('/');
  await openNavigationLink(page, /工作流定义/);
  await page.getByTestId('workflow-definition-edit').click();
  const designer = page.getByTestId('workflow-vue3-designer');
  await designer.locator('.node-wrap-box').filter({ hasText: '比例会签' }).click();
  await page.getByTestId('workflow-assignee-source-1').click();
  await expect(page.getByTestId('workflow-assignee-source-kind')).toContainText('流程发起人');
  await page.getByTestId('workflow-assignee-source-0').click();
  await page.getByTestId('workflow-approval-mode').getByRole('combobox').press('ArrowDown');
  await page.getByRole('option', { name: '按比例会签', exact: true }).click();
  await page.getByTestId('workflow-approval-percentage').locator('input').fill('67');
  await page.getByTestId('workflow-timeout-save').click();
  await page.getByTestId('workflow-definition-save').click();
  await expect.poll(() => saved.length).toBe(1);
  expect(saved[0].draft.nodes.find(item => item.nodeKey === 'review').config.approvalPolicy)
    .toEqual({ modeKey: 'percent', approverUserIds: members, requiredPercentage: 67 });
  expect(saved[0].draft.nodes.find(item => item.nodeKey === 'review').config.assigneePolicy)
    .toEqual({ sources: [{ resolverKindKey: 'specified_users', userIds: [members[0]] }, { resolverKindKey: 'initiator' }] });
  await page.getByTestId('workflow-definition-close-editor').click();
  await page.getByTestId('workflow-definition-edit').click();
  await designer.locator('.node-wrap-box').filter({ hasText: '比例会签' }).click();
  await expect(page.getByTestId('workflow-approval-percentage').locator('input')).toHaveValue('67');
  await page.getByTestId('workflow-assignee-source-1').click();
  await expect(page.getByTestId('workflow-assignee-source-kind')).toContainText('流程发起人');
});

for (const [gatewayType, conditionCount] of [['exclusive', 15], ['parallel', 8], ['inclusive', 8]]) {
  test(`工作流网关整改：${gatewayType} 公共后继保存回显与分支上限`, async ({ page }) => {
    await mockAuthenticatedSession(page);
    const user = currentUserResponse();
    user.permissions.push('workflow.definitions.read', 'workflow.definitions.update');
    await page.route('**/api/v1/me', route => route.fulfill({ json: user }));
    const navigation = navigationResponse();
    navigation.push({
      id: 'workflow-definitions', parentId: null, routeName: 'workflow-definitions',
      path: '/workflow/definitions', componentKey: 'workflow-definitions', title: '流程定义',
      caption: '工作流定义', icon: 'list', order: 81,
      requiredPermission: 'workflow.definitions.read', children: []
    });
    await page.route('**/api/v1/navigation', route => route.fulfill({ json: navigation }));
    const node = (key, type, config) => ({ nodeKey: key, nodeTypeKey: type, nodeSchemaVersion: 1, config });
    const branches = Array.from({ length: conditionCount }, (_, index) => ({
      branchKey: `branch-${index}`, nextNodeKey: `approval-${index}`,
      ...(gatewayType === 'parallel' ? {} : {
        condition: { fieldKey: 'amount', operator: 'greaterThan', value: index }
      })
    }));
    if (gatewayType === 'exclusive') branches[0].condition = { operator: 'and', conditions: [branches[0].condition, { fieldKey: 'amount', operator: 'lessThan', value: 1000 }] };
    const targets = branches.map(branch => branch.nextNodeKey);
    const allTargets = gatewayType === 'parallel' ? targets : [...targets, 'fallback'];
    const nextAfterBranch = gatewayType === 'exclusive' ? 'common' : 'route-join';
    const config = gatewayType === 'exclusive'
      ? { nextNodeKeys: allTargets, branches, defaultNextNodeKey: 'fallback' }
      : { gatewayRoleKey: 'fork', joinNodeKey: 'route-join', branches,
          ...(gatewayType === 'inclusive' ? { defaultNextNodeKey: 'fallback' } : {}) };
    let definition = {
      id: '019bc2b1-2a40-7cc3-8992-a80de51bfd03', definitionKey: 'gateway.regression',
      draftRevision: 1, version: 1, statusKey: 'active', latestPublishedVersionId: null,
      businessTitleTemplate: null, createdAtUtc: '2026-10-24T00:00:00Z', updatedAtUtc: null,
      draft: { schemaVersion: 1, nodes: [
        node('start', 'start', { nodeName: '发起人', nextNodeKeys: ['route'] }),
        node('route', `gateway.${gatewayType}`, { nodeName: '路由', ...config }),
        ...allTargets.map(key => node(key, gatewayType === 'exclusive' && key === targets[0] ? 'control.empty' : 'human.approval', { nodeName: gatewayType === 'exclusive' && key === targets[0] ? '空节点' : key, nextNodeKeys: [nextAfterBranch] })),
        ...(gatewayType === 'exclusive' ? [] : [node('route-join', `gateway.${gatewayType}`, {
          gatewayRoleKey: 'join', forkNodeKey: 'route', nextNodeKeys: ['common']
        })]),
        node('common', 'human.approval', { nodeName: '公共审批', nextNodeKeys: ['end'] }),
        node('end', 'end', { nextNodeKeys: [] })
      ] }
    };
    const saved = [];
    await page.route('**/api/v1/workflow/definitions', route => route.fulfill({ json: [definition] }));
    await page.route(`**/api/v1/workflow/definitions/${definition.id}`, route => route.fulfill({ json: definition }));
    await page.route(`**/api/v1/workflow/definitions/${definition.id}/draft`, route => {
      const body = route.request().postDataJSON();
      saved.push(body);
      definition = { ...definition, draftRevision: definition.draftRevision + 1, draft: body.draft };
      return route.fulfill({ json: definition });
    });
    await page.route('**/api/v1/workflow/definitions/node-type-catalog', route => route.fulfill({ json: {
      catalogVersion: 3, definitionSchemaVersion: 1,
      nodeTypes: ['start', 'human.approval', 'control.empty', 'end', `gateway.${gatewayType}`].map(nodeTypeKey => ({
        nodeTypeKey, nodeSchemaVersion: 1, designable: true, publishable: true, executable: true,
        supportsFieldPolicies: nodeTypeKey === 'human.approval'
      }))
    } }));
    await page.goto('/');
    await openNavigationLink(page, /工作流定义/);
    await page.getByTestId('workflow-definition-edit').click();
    const designer = page.getByTestId('workflow-vue3-designer');
    await expect(designer.locator('.editable-title').filter({ hasText: /^公共审批$/ })).toBeVisible();
    await expect(designer.locator('.add-branch')).toBeDisabled();
    await expect(designer.locator('.copy-branch').first()).toBeDisabled();
    if (gatewayType === 'exclusive') {
      await designer.locator('.condition-node .content').first().click();
      const conditionDrawer = page.getByRole('dialog', { name: '配置分支条件' });
      await expect(conditionDrawer.getByRole('switch', { name: '组合条件与集合判断' })).toBeChecked();
      await conditionDrawer.getByRole('combobox', { name: '条件关系' }).first().press('ArrowDown');
      await page.getByRole('option', { name: '任一满足（OR）', exact: true }).click();
      await conditionDrawer.getByRole('button', { name: '确定', exact: true }).click();
      await designer.locator('.node-wrap-box').filter({ hasText: '公共审批' }).locator('..').getByRole('button', { name: '添加流程节点' }).click();
      await page.getByRole('button', { name: '空节点', exact: true }).click();
      await designer.getByRole('combobox', { name: '流程类别' }).press('ArrowDown');
      await page.getByRole('option', { name: '自动化流程', exact: true }).click();
    }
    await page.getByTestId('workflow-definition-save').click();
    await expect.poll(() => saved.length).toBe(1);
    expect(saved[0].expectedRevision).toBe(1);
    if (gatewayType === 'exclusive') {
      expect(saved[0].draft.workflowKindKey).toBe('automation');
      expect(saved[0].draft.nodes.find(item => item.nodeKey === 'route').config.branches[0].condition.operator).toBe('or');
      expect(saved[0].draft.nodes.filter(item => item.nodeTypeKey === 'control.empty')).toHaveLength(2);
    }
    for (const target of allTargets) {
      expect(saved[0].draft.nodes.find(item => item.nodeKey === target).config.nextNodeKeys).toEqual([nextAfterBranch]);
    }
    await page.getByTestId('workflow-definition-close-editor').click();
    await page.getByTestId('workflow-definition-edit').click();
    await expect(designer.locator('.editable-title').filter({ hasText: /^公共审批$/ })).toBeVisible();
    await expect(designer.locator('.add-branch')).toBeDisabled();
  });
}

async function mockAuthenticatedSession(page, options = {}) {
  const state = { tenantId: options.initialTenantId ?? null };
  let meCalls = 0;
  await mockAuthenticatedRefresh(page, route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify(tokenResponse(
      state.tenantId ? 'tenant-refresh-token' : 'host-refresh-token'
    ))
  }));
  await page.route('**/api/v1/me', route => {
    meCalls += 1;
    if (options.probeDenied && meCalls > 1) {
      return route.fulfill({
        status: 403,
        contentType: 'application/problem+json',
        body: JSON.stringify({
          status: 403,
          code: 'authorization.permission_denied',
          title: '没有访问权限',
          traceId: 'trace-admin-parity'
        })
      });
    }

    return route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(currentUserResponse(state.tenantId))
    });
  });
  await page.route('**/api/v1/identity/session-policy', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({ loginPolicy: 0 })
  }));
  await page.route('**/api/v1/me/tenant-invitations', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify([])
  }));
  await page.route('**/api/v1/platform/host-dashboard-summary', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      activeTenantCount: 128,
      onlineSessionCount: 2406,
      todayRequestCount: 86200,
      todayErrorRate: 0.0008,
      recentActivities: [{
        actionKey: 'GET /api/v1/me',
        httpMethod: 'GET',
        requestPath: '/api/v1/me',
        succeeded: true,
        occurredAtUtc: '2026-07-26T00:00:00Z'
      }],
      accessTrafficTrend: null,
      businessEntries: []
    })
  }));
  await mockSnapshotEndpoints(page, {
    ...options,
    activeTenantId: state.tenantId
  });

  if (options.mutableContext) {
    await page.route('**/api/v1/tenancy/context', async route => {
      const body = route.request().postDataJSON();
      state.tenantId = body.tenantId;
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(contextTokenResponse(state.tenantId))
      });
    });
  }

  return state;
}

async function mockSnapshotEndpoints(page, options = {}) {
  await page.route('**/api/v1/navigation', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify(navigationResponse(
      options.unknownComponent,
      options.activeTenantId
    ))
  }));
  await page.route('**/api/v1/tenancy/available', route => route.fulfill({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify(availableTenants())
  }));
}

function hostFileFixture(overrides = {}) {
  return {
    id: '01912345-6789-7abc-8def-0123456789b0',
    originalFileName: 'parity.txt',
    contentType: 'text/plain',
    sizeBytes: 12,
    contentHash: 'a'.repeat(64),
    createdAtUtc: '2026-07-26T00:00:00Z',
    createdByUserId: '01912345-6789-7abc-8def-0123456789ac',
    folderId: null,
    revision: 1,
    updatedAtUtc: null,
    updatedByUserId: null,
    ...overrides
  };
}

function tokenResponse(accessToken = 'e2e-access-token') {
  return {
    accessToken,
    tokenType: 'Bearer',
    expiresAtUtc: new Date(Date.now() + 60 * 60 * 1000).toISOString()
  };
}

function contextTokenResponse(activeTenantId) {
  if (!activeTenantId) {
    return {
      ...tokenResponse('host-context-token'),
      context: {
        tenantId: null,
        identifier: 'host',
        name: 'Full.NET Host',
        scope: 'host'
      }
    };
  }

  return {
    ...tokenResponse('tenant-context-token'),
    context: {
      tenantId: activeTenantId,
      identifier: 'acme',
      name: 'Acme Corporation',
      scope: `tenant:${activeTenantId.replaceAll('-', '')}`
    }
  };
}

function currentUserResponse(activeTenantId = null) {
  return {
    id: '019bc2b1-2a40-7cc3-8992-a80de51bf295',
    username: 'admin',
    displayName: '系统管理员',
    tenantId: activeTenantId,
    actorScope: 'host',
    isSuperAdministrator: true,
    scope: activeTenantId
      ? `tenant:${activeTenantId.replaceAll('-', '')}`
      : 'host',
    permissions: [
      'identity.navigation.read',
      'identity.menus.read',
      'identity.menus.create',
      'identity.menus.update',
      'identity.menus.disable',
      'identity.roles.read',
      'identity.roles.create',
      'identity.roles.update',
      'identity.roles.assign_permissions',
      'identity.roles.disable',
      'identity.roles.assign_data_scope',
      'identity.super_administrators.grant',
      'identity.super_administrators.revoke',
      'identity.super_administrators.read',
      'identity.users.read',
      'identity.users.create',
      'identity.users.update',
      'identity.users.assign_roles',
      'identity.users.reset_password',
      'identity.users.disable',
      'identity.users.enable',
      'identity.sessions.read',
      'identity.sessions.revoke',
      'identity.api_keys.read',
      'identity.api_keys.create',
      'identity.api_keys.disable',
      'identity.api_keys.rotate',
      'platform.dashboard.read',
      'tenancy.tenants.read',
      'tenancy.host_tenants.read',
      'tenancy.tenants.switch',
      'tenancy.tenants.create',
      'tenancy.tenants.update',
      'tenancy.tenants.disable',
      'tenancy.tenants.assign_package',
      'tenancy.tenant_packages.read',
      'tenancy.tenant_packages.create',
      'tenancy.tenant_packages.update',
      'tenancy.tenant_packages.disable',
      'settings.dict_types.read',
      'settings.dict_types.create',
      'settings.dict_types.update',
      'settings.dict_types.disable',
      'settings.config.read',
      'settings.config.create',
      'settings.config.update',
      'settings.config.disable',
      'settings.enums.read',
      'files.files.read',
      'files.files.upload',
      'files.files.download',
      'files.files.delete',
      'notifications.announcements.read',
      'notifications.announcements.create',
      'notifications.announcements.update',
      'notifications.announcements.publish',
      'notifications.announcements.archive',
      'notifications.announcements.restore',
      'notifications.inbox.read',
      'notifications.inbox.send',
      'notifications.inbox.mark_read',
      'notifications.inbox.mark_all_read',
      'jobs.definitions.read',
      'jobs.definitions.create',
      'jobs.definitions.update',
      'jobs.definitions.disable',
      'jobs.definitions.delete',
      'jobs.definitions.trigger',
      'jobs.executions.read',
      'jobs.executions.clear',
      'auditing.access.read',
      'auditing.operations.read',
      'auditing.exceptions.read',
      'workflow.forms.read',
      'workflow.forms.update',
      ...(activeTenantId
        ? [
            'organization.units.read',
            'organization.units.create',
            'organization.units.update',
            'organization.units.disable',
            'organization.user_units.read',
            'organization.user_units.create',
            'organization.user_units.update',
            'organization.user_units.disable',
            'organization.positions.read',
            'organization.positions.create',
            'organization.positions.update',
            'organization.positions.disable',
            'organization.positions.assign_unit',
            'organization.positions.assign_position_level',
            'organization.position_levels.read',
            'organization.position_levels.create',
            'organization.position_levels.update',
            'organization.position_levels.disable',
            'organization.user_positions.read',
            'organization.user_positions.create',
            'organization.user_positions.update',
            'organization.user_positions.disable',
            'settings.tenant_dict_types.read',
            'settings.tenant_dict_types.create',
            'settings.tenant_dict_types.update',
            'settings.tenant_dict_types.disable'
          ]
        : [])
    ],
    sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf296',
    preferredLocale: 'zh-CN',
    profileVersion: 1,
    passwordChangeRequired: false
  };
}

function navigationResponse(unknownComponent = false, activeTenantId = null) {
  const nodes = [
    {
      id: 'overview', parentId: null, routeName: 'overview', path: '/',
      componentKey: unknownComponent ? 'remote-script' : 'overview',
      title: '工作台', caption: '平台运行概览', icon: 'dashboard', order: 10,
      requiredPermission: 'platform.dashboard.read', children: []
    },
    {
      id: 'tenant-context', parentId: null, routeName: 'tenant-context',
      path: '/tenant-context', componentKey: 'tenant-context',
      title: '租户上下文', caption: '进入租户或返回 Host', icon: 'building',
      order: 20, requiredPermission: 'tenancy.tenants.read', children: []
    },
    {
      id: 'tenant-management', parentId: null, routeName: 'tenant-management',
      path: '/tenants', componentKey: 'tenants',
      title: '租户管理', caption: 'Host 作用域租户目录', icon: 'grid',
      order: 22, requiredPermission: 'tenancy.host_tenants.read', children: []
    },
    {
      id: 'tenant-packages', parentId: null, routeName: 'tenant-packages',
      path: '/tenant-packages', componentKey: 'tenant-packages',
      title: '租户套餐', caption: 'Host 作用域套餐目录', icon: 'collection',
      order: 23, requiredPermission: 'tenancy.tenant_packages.read', children: []
    },
    {
      id: 'users', parentId: null, routeName: 'users', path: '/identity/users',
      componentKey: 'users', title: '用户管理', caption: 'Host 作用域账号',
      icon: 'users', order: 35, requiredPermission: 'identity.users.read', children: []
    },
    {
      id: 'online-sessions', parentId: null, routeName: 'online-sessions',
      path: '/identity/online-sessions', componentKey: 'online-sessions',
      title: '在线用户', caption: 'Host 在线会话与强制下线',
      icon: 'monitor', order: 35, requiredPermission: 'identity.sessions.read', children: []
    },
    {
      id: 'api-keys', parentId: null, routeName: 'api-keys',
      path: '/identity/api-keys', componentKey: 'api-keys',
      title: 'API Key', caption: 'Host API Key 与自动化访问',
      icon: 'key', order: 36, requiredPermission: 'identity.api_keys.read', children: []
    },
    {
      id: 'roles', parentId: null, routeName: 'roles', path: '/identity/roles',
      componentKey: 'roles', title: '角色管理', caption: 'Host 作用域角色与权限',
      icon: 'team', order: 36, requiredPermission: 'identity.roles.read', children: []
    },
    {
      id: 'menus', parentId: null, routeName: 'menus', path: '/identity/menus',
      componentKey: 'menus', title: '菜单管理', caption: 'Host 作用域导航配置',
      icon: 'menu', order: 37, requiredPermission: 'identity.menus.read', children: []
    },
    {
      id: 'super-administrators', parentId: null,
      routeName: 'super-administrators', path: '/identity/super-administrators',
      componentKey: 'super-administrators', title: '超级管理员',
      caption: '受保护的 Host 最高权限账号', icon: 'shield', order: 40,
      requiredPermission: 'identity.super_administrators.read', children: []
    },
    {
      id: 'dict-types', parentId: null, routeName: 'dict-types',
      path: '/settings/dict-types', componentKey: 'dict-types',
      title: '数据字典', caption: 'Host 作用域字典目录', icon: 'collection',
      order: 50, requiredPermission: 'settings.dict_types.read', children: []
    },
    {
      id: 'config-entries', parentId: null, routeName: 'config-entries',
      path: '/settings/config-entries', componentKey: 'config-entries',
      title: '系统配置', caption: 'Host 作用域配置目录', icon: 'setting',
      order: 51, requiredPermission: 'settings.config.read', children: []
    },
    {
      id: 'enum-catalogs', parentId: null, routeName: 'enum-catalogs',
      path: '/settings/enum-catalogs', componentKey: 'enum-catalogs',
      title: '枚举常量', caption: 'Host 作用域元数据目录', icon: 'list',
      order: 52, requiredPermission: 'settings.enums.read', children: []
    },
    {
      id: 'host-files', parentId: null, routeName: 'host-files',
      path: '/files/host-files', componentKey: 'host-files',
      title: '文件管理', caption: 'Host 作用域文件目录',
      icon: 'folder', order: 70, requiredPermission: 'files.files.read', children: []
    },
    {
      id: 'host-announcements', parentId: null, routeName: 'host-announcements',
      path: '/notifications/host-announcements', componentKey: 'host-announcements',
      title: '公告管理', caption: 'Host 作用域公告目录',
      icon: 'bell', order: 55, requiredPermission: 'notifications.announcements.read', children: []
    },
    {
      id: 'inbox-messages', parentId: null, routeName: 'inbox-messages',
      path: '/notifications/inbox-messages', componentKey: 'inbox-messages',
      title: '消息中心', caption: '个人站内信收件箱',
      icon: 'message', order: 56, requiredPermission: 'notifications.inbox.read', children: []
    },
    {
      id: 'host-jobs', parentId: null, routeName: 'host-jobs',
      path: '/jobs/host-definitions', componentKey: 'host-jobs',
      title: '任务定义', caption: 'Host 作用域任务定义与执行',
      icon: 'timer', order: 57, requiredPermission: 'jobs.definitions.read', children: []
    },
    {
      id: 'access-logs', parentId: null, routeName: 'access-logs',
      path: '/auditing/access-logs', componentKey: 'access-logs',
      title: '访问日志', caption: 'Host 作用域 HTTP 访问审计', icon: 'document',
      order: 60, requiredPermission: 'auditing.access.read', children: []
    },
    {
      id: 'operation-logs', parentId: null, routeName: 'operation-logs',
      path: '/auditing/operation-logs', componentKey: 'operation-logs',
      title: '操作日志', caption: 'Host 作用域写操作审计', icon: 'edit',
      order: 61, requiredPermission: 'auditing.operations.read', children: []
    },
    {
      id: 'exception-logs', parentId: null, routeName: 'exception-logs',
      path: '/auditing/exception-logs', componentKey: 'exception-logs',
      title: '异常日志', caption: 'Host 作用域未处理异常审计', icon: 'warning',
      order: 62, requiredPermission: 'auditing.exceptions.read', children: []
    },
    {
      id: 'workflow-forms', parentId: null, routeName: 'workflow-forms',
      path: '/workflow/forms', componentKey: 'workflow-forms',
      title: '工作流表单', caption: '工作流表单草稿与发布', icon: 'document',
      order: 80, requiredPermission: 'workflow.forms.read', children: []
    }
  ];

  if (activeTenantId) {
    nodes.push({
      id: 'org-units', parentId: null, routeName: 'org-units',
      path: '/organization/units', componentKey: 'org-units',
      title: '机构管理', caption: '租户作用域组织单元', icon: 'office-building',
      order: 45, requiredPermission: 'organization.units.read', children: []
    });
    nodes.push({
      id: 'org-user-units', parentId: null, routeName: 'org-user-units',
      path: '/organization/user-units', componentKey: 'org-user-units',
      title: '用户机构隶属', caption: '租户作用域 Host 用户与机构关系', icon: 'user',
      order: 46, requiredPermission: 'organization.user_units.read', children: []
    });
    nodes.push({
      id: 'org-positions', parentId: null, routeName: 'org-positions',
      path: '/organization/positions', componentKey: 'org-positions',
      title: '职位管理', caption: '租户作用域职位目录', icon: 'postcard',
      order: 47, requiredPermission: 'organization.positions.read', children: []
    });
    nodes.push({
      id: 'org-position-levels', parentId: null, routeName: 'org-position-levels',
      path: '/organization/position-levels', componentKey: 'org-position-levels',
      title: '职级管理', caption: '租户作用域职级目录', icon: 'medal',
      order: 48, requiredPermission: 'organization.position_levels.read', children: []
    });
    nodes.push({
      id: 'org-user-positions', parentId: null, routeName: 'org-user-positions',
      path: '/organization/user-positions', componentKey: 'org-user-positions',
      title: '用户职位隶属', caption: '租户作用域 Host 用户与职位关系', icon: 'user',
      order: 49, requiredPermission: 'organization.user_positions.read', children: []
    });
    nodes.push({
      id: 'tenant-dict-types', parentId: null, routeName: 'tenant-dict-types',
      path: '/settings/tenant-dict-types', componentKey: 'tenant-dict-types',
      title: '租户数据字典', caption: '租户作用域字典目录', icon: 'collection',
      order: 50, requiredPermission: 'settings.tenant_dict_types.read', children: []
    });
  }

  return nodes;
}

function availableTenants() {
  return [{
    id: tenantId,
    identifier: 'acme',
    name: 'Acme Corporation',
    domain: 'acme.localhost'
  }];
}

function routeView(page, clientKind, layuiViewKey, vueSelector) {
  return clientKind === 'layui'
    ? page.locator(`[data-route-view="${layuiViewKey}"]`)
    : page.locator(vueSelector);
}

/** Element Plus 固定列会挡住 Playwright 常规 click，租户上下文表内操作统一走 DOM click。 */
async function clickEnterTenant(page, id = tenantId) {
  await page.locator(`button[data-tenant-id="${id}"]`).evaluate(button => button.click());
}

async function revealNavigationLink(page, name) {
  const navigation = page.getByRole('navigation', { name: '主导航' });
  await expect(navigation).toBeVisible();
  const subMenus = navigation.locator('.el-sub-menu');
  const subMenuCount = await subMenus.count();
  for (let index = 0; index < subMenuCount; index += 1) {
    const subMenu = subMenus.nth(index);
    if (!await subMenu.evaluate(element => element.classList.contains('is-opened'))) {
      await subMenu.locator(':scope > .el-sub-menu__title').click();
      await expect(subMenu).toHaveClass(/is-opened/);
    }
  }

  const link = navigation.getByRole('link', { name }).first();
  await expect(link).toBeVisible();
  return link;
}

async function openNavigationLink(page, name) {
  const link = await revealNavigationLink(page, name);
  const targetHash = await link.getAttribute('href');
  await link.evaluate(element => element.click());
  if (targetHash?.startsWith('#')) {
    await expect(page).toHaveURL(url => url.hash === targetHash, { timeout: 15_000 });
  }
}
