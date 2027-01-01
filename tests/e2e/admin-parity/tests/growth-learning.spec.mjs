import { expect, test } from '@playwright/test';


const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const programId = id(4);
const tenantId = id(2);
const createdAtUtc = '2026-12-30T12:00:00Z';

async function preparePage(page, width) {
  const writes = [];
  let item;
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.setViewportSize({ width, height: 844 });
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
    document.cookie = 'fullnet-csrf=local-history; Path=/; SameSite=Lax';
  });
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.slice('/api/v1'.length);
    const json = body => route.fulfill({ json: body });
    if (path === '/auth/refresh') return json({ accessToken: 'local-history', tokenType: 'Bearer',
      expiresAtUtc: new Date(Date.now() + 3600000).toISOString() });
    if (request.method() !== 'GET') writes.push(path);
    if (path === '/me') return json({ id: id(1), username: 'local', displayName: '核查人员', tenantId, actorScope: 'host',
      scope: 'tenant:' + tenantId.replaceAll('-', ''), isSuperAdministrator: false, passwordChangeRequired: false,
      sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1, permissions: ['identity.navigation.read',
        'points.programs.read', 'growth.campaigns.read', 'growth.campaigns.create', 'growth.campaigns.simulate'] });
    if (path === '/navigation') return json([{ id: 'points-programs', parentId: null, routeName: 'points-programs',
      componentKey: 'points-programs', path: '/points/programs', title: '积分管理', caption: '积分管理', icon: 'coins',
      order: 1, requiredPermission: 'points.programs.read', children: [] }]);
    if (path === '/tenancy/available') return json([]);
    if (path.endsWith('/unread-count')) return json({ unreadCount: 0 });
    if (path === '/points/programs') {
      const plan = { id: programId, productCode: 'school', status: 'Active',
        budgetLimit: '90', reserved: '0', issued: '30', validDays: 30, version: 8, createdById: id(6) };
      return json([plan]);
    }
    const root = '/growth/campaigns';
    const source = { version: 1, timeZoneId: 'UTC', allowedRegions: ['CN-SH', 'CN-BJ'], loginClient: 'web', learningCourseId: id(7),
      fromUtc: '2026-01-01T00:00:00Z', untilUtc: '2099-01-01T00:00:00Z' };
    if (path === root && request.method() === 'GET')
      return json({ programId, sources: [source], items: item ? [item] : [] });
    if (path === root && request.method() === 'POST') {
      const draft = request.postDataJSON();
      expect(draft).toMatchObject({ learningCourseId: id(7), budgetLimit: '20', regionCode: 'CN-SH', stackingMode: 'LoginLearning', loginAmount: '2', workflowAmount: '0', sourceVersion: 1 });
      expect(draft).not.toHaveProperty('learningAmount');
      item = { ...draft, id: id(5), versionNo: 1, status: 'Draft', createdAtUtc, createdById: id(1),
        timeZoneId: 'UTC', sampleLogins: '0', sampleWorkflows: '0', sampleLearning: '0', estimatedPoints: '0' };
      return json(item);
    }
    if (path === root + '/' + id(5) + '/simulations') {
      expect(request.postDataJSON()).toEqual({ programId, versionNo: 1 });
      item = { ...item, status: 'Simulated', simulatedAtUtc: createdAtUtc, sampleLearning: '7', estimatedPoints: '21' };
      return json(item);
    }
    return route.fulfill({ status: 404, json: { status: 404 } });
  });
  await page.goto('/#/points/programs');
  return { errors, writes };
}

for (const width of [1440, 390]) {
  test('选择授权课程并试算每日学习奖励 ' + width, async ({ page }) => {
    const { errors, writes } = await preparePage(page, width);
    const panel = page.locator('.campaigns');
    const course = panel.getByRole('checkbox', { name: '+3 · ' + id(7) });
    await expect(course).not.toBeChecked();
    await panel.getByText('+3 · ' + id(7), { exact: true }).click();
    await expect(course).toBeChecked();
    await panel.getByTestId('campaign-region').locator('.el-select__wrapper').click();
    await page.locator('.el-select-dropdown__item:visible').filter({ hasText: 'CN-SH' }).click();
    await panel.getByTestId('campaign-mode').locator('.el-select__wrapper').click();
    await page.locator('.el-select-dropdown__item:visible').filter({ hasText: '登录与学习互斥' }).click();
    await panel.getByTestId('campaign-limit').fill('20');
    await panel.getByRole('button', { name: '创建草稿' }).click();
    await panel.getByRole('button', { name: '试算成本' }).click();
    await expect(panel.locator('article')).toContainText('CN-SH · 登录与学习互斥');
    await expect(panel.locator('.trial')).toContainText('7 × 3 = 21');
    await expect(panel.locator('.over')).toBeVisible();
    expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    expect(writes).toEqual(['/growth/campaigns', '/growth/campaigns/' + id(5) + '/simulations']);
    expect(errors).toEqual([]);
  });
}
