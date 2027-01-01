import { expect, test } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import {
  clickMainNavLink,
  loginAsHostAdmin
} from './support/real-stack-auth.mjs';
import { listAvailableTenants } from './support/identity-oidc-fixtures.mjs';
import {
  buildAlipayPageMerchantConfigBody,
  createPaymentMerchantConfigViaApi,
  createPaymentOrderViaApi,
  paymentAlipayPageChannelKey
} from './support/payments-real-stack.mjs';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

function requireVue(clientKind) {
  test.skip(clientKind === 'layui', 'Payments 支付宝页仅 Vue 交付线');
}

test('API：alipay_page 商户元数据与订单渠道白名单（清单 77）', async ({ request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);

  const suffix = randomUUID().slice(0, 8);
  const { response: alipayMerchant } = await createPaymentMerchantConfigViaApi(
    request,
    clientKind,
    buildAlipayPageMerchantConfigBody(suffix)
  );
  expect(alipayMerchant.status()).toBe(201);
  const merchant = await alipayMerchant.json();
  expect(merchant.channelKey).toBe(paymentAlipayPageChannelKey);

  const { response: alipayMissingReturn, accessToken } = await createPaymentMerchantConfigViaApi(
    request,
    clientKind,
    buildAlipayPageMerchantConfigBody(`${suffix}-bad`, { returnUrl: '' })
  );
  expect(alipayMissingReturn.status()).toBe(400);
  expect((await alipayMissingReturn.json()).code).toBe('payments.merchant_config.invalid');
  const tenant = (await listAvailableTenants(request, accessToken)).find(item => item.identifier === 'local');
  expect(tenant).toBeDefined();

  const { response: orderInvalidChannel } = await createPaymentOrderViaApi(request, clientKind, {
    tenantId: tenant.id,
    merchantConfigId: merchant.id,
    channelKey: 'stripe_checkout',
    amountMinor: '100',
    idempotencyKey: randomUUID(),
    currency: 'CNY',
    subject: 'e2e-77',
    description: null
  }, accessToken);
  expect(orderInvalidChannel.status()).toBe(400);
  expect((await orderInvalidChannel.json()).code).toBe('payments.order.invalid');

  const { response: orderAlipayChannel } = await createPaymentOrderViaApi(request, clientKind, {
    tenantId: tenant.id,
    merchantConfigId: merchant.id,
    channelKey: paymentAlipayPageChannelKey,
    amountMinor: '100',
    idempotencyKey: randomUUID(),
    currency: 'CNY',
    subject: 'e2e-77-channel',
    description: null
  }, accessToken);
  expect(orderAlipayChannel.status()).toBe(400);
  expect((await orderAlipayChannel.json()).code).toBe('payments.merchant_config.unavailable');
});

test('UI：商户与订单页展示支付宝网页支付渠道（清单 77）', async ({ page }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);
  test.setTimeout(120_000);

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /支付商户配置/);
  await expect(page.getByRole('heading', { name: '支付商户配置', exact: true })).toBeVisible({
    timeout: 20_000
  });
  await page.getByTestId('payment-merchant-config-create').click();
  const merchantEditor = page.getByRole('dialog');
  await merchantEditor.getByTestId('merchant-editor-channel').click();
  await page.getByRole('option', { name: '支付宝网页支付' }).click();
  await expect(merchantEditor.getByLabel('同步跳转地址', { exact: true })).toBeVisible();
  await expect(merchantEditor.getByLabel('API v3 密钥', { exact: true })).toHaveCount(0);
  await merchantEditor.getByRole('button', { name: '关闭', exact: true }).click();
  await expect(merchantEditor).toBeHidden();

  await clickMainNavLink(page, /支付订单/);
  await page.getByTestId('payment-order-create').click();
  const orderChannel = page.getByRole('dialog').getByRole('radiogroup', { name: '支付渠道', exact: true });
  await orderChannel.getByText('支付宝网页支付', { exact: true }).click();
  await expect(orderChannel.getByRole('radio', { name: '支付宝网页支付', exact: true })).toBeChecked();
  await expect(page.getByText('403', { exact: true })).toHaveCount(0);
});
