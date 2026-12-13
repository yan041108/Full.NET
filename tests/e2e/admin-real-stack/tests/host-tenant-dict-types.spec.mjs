import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  crudTableRow,
  createSettingsTenantDictItemViaApi,
  createSettingsTenantDictTypeViaApi,
  enterDevelopmentTenant,
  enterTenantAccessToken,
  loginAccessToken,
  loginAsHostAdmin,
  loginAsHostViewer,
  statusPath
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

function uniqueCode(clientKind, prefix) {
  const stamp = Date.now().toString(36);
  const suffix = clientKind === 'layui' ? 'l' : 'v';
  return `${prefix}_${stamp}_${suffix}`;
}

test('Host 管理员在租户上下文中可从真实 API 加载并创建租户数据字典', async ({
  page,
  request
}, testInfo) => {
  test.setTimeout(90_000);
  const clientKind = testInfo.project.metadata.clientKind;
  const typeCode = uniqueCode(clientKind, 'e2e_tdict');
  const itemValue = uniqueCode(clientKind, 'e2e_titem');
  const dictType = await createSettingsTenantDictTypeViaApi(request, clientKind, {
    code: typeCode,
    name: `真实栈租户字典 ${clientKind}`,
    description: 'real-stack',
    displayOrder: 42
  });
  await createSettingsTenantDictItemViaApi(request, clientKind, dictType.id, {
    label: '真实栈租户项',
    value: itemValue,
    color: '#409eff',
    displayOrder: 1
  });

  await loginAsHostAdmin(page);
  await enterDevelopmentTenant(page);

  await clickMainNavLink(page, /租户数据字典/);

  const dictTypesView = clientKind === 'layui'
    ? page.locator('[data-route-view="tenant-dict-types"]')
    : page.locator('.tenant-dict-types-view');

  await expect(dictTypesView.getByRole('heading', { name: '数据字典', exact: true })).toBeVisible();
  const typesPane = clientKind === 'vue'
    ? dictTypesView.locator('.tenant-dict-types-view__pane').first()
    : dictTypesView;
  if (clientKind === 'vue') {
    await typesPane.locator('.art-table-header').getByRole('button', { name: '刷新' }).click();
    const searchBar = typesPane.locator('.art-search-bar');
    await searchBar.getByPlaceholder('搜索字典编码').fill(typeCode, { force: true });
    await searchBar.getByRole('button', { name: '查询' }).click();
  }
  const dictTypeRow = crudTableRow(typesPane, clientKind, typeCode);
  await expect(dictTypeRow).toBeVisible({ timeout: 15_000 });
  await expect(dictTypeRow.getByText(`真实栈租户字典 ${clientKind}`, { exact: true })).toBeVisible();

  await dictTypeRow
    .getByRole('button', { name: '字典项', exact: true })
    .click();
  const itemsPanel = clientKind === 'layui'
    ? dictTypesView.locator('[data-tenant-dict-items-panel]')
    : dictTypesView.locator('[data-dict-items-directory]');
  await expect(itemsPanel).toBeVisible();
  await expect(itemsPanel.getByText('真实栈租户项', { exact: true })).toBeVisible();
  await expect(itemsPanel.getByText(itemValue, { exact: true })).toBeVisible({
    timeout: 15_000
  });

  if (clientKind !== 'vue') return;
  // 使用开发租户自己的字典，验证窄屏表单、写入回执和重新打开后的持久化结果。
  await page.setViewportSize({ width: 390, height: 844 });
  const itemsPane = dictTypesView.locator('.tenant-dict-types-view__pane').last();
  const itemPath = `/api/v1/settings/tenant-dict-types/${dictType.id}/items`;
  const writes = [];
  page.on('request', req => {
    if (req.method() === 'POST' && new URL(req.url()).pathname === itemPath) writes.push(req.postDataJSON());
  });
  await itemsPane.getByTestId('dict-items-action-create').click();
  const editor = page.getByRole('dialog');
  const submit = editor.getByTestId('dict-items-editor-submit');
  const value = uniqueCode(clientKind, 'e2e_new');
  await editor.getByLabel('显示文本', { exact: true }).fill('窄屏租户项');
  await editor.getByLabel('机器值', { exact: true }).fill('bad value');
  await editor.getByLabel('显示顺序', { exact: true }).fill('1.5');
  await submit.click();
  const error = editor.getByText(/请输入 2 至 128 位机器值/);
  await expect(error).toBeVisible();
  await expect(editor.getByText(/之间的整数/)).toBeVisible();
  const bounds = await error.boundingBox();
  const color = await editor.getByLabel('颜色', { exact: true }).boundingBox();
  expect(bounds.y + bounds.height).toBeLessThanOrEqual(color.y);
  expect(bounds.x + bounds.width).toBeLessThanOrEqual(390);
  expect(writes).toHaveLength(0);
  await editor.getByLabel('机器值', { exact: true }).fill(value);
  await editor.getByLabel('显示顺序', { exact: true }).fill('7');
  const created = page.waitForResponse(res => res.request().method() === 'POST' && new URL(res.url()).pathname === itemPath);
  await submit.click();
  const response = await created;
  expect(response.ok()).toBeTruthy();
  expect(await response.json()).toMatchObject({ dictTypeId: dictType.id, value, displayOrder: 7 });
  await expect(editor).toBeHidden();
  await expect(itemsPanel.getByText(value, { exact: true })).toBeVisible();
  await itemsPane.getByTestId('dict-items-action-close').click();
  await expect(itemsPanel.getByText(value, { exact: true })).toHaveCount(0);
  const reread = page.waitForResponse(res => res.request().method() === 'GET' && new URL(res.url()).pathname === itemPath);
  await dictTypeRow.getByRole('button', { name: '字典项', exact: true }).click();
  expect((await (await reread).json()).items).toContainEqual(expect.objectContaining({ value, label: '窄屏租户项' }));
  await expect(itemsPanel.getByText(value, { exact: true })).toBeVisible();
  expect(writes).toHaveLength(1);
});

test('受限 Host 账号在租户上下文中访问租户数据字典 API 被拒绝且导航裁剪', async ({
  page,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const hostToken = await loginAccessToken(request, clientKind);
  const tenantToken = await enterTenantAccessToken(request, clientKind, hostToken);

  const response = await request.get(
    `${apiBaseUrl}/api/v1/settings/tenant-dict-types?page=1&pageSize=20`,
    {
      headers: {
        Authorization: `Bearer ${tenantToken}`,
        Origin: origin
      }
    }
  );
  expect(response.status()).toBe(403);
  const problem = await response.json();
  expect(problem.code).toBe('authorization.permission_denied');

  await loginAsHostViewer(page);
  await enterDevelopmentTenant(page);
  const navigation = page.getByRole('navigation', { name: '主导航' });
  await expect(navigation.getByRole('link', { name: /工作台/ })).toBeVisible();
  await expect(navigation.getByRole('link', { name: /租户数据字典/ })).toHaveCount(0);

  await page.goto(statusPath(clientKind, 'settings/tenant-dict-types'));
  await expect(page.getByText('403', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: '没有访问权限' })).toBeVisible();
});
