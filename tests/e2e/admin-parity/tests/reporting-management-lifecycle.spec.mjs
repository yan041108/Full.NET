import { expect, test } from '@playwright/test';
import { mockAuthenticatedRefresh } from '../support/authenticated-session.mjs';

const id = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
const date = '2026-10-10T00:00:00Z';
const source = { id, tenantId: null, name: '管理数据源', providerKey: 'sql_server', serverHost: 'private-db',
  port: 1433, databaseName: 'private-database', username: 'private-user', hasPassword: true,
  trustServerCertificate: false, isEnabled: true, lastTestedAtUtc: null, lastTestStatusKey: null,
  lastTestMessage: null, createdAtUtc: date, updatedAtUtc: null, version: 1 };
const { serverHost, port, databaseName, username, ...sourceSummary } = source;
const directory = { items: [{ ...sourceSummary, maskedDatabaseName: 'private-***', maskedServerEndpoint: 'private-***',
  maskedUsername: 'private-***' }], page: 1, pageSize: 20, total: 1 };
const definition = { id, groupId: id, dataSourceId: id, definitionKey: 'fixture', name: '管理报表',
  description: null, queryPortKey: 'fixture', parameterSchema: [], layoutConfigJson: '{}',
  latestPublishedVersionNumber: 1, isEnabled: true, createdAtUtc: date, updatedAtUtc: null, version: 1 };
const json = (route, value) => route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(value) });

