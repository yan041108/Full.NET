import { expect, test } from '@playwright/test';
import { clickMainNavLink, loginAsHostAdmin } from './support/real-stack-auth.mjs';

for (const scenes of [true, false]) {
  const label = scenes ? '通知场景目录' : '通知发送配额';
  test(label + '在隔离栈按原版本编辑和停用', async ({ page }, testInfo) => {
    test.skip(testInfo.project.metadata.clientKind !== 'vue' || process.env.FULLNET_E2E_SKIP_BOOTSTRAP === '1',
      '只在自行启动的隔离栈中创建测试声明，不生成通知或调用外部渠道');
    const base = '/api/v1/notifications/' + (scenes ? 'producer-scenes' : 'quotas');
    const field = name => page.getByTestId('governance-' + name);
    const key = '000.local.' + Date.now().toString(36);
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('request', req => {
      const path = new URL(req.url()).pathname;
      if (path.startsWith(base) && req.method() !== 'GET') writes.push([req.method(), path, req.postDataJSON()]);
    });
    const receipt = async (path, method, action) => {
      const pending = page.waitForResponse(res => new URL(res.url()).pathname === path && res.request().method() === method);
      await action();
      const response = await pending;
      expect(response.status()).toBe(path === base && method === 'POST' ? 201 : 200);
      return response.json();
    };
    await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
    await loginAsHostAdmin(page);
    await clickMainNavLink(page, scenes ? /通知场景目录/ : /发送配额/, '通知');
    if (!scenes) await page.setViewportSize({ width: 390, height: 844 });
    await field('create').click();
    if (scenes) {
      await field('producer').fill(key);
      await field('scene').fill('registered');
      await expect(field('emergency').locator('.el-switch__core')).toBeVisible();
    } else {
      await field('value').fill(key);
      await field('window').fill('2.5');
      await field('save').click();
      await expect(page.getByText(/窗口长度和发送上限须为/)).toBeVisible();
      await expect(field('window')).toHaveValue('2.5');
      expect(writes).toEqual([]);
      await field('window').fill('120');
    }
    const created = await receipt(base, 'POST', () => field('save').click());
    expect(created).toMatchObject({ isEnabled: true, version: 1 });
    const row = page.getByRole('row').filter({ hasText: key });
    await expect(row).toBeVisible();
    await row.getByTestId('governance-edit').click();
    if (scenes) {
      await expect(field('producer')).toBeDisabled();
      await field('category').click();
      await page.getByRole('option', { name: 'mandatory', exact: true }).click();
      await field('emergency').click();
    } else {
      await expect(field('value')).toBeDisabled();
      await field('limit').fill('222');
    }
    const path = base + '/' + created.id;
    const edited = await receipt(path, 'PUT', () => field('save').click());
    expect(edited).toMatchObject({ id: created.id, version: 2, isEnabled: true });
    await expect(row).toContainText(scenes ? 'mandatory' : '222 / 120s');
    const toggle = row.getByTestId('governance-toggle');
    await toggle.click();
    const dialog = page.getByRole('dialog').filter({ hasText: key });
    await expect(dialog).toContainText('停用');
    await dialog.getByRole('button', { name: /取\s*消/ }).click();
    await expect(dialog).not.toBeVisible();
    expect(writes).toHaveLength(2);
    await toggle.click();
    const disabled = await receipt(path + '/enabled', 'POST', () => dialog.getByRole('button', { name: /停\s*用/ }).click());
    expect(disabled).toMatchObject({ id: created.id, version: 3, isEnabled: false });
    await expect(row).toContainText('否');
    const result = await receipt(base, 'GET', () => field('refresh').click());
    expect(result.items).toContainEqual(disabled);
    expect(writes).toEqual([
      ['POST', base, scenes
        ? { producerKey: key, sceneKey: 'registered', policyCategoryKey: 'transactional', allowedChannelKeys: ['inbox'], emergencyOverrideAllowed: false }
        : { dimensionKey: 'provider', dimensionValue: key, windowSeconds: 120, maxCount: 100 }],
      ['PUT', path, scenes
        ? { policyCategoryKey: 'mandatory', allowedChannelKeys: ['inbox'], emergencyOverrideAllowed: true, version: 1 }
        : { windowSeconds: 120, maxCount: 222, version: 1 }],
      ['POST', path + '/enabled', { isEnabled: false, version: 2 }]
    ]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
