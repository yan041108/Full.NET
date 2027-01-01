import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  clickMainNavLink,
  loginAccessToken,
  loginAccessTokenWithPassword,
  loginAsHostAdmin,
  loginAsHostUser,
  loginAsHostViewer,
  loginHostAdminAccessToken,
  provisionLimitedHostUserViaApi,
  statusPath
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

test('手动串行任务链按调整后的顺序在 Worker 推进，支持前后步骤跳转', async ({ page, request }, testInfo) => {
  test.setTimeout(100_000);
  const kind = testInfo.project.metadata.clientKind;
  const headers = authHeaders(await loginHostAdminAccessToken(request, kind), adminOrigin(kind));
  const prefix = 'e2e.chain.' + Date.now().toString(36);
  const jobs = [];
  for (const suffix of ['a', 'b', 'c']) {
    const key = prefix + '.' + suffix;
    const created = await request.post(apiBaseUrl + '/api/v1/jobs/host-definitions', { headers,
      data: { jobKey: key, displayName: key, handlerKind: 'ping', args: null, allowConcurrentExecutions: false } });
    expect(created.status()).toBe(201);
    jobs.push(await created.json());
  }
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /任务定义/, '任务');
  await page.getByTestId('host-jobs-chain').click();
  const append = page.getByTestId('job-chain-add');
  const submit = page.getByTestId('job-chain-start');
  for (const job of jobs) {
    await append.click();
    await page.getByRole('option', { name: job.jobKey + ' · ' + job.jobKey, exact: true }).click();
    if (job === jobs[0]) await expect(submit).toBeDisabled();
  }
  const steps = page.getByTestId('job-chain-step');
  await steps.nth(2).getByRole('button', { name: '上移' }).click();
  await expect(steps.nth(1)).toContainText(jobs[2].jobKey);
  const response = page.waitForResponse(r => new URL(r.url()).pathname.endsWith('/trigger-chain') && r.request().method() === 'POST');
  await submit.click();
  const queued = await response;
  expect(new URL(queued.url()).searchParams.get('requestId')).toMatch(/^[a-f0-9-]{36}$/i);
  expect(queued.status()).toBe(201);
  expect(queued.request().postDataJSON()).toEqual({ successorIds: [jobs[2].id, jobs[1].id] });
  const root = await queued.json();
  expect(root.chainRootId).toBe(root.id);
  // 页面不参与后继触发，离开定义页后仍可查到全部三步。
  await page.goto('/#/jobs/host-executions');
  // 登录后台后原准备数据的令牌可能已经失效，使用当前浏览器会话查询。
  const history = page.locator('.host-job-executions-view');
  await expect(history.getByTestId('job-page-summary')).toBeVisible();
  await expect.poll(async () => {
    const pending = page.waitForResponse(r => new URL(r.url()).pathname.endsWith('/jobs/host-executions'));
    await history.locator('.history-overview').getByTestId('job-refresh-now').click();
    const list = await (await pending).json();
    return list.items.filter(item => item.chainRootId === root.id && item.status === 'succeeded')
      .sort((a, b) => a.chainStep - b.chainStep).map(item => item.jobDefinitionId);
  }, { timeout: 60_000, intervals: [1000, 2000, 3000] }).toEqual([jobs[0].id, jobs[2].id, jobs[1].id]);
  await page.locator('[data-run-id="' + root.id + '"]').click();
  const progress = page.getByTestId('job-chain-progress');
  await expect(progress.getByRole('button')).toHaveCount(3);
  await expect(progress.getByTestId('job-chain-step-2')).toContainText(jobs[2].jobKey);
  await expect(progress.getByTestId('job-chain-step-1')).toHaveAttribute('aria-current', 'step');
  await progress.getByTestId('job-chain-step-3').click();
  await expect(progress.getByTestId('job-chain-step-3')).toHaveAttribute('aria-current', 'step');
  await expect(page.locator('.host-job-executions-detail')).toContainText(jobs[1].id);
  await progress.getByTestId('job-chain-step-1').click();
  await expect(progress.getByTestId('job-chain-step-1')).toHaveAttribute('aria-current', 'step');
  await page.getByTestId('job-chain-next').click();
  await expect(page.locator('.host-job-executions-detail')).toContainText(jobs[2].id);
  await page.getByTestId('job-chain-next').click();
  await expect(page.getByTestId('job-chain-navigation')).toContainText('任务链已完成');
  await page.getByTestId('job-chain-previous').click();
  await expect(page.getByTestId('job-chain-navigation')).toContainText('第 2 / 3 步');
});

