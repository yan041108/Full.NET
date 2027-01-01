import { expect, test } from '@playwright/test';


const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const programId = id(4);
const tenantId = id(2);
const createdAtUtc = '2026-12-30T12:00:00Z';

async function preparePage(page, width, review) {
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
        'points.programs.read', 'growth.merge_cases.read',
        ...(review ? ['growth.merge_cases.review'] : [])] });
    if (path === '/navigation') return json([{ id: 'points-programs', parentId: null, routeName: 'points-programs',
      componentKey: 'points-programs', path: '/points/programs', title: '积分管理', caption: '积分管理', icon: 'coins',
      order: 1, requiredPermission: 'points.programs.read', children: [] }]);
    if (path === '/tenancy/available') return json([]);
    if (path.endsWith('/unread-count')) return json({ unreadCount: 0 });
    if (path === '/points/programs') {
      const plan = { id: programId, productCode: 'school', status: 'Archived',
        budgetLimit: '90', reserved: '0', issued: '30', validDays: 30, version: 8, createdById: id(6) };
      return json([plan]);
    }
    const root = '/growth/merge-cases';
    const item = { id: id(5), claimCount: 2, createdAtUtc, status: 'Open' };
    if (path === root) {
      expect(url.searchParams.get('status')).toBe('Open');
      return json({ status: 'Open', productCode: 'school', items: writes.length ? [] : [item] });
    }
    if (path === root + '/' + item.id) {
      const claim = { programId, activityDate: 20261230, rewardId: id(6), aligned: true,
        status: 'Approved', pointsStatus: 'Approved' };
      return json({ productCode: 'school', item, action: 'Escalate', claims: [claim, { ...claim, rewardId: id(7) }] });
    }
    if (path === root + '/' + item.id + '/reviews') {
      expect(request.method()).toBe('POST');
      expect(request.postDataJSON()).toEqual({ action: 'Escalate' });
      return json({ ...item, status: 'Escalated', reviewerId: id(1), reviewedAtUtc: createdAtUtc });
    }
    return route.fulfill({ status: 404, json: { status: 404 } });
  });
  await page.goto('/#/points/programs');
  return { errors, writes };
}

for (const width of [1440, 390]) {
  for (const review of [true, false]) {
    test('归并冲突工单 · ' + (review ? '确认标记待账务核查 ' : '只读禁止复核 ') + width, async ({ page }) => {
      const { writes, errors } = await preparePage(page, width, review);
      const panel = page.locator('.merge-cases');
      await panel.getByRole('button', { name: '核查工单' }).press('Enter');
      await expect(panel.locator('li')).toHaveCount(2);
      await expect(panel.locator('li').last()).toContainText(id(7));
      expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
      const action = panel.getByRole('button', { name: '标记待账务核查' });
      if (review) {
        await action.click();
        await page.locator('.el-message-box .el-button--primary').click();
        await expect(panel).toContainText('此状态下暂无工单');
      } else await expect(action).toHaveCount(0);
      expect(writes).toEqual(review ? ['/growth/merge-cases/' + id(5) + '/reviews'] : []);
      expect(errors).toEqual([]);
    });
  }
}
