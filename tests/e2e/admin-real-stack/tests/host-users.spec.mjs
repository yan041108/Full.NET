import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  crudTableRow,
  loginAccessToken,
  loginAccessTokenWithPassword,
  loginHostAdminAccessToken,
  loginAsHostAdmin,
  loginAsHostUser,
  loginAsHostViewer,
  provisionLimitedHostUserViaApi,
  statusPath,
  trackUiAccessToken
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';
const defaultPassword = process.env.FULLNET_E2E_PASSWORD ?? 'FullNet!2026Secure';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

function uniqueUsername(clientKind) {
  const stamp = Date.now().toString(36);
  const suffix = clientKind === 'layui' ? 'l' : 'v';
  return `e2e_user_${stamp}_${suffix}`;
}

function usersView(page, clientKind) {
  return clientKind === 'layui'
    ? page.locator('[data-route-view="users"]')
    : page.locator('.users-view');
}

async function confirmLayerPrimary(page, clientKind, buttonName) {
  if (clientKind === 'vue') {
    const dialog = page.getByRole('dialog').last();
    await expect(dialog).toBeVisible();
    await dialog.getByRole('button', { name: buttonName, exact: true }).click();
  } else {
    await page.locator('.layui-layer-btn0').last().click();
  }
}

async function fillPromptInput(page, clientKind, value) {
  if (clientKind === 'vue') {
    const dialog = page.getByRole('dialog').last();
    await expect(dialog).toBeVisible();
    await dialog.getByLabel('姓名', { exact: true }).fill(value);
    await dialog.getByTestId('users-editor-submit').click();
    await expect(dialog).toBeHidden();
  } else {
    const layer = page.locator('.layui-layer').last();
    await expect(layer.locator('.layui-layer-input')).toBeVisible();
    await layer.locator('.layui-layer-input').fill(value);
    await layer.locator('.layui-layer-btn0').click({ force: true });
  }
}

async function clickUserAction(page, row, clientKind, testId, buttonName) {
  if (clientKind === 'layui') {
    await row.getByRole('button', { name: buttonName, exact: true }).click();
    return;
  }
  const inlineAction = row.getByTestId(testId);
  if (await inlineAction.count()) {
    await inlineAction.click();
    return;
  }
  await row.getByTestId('art-table-action-more').click();
  await page.locator('[role="menu"]:visible').getByTestId(testId).click();
}

test('Host 管理员可从真实 API 加载用户列表', async ({ page }) => {
  await loginAsHostAdmin(page);

  await clickMainNavLink(page, /用户管理/);

  await expect(page.getByRole('heading', { name: '用户管理', exact: true })).toBeVisible();
  const adminRow = page.locator('.users-view .el-table__row').filter({ hasText: 'admin' }).first();
  await expect(adminRow).toBeVisible();
});

