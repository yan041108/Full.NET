import { expect, test } from '@playwright/test';
import { setMockSessionCookie } from '../support/authenticated-session.mjs';

const id = '019bc2b1-2a40-7cc3-8992-a80de51bf291';
const at = '2026-12-12T10:00:00Z';
const option = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf292', displayName: '隔离作业', jobKey: 'jobs.ping', handlerKind: 'ping' };

async function mockHost(page, path, key, title, permissions, otherPages = []) {
  await setMockSessionCookie(page.context());
  await page.addInitScript(() => localStorage.setItem('fullnet.admin.locale', 'zh-CN'));
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const url = new URL(request.url());
    const resource = url.pathname.slice('/api/v1'.length);
    const json = (body, status = 200) => route.fulfill({ json: body, status });
    if (resource === '/auth/refresh') return json({ accessToken: 'fixture-access', tokenType: 'Bearer', expiresAtUtc: '2099-01-01T00:00:00Z' });
    if (resource === '/me') return json({ id: '019bc2b1-2a40-7cc3-8992-a80de51bf294', username: 'operator', displayName: '运营管理员',
      tenantId: null, scope: 'host', actorScope: 'host', isSuperAdministrator: false, passwordChangeRequired: false, permissions,
      sessionId: '019bc2b1-2a40-7cc3-8992-a80de51bf297', preferredLocale: 'zh-CN', profileVersion: 1 });
    if (resource === '/navigation') return json([{ id: key, parentId: null, routeName: key, path, componentKey: key,
      title, caption: '', icon: 'document', order: 1, requiredPermission: permissions[0], children: [] }, ...otherPages]);
    return route.fallback();
  });
  await page.goto('/#' + path);
}