test('任务链中途失败，修复定义后仅重跑失败步骤和后继', async ({ page, request }, testInfo) => {
  test.setTimeout(100_000);
  const kind = testInfo.project.metadata.clientKind;
  const headers = authHeaders(await loginHostAdminAccessToken(request, kind), adminOrigin(kind));
  const endpoint = apiBaseUrl + '/api/v1/jobs/host-definitions';
  const prefix = 'e2e.restart.' + Date.now().toString(36);
  const jobs = [];
  for (const suffix of ['a', 'b', 'c']) {
    const key = prefix + '.' + suffix;
    const blocked = suffix === 'b';
    const response = await request.post(endpoint, { headers, data: {
      jobKey: key, displayName: key, handlerKind: blocked ? 'http' : 'ping', retryCount: 0,
      args: blocked ? { url: 'http://127.0.0.1/', method: 'GET' } : null, allowConcurrentExecutions: false
    } });
    expect(response.status()).toBe(201);
    jobs.push(await response.json());
  }
  const queued = await request.post(endpoint + '/' + jobs[0].id + '/trigger-chain',
    { headers, data: { successorIds: [jobs[1].id, jobs[2].id] } });
  expect(queued.status()).toBe(201);
  const root = await queued.json();
  const detailUrl = apiBaseUrl + '/api/v1/jobs/host-executions/' + root.id;
  await expect.poll(async () => {
    const response = await request.get(detailUrl, { headers });
    return (await response.json()).chainSteps.map(step => step.status);
  }, { timeout: 45_000 }).toEqual(['succeeded', 'failed', 'skipped']);
  const repaired = await request.put(endpoint + '/' + jobs[1].id, {
    headers, data: { handlerKind: 'ping', args: null, displayName: jobs[1].displayName,
      allowConcurrentExecutions: false, version: jobs[1].version }
  });
  expect(repaired.status()).toBe(200);
  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-executions');
  await page.locator('[data-run-id="' + root.id + '"]').click();
  const restart = page.getByTestId('job-restart');
  await expect(restart).toHaveText('从第 2 步重新执行');
  await restart.click();
  const order = page.getByTestId('job-restart-order');
  await expect(order.locator('li')).toHaveCount(2);
  await expect(order.locator('li').first()).toContainText(jobs[1].id);
  await expect(order.locator('li').last()).toContainText(jobs[2].id);
  const submitted = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/restart'));
  await page.getByRole('button', { name: '确认执行（2 步）' }).click();
  const response = await submitted;
  expect(response.status()).toBe(200);
  expect(response.url()).toContain('/host-executions/');
  const run = await response.json();
  expect(run.id).not.toBe(root.id);
  expect(run.jobDefinitionId).toBe(jobs[1].id);
  expect(run.chainLength).toBe(2);
  await expect(restart).toHaveCount(0);
  await expect(page.getByTestId('job-chain-step-2')).toContainText('失败');
  await page.getByTestId('job-restart-view').click();
  await expect(page.locator('.host-job-executions-detail')).toContainText(run.id);
  await expect(page.getByTestId('job-chain-navigation')).toContainText('任务链已完成', { timeout: 35_000 });
  await expect(page.getByTestId('job-chain-progress').getByRole('button')).toHaveCount(2);
});

test('任务执行策略新建、编辑回填、禁止重试与恢复默认值', async ({ page }) => {
  test.setTimeout(90_000);
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /任务定义/, '任务');
  const key = 'e2e.policy.' + Date.now().toString(36);
  const row = page.locator('.host-jobs-view .el-table__row').filter({ hasText: key });
  const dialog = page.getByRole('dialog');
  const retries = dialog.getByTestId('job-retry-count');
  const delay = dialog.getByTestId('job-retry-delay').locator('input');
  const timeout = dialog.getByTestId('job-execution-timeout').locator('input');
  const submit = async (method, expected) => {
    const saved = page.waitForResponse(response => response.request().method() === method &&
      response.url().includes('/jobs/host-definitions'));
    await page.getByTestId('host-jobs-editor-submit').click();
    const response = await saved;
    expect(response.ok()).toBeTruthy();
    expect(await response.json()).toMatchObject(expected);
    await expect(dialog).toHaveCount(0);
  };
  await page.getByTestId('host-jobs-action-create').click();
  await dialog.getByLabel('任务键', { exact: true }).fill(key);
  await dialog.getByLabel('显示名称', { exact: true }).fill(key);
  await retries.click();
  await page.getByRole('option', { name: '最多重试 2 次', exact: true }).click();
  await delay.fill('37');
  await timeout.fill('90');
  await submit('POST', { retryCount: 2, retryDelaySeconds: 37, executionTimeoutSeconds: 90 });
  await expect(row).toContainText('最多重试 2 次');
  await row.getByTestId('host-jobs-action-edit').click();
  await expect(delay).toHaveValue('37');
  await expect(timeout).toHaveValue('90');
  await retries.click();
  await page.getByRole('option', { name: '不重试', exact: true }).click();
  await expect(delay).toHaveCount(0);
  await timeout.clear();
  await submit('PUT', { retryCount: 0, retryDelaySeconds: null, executionTimeoutSeconds: null });
  await expect(row).toContainText('不重试');
  await row.getByTestId('host-jobs-action-edit').click();
  await retries.click();
  await page.getByRole('option', { name: '沿用 Worker 重试策略', exact: true }).click();
  await submit('PUT', { retryCount: null, retryDelaySeconds: null, executionTimeoutSeconds: null });
  await expect(row).toContainText('沿用 Worker 配置');
});

