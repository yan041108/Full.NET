import { expect, test } from '@playwright/test';

test('单件报价、同键重试、本人订单与完成后阅读', async ({ page }) => {
  const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
  const tenantId = id(2);
  const programId = id(3);
  const offer = { id: id(4), category: '实践', title: '一本书', price: '40', version: 2, listed: true, available: 1 };
  const order = { id: id(5), title: offer.title, skuId: offer.id, programId, price: '40', version: 2,
    status: 'Pending', createdAtUtc: '2026-12-30T00:00:00Z' };
  const pending = { ...order, id: id(8), skuId: id(9), title: '另一本书' };
  const unopened = { ...order, id: id('b'), skuId: id('c'), title: '待退读物', status: 'Unread' };
  let refunds = 0;
  let opens = 0;
  let cancellations = 0;
  let noPlan = false;
  const appeal = { id: id('d'), orderId: order.id, title: order.title, reason: '内容不全', status: 'Appealed',
    reviewNote: '', createdAtUtc: order.createdAtUtc, price: order.price };
  const submitted = [];
  const responses = {
    '/auth/login': { accessToken: 'wallet-test', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' },
    '/me': { id: id(1), username: 'wallet', displayName: '会员', tenantId, actorScope: 'host',
      scope: 'tenant:' + tenantId.replaceAll('-', ''), isSuperAdministrator: false, passwordChangeRequired: false,
      permissions: ['points.wallets.read','mall.catalog.read','mall.orders.read','mall.orders.create','mall.orders.cancel','mall.quotes.create','mall.readings.read','mall.readings.open','mall.orders.refund','mall.appeals.create'],
      sessionId: id(7), preferredLocale: 'zh-CN', profileVersion: 1 },
    '/points/me/accounts': { programId, productCode: 'education', available: '100', frozen: '0', debt: '0', pending: '0', blocked: false, version: 1 },
    '/points/me/entries': [], '/points/me/batches': [], '/mall/catalog': [offer], '/mall/orders': [order],
    ['/mall/orders/' + order.id + '/reading']: { text: '读物正文只显示为纯文本。' }
  };
  await page.route('**/api/v1/**', route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.slice('/api/v1'.length);
    if (noPlan && path === '/points/me/accounts') return route.fulfill({ status: 404, json: { status: 404 } });
    if (path === '/mall/orders/' + pending.id + '/cancellations') {
      expect(request.method()).toBe('POST');
      cancellations++;
      pending.status = 'Cancelling';
      if (cancellations === 1) return route.fulfill({ status: 503, json: { status: 503 } });
      return route.fulfill({ json: pending });
    }
    if (path === '/mall/orders/' + order.id + '/openings') {
      expect(request.method()).toBe('POST');
      opens++;
      order.status = 'Completed';
      return route.fulfill({ json: order });
    }
    if (path === '/mall/orders/' + unopened.id + '/refunds') {
      expect(request.method()).toBe('POST');
      refunds++;
      unopened.status = 'Refunding';
      if (refunds === 1) return route.fulfill({ status: 503, json: { status: 503 } });
      return route.fulfill({ json: unopened });
    }
    if (path === '/mall/orders/' + order.id + '/appeal') {
      if (request.method() === 'POST') {
        expect(request.postDataJSON()).toEqual({ reason: appeal.reason });
        order.status = 'Appealed';
      }
      return route.fulfill({ json: appeal });
    }
    if (path === '/mall/quotes') {
      expect(request.postDataJSON()).toEqual({ skuId: offer.id, quantity: 1 });
      return route.fulfill({ json: { offer, programId, quantity: 1, requestId: id(6), eligible: true, balance: '100' } });
    }
    if (path === '/mall/orders' && request.method() === 'POST') {
      submitted.push(request.postDataJSON());
      if (submitted.length === 1) return route.fulfill({ status: 503, json: { status: 503 } });
      return route.fulfill({ json: order });
    }
    return route.fulfill({ json: responses[path] ?? {} });
  });
  await page.goto('/#/pages/identity/login');
  await page.getByRole('textbox').nth(0).fill('wallet');
  await page.getByRole('textbox').nth(1).fill('test');
  await page.getByTestId('login-submit').click();
  const panel = page.locator('.mall');
  await panel.getByText('积分商城', { exact: true }).click();
  await panel.getByText('核对报价').click();
  await panel.getByText('确认兑换 · 40').click();
  await expect(panel.getByText(/操作未确认/)).toBeVisible();
  await panel.getByText('确认兑换 · 40').click();
  await expect(panel.getByText(/等待冻结/)).toBeVisible();
  await expect(panel.getByText('阅读', { exact: true })).toHaveCount(0);
  expect(submitted).toHaveLength(2);
  expect(submitted[0]).toEqual({ skuId: offer.id, requestId: id(6), quantity: 1, programId, price: '40', version: 2 });
  expect(submitted[1]).toEqual(submitted[0]);
  order.status = 'Unread';
  await panel.getByText('刷新', { exact: true }).click();
  await panel.getByText('首次打开', { exact: true }).click();
  await expect(panel.getByText(/不能再自助退分/)).toBeVisible();
  expect(opens).toBe(0);
  await panel.getByText('确认打开', { exact: true }).click();
  await expect(panel.getByText('读物正文只显示为纯文本。')).toBeVisible();
  await expect(panel.getByText('取消兑换', { exact: true })).toHaveCount(0);
  expect(opens).toBe(1);
  await expect(panel.getByText('申请退分', { exact: true })).toHaveCount(0);
  responses['/mall/orders'].push(unopened);
  await panel.getByText('刷新', { exact: true }).click();
  await panel.getByText('申请退分', { exact: true }).click();
  await expect(panel.getByText(/撤销阅读权/)).toBeVisible();
  await panel.getByText('确认退分', { exact: true }).click();
  await expect(panel.getByText(/操作未确认/)).toBeVisible();
  await panel.getByText('确认退分', { exact: true }).click();
  await expect(panel.getByText(/退分处理中/)).toBeVisible();
  expect(refunds).toBe(2);
  await expect(panel.getByText('首次打开', { exact: true })).toHaveCount(0);
  unopened.status = 'Refunded';
  await panel.getByText('刷新', { exact: true }).click();
  await expect(panel.getByText(/已退回/)).toBeVisible();
  responses['/mall/orders'].push(pending);
  await panel.getByText('刷新', { exact: true }).click();
  await panel.getByText('取消兑换', { exact: true }).click();
  await panel.getByText('保留订单', { exact: true }).click();
  expect(cancellations).toBe(0);
  await panel.getByText('取消兑换', { exact: true }).click();
  await expect(panel.getByText(/按原有效期退回/)).toBeVisible();
  await panel.getByText('确认取消', { exact: true }).click();
  await expect(panel.getByText(/操作未确认/)).toBeVisible();
  await panel.getByText('确认取消', { exact: true }).click();
  await expect(panel.getByText(/取消处理中/)).toBeVisible();
  expect(cancellations).toBe(2);
  pending.status = 'Cancelled';
  await panel.getByText('刷新', { exact: true }).click();
  await expect(panel.getByText(/已取消/)).toBeVisible();
  await expect(panel.getByText('取消兑换', { exact: true })).toHaveCount(0);
  await expect(panel.getByText('阅读', { exact: true })).toHaveCount(1);
  noPlan = true;
  await page.getByText('当前钱包', { exact: true }).click();
  await expect(panel.getByText('积分商城', { exact: true })).toHaveCount(0);
  await panel.getByText('兑换记录', { exact: true }).click();
  await panel.getByText('阅读', { exact: true }).click();
  await expect(panel.getByText('读物正文只显示为纯文本。')).toBeVisible();
  await panel.getByText('售后申诉', { exact: true }).click();
  await panel.locator('textarea').fill(appeal.reason);
  await panel.getByText('提交申诉', { exact: true }).click();
  await expect(panel.getByText(/申诉待审核/)).toBeVisible();
  await expect(panel.getByText('阅读', { exact: true })).toHaveCount(1);
  appeal.reviewNote = '内容缺失已核实';
  appeal.status = 'AppealRefunding';
  await panel.getByText('查看申诉', { exact: true }).click();
  await expect(panel.getByText(/内容缺失已核实/)).toBeVisible();
  await expect(panel.getByText('阅读', { exact: true })).toHaveCount(0);
  await expect(panel.getByText('读物正文只显示为纯文本。')).toHaveCount(0);
});