test('Host 管理员可通过 UI 完成用户创建、更新、禁用与启用', async ({
  page,
  request
}, testInfo) => {
  test.setTimeout(120_000);
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const username = uniqueUsername(clientKind);
  const displayName = `真实栈用户 ${clientKind}`;
  const updatedDisplayName = `真实栈用户已更新 ${clientKind}`;

  await loginAsHostAdmin(page);

  await clickMainNavLink(page, /用户管理/);

  const view = usersView(page, clientKind);
  await expect(view.getByRole('heading', { name: '用户管理', exact: true })).toBeVisible();

  if (clientKind === 'vue') {
    await view.getByTestId('users-action-create').click();
    const dialog = page.getByRole('dialog').last();
    await expect(dialog).toBeVisible();
    await dialog.getByLabel('用户名', { exact: true }).fill(username);
    await dialog.getByLabel('姓名', { exact: true }).fill(displayName);
    await dialog.getByLabel('初始密码', { exact: true }).fill(defaultPassword);
    await dialog.getByTestId('users-editor-submit').click();
    await expect(dialog).toBeHidden({ timeout: 15_000 });
    const searchBar = view.locator('.art-search-bar');
    await searchBar.getByPlaceholder('请输入账号').fill(username);
    await searchBar.getByRole('button', { name: '查询' }).click();
  } else {
    await view.getByLabel('用户名', { exact: true }).fill(username);
    await view.getByLabel('显示名称', { exact: true }).fill(displayName);
    await view.getByLabel('初始密码', { exact: true }).fill(defaultPassword);
    await view.getByRole('button', { name: '创建用户', exact: true }).click();
  }

  const userRow = crudTableRow(view, clientKind, username);
  await expect(userRow).toBeVisible({ timeout: 15_000 });
  await expect(userRow.getByText(displayName, { exact: true })).toBeVisible();

  await clickUserAction(page, userRow, clientKind, 'users-action-edit', '编辑');
  await fillPromptInput(page, clientKind, updatedDisplayName);
  await expect(userRow.getByText(updatedDisplayName, { exact: true })).toBeVisible({
    timeout: 15_000
  });

  await clickUserAction(page, userRow, clientKind, 'users-action-disable', '禁用');
  await confirmLayerPrimary(page, clientKind, '禁用');
  await expect(userRow.getByText('已禁用', { exact: true })).toBeVisible({ timeout: 15_000 });

  const disabledLogin = await request.post(`${apiBaseUrl}/api/v1/auth/login`, {
    data: { username, password: defaultPassword },
    headers: { Origin: origin, 'Content-Type': 'application/json' }
  });
  expect(disabledLogin.status()).toBe(401);
  const disabledProblem = await disabledLogin.json();
  expect(disabledProblem.code).toBe('identity.invalid_credentials');

  await clickUserAction(page, userRow, clientKind, 'users-action-enable', '启用');
  await confirmLayerPrimary(page, clientKind, '启用');
  await expect(userRow.getByText('有效', { exact: true })).toBeVisible({ timeout: 15_000 });
});

test('受限 Host 账号访问用户 API 被拒绝且导航裁剪', async ({
  page,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const accessToken = await loginAccessToken(request, clientKind);

  const response = await request.get(
    `${apiBaseUrl}/api/v1/identity/users?page=1&pageSize=20`,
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
  await expect(navigation.getByRole('link', { name: /用户管理/ })).toHaveCount(0);

  await page.goto(statusPath(clientKind, 'identity/users'));
  await expect(page.getByText('403', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: '没有访问权限' })).toBeVisible();
});

test('Vue 只读用户可见用户目录但无业务操作按钮', async ({
  page,
  request
}, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '精确按钮权限仅验收 Vue 管理端');
  const limited = await provisionLimitedHostUserViaApi(request, testInfo.project.metadata.clientKind, {
    permissionCodes: [
      'platform.dashboard.read',
      'identity.navigation.read',
      'identity.users.read'
    ]
  });

  await loginAsHostUser(page, limited.username, limited.password);
  await clickMainNavLink(page, /用户管理/);

  const view = page.locator('.users-view');
  await expect(view.getByRole('heading', { name: '用户管理', exact: true })).toBeVisible();
  await expect(view.getByTestId('users-create-form')).toHaveCount(0);
  await expect(view.getByTestId('users-action-export')).toHaveCount(0);
  await expect(view.getByTestId('users-action-edit')).toHaveCount(0);
  await expect(view.getByTestId('users-action-disable')).toHaveCount(0);
  await expect(view.getByTestId('users-action-enable')).toHaveCount(0);
  await expect(view.getByTestId('users-action-reset-password')).toHaveCount(0);
  await expect(view.getByTestId('users-action-roles')).toHaveCount(0);
});

test('Vue 仅禁用权限用户只显示禁用按钮', async ({
  page,
  request
}, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '精确按钮权限仅验收 Vue 管理端');
  const limited = await provisionLimitedHostUserViaApi(request, testInfo.project.metadata.clientKind, {
    permissionCodes: [
      'platform.dashboard.read',
      'identity.navigation.read',
      'identity.users.read',
      'identity.users.disable'
    ]
  });

  await loginAsHostUser(page, limited.username, limited.password);
  await clickMainNavLink(page, /用户管理/);

  const view = page.locator('.users-view');
  const clientKind = testInfo.project.metadata.clientKind;
  await expect(view.getByRole('heading', { name: '用户管理', exact: true })).toBeVisible();
  await expect(view.getByTestId('users-create-form')).toHaveCount(0);
  await expect(view.getByTestId('users-action-export')).toHaveCount(0);
  await expect(view.getByTestId('users-action-edit')).toHaveCount(0);
  await expect(view.getByTestId('users-action-roles')).toHaveCount(0);
  await expect(view.getByTestId('users-action-reset-password')).toHaveCount(0);
  const activeRow = crudTableRow(view, clientKind, '有效').first();
  await expect(activeRow.getByTestId('users-action-disable')).toBeVisible();
  await expect(activeRow.getByTestId('users-action-enable')).toHaveCount(0);
});