test('任务定义重新启用后可生成并保存 Cron 计划，支持配置与解除串行后继', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  const kind = testInfo.project.metadata.clientKind;
  const headers = authHeaders(await loginHostAdminAccessToken(request, kind), adminOrigin(kind));
  const jobKey = 'e2e.restore.' + Date.now().toString(36);
  const definitions = apiBaseUrl + '/api/v1/jobs/host-definitions';
  const create = await request.post(definitions, {
    headers, data: { jobKey, handlerKind: 'ping', displayName: jobKey, args: null, description: null,
      groupName: null, allowConcurrentExecutions: false }
  });
  expect(create.status()).toBe(201);
  const job = await create.json();
  const successorKey = 'e2e.next.' + Date.now().toString(36);
  const createNext = await request.post(definitions, {
    headers, data: { jobKey: successorKey, handlerKind: 'ping', displayName: successorKey, args: null,
      description: null, groupName: null, allowConcurrentExecutions: false }
  });
  expect(createNext.status()).toBe(201);
  const successor = await createNext.json();
  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /任务定义/, '任务');
  const row = page.locator('.host-jobs-view .el-table__row').filter({ hasText: jobKey });
  const dialog = page.getByRole('dialog');
  // 管理员有完整操作权限，第五个动作位于传送到表格外的“更多”菜单中。
  await row.getByTestId('art-table-action-more').click();
  await page.locator('[data-testid="host-jobs-action-disable"]:visible').click();
  await dialog.getByRole('button', { name: '禁用', exact: true }).click();
  await expect(row.getByTestId('host-jobs-action-trigger')).toHaveCount(0);
  await row.getByTestId('host-jobs-action-enable').click();
  // 浏览器登录会替换准备数据时的管理员会话，后续只检查当前页面真实发出的请求。
  const restored = page.waitForResponse(response =>
    response.request().method() === 'POST' && response.url().endsWith('/host-definitions/' + job.id + '/enable'));
  await dialog.getByRole('button', { name: '启用', exact: true }).click();
  expect(await (await restored).json()).toMatchObject({ id: job.id, isEnabled: true, version: job.version + 2 });
  await expect(row.getByTestId('host-jobs-action-trigger')).toBeVisible();

  await row.getByTestId('host-jobs-action-schedules').click();
  await dialog.getByTestId('host-job-schedules-create').click();
  await dialog.getByTestId('cron-builder-toggle').click();
  await dialog.getByTestId('cron-frequency').click();
  await page.getByRole('option', { name: '周一至周五', exact: true }).click();
  await dialog.getByTestId('cron-time').fill('08:25');
  await expect(dialog.getByTestId('host-job-schedules-cron-preview')).toBeVisible();
  await dialog.getByTestId('cron-apply').click();
  await dialog.getByTestId('schedule-max-runs').locator('input').fill('7');
  const description = dialog.getByTestId('schedule-description');
  const note = '工作日汇总_100% ' + jobKey;
  await description.fill('  日终报表  ');
  await dialog.getByTestId('schedule-max-failures').locator('input').fill('3');
  await dialog.getByTestId('schedule-max-total-failures').locator('input').fill('5');
  await dialog.getByTestId('schedule-timeout').locator('input').fill('42');
  await dialog.getByTestId('schedule-retries').locator('input').fill('0');
  await dialog.getByTestId('schedule-chain-configure').click();
  await dialog.getByTestId('schedule-chain-add').click();
  await page.getByRole('option', { name: successorKey + ' · ' + successorKey, exact: true }).click();
  await expect(dialog.getByTestId('schedule-chain-step')).toContainText(successorKey);
  const readBack = page.waitForResponse(response => {
    const url = new URL(response.url());
    return response.request().method() === 'GET' && url.pathname.endsWith('/jobs/host-schedules') &&
      url.searchParams.get('jobDefinitionId') === job.id;
  });
  await dialog.getByTestId('host-job-schedules-submit').click();
  await expect(dialog.getByTestId('host-job-schedules-edit')).toBeVisible();
  const schedules = await readBack;
  const items = (await schedules.json()).items;
  expect(items).toMatchObject([{ jobDefinitionId: job.id, description: '日终报表', cronExpression: '25 8 * * 1-5', successorIds: [successor.id],
    policy: { maxRuns: 7, maxConsecutiveFailures: 3, maxTotalFailures: 5, retryCount: 0, executionTimeoutSeconds: 42 } }]);
  await expect(dialog.getByTestId('schedule-chain-count')).toHaveText('串行 2 步');
  await dialog.getByTestId('host-job-schedules-edit').click();
  await expect(dialog.getByTestId('schedule-max-runs').locator('input')).toHaveValue('7');
  await expect(description).toHaveValue('日终报表');
  await description.fill(note);
  await expect(dialog.getByTestId('schedule-max-failures').locator('input')).toHaveValue('3');
  await expect(dialog.getByTestId('schedule-max-total-failures').locator('input')).toHaveValue('5');
  await expect(dialog.getByTestId('schedule-timeout').locator('input')).toHaveValue('42');
  await expect(dialog.getByTestId('schedule-retries').locator('input')).toHaveValue('0');
  await dialog.getByTestId('schedule-chain-configure').click();
  await dialog.getByTestId('schedule-chain-step').getByRole('button', { name: '移除步骤' }).click();
  await expect(dialog.getByText('保存后将只执行首步任务。')).toBeVisible();
  const update = page.waitForResponse(r => r.request().method() === 'PUT' && r.url().endsWith('/host-schedules/' + items[0].id));
  await dialog.getByTestId('host-job-schedules-submit').click();
  const saved = await update;
  expect(saved.status()).toBe(200);
  expect(saved.request().postDataJSON().successorIds).toEqual([]);
  expect((await saved.json()).successorIds).toBeNull();
  await expect(dialog.getByTestId('schedule-chain-count')).toHaveCount(0);
  await expect(dialog.getByTestId('schedule-description-text')).toHaveText(note);
  await dialog.getByTestId('host-job-schedules-copy').click();
  await expect(description).toHaveValue(note);
  await description.clear();
  await expect(dialog.getByTestId('schedule-start-paused').locator('input')).toBeChecked();
  const timeout = dialog.getByTestId('schedule-timeout').locator('input');
  await expect(timeout).toHaveValue('42');
  await timeout.clear();
  const totalLimit = dialog.getByTestId('schedule-max-total-failures').locator('input');
  await expect(totalLimit).toHaveValue('5');
  await totalLimit.clear();
  await dialog.getByTestId('schedule-max-runs').locator('input').fill('1');
  await dialog.getByTestId('host-job-schedules-start-time').fill('2099-01-01T00:00');
  await dialog.getByTestId('host-job-schedules-end-time').fill('2099-01-10T00:00');
  const times = dialog.getByTestId('host-job-schedules-cron-preview').locator('time');
  await expect(times).toHaveCount(1);
  await expect(times.first()).toHaveAttribute('datetime', /^2099-01-/);
  const copied = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/host-schedules'));
  await dialog.getByTestId('host-job-schedules-submit').click();
  const createdCopy = await copied;
  expect(createdCopy.status()).toBe(201);
  const copy = await createdCopy.json();
  expect(copy.description).toBeNull();
  expect(copy.policy.executionTimeoutSeconds ?? null).toBeNull();
  expect(copy.policy.maxTotalFailures ?? null).toBeNull();
  expect(copy).toMatchObject({ isEnabled: false, numberOfRuns: 0, jobDefinitionId: job.id, policy: { maxRuns: 1 } });
  expect(copy.id).not.toBe(items[0].id);
  await expect(dialog.getByTestId('host-job-schedules-resume')).toHaveCount(1);
  await expect(dialog.getByTestId('host-job-schedules-pause')).toHaveCount(1);
  await page.goto('/#/jobs/host-schedules?scheduleId=' + copy.id);
  await expect(page.getByTestId('job-target')).toContainText(copy.id);
  await expect(page.locator('.host-job-schedules-list .el-table__row')).toHaveCount(1);
  await expect(page.getByTestId('host-job-schedules-resume')).toBeVisible();
  await page.getByTestId('job-target-clear').click();
  const search = page.getByTestId('host-job-schedules-filter-search');
  await expect(search).toBeEnabled();
  const results = page.waitForResponse(r => {
    const url = new URL(r.url());
    return r.request().method() === 'GET' && url.pathname.endsWith('/host-schedules') && url.searchParams.get('search') === note;
  });
  await search.fill(note);
  await search.press('Enter');
  expect(await (await results).json()).toMatchObject({ total: 1, items: [{ id: items[0].id, description: note }] });
  await expect(page.locator('.host-job-schedules-list .el-table__row')).toHaveCount(1);
  await expect(page.getByTestId('schedule-description-text')).toHaveText(note);
});

