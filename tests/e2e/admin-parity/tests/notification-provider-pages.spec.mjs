import { expect, test } from '@playwright/test';

const id = suffix => '01912345-6789-7abc-8def-0123456789a' + suffix;
const actor = id(1);
const dingPath = '/api/v1/notifications/dingtalk/approval-sync';
const miniPath = '/api/v1/notifications/wechat-miniprogram/bindings';
const json = (route, body, status = 200) => route.fulfill({
  status, contentType: 'application/json', body: JSON.stringify(body)
});

async function setup(page, tenant) {
  const scope = tenant ? 'tenant:' + id(2).replaceAll('-', '') : 'host';
  const menu = [
    ['dingtalk-approval-sync', '钉钉审批同步', 'notifications.dingtalk_approval_sync.read'],
    ['wechat-miniprogram-bindings', '微信小程序绑定', 'notifications.wechat_miniprogram_bindings.read']
  ].map(([key, title, requiredPermission], index) => ({
    id: key, parentId: null, routeName: 'notification-' + key, path: '/notifications/' + key,
    componentKey: 'notification-' + key, title, caption: title, icon: 'bell', order: index, requiredPermission, children: []
  }));
  await page.addInitScript(() => {
    localStorage.setItem('fullnet.admin.locale', 'zh-CN');
    document.cookie = 'fullnet-csrf=notification-page-fixture; Path=/; SameSite=Lax';
  });
  await page.route('**/api/v1/auth/refresh', route => json(route, {
    accessToken: 'local-notification-fixture', tokenType: 'Bearer', expiresAtUtc: new Date(Date.now() + 3600000).toISOString()
  }));
  await page.route('**/api/v1/me', route => json(route, {
    id: actor, username: 'local', displayName: '通知验收', tenantId: tenant ? id(2) : null,
    actorScope: 'host', scope, isSuperAdministrator: false, passwordChangeRequired: false,
    sessionId: id(3), preferredLocale: 'zh-CN', profileVersion: 1,
    permissions: ['identity.navigation.read', ...menu.map(item => item.requiredPermission),
      'notifications.dingtalk_approval_sync.create', 'notifications.dingtalk_approval_sync.retry']
  }));
  await page.route('**/api/v1/navigation', route => json(route, menu));
  await page.route('**/api/v1/tenancy/available', route => json(route, []));
  await page.route('**/api/v1/notifications/my-inbox-messages/unread-count', route => json(route, { unreadCount: 0 }));
}

const createdAtUtc = '2026-12-12T00:00:00Z';
const row = {
  id: id(4), workflowInstanceId: id(5), idempotencyKey: id(5).replaceAll('-', ''), processCode: 'local',
  dingTalkProcessInstanceId: null, originatorUserId: 'origin_1', deptId: 12, title: '合同审批', summary: null,
  statusKey: 'outbound_failed', externalStatusKey: null, externalResultKey: null,
  lastErrorCode: 'local_failure', lastSyncedAtUtc: null, createdAtUtc, updatedAtUtc: null
};
const pageOf = items => ({ items, total: items.length, page: 1, pageSize: 20 });