test('Host 管理员可退役用户且不能再次启用', async ({ page, request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '用户退役仅在 Vue 交付线验收');
  test.setTimeout(120_000);
  const clientKind = testInfo.project.metadata.clientKind;
  const username = uniqueUsername(clientKind);
  const displayName = `退役测试 ${clientKind}`;
  const currentAccessToken = trackUiAccessToken(page);

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /用户管理/);
  const view = usersView(page, clientKind);
  await view.getByTestId('users-action-create').click();
  const dialog = page.getByRole('dialog').last();
  await dialog.getByLabel('用户名', { exact: true }).fill(username);
  await dialog.getByLabel('姓名', { exact: true }).fill(displayName);
  await dialog.getByLabel('初始密码', { exact: true }).fill(defaultPassword);
  await dialog.getByTestId('users-editor-submit').click();
  await expect(dialog).toBeHidden({ timeout: 15_000 });

  const searchBar = view.locator('.art-search-bar');
  await searchBar.getByPlaceholder('请输入账号').fill(username);
  await searchBar.getByRole('button', { name: '查询' }).click();
  const userRow = crudTableRow(view, clientKind, username);
  await expect(userRow).toBeVisible({ timeout: 15_000 });

  await clickUserAction(page, userRow, clientKind, 'users-action-retire', '退役');
  await confirmLayerPrimary(page, clientKind, '退役');
  await expect(userRow.getByText('已退役', { exact: true })).toBeVisible({ timeout: 15_000 });

  const listResponse = await request.get(
    `${apiBaseUrl}/api/v1/identity/users?page=1&pageSize=50&username=${encodeURIComponent(username)}`,
    {
      headers: {
        Authorization: `Bearer ${currentAccessToken()}`,
        Origin: adminOrigin(clientKind)
      }
    }
  );
  expect(listResponse.status()).toBe(200);
  const listBody = await listResponse.json();
  const user = listBody.items.find(item => item.username === username);
  expect(user).toBeTruthy();
  expect(user.retiredAtUtc).toBeTruthy();

  await expect(userRow.getByTestId('users-action-enable')).toHaveCount(0);
  const more = userRow.getByTestId('art-table-action-more');
  if (await more.isVisible()) {
    await more.click();
    await expect(page.locator('.art-table-action-group__overflow-panel:visible').getByTestId('users-action-enable')).toHaveCount(0);
    await page.keyboard.press('Escape');
  }
  const enable = await request.post(`${apiBaseUrl}/api/v1/identity/users/${user.id}/enable`, {
    headers: { Authorization: `Bearer ${currentAccessToken()}`, Origin: adminOrigin(clientKind) }
  });
  expect(enable.status(), await enable.text()).toBe(422);
  expect((await enable.json()).code).toBe('identity.users.already_retired');
  await expect(userRow.getByText('已退役', { exact: true })).toBeVisible();
});

