import { expect, test } from '@playwright/test';

test('实物多件按同键重试并在成功后清空收件人信息', async ({ page }) => {
  const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
  const tenantId = id(2);
  const programId = id(3);
  const offer = { id: id(4), warehouseId: id(5), title: '测试实物', unitPrice: '30', available: 5, maxQuantity: 3, version: 2, listed: true };
  const order = { id: id(6), skuId: offer.id, warehouseId: offer.warehouseId, programId, unitPrice: '30', total: '60',
    quantity: 2, status: 'Ready', createdAtUtc: '2027-01-01T00:00:00Z' };
  const data = {
    '/auth/login': { accessToken: 'physical-wallet', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' },
    '/me': { id: id(1), username: 'buyer', displayName: '会员', tenantId, actorScope: 'host', scope: 'tenant:' + tenantId.replaceAll('-', ''),
      isSuperAdministrator: false, passwordChangeRequired: false, permissions: [
        'points.wallets.read', 'mall.physical_catalog.read', 'mall.quotes.create', 'mall.orders.create', 'mall.orders.read'
      ], sessionId: id(7), preferredLocale: 'zh-CN', profileVersion: 1 },
    '/points/me/accounts': { programId, productCode: 'physical', available: '100', frozen: '0', debt: '0', pending: '0', blocked: false, version: 1 },
    '/points/me/entries': [], '/points/me/batches': [], '/mall/physical/catalog': [offer],
    ['/mall/physical/orders/' + order.id]: order, ['/mall/physical/orders/' + order.id + '/after-sales']: [],
    ['/mall/physical/orders/' + order.id + '/shipments']: [
      { id: id(9), carrier: 'CARRIER', trackingNumber: 'TRACK-EXAMPLE', status: 'Shipped', units: [1], shippedAtUtc: order.createdAtUtc }
    ]
  };
  const attempts = [];
  await page.setViewportSize({ width: 390, height: 844 });
  await page.route('**/api/v1/**', route => {
    const req = route.request();
    const path = new URL(req.url()).pathname.slice('/api/v1'.length);
    if (path === '/mall/physical/quotes') {
      expect(req.postDataJSON()).toEqual({ skuId: offer.id, quantity: 2, regionCode: 'CN-SH' });
      return route.fulfill({ json: { offer, programId, quantity: 2, total: '60', balance: '100', eligible: true, requestId: id(8) } });
    }
    if (path === '/mall/physical/orders' && req.method() === 'POST') {
      attempts.push(req.postDataJSON());
      if (attempts.length === 1) return route.fulfill({ status: 503, json: { status: 503 } });
      return route.fulfill({ json: order });
    }
    return route.fulfill({ json: data[path] ?? [] });
  });
  await page.goto('/#/pages/identity/login');
  await page.getByRole('textbox').nth(0).fill('buyer');
  await page.getByRole('textbox').nth(1).fill('fixture');
  await page.getByTestId('login-submit').click();
  const panel = page.locator('.physical-mall');
  await panel.getByText('实物目录', { exact: true }).click();
  await panel.getByText('选择规格', { exact: true }).click();
  await panel.getByTestId('physical-quantity').getByRole('spinbutton').fill('2');
  await panel.getByTestId('physical-region').getByRole('textbox').fill('CN-SH');
  await panel.getByText('获取报价', { exact: true }).click();
  await expect(panel.getByText('总积分 60，可用 100')).toBeVisible();
  await panel.getByTestId('physical-recipient').getByRole('textbox').fill('模拟收件人');
  await panel.getByTestId('physical-phone').getByRole('textbox').fill('01055779911');
  await panel.getByTestId('physical-address').getByRole('textbox').fill('虚构路三号');
  await panel.getByText('确认兑换', { exact: true }).click();
  await expect(panel.getByText('操作未完成，请核对后重试')).toBeVisible();
  await panel.getByText('确认兑换', { exact: true }).click();
  await expect(panel.getByTestId('physical-recipient')).toHaveCount(0);
  expect(attempts).toHaveLength(2);
  expect(attempts[1]).toEqual(attempts[0]);
  expect(attempts[1]).toMatchObject({ requestId: id(8), quantity: 2, skuId: offer.id, unitPrice: '30', version: 2 });
  await panel.getByText('查看履约', { exact: true }).click();
  await expect(panel.getByText(/TRACK-EXAMPLE/)).toBeVisible();
  await expect(panel.getByText('模拟收件人')).toHaveCount(0);
  expect(await panel.evaluate(node => node.scrollWidth - node.clientWidth)).toBeLessThanOrEqual(1);
});