test('累计失败达限后禁止直接恢复，提高阈值后才可手动恢复', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  const kind = testInfo.project.metadata.clientKind;
  const headers = authHeaders(await loginHostAdminAccessToken(request, kind), adminOrigin(kind));
  const jobs = apiBaseUrl + '/api/v1/jobs';
  const key = 'e2e.limit.' + Date.now().toString(36);
  // 沿用任务链失败场景，Worker 的出站策略会在发起网络请求前拒绝回环地址。
  const created = await request.post(jobs + '/host-definitions', { headers, data: {
    jobKey: key, displayName: key, handlerKind: 'http', retryCount: 0,
    args: { url: 'http://127.0.0.1/', method: 'GET' }, allowConcurrentExecutions: false
  } });
  expect(created.status()).toBe(201);
  const plan = await request.post(jobs + '/host-schedules', { headers, data: {
    jobDefinitionId: (await created.json()).id, triggerKind: 'cron', cronExpression: '@every 5s',
    timeZoneId: 'UTC', misfirePolicy: 'fire_once', policy: { maxTotalFailures: 1, maxConsecutiveFailures: 3 }
  } });
  expect(plan.status()).toBe(201);
  const { id } = await plan.json();
  await expect.poll(async () => {
    const read = await request.get(jobs + '/host-schedules/' + id, { headers });
    return (await read.json()).isEnabled;
  }, { timeout: 35_000 }).toBe(false);
  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-schedules?scheduleId=' + id);
  await expect(page.getByTestId('schedule-total-failure-limit')).toBeVisible();
  await expect(page.getByTestId('host-job-schedules-resume')).toHaveCount(0);
  await page.getByTestId('host-job-schedules-edit').click();
  const limit = page.getByTestId('schedule-max-total-failures').locator('input');
  await expect(limit).toHaveValue('1');
  await page.getByTestId('host-job-schedules-submit').click();
  await expect(page.getByRole('alert')).toContainText('累计失败阈值须大于当前累计失败次数（1）');
  await limit.fill('2');
  const update = page.waitForResponse(r => r.request().method() === 'PUT' && r.url().endsWith('/host-schedules/' + id));
  await page.getByTestId('host-job-schedules-submit').click();
  const saved = await update;
  expect(saved.status()).toBe(200);
  expect(await saved.json()).toMatchObject({ isEnabled: false, numberOfErrors: 1, policy: { maxTotalFailures: 2 } });
  await expect(page.getByTestId('host-job-schedules-resume')).toBeVisible();
  await expect(page.getByTestId('schedule-total-failure-limit')).toHaveCount(0);
  const resuming = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/' + id + '/resume'));
  await page.getByTestId('host-job-schedules-resume').click();
  const resumed = await resuming;
  expect(resumed.status()).toBe(200);
  expect(await resumed.json()).toMatchObject({ isEnabled: true, numberOfErrors: 1, failureStreak: 0 });
});

