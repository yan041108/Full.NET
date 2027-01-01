import { expect, test } from '@playwright/test';
import { observePageExperience, recordPageExperience } from './support/page-observations.mjs';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix.toString(16);
const createdAtUtc = '2026-12-12T00:00:00Z';
const base = '/api/v1/notifications/my-inbox-messages';
const json = (route, body) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

for (const width of [1440, 390]) {
  test('消息中心批量归档和租户发送回执核对 ' + width, async ({ page }, testInfo) => {
    await observePageExperience(page);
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
      permissions: ['identity.navigation.read', 'notifications.inbox.read', 'notifications.inbox.mark_read',
        'notifications.inbox.mark_all_read', 'notifications.inbox.archive_batch',
        ...(tenantId ? ['notifications.inbox.send', 'identity.tenant_members.read'] : [])]
    }));
    await page.route('**/api/v1/navigation', route => json(route, [{
      id: 'inbox-messages', parentId: null, routeName: 'inbox-messages', path: '/notifications/inbox-messages',
      componentKey: 'inbox-messages', title: '消息中心', caption: '消息中心', icon: 'bell',
      order: 1, requiredPermission: 'notifications.inbox.read', children: []
    }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    const message = { id: id(4), title: '需要归档', content: '只归档本页选中的消息', createdAtUtc,
      status: 'unread', readAtUtc: null, createdByUserId: id(1) };
    const cursorReads = [];
    await page.route('**/api/v1/notifications/my-inbox-messages**', route => {
      const url = new URL(route.request().url());
      if (url.pathname === base + '/unread-count') return json(route, { unreadCount: writes.length ? 0 : 1 });
      if (url.pathname === base + '/archive-batch') {
        writes.push(route.request().postDataJSON());
        return json(route, { unreadCount: 0 });
      }
      const archived = url.searchParams.get('archived') === 'true';
      const items = archived === Boolean(writes.length) ? [{ ...message, archivedAtUtc: archived ? createdAtUtc : null }] : [];
      if (url.pathname === base + '/cursor') {
        const position = url.searchParams.get('cursor');
        cursorReads.push({ position, archived, offset: url.searchParams.has('page') });
        if (position === 'next') return json(route, {
          items: [{ ...message, id: id(10), title: '上一条消息' }], nextCursor: null, hasMore: false
        });
        const hasMore = !archived && !writes.length;
        return json(route, { items, nextCursor: hasMore ? 'next' : null, hasMore });
      }
      return json(route, { page: 1, pageSize: 20, total: items.length, items });
    });
    const sends = [];
    await page.route('**/api/v1/identity/tenant-members?**', route => {
      const member = { id: id(5), tenantId, userId: id(6), username: 'reader', displayName: '当前成员',
        memberRole: 'Member', status: 'Active', createdAtUtc, updatedAtUtc: createdAtUtc, version: 1 };
      return json(route, { page: 1, pageSize: 100, total: 2, items: [member,
        { ...member, tenantId: id(7), userId: id(8), id: id(9), displayName: '其他租户' }] });
    });
    await page.route('**/api/v1/notifications/tenant-inbox-messages', route => {
      const payload = route.request().postDataJSON();
      sends.push(payload);
      return json(route, sends.length === 1 ? {} : { ...message, ...payload });
    });
    await page.goto('/#/notifications/inbox-messages');
    const row = page.locator('.inbox-messages-view .el-table__row').filter({ hasText: message.title });
    await expect(row).toBeVisible();
    const pager = page.locator('.inbox-messages-view .el-pagination:visible');
    await pager.locator('.btn-next').click();
    await expect(page.getByText('上一条消息', { exact: true }).first()).toBeVisible();
    await expect(pager.locator('.btn-next')).toBeDisabled();
    await pager.locator('.btn-prev').click();
    await expect(row).toBeVisible();
    expect(cursorReads.slice(-2).map(read => read.position)).toEqual(['next', null]);
    expect(cursorReads.every(read => !read.offset)).toBe(true);
    await row.locator('.el-checkbox').click();
    await page.getByTestId('inbox-messages-archive-batch').click();
    await expect(row).toHaveCount(0);
    expect(writes).toEqual([{ messageIds: [message.id] }]);
    await page.getByTestId('inbox-toggle-archive').click();
    await expect(row).toBeVisible();
    expect(cursorReads.at(-1)).toMatchObject({ archived: true, position: null });
    await expect(row.getByTestId('inbox-messages-mark-read')).toHaveCount(0);
    await expect(page.getByTestId('inbox-messages-mark-all-read')).toHaveCount(0);
    if (tenantId) {
      await page.getByTestId('inbox-messages-nav-compose').click();
      await page.locator('.inbox-compose .el-select').click();
      await expect(page.getByRole('option', { name: /当前成员/ })).toBeVisible();
      await expect(page.getByRole('option', { name: /其他租户/ })).toHaveCount(0);
      await page.getByRole('option', { name: /当前成员/ }).click();
      await page.keyboard.press('Escape');
      await page.locator('.inbox-compose input[maxlength="200"]').fill('本地通知');
      await page.locator('.inbox-compose textarea').fill('仅本企业');
      const send = async () => {
        await page.getByTestId('inbox-messages-send').click();
        await page.locator('.el-message-box').getByRole('button', { name: '发送', exact: true }).click();
      };
      await send();
      await expect(page.getByTestId('inbox-messages-send')).toBeDisabled();
      await expect(page.locator('.inbox-compose__notice')).toContainText('当前成员');
      await page.getByTestId('inbox-pending').click();
      expect(sends).toEqual([{ recipientUserId: id(6), title: '本地通知', content: '仅本企业' }]);
      await send();
      await expect(page.getByTestId('inbox-messages-list-title')).toContainText('收件箱');
      expect(sends).toHaveLength(2);
    } else {
      await expect(page.getByTestId('inbox-messages-nav-compose')).toHaveCount(0);
    }
    expect(errors).toEqual([]);
    await recordPageExperience(page, testInfo, width);
  });
}
