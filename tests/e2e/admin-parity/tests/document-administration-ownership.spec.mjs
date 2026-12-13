import { expect, test } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';

test.use({ viewport: { width: Number(process.env.FULLNET_ADMIN_PARITY_VIEWPORT_WIDTH ?? 1440), height: 900 } });
test.afterEach(async ({ page }, info) => {
  await page.screenshot({ path: info.outputPath('page.png'), fullPage: true });
});

const id = '019bc2b1-2a40-7cc3-8992-a80de51bf299', other = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
const third = '01912345-6789-7abc-8def-0123456789af';
const doc = { visibilityMode: 'host', id, documentNo: 'DOC-1', title: '管理验收文档', description: null, categoryId: null, categoryName: null, categoryColor: null, documentType: 1, sizeKb: 0, thumbnail: null, status: 1, accessCount: 0, sort: 0, lastAccessTime: null, currentVersion: null, tags: [], createdAtUtc: '2026-10-10T00:00:00Z', createdByUserId: id, updatedAtUtc: null, updatedByUserId: null, deletedAtUtc: null, deletedByUserId: null, version: 2 };
const second = { ...doc, id: other, documentNo: 'DOC-2', title: '第二文档' };
const permission = { id, documentId: id, userId: id, actions: ['read'], createdAtUtc: '2026-10-10T00:00:00Z' };
const added = { ...permission, id: other, userId: other, actions: ['write'] };
const json = (route, value) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(value) });
async function boot(page, recycle = false, recycleRows = () => [doc, second]) {
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.route('**/api/v1/**', route => route.fulfill({ status: 404 }));
  await mockAuthenticatedRefresh(page, route => json(route, { accessToken: 'fixture', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' }));
  const permissions = recycle ? ['read', 'restore', 'purge'].map(action => 'document.host_recycle_bin.' + action) : ['document.host_documents.read', 'document.host_permissions.read', 'document.host_permissions.set'];
  await page.route('**/api/v1/me', route => json(route, { id, username: 'fixture', displayName: 'Host', tenantId: null, actorScope: 'host', scope: 'host', isSuperAdministrator: false, passwordChangeRequired: false, permissions, sessionId: id, preferredLocale: 'zh-CN', profileVersion: 1 }));
  const routeName = recycle ? 'document-recycle-bin' : 'document-permissions', path = recycle ? '/document/recycle-bin' : '/document/permissions';
  await page.route('**/api/v1/navigation', route => json(route, [{ id: 'fixture', parentId: null, routeName, path, componentKey: routeName, title: '文档管理', caption: '', icon: 'document', order: 1, requiredPermission: recycle ? 'document.host_recycle_bin.read' : 'document.host_permissions.read', children: [] }]));
  let lists = 0;
  await page.route('**/api/v1/document/host/' + (recycle ? 'recycle-bin' : 'items') + '?*', route => {
    const rows = recycle ? recycleRows() : [doc, second];
    lists++; return json(route, { items: recycle ? rows.map(item => ({ ...item, deletedAtUtc: '2026-10-10T00:00:00Z', deletedByUserId: id })) : rows, page: 1, pageSize: 20, total: rows.length });
  });
  await page.route('**/api/v1/document/host/permissions/snapshot/*', route => json(route, { documentId: id, visibilityMode: 'restricted', version: 7, permissions: [permission] }));
  await page.goto('/#' + path);
  await expect(page.getByTestId(recycle ? 'document-recycle-restore' : 'document-permissions-set').first()).toBeEnabled();
  await expect.poll(() => lists).toBe(1); return () => lists;
}
async function assertDialogFits(page) {
  await expect.poll(async () => {
    const box=await page.getByRole('dialog').boundingBox();
    return !!box && box.x >= 0 && box.x + box.width <= page.viewportSize().width;
  }).toBe(true);
}
async function openAcl(page) {
  await page.getByTestId('document-permissions-set').first().click();
  await expect(page.getByTestId('document-permissions-save')).toBeEnabled();
  await assertDialogFits(page);
}
async function inputAcl(page, user = other) {
  await page.getByTestId('document-permissions-user-id').fill(user);
  await page.getByTestId('document-permissions-actions').click();
  await page.getByRole('option', { name: 'read', exact: true }).click();
  await page.getByRole('option', { name: 'write', exact: true }).click();
  await page.keyboard.press('Escape');
}

test('权限读取错配不开放保存，重读成功后保留其他授权', async ({ page }) => {
  await boot(page); let reads = 0, writes = 0;
  await page.route('**/api/v1/document/host/permissions/snapshot/' + id, route => json(route, { documentId: id, visibilityMode: 'restricted', version: 7, permissions: ++reads === 1 ? [{ ...permission, documentId: other }] : [permission] }));
  await page.route('**/api/v1/document/host/permissions', route => {
    writes++; expect(route.request().postDataJSON()).toEqual({ documentId: id, visibilityMode: 'restricted', version: 7, permissions: [{ userId: id, actions: ['read'] }, { userId: other, actions: ['write'] }] });
    return json(route, [added, permission]);
  });
  await page.getByTestId('document-permissions-set').first().click(); await expect(page.locator('.el-alert--error')).toBeVisible();
  await expect(page.getByTestId('document-permissions-save')).toHaveCount(0); expect(writes).toBe(0);
  await page.getByTestId('document-permissions-load').click(); await expect(page.getByTestId('document-permissions-save')).toBeEnabled();
  await assertDialogFits(page);
  await inputAcl(page); await page.getByTestId('document-permissions-save').click(); await expect(page.locator('.el-message--success')).toBeVisible();
  await expect(page.getByTestId('document-permissions-user-id')).toHaveValue(''); expect(writes).toBe(1);
  await page.getByTestId('document-permissions-user-id').focus(); await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toHaveCount(0);
});

test('保存结果不确定时禁止旧快照重试，重读保留已提交用户', async ({ page }) => {
  await boot(page); let writes = 0, committed = false;
  await page.route('**/api/v1/document/host/permissions/snapshot/' + id, route => json(route, { documentId: id, visibilityMode: 'restricted', version: committed ? 8 : 7, permissions: committed ? [permission, added] : [permission] }));
  await page.route('**/api/v1/document/host/permissions', route => {
    writes++; const payload = route.request().postDataJSON(); expect(payload.version).toBe(writes === 1 ? 7 : 8);
    if (writes === 1) { committed = true; return json(route, [{ ...permission, documentId: other }]); }
    expect(payload.permissions).toEqual([{ userId: id, actions: ['read'] }, { userId: other, actions: ['write'] }, { userId: third, actions: ['write'] }]);
    return json(route, [permission, added, { ...added, id: third, userId: third }]);
  });
  await openAcl(page); await inputAcl(page); await page.getByTestId('document-permissions-save').click();
  await expect(page.locator('.el-message--error')).toBeVisible(); await expect(page.getByTestId('document-permissions-save')).toHaveCount(0); expect(writes).toBe(1);
  await page.getByTestId('document-permissions-load').click(); await expect(page.getByTestId('document-permissions-save')).toBeEnabled();
  await inputAcl(page, third); await page.getByTestId('document-permissions-save').click(); await expect(page.locator('.el-message--success')).toBeVisible(); expect(writes).toBe(2);
});

test('关闭在途权限保存中止请求，重开清空输入', async ({ page }) => {
  await boot(page); let release, started = false, finished = false, cancelled = false, writes = 0;
  const pending = new Promise(resolve => { release = resolve; });
  page.on('requestfailed', request => { if (request.url().endsWith('/host/permissions') && request.method() === 'POST') cancelled = true; });
  await page.route('**/api/v1/document/host/permissions', async route => { writes++; started = true; await pending; await json(route, [permission, added]).catch(() => {}); finished = true; });
  await openAcl(page); await inputAcl(page); await page.getByTestId('document-permissions-save').click(); await expect.poll(() => started).toBe(true);
  await page.getByRole('dialog').getByRole('button', { name: '取消', exact: true }).click(); await expect(page.getByRole('dialog')).toHaveCount(0);
  release(); await expect.poll(() => finished).toBe(true); await expect.poll(() => cancelled).toBe(true); await expect(page.locator('.el-message--success,.el-message--error')).toHaveCount(0);
  await page.getByTestId('document-permissions-set').first().click();
  await expect(page.getByTestId('document-permissions-user-id')).toHaveValue('');
  await expect(page.getByTestId('document-permissions-save')).toHaveCount(0);
  await page.getByTestId('document-permissions-recover').click();
  await page.getByTestId('document-permissions-recovery-confirm').click();
  await expect(page.getByTestId('document-permissions-save')).toBeEnabled(); expect(writes).toBe(1);
});

test('授权连续保存使用提交修订号，不使用文档列表旧版本', async ({ page }) => {
  await boot(page); let writes = 0;
  await page.route('**/api/v1/document/host/permissions', route => {
    const payload = route.request().postDataJSON();
    expect(payload.version).toBe(++writes === 1 ? 7 : 8);
    return json(route, writes === 1 ? [permission, added] : [permission, added, { ...added, id: third, userId: third }]);
  });
  await openAcl(page); await inputAcl(page); await page.getByTestId('document-permissions-save').click();
  await expect(page.getByTestId('document-permissions-user-id')).toHaveValue('');
  await inputAcl(page, third); await page.getByTestId('document-permissions-save').click();
  await expect(page.getByTestId('document-permissions-user-id')).toHaveValue(''); expect(writes).toBe(2);
});

test('授权冲突阻止旧快照提交，重读后保留另一管理员的授权', async ({ page }) => {
  await boot(page); let writes = 0;
  await page.route('**/api/v1/document/host/permissions/snapshot/' + id, route => json(route, {
    documentId: id, visibilityMode: 'restricted', version: writes ? 9 : 7, permissions: writes ? [permission, added] : [permission]
  }));
  await page.route('**/api/v1/document/host/permissions', route => {
    const payload = route.request().postDataJSON(); writes++;
    if (writes === 1) {
      expect(payload.version).toBe(7);
      return route.fulfill({ status: 409, contentType: 'application/problem+json', body: JSON.stringify({ type: 'about:blank', title: 'Conflict', status: 409, code: 'document.host_permission.version_conflict' }) });
    }
    expect(payload.version).toBe(9);
    expect(payload.permissions).toEqual([{ userId: id, actions: ['read'] }, { userId: other, actions: ['write'] }, { userId: third, actions: ['write'] }]);
    return json(route, [permission, added, { ...added, id: third, userId: third }]);
  });
  await openAcl(page); await inputAcl(page); await page.getByTestId('document-permissions-save').click();
  await expect(page.getByTestId('document-permissions-save')).toHaveCount(0);
  await page.getByTestId('document-permissions-load').click(); await expect(page.getByTestId('document-permissions-save')).toBeEnabled();
  await inputAcl(page, third); await page.getByTestId('document-permissions-save').click();
  await expect(page.getByTestId('document-permissions-user-id')).toHaveValue(''); expect(writes).toBe(2);
});

test('恢复拒绝其他条目响应，刷新核实后才能人工重试', async ({ page }) => {
  let restored = false; const lists = await boot(page, true, () => restored ? [second] : [doc, second]); let restores = 0;
  await page.route('**/api/v1/document/host/recycle-bin/' + id + '/restore', route => { expect(route.request().postDataJSON()).toEqual({ version: 2 }); restored = ++restores === 2; return json(route, { ...doc, id: restored ? id : other, version: 3 }); });
  await page.getByTestId('document-recycle-restore').first().click();
  await expect(page.locator('.el-alert--error')).toBeVisible(); await expect.poll(lists).toBe(2);
  await expect(page.getByTestId('document-recycle-restore').first()).toBeDisabled(); expect(restores).toBe(1);
  await page.getByTestId('document-recycle-recover').first().click(); await page.getByTestId('document-recycle-confirm').click();
  expect(restores).toBe(1);
  await page.getByTestId('document-recycle-restore').first().click(); await expect.poll(lists).toBe(3); expect(restores).toBe(2);
  await expect(page.getByTestId('document-recycle-receipt')).toContainText('1/1');
});

test('永久清除false不报成功，确认重试后刷新', async ({ page }) => {
  let purges = 0; const lists = await boot(page, true, () => purges === 2 ? [second] : [doc, second]);
  await page.route('**/api/v1/document/host/recycle-bin/' + id + '/purge', route => json(route, ++purges !== 1));
  await page.getByTestId('document-recycle-purge').first().click(); await page.getByTestId('document-recycle-confirm').click();
  await expect(page.locator('.el-alert--error')).toContainText('client.document_purge_failed');
  await expect(page.locator('.el-message--warning')).toBeVisible(); expect(lists()).toBe(1); await expect(page.locator('.el-message--success')).toHaveCount(0);
  await page.getByTestId('document-recycle-purge').first().click(); await page.getByTestId('document-recycle-confirm').click();
  await expect.poll(lists).toBe(2); expect(purges).toBe(2);
});

test('批量恢复冻结选择，在途取消勾选不改变剩余目标', async ({ page }) => {
  const completed = new Set(); const lists = await boot(page, true, () => [doc, second].filter(row => !completed.has(row.id))); const restored = []; let release;
  const pending = new Promise(resolve => { release = resolve; });
  await page.route('**/api/v1/document/host/recycle-bin/*/restore', async route => {
    const target = route.request().url().split('/').at(-2); restored.push(target); expect(route.request().postDataJSON()).toEqual({ version: 2 });
    if (restored.length === 1) await pending; completed.add(target); await json(route, { ...(target === id ? doc : second), version: 3 });
  });
  const selectAll = page.locator('.el-table__header-wrapper .el-checkbox').first();
  await selectAll.click(); await page.getByTestId('document-recycle-batch-restore').click(); await expect.poll(() => restored.length).toBe(1);
  await selectAll.click(); release(); await expect.poll(lists).toBe(2); expect(restored).toEqual([id, other]);
});

test('离开回收站回收清除确认，不发送永久删除', async ({ page }) => {
  await boot(page, true); let purges = 0;
  await page.route('**/api/v1/document/host/recycle-bin/*/purge', route => { purges++; return json(route, true); });
  await page.getByTestId('document-recycle-purge').first().click(); await expect(page.getByRole('dialog')).toContainText(doc.title);
  await page.goto('/#/document/share/PUBLIC'); await expect(page.getByRole('dialog')).toHaveCount(0); expect(purges).toBe(0);
});