test('已完成的周期计划重置计数后保留历史并等待手动恢复', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  const kind = testInfo.project.metadata.clientKind;
  const headers = authHeaders(await loginHostAdminAccessToken(request, kind), adminOrigin(kind));
  const jobs = apiBaseUrl + '/api/v1/jobs';
  const key = 'e2e.reset.' + Date.now().toString(36);
  const created = await request.post(jobs + '/host-definitions', { headers,
    data: { jobKey: key, displayName: key, handlerKind: 'ping', args: null, allowConcurrentExecutions: false } });
  expect(created.status()).toBe(201);
  const plan = await request.post(jobs + '/host-schedules', { headers, data: {
    jobDefinitionId: (await created.json()).id, triggerKind: 'cron', cronExpression: '@every 1s',
    timeZoneId: 'UTC', misfirePolicy: 'fire_once', policy: { maxRuns: 1, executionTimeoutSeconds: 30 }
  } });
  expect(plan.status()).toBe(201);
  const { id } = await plan.json();
  const history = async () => {
    const result = await request.get(jobs + '/host-executions?jobScheduleId=' + id, { headers });
    expect(result.status()).toBe(200);
    return (await result.json()).items;
  };
  // 达到上限时最后一次执行可能仍在排队，等待 Worker 真正提交终态。
  await expect.poll(async () => (await history()).map(row => row.status), { timeout: 35_000 }).toEqual(['succeeded']);
  const [original] = await history();
  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-schedules?scheduleId=' + id);
  const reset = page.getByTestId('host-job-schedules-reset');
  await reset.click();
  const dialog = page.getByRole('dialog', { name: '重置计数' });
  await expect(dialog).toContainText(id);
  await expect(dialog).toContainText(key);
  await expect(dialog).toContainText('运行次数（1）');
  const sent = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/' + id + '/reset-counters'));
  await dialog.getByRole('button', { name: '重置计数', exact: true }).click();
  const response = await sent;
  expect(response.status()).toBe(200);
  expect(await response.json()).toMatchObject({
    id, isEnabled: false, numberOfRuns: 0, numberOfErrors: 0, failureStreak: 0,
    completedAtUtc: null, nextExecutionAtUtc: null, policy: { maxRuns: 1, executionTimeoutSeconds: 30 }
  });
  await expect(page.getByTestId('host-job-schedules-resume')).toBeVisible();
  await expect(reset).toHaveCount(0);
  // 浏览器登录后沿用当前会话，从计划行打开执行记录，核对保留的执行 ID。
  const readBack = page.waitForResponse(r => {
    const url = new URL(r.url());
    return r.request().method() === 'GET' && url.pathname.endsWith('/host-executions') &&
      url.searchParams.get('jobScheduleId') === id;
  });
  await page.getByTestId('host-job-schedules-records').click();
  const records = await readBack;
  expect(records.status()).toBe(200);
  expect((await records.json()).items).toMatchObject([{ id: original.id, status: 'succeeded' }]);
});

