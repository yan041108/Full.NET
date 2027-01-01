import { expect, test } from '@playwright/test';

test.use({ viewport: { width: 390, height: 844 } });

const id = '019bc2b1-2a40-7cc3-8992-a80de51bf296';
const tenantId = '019bc2b1-2a40-7cc3-8992-a80de51bf297';
const sessionId = '019bc2b1-2a40-7cc3-8992-a80de51bf298';
const programId = '019bc2b1-2a40-7cc3-8992-a80de51bf299';
const cursor = '20261211.' + programId.replaceAll('-', '');
const original = { rewardId: id, programId, activityDate: 20261210, status: 'Approved', amount: '3' };

async function enter(page, permissions, read) {
  const unexpected = [];
  await page.route('**/api/v1/**', route => {
    const url = new URL(route.request().url());
    const path = url.pathname.slice('/api/v1'.length);
    if (path === '/auth/refresh') return route.fulfill({ status: 401, json: { status: 401 } });
    if (path === '/auth/login') return route.fulfill({ json: {
      accessToken: 'wallet-test', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z'
    } });
    if (path === '/me') return route.fulfill({ json: {
      id, username: 'wallet', displayName: '会员', tenantId, actorScope: 'host',
      scope: 'tenant:' + tenantId.replaceAll('-', ''), isSuperAdministrator: false, passwordChangeRequired: false,
      permissions: ['points.wallets.read', ...permissions], sessionId, preferredLocale: 'zh-CN', profileVersion: 1
    } });
    if (path === '/points/me/accounts') return route.fulfill({ status: 404, json: { status: 404 } });
    if (path.startsWith('/growth/me/history/') && route.request().method() === 'GET')
      return read(route, path.split('/').at(-1), url.search);
    unexpected.push(path);
    return route.fulfill({ status: 403, json: { status: 403 } });
  });
  await page.goto('/#/pages/identity/login');
  await page.getByRole('textbox').nth(0).fill('wallet');
  await page.getByRole('textbox').nth(1).fill('test');
  await page.getByTestId('login-submit').click();
  await expect(page.getByText('暂时无法查询积分')).toBeVisible();
  await page.getByTestId('reward-history').click();
  return unexpected;
}

test('无当前钱包时按权限查询登录记录，支持重试和往返翻页，不重复登记', async ({ page }) => {
  const requests = [];
  const items = Array.from({ length: 20 }, (_, i) => i === 0
    ? { status: 'Queued', activityDate: 20261230, ruleVersion: 2, programId }
    : { ...original, rewardId: id.slice(0, -2) + String(i).padStart(2, '0'), activityDate: 20261230 - i, ruleVersion: 2 });
  const unexpected = await enter(page, ['growth.tasks.read', 'growth.tasks.enter_product'], (route, path, search) => {
    requests.push(path + search);
    if (requests.length === 1) return route.fulfill({ status: 503, json: { status: 503 } });
    const data = path === 'workflows' ? { kind: 'Workflow', items: [] }
      : path === 'learning' ? { kind: 'Learning', items: [{ ...original, ruleVersion: 2 }] }
      : search ? { kind: 'Login', items: [{ ...original, status: 'NoBudget', ruleVersion: 1 }] }
      : { kind: 'Login', items, nextBefore: cursor };
    return route.fulfill({ json: { productCode: 'school', ...data } });
  });
  await expect(page.getByTestId('history-Checkin')).toHaveCount(0);
  await expect(page.getByTestId('history-Activation')).toHaveCount(0);
  await page.getByText('重试本页').click();
  const rows = page.getByTestId('reward-row');
  await expect(rows).toHaveCount(20);
  await expect(rows.first()).toContainText('登录已登记');
  await expect(rows.first()).not.toContainText(/原件号|积分/);
  await expect(rows.nth(1)).toContainText('3 积分');
  await page.getByText('下一页', { exact: true }).click();
  await expect(rows).toHaveCount(1);
  await expect(rows).toContainText('预算已用完');
  await page.getByText('上一页', { exact: true }).click();
  await expect(rows).toHaveCount(20);
  await page.getByTestId('history-Workflow').click();
  await expect(page.getByText('暂无此类奖励记录')).toBeVisible();
  await page.getByTestId('history-Learning').click();
  await expect(rows).toHaveCount(1);
  await expect(rows).toContainText('3 积分');
  expect(requests).toEqual(['logins', 'logins', 'logins?before=' + cursor, 'logins', 'workflows', 'learning']);
  expect(unexpected).toEqual([]);
});

test('切换至首次激活后，迟到的签到响应不能覆盖待核查状态', async ({ page }) => {
  const started = Promise.withResolvers();
  const release = Promise.withResolvers();
  const unexpected = await enter(page, ['growth.checkins.read', 'growth.activation.read'], async (route, path) => {
    if (path === 'checkins') {
      started.resolve();
      await release.promise;
      return route.fulfill({ json: { productCode: 'school', kind: 'Checkin', items: [original] } });
    }
    expect(path).toBe('activation');
    return route.fulfill({ json: { productCode: 'school', kind: 'Activation',
      items: [{ ...original, ruleVersion: 1, status: 'ReviewRequired', amount: '50' }] } });
  });
  await started.promise;
  await page.getByTestId('history-Activation').click();
  const row = page.getByTestId('reward-row');
  await expect(row).toContainText('身份关联待核查，奖励已暂停');
  const finished = page.waitForEvent('requestfinished', req => req.url().endsWith('/history/checkins'));
  release.resolve();
  await finished;
  await expect(row).toContainText('50 积分');
  await expect(row).toContainText('身份关联待核查，奖励已暂停');
  expect(unexpected).toEqual([]);
});
