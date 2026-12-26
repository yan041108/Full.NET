import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/quotas';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('配额冲突保留草稿且禁止再次提交旧版本 ' + width, async ({ page }) => {
    const tenantId = width === 390 ? id(2) : null;
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-quotas; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-quotas', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '配额验收', tenantId, actorScope: 'host',
      scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.quotas.read', 'notifications.quotas.update',
        'notifications.quotas.set_enabled']
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'quotas', parentId: null, routeName: 'notification-quotas', path: '/notifications/quotas',
      componentKey: 'notification-quotas', title: '通知发送配额', caption: '通知发送配额', icon: 'bell',
      order: 1, requiredPermission: 'notifications.quotas.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    const row = { id: id(4), dimensionKey: 'provider', dimensionValue: 'test.local', windowSeconds: 60, maxCount: 10,
      version: 3, isEnabled: true, createdAtUtc, updatedAtUtc: createdAtUtc };
    await page.route('**' + base + '**', route => {
      const req = route.request();
      const path = new URL(req.url()).pathname;
      if (path === base + '/outstanding') return json(route, [{ dimensionKey: 'provider', stateKey: 'pending_reconciliation', count: 2 }]);
      if (path === base && req.method() === 'GET') return json(route, { items: [row], page: 1, pageSize: 20, total: 1 });
      writes.push([req.method(), path, req.postDataJSON()]);
      if (row.version === 3) {
        row.version++;
        row.maxCount = 11;
        return route.fulfill({ status: 409, contentType: 'application/problem+json',
          body: JSON.stringify({ status: 409, title: '配额已变更', code: 'notifications.quota_policy.concurrency_conflict' }) });
      }
      row.version++;
      row.maxCount = req.postDataJSON().maxCount;
      return json(route, row);
    });
    await page.goto('/#/notifications/quotas');
    const field = name => page.getByTestId('governance-' + name);
    await expect(page.locator('.ledger')).toContainText('pending_reconciliation: 2');
    await field('edit').click();
    await field('limit').fill('123');
    await field('save').click();
    await expect(page.getByText(/该记录已更改/)).toBeVisible();
    await expect(field('limit')).toHaveValue('123');
    await expect(field('limit')).toBeDisabled();
    await expect(field('save')).toHaveCount(0);
    await field('cancel').click();
    await expect(page.getByRole('dialog')).not.toBeVisible();
    await expect(page.getByRole('row').filter({ hasText: 'test.local' })).toContainText('11 / 60s');
    await field('edit').click();
    await expect(field('limit')).toHaveValue('11');
    await field('limit').fill('125');
    await field('save').click();
    await expect(page.getByRole('row').filter({ hasText: 'test.local' })).toContainText('125 / 60s');
    expect(writes).toEqual([
      ['PUT', base + '/' + row.id, { windowSeconds: 60, maxCount: 123, version: 3 }],
      ['PUT', base + '/' + row.id, { windowSeconds: 60, maxCount: 125, version: 4 }]
    ]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
