import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/bindings';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('绑定保存冲突与无渠道目录权限 ' + width, async ({ page }) => {
    const tenantId = width === 390 ? id(2) : null;
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-binding; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-binding', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '绑定验收', tenantId, actorScope: 'host',
      scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.bindings.read', 'notifications.bindings.update',
        'notifications.bindings.publish']
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'bindings', parentId: null, routeName: 'notification-bindings', path: '/notifications/bindings',
      componentKey: 'notification-bindings', title: '场景绑定', caption: '场景绑定', icon: 'bell',
      order: 1, requiredPermission: 'notifications.bindings.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    const draft = { producerKey: 'local', sceneKey: 'order', channelKey: 'email',
      targets: [{ profileKey: 'p1', order: 1, condition: { parameterName: 'level', operatorKey: 'equals', expectedValue: 'first' } }] };
    const row = { id: id(4), bindingKey: 'local.binding', draftDispatchModeKey: 'match', draftJson: JSON.stringify(draft),
      draftRevision: 2, version: 4, latestPublishedVersionId: id(5), latestPublishedVersionNumber: null,
      latestProducerKey: null, latestSceneKey: null, latestChannelKey: null, latestDispatchModeKey: null,
      latestBindingTargetsJson: null, createdAtUtc, updatedAtUtc: null };
    let directoryReads = 0;
    await page.route('**/api/v1/notifications/provider-profiles**', route => {
      directoryReads++;
      return route.abort();
    });
    await page.route('**' + base + '**', route => {
      const req = route.request();
      if (req.method() === 'GET') return json(route, { items: [row], page: 1, pageSize: 20, total: 1 });
      writes.push([req.method(), new URL(req.url()).pathname, req.postDataJSON()]);
      if (row.version === 4) {
        row.version++;
        row.draftRevision++;
        draft.sceneKey = 'updated';
        row.draftJson = JSON.stringify(draft);
        return route.fulfill({ status: 409, contentType: 'application/problem+json',
          body: JSON.stringify({ status: 409, code: 'notifications.binding_concurrency_conflict', title: '草稿已变更' }) });
      }
      row.draftDispatchModeKey = 'single';
      row.draftJson = JSON.stringify({ ...draft, targets: [{ profileKey: 'p1', order: 1 }] });
      row.draftRevision++;
      row.version++;
      return json(route, row);
    });
    await page.goto('/#/notifications/bindings');
    const field = name => page.getByTestId('notification-bindings-' + name);
    await expect(page.getByRole('row').filter({ hasText: row.bindingKey })).toContainText('已发布');
    await field('load').click();
    await expect(field('target')).toHaveCount(0);
    await expect(field('publish')).toBeEnabled();
    await field('scene').fill('unsaved');
    await expect(field('publish')).toBeDisabled();
    await field('save').click();
    await expect(page.getByText(/当前版本无法继续使用/)).toBeVisible();
    await expect(field('scene')).toHaveValue('unsaved');
    await expect(field('save')).toBeDisabled();
    await field('refresh').click();
    await field('load').click();
    await expect(field('scene')).toHaveValue('updated');
    await field('mode').click();
    await page.getByRole('option', { name: /单发/ }).click();
    await expect(page.getByTestId('notification-condition-value')).toHaveCount(0);
    await field('save').click();
    await expect(field('publish')).toBeEnabled();
    expect(directoryReads).toBe(0);
    expect(writes).toEqual([
      ['PUT', base + '/' + row.id, { ...draft, sceneKey: 'unsaved', dispatchModeKey: 'match', version: 4 }],
      ['PUT', base + '/' + row.id, { ...draft, dispatchModeKey: 'single', version: 5, targets: [{ profileKey: 'p1', order: 1 }] }]
    ]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
