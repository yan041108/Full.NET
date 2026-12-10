import { expect, test } from '@playwright/test';

test.use({ actionTimeout: 10_000 });

const clientId = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
const endpoint = '**/api/v1/identity/open-access-clients';
const readUsers = 'identity.users.read';
const readRoles = 'identity.roles.read';
const permissionField = { name: '权限代码', exact: true };

async function openPage(page, baseURL) {
  const writeRequests = [];
  let client;
  const permissions = [
    readUsers, readRoles,
    'identity.open_access_clients.read',
    'identity.open_access_clients.create',
    'identity.open_access_clients.update'
  ];
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.context().addCookies([{ name: 'fullnet-csrf', value: 'fixture-csrf', url: baseURL }]);
  await page.route('**/api/v1/**', route => route.fulfill({ status: 404 }));
  await page.route('**/api/v1/auth/refresh', route => route.fulfill({
    json: { accessToken: 'fixture', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' }
  }));
  await page.route('**/api/v1/me', route => route.fulfill({
    json: {
      id: clientId, username: 'fixture', displayName: 'Fixture', tenantId: null,
      actorScope: 'host', scope: 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, permissions, sessionId: clientId,
      preferredLocale: 'zh-CN', profileVersion: 1
    }
  }));
  await page.route('**/api/v1/navigation', route => route.fulfill({
    json: [{
      id: 'open-access-clients', parentId: null, routeName: 'open-access-clients',
      path: '/identity/open-access-clients', componentKey: 'open-access-clients',
      title: '接入方应用', caption: '', icon: 'link', order: 1,
      requiredPermission: 'identity.open_access_clients.read', children: []
    }]
  }));
  await page.route(`${endpoint}?*`, route => route.fulfill({
    json: { items: client ? [client] : [], total: client ? 1 : 0, page: 1, pageSize: 20 }
  }));
  await page.route(endpoint, route => {
    const body = route.request().postDataJSON();
    writeRequests.push(body);
    client = {
      ...body, id: clientId, apiKeyId: clientId, userId: clientId, accessKeyId: 'fnoa_fixture',
      isActive: true, lastUsedAtUtc: null, createdAtUtc: '2026-01-01T00:00:00Z', version: 1
    };
    return route.fulfill({ status: 201, json: { client, secret: 'fnoa_fixture_secret' } });
  });
  await page.route(`${endpoint}/${clientId}`, route => {
    const body = route.request().postDataJSON();
    writeRequests.push(body);
    client = { ...client, ...body, version: body.version + 1 };
    return route.fulfill({ json: client });
  });
  await page.goto('/#/identity/open-access-clients');
  return writeRequests;
}

for (const viewport of [{ width: 1440, height: 900 }, { width: 390, height: 844 }]) {
  test(`接入方应用可搜索多选权限并在编辑时回显（${viewport.width}px）`, async ({ page, baseURL }) => {
    await page.setViewportSize(viewport);
    const writes = await openPage(page, baseURL);
    const create = page.getByTestId('open-access-clients-action-create');
    await expect(create).toBeVisible();
    await create.click();
    const dialog = page.getByRole('dialog');
    const picker = dialog.getByRole('combobox', permissionField);
    const submit = dialog.getByTestId('open-access-clients-editor-submit');
    await dialog.getByLabel('用户名称', { exact: true }).fill('fixture');
    await dialog.getByLabel('应用名称', { exact: true }).fill('权限多选验收');
    await submit.click();
    await expect(dialog.getByText('请至少选择一个权限码')).toBeVisible();
    expect(writes).toHaveLength(0);

    await picker.focus();
    await picker.fill('unknown.permission');
    await expect(page.getByRole('option')).toHaveCount(0);
    await picker.fill(readUsers);
    const usersOption = page.getByRole('option', { name: readUsers, exact: true });
    await expect(usersOption).toBeVisible();
    const bounds = await usersOption.boundingBox();
    expect(bounds.x).toBeGreaterThanOrEqual(0);
    expect(bounds.x + bounds.width).toBeLessThanOrEqual(viewport.width);
    await picker.press('ArrowDown');
    await picker.press('Enter');
    await picker.fill(readRoles);
    await page.getByRole('option', { name: readRoles, exact: true }).click();
    await dialog.getByLabel('应用名称', { exact: true }).click();
    await submit.click();
    await expect(dialog).toBeHidden();
    expect(writes[0].permissions).toEqual([readUsers, readRoles]);

    const edit = page.getByTestId('open-access-clients-action-edit').last();
    await edit.click();
    await picker.focus();
    await picker.fill(readUsers);
    await expect(usersOption).toHaveAttribute('aria-selected', 'true');
    await usersOption.click();
    await picker.fill(readRoles);
    await expect(page.getByRole('option', { name: readRoles, exact: true }))
      .toHaveAttribute('aria-selected', 'true');
    await dialog.getByLabel('应用名称', { exact: true }).click();
    await submit.click();
    await expect(dialog).toBeHidden();
    expect(writes[1]).toMatchObject({ permissions: [readRoles], version: 1 });
  });
}
