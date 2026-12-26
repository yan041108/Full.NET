import { expect, test } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';
import AxeBuilder from '@axe-core/playwright';
const id = n => `019bc2b1-2a40-7cc3-8992-${String(n).padStart(12, '0')}`;
const tenantId = id(1), packageId = id(2), chosenId = id(3), subscriptionId = id(4);
const json = (route, body, status = 200) => route.fulfill({ status, contentType: status >= 400 ? 'application/problem+json' : 'application/json', body: JSON.stringify(body) });
async function setup(page, { readOnly = false, active = true, rows = [], locale = 'zh-CN' } = {}) {
  await page.addInitScript(selected => localStorage.setItem('fullnet.admin.locale', selected), locale);
  await page.route('**/api/v1/**', route => route.fulfill({ status: 404 }));
  await mockAuthenticatedRefresh(page, route => json(route, { accessToken: 'fixture', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' }));
  await page.route('**/api/v1/me', route => json(route, { id: id(9), username: 'operator', displayName: 'Operator', actorScope: 'host', scope: 'host',
    isSuperAdministrator: false, tenantId: null, permissions: ['identity.navigation.read', 'tenancy.tenants.read', 'tenancy.tenant_packages.read', 'tenancy.tenant_subscriptions.read',
      ...(readOnly ? [] : ['tenancy.tenant_subscriptions.create', 'tenancy.tenant_subscriptions.cancel', 'tenancy.tenant_subscriptions.purchase', 'tenancy.tenant_subscriptions.checkout'])], sessionId: id(10), preferredLocale: locale, profileVersion: 1, passwordChangeRequired: false }));
  await page.route('**/api/v1/navigation', route => json(route, [{ id: 'tenants', parentId: null, routeName: 'tenant-management', path: '/tenants', componentKey: 'tenants',
    title: '租户管理', caption: '', icon: 'setting', order: 1, requiredPermission: 'tenancy.tenants.read', children: [] }]));
  await page.route('**/api/v1/tenancy/available', route => json(route, []));
  await page.route('**/api/v1/tenancy/settings/entitlement-enforcement', route => json(route, { phase: 'Enforced', version: 1 }));
  await page.route('**/api/v1/tenancy/tenant-packages?*', route => json(route, { items: [
    { id: packageId, code: 'first', name: '默认首个套餐', description: null, isActive: true, version: 1, assignedTenantCount: 0 },
    { id: chosenId, code: 'chosen', name: '明确选择的套餐', description: null, isActive: true, version: 1, assignedTenantCount: 0 }], page: 1, pageSize: 20, total: 2 }));
  await page.route('**/api/v1/tenancy/tenants?*', route => json(route, { items: [{ id: tenantId, identifier: 'acme', name: 'Acme 企业', domain: 'acme.localhost',
    isActive: active, version: 1, defaultLocale: 'zh-CN' }], page: 1, pageSize: 20, total: 1 }));
  const state = { rows, reads: 0, detailReads: 0, detailRows: new Map(rows.map(row => [row.id, { ...row }])), creates: [], cancels: [] };
  await page.route(`**/api/v1/tenancy/tenants/${tenantId}/subscriptions?*`, route => {
    state.reads++; if (state.failRead) return json(route, { status: 503, code: 'test.unavailable', title: 'unavailable' }, 503);
    return json(route, { items: state.rows, page: 1, pageSize: 20, total: state.rows.length });
  });
  await page.route(`**/api/v1/tenancy/tenants/${tenantId}/subscriptions/*`, route => {
    state.detailReads++; const target = new URL(route.request().url()).pathname.split('/').at(-1);
    if (state.failDetail) return json(route, { status: 503, code: 'test.unavailable', title: 'unavailable' }, 503);
    const value = state.detailMissing ? undefined : state.detailRows.get(target);
    return value ? json(route, value) : json(route, { status: 404, code: 'tenancy.tenant_subscription.not_found', title: 'not found' }, 404);
  });
  await page.goto('/#/tenants');
  await page.getByRole('link', { name: locale === 'en-US' ? 'Tenant management' : '租户管理', exact: true }).click();
  await page.getByTestId('tenants-action-subscriptions').click();
  await expect(page.getByTestId('subscription-target')).toHaveText('Acme 企业');
  await expect(page.locator('.el-loading-mask')).toHaveCount(0);
  return state;
}

for (const [width, locale] of [[1440, 'en-US'], [390, 'zh-CN']]) {
  test(`只读订阅详情固定原记录并区分刷新失败 ${width}`, async ({ page }, info) => {
    await page.setViewportSize({ width: 1440, height: 1000 });
    const previous = { id: subscriptionId, tenantId, packageId, status: 'Cancelled', currentPeriodStartUtc: '2026-11-01T00:00:00Z',
      currentPeriodEndUtc: '2026-12-01T00:00:00Z', trialEndsAtUtc: '2026-11-30T00:00:00Z', cancelledAtUtc: '2026-11-04T00:00:00Z', version: 4 };
    const state = await setup(page, { readOnly: true, active: false, rows: [previous], locale }); await page.setViewportSize({ width, height: 1000 });
    await page.getByTestId('tenant-subscription-detail').click();
    const modal = page.getByRole('dialog', { name: locale === 'en-US' ? 'Subscription details' : '订阅详情', exact: true });
    await expect(page.getByTestId('subscription-detail-id')).toHaveText(subscriptionId);
    await expect(page.getByTestId('subscription-detail-status')).toHaveText(locale === 'en-US' ? 'Cancelled' : '已取消');
    for (const value of [previous.currentPeriodStartUtc, previous.currentPeriodEndUtc, previous.trialEndsAtUtc, previous.cancelledAtUtc])
      await expect(modal.locator(`time[datetime="${value}"]`)).toBeVisible();
    await expect(modal).toContainText(locale === 'en-US' ? 'Current catalog name' : '当前套餐目录名称');
    await expect(page.getByTestId('tenant-subscription-cancel')).toHaveCount(0); await expect(page.getByTestId('paid-subscription-create')).toHaveCount(0);
    await modal.screenshot({ path: info.outputPath('subscription-detail-' + width + '.png'), animations: 'disabled' });
    expect((await new AxeBuilder({ page }).include('.art-form-dialog').withTags(['wcag2a', 'wcag2aa']).analyze()).violations).toEqual([]);
    state.failDetail = true; await page.getByTestId('subscription-detail-refresh').click();
    await expect(modal).toContainText(locale === 'en-US' ? 'last successful result is retained' : '保留上次成功读取的结果');
    await expect(page.getByTestId('subscription-detail-status')).toHaveText(locale === 'en-US' ? 'Cancelled' : '已取消');
    state.failDetail = false; state.rows = [{ ...previous, id: id(8), status: 'Active', version: 6 }];
    await page.getByTestId('subscription-detail-refresh').click();
    await expect(page.getByTestId('subscription-detail-status')).toHaveText(locale === 'en-US' ? 'Cancelled' : '已取消');
    expect(state.reads).toBe(1); expect(state.detailReads).toBe(3);
    state.detailMissing = true; await page.getByTestId('subscription-detail-refresh').click();
    await expect(modal).toContainText(locale === 'en-US' ? 'original subscription is missing' : '原订阅不存在');
    await expect(page.getByTestId('subscription-detail-id')).toHaveText(subscriptionId); await expect(page.getByTestId('subscription-detail-status')).toHaveCount(0);
    expect(state.reads).toBe(1); expect(state.detailReads).toBe(4); expect(state.creates.length).toBe(0); expect(state.cancels.length).toBe(0);
  });
}
for (const width of [1440, 390]) {
  test(`到期原套餐按当前报价创建独立新周期 ${width}`, async ({ page }, info) => {
    await page.setViewportSize({ width: 1440, height: 1000 });
    const previous = { id: subscriptionId, tenantId, packageId, status: 'Expired', currentPeriodStartUtc: '2026-10-01T00:00:00Z',
      currentPeriodEndUtc: '2026-11-01T00:00:00Z', trialEndsAtUtc: null, cancelledAtUtc: null, version: 3 };
    const state = await setup(page, { rows: [previous] }); await page.setViewportSize({ width, height: 1000 });
    let offers = 0; const newId = id(8);
    const offer = { packageId, paymentTenantId: tenantId, merchantConfigId: id(7), amountMinor: '24900', currency: 'CNY', seatLimit: '30',
      storageLimit: '200000', durationDays: 30, entitlementIds: [], isActive: true, version: 7 };
    await page.route(`**/api/v1/tenancy/tenant-packages/${packageId}/offer`, route => { offers++; return json(route, offer); });
    await page.route(`**/api/v1/tenancy/tenants/${tenantId}/subscriptions/paid`, route => {
      const body = route.request().postDataJSON(); state.creates.push(body);
      expect(Object.keys(body).sort()).toEqual(['effectiveFromUtc', 'idempotencyKey', 'offerVersion', 'packageId']);
      expect(body.packageId).toBe(packageId); expect(body.offerVersion).toBe(7);
      expect(Date.parse(body.effectiveFromUtc)).toBeGreaterThan(Date.parse(previous.currentPeriodEndUtc));
      const end = new Date(Date.parse(body.effectiveFromUtc) + 30 * 86400000).toISOString();
      state.rows = [{ id: newId, tenantId, packageId, status: 'PastDue', currentPeriodStartUtc: body.effectiveFromUtc,
        currentPeriodEndUtc: end, trialEndsAtUtc: null, cancelledAtUtc: null, version: 1 }, previous];
      return json(route, { ...offer, tenantId, subscriptionId: newId, offerVersion: 7, paymentOperationId: id(6), subject: 'Current plan',
        effectiveFromUtc: body.effectiveFromUtc, effectiveToUtc: end });
    });
    await page.getByTestId('subscription-repurchase').click();
    const modal = page.getByRole('dialog').filter({ has: page.getByTestId('repurchase-source') });
    await expect(modal.getByTestId('repurchase-source')).toHaveText(subscriptionId);
    await expect(modal.getByRole('combobox')).toHaveCount(0); await expect(modal.getByTestId('repurchase-package')).toContainText(packageId);
    expect(offers).toBe(0); expect(state.creates.length).toBe(0);
    await modal.getByRole('button', { name: '读取报价', exact: true }).click(); await expect(modal).toContainText('24900 CNY');
    await modal.screenshot({ path: info.outputPath('expired-repurchase-' + width + '.png'), animations: 'disabled' });
    expect((await new AxeBuilder({ page }).include('.art-form-dialog').withTags(['wcag2a', 'wcag2aa']).analyze()).violations).toEqual([]);
    await page.getByTestId('paid-subscription-confirm').click(); await expect(modal).toContainText(newId);
    expect(state.creates.length).toBe(1); expect(offers).toBe(1); expect(state.rows.find(item => item.id === subscriptionId)).toEqual(previous);
    await modal.getByRole('button', { name: '关闭', exact: true }).click();
    await expect(modal).toBeHidden();
    await expect(page.getByTestId('subscription-repurchase')).toHaveCount(0);
    const history = page.getByRole('dialog', { name: '订阅管理', exact: true });
    await expect(history).toContainText('已到期'); await expect(history).toContainText('待付款');
  });
  test(`选择套餐确认试用及取消未知后重读 ${width}`, async ({ page }, info) => {
    await page.setViewportSize({ width: 1440, height: 1000 }); const state = await setup(page); await page.setViewportSize({ width, height: 1000 });
    await page.route(`**/api/v1/tenancy/tenants/${tenantId}/subscriptions`, route => {
      const body = route.request().postDataJSON(); state.creates.push(body);
      expect(body.packageId).toBe(chosenId); expect(body.status).toBe('Trial');
      state.rows = [{ id: subscriptionId, tenantId, ...body, cancelledAtUtc: null, version: 1 }];
      return json(route, state.rows[0]);
    });
    await expect(page.getByTestId('tenant-subscription-trial')).toBeDisabled();
    const select = page.getByTestId('trial-subscription-package').getByRole('combobox');
    await select.focus(); await select.press('ArrowDown'); await page.getByRole('option', { name: '明确选择的套餐', exact: true }).click();
    await page.getByTestId('tenant-subscription-trial').click();
    const confirmation = page.getByRole('dialog').filter({ has: page.getByTestId('tenant-subscription-confirm') });
    await expect(confirmation).toContainText('明确选择的套餐'); expect(state.creates.length).toBe(0);
    await confirmation.screenshot({ path: info.outputPath('trial-confirm-' + width + '.png'), animations: 'disabled' });
    expect((await new AxeBuilder({ page }).include('.art-form-dialog').withTags(['wcag2a', 'wcag2aa']).analyze()).violations).toEqual([]);
    await page.getByTestId('tenant-subscription-confirm').click(); await expect(page.getByTestId('tenant-subscription-cancel')).toBeEnabled();
    expect(state.creates.length).toBe(1); await expect(page.getByTestId('tenant-subscription-trial')).toBeDisabled();
    await page.route(`**/api/v1/tenancy/tenants/${tenantId}/subscriptions/${subscriptionId}/cancel`, route => {
      state.cancels.push(route.request().postDataJSON()); state.rows = [{ ...state.rows[0], status: 'Cancelled', version: 2 }];
      return json(route, { status: 503, code: 'test.response_lost', title: 'unconfirmed' }, 503);
    });
    await page.getByTestId('tenant-subscription-cancel').click(); expect(state.cancels.length).toBe(0);
    await expect(confirmation).toContainText('不会自动发起渠道退款'); await page.getByTestId('tenant-subscription-confirm').click();
    await expect(page.getByTestId('subscription-operation-receipt')).toContainText('操作结果未确认');
    expect(state.cancels).toEqual([{ version: 1 }]); await expect(page.getByTestId('tenant-subscription-cancel')).toBeDisabled();
    const reads = state.reads; await page.getByTestId('tenant-subscriptions-refresh').click();
    await expect(page.getByTestId('tenant-subscription-cancel')).toHaveCount(0); expect(state.reads).toBe(reads + 1); expect(state.cancels.length).toBe(1);
  });
  test(`只读用户可查看停用企业订阅历史 ${width}`, async ({ page }, info) => {
    await page.setViewportSize({ width: 1440, height: 1000 });
    await setup(page, { readOnly: true, active: false, rows: [{ id: subscriptionId, tenantId, packageId, status: 'Expired',
      currentPeriodStartUtc: '2026-10-01T00:00:00Z', currentPeriodEndUtc: '2026-11-01T00:00:00Z', trialEndsAtUtc: null, cancelledAtUtc: null, version: 3 }] });
    await page.setViewportSize({ width, height: 1000 });
    await expect(page.getByRole('dialog')).toContainText('已到期');
    await expect(page.getByTestId('tenant-subscription-cancel')).toHaveCount(0); await expect(page.getByTestId('tenant-subscription-trial')).toHaveCount(0);
    await expect(page.getByTestId('paid-subscription-create')).toHaveCount(0);
    await page.getByRole('dialog').screenshot({ path: info.outputPath('readonly-history-' + width + '.png'), animations: 'disabled' });
    expect((await new AxeBuilder({ page }).include('.art-form-dialog').withTags(['wcag2a', 'wcag2aa']).analyze()).violations).toEqual([]);
  });
}

for (const [width, locale] of [[1440, 'en-US'], [390, 'zh-CN']]) {
  test(`空历史按原订阅 ID 独立定位 ${width}`, async ({ page }, info) => {
    await page.setViewportSize({ width: 1440, height: 1000 }); const state = await setup(page, { readOnly: true, active: false, rows: [], locale });
    const original = { id: subscriptionId, tenantId, packageId, status: 'Expired', currentPeriodStartUtc: '2026-10-01T00:00:00Z',
      currentPeriodEndUtc: '2026-11-01T00:00:00Z', trialEndsAtUtc: null, cancelledAtUtc: null, version: 3 };
    state.detailRows.set(subscriptionId, original); let writes = 0;
    await page.route('**/api/v1/tenancy/tenants/*/subscriptions**', route => {
      if (route.request().method() !== 'GET') { writes++; return json(route, {}, 405); } return route.fallback();
    });
    await page.setViewportSize({ width, height: 1000 });
    await page.getByTestId('subscription-detail-lookup-input').fill('  ' + subscriptionId.toUpperCase() + '  ');
    const history = page.locator('.art-form-dialog').filter({ has: page.getByTestId('subscription-detail-lookup-input') });
    await history.screenshot({ path: info.outputPath('subscription-lookup-' + width + '.png'), animations: 'disabled' });
    expect((await new AxeBuilder({ page }).include('.art-form-dialog').withTags(['wcag2a', 'wcag2aa']).analyze()).violations).toEqual([]);
    expect(state.detailReads).toBe(0); await page.getByTestId('subscription-detail-lookup-input').press('Enter');
    await expect(page.getByTestId('subscription-detail-id')).toHaveText(subscriptionId);
    await expect(page.getByTestId('subscription-detail-status')).toHaveText(locale === 'en-US' ? 'Expired' : '已到期');
    expect(state.reads).toBe(1); expect(state.detailReads).toBe(1); expect(writes).toBe(0);
    await expect(page.getByTestId('tenant-subscription-cancel')).toHaveCount(0);
  });
}