async function boot(page) {
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.route('**/api/v1/**', route => route.fulfill({ status: 404 }));
  await mockAuthenticatedRefresh(page, route => json(route, { accessToken: 'fixture', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' }));
  await page.route('**/api/v1/me', route => json(route, { id, username: 'fixture', displayName: 'Host',
    tenantId: null, actorScope: 'host', scope: 'host', isSuperAdministrator: false, passwordChangeRequired: false,
    permissions: ['reporting.data_sources.read', 'reporting.data_sources.create', 'reporting.data_sources.update',
      'reporting.data_sources.delete', 'reporting.definitions.read', 'reporting.definitions.update',
      'reporting.definitions.publish', 'reporting.definitions.delete', 'reporting.groups.read'],
    sessionId: id, preferredLocale: 'zh-CN', profileVersion: 1 }));
  await page.route('**/api/v1/navigation', route => json(route, ['data-sources', 'definitions'].map((kind, order) => ({
    id: kind, parentId: null, routeName: `reporting-${kind}`, path: `/reporting/${kind}`,
    componentKey: `reporting-${kind}`, title: kind === 'data-sources' ? '数据源管理' : '报表管理', caption: '', icon: 'document', order,
    requiredPermission: kind === 'data-sources' ? 'reporting.data_sources.read' : 'reporting.definitions.read', children: [] }))));
  await page.route('**/api/v1/reporting/data-sources?*', route => json(route, directory));
  await page.route('**/api/v1/reporting/groups', route => json(route, [{ id, parentId: null, name: '管理分组',
    sortOrder: 0, isEnabled: true, createdAtUtc: date, updatedAtUtc: null, version: 1 }]));
  await page.route('**/api/v1/reporting/definitions/' + id, route => json(route, definition));
  await page.route('**/api/v1/reporting/definitions?*', route => json(route, { items: [definition], page: 1, pageSize: 20, total: 1 }));
}

test('数据源真实表单校验、重复提交、确认取消和重试', async ({ page }) => {
  await boot(page); let creates = 0; let deletes = 0; let release;
  const waiting = new Promise(resolve => { release = resolve; });
  await page.route('**/api/v1/reporting/data-sources', async route => {
    creates++; expect(route.request().postDataJSON().password).toBe('not-a-real-secret');
    const { password, ...input } = route.request().postDataJSON();
    await waiting; await json(route, { ...source, ...input });
  });
  await page.route(`**/api/v1/reporting/data-sources/${id}`, route => { deletes++; return json(route, true); });
  await page.goto('/#/reporting/data-sources'); await page.getByTestId('reporting-data-source-create').click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', { name: '确定', exact: true }).click();
  await expect(dialog.locator('.el-form-item__error').first()).toBeVisible(); expect(creates).toBe(0);
  for (const [label, value] of [['名称', '新增数据源'], ['服务器主机', 'localhost'], ['数据库', 'app'], ['只读账号', 'user'], ['密码', 'not-a-real-secret']]) {
    await dialog.locator('.el-form-item').filter({ has: page.locator('label').filter({ hasText: new RegExp(`^${label}$`) }) }).locator('input').fill(value);
  }
  await dialog.getByRole('button', { name: '确定', exact: true }).evaluate(button => { button.click(); button.click(); });
  await expect.poll(() => creates).toBe(1); release(); await expect(dialog).toHaveCount(0);
  await page.getByTestId('reporting-data-source-delete').click();
  await page.getByRole('dialog').getByRole('button', { name: '取消', exact: true }).click(); expect(deletes).toBe(0);
  await page.getByTestId('reporting-data-source-delete').click(); await page.getByTestId('reporting-data-source-confirm').click();
  await expect.poll(() => deletes).toBe(1); await expect(page.getByTestId('reporting-data-source-confirm')).toHaveCount(0);
});

test('离开数据源页取消详情读取，迟到凭据不能弹出；再次进入仍可编辑', async ({ page }) => {
  await boot(page); let reads = 0; let release; let finished = false; let cancelled = false;
  page.on('requestfailed', request => { if (request.url().endsWith(`/reporting/data-sources/${id}`)) cancelled = true; });
  const waiting = new Promise(resolve => { release = resolve; });
  await page.route(`**/api/v1/reporting/data-sources/${id}`, async route => {
    reads++; if (reads === 1) await waiting;
    await json(route, source).catch(() => {}); if (reads === 1) finished = true;
  });
  await page.goto('/#/reporting/data-sources'); await page.getByTestId('reporting-data-source-edit').click();
  await expect.poll(() => reads).toBe(1);
  // 详情加载框是模态窗口，真实地址导航可以离页，不能穿透遮罩点击菜单。
  await page.goto('/#/reporting/definitions');
  await expect(page).toHaveURL(/reporting\/definitions/u); await expect.poll(() => cancelled).toBe(true);
  await expect(page.getByRole('dialog')).toHaveCount(0); release(); await expect.poll(() => finished).toBe(true);
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await page.getByRole('menuitem', { name: '报表数据源', exact: true }).click();
  await page.getByTestId('reporting-data-source-edit').click(); await expect(page.getByRole('dialog')).toBeVisible();
  await expect(page.getByRole('dialog').locator('.el-form-item').filter({ has: page.locator('label').filter({ hasText: /^名称$/u }) }).locator('input')).toHaveValue(source.name);
  await expect(page.getByRole('dialog').locator('input[type=password]')).toHaveValue('');
});

test('报表发布防重、版本错误可见、关闭发布窗口清除发布备注', async ({ page }) => {
  // 路由模块晚于认证响应时仍应保留深链接，不能悄悄跳到首个有权导航。
  await page.route('**/src/views/ReportingDefinitionsView.vue*', async route => {
    const response = await route.fetch();
    await new Promise(resolve => setTimeout(resolve, 500));
    await route.fulfill({ response });
  });
  await boot(page); let publishes = 0; let release;
  const waiting = new Promise(resolve => { release = resolve; });
  await page.route(`**/api/v1/reporting/definitions/${id}/publish`, async route => {
    publishes++; expect(route.request().postDataJSON().changeNote).toBeNull(); await waiting;
    await json(route, { id, definitionId: id, versionNumber: 2, dataSourceId: id, queryPortKey: 'fixture',
      parameterSchema: [], layoutConfigJson: '{}', changeNote: null, publishedByUserId: id, publishedAtUtc: date });
  });
  await page.route(`**/api/v1/reporting/definitions/${id}/versions?*`, route => route.fulfill({ status: 503,
    contentType: 'application/problem+json', body: JSON.stringify({ status: 503, code: 'fixture.unavailable', title: '版本服务不可用' }) }));
  await page.goto('/#/reporting/definitions');
  await expect(page).toHaveURL(/#\/reporting\/definitions$/u);
  const row = page.getByRole('row').filter({ hasText: '管理报表' });
  async function openAction(testId) {
    await row.waitFor();
    const action = page.getByTestId(testId);
    if (!await action.isVisible()) await row.getByTestId('art-table-action-more').click();
    await action.click();
  }
  await openAction('reporting-config-publish');
  const note = page.getByTestId('reporting-config-publish-note');
  await note.fill('未提交的草稿备注');
  await page.getByTestId('reporting-publication-close').click();
  await expect(note).toBeHidden();
  await openAction('reporting-config-publish');
  await expect(note).toHaveValue('');
  await page.getByTestId('reporting-config-publish-confirm').evaluate(button => { button.click(); button.click(); });
  await expect.poll(() => publishes).toBe(1);
  release();
  await expect(page.locator('.el-message--success')).toBeVisible();
  await openAction('reporting-config-history');
  const versions = page.getByRole('dialog').filter({ has: page.getByTestId('reporting-history-retry') });
  await expect(versions).toBeVisible();
  await expect(versions.locator('.el-alert--error')).toContainText('版本服务不可用');
  await expect(versions.locator('.el-table__body-wrapper tbody tr')).toHaveCount(0);
});
