import { expect, test } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import path from 'node:path';
import { openPositionImport } from './support/import-task.mjs';
import { loginAsHostAdmin, enterDevelopmentTenant, clickMainNavLink } from './support/real-stack-auth.mjs';

test('确认取消本人待执行导入，刷新详情与本人任务均保持终态', async ({ page }) => {
  test.setTimeout(150_000); const evidence = process.env.FULLNET_IMPORT_CANCELLATION_UI_EVIDENCE;
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.setViewportSize({ width: 1440, height: 1000 }); await loginAsHostAdmin(page); await enterDevelopmentTenant(page, 'Acme Corporation');
  await clickMainNavLink(page, /导入任务/);
  const create = await openPositionImport(page);
  await create.getByTestId('import-create-file').setInputFiles(path.join(evidence, 'cancel-positions.xlsx'));
  const upload = page.waitForResponse(res => res.request().method() === 'POST' && new URL(res.url()).pathname === '/api/v1/import-export/tasks');
  await create.getByTestId('import-create-submit').click();
  const task = await (await upload).json();
  expect(task.statusKey).toBe('preview_succeeded');
  const detail = page.getByRole('dialog', { name: '任务详情', exact: true });
  await expect(detail.getByTestId('import-task-detail-id')).toHaveText(task.id);
  const cancel = detail.getByTestId('import-export-task-cancel');
  const confirm = page.getByTestId('import-cancel-confirm');
  const requests = [];
  page.on('request', request => {
    if (request.method() === 'POST' && request.url().endsWith('/' + task.id + '/cancel')) requests.push(request.postDataJSON());
  });
  await expect(cancel).toBeEnabled(); await cancel.click();
  await expect(confirm).toBeVisible(); await page.getByTestId('import-cancel-dismiss').click();
  await expect(confirm).toHaveCount(0); expect(requests).toHaveLength(0);
  await cancel.click(); await expect(confirm).toBeVisible();
  const response = page.waitForResponse(result => result.request().method() === 'POST' && result.url().endsWith('/' + task.id + '/cancel'));
  await confirm.click(); const canceled = await response;
  expect(canceled.status(), await canceled.text()).toBe(200);
  const result = await canceled.json();
  expect(result).toMatchObject({ id: task.id, statusKey: 'canceled' });
  expect(requests).toEqual([{ version: task.version }]);
  await expect(detail.getByText('已取消', { exact: true })).toBeVisible(); await expect(cancel).toHaveCount(0);
  await expect(detail.getByTestId('import-export-task-execute')).toHaveCount(0);
  const refresh = page.waitForResponse(res => res.request().method() === 'GET' && res.url().endsWith('/' + task.id));
  await detail.getByTestId('import-export-task-detail-refresh').click();
  expect(await (await refresh).json()).toMatchObject({ id: task.id, statusKey: 'canceled', version: result.version });
  await expect(detail.getByText('已取消', { exact: true })).toBeVisible();
  await page.setViewportSize({ width: 390, height: 844 }); await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
  await expect(page.locator('.el-message')).toHaveCount(0);
  const axe = await new AxeBuilder({ page }).include('.el-drawer').withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze();
  expect(axe.violations.filter(item => ['critical', 'serious'].includes(item.impact))).toEqual([]);
  await page.screenshot({ path: path.join(evidence, 'import-canceled-mobile.png'), animations: 'disabled' }); await page.keyboard.press('Escape');
  await page.setViewportSize({ width: 1440, height: 1000 }); await clickMainNavLink(page, /我的任务/);
  const imports = page.getByTestId('my-tasks-imports');
  // 断言真实数据行，避免把筛选下拉中的隐藏“已取消”选项误当成任务终态。
  const status = imports.locator('.el-table__body-wrapper .el-tag'); await expect(status).toBeVisible(); await expect(status).toHaveText('已取消');
  await expect(imports.getByTestId('my-tasks-cancel')).toHaveCount(0); await page.screenshot({ path: path.join(evidence, 'my-tasks-canceled.png'), animations: 'disabled' });

  // 第一份工作簿未执行，重新上传后只允许新任务排队，不能误用已取消任务的标识。
  await clickMainNavLink(page, /导入任务/);
  const second = await openPositionImport(page);
  await second.getByTestId('import-create-file').setInputFiles(path.join(evidence, 'cancel-positions.xlsx'));
  const uploading = page.waitForResponse(res => res.request().method() === 'POST' && new URL(res.url()).pathname === '/api/v1/import-export/tasks');
  await second.getByTestId('import-create-submit').click();
  const next = await (await uploading).json();
  expect(next.id).not.toBe(task.id); expect(next.statusKey).toBe('preview_succeeded');
  await expect(detail.getByTestId('import-task-detail-id')).toHaveText(next.id);
  await page.keyboard.press('Escape'); await expect(detail).not.toBeVisible(); await clickMainNavLink(page, /我的任务/);
  const execute = imports.getByTestId('my-tasks-execute');
  await expect(execute).toBeEnabled();
  const calls = [];
  page.on('request', request => {
    if (request.url().includes('/import-export/tasks/' + next.id)) calls.push(request.method());
  });
  const executing = page.waitForResponse(res => res.request().method() === 'POST' && res.url().endsWith('/' + next.id + '/execute'));
  await execute.click();
  const queued = await (await executing).json();
  expect(queued).toMatchObject({ id: next.id, statusKey: 'queued' });
  expect(queued.version).toBeGreaterThan(next.version);
  await expect(imports.locator('.el-table__body-wrapper .el-tag')).toHaveText(['排队中', '已取消']);
  await expect(execute).toHaveCount(0);
  expect(calls).toEqual(['GET', 'POST']);
  expect(requests).toHaveLength(1);
});
