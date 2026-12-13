import { expect, test } from '@playwright/test';
import {
  clickMainNavLink,
  loginAsHostAdmin
} from './support/real-stack-auth.mjs';
import {
  accessDocumentShareViaApi,
  createPublishedDocumentViaApi,
  createHostDocumentShareViaApi
} from './support/document-real-stack.mjs';

test.beforeEach(async ({ page }) => {
  test.setTimeout(90_000);
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

function requireVue(clientKind) {
  test.skip(clientKind === 'layui', 'Document 分享页面仅在 Vue 管理端交付。');
}

test('Host 管理员可创建分享并在禁用后拒绝匿名访问', async ({ page, request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);

  const document = await createPublishedDocumentViaApi(request, clientKind);
  const share = await createHostDocumentShareViaApi(request, clientKind, document.id);

  const enabledAccess = await accessDocumentShareViaApi(request, share.shareCode);
  expect(enabledAccess.ok()).toBeTruthy();

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /文档分享/, '文档');
  await expect(page.getByRole('heading', { name: '文档分享', exact: true })).toBeVisible();

  const row = page.locator('.el-table__row').filter({ hasText: share.shareCode });
  await expect(row).toBeVisible();
  await row.getByTestId('document-share-toggle').click();
  await expect(page.getByText('分享状态已更新')).toBeVisible({ timeout: 15_000 });

  const disabledAccess = await accessDocumentShareViaApi(request, share.shareCode);
  expect(disabledAccess.ok()).toBeFalsy();
});

test('Host 管理员可通过 UI 创建分享', async ({ page, request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  requireVue(clientKind);

  const document = await createPublishedDocumentViaApi(request, clientKind);

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /文档分享/, '文档');
  await expect(page.getByRole('heading', { name: '文档分享', exact: true })).toBeVisible();

  await page.getByTestId('document-share-create').click();
  await page.getByTestId('document-share-document-select').click();
  await page.getByRole('option', { name: `${document.title} (${document.documentNo})` }).click();
  const form = page.getByTestId('document-share-editor-form');
  await form.locator('input[type=password]').fill('Share-test-2026');
  await form.getByRole('textbox', { name: /访问.*次数|访问上限/ }).fill('3');
  const creating = page.waitForResponse(response => response.request().method() === 'POST'
    && new URL(response.url()).pathname === '/api/v1/document/host/shares');
  await page.getByTestId('document-share-editor-submit').click();
  const created = await creating;
  expect(created.status()).toBe(201);
  expect(await created.json()).toMatchObject({ documentId: document.id, hasPassword: true, maxAccessCount: 3, version: 1 });
  await expect(page.getByText('分享已创建')).toBeVisible({ timeout: 15_000 });
  await expect(page.locator('.el-table__row').filter({ hasText: document.title })).toBeVisible({
    timeout: 15_000
  });
});

test('分享已提交但回执丢失，刷新后显式重试仍只有一份原链接', async ({ page, request }) => {
  const document = await createPublishedDocumentViaApi(request, 'vue');
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /文档分享/, '文档');
  let created;
  const writes = [];
  await page.route('**/api/v1/document/host/shares', async route => {
    if (route.request().method() !== 'POST') return route.continue();
    writes.push(route.request().postDataJSON());
    if (writes.length > 1) return route.continue();
    const response = await route.fetch();
    expect(response.status()).toBe(201);
    created = await response.json();
    await route.abort('failed');
  });
  const open = async () => {
    await page.getByTestId('document-share-create').click();
    await page.getByTestId('document-share-document-select').click();
    await page.getByRole('option', { name: `${document.title} (${document.documentNo})` }).click();
  };
  await open();
  await page.getByTestId('document-share-editor-submit').click();
  const review = page.getByTestId('document-share-review');
  await expect(review).toBeVisible();
  await expect(page.getByTestId('document-share-editor-submit')).toHaveCount(0);
  await review.getByRole('button', { name: '查看分享列表' }).click();
  await expect(page.locator('.el-table__row').filter({ hasText: created.shareCode })).toContainText(document.title);
  await page.reload();
  await open();
  await expect(review).toBeVisible();
  expect(writes).toHaveLength(1);
  const replay = page.waitForResponse(response => response.request().method() === 'POST'
    && new URL(response.url()).pathname === '/api/v1/document/host/shares');
  await review.getByTestId('document-share-retry').click();
  const result = await replay;
  expect(result.status()).toBe(201);
  expect(await result.json()).toEqual(created);
  expect(writes).toHaveLength(2);
  expect(writes[1].requestKey).toBeTruthy();
  expect(writes[1]).toEqual(writes[0]);
  await expect(page.getByRole('dialog')).toHaveCount(0);
  await expect(page.locator('.el-table__row').filter({ hasText: document.title })).toHaveCount(1);
});