test('Host 管理员可创建非并发任务、查看执行历史与 Cron 预览；重叠开关在创建表单可见', async ({
  page,
  request
}, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', 'Jobs B1 收口仅验收 Vue');
  test.setTimeout(90_000);
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const stamp = Date.now().toString(36);
  const jobKey = `e2e.ping.${stamp}`.slice(0, 32);

  const createResponse = await request.post(`${apiBaseUrl}/api/v1/jobs/host-definitions`, {
    data: {
      jobKey,
      handlerKind: 'ping',
      args: null,
      displayName: `E2E Ping ${stamp}`,
      description: 'B1 real-stack overlap',
      groupName: 'e2e',
      allowConcurrentExecutions: false
    },
    headers: authHeaders(token, origin)
  });
  expect(createResponse.status()).toBe(201);
  const definition = await createResponse.json();
  expect(definition.allowConcurrentExecutions).toBe(false);

  const triggerResponse = await request.post(
    `${apiBaseUrl}/api/v1/jobs/host-definitions/${definition.id}/trigger`,
    { data: {}, headers: authHeaders(token, origin) }
  );
  expect(triggerResponse.status()).toBe(201);
  const execution = await triggerResponse.json();
  expect(typeof execution.id).toBe('string');

  const listExecutions = await request.get(
    `${apiBaseUrl}/api/v1/jobs/host-executions?page=1&pageSize=50&jobDefinitionId=${definition.id}`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(listExecutions.status()).toBe(200);
  const executions = await listExecutions.json();
  expect(executions.items.some(item => item.id === execution.id)).toBeTruthy();

  const previewResponse = await request.get(
    `${apiBaseUrl}/api/v1/jobs/host-schedules/cron-preview?cronExpression=${encodeURIComponent('@hourly')}&timeZoneId=UTC&occurrenceCount=3`,
    { headers: { Authorization: `Bearer ${token}`, Origin: origin } }
  );
  expect(previewResponse.status()).toBe(200);
  expect((await previewResponse.json()).nextOccurrencesUtc.length).toBeGreaterThan(0);

  await loginAsHostAdmin(page);
  await clickMainNavLink(page, /任务定义/, '任务');
  const jobsView = page.locator('.host-jobs-view');
  await expect(jobsView.getByRole('heading', { name: /任务定义/, level: 1 })).toBeVisible();
  await jobsView.getByTestId('host-jobs-action-create').click();
  await expect(page.getByTestId('host-jobs-editor-form')).toBeVisible();
  await expect(page.getByTestId('host-jobs-allow-concurrent')).toBeAttached();
  await page.keyboard.press('Escape');

  await page.goto('/#/jobs/host-executions');
  await expect(page.locator('.host-job-executions-view').getByRole('heading', {
    name: '执行历史',
    exact: true
  })).toBeVisible();
  const history = page.locator('.host-job-executions-view');
  await expect(history.locator('[data-run-id="' + execution.id + '"]')).toBeVisible();
  const card = history.locator('.art-table-card');
  await expect.poll(() => card.evaluate(node => {
    const table = node.querySelector('.el-table').getBoundingClientRect();
    const pager = node.querySelector('.art-table-pagination').getBoundingClientRect();
    const bottom = node.getBoundingClientRect().bottom;
    return table.height > 90 && table.bottom <= pager.top + 1 && pager.bottom <= bottom + 1 &&
      bottom - pager.bottom < 50 && bottom <= window.innerHeight + 1;
  })).toBe(true);
  await history.locator('[data-run-id="' + execution.id + '"]').click();
  await expect(page.getByTestId('job-run-timeline')).toContainText('首次开始');
  await expect(page.locator('.host-job-executions-detail')).toContainText(execution.id);
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('job-run-timeline')).toBeHidden();
  await history.getByTestId('job-filter-failures').click();
  await expect(history.locator('[data-run-id="' + execution.id + '"]')).toHaveCount(0);

  // 即使当前筛选排除了该行，仍能直接查阅。分享链接只带执行 ID，不继承原筛选或会话参数。
  await history.getByTestId('job-lookup-id').fill(execution.id);
  await history.getByTestId('job-lookup-open').click();
  await expect(page.locator('.host-job-executions-detail')).toContainText(execution.id);
  await page.context().grantPermissions(['clipboard-read', 'clipboard-write']);
  await page.getByTestId('job-copy-link').click();
  const link = await page.evaluate(() => navigator.clipboard.readText());
  expect(new URL(link).origin).toBe(new URL(page.url()).origin);
  expect(new URL(link).hash).toBe('#/jobs/host-executions?executionId=' + execution.id);
  await page.keyboard.press('Escape');
  await expect(history.locator('[data-run-id="' + execution.id + '"]')).toHaveCount(0);
  await page.goto(link);
  await expect(page.locator('.host-job-executions-detail')).toContainText(execution.id);
  await page.keyboard.press('Escape');
  await expect(page).not.toHaveURL(/executionId=/);
  await page.goto(link);
  await expect(page.getByTestId('job-current-schedule')).toHaveCount(0);
  await page.getByTestId('job-current-definition').click();
  await expect(page.getByTestId('job-target')).toContainText(definition.id);
  await expect(jobsView.locator('.el-table__row')).toHaveCount(1);
  await expect(jobsView.locator('.el-table__row')).toContainText(jobKey);
  await page.getByTestId('job-target-clear').click();
  await expect(jobsView.getByTestId('host-jobs-action-create')).toBeVisible();
  await page.goto('/#/jobs/host-schedules');
  const schedulesView = page.locator('.host-job-schedules-view');
  await expect(schedulesView.getByRole('heading', { name: /任务计划/, level: 1 })).toBeVisible();
  await schedulesView.getByTestId('host-job-schedules-create').click();
  await schedulesView.getByTestId('host-job-schedules-cron').fill('@hourly');
  await expect(schedulesView.getByTestId('host-job-schedules-cron-preview')).toBeVisible({
    timeout: 15_000
  });
});

