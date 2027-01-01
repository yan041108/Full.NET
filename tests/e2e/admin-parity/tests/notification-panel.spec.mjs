import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/my-inbox-messages';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('通知面板授权、重试、键盘操作与回执 ' + width, async ({ page }) => {
    const tenantId = width === 390 ? id(2) : null;
    const writes = [];
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      localStorage.setItem('fullnet.admin.locale', 'zh-CN');
      document.cookie = 'fullnet-csrf=local-inbox; Path=/; SameSite=Lax';
    });
    await page.route('**/api/v1/auth/refresh', route => json(route, {
      accessToken: 'local-inbox', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
    }));
    await page.route('**/api/v1/me', route => json(route, {
      id: id(1), username: 'local', displayName: '站内信验收', tenantId, actorScope: 'host',
      scope: tenantId ? 'tenant:' + tenantId.replaceAll('-', '') : 'host', isSuperAdministrator: false,
      passwordChangeRequired: false, sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
      permissions: ['identity.navigation.read', 'notifications.inbox.read', 'notifications.announcements.received.read',
        ...(tenantId ? [] : ['notifications.inbox.mark_all_read', 'notifications.announcements.received.mark_all_read'])]
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'inbox-messages', parentId: null, routeName: 'inbox-messages', path: '/notifications/inbox-messages',
      componentKey: 'inbox-messages', title: '消息中心', caption: '消息中心', icon: 'bell',
      order: 1, requiredPermission: 'notifications.inbox.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    let previews = 0;
    const pageData = (url, items) => ({ page: 1, pageSize: Number(url.searchParams.get('pageSize')), total: items.length, items });
    const messages = [{ id: id(5), title: '已授权的消息', content: '仅在收件箱展示正文',
      createdAtUtc, createdByUserId: id(1), readAtUtc: null, status: 'unread' }];
    await page.route('**/api/v1/notifications/**', route => {
      const url = new URL(route.request().url());
      if (route.request().method() === 'POST') {
        writes.push(url.pathname);
        return json(route, { unreadCount: 0 });
      }
      if (url.pathname === base + '/unread-count') return json(route, { unreadCount: 1 });
      if (url.pathname === base + '/cursor') return json(route, { items: messages, hasMore: false, nextCursor: null });
      if (url.pathname === base) {
        expect(url.searchParams.get('pageSize')).toBe('5');
        expect(url.searchParams.get('status')).toBe('unread');
        previews++;
        if (previews === 1) return route.fulfill({ status: 503, json: { status: 503, code: 'unavailable' } });
        return json(route, pageData(url, messages));
      }
      if (url.pathname.endsWith('/my-host-announcements')) {
        expect(tenantId).toBeNull();
        // 消息中心的工作台展示最近公告，顶部面板单独请求未读公告。
        if (!url.searchParams.has('isRead')) return json(route, pageData(url, []));
        expect(url.searchParams.get('isRead')).toBe('false');
        return json(route, pageData(url, writes.length ? [] : [{ id: id(7), title: '仅宿主可见的公告',
          kind: 'notice', audienceKind: 'all', isRead: false, readAtUtc: null, publishedAtUtc: createdAtUtc }]));
      }
      return route.abort();
    });
    await page.goto('/#/notifications/inbox-messages');
    await expect(page.locator('.inbox-messages-view .el-table__row')).toContainText('已授权的消息');
    expect(previews).toBe(0);
    const button = page.locator('.art-header__notice-btn');
    const panel = page.locator('.art-notification-panel');
    await expect(button).toBeVisible();
    await button.press('Enter');
    await expect(panel).toBeFocused();
    await expect(panel.getByRole('alert')).toContainText('加载失败');
    await panel.getByRole('button', { name: '刷新' }).click();
    await expect(panel).toContainText('已授权的消息');
    await expect(panel.getByRole('button', { name: /未读消息/ })).toHaveAttribute('aria-pressed', 'true');
    await expect(panel).not.toContainText('仅在收件箱展示正文');
    const box = await panel.boundingBox();
    expect(box.x).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width).toBeLessThanOrEqual(width + 1);
    expect(box.y + box.height).toBeLessThanOrEqual(845);
    if (tenantId) {
      await expect(panel.locator('.art-notification-panel__tabs button')).toHaveCount(1);
      await expect(panel.getByRole('button', { name: '全部已读' })).toHaveCount(0);
      expect(writes).toHaveLength(0);
    } else {
      await panel.getByRole('button', { name: /未读公告/ }).click();
      await expect(panel).toContainText('仅宿主可见的公告');
      await panel.getByRole('button', { name: '全部已读' }).click();
      await expect(panel.locator('.art-notification-panel__empty')).toContainText('暂无');
      expect(writes).toEqual(['/api/v1/notifications/my-host-announcements/read-all']);
    }
    await page.keyboard.press('Escape');
    await expect(panel).toHaveCount(0);
    await expect(button).toBeFocused();
    await expect(button).toHaveAttribute('aria-expanded', 'false');
    expect(errors).toEqual([]);
  });
}
