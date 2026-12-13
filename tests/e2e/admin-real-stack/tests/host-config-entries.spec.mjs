import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  crudTableRow,
  createSettingsConfigEntryViaApi,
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

function uniqueConfigKey(clientKind, prefix) {
  // 双端并行时用时间戳与客户端后缀保证 Host 全局唯一配置键。
  const stamp = Date.now().toString(36);
  const suffix = clientKind === 'layui' ? 'l' : 'v';
  return `${prefix}.${stamp}.${suffix}`;
}

test('Host 管理员可从真实 API 加载系统配置项', async ({
  page,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const configKey = uniqueConfigKey(clientKind, 'e2e.config');
  await createSettingsConfigEntryViaApi(request, clientKind, {
    configKey,
    displayName: `真实栈配置 ${clientKind}`,
    description: 'real-stack',
    valueKind: 'string',
    value: 'hello',
    displayOrder: 42
  });

  await loginAsHostAdmin(page);

  await clickMainNavLink(page, /系统配置/);

  const configEntriesView = clientKind === 'layui'
    ? page.locator('[data-route-view="config-entries"]')
    : page.locator('.config-entries-view');

  await expect(configEntriesView.getByRole('heading', { name: '系统配置', exact: true })).toBeVisible();
  if (clientKind === 'vue') {
    const searchBar = configEntriesView.locator('.art-search-bar');
    await searchBar.getByPlaceholder('搜索配置编码').fill(configKey);
    await searchBar.getByRole('button', { name: '查询' }).click();
  }
  const configRow = crudTableRow(configEntriesView, clientKind, configKey);
  await expect(configRow).toBeVisible({ timeout: 15_000 });
  await expect(configRow.getByText(`真实栈配置 ${clientKind}`, { exact: true })).toBeVisible();
});

test('Vue 密钥配置只显示设置状态，替换后重新打开仍无明文', async ({ page, request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '仅验收 Vue 后台');
  test.setTimeout(90_000);
  const configKey = uniqueConfigKey('vue', 'e2e.secret');
  const original = await createSettingsConfigEntryViaApi(request, 'vue', {
    configKey, displayName: '隔离测试密钥', valueKind: 'secret', value: 'initial-fixture'
  });
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /系统配置/);
  const view = page.locator('.config-entries-view');
  const search = view.locator('.art-search-bar');
  await search.getByPlaceholder('搜索配置编码').fill(configKey);
  await search.getByRole('button', { name: '查询' }).click();
  const row = crudTableRow(view, 'vue', configKey);
  await expect(row).toContainText('密钥已设置');
  await expect(row).not.toContainText('initial-fixture');
  const edit = row.getByTestId('config-entries-action-edit');
  const dialog = page.getByRole('dialog');
  const password = dialog.locator('input[type=password]');
  await edit.click();
  await expect(password).toHaveValue('');
  await expect(dialog).toContainText('提交后会替换原值');
  const submit = dialog.getByTestId('config-entries-editor-submit');
  await submit.click();
  await expect(dialog).toContainText('请输入配置值');
  await password.fill('replacement-fixture');
  const response = page.waitForResponse(result => result.request().method() === 'PUT'
    && result.url().endsWith('/settings/config-entries/' + original.id));
  await submit.click();
  const saved = await response;
  expect(saved.status()).toBe(200);
  expect(await saved.json()).toMatchObject({ id: original.id, value: '', hasValue: true, version: original.version + 1 });
  await expect(dialog).not.toBeVisible();
  await expect(row).toContainText('密钥已设置');
  await expect(row).not.toContainText('replacement-fixture');
  await edit.click();
  await expect(password).toHaveValue('');
});

test('受限 Host 账号访问系统配置 API 被拒绝且导航裁剪', async ({
  page,
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const accessToken = await loginAccessToken(request, clientKind);

  const response = await request.get(
    `${apiBaseUrl}/api/v1/settings/config-entries?page=1&pageSize=20`,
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
  await expect(navigation.getByRole('link', { name: /系统配置/ })).toHaveCount(0);

  await page.goto(statusPath(clientKind, 'settings/config-entries'));
  await expect(page.getByText('403', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: '没有访问权限' })).toBeVisible();
});
