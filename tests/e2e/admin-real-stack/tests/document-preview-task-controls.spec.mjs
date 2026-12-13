import { expect, test } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import path from 'node:path';
import { clickMainNavLink, loginAsHostAdmin } from './support/real-stack-auth.mjs';
import { createHostDocumentItemViaApi } from './support/document-real-stack.mjs';

test.use({ actionTimeout: 15_000 });

test('按当前版本创建预览，确认取消后在原文件版本上独立重试', async ({ page, request }) => {
  test.setTimeout(150_000); const evidence = process.env.FULLNET_PREVIEW_CONTROLS_UI_EVIDENCE;
  const title = `Preview controls ${Date.now().toString(36)}`; const document = await createHostDocumentItemViaApi(request, 'vue', { title });
  const base = '/api/v1/document/host/preview-tasks';
  const cancelWrites = [];
  page.on('request', req => {
    if (req.method() === 'POST' && new URL(req.url()).pathname.endsWith('/cancel')) cancelWrites.push(req.postDataJSON());
  });
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN')); await page.setViewportSize({ width: 1440, height: 1000 });
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /Host 文档库/, '文档');
  const entry = page.locator('.host-document-items-view .el-table__row').filter({ hasText: title });
  const file = entry.getByTestId('host-document-item-version-file');
  const submit = entry.getByTestId('host-document-item-upload-version');
  const uploadPath = `/api/v1/document/host/items/${document.id}/versions/upload`;
  // 首次请求交给真实 API 提交，只丢弃浏览器收到的回执，随后由用户显式重试。
  let first;
  const uploads = [];
  page.on('request', req => {
    if (req.method() === 'POST' && new URL(req.url()).pathname === uploadPath) uploads.push(req);
  });
  await page.route('**' + uploadPath, async route => {
    const response = await route.fetch();
    expect(response.status(), await response.text()).toBe(200);
    first = await response.json();
    await route.abort('failed');
  }, { times: 1 });
  await file.setInputFiles({ name: 'sample.docx', mimeType: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
    buffer: Buffer.from('office-e2e') });
  await submit.click();
  await expect.poll(() => first?.appliedVersionId).toBeTruthy();
  await expect(submit).toBeEnabled();
  await expect(submit).toHaveText('重试上传');
  await expect(file).toHaveValue(/sample\.docx$/);
  await expect(entry.getByTestId('host-document-upload-receipt')).toHaveCount(0);
  expect(uploads).toHaveLength(1);
  const replay = page.waitForResponse(result => new URL(result.url()).pathname === uploadPath && result.request().method() === 'POST');
  await submit.click();
  const uploaded = await replay;
  expect(uploaded.status(), await uploaded.text()).toBe(200);
  const version = first.currentVersion;
  expect(first.appliedVersionId).toBe(version.id);
  expect(await uploaded.json()).toMatchObject({ id: document.id, version: first.version,
    appliedVersionId: version.id, currentVersion: { id: version.id, versionNumber: 1 } });
  await expect(entry.getByTestId('host-document-upload-receipt')).toContainText(version.id);
  await expect(file).toHaveValue(''); await expect(submit).toBeDisabled();
  await expect(submit).toHaveText('上传新版本');
  expect(uploads).toHaveLength(2);
  await clickMainNavLink(page, /预览任务/, '文档');
  await page.getByTestId('document-preview-task-create').click();
  const form = page.getByTestId('document-preview-task-editor-form');
  await form.getByRole('textbox', { name: /文档 ID$/ }).fill(document.id);
  const creating = page.waitForResponse(response => new URL(response.url()).pathname.replace(/\/$/, '') === base && response.request().method() === 'POST');
  await page.getByTestId('document-preview-task-editor-submit').click();
  const created = await creating;
  expect(created.status(), await created.text()).toBe(201);
  expect(created.request().postDataJSON()).toEqual({ documentItemId: document.id, versionId: null });
  const original = await created.json();
  expect(original).toMatchObject({ documentItemId: document.id, versionId: version.id, statusKey: 'pending' });
  const drawer = page.getByRole('dialog', { name: '文档预览任务详情', exact: true });
  const receipt = page.getByTestId('document-preview-receipt');
  await expect(drawer.getByTestId('document-preview-detail-id')).toHaveText(original.id);
  await expect(drawer.getByTestId('document-preview-version-id')).toHaveText(version.id);
  await expect(drawer.getByTestId('document-preview-source-file')).toHaveText(original.sourceFileId);
  await expect(receipt).toContainText(version.id);
  await page.keyboard.press('Escape'); await expect(drawer).not.toBeVisible();
  const row = page.locator('.document-preview-tasks-view .el-table__row').filter({ hasText: title }); await expect(row).toBeVisible();
  await row.getByTestId('document-preview-task-cancel').click(); const confirmation = page.getByRole('dialog', { name: '确认取消预览转换', exact: true });
  await expect(confirmation).toBeVisible(); await expect(confirmation).toContainText(title); await expect(confirmation).toContainText('临时文件由后台释放');
  // 先退出一次确认，证明点击入口本身不会发送取消写入。
  await expect(confirmation).toContainText(original.id);
  await confirmation.getByTestId('document-preview-cancel-dismiss').click(); await expect(confirmation).not.toBeVisible();
  await expect(row.locator('.el-tag')).toHaveText('待处理'); expect(cancelWrites).toEqual([]);
  await row.getByTestId('document-preview-task-cancel').click(); const canceled = page.waitForResponse(response => new URL(response.url()).pathname === `/api/v1/document/host/preview-tasks/${original.id}/cancel`);
  await confirmation.getByTestId('document-preview-cancel-confirm').click(); const response = await canceled;
  expect(response.status(), await response.text()).toBe(200); expect(await response.json()).toMatchObject({ id: original.id, statusKey: 'cancelled', version: original.version + 1, versionId: version.id });
  expect(cancelWrites).toEqual([{ version: original.version }]);
  await page.getByTestId('document-preview-refresh').click(); await expect(row.locator('.el-tag')).toHaveText('已取消');
  await expect(row.getByTestId('document-preview-task-cancel')).toHaveCount(0); await expect(row.getByTestId('document-preview-task-open-pdf')).toHaveCount(0);
  const retry = page.waitForResponse(result => new URL(result.url()).pathname === `/api/v1/document/host/preview-tasks/${original.id}/retry` && result.request().method() === 'POST');
  await row.getByTestId('document-preview-task-retry').click(); const retryResponse = await retry; expect(retryResponse.status(), await retryResponse.text()).toBe(200);
  const next = await retryResponse.json(); expect(next.id).not.toBe(original.id); expect(next.documentItemId).toBe(document.id); expect(next.statusKey).toBe('pending');
  expect(next).toMatchObject({ versionId: version.id, sourceFileId: original.sourceFileId });
  await expect(drawer.getByTestId('document-preview-detail-id')).toHaveText(next.id);
  await expect(drawer.getByTestId('document-preview-version-id')).toHaveText(version.id);
  await page.keyboard.press('Escape'); await expect(drawer).not.toBeVisible();
  await expect(page.locator('.document-preview-tasks-view .el-table__row').filter({ hasText: title })).toHaveCount(2);
  await page.setViewportSize({ width: 390, height: 844 }); await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
  await expect(page.locator('.el-message')).toHaveCount(0); const accessibility = await new AxeBuilder({ page }).include('.document-preview-tasks-view').withTags(['wcag2a', 'wcag2aa', 'wcag21aa']).analyze();
  expect(accessibility.violations.filter(item => ['critical', 'serious'].includes(item.impact))).toEqual([]);
  await page.screenshot({ path: path.join(evidence, 'preview-controls-mobile.png'), animations: 'disabled' });
  await page.setViewportSize({ width: 1440, height: 1000 }); await page.screenshot({ path: path.join(evidence, 'preview-controls-desktop.png'), animations: 'disabled' });
});
