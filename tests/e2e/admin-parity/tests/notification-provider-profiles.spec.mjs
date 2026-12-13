import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/provider-profiles';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('渠道类型切换、保留密钥与并发刷新 ' + width, async ({ page }) => {
    const tenantId = width === 390 ? id(2) : null;
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-profiles; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-profiles', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '配置验收', tenantId, actorScope: 'host',
      scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.provider_profiles.read', 'notifications.provider_profiles.update',
        'notifications.provider_profiles.publish', 'notifications.provider_profiles.create']
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'provider-profiles', parentId: null, routeName: 'notification-provider-profiles', path: '/notifications/provider-profiles',
      componentKey: 'notification-provider-profiles', title: '渠道配置', caption: '渠道配置', icon: 'bell',
      order: 1, requiredPermission: 'notifications.provider_profiles.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    const descriptor = {
      providerTypeKey: 'local.first', adapterVersion: '1.0.0', supportedChannelKeys: ['email'],
      nonSecretFields: [{ name: 'host', typeKey: 'string', required: true }],
      secretFieldKeys: ['apiToken'], supportsNativeAot: true, receiptModeKey: 'none'
    };
    const second = { ...descriptor, providerTypeKey: 'local.second', receiptModeKey: 'signed' };
    const row = { id: id(4), profileKey: 'local.profile', providerTypeKey: 'local.first',
      nonSecretConfigJson: '{"host":"old"}', secretStatus: 'configured', isEnabled: false,
      draftRevision: 1, version: 4, latestPublishedVersionId: id(5), latestPublishedVersionNumber: null,
      latestAdapterVersion: null, createdAtUtc, updatedAtUtc: null };
    await page.route('**/api/v1/notifications/provider-types', route => json(route, [descriptor, second]));
    await page.route('**' + base + '**', route => {
      const req = route.request();
      if (req.method() === 'GET') return json(route, { items: [row], page: 1, pageSize: 20, total: 1 });
      writes.push([req.method(), new URL(req.url()).pathname, req.postDataJSON()]);
      row.version++;
      row.draftRevision++;
      if (row.version === 5) {
        row.nonSecretConfigJson = '{"host":"updated"}';
        return route.fulfill({ status: 409, contentType: 'application/problem+json',
          body: JSON.stringify({ status: 409, code: 'notifications.provider_profile_concurrency_conflict', title: '草稿已变更' }) });
      }
      row.nonSecretConfigJson = JSON.stringify(req.postDataJSON().nonSecretConfig);
      return json(route, row);
    });
    await page.goto('/#/notifications/provider-profiles');
    const field = name => page.getByTestId('notification-profiles-' + name);
    await field('key').fill('bad key');
    await field('create').click();
    await expect(page.locator('.el-form-item__error').first()).toContainText('128');
    await field('field-host').fill('discard');
    await field('secret-reference').fill('local://discard');
    await field('type').click();
    await page.getByRole('option', { name: 'local.second' }).click();
    await expect(field('field-host')).toHaveValue('');
    await expect(field('secret-reference')).toHaveValue('');
    await expect(field('receipt-mode')).toContainText('验签回执');
    await field('load').click();
    await expect(field('publish')).toBeEnabled();
    await expect(field('enable')).toHaveCount(0);
    await field('field-host').fill('unsaved');
    await expect(field('publish')).toBeDisabled();
    await field('save').click();
    await expect(page.getByText(/当前版本已失效/)).toBeVisible();
    await expect(field('field-host')).toHaveValue('unsaved');
    await expect(field('save')).toBeDisabled();
    await field('load').click();
    await expect(field('field-host')).toHaveValue('unsaved');
    await field('reset').click();
    await field('load').click();
    await expect(field('save')).toBeDisabled();
    await expect(field('publish')).toBeDisabled();
    await field('refresh').click();
    await field('load').click();
    await expect(field('field-host')).toHaveValue('updated');
    await field('field-host').fill('new');
    await field('save').click();
    await expect(field('publish')).toBeEnabled();
    await expect(field('secret-reference')).toHaveValue('');
    expect(writes).toEqual([
      ['PUT', base + '/' + row.id, { nonSecretConfig: { host: 'unsaved' }, secretReference: null, version: 4 }],
      ['PUT', base + '/' + row.id, { nonSecretConfig: { host: 'new' }, secretReference: null, version: 5 }]
    ]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
