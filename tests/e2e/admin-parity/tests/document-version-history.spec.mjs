import { test, expect } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';

const guid = n => '01912345-6789-7abc-8def-' + String(n).padStart(12, '0');
const id = guid(100), user = guid(101), now = '2026-12-12T00:00:00Z';
const json = (route, body) => route.fulfill({ json: body });

// 浏览器控制一次分页异常，验证刷新不会重放确认操作。真实写入另由两库 API 测试覆盖。
for (const width of [1440, 390]) {
  test(`文档历史翻页失败、回滚和删除末页 ${width}`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 });
    const errors = [], reads = [], writes = [];
    page.on('pageerror', error => errors.push(error.message));
    const versions = Array.from({ length: 21 }, (_, index) => {
      const n = 21 - index;
      return { id: guid(n), versionNumber: n, fileId: guid(n + 30), contentHash: null, sizeBytes: n,
        changeDescription: '修订稿 ' + n, createdAtUtc: now, uploadedByUserId: user };
    });
    const doc = { id, documentNo: 'DOC-21', title: '质量手册', description: null, categoryId: null, categoryName: null,
      categoryColor: null, documentType: 1, sizeKb: 1, thumbnail: null, status: 1, accessCount: 0, sort: 0,
      lastAccessTime: null, visibilityMode: 'host', currentVersion: versions[0], tags: [], createdAtUtc: now,
      createdByUserId: user, updatedAtUtc: null, updatedByUserId: null, deletedAtUtc: null, deletedByUserId: null, version: 22 };
    await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
    await page.route('**/api/v1/**', route => route.fulfill({ status: 404 }));
    await mockAuthenticatedRefresh(page, route => json(route, { accessToken: 'fixture', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' }));
    await page.route('**/api/v1/me', route => json(route, { id: user, username: 'fixture', displayName: 'Host', tenantId: null,
      actorScope: 'host', scope: 'host', isSuperAdministrator: false, passwordChangeRequired: false, sessionId: user, preferredLocale: 'zh-CN',
      profileVersion: 1, permissions: ['identity.navigation.read', 'document.host_documents.read',
        'document.host_documents.rollback_version', 'document.host_documents.delete_version'] }));
    await page.route('**/api/v1/navigation', route => json(route, [{ id: 'documents', parentId: null, routeName: 'host-document-items',
      path: '/document/host-items', componentKey: 'host-document-items', title: '文档库', caption: '', icon: 'document', order: 1,
      requiredPermission: 'document.host_documents.read', children: [] }]));
    await page.route('**/api/v1/tenancy/available', route => json(route, []));
    await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
    const base = '**/api/v1/document/host/items';
    await page.route(base + '?*', route => json(route, { items: [doc], total: 1, page: 1,
      pageSize: Number(new URL(route.request().url()).searchParams.get('pageSize')) }));
    const history = base + '/' + id + '/versions';
    await page.route(history + '?*', route => {
      const params = new URL(route.request().url()).searchParams;
      const current = Number(params.get('page'));
      reads.push(current);
      if (reads.length === 2) return route.fulfill({ status: 503 });
      return json(route, { page: current, pageSize: Number(params.get('pageSize')), total: versions.length,
        items: versions.slice((current - 1) * 20, current * 20) });
    });
    for (const [action, n] of [['rollback', 20], ['delete', 1]]) {
      await page.route(history + '/' + guid(n) + '/' + action, route => {
        writes.push([action, route.request().postDataJSON()]);
        doc.version++;
        if (action === 'rollback') doc.currentVersion = versions[1];
        else versions.pop();
        return json(route, doc);
      });
    }

    await page.goto('/#/document/host-items');
    const entry = page.getByTestId('host-document-item-version-history');
    await expect(page.getByText(doc.title, { exact: true })).toBeVisible();
    if (width < 768 && !await entry.isVisible()) await page.getByTestId('art-table-action-more').click();
    await entry.click();
    const drawer = page.getByRole('dialog', { name: '版本历史', exact: true });
    const pager = page.getByTestId('host-document-history-pagination');
    const row = n => drawer.getByRole('row').filter({ has: page.getByText('修订稿 ' + n, { exact: true }) });
    await expect(row(21)).toBeVisible();
    await expect(row(21).getByTestId('host-document-item-version-delete')).toHaveCount(0);
    await pager.locator('.btn-next').click();
    await expect(drawer.getByTestId('host-document-history-error')).toBeVisible();
    await expect(drawer.getByTestId('host-document-item-version-delete')).toHaveCount(0);
    await drawer.getByTestId('host-document-history-refresh').click();
    await expect(row(1)).toBeVisible();
    await row(1).getByTestId('host-document-item-version-delete').click();
    await expect(page.getByTestId('host-document-confirm-message')).toContainText('1');
    const confirmation = page.getByRole('dialog').filter({ has: page.getByTestId('host-document-confirm-accept') });
    await expect(confirmation).toContainText('质量手册 · DOC-21');
    await expect.poll(() => confirmation.evaluate(el => el.getBoundingClientRect().width <= innerWidth + 1)).toBe(true);
    await page.getByTestId('host-document-confirm-dismiss').click();
    expect(writes).toEqual([]);
    await row(1).getByTestId('host-document-item-version-delete').click();
    await page.getByTestId('host-document-confirm-accept').click();
    await expect(row(20)).toBeVisible();
    await expect(pager.locator('.btn-next')).toBeDisabled();
    await row(20).getByTestId('host-document-item-version-rollback').click();
    await expect(page.getByTestId('host-document-confirm-message')).toContainText('20');
    await expect(confirmation).toContainText('质量手册 · DOC-21');
    await page.getByTestId('host-document-confirm-accept').click();
    await expect(row(20).locator('.el-tag')).toHaveCount(1);
    await expect(row(20).getByTestId('host-document-item-version-rollback')).toHaveCount(0);
    await expect(row(21).getByTestId('host-document-item-version-rollback')).toBeVisible();
    expect(writes).toEqual([['delete', { version: 22 }], ['rollback', { version: 23 }]]);
    expect(reads).toEqual([1, 2, 2, 1, 1]);
    expect(await drawer.evaluate(el => el.scrollWidth <= el.clientWidth + 1 && el.getBoundingClientRect().width <= innerWidth + 1)).toBe(true);
    expect(errors).toEqual([]);
  });
}
