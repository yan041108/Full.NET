import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const tenantId = id(2);
const warehouse = { id: id(4), code: 'WH-TEST', regionCode: 'CN-SH', operatorId: id(1) };
const order = { id: id(5), skuId: id(6), warehouseId: warehouse.id, programId: id(7), unitPrice: '30', total: '90',
  quantity: 3, status: 'Ready', createdAtUtc: '2027-01-01T00:00:00Z' };

for (const width of [1440, 390]) {
  test('原仓库读取后关闭地址并提交独立拦截凭证 ' + width, async ({ page }) => {
    const errors = [];
    const writes = [];
    const sale = { id: id(8), orderId: order.id, unitNumber: 3, kind: 'Cancel', status: 'Pending',
      disposition: null, createdAtUtc: order.createdAtUtc };
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=physical-fixture; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/**', route => {
      const request = route.request();
      const path = new URL(request.url()).pathname.slice('/api/v1'.length);
      const root = '/mall/physical';
      const json = body => route.fulfill({ json: body });
      if (path === '/auth/refresh') return json({ accessToken: 'physical-fixture', tokenType: 'Bearer',
        expiresAtUtc: new Date(Date.now() + 3600000).toISOString() });
      if (path === '/me') return json({ id: id(1), username: 'keeper', displayName: '仓库经办', tenantId, actorScope: 'host',
        scope: 'tenant:' + tenantId.replaceAll('-', ''), isSuperAdministrator: false, passwordChangeRequired: false,
        sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1, permissions: [
          'identity.navigation.read', 'points.programs.read', 'mall.shipments.create', 'mall.addresses.reveal', 'mall.physical_after_sales.approve'
        ] });
      if (path === '/navigation') return json([{ id: 'points-programs', parentId: null, routeName: 'points-programs',
        componentKey: 'points-programs', path: '/points/programs', title: '积分管理', caption: '积分管理', icon: 'coins',
        order: 1, requiredPermission: 'points.programs.read', children: [] }]);
      if (path === '/tenancy/available' || path === '/points/programs') return json([]);
      if (path.endsWith('/unread-count')) return json({ unreadCount: 0 });
      if (path === root + '/my-warehouses') return json([warehouse]);
      const warehousePath = root + '/warehouses/' + warehouse.id;
      const orderPath = warehousePath + '/orders/' + order.id;
      if (path === warehousePath + '/orders') return json([order]);
      if (path === orderPath + '/after-sales') return json([sale]);
      if (path === orderPath + '/address-accesses') {
        expect(request.method()).toBe('POST');
        writes.push('address');
        return route.fulfill({ headers: { 'cache-control': 'private, no-store' },
          json: { regionCode: warehouse.regionCode, recipient: '测试收件人', phone: '01055779911', detail: '虚构路三号' } });
      }
      if (path === warehousePath + '/after-sales/' + sale.id + '/decisions') {
        const input = request.postDataJSON();
        expect(input).toEqual({ disposition: 'Intercepted', receiptRef: 'WH-PROOF-123' });
        writes.push('review');
        Object.assign(sale, { status: 'Approved', disposition: 'Intercepted' });
        return json(sale);
      }
      return route.fulfill({ status: 404, json: { status: 404 } });
    });

    await page.goto('/#/points/programs');
    const desk = page.locator('.physical-desk');
    await desk.getByRole('combobox').press('ArrowDown');
    await page.getByRole('option', { name: 'WH-TEST · CN-SH' }).click();
    await desk.getByRole('button', { name: '查看原单' }).click();
    await expect(desk.getByText('虚构路三号', { exact: false })).toHaveCount(0);
    await desk.getByRole('button', { name: '读取收件信息' }).click();
    await expect(desk.getByText('虚构路三号', { exact: false })).toBeVisible();
    await desk.getByRole('button', { name: '关闭收件信息' }).click();
    await expect(desk.getByText('虚构路三号', { exact: false })).toHaveCount(0);
    await desk.getByRole('button', { name: '核查售后' }).click();
    const decision = desk.locator('form').last();
    await decision.getByRole('combobox').press('ArrowDown');
    await page.getByRole('option', { name: '确认未出库' }).click();
    await decision.getByRole('textbox').last().fill('WH-PROOF-123');
    await decision.locator('button[type="submit"]').click();
    await expect(desk.getByText('已核准', { exact: false })).toBeVisible();
    expect(writes).toEqual(['address', 'review']);
    expect(await desk.evaluate(node => node.scrollWidth - node.clientWidth)).toBeLessThanOrEqual(1);
    expect(errors).toEqual([]);
  });
}