test('Host 管理员可打开集群健康页；受限账号 API 403 且导航不可见', async ({
  page,
  request
}, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', 'Jobs health 仅验收 Vue');
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);

  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-health');
  await expect(page.locator('.host-job-health-view').getByRole('heading', {
    name: '集群健康',
    exact: true
  })).toBeVisible();

  for (const mode of ['paused', 'stopped', 'running']) {
    await page.getByTestId('jobs-control-' + mode).click();
    const response = page.waitForResponse(r => r.url().endsWith('/jobs/host-health/control') && r.request().method() === 'PUT');
    await page.getByTestId('jobs-control-confirm').click();
    expect((await response).status()).toBe(200);
    await expect(page.getByTestId('jobs-control-' + mode)).toHaveCount(0);
  }

  const limited = await provisionLimitedHostUserViaApi(request, clientKind, {
    permissionCodes: [
      'platform.dashboard.read',
      'identity.navigation.read',
      'jobs.definitions.read'
    ]
  });
  const limitedToken = await loginAccessTokenWithPassword(
    request,
    clientKind,
    limited.username,
    limited.password
  );
  const denied = await request.get(`${apiBaseUrl}/api/v1/jobs/host-health`, {
    headers: { Authorization: `Bearer ${limitedToken}`, Origin: origin }
  });
  expect(denied.status()).toBe(403);
  expect((await denied.json()).code).toBe('authorization.permission_denied');

  await loginAsHostUser(page, limited.username, limited.password);
  await expect(
    page.getByRole('navigation', { name: '主导航' }).first().getByRole('link', { name: /集群健康/ })
  ).toHaveCount(0);
  await page.goto(statusPath(clientKind, 'jobs/host-health'));
  await expect(page.getByText('403', { exact: true })).toBeVisible();
});

