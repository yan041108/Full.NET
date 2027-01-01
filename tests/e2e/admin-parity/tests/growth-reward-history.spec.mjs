import { expect, test } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const programId = id(4);
const tenantId = id(2);
const createdAtUtc = '2026-12-30T12:00:00Z';
const reward = { id: id(5), amount: '3', activityDate: 20261230, createdAtUtc };
const scope = { programId, historical: true, status: 'Submitted', kind: 'Checkin' };

async function preparePage(page, width, switching = false) {
  const writes = [];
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
        'points.programs.read', 'growth.rewards.read', 'growth.rewards.recover',
        ...(switching ? ['points.programs.clear', 'points.budgets.approve'] : [])] });
    if (path === '/navigation') return json([{ id: 'points-programs', parentId: null, routeName: 'points-programs',
      componentKey: 'points-programs', path: '/points/programs', title: '积分管理', caption: '积分管理', icon: 'coins',
      order: 1, requiredPermission: 'points.programs.read', children: [] }]);
    if (path === '/tenancy/available') return json([]);
    if (path.endsWith('/unread-count')) return json({ unreadCount: 0 });
    if (path === '/points/programs') {
      const plan = { id: programId, productCode: 'school', status: 'Archived',
        budgetLimit: '90', reserved: '0', issued: '30', validDays: 30, version: 8, createdById: id(6) };
      return json(switching ? [{ ...plan, id: id(8), status: 'Draft', version: 1 }, { ...plan, status: 'Paused' }] : [plan]);
    }
    if (switching && path === '/points/programs/' + id(8) + '/switches') {
      expect(request.postDataJSON()).toEqual({ previousId: programId, previousVersion: 8, version: 1 });
      return route.fulfill({ status: 409, contentType: 'application/problem+json',
        json: { status: 409, code: 'points.growth.unsettled' } });
    }
    if (path.startsWith('/growth/rewards')) {
      expect(url.searchParams.get('programId')).toBe(programId);
      expect(url.searchParams.get('kind')).toBe('Checkin');
      if (path === '/growth/rewards') return json({ ...scope, historical: !switching, items: [reward] });
      expect(path).toBe('/growth/rewards/' + reward.id);
      const cursor = url.searchParams.get('beforeAttempt');
      if (cursor) expect(cursor).toBe('2');
      const history = Array.from({ length: cursor ? 1 : 20 }, (_, i) => ({
        attemptNo: cursor ? 1 : 21 - i, actionCode: 'Retry', previousStatus: 'Submitted', nextStatus: 'Submitted',
        operatorId: id(7), createdAtUtc
      }));
      return json({ ...scope, reward, decision: 'Historical', attemptNo: 21, history, nextBefore: cursor ? null : 2 });
    }
    return route.fulfill({ status: 404, json: { status: 404 } });
  });
  await page.goto('/#/points/programs');
  return { writes, errors };
}

for (const width of [1440, 390]) {
  test('计划切换被未决奖励阻止，可定位原计划且不会自动重试 ' + width, async ({ page }) => {
    const { writes, errors } = await preparePage(page, width, true);
    await page.getByRole('button', { name: /批准新计划并清算旧计划/ }).click();
    await page.locator('.el-message-box .el-button--primary').click();
    const alert = page.locator('.settlement-alert');
    await expect(alert).toContainText(programId);
    await expect(alert).toContainText('增长奖励尚未核清');
    expect(await alert.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    await alert.getByRole('button').press('Enter');
    await expect(page.locator('.reward-inspection article')).toContainText(reward.id);
    await expect(alert).toHaveCount(0);
    expect(writes).toEqual(['/points/programs/' + id(8) + '/switches']);
    expect(errors).toEqual([]);
  });

  test('历史奖励可按键盘查单、分页且没有写入入口 ' + width, async ({ page }) => {
    const { writes, errors } = await preparePage(page, width);
    const panel = page.locator('.reward-inspection');
    await expect(panel.getByText(/历史计划只读/)).toBeVisible();
    await expect(panel.locator('article')).toHaveCount(1);
    const search = panel.locator('form input');
    await search.fill(reward.id);
    await search.press('Enter');
    await expect(panel.locator('.history li')).toHaveCount(20);
    await panel.getByText('更早的记录').click();
    await expect(panel.locator('.history li')).toHaveCount(1);
    await expect(panel.locator('.history li')).toContainText('#1 ·');
    await expect(panel.locator('section button')).toHaveCount(1);
    await expect(panel.getByText('返回最新记录')).toBeVisible();
    expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    const audit = await new AxeBuilder({ page }).include('.reward-inspection')
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze();
    expect(audit.violations.map(v => [v.id, v.nodes.map(n => n.target)])).toEqual([]);
    await panel.getByText('返回最新记录').click();
    await expect(panel.locator('.history li')).toHaveCount(20);
    expect(writes).toEqual([]);
    expect(errors).toEqual([]);
  });
}
