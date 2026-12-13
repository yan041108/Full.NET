import { expect, test } from '@playwright/test';
import { setMockSessionCookie } from '../support/authenticated-session.mjs';

const id = '019bc2b1-2a40-7cc3-8992-a80de51bf291';
const at = '2026-12-12T10:00:00Z';
const option = { id: '019bc2b1-2a40-7cc3-8992-a80de51bf292', displayName: '隔离作业', jobKey: 'jobs.ping', handlerKind: 'ping' };

async function mockHost(page, path, key, title, permissions) {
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
      title, caption: '', icon: 'document', order: 1, requiredPermission: permissions[0], children: [] }]);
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

test('Host 运营计划创建、冲突重开、更新、暂停恢复和删除读回', async ({ page }) => {
  const { writes, reads, errors } = await setup(page, true);
  const control = name => page.getByTestId('host-job-schedules-' + name);
  const cron = control('cron');
  const submit = control('submit');
  await submit.click();
  await control('edit').click();
  await cron.fill('0 10 * * *');
  await expect(page.getByText('预览 0 10 * * *', { exact: true })).toBeVisible();
  await submit.click();
  await expect(page.getByText('jobs.schedule_concurrency_conflict')).toBeVisible();
  await expect(cron).toHaveValue('0 10 * * *');
  await expect(submit).toBeDisabled();
  await page.locator('.host-job-schedules-view').getByRole('button', { name: '取消' }).click();
  await control('edit').click();
  await expect(cron).toHaveValue('0 11 * * *');
  await cron.fill('0 12 * * *');
  await submit.click();
  await expect(page.locator('.host-job-schedules-list')).toContainText('0 12 * * *');
  await page.setViewportSize({ width: 390, height: 844 });
  await control('pause').click();
  await control('resume').click();
  await expect(control('pause')).toBeEnabled();
  await control('delete').click();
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
      await expect(field('cron')).toBeVisible();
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
