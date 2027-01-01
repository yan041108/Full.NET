import { expect, test } from '@playwright/test';


const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const programId = id(4);
const tenantId = id(2);


async function preparePage(page, width, approve = true) {
  const appeal = { id: id(8), orderId: id(9), title: '示例读物', reason: '缺少章节', price: '30',
    status: 'Appealed', reviewNote: '', createdAtUtc: '2026-12-30T00:00:00Z' };
  const writes = [];
  const createdAtUtc = '2026-12-30T00:00:00Z';
  const order = { id: id(5), title: '待核查的读物', skuId: id(7), programId, price: '40', version: 1, status: 'Granted', createdAtUtc };
  const inspection = { order, pointsStatus: 'Consumed', decision: 'Retry', retryAfterUtc: createdAtUtc, history: [] };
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
        'points.programs.read', 'mall.inventory.read', 'mall.inventory.publish', 'mall.inventory.revise',
        'mall.appeals.read', 'mall.orders.inspect', ...(approve ? ['mall.after_sales.approve', 'mall.orders.recover'] : [])] });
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
    const operations = '/mall/operations/orders';
    if (path === operations) return json([order]);
    if (path === operations + '/' + order.id) return json(inspection);
    if (path === operations + '/' + order.id + '/retries') {
      expect(request.method()).toBe('POST');
      const input = request.postDataJSON();
      expect(input).toEqual({ orderStatus: 'Granted', pointsStatus: 'Consumed', attemptNo: 1, reason: '扣分回执丢失' });
      inspection.decision = 'Waiting';
      inspection.history = [{ ...input, actorId: id(1), createdAtUtc }];
      return json({ orderId: order.id, attemptNo: 1 });
    }
    if (path === '/mall/appeals') return json([appeal]);
    if (path === '/mall/appeals/' + appeal.id + '/decisions') {
      const { outcome, note } = request.postDataJSON();
      expect(note).toBe('核实完毕');
      expect(outcome).toBe(width === 390 ? 'Reject' : 'Approve');
      appeal.status = outcome === 'Reject' ? 'AppealDenied' : 'AppealRefunding';
      appeal.reviewNote = note;
      return json(appeal);
    }
    const root = '/mall/inventory';
    if (path === root && request.method() === 'GET') return json(item ? [item] : []);
    if (path === root && request.method() === 'POST') {
      const draft = request.postDataJSON();
      expect(draft).toMatchObject({ category: '实践', title: '一本书', bodyText: '正文', price: '30', capacity: 1 });
      item = { capacity: 1, reserved: 0, sold: 0, offer: { id: id(7), category: '实践', title: '一本书',
        price: '30', available: 1, version: 1, listed: true } };
      return json(item);
    }
    if (path === root + '/' + id(7) + '/revisions') {
      expect(request.postDataJSON()).toEqual({ version: 1, capacity: 1, price: '50', listed: false });
      item.offer = { ...item.offer, price: '50', listed: false, version: 2 };
      return json(item);
    }
    return route.fulfill({ status: 404, json: { status: 404 } });
  });
  await page.goto('/#/points/programs');
  return { errors, writes };
}

for (const width of [1440, 390]) {
  test('上架读物，提交调价及下架版本 ' + width, async ({ page }) => {
    const { errors, writes } = await preparePage(page, width);
    const panel = page.locator('.mall-inventory');
    for (const [field, value] of [['category', '实践'], ['name', '一本书'], ['price', '30']])
      await panel.locator('[data-testid="mall-' + field + '"] input, input[data-testid="mall-' + field + '"]').fill(value);
    await panel.locator('textarea').fill('正文');
    await panel.getByText('上架读物', { exact: true }).click();
    const item = panel.locator('article');
    await expect(item).toContainText('实践 · 一本书');
    await item.locator('input[inputmode="numeric"]').first().fill('50');
    await item.getByText('允许兑换', { exact: true }).click();
    await item.getByText('保存新版本', { exact: true }).click();
    await expect.poll(() => writes.length).toBe(2);
    await expect(item.getByRole('checkbox')).not.toBeChecked();
    expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    expect(errors).toEqual([]);
  });

  test('裁决申诉并展示退分或驳回状态 ' + width, async ({ page }) => {
    const { errors, writes } = await preparePage(page, width);
    const panel = page.locator('.mall-appeals');
    const approve = width !== 390;
    await expect(panel).toContainText('缺少章节');
    await panel.getByText(approve ? '批准退分' : '驳回申诉', { exact: true }).click();
    const confirm = panel.getByRole('button', { name: approve ? '确认批准退分' : '确认驳回' });
    await expect(confirm).toBeDisabled();
    await panel.locator('textarea').fill('核实完毕');
    await confirm.click();
    await expect(panel).toContainText(approve ? '退分处理中' : '申诉已驳回');
    await expect(panel).toContainText('核实完毕');
    expect(writes).toHaveLength(1);
    expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    expect(errors).toEqual([]);
  });
}

test('查看申诉权限不授予裁决', async ({ page }) => {
  const { writes } = await preparePage(page, 1440, false);
  const panel = page.locator('.mall-appeals');
  await expect(panel).toContainText('缺少章节');
  await expect(panel.getByText('批准退分', { exact: true })).toHaveCount(0);
  await expect(panel.getByText('驳回申诉', { exact: true })).toHaveCount(0);
  const desk = page.locator('.mall-recovery');
  await desk.locator('article').getByText('核查原单').click();
  await expect(desk).toContainText('已扣分');
  await expect(desk.getByText('确认重投原单')).toHaveCount(0);
  expect(writes).toHaveLength(0);
});

for (const width of [1440, 390]) {
  test('查原单，核对状态并按原单重投 ' + width, async ({ page }) => {
    const { writes, errors } = await preparePage(page, width);
    const desk = page.locator('.mall-recovery');
    await expect(desk).toContainText('待核查的读物');
    await desk.locator('form input').fill(id(5));
    await desk.locator('form').getByText('核查原单').click();
    await expect(desk.locator('section')).toContainText('积分 · 已扣分');
    const submit = desk.getByRole('button', { name: '确认重投原单' });
    await expect(submit).toBeDisabled();
    await desk.locator('textarea').fill('扣分回执丢失');
    await submit.click();
    await expect(desk.locator('section')).toContainText('最早可重投时间');
    await expect(desk.locator('section article')).toContainText('扣分回执丢失');
    await expect(submit).toHaveCount(0);
    expect(writes).toEqual(['/mall/operations/orders/' + id(5) + '/retries']);
    expect(await desk.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    expect(errors).toEqual([]);
  });
}