for (const width of [1440, 390]) {
  test(`数据库目录仅展示当前对象的草案，刷新后清空选择（${width}）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 880 });
    const path = '/code-generation/catalog';
    const table = { objectName: 'fn_example_alpha', objectKind: 'table' };
    const view = { objectName: 'fn_example_beta', objectKind: 'view' };
    let drafts = 0;
    await page.route('**/api/v1/code-generation/catalog/**', route => {
      const request = route.request();
      const resource = new URL(request.url()).pathname.split('/catalog/')[1];
      if (resource === 'objects') return route.fulfill({ json: [table, view] });
      if (resource === 'migration-draft') {
        expect(request.postDataJSON()).toEqual({ tableName: table.objectName });
        drafts++;
        return route.fulfill({ json: { tableName: table.objectName, sqlServerDraft: 'example-draft',
          mySqlDraft: 'mysql', postgreSqlDraft: 'postgresql', oracleDraft: 'oracle', warnings: [] } });
      }
      for (const item of [table, view]) {
        if (resource === 'objects/' + item.objectName + '/metadata') return route.fulfill({ json: { ...item, columns: [] } });
      }
      return route.fulfill({ status: 404 });
    });
    await mockHost(page, path, 'code-generation-catalog', '数据库目录', ['codegen.catalog.read']);
    const main = page.locator('.code-generation-catalog-view');
    const detail = main.locator('.code-generation-catalog-detail');
    const generate = main.getByRole('button', { name: '生成迁移草案' });
    await main.getByText(table.objectName, { exact: true }).click();
    await generate.click();
    await expect(detail.getByText('example-draft')).toBeVisible();
    expect(await main.evaluate(element => element.scrollWidth <= element.clientWidth + 1)).toBeTruthy();
    await main.getByText(view.objectName, { exact: true }).click();
    await expect(detail.locator('h2')).toHaveText(view.objectName);
    await expect(generate).toHaveCount(0);
    await expect(detail.locator('pre')).toHaveCount(0);
    await main.locator('.code-generation-catalog-filters').getByRole('button', { name: '刷新' }).click();
    await expect(detail.locator('h2')).toHaveCount(0);
    expect(drafts).toBe(1);
  });
}

// 只在本用例的内存中推进版本。首次修改模拟另一位管理员先保存，读回必须经过实际的列表请求。
async function setup(page, schedule) {
  const path = schedule ? '/jobs/host-schedules' : '/settings/config-entries';
  const key = schedule ? 'host-job-schedules' : 'config-entries';
  const permissions = (schedule ? ['read', 'create', 'update', 'pause', 'resume', 'delete'] : ['read', 'create', 'update', 'disable', 'delete'])
    .map(action => (schedule ? 'jobs.schedules.' : 'settings.config.') + action);
  const writes = [], reads = [], groups = [], errors = [];
  let row;
  page.on('pageerror', error => errors.push(error.message));
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const url = new URL(request.url());
    const resource = url.pathname.slice('/api/v1'.length);
    const json = (body, status = 200) => route.fulfill({ json: body, status });
    if (resource === path + '/definition-options') return json([option]);
    if (resource === path + '/cron-preview') return json({ humanDescription: '预览 ' + url.searchParams.get('cronExpression'),
      nextExecutionAtUtc: at, nextOccurrencesUtc: [at] });
    if (resource === path + '/groups') {
      groups.push(row?.groupName ?? null);
      return json(row?.groupName ? [row.groupName] : []);
    }
    if (resource === path && request.method() === 'GET') {
      reads.push(row?.version ?? null);
      return json({ items: row ? [row] : [], page: 1, pageSize: 20, total: row ? 1 : 0 });
    }
    if (!resource.startsWith(path) || !['PUT', 'POST'].includes(request.method())) return route.fulfill({ status: 404 });
    const body = request.postData() ? request.postDataJSON() : {};
    const action = request.method() === 'PUT' ? 'update' : resource === path ? 'create' : resource.split('/').pop();
    writes.push({ action, body });
    if (action === 'create') {
      row = { ...body, id, createdAtUtc: at, updatedAtUtc: null, version: 1,
        ...(schedule ? { jobDefinitionJobKey: option.jobKey, jobDefinitionDisplayName: option.displayName,
          isEnabled: true, nextExecutionAtUtc: at, lastExecutionAtUtc: null, completedAtUtc: null, numberOfRuns: 0, numberOfErrors: 0 }
          : { isActive: true, hasValue: true }) };
      return json(row, 201);
    }
    if (!row || resource !== path + '/' + id + (action === 'update' ? '' : '/' + action)) return route.fulfill({ status: 404 });
    if (action === 'update' && row.version === 1) {
      row = { ...row, version: 2, ...(schedule ? { cronExpression: '0 11 * * *' } : { value: '并发修改' }) };
      return route.fulfill({ status: 409, contentType: 'application/problem+json', body: JSON.stringify({
        type: 'about:blank', status: 409, title: '版本冲突',
        code: schedule ? 'jobs.schedule_concurrency_conflict' : 'settings.config_entry.version_conflict'
      }) });
    }
    if (action !== 'disable' && body.version !== row.version) return route.fulfill({ status: 400 });
    if (action === 'delete') {
      row = undefined;
      return route.fulfill({ status: 204 });
    }
    const fields = action === 'update' ? body : schedule ? { isEnabled: action === 'resume' } : { isActive: false };
    row = { ...row, ...fields, version: row.version + 1, updatedAtUtc: at };
    return json(row);
  });
  await mockHost(page, path, key, schedule ? '任务计划' : '系统配置', permissions);
  return { writes, reads, groups, errors };
}

test('Host 运营配置创建、冲突重开、更新分组、禁用与删除读回', async ({ page }) => {
  const { writes, reads, groups, errors } = await setup(page, false);
  const dialog = page.getByRole('dialog');
  const submit = dialog.getByTestId('config-entries-editor-submit');
  const field = name => dialog.getByLabel(name, { exact: true });
  const action = name => page.getByTestId('config-entries-action-' + name);
  await action('create').click();
  await expect(dialog.getByText('内置参数')).toHaveCount(0);
  await field('配置键').fill('ops.test');
  await field('配置名称').fill('测试配置');
  await field('属性值').fill('初始值');
  await field('显示顺序').fill('1.5');
  await submit.click();
  await expect(dialog.locator('.el-form-item__error')).toBeVisible();
  expect(writes).toHaveLength(0);
  await field('显示顺序').fill('12');
  await field('备注').fill('描'.repeat(513));
  await field('属性值').fill('值'.repeat(4001));
  await field('分组').fill('组'.repeat(65));
  await submit.click();
  await expect(dialog.getByText('备注不能超过 512 个字符')).toBeVisible();
  await expect(dialog.getByText('配置值不能超过 4000 个字符')).toBeVisible();
  await expect(dialog.getByText('分组不能超过 64 个字符')).toBeVisible();
  expect(writes).toHaveLength(0);
  await field('备注').fill(' ' + '描'.repeat(512) + ' ');
  await field('分组').fill('');
  await field('属性值').fill('初始值');
  await submit.click();
  await action('edit').click();
  await expect(field('备注')).toHaveValue('描'.repeat(512));
  await field('属性值').fill('草稿');
  await submit.click();
  await expect(dialog.getByRole('alert')).toContainText('settings.config_entry.version_conflict');
  await expect(submit).toBeDisabled();
  await expect(field('属性值')).toHaveValue('草稿');
  await dialog.getByRole('button', { name: '取消' }).click();
  await action('edit').click();
  await expect(field('属性值')).toHaveValue('并发修改');
  await field('属性值').fill('确认配置');
  await field('分组').fill('运营');
  await submit.click();
  await expect(page.locator('.el-table__body')).toContainText('确认配置');
  await action('disable').click();
  await dialog.getByRole('button', { name: '禁用' }).click();
  await expect(page.locator('.el-table__body')).toContainText('已禁用');
  await expect(action('edit')).toBeDisabled();
  await action('delete').click();
  await dialog.getByRole('button', { name: '删除' }).click();
  await expect(action('delete')).toHaveCount(0);
  expect(writes.map(({ action, body }) => [action, body.version])).toEqual([
    ['create', undefined], ['update', 1], ['update', 2], ['disable', undefined], ['delete', 4]
  ]);
  expect(reads).toEqual([null, 1, 2, 3, 4, null]);
  expect(groups).toEqual([null, null, null, '运营', '运营', null]);
  expect(errors).toEqual([]);
});

test('Host 运营配置切换密钥输入模式、关闭和类型切换不带出草稿', async ({ page }) => {
  const { writes, errors } = await setup(page, false);
  const dialog = page.getByRole('dialog');
  const selectKind = async kind => {
    await dialog.getByTestId('config-entries-value-kind').click();
    await page.getByRole('option', { name: kind, exact: true }).click();
  };
  const create = page.getByTestId('config-entries-action-create');
  await create.click();
  const field = dialog.getByLabel('属性值', { exact: true });
  await selectKind('secret');
  await expect(field).toHaveAttribute('type', 'password');
  await field.evaluate(input => {
    const clipboardData = new DataTransfer();
    clipboardData.setData('text/plain', 'first\nsecond');
    input.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true }));
  });
  await expect(dialog).toContainText('密钥中包含换行');
  await dialog.getByText('切换到多行输入（明文显示）').click();
  await field.fill('first\nsecond');
  await expect(field).toHaveValue('first\nsecond');
  await selectKind('string');
  await expect(field).toHaveValue('');
  await selectKind('secret');
  await expect(field).toHaveAttribute('type', 'password');
  await field.fill('only-for-this-dialog');
  await dialog.getByRole('button', { name: '取消' }).click();
  await expect(dialog).not.toBeVisible();
  await create.click();
  await expect(field).toHaveValue('');
  expect(writes).toHaveLength(0);
  expect(errors).toEqual([]);
});

test('任务定义禁用后可按版本重新启用，取消确认不发送请求', async ({ page }) => {
  const writes = [];
  let job = { ...option, createdAtUtc: at, updatedAtUtc: null, version: 1, args: null,
    groupName: null, description: null, allowConcurrentExecutions: false, isEnabled: true };
  await page.route('**/api/v1/jobs/**', async route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.split('/jobs/')[1];
    if (path === 'host-definitions/groups') return route.fulfill({ json: [] });
    if (path === 'host-definitions') return route.fulfill({ json: { items: [job], page: 1, pageSize: 20, total: 1 } });
    const action = job.isEnabled ? 'disable' : 'enable';
    if (request.method() === 'POST' && path === 'host-definitions/' + job.id + '/' + action) {
      const body = request.postDataJSON();
      writes.push({ action, body });
      if (body.version !== job.version) return route.fulfill({ status: 409 });
      job = { ...job, isEnabled: !job.isEnabled, version: job.version + 1 };
      return route.fulfill({ json: job });
    }
    return route.fulfill({ status: 404 });
  });
  await mockHost(page, '/jobs/host-definitions', 'host-jobs', '任务定义',
    ['jobs.definitions.read', 'jobs.definitions.disable', 'jobs.definitions.enable']);
  const action = key => page.getByTestId('host-jobs-action-' + key);
  const dialog = page.getByRole('dialog');
  await expect(action('enable')).toHaveCount(0);
  await action('disable').click();
  await dialog.getByRole('button', { name: '禁用', exact: true }).click();
  await expect(action('enable')).toBeVisible();
  await expect(action('disable')).toHaveCount(0);
  await expect(action('delete')).toHaveCount(0);
  await action('enable').click();
  await expect(dialog).toContainText('到期的计划可能按原策略立即执行');
  await dialog.getByRole('button', { name: '取消', exact: true }).click();
  await expect(dialog).toHaveCount(0);
  expect(writes).toHaveLength(1);
  await action('enable').click();
  await dialog.getByRole('button', { name: '启用', exact: true }).click();
  await expect(action('disable')).toBeVisible();
  await expect(action('enable')).toHaveCount(0);
  expect(writes).toEqual([{ action: 'disable', body: { version: 1 } }, { action: 'enable', body: { version: 2 } }]);
});

test('任务定义批量启停只提交本页勾选的目标状态与原始版本', async ({ page }) => {
  const job = { ...option, createdAtUtc: at, updatedAtUtc: null, version: 2, args: null,
    description: null, groupName: null, allowConcurrentExecutions: false, isEnabled: true };
  const jobs = [job, { ...job, id, displayName: '未启用作业', jobKey: 'second', isEnabled: false }];
  const writes = [];
  await page.route('**/api/v1/jobs/**', route => {
    const request = route.request();
    const path = new URL(request.url()).pathname.split('/jobs/')[1];
    if (path === 'host-definitions/groups') return route.fulfill({ json: [] });
    if (path === 'host-definitions') return route.fulfill({ json: { items: jobs, page: 1, pageSize: 20, total: 2 } });
    const item = jobs.find(row => path === 'host-definitions/' + row.id + (row.isEnabled ? '/disable' : '/enable'));
    if (item && request.method() === 'POST') {
      writes.push([item.id, request.postDataJSON().version]);
      item.version++;
      item.isEnabled = !item.isEnabled;
      return route.fulfill({ json: item });
    }
    return route.fulfill({ status: 404 });
  });
  await mockHost(page, '/jobs/host-definitions', 'host-jobs', '任务定义',
    ['jobs.definitions.read', 'jobs.definitions.enable', 'jobs.definitions.disable']);
  await expect(page.getByTestId('jobs-mark')).toHaveCount(2);
  await page.getByTestId('jobs-select-page').click();
  await page.getByTestId('jobs-disable-selected').click();
  expect(writes).toEqual([]);
  await page.locator('.art-form-dialog__footer button').last().click();
  await expect(page.getByTestId('host-jobs-action-enable')).toHaveCount(2);
  expect(writes).toEqual([[job.id, 2]]);
  await page.getByTestId('jobs-select-page').click();
  await page.getByTestId('jobs-enable-selected').click();
  await page.locator('.art-form-dialog__footer button').last().click();
  await expect(page.getByTestId('host-jobs-action-disable')).toHaveCount(2);
  expect(writes).toEqual([[job.id, 2], [job.id, 3], [id, 2]]);
});

for (const width of [1280, 390]) {
  test(`任务定义批量启用中断后核对状态并重新选择（${width}）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 880 });
    const job = { ...option, createdAtUtc: at, updatedAtUtc: null, version: 2, args: null,
      description: null, groupName: null, allowConcurrentExecutions: false, isEnabled: false };
    const remaining = { ...job, id, displayName: '待启用作业', jobKey: 'second' };
    const writes = [];
    await page.route('**/api/v1/jobs/**', route => {
      const request = route.request();
      const path = new URL(request.url()).pathname.split('/jobs/')[1];
      if (path === 'host-definitions/groups') return route.fulfill({ json: [] });
      if (path === 'host-definitions') return route.fulfill({ json: {
        items: [job, remaining], page: 1, pageSize: 20, total: 2
      } });
      const item = [job, remaining].find(row => path === 'host-definitions/' + row.id + '/enable');
      if (!item || request.method() !== 'POST') return route.fulfill({ status: 404 });
      writes.push([item.id, request.postDataJSON().version]);
      item.version++;
      item.isEnabled = true;
      if (item === job) {
        // 首项已写入但网关没有返回成功回执，另一名管理员同时修改了第二项。
        remaining.version = 6;
        return route.fulfill({ status: 502, json: { status: 502, title: 'Bad Gateway', code: 'gateway.error' } });
      }
      return route.fulfill({ json: item });
    });
    await mockHost(page, '/jobs/host-definitions', 'host-jobs', '任务定义',
      ['jobs.definitions.read', 'jobs.definitions.enable', 'jobs.definitions.disable']);
    const confirm = page.locator('.art-form-dialog__footer button').last();
    await page.getByTestId('jobs-select-page').click();
    await page.getByTestId('jobs-enable-selected').click();
    await confirm.click();
    const report = page.getByTestId('jobs-batch-failures');
    await expect(report).toContainText('结果未知 1 项，未提交 1 项');
    await report.locator('summary').click();
    await expect(report.locator('article').last()).toContainText('v6');
    await expect(report.getByTestId('jobs-batch-reselect')).toHaveText('重新选择 1 项');
    await report.getByTestId('jobs-batch-reselect').click();
    await page.getByTestId('jobs-enable-selected').click();
    expect(writes).toEqual([[job.id, 2]]);
    await confirm.click();
    await expect(report).toHaveCount(0);
    await expect(page.getByTestId('host-jobs-action-disable')).toHaveCount(2);
    expect(writes).toEqual([[job.id, 2], [remaining.id, 6]]);
  });
}