test('HTTP 任务拒绝危险 Header，私网 URL 触发后可从集群看板查看失败时间线', async ({
  page,
  request
}, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', 'HTTP Job 仅验收 Vue');
  test.setTimeout(90_000);
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const stamp = Date.now().toString(36);

  const dangerous = await request.post(`${apiBaseUrl}/api/v1/jobs/host-definitions`, {
    data: {
      jobKey: `e2e.bad.${stamp}`.slice(0, 32),
      handlerKind: 'http',
      args: {
        url: 'https://example.com/',
        method: 'GET',
        headers: { Authorization: 'Bearer plaintext' }
      },
      displayName: `E2E Bad Header ${stamp}`,
      description: null,
      groupName: 'e2e',
      allowConcurrentExecutions: false
    },
    headers: authHeaders(token, origin)
  });
  expect(dangerous.status()).toBe(400);

  const createHttp = await request.post(`${apiBaseUrl}/api/v1/jobs/host-definitions`, {
    data: {
      jobKey: `e2e.http.${stamp}`.slice(0, 32),
      handlerKind: 'http',
      args: { url: 'http://127.0.0.1/', method: 'GET' },
      displayName: `E2E SSRF ${stamp}`,
      description: null,
      groupName: 'e2e',
      allowConcurrentExecutions: false
    },
    headers: authHeaders(token, origin)
  });
  expect(createHttp.status()).toBe(201);
  const httpJob = await createHttp.json();
  const trigger = await request.post(
    `${apiBaseUrl}/api/v1/jobs/host-definitions/${httpJob.id}/trigger`,
    { data: {}, headers: authHeaders(token, origin) }
  );
  expect(trigger.status()).toBe(201);
  const failed = await trigger.json();
  expect(failed.status).toBe('failed');
  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-health');
  await page.getByTestId('job-inspect-failures').click();
  await expect(page.getByTestId('job-failure-window')).toBeVisible();
  await page.locator('[data-run-id="' + failed.id + '"]').click();
  await expect(page.getByTestId('job-run-timeline')).toContainText('失败');
  await expect(page.locator('.host-job-executions-detail')).toContainText(failed.id);
  await expect(page.locator('.host-job-executions-detail')).not.toContainText('127.0.0.1');
  await expect(page.getByTestId('job-attempts')).toBeVisible();
  await page.getByTestId('job-restart').click();
  const submitted = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/' + failed.id + '/restart'));
  await page.getByRole('button', { name: '确认执行（1 步）' }).click();
  const newRun = await (await submitted).json();
  expect(newRun.id).not.toBe(failed.id);
  await page.getByTestId('job-restart-view').click();
  await expect(page.locator('.host-job-executions-detail')).toContainText(newRun.id);
  await expect(page.getByTestId('job-failure-window')).toBeVisible();
});

// 独立浏览器上下文，避免管理员会话的 CSRF Cookie 干扰受限账号首次改密。
test('任务定义无 create 权限时创建按钮不可见且接口拒绝写入', async ({ page, request }, testInfo) => {
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const stamp = Date.now().toString(36);
  const limited = await provisionLimitedHostUserViaApi(request, clientKind, {
    permissionCodes: [
      'platform.dashboard.read',
      'identity.navigation.read',
      'jobs.definitions.read'
    ]
  });
  await loginAsHostUser(page, limited.username, limited.password);
  await page.goto('/#/jobs/host-definitions');
  const jobsView = page.locator('.host-jobs-view');
  await expect(jobsView.getByRole('heading', { name: /任务定义/, level: 1 })).toBeVisible();
  await expect(jobsView.getByTestId('host-jobs-action-create')).toHaveCount(0);

  const viewerToken = await loginAccessToken(request, clientKind);
  const viewerCreate = await request.post(`${apiBaseUrl}/api/v1/jobs/host-definitions`, {
    data: {
      jobKey: `e2e.deny.${stamp}`.slice(0, 32),
      handlerKind: 'ping',
      args: null,
      displayName: 'denied',
      description: null,
      groupName: null,
      allowConcurrentExecutions: false
    },
    headers: authHeaders(viewerToken, origin)
  });
  expect(viewerCreate.status()).toBe(403);
  expect((await viewerCreate.json()).code).toBe('authorization.permission_denied');
});