for (const width of [1440, 390]) {
  test('钉钉登记校验、回执核对与失败重试 ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    await setup(page, width === 390);
    const writes = [];
    let result = { ...row };
    // 所有写入只进入本地夹具，不登记真实审批或触发供应商。
    await page.route('**' + dingPath + '**', async route => {
      const request = route.request();
      if (request.method() === 'GET') return json(route, pageOf(writes.length ? [result] : []));
      const path = new URL(request.url()).pathname;
      writes.push({ path, body: request.postDataJSON() });
      if (path.endsWith('/retry')) {
        result = { ...row, statusKey: 'running', lastErrorCode: null, dingTalkProcessInstanceId: 'local-process' };
      }
      return json(route, result);
    });
    await page.goto('/#/notifications/dingtalk-approval-sync');
    const editor = page.locator('.dingtalk-sync-create');
    const fill = (field, value) => editor.getByTestId('dingtalk-sync-' + field).fill(value);
    const create = editor.getByTestId('dingtalk-sync-create');
    await expect(create).toBeEnabled();
    await fill('workflow-instance-id', 'bad-id');
    await fill('originator-user-id', 'bad user');
    await fill('dept-id', '1.5');
    await fill('title', '另一份草稿');
    await create.click();
    await expect(editor.getByText(/有效的工作流实例 UUID/)).toBeVisible();
    await expect(editor.getByText(/至 64 位用户标识/)).toBeVisible();
    await expect(editor.getByText(/正整数/)).toBeVisible();
    expect(writes).toHaveLength(0);
    await fill('workflow-instance-id', row.workflowInstanceId);
    await fill('originator-user-id', row.originatorUserId);
    await fill('dept-id', '12');
    await create.click();
    await expect(page.getByText(/返回的登记记录与本次操作不一致/)).toBeVisible();
    await expect(editor.getByTestId('dingtalk-sync-title')).toHaveValue('另一份草稿');
    await page.getByTestId('dingtalk-sync-list').getByRole('button', { name: row.title, exact: true }).click();
    await expect(page.getByTestId('dingtalk-sync-detail')).toContainText(row.lastErrorCode);
    await fill('title', row.title);
    await create.click();
    const retry = page.getByTestId('dingtalk-sync-retry');
    await expect(retry).toBeEnabled();
    await expect(editor.getByTestId('dingtalk-sync-title')).toHaveValue('');
    await retry.click();
    const detail = page.getByTestId('dingtalk-sync-detail');
    await expect(detail).toContainText('审批中');
    await expect(detail).toContainText('local-process');
    await expect(retry).toHaveCount(0);
    expect(writes.map(entry => entry.path)).toEqual([dingPath, dingPath, dingPath + '/' + row.id + '/retry']);
    expect(writes[1].body).toEqual({ workflowInstanceId: row.workflowInstanceId, deptId: 12,
      originatorUserId: row.originatorUserId, title: row.title, summary: null });
    await expect(page.locator('.dingtalk-approval-sync-view')).toBeVisible();
    expect(await page.locator('.dingtalk-approval-sync-view').evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
  });

  test('微信绑定状态刷新、失败清空和只读恢复 ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    await setup(page, width === 390);
    const record = { id: id(6), userId: actor, appId: 'wx-local', providerProfileVersionId: id(7), openIdMask: 'op***12',
      verificationStatusKey: 'verified', recipientEndpointId: null,
      subscriptions: [{ templateId: 'template-local', statusKey: 'accepted', authorizedAtUtc: createdAtUtc }], createdAtUtc, updatedAtUtc: null };
    const methods = [];
    await page.route('**' + miniPath + '**', route => {
      methods.push(route.request().method());
      if (methods.length === 2) return json(route, pageOf([{ ...record, verificationStatusKey: 'revoked', subscriptions: [] }]));
      if (methods.length === 3) return json(route, { status: 503, title: 'unavailable', code: 'testing.unavailable' }, 503);
      return json(route, pageOf(methods.length === 1 ? [record] : []));
    });
    await page.goto('/#/notifications/wechat-miniprogram-bindings');
    const detail = page.getByTestId('wechat-miniprogram-bindings-detail');
    const refresh = page.getByTestId('wechat-miniprogram-bindings-refresh');
    const item = page.getByTestId('wechat-miniprogram-bindings-item');
    await expect(item).toBeVisible();
    await item.click();
    await expect(detail).toContainText('已验证');
    await expect(detail).toContainText('已同意');
    await expect(detail).toContainText('op***12');
    expect(await page.locator('.wechat-miniprogram-bindings-view').evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1);
    await refresh.click();
    await expect(detail).toContainText('已撤销');
    await expect(detail).not.toContainText('template-local');
    await refresh.click();
    await expect(page.locator('.wechat-miniprogram-bindings-view .el-alert--error')).toBeVisible();
    await expect(detail).toHaveCount(0);
    await expect(page.getByTestId('wechat-miniprogram-bindings-empty')).toHaveCount(0);
    await refresh.click();
    await expect(page.getByTestId('wechat-miniprogram-bindings-empty')).toBeVisible();
    expect(methods).toEqual(['GET', 'GET', 'GET', 'GET']);
  });
}
