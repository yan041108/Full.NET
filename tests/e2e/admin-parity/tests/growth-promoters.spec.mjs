import { expect, test } from '@playwright/test';

async function openReview(page, canReview) {
  const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
  const tenantId = id(2);
  const application = { id: id(4), userId: id(5), termsVersion: 2, status: 'Pending', version: 1, createdAtUtc: '2026-12-30T00:00:00Z' };
  const requests = [];
  await page.setViewportSize({ width: canReview ? 390 : 1440, height: 844 });
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
    document.cookie = 'fullnet-csrf=promoters; Path=/; SameSite=Lax';
  });
  await page.route('**/api/v1/**', route => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.slice('/api/v1'.length);
    const json = body => route.fulfill({ json: body });
    if (path === '/auth/refresh') return json({ accessToken: 'promoters', tokenType: 'Bearer',
      expiresAtUtc: new Date(Date.now() + 3600000).toISOString() });
    if (path === '/me') return json({ id: id(1), username: 'local', displayName: '审核人', tenantId, actorScope: 'host',
      scope: 'tenant:' + tenantId.replaceAll('-', ''), isSuperAdministrator: false, passwordChangeRequired: false,
      sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1, permissions: ['identity.navigation.read',
        'points.programs.read', 'growth.promoters.read', ...(canReview ? ['growth.promoters.review'] : [])] });
    if (path === '/navigation') return json([{ id: 'points-programs', parentId: null, routeName: 'points-programs',
      componentKey: 'points-programs', path: '/points/programs', title: '积分管理', caption: '积分管理', icon: 'coins',
      order: 1, requiredPermission: 'points.programs.read', children: [] }]);
    if (path === '/tenancy/available' || path === '/points/programs') return json([]);
    if (path.endsWith('/unread-count')) return json({ unreadCount: 0 });
    const root = '/growth/promoter-applications';
    if (path === root) return json(url.searchParams.get('status') === application.status ? [application] : []);
    if (path === root + '/' + application.id + '/decisions' && canReview && request.method() === 'POST') {
      requests.push(request.postDataJSON());
      application.status = 'Approved';
      application.version = 2;
      return json(application);
    }
    return route.fulfill({ status: 404, json: { status: 404 } });
  });
  await page.goto('/#/points/programs');
  return requests;
}

test('推广资格审核绑定条款、版本和审核依据', async ({ page }) => {
  const requests = await openReview(page, true);
  const panel = page.locator('.promoter-review');
  await expect(panel).toContainText('条款版本 2');
  await panel.getByText('处置申请', { exact: true }).click();
  const submit = panel.getByRole('button', { name: '确认处置' });
  await expect(submit).toBeDisabled();
  await panel.getByRole('textbox', { name: '填写向本人展示的依据' }).fill('成员资格符合条款');
  await submit.click();
  await expect(panel).toContainText('本页没有推广申请');
  expect(requests).toEqual([{ version: 1, status: 'Approved', note: '成员资格符合条款' }]);
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
});

test('推广只读人员可以看待审申请', async ({ page }) => {
  const requests = await openReview(page, false);
  const panel = page.locator('.promoter-review');
  await expect(panel).toContainText('条款版本 2');
  await expect(panel.getByRole('button', { name: '处置申请' })).toHaveCount(0);
  expect(requests).toEqual([]);
});
