import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const deliveries = '/api/v1/notifications/deliveries';
const intents = '/api/v1/notifications/intents';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('投递详情和手工查询使用各自的撤回目标 ' + width, async ({ page }) => {
    const tenantId = width === 390 ? id(2) : null;
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-delivery; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-delivery', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '投递验收', tenantId, actorScope: 'host',
      scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.deliveries.read', 'notifications.deliveries.retry',
        'notifications.deliveries.reconcile', 'notifications.intents.read', 'notifications.intents.revoke']
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'deliveries', parentId: null, routeName: 'notification-deliveries', path: '/notifications/deliveries',
      componentKey: 'notification-deliveries', title: '投递运维', caption: '投递运维', icon: 'bell',
      order: 1, requiredPermission: 'notifications.deliveries.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    const row = { id: id(4), intentId: id(5), recipientId: id(6), channelKey: 'email',
      providerProfileVersionId: null, bindingVersionId: null, statusKey: 'unknown', revision: 3, nextAttemptAtUtc: null,
      createdAtUtc, updatedAtUtc: null, attempts: [], receipts: [] };
    // 只记录本地请求，不连接任何投递渠道。
    await page.route('**' + deliveries + '**', route => {
      const req = route.request();
      const path = new URL(req.url()).pathname;
      if (path === deliveries + '/summary') return json(route, []);
      if (req.method() === 'POST') {
        writes.push({ path, body: req.postDataJSON() });
        row.revision++;
        row.statusKey = path.endsWith('/reconcile') ? 'failed' : 'accepted';
      }
      if (path === deliveries) return json(route, { items: [row], page: 1, pageSize: 20, total: 1 });
      return json(route, row);
    });
    const other = id(7);
    await page.route('**' + intents + '/**', route => {
      const req = route.request();
      const path = new URL(req.url()).pathname;
      if (req.method() === 'POST') {
        writes.push({ path, body: req.postDataJSON() });
        return json(route, { revokedInboxMessages: 0, stoppedDeliveries: 0, crossedSendBoundary: 1 });
      }
      const intentId = path.split('/').at(-1);
      return json(route, { id: intentId, revision: intentId === other ? 8 : 2, producerKey: 'local',
        sceneKey: 'local', idempotencyKey: 'local', templateVersionId: id(8), bindingVersionId: null,
        policyCategoryKey: 'transactional', dispatchModeKey: 'single', statusKey: 'accepted',
        routeSnapshotJson: '{}', parameterSnapshotJson: '{}', recipients: [], attachments: [], createdAtUtc });
    });
    await page.goto('/#/notifications/deliveries');
    const view = page.locator('.notification-deliveries-view');
    const button = name => view.getByTestId('notification-' + name);
    await expect(button('deliveries-load')).toBeVisible();
    await button('deliveries-load').click();
    await expect(button('delivery-target')).toContainText(row.intentId);
    await button('intent-id').fill(other);
    await button('intent-load').click();
    await expect(button('intent-target')).toContainText(other);
    await expect(button('deliveries-retry')).toHaveCount(0);
    const dialog = page.getByRole('dialog');
    await button('intent-revoke').click();
    await expect(dialog).toContainText(other);
    await page.keyboard.press('Escape');
    await expect(dialog).toBeHidden();
    expect(writes).toHaveLength(0);
    await button('reconcile-not-called').click();
    await expect(dialog).toContainText(row.id);
    await dialog.getByRole('textbox').fill('case-1');
    await dialog.locator('.el-message-box__btns .el-button--primary').click();
    await expect(button('deliveries-detail-status-failed')).toBeVisible();
    await button('deliveries-retry-reason').fill('受控重试');
    await button('deliveries-retry').click();
    await expect(button('deliveries-detail-status-accepted')).toBeVisible();
    await button('delivery-revoke').click();
    await expect(dialog).toContainText(row.intentId);
    await dialog.getByRole('textbox').fill('受控撤回');
    await dialog.locator('.el-message-box__btns .el-button--primary').click();
    await expect(button('revocation-result')).toContainText(row.intentId);
    await expect(button('intent-target')).toContainText(other);
    await expect(button('delivery-revoke')).toHaveCount(0);
    expect(writes).toEqual([
      { path: deliveries + '/' + row.id + '/reconcile', body: { revision: 3, outcomeKey: 'confirmed_not_called', evidenceReference: 'case-1' } },
      { path: deliveries + '/' + row.id + '/retry', body: { revision: 4, reason: '受控重试' } },
      { path: intents + '/' + row.intentId + '/revoke', body: { revision: 2, reason: '受控撤回' } }
    ]);
    expect(await view.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    expect(errors).toEqual([]);
  });
}