for (const width of [1280, 390]) {
  test(`执行历史批量取消仅处理本页勾选项（${width}）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    const writes = [];
    const checked = [];
    const rows = ['pending', 'running', 'succeeded', 'cancelling'].map((status, i) => ({
      id: id.slice(0, -2) + 'a' + i, jobDefinitionId: option.id, jobScheduleId: null,
      triggerKind: 'manual', status, createdAtUtc: at, startedAtUtc: i ? at : null, finishedAtUtc: i === 2 ? at : null,
      attemptCount: i ? 1 : 0, errorMessage: null, scheduledForUtc: null, nextAttemptAtUtc: null
    }));
    await page.route('**/api/v1/jobs/**', async route => {
      const request = route.request();
      const path = new URL(request.url()).pathname.split('/jobs/')[1];
      if (path === 'host-definitions' || path === 'host-schedules') {
        return route.fulfill({ json: { items: [], page: 1, pageSize: 100, total: 0 } });
      }
      if (path === 'host-executions' && request.method() === 'GET') {
        return route.fulfill({ json: { items: rows, page: 1, pageSize: 20, total: rows.length } });
      }
      const detail = rows.find(item => path === 'host-executions/' + item.id);
      if (detail && request.method() === 'GET') {
        checked.push(detail.id);
        detail.status = 'cancelled';
        detail.finishedAtUtc = at;
        return route.fulfill({ json: detail });
      }
      const row = rows.find(item => path === 'host-executions/' + item.id + '/cancel');
      if (!row || request.method() !== 'POST') return route.fulfill({ status: 404 });
      writes.push(row.id);
      row.status = row.status === 'pending' ? 'cancelled' : 'cancelling';
      return route.fulfill({ json: row });
    });
    await mockHost(page, '/jobs/host-executions', 'host-job-executions', '执行历史',
      ['jobs.executions.read', 'jobs.executions.cancel', 'jobs.definitions.read', 'jobs.schedules.read', 'jobs.executions.clear']);
    const boxes = page.getByTestId('job-mark-run');
    await expect(boxes).toHaveCount(2);
    await boxes.first().click();
    await expect(page.getByTestId('job-cancel-selected')).toContainText('1');
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.getByTestId('job-unselect').click();
    await page.getByTestId('job-select-cancellable').click();
    await page.getByTestId('job-cancel-selected').click();
    const review = page.getByTestId('job-batch-review');
    await expect(review).toContainText('已选 1 条待处理、1 条执行中');
    await expect(review.getByTestId('job-batch-id')).toHaveText([rows[0].id, rows[1].id]);
    expect(writes).toEqual([]);
    await page.getByTestId('job-batch-confirm').click();
    await expect(page.getByTestId('job-batch-result')).toContainText('已取消 1 · 已请求停止 1');
    expect(writes).toEqual([rows[0].id, rows[1].id]);
    expect(await review.evaluate(el => el.scrollWidth <= el.clientWidth && document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await page.getByTestId('job-batch-dismiss').click();
    await expect(boxes).toHaveCount(0);
    await expect(page.getByTestId('job-cancel-selected')).toHaveCount(0);
    const recent = page.getByTestId('job-last-batch');
    await recent.click();
    await expect(page.getByTestId('job-batch-confirm')).toHaveCount(0);
    await page.getByTestId('job-batch-check').click();
    await expect(page.getByTestId('job-batch-checked')).toContainText('已取消');
    await expect(page.getByTestId('job-batch-result')).toContainText('已请求停止 1');
    await expect(page.getByTestId('job-batch-check')).toHaveCount(0);
    expect(checked).toEqual([rows[1].id]);
    await page.getByTestId('job-batch-detail').last().click();
    await expect(page.getByTestId('job-copy-id')).toBeVisible();
    expect(checked).toEqual([rows[1].id, rows[1].id]);
    await page.keyboard.press('Escape');
    await expect(page.getByTestId('job-copy-id')).not.toBeVisible();
    await recent.click();
    await expect(page.getByTestId('job-batch-checked')).toContainText('已取消');
    await expect(page.getByTestId('job-batch-confirm')).toHaveCount(0);
    expect(writes).toEqual([rows[0].id, rows[1].id]);
    expect(await review.evaluate(el => el.scrollWidth <= el.clientWidth &&
      document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
  });
}

test('任务定义按行打开计划和历史，集群看板独立加载', async ({ page }) => {
  const reads = [];
  const incidents = [];
  const queues = [];
  const run = { id, jobDefinitionId: option.id, jobScheduleId: null, triggerKind: 'manual', status: 'failed',
    createdAtUtc: at, startedAtUtc: at, finishedAtUtc: at, attemptCount: 1, errorMessage: 'upstream private body',
    scheduledForUtc: null, nextAttemptAtUtc: null };
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.route('**/api/v1/jobs/**', async route => {
    const url = new URL(route.request().url());
    const path = url.pathname.split('/jobs/')[1];
    const json = json => route.fulfill({ json });
    const list = items => json({ items, page: 1, pageSize: 20, total: items.length });
    if (path === 'host-definitions/groups') return json([]);
    if (path === 'host-definitions') return list([{ ...option, createdAtUtc: at, updatedAtUtc: null, version: 1,
      args: null, groupName: null, description: '主机例行检查', allowConcurrentExecutions: false, isEnabled: true }]);
    if (path === 'host-executions/' + id) return json(run);
    if (path === 'host-executions' && ['pending', 'retry_due'].includes(url.searchParams.get('status'))) {
      queues.push(Object.fromEntries(url.searchParams));
      return list([{ ...run, status: 'pending', nextAttemptAtUtc: at, finishedAtUtc: null }]);
    }
    if (path === 'host-executions' && url.searchParams.get('status') === 'failed') {
      incidents.push(Object.fromEntries(url.searchParams));
      return json({ items: [run], total: 41, page: 1, pageSize: Number(url.searchParams.get('pageSize')) });
    }
    if (path === 'host-schedules' || path === 'host-executions') {
      reads.push([path, url.searchParams.get('jobDefinitionId')]);
      return list([]);
    }
    if (path === 'host-health') return json({ registeredHandlers: ['ping'], backlog: {
      pendingCount: 12, dueRetryCount: 3, oldestClaimableCreatedAtUtc: at, oldestDueRetryAtUtc: at
    }, workers: [{ instanceId: id, hostProfile: 'Worker', startedAtUtc: at, lastHeartbeatAtUtc: at,
      isStale: false, workerVersion: '1.0' }] });
    return route.fulfill({ status: 404 });
  });
  await mockHost(page, '/jobs/host-definitions', 'host-jobs', '任务定义',
    ['jobs.definitions.read', 'jobs.schedules.read', 'jobs.executions.read', 'jobs.health.read']);
  const view = page.locator('.host-jobs-view');
  await expect(view.getByText(option.displayName)).toBeVisible();
  expect(reads).toHaveLength(0);
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(view.getByText(option.displayName)).toBeInViewport();
  await page.setViewportSize({ width: 1280, height: 800 });
  await view.getByTestId('host-jobs-action-schedules').click();
  const drawer = page.getByRole('dialog');
  await expect(drawer.getByText('尚无任务计划')).toBeVisible();
  await expect(drawer.getByTestId('host-job-schedules-create')).toHaveCount(0);
  await page.keyboard.press('Escape');
  await expect(drawer).toHaveCount(0);
  await view.getByTestId('host-jobs-action-records').click();
  await expect(drawer.getByText('暂无执行记录')).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(drawer).toHaveCount(0);
  await view.getByTestId('host-jobs-health').click();
  await expect(drawer.getByText('Worker', { exact: true })).toBeVisible();
  await expect(drawer.getByText('12', { exact: true })).toBeVisible();
  expect(reads.filter(([path]) => path === 'host-schedules')).toEqual([['host-schedules', option.id], ['host-schedules', option.id]]);
  expect(reads.filter(([path]) => path === 'host-executions')).toEqual([['host-executions', option.id]]);
  await expect(page.getByTestId('job-failure-monitor')).toContainText('41');
  for (const [entry, status] of [['pending', 'pending'], ['due', 'retry_due']]) {
    await page.getByTestId('job-inspect-' + entry).click();
    const queue = page.locator('.host-job-executions-view');
    await expect(queue.getByTestId('job-queue-filter')).toBeVisible();
    await expect(queue.getByTestId('job-page-summary')).toContainText('本页 1 条');
    await expect(queue.getByTestId('job-filter-failures')).toHaveCount(0);
    await expect(queue.getByTestId('job-execution-status-filter')).toHaveCount(0);
    expect(queues.at(-1)).toMatchObject({ status, page: '1', pageSize: '20' });
    if (entry === 'due') await expect(queue.getByText('到期重试', { exact: true })).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(queue).toHaveCount(0);
  }
  await page.getByTestId('job-inspect-failures').click();
  await expect(page.getByTestId('job-failure-window')).toBeVisible();
  await expect(page.getByTestId('job-page-summary')).toContainText('本页 1 条');
  expect(incidents[0]).toMatchObject({ status: 'failed', pageSize: '1' });
  expect(incidents[1]).toEqual({ ...incidents[0], pageSize: '20' });
  await page.setViewportSize({ width: 390, height: 844 });
  await expect(page.locator('[data-run-id="' + id + '"]')).toBeInViewport();
  await expect.poll(() => page.locator('.host-job-executions-view').evaluate(node =>
    node.scrollWidth <= node.clientWidth + 1)).toBe(true);
  await page.locator('[data-run-id="' + id + '"]').click();
  await expect(page.getByTestId('job-run-timeline')).toContainText('失败');
  await expect(page.locator('.host-job-executions-detail')).toContainText(id);
  await expect(page.locator('body')).not.toContainText('upstream private body');
  expect(errors).toEqual([]);
});

test('任务定义创建后配置工作日计划、展开计划并跟踪本次手动执行', async ({ page }) => {
  await page.addInitScript(() => {
    window.jobLayoutErrors = [];
    window.addEventListener('error', event => {
      if (event.message?.includes('ResizeObserver')) window.jobLayoutErrors.push(event.message);
    });
  });
  const job = { ...option, args: null, groupName: null, description: null, allowConcurrentExecutions: false,
    isEnabled: true, createdAtUtc: at, updatedAtUtc: null, version: 1 };
  const run = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf295', jobDefinitionId: job.id, jobScheduleId: null,
    triggerKind: 'manual', status: 'running', createdAtUtc: at, startedAtUtc: at, finishedAtUtc: null,
    attemptCount: 1, errorMessage: null, scheduledForUtc: null, nextAttemptAtUtc: null };
  let created = false, schedule, detailReads = 0;
  const manualRequests = [];
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.route('**/api/v1/jobs/**', async route => {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.split('/jobs/')[1];
    const json = (json, status = 200) => route.fulfill({ json, status });
    const list = items => json({ items, page: 1, pageSize: 20, total: items.length });
    if (path === 'host-definitions/groups') return json([]);
    if (path === 'host-definitions') {
      if (request.method() === 'GET') return list(created ? [job] : []);
      created = true;
      expect(request.postDataJSON()).toMatchObject({ retryCount: 2, retryDelaySeconds: 35, executionTimeoutSeconds: 60,
        allowConcurrentExecutions: true, maxConcurrentExecutions: 4 });
      job.allowConcurrentExecutions = true;
      job.maxConcurrentExecutions = 4;
      return json(job, 201);
    }
    if (path === 'host-schedules/' + id + '/trigger') {
      manualRequests.push({ requestId: url.searchParams.get('requestId'), body: request.postDataJSON() });
      return json(run, 201);
    }
    if (path === 'host-schedules/cron-preview') return json({ humanDescription: 'jobs.cron.custom',
      nextExecutionAtUtc: at, nextOccurrencesUtc: [at] });
    if (path === 'host-schedules') {
      if (request.method() === 'GET') return list(schedule ? [schedule] : []);
      schedule = { ...request.postDataJSON(), id, createdAtUtc: at, updatedAtUtc: null, version: 1,
        jobDefinitionDisplayName: job.displayName, jobDefinitionJobKey: job.jobKey, isEnabled: true,
        nextExecutionAtUtc: at, lastExecutionAtUtc: null, completedAtUtc: null, numberOfRuns: 0, numberOfErrors: 0 };
      return json(schedule, 201);
    }
    if (path === 'host-definitions/' + job.id + '/trigger') return json(run, 201);
    // 排在最前面的记录来自其他触发，跟踪入口必须使用手动执行返回的 ID。
    if (path === 'host-executions') return list([{ ...run, id }]);
    if (path === 'host-executions/' + run.id) {
      detailReads++;
      return json(detailReads === 1 ? run : { ...run, status: 'succeeded', finishedAtUtc: at });
    }
    errors.push(path);
    return route.fulfill({ status: 404 });
  });
  await mockHost(page, '/jobs/host-definitions', 'host-jobs', '任务定义', ['jobs.definitions.read',
    'jobs.definitions.create', 'jobs.definitions.trigger', 'jobs.schedules.read', 'jobs.schedules.create', 'jobs.executions.read']);
  await page.getByTestId('host-jobs-action-create').click();
  const editor = page.getByRole('dialog');
  await editor.getByLabel('任务键', { exact: true }).fill(job.jobKey);
  await editor.getByLabel('显示名称', { exact: true }).fill(job.displayName);
  await editor.getByTestId('job-retry-count').click();
  await page.getByRole('option', { name: '最多重试 2 次', exact: true }).click();
  await editor.getByTestId('job-retry-delay').locator('input').fill('35');
  await editor.getByTestId('job-execution-timeout').locator('input').fill('60');
  await editor.getByTestId('host-jobs-allow-concurrent').click();
  await editor.getByTestId('job-max-concurrent').locator('input').fill('4');
  await editor.getByTestId('job-max-concurrent').locator('input').blur();
  await page.getByTestId('host-jobs-plan-after-create').click();
  await page.getByTestId('host-jobs-editor-submit').click();
  await page.getByTestId('cron-builder-toggle').click();
  await page.getByTestId('cron-frequency').click();
  await page.getByRole('option', { name: '周一至周五' }).click();
  await page.getByTestId('cron-time').fill('08:25');
  await expect(page.getByTestId('host-job-schedules-cron')).toHaveValue('0 9 * * *');
  await page.getByTestId('cron-apply').click();
  await expect(page.getByTestId('host-job-schedules-cron')).toHaveValue('25 8 * * 1-5');
  await page.getByTestId('host-job-schedules-misfire').click();
  await page.getByRole('option', { name: '限次补跑' }).click();
  const limit = page.getByTestId('host-job-schedules-catch-up-limit').locator('input');
  await expect(limit).toHaveValue('3');
  await limit.fill('4');
  await limit.blur();
  await page.getByTestId('job-excluded-date-input').fill('2099-01-08');
  await page.getByTestId('job-excluded-date-add').click();
  await expect(page.getByTestId('job-excluded-date')).toHaveText('2099-01-08');
  await page.getByTestId('host-job-schedules-submit').click();
  await expect(page.locator('.host-job-schedules-list')).toContainText('25 8 * * 1-5');
  expect(schedule).toMatchObject({ jobDefinitionId: job.id, cronExpression: '25 8 * * 1-5',
    misfirePolicy: 'fire_once', policy: { maxCatchUpRuns: 4, excludedDates: ['2099-01-08'] } });
  await page.getByTestId('host-job-schedules-trigger').click();
  expect(manualRequests).toEqual([]);
  await page.getByRole('button', { name: '按计划立即执行', exact: true }).filter({ hasText: '按计划立即执行' }).click();
  const result = page.getByTestId('schedule-run-result');
  await expect(result).toContainText(run.id);
  await expect(result.getByRole('link')).toHaveAttribute('href', '#/jobs/host-executions?executionId=' + run.id);
  expect(manualRequests).toEqual([{ requestId: expect.stringMatching(/^[a-f0-9-]{36}$/i), body: { version: 1 } }]);
  await expect(page.locator('.art-form-dialog__footer')).toHaveCount(0);
  await page.keyboard.press('Escape');
  await expect(editor).toHaveCount(0);
  const expand = page.locator('.host-jobs-view .el-table__expand-icon').first();
  await expand.click();
  await expect(page.locator('.host-job-schedules-view.inline')).toContainText('25 8 * * 1-5');
  await expand.click();
  await page.getByTestId('host-jobs-action-trigger').click();
  await page.getByTestId('host-jobs-follow').click();
  const detail = page.locator('.host-job-executions-detail');
  await expect(detail).toContainText(run.id);
  await expect(detail).toContainText('执行中');
  await expect(detail).toContainText('成功', { timeout: 12000 });
  await expect(page.locator('.el-drawer').filter({ has: detail }).getByTestId('job-refresh-interval')).toHaveCount(0);
  await expect(page.locator('.history-overview').getByTestId('job-refresh-interval')).toBeHidden();
  expect(detailReads).toBe(2);
  expect(await page.evaluate(() => window.jobLayoutErrors)).toEqual([]);
  expect(errors).toEqual([]);
});

test('执行详情可定位当前定义和触发计划，返回历史仍能查阅原记录', async ({ page }) => {
  const job = { ...option, args: null, groupName: null, description: null, allowConcurrentExecutions: false,
    isEnabled: true, createdAtUtc: at, updatedAtUtc: null, version: 1 };
  const plan = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf293', jobDefinitionId: job.id,
    jobDefinitionJobKey: job.jobKey, jobDefinitionDisplayName: job.displayName, triggerKind: 'cron',
    cronExpression: '0 9 * * *', timeZoneId: 'UTC', oneTimeAtUtc: null, misfirePolicy: 'skip', isEnabled: false,
    nextExecutionAtUtc: null, lastExecutionAtUtc: at, completedAtUtc: null, numberOfRuns: 1, numberOfErrors: 1,
    startTime: null, endTime: null, args: null, createdAtUtc: at, updatedAtUtc: null, version: 1 };
  const run = { id, jobDefinitionId: job.id, jobScheduleId: plan.id, triggerKind: 'cron', status: 'failed',
    createdAtUtc: at, startedAtUtc: at, finishedAtUtc: at, attemptCount: 1, errorMessage: 'timeout',
    scheduledForUtc: at, nextAttemptAtUtc: null };
  const reads = [], writes = [];
  await page.route('**/api/v1/jobs/**', async route => {
    const url = new URL(route.request().url());
    const path = url.pathname.split('/jobs/')[1];
    if (route.request().method() !== 'GET') writes.push(path);
    const json = body => route.fulfill({ json: body });
    if (path === 'host-executions/' + id) return json(run);
    if (path === 'host-definitions/groups') return json([]);
    if (path === 'host-definitions/' + job.id || path === 'host-schedules/' + plan.id) {
      reads.push(path);
      return json(path.startsWith('host-schedules') ? plan : job);
    }
    return json({ items: [], page: 1, total: 0, pageSize: Number(url.searchParams.get('pageSize')) });
  });
  const menu = (key, path, title, permission) => ({ id: key, parentId: null, routeName: key, path, componentKey: key,
    title, caption: '', icon: 'document', order: 2, requiredPermission: permission, children: [] });
  await mockHost(page, '/jobs/host-executions', 'host-job-executions', '执行历史',
    ['jobs.executions.read', 'jobs.definitions.read', 'jobs.schedules.read'], [
      menu('host-jobs', '/jobs/host-definitions', '任务定义', 'jobs.definitions.read'),
      menu('host-job-schedules', '/jobs/host-schedules', '任务计划', 'jobs.schedules.read')
    ]);
  await expect(page.getByTestId('job-lookup-id')).toBeVisible();
  await page.goto('/#/jobs/host-executions?executionId=' + id);
  await expect(page.getByTestId('job-current-definition')).toBeVisible();
  await page.getByTestId('job-current-definition').click();
  await expect(page.getByTestId('job-target')).toContainText(job.id);
  await expect(page.locator('.host-jobs-view .el-table__row')).toContainText(job.displayName);
  await page.goBack();
  await expect(page.getByTestId('job-current-schedule')).toBeVisible();
  await page.getByTestId('job-current-schedule').click();
  await expect(page.getByTestId('job-target')).toContainText(plan.id);
  await expect(page.locator('.host-job-schedules-list .el-table__row')).toContainText(plan.cronExpression);
  await page.getByTestId('job-target-clear').click();
  await expect(page.getByTestId('host-job-schedules-filter-search')).toBeVisible();
  expect(reads).toEqual(['host-definitions/' + job.id, 'host-schedules/' + plan.id]);
  expect(writes).toEqual([]);
});

test('任务历史支持读取第 101 个任务并按定义重载计划目录', async ({ page }) => {
  const jobs = Array.from({ length: 101 }, (_, index) => ({
    ...option, id: '019bc2b1-2a40-7cc3-8992-a80de51b' + String(index).padStart(4, '0'),
    jobKey: 'jobs.check.' + index, displayName: '巡检任务' + (index + 1),
    args: null, groupName: null, description: null, allowConcurrentExecutions: false,
    isEnabled: true, createdAtUtc: at, updatedAtUtc: null, version: 1
  }));
  const requests = [];
  await page.route('**/api/v1/jobs/**', async route => {
    const url = new URL(route.request().url());
    const path = url.pathname.split('/jobs/')[1];
    const current = Number(url.searchParams.get('page'));
    const size = Number(url.searchParams.get('pageSize'));
    const definition = url.searchParams.get('jobDefinitionId');
    requests.push([path, current, definition]);
    const items = path === 'host-definitions' ? jobs : [];
    return route.fulfill({ json: { items: items.slice((current - 1) * size, current * size),
      total: items.length, page: current, pageSize: size } });
  });
  await mockHost(page, '/jobs/host-executions', 'host-job-executions', '执行历史',
    ['jobs.executions.read', 'jobs.definitions.read', 'jobs.schedules.read']);
  await page.getByTestId('host-job-executions-filter-definition').click();
  await page.getByTestId('load-more-definitions').click();
  await page.getByRole('option', { name: '巡检任务101', exact: true }).click();
  await page.getByTestId('host-job-executions-search').click();
  await expect.poll(() => requests).toEqual(expect.arrayContaining([
    ['host-definitions', 2, null], ['host-schedules', 1, jobs[100].id], ['host-executions', 1, jobs[100].id]
  ]));
});

test('Host 运营计划创建、冲突重开、更新、暂停恢复和删除读回', async ({ page }) => {
  const { writes, reads, errors } = await setup(page, true);
  const control = name => page.getByTestId('host-job-schedules-' + name);
  await control('create').click();
  const cron = control('cron');
  const submit = control('submit');
  const note = page.getByTestId('schedule-description');
  await note.fill('  早班报表  ');
  await submit.click();
  await expect(page.getByTestId('schedule-description-text')).toHaveText('早班报表');
  await control('edit').click();
  await expect(note).toHaveValue('早班报表');
  await note.fill('修改中的计划说明');
  await cron.fill('0 10 * * *');
  await expect(page.getByText('预览 0 10 * * *', { exact: true })).toBeVisible();
  await submit.click();
  await expect(page.getByText('jobs.schedule_concurrency_conflict')).toBeVisible();
  await expect(cron).toHaveValue('0 10 * * *');
  await expect(note).toHaveValue('修改中的计划说明');
  await expect(submit).toBeDisabled();
  await page.locator('.host-job-schedules-view').getByRole('button', { name: '取消' }).click();
  await control('edit').click();
  await expect(cron).toHaveValue('0 11 * * *');
  await expect(note).toHaveValue('早班报表');
  await note.fill('午间报表');
  await cron.fill('0 12 * * *');
  await submit.click();
  await expect(page.locator('.host-job-schedules-list')).toContainText('0 12 * * *');
  await page.setViewportSize({ width: 390, height: 844 });
  await control('pause').click();
  await control('resume').click();
  await expect(control('pause')).toBeEnabled();
  await control('delete').click();
  await expect(page.getByRole('dialog')).toContainText('午间报表');
  await page.getByRole('dialog').getByRole('button', { name: '删除' }).click();
  await expect(control('edit')).toHaveCount(0);
  expect(writes.map(({ action, body }) => [action, body.version])).toEqual([
    ['create', undefined], ['update', 1], ['update', 2], ['pause', 3], ['resume', 4], ['delete', 5]
  ]);
  expect(writes[0].body.jobDefinitionId).toBe(option.id);
  expect(reads).toEqual([null, 1, 2, 3, 4, 5, null]);
  expect(errors).toEqual([]);
});

for (const width of [1280, 390]) {
  test(`Cron 月度规则回填、预览和保存（${width}）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    const { writes, errors } = await setup(page, true);
    const control = key => page.getByTestId('host-job-schedules-' + key);
    const builder = key => page.getByTestId('cron-' + key);
    const choose = async (key, name) => {
      const select = builder(key);
      await select.click();
      const id = await select.getByRole('combobox').getAttribute('aria-controls');
      await page.locator('#' + id).getByRole('option', { name, exact: true }).click();
    };
    await control('create').click();
    await control('cron').fill('25 8 * * MON#2');
    await builder('builder-toggle').click();
    await expect(builder('frequency')).toContainText('每月');
    await expect(builder('result')).toHaveText('25 8 * * 1#2');
    await choose('ordinal', '5');
    await choose('calendar-weekday', '星期五 (5)');
    await expect(page.getByText(/当月没有第五个/)).toBeVisible();
    await expect(page.getByText('预览 25 8 * * 5#5', { exact: true })).toBeVisible();
    await choose('mode-day', '最后一个星期几');
    await expect(builder('result')).toHaveText('25 8 * * 5L');
    await choose('mode-day', '最近工作日');
    await choose('calendar-day', '31');
    await expect(builder('result')).toHaveText('25 8 31W * *');
    await expect(page.getByText(/当月没有该日期/)).toBeVisible();
    await choose('mode-day', '最后一个工作日');
    await expect(builder('result')).toHaveText('25 8 LW * *');
    await choose('frequency', '秒级 Cron');
    await builder('seconds').fill('15');
    await choose('mode-day', '最后一天');
    await choose('frequency', '每月');
    await expect(builder('result')).toHaveText('25 8 L * *');
    await choose('mode-day', '最后一个工作日');
    await choose('frequency', '秒级 Cron');
    const result = '15 25 8 LW * *';
    await expect(page.getByText('预览 ' + result, { exact: true })).toBeVisible();
    await choose('mode-weekday', '第几个星期几');
    await expect(builder('apply')).toBeDisabled();
    await expect(page.getByText(/没有符合这些条件的日期/)).toBeVisible();
    await choose('mode-weekday', '任意');
    await expect(builder('result')).toHaveText(result);
    expect(await page.locator('.builder').evaluate(el => el.scrollWidth <= el.clientWidth &&
      document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await builder('apply').click();
    await control('submit').click();
    await control('edit').click();
    expect(writes[0].body.cronExpression).toBe(result);
    await builder('builder-toggle').click();
    await expect(builder('mode-day')).toContainText('最后一个工作日');
    await expect(builder('result')).toHaveText(result);
    expect(errors).toEqual([]);
  });

  test(`Cron 生成、草稿预览、保存和重新回填（${width}）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    await page.addInitScript(() => {
      window.cronLayoutErrors = [];
      window.addEventListener('error', event => {
        if (event.message?.includes('ResizeObserver')) window.cronLayoutErrors.push(event.message);
      });
    });
    const { writes, errors } = await setup(page, true);
    const control = key => page.getByTestId('host-job-schedules-' + key);
    const builder = key => page.getByTestId('cron-' + key);
    const choose = async (name) => page.getByRole('option', { name, exact: true }).click();
    await control('create').click();
    await control('cron').fill('0 8 * * 1,3');
    await builder('builder-toggle').click();
    await expect(builder('time')).toHaveValue('08:00');
    await builder('weekdays').click();
    await choose('星期五 (5)');
    await page.keyboard.press('Escape');
    await expect(page.getByText('预览 0 8 * * 1,3,5', { exact: true })).toBeVisible();
    await expect(control('submit')).toBeDisabled();
    await expect(control('cron')).toHaveValue('0 8 * * 1,3');
    await builder('frequency').click();
    await choose('自定义五段');
    const hours = builder('part-hour');
    await hours.locator('.el-select').last().click();
    await choose('17');
    await page.keyboard.press('Escape');
    const result = '0 8,17 * * 1,3,5';
    await expect(builder('result')).toHaveText(result);
    await expect(page.getByText('预览 ' + result, { exact: true })).toBeVisible();
    expect(await page.locator('.builder').evaluate(el => el.scrollWidth <= el.clientWidth &&
      document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await builder('apply').click();
    await expect(control('cron')).toHaveValue(result);
    await control('submit').click();
    await control('edit').click();
    expect(writes[0].body.cronExpression).toBe(result);
    await builder('builder-toggle').click();
    await expect(builder('frequency')).toContainText('自定义五段');
    await expect(builder('result')).toHaveText(result);
    await hours.locator('.el-select').first().click();
    await choose('范围');
    const range = hours.locator('.range .el-select');
    // 前一个菜单退出动画期间仍存在相同数字，按当前控件的关联列表选择。
    for (const [index, name] of ['8', '18', '2'].entries()) {
      const select = range.nth(index);
      await select.click();
      const list = await select.getByRole('combobox').getAttribute('aria-controls');
      await page.locator('#' + list).getByRole('option', { name, exact: true }).click();
    }
    await expect(builder('result')).toHaveText('0 8-18/2 * * 1,3,5');
    await builder('frequency').click();
    await choose('每天');
    await builder('builder-toggle').click();
    await expect(control('cron')).toHaveValue(result);
    await expect(page.getByText('预览 ' + result, { exact: true })).toBeVisible();
    await expect(control('submit')).toBeEnabled();
    expect(await page.evaluate(() => window.cronLayoutErrors)).toEqual([]);
    expect(writes).toHaveLength(1);
    expect(errors).toEqual([]);
  });

  test(`任务计划时区换算与夏令时消歧（${width}）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    const { writes, errors } = await setup(page, true);
    const field = key => page.getByTestId('host-job-schedules-' + key);
    const zone = async name => {
      await field('time-zone').click();
      await page.getByRole('option', { name, exact: true }).click();
    };
    await field('create').click();
    await field('trigger-kind').click();
    await page.getByRole('option', { name: '一次性', exact: true }).click();
    await zone('America/New_York');
    await field('local-time').click();
    await field('one-time').fill('2099-03-08T02:30');
    await expect(page.getByText(/该时区不存在这个时间/)).toBeVisible();
    await expect(field('submit')).toBeDisabled();
    await field('one-time').fill('2099-11-01T01:30');
    await expect(field('submit')).toBeDisabled();
    const options = field('one-time-options').getByRole('button');
    await expect(options).toHaveCount(2);
    await options.last().click();
    await field('start-time').fill('2099-11-01T00:00');
    await field('end-time').fill('2099-11-01T03:00');
    await expect(field('start-time-alternate')).toContainText('04:00:00 · UTC');
    await expect(field('end-time-alternate')).toContainText('08:00:00 · UTC');
    await zone('Asia/Shanghai');
    await expect(field('one-time')).toHaveValue('2099-11-01T14:30');
    await zone('America/New_York');
    await expect(options.last()).toHaveAttribute('aria-pressed', 'true');
    await expect(field('submit')).toBeEnabled();
    expect(await page.locator('.schedule-fields').evaluate(el => el.scrollWidth <= el.clientWidth &&
      document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    await field('submit').click();
    await field('edit').click();
    await expect(field('one-time')).toHaveValue('2099-11-01T06:30');
    await field('local-time').click();
    await expect(options.last()).toHaveAttribute('aria-pressed', 'true');
    expect(writes).toHaveLength(1);
    expect(writes[0].body).toMatchObject({ timeZoneId: 'America/New_York', oneTimeAtUtc: '2099-11-01T06:30:00Z',
      startTime: '2099-11-01T04:00:00Z', endTime: '2099-11-01T08:00:00Z' });
    expect(errors).toEqual([]);
  });

  test(`任务计划一次性触发切换和反复编辑（${width}）`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    // Chromium 的布局循环通过窗口错误事件上报，单独监听，不屏蔽页面原有处理。
    await page.addInitScript(() => {
      window.scheduleLayoutErrors = [];
      window.addEventListener('error', event => {
        if (event.message?.includes('ResizeObserver')) window.scheduleLayoutErrors.push(event.message);
      });
    });
    const { writes, errors } = await setup(page, true);
    const field = key => page.getByTestId('host-job-schedules-' + key);
    await field('create').click();
    await field('definition').click();
    await page.getByRole('option').filter({ hasText: option.displayName }).click();
    await field('trigger-kind').click();
    await page.getByRole('option', { name: '一次性', exact: true }).click();
    const policy = field('misfire');
    const originalWidth = await policy.evaluate(el => el.clientWidth);
    expect(originalWidth).toBeGreaterThan(180);
    await field('one-time').fill('2099-05-06T12:34:56');
    await field('start-time').fill('2099-05-05T00:00');
    await field('end-time').fill('2099-05-07T00:00');
    await field('submit').click();
    const view = page.locator('.host-job-schedules-view');
    await expect(field('edit')).toBeEnabled();
    for (let edit = 0; edit < 3; edit++) {
      await field('edit').click();
      await expect(field('one-time')).toHaveValue('2099-05-06T12:34:56');
      expect(Math.abs(await policy.evaluate(el => el.clientWidth) - originalWidth)).toBeLessThan(2);
      await view.getByRole('button', { name: '取消' }).click();
      await expect(field('edit')).toBeVisible();
      await expect(field('cron')).toHaveCount(0);
    }
    expect(writes).toHaveLength(1);
    expect(writes[0].body).toMatchObject({ misfirePolicy: 'fire_once', oneTimeAtUtc: '2099-05-06T12:34:56Z' });
    expect(await view.evaluate(el => el.scrollWidth <= el.clientWidth && document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
    expect(await page.evaluate(() => window.scheduleLayoutErrors)).toEqual([]);
    expect(errors).toEqual([]);
  });
}

test('Host 运营区域导入核对版本、移除项、确认载荷与回读清单', async ({ page }) => {
  const path = '/regions/administrative-regions';
  const writes = [], keys = [];
  const old = { id, parentId: null, code: '999998', name: '待移除区域', level: 1, displayOrder: 1, hasChildren: false };
  const otherRemoved = Array.from({ length: 19 }, (_, i) => ({ code: String(990000 + i), name: '旧区域' + i }));
  const item = { code: '999999', name: '隔离导入区域', level: 1 };
  const file = { datasetKey: 'fixture.regions', datasetVersion: '1.0.2', items: [item] };
  let manifest;
  await page.route('**/api/v1/**', async route => {
    const request = route.request();
    const url = new URL(request.url());
    const resource = url.pathname.slice('/api/v1'.length);
    const json = data => route.fulfill({ json: data });
    if (resource === path + '/children') return json([manifest ? { ...old, ...item, id: option.id } : old]);
    if (resource === path + '/dataset-manifest/latest') {
      keys.push(url.searchParams.get('datasetKey'));
      if (manifest) return json(manifest);
      return route.fulfill({ status: 404, contentType: 'application/problem+json', body: JSON.stringify({
        status: 404, code: 'regions.administrative_region_not_found', title: '尚未导入'
      }) });
    }
    if (resource === path + '/import/preview') {
      writes.push(request.postDataJSON());
      // 并发新增的区域使替换范围发生变化，第二次预览后必须让用户看到新的移除对象。
      const removed = writes.length === 1 ? old : { ...old, code: '999997', name: '最新移除区域' };
      return json({ added: [item], removed: [removed, ...otherRemoved], updated: [], skippedCount: 0,
        previewToken: (writes.length === 1 ? 'A' : 'B').repeat(64) });
    }
    if (resource === path + '/import/apply') {
      const application = request.postDataJSON();
      writes.push(application);
      if (writes.length === 2) return route.fulfill({ status: 409, contentType: 'application/problem+json',
        body: JSON.stringify({ status: 409, code: 'regions.administrative_region_concurrency_conflict', title: '预览已过期' }) });
      const body = application.dataset;
      manifest = { id, datasetKey: body.datasetKey, datasetVersion: body.datasetVersion, sourceDigest: body.sourceDigest,
        recordCount: 1, appliedAtUtc: at, appliedByUserId: option.id };
      return json({ manifest, addedCount: 1, updatedCount: 0, removedCount: 20, skippedCount: 0 });
    }
    return route.fulfill({ status: 404 });
  });
  await mockHost(page, path, 'administrative-regions', '行政区域', [
    'regions.administrative_regions.manage', 'regions.administrative_regions.read', 'regions.administrative_regions.import'
  ]);
  await expect(page.getByText('尚未应用任何版本化区域数据集', { exact: false })).toBeVisible();
  await page.getByText('替换', { exact: true }).click();
  const picker = page.getByTestId('administrative-regions-import-upload').locator('input[type=file]');
  const choose = data => picker.setInputFiles({ name: 'fixture.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(data)) });
  await choose({ items: [item] });
  await expect(page.getByText(/请在 JSON 中填写 datasetVersion/)).toBeVisible();
  expect(writes).toHaveLength(0);
  await choose(file);
  const preview = page.getByTestId('administrative-regions-import-preview');
  await expect(preview).toContainText(file.datasetVersion);
  await expect(preview).toContainText(old.name);
  await expect(preview).not.toContainText(item.name);
  await preview.locator('.btn-next').click();
  await expect(preview).toContainText(item.name);
  expect(writes).toHaveLength(1);
  expect(writes[0]).toEqual({ ...file, mergeMode: 'replace', sourceDigest: expect.stringMatching(/^sha256:[a-f0-9]{64}$/) });
  await page.getByTestId('administrative-regions-import-apply').click();
  await expect(preview).toContainText('预览已过期，尚未导入');
  await expect(preview).toContainText('最新移除区域');
  await expect(preview).not.toContainText(old.name);
  expect(manifest).toBeUndefined();
  expect(writes).toHaveLength(3);
  await page.getByTestId('administrative-regions-import-apply').click();
  await expect(page.locator('.administrative-regions-manifest')).toContainText('1.0.2');
  await expect(page.getByTestId('administrative-regions-tree-table')).toContainText(item.name);
  expect(writes).toEqual([writes[0], { dataset: writes[0], previewToken: 'A'.repeat(64) },
    writes[0], { dataset: writes[0], previewToken: 'B'.repeat(64) }]);
  expect(keys).toEqual(['china.administrative', file.datasetKey]);
});
