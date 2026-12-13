import { expect, test } from '@playwright/test';
import { clickMainNavLink, loginAsHostAdmin } from './support/real-stack-auth.mjs';

test('渠道配置在隔离栈按版本保存、发布、启停并读回', async ({ page }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue' || process.env.FULLNET_E2E_SKIP_BOOTSTRAP === '1'
    || process.env.Notifications__Providers__Smtp__Enabled !== 'true',
    '只在自行启动的隔离栈内使用本地渠道目录，不发送邮件');
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  const base = '/api/v1/notifications/provider-profiles';
  const key = 'local.profile.' + Date.now().toString(36);
  const field = name => page.getByTestId('notification-profiles-' + name);
  const errors = [];
  const writes = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('request', request => {
    const path = new URL(request.url()).pathname;
    if (['POST', 'PUT'].includes(request.method()) && path.startsWith(base)) {
      writes.push([path, request.postDataJSON()]);
    }
  });

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /渠道配置/, '通知');
  await field('type').click();
  await page.getByRole('option', { name: 'email.smtp', exact: true }).click();
  await expect(field('receipt-mode')).toContainText('无回执');
  await field('key').fill(key);
  await field('create').click();
  await expect(page.locator('.el-message').filter({ hasText: /必填字段/ })).toBeVisible();
  expect(writes).toHaveLength(0);

  // 只写入配置和版本，不提供凭据，不创建绑定或发送意图。
  const config = { host: '127.0.0.1', port: 2525, secureSocketMode: 'starttls',
    username: 'local', fromAddress: 'local@example.test' };
  for (const [name, value] of Object.entries(config)) await field('field-' + name).fill(String(value));
  async function change(action, version) {
    const read = page.waitForResponse(response => response.request().method() === 'GET'
      && new URL(response.url()).pathname === base);
    await field(action).click();
    if (action === 'enable' || action === 'disable') {
      const dialog = page.getByRole('dialog');
      await expect(dialog).toContainText(action === 'enable' ? '不会自动' : '不会排空');
      await dialog.getByRole('button', { name: '确认', exact: true }).click();
    }
    const profile = (await (await read).json()).items.find(item => item.profileKey === key);
    expect(profile.version).toBe(version);
    await expect(field('save')).toBeEnabled();
    return profile;
  }
  const row = await change('create', 1);
  const path = base + '/' + row.id;
  expect(row.isEnabled).toBe(false);
  expect(row.latestPublishedVersionId).toBeNull();
  await field('field-port').fill('2526');
  await expect(field('publish')).toBeDisabled();
  await expect(field('enable')).toBeDisabled();
  await field('field-port').fill('2525');
  await expect(field('publish')).toBeEnabled();
  await field('field-port').fill('2526');
  const updated = await change('save', 2);
  expect(JSON.parse(updated.nonSecretConfigJson)).toEqual({ ...config, port: 2526 });
  const published = await change('publish', 3);
  expect(published.latestPublishedVersionId).toBeTruthy();
  expect((await change('enable', 4)).isEnabled).toBe(true);
  expect((await change('disable', 5)).isEnabled).toBe(false);
  expect(writes).toEqual([
    [base, { profileKey: key, providerTypeKey: 'email.smtp', nonSecretConfig: config, secretReference: null }],
    [path, { version: 1, nonSecretConfig: { ...config, port: 2526 }, secretReference: null }],
    [path + '/publish', { version: 2 }],
    [path + '/enable', { version: 3 }],
    [path + '/disable', { version: 4 }]
  ]);
  expect(errors).toEqual([]);
});