test('仅页面读权限调用相邻写 API 返回 authorization.permission_denied', async ({
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const limited = await provisionLimitedHostUserViaApi(request, clientKind, {
    permissionCodes: ['identity.users.read']
  });
  const accessToken = await loginAccessTokenWithPassword(
    request,
    clientKind,
    limited.username,
    limited.password
  );

  const response = await request.post(
    `${apiBaseUrl}/api/v1/identity/users/${limited.userId}/disable`,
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
});

async function prepareEditableUsers(request, clientKind, phones) {
  const prefix = uniqueUsername(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = { Authorization: `Bearer ${token}`, Origin: adminOrigin(clientKind) };
  const users = [];
  for (const [index, phoneNumber] of phones.entries()) {
    const username = `${prefix}_${index}`;
    const response = await request.post(`${apiBaseUrl}/api/v1/identity/users`, {
      headers,
      data: { username, displayName: username, password: defaultPassword,
        ...(phoneNumber ? { profile: { fieldKeys: ['phone_number'], phoneNumber } } : {}) }
    });
    expect(response.status()).toBe(201);
    users.push({ ...(await response.json()), phoneNumber });
  }
  return { prefix, users };
}

async function openFilteredUserDirectory(page, clientKind, prefix) {
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /用户管理/);
  const view = usersView(page, clientKind);
  const search = view.locator('.art-search-bar');
  await search.getByPlaceholder('请输入账号').fill(prefix);
  await search.getByRole('button', { name: '查询' }).click();
  return view;
}

test('Host 用户编辑器只接收当前档案的敏感字段响应', { tag: '@users-remediation' }, async ({ page, request }, info) => {
  const clientKind = info.project.metadata.clientKind;
  const { prefix, users: [first, second] } = await prepareEditableUsers(request, clientKind, ['13800000101', '13900000102']);
  const token = trackUiAccessToken(page);
  const fixtureIds = new Set([first.id, second.id]);
  // 具备查看权限的管理员默认收到明文。为两个测试行提供脱敏列表投影，仍用真实 API 验证显式查看和保存。
  await page.route(url => url.pathname === '/api/v1/identity/users', async route => {
    if (route.request().method() !== 'GET') {
      await route.continue();
      return;
    }
    const response = await route.fetch();
    const body = await response.json();
    for (const item of body.items ?? []) {
      if (fixtureIds.has(item.id) && item.profile?.phoneNumber) {
        const phone = item.profile.phoneNumber;
        item.profile.phoneNumber = '****' + phone.slice(-4);
      }
    }
    await route.fulfill({ response, json: body });
  });
  const view = await openFilteredUserDirectory(page, clientKind, prefix);
  const dialog = page.getByRole('dialog').last();
  const phone = dialog.getByLabel('手机号', { exact: true });
  const revealPath = `/api/v1/identity/users/${first.id}/reveal-profile-fields`;
  const fetched = Promise.withResolvers();
  const release = Promise.withResolvers();
  // 只延迟浏览器交付，字段仍由真实 API 授权并返回。
  await page.route(`**${revealPath}`, async route => {
    try {
      const upstream = await route.fetch();
      fetched.resolve(upstream);
      await release.promise;
      await route.fulfill({ response: upstream });
    } catch (error) {
      fetched.reject(error);
      throw error;
    }
  });
  try {
    await clickUserAction(page, crudTableRow(view, clientKind, first.username), clientKind, 'users-action-edit', '编辑');
    await dialog.getByRole('button', { name: '查看明文', exact: true }).first().click();
    const upstream = await fetched.promise;
    expect(upstream.status()).toBe(200);
    expect((await upstream.json()).values.phone_number).toBe(first.phoneNumber);
    await dialog.getByRole('button', { name: '取消', exact: true }).click();
    await expect(dialog).toBeHidden();
    await clickUserAction(page, crudTableRow(view, clientKind, second.username), clientKind, 'users-action-edit', '编辑');
    await expect(dialog.getByRole('textbox', { name: /用户名/ })).toHaveValue(second.username);
    const masked = await phone.inputValue();
    expect(masked).toContain(second.phoneNumber.slice(-4));
    expect(masked).toContain('*');
    const delivered = page.waitForResponse(response => new URL(response.url()).pathname === revealPath);
    release.resolve();
    await (await delivered).finished();
    await page.evaluate(() => new Promise(requestAnimationFrame));
    await expect(phone).toHaveValue(masked);
    const save = page.waitForResponse(response => response.request().method() === 'PUT'
      && new URL(response.url()).pathname === `/api/v1/identity/users/${second.id}`);
    await fillPromptInput(page, clientKind, second.username + ' updated');
    const saved = await save;
    expect(saved.status()).toBe(200);
    expect(saved.request().postDataJSON().profile?.fieldKeys ?? []).not.toContain('phone_number');
    const persisted = await request.post(`${apiBaseUrl}/api/v1/identity/users/${second.id}/reveal-profile-fields`, {
      headers: { Authorization: `Bearer ${token()}`, Origin: adminOrigin(clientKind) },
      data: { fieldKeys: ['phone_number'] }
    });
    expect(persisted.status()).toBe(200);
    expect((await persisted.json()).values.phone_number).toBe(second.phoneNumber);
  } finally {
    release.resolve();
  }
});

async function selectUserRow(row) {
  const checkbox = row.getByRole('checkbox', { name: '选择当前行' });
  await expect(checkbox).toBeAttached();
  if (!await checkbox.isChecked()) await row.locator('label.el-checkbox').click();
  await expect(checkbox).toBeChecked();
}

test('Host 用户批量停用显示真实的部分失败且可以批量启用', { tag: '@users-remediation' }, async ({ page, request }, info) => {
  const clientKind = info.project.metadata.clientKind;
  const { prefix, users: [first, second] } = await prepareEditableUsers(request, clientKind, [null, null]);
  const token = trackUiAccessToken(page);
  const view = await openFilteredUserDirectory(page, clientKind, prefix);
  const firstRow = crudTableRow(view, clientKind, first.username);
  const secondRow = crudTableRow(view, clientKind, second.username);
  await selectUserRow(firstRow);
  await selectUserRow(secondRow);

  // 模拟另一管理操作先停用第二个账号，批次应收到真实逐项失败回执。
  const concurrent = await request.post(`${apiBaseUrl}/api/v1/identity/users/${second.id}/disable`, {
    headers: { Authorization: `Bearer ${token()}`, Origin: adminOrigin(clientKind) }
  });
  expect(concurrent.status()).toBe(200);
  const disabled = page.waitForResponse(response => new URL(response.url()).pathname.endsWith('/users/batch-disable'));
  await view.getByTestId('users-action-batch-disable').click();
  await confirmLayerPrimary(page, clientKind, '批量停用');
  const result = await disabled;
  expect(result.status()).toBe(200);
  const receipt = await result.json();
  expect(receipt.succeededCount).toBe(1);
  const rejected = receipt.results.find(item => item.userId === second.id);
  expect(rejected.succeeded).toBe(false);
  const failures = view.getByTestId('users-status-batch-failures');
  await expect(failures).toContainText(second.username);
  await expect(failures).toContainText(rejected.message || rejected.errorCode);
  await expect(failures).not.toContainText(first.username);
  await expect(firstRow.getByText('已禁用', { exact: true })).toBeVisible();
  await expect(secondRow.getByText('已禁用', { exact: true })).toBeVisible();

  await selectUserRow(firstRow);
  await selectUserRow(secondRow);
  const enabled = page.waitForResponse(response => new URL(response.url()).pathname.endsWith('/users/batch-enable'));
  await view.getByTestId('users-action-batch-enable').click();
  await confirmLayerPrimary(page, clientKind, '批量启用');
  const enabledResult = await enabled;
  expect(enabledResult.status()).toBe(200);
  expect((await enabledResult.json()).succeededCount).toBe(2);
  await expect(failures).toHaveCount(0);
  await expect(firstRow.getByText('有效', { exact: true })).toBeVisible();
  await expect(secondRow.getByText('有效', { exact: true })).toBeVisible();
});

test('Host 管理员可清除登录失败状态并完成审计', { tag: '@host-login-unlock-remediation' }, async ({ request }, info) => {
  const clientKind = info.project.metadata.clientKind;
  const { users: [user] } = await prepareEditableUsers(request, clientKind, [null]);
  const origin = adminOrigin(clientKind);
  const denied = await request.post(`${apiBaseUrl}/api/v1/auth/login`, {
    headers: { Origin: origin },
    data: { username: user.username, password: 'Deliberately-incorrect-fixture-password!' }
  });
  expect(denied.status()).toBe(401);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const url = `${apiBaseUrl}/api/v1/identity/users/${user.id}/unlock-login`;
  const headers = { Authorization: `Bearer ${token}`, Origin: origin };
  const unlocked = await request.post(url, { headers });
  expect(unlocked.status()).toBe(200);
  expect((await unlocked.json()).isActive).toBe(true);
  const secondUnlock = await request.post(url, { headers });
  expect(secondUnlock.status()).toBe(422);
  expect((await secondUnlock.json()).code).toBe('identity.users.login_not_locked');
});
