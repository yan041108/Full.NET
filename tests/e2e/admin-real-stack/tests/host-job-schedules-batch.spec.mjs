import { expect, test } from '@playwright/test';
import {
  adminOrigin,
  loginAccessTokenWithPassword,
  loginAsHostAdmin,
  loginHostAdminAccessToken,
  provisionLimitedHostUserViaApi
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

async function createPingDefinition(request, clientKind) {
  const origin = adminOrigin(clientKind);
  const token = await loginHostAdminAccessToken(request, clientKind);
  const stamp = Date.now().toString(36);
  const jobKey = `e2e.batch.${stamp}`.slice(0, 32);
  const createResponse = await request.post(`${apiBaseUrl}/api/v1/jobs/host-definitions`, {
    data: {
      jobKey,
      handlerKind: 'ping',
      args: null,
      displayName: `E2E Batch ${stamp}`,
      description: 'checklist 34',
      groupName: 'e2e',
      allowConcurrentExecutions: true
    },
    headers: authHeaders(token, origin)
  });
  expect(createResponse.status()).toBe(201);
  const definition = await createResponse.json();
  return { token, origin, definition, stamp };
}

async function createCronSchedule(request, token, origin, definitionId, cronExpression) {
  const response = await request.post(`${apiBaseUrl}/api/v1/jobs/host-schedules`, {
    data: {
      jobDefinitionId: definitionId,
      triggerKind: 'cron',
      cronExpression,
      timeZoneId: 'UTC',
      oneTimeAtUtc: null,
      misfirePolicy: 'fire_once',
      startTime: null,
      endTime: null,
      args: null
    },
    headers: authHeaders(token, origin)
  });
  expect(response.status()).toBe(201);
  return response.json();
}

async function reloadSchedule(request, token, origin, scheduleId) {
  const response = await request.get(`${apiBaseUrl}/api/v1/jobs/host-schedules/${scheduleId}`, {
    headers: { Authorization: `Bearer ${token}`, Origin: origin }
  });
  expect(response.ok()).toBeTruthy();
  return response.json();
}

test('Host 管理员可批量暂停与恢复任务计划（清单 34）', async ({ request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '任务计划批量操作仅验收 Vue');
  const clientKind = testInfo.project.metadata.clientKind;
  const { token, origin, definition } = await createPingDefinition(request, clientKind);
  const scheduleA = await createCronSchedule(
    request,
    token,
    origin,
    definition.id,
    '@hourly'
  );
  const scheduleB = await createCronSchedule(
    request,
    token,
    origin,
    definition.id,
    '@daily'
  );
  expect(scheduleA.isEnabled).toBe(true);
  expect(scheduleB.isEnabled).toBe(true);

  const pauseResponse = await request.post(`${apiBaseUrl}/api/v1/jobs/host-schedules/batch-pause`, {
    headers: authHeaders(token, origin),
    data: {
      items: [
        { scheduleId: scheduleA.id, version: scheduleA.version },
        { scheduleId: scheduleB.id, version: scheduleB.version }
      ]
    }
  });
  expect(pauseResponse.ok()).toBeTruthy();
  const paused = await pauseResponse.json();
  expect(paused.succeededCount).toBe(2);
  expect(paused.results.every(item => item.succeeded)).toBe(true);
  expect(paused.results.every(item => item.schedule?.isEnabled === false)).toBe(true);

  const reloadedA = await reloadSchedule(request, token, origin, scheduleA.id);
  const reloadedB = await reloadSchedule(request, token, origin, scheduleB.id);

  const resumeResponse = await request.post(`${apiBaseUrl}/api/v1/jobs/host-schedules/batch-resume`, {
    headers: authHeaders(token, origin),
    data: {
      items: [
        { scheduleId: reloadedA.id, version: reloadedA.version },
        { scheduleId: reloadedB.id, version: reloadedB.version }
      ]
    }
  });
  expect(resumeResponse.ok()).toBeTruthy();
  const resumed = await resumeResponse.json();
  expect(resumed.succeededCount).toBe(2);
  expect(resumed.results.every(item => item.schedule?.isEnabled === true)).toBe(true);
});

test('批量暂停对已暂停计划返回逐项失败（清单 34）', async ({ request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '任务计划批量操作仅验收 Vue');
  const clientKind = testInfo.project.metadata.clientKind;
  const { token, origin, definition } = await createPingDefinition(request, clientKind);
  const enabled = await createCronSchedule(request, token, origin, definition.id, '@hourly');
  const pausedSeed = await createCronSchedule(request, token, origin, definition.id, '@daily');

  const singlePause = await request.post(
    `${apiBaseUrl}/api/v1/jobs/host-schedules/${pausedSeed.id}/pause`,
    {
      headers: authHeaders(token, origin),
      data: { version: pausedSeed.version }
    }
  );
  expect(singlePause.ok()).toBeTruthy();
  const alreadyPaused = await singlePause.json();

  const batchPause = await request.post(`${apiBaseUrl}/api/v1/jobs/host-schedules/batch-pause`, {
    headers: authHeaders(token, origin),
    data: {
      items: [
        { scheduleId: enabled.id, version: enabled.version },
        { scheduleId: alreadyPaused.id, version: alreadyPaused.version }
      ]
    }
  });
  expect(batchPause.ok()).toBeTruthy();
  const body = await batchPause.json();
  expect(body.succeededCount).toBe(1);
  expect(body.results[0].succeeded).toBe(true);
  expect(body.results[1].succeeded).toBe(false);
  expect(body.results[1].errorCode).toBeTruthy();
});

test('Vue 任务计划页区分批量暂停和恢复的成功、部分失败与全部失败（清单 34）', async ({ page, request }, testInfo) => {
  test.setTimeout(90_000);
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '任务计划批量 UI 仅验收 Vue');
  const clientKind = testInfo.project.metadata.clientKind;
  const { token, origin, definition } = await createPingDefinition(request, clientKind);
  const first = await createCronSchedule(request, token, origin, definition.id, '@hourly');
  const second = await createCronSchedule(request, token, origin, definition.id, '@daily');

  // 管理员浏览器登录会替换准备数据时的会话。并发操作使用独立的受限测试账号。
  const operator = await provisionLimitedHostUserViaApi(request, clientKind, {
    permissionCodes: ['jobs.schedules.read', 'jobs.schedules.pause', 'jobs.schedules.resume']
  });
  const operatorToken = await loginAccessTokenWithPassword(request, clientKind, operator.username, operator.password);
  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-schedules');
  const view = page.locator('.host-job-schedules-view');
  await expect(view.getByRole('heading', { name: /任务计划/, level: 1 })).toBeVisible({
    timeout: 15_000
  });

  await view.getByTestId('host-job-schedules-filter-search').fill(definition.displayName);
  await view.getByTestId('host-job-schedules-apply-filters').click();

  const row = view.locator('.host-job-schedules-list .el-table__row').filter({
    hasText: definition.displayName
  });
  await expect(row).toHaveCount(2, { timeout: 15_000 });
  const checkboxes = row.getByTestId('host-job-schedules-select');
  await checkboxes.first().click();
  await view.getByTestId('host-job-schedules-batch-pause').click();
  await expect(page.locator('.el-message--success')).toContainText('已暂停 1/1 个计划');
  await expect(row.getByTestId('host-job-schedules-resume')).toHaveCount(1);

  // 混选只恢复已暂停项。管理员在勾选后并发修改，才能真实触发部分和全部版本冲突。
  async function batch(action, severity, summary, count) {
    await checkboxes.first().click();
    await checkboxes.last().click();
    // 两轮冲突可能显示相同提示。等前一次提示消失后再核对本次请求结果。
    const toast = page.locator('.el-message--' + severity).filter({ hasText: summary });
    await expect(toast).toHaveCount(0);
    const response = page.waitForResponse(r => r.request().method() === 'POST' && r.url().endsWith('/host-schedules/batch-' + action));
    await view.getByTestId('host-job-schedules-batch-' + action).click();
    expect((await response).status()).toBe(200);
    await expect(toast).toBeVisible();
    await expect(row.getByTestId('host-job-schedules-' + (action === 'pause' ? 'resume' : 'pause'))).toHaveCount(count);
  }
  async function concurrentChange(item, action) {
    const latest = await reloadSchedule(request, operatorToken, origin, item.id);
    const response = await request.post(apiBaseUrl + '/api/v1/jobs/host-schedules/' + item.id + '/' + action, {
      headers: authHeaders(operatorToken, origin), data: { version: latest.version }
    });
    expect(response.ok()).toBeTruthy();
  }
  await batch('resume', 'success', '已恢复 1/1 个计划', 2);
  await concurrentChange(first, 'pause');
  await batch('pause', 'warning', '已暂停 1/2 个计划，1 个失败', 2);
  const report = view.getByTestId('schedule-batch-report');
  await report.click();
  await expect(page.getByTestId('schedule-failure-item')).toHaveCount(1);
  await expect(page.getByTestId('schedule-failure-item')).toContainText(first.id);
  await expect(page.getByTestId('schedule-failure-item')).toContainText('已达到目标状态');
  await expect(page.getByTestId('schedule-reselect')).toHaveCount(0);
  await page.getByTestId('schedule-report-dismiss').click();
  await expect(report).toHaveCount(0);
  await concurrentChange(first, 'resume');
  await concurrentChange(second, 'resume');
  await batch('resume', 'error', '已恢复 0/2 个计划，2 个失败', 2);
  await batch('pause', 'success', '已暂停 2/2 个计划', 2);
  await batch('resume', 'success', '已恢复 2/2 个计划', 2);
  // 状态回到启用，但版本已经推进。只允许重新选择冲突的那一条。
  await concurrentChange(first, 'pause');
  await concurrentChange(first, 'resume');
  await batch('pause', 'warning', '已暂停 1/2 个计划，1 个失败', 1);
  await report.click();
  await expect(page.getByTestId('schedule-failure-item')).toContainText('可重新选择');
  await page.getByTestId('schedule-reselect').click();
  await expect(row.locator('input[type="checkbox"]:checked')).toHaveCount(1);
  await view.getByTestId('host-job-schedules-batch-pause').click();
  await expect(row.getByTestId('host-job-schedules-resume')).toHaveCount(2);
  await expect(report).toHaveCount(0);
  for (const [name, state, total] of [['已完成', 'completed', 0], ['已暂停', 'paused', 2]]) {
    await view.getByTestId('host-job-schedules-filter-status').click();
    await page.getByRole('option', { name, exact: true }).click();
    const filtered = page.waitForResponse(r => new URL(r.url()).pathname.endsWith('/host-schedules')
      && new URL(r.url()).searchParams.get('state') === state);
    await view.getByTestId('host-job-schedules-apply-filters').click();
    expect((await (await filtered).json()).total).toBe(total);
    await expect(row).toHaveCount(total);
  }
});

