import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/my-host-announcements';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('公告关闭延迟详情不误读，重开后标记与刷新 ' + width, async ({ page }) => {
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-my-host-announcements; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-my-host-announcements', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '收件验收', tenantId: null, actorScope: 'host',
      scope: 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.announcements.received.read',
        'notifications.announcements.received.mark_read', 'notifications.announcements.received.mark_all_read']
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'my-host-announcements', parentId: null, routeName: 'my-host-announcements', path: '/notifications/my-host-announcements',
      componentKey: 'my-host-announcements', title: '我收到的公告', caption: '我收到的公告', icon: 'bell',
      order: 1, requiredPermission: 'notifications.announcements.received.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    const row = { id: id(4), title: '收件测试', kind: 'announcement', audienceKind: 'all', publishedAtUtc: createdAtUtc,
      isRead: false, readAtUtc: null };
    const detail = () => ({ ...row, content: '仅在打开时展示的正文', publishedByUserId: id(1) });
    let release;
    const delayed = new Promise(resolve => { release = resolve; });
    let details = 0;
    await page.route('**' + base + '**', async route => {
      const request = route.request();
      const path = new URL(request.url()).pathname;
      if (request.method() === 'POST') {
        writes.push(path);
        row.isRead = true;
        row.readAtUtc = createdAtUtc;
        return json(route, detail());
      }
      if (path === base) return json(route, { items: [row], page: 1, pageSize: 20, total: 1 });
      if (path.endsWith('/unread-count')) return json(route, { unreadCount: row.isRead ? 0 : 1 });
      if (++details === 1) await delayed;
      return json(route, detail());
    });
    await page.goto('/#/notifications/my-host-announcements');
    const field = name => page.getByTestId('my-host-announcements-' + name);
    const drawer = field('detail-drawer');
    await expect(field('mark-all-read')).toContainText('(1)');
    await field('open-detail').click();
    await expect.poll(() => details).toBe(1);
    await expect(drawer).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(drawer).toBeHidden();
    release();
    await expect(field('mark-read')).toBeVisible();
    expect(writes).toEqual([]);
    await field('open-detail').click();
    await expect(drawer).toContainText('仅在打开时展示的正文');
    await expect(drawer.getByText('已读', { exact: true })).toBeVisible();
    await expect(field('mark-all-read')).toContainText('(0)');
    await expect(field('mark-all-read')).toBeDisabled();
    expect(writes).toEqual([base + '/' + row.id + '/read']);
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
