import { expect, test } from '@playwright/test';

const id = '01912345-6789-7abc-8def-0123456789ab';
const json = (route, body, status = 200) => route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test(`租户身份初始化可验证并重试 ${width}`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });
    await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
    await page.context().addCookies([{ name: 'fullnet-csrf', value: 'tenant-setup-fixture-csrf',
      url: test.info().project.use.baseURL }]);
    const writes = [];
    const errors = [];
    let tenant = { id, identifier: 'tenantaa', name: 'Tenant AA', domain: 'tenantaa.localhost',
      defaultLocale: 'zh-CN', isActive: false, version: 1, lifecycleStatus: 'Active',
      provisioningStatus: 'InProgress', provisioningStep: 'InitializingIdentity' };
    page.on('pageerror', error => errors.push(error.message));
    await page.route('**/api/v1/**', route => {
      const pathname = new URL(route.request().url()).pathname;
      if (pathname === '/api/v1/auth/refresh') return json(route, { accessToken: 'fixture', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' });
      if (pathname === '/api/v1/me') return json(route, { id, username: 'platform', displayName: '平台超管',
        tenantId: null, actorScope: 'host', scope: 'host', sessionId: id, isSuperAdministrator: true,
        profileVersion: 1, preferredLocale: 'zh-CN', passwordChangeRequired: false,
        permissions: ['tenancy.host_tenants.read', 'tenancy.tenants.initialize_identity'] });
      if (pathname === '/api/v1/navigation') return json(route, [{ id: 'tenant-management', parentId: null, routeName: 'tenant-management', path: '/tenants',
        componentKey: 'tenants', title: '租户管理', caption: '租户管理', icon: 'building', order: 1, requiredPermission: 'tenancy.host_tenants.read', children: [] }]);
      if (pathname === '/api/v1/tenancy/tenants') return json(route, { items: [tenant], page: 1, pageSize: 20, total: 1 });
      if (pathname === '/api/v1/tenancy/tenant-packages') return json(route, { items: [], page: 1, pageSize: 100, total: 0 });
      if (pathname.endsWith('/initialize-identity')) {
        writes.push(route.request().postDataJSON());
        if (writes.length === 1) return json(route, { status: 409, title: '席位暂不可用', code: 'identity.seat_operation.quota_rejected' }, 409);
        tenant = { ...tenant, isActive: true, provisioningStatus: 'Completed', provisioningStep: null, version: 2 };
        return json(route, [{ userId: id, username: 'tenantaa_owner', memberRole: 'Owner', status: 'Active', setPasswordByEmail: true }]);
      }
      if (pathname.endsWith('/unread-count')) return json(route, { unreadCount: 0 });
      return json(route, []);
    });
    await page.goto('/#/tenants');
    const row = page.locator('.el-table__row').filter({ hasText: 'Tenant AA' });
    await expect(row).toBeVisible();
    const opener = page.getByTestId('tenants-action-initialize-identity');
    if (!await opener.isVisible()) await row.getByTestId('art-table-action-more').click();
    await opener.click();

    const dialog = page.getByRole('dialog', { name: '初始化租户身份' });
    const confirm = dialog.getByTestId('tenant-identity-setup-submit');
    const currentPassword = dialog.getByLabel('当前平台账号密码');
    await expect(dialog.getByLabel('所有者 用户名')).toHaveValue('tenantaa_owner');
    await expect(dialog.getByLabel('管理员 用户名')).toHaveCount(0);
    await confirm.click();
    await expect(page.getByText('请输入当前平台账号的密码。')).toBeVisible();
    expect(writes).toHaveLength(0);

    await dialog.getByLabel('所有者 新账号邮箱').fill('owner@example.com');
    await dialog.getByLabel('TOTP 验证码（生产环境需要）').fill('593712');
    await currentPassword.fill('fixture-only');
    await confirm.focus();
    await page.keyboard.press('Enter');
    await expect(page.getByText('席位暂不可用')).toBeVisible();
    await expect(currentPassword).toHaveValue('');
    await expect(dialog.getByLabel('所有者 新账号邮箱')).toHaveValue('owner@example.com');
    await currentPassword.fill('fixture-only');
    await confirm.click();
    await expect(dialog.getByText('成员已激活', { exact: false })).toBeVisible();
    expect(writes).toHaveLength(2);
    expect(writes[0]).toEqual({ owner: { username: 'tenantaa_owner', email: 'owner@example.com' }, currentPassword: 'fixture-only', totpCode: '593712' });
    await expect(currentPassword).toHaveCount(0);
    expect(await dialog.evaluate(element => {
      const dimensions = element.getBoundingClientRect();
      return dimensions.left >= 0 && dimensions.right <= innerWidth;
    })).toBe(true);
    expect(errors).toEqual([]);
  });
}
