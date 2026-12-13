import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  crudTableRow,
  loginAsHostAdmin,
  loginHostAdminAccessToken
} from './support/real-stack-auth.mjs';

const apiBaseUrl = process.env.FULLNET_E2E_API_URL ?? 'http://localhost:5149';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
  });
});

function authHeaders(token, origin) {
  return {
    Authorization: `Bearer ${token}`,
    Origin: origin,
    'Content-Type': 'application/json'
  };
}

async function createAndPublishAnnouncement(request, clientKind) {
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const headers = authHeaders(token, origin);
  const stamp = Date.now().toString(36);
  const title = `E2E 公告 ${stamp}`;

  const createResponse = await request.post(
    `${apiBaseUrl}/api/v1/notifications/host-announcements`,
    { headers, data: { title, content: `正文 ${stamp}` } }
  );
  expect(createResponse.status()).toBe(201);
  const draft = await createResponse.json();

  const publishResponse = await request.post(
    `${apiBaseUrl}/api/v1/notifications/host-announcements/${draft.id}/publish`,
    { headers, data: { version: draft.version } }
  );
  expect(publishResponse.ok()).toBeTruthy();
  const published = await publishResponse.json();
  return { token, origin, headers, title, published };
}

test('Host 用户可收件、标记已读并查询发布方统计（清单 42 API）', async ({
  request
}, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const { token, origin, headers, title, published } = await createAndPublishAnnouncement(
    request,
    clientKind
  );

  const unreadResponse = await request.get(
    `${apiBaseUrl}/api/v1/notifications/my-host-announcements/unread-count`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(unreadResponse.ok()).toBeTruthy();
  const unread = await unreadResponse.json();
  expect(unread.unreadCount).toBeGreaterThanOrEqual(1);

  const listResponse = await request.get(
    `${apiBaseUrl}/api/v1/notifications/my-host-announcements?page=1&pageSize=20&isRead=false`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(listResponse.ok()).toBeTruthy();
  const list = await listResponse.json();
  const row = list.items.find(item => item.id === published.id);
  expect(row).toBeTruthy();
  expect(row.isRead).toBe(false);
  expect(row.title).toBe(title);

  const readResponse = await request.post(
    `${apiBaseUrl}/api/v1/notifications/my-host-announcements/${published.id}/read`,
    { headers }
  );
  expect(readResponse.ok()).toBeTruthy();
  const detail = await readResponse.json();
  expect(detail.isRead).toBe(true);
  expect(detail.readAtUtc).toBeTruthy();

  const statsResponse = await request.get(
    `${apiBaseUrl}/api/v1/notifications/host-announcements/${published.id}/read-stats`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(statsResponse.ok()).toBeTruthy();
  const stats = await statsResponse.json();
  expect(stats.readCount).toBeGreaterThanOrEqual(1);
  expect(stats.eligibleRecipientCount).toBeGreaterThanOrEqual(stats.readCount);

  const receiptsResponse = await request.get(
    `${apiBaseUrl}/api/v1/notifications/host-announcements/${published.id}/read-receipts?page=1&pageSize=20`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(receiptsResponse.ok()).toBeTruthy();
  const receipts = await receiptsResponse.json();
  expect(receipts.total).toBeGreaterThanOrEqual(1);
});

test('Host 管理员可在「我收到的公告」标记已读并查看阅读统计（清单 42 UI）', async ({
  page,
  request
}, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '收件与统计 UI 仅验收 Vue');
  const clientKind = testInfo.project.metadata.clientKind;
  const { title, published } = await createAndPublishAnnouncement(request, clientKind);

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /我收到的公告/);
  await expect(page.getByRole('heading', { name: '我收到的公告', exact: true }))
    .toBeVisible({ timeout: 15_000 });

  const inboxRow = crudTableRow(page.locator('main'), 'vue', title);
  await expect(inboxRow).toBeVisible({ timeout: 15_000 });
  await inboxRow.getByTestId('my-host-announcements-mark-read').click();
  await expect(inboxRow.getByText('已读')).toBeVisible({ timeout: 10_000 });

  await clickMainNavLink(page, /公告管理/);
  const manageRow = crudTableRow(page.locator('main'), 'vue', title);
  await expect(manageRow).toBeVisible();
  await manageRow.getByTestId('host-announcements-read-stats').click();
  const dialog = page.getByTestId('host-announcements-read-stats-dialog');
  await expect(dialog).toBeVisible();
  await expect(dialog.getByText('已读人数', { exact: true })).toBeVisible();
  await expect(dialog.locator('dd').first()).not.toHaveText('0');
});

test('公告隔离栈按版本编辑、发布、详情已读、撤回与归档恢复', async ({ page }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue' || process.env.FULLNET_E2E_SKIP_BOOTSTRAP === '1',
    '仅在自行启动的本地隔离栈发布测试公告');
  const title = '公告验收-' + Date.now().toString(36);
  const base = '/api/v1/notifications/host-announcements';
  const received = '/api/v1/notifications/my-host-announcements';
  const field = name => page.getByTestId('host-announcements-' + name);
  const row = page.getByRole('row').filter({ hasText: title });
  const errors = [];
  const writes = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('request', req => {
    const path = new URL(req.url()).pathname;
    if (['POST', 'PUT'].includes(req.method()) && (path.startsWith(base) || path.startsWith(received))) writes.push(path);
  });

  async function change(path, version, start) {
    const response = page.waitForResponse(res => ['POST', 'PUT'].includes(res.request().method())
      && new URL(res.url()).pathname === path);
    await start();
    const result = await response;
    expect(result.ok()).toBe(true);
    const saved = await result.json();
    expect(saved.version).toBe(version);
    return saved;
  }
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /公告管理/);
  await field('action-create').click();
  await field('title').fill(title);
  await field('content').fill('初始正文');
  const draft = await change(base, 1, () => field('editor-submit').click());
  const path = base + '/' + draft.id;
  await row.getByTestId('host-announcements-edit').click();
  await field('content').fill('编辑后正文');
  const edited = await change(path, 2, () => field('editor-submit').click());
  expect(edited.content).toBe('编辑后正文');
  async function confirm(action, version) {
    return change(path + '/' + action, version, async () => {
      await row.getByTestId('host-announcements-' + action).click();
      const box = page.locator('.el-message-box');
      await expect(box).toContainText(title);
      await box.locator('.el-button--primary').click();
    });
  }
  expect((await confirm('publish', 3)).status).toBe('published');
  await expect(row.getByTestId('host-announcements-retract')).toBeVisible();
  await clickMainNavLink(page, /我收到的公告/);
  await row.getByTestId('my-host-announcements-open-detail').click();
  const drawer = page.getByTestId('my-host-announcements-detail-drawer');
  await expect(drawer).toContainText('编辑后正文');
  await expect(drawer.getByText('已读', { exact: true })).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(drawer).toBeHidden();
  await clickMainNavLink(page, /公告管理/);
  expect((await confirm('retract', 4)).status).toBe('retracted');
  expect((await confirm('archive', 5)).archivedAtUtc).toBeTruthy();
  await expect(row).toHaveCount(0);
  await field('toggle-archive').click();
  expect((await confirm('restore', 6)).archivedAtUtc).toBeNull();
  await expect(row).toHaveCount(0);
  await field('toggle-archive').click();
  await expect(row.getByTestId('host-announcements-archive')).toBeVisible();
  expect(writes).toEqual([base, path, path + '/publish', received + '/' + draft.id + '/read',
    path + '/retract', path + '/archive', path + '/restore']);
  expect(errors).toEqual([]);
});