test('Vue 一次性计划默认补跑一次，UTC 窗口经创建和编辑后不偏移', async ({ page, request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '仅验收 Vue 后台');
  test.setTimeout(90_000);
  // Chromium 的布局循环通过窗口错误事件上报，单独监听，不屏蔽页面原有处理。
  await page.addInitScript(() => {
    window.scheduleLayoutErrors = [];
    window.addEventListener('error', event => {
      if (event.message?.includes('ResizeObserver')) window.scheduleLayoutErrors.push(event.message);
    });
  });
  const { definition } = await createPingDefinition(request, 'vue');
  await loginAsHostAdmin(page);
  await page.goto('/#/jobs/host-schedules');
  const view = page.locator('.host-job-schedules-view');
  const field = key => view.getByTestId('host-job-schedules-' + key);
  await field('create').click();
  await field('definition').click();
  await page.getByRole('option').filter({ hasText: definition.displayName }).click();
  await field('trigger-kind').click();
  await page.getByRole('option', { name: '一次性', exact: true }).click();
  await expect(field('misfire')).toContainText('补跑一次');
  await field('one-time').fill('2099-05-06T12:34:56');
  await field('start-time').fill('2099-05-05T00:00');
  await field('end-time').fill('2099-05-07T00:00');
  const created = page.waitForResponse(result => result.request().method() === 'POST'
    && result.url().endsWith('/jobs/host-schedules'));
  await field('submit').click();
  const response = await created;
  expect(response.status()).toBe(201);
  expect(response.request().postDataJSON()).toMatchObject({ jobDefinitionId: definition.id,
    triggerKind: 'one_time', misfirePolicy: 'fire_once', cronExpression: null,
    oneTimeAtUtc: '2099-05-06T12:34:56Z', startTime: '2099-05-05T00:00:00Z', endTime: '2099-05-07T00:00:00Z' });
  const initial = await response.json();
  const row = view.locator('.host-job-schedules-list .el-table__row').filter({ hasText: definition.displayName });
  await expect(row).toContainText('12:34:56 UTC');
  await row.getByTestId('host-job-schedules-edit').click();
  await expect(field('one-time')).toHaveValue('2099-05-06T12:34:56');
  await field('end-time').fill('2099-05-08T00:00');
  const updated = page.waitForResponse(result => result.request().method() === 'PUT'
    && result.url().endsWith('/jobs/host-schedules/' + initial.id));
  await field('submit').click();
  const saved = await updated;
  expect(saved.status()).toBe(200);
  const result = await saved.json();
  expect(result).toMatchObject({ version: initial.version + 1, oneTimeAtUtc: initial.oneTimeAtUtc,
    startTime: initial.startTime, misfirePolicy: 'fire_once' });
  expect(Date.parse(result.endTime)).toBe(Date.parse('2099-05-08T00:00:00Z'));
  await row.getByTestId('host-job-schedules-edit').click();
  await expect(field('end-time')).toHaveValue('2099-05-08T00:00');
  await expect(field('misfire')).toBeVisible();
  expect(await page.evaluate(() => window.scheduleLayoutErrors)).toEqual([]);
});

test('无暂停权限的 Host 用户不能批量暂停', async ({ request }, testInfo) => {
  test.skip(testInfo.project.metadata.clientKind !== 'vue', '任务计划批量操作仅验收 Vue');
  const clientKind = testInfo.project.metadata.clientKind;
  const origin = adminOrigin(clientKind);
  const { token, definition } = await createPingDefinition(request, clientKind);
  const schedule = await createCronSchedule(request, token, origin, definition.id, '@hourly');

  const limited = await provisionLimitedHostUserViaApi(request, clientKind, {
    permissionCodes: [
      'platform.dashboard.read',
      'identity.navigation.read',
      'jobs.schedules.read'
    ]
  });
  const limitedToken = await loginAccessTokenWithPassword(
    request,
    clientKind,
    limited.username,
    limited.password
  );

  const denied = await request.post(`${apiBaseUrl}/api/v1/jobs/host-schedules/batch-pause`, {
    headers: {
      Authorization: `Bearer ${limitedToken}`,
      Origin: origin,
      'Content-Type': 'application/json'
    },
    data: {
      items: [{ scheduleId: schedule.id, version: schedule.version }]
    }
  });
  expect(denied.status()).toBe(403);
});
